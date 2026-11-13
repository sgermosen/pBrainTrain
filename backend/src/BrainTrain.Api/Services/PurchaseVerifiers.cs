using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using BrainTrain.Domain;
using Microsoft.Extensions.Options;

namespace BrainTrain.Api.Services;

/// <summary>
/// Verificación de recibos por plataforma contra la tienda (nunca se otorga una compra sin
/// verificar): true = compra válida, false = recibo inválido (402 invalid_receipt). Lanza
/// <see cref="GameError"/> 503 store_&lt;plataforma&gt;_not_configured si faltan las credenciales,
/// 502 store_unavailable si la tienda no responde (la app reintenta: no se cobra dos veces) y 402
/// purchase_pending si el pago aún no se completó.
/// </summary>
public interface IPurchaseVerifier
{
    Task<bool> VerifyAsync(StorePlatform platform, string productId, string transactionId, string receipt, CancellationToken ct);
}

/// <summary>Elige el verificador de la plataforma. PayPal se acredita con /paypal/capture, nunca con un recibo del cliente.</summary>
public sealed class PurchaseVerifier(
    GooglePlayPurchaseVerifier googlePlay,
    AppStorePurchaseVerifier appStore,
    IOptions<StoreOptions> options,
    ILogger<PurchaseVerifier> logger) : IPurchaseVerifier
{
    public Task<bool> VerifyAsync(StorePlatform platform, string productId, string transactionId, string receipt, CancellationToken ct)
    {
        switch (platform)
        {
            case StorePlatform.Test:
                return Task.FromResult(options.Value.AllowTestReceipts && receipt == "TEST-OK");
            case StorePlatform.GooglePlay:
                // Contrato con la app: TransactionId = orderId y Receipt = purchaseToken.
                return googlePlay.VerifyAsync(productId, transactionId, receipt, ct);
            case StorePlatform.AppStore:
                // TransactionId = transactionId de StoreKit; la verdad la da Apple (el JWS del cliente no hace falta).
                return appStore.VerifyAsync(productId, transactionId, ct);
            default:
                logger.LogWarning("Recibo de {Platform} rechazado: esa plataforma no se canjea con recibos", platform);
                return Task.FromResult(false);
        }
    }
}

/// <summary>Errores comunes de la verificación con las tiendas.</summary>
internal static class StoreErrors
{
    public static GameError Unavailable() => new(502, "store_unavailable",
        "No pudimos confirmar la compra con la tienda. Inténtalo de nuevo en unos minutos: no se cobra dos veces.");

    public static bool IsTransient(Exception e, CancellationToken ct) =>
        e is HttpRequestException or JsonException || (e is TaskCanceledException && !ct.IsCancellationRequested);

    public static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    public static int? Int(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : null;
}

/// <summary>
/// Google Play Developer API (purchases.products): la cuenta de servicio obtiene un token OAuth2
/// (JWT RS256, como el push de FCM) y consulta
/// GET androidpublisher/v3/applications/{paquete}/purchases/products/{producto}/tokens/{token}.
/// Exige purchaseState = 0 (pagada) y que coincidan el producto y el orderId; si la compra no
/// está reconocida (acknowledgementState = 0) la reconoce con :acknowledge para que Google no la
/// reembolse sola a los 3 días (la app además la consume al confirmar el servidor).
/// Productos de una unidad: la compra de varias unidades debe seguir desactivada en Play Console.
/// </summary>
public sealed class GooglePlayPurchaseVerifier
{
    public const string Scope = "https://www.googleapis.com/auth/androidpublisher";
    internal const string ApiBase = "https://androidpublisher.googleapis.com/androidpublisher/v3/applications";

    private readonly HttpClient _http;
    private readonly GooglePlayStoreOptions _opt;
    private readonly GoogleAccessTokenSource? _tokens;
    private readonly ILogger<GooglePlayPurchaseVerifier> _logger;

