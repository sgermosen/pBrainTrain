using System.Net;
using BrainTrain.Api;
using BrainTrain.Api.Services;
using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrainTrain.Tests;

/// <summary>A5 (unidad): reglas puras de expiración y abandono.</summary>
public class DuelRulesTests
{
    private static readonly DateTime Now = new(2026, 11, 12, 12, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Waiting = TimeSpan.FromHours(48);
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(60);

    private static Duel Duel(DuelStatus status, TimeSpan createdAgo, int? challengerScore = null,
        TimeSpan? joinedAgo = null, int? opponentScore = null) => new()
    {
        Status = status,
        CreatedAtUtc = Now - createdAgo,
        ChallengerUserId = 1, // un retador real (null = borró su cuenta, ver DuelDeletedPlayerRulesTests)
        ChallengerScore = challengerScore,
        OpponentUserId = joinedAgo is null ? null : 2,
        OpponentJoinedAtUtc = joinedAgo is null ? null : Now - joinedAgo,
        OpponentScore = opponentScore
    };

    private static DuelVerdict Eval(Duel d) => DuelRules.Evaluate(d, Now, Waiting, Window);

    [Fact]
    public void CerradosNoCambian()
    {
        Assert.Equal(DuelVerdict.None, Eval(Duel(DuelStatus.Complete, TimeSpan.FromDays(9), 3, TimeSpan.FromDays(9), 2)));
        Assert.Equal(DuelVerdict.None, Eval(Duel(DuelStatus.Expired, TimeSpan.FromDays(9))));
    }

    [Fact]
    public void EsperandoRival()
    {
        Assert.Equal(DuelVerdict.None, Eval(Duel(DuelStatus.WaitingOpponent, TimeSpan.FromMinutes(5))));
        Assert.Equal(DuelVerdict.None, Eval(Duel(DuelStatus.WaitingOpponent, TimeSpan.FromHours(47), challengerScore: 4)));
        Assert.Equal(DuelVerdict.Expire, Eval(Duel(DuelStatus.WaitingOpponent, TimeSpan.FromHours(49), challengerScore: 4)));
        // El retador nunca envió y ya pasó su ventana: nadie podrá jugarlo de forma justa.
        Assert.Equal(DuelVerdict.Expire, Eval(Duel(DuelStatus.WaitingOpponent, TimeSpan.FromMinutes(61))));
        Assert.Equal(DuelVerdict.None, Eval(Duel(DuelStatus.WaitingOpponent, Window))); // justo en el límite aún vale
    }

    [Fact]
    public void EnCurso()
    {
        var created = TimeSpan.FromMinutes(90);
        // Ambos enviaron → se completa normal.
        Assert.Equal(DuelVerdict.Complete, Eval(Duel(DuelStatus.InProgress, created, 5, TimeSpan.FromMinutes(10), 3)));
        // El rival no envió en su ventana → pierde por abandono.
        Assert.Equal(DuelVerdict.OpponentAbandoned, Eval(Duel(DuelStatus.InProgress, created, 5, TimeSpan.FromMinutes(61))));
        // El retador no envió en su ventana y el rival sí → el retador pierde.
        Assert.Equal(DuelVerdict.ChallengerAbandoned, Eval(Duel(DuelStatus.InProgress, created, null, TimeSpan.FromMinutes(30), 4)));
        // Ninguno envió → expira sin bono.
        Assert.Equal(DuelVerdict.Expire, Eval(Duel(DuelStatus.InProgress, created, null, TimeSpan.FromMinutes(61))));
        // Alguien sigue dentro de su ventana → se espera.
        Assert.Equal(DuelVerdict.None, Eval(Duel(DuelStatus.InProgress, created, null, TimeSpan.FromMinutes(30))));
        Assert.Equal(DuelVerdict.None, Eval(Duel(DuelStatus.InProgress, TimeSpan.FromMinutes(30), null, TimeSpan.FromMinutes(61))));
        Assert.Equal(DuelVerdict.None, Eval(Duel(DuelStatus.InProgress, created, 5, TimeSpan.FromMinutes(30))));
        // Los duelos en curso no expiran por el plazo de espera.
        Assert.Equal(DuelVerdict.None, Eval(Duel(DuelStatus.InProgress, TimeSpan.FromDays(3), 5, TimeSpan.FromMinutes(5))));
    }
}

/// <summary>A5 (integración): expiración y abandono perezosos al listar, unirse, emparejar y enviar.</summary>
public class DuelExpiryTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public DuelExpiryTests(ApiFactory factory) => _factory = factory;

