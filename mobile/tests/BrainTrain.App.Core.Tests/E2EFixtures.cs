using BrainTrain.App.Core;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace BrainTrain.App.Core.Tests;

/// <summary>Backend BrainTrain real, en memoria, con SQLite temporal y seed completo.</summary>
public class BackendFixture : WebApplicationFactory<Program>
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"braintrain-m-{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Sqlite"] = $"Data Source={_dbPath}",
            ["Database:Provider"] = "sqlite",
            ["Game:MinSessionSeconds"] = "0",
            ["RateLimiting:GlobalPerMinute"] = "100000",
            ["RateLimiting:AuthPerMinute"] = "100000",
            ["Store:AllowTestReceipts"] = "true"
        }));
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
        try { File.Delete(_dbPath); } catch { /* best effort */ }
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
    private readonly string _id = $"test-device-{Guid.NewGuid():N}";
    public Task<string> GetDeviceIdAsync() => Task.FromResult(_id);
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

    public Task<IReadOnlyDictionary<string, string>> GetLocalizedPricesAsync(
        IEnumerable<string> productIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<string, string>>(
            productIds.Where(LocalPrices.ContainsKey).ToDictionary(id => id, id => LocalPrices[id]));

    public Task<IReadOnlyList<PlatformPurchase>> GetUnfinishedPurchasesAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<PlatformPurchase>>(Unfinished.ToList());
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
}
