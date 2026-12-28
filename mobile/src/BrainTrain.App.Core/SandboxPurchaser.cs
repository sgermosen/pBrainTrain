#if DEBUG
using System.Text.Json;

namespace BrainTrain.App.Core;

/// <summary>
/// A made-up store, only in Debug: nothing is charged and nobody signs in anywhere. It behaves as a real one: what is
/// used up stays open until it is closed, what is owned for good stays for ever, and both outlive the app. The real one
/// is StorePurchaser.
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
        if (Purchases.Exists(p => p.ProductId == productId))
            throw new PurchaseFailedException($"{productId} is already owned.") { AlreadyOwned = true };
        var id = $"sandbox-{Guid.NewGuid():N}";
        var purchase = new PlatformPurchase(id, id) { ProductId = productId };
        Purchases = [.. Purchases, purchase];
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

    /// <summary>The prices that were decided, each saying that it is a test.</summary>
    public Task<IReadOnlyDictionary<string, string>> GetLocalizedPricesAsync(
        IEnumerable<string> productIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<string, string>>(
            productIds.ToDictionary(id => id, id => $"US${(id == "coins_300" ? "0.99" : "2.99")} (prueba)"));

    public Task<IReadOnlyList<PlatformPurchase>> GetPurchasesAsync(bool restore, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<PlatformPurchase>>(Purchases);
}
#endif