    public GooglePlayPurchaseVerifier(HttpClient http, IOptions<StoreOptions> options, ILogger<GooglePlayPurchaseVerifier> logger)
    {
        _http = http;
        _logger = logger;
        _opt = options.Value.GooglePlay;
        var account = GoogleServiceAccount.TryParse(_opt.ServiceAccountJson);
        if (account is not null && !string.IsNullOrWhiteSpace(_opt.PackageName))
            _tokens = new GoogleAccessTokenSource(http, account, Scope);
        else if (!string.IsNullOrWhiteSpace(_opt.ServiceAccountJson))
            logger.LogWarning("Store:GooglePlay incompleto o con una cuenta de servicio inválida: las compras de Google Play quedan desactivadas");
    }

    public bool IsConfigured => _tokens is not null;

    public async Task<bool> VerifyAsync(string productId, string orderId, string purchaseToken, CancellationToken ct)
    {
        if (!IsConfigured)
            throw new GameError(503, "store_googleplay_not_configured",
                "Las compras de Google Play no están configuradas en el servidor (Store__GooglePlay__ServiceAccountJson y Store__GooglePlay__PackageName).");

        var url = $"{ApiBase}/{Uri.EscapeDataString(_opt.PackageName)}/purchases/products/{Uri.EscapeDataString(productId)}"
                  + $"/tokens/{Uri.EscapeDataString(purchaseToken)}";
        try
        {
            using var resp = await SendAsync(HttpMethod.Get, url, content: null, ct);
            if (resp.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone or HttpStatusCode.BadRequest)
            {
                _logger.LogInformation("Google Play no reconoce la compra {OrderId} de {ProductId}: HTTP {Status}",
                    orderId, productId, (int)resp.StatusCode);
                return false;
            }
            if (!resp.IsSuccessStatusCode)
            {
                if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                    _logger.LogError("Google Play rechazó la cuenta de servicio (HTTP {Status}): revisa sus permisos en Play Console",
                        (int)resp.StatusCode);
                else
                    _logger.LogWarning("Google Play respondió HTTP {Status} al verificar {OrderId}", (int)resp.StatusCode, orderId);
                throw StoreErrors.Unavailable();
            }

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            var purchase = doc.RootElement;
            var state = StoreErrors.Int(purchase, "purchaseState");
            if (state == 2)
                throw new GameError(402, "purchase_pending",
                    "El pago todavía está pendiente en Google Play: se acreditará cuando se complete.");
            if (state != 0)
            {
                _logger.LogInformation("Compra {OrderId} de Google Play no pagada (purchaseState {State})", orderId, state);
                return false;
            }
            if (StoreErrors.Str(purchase, "orderId") != orderId
                || StoreErrors.Str(purchase, "productId") is { } pid && pid != productId)
            {
                _logger.LogWarning("La compra de Google Play no coincide con el recibo enviado ({OrderId}, {ProductId})", orderId, productId);
                return false;
            }
            if (StoreErrors.Int(purchase, "quantity") is > 1)
                _logger.LogWarning("Compra {OrderId} de {Quantity} unidades: se acredita una (desactiva la compra múltiple en Play Console)",
                    orderId, StoreErrors.Int(purchase, "quantity"));
            if (StoreErrors.Int(purchase, "acknowledgementState") == 0)
                await AcknowledgeAsync(url, orderId, ct);
            return true;
        }
        catch (Exception e) when (StoreErrors.IsTransient(e, ct))
        {
            _logger.LogWarning(e, "No se pudo verificar la compra {OrderId} con Google Play", orderId);
            throw StoreErrors.Unavailable();
        }
    }

    /// <summary>Reconoce la compra. Si falla no pasa nada grave: la app la consume (eso también la reconoce).</summary>
    private async Task AcknowledgeAsync(string purchaseUrl, string orderId, CancellationToken ct)
    {
        try
        {
            using var resp = await SendAsync(HttpMethod.Post, purchaseUrl + ":acknowledge",
                () => new StringContent("{}", Encoding.UTF8, "application/json"), ct);
            if (!resp.IsSuccessStatusCode)
                _logger.LogWarning("Google Play no reconoció la compra {OrderId}: HTTP {Status}", orderId, (int)resp.StatusCode);
        }
        catch (Exception e) when (StoreErrors.IsTransient(e, ct))
        {
            _logger.LogWarning(e, "No se pudo reconocer la compra {OrderId} en Google Play", orderId);
        }
    }

