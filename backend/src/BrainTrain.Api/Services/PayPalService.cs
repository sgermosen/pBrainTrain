using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using BrainTrain.Domain;
using Microsoft.Extensions.Options;

namespace BrainTrain.Api.Services;

/// <summary>How the capture of an order ended.</summary>
public enum PayPalCaptureOutcome
{
    /// <summary>Captured now; the answer brings the order.</summary>
    Completed,
    /// <summary>ORDER_ALREADY_CAPTURED: a retry, or an earlier capture whose answer got lost.</summary>
    AlreadyCaptured,
    /// <summary>The answer does not say it (5xx, 409, timeout, no details): it may be charged, so the order has to be asked for.</summary>
    Unknown,
    /// <summary>Refused: card declined, an order that does not exist or was not approved, and so on.</summary>
    Failed
}

/// <summary>Lo que importa de una orden de PayPal para acreditarla (de la captura o de GET /v2/checkout/orders/{id}).</summary>
public sealed record PayPalOrder(string Status, string? CaptureId, string? CustomId, decimal Amount, string Currency)
{
    public bool IsCompleted => Status == "COMPLETED" && !string.IsNullOrEmpty(CaptureId);

    /// <summary>
    /// The buyer paid, but PayPal does not have the money yet: a bank transfer, a payment under review. There is
    /// nothing to credit, so it has no <see cref="CaptureId"/>.
    /// </summary>
    public bool IsPending { get; init; }
}

public sealed record PayPalCaptureResult(PayPalCaptureOutcome Outcome, PayPalOrder? Order);

/// <summary>Encabezados con que PayPal firma la entrega de un webhook.</summary>
public sealed record PayPalWebhookSignature(
    string AuthAlgo, string CertUrl, string TransmissionId, string TransmissionSig, string TransmissionTime)
{
    /// <summary>Los cinco encabezados PAYPAL-*; null si falta alguno.</summary>
    public static PayPalWebhookSignature? From(IHeaderDictionary headers)
    {
        string? Read(string name) => headers.TryGetValue(name, out var v) && v.ToString() is { Length: > 0 } s ? s : null;
        return Read("PAYPAL-AUTH-ALGO") is { } algo && Read("PAYPAL-CERT-URL") is { } cert
               && Read("PAYPAL-TRANSMISSION-ID") is { } id && Read("PAYPAL-TRANSMISSION-SIG") is { } sig
               && Read("PAYPAL-TRANSMISSION-TIME") is { } time
            ? new PayPalWebhookSignature(algo, cert, id, sig, time)
            : null;
    }
}

/// <summary>
/// Puerta a la API REST de PayPal (Orders v2). Abstraída para poder simularla
/// en pruebas sin tocar la red.
/// </summary>
public interface IPayPalGateway
{
    Task<string> CreateOrderAsync(decimal amount, string currency, string description, string customId, CancellationToken ct);

    /// <summary>POST /v2/checkout/orders/{id}/capture. Un corte de red o timeout puede llegar como excepción.</summary>
    Task<PayPalCaptureResult> CaptureOrderAsync(string orderId, CancellationToken ct);

    /// <summary>GET /v2/checkout/orders/{id}; null si la orden no existe.</summary>
    Task<PayPalOrder?> GetOrderAsync(string orderId, CancellationToken ct);

    /// <summary>
    /// POST /v1/notifications/verify-webhook-signature: ¿PayPal firmó este evento (tal cual llegó)
    /// para el webhook <paramref name="webhookId"/>? Un corte de red llega como excepción.
    /// </summary>
    Task<bool> VerifyWebhookSignatureAsync(PayPalWebhookSignature signature, string webhookId, string rawEvent, CancellationToken ct);

    /// <summary>GET /v2/payments/refunds/{id}: la captura a la que pertenece un reembolso; null si no existe.</summary>
    Task<string?> GetRefundCaptureIdAsync(string refundId, CancellationToken ct);

