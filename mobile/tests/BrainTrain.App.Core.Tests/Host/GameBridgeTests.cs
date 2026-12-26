using System.Text.Json;
using BrainTrain.App.Core.Host;

namespace BrainTrain.App.Core.Tests.Host;

public class GameBridgeTests : ProgressFolder
{
    private readonly Phone _phone = new();
    private readonly ProgressKeeper _progress;
    private readonly GameBridge _bridge;

    public GameBridgeTests()
    {
        _progress = new ProgressKeeper(new ProgressFiles(Folder));
        _bridge = NewBridge();
    }

    private GameBridge NewBridge() => new(_phone, _progress, _phone.OnUi, "android", "1.0.0");

    /// <summary>The answer to a hello waits for the progress, so it reaches the UI thread a little later.</summary>
    private void SayHello(GameBridge? bridge = null)
    {
        (bridge ?? _bridge).Receive("""{"t":"hello"}""");
        Assert.True(SpinWait.SpinUntil(() => { lock (_phone.Ui) return _phone.Ui.Count > 0; }, Patience));
        _phone.RunUi();
    }

    private void Say(string message) { _bridge.Receive(message); _phone.RunUi(); }

    private void Start() { SayHello(); Say("""{"t":"drawn"}"""); _phone.Told.Clear(); _phone.Done.Clear(); }

    private JsonElement Last => JsonDocument.Parse(_phone.Told[^1]).RootElement;

    [Fact]
    public void Answers_hello_with_the_progress_and_the_edges()
    {
        _progress.Save(Progress(12));
        SayHello();
        Assert.Single(_phone.Told);
        Assert.Equal("host", Last.GetProperty("t").GetString());
        Assert.Equal(Progress(12), Last.GetProperty("save").GetString());
        Assert.Equal(30, Last.GetProperty("top").GetDouble());
        Assert.Equal(24, Last.GetProperty("bottom").GetDouble());
    }

    /// <summary>An app that was built without any of it, as every one is unless somebody says so.</summary>
    [Fact]
    public void Lives_on_nothing_and_has_no_policy()
    {
        SayHello();
        Assert.EndsWith("""
            "ads":false,"shop":false,"policy":false}
            """, _phone.Told[^1]);
    }

    [Fact]
    public void Opens_its_privacy_policy_and_says_that_it_can()
    {
        _phone.HasPolicy = true;
        SayHello();
        Assert.True(Last.GetProperty("policy").GetBoolean());
        Say("""{"t":"open","what":"privacy"}""");
        Assert.Equal(["policy"], _phone.Done);
    }

    [Fact]
    public void A_page_that_loads_again_gets_what_it_had_just_saved()
    {
        Start();
        _bridge.Receive($$"""{"t":"save","data":{{JsonSerializer.Serialize(Progress(41))}}}""");
        _bridge.Receive($$"""{"t":"save","data":{{JsonSerializer.Serialize(Progress(42))}}}""");
        SayHello();
        Assert.Equal(Progress(42), Last.GetProperty("save").GetString());
    }

    [Fact]
    public void A_save_does_not_need_the_UI_thread()
    {
        _bridge.Receive($$"""{"t":"save","data":{{JsonSerializer.Serialize(Progress(1))}}}""");
        Assert.True(_progress.Flush(Patience));
        Assert.Equal(Progress(1), File.ReadAllText(Current));
        Assert.Empty(_phone.Ui);
    }

    [Fact]
    public void Everything_else_waits_for_the_UI_thread_and_keeps_its_order()
    {
        _bridge.Receive("""{"t":"haptic","kind":"light"}""");
        _bridge.Receive("""{"t":"haptic","kind":"error"}""");
        _bridge.Receive("""{"t":"share","text":"¡Mañana!"}""");
        _bridge.Receive("""{"t":"open","what":"classic"}""");
        _bridge.Receive("""{"t":"exit"}""");
        Assert.Empty(_phone.Done);
        _phone.RunUi();
        Assert.Equal(["vibrate Light", "vibrate Error", "share ¡Mañana!", "classic", "leave"], _phone.Done);
    }

    [Fact]
    public void Ignores_places_it_does_not_know_and_broken_messages()
    {
        Say("""{"t":"open","what":"settings"}""");
        Say("""{"t":"open","what":"https://example.com"}""");
        Say("{");
        Say("");
        Assert.Empty(_phone.Done);
        Assert.Empty(_phone.Told);
    }

