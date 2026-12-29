using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using BrainTrain.Domain;
using Microsoft.Extensions.Options;

namespace BrainTrain.Api.Services;

/// <summary>
/// What the store answers about a receipt. <paramref name="ToAcknowledge"/>: it also waits to hear that it was
/// delivered. <paramref name="IsTest"/>: a real purchase in everything, except that nobody paid for it.
/// </summary>
public readonly record struct PurchaseCheck(bool IsValid, bool ToAcknowledge = false, bool IsTest = false)
{
    public static readonly PurchaseCheck Invalid = new(false);
    public static readonly PurchaseCheck Valid = new(true);
    public static readonly PurchaseCheck ValidToAcknowledge = new(true, ToAcknowledge: true);
}

/// <summary>Checks the receipts of the app with the store that issued them. No purchase is credited without it.</summary>
public interface IPurchaseVerifier
{
    /// <summary>
    /// Throws <see cref="GameError"/> 503 store_&lt;platform&gt;_not_configured without credentials, 502
    /// store_unavailable if the store does not answer (the app sends it again: nothing is charged twice) and 402
    /// purchase_pending while the payment is not complete.
    /// </summary>
    Task<PurchaseCheck> VerifyAsync(StorePlatform platform, string productId, string transactionId, string receipt, CancellationToken ct);

    /// <summary>
    /// Tells the store that the purchase was delivered, so only once its credit is saved: what nobody acknowledges is
    /// refunded by Google after 3 days, and that refund is all that is left to a player who paid and got nothing.
    /// It never fails: the app consumes the purchase when it gets the answer, and that acknowledges it too.
    /// </summary>
    Task AcknowledgeAsync(StorePlatform platform, string productId, string transactionId, string receipt);
}

/// <summary>Picks the verifier of the platform. PayPal is credited by /paypal/capture, never with a receipt of the client.</summary>
public sealed class PurchaseVerifier(
    GooglePlayPurchaseVerifier googlePlay,
    AppStorePurchaseVerifier appStore,
    IOptions<StoreOptions> options,
    ILogger<PurchaseVerifier> logger) : IPurchaseVerifier
{
    public async Task<PurchaseCheck> VerifyAsync(
        StorePlatform platform, string productId, string transactionId, string receipt, CancellationToken ct)
    {
        switch (platform)
        {
            case StorePlatform.Test:
                return options.Value.AllowTestReceipts && receipt == "TEST-OK"
                    ? PurchaseCheck.Valid with { IsTest = true }
                    : PurchaseCheck.Invalid;
            case StorePlatform.GooglePlay:
                // Agreed with the app: TransactionId = orderId and Receipt = purchaseToken.
                return await googlePlay.VerifyAsync(productId, transactionId, receipt, ct);
            case StorePlatform.AppStore:
                // TransactionId = the transactionId of StoreKit. Apple is asked, so the client's JWS is not needed.
                return await appStore.VerifyAsync(productId, transactionId, ct);
            default:
                logger.LogWarning("Receipt of {Platform} refused: that platform is not redeemed with receipts", platform);
                return PurchaseCheck.Invalid;
        }
    }

    public Task AcknowledgeAsync(StorePlatform platform, string productId, string transactionId, string receipt) =>
        platform == StorePlatform.GooglePlay
            ? googlePlay.AcknowledgeAsync(productId, transactionId, receipt)
            : Task.CompletedTask;
}

/// <summary>Errores comunes de la verificación con las tiendas.</summary>
internal static class StoreErrors
{
    public static GameError Unavailable() => new(502, "store_unavailable",
        "No pudimos confirmar la compra con la tienda. Inténtalo de nuevo en unos minutos: no se cobra dos veces.");

    public static bool IsTransient(Exception e, CancellationToken ct) =>
        e is HttpRequestException or JsonException || (e is TaskCanceledException && !ct.IsCancellationRequested);
}

