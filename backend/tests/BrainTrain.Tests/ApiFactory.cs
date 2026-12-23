using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BrainTrain.Api;
using BrainTrain.Api.Services;
using BrainTrain.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace BrainTrain.Tests;

/// <summary>
/// Levanta la API completa (seed incluido) contra una base temporal única por fábrica: SQLite o,
/// si existe la variable BT_TEST_POSTGRES, una base PostgreSQL propia creada con MigrateAsync
/// (ver <see cref="TestDatabase"/>). La base se borra al desechar la fábrica.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    /// <summary>Clave del panel admin en las pruebas (32+ caracteres, como exige AdminKeyPolicy).</summary>
    public const string AdminKey = "test-admin-key-0123456789abcdef-0123456789";

    /// <summary>La base de esta fábrica (SQLite o PostgreSQL).</summary>
    public TestDatabase Database { get; } = new();

    /// <summary>Carpeta temporal de las imágenes subidas desde el admin (no ensucia wwwroot del repo).</summary>
    public string ImagesPath { get; } = Path.Combine(Path.GetTempPath(), $"braintrain-img-{Guid.NewGuid():N}");

    /// <summary>Overrides adicionales de configuración (subclases de fixture).</summary>
    protected virtual Dictionary<string, string?> ExtraSettings => [];

    /// <summary>Correos "enviados" por la API (sender falso): de aquí sacan las pruebas los códigos.</summary>
    public FakeEmailSender Emails { get; } = new();

    /// <summary>Hooks on the database calls of the API: forced races, failed saves, interleaved reads.</summary>
    public DatabaseProbe Probe { get; } = new();

    /// <summary>Moves the time of the game.</summary>
    public TestClock Clock { get; } = new();

    /// <summary>false = sin sender falso: queda el SMTP real sin configurar (email_not_configured).</summary>
    protected virtual bool UseFakeEmail => true;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        var settings = new Dictionary<string, string?>(Database.Settings)
        {
            ["Database:SeedOnStartup"] = "true",
            ["Game:MinSessionSeconds"] = "0",
            ["RateLimiting:GlobalPerMinute"] = "100000",
            ["RateLimiting:AuthPerMinute"] = "100000",
            ["Store:AllowTestReceipts"] = "true",
            // PayPal "configurado" con credenciales falsas: el gateway real se
            // sustituye por FakePayPalGateway más abajo.
            ["PayPal:ClientId"] = "test-client-id",
            ["PayPal:Secret"] = "test-secret",
            ["PayPal:WebhookId"] = FakePayPalGateway.WebhookId,
            ["Admin:Key"] = AdminKey,
            ["Admin:ImagesPath"] = ImagesPath
        };
        foreach (var (k, v) in ExtraSettings) settings[k] = v;
        builder.UseSetting("environment", "Development");
        builder.ConfigureAppConfiguration((_, cfg) =>
            cfg.AddInMemoryCollection(settings));
        builder.ConfigureServices(s =>
        {
            s.ConfigureDbContext<AppDbContext>(o => o.AddInterceptors(Probe.Interceptors));
            s.AddSingleton(sp => new GameClock(Clock, sp.GetRequiredService<IOptions<GameOptions>>()));
            s.AddSingleton<IPayPalGateway>(new FakePayPalGateway());
            if (UseFakeEmail)
                s.AddSingleton<IEmailSender>(Emails);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        // Con la API ya apagada: borra la base (SQLite: el archivo; PostgreSQL: DROP DATABASE).
        Database.Drop();
        try { if (Directory.Exists(ImagesPath)) Directory.Delete(ImagesPath, recursive: true); } catch { /* best effort */ }
    }
}

/// <summary>
/// Gateway PayPal simulado con el comportamiento de Orders v2: órdenes en memoria (aprobadas),
/// una orden se captura una sola vez, recapturarla da ORDER_ALREADY_CAPTURED y GET la devuelve
/// COMPLETED con su captura.
/// </summary>
public sealed class FakePayPalGateway : IPayPalGateway
{
    /// <summary>PayPal:WebhookId de las pruebas.</summary>
    public const string WebhookId = "WH-PRUEBA-0001";

    /// <summary>PAYPAL-TRANSMISSION-SIG que el PayPal simulado da por válida.</summary>
    public const string ValidSignature = "firma-valida-de-prueba";

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _refunds = new();
    private readonly System.Collections.Concurrent.ConcurrentQueue<string> _verifiedEvents = new();

    /// <summary>Eventos que llegaron a verify-webhook-signature, tal cual.</summary>
    public IReadOnlyList<string> VerifiedEvents => _verifiedEvents.ToList();

    /// <summary>Registra un reembolso de PayPal (GET /v2/payments/refunds/{id} → su captura).</summary>
    public void AddRefund(string refundId, string captureId) => _refunds[refundId] = captureId;

    /// <summary>La captura de una orden ya capturada.</summary>
    public string? CaptureIdOf(string orderId)
    {
        lock (_orders)
            return _orders.TryGetValue(orderId, out var o) ? o.CaptureId : null;
    }

    public Task<bool> VerifyWebhookSignatureAsync(PayPalWebhookSignature signature, string webhookId, string rawEvent, CancellationToken ct)
    {
        _verifiedEvents.Enqueue(rawEvent);
        return Task.FromResult(signature.TransmissionSig == ValidSignature && webhookId == WebhookId);
    }

