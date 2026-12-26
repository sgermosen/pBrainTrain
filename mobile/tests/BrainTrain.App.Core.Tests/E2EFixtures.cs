using BrainTrain.App.Core;
using EmailMessage = BrainTrain.Api.Services.EmailMessage;
using IEmailSender = BrainTrain.Api.Services.IEmailSender;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BrainTrain.App.Core.Tests;

/// <summary>Backend BrainTrain real, en memoria, con SQLite temporal y seed completo.</summary>
public class BackendFixture : WebApplicationFactory<Program>
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"braintrain-m-{Guid.NewGuid():N}.db");

    /// <summary>Correos que "envía" el backend (sender falso): de aquí salen los códigos de recuperación.</summary>
    public CapturingEmailSender Emails { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Sqlite"] = $"Data Source={_dbPath}",
            ["Database:Provider"] = "sqlite",
            ["Game:MinSessionSeconds"] = "0",
            ["RateLimiting:GlobalPerMinute"] = "100000",
            ["RateLimiting:AddressPerMinute"] = "100000",
            ["RateLimiting:AuthPerMinute"] = "100000",
            ["RateLimiting:PurchasesPerMinute"] = "100000",
            ["RateLimiting:NewAccountsPerDay"] = "100000",
            ["Store:AllowTestReceipts"] = "true"
        }));
        // Sin SMTP en las pruebas: el sender falso guarda los correos (recuperar la contraseña, A6).
        builder.ConfigureServices(s => s.AddSingleton<IEmailSender>(Emails));
    }

    /// <summary>ApiClient de la app apuntando al backend en memoria.</summary>
    public ApiClient NewApiClient(out ITokenStore store)
    {
        store = new InMemoryTokenStore();
        return new ApiClient(CreateClient(), store);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        // El pool de Microsoft.Data.Sqlite deja el archivo abierto: sin esto no se borra en Windows.
        SqliteConnection.ClearPool(new SqliteConnection($"Data Source={_dbPath}"));
        try { File.Delete(_dbPath); } catch { /* best effort */ }
    }
}

/// <summary>
/// Sender de correo falso del backend de pruebas: guarda lo que la API "envía" (lo entrega EmailDispatcher
/// en segundo plano, por eso se espera con <see cref="WaitForCodeAsync"/>).
/// </summary>
public sealed class CapturingEmailSender : IEmailSender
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

    /// <summary>Espera (hasta 10 s) el correo número <paramref name="nth"/> a <paramref name="to"/> y devuelve su código de 6 dígitos.</summary>
    public async Task<string> WaitForCodeAsync(string to, int nth = 1)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (true)
        {
            var mine = Sent.Where(m => m.To == to).ToList();
            if (mine.Count >= nth)
                return System.Text.RegularExpressions.Regex.Match(mine[nth - 1].Body, @"\b\d{6}\b").Value;
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException($"No llegó el correo {nth} a {to}.");
            await Task.Delay(20);
        }
    }
}

// ----------------------------- dobles de prueba -----------------------------

public sealed class FakeNav : INavigationService
{
    public List<string> Routes { get; } = [];
    public Task GoToAsync(string route) { Routes.Add(route); return Task.CompletedTask; }
    public Task GoBackAsync() { Routes.Add("<back>"); return Task.CompletedTask; }
}

public sealed class FakeDevice : IDeviceIdentity
{
    private string _id = $"test-device-{Guid.NewGuid():N}";

    /// <summary>Cuántas veces se rotó el identificador.</summary>
    public int Rotations { get; private set; }

    public Task<string> GetDeviceIdAsync() => Task.FromResult(_id);

    public Task<string> RotateAsync()
    {
        Rotations++;
        _id = $"test-device-{Guid.NewGuid():N}";
        return Task.FromResult(_id);
    }
}

/// <summary>Navegador simulado: registra las páginas que la app pidió abrir.</summary>
public sealed class FakeLinkOpener : ILinkOpener
{
    public List<Uri> Opened { get; } = [];
    public bool Succeeds { get; set; } = true;

    public Task<bool> OpenAsync(Uri url)
    {
        Opened.Add(url);
        return Task.FromResult(Succeeds);
    }
}

/// <summary>Portapapeles simulado.</summary>
public sealed class FakeClipboard : IClipboardService
{
    public string? Text { get; private set; }

