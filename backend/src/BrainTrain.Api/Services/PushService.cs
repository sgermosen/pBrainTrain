using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BrainTrain.Api.Services;

public sealed class PushOptions
{
    public const string Section = "Push";

    /// <summary>Android (FCM): JSON completo de la service account de Firebase (variable de entorno Push__ServiceAccountJson).</summary>
    public string ServiceAccountJson { get; set; } = string.Empty;

    /// <summary>iOS (APNs nativo, sin Firebase). Incompleto → el push de iOS queda desactivado.</summary>
    public ApnsOptions Apns { get; set; } = new();

    /// <summary>Hora UTC a la que se envía el recordatorio de racha en riesgo.</summary>
    public int StreakReminderHourUtc { get; set; } = 23;
    public bool StreakReminderEnabled { get; set; }
}

/// <summary>
/// Clave de APNs de developer.apple.com (Certificates, Identifiers &amp; Profiles → Keys) para el
/// JWT ES256 del proveedor. En producción SIEMPRE por variables de entorno (Push__Apns__KeyId, …).
/// </summary>
public sealed class ApnsOptions
{
    /// <summary>Id de la clave (10 caracteres).</summary>
    public string KeyId { get; set; } = string.Empty;

    /// <summary>Team ID de la cuenta de Apple Developer.</summary>
    public string TeamId { get; set; } = string.Empty;

    /// <summary>Contenido del .p8 (PEM). En una variable de entorno los saltos de línea pueden ir como \n.</summary>
    public string PrivateKeyP8 { get; set; } = string.Empty;

    /// <summary>Bundle id de la app iOS (apns-topic).</summary>
    public string BundleId { get; set; } = string.Empty;

    /// <summary>true = api.sandbox.push.apple.com (builds firmadas para desarrollo); false = producción (TestFlight y App Store).</summary>
    public bool UseSandbox { get; set; }
}

/// <summary>Cómo terminó un envío.</summary>
public enum PushResult
{
    Sent,

    /// <summary>El token ya no sirve (app desinstalada, token de otra app o ambiente): hay que borrarlo.</summary>
    InvalidToken,

    /// <summary>Falló por otra causa (red, credenciales, cuota): el token se conserva.</summary>
    Failed,

    /// <summary>El canal de esa plataforma no está configurado.</summary>
    Disabled
}

/// <summary>Un canal de push (FCM para Android, APNs para iOS).</summary>
public interface IPushChannel
{
    StorePlatform Platform { get; }
    bool IsConfigured { get; }
    Task<PushResult> SendAsync(string deviceToken, string title, string body, CancellationToken ct);
}

/// <summary>
/// Envía cada notificación por el canal de la plataforma del dispositivo: GooglePlay → FCM,
/// AppStore → APNs. Un canal sin configurar queda desactivado (Disabled) sin afectar al otro.
/// </summary>
public sealed class PushService(IEnumerable<IPushChannel> channels)
{
    private readonly IPushChannel[] _channels = channels.ToArray();

    /// <summary>Algún canal está configurado.</summary>
    public bool IsConfigured => _channels.Any(c => c.IsConfigured);

    public bool IsEnabled(StorePlatform platform) => Channel(platform) is { IsConfigured: true };

    public async Task<PushResult> SendAsync(StorePlatform platform, string deviceToken, string title, string body, CancellationToken ct)
    {
        if (Channel(platform) is not { IsConfigured: true } channel)
            return PushResult.Disabled;
        try
        {
            return await channel.SendAsync(deviceToken, title, body, ct);
        }
        catch (Exception e) when (e is HttpRequestException || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            return PushResult.Failed;
        }
    }

    private IPushChannel? Channel(StorePlatform platform) => _channels.FirstOrDefault(c => c.Platform == platform);
}

/// <summary>
/// Firebase Cloud Messaging HTTP v1 (Android): OAuth con la service account (JWT RS256 cambiado
/// por un access token) y envío por token de dispositivo.
/// </summary>
public sealed class FcmPushSender : IPushChannel
{
    public const string Scope = "https://www.googleapis.com/auth/firebase.messaging";

    private readonly HttpClient _http;
    private readonly GoogleAccessTokenSource? _tokens;
    private readonly string? _projectId;
    private readonly ILogger<FcmPushSender> _logger;

    public FcmPushSender(HttpClient http, IOptions<PushOptions> options, ILogger<FcmPushSender> logger)
    {
        _http = http;
        _logger = logger;
        var json = options.Value.ServiceAccountJson;
        // JSON inválido → push de Android desactivado; no rompe el arranque.
        if (GoogleServiceAccount.TryParse(json) is { ProjectId: { Length: > 0 } projectId } account)
        {
            _projectId = projectId;
            _tokens = new GoogleAccessTokenSource(http, account, Scope);
        }
        else if (!string.IsNullOrWhiteSpace(json))
        {
            logger.LogWarning("Push:ServiceAccountJson inválido (falta project_id, client_email o private_key): push de Android desactivado");
        }
    }

    public StorePlatform Platform => StorePlatform.GooglePlay;
    public bool IsConfigured => _tokens is not null;

