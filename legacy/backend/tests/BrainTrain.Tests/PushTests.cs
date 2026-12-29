using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using BrainTrain.Api;
using BrainTrain.Api.Services;
using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace BrainTrain.Tests;

/// <summary>Servidor HTTP simulado que guarda cada pedido y responde lo que diga la prueba.</summary>
public sealed class RecordingHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    public sealed record Captured(HttpRequestMessage Request, string Body);

    private readonly ConcurrentQueue<Captured> _requests = new();
    public IReadOnlyList<Captured> Requests => _requests.ToList();

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
        _requests.Enqueue(new Captured(request, body));
        return respond(request);
    }
}

/// <summary>C6: APNs nativo (HTTP/2 + JWT ES256 del proveedor).</summary>
public sealed class ApnsPushSenderTests : IDisposable
{
    private const string KeyId = "ABC123DEFG";
    private const string TeamId = "DEF123GHIJ";
    private const string Bundle = "com.sgrysoft.braintrain";
    private const string DeviceToken = "a1b2c3d4e5f60718293a4b5c6d7e8f90a1b2c3d4e5f60718293a4b5c6d7e8f90";
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly ManualClock _clock = new();

    public void Dispose() => _key.Dispose();

    private ApnsPushSender Create(RecordingHandler handler, bool sandbox = false, string? privateKey = null, string keyId = KeyId) => new(
        new HttpClient(handler),
        Options.Create(new PushOptions
        {
            Apns = new ApnsOptions
            {
                KeyId = keyId, TeamId = TeamId, BundleId = Bundle, UseSandbox = sandbox,
                PrivateKeyP8 = privateKey ?? _key.ExportPkcs8PrivateKeyPem()
            }
        }),
        NullLogger<ApnsPushSender>.Instance, _clock);

    private static RecordingHandler Respond(HttpStatusCode status, string? reason = null) => new(_ =>
        reason is null ? new HttpResponseMessage(status) : TestJose.Json(status, JsonSerializer.Serialize(new { reason })));