    public Task SetTextAsync(string text)
    {
        Text = text;
        return Task.CompletedTask;
    }
}

public sealed class FakeReminders : IReminderScheduler
{
    public TimeSpan? Scheduled { get; private set; }
    public bool Cancelled { get; private set; }
    public Task ScheduleDailyAsync(TimeSpan localTime, string title, string message)
    { Scheduled = localTime; return Task.CompletedTask; }
    public Task CancelAllAsync() { Cancelled = true; Scheduled = null; return Task.CompletedTask; }
    public Task<bool> RequestPermissionAsync() => Task.FromResult(true);
}

/// <summary>
/// Tienda nativa simulada: genera recibos de prueba que el backend acepta en dev ("TEST-OK") y
/// registra qué compras se cerraron, para comprobar que solo se cierran tras el canje del servidor.
/// </summary>
public sealed class FakePurchaser : IPlatformPurchaser
{
    /// <summary>Lo que devolverá la próxima compra (null = usuario canceló). Por defecto, un recibo válido.</summary>
    public Func<string, PlatformPurchase?> NextPurchase { get; set; } =
        productId => new PlatformPurchase(StorePlatforms.Test, $"tx-{Guid.NewGuid():N}", "TEST-OK") { ProductId = productId };

    /// <summary>Si se fija, la compra nativa falla con este motivo.</summary>
    public PurchaseFailure? FailWith { get; set; }

    public List<PlatformPurchase> Finalized { get; } = [];
    public List<PlatformPurchase> Acknowledged { get; } = [];
    public List<PlatformPurchase> Unfinished { get; } = [];
    public Dictionary<string, string> LocalPrices { get; } = [];
    public int Bought { get; private set; }

    public Task<PlatformPurchase?> BuyAsync(string productId, CancellationToken ct = default)
    {
        if (FailWith is { } reason)
            throw new PurchaseFailedException(reason);
        Bought++;
        var purchase = NextPurchase(productId);
        if (purchase is not null)
            Unfinished.Add(purchase); // pagada y abierta hasta que la app la cierre
        return Task.FromResult(purchase);
    }

    public Task FinalizeAsync(PlatformPurchase purchase, CancellationToken ct = default)
    {
        Finalized.Add(purchase);
        Unfinished.RemoveAll(p => p.TransactionId == purchase.TransactionId);
        return Task.CompletedTask;
    }

    public Task AcknowledgeAsync(PlatformPurchase purchase, CancellationToken ct = default)
    {
        Acknowledged.Add(purchase);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyDictionary<string, string>> GetLocalizedPricesAsync(
        IEnumerable<string> productIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<string, string>>(
            productIds.Where(LocalPrices.ContainsKey).ToDictionary(id => id, id => LocalPrices[id]));

    public Task<IReadOnlyList<PlatformPurchase>> GetUnfinishedPurchasesAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<PlatformPurchase>>(Unfinished.ToList());

    public Task<IReadOnlyList<PlatformPurchase>> GetPurchasesAsync(bool restore, CancellationToken ct = default) =>
        GetUnfinishedPurchasesAsync(ct);
}

/// <summary>Anuncios simulados: el recompensado devuelve <see cref="Result"/> (por defecto, visto completo).</summary>
public sealed class FakeAds : IAdService
{
    public bool BannerEnabled { get; set; }
    public bool RewardedEnabled { get; set; } = true;
    public RewardedAdResult Result { get; set; } = RewardedAdResult.Earned;
    public int RewardedShown { get; private set; }
    public string? LastSsvUserId { get; private set; }
    public List<bool> InterstitialRequests { get; } = [];

    public Task<RewardedAdResult> ShowRewardedAdAsync(string ssvUserId, CancellationToken ct = default)
    {
        RewardedShown++;
        LastSsvUserId = ssvUserId;
        return Task.FromResult(Result);
    }

    public Task ShowInterstitialIfDueAsync(bool userSeesAds, CancellationToken ct = default)
    {
        InterstitialRequests.Add(userSeesAds);
        return Task.CompletedTask;
    }

    public void PrepareVideo(AdAudience audience) => throw new InvalidOperationException("the videos of the game have their own tests");

    public Task<RewardedAdResult> ShowVideoAsync(AdAudience audience, Action showing, Action earned, CancellationToken hurry) =>
        throw new InvalidOperationException("the videos of the game have their own tests");
}
