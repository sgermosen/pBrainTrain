namespace BrainTrain.App.Host;

/// <summary>The web view that holds the game: one for the whole life of the app, because the page is the game that is open.</summary>
public sealed class GameWebView : HybridWebView
{
    public GameWebView()
    {
        HybridRoot = "game";
        BackgroundColor = Color.FromArgb(GamePage.BootColor); // a web view is white until its page paints
    }

    /// <summary>What the clock and the navigation bar cover may have changed.</summary>
    public event Action? EdgesChanged;

    /// <summary>The system killed the process that draws the page. This view stays blank for good: another one has to take its place.</summary>
    public event Action? RendererGone;

    internal void OnEdgesChanged() => EdgesChanged?.Invoke();
    internal void OnRendererGone() => RendererGone?.Invoke();
}
