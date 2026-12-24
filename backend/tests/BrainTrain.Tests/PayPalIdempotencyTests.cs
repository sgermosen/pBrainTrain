using System.Net;
using System.Text;
using BrainTrain.Api;
using BrainTrain.Api.Services;
using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace BrainTrain.Tests;

/// <summary>C4: la captura PayPal acredita una sola vez aunque se repita, se pierda la respuesta o lleguen simultáneas.</summary>
public class PayPalIdempotencyTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public PayPalIdempotencyTests(ApiFactory factory) => _factory = factory;

    private FakePayPalGateway Gateway => (FakePayPalGateway)_factory.Services.GetRequiredService<IPayPalGateway>();

    private static async Task<string> CreateOrderAsync(HttpClient client, string productId = "braintrain.coins.pack300") =>
        (await (await client.PostJson("/api/v1/paypal/create-order", new PayPalCreateOrderRequest(productId)))
            .ReadAs<PayPalCreateOrderResponse>()).OrderId;

    private static Task<HttpResponseMessage> CaptureAsync(HttpClient client, string orderId) =>
        client.PostJson("/api/v1/paypal/capture", new PayPalCaptureRequest(orderId));

    private async Task<int> PayPalReceiptsAsync(long userId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.PurchaseReceipts.CountAsync(r => r.UserId == userId && r.Platform == StorePlatform.PayPal);
    }

    [Fact]
    public async Task RespuestaPerdida_SeConsultaLaOrden_YSeAcreditaUnaVez()
    {
        var client = _factory.CreateClient();
        var auth = await client.NewGuestAsync();
        var orderId = await CreateOrderAsync(client);

        Gateway.LoseNextCaptureResponse(); // PayPal captura, pero la respuesta no llega
        var first = await (await CaptureAsync(client, orderId)).ReadAs<PurchaseResponse>();
        Assert.Equal(300, first.CoinsGranted);
        Assert.Equal(300, first.Profile.Coins);

        var retry = await (await CaptureAsync(client, orderId)).ReadAs<PurchaseResponse>();
        Assert.Equal(300, retry.Profile.Coins);
        Assert.Equal(1, await PayPalReceiptsAsync(auth.Profile.Id));
    }

    [Fact]
    public async Task CapturadaEnPayPalSinAcreditar_SeAcreditaAlReintentar_UnaSolaVez()
    {
        var client = _factory.CreateClient();
        var auth = await client.NewGuestAsync();
        var orderId = await CreateOrderAsync(client);

        // La captura se hizo en PayPal pero el servidor nunca la procesó (caída, timeout del cliente…).
        Assert.Equal(PayPalCaptureOutcome.Completed, (await Gateway.CaptureOrderAsync(orderId, default)).Outcome);

        var credited = await (await CaptureAsync(client, orderId)).ReadAs<PurchaseResponse>();
        Assert.Equal(300, credited.CoinsGranted);
        Assert.Equal(300, credited.Profile.Coins);

        var again = await (await CaptureAsync(client, orderId)).ReadAs<PurchaseResponse>();
        Assert.Equal(300, again.Profile.Coins);
        Assert.Equal(1, await PayPalReceiptsAsync(auth.Profile.Id));
    }

    [Fact]
    public async Task AnotherAccount_IsRefused_AndTheOrderIsNotCharged()
    {
        var owner = _factory.CreateClient();
        await owner.NewGuestAsync();
        var orderId = await CreateOrderAsync(owner);

        var intruder = _factory.CreateClient();
        await intruder.NewGuestAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await CaptureAsync(intruder, orderId)).StatusCode);
        Assert.Null(Gateway.CaptureIdOf(orderId));

        var credited = await (await CaptureAsync(owner, orderId)).ReadAs<PurchaseResponse>();
        Assert.Equal(300, credited.Profile.Coins);
        Assert.Equal(HttpStatusCode.Forbidden, (await CaptureAsync(intruder, orderId)).StatusCode);
    }

    [Fact]
    public async Task CapturasSimultaneas_AcreditanUnaSolaVez()
    {
        var client = _factory.CreateClient();
        var auth = await client.NewGuestAsync();
        var orderId = await CreateOrderAsync(client);

        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => CaptureAsync(client, orderId)));
        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));

        var me = await (await client.GetAsync("/api/v1/me")).ReadAs<ProfileDto>();
        Assert.Equal(300, me.Coins);
        Assert.Equal(1, await PayPalReceiptsAsync(auth.Profile.Id));
    }

    [Fact]
    public async Task PremiumCapturadoDosVeces_NoSumaDiasDeMas()
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync();
        var orderId = await CreateOrderAsync(client, "braintrain.premium.month");

        var first = await (await CaptureAsync(client, orderId)).ReadAs<PurchaseResponse>();
        var second = await (await CaptureAsync(client, orderId)).ReadAs<PurchaseResponse>();
        Assert.True(first.Profile.IsPremium);
        Assert.Equal(first.Profile.PremiumUntilUtc, second.Profile.PremiumUntilUtc);
        Assert.True(second.Profile.PremiumUntilUtc < DateTime.UtcNow.AddDays(31));
    }
}

