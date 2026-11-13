using System.Net;
using System.Net.Http.Headers;
using BrainTrain.Api;
using BrainTrain.Api.Services;
using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrainTrain.Tests;

/// <summary>B1: borrar la cuenta y todo lo suyo; los duelos ajenos y los recibos se conservan.</summary>
public class AccountDeletionTests : IClassFixture<ApiFactory>
{
    private const string Password = "clave-segura-123";
    private readonly ApiFactory _factory;

    public AccountDeletionTests(ApiFactory factory) => _factory = factory;

    // ------------------------------------------------------------------ helpers
    private async Task<Dictionary<int, int>> CorrectChoicesAsync(IEnumerable<int> questionIds)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var ids = questionIds.ToArray();
        return await db.Choices.AsNoTracking()
            .Where(c => ids.Contains(c.QuestionId) && c.IsCorrect)
            .ToDictionaryAsync(c => c.QuestionId, c => c.Id);
    }

    private async Task<GameResultDto> SubmitAllCorrectAsync(HttpClient client, Guid sessionId, IReadOnlyList<QuestionDto> questions)
    {
        var correct = await CorrectChoicesAsync(questions.Select(q => q.Id));
        var answers = questions.Select(q => new SubmitAnswer(q.Id, correct[q.Id])).ToList();
        return await (await client.PostJson($"/api/v1/game/{sessionId}/submit", new SubmitGameRequest(answers)))
            .ReadAs<GameResultDto>();
    }

    private async Task PlayAsync(HttpClient client, GameMode mode)
    {
        var start = await (await client.PostJson("/api/v1/game/start", new StartGameRequest(mode, null)))
            .ReadAs<StartGameResponse>();
        await SubmitAllCorrectAsync(client, start.SessionId, start.Questions);
    }

    private static async Task<DuelStartResponse> CreateDuelAsync(HttpClient client) =>
        await (await client.PostJson("/api/v1/duels", new DuelCreateRequest(false))).ReadAs<DuelStartResponse>();

    private static async Task<DuelStartResponse> JoinDuelAsync(HttpClient client, string code) =>
        await (await client.PostJson("/api/v1/duels/join", new DuelJoinRequest(code))).ReadAs<DuelStartResponse>();

    private static async Task<DuelDto> MineAsync(HttpClient client, Guid duelId) =>
        (await (await client.GetAsync("/api/v1/duels/mine")).ReadAs<List<DuelDto>>()).Single(d => d.Id == duelId);

    private static Task<HttpResponseMessage> DeleteAccountAsync(HttpClient client, string? password) =>
        client.PostJson("/api/v1/me/delete", new DeleteAccountRequest(password));

    private async Task<HttpClient> GuestClientAsync(string? name = null)
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync(name);
        return client;
    }

    private async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> query)
    {
        using var scope = _factory.Services.CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    // ------------------------------------------------------------------ pruebas
    [Fact]
    public async Task Invitado_SeBorraSinContrasena_ConTodoLoSuyo_YElReciboQuedaAnonimizado()
    {
        var client = _factory.CreateClient();
        var guest = await client.NewGuestAsync("Borrable");
        var id = guest.Profile.Id;

        await PlayAsync(client, GameMode.Quick);  // partida, estadísticas por categoría y logro
        await PlayAsync(client, GameMode.Daily);  // reto diario
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostJson("/api/v1/me/devices",
            new DeviceTokenRequest(StorePlatform.GooglePlay, $"push-{Guid.NewGuid():N}"))).StatusCode);
        Assert.True((await client.PostAsync("/api/v1/auth/portal-code", null)).IsSuccessStatusCode);
        var tx = $"tx-del-{Guid.NewGuid():N}";
        await (await client.PostJson("/api/v1/store/purchase",
            new PurchaseRequest(StorePlatform.Test, "braintrain.coins.pack300", tx, "TEST-OK"))).ReadAs<PurchaseResponse>();

        Assert.True(await WithDbAsync(async db =>
            await db.GameSessions.AnyAsync(s => s.UserId == id) && await db.UserCategoryStats.AnyAsync(s => s.UserId == id)
            && await db.DailyChallengeEntries.AnyAsync(d => d.UserId == id) && await db.UserAchievements.AnyAsync(a => a.UserId == id)
            && await db.DeviceTokens.AnyAsync(t => t.UserId == id) && await db.AuthCodes.AnyAsync(c => c.UserId == id)));

        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAccountAsync(client, null)).StatusCode);

        var leftovers = await WithDbAsync(async db => new[]
        {
            await db.Users.CountAsync(u => u.Id == id),
            await db.GameSessions.CountAsync(s => s.UserId == id),
            await db.UserCategoryStats.CountAsync(s => s.UserId == id),
            await db.DailyChallengeEntries.CountAsync(d => d.UserId == id),
            await db.UserAchievements.CountAsync(a => a.UserId == id),
            await db.RefreshTokens.CountAsync(t => t.UserId == id),
            await db.DeviceTokens.CountAsync(t => t.UserId == id),
            await db.AuthCodes.CountAsync(c => c.UserId == id),
            await db.PurchaseReceipts.CountAsync(r => r.UserId == id)
        });
        Assert.All(leftovers, n => Assert.Equal(0, n));

        // El recibo se conserva sin usuario (anti-replay y contabilidad).
        var receipt = await WithDbAsync(db => db.PurchaseReceipts.AsNoTracking().SingleAsync(r => r.TransactionId == tx));
        Assert.Null(receipt.UserId);
        Assert.Equal(300, receipt.CoinsGranted);

        // La sesión ya no sirve.
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateClient().PostJson("/api/v1/auth/refresh",
            new RefreshRequest(guest.RefreshToken))).StatusCode);
    }

    [Fact]
    public async Task Invitado_SinCuerpo_TambienSeBorra()
    {
        var client = _factory.CreateClient();
        var guest = await client.NewGuestAsync();
        var resp = await client.PostAsync("/api/v1/me/delete", null);
        Assert.Equal(HttpStatusCode.NoContent, resp.StatusCode);
        Assert.False(await WithDbAsync(db => db.Users.AnyAsync(u => u.Id == guest.Profile.Id)));
    }

    [Fact]
    public async Task CuentaConEmail_ExigeSuContrasena()
    {
        var email = $"del{Guid.NewGuid():N}@test.com";
        var client = _factory.CreateClient();
        var auth = await (await client.PostJson("/api/v1/auth/register", new RegisterRequest(email, Password, "Ana")))
            .ReadAs<AuthResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        foreach (var wrong in new[] { null, "", "otra-clave-999" })
        {
            var resp = await DeleteAccountAsync(client, wrong);
            Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
            Assert.Equal("invalid_password", (await resp.ReadProblemAsync()).Title);
        }
        Assert.True(await WithDbAsync(db => db.Users.AnyAsync(u => u.Id == auth.Profile.Id)));

        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAccountAsync(client, Password)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await _factory.CreateClient().PostJson("/api/v1/auth/login", new LoginRequest(email, Password))).StatusCode);

        // El correo queda libre para una cuenta nueva.
        Assert.True((await _factory.CreateClient().PostJson("/api/v1/auth/register",
            new RegisterRequest(email, Password, "Ana"))).IsSuccessStatusCode);
    }

    [Fact]
    public async Task SinSesion_Responde401()
    {
        var resp = await DeleteAccountAsync(_factory.CreateClient(), null);
        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
    }

    [Fact]
    public async Task ElReciboAnonimizado_NoSePuedeCanjearEnOtraCuenta()
    {
        var tx = $"tx-replay-{Guid.NewGuid():N}";
        var buyer = await GuestClientAsync();
        await (await buyer.PostJson("/api/v1/store/purchase",
            new PurchaseRequest(StorePlatform.Test, "braintrain.lives.refill", tx, "TEST-OK"))).ReadAs<PurchaseResponse>();
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAccountAsync(buyer, null)).StatusCode);

        var other = await GuestClientAsync();
        var replay = await other.PostJson("/api/v1/store/purchase",
            new PurchaseRequest(StorePlatform.Test, "braintrain.lives.refill", tx, "TEST-OK"));
        Assert.Equal(HttpStatusCode.Conflict, replay.StatusCode);
        Assert.Equal("duplicate_receipt", (await replay.ReadProblemAsync()).Title);
    }

    [Fact]
    public async Task EnLosDuelosDeLosDemas_QuedaComoJugadorEliminado()
    {
        // Retador que se borra.
        var ana = await GuestClientAsync("Ana");
        var beto = await GuestClientAsync("Beto");
        var duel = await CreateDuelAsync(ana);
        await SubmitAllCorrectAsync(ana, duel.SessionId, duel.Questions);
        var joined = await JoinDuelAsync(beto, duel.Duel.Code);
        await SubmitAllCorrectAsync(beto, joined.SessionId, joined.Questions);
        Assert.Equal(DuelStatus.Complete, (await MineAsync(beto, duel.Duel.Id)).Status);

        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAccountAsync(ana, null)).StatusCode);
        var seenByBeto = await MineAsync(beto, duel.Duel.Id);
        Assert.Equal(DisplayNames.DeletedPlayer, seenByBeto.ChallengerName);
        Assert.Equal("Beto", seenByBeto.OpponentName);
        Assert.False(seenByBeto.IAmChallenger);
        Assert.Equal(DuelStatus.Complete, seenByBeto.Status);
        Assert.Equal(duel.Questions.Count, seenByBeto.MyScore);
        Assert.Equal(duel.Questions.Count, seenByBeto.TheirScore);

        // Rival que se borra.
        var caro = await GuestClientAsync("Caro");
        var dani = await GuestClientAsync("Dani");
        var duel2 = await CreateDuelAsync(caro);
        await SubmitAllCorrectAsync(caro, duel2.SessionId, duel2.Questions);
        var joined2 = await JoinDuelAsync(dani, duel2.Duel.Code);
        await SubmitAllCorrectAsync(dani, joined2.SessionId, joined2.Questions);

        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAccountAsync(dani, null)).StatusCode);
        var seenByCaro = await MineAsync(caro, duel2.Duel.Id);
        Assert.Equal("Caro", seenByCaro.ChallengerName);
        Assert.Equal(DisplayNames.DeletedPlayer, seenByCaro.OpponentName);
        Assert.True(seenByCaro.IAmChallenger);

        // Si después se borra el otro, el duelo ya no es de nadie y desaparece.
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAccountAsync(caro, null)).StatusCode);
        Assert.False(await WithDbAsync(db => db.Duels.AnyAsync(d => d.Id == duel2.Duel.Id)));
    }

    [Fact]
    public async Task DueloEnCurso_SiElRetadorSeBorra_ElRivalGanaAlEnviar()
    {
        var ana = await GuestClientAsync("Ana");
        var beto = await GuestClientAsync("Beto");
        var duel = await CreateDuelAsync(ana); // Ana nunca envía su partida
        var joined = await JoinDuelAsync(beto, duel.Duel.Code);
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAccountAsync(ana, null)).StatusCode);

        var before = await (await beto.GetAsync("/api/v1/me")).ReadAs<ProfileDto>();
        var result = await SubmitAllCorrectAsync(beto, joined.SessionId, joined.Questions);
        Assert.Equal(before.Xp + result.XpEarned + result.UnlockedAchievements.Sum(a => a.XpReward) + DuelService.WinnerBonusXp,
            result.Profile.Xp); // el bono del duelo llega con el envío (los logros también suman XP)

        var seen = await MineAsync(beto, duel.Duel.Id);
        Assert.Equal(DuelStatus.Complete, seen.Status);
        Assert.Equal(0, seen.TheirScore);
        Assert.Equal(DisplayNames.DeletedPlayer, seen.ChallengerName);
    }

    [Fact]
    public async Task DueloEnCurso_SiElRivalSeBorra_ElRetadorGanaAlEnviar()
    {
        var ana = await GuestClientAsync("Ana");
        var beto = await GuestClientAsync("Beto");
        var duel = await CreateDuelAsync(ana);
        await JoinDuelAsync(beto, duel.Duel.Code); // Beto nunca envía
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAccountAsync(beto, null)).StatusCode);

        var before = await (await ana.GetAsync("/api/v1/me")).ReadAs<ProfileDto>();
        var result = await SubmitAllCorrectAsync(ana, duel.SessionId, duel.Questions);
        Assert.Equal(before.Xp + result.XpEarned + result.UnlockedAchievements.Sum(a => a.XpReward) + DuelService.WinnerBonusXp,
            result.Profile.Xp); // el bono del duelo llega con el envío (los logros también suman XP)

        var seen = await MineAsync(ana, duel.Duel.Id);
        Assert.Equal(DuelStatus.Complete, seen.Status);
        Assert.Equal(0, seen.TheirScore);
        Assert.Equal(DisplayNames.DeletedPlayer, seen.OpponentName);
    }

    [Fact]
    public async Task DueloEsperandoRival_DelQueSeBorra_DesapareceYNoSePuedeUnir()
    {
        var ana = await GuestClientAsync();
        var duel = await CreateDuelAsync(ana);
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAccountAsync(ana, null)).StatusCode);
        Assert.False(await WithDbAsync(db => db.Duels.AnyAsync(d => d.Id == duel.Duel.Id)));

        var join = await (await GuestClientAsync()).PostJson("/api/v1/duels/join", new DuelJoinRequest(duel.Duel.Code));
        Assert.Equal(HttpStatusCode.NotFound, join.StatusCode);
    }

    [Fact]
    public async Task EmparejamientoAleatorio_NoOfreceDuelosSinRetador()
    {
        // Un duelo público que perdió a su retador por fuera del borrado normal (datos viejos).
        var ana = await GuestClientAsync();
        var open = await (await ana.PostJson("/api/v1/duels", new DuelCreateRequest(true))).ReadAs<DuelStartResponse>();
        await WithDbAsync(db => db.Duels.Where(d => d.Id == open.Duel.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.ChallengerUserId, (long?)null)));

        var beto = await GuestClientAsync();
        var matched = await (await beto.PostAsync("/api/v1/duels/random", null)).ReadAs<DuelStartResponse>();
        Assert.NotEqual(open.Duel.Id, matched.Duel.Id);
        Assert.Equal(DuelStatus.Expired, (await WithDbAsync(db => db.Duels.AsNoTracking().SingleAsync(d => d.Id == open.Duel.Id))).Status);
    }

    [Fact]
    public async Task LaPaginaWebDeBorrado_SeSirveEnAccountDelete_YElPortalLaEnlaza()
    {
        var client = _factory.CreateClient();
        var resp = await client.GetAsync("/account/delete");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Equal("text/html", resp.Content.Headers.ContentType?.MediaType);
        var html = await resp.Content.ReadAsStringAsync();
        Assert.Contains("/api/v1/me/delete", html);
        Assert.Contains("/api/v1/auth/login", html);
        Assert.Contains("/api/v1/auth/portal-login", html);

        var portal = await client.GetStringAsync("/portal/index.html");
        Assert.Contains("href=\"/account/delete\"", portal);
    }
}

