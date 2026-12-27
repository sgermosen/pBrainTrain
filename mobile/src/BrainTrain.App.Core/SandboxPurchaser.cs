#if DEBUG
using System.Text.Json;

namespace BrainTrain.App.Core;

/// <summary>
/// A made-up store, only in Debug: nothing is charged and nobody signs in anywhere. The products of the old pages are
/// given by the backend, which in development takes the receipt "TEST-OK" (Store:AllowTestReceipts). Those of the game
/// need no server and behave as in a real store: what is used up stays open until it is closed, what is owned for good
/// stays for ever, and both outlive the app. The real one is StorePurchaser.
/// </summary>
public sealed class SandboxPurchaser(IAppPreferences prefs) : IPlatformPurchaser
{
    public const string Key = "bt.sandbox.purchases";

    private List<PlatformPurchase> Purchases
    {
        get => JsonSerializer.Deserialize<List<PlatformPurchase>>(prefs.Get(Key) ?? "[]") ?? [];
        set => prefs.Set(Key, JsonSerializer.Serialize(value));
    }

    public Task<PlatformPurchase?> BuyAsync(string productId, CancellationToken ct = default)
    {
        var purchase = new PlatformPurchase(StorePlatforms.Test, $"sandbox-{Guid.NewGuid():N}", "TEST-OK") { ProductId = productId };
        if (!ClassicProducts.Has(productId))
        {
            if (Purchases.Exists(p => p.ProductId == productId))
                throw new PurchaseFailedException(PurchaseFailure.AlreadyOwned);
            Purchases = [.. Purchases, purchase];
        }
        return Task.FromResult<PlatformPurchase?>(purchase);
    }

    public Task FinalizeAsync(PlatformPurchase purchase, CancellationToken ct = default)
    {
        Purchases = [.. Purchases.Where(p => p.TransactionId != purchase.TransactionId)];
        return Task.CompletedTask;
    }

    public Task AcknowledgeAsync(PlatformPurchase purchase, CancellationToken ct = default)
    {
        Purchases = [.. Purchases.Select(p => p.TransactionId == purchase.TransactionId ? p with { IsAcknowledged = true } : p)];
        return Task.CompletedTask;
    }

    /// <summary>The old pages show the price of the server; for the game, the ones that were decided, each saying that it is a test.</summary>
    public Task<IReadOnlyDictionary<string, string>> GetLocalizedPricesAsync(
        IEnumerable<string> productIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<string, string>>(
            productIds.Where(id => !ClassicProducts.Has(id)).ToDictionary(id => id, id => $"US${(id == "coins_300" ? "0.99" : "2.99")} (prueba)"));

    public Task<IReadOnlyList<PlatformPurchase>> GetUnfinishedPurchasesAsync(CancellationToken ct = default) =>
        GetPurchasesAsync(restore: false, ct);

    public Task<IReadOnlyList<PlatformPurchase>> GetPurchasesAsync(bool restore, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<PlatformPurchase>>(Purchases);
}
#endif
