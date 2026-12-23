using System.Net;
using System.Net.Http.Headers;
using BrainTrain.Api;
using BrainTrain.Api.Services;
using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace BrainTrain.Tests;

/// <summary>B3 (unidad): liga vigente sin escribir, igual a la evaluación perezosa al cerrar la semana.</summary>
public class LeagueLogicTests
{
    private static readonly DateOnly Thursday = new(2026, 11, 12);

    [Theory]
    [InlineData(0, 149, 0)] [InlineData(0, 150, 0)]
    [InlineData(1, 300, 0)] [InlineData(1, 49, 0)] [InlineData(1, 120, 0)]
    [InlineData(2, 99, 0)] [InlineData(3, 800, 0)] [InlineData(4, 0, 0)] [InlineData(4, 900, 0)]
    [InlineData(0, 150, 1)] [InlineData(1, 300, 1)] [InlineData(1, 49, 1)] [InlineData(3, 800, 3)]
    public void EffectiveLeague_DaLoMismoQueEnsureCurrentWeek(int tier, int weeklyXp, int weeksAgo)
    {
        var stored = ProgressionLogic.WeekStart(Thursday).AddDays(-7 * weeksAgo);
        var user = new User { LeagueTier = tier, WeeklyXp = weeklyXp, WeekStartUtc = stored };

        var effective = ProgressionLogic.EffectiveLeague(user, Thursday);
        Assert.Equal((tier, weeklyXp, stored), (user.LeagueTier, user.WeeklyXp, user.WeekStartUtc)); // no modifica

        ProgressionLogic.EnsureCurrentWeek(user, Thursday);
        Assert.Equal((user.LeagueTier, user.WeeklyXp), effective);
    }

    [Fact]
    public void TheWeekEnds_WhenTheNextMondayStartsInSantoDomingo()
    {
        var clock = new GameClock(TimeProvider.System, Options.Create(new GameOptions()));
        var end = clock.WeekEndsUtc(Thursday);
        Assert.Equal(new DateTime(2026, 11, 16, 4, 0, 0, DateTimeKind.Utc), end);
        Assert.Equal(DateTimeKind.Utc, end.Kind);
        Assert.Equal(new DateTime(2026, 11, 23, 4, 0, 0, DateTimeKind.Utc), clock.WeekEndsUtc(new DateOnly(2026, 11, 16)));
    }

    [Fact]
    public void LigaFueraDeRango_SeAcotaSinRomper()
    {
        var user = new User { LeagueTier = 9, WeeklyXp = 0, WeekStartUtc = ProgressionLogic.WeekStart(Thursday).AddDays(-7) };
        Assert.Equal((3, 0), ProgressionLogic.EffectiveLeague(user, Thursday)); // Leyenda sin el mínimo baja a Diamante
    }
}