    private static async Task<Dictionary<int, int>> CorrectChoicesAsync(ApiFactory factory, IEnumerable<int> questionIds)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var ids = questionIds.ToArray();
        return await db.Choices.AsNoTracking()
            .Where(c => ids.Contains(c.QuestionId) && c.IsCorrect)
            .ToDictionaryAsync(c => c.QuestionId, c => c.Id);
    }

    private static async Task<HttpResponseMessage> SubmitAsync(ApiFactory factory, HttpClient client, DuelStartResponse start, int correctCount)
    {
        var correct = await CorrectChoicesAsync(factory, start.Questions.Select(q => q.Id));
        var answers = start.Questions.Select((q, i) => new SubmitAnswer(q.Id, i < correctCount ? correct[q.Id] : null)).ToList();
        return await client.PostJson($"/api/v1/game/{start.SessionId}/submit", new SubmitGameRequest(answers));
    }

    /// <summary>"Viaja en el tiempo": la partida del retador (y la creación del duelo) empezó hace <paramref name="ago"/>.</summary>
    private static async Task AgeChallengerAsync(ApiFactory factory, Guid duelId, TimeSpan ago)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var duel = await db.Duels.FirstAsync(d => d.Id == duelId);
        var at = DateTime.UtcNow - ago;
        duel.CreatedAtUtc = at;
        await db.GameSessions.Where(s => s.DuelId == duelId && s.UserId == duel.ChallengerUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.StartedAtUtc, at));
        await db.SaveChangesAsync();
    }

    /// <summary>La partida del rival empezó hace <paramref name="ago"/>.</summary>
    private static async Task AgeOpponentAsync(ApiFactory factory, Guid duelId, TimeSpan ago)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var duel = await db.Duels.FirstAsync(d => d.Id == duelId);
        var at = DateTime.UtcNow - ago;
        duel.OpponentJoinedAtUtc = at;
        await db.GameSessions.Where(s => s.DuelId == duelId && s.UserId == duel.OpponentUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.StartedAtUtc, at));
        await db.SaveChangesAsync();
    }

    private static async Task<ProfileDto> MeAsync(HttpClient client) =>
        await (await client.GetAsync("/api/v1/me")).ReadAs<ProfileDto>();

    private static async Task<DuelDto> MineAsync(HttpClient client, Guid duelId) =>
        (await (await client.GetAsync("/api/v1/duels/mine")).ReadAs<List<DuelDto>>()).First(d => d.Id == duelId);

    private async Task<(HttpClient Client, DuelStartResponse Start)> CreatePrivateDuelAsync()
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync("Retadora");
        var start = await (await client.PostJson("/api/v1/duels", new DuelCreateRequest(false))).ReadAs<DuelStartResponse>();
        return (client, start);
    }

    private async Task<(HttpClient Client, DuelStartResponse Start)> JoinAsync(string code)
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync("Rival");
        var start = await (await client.PostJson("/api/v1/duels/join", new DuelJoinRequest(code))).ReadAs<DuelStartResponse>();
        return (client, start);
    }

    [Fact]
    public async Task EsperandoRivalMasDe48h_Expira_SinBonoNiReembolso_YNoSePuedeUnir()
    {
        var (c1, start) = await CreatePrivateDuelAsync();
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(_factory, c1, start, 4)).StatusCode);
        var before = await MeAsync(c1);
        await AgeChallengerAsync(_factory, start.Duel.Id, TimeSpan.FromHours(49));

        var c2 = _factory.CreateClient();
        await c2.NewGuestAsync();
        var join = await c2.PostJson("/api/v1/duels/join", new DuelJoinRequest(start.Duel.Code));
        Assert.Equal(HttpStatusCode.Conflict, join.StatusCode);
        Assert.Equal("duel_expired", (await join.ReadProblemAsync()).Title);
        Assert.Equal(5, (await MeAsync(c2)).Lives.Current); // unirse a un vencido no cobra vida

        var duel = await MineAsync(c1, start.Duel.Id);
        Assert.Equal(DuelStatus.Expired, duel.Status);
        Assert.Equal(4, duel.MyScore);
        var after = await MeAsync(c1);
        Assert.Equal(before.Xp, after.Xp);                     // sin bono
        Assert.Equal(before.Lives.Current, after.Lives.Current); // la vida no se reembolsa
    }

    [Fact]
    public async Task RetadorQueNoEnviaSinRival_ExpiraAlPasarSuVentana()
    {
        var (c1, start) = await CreatePrivateDuelAsync();
        await AgeChallengerAsync(_factory, start.Duel.Id, TimeSpan.FromMinutes(61));

        var c2 = _factory.CreateClient();
        await c2.NewGuestAsync();
        var join = await c2.PostJson("/api/v1/duels/join", new DuelJoinRequest(start.Duel.Code));
        Assert.Equal("duel_expired", (await join.ReadProblemAsync()).Title);
        Assert.Equal(DuelStatus.Expired, (await MineAsync(c1, start.Duel.Id)).Status);
    }

    [Fact]
    public async Task RivalQueNoEnvia_PierdePorAbandono_YElRetadorGanaElBono()
    {
        var (c1, start) = await CreatePrivateDuelAsync();
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(_factory, c1, start, 3)).StatusCode);
        var (c2, join) = await JoinAsync(start.Duel.Code);
        await AgeOpponentAsync(_factory, start.Duel.Id, TimeSpan.FromMinutes(61));
        var before = await MeAsync(c1);

        var duel = await MineAsync(c1, start.Duel.Id);
        Assert.Equal(DuelStatus.Complete, duel.Status);
        Assert.Equal(3, duel.MyScore);
        Assert.Equal(0, duel.TheirScore);
        Assert.Equal(before.Xp + DuelService.WinnerBonusXp, (await MeAsync(c1)).Xp);

        // Releer no vuelve a dar el bono.
        await MineAsync(c1, start.Duel.Id);
        Assert.Equal(before.Xp + DuelService.WinnerBonusXp, (await MeAsync(c1)).Xp);

        // El rival ya no puede enviar (la misma ventana de session_expired) y ve su derrota.
        Assert.Equal(HttpStatusCode.Gone, (await SubmitAsync(_factory, c2, join, 7)).StatusCode);
        var theirs = await MineAsync(c2, start.Duel.Id);
        Assert.Equal(0, theirs.MyScore);
        Assert.Equal(3, theirs.TheirScore);
    }

    [Fact]
    public async Task RetadorQueNoEnvia_PierdePorAbandono_CuandoElRivalEnvia()
    {
        var (c1, start) = await CreatePrivateDuelAsync();
        var (c2, join) = await JoinAsync(start.Duel.Code);
        await AgeChallengerAsync(_factory, start.Duel.Id, TimeSpan.FromMinutes(61)); // el rival sigue en su ventana
        var before = await MeAsync(c2);

        var resp = await SubmitAsync(_factory, c2, join, 2);
        var result = await resp.ReadAs<GameResultDto>();
        var achievementsXp = result.UnlockedAchievements.Sum(a => a.XpReward); // 1.ª partida: logros con XP
        Assert.Equal(before.Xp + result.XpEarned + achievementsXp + DuelService.WinnerBonusXp, result.Profile.Xp);

        var duel = await MineAsync(c2, start.Duel.Id);
        Assert.Equal(DuelStatus.Complete, duel.Status);
        Assert.Equal(2, duel.MyScore);
        Assert.Equal(0, duel.TheirScore);
        Assert.Equal(HttpStatusCode.Gone, (await SubmitAsync(_factory, c1, start, 7)).StatusCode);
    }

    [Fact]
    public async Task NadieEnvia_Expira_SinBono()
    {
        var (c1, start) = await CreatePrivateDuelAsync();
        var (c2, _) = await JoinAsync(start.Duel.Code);
        await AgeChallengerAsync(_factory, start.Duel.Id, TimeSpan.FromHours(2));
        await AgeOpponentAsync(_factory, start.Duel.Id, TimeSpan.FromMinutes(61));
        var xp1 = (await MeAsync(c1)).Xp;
        var xp2 = (await MeAsync(c2)).Xp;

        Assert.Equal(DuelStatus.Expired, (await MineAsync(c2, start.Duel.Id)).Status);
        Assert.Equal(DuelStatus.Expired, (await MineAsync(c1, start.Duel.Id)).Status);
        Assert.Equal(xp1, (await MeAsync(c1)).Xp);
        Assert.Equal(xp2, (await MeAsync(c2)).Xp);
    }

    [Fact]
    public async Task EnviosSimultaneos_QueDejaronAmbosPuntajes_SeCierranAlListar()
    {
        var (c1, start) = await CreatePrivateDuelAsync();
        var (c2, _) = await JoinAsync(start.Duel.Code);
        using (var scope = _factory.Services.CreateScope())
        {
            // Lo que deja una carrera: cada envío escribió solo su columna y ninguno cerró el duelo.
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Duels.Where(d => d.Id == start.Duel.Id).ExecuteUpdateAsync(s => s
                .SetProperty(d => d.ChallengerScore, 2)
                .SetProperty(d => d.OpponentScore, 6));
        }
        var before = await MeAsync(c2);

        var duel = await MineAsync(c1, start.Duel.Id);
        Assert.Equal(DuelStatus.Complete, duel.Status);
        Assert.Equal(before.Xp + DuelService.WinnerBonusXp, (await MeAsync(c2)).Xp);
    }

    [Fact]
    public async Task EmparejamientoAleatorio_NuncaTomaVencidosNiPropios()
    {
        using var factory = new ApiFactory(); // pool público propio: sin duelos de otras pruebas
        var c1 = factory.CreateClient();
        await c1.NewGuestAsync();
        var stale = await (await c1.PostJson("/api/v1/duels/random", new { })).ReadAs<DuelStartResponse>();
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(factory, c1, stale, 1)).StatusCode);
        await AgeChallengerAsync(factory, stale.Duel.Id, TimeSpan.FromHours(49));

        // El propio jugador no se empareja consigo mismo: crea otro.
        var own = await (await c1.PostJson("/api/v1/duels/random", new { })).ReadAs<DuelStartResponse>();
        Assert.NotEqual(stale.Duel.Id, own.Duel.Id);
        Assert.Equal(DuelStatus.WaitingOpponent, own.Duel.Status);

        // Otro jugador entra al vigente, no al vencido.
        var c2 = factory.CreateClient();
        await c2.NewGuestAsync();
        var matched = await (await c2.PostJson("/api/v1/duels/random", new { })).ReadAs<DuelStartResponse>();
        Assert.Equal(own.Duel.Id, matched.Duel.Id);
        Assert.Equal(DuelStatus.InProgress, matched.Duel.Status);

        // El emparejamiento ya dejó marcado el vencido como Expired en la base.
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(DuelStatus.Expired, (await db.Duels.AsNoTracking().FirstAsync(d => d.Id == stale.Duel.Id)).Status);
    }
}
