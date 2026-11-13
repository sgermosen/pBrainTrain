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
                JsonElement? chosen = null;
                foreach (var capture in captures.EnumerateArray())
                {
                    chosen ??= capture;
                    if (capture.TryGetProperty("status", out var cs) && cs.GetString() == "COMPLETED")
                    {
                        chosen = capture;
                        break;
                    }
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
