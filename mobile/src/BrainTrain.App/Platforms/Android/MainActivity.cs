using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using BrainTrain.App.Core;
using BrainTrain.App.Services;
#if ADMOB
using Plugin.MauiMtAdmob;
#endif

namespace BrainTrain.App;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
// braintrain://duel/{CODE} (botón «Abrir en BrainTrain» de la página del duelo) abre Duelos con el código.
[IntentFilter([Intent.ActionView],
    Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable],
    DataScheme = DeepLinks.Scheme, DataHost = DeepLinks.DuelHost)]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        // Enlace con la app cerrada. Al recrear la actividad (savedInstanceState) el intent es el de antes.
        if (savedInstanceState is null)
            OpenDeepLink(Intent);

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

    /// <summary>Enlace con la app abierta (LaunchMode SingleTop: llega a la misma actividad).</summary>
    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        OpenDeepLink(intent);
    }

    private static void OpenDeepLink(Intent? intent)
    {
        // Abrir la app desde Recientes vuelve a entregar el último intent: no es un enlace nuevo.
        if (intent?.Action != Intent.ActionView || intent.Flags.HasFlag(ActivityFlags.LaunchedFromHistory))
            return;
        DeepLinkRouter.Open(intent.DataString);
    }
}