    /// <summary>GET /v2/payments/captures/{id}: the custom_id of the order that was captured; null if it has none.</summary>
    Task<string?> GetCaptureCustomIdAsync(string captureId, CancellationToken ct);
}

/// <summary>Implementación real contra api-m(.sandbox).paypal.com con OAuth client-credentials.</summary>
public sealed class HttpPayPalGateway(HttpClient http, IOptions<PayPalOptions> options) : IPayPalGateway
{
    private readonly PayPalOptions _opt = options.Value;
    private string? _token;
    private DateTime _tokenExpiresUtc;
    private readonly SemaphoreSlim _tokenGate = new(1, 1);

    private string? UsableToken => _token is { } token && _tokenExpiresUtc > DateTime.UtcNow.AddMinutes(1) ? token : null;

    private async Task<string> GetTokenAsync(CancellationToken ct)
    {
        if (UsableToken is { } usable)
            return usable;

        await _tokenGate.WaitAsync(ct);
        try
        {
            if (UsableToken is { } renewed)
                return renewed;

            using var req = new HttpRequestMessage(HttpMethod.Post, $"{_opt.BaseUrl}/v1/oauth2/token")
            {
                Content = new FormUrlEncodedContent([new KeyValuePair<string, string>("grant_type", "client_credentials")])
            };
            req.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_opt.ClientId}:{_opt.Secret}")));

            using var resp = await http.SendAsync(req, ct);
            resp.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            var token = doc.RootElement.GetProperty("access_token").GetString()!;
            _tokenExpiresUtc = DateTime.UtcNow.AddSeconds(doc.RootElement.GetProperty("expires_in").GetInt32());
            _token = token;
            return token;
        }
        finally
        {
            _tokenGate.Release();
        }
    }

    /// <summary>Sends with the access token. If PayPal refuses it, the next call asks for another one.</summary>
    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
    {
        var token = await GetTokenAsync(ct);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var resp = await http.SendAsync(req, ct);
        if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            Interlocked.CompareExchange(ref _token, null, token); // not the one that another call has already renewed
        return resp;
    }

    public async Task<string> CreateOrderAsync(decimal amount, string currency, string description, string customId, CancellationToken ct)
    {
        var body = JsonSerializer.Serialize(new
        {
            intent = "CAPTURE",
            purchase_units = new[]
            {
                new
                {
                    description,
                    custom_id = customId,
                    amount = new { currency_code = currency, value = amount.ToString("0.00", CultureInfo.InvariantCulture) }
                }
            }
        });

        using var req = new HttpRequestMessage(HttpMethod.Post, $"{_opt.BaseUrl}/v2/checkout/orders")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };

        using var resp = await SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        return doc.RootElement.GetProperty("id").GetString()!;
    }

    public async Task<PayPalCaptureResult> CaptureOrderAsync(string orderId, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{_opt.BaseUrl}/v2/checkout/orders/{Uri.EscapeDataString(orderId)}/capture")
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json")
        };
        req.Headers.Add("Prefer", "return=representation"); // by default PayPal may answer only an id and a status

        using var resp = await SendAsync(req, ct);
        var json = await resp.Content.ReadAsStringAsync(ct);
        if (resp.IsSuccessStatusCode)
            return ParseOrder(json) is { IsCompleted: true, CustomId: not null } order
                ? new PayPalCaptureResult(PayPalCaptureOutcome.Completed, order)
                : new PayPalCaptureResult(PayPalCaptureOutcome.Unknown, null);
        if (HasIssue(json, "ORDER_ALREADY_CAPTURED"))
            return new PayPalCaptureResult(PayPalCaptureOutcome.AlreadyCaptured, null);
        // Only these refuse the charge. A 409, for example, is another capture of the same order that is still running.
        var refused = resp.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.UnprocessableEntity;
        return new PayPalCaptureResult(refused ? PayPalCaptureOutcome.Failed : PayPalCaptureOutcome.Unknown, null);
    }

    public async Task<PayPalOrder?> GetOrderAsync(string orderId, CancellationToken ct) =>
        await GetAsync($"/v2/checkout/orders/{Uri.EscapeDataString(orderId)}", ct) is { } json ? ParseOrder(json) : null;

    /// <summary>The body of a resource; null if it does not exist.</summary>
    private async Task<string?> GetAsync(string path, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, _opt.BaseUrl + path);
        using var resp = await SendAsync(req, ct);
        if (resp.StatusCode == HttpStatusCode.NotFound)
            return null;
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadAsStringAsync(ct);
    }

    public async Task<bool> VerifyWebhookSignatureAsync(PayPalWebhookSignature signature, string webhookId, string rawEvent, CancellationToken ct)
    {
        // El evento va tal cual llegó, sin volver a serializarlo: PayPal verifica la firma sobre él.
        var body = Jose.Json(w =>
        {
            w.WriteString("auth_algo", signature.AuthAlgo);
            w.WriteString("cert_url", signature.CertUrl);
            w.WriteString("transmission_id", signature.TransmissionId);
            w.WriteString("transmission_sig", signature.TransmissionSig);
            w.WriteString("transmission_time", signature.TransmissionTime);
            w.WriteString("webhook_id", webhookId);
            w.WritePropertyName("webhook_event");
            w.WriteRawValue(rawEvent);
        });
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{_opt.BaseUrl}/v1/notifications/verify-webhook-signature")
        {
            Content = new ByteArrayContent(body) { Headers = { ContentType = new MediaTypeHeaderValue("application/json") } }
        };

        using var resp = await SendAsync(req, ct);
        if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new HttpRequestException($"PayPal refused the credentials: HTTP {(int)resp.StatusCode}", null, resp.StatusCode);
        if ((int)resp.StatusCode is >= 400 and < 500)
            return false; // encabezados o firma mal formados
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        return doc.RootElement.TryGetProperty("verification_status", out var status) && status.GetString() == "SUCCESS";
    }

    public async Task<string?> GetRefundCaptureIdAsync(string refundId, CancellationToken ct)
    {
        if (await GetAsync($"/v2/payments/refunds/{Uri.EscapeDataString(refundId)}", ct) is not { } json)
            return null;
        using var doc = JsonDocument.Parse(json);
        return UpCaptureId(doc.RootElement);
    }

    public async Task<string?> GetCaptureCustomIdAsync(string captureId, CancellationToken ct)
    {
        if (await GetAsync($"/v2/payments/captures/{Uri.EscapeDataString(captureId)}", ct) is not { } json)
            return null;
        using var doc = JsonDocument.Parse(json);
        return JsonFields.Str(doc.RootElement, "custom_id");
    }

    /// <summary>
    /// La captura de un reembolso: su enlace rel "up" apunta a /v2/payments/captures/{id}. Null si
    /// el recurso no lo trae.
    /// </summary>
    internal static string? UpCaptureId(JsonElement resource)
    {
        if (!resource.TryGetProperty("links", out var links) || links.ValueKind != JsonValueKind.Array)
            return null;
        foreach (var link in links.EnumerateArray())
        {
            if (!link.TryGetProperty("rel", out var rel) || rel.GetString() != "up"
                || !link.TryGetProperty("href", out var href)
                || !Uri.TryCreate(href.GetString(), UriKind.Absolute, out var uri))
                continue;
            var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length >= 2 && segments[^2] == "captures")
                return Uri.UnescapeDataString(segments[^1]);
        }
        return null;
    }

    /// <summary>
    /// Lee estado, custom_id, captura y monto de una orden. La respuesta de la captura y la del
    /// GET tienen la misma forma, pero el custom_id puede venir en la unidad de compra (GET) o
    /// en la captura (captura); el monto se toma de la captura completada si la hay.
    /// </summary>
    internal static PayPalOrder ParseOrder(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var status = root.TryGetProperty("status", out var s) ? s.GetString() ?? "" : "";
        string? customId = null;
        string? captureId = null;
        var pending = false;
        decimal amount = 0;
        var currency = "";

        if (root.TryGetProperty("purchase_units", out var units) && units.ValueKind == JsonValueKind.Array
            && units.GetArrayLength() > 0)
        {
            var unit = units[0];
            if (unit.TryGetProperty("custom_id", out var unitCustomId))
                customId = unitCustomId.GetString();
            if (unit.TryGetProperty("amount", out var unitAmount))
                (amount, currency) = ReadAmount(unitAmount);

            if (unit.TryGetProperty("payments", out var payments)
                && payments.TryGetProperty("captures", out var captures) && captures.ValueKind == JsonValueKind.Array)
            {
                // The COMPLETED capture or, without one, the PENDING one, of which PayPal says later whether it
                // completed. One that was refunded or declined does not count.
                JsonElement? chosen = null;
                foreach (var capture in captures.EnumerateArray())
                {
                    var captureStatus = capture.TryGetProperty("status", out var cs) ? cs.GetString() : null;
                    if (captureStatus == "COMPLETED")
                    {
                        chosen = capture;
                        pending = false;
                        break;
                    }
                    if (captureStatus == "PENDING")
                    {
                        chosen ??= capture;
                        pending = true;
                    }
                }
                if (chosen is { } c)
                {
                    captureId = !pending && c.TryGetProperty("id", out var id) ? id.GetString() : null;
                    if (customId is null && c.TryGetProperty("custom_id", out var captureCustomId))
                        customId = captureCustomId.GetString();
                    if (c.TryGetProperty("amount", out var captureAmount))
                        (amount, currency) = ReadAmount(captureAmount);
                }
            }
        }
        return new PayPalOrder(status, captureId, customId, amount, currency) { IsPending = pending };
    }

    internal static (decimal Amount, string Currency) ReadAmount(JsonElement amount) => (
        decimal.Parse(amount.GetProperty("value").GetString()!, CultureInfo.InvariantCulture),
        amount.GetProperty("currency_code").GetString() ?? "");

    private static bool HasIssue(string json, string issue)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.TryGetProperty("details", out var details)
                   && details.ValueKind == JsonValueKind.Array
                   && details.EnumerateArray().Any(d => d.TryGetProperty("issue", out var i) && i.GetString() == issue);
        }
        catch (JsonException)
        {
            return false;
        }
    }
}

