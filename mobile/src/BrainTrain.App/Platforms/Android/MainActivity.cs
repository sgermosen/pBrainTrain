using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Content.Res;
using Android.Graphics.Drawables;
using Android.OS;
using AndroidX.Core.View;
using BrainTrain.App.Host;
using Color = Android.Graphics.Color;
using OnBackPressedCallback = AndroidX.Activity.OnBackPressedCallback;

namespace BrainTrain.App;

// The name can never change: the icon that somebody has on the home screen points to it, and an update with another one
// takes that icon away. Left to .NET, it would come out of the names of this class, its namespace and the assembly.
//
// Whatever is listed in ConfigurationChanges does not build the activity again, and with it the page of the game: turning
// or unfolding the phone, the dark theme, a Bluetooth keyboard.
[Activity(Name = "com.sgrysoft.chispasmentales.MainActivity", Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Navigation)]
public class MainActivity : MauiAppCompatActivity
{
    /// <summary>From this width on (in dp) Android itself speaks of a tablet.</summary>
    private const int Tablet = 600;
    private const int FileRequest = 0x4B31;

    private readonly BackButton _back = new();
    private TaskCompletionSource<Android.Net.Uri?>? _file;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        KeepPhonesUpright(Resources?.Configuration);
        base.OnCreate(savedInstanceState);

        Window?.SetBackgroundDrawable(new ColorDrawable(Color.ParseColor(GamePage.BootColor)));
        // After base: the last one to come is the first one asked, and MAUI's would close the app.
        OnBackPressedDispatcher.AddCallback(this, _back);
    }

    /// <summary>
    /// The player chooses a file, or where to leave one, in the screen that Android has for it. The app sees that file and
    /// no other, so it needs no permission.
    /// </summary>
    /// <returns>null if they choose none.</returns>
    internal Task<Android.Net.Uri?> ChooseFileAsync(Intent how)
    {
        _file?.TrySetResult(null);
        var file = _file = new();
        StartActivityForResult(how, FileRequest);
        return file.Task;
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode == FileRequest)
            _file?.TrySetResult(resultCode == Result.Ok ? data?.Data : null);
    }

    public override void OnConfigurationChanged(Configuration newConfig)
    {
        base.OnConfigurationChanged(newConfig);
        KeepPhonesUpright(newConfig);
    }

    /// <summary>
    /// The game decides what the back button does, and it draws under the bars of the system: they turn transparent, with
    /// dark icons, because the top of the game is a bright sky.
    /// </summary>
    internal void ShowGame(GamePage game)
    {
        _back.Game = game;
        _back.Enabled = true;

        if (Window is not { } window || WindowCompat.GetInsetsController(window, window.DecorView) is not { } icons)
            return;
        icons.AppearanceLightStatusBars = true;
        icons.AppearanceLightNavigationBars = true;
        if (OperatingSystem.IsAndroidVersionAtLeast(29))
            window.NavigationBarContrastEnforced = false;
        // From Android 15 on the bars are always transparent and these colours do nothing.
        if (OperatingSystem.IsAndroidVersionAtLeast(35))
            return;
        window.SetStatusBarColor(Color.Transparent);
        // Before Android 8 the buttons of the navigation bar are always white.
        window.SetNavigationBarColor(OperatingSystem.IsAndroidVersionAtLeast(26) ? Color.Transparent : Color.Argb(0x66, 0, 0, 0));
    }

    private void KeepPhonesUpright(Configuration? screen) =>
        RequestedOrientation = screen?.SmallestScreenWidthDp < Tablet ? ScreenOrientation.Portrait : ScreenOrientation.Unspecified;

    private sealed class BackButton() : OnBackPressedCallback(false)
    {
        public GamePage? Game { get; set; }

        public override void HandleOnBackPressed() => Game?.Back();
    }
}
