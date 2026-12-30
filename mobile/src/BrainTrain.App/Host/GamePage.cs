using System.Globalization;
using System.Text;
using BrainTrain.App.Core.Host;

namespace BrainTrain.App.Host;

/// <summary>The game, on the whole screen. There is no other page in the app.</summary>
public sealed partial class GamePage : ContentPage, IGameShell
{
    /// <summary>The same in the splash (BrainTrain.App.csproj) and in the loading screen of the page (game/css/app.css), so that nothing flashes between them.</summary>
    public const string BootColor = "#6C4DFF";

    /// <summary>Two pages alive would save over each other. It can happen: another app may open this one again inside its own task.</summary>
    private static GamePage? s_playing;

    private readonly ProgressKeeper _progress;
    private readonly GameBooth? _booth;
    private readonly RestartGuard _restarts = new(TimeProvider.System);
    private GameWebView? _web;
    private GameBridge? _bridge;
    private bool _paused;

    /// <param name="booth">null in a build whose game has no videos and no purchases.</param>
    public GamePage(ProgressKeeper progress, GameBooth? booth)
    {
        _progress = progress;
        _booth = booth;
        BackgroundColor = Color.FromArgb(BootColor);
        SafeAreaEdges = SafeAreaEdges.None;
        Play();
    }

    /// <summary>The app goes to the background, or comes back.</summary>
    public void Pause(bool on)
    {
        _paused = on;
        if (on)
        {
            _bridge?.Pause(true);
            return;
        }
        TakeWindow();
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

    /// <summary>The back button. With a notice in the place of the game there is nobody to ask.</summary>
    public void Back()
    {
        if (_web is null)
            LeaveApp();
        else
            _bridge?.Back();
    }

    /// <summary>Builds the page, or says why it cannot be drawn.</summary>
    private void Play()
    {
        if (s_playing != this)
            s_playing?.Clear();
        s_playing = this;

        Clear();
        if (!CanDraw())
        {
            Content = NoticeView.OldEngine(OpenEngineStore);
            return;
        }

        var web = new GameWebView();
        GameBridge bridge = null!;
        // What a page that no longer exists still wanted to do is dropped.
        bridge = new GameBridge(this, _progress, action => Dispatcher.Dispatch(() => { if (_bridge == bridge) action(); }),
            DeviceInfo.Current.Platform.ToString().ToLowerInvariant(), $"{AppInfo.Current.VersionString} ({AppInfo.Current.BuildString})", _booth);
        bridge.Pause(_paused);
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
            Content = NoticeView.Stopped(() => { _restarts.Reset(); Play(); });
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
    bool IGameShell.HasPolicy => BuildConfig.PrivacyUrl.Length > 0;
    bool IGameShell.CanContribute => BuildConfig.ContributeUrl.Length > 0;
    bool IGameShell.HasSource => BuildConfig.SourceUrl.Length > 0;
    void IGameShell.Post(string message) => _web?.SendRawMessage(message);
    void IGameShell.Shown() => ReportDrawn();
    void IGameShell.Vibrate(Buzz kind) => GameHaptics.Play(kind);
    void IGameShell.Leave() => LeaveApp();

    async void IGameShell.Share(string text)
    {
        try
        {
            await Share.Default.RequestAsync(new ShareTextRequest { Title = AppInfo.Current.Name, Text = text });
        }
        catch (Exception e)
        {
            System.Diagnostics.Debug.WriteLine($"[Game] Could not share: {e.Message}");
        }
    }

    void IGameShell.OpenPolicy() => OpenPage(BuildConfig.PrivacyUrl);
    void IGameShell.OpenContribute() => OpenPage(BuildConfig.ContributeUrl);
    void IGameShell.OpenSource() => OpenPage(BuildConfig.SourceUrl);

    private static async void OpenPage(string address)
    {
        try
        {
            await Browser.Default.OpenAsync(address, BrowserLaunchMode.SystemPreferred);
        }
        catch (Exception e)
        {
            System.Diagnostics.Debug.WriteLine($"[Game] Could not open {address}: {e.Message}");
        }
    }

    /// <summary>No progress comes near this size: whatever is longer is another file.</summary>
    private const int LongestCopy = 4_000_000;

    private static string CopyName => $"{AppInfo.Current.Name} {DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.json";

    /// <returns>Empty for what is too long to be a copy.</returns>
    private static async Task<string> ReadCopyAsync(Stream file)
    {
        using var reader = new StreamReader(file, Encoding.UTF8);
        var text = new char[LongestCopy + 1];
        var length = await reader.ReadBlockAsync(text).ConfigureAwait(false);
        return length > LongestCopy ? "" : new string(text, 0, length);
    }

    /// <summary>The system measures from the tap on the icon to here.</summary>
    partial void ReportDrawn();

    /// <summary>What surrounds the page, the system bars and the back button, is for the game.</summary>
    partial void TakeWindow();

    /// <summary>The process that has just died may have been drawing an ad too.</summary>
    partial void CloseDeadAd();

    /// <summary>false if the web view of this phone is missing or too old.</summary>
    private static partial bool CanDraw();

    private static partial void OpenEngineStore();
    private static partial Edges ReadEdges(GameWebView web);
    private partial void LeaveApp();
}
