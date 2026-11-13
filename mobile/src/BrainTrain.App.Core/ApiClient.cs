using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BrainTrain.App.Core;

public sealed class ApiException(int status, string code, string message) : Exception(message)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
}

/// <summary>Persistencia de tokens (SecureStorage en la app; memoria en tests).</summary>
public interface ITokenStore
{
    Task<(string? Access, string? Refresh)> LoadAsync();
    Task SaveAsync(string access, string refresh);
    Task ClearAsync();
}

public sealed class InMemoryTokenStore : ITokenStore
{
    private string? _access, _refresh;
    public Task<(string?, string?)> LoadAsync() => Task.FromResult((_access, _refresh));
    public Task SaveAsync(string access, string refresh) { _access = access; _refresh = refresh; return Task.CompletedTask; }
    public Task ClearAsync() { _access = _refresh = null; return Task.CompletedTask; }
}

/// <summary>
/// Cliente tipado de la BrainTrain API. Maneja el Bearer token y reintenta
/// una vez con refresh automático cuando el access token expira.
/// </summary>
public sealed class ApiClient(HttpClient http, ITokenStore tokens)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private string? _accessToken;
    private readonly SemaphoreSlim _refreshGate = new(1, 1);

    public bool HasSession { get; private set; }

    /// <summary>
    /// El servidor ya no acepta la sesión guardada: el refresh token fue revocado (se cambió la contraseña,
    /// se cerró la sesión en todos los dispositivos o se borró la cuenta). La sesión local ya se olvidó;
    /// la app vuelve a la pantalla de entrada.
    /// </summary>
    public event EventHandler? SessionExpired;

    /// <summary>Base absoluta para componer URLs de imágenes servidas por la API.</summary>
    public string BaseUrl => http.BaseAddress?.ToString() ?? "";

    public async Task InitializeAsync()
    {
        var (access, _) = await tokens.LoadAsync();
        _accessToken = access;
        HasSession = access is not null;
    }

    // ---------------- Auth ----------------
    public Task<AuthResponse> GuestLoginAsync(string deviceId, string? name, CancellationToken ct = default) =>
        AuthCallAsync("api/v1/auth/guest", new GuestRequest(deviceId, name), ct);

    public Task<AuthResponse> RegisterAsync(string email, string password, string name, CancellationToken ct = default) =>
        AuthCallAsync("api/v1/auth/register", new RegisterRequest(email, password, name), ct);

    public Task<AuthResponse> LoginAsync(string email, string password, CancellationToken ct = default) =>
        AuthCallAsync("api/v1/auth/login", new LoginRequest(email, password), ct);

    public async Task<AuthResponse> UpgradeAsync(string email, string password, CancellationToken ct = default)
    {
        var body = new UpgradeRequest(email, password);
        var usedToken = _accessToken;
        try
        {
            return await AuthCallAsync("api/v1/auth/upgrade", body, ct, authorized: true);
        }
        catch (ApiException e) when (e.Status == 401 && e.Code != "user_not_found")
        {
            // Access token vencido (la pantalla quedó abierta un rato): refresca una vez y reintenta.
            if (!await TryRefreshAsync(ct, usedToken))
                throw;
            return await AuthCallAsync("api/v1/auth/upgrade", body, ct, authorized: true);
        }
    }

    /// <summary>
    /// Cierra la sesión: pide al servidor que revoque el refresh token de este teléfono (o todos los de la
    /// cuenta con <paramref name="allDevices"/>) y después borra los tokens locales. Los errores de red o
    /// del servidor se ignoran: la sesión local se cierra siempre (el access token vence solo).
    /// </summary>
    public async Task LogoutAsync(bool allDevices = false, CancellationToken ct = default)
    {
        try
        {
            if (_accessToken is not null)
            {
                var (resp, usedToken) = await SendLogoutAsync(allDevices, ct);
                // Access token vencido: refresca y revoca el refresh token NUEVO (el viejo ya quedó revocado).
                if (resp.StatusCode == HttpStatusCode.Unauthorized && await TryRefreshAsync(ct, usedToken, notifyExpired: false))
                {
                    resp.Dispose();
                    (resp, _) = await SendLogoutAsync(allDevices, ct);
                }
                resp.Dispose();
            }
        }
        catch (HttpRequestException) { /* sin red: igual se cierra la sesión local */ }
        catch (OperationCanceledException) { /* tiempo agotado o cancelado: ídem */ }
        finally
        {
            await ForgetSessionAsync();
        }
    }

    private async Task<(HttpResponseMessage Response, string? AccessToken)> SendLogoutAsync(bool allDevices, CancellationToken ct)
    {
        var (_, refresh) = await tokens.LoadAsync();
        return await SendAuthorizedAsync(HttpMethod.Post, "api/v1/auth/logout",
            new LogoutRequest(refresh ?? string.Empty, allDevices), ct);
    }

    /// <summary>Olvida la sesión en este teléfono (sin avisar al servidor).</summary>
    internal async Task ForgetSessionAsync()
    {
        _accessToken = null;
        HasSession = false;
        await tokens.ClearAsync();
    }

    /// <summary>Pide el código de recuperación por correo. El servidor responde 202 exista o no la cuenta.</summary>
    public Task ForgotPasswordAsync(string email, CancellationToken ct = default) =>
        PostAnonymousAsync("api/v1/auth/forgot-password", new ForgotPasswordRequest(email), ct);

    /// <summary>Cambia la contraseña con el código del correo e inicia sesión (las demás sesiones se cierran).</summary>
    public Task<AuthResponse> ResetPasswordAsync(string email, string code, string newPassword, CancellationToken ct = default) =>
        AuthCallAsync("api/v1/auth/reset-password", new ResetPasswordRequest(email, code, newPassword), ct);

    /// <summary>Código de un solo uso (10 min) para entrar al portal web con esta cuenta, también como invitado.</summary>
    public Task<PortalCodeResponse> CreatePortalCodeAsync(CancellationToken ct = default) =>
        SendAsync<PortalCodeResponse>(HttpMethod.Post, "api/v1/auth/portal-code", new { }, ct);

    /// <summary>Canje del código de la app por una sesión: lo hace el portal web (aquí, para pruebas y herramientas).</summary>
    public Task<AuthResponse> PortalLoginAsync(string code, CancellationToken ct = default) =>
        AuthCallAsync("api/v1/auth/portal-login", new PortalLoginRequest(code), ct);

    /// <summary>
    /// Borra la cuenta y todo lo suyo en el servidor (con email exige la contraseña: 400 invalid_password).
    /// Si se borró, la sesión local también se olvida.
    /// </summary>
    public async Task DeleteAccountAsync(string? password, CancellationToken ct = default)
    {
        await SendAsync<object?>(HttpMethod.Post, "api/v1/me/delete", new DeleteAccountRequest(password), ct, allowEmpty: true);
        await ForgetSessionAsync();
    }

    private async Task<AuthResponse> AuthCallAsync<TReq>(string url, TReq body, CancellationToken ct, bool authorized = false)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(body, options: Json)
        };
        if (authorized && _accessToken is not null)
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);

        using var resp = await http.SendAsync(req, ct);
        var auth = await ReadAsync<AuthResponse>(resp, ct);
        _accessToken = auth.AccessToken;
        HasSession = true;
        await tokens.SaveAsync(auth.AccessToken, auth.RefreshToken);
        return auth;
    }

    private async Task PostAnonymousAsync<TReq>(string url, TReq body, CancellationToken ct)
    {
        using var resp = await http.PostAsync(url, JsonContent.Create(body, options: Json), ct);
        if (!resp.IsSuccessStatusCode)
            await ReadAsync<object?>(resp, ct); // lanza ApiException con el problema del servidor
    }

    // ---------------- Juego ----------------
    public Task<ProfileDto> GetProfileAsync(CancellationToken ct = default) =>
        GetAsync<ProfileDto>("api/v1/me", ct);

    public Task<ProfileDto> UpdateProfileAsync(UpdateProfileRequest req, CancellationToken ct = default) =>
        SendAsync<ProfileDto>(new HttpMethod("PATCH"), "api/v1/me", req, ct);

    public Task<List<CategoryDto>> GetCategoriesAsync(CancellationToken ct = default) =>
        GetAsync<List<CategoryDto>>("api/v1/categories", ct);

    public Task<StartGameResponse> StartGameAsync(string mode, int? categoryId, CancellationToken ct = default) =>
        SendAsync<StartGameResponse>(HttpMethod.Post, "api/v1/game/start", new StartGameRequest(mode, categoryId), ct);

    public Task<GameResultDto> SubmitGameAsync(Guid sessionId, List<SubmitAnswer> answers, CancellationToken ct = default) =>
        SendAsync<GameResultDto>(HttpMethod.Post, $"api/v1/game/{sessionId}/submit", new SubmitGameRequest(answers), ct);

    public Task<DailyStatusDto> GetDailyStatusAsync(CancellationToken ct = default) =>
        GetAsync<DailyStatusDto>("api/v1/daily", ct);

    public Task<List<AchievementDto>> GetAchievementsAsync(CancellationToken ct = default) =>
        GetAsync<List<AchievementDto>>("api/v1/me/achievements", ct);

    /// <summary>Top 50 de la semana: global, o solo la división del jugador (<see cref="LeaderboardScopes.Division"/>).</summary>
    public Task<LeaderboardDto> GetLeaderboardAsync(string scope = LeaderboardScopes.Global, CancellationToken ct = default) =>
        GetAsync<LeaderboardDto>(scope == LeaderboardScopes.Division
            ? "api/v1/leaderboard/weekly?scope=division"
            : "api/v1/leaderboard/weekly", ct);

    /// <summary>Liga del jugador: meta para subir, mínimo para no bajar, cierre de la semana y puesto en su división.</summary>
    public Task<LeagueStatusDto> GetLeagueStatusAsync(CancellationToken ct = default) =>
        GetAsync<LeagueStatusDto>("api/v1/leagues/me", ct);

    public Task<StoreCatalogDto> GetStoreCatalogAsync(CancellationToken ct = default) =>
        GetAsync<StoreCatalogDto>("api/v1/store/catalog", ct);

    public Task<PurchaseResponse> PurchaseAsync(PurchaseRequest req, CancellationToken ct = default) =>
        SendAsync<PurchaseResponse>(HttpMethod.Post, "api/v1/store/purchase", req, ct);

    public Task<ProfileDto> RefillWithCoinsAsync(CancellationToken ct = default) =>
        SendAsync<ProfileDto>(HttpMethod.Post, "api/v1/store/refill-with-coins", new { }, ct);

    public Task<AdRewardResponse> ClaimAdRewardAsync(CancellationToken ct = default) =>
        SendAsync<AdRewardResponse>(HttpMethod.Post, "api/v1/ads/reward-life", new { }, ct);

    public Task<List<MinigameDto>> GetMinigamesAsync(CancellationToken ct = default) =>
        GetAsync<List<MinigameDto>>("api/v1/minigames", ct);

    public Task<MinigameResultDto> SubmitMinigameAsync(string code, int score, int durationMs, CancellationToken ct = default) =>
        SendAsync<MinigameResultDto>(HttpMethod.Post, "api/v1/minigames/submit",
            new MinigameSubmitRequest(code, score, durationMs), ct);

    public Task<DuelStartResponse> CreateDuelAsync(bool openToPublic, CancellationToken ct = default) =>
        SendAsync<DuelStartResponse>(HttpMethod.Post, "api/v1/duels", new DuelCreateRequest(openToPublic), ct);

    public Task<DuelStartResponse> JoinDuelAsync(string code, CancellationToken ct = default) =>
        SendAsync<DuelStartResponse>(HttpMethod.Post, "api/v1/duels/join", new DuelJoinRequest(code), ct);

    public Task<DuelStartResponse> RandomDuelAsync(CancellationToken ct = default) =>
        SendAsync<DuelStartResponse>(HttpMethod.Post, "api/v1/duels/random", new { }, ct);

    public Task<List<DuelDto>> MyDuelsAsync(CancellationToken ct = default) =>
        GetAsync<List<DuelDto>>("api/v1/duels/mine", ct);

    public Task<List<QuestDto>> GetQuestsAsync(CancellationToken ct = default) =>
        GetAsync<List<QuestDto>>("api/v1/quests", ct);

    public Task<QuestClaimResponse> ClaimQuestAsync(string code, CancellationToken ct = default) =>
        SendAsync<QuestClaimResponse>(HttpMethod.Post, $"api/v1/quests/{code}/claim", new { }, ct);

    public Task<List<AvatarShopItemDto>> GetAvatarShopAsync(CancellationToken ct = default) =>
        GetAsync<List<AvatarShopItemDto>>("api/v1/avatars", ct);

    public Task<ProfileDto> BuyAvatarAsync(string code, CancellationToken ct = default) =>
        SendAsync<ProfileDto>(HttpMethod.Post, "api/v1/avatars/buy", new AvatarBuyRequest(code), ct);

    public Task<SkillsDto> GetSkillsAsync(CancellationToken ct = default) =>
        GetAsync<SkillsDto>("api/v1/me/skills", ct);

    /// <summary>
    /// Repaso: preguntas (con respuesta) de las partidas que el jugador ya completó; vacío si aún no hay.
    /// Exige sesión y admite un pack cada 2 minutos (429 practice_rate_limited).
    /// </summary>
    public Task<PracticePackDto> GetPracticePackAsync(int count = 40, CancellationToken ct = default) =>
        GetAsync<PracticePackDto>(string.Create(CultureInfo.InvariantCulture, $"api/v1/practice/pack?count={count}"), ct);

    /// <summary>Tope de tamaño de una imagen de pregunta descargada (las del admin pesan 1 MB como máximo).</summary>
    internal const int MaxImageBytes = 2 * 1024 * 1024;

    /// <summary>
    /// Descarga una imagen de pregunta servida por la API (<paramref name="relativeUrl"/> como "img/q/p1.png").
    /// null si no es una ruta relativa, no existe, no es una imagen o pesa demasiado.
    /// </summary>
    internal async Task<byte[]?> GetImageBytesAsync(string relativeUrl, CancellationToken ct = default)
    {
        if (!IsRelativeApiPath(relativeUrl))
            return null;
        using var resp = await http.GetAsync(relativeUrl, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!resp.IsSuccessStatusCode
            || resp.Content.Headers.ContentType?.MediaType?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) != true
            || resp.Content.Headers.ContentLength > MaxImageBytes)
            return null;
        var bytes = await resp.Content.ReadAsByteArrayAsync(ct);
        return bytes.Length is > 0 and <= MaxImageBytes ? bytes : null;
    }

    /// <summary>Ruta relativa a la API ("img/q/p1.png"): sin esquema, sin "//" inicial y sin "..".</summary>
    internal static bool IsRelativeApiPath(string? path) =>
        !string.IsNullOrWhiteSpace(path)
        && !path.StartsWith('/') && !path.StartsWith('\\')
        && !path.Contains("..", StringComparison.Ordinal)
        && !path.Contains(':', StringComparison.Ordinal)
        && Uri.TryCreate(path, UriKind.Relative, out _);

    public Task<FocusResultDto> CompleteFocusAsync(string kind, int seconds, CancellationToken ct = default) =>
        SendAsync<FocusResultDto>(HttpMethod.Post, "api/v1/focus/complete",
            new FocusCompleteRequest(kind, seconds), ct);

    public Task RegisterDeviceAsync(string platform, string token, CancellationToken ct = default) =>
        SendAsync<object?>(HttpMethod.Post, "api/v1/me/devices", new DeviceTokenRequest(platform, token), ct, allowEmpty: true);

    // ---------------- Interno ----------------
    private Task<T> GetAsync<T>(string url, CancellationToken ct) =>
        SendAsync<T>(HttpMethod.Get, url, (object?)null, ct)!;

    private async Task<T> SendAsync<T>(HttpMethod method, string url, object? body, CancellationToken ct, bool allowEmpty = false)
    {
        var (resp, usedToken) = await SendAuthorizedAsync(method, url, body, ct);

        // Access token expirado: refresca una vez y reintenta.
        if (resp.StatusCode == HttpStatusCode.Unauthorized && await TryRefreshAsync(ct, usedToken))
        {
            resp.Dispose();
            (resp, _) = await SendAuthorizedAsync(method, url, body, ct);
        }

        using (resp)
        {
            if (allowEmpty && resp.IsSuccessStatusCode)
                return default!;
            return await ReadAsync<T>(resp, ct);
        }
    }

    /// <summary>Envía con el access token actual; devuelve también el token con el que salió el pedido.</summary>
    private async Task<(HttpResponseMessage Response, string? AccessToken)> SendAuthorizedAsync(
        HttpMethod method, string url, object? body, CancellationToken ct)
    {
        var token = _accessToken;
        using var req = new HttpRequestMessage(method, url);
        if (body is not null)
            req.Content = JsonContent.Create(body, options: Json);
        if (token is not null)
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (await http.SendAsync(req, ct), token);
    }

    /// <summary>
    /// Renueva el access token con el refresh token guardado. Un refresco a la vez: el servidor rota el refresh
    /// token en cada uso, así que si dos pedidos encuentran vencido el mismo access token, el segundo espera y
    /// usa el token que obtuvo el primero (con el refresh viejo el servidor respondería 401 y la sesión se
    /// perdería sin motivo). Un 401 del propio refresco sí significa que la sesión ya no sirve.
    /// </summary>
    /// <param name="failedAccessToken">Token con el que falló el pedido; si ya no es el actual, otro pedido refrescó.</param>
    private async Task<bool> TryRefreshAsync(CancellationToken ct, string? failedAccessToken, bool notifyExpired = true)
    {
        await _refreshGate.WaitAsync(ct);
        try
        {
            if (_accessToken is not null && _accessToken != failedAccessToken)
                return true; // otro pedido ya lo renovó mientras este esperaba

            var (_, refresh) = await tokens.LoadAsync();
            if (refresh is null) return false;
            using var resp = await http.PostAsync("api/v1/auth/refresh",
                JsonContent.Create(new RefreshRequest(refresh), options: Json), ct);
            if (resp.StatusCode == HttpStatusCode.Unauthorized)
            {
                // Refresh revocado o vencido: esta sesión ya no sirve en ningún caso.
                await ForgetSessionAsync();
                if (notifyExpired)
                    SessionExpired?.Invoke(this, EventArgs.Empty);
                return false;
            }
            if (!resp.IsSuccessStatusCode) return false;
            var auth = (await resp.Content.ReadFromJsonAsync<AuthResponse>(Json, ct))!;
            _accessToken = auth.AccessToken;
            await tokens.SaveAsync(auth.AccessToken, auth.RefreshToken);
            return true;
        }
        catch (HttpRequestException)
        {
            return false;
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage resp, CancellationToken ct)
    {
        if (resp.IsSuccessStatusCode)
            return (await resp.Content.ReadFromJsonAsync<T>(Json, ct))!;

        var code = "error";
        var message = $"Error {(int)resp.StatusCode}";
        try
        {
            var problem = await resp.Content.ReadFromJsonAsync<ProblemPayload>(Json, ct);
            if (problem is not null)
            {
                code = problem.Title ?? code;
                message = problem.Detail ?? message;
            }
        }
        catch (JsonException) { /* cuerpo no-JSON: usa el mensaje genérico */ }

        throw new ApiException((int)resp.StatusCode, code, message);
    }

    private sealed record ProblemPayload(string? Title, string? Detail);
}
