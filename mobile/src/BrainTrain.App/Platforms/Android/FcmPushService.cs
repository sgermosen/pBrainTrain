#if FCM
using Android.App;
using Android.Gms.Extensions;
using BrainTrain.App.Core;
using Firebase;
using Firebase.Messaging;
using AApplication = Android.App.Application;

namespace BrainTrain.App.Platforms.Android;

// Firebase Messaging 25.1 marca obsoletos getToken() y onNewToken() a favor del registro por Installation
// ID (register()/onRegistered()), que entrega el ID de instalación en lugar del token de registro. El
// servidor envía con FCM HTTP v1 a "message.token", así que la app usa la API de token: sigue siendo la
// predeterminada (FcmManifest.xml deja firebase_messaging_installation_id_enabled en false). Pasar a FID
// exige cambiar primero el envío del servidor.
#pragma warning disable CS0618, CS0672

/// <summary>
/// Push de Android con Firebase Cloud Messaging. Solo existe cuando la app se compiló con
/// google-services.json (constante FCM); el token viaja a POST /api/v1/me/devices como "GooglePlay".
/// </summary>
public sealed class FcmPushService : IPushService
{
    private static readonly TimeSpan TokenTimeout = TimeSpan.FromSeconds(30);

    public string? Platform => StorePlatforms.GooglePlay;

    public event EventHandler<string>? TokenChanged;

    public Task<bool> RequestPermissionAsync() => AndroidNotifications.RequestPermissionAsync();

    public async Task<string?> GetTokenAsync(CancellationToken ct = default)
    {
        if (!IsFirebaseReady())
            return null;
        var messaging = FirebaseMessaging.Instance;
        // Desde ahora FCM mantiene el token al día solo (OnNewToken); el manifiesto lo deja apagado
        // hasta que hay sesión (FcmManifest.xml).
        messaging.AutoInitEnabled = true;
        var token = await messaging.GetToken().AsAsync<Java.Lang.String>().WaitAsync(TokenTimeout, ct);
        return token?.ToString();
    }

    /// <summary>FCM rotó el token (PushMessagingService.OnNewToken).</summary>
    internal void OnNewToken(string token) => TokenChanged?.Invoke(this, token);

    /// <summary>
    /// Firebase arranca solo con los recursos que genera google-services.json. Si el archivo venía
    /// incompleto no hay app de Firebase y pedir el token lanzaría: entonces no hay push y nada más.
    /// </summary>
    private static bool IsFirebaseReady()
    {
        var context = AApplication.Context;
        return FirebaseApp.GetApps(context).Count > 0 || FirebaseApp.InitializeApp(context) is not null;
    }
}

/// <summary>Recibe de FCM los tokens nuevos y los push que llegan con la app abierta.</summary>
[Service(Exported = false)]
[IntentFilter(["com.google.firebase.MESSAGING_EVENT"])]
public sealed class PushMessagingService : FirebaseMessagingService
{
    public override void OnNewToken(string token)
    {
        base.OnNewToken(token);
        (IPlatformApplication.Current?.Services.GetService<IPushService>() as FcmPushService)?.OnNewToken(token);
    }

    /// <summary>
    /// Con la app en segundo plano FCM muestra el aviso solo (ícono y canal de FcmManifest.xml); en primer
    /// plano llega aquí y se muestra igual.
    /// </summary>
    public override void OnMessageReceived(RemoteMessage message)
    {
        base.OnMessageReceived(message);
        if (message.GetNotification() is { } notification)
            AndroidNotifications.ShowPush(this, notification.Title, notification.Body);
    }
}

#pragma warning restore CS0618, CS0672
#endif