    private (JsonElement Header, JsonElement Payload) ReadProviderToken(HttpRequestMessage request)
    {
        Assert.Equal("bearer", request.Headers.Authorization?.Scheme);
        var jwt = TestJose.Read(request.Headers.Authorization!.Parameter!, (data, sig) =>
            _key.VerifyData(data, sig, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        Assert.NotNull(jwt);
        return jwt.Value;
    }

    [Fact]
    public async Task Envio_PorHttp2ConTopicYJwtDelProveedor()
    {
        var handler = Respond(HttpStatusCode.OK);
        Assert.Equal(PushResult.Sent, await Create(handler).SendAsync(DeviceToken, "¡Tu racha peligra!", "Juega 2 minutos.", default));

        var (request, body) = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal($"https://api.push.apple.com/3/device/{DeviceToken}", request.RequestUri!.ToString());
        Assert.Equal(HttpVersion.Version20, request.Version);
        Assert.Equal(HttpVersionPolicy.RequestVersionExact, request.VersionPolicy);
        Assert.Equal(Bundle, request.Headers.GetValues("apns-topic").Single());
        Assert.Equal("alert", request.Headers.GetValues("apns-push-type").Single());

        var (header, payload) = ReadProviderToken(request);
        Assert.Equal("ES256", header.GetProperty("alg").GetString());
        Assert.Equal(KeyId, header.GetProperty("kid").GetString());
        Assert.Equal(TeamId, payload.GetProperty("iss").GetString());
        Assert.InRange(payload.GetProperty("iat").GetInt64(), _clock.Now.ToUnixTimeSeconds() - 1, _clock.Now.ToUnixTimeSeconds() + 1);

        using var doc = JsonDocument.Parse(body);
        var alert = doc.RootElement.GetProperty("aps").GetProperty("alert");
        Assert.Equal("¡Tu racha peligra!", alert.GetProperty("title").GetString());
        Assert.Equal("Juega 2 minutos.", alert.GetProperty("body").GetString());
    }

    [Fact]
    public async Task Sandbox_UsaElHostDeDesarrollo()
    {
        var handler = Respond(HttpStatusCode.OK);
        await Create(handler, sandbox: true).SendAsync(DeviceToken, "t", "b", default);
        Assert.Equal("api.sandbox.push.apple.com", Assert.Single(handler.Requests).Request.RequestUri!.Host);
    }

    [Fact]
    public async Task ElJwtSeReutiliza_YSeRenuevaALos40Minutos()
    {
        var handler = Respond(HttpStatusCode.OK);
        var sender = Create(handler);
        await sender.SendAsync(DeviceToken, "t", "b", default);
        _clock.Now += TimeSpan.FromMinutes(39);
        await sender.SendAsync(DeviceToken, "t", "b", default);
        _clock.Now += TimeSpan.FromMinutes(2);
        await sender.SendAsync(DeviceToken, "t", "b", default);

        var tokens = handler.Requests.Select(r => r.Request.Headers.Authorization!.Parameter).ToList();
        Assert.Equal(tokens[0], tokens[1]);
        Assert.NotEqual(tokens[1], tokens[2]);
    }

    [Fact]
    public async Task JwtVencidoSegunApple_SeRegeneraEnElSiguienteEnvio()
    {
        var calls = 0;
        var handler = new RecordingHandler(_ => Interlocked.Increment(ref calls) == 1
            ? TestJose.Json(HttpStatusCode.Forbidden, """{ "reason": "ExpiredProviderToken" }""")
            : new HttpResponseMessage(HttpStatusCode.OK));
        var sender = Create(handler);

        Assert.Equal(PushResult.Failed, await sender.SendAsync(DeviceToken, "t", "b", default));
        Assert.Equal(PushResult.Sent, await sender.SendAsync(DeviceToken, "t", "b", default));
        var tokens = handler.Requests.Select(r => r.Request.Headers.Authorization!.Parameter).ToList();
        Assert.NotEqual(tokens[0], tokens[1]);
    }

    [Theory]
    [InlineData(HttpStatusCode.Gone, "Unregistered", PushResult.InvalidToken)]
    [InlineData(HttpStatusCode.BadRequest, "BadDeviceToken", PushResult.InvalidToken)]
    [InlineData(HttpStatusCode.BadRequest, "DeviceTokenNotForTopic", PushResult.InvalidToken)]
    [InlineData(HttpStatusCode.BadRequest, "PayloadTooLarge", PushResult.Failed)]
    [InlineData(HttpStatusCode.TooManyRequests, "TooManyRequests", PushResult.Failed)]
    [InlineData(HttpStatusCode.ServiceUnavailable, "ServiceUnavailable", PushResult.Failed)]
    public async Task RespuestasDeApple(HttpStatusCode status, string reason, PushResult expected) =>
        Assert.Equal(expected, await Create(Respond(status, reason)).SendAsync(DeviceToken, "t", "b", default));

    [Fact]
    public async Task SinRed_Failed()
    {
        var handler = new RecordingHandler(_ => throw new HttpRequestException("sin red (simulado)"));
        Assert.Equal(PushResult.Failed, await Create(handler).SendAsync(DeviceToken, "t", "b", default));
    }

    [Fact]
    public async Task TokenQueNoEsHexadecimal_InvalidoSinLlamarAApple()
    {
        var handler = Respond(HttpStatusCode.OK);
        Assert.Equal(PushResult.InvalidToken, await Create(handler).SendAsync("fcm-no-es-de-apple", "t", "b", default));
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData("")]
    [InlineData("no es una clave")]
    public async Task SinConfigurar_Desactivado(string privateKey)
    {
        var handler = Respond(HttpStatusCode.OK);
        var sender = Create(handler, privateKey: privateKey);
        Assert.False(sender.IsConfigured);
        Assert.Equal(PushResult.Disabled, await sender.SendAsync(DeviceToken, "t", "b", default));
        Assert.Empty(handler.Requests);
        Assert.False(Create(handler, keyId: "").IsConfigured);
    }
}

/// <summary>C6: FCM HTTP v1 (Android) con la service account.</summary>
public sealed class FcmPushSenderTests : IDisposable
{
    private readonly GoogleTestAccount _account = new();

    public void Dispose() => _account.Dispose();

    private RecordingHandler Fcm(HttpStatusCode sendStatus) => new(request =>
    {
        if (request.RequestUri!.AbsoluteUri == GoogleServiceAccount.DefaultTokenUri)
        {
            var form = request.Content!.ReadAsStringAsync().Result;
            var assertion = Uri.UnescapeDataString(form.Split('&').Single(p => p.StartsWith("assertion=", StringComparison.Ordinal))[10..]);
            return _account.IsValidAssertion(assertion, FcmPushSender.Scope)
                ? TestJose.Json(HttpStatusCode.OK, """{ "access_token": "fcm-access", "expires_in": 3599 }""")
                : TestJose.Json(HttpStatusCode.BadRequest, """{ "error": "invalid_grant" }""");
        }
        Assert.Equal("Bearer fcm-access", request.Headers.Authorization?.ToString());
        return TestJose.Json(sendStatus, sendStatus == HttpStatusCode.OK
            ? """{ "name": "projects/braintrain-test/messages/1" }"""
            : """{ "error": { "status": "UNREGISTERED" } }""");
    });

    private FcmPushSender Create(RecordingHandler handler, string? json = null) => new(
        new HttpClient(handler),
        Options.Create(new PushOptions { ServiceAccountJson = json ?? _account.Json }),
        NullLogger<FcmPushSender>.Instance);

    [Fact]
    public async Task Envio_AlProyectoConElToken()
    {
        var handler = Fcm(HttpStatusCode.OK);
        Assert.Equal(PushResult.Sent, await Create(handler).SendAsync("fcm-token-1", "Hola", "Mundo", default));

        var send = handler.Requests.Last();
        Assert.Equal("https://fcm.googleapis.com/v1/projects/braintrain-test/messages:send", send.Request.RequestUri!.ToString());
        using var doc = JsonDocument.Parse(send.Body);
        var message = doc.RootElement.GetProperty("message");
        Assert.Equal("fcm-token-1", message.GetProperty("token").GetString());
        Assert.Equal("Hola", message.GetProperty("notification").GetProperty("title").GetString());
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, PushResult.InvalidToken)]
    [InlineData(HttpStatusCode.InternalServerError, PushResult.Failed)]
    [InlineData(HttpStatusCode.BadRequest, PushResult.Failed)]
    public async Task RespuestasDeFcm(HttpStatusCode status, PushResult expected) =>
        Assert.Equal(expected, await Create(Fcm(status)).SendAsync("fcm-token-1", "t", "b", default));

    [Fact]
    public async Task SinServiceAccount_Desactivado()
    {
        var sender = Create(Fcm(HttpStatusCode.OK), json: "");
        Assert.False(sender.IsConfigured);
        Assert.Equal(PushResult.Disabled, await sender.SendAsync("fcm-token-1", "t", "b", default));
    }
}

/// <summary>C6: PushService enruta por plataforma y el barrido de rachas borra los tokens muertos.</summary>
public class PushRoutingTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public PushRoutingTests(ApiFactory factory) => _factory = factory;

