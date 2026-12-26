using BrainTrain.App.Core;
using Plugin.InAppBilling;

namespace BrainTrain.App.Services;

/// <summary>
/// The real store, through Plugin.InAppBilling: Google Play Billing 9 on Android, StoreKit 2 on iOS and Mac Catalyst.
/// All that the old pages sell is used up (Premium adds days in the server); of what the game sells, the golden ticket
/// is owned for good. Nothing is closed before <see cref="FinalizeAsync"/> or <see cref="AcknowledgeAsync"/>: on iOS,
/// MauiProgram turns off <c>FinishAllTransactions</c> so that StoreKit does not do it by itself.
/// </summary>
public sealed class StorePurchaser : IPlatformPurchaser
{
    // El BillingClient de Android admite una operación por conexión: se serializa todo.
    private static readonly SemaphoreSlim Gate = new(1, 1);

    /// <summary>With the Play Store updating itself nobody answers the plugin, and everybody else would wait behind it for ever.</summary>
    private static readonly TimeSpan ConnectPatience = TimeSpan.FromSeconds(30);

    private static readonly IReadOnlyDictionary<string, string> NoPrices = new Dictionary<string, string>();

#if ANDROID
    private const string PlatformName = StorePlatforms.GooglePlay;
#else
    private const string PlatformName = StorePlatforms.AppStore;
#endif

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
            // null: la tienda no devolvió la compra (si se cobró, la recuperación la encuentra después).
            return purchase is null ? null : ToPlatformPurchase(purchase, productId);
        }, ct);

    public Task FinalizeAsync(PlatformPurchase purchase, CancellationToken ct = default) =>
        WithBillingAsync(async billing =>
        {
            try
            {
                // On Android this acknowledges it too.
                if (!await billing.ConsumePurchaseAsync(purchase.ProductId, TokenOf(purchase), ct))
                    throw new PurchaseFailedException(PurchaseFailure.Unknown, "The store did not close the purchase.");
            }
            catch (InAppBillingPurchaseException e) when (e.PurchaseError == PurchaseError.NotOwned)
            {
                // Ya estaba consumida/terminada: no queda nada por cerrar.
            }
            return true;
        }, ct);

    public Task AcknowledgeAsync(PlatformPurchase purchase, CancellationToken ct = default) =>
        WithBillingAsync(async billing =>
        {
            var ended = await billing.FinalizePurchaseAsync([TokenOf(purchase)], ct);
            if (!ended.Any(one => one.Success))
                throw new PurchaseFailedException(PurchaseFailure.Unknown, "The store did not take note of the purchase.");
            return true;
        }, ct);

    /// <summary>What the store calls a purchase when it is closed.</summary>
    private static string TokenOf(PlatformPurchase purchase) =>
#if ANDROID
        purchase.Receipt; // purchaseToken
#else
        purchase.TransactionId; // the id that Transaction.finish() is called for
#endif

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
            return NoPrices; // la tienda no respondió: la app muestra el PriceHint del servidor
        }
    }

    public async Task<IReadOnlyList<PlatformPurchase>> GetUnfinishedPurchasesAsync(CancellationToken ct = default)
    {
        try
        {
            return await GetPurchasesAsync(restore: false, ct);
        }
        catch (PurchaseFailedException)
        {
            return []; // se reintenta en la próxima apertura de la tienda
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

    /// <summary>Contrato de recibos con el servidor (PurchaseRequest).</summary>
    private static PlatformPurchase ToPlatformPurchase(InAppBillingPurchase p, string fallbackProductId)
    {
        var productId = string.IsNullOrEmpty(p.ProductId) ? fallbackProductId : p.ProductId;
#if ANDROID
        // GooglePlay: TransactionId = orderId; Receipt = purchaseToken.
        // Una compra con código promocional no trae orderId: entonces va el purchaseToken.
        var receipt = p.PurchaseToken ?? string.Empty;
        var transactionId = string.IsNullOrEmpty(p.Id) ? receipt : p.Id;
#else
        // AppStore: TransactionId = transactionId de StoreKit; Receipt = JWS firmado de la transacción.
        var transactionId = p.TransactionIdentifier ?? p.Id ?? string.Empty;
        var receipt = p.PurchaseToken ?? string.Empty;
#endif
        return new PlatformPurchase(PlatformName, transactionId, receipt)
        {
            ProductId = productId,
            IsPending = p.State != PurchaseState.Purchased, // only what the store says that is charged can be given
            IsAcknowledged = p.IsAcknowledged == true
        };
    }

    /// <summary>Conecta, ejecuta y desconecta, traduciendo los errores del plugin a <see cref="PurchaseFailedException"/>.</summary>
    private static async Task<T> WithBillingAsync<T>(Func<IInAppBilling, Task<T>> action, CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        IInAppBilling? billing = null;
        try
        {
            billing = CrossInAppBilling.Current;
            if (!await billing.ConnectAsync(true, ct).WaitAsync(ConnectPatience, ct))
                throw new PurchaseFailedException(PurchaseFailure.StoreUnavailable, "No se pudo conectar con la tienda.");
            return await action(billing);
        }
        catch (TimeoutException e)
        {
            throw new PurchaseFailedException(PurchaseFailure.StoreUnavailable, e.Message, e);
        }
        catch (InAppBillingPurchaseException e)
        {
            throw new PurchaseFailedException(Translate(e.PurchaseError), e.Message, e);
        }
        catch (ArgumentException e)
        {
            // Android: el producto no existe en Play Console.
            throw new PurchaseFailedException(PurchaseFailure.ProductUnavailable, e.Message, e);
        }
        catch (NotSupportedException e)
        {
            throw new PurchaseFailedException(PurchaseFailure.StoreUnavailable, e.Message, e);
        }
        finally
        {
            if (billing is not null)
            {
                try { await billing.DisconnectAsync(CancellationToken.None); }
                catch (InAppBillingPurchaseException) { /* desconectar nunca debe romper la compra */ }
            }
            Gate.Release();
        }
    }

    private static PurchaseFailure Translate(PurchaseError error) => error switch
    {
        PurchaseError.AlreadyOwned => PurchaseFailure.AlreadyOwned,
        PurchaseError.ItemUnavailable or PurchaseError.InvalidProduct or PurchaseError.ProductRequestFailed
            => PurchaseFailure.ProductUnavailable,
        PurchaseError.BillingUnavailable or PurchaseError.AppStoreUnavailable or PurchaseError.ServiceUnavailable
            or PurchaseError.ServiceDisconnected or PurchaseError.FeatureNotSupported or PurchaseError.DeveloperError
            or PurchaseError.AppleTermsConditionsChanged
            => PurchaseFailure.StoreUnavailable,
        PurchaseError.PaymentNotAllowed => PurchaseFailure.NotAllowed,
        PurchaseError.NetworkError or PurchaseError.ServiceTimeout => PurchaseFailure.Network,
        _ => PurchaseFailure.Unknown
    };
}
