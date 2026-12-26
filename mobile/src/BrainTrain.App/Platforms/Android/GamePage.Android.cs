using Android.Content;
using Android.Webkit;
using AndroidX.Core.View;
using BrainTrain.App.Core.Host;
using AView = Android.Views.View;
using AWebView = Android.Webkit.WebView;

namespace BrainTrain.App.Host;

public sealed partial class GamePage
{
    /// <summary>Asking for it loads the web engine, which the page needs anyway. It cannot change while the app lives.</summary>
    private static string? s_userAgent;

    private MainActivity? Activity => Window?.Handler?.PlatformView as MainActivity;

    partial void ReportDrawn() => Activity?.ReportFullyDrawn();
    partial void TakeWindow(bool on) => Activity?.ShowGame(on ? this : null);

    /// <summary>One that has not ended stays black, and Google's screen does not let the back button close it. The build may not have that class.</summary>
    partial void CloseDeadAd()
    {
        if (Platform.CurrentActivity is { } top && top.Class.Name == "com.google.android.gms.ads.AdActivity")
            top.Finish();
    }

    private static partial bool CanDraw()
    {
        try
        {
            return WebEngine.CanPlay(s_userAgent ??= WebSettings.GetDefaultUserAgent(Platform.AppContext));
        }
        catch (Exception e) // somebody disabled the web view, or it is being updated at this moment
        {
            System.Diagnostics.Debug.WriteLine($"[Game] There is no web view: {e.Message}");
            return false;
        }
    }

    /// <summary>The web view is an app of its own: Android System WebView on most phones, Chrome on those with Android 7 to 9.</summary>
    private static partial void OpenEngineStore()
    {
        // Android 7 does not say which one it uses.
        var package = (OperatingSystem.IsAndroidVersionAtLeast(26) ? AWebView.CurrentWebViewPackage?.PackageName : "com.android.chrome") ?? "com.google.android.webview";
        foreach (var address in new[] { $"market://details?id={package}", $"https://play.google.com/store/apps/details?id={package}" })
        {
            try
            {
                Platform.AppContext.StartActivity(new Intent(Intent.ActionView, Android.Net.Uri.Parse(address)).AddFlags(ActivityFlags.NewTask));
                return;
            }
            catch (ActivityNotFoundException)
            {
                // a phone without that store
            }
        }
    }

    private static partial Edges ReadEdges(GameWebView web)
    {
        if (web.Handler?.PlatformView is not AView view || ViewCompat.GetRootWindowInsets(view) is not { } window
            || window.GetInsets(WindowInsetsCompat.Type.SystemBars() | WindowInsetsCompat.Type.DisplayCutout()) is not { } covered)
            return default;
        var density = view.Resources?.DisplayMetrics?.Density ?? 1;
        return new(covered.Top / density, covered.Bottom / density);
    }

    private partial void LeaveApp() => Activity?.MoveTaskToBack(true);
}