    public async Task<PushResult> SendAsync(string deviceToken, string title, string body, CancellationToken ct)
    {
        if (!IsConfigured)
            return PushResult.Disabled;
        try
        {
            var token = await _tokens!.GetTokenAsync(ct);
            var payload = Jose.Json(w =>
            {
                w.WriteStartObject("message");
                w.WriteString("token", deviceToken);
                w.WriteStartObject("notification");
                w.WriteString("title", title);
                w.WriteString("body", body);
                w.WriteEndObject();
                w.WriteEndObject();
            });
            using var req = new HttpRequestMessage(HttpMethod.Post,
                $"https://fcm.googleapis.com/v1/projects/{Uri.EscapeDataString(_projectId!)}/messages:send")
            {
                Content = new ByteArrayContent(payload) { Headers = { ContentType = new MediaTypeHeaderValue("application/json") } }
            };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var resp = await _http.SendAsync(req, ct);
            if (resp.IsSuccessStatusCode)
                return PushResult.Sent;
            // 404 UNREGISTERED: el token murió (app desinstalada o token rotado).
            if (resp.StatusCode == HttpStatusCode.NotFound)
                return PushResult.InvalidToken;
            if (resp.StatusCode == HttpStatusCode.Unauthorized)
                _tokens.Invalidate();
            _logger.LogWarning("FCM rechazó el envío: HTTP {Status}", (int)resp.StatusCode);
            return PushResult.Failed;
        }
        catch (Exception e) when (e is HttpRequestException || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            _logger.LogWarning(e, "FCM no respondió");
            return PushResult.Failed;
        }
    }
}

/// <summary>
/// APNs nativo (iOS): HTTP/2 a api.push.apple.com (o api.sandbox.push.apple.com) con el token
/// hexadecimal del dispositivo y un JWT ES256 del proveedor (kid = KeyId, iss = TeamId, iat), que
/// se renueva cada 40 minutos (Apple pide entre 20 y 60). apns-topic = bundle id de la app.
/// </summary>
public sealed class ApnsPushSender : IPushChannel
{
    internal const string ProductionHost = "https://api.push.apple.com";
    internal const string SandboxHost = "https://api.sandbox.push.apple.com";
    internal static readonly TimeSpan ProviderTokenLifetime = TimeSpan.FromMinutes(40);

    private readonly HttpClient _http;
    private readonly ApnsOptions _opt;
    private readonly ECDsa? _key;
    private readonly ILogger<ApnsPushSender> _logger;
    private readonly TimeProvider _time;
    private readonly Lock _gate = new();
    private string? _providerToken;
    private DateTimeOffset _providerTokenIssued;

    public ApnsPushSender(HttpClient http, IOptions<PushOptions> options, ILogger<ApnsPushSender> logger)
        : this(http, options, logger, TimeProvider.System)
    {
    }

    internal ApnsPushSender(HttpClient http, IOptions<PushOptions> options, ILogger<ApnsPushSender> logger, TimeProvider time)
    {
        _http = http;
        _logger = logger;
        _time = time;
        _opt = options.Value.Apns;
        if (string.IsNullOrWhiteSpace(_opt.KeyId) && string.IsNullOrWhiteSpace(_opt.TeamId) && string.IsNullOrWhiteSpace(_opt.PrivateKeyP8))
            return;
        _key = Jose.TryImportP8(_opt.PrivateKeyP8);
        if (_key is null || !IsConfigured)
            logger.LogWarning("Push:Apns incompleto (KeyId, TeamId, PrivateKeyP8 P-256 y BundleId): push de iOS desactivado");
    }

    public StorePlatform Platform => StorePlatform.AppStore;

    public bool IsConfigured =>
        _key is not null && !string.IsNullOrWhiteSpace(_opt.KeyId) && !string.IsNullOrWhiteSpace(_opt.TeamId)
        && !string.IsNullOrWhiteSpace(_opt.BundleId);

