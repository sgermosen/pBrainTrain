using System.Net;
using System.Security.Cryptography;
using BrainTrain.Api;
using BrainTrain.Api.Services;
using BrainTrain.Domain;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace BrainTrain.Tests;

/// <summary>C2: verificación de los JWS de Apple (cadena x5c hasta la raíz de confianza y firma ES256).</summary>
public sealed class AppleSignedDataTests : IDisposable
{
    private readonly AppleTestPki _pki = new();

    private AppleSignedDataVerifier Verifier(AppleRootCertificates? trust = null) =>
        new(trust ?? _pki.Trust, NullLogger<AppleSignedDataVerifier>.Instance);

    public void Dispose() => _pki.Dispose();

    [Fact]
    public void RaizIncluida_EsLaAppleRootCaG3()
    {
        var root = Assert.Single(AppleRootCertificates.AppleRootCaG3().Roots);
        Assert.Equal("Apple Root CA - G3", root.GetNameInfo(System.Security.Cryptography.X509Certificates.X509NameType.SimpleName, false));
        Assert.Equal(root.Subject, root.Issuer); // autofirmada
        Assert.Equal("63343ABFB89A6A03EBB57E9B3F5FA7BE7C4F5C756F3017B3A8C488C3653E9179",
            root.GetCertHashString(HashAlgorithmName.SHA256));
    }

    [Fact]
    public void TransaccionFirmadaPorApple_SeLee()
    {
        var jws = _pki.Sign(AppleTestPki.TransactionJson("2000000123456789", "braintrain.coins.pack300"));
        var tx = Verifier().VerifyTransaction(jws);

        Assert.NotNull(tx);
        Assert.Equal("2000000123456789", tx.TransactionId);
        Assert.Equal("braintrain.coins.pack300", tx.ProductId);
        Assert.Equal(AppleTestPki.Bundle, tx.BundleId);
        Assert.Equal("Production", tx.Environment);
        Assert.Null(tx.RevocationDate);
    }

    [Fact]
    public void TransaccionRevocada_TraeLaFecha()
    {
        var revoked = DateTimeOffset.UtcNow.AddMinutes(-5).ToUnixTimeMilliseconds();
        var tx = Verifier().VerifyTransaction(_pki.Sign(AppleTestPki.TransactionJson("1", "p", revocationDate: revoked)));
        Assert.Equal(revoked, tx?.RevocationDate?.ToUnixTimeMilliseconds());
    }

    [Fact]
    public void ContenidoAlterado_SeRechaza()
    {
        var parts = _pki.Sign(AppleTestPki.TransactionJson("1", "braintrain.coins.pack300")).Split('.');
        var forged = TestJose.B64Url(System.Text.Encoding.UTF8.GetBytes(AppleTestPki.TransactionJson("1", "braintrain.coins.pack1000")));
        Assert.Null(Verifier().Verify($"{parts[0]}.{forged}.{parts[2]}"));
    }

    [Fact]
    public void CadenaDeOtraRaiz_SeRechaza()
    {
        using var other = new AppleTestPki(name: "Impostor");
        var jws = other.Sign(AppleTestPki.TransactionJson("1", "p"));
        Assert.Null(Verifier().Verify(jws));
        Assert.NotNull(Verifier(other.Trust).Verify(jws)); // con su propia raíz sí verifica
    }

    [Fact]
    public void RaizPresentadaEnElJws_NoCuenta()
    {
        using var other = new AppleTestPki(name: "Impostor");
        // Hoja e intermedio ajenos, con NUESTRA raíz al final del x5c: igual se rechaza.
        var jws = other.Sign(AppleTestPki.TransactionJson("1", "p"),
            x5c: [AppleTestPki.Base64(other.Leaf), AppleTestPki.Base64(other.Intermediate), AppleTestPki.Base64(_pki.Root)]);
        Assert.Null(Verifier().Verify(jws));
    }

    [Fact]
    public void FirmadoConOtraClave_SeRechaza()
    {
        using var otherKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Assert.Null(Verifier().Verify(_pki.Sign(AppleTestPki.TransactionJson("1", "p"), key: otherKey)));
    }

    [Fact]
    public void HojaSinOidDeStoreKit_SeRechaza()
    {
        using var pki = new AppleTestPki(leafMarker: false);
        Assert.Null(Verifier(pki.Trust).Verify(pki.Sign(AppleTestPki.TransactionJson("1", "p"))));
    }