    private sealed class FakeChannel(StorePlatform platform, Func<string, PushResult> result, bool configured = true) : IPushChannel
    {
        public ConcurrentQueue<string> Sent { get; } = new();
        public StorePlatform Platform => platform;
        public bool IsConfigured => configured;

        public Task<PushResult> SendAsync(string deviceToken, string title, string body, CancellationToken ct)
        {
            Sent.Enqueue(deviceToken);
            return Task.FromResult(result(deviceToken));
        }
    }

    private static string ApnsToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();

    [Fact]
    public async Task CadaPlataformaSalePorSuCanal_YSinCanalQuedaDesactivado()
    {
        var fcm = new FakeChannel(StorePlatform.GooglePlay, _ => PushResult.Sent);
        var apns = new FakeChannel(StorePlatform.AppStore, _ => PushResult.Sent);
        var push = new PushService([fcm, apns]);

        Assert.Equal(PushResult.Sent, await push.SendAsync(StorePlatform.GooglePlay, "fcm-1", "t", "b", default));
        Assert.Equal(PushResult.Sent, await push.SendAsync(StorePlatform.AppStore, "apns-1", "t", "b", default));
        Assert.Equal(PushResult.Disabled, await push.SendAsync(StorePlatform.PayPal, "x", "t", "b", default));
        Assert.Equal(new[] { "fcm-1" }, fcm.Sent);
        Assert.Equal(new[] { "apns-1" }, apns.Sent);

        var onlyAndroid = new PushService([fcm, new FakeChannel(StorePlatform.AppStore, _ => PushResult.Sent, configured: false)]);
        Assert.True(onlyAndroid.IsConfigured);
        Assert.False(onlyAndroid.IsEnabled(StorePlatform.AppStore));
        Assert.Equal(PushResult.Disabled, await onlyAndroid.SendAsync(StorePlatform.AppStore, "apns-2", "t", "b", default));
        Assert.False(new PushService([]).IsConfigured);
    }