/// <summary>C4 (unidad): cómo interpreta HttpPayPalGateway las respuestas reales de PayPal Orders v2.</summary>
public class HttpPayPalGatewayTests
{
    private const string CaptureCompleted = """
        {
          "id": "5O190127TN364715T",
          "status": "COMPLETED",
          "purchase_units": [ {
            "reference_id": "default",
            "payments": { "captures": [ {
              "id": "3C679366HH908993F",
              "status": "COMPLETED",
              "amount": { "currency_code": "USD", "value": "1.99" },
              "final_capture": true,
              "custom_id": "braintrain.coins.pack300|42"
            } ] }
          } ]
        }
        """;

    private const string OrderCompleted = """
        {
          "id": "5O190127TN364715T",
          "intent": "CAPTURE",
          "status": "COMPLETED",
          "purchase_units": [ {
            "reference_id": "default",
            "amount": { "currency_code": "USD", "value": "1.99" },
            "custom_id": "braintrain.coins.pack300|42",
            "payments": { "captures": [ {
              "id": "3C679366HH908993F", "status": "COMPLETED",
              "amount": { "currency_code": "USD", "value": "1.99" }
            } ] }
          } ]
        }
        """;

    private const string AlreadyCaptured = """
        {
          "name": "UNPROCESSABLE_ENTITY",
          "details": [ { "issue": "ORDER_ALREADY_CAPTURED",
                         "description": "Order already captured.If 'intent=CAPTURE' only one capture per order is allowed." } ],
          "message": "The requested action could not be performed, semantically incorrect, or failed business validation.",
          "debug_id": "f1b2c3d4"
        }
        """;

    private sealed class FakePayPalHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<string> Calls { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.AbsolutePath;
            Calls.Add($"{request.Method} {path}");
            if (path == "/v1/oauth2/token")
                return Task.FromResult(Json(HttpStatusCode.OK, """{ "access_token": "tok", "expires_in": 3600 }"""));
            Assert.Equal("Bearer tok", request.Headers.Authorization?.ToString());
            return Task.FromResult(respond(request));
        }
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static (HttpPayPalGateway Gateway, FakePayPalHandler Handler) Create(Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        var handler = new FakePayPalHandler(respond);
        var options = Options.Create(new PayPalOptions { ClientId = "id", Secret = "secret", Mode = "sandbox" });
        return (new HttpPayPalGateway(new HttpClient(handler), options), handler);
    }

