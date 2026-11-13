using BrainTrain.App.Core;
using Plugin.InAppBilling;

namespace BrainTrain.App.Services;

/// <summary>
/// Compras reales con Plugin.InAppBilling: Google Play Billing 9 en Android y StoreKit 2 en iOS y
/// Mac Catalyst. Todos los productos son consumibles (el Premium mensual/anual suma días en el
/// servidor) y se cierran —consumir en Android, terminar la transacción en iOS— solo en
/// <see cref="FinalizeAsync"/>, que la app llama después de que el servidor acreditó la compra.
/// En iOS, MauiProgram apaga <c>FinishAllTransactions</c> para que StoreKit no las termine antes.
/// </summary>
public sealed class StorePurchaser : IPlatformPurchaser
{
    // El BillingClient de Android admite una operación por conexión: se serializa todo.
    private static readonly SemaphoreSlim Gate = new(1, 1);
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
#if ANDROID
            var token = purchase.Receipt;       // purchaseToken: consumir también la reconoce
#else
            var token = purchase.TransactionId; // StoreKit 2: Transaction.finish() de ese id
#endif
            try
            {
                if (!await billing.ConsumePurchaseAsync(purchase.ProductId, token, ct))
                    throw new PurchaseFailedException(PurchaseFailure.Unknown, "La tienda no cerró la compra.");
            }
            catch (InAppBillingPurchaseException e) when (e.PurchaseError == PurchaseError.NotOwned)
            {
                // Ya estaba consumida/terminada: no queda nada por cerrar.
            }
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
            return await WithBillingAsync<IReadOnlyList<PlatformPurchase>>(async billing =>
            {
                // Android: compras sin consumir. iOS (StoreKit 2): transacciones sin terminar. Como todo
                // es consumible, lo que aparece aquí está pagado y pendiente de canje o de cierre.
                var owned = await billing.GetPurchasesAsync(ItemType.InAppPurchase, ct);
                return owned
                    .Where(p => p.State is PurchaseState.Purchased or PurchaseState.PaymentPending or PurchaseState.Deferred)
                    .Select(p => ToPlatformPurchase(p, p.ProductId ?? string.Empty))
                    .ToList();
            }, ct);
        }
        catch (PurchaseFailedException)
        {
            return []; // se reintenta en la próxima apertura de la tienda
        }
    }

    /// <summary>Contrato de recibos con el servidor (PurchaseRequest).</summary>
    private static PlatformPurchase ToPlatformPurchase(InAppBillingPurchase p, string fallbackProductId)
    {
        var productId = string.IsNullOrEmpty(p.ProductId) ? fallbackProductId : p.ProductId;
        var pending = p.State is PurchaseState.PaymentPending or PurchaseState.Deferred or PurchaseState.Purchasing;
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
        return new PlatformPurchase(PlatformName, transactionId, receipt) { ProductId = productId, IsPending = pending };
    }

    /// <summary>Conecta, ejecuta y desconecta, traduciendo los errores del plugin a <see cref="PurchaseFailedException"/>.</summary>
    private static async Task<T> WithBillingAsync<T>(Func<IInAppBilling, Task<T>> action, CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        IInAppBilling? billing = null;
        try
        {
            billing = CrossInAppBilling.Current;
            if (!await billing.ConnectAsync(true, ct))
                throw new PurchaseFailedException(PurchaseFailure.StoreUnavailable, "No se pudo conectar con la tienda.");
            return await action(billing);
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
