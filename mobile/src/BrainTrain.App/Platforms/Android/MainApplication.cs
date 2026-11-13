using Android.App;
using Android.Runtime;
using BrainTrain.App.Platforms.Android;

namespace BrainTrain.App;

[Application]
public class MainApplication : MauiApplication
{
	public MainApplication(IntPtr handle, JniHandleOwnership ownership)
		: base(handle, ownership)
	{
	}

	protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

	public override void OnCreate()
	{
		base.OnCreate(); // crea la app MAUI (y fija el idioma de los textos)
		// Canales de notificación listos antes del primer push (FCM los usa aunque la app no se abra).
		AndroidNotifications.EnsureChannels(this);
	}
}
