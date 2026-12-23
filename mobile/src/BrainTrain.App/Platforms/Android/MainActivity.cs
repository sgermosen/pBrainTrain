using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Content.Res;
using Android.Graphics.Drawables;
using Android.OS;
using AndroidX.Core.View;
using BrainTrain.App.Core;
using BrainTrain.App.Host;
using BrainTrain.App.Services;
using Color = Android.Graphics.Color;
using OnBackPressedCallback = AndroidX.Activity.OnBackPressedCallback;

namespace BrainTrain.App;

// Whatever is listed in ConfigurationChanges does not build the activity again, and with it the page of the game: turning
// or unfolding the phone, the dark theme, a Bluetooth keyboard.
[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Navigation)]
// braintrain://duel/{CODE} (the button «Abrir en BrainTrain» of the page of the duel) opens Duels with the code.
[IntentFilter([Intent.ActionView],
    Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable],
    DataScheme = DeepLinks.Scheme, DataHost = DeepLinks.DuelHost)]
public class MainActivity : MauiAppCompatActivity
{
    /// <summary>From this width on (in dp) Android itself speaks of a tablet.</summary>
    private const int Tablet = 600;

    private readonly BackButton _back = new();
    private (bool StatusLight, bool NavigationLight, int Status, int Navigation)? _oldBars;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        KeepPhonesUpright(Resources?.Configuration);
        base.OnCreate(savedInstanceState);

        Window?.SetBackgroundDrawable(new ColorDrawable(Color.ParseColor(GamePage.BootColor)));
        // After base: the last one to come is the first one asked, and MAUI's would close the app.
        OnBackPressedDispatcher.AddCallback(this, _back);

        // A link that opened the app. When the activity is built again (savedInstanceState) the intent is the old one.
        if (savedInstanceState is null)
            OpenDeepLink(Intent);
    }

    /// <summary>A link with the app open (LaunchMode SingleTop: it comes to this same activity).</summary>
    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        OpenDeepLink(intent);
    }

    public override void OnConfigurationChanged(Configuration newConfig)
    {
        base.OnConfigurationChanged(newConfig);
        KeepPhonesUpright(newConfig);
    }

    /// <summary>
    /// The game is on top (null: an old page is). It decides what the back button does, and it draws under the bars of
    /// the system: they turn transparent, with dark icons, because the top of the game is a bright sky.
    /// </summary>
    internal void ShowGame(GamePage? game)
    {
        _back.Game = game;
        _back.Enabled = game is not null;

        if (Window is not { } window || WindowCompat.GetInsetsController(window, window.DecorView) is not { } icons)
            return;
        if (game is not null)
        {
            _oldBars ??= (icons.AppearanceLightStatusBars, icons.AppearanceLightNavigationBars, window.StatusBarColor, window.NavigationBarColor);
            Bars(window, icons, (true, true, Color.Transparent.ToArgb(), Color.Transparent.ToArgb()));
        }
        else if (_oldBars is { } old)
        {
            Bars(window, icons, old);
        }
    }

    private static void Bars(Android.Views.Window window, WindowInsetsControllerCompat icons, (bool StatusLight, bool NavigationLight, int Status, int Navigation) look)
    {
        icons.AppearanceLightStatusBars = look.StatusLight;
        icons.AppearanceLightNavigationBars = look.NavigationLight;
        if (OperatingSystem.IsAndroidVersionAtLeast(29))
            window.NavigationBarContrastEnforced = !look.NavigationLight;
        // From Android 15 on the bars are always transparent and these colours do nothing.
        if (OperatingSystem.IsAndroidVersionAtLeast(35))
            return;
        window.SetStatusBarColor(new Color(look.Status));
        // Before Android 8 the buttons of the navigation bar are always white.
        window.SetNavigationBarColor(look.NavigationLight && !OperatingSystem.IsAndroidVersionAtLeast(26) ? Color.Argb(0x66, 0, 0, 0) : new Color(look.Navigation));
    }

    private void KeepPhonesUpright(Configuration? screen) =>
        RequestedOrientation = screen?.SmallestScreenWidthDp < Tablet ? ScreenOrientation.Portrait : ScreenOrientation.Unspecified;

    private static void OpenDeepLink(Intent? intent)
    {
        // Opening the app from the recent ones delivers the last intent again: it is not a new link.
        if (intent?.Action != Intent.ActionView || intent.Flags.HasFlag(ActivityFlags.LaunchedFromHistory))
            return;
        DeepLinkRouter.Open(intent.DataString);
    }

    private sealed class BackButton() : OnBackPressedCallback(false)
    {
        public GamePage? Game { get; set; }

        public override void HandleOnBackPressed() => Game?.Back();
    }
}