    public Task<string?> GetRefundCaptureIdAsync(string refundId, CancellationToken ct) =>
        Task.FromResult(_refunds.TryGetValue(refundId, out var captureId) ? captureId : null);

    private sealed class FakeOrder(decimal amount, string currency, string customId)
    {
        public decimal Amount { get; } = amount;
        public string Currency { get; } = currency;
        public string CustomId { get; } = customId;
        public string? CaptureId { get; set; }
    }

    private readonly Dictionary<string, FakeOrder> _orders = [];
    private int _seq;
    private int _loseNextCaptureResponse;

    /// <summary>La próxima captura se hace en PayPal pero su respuesta se pierde (excepción de red).</summary>
    public void LoseNextCaptureResponse() => Interlocked.Exchange(ref _loseNextCaptureResponse, 1);

    public Task<string> CreateOrderAsync(decimal amount, string currency, string description, string customId, CancellationToken ct)
    {
        var id = $"PPORDER-{Interlocked.Increment(ref _seq)}";
        lock (_orders) _orders[id] = new FakeOrder(amount, currency, customId);
        return Task.FromResult(id);
    }

    public Task<PayPalCaptureResult> CaptureOrderAsync(string orderId, CancellationToken ct)
    {
        lock (_orders)
        {
            if (!_orders.TryGetValue(orderId, out var o))
                return Task.FromResult(new PayPalCaptureResult(PayPalCaptureOutcome.Failed, null));
            if (o.CaptureId is not null) // una orden solo se captura una vez
                return Task.FromResult(new PayPalCaptureResult(PayPalCaptureOutcome.AlreadyCaptured, null));

            o.CaptureId = $"PPCAP-{Guid.NewGuid():N}";
            if (Interlocked.Exchange(ref _loseNextCaptureResponse, 0) == 1)
                throw new HttpRequestException("Respuesta de captura perdida (simulada)");
            return Task.FromResult(new PayPalCaptureResult(PayPalCaptureOutcome.Completed, ToOrder(o)));
        }
    }

    public Task<PayPalOrder?> GetOrderAsync(string orderId, CancellationToken ct)
    {
        lock (_orders)
            return Task.FromResult(_orders.TryGetValue(orderId, out var o) ? ToOrder(o) : null);
    }

    private static PayPalOrder ToOrder(FakeOrder o) =>
        new(o.CaptureId is null ? "APPROVED" : "COMPLETED", o.CaptureId, o.CustomId, o.Amount, o.Currency);
}

/// <summary>
/// Sender de correo falso: guarda lo que la API "envía" (lo entrega EmailDispatcher en segundo
/// plano, por eso las pruebas esperan con <see cref="WaitForAsync"/>).
/// </summary>
public sealed class FakeEmailSender : IEmailSender
{
    private readonly List<EmailMessage> _sent = [];

    public bool IsConfigured => true;

    public IReadOnlyList<EmailMessage> Sent
    {
        get { lock (_sent) return _sent.ToList(); }
    }

    public Task SendAsync(EmailMessage message, CancellationToken ct)
    {
        lock (_sent) _sent.Add(message);
        return Task.CompletedTask;
    }

    /// <summary>Espera (hasta 10 s) el correo número <paramref name="nth"/> enviado a <paramref name="to"/>.</summary>
    public async Task<EmailMessage> WaitForAsync(string to, int nth = 1)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (true)
        {
            var mine = Sent.Where(m => m.To == to).ToList();
            if (mine.Count >= nth) return mine[nth - 1];
            if (DateTime.UtcNow > deadline) throw new TimeoutException($"No llegó el correo {nth} a {to}.");
            await Task.Delay(20);
        }
    }

    /// <summary>El código de 6 dígitos que trae el correo.</summary>
    public static string CodeIn(EmailMessage message) =>
        System.Text.RegularExpressions.Regex.Match(message.Body, @"\b\d{6}\b").Value;
}

/// <summary>Sin SMTP configurado: la recuperación por correo queda desactivada.</summary>
public class NoEmailApiFactory : ApiFactory
{
    protected override bool UseFakeEmail => false;
}

/// <summary>Variante con solo 2 vidas máximas para probar el agotamiento rápido.</summary>
public class SmallLivesApiFactory : ApiFactory
{
    protected override Dictionary<string, string?> ExtraSettings =>
        new() { ["Game:MaxLives"] = "2" };
}

public static class TestClientExtensions
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    public static async Task<T> ReadAs<T>(this HttpResponseMessage resp)
    {
        var body = await resp.Content.ReadAsStringAsync();
        Assert.True(resp.IsSuccessStatusCode, $"HTTP {(int)resp.StatusCode}: {body}");
        return JsonSerializer.Deserialize<T>(body, Json)!;
    }

    public static Task<HttpResponseMessage> PostJson<T>(this HttpClient client, string url, T body) =>
        client.PostAsync(url, JsonContent.Create(body, options: Json));

    /// <summary>Crea una cuenta de invitado nueva y deja el token puesto en el cliente.</summary>
    public static async Task<AuthResponse> NewGuestAsync(this HttpClient client, string? name = null)
    {
        var resp = await client.PostJson("/api/v1/auth/guest",
            new GuestRequest($"device-{Guid.NewGuid():N}", name));
        var auth = await resp.ReadAs<AuthResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return auth;
    }
}
