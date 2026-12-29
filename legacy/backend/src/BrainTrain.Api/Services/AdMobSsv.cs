using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BrainTrain.Api.Services;

/// <summary>Aviso SSV de AdMob ya verificado: los parámetros que se usan.</summary>
public sealed record SsvCallback(
    string? TransactionId, string? UserId, string? AdUnit, string? RewardItem, string? RewardAmount, string? Timestamp);

/// <summary>Claves públicas con que AdMob firma los avisos SSV.</summary>
public interface IAdMobKeySource
{
    /// <summary>key_id → clave pública EC (SubjectPublicKeyInfo en DER).</summary>
    Task<IReadOnlyDictionary<long, byte[]>> FetchAsync(CancellationToken ct);
}

/// <summary>Las claves publicadas por Google (Ads:VerifierKeysUrl).</summary>
public sealed class HttpAdMobKeySource(HttpClient http, IOptions<AdsOptions> options) : IAdMobKeySource
{
    public async Task<IReadOnlyDictionary<long, byte[]>> FetchAsync(CancellationToken ct)
    {
        using var resp = await http.GetAsync(options.Value.VerifierKeysUrl, ct);
        resp.EnsureSuccessStatusCode();
        return Parse(await resp.Content.ReadAsStringAsync(ct));
    }

    /// <summary>{"keys":[{"keyId":3335741209,"pem":"-----BEGIN PUBLIC KEY-----…","base64":"MFkw…"}]}</summary>
    internal static IReadOnlyDictionary<long, byte[]> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var keys = new Dictionary<long, byte[]>();
        foreach (var key in doc.RootElement.GetProperty("keys").EnumerateArray())
        {
            var idElement = key.GetProperty("keyId");
            var id = idElement.ValueKind == JsonValueKind.Number
                ? idElement.GetInt64()
                : long.Parse(idElement.GetString() ?? "", NumberStyles.None, CultureInfo.InvariantCulture);
            using var ec = ECDsa.Create();
            if (key.TryGetProperty("base64", out var b64) && b64.GetString() is { Length: > 0 } base64)
                ec.ImportSubjectPublicKeyInfo(Convert.FromBase64String(base64), out _);
            else
                ec.ImportFromPem(key.GetProperty("pem").GetString());
            keys[id] = ec.ExportSubjectPublicKeyInfo();
        }
        if (keys.Count == 0)
            throw new JsonException("La lista de claves de AdMob vino vacía.");
        return keys;
    }
}

/// <summary>AdMob no entregó sus claves y no hay ninguna guardada: el aviso no se puede verificar ahora.</summary>
public sealed class AdMobKeysUnavailableException(Exception? inner)
    : Exception("No hay claves de verificación de AdMob.", inner);

/// <summary>
/// Verificación del lado del servidor (SSV) de los anuncios recompensados: AdMob llama
/// GET /api/v1/ads/ssv?…&amp;signature=…&amp;key_id=… y firma con ECDSA P-256 / SHA-256 (DER, en
/// base64url) todo lo que va antes de "&amp;signature=", tal cual llegó. Las claves se cachean 24 h y
/// se vuelven a pedir ante un key_id desconocido (AdMob las rota), como mucho una vez por minuto.
/// </summary>
public sealed class AdMobSsvVerifier
{
    internal static readonly TimeSpan CacheFor = TimeSpan.FromHours(24);
    internal static readonly TimeSpan MinRefreshInterval = TimeSpan.FromMinutes(1);

    private sealed record KeySet(IReadOnlyDictionary<long, byte[]> Keys, DateTimeOffset FetchedAt);

    private readonly IAdMobKeySource _source;
    private readonly ILogger<AdMobSsvVerifier> _logger;
    private readonly TimeProvider _time;
    private readonly SemaphoreSlim _refresh = new(1, 1);
    private KeySet? _keys;
    private DateTimeOffset _lastAttempt = DateTimeOffset.MinValue;

    public AdMobSsvVerifier(IAdMobKeySource source, ILogger<AdMobSsvVerifier> logger)
        : this(source, logger, TimeProvider.System)
    {
    }

    internal AdMobSsvVerifier(IAdMobKeySource source, ILogger<AdMobSsvVerifier> logger, TimeProvider time)
    {
        _source = source;
        _logger = logger;
        _time = time;
    }

