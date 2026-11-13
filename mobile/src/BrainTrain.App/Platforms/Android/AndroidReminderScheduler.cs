using Android.App;
using Android.Content;
using Android.OS;
using BrainTrain.App.Core;
using AApplication = Android.App.Application;

namespace BrainTrain.App.Platforms.Android;

/// <summary>
/// Recordatorio diario con AlarmManager nativo (sin dependencias externas).
/// Usa alarmas inexactas repetitivas: suficientes para un hábito diario y sin
/// permisos especiales de alarma exacta.
/// </summary>
public sealed class AndroidReminderScheduler : IReminderScheduler
{
    internal const int RequestCode = 4801;

    public Task<bool> RequestPermissionAsync() => AndroidNotifications.RequestPermissionAsync();

    public Task ScheduleDailyAsync(TimeSpan localTime, string title, string message)
    {
        var context = AApplication.Context;
        var alarm = (AlarmManager?)context.GetSystemService(Context.AlarmService);
        if (alarm is null) return Task.CompletedTask;

        var now = DateTime.Now;
        var first = now.Date + localTime;
        if (first <= now) first = first.AddDays(1);
        var triggerAt = new DateTimeOffset(first).ToUnixTimeMilliseconds();

        alarm.SetInexactRepeating(AlarmType.RtcWakeup, triggerAt, AlarmManager.IntervalDay, BuildIntent(title, message));

        // Persistimos para reprogramar tras un reinicio del teléfono.
        Preferences.Set("bt.reminder.title", title);
        Preferences.Set("bt.reminder.message", message);
        return Task.CompletedTask;
    }

    public Task CancelAllAsync()
    {
        var context = AApplication.Context;
        var alarm = (AlarmManager?)context.GetSystemService(Context.AlarmService);
        alarm?.Cancel(BuildIntent("", ""));
        return Task.CompletedTask;
    }

    private static PendingIntent BuildIntent(string title, string message)
    {
        var context = AApplication.Context;
        var intent = new Intent(context, typeof(ReminderReceiver));
        intent.PutExtra("title", title);
        intent.PutExtra("message", message);
        return PendingIntent.GetBroadcast(context, RequestCode, intent,
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;
    }
}

[BroadcastReceiver(Enabled = true, Exported = false)]
public sealed class ReminderReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context?.GetSystemService(Context.NotificationService) is not NotificationManager manager) return;

        manager.Notify(AndroidReminderScheduler.RequestCode, AndroidNotifications.Build(
            context,
            AndroidNotifications.DailyChannelId,
            intent?.GetStringExtra("title") ?? "🧠 Tu reto diario te espera",
            intent?.GetStringExtra("message") ?? "5 minutos de ingenio mantienen tu racha viva."));
    }
}

/// <summary>Reprograma el recordatorio después de un reinicio del dispositivo.</summary>
[BroadcastReceiver(Enabled = true, Exported = true)]
[IntentFilter([Intent.ActionBootCompleted])]
public sealed class BootReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (intent?.Action != Intent.ActionBootCompleted) return;
        if (Preferences.Get(BrainTrain.App.Core.ViewModels.SettingsViewModel.ReminderEnabledKey, "0") != "1") return;

        if (TimeSpan.TryParse(Preferences.Get(BrainTrain.App.Core.ViewModels.SettingsViewModel.ReminderHourKey, "19:00"), out var time))
        {
            _ = new AndroidReminderScheduler().ScheduleDailyAsync(
                time,
                Preferences.Get("bt.reminder.title", "🧠 Tu reto diario te espera"),
                Preferences.Get("bt.reminder.message", "5 minutos de ingenio mantienen tu racha viva."));
        }
    }
}
