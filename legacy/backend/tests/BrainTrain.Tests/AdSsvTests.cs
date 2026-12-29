using System.Net;
using System.Security.Cryptography;
using System.Text;
using BrainTrain.Api;
using BrainTrain.Api.Services;
using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace BrainTrain.Tests;

/// <summary>
/// AdMob simulado: claves EC generadas en la prueba, servidas como verifier-keys.json, y avisos SSV
/// firmados como los de AdMob (ECDSA SHA-256 en DER, base64url sin relleno, signature y key_id al final).
/// </summary>
public sealed class FakeAdMob : IAdMobKeySource, IDisposable
{
    private readonly Dictionary<long, ECDsa> _keys = [];
    private int _fetches;

    public FakeAdMob() => AddKey(3335741209);

    public long CurrentKeyId { get; private set; }
    public int Fetches => _fetches;
    public bool Fail { get; set; }

    public void AddKey(long keyId)
    {
        lock (_keys)
            _keys[keyId] = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        CurrentKeyId = keyId;
    }

    public Task<IReadOnlyDictionary<long, byte[]>> FetchAsync(CancellationToken ct)
    {
        Interlocked.Increment(ref _fetches);
        if (Fail)
            throw new HttpRequestException("gstatic no responde (simulado)");
        lock (_keys)
            return Task.FromResult<IReadOnlyDictionary<long, byte[]>>(
                _keys.ToDictionary(k => k.Key, k => k.Value.ExportSubjectPublicKeyInfo()));
    }

    /// <summary>Lo que AdMob firma: los parámetros del aviso, en su orden.</summary>
    public static string Content(string transactionId, string? userId, string customData = "") =>
        "ad_network=5450213213286189855&ad_unit=1234567890&custom_data=" + customData
        + "&reward_amount=1&reward_item=Vida&timestamp=" + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
        + "&transaction_id=" + transactionId + (userId is null ? "" : "&user_id=" + userId);

    /// <summary>La query completa: contenido + &amp;signature=…&amp;key_id=….</summary>
    public string Sign(string content, long? keyId = null)
    {
        var id = keyId ?? CurrentKeyId;
        ECDsa key;
        lock (_keys)
            key = _keys[id];
        var signature = key.SignData(Encoding.UTF8.GetBytes(content), HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        return content + "&signature=" + TestJose.B64Url(signature) + "&key_id=" + id;
    }

    public void Dispose()
    {
        lock (_keys)
            foreach (var key in _keys.Values)
                key.Dispose();
    }
}

/// <summary>Reloj manual para la caché de claves.</summary>
public sealed class ManualClock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>API con Ads:RequireSsv = true (como producción) y las claves de AdMob simuladas.</summary>
public sealed class SsvApiFactory : ApiFactory
{
    public FakeAdMob AdMob { get; } = new();

    protected override Dictionary<string, string?> ExtraSettings => new() { ["Ads:RequireSsv"] = "true" };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureServices(s => s.AddSingleton<IAdMobKeySource>(AdMob));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            AdMob.Dispose();
    }
}

/// <summary>Cupo global chico (3/min) con SSV: los avisos de AdMob no deben gastarlo.</summary>
public sealed class TightLimitSsvApiFactory : ApiFactory
{
    public FakeAdMob AdMob { get; } = new();

    protected override Dictionary<string, string?> ExtraSettings => new()
    {
        ["Ads:RequireSsv"] = "true",
        ["RateLimiting:GlobalPerMinute"] = "3"
    };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureServices(s => s.AddSingleton<IAdMobKeySource>(AdMob));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            AdMob.Dispose();
    }
}

/// <summary>C5: verificación de la firma de los avisos SSV de AdMob.</summary>
public sealed class AdMobSsvVerifierTests : IDisposable
{
    private readonly FakeAdMob _adMob = new();
    private readonly ManualClock _clock = new();

    private AdMobSsvVerifier Create() => new(_adMob, NullLogger<AdMobSsvVerifier>.Instance, _clock);

    public void Dispose() => _adMob.Dispose();

    [Fact]
    public async Task AvisoFirmado_SeVerificaYSeLee()
    {
        var callback = await Create().VerifyAsync("?" + _adMob.Sign(FakeAdMob.Content("tx-1", "42", customData: "a%20b")), default);

        Assert.NotNull(callback);
        Assert.Equal("tx-1", callback.TransactionId);
        Assert.Equal("42", callback.UserId);
        Assert.Equal("1234567890", callback.AdUnit);
        Assert.Equal("Vida", callback.RewardItem);
        Assert.Equal("1", callback.RewardAmount);
    }

