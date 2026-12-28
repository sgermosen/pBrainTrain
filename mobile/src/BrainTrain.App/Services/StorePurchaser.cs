using BrainTrain.App.Core;
using Plugin.InAppBilling;

namespace BrainTrain.App.Services;

/// <summary>
/// The real store, through Plugin.InAppBilling: Google Play Billing 9 on Android, StoreKit 2 on iOS and Mac Catalyst.
/// Of what the game sells, the coins are used up and the golden ticket is owned for good. Nothing is closed before
/// <see cref="FinalizeAsync"/> or <see cref="AcknowledgeAsync"/>: on iOS, Money.cs turns off <c>FinishAllTransactions</c>
/// so that StoreKit does not do it by itself.
/// </summary>
public sealed class StorePurchaser : IPlatformPurchaser
{
    /// <summary>The client of Google does one thing for each connection, so everything goes one by one.</summary>
    private static readonly SemaphoreSlim Gate = new(1, 1);

    /// <summary>With the Play Store updating itself nobody answers the plugin, and everybody else would wait behind it for ever.</summary>
    private static readonly TimeSpan ConnectPatience = TimeSpan.FromSeconds(30);

    private static readonly IReadOnlyDictionary<string, string> NoPrices = new Dictionary<string, string>();

    public Task<PlatformPurchase?> BuyAsync(string productId, CancellationToken ct = default) =>
        WithBillingAsync<PlatformPurchase?>(async billing =>
        {
            InAppBillingPurchase? purchase;
            try
            {
                purchase = await billing.PurchaseAsync(productId, ItemType.InAppPurchaseConsumable, cancellationToken: ct);
            }
            catch (InAppBillingPurchaseException e) when (e.PurchaseError == PurchaseError.UserCancelled)
            {
                return null;
            }
            // null: the store did not give the purchase back. If it was charged, the next question about purchases finds it.
            return purchase is null ? null : ToPlatformPurchase(purchase, productId);
        }, ct);

    public Task FinalizeAsync(PlatformPurchase purchase, CancellationToken ct = default) =>
        WithBillingAsync(async billing =>
        {
            try
            {
                // On Android this acknowledges it too.
                if (!await billing.ConsumePurchaseAsync(purchase.ProductId, purchase.Token, ct))
                    throw new PurchaseFailedException("The store did not close the purchase.");
            }
            catch (InAppBillingPurchaseException e) when (e.PurchaseError == PurchaseError.NotOwned)
            {
                // It was closed before: there is nothing left to do.
            }
            return true;
        }, ct);

    public Task AcknowledgeAsync(PlatformPurchase purchase, CancellationToken ct = default) =>
        WithBillingAsync(async billing =>
        {
            var ended = await billing.FinalizePurchaseAsync([purchase.Token], ct);
            if (!ended.Any(one => one.Success))
                throw new PurchaseFailedException("The store did not take note of the purchase.");
            return true;
        }, ct);

    public async Task<IReadOnlyDictionary<string, string>> GetLocalizedPricesAsync(
        IEnumerable<string> productIds, CancellationToken ct = default)
    {
        var ids = productIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToArray();
        if (ids.Length == 0)
            return NoPrices;
        try
        {
            return await WithBillingAsync<IReadOnlyDictionary<string, string>>(async billing =>
            {
                billing.IgnoreInvalidProducts = true; // on iOS, one that is not for sale yet would leave the others without a price
                var products = await billing.GetProductInfoAsync(ItemType.InAppPurchase, ids, ct);
                return products
                    .Where(p => !string.IsNullOrWhiteSpace(p.ProductId) && !string.IsNullOrWhiteSpace(p.LocalizedPrice))
                    .GroupBy(p => p.ProductId)
                    .ToDictionary(g => g.Key, g => g.First().LocalizedPrice);
            }, ct);
        }
        catch (PurchaseFailedException)
        {
            return NoPrices;
        }
    }

    public Task<IReadOnlyList<PlatformPurchase>> GetPurchasesAsync(bool restore, CancellationToken ct = default) =>
        WithBillingAsync<IReadOnlyList<PlatformPurchase>>(async billing =>
        {
#if !ANDROID
            InAppBillingPurchaseException? notSynced = null;
            if (restore && billing is InAppBillingImplementation apple)
            {
                try { await apple.SyncPurchasesAsync(ct); }
                catch (InAppBillingPurchaseException e) { notSynced = e; } // the password was not given, or there is no network
            }
#endif
            // Android: what is not consumed, so also what is owned for good. iOS (StoreKit 2): what is not finished and
            // what is owned for good.
            var purchases = (await billing.GetPurchasesAsync(ItemType.InAppPurchase, ct))
                .Where(p => p.State is PurchaseState.Purchased or PurchaseState.PaymentPending or PurchaseState.Deferred)
                .Select(p => ToPlatformPurchase(p, p.ProductId ?? string.Empty))
                .ToList();
#if !ANDROID
            if (notSynced is not null && purchases.Count == 0)
                throw notSynced; // nobody knows whether there is something
#endif
            return purchases;
        }, ct);

    private static PlatformPurchase ToPlatformPurchase(InAppBillingPurchase p, string fallbackProductId)
    {
#if ANDROID
        // One made with a promotional code has no order: then the token is all there is.
        var token = p.PurchaseToken ?? string.Empty;
        var id = string.IsNullOrEmpty(p.Id) ? token : p.Id;
#else
        var id = p.TransactionIdentifier ?? p.Id ?? string.Empty;
        var token = id; // Transaction.finish() is called for it
#endif
        return new PlatformPurchase(id, token)
        {
            ProductId = string.IsNullOrEmpty(p.ProductId) ? fallbackProductId : p.ProductId,
            IsPending = p.State != PurchaseState.Purchased, // only what the store says that is charged can be given
            IsAcknowledged = p.IsAcknowledged == true
        };
    }

    /// <summary>Connects, asks and disconnects. Whatever the plugin throws comes out as <see cref="PurchaseFailedException"/>.</summary>
    private static async Task<T> WithBillingAsync<T>(Func<IInAppBilling, Task<T>> action, CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        IInAppBilling? billing = null;
        try
        {
            billing = CrossInAppBilling.Current;
            if (!await billing.ConnectAsync(true, ct).WaitAsync(ConnectPatience, ct))
                throw new PurchaseFailedException("The store did not let the app in.");
            return await action(billing);
        }
        catch (InAppBillingPurchaseException e)
        {
            throw new PurchaseFailedException($"{e.PurchaseError}: {e.Message}", e) { AlreadyOwned = e.PurchaseError == PurchaseError.AlreadyOwned };
        }
        // Nobody answered, Play Console does not have the product, or the phone has no store.
        catch (Exception e) when (e is TimeoutException or ArgumentException or NotSupportedException)
        {
            throw new PurchaseFailedException(e.Message, e);
        }
        finally
        {
            if (billing is not null)
            {
                try { await billing.DisconnectAsync(CancellationToken.None); }
                catch (InAppBillingPurchaseException) { /* what was asked is done, or has failed by itself */ }
            }
            Gate.Release();
        }
    }
}
