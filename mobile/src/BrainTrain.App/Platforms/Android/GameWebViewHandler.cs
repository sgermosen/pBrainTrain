using Android.Webkit;
using AndroidX.Core.View;
using BrainTrain.App.Core.Host;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using AView = Android.Views.View;
using AWebView = Android.Webkit.WebView;

namespace BrainTrain.App.Host;

/// <summary>Closes the web view to everything that is not the game, and notices when the system kills its process.</summary>
public sealed class GameWebViewHandler : HybridWebViewHandler
{
    protected override AWebView CreatePlatformView()
    {
        var view = base.CreatePlatformView();
        view.OverScrollMode = Android.Views.OverScrollMode.Never;
        var settings = view.Settings;
        settings.MediaPlaybackRequiresUserGesture = false;
        settings.AllowFileAccess = false;
        settings.AllowContentAccess = false;
        settings.SetGeolocationEnabled(false);
#if DEBUG
        AWebView.SetWebContentsDebuggingEnabled(true);
#endif
        return view;
    }

    protected override void ConnectHandler(AWebView platformView)
    {
        base.ConnectHandler(platformView);
        var view = (GameWebView)VirtualView;
        platformView.SetWebViewClient(new Client(this, view));
        ViewCompat.SetOnApplyWindowInsetsListener(platformView, new EdgesListener(view));
    }

    protected override void DisconnectHandler(AWebView platformView)
    {
        ViewCompat.SetOnApplyWindowInsetsListener(platformView, null);
        base.DisconnectHandler(platformView);
        platformView.Destroy(); // MAUI leaves it to the garbage collector, with the page still running and saving
    }

    private sealed class Client(GameWebViewHandler handler, GameWebView view) : MauiHybridWebViewClient(handler)
    {
        private readonly WeakReference<GameWebView> _view = new(view);

        public override bool ShouldOverrideUrlLoading(AWebView? view, IWebResourceRequest? request) =>
            !PageOrigin.CanGoTo(request?.Url?.ToString());

        public override WebResourceResponse? ShouldInterceptRequest(AWebView? view, IWebResourceRequest? request) =>
            PageOrigin.Allows(request?.Url?.ToString())
                ? base.ShouldInterceptRequest(view, request)
                : new WebResourceResponse("text/plain", "utf-8", 403, "Forbidden", new Dictionary<string, string>(), Stream.Null);

        public override bool OnRenderProcessGone(AWebView? view, RenderProcessGoneDetail? detail)
        {
            if (_view.TryGetTarget(out var gone))
                gone.OnRendererGone();
            return true; // MAUI does not answer this one, and then Android stops the whole app
        }
    }

    private sealed class EdgesListener(GameWebView view) : Java.Lang.Object, IOnApplyWindowInsetsListener
    {
        private readonly WeakReference<GameWebView> _view = new(view);

        public WindowInsetsCompat? OnApplyWindowInsets(AView? v, WindowInsetsCompat? insets)
        {
            if (_view.TryGetTarget(out var target))
                target.OnEdgesChanged();
            return v is null || insets is null ? insets : ViewCompat.OnApplyWindowInsets(v, insets);
        }
    }
}
