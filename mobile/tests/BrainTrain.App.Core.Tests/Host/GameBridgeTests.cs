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
        _bridge = new GameBridge(_phone, _progress, _phone.OnUi, "android", "1.0.0");
    }

    /// <summary>The answer to a hello waits for the progress, so it reaches the UI thread a little later.</summary>
    private void SayHello()
    {
        _bridge.Receive("""{"t":"hello"}""");
        RunUiWhenAsked();
    }

    private void RunUiWhenAsked()
    {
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
    public void Lives_on_nothing_and_opens_no_page()
    {
        SayHello();
        Assert.EndsWith("""
            "ads":false,"shop":false,"policy":false,"contribute":false,"source":false}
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
    public void Opens_the_page_about_helping_and_says_that_it_can()
    {
        _phone.CanContribute = true;
        SayHello();
        Assert.True(Last.GetProperty("contribute").GetBoolean());
        Say("""{"t":"open","what":"contribute"}""");
        Assert.Equal(["contribute"], _phone.Done);
    }

    [Fact]
    public void Opens_its_source_code_and_says_that_it_can()
    {
        _phone.HasSource = true;
        SayHello();
        Assert.True(Last.GetProperty("source").GetBoolean());
        Say("""{"t":"open","what":"source"}""");
        Assert.Equal(["source"], _phone.Done);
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
        _bridge.Receive("""{"t":"open","what":"privacy"}""");
        _bridge.Receive("""{"t":"exit"}""");
        Assert.Empty(_phone.Done);
        _phone.RunUi();
        Assert.Equal(["vibrate Light", "vibrate Error", "share ¡Mañana!", "policy", "leave"], _phone.Done);
    }

    /// <summary>The player takes their time in the screen of files, and the game goes on hearing the rest meanwhile.</summary>
    [Theory]
    [InlineData(CopyEnd.Done, "done")]
    [InlineData(CopyEnd.Cancelled, "cancelled")]
    [InlineData(CopyEnd.Failed, "failed")]
    public void Keeps_a_copy_wherever_the_player_says_and_tells_how_it_ended(CopyEnd end, string why)
    {
        Start();
        Say($$"""{"t":"keep","data":{{JsonSerializer.Serialize(Progress(7))}}}""");
        Say("""{"t":"haptic","kind":"light"}""");
        Assert.Equal([$"keep {Progress(7)}", "vibrate Light"], _phone.Done);
        Assert.Empty(_phone.Told);
        _phone.Kept.SetResult(end);
        RunUiWhenAsked();
        Assert.Equal([$$"""{"t":"kept","why":"{{why}}"}"""], _phone.Told);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("a file of \"another\" thing")]
    public void Hands_over_the_file_that_the_player_chooses(string? text)
    {
        Start();
        Say("""{"t":"pick"}""");
        Assert.Equal(["pick"], _phone.Done);
        _phone.Picked.SetResult(text);
        RunUiWhenAsked();
        Assert.Equal("picked", Last.GetProperty("t").GetString());
        Assert.Equal(text, Last.GetProperty("text").GetString());
        Assert.True(_progress.Flush(Patience));
        Assert.False(File.Exists(Current), "the page decides whether it is a copy");
    }

    /// <summary>"classic" is what the first pages of the game asked for: the app that had those screens is gone.</summary>
    [Fact]
    public void Ignores_places_it_does_not_know_and_broken_messages()
    {
        Say("""{"t":"open","what":"classic"}""");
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
    public void Sleeps_while_the_app_is_away()
    {
        Start();
        _bridge.Pause(true);
        _bridge.Pause(true);
        _bridge.Pause(false);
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
}
