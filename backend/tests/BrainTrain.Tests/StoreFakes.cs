using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using BrainTrain.Api.Services;
using Microsoft.Extensions.DependencyInjection;

namespace BrainTrain.Tests;

/// <summary>Base64url y JWT de las pruebas (lo que harían Google y Apple del otro lado).</summary>
public static class TestJose
{
    public static string B64Url(byte[] data) => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static byte[] FromB64Url(string value)
    {
        var s = value.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '='));
    }

    /// <summary>Encabezado y contenido de un JWT, verificando su firma con <paramref name="verify"/>; null si no verifica.</summary>
    public static (JsonElement Header, JsonElement Payload)? Read(string jwt, Func<byte[], byte[], bool> verify)
    {
        var parts = jwt.Split('.');
        if (parts.Length != 3 || !verify(Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]), FromB64Url(parts[2])))
            return null;
        return (JsonDocument.Parse(FromB64Url(parts[0])).RootElement.Clone(),
            JsonDocument.Parse(FromB64Url(parts[1])).RootElement.Clone());
    }

    public static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}

/// <summary>
/// PKI de Apple simulada: raíz → intermedio (OID WWDR) → hoja (OID de StoreKit), generada en la
/// prueba. Firma JWS como Apple: ES256 con la hoja y x5c = [hoja, intermedio, raíz].
/// </summary>
public sealed class AppleTestPki : IDisposable
{
    public const string Bundle = "com.sgrysoft.braintrain";

    private readonly ECDsa _leafKey;

    public X509Certificate2 Root { get; }
    public X509Certificate2 Intermediate { get; }
    public X509Certificate2 Leaf { get; }

    public AppleTestPki(bool leafMarker = true, bool intermediateMarker = true,
        DateTimeOffset? leafNotBefore = null, DateTimeOffset? leafNotAfter = null, string name = "Prueba")
    {
        var now = DateTimeOffset.UtcNow;
        using var rootKey = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        var rootReq = new CertificateRequest($"CN={name} Apple Root CA - G3, O=BrainTrain Pruebas", rootKey, HashAlgorithmName.SHA384);
        rootReq.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        rootReq.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        rootReq.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(rootReq.PublicKey, false));
        Root = rootReq.CreateSelfSigned(now.AddDays(-30), now.AddYears(5));

