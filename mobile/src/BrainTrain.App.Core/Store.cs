namespace BrainTrain.App.Core;

/// <summary>A purchase as its store tells it.</summary>
/// <param name="TransactionId">The purchase itself, and the receipt that the page of the game writes down: the order of Google, the transaction of Apple.</param>
/// <param name="Token">What its store closes it by: the purchase token of Google; for Apple, the transaction again.</param>
public sealed record PlatformPurchase(string TransactionId, string Token)
{
    /// <summary>What was bought: a recovered purchase has nobody else to say it.</summary>
    public string ProductId { get; init; } = string.Empty;

    /// <summary>
    /// The payment is not confirmed yet (cash in Play, "Ask to Buy" in iOS): nothing is given for it until the store,
    /// asked again later, says that it is charged.
    /// </summary>
    public bool IsPending { get; init; }

    /// <summary>The store already knows that what is owned for good was given. Only Google says it.</summary>
    public bool IsAcknowledged { get; init; }
}

/// <summary>The store could not do what it was asked.</summary>
public sealed class PurchaseFailedException(string message, Exception? inner = null) : Exception(message, inner)
{
    /// <summary>It was paid before and is still open, or it is owned for good.</summary>
    public bool AlreadyOwned { get; init; }
}

/// <summary>
/// The store of the phone (Google Play Billing / StoreKit 2; in Debug, made-up purchases). A purchase is closed ONLY
/// after what was bought is given and safe, so that nothing that breaks halfway takes the money and gives nothing.
/// </summary>
public interface IPlatformPurchaser
{
    /// <summary>Opens the payment screen of the store. null = the user cancelled.</summary>
    /// <exception cref="PurchaseFailedException">The store could not finish the purchase.</exception>
    Task<PlatformPurchase?> BuyAsync(string productId, CancellationToken ct = default);

    /// <summary>Closes a purchase that is used up (consumed on Android, finished on iOS): it can be bought again.</summary>
    /// <exception cref="PurchaseFailedException">The store could not close it: it stays open and is found again.</exception>
    Task FinalizeAsync(PlatformPurchase purchase, CancellationToken ct = default);

    /// <summary>
    /// Tells the store that what is owned for good was given. It stays owned: another phone of the same person finds it.
    /// Google gives the money back after three days without this.
    /// </summary>
    /// <exception cref="PurchaseFailedException">The store could not take note: it stays open and is found again.</exception>
    Task AcknowledgeAsync(PlatformPurchase purchase, CancellationToken ct = default);

    /// <summary>The price of each product as the store writes it (e.g. "RD$ 59.00"). Never throws: without an answer, empty.</summary>
    Task<IReadOnlyDictionary<string, string>> GetLocalizedPricesAsync(IEnumerable<string> productIds, CancellationToken ct = default);

    /// <summary>Everything that this person has in the store: pending, charged and not closed, and owned for good.</summary>
    /// <param name="restore">
    /// The player asked for it with a button. Apple looks again in its servers then, and may ask for the password, so it
    /// is never done without that.
    /// </param>
    /// <exception cref="PurchaseFailedException">The store did not answer, which is not the same as having nothing.</exception>
    Task<IReadOnlyList<PlatformPurchase>> GetPurchasesAsync(bool restore, CancellationToken ct = default);
}
