using Android.App;
using Android.Content.PM;
using Android.OS;
#if ADMOB
using BrainTrain.App.Services;
using Plugin.MauiMtAdmob;
#endif

namespace BrainTrain.App;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

#if ADMOB
        // Solo existe cuando la app se compiló con App ID de AdMob (en Debug, el de prueba de Google).
        AdMobSetup.ApplyChildDirectedSettings();
        CrossMauiMTAdmob.Current.Init(this, BuildConfig.AdMobAppId,
            license: AdMobSetup.License,
            tagForUnderAgeOfConsent: true,
            initialiseConsentAtStartup: AdMobSetup.ConsentAvailable,
            debugMode: AdMobSetup.DebugMode);
#endif
    }
}
