using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using BrainTrain.Api;
using BrainTrain.Api.Services;
using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrainTrain.Tests;

/// <summary>C3: revocar una compra retira lo otorgado que siga disponible, una sola vez.</summary>
public class RevocationTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public RevocationTests(ApiFactory factory) => _factory = factory;

    private async Task<RevokeOutcome> RevokeAsync(StorePlatform platform, string tx, bool recordIfUnknown = false)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<StoreService>()
            .RevokeAsync(platform, tx, productId: null, recordIfUnknown, default);
    }

    private static async Task<PurchaseResponse> BuyAsync(HttpClient client, string productId, string tx) =>
        await (await client.PostJson("/api/v1/store/purchase",
            new PurchaseRequest(StorePlatform.Test, productId, tx, "TEST-OK"))).ReadAs<PurchaseResponse>();

    private static async Task<ProfileDto> MeAsync(HttpClient client) =>
        await (await client.GetAsync("/api/v1/me")).ReadAs<ProfileDto>();

    private static async Task StartGamesAsync(HttpClient client, int count)
    {
        for (var i = 0; i < count; i++)
            await (await client.PostJson("/api/v1/game/start", new StartGameRequest(GameMode.Quick, null)))
                .ReadAs<StartGameResponse>();
    }

    private async Task<PurchaseReceipt> ReceiptAsync(string tx)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().PurchaseReceipts.AsNoTracking()
            .SingleAsync(r => r.TransactionId == tx);
    }

    private static string Tx() => $"tx-{Guid.NewGuid():N}";

    [Fact]
    public async Task Vidas_SeQuitanLasCompradasQueQuedan_YSoloUnaVez()
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync();
        var tx = Tx();
        Assert.Equal(20, (await BuyAsync(client, "braintrain.lives.pack15", tx)).Profile.Lives.Current);
        await StartGamesAsync(client, 3); // 17

        Assert.Equal(RevokeOutcome.Revoked, await RevokeAsync(StorePlatform.Test, tx));
        Assert.Equal(2, (await MeAsync(client)).Lives.Current);
        Assert.NotNull((await ReceiptAsync(tx)).RefundedAtUtc);

        Assert.Equal(RevokeOutcome.AlreadyRevoked, await RevokeAsync(StorePlatform.Test, tx));
        Assert.Equal(2, (await MeAsync(client)).Lives.Current);
    }

    [Fact]
    public async Task Vidas_NoBajanDeCero_YVuelvenARegenerarse()
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync();
        var tx = Tx();
        Assert.Equal(10, (await BuyAsync(client, "braintrain.lives.refill", tx)).Profile.Lives.Current);
        await StartGamesAsync(client, 7); // quedan 3: ya gastó parte de lo comprado

        await RevokeAsync(StorePlatform.Test, tx);
        var lives = (await MeAsync(client)).Lives;
        Assert.Equal(0, lives.Current);
        Assert.True(lives.SecondsToNextLife > 0); // la regeneración sigue corriendo
    }

    [Fact]
    public async Task Monedas_NoBajanDeCero()
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync();
        var tx = Tx();
        await BuyAsync(client, "braintrain.coins.pack300", tx);
        await StartGamesAsync(client, 1);
        Assert.Equal(200, (await (await client.PostJson("/api/v1/store/refill-with-coins", new { })).ReadAs<ProfileDto>()).Coins);

        await RevokeAsync(StorePlatform.Test, tx);
        Assert.Equal(0, (await MeAsync(client)).Coins);
    }

    [Fact]
    public async Task Premium_SeDescuentanLosDiasQueQuedanPorDelante()
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync();
        var year = Tx();
        var month = Tx();
        await BuyAsync(client, "braintrain.premium.year", year);
        var both = (await BuyAsync(client, "braintrain.premium.month", month)).Profile.PremiumUntilUtc!.Value;
        Assert.InRange(both, DateTime.UtcNow.AddDays(394), DateTime.UtcNow.AddDays(396));
        Assert.Equal(30, (await ReceiptAsync(month)).PremiumDaysGranted);

        await RevokeAsync(StorePlatform.Test, month);
        var me = await MeAsync(client);
        Assert.True(me.IsPremium);
        Assert.Equal(both.AddDays(-30), me.PremiumUntilUtc!.Value, TimeSpan.FromSeconds(1));

        await RevokeAsync(StorePlatform.Test, year);
        me = await MeAsync(client);
        Assert.False(me.IsPremium);
        Assert.True(me.ShowAds);
    }

    [Fact]
    public async Task CuentaBorrada_SoloSeMarcaElRecibo()
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync();
        var tx = Tx();
        await BuyAsync(client, "braintrain.coins.pack300", tx);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/v1/me/delete", null)).StatusCode);

        Assert.Equal(RevokeOutcome.Revoked, await RevokeAsync(StorePlatform.Test, tx));
        var receipt = await ReceiptAsync(tx);
        Assert.Null(receipt.UserId);
        Assert.NotNull(receipt.RefundedAtUtc);
    }

    [Fact]
    public async Task AvisosSimultaneos_RetiranUnaSolaVez()
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync();
        var tx = Tx();
        await BuyAsync(client, "braintrain.coins.pack300", tx);
        await BuyAsync(client, "braintrain.coins.pack1000", Tx());

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => RevokeAsync(StorePlatform.Test, tx)));
        Assert.Single(outcomes, o => o == RevokeOutcome.Revoked);
        Assert.All(outcomes, o => Assert.Contains(o, new[] { RevokeOutcome.Revoked, RevokeOutcome.AlreadyRevoked }));
        Assert.Equal(1000, (await MeAsync(client)).Coins);
    }

    [Fact]
    public async Task CompraDesconocida_SoloSeRegistraSiSePide()
    {
        var unknown = Tx();
        Assert.Equal(RevokeOutcome.Unknown, await RevokeAsync(StorePlatform.Test, unknown));
        using (var scope = _factory.Services.CreateScope())
            Assert.False(await scope.ServiceProvider.GetRequiredService<AppDbContext>().PurchaseReceipts
                .AnyAsync(r => r.TransactionId == unknown));

        Assert.Equal(RevokeOutcome.RecordedBeforeRedemption, await RevokeAsync(StorePlatform.Test, unknown, recordIfUnknown: true));
        var tombstone = await ReceiptAsync(unknown);
        Assert.Null(tombstone.UserId);
        Assert.NotNull(tombstone.RefundedAtUtc);
        Assert.Equal((0, 0, 0), (tombstone.CoinsGranted, tombstone.LivesGranted, tombstone.PremiumDaysGranted));

        // Ya no se puede canjear.
        var client = _factory.CreateClient();
        await client.NewGuestAsync();
        var resp = await client.PostJson("/api/v1/store/purchase",
            new PurchaseRequest(StorePlatform.Test, "braintrain.coins.pack300", unknown, "TEST-OK"));
        Assert.Equal(HttpStatusCode.Conflict, resp.StatusCode);
        Assert.Contains("reembolsada", await resp.Content.ReadAsStringAsync());
        Assert.Equal(RevokeOutcome.AlreadyRevoked, await RevokeAsync(StorePlatform.Test, unknown, recordIfUnknown: true));
    }
}

