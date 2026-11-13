#if IOS || MACCATALYST
using BrainTrain.App.Core;
using Foundation;
using UserNotifications;

namespace BrainTrain.App.Services;

/// <summary>
/// Notificaciones en iOS / Mac Catalyst (UNUserNotificationCenter), compartidas por el recordatorio
/// diario y el push de APNs: el permiso y la presentación con la app abierta.
/// </summary>
public static class AppleNotifications
{
    // UNUserNotificationCenter guarda su delegado como referencia débil: este campo lo mantiene vivo.
    private static readonly ForegroundPresenter Presenter = new();

    /// <summary>
    /// Por defecto iOS calla los avisos que llegan con la app en primer plano; así se ven igual que
    /// fuera de ella. Se instala al terminar de arrancar (Apple pide hacerlo antes de que termine).
    /// </summary>
    public static void ShowWhileInForeground() => UNUserNotificationCenter.Current.Delegate = Presenter;

    /// <summary>Pide permiso para avisos con sonido. iOS solo pregunta una vez; después responde lo elegido.</summary>
    public static Task<bool> RequestAuthorizationAsync()
    {
        var result = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        UNUserNotificationCenter.Current.RequestAuthorization(
            UNAuthorizationOptions.Alert | UNAuthorizationOptions.Sound,
            (granted, _) => result.TrySetResult(granted));
        return result.Task;
    }

    private sealed class ForegroundPresenter : UNUserNotificationCenterDelegate
    {
        public override void WillPresentNotification(
            UNUserNotificationCenter center, UNNotification notification,
            Action<UNNotificationPresentationOptions> completionHandler) =>
            completionHandler(UNNotificationPresentationOptions.Banner
                              | UNNotificationPresentationOptions.List
                              | UNNotificationPresentationOptions.Sound);
    }
}

/// <summary>
/// Recordatorio diario local en iOS / Mac Catalyst: una notificación de calendario que se repite cada
/// día a la hora elegida. El sistema la conserva aunque la app se cierre o el teléfono se reinicie.
/// </summary>
public sealed class AppleReminderScheduler : IReminderScheduler
{
    /// <summary>Identificador fijo: programar de nuevo reemplaza el recordatorio anterior.</summary>
    internal const string RequestId = "braintrain.daily";

    public Task<bool> RequestPermissionAsync() => AppleNotifications.RequestAuthorizationAsync();

    public Task ScheduleDailyAsync(TimeSpan localTime, string title, string message)
    {
        var center = UNUserNotificationCenter.Current;
        center.RemovePendingNotificationRequests([RequestId]);

        var content = new UNMutableNotificationContent
        {
            Title = title,
            Body = message,
            Sound = UNNotificationSound.Default
        };
        // Solo hora y minuto: el calendario del usuario dispara el aviso todos los días a esa hora local.
        var trigger = UNCalendarNotificationTrigger.CreateTrigger(
            new NSDateComponents { Hour = localTime.Hours, Minute = localTime.Minutes }, repeats: true);
        return center.AddNotificationRequestAsync(UNNotificationRequest.FromIdentifier(RequestId, content, trigger));
    }

    public Task CancelAllAsync()
    {
        var center = UNUserNotificationCenter.Current;
        center.RemovePendingNotificationRequests([RequestId]);
        center.RemoveDeliveredNotifications([RequestId]);
        return Task.CompletedTask;
    }
}
#endif
