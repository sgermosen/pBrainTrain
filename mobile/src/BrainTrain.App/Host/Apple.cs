#if IOS || MACCATALYST
using BrainTrain.App.Core.Host;
using Foundation;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using UIKit;
using WebKit;

namespace BrainTrain.App.Host;

public sealed partial class GamePage
{
    /// <summary>WebKit comes with the system, so the version that the app asks for (SupportedOSPlatformVersion) is the check.</summary>
    private static partial bool CanDraw() => true;

    private static partial void OpenEngineStore() { }

    /// <summary>Here the page reads them by itself, from env(safe-area-inset-*).</summary>
    private static partial Edges ReadEdges(GameWebView web) => default;

    /// <summary>There is no back button, and an app does not send itself to the background.</summary>
    private partial void LeaveApp() { }
}

public sealed class GameWebViewHandler : HybridWebViewHandler
{
    private Guard? _guard; // the web view only holds it weakly

    protected override void ConnectHandler(WKWebView platformView)
    {
        platformView.Opaque = false; // white until the page paints otherwise
        platformView.ScrollView.BackgroundColor = Color.FromArgb(GamePage.BootColor).ToPlatform();
        platformView.ScrollView.Bounces = false;
        platformView.ScrollView.ContentInsetAdjustmentBehavior = UIScrollViewContentInsetAdjustmentBehavior.Never;
        platformView.NavigationDelegate = _guard = new Guard((GameWebView)VirtualView);
        base.ConnectHandler(platformView);
    }

    private sealed class Guard(GameWebView view) : WKNavigationDelegate
    {
        private readonly WeakReference<GameWebView> _view = new(view);

        public override void DecidePolicy(WKWebView webView, WKNavigationAction navigationAction, Action<WKNavigationActionPolicy> decisionHandler) =>
            decisionHandler(PageOrigin.CanGoTo(navigationAction.Request.Url?.AbsoluteString) ? WKNavigationActionPolicy.Allow : WKNavigationActionPolicy.Cancel);

        public override void ContentProcessDidTerminate(WKWebView webView)
        {
            if (_view.TryGetTarget(out var gone))
                gone.OnRendererGone();
        }
    }
}

internal static class GameHaptics
{
    public static void Play(Buzz kind)
    {
        if (kind == Buzz.Light)
        {
            using var tap = new UIImpactFeedbackGenerator(UIImpactFeedbackStyle.Light);
            tap.ImpactOccurred();
            return;
        }
        using var answer = new UINotificationFeedbackGenerator();
        answer.NotificationOccurred(kind == Buzz.Success ? UINotificationFeedbackType.Success : UINotificationFeedbackType.Error);
    }
}
#endif