/// <summary>B3: GET /api/v1/leagues/me y el leaderboard de la división (scope=division).</summary>
public class LeagueTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public LeagueTests(ApiFactory factory) => _factory = factory;

    private GameClock Clock => _factory.Services.GetRequiredService<GameClock>();

    private DateOnly ThisWeek => ProgressionLogic.WeekStart(Clock.Today);

    private async Task<(HttpClient Client, long Id)> PlayerAsync(string name, int tier, int weeklyXp, DateOnly? weekStart = null)
    {
        var client = _factory.CreateClient();
        var auth = await client.NewGuestAsync(name);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var week = weekStart ?? ThisWeek;
        await db.Users.Where(u => u.Id == auth.Profile.Id).ExecuteUpdateAsync(s => s
            .SetProperty(u => u.LeagueTier, tier)
            .SetProperty(u => u.WeeklyXp, weeklyXp)
            .SetProperty(u => u.WeekStartUtc, week));
        return (client, auth.Profile.Id);
    }

    private static async Task<LeagueStatusDto> StatusAsync(HttpClient client) =>
        await (await client.GetAsync("/api/v1/leagues/me")).ReadAs<LeagueStatusDto>();

    private static async Task<LeaderboardDto> BoardAsync(HttpClient client, string? scope = null) =>
        await (await client.GetAsync("/api/v1/leaderboard/weekly" + (scope is null ? "" : "?scope=" + scope)))
            .ReadAs<LeaderboardDto>();

    [Fact]
    public async Task JugadorNuevo_EmpiezaEnBronce_ConLaMetaParaSubirAPlata()
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync();

        var status = await StatusAsync(client);
        Assert.Equal(0, status.Tier);
        Assert.Equal("Bronce", status.Name);
        Assert.Equal(0, status.WeeklyXp);
        Assert.Equal(ProgressionLogic.LeaguePromoteXp[0], status.PromoteAtXp);
        Assert.Equal("Plata", status.NextTierName);
        Assert.Equal(0, status.StayXp);
        Assert.Equal(Clock.DayStartUtc(ThisWeek.AddDays(7)), status.WeekEndsUtc);
        Assert.Equal(DateTimeKind.Utc, status.WeekEndsUtc.Kind);
        Assert.True(status.RankInDivision >= 1);
        Assert.Equal(status.DivisionPlayers, status.RankInDivision); // sin XP: último de su división
    }

    [Fact]
    public async Task Division_RankingYLeaderboardSoloConLosDeSuLiga()
    {
        var tag = Guid.NewGuid().ToString("N")[..6];
        var (_, _) = await PlayerAsync($"DiaA{tag}", tier: 3, weeklyXp: 600);
        var (beto, _) = await PlayerAsync($"DiaB{tag}", tier: 3, weeklyXp: 300);
        var (caro, _) = await PlayerAsync($"DiaC{tag}", tier: 3, weeklyXp: 0);
        var (_, _) = await PlayerAsync($"OroD{tag}", tier: 2, weeklyXp: 900);

        var b = await StatusAsync(beto);
        Assert.Equal(3, b.Tier);
        Assert.Equal("Diamante", b.Name);
        Assert.Equal(300, b.WeeklyXp);
        Assert.Equal(800, b.PromoteAtXp);
        Assert.Equal("Leyenda", b.NextTierName);
        Assert.Equal(150, b.StayXp);
        Assert.Equal(2, b.RankInDivision);
        Assert.Equal(2, b.DivisionPlayers);

        var c = await StatusAsync(caro);
        Assert.Equal(3, c.RankInDivision);
        Assert.Equal(3, c.DivisionPlayers);

        var division = await BoardAsync(beto, "division");
        Assert.Equal(new[] { $"DiaA{tag}", $"DiaB{tag}" }, division.Top.Select(e => e.DisplayName).ToArray());
        Assert.Equal(new[] { 1, 2 }, division.Top.Select(e => e.Rank).ToArray());
        Assert.Equal(2, division.MyRank);
        Assert.Equal(300, division.MyWeeklyXp);

        // Sin scope (o global): de todas las ligas, como siempre.
        var global = await BoardAsync(beto);
        Assert.Contains(global.Top, e => e.DisplayName == $"OroD{tag}");
        Assert.Contains(global.Top, e => e.DisplayName == $"DiaA{tag}");
        Assert.True(global.MyRank >= 3);
        Assert.Equal(global.Top.Select(e => e.DisplayName), (await BoardAsync(beto, "GLOBAL")).Top.Select(e => e.DisplayName));

        // Con 0 XP no figura en el top ni tiene puesto.
        var forCaro = await BoardAsync(caro, "division");
        Assert.Null(forCaro.MyRank);
        Assert.Equal(0, forCaro.MyWeeklyXp);
        Assert.DoesNotContain(forCaro.Top, e => e.DisplayName == $"DiaC{tag}");
    }

    [Fact]
    public async Task Leyenda_NoTieneMetaParaSubir()
    {
        var (client, _) = await PlayerAsync("Leyenda1", tier: 4, weeklyXp: 250);
        var status = await StatusAsync(client);
        Assert.Equal("Leyenda", status.Name);
        Assert.Null(status.PromoteAtXp);
        Assert.Null(status.NextTierName);
        Assert.Equal(200, status.StayXp);
    }

    [Fact]
    public async Task SemanaCerradaSinEvaluar_SeMuestraLaLigaVigente_SinEscribir()
    {
        var lastWeek = ThisWeek.AddDays(-7);
        var (up, upId) = await PlayerAsync("Subio1", tier: 1, weeklyXp: 400, weekStart: lastWeek);
        var (down, _) = await PlayerAsync("Bajo1", tier: 2, weeklyXp: 50, weekStart: lastWeek);

        var status = await StatusAsync(up);
        Assert.Equal(2, status.Tier); // 400 ≥ 300: subió a Oro al cerrar la semana
        Assert.Equal("Oro", status.Name);
        Assert.Equal(0, status.WeeklyXp);

        var profile = await (await up.GetAsync("/api/v1/me")).ReadAs<ProfileDto>();
        Assert.Equal(2, profile.LeagueTier);
        Assert.Equal("Oro", profile.LeagueName);
        Assert.Equal(0, profile.WeeklyXp); // antes mostraba el XP de la semana pasada

        Assert.Equal(1, (await StatusAsync(down)).Tier); // 50 < 100: bajó a Plata

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var row = await db.Users.AsNoTracking().SingleAsync(u => u.Id == upId);
        Assert.Equal((1, 400, lastWeek), (row.LeagueTier, row.WeeklyXp, row.WeekStartUtc));
    }

    [Fact]
    public async Task AlJugar_LaLigaSeEvaluaYElXpCuentaEnSuDivision()
    {
        var (client, _) = await PlayerAsync("Jugador1", tier: 1, weeklyXp: 400, weekStart: ThisWeek.AddDays(-7));
        var start = await (await client.PostJson("/api/v1/game/start", new StartGameRequest(GameMode.Quick, null)))
            .ReadAs<StartGameResponse>();
        var result = await (await client.PostJson($"/api/v1/game/{start.SessionId}/submit",
            new SubmitGameRequest(start.Questions.Select(q => new SubmitAnswer(q.Id, q.Choices[0].Id)).ToList())))
            .ReadAs<GameResultDto>();

        var status = await StatusAsync(client);
        Assert.Equal(2, status.Tier);
        Assert.Equal(result.Profile.WeeklyXp, status.WeeklyXp);
        Assert.True(status.WeeklyXp > 0);
        Assert.Contains((await BoardAsync(client, "division")).Top, e => e.DisplayName == "Jugador1");
    }

    [Fact]
    public async Task Division_SinSesion_401_YScopeDesconocido_400()
    {
        var anonymous = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/leaderboard/weekly?scope=division")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/leagues/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync("/api/v1/leaderboard/weekly")).StatusCode);

        var bad = await anonymous.GetAsync("/api/v1/leaderboard/weekly?scope=amigos");
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal("bad_scope", (await bad.ReadProblemAsync()).Title);

        // Un token vencido o inválido no rompe el global: se trata como anónimo.
        anonymous.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "no-es-un-token");
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync("/api/v1/leaderboard/weekly")).StatusCode);
    }
}
