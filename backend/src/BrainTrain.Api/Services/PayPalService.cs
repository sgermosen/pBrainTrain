using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using BrainTrain.Domain;
using Microsoft.Extensions.Options;

namespace BrainTrain.Api.Services;

/// <summary>Cómo terminó el pedido de captura de una orden a PayPal.</summary>
public enum PayPalCaptureOutcome
{
    /// <summary>Capturada ahora; la respuesta trae la orden.</summary>
    Completed,
    /// <summary>ORDER_ALREADY_CAPTURED: ya estaba capturada (reintento o captura anterior sin respuesta).</summary>
    AlreadyCaptured,
    /// <summary>No se sabe cómo terminó (5xx, timeout): PayPal pudo capturarla igual; hay que consultarla.</summary>
    Unknown,
    /// <summary>Rechazada: tarjeta declinada, orden inexistente o sin aprobar, etc.</summary>
    Failed
}

/// <summary>Lo que importa de una orden de PayPal para acreditarla (de la captura o de GET /v2/checkout/orders/{id}).</summary>
public sealed record PayPalOrder(string Status, string? CaptureId, string? CustomId, decimal Amount, string Currency)
{
    public bool IsCompleted => Status == "COMPLETED" && !string.IsNullOrEmpty(CaptureId);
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
}

/// <summary>Implementación real contra api-m(.sandbox).paypal.com con OAuth client-credentials.</summary>
public sealed class HttpPayPalGateway(HttpClient http, IOptions<PayPalOptions> options) : IPayPalGateway
{
    private readonly PayPalOptions _opt = options.Value;
    private string? _token;
    private DateTime _tokenExpiresUtc;
    private readonly SemaphoreSlim _tokenGate = new(1, 1);

