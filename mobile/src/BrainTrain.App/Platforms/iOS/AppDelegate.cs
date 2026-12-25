using Foundation;
#if APNS
using BrainTrain.App.Core;
using BrainTrain.App.Services;
using UIKit;
#endif

namespace BrainTrain.App;

[Register("AppDelegate")]
public class AppDelegate : MauiUIApplicationDelegate
{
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
