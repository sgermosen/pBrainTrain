using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BrainTrain.Domain;
using Microsoft.Extensions.Options;

namespace BrainTrain.Api.Services;

/// <summary>
/// Avisos de reembolso de las tiendas (C3). Google Play: notificaciones en tiempo real (RTDN) que
/// Pub/Sub empuja con el secreto Store:GooglePlay:RtdnToken en la URL; un voidedPurchaseNotification
/// (reembolso, contracargo o anulación) revoca la compra por su orderId. App Store: App Store Server
/// Notifications V2, con el signedPayload verificado como en C2; REFUND y REVOKE revocan la
/// transacción. Revocar es idempotente (<see cref="StoreService.RevokeAsync"/>) y un reembolso que
/// llega antes del canje deja la transacción anulada.
/// </summary>
public sealed class StoreNotificationService(
    StoreService store,
    AppleSignedDataVerifier apple,
    IOptions<StoreOptions> options,
    ILogger<StoreNotificationService> logger)
{
    private readonly StoreOptions _opt = options.Value;

    public bool GoogleConfigured =>
        RtdnTokenPolicy.IsSecure(_opt.GooglePlay.RtdnToken) && !string.IsNullOrWhiteSpace(_opt.GooglePlay.PackageName);

    public bool AppleConfigured => !string.IsNullOrWhiteSpace(_opt.AppStore.BundleId);

    /// <summary>¿El ?token= de Pub/Sub es el configurado? (comparación en tiempo constante).</summary>
    public bool IsGoogleToken(string? token) =>
        token is not null && CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(token), Encoding.UTF8.GetBytes(_opt.GooglePlay.RtdnToken));

    /// <summary>
    /// Procesa un push de Pub/Sub. Lo que no se puede o no hace falta procesar (mensaje ilegible, otro
    /// paquete, compras, pruebas) se registra y se da por recibido: Pub/Sub no lo vuelve a mandar.
    /// </summary>
    public async Task HandleGoogleAsync(PubSubPushRequest push, CancellationToken ct)
    {
        if (DecodePubSubData(push.Message?.Data) is not { } doc)
        {
            logger.LogWarning("RTDN de Google Play ilegible (mensaje {MessageId})", push.Message?.MessageId);
            return;
        }
        using (doc)
        {
            var root = doc.RootElement;
            var package = JsonFields.Str(root, "packageName");
            if (package != _opt.GooglePlay.PackageName)
            {
                logger.LogWarning("RTDN de otro paquete ({Package}): se ignora", package);
                return;
            }

            if (root.TryGetProperty("voidedPurchaseNotification", out var voided) && voided.ValueKind == JsonValueKind.Object)
            {
                // BrainTrain solo vende productos de una vez (productType 2), no suscripciones (1).
                if (JsonFields.Int(voided, "productType") is { } productType && productType != 2)
                {
                    logger.LogInformation("RTDN de una suscripción anulada (productType {Type}): BrainTrain no vende suscripciones", productType);
                    return;
                }
                // El orderId es el TransactionId con que la app canjeó la compra.
                var orderId = JsonFields.Str(voided, "orderId");
                if (string.IsNullOrEmpty(orderId) || orderId.Length > 256)
                {
                    logger.LogWarning("RTDN de compra anulada sin orderId: no se puede revocar");
                    return;
                }
                var outcome = await store.RevokeAsync(StorePlatform.GooglePlay, orderId, productId: null, recordIfUnknown: true, ct);
                logger.LogInformation("Google Play anuló la compra {OrderId}: {Outcome}", orderId, outcome);
                return;
            }

            if (root.TryGetProperty("oneTimeProductNotification", out var oneTime) && oneTime.ValueKind == JsonValueKind.Object)
            {
                // 1 = comprada (la canjea la app), 2 = cancelada estando pendiente (nunca se acreditó: solo
                // se acreditan las pagadas). Ninguna requiere hacer nada aquí.
                logger.LogInformation("RTDN de producto: tipo {Type}", JsonFields.Int(oneTime, "notificationType"));
                return;
            }

            if (root.TryGetProperty("testNotification", out _))
            {
                logger.LogInformation("RTDN de prueba de Google Play recibida");
                return;
            }
            logger.LogDebug("RTDN de Google Play sin acción para BrainTrain");
        }
    }

    /// <summary>
    /// Procesa una notificación V2 del App Store. false = no viene firmada por Apple (400). Una
    /// notificación auténtica que no requiere nada (otra app, pruebas, otros tipos) devuelve true.
    /// </summary>
    public async Task<bool> HandleAppleAsync(string? signedPayload, CancellationToken ct)
    {
        var notification = apple.VerifyNotification(signedPayload ?? "");
        if (notification is null)
        {
            logger.LogWarning("Notificación del App Store rechazada: el signedPayload no verifica");
            return false;
        }
        if (notification.BundleId != _opt.AppStore.BundleId)
        {
            logger.LogWarning("Notificación del App Store de otra app ({BundleId}): se ignora", notification.BundleId);
            return true;
        }

        switch (notification.NotificationType)
        {
            case "REFUND":
            case "REVOKE":
                var tx = notification.SignedTransactionInfo is { } info ? apple.VerifyTransaction(info) : null;
                if (tx is null || tx.BundleId != _opt.AppStore.BundleId || tx.TransactionId.Length > 256)
                {
                    logger.LogWarning("Notificación {Type} del App Store con una transacción que no verifica", notification.NotificationType);
                    return false;
                }
                var outcome = await store.RevokeAsync(StorePlatform.AppStore, tx.TransactionId, tx.ProductId, recordIfUnknown: true, ct);
                logger.LogInformation("App Store {Type} de la transacción {TransactionId} ({Environment}): {Outcome}",
                    notification.NotificationType, tx.TransactionId, notification.Environment, outcome);
                return true;
            case "REFUND_REVERSED":
                // Apple anuló un reembolso: no se devuelve solo lo retirado; queda en el registro para revisarlo.
                logger.LogWarning("El App Store revirtió un reembolso ({Environment}): revisa la transacción a mano",
                    notification.Environment);
                return true;
            case "TEST":
                logger.LogInformation("Notificación de prueba del App Store recibida ({Environment})", notification.Environment);
                return true;
            default:
                logger.LogDebug("Notificación {Type} del App Store sin acción para BrainTrain", notification.NotificationType);
                return true;
        }
    }

    /// <summary>message.data de Pub/Sub (base64) como JSON; null si no se puede leer.</summary>
    private static JsonDocument? DecodePubSubData(string? data)
    {
        if (string.IsNullOrWhiteSpace(data))
            return null;
        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(data);
        }
        catch (FormatException)
        {
            if (!Jose.TryBase64UrlDecode(data, out bytes))
                return null;
        }
        try
        {
            var doc = JsonDocument.Parse(bytes);
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
                return doc;
            doc.Dispose();
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>
/// The secret of the notices of Google Play (Store:GooglePlay:RtdnToken). It travels in the URL, so it must be hard to
/// guess, and the example that the publishing guide had is not a secret: with either the notices stay off (503).
/// </summary>
public static class RtdnTokenPolicy
{
    public const int MinLength = 16;

    public const string GuideExample = "UN-SECRETO-LARGO-DE-16+CARACTERES";

    public static bool IsSecure(string token) =>
        token.Trim().Length >= MinLength && !token.Trim().Equals(GuideExample, StringComparison.OrdinalIgnoreCase);
}