/// <summary>C3: notificaciones de Google Play (RTDN por Pub/Sub) y del App Store (V2) contra la API.</summary>
public class StoreRefundNotificationTests : IClassFixture<StoreApiFactory>
{
    private readonly StoreApiFactory _factory;

    public StoreRefundNotificationTests(StoreApiFactory factory) => _factory = factory;

    // ------------------------------------------------------------------ helpers
    private static string Voided(string orderId, string purchaseToken, string package = StoreApiFactory.AppId) =>
        JsonSerializer.Serialize(new
        {
            version = "1.0",
            packageName = package,
            eventTimeMillis = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(),
            voidedPurchaseNotification = new { purchaseToken, orderId, productType = 2, refundType = 1 }
        });

    private Task<HttpResponseMessage> PostRtdnAsync(string data, string? token = StoreApiFactory.RtdnToken, bool encode = true)
    {
        var body = new
        {
            message = new
            {
                attributes = new Dictionary<string, string>(),
                data = encode ? Convert.ToBase64String(Encoding.UTF8.GetBytes(data)) : data,
                messageId = Guid.NewGuid().ToString("N"),
                publishTime = DateTime.UtcNow.ToString("O")
            },
            subscription = "projects/braintrain/subscriptions/play-rtdn"
        };
        var url = token is null
            ? "/api/v1/store/notifications/google"
            : $"/api/v1/store/notifications/google?token={Uri.EscapeDataString(token)}";
        return _factory.CreateClient().PostAsJsonAsync(url, body);
    }