    [Fact]
    public void IntermedioSinOidDeApple_SeRechaza()
    {
        using var pki = new AppleTestPki(intermediateMarker: false);
        Assert.Null(Verifier(pki.Trust).Verify(pki.Sign(AppleTestPki.TransactionJson("1", "p"))));
    }

    [Theory]
    [InlineData("ES384")]
    [InlineData("HS256")]
    [InlineData("none")]
    public void AlgDistintoDeEs256_SeRechaza(string alg)
    {
        Assert.Null(Verifier().Verify(_pki.Sign(AppleTestPki.TransactionJson("1", "p"), alg: alg)));
    }

    [Fact]
    public void CadenaIncompleta_SeRechaza()
    {
        var jws = _pki.Sign(AppleTestPki.TransactionJson("1", "p"),
            x5c: [AppleTestPki.Base64(_pki.Leaf), AppleTestPki.Base64(_pki.Intermediate)]);
        Assert.Null(Verifier().Verify(jws));
    }

    [Fact]
    public void HojaVencidaAlFirmar_SeRechaza()
    {
        var now = DateTimeOffset.UtcNow;
        using var pki = new AppleTestPki(leafNotBefore: now.AddDays(-9), leafNotAfter: now.AddDays(-2));
        Assert.Null(Verifier(pki.Trust).Verify(pki.Sign(AppleTestPki.TransactionJson("1", "p"))));
        // Firmado cuando la hoja estaba vigente (signedDate): verifica, como en la librería de Apple.
        Assert.NotNull(Verifier(pki.Trust).Verify(pki.Sign(AppleTestPki.TransactionJson("1", "p", signedAt: now.AddDays(-5)))));
    }

    [Theory]
    [InlineData("")]
    [InlineData("no-es-un-jws")]
    [InlineData("a.b")]
    [InlineData("a.b.c")]
    public void Basura_SeRechaza(string jws) => Assert.Null(Verifier().Verify(jws));

    [Fact]
    public void Notificacion_SeLeeConSuTransaccion()
    {
        var tx = _pki.Sign(AppleTestPki.TransactionJson("77", "braintrain.lives.pack15"));
        var notification = Verifier().VerifyNotification(_pki.Sign(AppleTestPki.NotificationJson("REFUND", tx)));

        Assert.NotNull(notification);
        Assert.Equal("REFUND", notification.NotificationType);
        Assert.Equal(AppleTestPki.Bundle, notification.BundleId);
        Assert.Equal(tx, notification.SignedTransactionInfo);
    }
}

/// <summary>C2: Google Play Developer API (purchases.products) con la cuenta de servicio.</summary>
public sealed class GooglePlayVerifierTests : IDisposable
{
    private const string Package = "com.sgrysoft.braintrain";
    private const string Product = "braintrain.coins.pack300";
    private readonly GoogleTestAccount _account = new();
    private readonly FakeGooglePlayApi _api;

    public GooglePlayVerifierTests() => _api = new FakeGooglePlayApi(_account, GooglePlayPurchaseVerifier.Scope, Package);

    public void Dispose() => _account.Dispose();

    private GooglePlayPurchaseVerifier Create(string? serviceAccountJson = null, string package = Package) => new(
        new HttpClient(_api),
        Options.Create(new StoreOptions
        {
            GooglePlay = new GooglePlayStoreOptions { ServiceAccountJson = serviceAccountJson ?? _account.Json, PackageName = package }
        }),
        NullLogger<GooglePlayPurchaseVerifier>.Instance);

    [Fact]
    public async Task APaidPurchase_IsValid_AndIsAcknowledgedApart()
    {
        var purchase = _api.Add("token-1", Product, "GPA.1111-2222-3333-44444");
        var verifier = Create();

        Assert.Equal(PurchaseCheck.ValidToAcknowledge,
            await verifier.VerifyAsync(Product, "GPA.1111-2222-3333-44444", "token-1", default));
        Assert.Equal(0, purchase.Acknowledgements);

        await verifier.AcknowledgeAsync(Product, "GPA.1111-2222-3333-44444", "token-1");
        Assert.Equal(1, purchase.Acknowledgements);
        Assert.Equal(new[]
            {
                $"GET /androidpublisher/v3/applications/{Package}/purchases/products/{Product}/tokens/token-1",
                $"POST /androidpublisher/v3/applications/{Package}/purchases/products/{Product}/tokens/token-1:acknowledge"
            },
            _api.Calls);
    }