    /// <summary>
    /// El aviso, si la firma de AdMob verifica sobre la query cruda (con o sin "?"); si no, null.
    /// Lanza <see cref="AdMobKeysUnavailableException"/> si no hay claves con qué verificar.
    /// </summary>
    public async Task<SsvCallback?> VerifyAsync(string rawQuery, CancellationToken ct)
    {
        var query = rawQuery.StartsWith('?') ? rawQuery[1..] : rawQuery;
        // Según Google, los dos últimos parámetros son siempre signature y key_id, en ese orden.
        var at = query.IndexOf("&signature=", StringComparison.Ordinal);
        if (at <= 0)
            return null;
        var content = query[..at];
        var tail = QueryHelpers.ParseQuery(query[(at + 1)..]);
        if (!tail.TryGetValue("signature", out var sig) || !tail.TryGetValue("key_id", out var kid)
            || !long.TryParse(kid.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out var keyId)
            || !Jose.TryBase64UrlDecode(sig.ToString(), out var signature))
            return null;

        if (await GetKeyAsync(keyId, ct) is not { } spki)
        {
            _logger.LogWarning("Aviso SSV firmado con una clave de AdMob desconocida ({KeyId})", keyId);
            return null;
        }

        using var key = ECDsa.Create();
        key.ImportSubjectPublicKeyInfo(spki, out _);
        bool valid;
        try
        {
            valid = key.VerifyData(Encoding.UTF8.GetBytes(content), signature, HashAlgorithmName.SHA256,
                DSASignatureFormat.Rfc3279DerSequence);
        }
        catch (CryptographicException)
        {
            valid = false;
        }
        if (!valid)
            return null;

        var p = QueryHelpers.ParseQuery(content);
        string? Get(string name) => p.TryGetValue(name, out var v) ? v.ToString() : null;
        return new SsvCallback(Get("transaction_id"), Get("user_id"), Get("ad_unit"), Get("reward_item"),
            Get("reward_amount"), Get("timestamp"));
    }

    private async Task<byte[]?> GetKeyAsync(long keyId, CancellationToken ct)
    {
        if (Fresh(Volatile.Read(ref _keys), keyId) is { } hit)
            return hit;

        await _refresh.WaitAsync(ct);
        try
        {
            var keys = _keys;
            if (Fresh(keys, keyId) is { } renewed)
                return renewed; // otro pedido ya las renovó
            var now = _time.GetUtcNow();
            if (now - _lastAttempt >= MinRefreshInterval)
            {
                _lastAttempt = now;
                try
                {
                    keys = new KeySet(await _source.FetchAsync(ct), now);
                    Volatile.Write(ref _keys, keys);
                }
                catch (Exception e) when (!ct.IsCancellationRequested)
                {
                    _logger.LogWarning(e, "No se pudieron descargar las claves de AdMob");
                    if (keys is null)
                        throw new AdMobKeysUnavailableException(e);
                }
            }
            else if (keys is null)
            {
                throw new AdMobKeysUnavailableException(null);
            }
            // Vencidas pero sin poder renovarlas: mejor las anteriores que ninguna.
            return keys.Keys.GetValueOrDefault(keyId);
        }
        finally
        {
            _refresh.Release();
        }
    }

    private byte[]? Fresh(KeySet? keys, long keyId) =>
        keys is not null && _time.GetUtcNow() - keys.FetchedAt < CacheFor && keys.Keys.TryGetValue(keyId, out var key)
            ? key
            : null;
}

/// <summary>Qué hizo el servidor con un aviso SSV auténtico.</summary>
public enum SsvOutcome
{
    /// <summary>Recompensa nueva, pendiente de canjear.</summary>
    Recorded,

    /// <summary>AdMob repitió el aviso: ya estaba registrada.</summary>
    Duplicate,

    /// <summary>Sin user_id de un perfil existente (la verificación de la URL desde la consola de AdMob, una cuenta borrada).</summary>
    NoUser,

    /// <summary>Sin transaction_id utilizable.</summary>
    Malformed
}

