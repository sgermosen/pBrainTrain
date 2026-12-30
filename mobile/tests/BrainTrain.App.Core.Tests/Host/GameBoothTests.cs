using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using BrainTrain.App.Core.Host;

namespace BrainTrain.App.Core.Tests.Host;

/// <summary>The money of the game, through the same bridge and with the same messages as in the app.</summary>
public class GameBoothTests : ProgressFolder
{
    private const string Stock = """{"t":"stock","once":["golden_ticket"],"many":["coins_300","coins_1000"]}""";
    private const string Adult = """{"t":"age","band":"adult"}""";
    private const string Teen = """{"t":"age","band":"teen"}""";
    private const string Video = """{"t":"video"}""";
    private const string Drop = """{"t":"drop"}""";
    private const string Restore = """{"t":"restore"}""";
    private static string Buy(string product) => $$"""{"t":"buy","product":"{{product}}"}""";
    private static string Granted(string receipt) => $$"""{"t":"granted","receipt":"{{receipt}}"}""";

    /// <summary>A store that does what each test says, and writes down what it is asked to do.</summary>
    private sealed class Store : IPlatformPurchaser
    {
        public Dictionary<string, string> Prices { get; } = new() { ["coins_300"] = "US$0.99", ["coins_1000"] = "US$2.99", ["golden_ticket"] = "RD$ 180.00" };
        public List<PlatformPurchase> Purchases { get; } = [];
        public List<string> Done { get; } = [];
        public List<string> Asked { get; } = [];
        public Func<string, Task<PlatformPurchase?>> Sell { get; set; } = _ => throw new NotImplementedException();

        /// <summary>What it does instead of answering a question, and instead of closing a purchase.</summary>
        public Func<Task>? Trouble { get; set; }
        public Func<Task>? TroubleClosing { get; set; }

        /// <summary>Google says which purchases were acknowledged. Apple never does.</summary>
        public bool SaysAcknowledged { get; set; } = true;

        public void Charge(string product, string receipt) => Purchases.Add(Purchase(product, receipt));

        /// <summary>The next purchase goes well.</summary>
        public void WillCharge(string receipt) => Sell = product => { Charge(product, receipt); return Task.FromResult<PlatformPurchase?>(Purchases[^1]); };

        public Task<PlatformPurchase?> BuyAsync(string productId, CancellationToken ct = default) => Sell(productId);

        public async Task FinalizeAsync(PlatformPurchase purchase, CancellationToken ct = default)
        {
            Done.Add($"use up {purchase.TransactionId}");
            if (TroubleClosing is not null) await TroubleClosing();
            Purchases.Remove(purchase);
        }

        public async Task AcknowledgeAsync(PlatformPurchase purchase, CancellationToken ct = default)
        {
            Done.Add($"acknowledge {purchase.TransactionId}");
            if (TroubleClosing is not null) await TroubleClosing();
            Purchases[Purchases.IndexOf(purchase)] = purchase with { IsAcknowledged = SaysAcknowledged };
        }

        public async Task<IReadOnlyDictionary<string, string>> GetLocalizedPricesAsync(IEnumerable<string> productIds, CancellationToken ct = default)
        {
            Asked.Add($"prices of {string.Join(' ', productIds)}");
            if (Trouble is not null) await Trouble();
            return productIds.Where(Prices.ContainsKey).ToDictionary(id => id, id => Prices[id]);
        }

        public async Task<IReadOnlyList<PlatformPurchase>> GetPurchasesAsync(bool restore, CancellationToken ct = default)
        {
            Asked.Add(restore ? "restore" : "purchases");
            if (Trouble is not null) await Trouble();
            return [.. Purchases];
        }
    }

    /// <summary>Ads whose videos stay on the screen until the test ends them.</summary>
    private sealed class Ads : IAdService
    {
        private TaskCompletionSource<RewardedAdResult> _screen = new();

        public bool RewardedEnabled { get; set; } = true;
        public List<string> Asked { get; } = [];
        public Action Showing { get; private set; } = () => { };
        public Action Earned { get; private set; } = () => { };
        public CancellationToken Hurry { get; private set; }

        public void PrepareVideo(AdAudience audience) => Asked.Add($"prepare {audience}");

        public Task<RewardedAdResult> ShowVideoAsync(AdAudience audience, Action showing, Action earned, CancellationToken hurry)
        {
            Asked.Add($"show {audience}");
            (_screen, Showing, Earned, Hurry) = (new(), showing, earned, hurry);
            return _screen.Task;
        }

        public void End(RewardedAdResult result) => _screen.SetResult(result);
        public void Break(Exception error) => _screen.SetException(error);
    }

    /// <summary>A store that knows how old the player is, in a place where the law makes it tell.</summary>
    private sealed class Ages : IStoreAges
    {
        public bool Law { get; set; } = true;
        public int? AtLeast { get; set; }
        public List<string> Asked { get; } = [];

        /// <summary>What it does instead of answering whether there is a law, and instead of telling the age.</summary>
        public Func<Task>? Trouble { get; set; }
        public Func<Task>? TroubleTelling { get; set; }

        public async Task<bool> MustTellAsync(CancellationToken ct = default)
        {
            Asked.Add("law");
            if (Trouble is not null) await Trouble();
            return Law;
        }

        public async Task<int?> GetAtLeastAsync(CancellationToken ct = default)
        {
            Asked.Add("age");
            if (TroubleTelling is not null) await TroubleTelling();
            return AtLeast;
        }
    }

    private static PlatformPurchase Purchase(string product, string receipt, bool pending = false) =>
        new(receipt, $"token of {receipt}") { ProductId = product, IsPending = pending };