    private Task<HttpResponseMessage> PostAppleAsync(string signedPayload) =>
        _factory.CreateClient().PostAsJsonAsync("/api/v1/store/notifications/apple", new { signedPayload });

    private async Task<(HttpClient Client, string OrderId, string Token)> BuyOnGooglePlayAsync(HttpClient? client = null)
    {
        if (client is null)
        {
            client = _factory.CreateClient();
            await client.NewGuestAsync();
        }
        var token = $"tok-{Guid.NewGuid():N}";
        var order = $"GPA.{Guid.NewGuid():N}";
        _factory.Google.Add(token, "braintrain.coins.pack300", order);
        await (await client.PostJson("/api/v1/store/purchase",
            new PurchaseRequest(StorePlatform.GooglePlay, "braintrain.coins.pack300", order, token))).ReadAs<PurchaseResponse>();
        return (client, order, token);
    }

    private static string AppleTx() => Random.Shared.NextInt64(2_000_000_000_000_000, 2_999_999_999_999_999).ToString();

    private async Task<PurchaseReceipt?> ReceiptAsync(StorePlatform platform, string tx)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().PurchaseReceipts.AsNoTracking()
            .SingleOrDefaultAsync(r => r.Platform == platform && r.TransactionId == tx);
    }

    private static async Task<ProfileDto> MeAsync(HttpClient client) =>
        await (await client.GetAsync("/api/v1/me")).ReadAs<ProfileDto>();

    // ------------------------------------------------------------ Google Play
    [Fact]
    public async Task Google_CompraAnulada_RetiraLasMonedas_UnaSolaVez()
    {
        var (client, order, token) = await BuyOnGooglePlayAsync();
        await BuyOnGooglePlayAsync(client); // otra compra, que no se anula
        Assert.Equal(600, (await MeAsync(client)).Coins);

        Assert.Equal(HttpStatusCode.NoContent, (await PostRtdnAsync(Voided(order, token))).StatusCode);
        Assert.Equal(300, (await MeAsync(client)).Coins);
        Assert.NotNull((await ReceiptAsync(StorePlatform.GooglePlay, order))!.RefundedAtUtc);

        // Pub/Sub entrega al menos una vez: el aviso repetido no retira de nuevo.
        Assert.Equal(HttpStatusCode.NoContent, (await PostRtdnAsync(Voided(order, token))).StatusCode);
        Assert.Equal(300, (await MeAsync(client)).Coins);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("otro-token-cualquiera-0123456789")]
    public async Task Google_SinElSecreto_401_YNoSeRevoca(string? token)
    {
        var (client, order, purchaseToken) = await BuyOnGooglePlayAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostRtdnAsync(Voided(order, purchaseToken), token)).StatusCode);
        Assert.Equal(300, (await MeAsync(client)).Coins);
        Assert.Null((await ReceiptAsync(StorePlatform.GooglePlay, order))!.RefundedAtUtc);
    }

    [Fact]
    public async Task Google_AnuladaAntesDelCanje_YaNoSePuedeCanjear()
    {
        var token = $"tok-{Guid.NewGuid():N}";
        var order = $"GPA.{Guid.NewGuid():N}";
        _factory.Google.Add(token, "braintrain.coins.pack300", order); // Google todavía la muestra pagada

        Assert.Equal(HttpStatusCode.NoContent, (await PostRtdnAsync(Voided(order, token))).StatusCode);
        var tombstone = await ReceiptAsync(StorePlatform.GooglePlay, order);
        Assert.NotNull(tombstone);
        Assert.Null(tombstone.UserId);
        Assert.NotNull(tombstone.RefundedAtUtc);

        var client = _factory.CreateClient();
        await client.NewGuestAsync();
        var resp = await client.PostJson("/api/v1/store/purchase",
            new PurchaseRequest(StorePlatform.GooglePlay, "braintrain.coins.pack300", order, token));
        Assert.Equal(HttpStatusCode.Conflict, resp.StatusCode);
        Assert.Equal(0, (await MeAsync(client)).Coins);
    }

    [Fact]
    public async Task Google_OtroPaqueteOMensajeIlegible_SeAceptanSinTocarNada()
    {
        var (client, order, token) = await BuyOnGooglePlayAsync();

        Assert.Equal(HttpStatusCode.NoContent, (await PostRtdnAsync(Voided(order, token, package: "com.otra.app"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PostRtdnAsync("esto no es base64 ni json", encode: false)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PostRtdnAsync("[1, 2, 3]")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PostRtdnAsync(JsonSerializer.Serialize(new
        {
            version = "1.0", packageName = StoreApiFactory.AppId, eventTimeMillis = "1",
            testNotification = new { version = "1.0" }
        }))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PostRtdnAsync(JsonSerializer.Serialize(new
        {
            version = "1.0", packageName = StoreApiFactory.AppId, eventTimeMillis = "1",
            oneTimeProductNotification = new { version = "1.0", notificationType = 2, purchaseToken = token, sku = "braintrain.coins.pack300" }
        }))).StatusCode);

        Assert.Equal(300, (await MeAsync(client)).Coins);
        Assert.Null((await ReceiptAsync(StorePlatform.GooglePlay, order))!.RefundedAtUtc);
    }

    [Fact]
    public async Task Google_SuscripcionAnulada_SeIgnora()
    {
        // BrainTrain no vende suscripciones: una anulación de productType 1 no deja nada registrado.
        var order = $"GPA.{Guid.NewGuid():N}..0";
        var subscription = JsonSerializer.Serialize(new
        {
            version = "1.0", packageName = StoreApiFactory.AppId, eventTimeMillis = "1",
            voidedPurchaseNotification = new { purchaseToken = "tok-sub", orderId = order, productType = 1, refundType = 1 }
        });
        Assert.Equal(HttpStatusCode.NoContent, (await PostRtdnAsync(subscription)).StatusCode);
        Assert.Null(await ReceiptAsync(StorePlatform.GooglePlay, order));
    }

    // -------------------------------------------------------------- App Store
    [Theory]
    [InlineData("REFUND")]
    [InlineData("REVOKE")]
    public async Task Apple_ReembolsoORevocacion_QuitaElPremium_UnaSolaVez(string type)
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync();
        var tx = AppleTx();
        var signedTx = _factory.Apple.Add(tx, "braintrain.premium.month");
        Assert.True((await (await client.PostJson("/api/v1/store/purchase",
            new PurchaseRequest(StorePlatform.AppStore, "braintrain.premium.month", tx, ""))).ReadAs<PurchaseResponse>()).Profile.IsPremium);

        var notification = _factory.ApplePki.Sign(AppleTestPki.NotificationJson(type, signedTx));
        Assert.Equal(HttpStatusCode.OK, (await PostAppleAsync(notification)).StatusCode);
        Assert.False((await MeAsync(client)).IsPremium);
        Assert.NotNull((await ReceiptAsync(StorePlatform.AppStore, tx))!.RefundedAtUtc);

        Assert.Equal(HttpStatusCode.OK, (await PostAppleAsync(notification)).StatusCode);
        Assert.False((await MeAsync(client)).IsPremium);
    }

    [Fact]
    public async Task Apple_NoFirmadaPorApple_400_YNoSeRevoca()
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync();
        var tx = AppleTx();
        var signedTx = _factory.Apple.Add(tx, "braintrain.coins.pack300");
        await (await client.PostJson("/api/v1/store/purchase",
            new PurchaseRequest(StorePlatform.AppStore, "braintrain.coins.pack300", tx, ""))).ReadAs<PurchaseResponse>();

        using var impostor = new AppleTestPki(name: "Impostor");
        var forgedOuter = impostor.Sign(AppleTestPki.NotificationJson("REFUND", signedTx));
        var forgedInner = _factory.ApplePki.Sign(AppleTestPki.NotificationJson("REFUND",
            impostor.Sign(AppleTestPki.TransactionJson(tx, "braintrain.coins.pack300"))));

        Assert.Equal(HttpStatusCode.BadRequest, (await PostAppleAsync(forgedOuter)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAppleAsync(forgedInner)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAppleAsync("basura")).StatusCode);
        Assert.Equal(300, (await MeAsync(client)).Coins);
        Assert.Null((await ReceiptAsync(StorePlatform.AppStore, tx))!.RefundedAtUtc);
    }

    [Fact]
    public async Task Apple_OtraAppOPrueba_SeAceptanSinTocarNada()
    {
        var tx = AppleTx();
        var otherApp = _factory.ApplePki.Sign(AppleTestPki.NotificationJson("REFUND",
            _factory.ApplePki.Sign(AppleTestPki.TransactionJson(tx, "p", bundleId: "com.otra.app")), bundleId: "com.otra.app"));
        Assert.Equal(HttpStatusCode.OK, (await PostAppleAsync(otherApp)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PostAppleAsync(_factory.ApplePki.Sign(AppleTestPki.NotificationJson("TEST", null)))).StatusCode);
        Assert.Null(await ReceiptAsync(StorePlatform.AppStore, tx));
    }

    [Fact]
    public async Task Apple_ReembolsoAntesDelCanje_YaNoSePuedeCanjear()
    {
        var tx = AppleTx();
        var signedTx = _factory.Apple.Add(tx, "braintrain.coins.pack1000");
        Assert.Equal(HttpStatusCode.OK,
            (await PostAppleAsync(_factory.ApplePki.Sign(AppleTestPki.NotificationJson("REFUND", signedTx)))).StatusCode);
        Assert.Equal("braintrain.coins.pack1000", (await ReceiptAsync(StorePlatform.AppStore, tx))!.ProductId);

        var client = _factory.CreateClient();
        await client.NewGuestAsync();
        var resp = await client.PostJson("/api/v1/store/purchase",
            new PurchaseRequest(StorePlatform.AppStore, "braintrain.coins.pack1000", tx, ""));
        Assert.Equal(HttpStatusCode.Conflict, resp.StatusCode);
        Assert.Equal(0, (await MeAsync(client)).Coins);
    }
}

