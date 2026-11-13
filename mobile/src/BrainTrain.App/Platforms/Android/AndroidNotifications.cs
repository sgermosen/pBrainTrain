using Android.App;
using Android.Content;
using BrainTrain.App.Core;

namespace BrainTrain.App.Platforms.Android;

/// <summary>
/// Notificaciones de Android que comparten el recordatorio diario y el push de FCM: el permiso
/// POST_NOTIFICATIONS (Android 13+), los canales (Android 8+) y el aviso con el ícono de BrainTrain.
/// </summary>
internal static class AndroidNotifications
{
    public const string DailyChannelId = "braintrain.daily";

    /// <summary>Canal de los push. FCM lo usa también con la app en segundo plano (FcmManifest.xml).</summary>
    public const string PushChannelId = "braintrain.push";

    private static int _nextPushId = 5000;

    /// <summary>En Android 13+ el permiso se pide en tiempo de ejecución; antes viene con la instalación.</summary>
    public static Task<bool> RequestPermissionAsync()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(33))
            return Task.FromResult(true);

        return MainThread.InvokeOnMainThreadAsync(async () =>
        {
            var status = await Permissions.CheckStatusAsync<Permissions.PostNotifications>();
            if (status != PermissionStatus.Granted)
                status = await Permissions.RequestAsync<Permissions.PostNotifications>();
            return status == PermissionStatus.Granted;
        });
    }

    /// <summary>
    /// Crea los canales (o les actualiza el nombre al idioma de la app). Se llama al arrancar para que FCM
    /// encuentre su canal aunque el primer push llegue con la app cerrada.
    /// </summary>
    public static void EnsureChannels(Context context)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26)
            || context.GetSystemService(Context.NotificationService) is not NotificationManager manager)
            return;

        manager.CreateNotificationChannel(new NotificationChannel(
            DailyChannelId, L.Notif_DailyChannel, NotificationImportance.Default) { Description = L.Notif_DailyChannelDesc });
        manager.CreateNotificationChannel(new NotificationChannel(
            PushChannelId, L.Notif_PushChannel, NotificationImportance.Default) { Description = L.Notif_PushChannelDesc });
    }

    /// <summary>Aviso con el ícono monocromo y el color de BrainTrain; al tocarlo abre la app.</summary>
    public static Notification Build(Context context, string channelId, string title, string text)
    {
        EnsureChannels(context);
        var builder = (OperatingSystem.IsAndroidVersionAtLeast(26)
                ? new Notification.Builder(context, channelId)
#pragma warning disable CA1422 // ruta legacy para API < 26 (sin canales)
                : new Notification.Builder(context))
#pragma warning restore CA1422
            .SetSmallIcon(Resource.Drawable.ic_stat_braintrain) // ícono propio monocromo (drawable vectorial)
            .SetColor(global::Android.Graphics.Color.ParseColor("#6C4DF4").ToArgb())
            .SetContentTitle(title)
            .SetContentText(text)
            .SetStyle(new Notification.BigTextStyle().BigText(text))
            .SetAutoCancel(true);

        var launch = context.PackageManager?.GetLaunchIntentForPackage(context.PackageName ?? "");
        if (launch is not null)
            builder.SetContentIntent(PendingIntent.GetActivity(
                context, 0, launch, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable));

        return builder.Build()!;
    }

    /// <summary>
    /// Push recibido con la app abierta: FCM no lo muestra solo en primer plano, así que se muestra igual
    /// que en segundo plano. Cada push es un aviso aparte (no se pisan entre sí).
    /// </summary>
    public static void ShowPush(Context context, string? title, string? body)
    {
        if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(body))
            return;
        if (context.GetSystemService(Context.NotificationService) is not NotificationManager manager)
            return;
        // Sin permiso (Android 13+) el sistema descarta el aviso; no hace falta comprobarlo aquí.
        manager.Notify(Interlocked.Increment(ref _nextPushId),
            Build(context, PushChannelId, title ?? "BrainTrain", body ?? ""));
    }
}