    /// <summary>Google says it of the purchases that were not made the usual way: 0, a license tester; 1, a promotion code.</summary>
    [Theory]
    [InlineData(null, false)]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public async Task OnlyThePurchaseOfALicenseTester_IsATest(int? purchaseType, bool isTest)
    {
        _api.Add("token-8", Product, "GPA.8", acknowledgementState: 1, purchaseType: purchaseType);
        Assert.Equal(PurchaseCheck.Valid with { IsTest = isTest }, await Create().VerifyAsync(Product, "GPA.8", "token-8", default));
    }

    [Fact]
    public async Task APurchaseAlreadyAcknowledged_NeedsNothingElse_AndTheTokenIsUsedAgain()
    {
        _api.Add("token-2", Product, "GPA.2", acknowledgementState: 1);
        var verifier = Create();

        Assert.Equal(PurchaseCheck.Valid, await verifier.VerifyAsync(Product, "GPA.2", "token-2", default));
        Assert.Equal(PurchaseCheck.Valid, await verifier.VerifyAsync(Product, "GPA.2", "token-2", default));
        Assert.Equal(1, _api.TokenRequests); // one OAuth2 token for both
    }

    [Fact]
    public async Task AnAcknowledgementThatFails_IsNotAnError()
    {
        var purchase = _api.Add("token-10", Product, "GPA.10");
        var verifier = Create();

        _api.FailAcknowledgementsWith = HttpStatusCode.InternalServerError;
        await verifier.AcknowledgeAsync(Product, "GPA.10", "token-10");
        _api.Offline = true;
        await verifier.AcknowledgeAsync(Product, "GPA.10", "token-10");
        Assert.Equal(0, purchase.Acknowledgements);
    }

    [Fact]
    public async Task TokenVencido_SePideOtroYSeReintenta()
    {
        _api.Add("token-3", Product, "GPA.3", acknowledgementState: 1);
        var verifier = Create();
        Assert.Equal(PurchaseCheck.Valid, await verifier.VerifyAsync(Product, "GPA.3", "token-3", default));

        _api.RejectCurrentTokenOnce = true;
        Assert.Equal(PurchaseCheck.Valid, await verifier.VerifyAsync(Product, "GPA.3", "token-3", default));
        Assert.Equal(2, _api.TokenRequests);
    }

    [Fact]
    public async Task PagoPendiente_402PurchasePending()
    {
        _api.Add("token-4", Product, "GPA.4", purchaseState: 2);
        var e = await Assert.ThrowsAsync<GameError>(() => Create().VerifyAsync(Product, "GPA.4", "token-4", default));
        Assert.Equal((402, "purchase_pending"), (e.Status, e.Code));
    }

    [Theory]
    [InlineData(1, "GPA.5", "GPA.5")]       // cancelada
    [InlineData(0, "GPA.5", "GPA.OTRA")]    // el orderId del recibo no es el de la compra
    [InlineData(0, null, "GPA.5")]          // compra sin orderId
    public async Task CompraQueNoCoincideONoEstaPagada_EsInvalida(int state, string? realOrder, string sentOrder)
    {
        var purchase = _api.Add("token-5", Product, realOrder, purchaseState: state);
        Assert.Equal(PurchaseCheck.Invalid, await Create().VerifyAsync(Product, sentOrder, "token-5", default));
        Assert.Equal(0, purchase.Acknowledgements);
    }

    [Fact]
    public async Task TokenDeOtroProducto_EsInvalido()
    {
        _api.Add("token-6", "braintrain.lives.refill", "GPA.6");
        Assert.Equal(PurchaseCheck.Invalid, await Create().VerifyAsync(Product, "GPA.6", "token-6", default));
    }

    [Fact]
    public async Task TokenDesconocido_EsInvalido() =>
        Assert.Equal(PurchaseCheck.Invalid, await Create().VerifyAsync(Product, "GPA.7", "no-existe", default));