    [Fact]
    public async Task ParametroAlterado_SeRechaza()
    {
        var signed = _adMob.Sign(FakeAdMob.Content("tx-2", "42"));
        Assert.Null(await Create().VerifyAsync(signed.Replace("user_id=42", "user_id=43"), default));
    }

    [Theory]
    [InlineData("ad_network=1&transaction_id=x&user_id=1")]
    [InlineData("ad_network=1&transaction_id=x&user_id=1&signature=&key_id=3335741209")]
    [InlineData("ad_network=1&transaction_id=x&user_id=1&signature=MEUCIQ&key_id=no-es-numero")]
    [InlineData("signature=MEUCIQ&key_id=3335741209")]
    [InlineData("")]
    public async Task SinFirmaOMalFormado_SeRechaza(string query) => Assert.Null(await Create().VerifyAsync(query, default));

    [Fact]
    public async Task FirmaDeOtraClave_SeRechaza()
    {
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var content = FakeAdMob.Content("tx-3", "42");
        var forged = content + "&signature=" + TestJose.B64Url(other.SignData(Encoding.UTF8.GetBytes(content),
            HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence)) + "&key_id=" + _adMob.CurrentKeyId;
        Assert.Null(await Create().VerifyAsync(forged, default));
    }

    [Fact]
    public async Task LasClavesSeCachean()
    {
        var verifier = Create();
        for (var i = 0; i < 5; i++)
            Assert.NotNull(await verifier.VerifyAsync(_adMob.Sign(FakeAdMob.Content($"tx-c{i}", "42")), default));
        Assert.Equal(1, _adMob.Fetches);

        _clock.Now += AdMobSsvVerifier.CacheFor + TimeSpan.FromMinutes(1); // vencieron: se renuevan
        Assert.NotNull(await verifier.VerifyAsync(_adMob.Sign(FakeAdMob.Content("tx-c9", "42")), default));
        Assert.Equal(2, _adMob.Fetches);
    }

    [Fact]
    public async Task ClaveNueva_SeVuelvenAPedir_ComoMuchoUnaVezPorMinuto()
    {
        var verifier = Create();
        Assert.NotNull(await verifier.VerifyAsync(_adMob.Sign(FakeAdMob.Content("tx-r1", "42")), default));

        _adMob.AddKey(4444444444); // AdMob rota la clave
        var rotated = _adMob.Sign(FakeAdMob.Content("tx-r2", "42"));
        Assert.Null(await verifier.VerifyAsync(rotated, default)); // se pidieron hace menos de un minuto
        Assert.Null(await verifier.VerifyAsync(_adMob.Sign(FakeAdMob.Content("tx-r3", "42")), default));
        Assert.Equal(1, _adMob.Fetches);

        _clock.Now += AdMobSsvVerifier.MinRefreshInterval;
        Assert.NotNull(await verifier.VerifyAsync(rotated, default));
        Assert.Equal(2, _adMob.Fetches);
    }

    [Fact]
    public async Task SinClaves_Lanza_YConClavesGuardadasSeSigueVerificando()
    {
        _adMob.Fail = true;
        var verifier = Create();
        await Assert.ThrowsAsync<AdMobKeysUnavailableException>(() =>
            verifier.VerifyAsync(_adMob.Sign(FakeAdMob.Content("tx-f1", "42")), default));

        _adMob.Fail = false;
        _clock.Now += AdMobSsvVerifier.MinRefreshInterval;
        Assert.NotNull(await verifier.VerifyAsync(_adMob.Sign(FakeAdMob.Content("tx-f2", "42")), default));

        // gstatic se cae y las claves vencen: se siguen usando las guardadas.
        _adMob.Fail = true;
        _clock.Now += AdMobSsvVerifier.CacheFor + TimeSpan.FromHours(1);
        Assert.NotNull(await verifier.VerifyAsync(_adMob.Sign(FakeAdMob.Content("tx-f3", "42")), default));
    }

