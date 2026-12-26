using BrainTrain.App.Core;
using BrainTrain.App.Core.Host;

namespace BrainTrain.App.Host;

/// <summary>The home of the app: the game, on the whole screen.</summary>
public sealed partial class GamePage : ContentPage, IGameShell
{
    /// <summary>The same in the splash (BrainTrain.App.csproj) and in the loading screen of the page (game/css/app.css), so that nothing flashes between them.</summary>
    public const string BootColor = "#6C4DFF";

    /// <summary>Two pages alive would save over each other. It can happen: another app may open this one again inside its own task.</summary>
    private static GamePage? s_playing;

    private readonly ProgressKeeper _progress;
    private readonly IShareService _share;
    private readonly AppLinks _links;
    private readonly ILinkOpener _opener;
    private readonly GameBooth? _booth;
    private readonly RestartGuard _restarts = new(TimeProvider.System);
    private GameWebView? _web;
    private GameBridge? _bridge;
    private bool _paused;
    private bool _covered;

    /// <param name="booth">null in a build whose game has no videos and no purchases.</param>
    public GamePage(ProgressKeeper progress, IShareService share, AppLinks links, ILinkOpener opener, GameBooth? booth)
    {
        _progress = progress;
        _share = share;
        _links = links;
        _opener = opener;
        _booth = booth;
        BackgroundColor = Color.FromArgb(BootColor);
        SafeAreaEdges = SafeAreaEdges.None;
        Shell.SetNavBarIsVisible(this, false);
        Play();
    }

    /// <summary>The player asked for the pages of the first version of the app.</summary>
    public event Action? ClassicAsked;

    /// <summary>The game can be seen: whatever could wait until now can start.</summary>
    public event Action? Drawn;

    /// <summary>The app goes to the background, or comes back.</summary>
    public void Pause(bool on)
    {
        _paused = on;
        if (on)
        {
            _bridge?.Pause(true);
            return;
        }
        TakeWindow(!_covered);
        if (_web is null || s_playing != this)
            Play();
        else
            _bridge?.Pause(false);
    }

    /// <summary>The window is going away, and the page with it.</summary>
    public void Close()
    {
        Clear();
        if (s_playing == this)
            s_playing = null;
    }

    /// <summary>The back button, while the game is on top. With a notice in its place there is nobody to ask.</summary>
    public void Back()
    {
        if (_web is null)
            LeaveApp();
        else
            _bridge?.Back();
    }

    /// <summary>A link opened the app; its tail (<c>#reto-…</c>, <c>#esta-…</c>) is for the page.</summary>
    public void Follow(string hash) => _bridge?.Follow(hash);

    protected override void OnAppearing()
    {
        base.OnAppearing();
        Cover(false);
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        Cover(true);
    }

    private void Cover(bool on)
    {
        _covered = on;
        _bridge?.Cover(on);
        TakeWindow(!on);
    }

    /// <summary>Builds the page, or says why it cannot be drawn.</summary>
    private void Play()
    {
        if (s_playing != this)
            s_playing?.Clear();
        s_playing = this;

        var link = _bridge?.PendingLink;
        Clear();
        if (!CanDraw())
        {
            Content = new NoticeView(L.Game_OldEngineTitle, L.Game_OldEngineText, L.Game_OldEngineButton, OpenEngineStore);
            return;
        }

        var web = new GameWebView();
        GameBridge bridge = null!;
        // What a page that no longer exists still wanted to do is dropped.
        bridge = new GameBridge(this, _progress, action => Dispatcher.Dispatch(() => { if (_bridge == bridge) action(); }),
            DeviceInfo.Current.Platform.ToString().ToLowerInvariant(), AppInfo.Current.VersionString, _booth);
        bridge.Pause(_paused);
        bridge.Cover(_covered);
        if (link is not null)
            bridge.Follow(link);
        web.RawMessageReceived += (_, e) => bridge.Receive(e.Message);
        web.EdgesChanged += bridge.EdgesChanged;
        web.RendererGone += () => Dispatcher.Dispatch(() => { if (_web == web) Rebuild(); });
        (_web, _bridge) = (web, bridge);
        Content = web;
    }

    /// <summary>In the background it waits for the player to come back: the system wanted the memory.</summary>
    private void Rebuild()
    {
        Clear();
        CloseDeadAd();
        if (_paused)
            return;
        if (_restarts.MayRestart())
            Play();
        else
            Content = new NoticeView(L.Game_StoppedTitle, L.Game_StoppedText, L.Game_StoppedButton, () => { _restarts.Reset(); Play(); });
    }

    private void Clear()
    {
        if (_web is null)
            return;
        var web = _web;
        _web = null;
        Content = null;
        web.Handler?.DisconnectHandler();
    }

    Edges IGameShell.Edges => _web is null ? default : ReadEdges(_web);
    bool IGameShell.HasPolicy => _links.PrivacyUrl is not null;
    void IGameShell.Post(string message) => _web?.SendRawMessage(message);

    void IGameShell.Shown()
    {
        ReportDrawn();
        Drawn?.Invoke();
    }

    void IGameShell.Vibrate(Buzz kind) => GameHaptics.Play(kind);
    void IGameShell.OpenClassic() => ClassicAsked?.Invoke();
    void IGameShell.Leave() => LeaveApp();

    async void IGameShell.Share(string text)
    {
        try
        {
            await _share.ShareTextAsync("BrainTrain", text);
        }
        catch (Exception e)
        {
            System.Diagnostics.Debug.WriteLine($"[Game] Could not share: {e.Message}");
        }
    }

    async void IGameShell.OpenPolicy()
    {
        try
        {
            if (_links.PrivacyUrl is { } policy)
                await _opener.OpenAsync(policy);
        }
        catch (Exception e)
        {
            System.Diagnostics.Debug.WriteLine($"[Game] Could not open the privacy policy: {e.Message}");
        }
    }

    /// <summary>The system measures from the tap on the icon to here.</summary>
    partial void ReportDrawn();

    /// <summary>What surrounds the page (system bars, back button) belongs to the game only while it is on top.</summary>
    partial void TakeWindow(bool on);

    /// <summary>The process that has just died may have been drawing an ad too.</summary>
    partial void CloseDeadAd();

    /// <summary>false if the web view of this phone is missing or too old.</summary>
    private static partial bool CanDraw();

    private static partial void OpenEngineStore();
    private static partial Edges ReadEdges(GameWebView web);
    private partial void LeaveApp();
}
