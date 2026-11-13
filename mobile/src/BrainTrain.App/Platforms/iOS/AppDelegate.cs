using Foundation;
#if ADMOB || APNS
using BrainTrain.App.Services;
#endif
#if ADMOB
using Plugin.MauiMtAdmob;
#endif
#if APNS
using BrainTrain.App.Core;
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

#if APNS
    // Respuestas de APNs a RegisterForRemoteNotifications (ApnsPushService). MauiUIApplicationDelegate no
    // las implementa: se exportan con su selector de Objective-C.
    [Export("application:didRegisterForRemoteNotificationsWithDeviceToken:")]
    public void RegisteredForRemoteNotifications(UIApplication application, NSData deviceToken) =>
        Push?.OnRegistered(deviceToken.ToArray());

    [Export("application:didFailToRegisterForRemoteNotificationsWithError:")]
    public void FailedToRegisterForRemoteNotifications(UIApplication application, NSError error) =>
        Push?.OnRegistrationFailed(error.LocalizedDescription);

    private static ApnsPushService? Push =>
        IPlatformApplication.Current?.Services.GetService<IPushService>() as ApnsPushService;
#endif
}