/// <summary>
/// Google Play Developer API (purchases.products): the service account gets an OAuth2 token (a JWT signed with
/// RS256, like the push of FCM) and asks
/// GET androidpublisher/v3/applications/{package}/purchases/products/{product}/tokens/{token}.
/// The purchase must be paid (purchaseState = 0) and be of the same product and orderId. While its
/// acknowledgementState is 0, Google waits for the POST of :acknowledge.
/// One unit per purchase: buying several at once must stay off in the Play Console.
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

    public async Task<PurchaseCheck> VerifyAsync(string productId, string orderId, string purchaseToken, CancellationToken ct)
    {
        if (!IsConfigured)
            throw new GameError(503, "store_googleplay_not_configured",
                "Las compras de Google Play no están configuradas en el servidor (Store__GooglePlay__ServiceAccountJson y Store__GooglePlay__PackageName).");

        // The purchaseToken of Play has about 200 characters.
        if (purchaseToken.Length > 1024)
            return PurchaseCheck.Invalid;

        try
        {
            using var resp = await SendAsync(HttpMethod.Get, PurchaseUrl(productId, purchaseToken), content: null, ct);
            if (resp.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone or HttpStatusCode.BadRequest)
            {
                _logger.LogInformation("Google Play does not know the purchase {OrderId} of {ProductId}: HTTP {Status}",
                    orderId, productId, (int)resp.StatusCode);
                return PurchaseCheck.Invalid;
            }
            if (!resp.IsSuccessStatusCode)
            {
                if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                    _logger.LogError("Google Play refused the service account (HTTP {Status}): check its permissions in the Play Console",
                        (int)resp.StatusCode);
                else
                    _logger.LogWarning("Google Play answered HTTP {Status} about the purchase {OrderId}", (int)resp.StatusCode, orderId);
                throw StoreErrors.Unavailable();
            }

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            var purchase = doc.RootElement;
            var state = JsonFields.Int(purchase, "purchaseState");
            if (state == 2)
                throw new GameError(402, "purchase_pending",
                    "El pago todavía está pendiente en Google Play: se acreditará cuando se complete.");
            if (state != 0)
            {
                _logger.LogInformation("The purchase {OrderId} of Google Play is not paid (purchaseState {State})", orderId, state);
                return PurchaseCheck.Invalid;
            }
            if (JsonFields.Str(purchase, "orderId") != orderId
                || JsonFields.Str(purchase, "productId") is { } pid && pid != productId)
            {
                _logger.LogWarning("The purchase of Google Play is not the one of the receipt ({OrderId}, {ProductId})", orderId, productId);
                return PurchaseCheck.Invalid;
            }
            if (JsonFields.Int(purchase, "quantity") is > 1)
                _logger.LogWarning("The purchase {OrderId} is of {Quantity} units and one is credited: turn off multi-quantity in the Play Console",
                    orderId, JsonFields.Int(purchase, "quantity"));
            return new PurchaseCheck(true,
                ToAcknowledge: JsonFields.Int(purchase, "acknowledgementState") == 0,
                IsTest: JsonFields.Int(purchase, "purchaseType") == 0); // a license tester; it is absent from what is paid
        }
        catch (Exception e) when (StoreErrors.IsTransient(e, ct))
        {
            _logger.LogWarning(e, "The purchase {OrderId} could not be checked with Google Play", orderId);
            throw StoreErrors.Unavailable();
        }
    }

    public async Task AcknowledgeAsync(string productId, string orderId, string purchaseToken)
    {
        try
        {
            using var resp = await SendAsync(HttpMethod.Post, PurchaseUrl(productId, purchaseToken) + ":acknowledge",
                () => new StringContent("{}", Encoding.UTF8, "application/json"), CancellationToken.None);
            if (!resp.IsSuccessStatusCode)
                _logger.LogWarning("Google Play did not take the acknowledgement of {OrderId}: HTTP {Status}", orderId, (int)resp.StatusCode);
        }
        catch (Exception e) when (StoreErrors.IsTransient(e, CancellationToken.None))
        {
            _logger.LogWarning(e, "The purchase {OrderId} could not be acknowledged to Google Play", orderId);
        }
    }

    private string PurchaseUrl(string productId, string purchaseToken) =>
        $"{ApiBase}/{Uri.EscapeDataString(_opt.PackageName)}/purchases/products/{Uri.EscapeDataString(productId)}"
        + $"/tokens/{Uri.EscapeDataString(purchaseToken)}";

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

    public async Task<PurchaseCheck> VerifyAsync(string productId, string transactionId, CancellationToken ct)
    {
        if (!IsConfigured)
            throw new GameError(503, "store_appstore_not_configured",
                "Las compras del App Store no están configuradas en el servidor (Store__AppStore__IssuerId, KeyId, PrivateKeyP8 y BundleId).");
        // Los id de transacción de StoreKit son numéricos; nada que pueda torcer la ruta de la API.
        if (transactionId.Length > 64 || !transactionId.All(char.IsAsciiLetterOrDigit))
            return PurchaseCheck.Invalid;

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
                return PurchaseCheck.Invalid;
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
                return PurchaseCheck.Invalid;
            }
            if (tx.RevocationDate is not null)
            {
                _logger.LogInformation("La transacción {TransactionId} de Apple está revocada (reembolsada)", transactionId);
                return PurchaseCheck.Invalid;
            }
            if (tx.Quantity > 1)
                _logger.LogWarning("Transacción {TransactionId} de {Quantity} unidades: se acredita una", transactionId, tx.Quantity);
            return PurchaseCheck.Valid with { IsTest = sandbox };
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
        return (resp.StatusCode, JsonFields.Str(doc.RootElement, "signedTransactionInfo"));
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