/// <summary>B1 (unidad): un jugador que borró su cuenta ya no puede enviar su partida del duelo.</summary>
public class DuelDeletedPlayerRulesTests
{
    private static readonly DateTime Now = new(2026, 11, 12, 12, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Waiting = TimeSpan.FromHours(48);
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(60);

    private static DuelVerdict Eval(Duel d) => DuelRules.Evaluate(d, Now, Waiting, Window);

    private static Duel InProgress(long? challenger, int? challengerScore, long? opponent, int? opponentScore) => new()
    {
        Status = DuelStatus.InProgress,
        CreatedAtUtc = Now.AddMinutes(-10), // ambos dentro de su ventana
        OpponentJoinedAtUtc = Now.AddMinutes(-5),
        ChallengerUserId = challenger,
        ChallengerScore = challengerScore,
        OpponentUserId = opponent,
        OpponentScore = opponentScore
    };

    [Fact]
    public void RetadorBorrado_ElRivalGanaEnCuantoEnvia()
    {
        Assert.Equal(DuelVerdict.None, Eval(InProgress(null, null, 2, null)));            // el rival aún juega
        Assert.Equal(DuelVerdict.ChallengerAbandoned, Eval(InProgress(null, null, 2, 5)));
        Assert.Equal(DuelVerdict.Complete, Eval(InProgress(null, 3, 2, 5)));              // había enviado: cuenta su puntaje
    }

    [Fact]
    public void RivalBorrado_ElRetadorGanaEnCuantoEnvia()
    {
        Assert.Equal(DuelVerdict.None, Eval(InProgress(1, null, null, null)));
        Assert.Equal(DuelVerdict.OpponentAbandoned, Eval(InProgress(1, 4, null, null)));
    }

    [Fact]
    public void BorradoYElOtroSinEnviarFueraDeSuVentana_Expira()
    {
        var duel = InProgress(null, null, 2, null);
        duel.CreatedAtUtc = Now.AddMinutes(-200);
        duel.OpponentJoinedAtUtc = Now.AddMinutes(-90);
        Assert.Equal(DuelVerdict.Expire, Eval(duel));
    }

    [Fact]
    public void EsperandoRivalSinRetador_Expira()
    {
        var duel = new Duel { Status = DuelStatus.WaitingOpponent, CreatedAtUtc = Now.AddMinutes(-1), ChallengerScore = 6 };
        Assert.Equal(DuelVerdict.Expire, Eval(duel));
    }

    [Fact]
    public void HadOpponent_DistingueRivalBorradoDeNadieSeUnio()
    {
        Assert.False(DuelRules.HadOpponent(new Duel { Status = DuelStatus.WaitingOpponent }));
        Assert.False(DuelRules.HadOpponent(new Duel { Status = DuelStatus.Expired }));
        Assert.True(DuelRules.HadOpponent(new Duel { Status = DuelStatus.Expired, OpponentJoinedAtUtc = Now }));
        Assert.True(DuelRules.HadOpponent(new Duel { Status = DuelStatus.Complete }));
        Assert.True(DuelRules.HadOpponent(new Duel { Status = DuelStatus.InProgress, OpponentUserId = 2 }));
    }

    [Fact]
    public void ToDto_MuestraJugadorEliminado_SoloSiHabiaJugador()
    {
        var waiting = new Duel { Status = DuelStatus.WaitingOpponent, ChallengerUserId = 1, Challenger = new User { DisplayName = "Ana" } };
        Assert.Null(DuelService.ToDto(waiting, 1).OpponentName);

        var orphan = new Duel { Status = DuelStatus.Complete, OpponentUserId = 2, Opponent = new User { DisplayName = "Beto" } };
        var dto = DuelService.ToDto(orphan, 2);
        Assert.Equal(DisplayNames.DeletedPlayer, dto.ChallengerName);
        Assert.Equal("Beto", dto.OpponentName);
    }
}