    private readonly Phone _phone = new();
    private readonly TestClock _clock = new();
    private readonly Store _store = new();
    private readonly Ads _ads = new();
    private readonly InMemoryPreferences _prefs = new();
    private readonly ProgressKeeper _progress;
    private readonly Action<Action> _onUi;
    private GameBooth _booth;
    private GameBridge? _page;
    private readonly List<string> _given = [];
    private int _saves;
    private string _saved = "";

    public GameBoothTests() : this(atOnce: false) { }

    protected GameBoothTests(bool atOnce)
    {
        _progress = new ProgressKeeper(new ProgressFiles(Folder));
        _onUi = atOnce ? _phone.OnMainThread : _phone.OnUi;
        StartApp();
    }

    [MemberNotNull(nameof(_booth))]
    private void StartApp(IStoreAges? ages = null)
    {
        _booth = new GameBooth(_store, _ads, _progress, _prefs, _onUi, _clock, ages);
        OpenPage();
    }

    public override void Dispose()
    {
        _progress.Flush(Patience); // a folder that is being written to cannot be deleted
        base.Dispose();
    }

    /// <summary>A new page takes the place of the one there was, that never gets another turn. GamePage does the same.</summary>
    private void OpenPage()
    {
        GameBridge page = null!;
        page = new GameBridge(_phone, _progress, action => _phone.OnUi(() => { if (_page == page) action(); }), "android", "1.0.0", _booth);
        _page = page;
        _phone.Told.Clear();
        Say("""{"t":"hello"}""");
        Until(() => _phone.Told.Count > 0);
        _phone.Told.Clear();
    }

    private void Say(string message) { _page!.Receive(message); _phone.RunUi(); }

    private void Say(params string[] messages) => Array.ForEach(messages, Say);

    /// <summary>The page hands over its progress, where the receipt of everything that it has given is written.</summary>
    private void Save(params string[] given)
    {
        _given.AddRange(given);
        _saved = JsonSerializer.Serialize(new { saves = ++_saves, receipts = _given });
        Say($$"""{"t":"save","data":{{JsonSerializer.Serialize(_saved)}}}""");
    }

    /// <summary>Time enough for what must not happen.</summary>
    private void Settle()
    {
        Assert.True(_progress.Flush(Patience));
        Thread.Sleep(50);
        _phone.RunUi();
    }

    /// <summary>Turns of the UI thread, for as many as it takes.</summary>
    private void Until(Func<bool> done) => Assert.True(SpinWait.SpinUntil(() => { _phone.RunUi(); return done(); }, Patience));

    /// <summary>Waits until the page has been told exactly this since the last time.</summary>
    private void Hears(params string[] messages)
    {
        SpinWait.SpinUntil(() => { _phone.RunUi(); return _phone.Told.Count >= messages.Length; }, Patience);
        Assert.Equal(messages, _phone.Told);
        _phone.Told.Clear();
    }

    /// <summary>The page is open, with the shop as the store has it.</summary>
    private void Open(string age = Adult)
    {
        Say(Stock, age);
        Until(() => _phone.Told.Count > 0);
        _phone.Told.Clear();
    }

    private static string Booth(bool videos, params (string, string)[] products) => HostMessage.Booth(videos, products);

    // ---------- What there is ----------

    /// <summary>It depends on how the app was built, not on what there is to show now: the store has not been asked.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Each_greeting_says_what_the_app_lives_on(bool videos)
    {
        _ads.RewardedEnabled = videos;
        Say("""{"t":"hello"}""");
        Until(() => _phone.Told.Count == 1);
        _phone.Edges = new(10, 48);
        _page!.EdgesChanged();
        Assert.All(_phone.Told, greeting =>
        {
            Assert.Equal(videos, JsonDocument.Parse(greeting).RootElement.GetProperty("ads").GetBoolean());
            Assert.True(JsonDocument.Parse(greeting).RootElement.GetProperty("shop").GetBoolean());
        });
        Assert.Equal(2, _phone.Told.Count);
        Assert.Empty(_store.Asked);
        Assert.Empty(_ads.Asked);
    }

    [Fact]
    public void An_app_with_videos_and_no_shop_sells_nothing()
    {
        _booth = new GameBooth(null, _ads, _progress, _prefs, _onUi, _clock);
        Assert.Equal(new Funding(Ads: true, Shop: false), _booth.Funding);
        OpenPage();
        Say(Stock, Adult);
        Hears(Booth(true));

        Say(Buy("coins_300"));
        Hears(HostMessage.Sold("coins_300", "failed"));
        Say(Restore);
        Hears(HostMessage.Restored(null));

        Say(Video);
        _ads.End(RewardedAdResult.Earned);
        Hears(HostMessage.Video("seen"));
        Assert.Empty(_store.Asked);
    }

    [Fact]
    public void Sells_what_the_store_has_at_the_price_that_the_store_says()
    {
        _store.Prices.Remove("coins_1000");
        Say(Stock);
        Hears(Booth(true, ("coins_300", "US$0.99"), ("golden_ticket", "RD$ 180.00")));
        Assert.Equal(["prices of coins_300 coins_1000 golden_ticket", "purchases"], _store.Asked);
    }

    [Fact]
    public void With_nothing_to_show_or_sell_it_says_nothing()
    {
        _store.Prices.Clear();
        _ads.RewardedEnabled = false;
        Say(Stock, Adult);
        Until(() => _store.Asked.Contains("purchases"));
        Assert.Empty(_phone.Told);
    }

    [Fact]
    public void A_store_without_videos_is_a_shop_too()
    {
        _ads.RewardedEnabled = false;
        _store.Prices.Remove("coins_1000");
        _store.Prices.Remove("golden_ticket");
        Say(Stock);
        Hears(Booth(false, ("coins_300", "US$0.99")));
    }

    [Fact]
    public void A_store_that_never_answers_does_not_hide_the_videos()
    {
        _store.Trouble = () => new TaskCompletionSource().Task;
        Say(Stock);
        Assert.Empty(_phone.Told);
        _clock.Advance(GameBooth.StorePatience);
        Hears(Booth(true));
    }

