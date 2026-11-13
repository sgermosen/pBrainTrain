namespace BrainTrain.App.Core;

/// <summary>
/// Notificaciones push de la plataforma: Firebase Cloud Messaging en Android (solo si la app se compiló
/// con google-services.json) y APNs nativo en iOS. Sin push configurado, <see cref="Platform"/> es null.
/// </summary>
public interface IPushService
{
    /// <summary>
    /// Plataforma del token tal como la entiende el servidor (<see cref="StorePlatforms.GooglePlay"/> para
    /// FCM, <see cref="StorePlatforms.AppStore"/> para APNs); null si esta compilación no tiene push.
    /// </summary>
    string? Platform { get; }

    /// <summary>Pide el permiso de notificaciones (Android 13+ / iOS). true si quedó concedido.</summary>
    Task<bool> RequestPermissionAsync();

    /// <summary>Token actual del dispositivo; null si la plataforma no lo entregó. Nunca lanza.</summary>
    Task<string?> GetTokenAsync(CancellationToken ct = default);

    /// <summary>La plataforma emitió un token nuevo por su cuenta (rotación de FCM, nuevo registro de APNs).</summary>
    event EventHandler<string>? TokenChanged;
}

/// <summary>Compilación sin push (Android sin google-services.json, Mac Catalyst, iOS con ApnsEnvironment=disabled).</summary>
public sealed class NoPushService : IPushService
{
    public string? Platform => null;
    public Task<bool> RequestPermissionAsync() => Task.FromResult(false);
    public Task<string?> GetTokenAsync(CancellationToken ct = default) => Task.FromResult<string?>(null);

    public event EventHandler<string>? TokenChanged
    {
        add { }
        remove { }
    }
}

/// <summary>
/// Registra el token push del dispositivo en el servidor (<c>POST /api/v1/me/devices</c>) para la cuenta
/// con sesión: una vez por (cuenta, token) en cada ejecución, y otra vez si la plataforma rota el token.
/// La primera vez pide el permiso de notificaciones; el token se registra aunque se niegue (Android lo
/// entrega igual y el usuario puede activar los avisos después en los ajustes del sistema).
/// Nunca lanza: sin red, se reintenta la próxima vez que se abre Home.
/// </summary>
public sealed class PushRegistration
{
    /// <summary>Preferencia que recuerda que ya se pidió el permiso (se pide una sola vez por instalación).</summary>
    public const string PermissionAskedKey = "push.permission.asked";

    private readonly ApiClient _api;
    private readonly IPushService _push;
    private readonly IAppPreferences _prefs;
    private readonly SemaphoreSlim _registering = new(1, 1); // un registro a la vez: un solo diálogo de permiso
    private readonly SemaphoreSlim _gate = new(1, 1);        // un envío al servidor a la vez
    private long? _accountId;
    private string? _registered; // "{cuenta}|{token}" que el servidor ya tiene en esta ejecución

    public PushRegistration(ApiClient api, IPushService push, IAppPreferences prefs)
    {
        _api = api;
        _push = push;
        _prefs = prefs;
        _push.TokenChanged += (_, token) => _ = OnTokenChangedAsync(token);
    }

    /// <summary>Esta compilación tiene push (FCM o APNs).</summary>
    public bool IsAvailable => _push.Platform is not null;

    /// <summary>
    /// Llamar con la sesión iniciada (al cargar Home). Devuelve true si el servidor quedó con el token de
    /// este dispositivo asociado a <paramref name="accountId"/>.
    /// </summary>
    public async Task<bool> EnsureRegisteredAsync(long accountId, CancellationToken ct = default)
    {
        if (!IsAvailable || !_api.HasSession)
            return false;
        _accountId = accountId;

        // Si Home vuelve a cargar con el diálogo de permiso todavía abierto, espera a ese registro.
        await _registering.WaitAsync(ct);
        try
        {
            return await RegisterAsync(accountId, ct);
        }
        finally
        {
            _registering.Release();
        }
    }

    private async Task<bool> RegisterAsync(long accountId, CancellationToken ct)
    {
        if (_prefs.Get(PermissionAskedKey) != "1")
        {
            try
            {
                await _push.RequestPermissionAsync();
                _prefs.Set(PermissionAskedKey, "1");
            }
            catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                Log(e); // se vuelve a pedir en la próxima apertura de Home; el token se registra igual
            }
        }

        string? token;
        try
        {
            token = await _push.GetTokenAsync(ct);
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Log(e); // la plataforma no entregó el token: sin push por ahora, la app sigue igual
            return false;
        }
        return !string.IsNullOrWhiteSpace(token) && await SendAsync(accountId, token, ct);
    }

    private async Task OnTokenChangedAsync(string token)
    {
        try
        {
            if (_accountId is { } accountId && _api.HasSession && !string.IsNullOrWhiteSpace(token))
                await SendAsync(accountId, token, CancellationToken.None);
        }
        catch (Exception e)
        {
            Log(e); // llega desde un servicio de la plataforma: nunca debe tumbar la app
        }
    }

    private static void Log(Exception e) =>
        System.Diagnostics.Debug.WriteLine($"[Push] {e.GetType().Name}: {e.Message}");

    private async Task<bool> SendAsync(long accountId, string token, CancellationToken ct)
    {
        var key = $"{accountId}|{token}";
        await _gate.WaitAsync(ct);
        try
        {
            if (_registered == key)
                return true;
            await _api.RegisterDeviceAsync(_push.Platform!, token, ct);
            _registered = key;
            return true;
        }
        catch (ApiException) { return false; }
        catch (HttpRequestException) { return false; }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { return false; } // tiempo agotado
        finally
        {
            _gate.Release();
        }
    }
}
