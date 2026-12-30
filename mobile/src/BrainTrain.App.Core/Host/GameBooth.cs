using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace BrainTrain.App.Core.Host;

/// <summary>
/// The money of the game: the page on one side, the store and the ads on the other. The page gives what was bought or
/// earned, because the progress is its own, and this makes sure that nothing is lost on the way. The page may die behind
/// an ad that covers it, and the app with it, so what was paid or watched is told to every page that says <c>stock</c>
/// until the progress has it, and only then the store closes it. One for the whole life of the app: each page that says
/// hello comes in with a visit of its own. The contract is at the top of game/js/host.js.
/// </summary>
/// <param name="store">null in an app whose game has videos and sells nothing.</param>
/// <param name="prefs">Keeps what a video owes, apart from the progress: only a page writes there.</param>
/// <param name="onUi">Runs an action on the UI thread, which owns everything here and asks the store and the ads.</param>
/// <param name="ages">null where the store has no age to tell.</param>
public sealed class GameBooth(
    IPlatformPurchaser? store, IAdService ads, ProgressKeeper progress, IAppPreferences prefs, Action<Action> onUi, TimeProvider? clock = null,
    IStoreAges? ages = null)
{
    /// <summary>Whoever is younger is offered nothing. The page has the same age, for what the player says (AGES, in game/js/engine/world.js).</summary>
    public const int YoungestBuyer = 13;

    /// <summary>From the touch of the player to the first image of the video.</summary>
    public static readonly TimeSpan VideoPatience = TimeSpan.FromSeconds(15);

    /// <summary>A video that has not ended after this never will, and the page cannot wait for ever.</summary>
    public static readonly TimeSpan LongestVideo = TimeSpan.FromMinutes(10);

    public static readonly TimeSpan StorePatience = TimeSpan.FromSeconds(15);

    /// <summary>Apple may ask for the password on the way.</summary>
    public static readonly TimeSpan RestorePatience = TimeSpan.FromMinutes(3);

    public const string OwedKey = "bt.game.video.owed";

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    /// <summary>What the store has said until now. The next time that it is asked it may be busy, or out of reach.</summary>
    private readonly Dictionary<string, string> _prices = [];

    /// <summary>The purchases that the store has closed, or is closing, since the app began.</summary>
    private readonly HashSet<string> _closed = [];

    /// <summary>The page on the screen. The ones before it are not heard any more, nor told anything.</summary>
    private Visit? _page;

    private bool _asking;
    private bool _askAgain;

    // The page that waits for the end of each thing. There is one of each at a time: who asks for another gets the end of it.
    private Visit? _watching;
    private Visit? _buying;
    private Visit? _restoring;

    /// <summary>Ends the wait for the last video that was asked for.</summary>
    private CancellationTokenSource? _hurry;

    /// <summary>What is being bought.</summary>
    private string? _product;

    /// <summary>The last video that was asked for.</summary>
    private Task<RewardedAdResult>? _video;

    /// <summary>A video was watched, and no progress has what it gives yet. It outlives the app, that may die with the ad still on the screen.</summary>
    private bool Owed
    {
        get => prefs.Get(OwedKey) is not null;
        set => prefs.Set(OwedKey, value ? "1" : null);
    }
    private Visit? _owedTo;

    public Funding Funding => new(ads.RewardedEnabled, store is not null);

    /// <summary>A page of the game says hello: it takes the place of the one before.</summary>
    /// <param name="say">Hands a message to that page.</param>
    /// <returns>What has to hear every <see cref="PageMessage.Money"/> and every <see cref="PageMessage.Save"/> of that page, on the UI thread.</returns>
    public Action<PageMessage> Enter(Action<string> say)
    {
        var page = _page = new Visit(say) { Open = ages is null };
        return message =>
        {
            if (page == _page)
                Hear(page, message);
        };
    }

    private void Hear(Visit page, PageMessage message)
    {
        switch (message)
        {
            case PageMessage.Save save:
                page.Saved = save.Data;
                if (_owedTo == page)
                    (Owed, _owedTo) = (false, null);
                break;
            case PageMessage.Stock stock:
                // What is owned for good is never used up, whatever the lists say.
                page.Stock = store is null ? new([], []) : new(stock.Once, [.. stock.Many.Except(stock.Once)]);
                if (Owed && _owedTo != page && _video is not { IsCompleted: false }) // one that is still on is paid when it ends
                    PayVideo();
                _askAgain = true;
                if (!_asking)
                    _ = AskStoreAsync();
                break;
            case PageMessage.Age age:
                page.Audience = age.Audience;
                if (page.Open)
                    ads.PrepareVideo(age.Audience);
                break;
            case PageMessage.Video when page is { Stock: not null, Open: true, Audience: { } audience }:
                if (MustStart(ref _watching, page))
                    _ = WatchAsync(audience);
                break;
            case PageMessage.Video:
                Tell(page, HostMessage.Video("none"));
                break;
            case PageMessage.Drop when page == _watching:
                _watching = null;
                _hurry!.Cancel();
                break;
            case PageMessage.Buy buy when page is { Open: true, Audience: not null } && page.Sells(buy.Product) && (_buying is null || buy.Product == _product):
                if (MustStart(ref _buying, page))
                    _ = BuyAsync(_product = buy.Product);
                break;
            case PageMessage.Buy buy:
                Tell(page, HostMessage.Sold(buy.Product, "failed"));
                break;
            case PageMessage.Restore when page is { Stock: not null, Audience: not null }:
                if (MustStart(ref _restoring, page))
                    _ = RestoreAsync();
                break;
            case PageMessage.Restore:
                Tell(page, HostMessage.Restored(null));
                break;
            // The save that had it may have got lost, and closing it then would leave nobody who knows of it.
            case PageMessage.Granted granted when page.Offers.TryGetValue(granted.Receipt, out var offer) && page.HasGiven(granted.Receipt):
                page.Offers.Remove(granted.Receipt);
                if (_closed.Add(granted.Receipt))
                    _ = CloseAsync(offer);
                break;
        }
    }

    /// <summary>The page waits for the end from now on.</summary>
    /// <returns>false if it was already on its way.</returns>
    private static bool MustStart(ref Visit? waiting, Visit page)
    {
        var free = waiting is null;
        waiting = page;
        return free;
    }

    /// <summary>
    /// What is on sale, and then what is still open or owned: what is paid is theirs, whatever the store says of their age.
    /// A stock that comes meanwhile is answered next.
    /// </summary>
    private async Task AskStoreAsync()
    {
        _asking = true;
        while (_askAgain && _page is { Stock: { } stock } page)
        {
            _askAgain = false;
            string[] products = [.. stock.Many, .. stock.Once];

            if (ages is not null)
            {
                page.Open = await IsOldEnoughAsync(ages);
                if (page is { Open: true, Audience: { } audience })
                    ads.PrepareVideo(audience);
            }
            if (page.Open)
            {
                var prices = await AnswerAsync(StorePatience, async (store, ct) => await store.GetLocalizedPricesAsync(products, ct));
                await Ui;
                if (prices is not null)
                    foreach (var (product, price) in prices)
                        _prices[product] = price;
                var priced = products.Where(_prices.ContainsKey).Select(product => (product, _prices[product])).ToList();
                if (ads.RewardedEnabled || priced.Count > 0)
                    Tell(page, HostMessage.Booth(ads.RewardedEnabled, priced));
            }

            var purchases = await PurchasesAsync(restore: false);
            await Ui;
            Offer(page, purchases ?? []);
        }
        _asking = false;
    }

    /// <summary>
    /// Where the law makes the store tell the age, it has to say that they are old enough. Anywhere else, and with a store
    /// that does not know how to answer, the game goes by what the player says when it asks them.
    /// </summary>
    private async Task<bool> IsOldEnoughAsync(IStoreAges ages)
    {
        var mustTell = await AnswerAsync(StorePatience, ages.MustTellAsync);
        await Ui;
        if (!mustTell)
            return true;
        var atLeast = await AnswerAsync(StorePatience, ages.GetAtLeastAsync);
        await Ui;
        return atLeast >= YoungestBuyer;
    }

    private async Task BuyAsync(string product)
    {
        var (why, charged) = await SellAsync(product);
        await Ui;
        if (charged is not null)
        {
            // A pack that the page gave before and the store could not close: it is told again to be closed, and nothing was bought.
            var given = _page!.UsesUp(product) && _page.HasGiven(charged.TransactionId);
            if (Offer(_page, [charged]) == 0 || given)
                why = "failed";
        }
        Tell(_buying, HostMessage.Sold(product, why));
        _buying = null;
    }

    private async Task<(string Why, PlatformPurchase? Charged)> SellAsync(string product)
    {
        try
        {
            var purchase = await store!.BuyAsync(product); // without a store nothing is ours to sell
            return purchase is null ? ("cancelled", null) : EndOf(purchase);
        }
        catch (PurchaseFailedException e) when (e.AlreadyOwned)
        {
            // Paid before and never given, or owned for good. Nothing is charged again.
            await Ui;
            var before = (await PurchasesAsync(restore: false))?.Where(p => p.ProductId == product).MinBy(p => p.IsPending);
            return before is null ? ("failed", null) : EndOf(before);
        }
        catch (Exception e)
        {
            Note(e);
            return ("failed", null);
        }

        static (string, PlatformPurchase?) EndOf(PlatformPurchase purchase) => purchase.IsPending ? ("pending", null) : ("done", purchase);
    }

    private async Task RestoreAsync()
    {
        var purchases = await PurchasesAsync(restore: true);
        await Ui;
        int? found = purchases is null ? null : Offer(_restoring!, purchases);
        Tell(_restoring, HostMessage.Restored(found));
        _restoring = null;
    }

    /// <summary>
    /// Tells the page every purchase of the game that is charged. It may be told more than once: the page gives each
    /// receipt one time only.
    /// </summary>
    /// <returns>How many were told.</returns>
    private int Offer(Visit page, IEnumerable<PlatformPurchase> purchases)
    {
        var told = 0;
        foreach (var purchase in purchases)
        {
            var (product, receipt) = (purchase.ProductId, purchase.TransactionId);
            if (purchase.IsPending || !page.Sells(product) || (page.UsesUp(product) && _closed.Contains(receipt)))
                continue;
            page.Offers[receipt] = new(purchase, page.UsesUp(product));
            Tell(page, HostMessage.Bought(product, receipt));
            told++;
        }
        return told;
    }

    /// <summary>The page has given it. If anything fails here it stays open, and the next stock tells it again.</summary>
    private async Task CloseAsync(Offered offer)
    {
        var (purchase, usedUp) = offer;
        var kept = await progress.IsKeptAsync();
        await Ui;
        var closed = kept && await AnswerAsync(StorePatience, async (store, ct) =>
        {
            if (usedUp)
                await store.FinalizeAsync(purchase, ct);
            else if (!purchase.IsAcknowledged)
                await store.AcknowledgeAsync(purchase, ct);
            return true;
        });
        await Ui;
        if (!closed)
            _closed.Remove(purchase.TransactionId);
    }

    private async Task WatchAsync(AdAudience audience)
    {
        var hurry = _hurry = new CancellationTokenSource(VideoPatience, _clock);
        var video = _video = ads.ShowVideoAsync(audience, () => hurry.CancelAfter(LongestVideo), () => Owed = true, hurry.Token);
        var end = RewardedAdResult.Unavailable;
        try
        {
            end = await video.WaitAsync(hurry.Token);
        }
        catch (Exception)
        {
            // Nobody waits for it now, but it may have begun in that very moment: who watches it to its end is paid.
            _ = video.ContinueWith(late =>
            {
                if (late.IsCompletedSuccessfully && late.Result == RewardedAdResult.Earned)
                    onUi(PayVideo);
            }, TaskScheduler.Default);
        }
        await Ui;
        if (end == RewardedAdResult.Earned)
            PayVideo();
        else if (hurry == _hurry)
            Tell(_watching, HostMessage.Video(end == RewardedAdResult.Dismissed ? "closed" : "none"));
        if (hurry == _hurry) // otherwise this one was dropped, and who waits now waits for the next one
            _watching = null;
        if (end != RewardedAdResult.Unavailable)
            ads.PrepareVideo(audience);
    }

    /// <summary>
    /// The page that asked for the video may be gone, so it is the one on the screen who hears of it: now, or when it
    /// says what it sells. It hears it once; if it dies before it saves, the next one hears it too.
    /// </summary>
    private void PayVideo()
    {
        Owed = true;
        if (_page is not { Stock: not null } page)
            return;
        _owedTo = page;
        Tell(page, HostMessage.Video("seen"));
    }

    private void Tell(Visit? page, string message)
    {
        if (page == _page)
            page?.Say(message);
    }

    /// <returns>null if the store did not answer.</returns>
    private Task<IReadOnlyList<PlatformPurchase>?> PurchasesAsync(bool restore) =>
        AnswerAsync(restore ? RestorePatience : StorePatience, async (store, ct) => await store.GetPurchasesAsync(restore, ct));

    /// <returns>What the store answers; <c>default</c> if there is none, it fails or it takes too long.</returns>
    private Task<T?> AnswerAsync<T>(TimeSpan patience, Func<IPlatformPurchaser, CancellationToken, Task<T>> ask) =>
        store is null ? Task.FromResult<T?>(default) : AnswerAsync(patience, ct => ask(store, ct));

    private async Task<T?> AnswerAsync<T>(TimeSpan patience, Func<CancellationToken, Task<T>> ask)
    {
        using var hurry = new CancellationTokenSource(patience, _clock);
        try
        {
            return await ask(hurry.Token).WaitAsync(hurry.Token);
        }
        catch (Exception e)
        {
            Note(e);
            return default;
        }
    }

    private static void Note(Exception error) => Debug.WriteLine($"[Booth] {error.GetType().Name}: {error.Message}");

    /// <summary>What comes after awaiting it runs on the UI thread, whatever thread the answer came on.</summary>
    private UiTurn Ui => new(onUi);

    private readonly struct UiTurn(Action<Action> onUi) : INotifyCompletion
    {
        public bool IsCompleted => false;
        public UiTurn GetAwaiter() => this;
        public void OnCompleted(Action continuation) => onUi(continuation);
        public void GetResult() { }
    }

    /// <summary>One page of the game, from its hello to the hello of the next one.</summary>
    private sealed class Visit(Action<string> say)
    {
        public Action<string> Say { get; } = say;

        /// <summary>null until it asks what there is. A page that never does must not hear of money: a child plays.</summary>
        public PageMessage.Stock? Stock { get; set; }

        /// <summary>null until the player says how old they are. Nothing is shown nor sold before that.</summary>
        public AdAudience? Audience { get; set; }

        /// <summary>The store has nothing against offering them something. With a store that tells ages, false until it answers.</summary>
        public bool Open { get; set; }

        /// <summary>The last copy of the progress that it has handed over.</summary>
        public string Saved { get; set; } = "";

        /// <summary>The purchases that it was told and has not given yet, by receipt.</summary>
        public Dictionary<string, Offered> Offers { get; } = [];

        public bool Sells(string product) => Stock is { } stock && (stock.Once.Contains(product) || stock.Many.Contains(product));
        public bool UsesUp(string product) => Stock is { } stock && stock.Many.Contains(product);

        /// <summary>The page writes in its progress the receipt of everything that it gives.</summary>
        public bool HasGiven(string receipt) => Saved.Contains($"\"{receipt}\"", StringComparison.Ordinal);
    }

    private sealed record Offered(PlatformPurchase Purchase, bool UsedUp);
}