    [Fact]
    public async Task TokenDesmedido_EsInvalidoSinLlamarAGoogle()
    {
        Assert.Equal(PurchaseCheck.Invalid, await Create().VerifyAsync(Product, "GPA.7", new string('a', 2000), default));
        Assert.Empty(_api.Calls);
    }

    [Fact]
    public async Task ErrorDeGoogle_502StoreUnavailable()
    {
        _api.Add("token-8", Product, "GPA.8");
        _api.FailWith = HttpStatusCode.InternalServerError;
        var e = await Assert.ThrowsAsync<GameError>(() => Create().VerifyAsync(Product, "GPA.8", "token-8", default));
        Assert.Equal((502, "store_unavailable"), (e.Status, e.Code));
    }

    [Fact]
    public async Task SinRed_502StoreUnavailable()
    {
        _api.Offline = true;
        var e = await Assert.ThrowsAsync<GameError>(() => Create().VerifyAsync(Product, "GPA.9", "token-9", default));
        Assert.Equal((502, "store_unavailable"), (e.Status, e.Code));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ \"client_email\": \"x@y\", \"private_key\": \"no es una clave\" }")]
    [InlineData("no es json")]
    public async Task SinCuentaDeServicioValida_503NotConfigured(string json)
    {
        var verifier = Create(json);
        Assert.False(verifier.IsConfigured);
        var e = await Assert.ThrowsAsync<GameError>(() => verifier.VerifyAsync(Product, "GPA.1", "t", default));
        Assert.Equal((503, "store_googleplay_not_configured"), (e.Status, e.Code));
    }

    [Fact]
    public void SinPaquete_NoQuedaConfigurado() => Assert.False(Create(package: "").IsConfigured);
}

/// <summary>C2: App Store Server API (GET /inApps/v1/transactions/{id}) y verificación del JWS.</summary>
public sealed class AppStoreVerifierTests : IDisposable
{
    private const string Issuer = "57246542-96fe-1a63-e053-0824d011072a";
    private const string KeyId = "2X9R4HXF34";
    private const string Product = "braintrain.premium.month";
    private readonly AppleTestPki _pki = new();
    private readonly ECDsa _apiKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly FakeAppStoreApi _api;

    public AppStoreVerifierTests() => _api = new FakeAppStoreApi(_pki, _apiKey, Issuer, KeyId, AppleTestPki.Bundle);

    public void Dispose()
    {
        _pki.Dispose();
        _apiKey.Dispose();
    }

    private AppStorePurchaseVerifier Create(string environment = "Production", string? privateKey = null,
        AppleRootCertificates? trust = null) => new(
        new HttpClient(_api),
        Options.Create(new StoreOptions
        {
            AppStore = new AppStoreOptions
            {
                IssuerId = Issuer, KeyId = KeyId, BundleId = AppleTestPki.Bundle, Environment = environment,
                PrivateKeyP8 = privateKey ?? _apiKey.ExportPkcs8PrivateKeyPem()
            }
        }),
        new AppleSignedDataVerifier(trust ?? _pki.Trust, NullLogger<AppleSignedDataVerifier>.Instance),
        NullLogger<AppStorePurchaseVerifier>.Instance);

    [Fact]
    public async Task TransaccionDeProduccion_SeVerifica()
    {
        _api.Add("2000000000000001", Product);
        Assert.Equal(PurchaseCheck.Valid, await Create().VerifyAsync(Product, "2000000000000001", default));
        Assert.Equal(new[] { "Production GET /inApps/v1/transactions/2000000000000001" }, _api.Calls);
    }

    [Fact]
    public async Task ClaveP8ConSaltosEscritosComoTexto_Funciona()
    {
        _api.Add("2000000000000002", Product);
        var envStyle = _apiKey.ExportPkcs8PrivateKeyPem().Replace("\r", "").Replace("\n", "\\n");
        Assert.Equal(PurchaseCheck.Valid, await Create(privateKey: envStyle).VerifyAsync(Product, "2000000000000002", default));
    }

    [Fact]
    public async Task EnProduccion_UnaTransaccionDeSandbox_SeBuscaEnSandbox()
    {
        // This is how the review of the App Store and the testers of TestFlight buy.
        _api.Add("2000000000000003", Product, environment: "Sandbox");
        Assert.Equal(PurchaseCheck.Valid with { IsTest = true }, await Create().VerifyAsync(Product, "2000000000000003", default));
        Assert.Equal(
            new[] { "Production GET /inApps/v1/transactions/2000000000000003", "Sandbox GET /inApps/v1/transactions/2000000000000003" },
            _api.Calls);
    }