    /// <summary>Envía con el token de la cuenta de servicio; ante un 401 renueva el token y reintenta una vez.</summary>
    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, Func<HttpContent>? content, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            var token = await _tokens!.GetTokenAsync(ct);
            using var req = new HttpRequestMessage(method, url) { Content = content?.Invoke() };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            var resp = await _http.SendAsync(req, ct);
            if (resp.StatusCode != HttpStatusCode.Unauthorized || attempt > 0)
                return resp;
            resp.Dispose();
            _tokens.Invalidate();
        }
    }
}

/// <summary>
/// App Store Server API: GET /inApps/v1/transactions/{transactionId} con un JWT ES256 de la clave
/// de App Store Connect, y verificación del JWS signedTransactionInfo (cadena x5c hasta la Apple
/// Root CA - G3 y firma ES256: <see cref="AppleSignedDataVerifier"/>). Exige el bundle id, el
/// producto y la transacción del recibo, el ambiente consultado y que no esté revocada
/// (revocationDate). En Production, si Apple no encuentra la transacción se consulta Sandbox
/// (compras de la revisión de la App Store y de TestFlight), como indica Apple.
/// </summary>
public sealed class AppStorePurchaseVerifier
{
    internal const string ProductionUrl = "https://api.storekit.itunes.apple.com";
    internal const string SandboxUrl = "https://api.storekit-sandbox.itunes.apple.com";

    private readonly HttpClient _http;
    private readonly AppStoreOptions _opt;
    private readonly AppleSignedDataVerifier _signed;
    private readonly ILogger<AppStorePurchaseVerifier> _logger;
    private readonly System.Security.Cryptography.ECDsa? _key;
    private readonly Lock _gate = new();
    private string? _apiToken;
    private DateTime _apiTokenExpiresUtc;

    public AppStorePurchaseVerifier(HttpClient http, IOptions<StoreOptions> options, AppleSignedDataVerifier signed,
        ILogger<AppStorePurchaseVerifier> logger)
    {
        _http = http;
        _signed = signed;
        _logger = logger;
        _opt = options.Value.AppStore;
        if (string.IsNullOrWhiteSpace(_opt.IssuerId) && string.IsNullOrWhiteSpace(_opt.KeyId) && string.IsNullOrWhiteSpace(_opt.PrivateKeyP8))
            return;
        _key = Jose.TryImportP8(_opt.PrivateKeyP8);
        if (_key is null || !IsConfigured)
            logger.LogWarning("Store:AppStore incompleto (IssuerId, KeyId, PrivateKeyP8 P-256, BundleId y Environment Sandbox|Production): las compras del App Store quedan desactivadas");
    }

    public bool IsConfigured =>
        _key is not null && _opt.UsesSandbox is not null
        && !string.IsNullOrWhiteSpace(_opt.IssuerId) && !string.IsNullOrWhiteSpace(_opt.KeyId)
        && !string.IsNullOrWhiteSpace(_opt.BundleId);