/// <summary>Rewarded ads: the SSV notice of AdMob stores a reward and the player redeems it for a life.</summary>
public sealed class AdRewardService(
    AppDbContext db,
    GameClock clock,
    IOptions<GameOptions> gameOptions,
    IOptions<AdsOptions> adsOptions,
    ILogger<AdRewardService> logger)
{
    private readonly GameOptions _game = gameOptions.Value;

    public async Task<SsvOutcome> RecordAsync(SsvCallback callback, CancellationToken ct)
    {
        var transactionId = callback.TransactionId;
        if (string.IsNullOrEmpty(transactionId) || transactionId.Length > 128)
            return SsvOutcome.Malformed;
        // user_id es el id del perfil: la app lo pone en las opciones SSV del anuncio recompensado.
        if (!long.TryParse(callback.UserId, NumberStyles.None, CultureInfo.InvariantCulture, out var userId)
            || !await db.Users.AnyAsync(u => u.Id == userId, ct))
        {
            logger.LogInformation("Aviso SSV {TransactionId} sin un usuario existente ({UserId})", transactionId, callback.UserId);
            return SsvOutcome.NoUser;
        }
        if (await db.AdRewardGrants.AnyAsync(g => g.TransactionId == transactionId, ct))
            return SsvOutcome.Duplicate;

        db.AdRewardGrants.Add(new AdRewardGrant { TransactionId = transactionId, UserId = userId, CreatedAtUtc = clock.UtcNow });
        try
        {
            await db.SaveChangesAsync(ct);
            return SsvOutcome.Recorded;
        }
        catch (DbUpdateException)
        {
            // Dos avisos iguales a la vez: el índice único deja pasar uno.
            db.ChangeTracker.Clear();
            if (await db.AdRewardGrants.AnyAsync(g => g.TransactionId == transactionId, ct))
                return SsvOutcome.Duplicate;
            throw;
        }
    }

    /// <summary>
    /// One life for a rewarded ad, up to a daily cap. With Ads:RequireSsv (production) the life comes from a
    /// reward that AdMob confirmed to the server, not from the word of the app: it is used up in the same
    /// transaction that adds the life. If the notice of AdMob has not arrived yet → 409 ad_not_verified_yet
    /// and the app tries again; the reward is not lost when the lives are full or the cap was reached.
    /// </summary>
    public Task<AdRewardResponse> ClaimLifeAsync(long userId, CancellationToken ct) => ConcurrencyRetry.RunAsync(db, async () =>
    {
        var user = await db.Users.FindAsync([userId], ct)
                   ?? throw new GameError(401, "user_not_found", "Usuario no encontrado.");

        var now = clock.UtcNow;
        var today = clock.DayOf(now);
        if (ProgressionLogic.IsNewDay(user.AdRewardDateUtc, today))
        {
            user.AdRewardDateUtc = today;
            user.AdRewardsToday = 0;
        }
        if (user.AdRewardsToday >= _game.AdRewardLivesPerDay)
            throw new GameError(429, "ad_reward_cap", "Ya canjeaste todas las vidas por anuncios de hoy. ¡Vuelve mañana!");

        var (maxLives, regen) = ProgressionLogic.LivesParams(user, _game, now);
        var (lives, anchor, _) = ProgressionLogic.ComputeLives(
            user.Lives, user.LivesUpdatedAtUtc, now, maxLives, regen);
        if (lives >= maxLives)
            throw new GameError(409, "lives_full", "Ya tienes las vidas completas.");

        var mustBeVerified = adsOptions.Value.RequireSsv;
        await using var tx = mustBeVerified ? await db.Database.BeginTransactionAsync(ct) : null;
        if (mustBeVerified && !await TryConsumeAsync(userId, now, ct))
            throw new GameError(409, "ad_not_verified_yet",
                "Todavía no llega la confirmación del anuncio. Inténtalo de nuevo en unos segundos.");

        user.Lives = lives + 1;
        user.LivesUpdatedAtUtc = user.Lives >= maxLives ? now : anchor;
        user.AdRewardsToday++;
        await db.SaveChangesAsync(ct);
        if (tx is not null)
            await tx.CommitAsync(ct);

        var (livesNow, _, secs) = ProgressionLogic.ComputeLives(
            user.Lives, user.LivesUpdatedAtUtc, now, maxLives, regen);
        return new AdRewardResponse(
            new LivesDto(livesNow, maxLives, secs),
            _game.AdRewardLivesPerDay - user.AdRewardsToday,
            ProfileMapper.ToDto(user, _game, now, today));
    }, ct);

    /// <summary>Uses up the player's oldest pending reward; false if there is none.</summary>
    private async Task<bool> TryConsumeAsync(long userId, DateTime nowUtc, CancellationToken ct)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var grantId = await db.AdRewardGrants
                .Where(g => g.UserId == userId && g.ConsumedAtUtc == null)
                .OrderBy(g => g.CreatedAtUtc).ThenBy(g => g.Id)
                .Select(g => (long?)g.Id)
                .FirstOrDefaultAsync(ct);
            if (grantId is null)
                return false;
            // Conditional: with two requests at once, each reward is used only once.
            var consumed = await db.AdRewardGrants
                .Where(g => g.Id == grantId && g.ConsumedAtUtc == null)
                .ExecuteUpdateAsync(set => set.SetProperty(g => g.ConsumedAtUtc, nowUtc), ct);
            if (consumed == 1)
                return true;
        }
        return false;
    }
}