/// <summary>C3: sin configurar, los avisos de reembolso responden 503 (las tiendas reintentan).</summary>
public class RefundNotificationsNotConfiguredTests : IClassFixture<NoPayPalWebhookApiFactory>
{
    private readonly NoPayPalWebhookApiFactory _factory;

    public RefundNotificationsNotConfiguredTests(NoPayPalWebhookApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Google_503()
    {
        var resp = await _factory.CreateClient().PostAsJsonAsync("/api/v1/store/notifications/google?token=x", new { message = new { data = "" } });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, resp.StatusCode);
        Assert.Contains("store_googleplay_rtdn_not_configured", await resp.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Apple_503()
    {
        var resp = await _factory.CreateClient().PostAsJsonAsync("/api/v1/store/notifications/apple", new { signedPayload = "x" });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, resp.StatusCode);
        Assert.Contains("store_appstore_not_configured", await resp.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task PayPal_503()
    {
        var resp = await _factory.CreateClient().SendAsync(PayPalRefundTests.Webhook("""{ "event_type": "PAYMENT.CAPTURE.REFUNDED" }"""));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, resp.StatusCode);
        Assert.Contains("paypal_webhook_not_configured", await resp.Content.ReadAsStringAsync());
    }
}

/// <summary>
/// Without PayPal:WebhookId, Google Play or App Store the notices are off. Nor is there a database: a server that is
/// not configured answers before asking it anything.
/// </summary>
public class NoPayPalWebhookApiFactory : ApiFactory
{
    protected override Dictionary<string, string?> ExtraSettings => new()
    {
        ["PayPal:WebhookId"] = "",
        ["Database:AutoMigrate"] = "false"
    };
}

/// <summary>C3: webhook de PayPal (verify-webhook-signature) contra la API, con PayPal simulado.</summary>
public class PayPalRefundTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public PayPalRefundTests(ApiFactory factory) => _factory = factory;

    private FakePayPalGateway Gateway => (FakePayPalGateway)_factory.Services.GetRequiredService<IPayPalGateway>();

    internal static HttpRequestMessage Webhook(string json, string? signature = FakePayPalGateway.ValidSignature)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/paypal/webhook")
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        if (signature is null)
            return req;
        req.Headers.Add("PAYPAL-AUTH-ALGO", "SHA256withRSA");
        req.Headers.Add("PAYPAL-CERT-URL", "https://api.sandbox.paypal.com/v1/notifications/certs/CERT-360caa42-fca2a594-a5cafa77");
        req.Headers.Add("PAYPAL-TRANSMISSION-ID", Guid.NewGuid().ToString());
        req.Headers.Add("PAYPAL-TRANSMISSION-SIG", signature);
        req.Headers.Add("PAYPAL-TRANSMISSION-TIME", DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"));
        return req;
    }

    /// <summary>Evento con un reembolso como recurso (REFUNDED / REVERSED), como los manda PayPal.</summary>
    private static string RefundEvent(string type, string refundId, string? captureId)
    {
        var links = new List<object>
        {
            new { href = $"https://api.sandbox.paypal.com/v2/payments/refunds/{refundId}", rel = "self", method = "GET" }
        };
        if (captureId is not null)
            links.Add(new { href = $"https://api.sandbox.paypal.com/v2/payments/captures/{captureId}", rel = "up", method = "GET" });
        return JsonSerializer.Serialize(new
        {
            id = $"WH-{Guid.NewGuid():N}",
            event_version = "1.0",
            create_time = DateTime.UtcNow.ToString("O"),
            resource_type = "refund",
            resource_version = "2.0",
            event_type = type,
            summary = "A $ 1.99 USD capture payment was refunded",
            resource = new
            {
                id = refundId,
                status = "COMPLETED",
                amount = new { currency_code = "USD", value = "1.99" },
                links
            }
        });
    }

    private static string CaptureEvent(string type, string captureId) => JsonSerializer.Serialize(new
    {
        id = $"WH-{Guid.NewGuid():N}",
        event_version = "1.0",
        resource_type = "capture",
        event_type = type,
        resource = new { id = captureId, status = "DECLINED", amount = new { currency_code = "USD", value = "1.99" } }
    });

    private async Task<(HttpClient Client, string OrderId, string CaptureId)> BuyAsync(string productId = "braintrain.coins.pack300")
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync();
        var order = await (await client.PostJson("/api/v1/paypal/create-order", new PayPalCreateOrderRequest(productId)))
            .ReadAs<PayPalCreateOrderResponse>();
        await (await client.PostJson("/api/v1/paypal/capture", new PayPalCaptureRequest(order.OrderId))).ReadAs<PurchaseResponse>();
        return (client, order.OrderId, Gateway.CaptureIdOf(order.OrderId)!);
    }