    [Fact]
    public void LaApiRegistraAmbosCanales()
    {
        var channels = _factory.Services.GetServices<IPushChannel>().ToList();
        Assert.Contains(channels, c => c is FcmPushSender);
        Assert.Contains(channels, c => c is ApnsPushSender);
        Assert.False(_factory.Services.GetRequiredService<PushService>().IsConfigured); // sin credenciales en las pruebas
    }

    [Fact]
    public async Task Barrido_EnviaPorElCanalDeCadaDispositivo_YBorraLosTokensMuertos()
    {
        var android = _factory.CreateClient();
        var androidUser = (await android.NewGuestAsync()).Profile.Id;
        var ios = _factory.CreateClient();
        var iosUser = (await ios.NewGuestAsync()).Profile.Id;
        var alive = $"fcm-vivo-{Guid.NewGuid():N}";
        var dead = $"fcm-muerto-{Guid.NewGuid():N}";
        var apnsToken = ApnsToken();
        foreach (var (client, request) in new[]
                 {
                     (android, new DeviceTokenRequest(StorePlatform.GooglePlay, alive)),
                     (android, new DeviceTokenRequest(StorePlatform.GooglePlay, dead)),
                     (ios, new DeviceTokenRequest(StorePlatform.AppStore, apnsToken))
                 })
            Assert.Equal(HttpStatusCode.NoContent, (await client.PostJson("/api/v1/me/devices", request)).StatusCode);

        // Los dos jugaron ayer y hoy todavía no: su racha está en riesgo.
        var clock = _factory.Services.GetRequiredService<GameClock>();
        var today = clock.Today;
        using (var scope = _factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users
                .Where(u => u.Id == androidUser || u.Id == iosUser)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.StreakDays, 4).SetProperty(u => u.LastActivityDateUtc, today.AddDays(-1)));

        var fcm = new FakeChannel(StorePlatform.GooglePlay, t => t == dead ? PushResult.InvalidToken : PushResult.Sent);
        var apns = new FakeChannel(StorePlatform.AppStore, _ => PushResult.Sent);
        var sweeper = new StreakReminderService(_factory.Services.GetRequiredService<IServiceScopeFactory>(),
            new PushService([fcm, apns]), clock, Options.Create(new PushOptions()), NullLogger<StreakReminderService>.Instance);
        await sweeper.SweepAsync(today, default);