        using var interKey = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        var interReq = new CertificateRequest($"CN={name} Apple WWDR CA G6, O=BrainTrain Pruebas", interKey, HashAlgorithmName.SHA384);
        interReq.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
        interReq.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        interReq.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(interReq.PublicKey, false));
        interReq.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(Root, true, false));
        if (intermediateMarker)
            interReq.CertificateExtensions.Add(new X509Extension(AppleSignedDataVerifier.IntermediateMarkerOid, [0x05, 0x00], false));
        using var interPublic = interReq.Create(Root, now.AddDays(-20), now.AddYears(4), [1, 2, 3, 4]);
        Intermediate = interPublic.CopyWithPrivateKey(interKey);

        _leafKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var leafReq = new CertificateRequest($"CN={name} Prod ECC Mac App Store and iTunes Store Receipt Signing", _leafKey, HashAlgorithmName.SHA256);
        leafReq.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
        leafReq.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        leafReq.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(Intermediate, true, false));
        if (leafMarker)
            leafReq.CertificateExtensions.Add(new X509Extension(AppleSignedDataVerifier.LeafMarkerOid, [0x05, 0x00], false));
        Leaf = leafReq.Create(Intermediate, leafNotBefore ?? now.AddDays(-10), leafNotAfter ?? now.AddYears(2), [5, 6, 7, 8]);
    }

    public AppleRootCertificates Trust => new([Root]);

    public static string Base64(X509Certificate2 cert) => Convert.ToBase64String(cert.RawData);

    /// <summary>JWS compacto como los de Apple. Se puede torcer el alg, la cadena x5c o la clave que firma.</summary>
    public string Sign(string payloadJson, string alg = "ES256", string[]? x5c = null, ECDsa? key = null)
    {
        var header = JsonSerializer.Serialize(new { alg, x5c = x5c ?? [Base64(Leaf), Base64(Intermediate), Base64(Root)] });
        var signingInput = TestJose.B64Url(Encoding.UTF8.GetBytes(header)) + "." + TestJose.B64Url(Encoding.UTF8.GetBytes(payloadJson));
        var signature = (key ?? _leafKey).SignData(Encoding.ASCII.GetBytes(signingInput), HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return signingInput + "." + TestJose.B64Url(signature);
    }

    /// <summary>JWSTransactionDecodedPayload de un consumible.</summary>
    public static string TransactionJson(string transactionId, string productId, string environment = "Production",
        string bundleId = Bundle, long? revocationDate = null, DateTimeOffset? signedAt = null)
    {
        var signed = (signedAt ?? DateTimeOffset.UtcNow).ToUnixTimeMilliseconds();
        var payload = new Dictionary<string, object?>
        {
            ["transactionId"] = transactionId,
            ["originalTransactionId"] = transactionId,
            ["bundleId"] = bundleId,
            ["productId"] = productId,
            ["purchaseDate"] = signed - 5_000,
            ["originalPurchaseDate"] = signed - 5_000,
            ["quantity"] = 1,
            ["type"] = "Consumable",
            ["inAppOwnershipType"] = "PURCHASED",
            ["signedDate"] = signed,
            ["environment"] = environment,
            ["transactionReason"] = "PURCHASE",
            ["storefront"] = "USA",
            ["price"] = 1990,
            ["currency"] = "USD"
        };
        if (revocationDate is not null)
        {
            payload["revocationDate"] = revocationDate;
            payload["revocationReason"] = 0;
        }
        return JsonSerializer.Serialize(payload);
    }

    /// <summary>responseBodyV2DecodedPayload de una notificación del App Store.</summary>
    public static string NotificationJson(string type, string? signedTransactionInfo, string bundleId = Bundle,
        string environment = "Production", string? subtype = null)
    {
        var data = new Dictionary<string, object?>
        {
            ["appAppleId"] = 1234567890,
            ["bundleId"] = bundleId,
            ["bundleVersion"] = "1.0",
            ["environment"] = environment
        };
        if (signedTransactionInfo is not null)
            data["signedTransactionInfo"] = signedTransactionInfo;
        var payload = new Dictionary<string, object?>
        {
            ["notificationType"] = type,
            ["notificationUUID"] = Guid.NewGuid().ToString(),
            ["data"] = data,
            ["version"] = "2.0",
            ["signedDate"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
        };
        if (subtype is not null)
            payload["subtype"] = subtype;
        return JsonSerializer.Serialize(payload);
    }

    public void Dispose()
    {
        _leafKey.Dispose();
        Leaf.Dispose();
        Intermediate.Dispose();
        Root.Dispose();
    }
}

/// <summary>Cuenta de servicio de Google generada en la prueba (clave RSA propia).</summary>
public sealed class GoogleTestAccount : IDisposable
{
    public RSA Key { get; } = RSA.Create(2048);
    public string ClientEmail { get; } = "play-verifier@braintrain-test.iam.gserviceaccount.com";

    public string Json => JsonSerializer.Serialize(new
    {
        type = "service_account",
        project_id = "braintrain-test",
        private_key_id = "k1",
        private_key = Key.ExportPkcs8PrivateKeyPem(),
        client_email = ClientEmail,
        token_uri = GoogleServiceAccount.DefaultTokenUri
    });

    /// <summary>¿Es un JWT RS256 de esta cuenta para el alcance pedido?</summary>
    public bool IsValidAssertion(string jwt, string scope)
    {
        var read = TestJose.Read(jwt, (data, sig) => Key.VerifyData(data, sig, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        if (read is not { } jwtParts)
            return false;
        var (header, payload) = jwtParts;
        return header.GetProperty("alg").GetString() == "RS256"
               && payload.GetProperty("iss").GetString() == ClientEmail
               && payload.GetProperty("scope").GetString() == scope
               && payload.GetProperty("aud").GetString() == GoogleServiceAccount.DefaultTokenUri
               && payload.GetProperty("exp").GetInt64() > DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    }

    public void Dispose() => Key.Dispose();
}

/// <summary>
/// Google simulado: el servidor de tokens OAuth2 (valida el JWT de la cuenta de servicio) y la
/// Google Play Developer API (purchases.products get y :acknowledge).
/// </summary>
public sealed class FakeGooglePlayApi(GoogleTestAccount account, string scope, string packageName) : HttpMessageHandler
{
    public sealed class Purchase
    {
        public required string ProductId { get; init; }
        public string? OrderId { get; init; }
        public int PurchaseState { get; init; }
        public int AcknowledgementState { get; set; }

        /// <summary>Google only sends it for what was not bought the usual way: 0, a license tester; 1, a promotion code.</summary>
        public int? PurchaseType { get; init; }
        public int Quantity { get; init; } = 1;
        public int Acknowledgements { get; set; }
    }

    private readonly ConcurrentDictionary<string, Purchase> _purchases = new();
    private readonly ConcurrentQueue<string> _calls = new();
    private int _tokens;
    private volatile string? _validToken;

    /// <summary>Respuesta forzada de la API (no del servidor de tokens).</summary>
    public HttpStatusCode? FailWith { get; set; }

    /// <summary>The same, only for :acknowledge.</summary>
    public HttpStatusCode? FailAcknowledgementsWith { get; set; }

    /// <summary>La API rechaza el próximo token (como un token vencido): el cliente debe pedir otro.</summary>
    public bool RejectCurrentTokenOnce { get; set; }

    /// <summary>Simula un corte de red en la API.</summary>
    public bool Offline { get; set; }

    public int TokenRequests => _tokens;
    public IReadOnlyList<string> Calls => _calls.ToList();

    public Purchase Add(string token, string productId, string? orderId, int purchaseState = 0, int acknowledgementState = 0,
        int? purchaseType = null)
    {
        var purchase = new Purchase
        {
            ProductId = productId, OrderId = orderId, PurchaseState = purchaseState, AcknowledgementState = acknowledgementState,
            PurchaseType = purchaseType
        };
        _purchases[token] = purchase;
        return purchase;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var uri = request.RequestUri!;
        if (uri.AbsoluteUri == GoogleServiceAccount.DefaultTokenUri)
        {
            var form = await request.Content!.ReadAsStringAsync(ct);
            var fields = form.Split('&').Select(p => p.Split('=', 2))
                .ToDictionary(kv => Uri.UnescapeDataString(kv[0]), kv => Uri.UnescapeDataString(kv[1].Replace('+', ' ')));
            if (fields.GetValueOrDefault("grant_type") != "urn:ietf:params:oauth:grant-type:jwt-bearer"
                || !account.IsValidAssertion(fields.GetValueOrDefault("assertion") ?? "", scope))
                return TestJose.Json(HttpStatusCode.BadRequest, """{ "error": "invalid_grant" }""");
            var token = $"goog-access-{Interlocked.Increment(ref _tokens)}";
            _validToken = token;
            return TestJose.Json(HttpStatusCode.OK, $$"""{ "access_token": "{{token}}", "expires_in": 3599, "token_type": "Bearer" }""");
        }

        _calls.Enqueue($"{request.Method} {uri.AbsolutePath}");
        if (Offline)
            throw new HttpRequestException("sin red (simulado)");
        var bearer = request.Headers.Authorization;
        if (bearer?.Scheme != "Bearer" || bearer.Parameter != _validToken || RejectCurrentTokenOnce)
        {
            RejectCurrentTokenOnce = false;
            _validToken = null;
            return TestJose.Json(HttpStatusCode.Unauthorized, """{ "error": { "code": 401, "status": "UNAUTHENTICATED" } }""");
        }
        if (FailWith is { } status)
            return TestJose.Json(status, """{ "error": { "code": 500 } }""");

        // /androidpublisher/v3/applications/{pkg}/purchases/products/{product}/tokens/{token}[:acknowledge]
        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.UnescapeDataString).ToArray();
        if (uri.Host != "androidpublisher.googleapis.com" || segments.Length != 9 || segments[3] != packageName
            || segments[4] != "purchases" || segments[5] != "products" || segments[7] != "tokens")
            return TestJose.Json(HttpStatusCode.NotFound, """{ "error": { "code": 404 } }""");

        var tokenSegment = segments[8];
        var acknowledge = tokenSegment.EndsWith(":acknowledge", StringComparison.Ordinal);
        var purchaseToken = acknowledge ? tokenSegment[..^":acknowledge".Length] : tokenSegment;
        if (!_purchases.TryGetValue(purchaseToken, out var purchase) || purchase.ProductId != segments[6])
            return TestJose.Json(HttpStatusCode.NotFound, """{ "error": { "code": 404, "message": "The purchase token was not found." } }""");

        if (acknowledge)
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            if (FailAcknowledgementsWith is { } refusal)
                return TestJose.Json(refusal, "{}");
            purchase.Acknowledgements++;
            purchase.AcknowledgementState = 1;
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }

        Assert.Equal(HttpMethod.Get, request.Method);
        var body = new Dictionary<string, object?>
        {
            ["kind"] = "androidpublisher#productPurchase",
            ["purchaseTimeMillis"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(),
            ["purchaseState"] = purchase.PurchaseState,
            ["consumptionState"] = 0,
            ["developerPayload"] = "",
            ["acknowledgementState"] = purchase.AcknowledgementState,
            ["quantity"] = purchase.Quantity,
            ["regionCode"] = "US"
        };
        if (purchase.OrderId is not null)
            body["orderId"] = purchase.OrderId;
        if (purchase.PurchaseType is not null)
            body["purchaseType"] = purchase.PurchaseType;
        return TestJose.Json(HttpStatusCode.OK, JsonSerializer.Serialize(body));
    }
}

/// <summary>
/// App Store Server API simulada (producción y sandbox): valida el JWT ES256 de la clave de App
/// Store Connect y devuelve el signedTransactionInfo firmado por <see cref="AppleTestPki"/>.
/// </summary>
public sealed class FakeAppStoreApi(AppleTestPki pki, ECDsa apiKey, string issuerId, string keyId, string bundleId) : HttpMessageHandler
{
    private readonly ConcurrentDictionary<(string Environment, string TransactionId), string> _transactions = new();
    private readonly ConcurrentQueue<string> _calls = new();

    public HttpStatusCode? FailWith { get; set; }
    public IReadOnlyList<string> Calls => _calls.ToList();

    /// <summary>Registra una transacción; devuelve su signedTransactionInfo.</summary>
    public string Add(string transactionId, string productId, string environment = "Production",
        long? revocationDate = null, string? bundle = null)
    {
        var jws = pki.Sign(AppleTestPki.TransactionJson(transactionId, productId, environment, bundle ?? bundleId, revocationDate));
        _transactions[(environment, transactionId)] = jws;
        return jws;
    }

    /// <summary>Respuesta cruda (por ejemplo, un JWS firmado por otra PKI).</summary>
    public void AddRaw(string transactionId, string signedTransactionInfo, string environment = "Production") =>
        _transactions[(environment, transactionId)] = signedTransactionInfo;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var uri = request.RequestUri!;
        var environment = uri.Host switch
        {
            "api.storekit.itunes.apple.com" => "Production",
            "api.storekit-sandbox.itunes.apple.com" => "Sandbox",
            _ => null
        };
        _calls.Enqueue($"{environment} {request.Method} {uri.AbsolutePath}");
        if (environment is null)
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        if (!IsValidApiToken(request.Headers.Authorization))
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));
        if (FailWith is { } status)
            return Task.FromResult(TestJose.Json(status, """{ "errorCode": 5000000, "errorMessage": "An unknown error occurred." }"""));

        const string prefix = "/inApps/v1/transactions/";
        if (request.Method != HttpMethod.Get || !uri.AbsolutePath.StartsWith(prefix, StringComparison.Ordinal)
            || !_transactions.TryGetValue((environment, Uri.UnescapeDataString(uri.AbsolutePath[prefix.Length..])), out var jws))
            return Task.FromResult(TestJose.Json(HttpStatusCode.NotFound,
                """{ "errorCode": 4040010, "errorMessage": "Transaction id not found." }"""));
        return Task.FromResult(TestJose.Json(HttpStatusCode.OK, JsonSerializer.Serialize(new { signedTransactionInfo = jws })));
    }

    private bool IsValidApiToken(System.Net.Http.Headers.AuthenticationHeaderValue? auth)
    {
        if (auth?.Scheme != "Bearer" || auth.Parameter is null)
            return false;
        var read = TestJose.Read(auth.Parameter, (data, sig) =>
            apiKey.VerifyData(data, sig, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        if (read is not { } jwt)
            return false;
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        return jwt.Header.GetProperty("alg").GetString() == "ES256"
               && jwt.Header.GetProperty("kid").GetString() == keyId
               && jwt.Payload.GetProperty("iss").GetString() == issuerId
               && jwt.Payload.GetProperty("aud").GetString() == "appstoreconnect-v1"
               && jwt.Payload.GetProperty("bid").GetString() == bundleId
               && jwt.Payload.GetProperty("exp").GetInt64() > now
               && jwt.Payload.GetProperty("exp").GetInt64() - jwt.Payload.GetProperty("iat").GetInt64() <= 3600;
    }
}

/// <summary>
/// API con Google Play y el App Store configurados contra los simuladores de arriba (cuenta de
/// servicio, clave .p8 y PKI de Apple generadas en la prueba; la raíz de confianza se inyecta).
/// </summary>
public class StoreApiFactory : ApiFactory
{
    /// <summary>El mismo id para el paquete Android y el bundle iOS, como en la app.</summary>
    public const string AppId = AppleTestPki.Bundle;
    public const string RtdnToken = "rtdn-secreto-de-prueba-0123456789";
    public const string AppleIssuer = "57246542-96fe-1a63-e053-0824d011072a";
    public const string AppleKeyId = "2X9R4HXF34";

    public GoogleTestAccount GoogleAccount { get; } = new();
    public AppleTestPki ApplePki { get; } = new();
    public ECDsa AppleApiKey { get; } = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    public FakeGooglePlayApi Google { get; }
    public FakeAppStoreApi Apple { get; }

    public StoreApiFactory()
    {
        Google = new FakeGooglePlayApi(GoogleAccount, GooglePlayPurchaseVerifier.Scope, AppId);
        Apple = new FakeAppStoreApi(ApplePki, AppleApiKey, AppleIssuer, AppleKeyId, AppId);
    }

    protected override Dictionary<string, string?> ExtraSettings => new()
    {
        ["Store:GooglePlay:ServiceAccountJson"] = GoogleAccount.Json,
        ["Store:GooglePlay:PackageName"] = AppId,
        ["Store:GooglePlay:RtdnToken"] = RtdnToken,
        ["Store:AppStore:IssuerId"] = AppleIssuer,
        ["Store:AppStore:KeyId"] = AppleKeyId,
        ["Store:AppStore:PrivateKeyP8"] = AppleApiKey.ExportPkcs8PrivateKeyPem(),
        ["Store:AppStore:BundleId"] = AppId,
        ["Store:AppStore:Environment"] = "Production"
    };

    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureServices(s =>
        {
            s.AddSingleton(ApplePki.Trust);
            s.AddHttpClient<GooglePlayPurchaseVerifier>().ConfigurePrimaryHttpMessageHandler(() => Google);
            s.AddHttpClient<AppStorePurchaseVerifier>().ConfigurePrimaryHttpMessageHandler(() => Apple);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing)
            return;
        GoogleAccount.Dispose();
        ApplePki.Dispose();
        AppleApiKey.Dispose();
    }
}