/// <summary>
/// The PayPal purchase of the web portal: the server creates the order, the buyer approves it at PayPal, and the
/// server captures it, which is the charge, and credits it. The client is never trusted.
/// </summary>
public sealed class PayPalCheckoutService(
    IPayPalGateway gateway,
    StoreService store,
    TestPlayers testPlayers,
    IOptions<PayPalOptions> options,
    ILogger<PayPalCheckoutService> logger)
{
    private readonly PayPalOptions _opt = options.Value;

    public PayPalConfigDto Config() =>
        new(_opt.IsConfigured && (_opt.IsLive || testPlayers.Any), _opt.ClientId, _opt.Currency);

    public async Task<PayPalCreateOrderResponse> CreateOrderAsync(long userId, string productId, CancellationToken ct)
    {
        EnsureCanPay(userId);
        var product = store.FindProduct(productId)
                      ?? throw new GameError(400, "unknown_product", "Producto desconocido.");
        if (product.PriceUsd <= 0)
            throw new GameError(400, "not_sold_via_paypal", "Este producto no está disponible vía PayPal.");

        var orderId = await gateway.CreateOrderAsync(
            product.PriceUsd, _opt.Currency, $"BrainTrain — {product.Name}",
            customId: $"{productId}|{userId}", ct);
        return new PayPalCreateOrderResponse(orderId);
    }

    /// <summary>
    /// Charges an order and credits it, once however many times it is sent. What it sells, to whom and for how much
    /// is checked before charging, so that nobody pays for something that cannot be credited. From the charge on
    /// nothing depends on the browser any more, and there are two ways left to the credit if this one fails, or if
    /// PayPal does not have the money yet: the page sends the same order again, and PayPal sends the notice of the
    /// payment (<see cref="PayPalWebhookService"/>).
    /// </summary>
    public async Task<PurchaseResponse> CaptureAsync(long userId, string orderId, CancellationToken ct)
    {
        EnsureCanPay(userId);
        if (string.IsNullOrWhiteSpace(orderId) || orderId.Length > 64)
            throw new GameError(400, "bad_order", "Orden inválida.");

        var order = await LookUpAsync(orderId, ct) ?? throw NotCompleted();
        var product = ProductFor(userId, order);
        if (order.Status != "COMPLETED")
        {
            await store.RequirePlayerAsync(userId, ct);
            order = await ChargeAsync(orderId);
            product = ProductFor(userId, order); // what was charged is what counts: an order can be changed until then
        }
        if (!order.IsCompleted)
            throw order.IsPending ? Pending() : NotCompleted();

        return await store.GrantOnceAsync(userId, product, StorePlatform.PayPal,
            transactionId: order.CaptureId!, receipt: $"paypal:{orderId}", isTest: !_opt.IsLive, CancellationToken.None);
    }

    /// <summary>What a custom_id written by <see cref="CreateOrderAsync"/> sells, and to whom. Null: not a sale of this game.</summary>
    internal (StoreProduct Product, long UserId)? PurchaseOf(string? customId)
    {
        var parts = (customId ?? "").Split('|');
        return parts.Length == 2 && store.FindProduct(parts[0]) is { } product && long.TryParse(parts[1], out var userId)
            ? (product, userId)
            : null;
    }

    internal bool IsPaid(StoreProduct product, decimal amount, string currency) =>
        amount >= product.PriceUsd && currency.Equals(_opt.Currency, StringComparison.OrdinalIgnoreCase);

    private StoreProduct ProductFor(long userId, PayPalOrder order)
    {
        if (PurchaseOf(order.CustomId) is not { } purchase)
            throw new GameError(400, "unknown_product", "La orden no corresponde a un producto válido.");
        if (purchase.UserId != userId)
            throw new GameError(403, "wrong_user", "La orden pertenece a otra cuenta.");
        if (!IsPaid(purchase.Product, order.Amount, order.Currency))
            throw new GameError(402, "amount_mismatch", "El monto pagado no coincide con el producto.");
        return purchase.Product;
    }

    /// <summary>Captures the order. If the answer does not say what was charged, or it already was, asks for the order.</summary>
    private async Task<PayPalOrder> ChargeAsync(string orderId)
    {
        PayPalCaptureResult capture;
        try
        {
            capture = await gateway.CaptureOrderAsync(orderId, CancellationToken.None);
        }
        catch (Exception e) when (StoreErrors.IsTransient(e, CancellationToken.None))
        {
            logger.LogWarning(e, "PayPal gave no answer to the capture of the order {OrderId}: asking for the order", orderId);
            capture = new PayPalCaptureResult(PayPalCaptureOutcome.Unknown, null);
        }
        if (capture is { Outcome: PayPalCaptureOutcome.Completed, Order: { } charged })
            return charged;
        if (capture.Outcome == PayPalCaptureOutcome.Failed)
            throw NotCompleted();

        // Until the order shows as captured the charge may still appear, so it cannot be given up for lost.
        return await LookUpAsync(orderId, CancellationToken.None) is { Status: "COMPLETED" } order ? order : throw Unavailable();
    }

    private async Task<PayPalOrder?> LookUpAsync(string orderId, CancellationToken ct)
    {
        try
        {
            return await gateway.GetOrderAsync(orderId, ct);
        }
        catch (Exception e) when (StoreErrors.IsTransient(e, ct))
        {
            logger.LogWarning(e, "PayPal could not be asked for the order {OrderId}", orderId);
            throw Unavailable();
        }
    }

    /// <summary>The page forgets the order on this code, so it may only mean that there is nothing to credit.</summary>
    private static GameError NotCompleted() => new(402, "paypal_not_completed", "El pago no se completó.");

    private static GameError Pending() => new(409, "paypal_pending",
        "PayPal todavía no ha terminado de cobrar este pago. Se acreditará en cuanto termine: no pagues otra vez.");

    private static GameError Unavailable() => new(502, "paypal_unavailable",
        "No pudimos confirmar el pago con PayPal. Inténtalo de nuevo en unos minutos: no se cobra dos veces.");

    private void EnsureCanPay(long userId)
    {
        if (!_opt.IsConfigured)
            throw new GameError(503, "paypal_not_configured",
                "PayPal no está configurado en el servidor (PayPal__ClientId / PayPal__Secret).");
        if (!_opt.IsLive)
            testPlayers.Require(userId, "El pago con PayPal está en pruebas: todavía no se puede comprar con él.");
    }
}

