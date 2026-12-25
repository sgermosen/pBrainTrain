#if IOS && APNS
using BrainTrain.App.Core;
using UIKit;

namespace BrainTrain.App.Services;

/// <summary>
/// Push de iOS con APNs nativo (sin Firebase). iOS entrega el token al AppDelegate
/// (application:didRegisterForRemoteNotificationsWithDeviceToken:), que lo pasa aquí; viaja en hexadecimal
/// a POST /api/v1/me/devices como "AppStore". Requiere el entitlement aps-environment (ApnsEnvironment).
/// </summary>
public sealed class ApnsPushService : IPushService
{
    private static readonly TimeSpan RegistrationTimeout = TimeSpan.FromSeconds(20);

    private readonly Lock _lock = new();
    private TaskCompletionSource<string?>? _waiting;
    private string? _token;

    public string? Platform => StorePlatforms.AppStore;

    public event EventHandler<string>? TokenChanged;

    public Task<bool> RequestPermissionAsync() => AppleNotifications.RequestAuthorizationAsync();

    public async Task<string?> GetTokenAsync(CancellationToken ct = default)
    {
        TaskCompletionSource<string?> waiting;
        lock (_lock)
            waiting = _waiting ??= new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);

        // iOS responde con OnRegistered / OnRegistrationFailed (AppDelegate). Registrarse no muestra
        // ninguna pregunta: el permiso de avisos lo pide RequestPermissionAsync.
        await MainThread.InvokeOnMainThreadAsync(() => UIApplication.SharedApplication.RegisterForRemoteNotifications());
        try
        {
            return await waiting.Task.WaitAsync(RegistrationTimeout, ct);
        }
        catch (TimeoutException)
        {
            lock (_lock)
            {
                if (_waiting == waiting)
                    _waiting = null;
                return _token; // sin respuesta de APNs (sin red): el último token conocido, si hubo
            }
        }
    }

    /// <summary>AppDelegate: iOS entregó el token del dispositivo.</summary>
    public void OnRegistered(byte[] deviceToken)
    {
        var token = Convert.ToHexString(deviceToken).ToLowerInvariant();
        TaskCompletionSource<string?>? waiting;
        bool changed;
        lock (_lock)
        {
            changed = token != _token;
            _token = token;
            waiting = _waiting;
            _waiting = null;
        }
        waiting?.TrySetResult(token);
        // Un token que nadie esperaba (llegó tarde o iOS lo rotó) también se registra en el servidor.
        if (changed && waiting is null)
            TokenChanged?.Invoke(this, token);
    }

    /// <summary>AppDelegate: iOS no pudo registrar el dispositivo (sin entitlement, simulador sin APNs...).</summary>
    public void OnRegistrationFailed(string reason)
    {
        TaskCompletionSource<string?>? waiting;
        lock (_lock)
        {
            waiting = _waiting;
            _waiting = null;
        }
        System.Diagnostics.Debug.WriteLine($"[Push] APNs no registró el dispositivo: {reason}");
        waiting?.TrySetResult(null);
    }
}
#endif