        Assert.Contains(alive, fcm.Sent);
        Assert.Contains(dead, fcm.Sent);
        Assert.Contains(apnsToken, apns.Sent);
        Assert.DoesNotContain(apnsToken, fcm.Sent);
        using var check = _factory.Services.CreateScope();
        var tokens = await check.ServiceProvider.GetRequiredService<AppDbContext>().DeviceTokens.AsNoTracking()
            .Where(t => t.Token == alive || t.Token == dead || t.Token == apnsToken).Select(t => t.Token).ToListAsync();
        Assert.Equal(new[] { alive, apnsToken }.Order(), tokens.Order());
    }

    /// <summary>At 9 p.m. in Santo Domingo it is already tomorrow in UTC.</summary>
    [Fact]
    public async Task TheReminder_IsForWhoeverPlayedYesterday_AndNotToday()
    {
        using var factory = new ApiFactory();
        async Task PlayAsync(int day, string token)
        {
            factory.Clock.StopAt(new DateTimeOffset(2026, 12, day, 21, 0, 0, TimeSpan.FromHours(-4)));
            var client = factory.CreateClient();
            await client.NewGuestAsync();
            await client.PostJson("/api/v1/me/devices", new DeviceTokenRequest(StorePlatform.GooglePlay, token));
            await client.PlayAsync(factory);
        }
        await PlayAsync(6, "played-yesterday");
        await PlayAsync(7, "played-today");

        var reached = new TaskCompletionSource();
        var fcm = new FakeChannel(StorePlatform.GooglePlay, _ => { reached.TrySetResult(); return PushResult.Sent; });
        using var reminder = new StreakReminderService(factory.Services.GetRequiredService<IServiceScopeFactory>(),
            new PushService([fcm]), factory.Services.GetRequiredService<GameClock>(),
            Options.Create(new PushOptions { StreakReminderEnabled = true, StreakReminderHourUtc = 1 }),
            NullLogger<StreakReminderService>.Instance);
        await reminder.StartAsync(default);
        await reached.Task.WaitAsync(TimeSpan.FromMinutes(1));
        await reminder.StopAsync(default); // waits for the sweep to end

        Assert.Equal(["played-yesterday"], fcm.Sent);
    }

    [Theory]
    [InlineData(StorePlatform.PayPal, "token-cualquiera", "bad_platform")]
    [InlineData(StorePlatform.Test, "token-cualquiera", "bad_platform")]
    [InlineData(StorePlatform.AppStore, "fcm-no-es-de-apple", "bad_token")]
    [InlineData(StorePlatform.AppStore, "<a1b2c3d4 e5f60718 293a4b5c 6d7e8f90>", "bad_token")]
    public async Task RegistroDeDispositivo_ValidaPlataformaYToken(StorePlatform platform, string token, string title)
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync();
        var resp = await client.PostJson("/api/v1/me/devices", new DeviceTokenRequest(platform, token));
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        Assert.Contains(title, await resp.Content.ReadAsStringAsync());
    }

    /// <summary>Each one is a call to Google or Apple every time there is a notice.</summary>
    [Fact]
    public async Task APlayer_KeepsTheTenDevicesUsedLast()
    {
        var client = _factory.CreateClient();
        var userId = (await client.NewGuestAsync()).Profile.Id;
        var tokens = Enumerable.Range(1, 12).Select(i => $"fcm-{i}-{Guid.NewGuid():N}").ToList();
        async Task RegisterAsync(string token) => Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostJson("/api/v1/me/devices", new DeviceTokenRequest(StorePlatform.GooglePlay, token))).StatusCode);

        foreach (var token in tokens.Take(10))
            await RegisterAsync(token);
        await RegisterAsync(tokens[0]); // used again, so it is no longer the oldest
        foreach (var token in tokens.Skip(10))
            await RegisterAsync(token);

        var kept = await _factory.WithDbAsync(db => db.DeviceTokens.AsNoTracking()
            .Where(t => t.UserId == userId).Select(t => t.Token).ToListAsync());
        Assert.Equal(tokens.Except([tokens[1], tokens[2]]).Order(), kept.Order());
    }

    [Fact]
    public async Task RegistroDeDispositivo_TokenApnsHexadecimal_SeGuardaComoAppStore()
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync();
        var token = ApnsToken();
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostJson("/api/v1/me/devices", new DeviceTokenRequest(StorePlatform.AppStore, token))).StatusCode);
        using var scope = _factory.Services.CreateScope();
        Assert.Equal(StorePlatform.AppStore, (await scope.ServiceProvider.GetRequiredService<AppDbContext>().DeviceTokens
            .AsNoTracking().SingleAsync(t => t.Token == token)).Platform);
    }
}