    public async Task<PushResult> SendAsync(string deviceToken, string title, string body, CancellationToken ct)
    {
        if (!IsConfigured)
            return PushResult.Disabled;
        if (!PushTokens.IsApnsToken(deviceToken))
            return PushResult.InvalidToken;

        var payload = Jose.Json(w =>
        {
            w.WriteStartObject("aps");
            w.WriteStartObject("alert");
            w.WriteString("title", title);
            w.WriteString("body", body);
            w.WriteEndObject();
            w.WriteString("sound", "default");
            w.WriteEndObject();
        });
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{(_opt.UseSandbox ? SandboxHost : ProductionHost)}/3/device/{deviceToken}")
        {
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
            Content = new ByteArrayContent(payload) { Headers = { ContentType = new MediaTypeHeaderValue("application/json") } }
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("bearer", ProviderToken());
        req.Headers.TryAddWithoutValidation("apns-topic", _opt.BundleId);
        req.Headers.TryAddWithoutValidation("apns-push-type", "alert");
        req.Headers.TryAddWithoutValidation("apns-priority", "10");
        try
        {
            using var resp = await _http.SendAsync(req, ct);
            if (resp.IsSuccessStatusCode)
                return PushResult.Sent;
            var reason = await ReasonAsync(resp, ct);
            // 410 Unregistered, o un token mal formado o de otra app/ambiente: ya no sirve.
            if (resp.StatusCode == HttpStatusCode.Gone || reason is "BadDeviceToken" or "DeviceTokenNotForTopic" or "Unregistered")
                return PushResult.InvalidToken;
            if (reason is "ExpiredProviderToken" or "InvalidProviderToken")
                ResetProviderToken();
            _logger.LogWarning("APNs rechazó el envío: HTTP {Status} {Reason}", (int)resp.StatusCode, reason);
            return PushResult.Failed;
        }
        catch (Exception e) when (e is HttpRequestException || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            _logger.LogWarning(e, "APNs no respondió");
            return PushResult.Failed;
        }
    }

    /// <summary>JWT del proveedor, reutilizado hasta que cumple 40 minutos.</summary>
    internal string ProviderToken()
    {
        lock (_gate)
        {
            var now = _time.GetUtcNow();
            if (_providerToken is not null && now - _providerTokenIssued < ProviderTokenLifetime)
                return _providerToken;
            _providerToken = Jose.SignEs256(_key!, h => h.WriteString("kid", _opt.KeyId), c =>
            {
                c.WriteString("iss", _opt.TeamId);
                c.WriteNumber("iat", now.ToUnixTimeSeconds());
            });
            _providerTokenIssued = now;
            return _providerToken;
        }
    }

    private void ResetProviderToken()
    {
        lock (_gate)
            _providerToken = null;
    }

    private static async Task<string?> ReasonAsync(HttpResponseMessage resp, CancellationToken ct)
    {
        try
        {
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            return doc.RootElement.TryGetProperty("reason", out var r) ? r.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>Formato de los tokens de push que se aceptan al registrar un dispositivo.</summary>
public static class PushTokens
{
    /// <summary>Token de APNs: los bytes del dispositivo en hexadecimal (hoy 32 bytes; Apple puede alargarlo).</summary>
    public static bool IsApnsToken(string token) =>
        token.Length is >= 32 and <= 512 && token.Length % 2 == 0 && token.All(char.IsAsciiHexDigit);
}

/// <summary>
/// Barrido diario de rachas en riesgo: usuarios con racha activa que ayer no
/// jugaron reciben UN empujón por push, por el canal de su plataforma. Corre una vez al día a la
/// hora configurada; deshabilitado salvo que Push esté configurado y activado. Los tokens que la
/// plataforma da por muertos se borran.
/// </summary>
public sealed class StreakReminderService(
    IServiceScopeFactory scopeFactory,
    PushService push,
    IOptions<PushOptions> options,
    ILogger<StreakReminderService> logger) : BackgroundService
{
    private DateOnly _lastRun = DateOnly.MinValue;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!options.Value.StreakReminderEnabled || !push.IsConfigured)
            return;

        while (!ct.IsCancellationRequested)
        {
            var now = DateTime.UtcNow;
            var today = DateOnly.FromDateTime(now);
            if (now.Hour == options.Value.StreakReminderHourUtc && _lastRun != today)
            {
                _lastRun = today;
                try { await SweepAsync(today, ct); }
                catch (Exception e) { logger.LogError(e, "Fallo el barrido de recordatorios de racha"); }
            }
            await Task.Delay(TimeSpan.FromMinutes(10), ct);
        }
    }

    /// <summary>Un recordatorio por dispositivo de cada racha en riesgo; devuelve cuántos se enviaron.</summary>
    internal async Task<int> SweepAsync(DateOnly today, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var yesterday = today.AddDays(-1);
        var platforms = new[] { StorePlatform.GooglePlay, StorePlatform.AppStore }.Where(push.IsEnabled).ToArray();

        var targets = await db.Users.AsNoTracking()
            .Where(u => u.StreakDays > 0 && u.LastActivityDateUtc == yesterday)
            .Join(db.DeviceTokens.AsNoTracking().Where(t => platforms.Contains(t.Platform)), u => u.Id, t => t.UserId,
                (u, t) => new { u.StreakDays, t.Id, t.Platform, t.Token })
            .Take(5000)
            .ToListAsync(ct);

        var sent = 0;
        var dead = new List<long>();
        foreach (var t in targets)
        {
            var result = await push.SendAsync(t.Platform, t.Token,
                $"🔥 ¡Tu racha de {t.StreakDays} días peligra!",
                "Un reto diario de 2 minutos y la salvas. ¡Tú puedes!", ct);
            if (result == PushResult.Sent)
                sent++;
            else if (result == PushResult.InvalidToken)
                dead.Add(t.Id);
        }
        if (dead.Count > 0)
            await db.DeviceTokens.Where(d => dead.Contains(d.Id)).ExecuteDeleteAsync(ct);
        logger.LogInformation("Recordatorios de racha enviados: {Sent}/{Total} ({Dead} tokens muertos borrados)",
            sent, targets.Count, dead.Count);
        return sent;
    }
}
