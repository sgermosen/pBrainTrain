using Foundation;
#if ADMOB
using BrainTrain.App.Services;
using Plugin.MauiMtAdmob;
#endif

namespace BrainTrain.App;

[Register("AppDelegate")]
public class AppDelegate : MauiUIApplicationDelegate
{
    public AppDelegate()
    {
#if ADMOB
        // Solo existe cuando la app se compiló con App ID de AdMob (GADApplicationIdentifier entra al
        // Info.plist desde BrainTrain.App.csproj). Sin seguimiento (ATT): es una app que usan niños.
        AdMobSetup.ApplyChildDirectedSettings();
        CrossMauiMTAdmob.Current.Init(
            license: AdMobSetup.License,
            tagForUnderAgeOfConsent: true,
            initialiseConsentAtStartup: AdMobSetup.ConsentAvailable,
            debugMode: AdMobSetup.DebugMode,
            handleTrackingAuthorization: false);
#endif
    }

    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