    [Fact]
    public void ListaDeClavesDeGoogle_SeLee()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var spki = key.ExportSubjectPublicKeyInfo();
        var json = $$"""
            {"keys":[
              {"keyId":3335741209,"pem":"{{key.ExportSubjectPublicKeyInfoPem().Replace("\r", "").Replace("\n", "\\n")}}","base64":"{{Convert.ToBase64String(spki)}}"},
              {"keyId":"1234","pem":"{{key.ExportSubjectPublicKeyInfoPem().Replace("\r", "").Replace("\n", "\\n")}}"}
            ]}
            """;
        var keys = HttpAdMobKeySource.Parse(json);
        Assert.Equal(spki, keys[3335741209]);
        Assert.Equal(spki, keys[1234]);
        Assert.ThrowsAny<Exception>(() => HttpAdMobKeySource.Parse("""{"keys":[]}"""));
    }

    [Fact]
    public void PorDefecto_SeExigeSsv() => Assert.True(new AdsOptions().RequireSsv);
}

/// <summary>C5 de punta a punta: GET /api/v1/ads/ssv registra la recompensa y reward-life la consume.</summary>
public class AdSsvApiTests : IClassFixture<SsvApiFactory>
{
    private readonly SsvApiFactory _factory;

    public AdSsvApiTests(SsvApiFactory factory) => _factory = factory;

    private Task<HttpResponseMessage> CallbackAsync(string query) =>
        _factory.CreateClient().GetAsync("/api/v1/ads/ssv?" + query);

    private string Signed(string transactionId, long? userId) =>
        _factory.AdMob.Sign(FakeAdMob.Content(transactionId, userId?.ToString()));

    private async Task<(HttpClient Client, long UserId)> GuestWithMissingLifeAsync()
    {
        var client = _factory.CreateClient();
        var auth = await client.NewGuestAsync();
        await (await client.PostJson("/api/v1/game/start", new StartGameRequest(GameMode.Quick, null))).ReadAs<StartGameResponse>();
        return (client, auth.Profile.Id);
    }