    [Fact]
    public void A_store_that_breaks_does_not_hide_the_videos()
    {
        _store.Trouble = () => throw new InvalidOperationException("the plugin fell over");
        Say(Stock);
        Hears(Booth(true));
    }

    [Fact]
    public void A_price_that_was_heard_once_is_not_forgotten()
    {
        Open();
        _store.Trouble = () => throw new PurchaseFailedException("no network");
        Say(Stock);
        Hears(Booth(true, ("coins_300", "US$0.99"), ("coins_1000", "US$2.99"), ("golden_ticket", "RD$ 180.00")));

        OpenPage();
        Say(Stock);
        Hears(Booth(true, ("coins_300", "US$0.99"), ("coins_1000", "US$2.99"), ("golden_ticket", "RD$ 180.00")));
    }

    [Fact]
    public void Two_questions_at_once_get_the_store_asked_twice_and_no_more()
    {
        var busy = new TaskCompletionSource();
        _store.Trouble = () => busy.Task;
        Say(Stock, Stock, Stock, Stock);
        busy.SetResult();
        Until(() => _store.Asked.Count == 4);
        Assert.Equal(["purchases", "purchases"], _store.Asked.Where(question => question == "purchases"));
        Hears(_phone.Told[0], _phone.Told[0]);
    }

    /// <summary>A page asks, dies, another one says hello while the store thinks, and only later asks.</summary>
    [Fact]
    public void A_page_that_has_not_asked_yet_does_not_break_the_answer_of_the_next_one()
    {
        var busy = new TaskCompletionSource();
        _store.Trouble = () => busy.Task;
        Say(Stock);
        OpenPage();
        Say(Stock);
        OpenPage();
        busy.SetResult();
        _store.Trouble = null;
        Until(() => _store.Asked.Count == 2);
        Assert.Empty(_phone.Told);
        Say(Stock);
        Until(() => _phone.Told.Count == 1);
    }

    // ---------- The age that the store knows ----------

    /// <summary>Under 13, or a store that has to tell the age and does not. That the player says that they are an adult changes nothing.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(12)]
    [InlineData(null)]
    public void Where_the_law_makes_the_store_tell_the_age_a_child_is_offered_nothing(int? atLeast)
    {
        StartApp(new Ages { AtLeast = atLeast });
        _store.WillCharge("r1");
        Say(Stock, Adult);
        Until(() => _store.Asked.Contains("purchases"));
        Say(Buy("coins_300"), Video);
        Hears(HostMessage.Sold("coins_300", "failed"), HostMessage.Video("none"));
        Assert.Equal(["purchases"], _store.Asked);
        Assert.Empty(_store.Purchases);
        Assert.Empty(_ads.Asked);
    }

    [Theory]
    [InlineData(13)]
    [InlineData(18)]
    public void And_to_whoever_is_old_enough_it_sells(int atLeast)
    {
        StartApp(new Ages { AtLeast = atLeast });
        Say(Stock, Adult);
        Hears(Booth(true, ("coins_300", "US$0.99"), ("coins_1000", "US$2.99"), ("golden_ticket", "RD$ 180.00")));
        _store.WillCharge("r1");
        Say(Buy("coins_300"));
        Hears(HostMessage.Bought("coins_300", "r1"), HostMessage.Sold("coins_300", "done"));
        Assert.Equal(["prepare Adult"], _ads.Asked);
    }

    /// <summary>The store would put a question on the screen of somebody whom no law asks.</summary>
    [Fact]
    public void Where_there_is_no_such_law_nobody_asks_the_store_for_the_age()
    {
        var ages = new Ages { Law = false, AtLeast = 0 };
        StartApp(ages);
        Say(Stock);
        Hears(Booth(true, ("coins_300", "US$0.99"), ("coins_1000", "US$2.99"), ("golden_ticket", "RD$ 180.00")));
        Assert.Equal(["law"], ages.Asked);
    }

    /// <summary>A phone without Google Play, one whose Google Play is old, the app that was installed by hand: there it goes by what the player says.</summary>
    [Fact]
    public void A_store_that_knows_nothing_of_ages_sells_as_always()
    {
        var ages = new Ages { Trouble = () => throw new InvalidOperationException("APP_NOT_OWNED") };
        StartApp(ages);
        Say(Stock);
        Hears(Booth(true, ("coins_300", "US$0.99"), ("coins_1000", "US$2.99"), ("golden_ticket", "RD$ 180.00")));

        ages.Trouble = () => new TaskCompletionSource().Task;
        OpenPage();
        Say(Stock);
        Assert.Empty(_phone.Told);
        _clock.Advance(GameBooth.StorePatience);
        Hears(Booth(true, ("coins_300", "US$0.99"), ("coins_1000", "US$2.99"), ("golden_ticket", "RD$ 180.00")));
        Assert.Equal(["law", "law"], ages.Asked);
    }

    [Fact]
    public void Nothing_is_offered_until_the_store_tells_the_age_and_the_next_page_asks_again()
    {
        var telling = new TaskCompletionSource();
        var ages = new Ages { AtLeast = 18, TroubleTelling = () => telling.Task };
        StartApp(ages);
        _store.WillCharge("r1");
        Say(Stock, Adult);
        Until(() => ages.Asked.Contains("age"));
        Say(Buy("coins_300"));
        Hears(HostMessage.Sold("coins_300", "failed"));
        telling.SetException(new InvalidOperationException("no network"));
        Until(() => _store.Asked.Contains("purchases"));
        Assert.Empty(_phone.Told);
        Assert.Empty(_ads.Asked);

        ages.TroubleTelling = null;
        OpenPage();
        Say(Stock);
        Hears(Booth(true, ("coins_300", "US$0.99"), ("coins_1000", "US$2.99"), ("golden_ticket", "RD$ 180.00")));
    }