    [Fact]
    public async Task Captura201_Completed_TraeCapturaCustomIdYMonto()
    {
        var (gateway, handler) = Create(_ => Json(HttpStatusCode.Created, CaptureCompleted));
        var result = await gateway.CaptureOrderAsync("5O190127TN364715T", default);

        Assert.Equal(PayPalCaptureOutcome.Completed, result.Outcome);
        Assert.Equal(new PayPalOrder("COMPLETED", "3C679366HH908993F", "braintrain.coins.pack300|42", 1.99m, "USD"), result.Order);
        Assert.Contains("POST /v2/checkout/orders/5O190127TN364715T/capture", handler.Calls);
    }

    [Fact]
    public async Task Captura422_OrderAlreadyCaptured_SeReconoce()
    {
        var (gateway, _) = Create(_ => Json(HttpStatusCode.UnprocessableEntity, AlreadyCaptured));
        Assert.Equal(PayPalCaptureOutcome.AlreadyCaptured, (await gateway.CaptureOrderAsync("X", default)).Outcome);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.GatewayTimeout)]
    public async Task CapturaConErrorDelServidor_QuedaEnDuda(HttpStatusCode status)
    {
        var (gateway, _) = Create(_ => Json(status, """{ "name": "INTERNAL_SERVER_ERROR" }"""));
        Assert.Equal(PayPalCaptureOutcome.Unknown, (await gateway.CaptureOrderAsync("X", default)).Outcome);
    }

    /// <summary>Taken for a refusal, the page would forget an order that is charged, or about to be, and sell it again.</summary>
    [Theory]
    [InlineData(HttpStatusCode.Conflict, """{ "name": "RESOURCE_CONFLICT", "details": [ { "issue": "PREVIOUS_REQUEST_IN_PROGRESS" } ] }""")]
    [InlineData(HttpStatusCode.Unauthorized, """{ "name": "AUTHENTICATION_FAILURE" }""")]
    [InlineData(HttpStatusCode.Created, """{ "id": "X", "status": "COMPLETED" }""")]
    [InlineData(HttpStatusCode.Created, """
        { "id": "X", "status": "COMPLETED", "purchase_units": [ { "payments": { "captures": [
          { "id": "CAP-1", "status": "COMPLETED", "amount": { "currency_code": "USD", "value": "1.99" } } ] } } ] }
        """)]
    public async Task ACaptureThatDoesNotSayWhatWasCharged_IsInDoubt(HttpStatusCode status, string body)
    {
        var (gateway, _) = Create(_ => Json(status, body));
        Assert.Equal(PayPalCaptureOutcome.Unknown, (await gateway.CaptureOrderAsync("X", default)).Outcome);
    }

    [Fact]
    public async Task TheCapture_AsksPayPalForTheWholeOrder()
    {
        IEnumerable<string>? prefer = null;
        var (gateway, _) = Create(request =>
        {
            request.Headers.TryGetValues("Prefer", out prefer);
            return Json(HttpStatusCode.Created, CaptureCompleted);
        });
        await gateway.CaptureOrderAsync("X", default);
        Assert.Equal(["return=representation"], prefer ?? []);
    }

    [Fact]
    public async Task ATokenThatPayPalRefuses_IsNotUsedAgain()
    {
        var refused = true;
        var (gateway, handler) = Create(_ =>
            refused ? Json(HttpStatusCode.Unauthorized, "{}") : Json(HttpStatusCode.OK, OrderCompleted));
        await Assert.ThrowsAsync<HttpRequestException>(() => gateway.GetOrderAsync("X", default));

        refused = false;
        Assert.NotNull(await gateway.GetOrderAsync("X", default));
        Assert.Equal(2, handler.Calls.Count(c => c == "POST /v1/oauth2/token"));
    }

    [Fact]
    public async Task CapturaDeclinada_Falla()
    {
        var (gateway, _) = Create(_ => Json(HttpStatusCode.UnprocessableEntity,
            """{ "name": "UNPROCESSABLE_ENTITY", "details": [ { "issue": "INSTRUMENT_DECLINED" } ] }"""));
        Assert.Equal(PayPalCaptureOutcome.Failed, (await gateway.CaptureOrderAsync("X", default)).Outcome);
    }

    [Fact]
    public async Task ConsultaDeOrden_LeeElCustomIdDeLaUnidadYLaCaptura()
    {
        var (gateway, handler) = Create(_ => Json(HttpStatusCode.OK, OrderCompleted));
        var order = await gateway.GetOrderAsync("5O190127TN364715T", default);

        Assert.NotNull(order);
        Assert.True(order.IsCompleted);
        Assert.Equal(new PayPalOrder("COMPLETED", "3C679366HH908993F", "braintrain.coins.pack300|42", 1.99m, "USD"), order);
        Assert.Contains("GET /v2/checkout/orders/5O190127TN364715T", handler.Calls);
    }

    [Fact]
    public async Task ConsultaDeOrdenAprobadaSinCapturar_NoEstaCompletada()
    {
        var (gateway, _) = Create(_ => Json(HttpStatusCode.OK, """
            { "id": "X", "status": "APPROVED", "purchase_units": [ { "custom_id": "p|1",
              "amount": { "currency_code": "USD", "value": "1.99" } } ] }
            """));
        var order = await gateway.GetOrderAsync("X", default);
        Assert.NotNull(order);
        Assert.False(order.IsCompleted);
        Assert.Null(order.CaptureId);
    }

    [Fact]
    public async Task ConsultaDeOrdenInexistente_DevuelveNull()
    {
        var (gateway, _) = Create(_ => Json(HttpStatusCode.NotFound, """{ "name": "RESOURCE_NOT_FOUND" }"""));
        Assert.Null(await gateway.GetOrderAsync("X", default));
    }

    // ------------------------------------------------------- C3: webhooks y reembolsos
    private static readonly PayPalWebhookSignature Signature = new(
        "SHA256withRSA", "https://api.paypal.com/v1/notifications/certs/CERT-360caa42", "b2d5f3a0-1", "c2lnbmF0dXJh", "2026-11-13T05:00:00Z");

    [Fact]
    public async Task VerificacionDeWebhook_MandaElEventoTalCual_YLeeSuccess()
    {
        // Espacios y orden propios: PayPal verifica la firma sobre el evento tal cual llegó.
        const string rawEvent = """{"id":"WH-1",  "event_type":"PAYMENT.CAPTURE.REFUNDED","resource":{"id":"RF-1"}}""";
        string? sent = null;
        var (gateway, handler) = Create(req =>
        {
            sent = req.Content!.ReadAsStringAsync().Result;
            return Json(HttpStatusCode.OK, """{ "verification_status": "SUCCESS" }""");
        });

        Assert.True(await gateway.VerifyWebhookSignatureAsync(Signature, "WH-ID-1", rawEvent, default));
        Assert.Contains("POST /v1/notifications/verify-webhook-signature", handler.Calls);
        Assert.Contains("\"webhook_event\":" + rawEvent, sent);
        using var doc = System.Text.Json.JsonDocument.Parse(sent!);
        Assert.Equal("WH-ID-1", doc.RootElement.GetProperty("webhook_id").GetString());
        Assert.Equal("SHA256withRSA", doc.RootElement.GetProperty("auth_algo").GetString());
        Assert.Equal(Signature.CertUrl, doc.RootElement.GetProperty("cert_url").GetString());
        Assert.Equal("b2d5f3a0-1", doc.RootElement.GetProperty("transmission_id").GetString());
        Assert.Equal("c2lnbmF0dXJh", doc.RootElement.GetProperty("transmission_sig").GetString());
        Assert.Equal("2026-11-13T05:00:00Z", doc.RootElement.GetProperty("transmission_time").GetString());
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, """{ "verification_status": "FAILURE" }""")]
    [InlineData(HttpStatusCode.BadRequest, """{ "name": "VALIDATION_ERROR" }""")]
    public async Task VerificacionDeWebhook_FallidaOMalFormada_EsFalse(HttpStatusCode status, string body)
    {
        var (gateway, _) = Create(_ => Json(status, body));
        Assert.False(await gateway.VerifyWebhookSignatureAsync(Signature, "WH-ID-1", "{}", default));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task VerificacionDeWebhook_CredencialesRechazadasOPayPalCaido_Lanza(HttpStatusCode status)
    {
        // Así el webhook responde 502 y PayPal lo reintenta, en vez de darlo por falso.
        var (gateway, _) = Create(_ => Json(status, "{}"));
        await Assert.ThrowsAsync<HttpRequestException>(() => gateway.VerifyWebhookSignatureAsync(Signature, "WH-ID-1", "{}", default));
    }

    [Fact]
    public async Task Reembolso_DevuelveLaCapturaDeSuEnlaceUp()
    {
        var (gateway, handler) = Create(_ => Json(HttpStatusCode.OK, """
            { "id": "1Y107995YT783435V", "status": "COMPLETED",
              "links": [
                { "href": "https://api.paypal.com/v2/payments/refunds/1Y107995YT783435V", "rel": "self", "method": "GET" },
                { "href": "https://api.paypal.com/v2/payments/captures/0JF852973C016714D", "rel": "up", "method": "GET" } ] }
            """));
        Assert.Equal("0JF852973C016714D", await gateway.GetRefundCaptureIdAsync("1Y107995YT783435V", default));
        Assert.Contains("GET /v2/payments/refunds/1Y107995YT783435V", handler.Calls);
    }

    [Fact]
    public async Task ReembolsoInexistente_DevuelveNull()
    {
        var (gateway, _) = Create(_ => Json(HttpStatusCode.NotFound, """{ "name": "RESOURCE_NOT_FOUND" }"""));
        Assert.Null(await gateway.GetRefundCaptureIdAsync("X", default));
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "{ \"id\": \"CAP-1\", \"custom_id\": \"braintrain.coins.pack300|42\" }", "braintrain.coins.pack300|42")]
    [InlineData(HttpStatusCode.OK, "{ \"id\": \"CAP-1\" }", null)]
    [InlineData(HttpStatusCode.NotFound, "{ \"name\": \"RESOURCE_NOT_FOUND\" }", null)]
    public async Task ACapture_SaysWhatWasSold(HttpStatusCode status, string body, string? customId)
    {
        var (gateway, handler) = Create(_ => Json(status, body));
        Assert.Equal(customId, await gateway.GetCaptureCustomIdAsync("CAP-1", default));
        Assert.Contains("GET /v2/payments/captures/CAP-1", handler.Calls);
    }

    [Theory]
    [InlineData("REFUNDED", false)]
    [InlineData("PARTIALLY_REFUNDED", false)]
    [InlineData("DECLINED", false)]
    [InlineData("PENDING", true)]
    public async Task OrdenSegunElEstadoDeSuCaptura(string captureStatus, bool creditable)
    {
        // Una captura reembolsada o rechazada no se acredita al reintentar; una pendiente sí (si
        // PayPal después la niega, PAYMENT.CAPTURE.DENIED la revoca).
        var (gateway, _) = Create(_ => Json(HttpStatusCode.OK, $$"""
            { "id": "X", "status": "COMPLETED", "purchase_units": [ { "custom_id": "braintrain.coins.pack300|42",
              "amount": { "currency_code": "USD", "value": "1.99" },
              "payments": { "captures": [ { "id": "CAP-1", "status": "{{captureStatus}}",
                "amount": { "currency_code": "USD", "value": "1.99" } } ] } } ] }
            """));
        var order = await gateway.GetOrderAsync("X", default);
        Assert.NotNull(order);
        Assert.Equal(creditable, order.IsCompleted);
        Assert.Equal(creditable ? "CAP-1" : null, order.CaptureId);
    }
}