    [Fact]
    public async Task EnSandbox_SoloSeConsultaSandbox()
    {
        _api.Add("2000000000000004", Product); // existe en producción, no en sandbox
        Assert.Equal(PurchaseCheck.Invalid, await Create("Sandbox").VerifyAsync(Product, "2000000000000004", default));
        Assert.Equal(new[] { "Sandbox GET /inApps/v1/transactions/2000000000000004" }, _api.Calls);
    }

    [Fact]
    public async Task TransaccionRevocada_EsInvalida()
    {
        _api.Add("2000000000000005", Product, revocationDate: DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        Assert.Equal(PurchaseCheck.Invalid, await Create().VerifyAsync(Product, "2000000000000005", default));
    }

    [Fact]
    public async Task OtroBundleUOtroProducto_EsInvalida()
    {
        _api.Add("2000000000000006", Product, bundle: "com.otra.app");
        _api.Add("2000000000000007", "braintrain.premium.year");
        Assert.Equal(PurchaseCheck.Invalid, await Create().VerifyAsync(Product, "2000000000000006", default));
        Assert.Equal(PurchaseCheck.Invalid, await Create().VerifyAsync(Product, "2000000000000007", default));
    }

    [Fact]
    public async Task AmbienteDelJwsDistintoAlConsultado_EsInvalida()
    {
        // Producción respondió con una transacción que dice ser de Sandbox.
        _api.AddRaw("2000000000000008", _pki.Sign(AppleTestPki.TransactionJson("2000000000000008", Product, environment: "Sandbox")));
        Assert.Equal(PurchaseCheck.Invalid, await Create().VerifyAsync(Product, "2000000000000008", default));
    }

    [Fact]
    public async Task TransaccionInexistente_EsInvalida() =>
        Assert.Equal(PurchaseCheck.Invalid, await Create().VerifyAsync(Product, "2999999999999999", default));

    [Fact]
    public async Task TransactionIdConCaracteresRaros_EsInvalidoSinLlamarAApple()
    {
        Assert.Equal(PurchaseCheck.Invalid, await Create().VerifyAsync(Product, "../../v1/otra", default));
        Assert.Empty(_api.Calls);
    }

    [Fact]
    public async Task JwsQueNoVerifica_502()
    {
        using var other = new AppleTestPki(name: "Impostor");
        _api.AddRaw("2000000000000009", other.Sign(AppleTestPki.TransactionJson("2000000000000009", Product)));
        var e = await Assert.ThrowsAsync<GameError>(() => Create().VerifyAsync(Product, "2000000000000009", default));
        Assert.Equal((502, "store_unavailable"), (e.Status, e.Code));
    }

    [Fact]
    public async Task ErrorDeApple_502()
    {
        _api.FailWith = HttpStatusCode.ServiceUnavailable;
        var e = await Assert.ThrowsAsync<GameError>(() => Create().VerifyAsync(Product, "2000000000000010", default));
        Assert.Equal((502, "store_unavailable"), (e.Status, e.Code));
    }

    [Fact]
    public async Task ClaveDeOtraCuenta_Apple401_502()
    {
        using var wrongKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        _api.Add("2000000000000011", Product);
        var e = await Assert.ThrowsAsync<GameError>(() =>
            Create(privateKey: wrongKey.ExportPkcs8PrivateKeyPem()).VerifyAsync(Product, "2000000000000011", default));
        Assert.Equal((502, "store_unavailable"), (e.Status, e.Code));
    }

    [Theory]
    [InlineData("Production", "")]
    [InlineData("Production", "no es una clave")]
    [InlineData("Produccion", null)]
    public async Task SinConfigurar_503(string environment, string? privateKey)
    {
        var verifier = Create(environment, privateKey);
        Assert.False(verifier.IsConfigured);
        var e = await Assert.ThrowsAsync<GameError>(() => verifier.VerifyAsync(Product, "1", default));
        Assert.Equal((503, "store_appstore_not_configured"), (e.Status, e.Code));
    }

    [Fact]
    public void ClaveP384_NoSirveParaEs256()
    {
        using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        Assert.False(Create(privateKey: p384.ExportPkcs8PrivateKeyPem()).IsConfigured);
    }
}

/// <summary>C2 de punta a punta: POST /api/v1/store/purchase contra Google Play y el App Store simulados.</summary>
public class StorePurchaseApiTests : IClassFixture<StoreApiFactory>
{
    private readonly StoreApiFactory _factory;