    private static async Task<ProfileDto> MeAsync(HttpClient client) =>
        await (await client.GetAsync("/api/v1/me")).ReadAs<ProfileDto>();

    private async Task<PurchaseReceipt?> ReceiptAsync(string captureId)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().PurchaseReceipts.AsNoTracking()
            .SingleOrDefaultAsync(r => r.Platform == StorePlatform.PayPal && r.TransactionId == captureId);
    }

    [Fact]
    public async Task Reembolso_RetiraLasMonedas_UnaSolaVez_YElEventoSeVerificaTalCual()
    {
        var (client, orderId, captureId) = await BuyAsync();
        var json = RefundEvent("PAYMENT.CAPTURE.REFUNDED", $"RF-{Guid.NewGuid():N}", captureId);

        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(Webhook(json))).StatusCode);
        Assert.Contains(json, Gateway.VerifiedEvents);
        Assert.Equal(0, (await MeAsync(client)).Coins);
        Assert.NotNull((await ReceiptAsync(captureId))!.RefundedAtUtc);

        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(Webhook(json))).StatusCode);
        Assert.Equal(0, (await MeAsync(client)).Coins);

        // Volver a capturar la orden no la acredita otra vez.
        var again = await client.PostJson("/api/v1/paypal/capture", new PayPalCaptureRequest(orderId));
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(0, (await MeAsync(client)).Coins);
    }

    [Fact]
    public async Task Contracargo_SinEnlaceALaCaptura_SeConsultaElReembolso()
    {
        var (client, _, captureId) = await BuyAsync("braintrain.premium.month");
        Assert.True((await MeAsync(client)).IsPremium);
        var refundId = $"RF-{Guid.NewGuid():N}";
        Gateway.AddRefund(refundId, captureId);

        Assert.Equal(HttpStatusCode.OK,
            (await client.SendAsync(Webhook(RefundEvent("PAYMENT.CAPTURE.REVERSED", refundId, captureId: null)))).StatusCode);
        Assert.False((await MeAsync(client)).IsPremium);
    }

    [Fact]
    public async Task CapturaNegada_RetiraLoOtorgado()
    {
        var (client, _, captureId) = await BuyAsync();
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(Webhook(CaptureEvent("PAYMENT.CAPTURE.DENIED", captureId)))).StatusCode);
        Assert.Equal(0, (await MeAsync(client)).Coins);
    }

    [Fact]
    public async Task FirmaInvalidaOSinEncabezados_400_YNoSeRevoca()
    {
        var (client, _, captureId) = await BuyAsync();
        var json = RefundEvent("PAYMENT.CAPTURE.REFUNDED", $"RF-{Guid.NewGuid():N}", captureId);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(Webhook(json, signature: "firma-falsa"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(Webhook(json, signature: null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(Webhook("no es json"))).StatusCode);
        Assert.Equal(300, (await MeAsync(client)).Coins);
        Assert.Null((await ReceiptAsync(captureId))!.RefundedAtUtc);
    }

    [Fact]
    public async Task OtrosEventosYCapturasAjenas_SeAceptanSinRegistrarNada()
    {
        var client = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(Webhook(JsonSerializer.Serialize(new
        {
            id = "WH-1", event_type = "CHECKOUT.ORDER.APPROVED", resource_type = "checkout-order", resource = new { id = "ORDER-1" }
        })))).StatusCode);

        var foreignCapture = $"CAP-AJENA-{Guid.NewGuid():N}";
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(Webhook(
            RefundEvent("PAYMENT.CAPTURE.REFUNDED", $"RF-{Guid.NewGuid():N}", foreignCapture)))).StatusCode);
        Assert.Null(await ReceiptAsync(foreignCapture));
    }
}
