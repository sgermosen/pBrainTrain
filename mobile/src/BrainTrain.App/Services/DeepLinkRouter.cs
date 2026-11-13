using BrainTrain.App.Core;

namespace BrainTrain.App.Services;

/// <summary>
/// Entrada de los enlaces braintrain:// con los que el sistema abre la app (IntentFilter de MainActivity
/// en Android, CFBundleURLTypes del Info.plist en iOS y Mac). Guarda el código del duelo en
/// <see cref="DuelInviteInbox"/> y avisa a <see cref="AppShell"/>, que decide cuándo abrir Duelos.
/// </summary>
public static class DeepLinkRouter
{
    /// <returns>true si era un enlace de duelo válido (aunque Duelos se abra más tarde).</returns>
    public static bool Open(string? link)
    {
        if (IPlatformApplication.Current?.Services.GetService<DuelInviteInbox>() is not { } invites
            || !invites.Offer(link))
            return false;

        MainThread.BeginInvokeOnMainThread(() => (Shell.Current as AppShell)?.OnDuelInviteArrived());
        return true;
    }
}