    public StorePurchaseApiTests(StoreApiFactory factory) => _factory = factory;

    [Fact]
    public async Task GooglePlay_CompraVerificada_SeAcredita_YNoSeCanjeaDosVeces()
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync();
        var token = $"tok-{Guid.NewGuid():N}";
        var order = $"GPA.{Guid.NewGuid():N}";
        var purchase = _factory.Google.Add(token, "braintrain.coins.pack300", order);

        var bought = await (await client.PostJson("/api/v1/store/purchase",
            new PurchaseRequest(StorePlatform.GooglePlay, "braintrain.coins.pack300", order, token))).ReadAs<PurchaseResponse>();
        Assert.Equal(300, bought.CoinsGranted);
        Assert.Equal(300, bought.Profile.Coins);
        Assert.Equal(1, purchase.Acknowledgements);

        // La app reintenta (se perdió la respuesta): 409 duplicate_receipt, que la app toma como "ya acreditada".
        var calls = _factory.Google.Calls.Count;
        var retry = await client.PostJson("/api/v1/store/purchase",
            new PurchaseRequest(StorePlatform.GooglePlay, "braintrain.coins.pack300", order, token));
        Assert.Equal(HttpStatusCode.Conflict, retry.StatusCode);
        Assert.Contains("duplicate_receipt", await retry.Content.ReadAsStringAsync());
        Assert.Equal(calls, _factory.Google.Calls.Count); // sin volver a consultar a Google
    }

    /// <summary>Google refunds by itself what nobody acknowledges, so what was paid and not credited must stay like that.</summary>
    [Fact]
    public async Task GooglePlay_IsToldThatThePurchaseWasDelivered_OnlyWhenItIsCredited()
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync();
        var (token, order) = ($"tok-{Guid.NewGuid():N}", $"GPA.{Guid.NewGuid():N}");
        var purchase = _factory.Google.Add(token, "braintrain.coins.pack300", order);
        Task<HttpResponseMessage> BuyAsync() => client.PostJson("/api/v1/store/purchase",
            new PurchaseRequest(StorePlatform.GooglePlay, "braintrain.coins.pack300", order, token));

        var failed = await _factory.Probe.WithFailingReceiptsAsync(BuyAsync);
        Assert.Equal((HttpStatusCode.Conflict, "try_again"), (failed.StatusCode, (await failed.ReadProblemAsync()).Title));
        Assert.Equal(0, purchase.Acknowledgements);