    private async Task<string> GetTokenAsync(CancellationToken ct)
    {
        if (_token is not null && _tokenExpiresUtc > DateTime.UtcNow.AddMinutes(1))
            return _token;

        await _tokenGate.WaitAsync(ct);
        try
        {
            if (_token is not null && _tokenExpiresUtc > DateTime.UtcNow.AddMinutes(1))
                return _token;

            using var req = new HttpRequestMessage(HttpMethod.Post, $"{_opt.BaseUrl}/v1/oauth2/token")
            {
                Content = new FormUrlEncodedContent([new KeyValuePair<string, string>("grant_type", "client_credentials")])
            };
            req.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_opt.ClientId}:{_opt.Secret}")));

            using var resp = await http.SendAsync(req, ct);
            resp.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            _token = doc.RootElement.GetProperty("access_token").GetString()!;
            _tokenExpiresUtc = DateTime.UtcNow.AddSeconds(doc.RootElement.GetProperty("expires_in").GetInt32());
            return _token;
        }
        finally
        {
            _tokenGate.Release();
        }
    }

    public async Task<string> CreateOrderAsync(decimal amount, string currency, string description, string customId, CancellationToken ct)
    {
        var token = await GetTokenAsync(ct);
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
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var resp = await http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        return doc.RootElement.GetProperty("id").GetString()!;
    }

    public async Task<PayPalCaptureResult> CaptureOrderAsync(string orderId, CancellationToken ct)
    {
        var token = await GetTokenAsync(ct);
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{_opt.BaseUrl}/v2/checkout/orders/{Uri.EscapeDataString(orderId)}/capture")
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json")
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var resp = await http.SendAsync(req, ct);
        var json = await resp.Content.ReadAsStringAsync(ct);
        if (resp.IsSuccessStatusCode)
        {
            var order = ParseOrder(json);
            return new PayPalCaptureResult(order.IsCompleted ? PayPalCaptureOutcome.Completed : PayPalCaptureOutcome.Failed, order);
        }
        if (HasIssue(json, "ORDER_ALREADY_CAPTURED"))
            return new PayPalCaptureResult(PayPalCaptureOutcome.AlreadyCaptured, null);
        // Error del lado de PayPal o de la red intermedia: la captura pudo haberse hecho igual.
        if ((int)resp.StatusCode >= 500 || resp.StatusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests)
            return new PayPalCaptureResult(PayPalCaptureOutcome.Unknown, null);
        return new PayPalCaptureResult(PayPalCaptureOutcome.Failed, null);
    }

    public async Task<PayPalOrder?> GetOrderAsync(string orderId, CancellationToken ct)
    {
        var token = await GetTokenAsync(ct);
        using var req = new HttpRequestMessage(HttpMethod.Get, $"{_opt.BaseUrl}/v2/checkout/orders/{Uri.EscapeDataString(orderId)}");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var resp = await http.SendAsync(req, ct);
        if (resp.StatusCode == HttpStatusCode.NotFound)
            return null;
        resp.EnsureSuccessStatusCode();
        return ParseOrder(await resp.Content.ReadAsStringAsync(ct));
    }

    public async Task<bool> VerifyWebhookSignatureAsync(PayPalWebhookSignature signature, string webhookId, string rawEvent, CancellationToken ct)
    {
        var token = await GetTokenAsync(ct);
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
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var resp = await http.SendAsync(req, ct);
        if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            _token = null; // credenciales vencidas o revocadas: el próximo intento pide otro token
            throw new HttpRequestException($"PayPal rechazó las credenciales: HTTP {(int)resp.StatusCode}", null, resp.StatusCode);
        }
        if ((int)resp.StatusCode is >= 400 and < 500)
            return false; // encabezados o firma mal formados
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        return doc.RootElement.TryGetProperty("verification_status", out var status) && status.GetString() == "SUCCESS";
    }

    public async Task<string?> GetRefundCaptureIdAsync(string refundId, CancellationToken ct)
    {
        var token = await GetTokenAsync(ct);
        using var req = new HttpRequestMessage(HttpMethod.Get, $"{_opt.BaseUrl}/v2/payments/refunds/{Uri.EscapeDataString(refundId)}");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var resp = await http.SendAsync(req, ct);
        if (resp.StatusCode == HttpStatusCode.NotFound)
            return null;
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        return UpCaptureId(doc.RootElement);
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
                // Se acredita una captura COMPLETED o, si no hay, una PENDING (si PayPal después la niega
                // llega PAYMENT.CAPTURE.DENIED y se revoca). Una reembolsada o rechazada no cuenta.
                JsonElement? chosen = null;
                foreach (var capture in captures.EnumerateArray())
                {
                    var captureStatus = capture.TryGetProperty("status", out var cs) ? cs.GetString() : null;
                    if (captureStatus == "COMPLETED")
                    {
                        chosen = capture;
                        break;
                    }
                    if (captureStatus == "PENDING")
                        chosen ??= capture;
                }
                if (chosen is { } c)
                {
                    captureId = c.TryGetProperty("id", out var id) ? id.GetString() : null;
                    if (customId is null && c.TryGetProperty("custom_id", out var captureCustomId))
                        customId = captureCustomId.GetString();
                    if (c.TryGetProperty("amount", out var captureAmount))
                        (amount, currency) = ReadAmount(captureAmount);
                }
            }
        }
        return new PayPalOrder(status, captureId, customId, amount, currency);
    }

    private static (decimal Amount, string Currency) ReadAmount(JsonElement amount) => (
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
/// Flujo de compra vía PayPal para el portal web: crear orden → aprobar en la
/// UI de PayPal → capturar y acreditar en el servidor (nunca se confía en el cliente).
/// </summary>
public sealed class PayPalCheckoutService(
    IPayPalGateway gateway,
    StoreService store,
    IOptions<PayPalOptions> options,
    ILogger<PayPalCheckoutService> logger)
{
    private readonly PayPalOptions _opt = options.Value;

    public PayPalConfigDto Config() => new(_opt.IsConfigured, _opt.ClientId, _opt.Currency, _opt.Mode);

    public async Task<PayPalCreateOrderResponse> CreateOrderAsync(long userId, string productId, CancellationToken ct)
    {
        EnsureConfigured();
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
    /// Captura y acredita UNA sola vez (idempotente). Si PayPal responde ORDER_ALREADY_CAPTURED
    /// (un reintento, o una captura anterior cuya respuesta se perdió) o no se sabe cómo terminó
    /// la llamada (5xx, corte de red, timeout), se consulta la orden con GET
    /// /v2/checkout/orders/{id}: si está COMPLETED y coinciden usuario, monto y producto, se
    /// acredita solo si esa captura aún no se acreditó. Repetir la captura devuelve lo que ya se
    /// acreditó, sin volver a sumarlo.
    /// </summary>
    public async Task<PurchaseResponse> CaptureAsync(long userId, string orderId, CancellationToken ct)
    {
        EnsureConfigured();
        if (string.IsNullOrWhiteSpace(orderId) || orderId.Length > 64)
            throw new GameError(400, "bad_order", "Orden inválida.");

        var order = await CaptureOrLookUpAsync(orderId, ct);
        if (order is not { IsCompleted: true })
            throw new GameError(402, "paypal_not_completed", "El pago no se completó.");

        // El custom_id viene de NUESTRA creación de orden vía la API de PayPal (no del cliente).
        var parts = (order.CustomId ?? "").Split('|');
        var product = parts.Length == 2 ? store.FindProduct(parts[0]) : null;
        if (product is null || !long.TryParse(parts[1], out var orderUserId))
            throw new GameError(400, "unknown_product", "La orden no corresponde a un producto válido.");
        if (orderUserId != userId)
            throw new GameError(403, "wrong_user", "La orden pertenece a otra cuenta.");
        if (order.Amount < product.PriceUsd || !order.Currency.Equals(_opt.Currency, StringComparison.OrdinalIgnoreCase))
            throw new GameError(402, "amount_mismatch", "El monto pagado no coincide con el producto.");

        // La captura de PayPal es la transacción: el índice único (Platform, TransactionId) y
        // GrantOnceAsync garantizan una sola acreditación aunque lleguen reintentos simultáneos.
        return await store.GrantOnceAsync(userId, product, StorePlatform.PayPal,
            transactionId: order.CaptureId!, receipt: $"paypal:{orderId}", ct);
    }

    /// <summary>Captura la orden o, si no se sabe cómo quedó, la consulta en PayPal.</summary>
    private async Task<PayPalOrder?> CaptureOrLookUpAsync(string orderId, CancellationToken ct)
    {
        PayPalCaptureResult capture;
        try
        {
            capture = await gateway.CaptureOrderAsync(orderId, ct);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            // Se perdió la respuesta: PayPal pudo haber capturado igual.
            logger.LogWarning(e, "Captura PayPal de la orden {OrderId} sin respuesta; se consulta la orden", orderId);
            capture = new PayPalCaptureResult(PayPalCaptureOutcome.Unknown, null);
        }

        if (capture.Outcome is PayPalCaptureOutcome.Completed or PayPalCaptureOutcome.Failed)
            return capture.Order;

        try
        {
            return await gateway.GetOrderAsync(orderId, ct);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogWarning(e, "No se pudo consultar la orden PayPal {OrderId}", orderId);
            throw new GameError(502, "paypal_unavailable",
                "No pudimos confirmar el pago con PayPal. Inténtalo de nuevo en unos minutos: no se cobra dos veces.");
        }
    }

    private void EnsureConfigured()
    {
        if (!_opt.IsConfigured)
            throw new GameError(503, "paypal_not_configured",
                "PayPal no está configurado en el servidor (PayPal__ClientId / PayPal__Secret).");
    }
}

/// <summary>
/// Webhook de PayPal (C3): verifica cada evento con verify-webhook-signature (PayPal:WebhookId) y
/// revoca la captura en PAYMENT.CAPTURE.REFUNDED o REVERSED (reembolso, contracargo) y en
/// PAYMENT.CAPTURE.DENIED (una captura pendiente que PayPal terminó negando). Cualquier reembolso,
/// también uno parcial, retira el producto entero: BrainTrain no hace reembolsos parciales.
/// Solo se revocan capturas que BrainTrain acreditó: la cuenta de PayPal puede cobrar otras cosas.
/// </summary>
public sealed class PayPalWebhookService(
    IPayPalGateway gateway,
    StoreService store,
    IOptions<PayPalOptions> options,
    ILogger<PayPalWebhookService> logger)
{
    internal static readonly string[] RevokingEvents =
        ["PAYMENT.CAPTURE.REFUNDED", "PAYMENT.CAPTURE.REVERSED", "PAYMENT.CAPTURE.DENIED"];

    private readonly PayPalOptions _opt = options.Value;

    public bool IsConfigured => _opt.IsConfigured && !string.IsNullOrWhiteSpace(_opt.WebhookId);

    /// <summary>
    /// true = evento auténtico, procesado o ignorado a propósito (200); false = no viene firmado por
    /// PayPal (400). Si PayPal no responde → 502 paypal_unavailable y PayPal lo reintenta.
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
                logger.LogWarning("Webhook de PayPal con firma inválida (transmisión {TransmissionId})", signature.TransmissionId);
                return false;
            }

            var type = AppleSignedDataVerifier.Str(root, "event_type");
            if (type is null || !RevokingEvents.Contains(type))
            {
                logger.LogDebug("Evento {Type} de PayPal sin acción", type);
                return true;
            }
            if (!root.TryGetProperty("resource", out var resource) || resource.ValueKind != JsonValueKind.Object)
            {
                logger.LogWarning("Evento {Type} de PayPal sin recurso", type);
                return true;
            }

            var captureId = await CaptureIdAsync(type, AppleSignedDataVerifier.Str(root, "resource_type"), resource, ct);
            if (string.IsNullOrEmpty(captureId) || captureId.Length > 256)
            {
                logger.LogWarning("Evento {Type} de PayPal: no se pudo saber a qué captura corresponde", type);
                return true;
            }
            var outcome = await store.RevokeAsync(StorePlatform.PayPal, captureId, productId: null, recordIfUnknown: false, ct);
            logger.LogInformation("PayPal {Type} de la captura {CaptureId}: {Outcome}", type, captureId, outcome);
            return true;
        }
    }

    /// <summary>DENIED trae la captura; REFUNDED y REVERSED, el reembolso (la captura va en su enlace "up").</summary>
    private async Task<string?> CaptureIdAsync(string type, string? resourceType, JsonElement resource, CancellationToken ct)
    {
        if (type == "PAYMENT.CAPTURE.DENIED" || resourceType == "capture")
            return AppleSignedDataVerifier.Str(resource, "id");
        if (HttpPayPalGateway.UpCaptureId(resource) is { } fromLink)
            return fromLink;
        return AppleSignedDataVerifier.Str(resource, "id") is { Length: > 0 } refundId
            ? await CallPayPalAsync(() => gateway.GetRefundCaptureIdAsync(refundId, ct), ct)
            : null;
    }

    private async Task<T> CallPayPalAsync<T>(Func<Task<T>> call, CancellationToken ct)
    {
        try
        {
            return await call();
        }
        catch (Exception e) when (e is HttpRequestException or JsonException || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            logger.LogWarning(e, "PayPal no respondió al procesar un webhook");
            throw new GameError(502, "paypal_unavailable", "No se pudo confirmar el evento con PayPal.");
        }
    }
}