    [Fact]
    public void What_is_paid_already_is_given_whatever_the_store_says_of_the_age()
    {
        _store.Charge("golden_ticket", "r1");
        StartApp(new Ages { AtLeast = 0 });
        Say(Stock);
        Hears(HostMessage.Bought("golden_ticket", "r1"));
        Save("r1");
        Say(Granted("r1"));
        Until(() => _store.Done.Count > 0);
        Assert.Equal(["acknowledge r1"], _store.Done);
    }

    // ---------- Buying ----------

    [Fact]
    public void What_is_used_up_is_closed_after_the_page_has_given_it_and_saved_it()
    {
        Open();
        _store.WillCharge("r1");
        Say(Buy("coins_300"));
        Hears(HostMessage.Bought("coins_300", "r1"), HostMessage.Sold("coins_300", "done"));
        Assert.Empty(_store.Done);

        Save("r1");
        Assert.Empty(_store.Done);
        Say(Granted("r1"));
        Until(() => _store.Done.Count > 0);
        Assert.Equal(["use up r1"], _store.Done);
        Assert.Empty(_store.Purchases);
        Assert.Equal(_saved, File.ReadAllText(Current));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void What_is_owned_for_good_is_acknowledged_once_and_stays_in_the_store(bool saysAcknowledged)
    {
        _store.SaysAcknowledged = saysAcknowledged;
        Open();
        _store.WillCharge("r1");
        Say(Buy("golden_ticket"));
        Hears(HostMessage.Bought("golden_ticket", "r1"), HostMessage.Sold("golden_ticket", "done"));
        Save("r1");
        Say(Granted("r1"));
        Until(() => _store.Done.Count > 0);

        // It is told every time, so that a new phone finds it, and the store is not bothered again.
        for (var again = 0; again < 2; again++)
        {
            Open();
            Until(() => _store.Asked[^1] == "purchases");
            Say(Stock);
            Until(() => _phone.Told.Contains(HostMessage.Bought("golden_ticket", "r1")));
            Save();
            Say(Granted("r1"));
        }
        Settle();
        Assert.Equal(["acknowledge r1"], _store.Done);
        Assert.Single(_store.Purchases);
    }

    [Fact]
    public void A_ticket_that_another_phone_acknowledged_is_given_and_nothing_else()
    {
        _store.Purchases.Add(Purchase("golden_ticket", "r1") with { IsAcknowledged = true });
        Open();
        Until(() => _store.Asked.Contains("purchases"));
        Save("r1");
        Say(Granted("r1"));
        Settle();
        Assert.Empty(_store.Done);
        Assert.Single(_store.Purchases);
    }

    [Fact]
    public void Nothing_is_closed_when_the_save_got_lost_on_the_way()
    {
        Open();
        Save(); // one from before the purchase does not count
        _store.WillCharge("r1");
        Say(Buy("coins_300"));
        Hears(HostMessage.Bought("coins_300", "r1"), HostMessage.Sold("coins_300", "done"));
        Say(Granted("r1"));
        Say(Granted("somebody else's"));

        // It is still open, and it is told again.
        Say(Stock);
        Until(() => _phone.Told.Contains(HostMessage.Bought("coins_300", "r1")));
        Assert.Empty(_store.Done);
        Save("r1");
        Say(Granted("r1"));
        Until(() => _store.Done.Count > 0);
        Assert.Equal(["use up r1"], _store.Done);
    }

    /// <summary>One was on its way when the page heard of the purchase, and the one with the coins never came.</summary>
    [Fact]
    public void A_save_without_the_purchase_does_not_close_it()
    {
        Open();
        _store.WillCharge("r1");
        Say(Buy("coins_300"));
        Hears(HostMessage.Bought("coins_300", "r1"), HostMessage.Sold("coins_300", "done"));
        Save("r10");
        Say(Granted("r1"));
        Settle();
        Assert.Empty(_store.Done);

        Say(Stock);
        Until(() => _phone.Told.Contains(HostMessage.Bought("coins_300", "r1")));
        Say(Granted("r1"));
        Settle();
        Assert.Empty(_store.Done);
    }

    [Fact]
    public void Nothing_is_closed_while_the_progress_cannot_be_written()
    {
        File.WriteAllText(Folder, ""); // a file where the folder should be: every write fails until it goes away
        Open();
        _store.WillCharge("r1");
        Say(Buy("coins_300"));
        Hears(HostMessage.Bought("coins_300", "r1"), HostMessage.Sold("coins_300", "done"));
        Save("r1");
        Say(Granted("r1"));
        Assert.True(_progress.Flush(Patience));

        Until(() => { Say(Stock); return _phone.Told.Contains(HostMessage.Bought("coins_300", "r1")); });
        Assert.Empty(_store.Done);

        File.Delete(Folder);
        Save();
        Say(Granted("r1"));
        Until(() => _store.Done.Count > 0);
        Assert.Equal(["use up r1"], _store.Done);
    }

    /// <summary>A page that began without its progress gives the coins to a copy that is turned down.</summary>
    [Fact]
    public void Nothing_is_closed_when_the_progress_was_turned_down()
    {
        _progress.Save(Progress(500));
        Open();
        _store.WillCharge("r1");
        Say(Buy("coins_300"));
        Hears(HostMessage.Bought("coins_300", "r1"), HostMessage.Sold("coins_300", "done"));
        Save("r1");
        Say(Granted("r1"));
        Until(() => { Say(Stock); return _phone.Told.Contains(HostMessage.Bought("coins_300", "r1")); });
        Assert.Empty(_store.Done);
        Assert.Single(_store.Purchases);
    }

    [Theory]
    [InlineData("coins_300", "use up r1")]
    [InlineData("golden_ticket", "acknowledge r1")]
    public void What_the_store_could_not_close_is_told_again(string product, string closing)
    {
        _store.TroubleClosing = () => throw new PurchaseFailedException("no network");
        Open();
        _store.WillCharge("r1");
        Say(Buy(product));
        Hears(HostMessage.Bought(product, "r1"), HostMessage.Sold(product, "done"));
        Save("r1");
        Say(Granted("r1"));
        Until(() => _store.Done.Count == 1);

        // The page may answer again before it is known that the first try failed: that answer closes nothing.
        _store.TroubleClosing = null;
        Until(() => { Say(Stock); Save(); Say(Granted("r1")); return _store.Done.Count == 2; });
        Assert.Contains(HostMessage.Bought(product, "r1"), _phone.Told);
        Assert.Equal([closing, closing], _store.Done);
    }

    /// <summary>The player who wants another pack would be thanked for coins that they already have. A ticket is theirs all the same.</summary>
    [Theory]
    [InlineData("coins_300", "failed")]
    [InlineData("golden_ticket", "done")]
    public void Buying_what_was_given_and_never_closed_only_closes_it(string product, string why)
    {
        _store.TroubleClosing = () => throw new PurchaseFailedException("no network");
        Open();
        _store.WillCharge("r1");
        Say(Buy(product));
        Hears(HostMessage.Bought(product, "r1"), HostMessage.Sold(product, "done"));
        Save("r1");
        Say(Granted("r1"));
        Until(() => _store.Done.Count == 1);

        _store.TroubleClosing = null;
        _store.Sell = _ => throw new PurchaseFailedException("it is open") { AlreadyOwned = true };
        Say(Buy(product));
        Hears(HostMessage.Bought(product, "r1"), HostMessage.Sold(product, why));
        Save();
        Say(Granted("r1"));
        Until(() => _store.Done.Count == 2);
        Assert.Single(_store.Done.Distinct());
    }

    [Fact]
    public void A_purchase_that_is_being_closed_is_not_offered_again()
    {
        var closing = new TaskCompletionSource();
        _store.TroubleClosing = () => closing.Task;
        _store.Charge("coins_300", "r1");
        Open();
        Until(() => _store.Asked.Contains("purchases"));
        _phone.Told.Clear();
        Save("r1");
        Say(Granted("r1"));
        Until(() => _store.Done.Count == 1);

        Say(Stock);
        Until(() => _store.Asked.Count == 4);
        Assert.DoesNotContain(HostMessage.Bought("coins_300", "r1"), _phone.Told);
        Say(Granted("r1"));
        closing.SetResult();
        Until(() => _store.Purchases.Count == 0);
        Assert.Single(_store.Done);
    }

    /// <summary>The player would be thanked for nothing: this page has not been told of any purchase.</summary>
    [Fact]
    public void Buying_what_is_being_closed_has_failed()
    {
        var closing = new TaskCompletionSource();
        _store.TroubleClosing = () => closing.Task;
        _store.Charge("coins_300", "r1");
        Open();
        Until(() => _store.Asked.Contains("purchases"));
        Save("r1");
        Say(Granted("r1"));
        Until(() => _store.Done.Count == 1);

        OpenPage();
        Open();
        _store.Sell = _ => throw new PurchaseFailedException("it is open") { AlreadyOwned = true };
        Say(Buy("coins_300"));
        Hears(HostMessage.Sold("coins_300", "failed"));
        closing.SetResult();
        Until(() => _store.Purchases.Count == 0);
    }

    [Fact]
    public void Two_purchases_can_go_in_the_same_save()
    {
        _store.Charge("coins_300", "r1");
        _store.Charge("coins_1000", "r2");
        Say(Stock, Adult);
        Until(() => _phone.Told.Count == 3);
        Assert.Equal([HostMessage.Bought("coins_300", "r1"), HostMessage.Bought("coins_1000", "r2")], _phone.Told[1..]);
        Save("r1", "r2");
        Say(Granted("r1"), Granted("r2"));
        Until(() => _store.Purchases.Count == 0);
        Assert.Equal(["use up r1", "use up r2"], _store.Done.Order());
    }

    [Fact]
    public void A_payment_that_is_not_confirmed_gives_nothing_until_it_is()
    {
        Open();
        _store.Sell = product => { _store.Purchases.Add(Purchase(product, "", pending: true)); return Task.FromResult<PlatformPurchase?>(_store.Purchases[^1]); };
        Say(Buy("coins_300"));
        Hears(HostMessage.Sold("coins_300", "pending"));

        Say(Stock);
        Hears(Booth(true, ("coins_300", "US$0.99"), ("coins_1000", "US$2.99"), ("golden_ticket", "RD$ 180.00")));

        _store.Purchases.Clear();
        _store.Charge("coins_300", "r1");
        Say(Stock);
        Until(() => _phone.Told.Contains(HostMessage.Bought("coins_300", "r1")));
    }

    [Fact]
    public void Tells_how_a_purchase_ended_without_one()
    {
        Open();
        _store.Sell = _ => Task.FromResult<PlatformPurchase?>(null);
        Say(Buy("coins_300"));
        Hears(HostMessage.Sold("coins_300", "cancelled"));

        foreach (var error in new Exception[] { new PurchaseFailedException("no network"), new InvalidOperationException("the plugin fell over"), new TaskCanceledException() })
        {
            _store.Sell = _ => Task.FromException<PlatformPurchase?>(error);
            Say(Buy("coins_300"));
            Hears(HostMessage.Sold("coins_300", "failed"));
            _store.Sell = _ => throw error;
            Say(Buy("coins_300"));
            Hears(HostMessage.Sold("coins_300", "failed"));
        }
        Assert.Empty(_store.Done);
    }

    [Fact]
    public void What_was_already_paid_is_given_and_not_charged_again()
    {
        Open();
        Until(() => _store.Asked.Contains("purchases"));
        _store.Sell = _ => throw new PurchaseFailedException("it is open") { AlreadyOwned = true };
        _store.Purchases.Add(Purchase("coins_300", "", pending: true));
        _store.Charge("golden_ticket", "r1");

        Say(Buy("golden_ticket"));
        Hears(HostMessage.Bought("golden_ticket", "r1"), HostMessage.Sold("golden_ticket", "done"));
        Say(Buy("coins_300"));
        Hears(HostMessage.Sold("coins_300", "pending"));
        Say(Buy("coins_1000"));
        Hears(HostMessage.Sold("coins_1000", "failed"));
    }

    [Fact]
    public void Nobody_buys_before_saying_how_old_they_are()
    {
        Say(Stock);
        Until(() => _store.Asked.Contains("purchases"));
        _phone.Told.Clear();
        _store.WillCharge("r1");
        Say(Buy("coins_300"));
        Hears(HostMessage.Sold("coins_300", "failed"));
        Assert.Empty(_store.Purchases);
        Say(Restore);
        Hears(HostMessage.Restored(null));
        Assert.DoesNotContain("restore", _store.Asked);

        Say(Adult);
        Say(Buy("coins_300"));
        Hears(HostMessage.Bought("coins_300", "r1"), HostMessage.Sold("coins_300", "done"));
    }

    [Fact]
    public void A_page_that_never_asked_what_there_is_hears_nothing_of_money()
    {
        _store.Charge("coins_300", "r1");
        Say(Adult, Buy("coins_300"), Restore, Video);
        Hears(HostMessage.Sold("coins_300", "failed"), HostMessage.Restored(null), HostMessage.Video("none"));
        Assert.Empty(_store.Asked);
    }

    [Fact]
    public void One_purchase_at_a_time()
    {
        Open();
        var paying = new TaskCompletionSource<PlatformPurchase?>();
        var asked = 0;
        _store.Sell = _ => { asked++; return paying.Task; };
        Say(Buy("coins_300"), Buy("coins_300"), Buy("coins_1000"));
        Hears(HostMessage.Sold("coins_1000", "failed"));
        paying.SetResult(null);
        Hears(HostMessage.Sold("coins_300", "cancelled"));
        Assert.Equal(1, asked);

        Say(Buy("coins_1000"));
        Hears(HostMessage.Sold("coins_1000", "cancelled"));
        Assert.Equal(2, asked);
    }

    [Fact]
    public void A_purchase_finds_the_page_that_took_the_place_of_the_one_that_asked()
    {
        Open();
        var paying = new TaskCompletionSource<PlatformPurchase?>();
        _store.Sell = _ => paying.Task;
        Say(Buy("coins_300"));
        OpenPage();
        Open();
        _store.Charge("coins_300", "r1");
        paying.SetResult(_store.Purchases[0]);
        Hears(HostMessage.Bought("coins_300", "r1"));
        Save("r1");
        Say(Granted("r1"));
        Until(() => _store.Purchases.Count == 0);
    }

    [Fact]
    public void A_purchase_that_ends_while_there_is_no_page_waits_in_the_store()
    {
        Open();
        var paying = new TaskCompletionSource<PlatformPurchase?>();
        _store.Sell = _ => paying.Task;
        Say(Buy("coins_300"));
        OpenPage();
        _store.Charge("coins_300", "r1");
        paying.SetResult(_store.Purchases[0]);
        Until(() => paying.Task.IsCompleted);
        _phone.RunUi();
        Assert.Empty(_phone.Told);

        Say(Stock);
        Until(() => _phone.Told.Contains(HostMessage.Bought("coins_300", "r1")));
    }

    [Fact]
    public void A_page_that_gave_it_and_died_before_saying_so_does_not_leave_it_open()
    {
        _store.Charge("coins_300", "r1");
        Open();
        Until(() => _store.Asked.Contains("purchases"));
        Save("r1");
        OpenPage();
        Say(Granted("r1")); // a page only answers for what it was told
        Settle();
        Assert.Empty(_store.Done);

        Say(Stock);
        Until(() => _phone.Told.Contains(HostMessage.Bought("coins_300", "r1")));
        Save();
        Say(Granted("r1"));
        Until(() => _store.Purchases.Count == 0);
    }

    // ---------- What the page does not sell ----------

    [Fact]
    public void What_the_page_does_not_know_is_not_sold_nor_told_nor_closed()
    {
        _store.Charge("coins_of_tomorrow", "x");
        Open();
        Until(() => _store.Asked.Contains("purchases"));

        _store.WillCharge("new");
        Say(Buy("coins_of_tomorrow"));
        Hears(HostMessage.Sold("coins_of_tomorrow", "failed"));
        Say(Restore);
        Hears(HostMessage.Restored(0));
        Save("x");
        Say(Granted("x"));
        Settle();
        Assert.Empty(_store.Done);
        Assert.Single(_store.Purchases);
    }

    [Fact]
    public void What_is_owned_for_good_is_never_used_up_even_if_the_page_says_both()
    {
        _store.Charge("golden_ticket", "r1");
        Say("""{"t":"stock","once":["golden_ticket"],"many":["golden_ticket"]}""");
        Until(() => _phone.Told.Contains(HostMessage.Bought("golden_ticket", "r1")));
        Assert.Equal(Booth(true, ("golden_ticket", "RD$ 180.00")), _phone.Told[0]);
        Save("r1");
        Say(Granted("r1"));
        Until(() => _store.Done.Count > 0);
        Assert.Equal(["acknowledge r1"], _store.Done);
    }

    // ---------- Restoring ----------

    [Fact]
    public void Restores_what_the_store_has_and_says_how_many()
    {
        Open();
        Until(() => _store.Asked.Contains("purchases"));
        Say(Restore);
        Hears(HostMessage.Restored(0));

        _store.Charge("golden_ticket", "r1");
        _store.Charge("coins_300", "r2");
        _store.Purchases.Add(Purchase("coins_1000", "", pending: true));
        Say(Restore);
        Hears(HostMessage.Bought("golden_ticket", "r1"), HostMessage.Bought("coins_300", "r2"), HostMessage.Restored(2));
        Assert.Equal(2, _store.Asked.Count(question => question == "restore"));
    }

    [Fact]
    public void Says_when_the_store_did_not_answer_a_restore()
    {
        Open();
        Until(() => _store.Asked.Contains("purchases"));
        _store.Trouble = () => throw new PurchaseFailedException("nobody answers");
        Say(Restore);
        Hears(HostMessage.Restored(null));

        _store.Trouble = () => new TaskCompletionSource().Task;
        Say(Restore);
        _clock.Advance(GameBooth.StorePatience); // somebody may be typing a password
        _phone.RunUi();
        Assert.Empty(_phone.Told);
        _clock.Advance(GameBooth.RestorePatience);
        Hears(HostMessage.Restored(null));
    }

    // ---------- Videos ----------

    [Fact]
    public void Nothing_of_the_ads_starts_before_the_player_says_their_age()
    {
        Say(Stock);
        Until(() => _store.Asked.Contains("purchases"));
        _phone.Told.Clear();
        Say(Video);
        Hears(HostMessage.Video("none"));
        Assert.Empty(_ads.Asked);

        Say(Teen);
        Assert.Equal(["prepare Teen"], _ads.Asked);
        Say(Video);
        Assert.Equal(["prepare Teen", "show Teen"], _ads.Asked);
    }

    [Theory]
    [InlineData(RewardedAdResult.Earned, "seen", true)]
    [InlineData(RewardedAdResult.Dismissed, "closed", true)]
    [InlineData(RewardedAdResult.Unavailable, "none", false)]
    public void Tells_how_a_video_ended_and_loads_the_next_one_only_after_showing_one(RewardedAdResult result, string why, bool loads)
    {
        Open();
        Say(Video);
        _ads.Showing();
        Assert.Empty(_phone.Told);
        _ads.End(result);
        Hears(HostMessage.Video(why));
        Assert.Equal(loads ? ["prepare Adult", "show Adult", "prepare Adult"] : ["prepare Adult", "show Adult"], _ads.Asked);
    }

    [Fact]
    public void Ads_that_break_are_a_video_that_there_was_not()
    {
        Open();
        Say(Video);
        _ads.Break(new InvalidOperationException("the SDK fell over"));
        Hears(HostMessage.Video("none"));
        Say(Video);
        _ads.End(RewardedAdResult.Earned);
        Hears(HostMessage.Video("seen"));
    }

    [Fact]
    public void One_video_at_a_time()
    {
        Open();
        Say(Video, Video, Video);
        _ads.End(RewardedAdResult.Dismissed);
        Hears(HostMessage.Video("closed"));
        Assert.Single(_ads.Asked, "show Adult");
    }

    [Fact]
    public void A_video_that_does_not_begin_in_time_is_none()
    {
        Open();
        Say(Video);
        _clock.Advance(GameBooth.VideoPatience - TimeSpan.FromSeconds(1));
        _phone.RunUi();
        Assert.Empty(_phone.Told);
        Assert.False(_ads.Hurry.IsCancellationRequested);

        _clock.Advance(TimeSpan.FromSeconds(1));
        Hears(HostMessage.Video("none"));
        Assert.True(_ads.Hurry.IsCancellationRequested);
    }

    [Fact]
    public void A_video_that_began_takes_the_time_that_it_takes()
    {
        Open();
        Say(Video);
        _clock.Advance(GameBooth.VideoPatience - TimeSpan.FromSeconds(1));
        _ads.Showing();
        _clock.Advance(TimeSpan.FromMinutes(5));
        _phone.RunUi();
        Assert.Empty(_phone.Told);
        _ads.End(RewardedAdResult.Earned);
        Hears(HostMessage.Video("seen"));
    }

    [Fact]
    public void A_video_that_nobody_waits_for_does_not_open_and_leaves_its_place_to_the_next()
    {
        Open();
        Say(Video, Drop);
        Assert.True(_ads.Hurry.IsCancellationRequested);

        Say(Video);
        Assert.False(_ads.Hurry.IsCancellationRequested);
        _phone.RunUi();
        Assert.Empty(_phone.Told);
        _ads.End(RewardedAdResult.Dismissed);
        Hears(HostMessage.Video("closed"));
        Assert.Equal(2, _ads.Asked.Count(what => what == "show Adult"));
    }

    /// <summary>The three come in the same turn: when the second video is asked for, the wait for the first has not ended yet.</summary>
    [Fact]
    public void Who_gives_up_and_asks_again_gets_the_end_of_the_second_video()
    {
        Open();
        foreach (var message in new[] { Video, Drop, Video })
            _page!.Receive(message);
        Settle();
        Assert.Empty(_phone.Told);
        _ads.End(RewardedAdResult.Dismissed);
        Hears(HostMessage.Video("closed"));
    }

    [Fact]
    public void Only_the_page_that_waits_for_a_video_can_drop_it()
    {
        Open();
        Say(Drop);
        Say(Video);
        OpenPage();
        Open();
        Say(Drop);
        Assert.False(_ads.Hurry.IsCancellationRequested);
    }

    /// <summary>It opened as the player gave up.</summary>
    [Fact]
    public void A_video_that_was_dropped_and_watched_is_paid()
    {
        Open();
        Say(Video);
        _ads.Showing();
        Say(Drop);
        _phone.RunUi();
        Assert.Empty(_phone.Told);
        _ads.End(RewardedAdResult.Earned);
        Hears(HostMessage.Video("seen"));
    }

    /// <summary>It began in the very moment in which the page was told that there was none, or somebody left the phone on it for an hour.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Who_watches_a_video_to_its_end_is_paid_even_if_nobody_waits_for_it(bool began)
    {
        Open();
        Say(Video);
        if (began) _ads.Showing();
        _clock.Advance(began ? GameBooth.LongestVideo : GameBooth.VideoPatience);
        Hears(HostMessage.Video("none"));

        _ads.Showing();
        _ads.End(RewardedAdResult.Earned);
        Hears(HostMessage.Video("seen"));
    }

    [Fact]
    public void A_late_video_that_was_left_halfway_is_not_told()
    {
        Open();
        Say(Video);
        _clock.Advance(GameBooth.VideoPatience);
        Hears(HostMessage.Video("none"));
        _ads.End(RewardedAdResult.Dismissed);
        Settle();
        Assert.Empty(_phone.Told);
    }

    /// <summary>Android closes the page behind the video: the next one is told before anything else, and gives what is written in the progress.</summary>
    [Fact]
    public void A_video_that_was_watched_reaches_the_page_that_takes_the_place_of_the_dead_one()
    {
        Open();
        Say(Video);
        _ads.Showing();
        OpenPage();
        _ads.End(RewardedAdResult.Earned);
        Until(() => _ads.Asked.Count == 3);
        Assert.Empty(_phone.Told); // it is listening, but it has not said that nobody under 13 plays
        Save(); // it writes as soon as it begins, and it has not heard of the video yet

        Say(Stock);
        Until(() => _phone.Told.Count == 2);
        Assert.Equal(HostMessage.Video("seen"), _phone.Told[0]);
    }

    [Fact]
    public void A_video_that_was_watched_is_told_until_a_save_comes_after_it()
    {
        Open();
        Say(Video);
        Save(); // what the page is about to get: it goes before
        _ads.End(RewardedAdResult.Earned);
        Hears(HostMessage.Video("seen"));

        OpenPage(); // it died before saving
        Say(Stock);
        Until(() => _phone.Told.Contains(HostMessage.Video("seen")));
        Save();

        OpenPage();
        Say(Stock);
        Until(() => _store.Asked.Count(question => question == "purchases") == 3);
        Assert.DoesNotContain(HostMessage.Video("seen"), _phone.Told);
    }

    /// <summary>If it waits for another one by then, it would take what it hears for the end of that one.</summary>
    [Fact]
    public void A_page_is_told_only_once_of_each_video()
    {
        Open();
        Say(Video);
        _ads.End(RewardedAdResult.Earned);
        Hears(HostMessage.Video("seen"));

        Say(Stock, Video);
        Until(() => _store.Asked.Count(question => question == "purchases") == 2);
        Assert.DoesNotContain(HostMessage.Video("seen"), _phone.Told);
    }

    /// <summary>The ad stays on the screen until the player closes it, and Android may close the whole app before that.</summary>
    [Fact]
    public void A_video_that_was_watched_outlives_the_app()
    {
        Open();
        Say(Video);
        _ads.Showing();
        _ads.Earned();

        StartApp();
        Save(); // it writes as soon as it begins, and it has not heard of the video yet
        Say(Stock);
        Until(() => _phone.Told.Contains(HostMessage.Video("seen")));
        Save();

        StartApp();
        Say(Stock);
        Until(() => _store.Asked.Count(question => question == "purchases") == 3);
        Assert.DoesNotContain(HostMessage.Video("seen"), _phone.Told);
    }

    [Fact]
    public void A_video_that_is_still_on_the_screen_is_paid_when_it_ends()
    {
        Open();
        Say(Video);
        _ads.Showing();
        _ads.Earned();
        OpenPage();
        Say(Stock, Adult);
        Until(() => _store.Asked.Count(question => question == "purchases") == 2);
        Assert.DoesNotContain(HostMessage.Video("seen"), _phone.Told);
        _phone.Told.Clear();

        _ads.End(RewardedAdResult.Earned);
        Hears(HostMessage.Video("seen"));
    }

    [Fact]
    public void A_page_that_asks_while_the_video_of_another_is_on_gets_its_end()
    {
        Open();
        Say(Video);
        OpenPage();
        Open();
        Say(Video);
        _ads.End(RewardedAdResult.Dismissed);
        Hears(HostMessage.Video("closed"));
        Assert.Single(_ads.Asked, "show Adult");
    }

    // ---------- A page that loads again by itself ----------

    [Fact]
    public void A_page_that_loads_again_in_the_same_place_starts_from_the_beginning()
    {
        Open();
        _store.WillCharge("r1");
        Say(Buy("coins_300"));
        Hears(HostMessage.Bought("coins_300", "r1"), HostMessage.Sold("coins_300", "done"));

        Say("""{"t":"hello"}""");
        Until(() => _phone.Told.Count > 0);
        _phone.Told.Clear();
        Save("r1");
        Say(Granted("r1"), Buy("coins_300"));
        Hears(HostMessage.Sold("coins_300", "failed"));
        Settle();
        Assert.Empty(_store.Done);

        Say(Stock);
        Until(() => _phone.Told.Contains(HostMessage.Bought("coins_300", "r1")));
    }

    [Fact]
    public void Broken_messages_change_nothing()
    {
        Open();
        Until(() => _store.Asked.Contains("purchases"));
        var before = (_store.Asked.Count, _ads.Asked.Count);
        Say("""{"t":"stock","once":[],"many":[null]}""", """{"t":"age","band":"child"}""", """{"t":"buy"}""", """{"t":"granted"}""", "{");
        Assert.Equal(before, (_store.Asked.Count, _ads.Asked.Count));
        Assert.Empty(_phone.Told);
    }
}

/// <summary>The same as in the app, where who is already on the UI thread does not wait for a turn.</summary>
public class GameBoothAtOnceTests() : GameBoothTests(atOnce: true);