    /// <summary>An app that was built without the money of the game (GameMoney), as every one is unless somebody says so.</summary>
    [Fact]
    public void Ignores_whatever_is_about_money()
    {
        Start();
        Say("""{"t":"stock","once":["golden_ticket"],"many":["coins_300","coins_1000"]}""");
        Say("""{"t":"age","band":"adult"}""");
        Say("""{"t":"video"}""");
        Say("""{"t":"drop"}""");
        Say("""{"t":"buy","product":"coins_300"}""");
        Say("""{"t":"restore"}""");
        Say("""{"t":"granted","receipt":"r1"}""");
        Assert.Empty(_phone.Told);
        Assert.Empty(_phone.Done);
    }

    [Fact]
    public void The_page_decides_what_back_does_once_it_has_a_screen()
    {
        _bridge.Back();
        Assert.Equal(["leave"], _phone.Done); // still loading: nothing to go back from

        SayHello();
        _bridge.Back();
        Assert.Equal(["leave", "leave"], _phone.Done);

        Say("""{"t":"drawn"}""");
        _bridge.Back();
        Assert.Equal(HostMessage.Back, _phone.Told[^1]);
        Assert.Equal(["leave", "leave", "shown"], _phone.Done);
    }

    [Fact]
    public void Sleeps_while_the_app_is_away_or_something_covers_the_game()
    {
        Start();
        _bridge.Pause(true);
        _bridge.Pause(true);
        _bridge.Pause(false);
        Assert.Equal([HostMessage.Sleep(true), HostMessage.Sleep(false)], _phone.Told);

        // Classic pages on top; the player leaves the app and comes back to them: the game goes on sleeping.
        _phone.Told.Clear();
        _bridge.Cover(true);
        _bridge.Pause(true);
        _bridge.Pause(false);
        Assert.Equal([HostMessage.Sleep(true)], _phone.Told);
        _bridge.Cover(false);
        Assert.Equal([HostMessage.Sleep(true), HostMessage.Sleep(false)], _phone.Told);
    }

    [Fact]
    public void A_page_that_loads_while_the_app_is_away_is_told_to_sleep()
    {
        _bridge.Pause(true);
        Assert.Empty(_phone.Told);
        SayHello();
        Assert.Equal(HostMessage.Sleep(true), _phone.Told[^1]);
    }

    [Fact]
    public void Tells_new_edges_once_and_never_with_a_progress()
    {
        _progress.Save(Progress(3));
        _phone.Edges = new(10, 10);
        _bridge.EdgesChanged(); // nobody is listening yet
        Assert.Empty(_phone.Told);

        SayHello();
        _bridge.EdgesChanged();
        Assert.Single(_phone.Told);

        _phone.Edges = new(10, 48);
        _bridge.EdgesChanged();
        _bridge.EdgesChanged();
        Assert.Equal(2, _phone.Told.Count);
        Assert.Equal(48, Last.GetProperty("bottom").GetDouble());
        Assert.Equal(JsonValueKind.Null, Last.GetProperty("save").ValueKind);
    }

    [Fact]
    public void A_link_waits_until_the_page_has_a_screen()
    {
        _bridge.Follow("#esta-aaaa");
        _bridge.Follow("#esta-bbbb"); // the last one wins
        SayHello();
        Assert.Single(_phone.Told);

        Say("""{"t":"drawn"}""");
        Assert.Equal(HostMessage.Link("#esta-bbbb"), _phone.Told[^1]);
        Say("""{"t":"drawn"}""");
        Assert.Equal(2, _phone.Told.Count); // only once

        _bridge.Follow("#esta-cccc");
        Assert.Equal(HostMessage.Link("#esta-cccc"), _phone.Told[^1]);
        Assert.Null(_bridge.PendingLink);
    }

    [Fact]
    public void A_link_outlives_a_page_that_died_before_seeing_it()
    {
        _bridge.Follow("#esta-aaaa");
        SayHello();
        var next = NewBridge();
        next.Follow(_bridge.PendingLink!);
        SayHello(next);
        next.Receive("""{"t":"drawn"}""");
        _phone.RunUi();
        Assert.Equal(HostMessage.Link("#esta-aaaa"), _phone.Told[^1]);
    }
}