    public async Task<bool> VerifyAsync(string productId, string transactionId, CancellationToken ct)
    {
        if (!IsConfigured)
            throw new GameError(503, "store_appstore_not_configured",
                "Las compras del App Store no están configuradas en el servidor (Store__AppStore__IssuerId, KeyId, PrivateKeyP8 y BundleId).");
        // Los id de transacción de StoreKit son numéricos; nada que pueda torcer la ruta de la API.
        if (transactionId.Length > 64 || !transactionId.All(char.IsAsciiLetterOrDigit))
            return false;

        try
        {
            var sandbox = _opt.UsesSandbox == true;
            var (status, signedInfo) = await GetTransactionAsync(sandbox ? SandboxUrl : ProductionUrl, transactionId, ct);
            if (status == HttpStatusCode.NotFound && !sandbox)
            {
                sandbox = true;
                (status, signedInfo) = await GetTransactionAsync(SandboxUrl, transactionId, ct);
            }
            if (status is HttpStatusCode.NotFound or HttpStatusCode.BadRequest)
            {
                _logger.LogInformation("Apple no reconoce la transacción {TransactionId}: HTTP {Status}", transactionId, (int)status);
                return false;
            }
            if (status != HttpStatusCode.OK || string.IsNullOrEmpty(signedInfo))
            {
                if (status == HttpStatusCode.Unauthorized)
                {
                    ResetApiToken();
                    _logger.LogError("La App Store Server API rechazó la clave (401): revisa Store:AppStore:IssuerId, KeyId y PrivateKeyP8");
                }
                else
                {
                    _logger.LogWarning("La App Store Server API respondió HTTP {Status} para {TransactionId}", (int)status, transactionId);
                }
                throw StoreErrors.Unavailable();
            }

            var tx = _signed.VerifyTransaction(signedInfo);
            if (tx is null)
            {
                // Viene de Apple por TLS: si no verifica, es la raíz de confianza del servidor la que falla.
                _logger.LogError("La transacción {TransactionId} de Apple no pasó la verificación del JWS (¿raíz de Apple desactualizada?)",
                    transactionId);
                throw StoreErrors.Unavailable();
            }
            var expectedEnvironment = sandbox ? "Sandbox" : "Production";
            if (tx.BundleId != _opt.BundleId || tx.ProductId != productId || tx.TransactionId != transactionId
                || tx.Environment != expectedEnvironment)
            {
                _logger.LogWarning("La transacción {TransactionId} de Apple no coincide con el recibo ({ProductId}, {Environment})",
                    transactionId, tx.ProductId, tx.Environment);
                return false;
            }
            if (tx.RevocationDate is not null)
            {
                _logger.LogInformation("La transacción {TransactionId} de Apple está revocada (reembolsada)", transactionId);
                return false;
            }
            if (tx.Quantity > 1)
                _logger.LogWarning("Transacción {TransactionId} de {Quantity} unidades: se acredita una", transactionId, tx.Quantity);
            return true;
        }
        catch (Exception e) when (StoreErrors.IsTransient(e, ct))
        {
            _logger.LogWarning(e, "No se pudo verificar la transacción {TransactionId} con Apple", transactionId);
            throw StoreErrors.Unavailable();
        }
    }

    private async Task<(HttpStatusCode Status, string? SignedTransactionInfo)> GetTransactionAsync(
        string baseUrl, string transactionId, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}/inApps/v1/transactions/{Uri.EscapeDataString(transactionId)}");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ApiToken());
        using var resp = await _http.SendAsync(req, ct);
        if (resp.StatusCode != HttpStatusCode.OK)
            return (resp.StatusCode, null);
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        return (resp.StatusCode, StoreErrors.Str(doc.RootElement, "signedTransactionInfo"));
    }

    /// <summary>JWT ES256 de la App Store Server API (20 minutos; Apple admite hasta 60).</summary>
    internal string ApiToken()
    {
        lock (_gate)
        {
            if (_apiToken is not null && _apiTokenExpiresUtc > DateTime.UtcNow.AddMinutes(5))
                return _apiToken;
            var now = DateTimeOffset.UtcNow;
            var expires = now.AddMinutes(20);
            _apiToken = Jose.SignEs256(_key!, h =>
            {
                h.WriteString("kid", _opt.KeyId);
                h.WriteString("typ", "JWT");
            }, c =>
            {
                c.WriteString("iss", _opt.IssuerId);
                c.WriteNumber("iat", now.ToUnixTimeSeconds());
                c.WriteNumber("exp", expires.ToUnixTimeSeconds());
                c.WriteString("aud", "appstoreconnect-v1");
                c.WriteString("bid", _opt.BundleId);
            });
            _apiTokenExpiresUtc = expires.UtcDateTime;
            return _apiToken;
        }
    }

    private void ResetApiToken()
    {
        lock (_gate)
            _apiToken = null;
    }
}