        Assert.Equal(300, (await (await BuyAsync()).ReadAs<PurchaseResponse>()).Profile.Coins);
        Assert.Equal(1, purchase.Acknowledgements);
    }

    [Fact]
    public async Task GooglePlay_CannotBeTold_AndThePurchaseIsCreditedAllTheSame()
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync();
        var (token, order) = ($"tok-{Guid.NewGuid():N}", $"GPA.{Guid.NewGuid():N}");
        var purchase = _factory.Google.Add(token, "braintrain.coins.pack300", order);

        _factory.Google.FailAcknowledgementsWith = HttpStatusCode.InternalServerError;
        try
        {
            var bought = await client.PostJson("/api/v1/store/purchase",
                new PurchaseRequest(StorePlatform.GooglePlay, "braintrain.coins.pack300", order, token));
            Assert.Equal(300, (await bought.ReadAs<PurchaseResponse>()).Profile.Coins);
        }
        finally
        {
            _factory.Google.FailAcknowledgementsWith = null;
        }
        Assert.Equal(0, purchase.Acknowledgements);
    }

    [Fact]
    public async Task GooglePlay_ReciboQueGoogleNoReconoce_402()
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync();
        var resp = await client.PostJson("/api/v1/store/purchase",
            new PurchaseRequest(StorePlatform.GooglePlay, "braintrain.coins.pack300", "GPA.falso", "token-inventado"));
        Assert.Equal(HttpStatusCode.PaymentRequired, resp.StatusCode);
    }

    [Fact]
    public async Task GooglePlay_SinPurchaseToken_400()
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync();
        var resp = await client.PostJson("/api/v1/store/purchase",
            new PurchaseRequest(StorePlatform.GooglePlay, "braintrain.coins.pack300", "GPA.1", ""));
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task AppStore_CompraVerificada_SeAcreditaSinJwsDelCliente()
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync();
        var tx = Random.Shared.NextInt64(2_000_000_000_000_000, 2_999_999_999_999_999).ToString();
        _factory.Apple.Add(tx, "braintrain.premium.month");

        var bought = await (await client.PostJson("/api/v1/store/purchase",
            new PurchaseRequest(StorePlatform.AppStore, "braintrain.premium.month", tx, ""))).ReadAs<PurchaseResponse>();
        Assert.True(bought.Profile.IsPremium);
        Assert.True(bought.Profile.PremiumUntilUtc > DateTime.UtcNow.AddDays(29));
    }

    [Fact]
    public async Task AppStore_OneTransactionFromTwoAccountsAtOnce_IsCreditedToOne()
    {
        var (one, other) = (_factory.CreateClient(), _factory.CreateClient());
        await one.NewGuestAsync();
        await other.NewGuestAsync();
        var tx = Random.Shared.NextInt64(2_000_000_000_000_000, 2_999_999_999_999_999).ToString();
        _factory.Apple.Add(tx, "braintrain.coins.pack300");

        _factory.Probe.SaveRace.Arm(2); // for both of them Apple says yes and nobody has redeemed it yet
        var answers = await Task.WhenAll(new[] { one, other }.Select(client => Task.Run(() => client.PostJson("/api/v1/store/purchase",
            new PurchaseRequest(StorePlatform.AppStore, "braintrain.coins.pack300", tx, "")))));

        Assert.Single(answers, a => a.StatusCode == HttpStatusCode.OK);
        var refused = Assert.Single(answers, a => a.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal("duplicate_receipt", (await refused.ReadProblemAsync()).Title);
        Assert.Equal(300, (await one.MeAsync()).Coins + (await other.MeAsync()).Coins);
    }

    /// <summary>The address of a purchase of Google ends in its token, which is what redeems it.</summary>
    [Fact]
    public void TheCallsToTheStores_AreNotWrittenInTheLog() =>
        Assert.False(_factory.Services.GetRequiredService<ILoggerFactory>()
            .CreateLogger($"System.Net.Http.HttpClient.{nameof(GooglePlayPurchaseVerifier)}.LogicalHandler")
            .IsEnabled(LogLevel.Information));

    [Fact]
    public async Task AppStore_TransaccionRevocada_402()
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync();
        var tx = Random.Shared.NextInt64(2_000_000_000_000_000, 2_999_999_999_999_999).ToString();
        _factory.Apple.Add(tx, "braintrain.coins.pack300", revocationDate: DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

        var resp = await client.PostJson("/api/v1/store/purchase",
            new PurchaseRequest(StorePlatform.AppStore, "braintrain.coins.pack300", tx, "jws-de-la-app"));
        Assert.Equal(HttpStatusCode.PaymentRequired, resp.StatusCode);
    }
}

/// <summary>C2: sin credenciales de la tienda, la compra se rechaza explícitamente (503).</summary>
public class StoreNotConfiguredTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public StoreNotConfiguredTests(ApiFactory factory) => _factory = factory;

    [Theory]
    [InlineData(StorePlatform.GooglePlay, "token", "store_googleplay_not_configured")]
    [InlineData(StorePlatform.AppStore, "", "store_appstore_not_configured")]
    public async Task PlataformaSinConfigurar_503(StorePlatform platform, string receipt, string title)
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync();
        var resp = await client.PostJson("/api/v1/store/purchase",
            new PurchaseRequest(platform, "braintrain.coins.pack300", $"tx-{Guid.NewGuid():N}", receipt));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, resp.StatusCode);
        Assert.Contains(title, await resp.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task PayPal_NoSeCanjeaConRecibo_402()
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync();
        var resp = await client.PostJson("/api/v1/store/purchase",
            new PurchaseRequest(StorePlatform.PayPal, "braintrain.coins.pack300", $"tx-{Guid.NewGuid():N}", "x"));
        Assert.Equal(HttpStatusCode.PaymentRequired, resp.StatusCode);
    }
}