    private async Task<List<AdRewardGrant>> GrantsAsync(long userId)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().AdRewardGrants.AsNoTracking()
            .Where(g => g.UserId == userId).ToListAsync();
    }

    [Fact]
    public async Task SinAvisoDeAdMob_409AdNotVerifiedYet_YConAviso_DaLaVidaUnaVez()
    {
        var (client, userId) = await GuestWithMissingLifeAsync();

        var early = await client.PostJson("/api/v1/ads/reward-life", new { });
        Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);
        Assert.Contains("ad_not_verified_yet", await early.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, (await CallbackAsync(Signed($"ssv-{Guid.NewGuid():N}", userId))).StatusCode);
        var reward = await (await client.PostJson("/api/v1/ads/reward-life", new { })).ReadAs<AdRewardResponse>();
        Assert.Equal(5, reward.Lives.Current);
        Assert.Equal(4, reward.RemainingToday);
        Assert.NotNull(Assert.Single(await GrantsAsync(userId)).ConsumedAtUtc);

        // La recompensa ya se usó: otra vida exige otro anuncio.
        await (await client.PostJson("/api/v1/game/start", new StartGameRequest(GameMode.Quick, null))).ReadAs<StartGameResponse>();
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostJson("/api/v1/ads/reward-life", new { })).StatusCode);
    }

    [Fact]
    public async Task AvisoRepetido_NoDaOtraRecompensa()
    {
        var (_, userId) = await GuestWithMissingLifeAsync();
        var query = Signed($"ssv-{Guid.NewGuid():N}", userId);

        Assert.Equal(HttpStatusCode.OK, (await CallbackAsync(query)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await CallbackAsync(query)).StatusCode);
        Assert.Single(await GrantsAsync(userId));
    }

    [Fact]
    public async Task FirmaInvalida_400_SinRecompensa()
    {
        var (client, userId) = await GuestWithMissingLifeAsync();
        var query = Signed($"ssv-{Guid.NewGuid():N}", 1).Replace("user_id=1&", $"user_id={userId}&");

        var resp = await CallbackAsync(query);
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        Assert.Contains("invalid_signature", await resp.Content.ReadAsStringAsync());
        Assert.Empty(await GrantsAsync(userId));
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostJson("/api/v1/ads/reward-life", new { })).StatusCode);
    }

    [Fact]
    public async Task SinUsuarioOUsuarioInexistente_200_SinRecompensa()
    {
        // La consola de AdMob prueba la URL con un aviso sin user_id.
        Assert.Equal(HttpStatusCode.OK, (await CallbackAsync(Signed($"ssv-{Guid.NewGuid():N}", null))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await CallbackAsync(Signed($"ssv-{Guid.NewGuid():N}", 987_654_321))).StatusCode);
        using var scope = _factory.Services.CreateScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<AppDbContext>().AdRewardGrants.AnyAsync(g => g.UserId == 987_654_321));
    }

    [Fact]
    public async Task SinTransactionId_400()
    {
        var resp = await CallbackAsync(_factory.AdMob.Sign("ad_network=1&ad_unit=2&reward_amount=1&reward_item=Vida&user_id=1"));
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        Assert.Contains("bad_callback", await resp.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ConVidasLlenas_LaRecompensaNoSeGasta()
    {
        var client = _factory.CreateClient();
        var auth = await client.NewGuestAsync();
        Assert.Equal(HttpStatusCode.OK, (await CallbackAsync(Signed($"ssv-{Guid.NewGuid():N}", auth.Profile.Id))).StatusCode);

        var full = await client.PostJson("/api/v1/ads/reward-life", new { });
        Assert.Equal(HttpStatusCode.Conflict, full.StatusCode);
        Assert.Contains("lives_full", await full.Content.ReadAsStringAsync());
        Assert.Null(Assert.Single(await GrantsAsync(auth.Profile.Id)).ConsumedAtUtc);

        // Cuando gasta una vida, la recompensa pendiente sirve.
        await (await client.PostJson("/api/v1/game/start", new StartGameRequest(GameMode.Quick, null))).ReadAs<StartGameResponse>();
        Assert.Equal(5, (await (await client.PostJson("/api/v1/ads/reward-life", new { })).ReadAs<AdRewardResponse>()).Lives.Current);
    }

    /// <summary>Two verified ads and four requests at once: two lives, one per reward used up.</summary>
    [Fact]
    public async Task DosRecompensasYPedidosSimultaneos_CadaUnaSeCanjeaUnaVez()
    {
        var (client, userId) = await GuestWithMissingLifeAsync();
        await (await client.StartGameAsync()).ReadAs<StartGameResponse>();
        await (await client.StartGameAsync()).ReadAs<StartGameResponse>();
        await CallbackAsync(Signed($"ssv-{Guid.NewGuid():N}", userId));
        await CallbackAsync(Signed($"ssv-{Guid.NewGuid():N}", userId));
        Assert.Equal(2, (await client.MeAsync()).Lives.Current);

        _factory.Probe.TransactionRace.Arm(4);
        var responses = await Task.WhenAll(Enumerable.Range(0, 4)
            .Select(_ => Task.Run(() => client.PostJson("/api/v1/ads/reward-life", new { }))));

        Assert.Equal(2, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(4, (await client.MeAsync()).Lives.Current);
        var grants = await GrantsAsync(userId);
        Assert.Equal(2, grants.Count);
        Assert.All(grants, g => Assert.NotNull(g.ConsumedAtUtc));
    }

    [Fact]
    public async Task BorrarLaCuenta_BorraSusRecompensas()
    {
        var (client, userId) = await GuestWithMissingLifeAsync();
        await CallbackAsync(Signed($"ssv-{Guid.NewGuid():N}", userId));
        Assert.Single(await GrantsAsync(userId));

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/v1/me/delete", null)).StatusCode);
        Assert.Empty(await GrantsAsync(userId));
    }

    [Fact]
    public async Task LosAvisosDeAdMob_NoGastanElCupoGlobalDeSuIp()
    {
        // AdMob avisa desde pocas IPs compartidas por todos los jugadores.
        await using var factory = new TightLimitSsvApiFactory();
        var adMob = factory.CreateClient();
        for (var i = 0; i < 8; i++)
            Assert.Equal(HttpStatusCode.OK,
                (await adMob.GetAsync("/api/v1/ads/ssv?" + factory.AdMob.Sign(FakeAdMob.Content($"ssv-cupo-{i}", null)))).StatusCode);

        // El resto de la API sí sigue limitado para esa IP.
        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.OK, (await adMob.GetAsync("/")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await adMob.GetAsync("/")).StatusCode);
    }

    [Fact]
    public async Task SinClavesDeAdMob_503()
    {
        // Una fábrica nueva (caché vacía) con gstatic caído.
        await using var factory = new SsvApiFactory();
        factory.AdMob.Fail = true;
        var resp = await factory.CreateClient().GetAsync("/api/v1/ads/ssv?" + factory.AdMob.Sign(FakeAdMob.Content("tx", "1")));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, resp.StatusCode);
        Assert.Contains("ads_ssv_unavailable", await resp.Content.ReadAsStringAsync());
    }
}