/// <summary>
/// The notices of PayPal (C3), each verified with verify-webhook-signature (PayPal:WebhookId).
/// PAYMENT.CAPTURE.COMPLETED credits a charge that was not credited when it was made: the browser left, or the save
/// failed. REFUNDED and REVERSED (a refund, a chargeback) and DENIED (a pending charge that PayPal refused in the end)
/// take back what was credited or, if they arrive first, leave nothing to credit. Any refund, also a partial one,
/// takes back the whole product: BrainTrain makes no partial refunds. What the PayPal account charges for something
/// else is left alone.
/// </summary>
public sealed class PayPalWebhookService(
    IPayPalGateway gateway,
    PayPalCheckoutService checkout,
    StoreService store,
    IOptions<PayPalOptions> options,
    ILogger<PayPalWebhookService> logger)
{
    private const string Paid = "PAYMENT.CAPTURE.COMPLETED";
    private static readonly string[] RevokingEvents =
        ["PAYMENT.CAPTURE.REFUNDED", "PAYMENT.CAPTURE.REVERSED", "PAYMENT.CAPTURE.DENIED"];

    private readonly PayPalOptions _opt = options.Value;

    public bool IsConfigured => _opt.IsConfigured && !string.IsNullOrWhiteSpace(_opt.WebhookId);

    /// <summary>
    /// true: a real notice, dealt with or ignored on purpose (200). false: PayPal did not sign it (400). Whatever may
    /// go better another time (PayPal does not answer, a save that fails) is an error, so that PayPal sends it again.
    /// </summary>
    public async Task<bool> HandleAsync(IHeaderDictionary headers, string rawBody, CancellationToken ct)
    {
        if (!IsConfigured)
            throw new GameError(503, "paypal_webhook_not_configured",
                "El webhook de PayPal no está configurado (PayPal__ClientId, PayPal__Secret y PayPal__WebhookId).");
        if (PayPalWebhookSignature.From(headers) is not { } signature)
            return false;

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(rawBody);
        }
        catch (JsonException)
        {
            return false;
        }
        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return false;

            var verified = await CallPayPalAsync(() => gateway.VerifyWebhookSignatureAsync(signature, _opt.WebhookId, rawBody, ct), ct);
            if (!verified)
            {
                logger.LogWarning("PayPal notice with a bad signature (transmission {TransmissionId})", signature.TransmissionId);
                return false;
            }

            var type = JsonFields.Str(root, "event_type") ?? "";
            if (type != Paid && !RevokingEvents.Contains(type))
            {
                logger.LogDebug("Nothing to do for the PayPal notice {Type}", type);
                return true;
            }
            if (!root.TryGetProperty("resource", out var resource) || resource.ValueKind != JsonValueKind.Object)
            {
                logger.LogWarning("The PayPal notice {Type} has no resource", type);
                return true;
            }

            var captureId = await CaptureIdAsync(type, JsonFields.Str(root, "resource_type"), resource, ct);
            if (string.IsNullOrEmpty(captureId) || captureId.Length > 256)
            {
                logger.LogWarning("The PayPal notice {Type} does not say which capture it is about", type);
                return true;
            }
            if (type == Paid)
                await CreditAsync(captureId, resource, ct);
            else
                await RevokeAsync(type, captureId, resource, ct);
            return true;
        }
    }

    /// <summary>Credits a charge, unless it already is, which is the usual thing: the notice arrives after the page.</summary>
    private async Task CreditAsync(string captureId, JsonElement capture, CancellationToken ct)
    {
        if (checkout.PurchaseOf(JsonFields.Str(capture, "custom_id")) is not { } purchase)
        {
            logger.LogInformation("The PayPal capture {CaptureId} is not a sale of this game", captureId);
            return;
        }
        var (amount, currency) = capture.TryGetProperty("amount", out var paid) ? HttpPayPalGateway.ReadAmount(paid) : (0, "");
        if (!checkout.IsPaid(purchase.Product, amount, currency))
        {
            logger.LogError("The PayPal capture {CaptureId} of {Amount} {Currency} does not pay for {ProductId}: not credited",
                captureId, amount, currency, purchase.Product.ProductId);
            return;
        }
        try
        {
            await store.GrantOnceAsync(purchase.UserId, purchase.Product, StorePlatform.PayPal,
                captureId, receipt: $"paypal:{captureId}", isTest: !_opt.IsLive, ct);
        }
        catch (GameError e)
        {
            // Refunded already, the account is gone, or play money: the same notice again would change nothing.
            logger.LogWarning("The PayPal capture {CaptureId} was not credited to {UserId}: {Code}", captureId, purchase.UserId, e.Code);
        }
    }

    private async Task RevokeAsync(string type, string captureId, JsonElement resource, CancellationToken ct)
    {
        var outcome = await store.RevokeAsync(StorePlatform.PayPal, captureId, productId: null, recordIfUnknown: false, ct);
        // Notices do not keep an order: a sale that is refunded before it is credited must not be credited any more.
        if (outcome == RevokeOutcome.Unknown && await PurchaseOfAsync(captureId, resource, ct) is { } purchase)
            outcome = await store.RevokeAsync(
                StorePlatform.PayPal, captureId, purchase.Product.ProductId, recordIfUnknown: true, ct);
        logger.LogInformation("PayPal {Type} of the capture {CaptureId}: {Outcome}", type, captureId, outcome);
    }

    /// <summary>What the capture sold. A refund may bring a custom_id of its own, or none: then the capture is asked for.</summary>
    private async Task<(StoreProduct Product, long UserId)?> PurchaseOfAsync(string captureId, JsonElement resource, CancellationToken ct) =>
        checkout.PurchaseOf(JsonFields.Str(resource, "custom_id"))
        ?? checkout.PurchaseOf(await CallPayPalAsync(() => gateway.GetCaptureCustomIdAsync(captureId, ct), ct));

    /// <summary>COMPLETED and DENIED bring the capture; REFUNDED and REVERSED, the refund, whose "up" link is the capture.</summary>
    private async Task<string?> CaptureIdAsync(string type, string? resourceType, JsonElement resource, CancellationToken ct)
    {
        if (type is Paid or "PAYMENT.CAPTURE.DENIED" || resourceType == "capture")
            return JsonFields.Str(resource, "id");
        if (HttpPayPalGateway.UpCaptureId(resource) is { } fromLink)
            return fromLink;
        return JsonFields.Str(resource, "id") is { Length: > 0 } refundId
            ? await CallPayPalAsync(() => gateway.GetRefundCaptureIdAsync(refundId, ct), ct)
            : null;
    }

    private async Task<T> CallPayPalAsync<T>(Func<Task<T>> call, CancellationToken ct)
    {
        try
        {
            return await call();
        }
        catch (Exception e) when (StoreErrors.IsTransient(e, ct))
        {
            logger.LogWarning(e, "PayPal gave no answer while dealing with one of its notices");
            throw new GameError(502, "paypal_unavailable", "No se pudo confirmar el evento con PayPal.");
        }
    }
}
