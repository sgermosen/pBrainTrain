using BrainTrain.App.Core;
using BrainTrain.App.Core.ViewModels;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrainTrain.App.Core.Tests;

/// <summary>Meta semanal de la liga (D2): subir, no bajar, la liga más alta, el puesto y el cierre.</summary>
public class LeagueGoalsTests
{
    private static readonly DateTime WeekEnds = new(2026, 11, 16, 0, 0, 0, DateTimeKind.Utc);

    // Umbrales de ProgressionLogic: subir 150/300/500/800, no bajar 0/50/100/150/200.
    private static LeagueStatusDto Status(int tier, int xp, int rank = 1, int players = 1) =>
        new(tier, "Nombre del servidor", xp,
            PromoteAtXp: tier < 4 ? new[] { 150, 300, 500, 800 }[tier] : null,
            NextTierName: tier < 4 ? "Siguiente" : null,
            StayXp: new[] { 0, 50, 100, 150, 200 }[tier],
            WeekEnds, rank, players);

    [Fact]
    public void Bronce_GanaXpMasParaSubir_YNuncaBaja()
    {
        var s = Status(0, 30);
        Assert.Equal(L.League_GoalPromote(120, "Plata"), LeagueGoals.MainGoal(s));
        Assert.Equal(LeagueGoals.MainGoal(s), LeagueGoals.PromotionLine(s));
        Assert.Null(LeagueGoals.StayLine(s));
        Assert.False(LeagueGoals.AtRisk(s));
        Assert.Equal(0.2, LeagueGoals.Progress(s), 3);
        Assert.Equal("Bronce", LeagueGoals.LeagueName(s));
    }

    [Fact]
    public void ConElXpDelAscenso_YaLoTieneAsegurado()
    {
        var s = Status(0, 150);
        Assert.Equal(L.League_GoalPromoted("Plata"), LeagueGoals.MainGoal(s));
        Assert.Equal(1.0, LeagueGoals.Progress(s));
    }

    [Fact]
    public void Plata_EnRiesgo_PrimeroNoBajar()
    {
        var s = Status(1, 20);
        Assert.True(LeagueGoals.AtRisk(s));
        Assert.Equal(L.League_GoalStay(50, 30), LeagueGoals.MainGoal(s));
        Assert.Equal(L.League_GoalStay(50, 30), LeagueGoals.StayLine(s));
        Assert.Equal(L.League_GoalPromote(280, "Oro"), LeagueGoals.PromotionLine(s));
        Assert.Equal(0.4, LeagueGoals.Progress(s), 3); // hacia el mínimo para no bajar
    }

    [Fact]
    public void Plata_Segura_VaPorElAscenso()
    {
        var s = Status(1, 60);
        Assert.False(LeagueGoals.AtRisk(s));
        Assert.Equal(L.League_GoalSafe, LeagueGoals.StayLine(s));
        Assert.Equal(L.League_GoalPromote(240, "Oro"), LeagueGoals.MainGoal(s));
        Assert.Equal(0.2, LeagueGoals.Progress(s), 3);
    }

    [Fact]
    public void Leyenda_EsLaLigaMasAlta_YSoloCuidaNoBajar()
    {
        var atRisk = Status(4, 0);
        Assert.Null(LeagueGoals.NextLeagueName(atRisk));
        Assert.Equal(L.League_GoalTop, LeagueGoals.PromotionLine(atRisk));
        Assert.Equal(L.League_GoalStay(200, 200), LeagueGoals.MainGoal(atRisk));
        Assert.Equal(0.0, LeagueGoals.Progress(atRisk));

        var safe = Status(4, 250);
        Assert.Equal(L.League_GoalTop, LeagueGoals.MainGoal(safe));
        Assert.Equal(1.0, LeagueGoals.Progress(safe));
        Assert.Equal("Leyenda", LeagueGoals.LeagueName(safe));
    }

    [Fact]
    public void NivelDesconocido_UsaElNombreDelServidor()
    {
        var s = new LeagueStatusDto(9, "Mítica", 10, 20, "Más allá", 0, WeekEnds, 1, 1);
        Assert.Equal("Mítica", LeagueGoals.LeagueName(s));
        Assert.Equal(L.League_GoalPromote(10, "Más allá"), LeagueGoals.MainGoal(s));
    }

    [Fact]
    public void PuestoYCierreDeLaSemana()
    {
        var s = Status(2, 120, rank: 3, players: 12);
        Assert.Equal(L.League_Rank(3, 12), LeagueGoals.RankLine(s));
        Assert.Equal(L.League_EndsIn("2 d 5 h"), LeagueGoals.EndsLine(s, WeekEnds.AddDays(-2).AddHours(-5).AddMinutes(-30)));
    }

    [Theory]
    [InlineData(2 * 24 * 60 + 5 * 60 + 30, "2 d 5 h")]
    [InlineData(3 * 60 + 20, "3 h 20 min")]
    [InlineData(15, "15 min")]
    [InlineData(0, "0 min")]
    [InlineData(-30, "0 min")]
    public void DuracionCorta(int minutes, string expected) =>
        Assert.Equal(expected, LeagueGoals.Duration(TimeSpan.FromMinutes(minutes)));
}

/// <summary>Leaderboard Global / Mi división y la meta semanal en Home y Perfil, contra el backend real.</summary>
public class LeagueE2ETests(BackendFixture backend) : IClassFixture<BackendFixture>
{
    private async Task<(ApiClient Api, FakeNav Nav)> PlayerWithXpAsync(string name)
    {
        var api = backend.NewApiClient(out _);
        var nav = new FakeNav();
        await new OnboardingViewModel(api, new FakeDevice(), nav) { DisplayName = name }.PlayAsGuestCommand.ExecuteAsync(null);
        var flow = new GameFlow();
        await new HomeViewModel(api, flow, nav).PlayQuickCommand.ExecuteAsync(null);
        var quiz = new QuizViewModel(api, flow, nav);
        quiz.Start();
        for (var i = 0; i < flow.CurrentGame!.Questions.Count; i++)
        {
            quiz.SelectChoiceCommand.Execute(quiz.Choices[0]);
            await quiz.ConfirmCommand.ExecuteAsync(null);
        }
        quiz.Dispose();
        Assert.True(flow.LastResult!.Profile.WeeklyXp > 0);
        return (api, nav);
    }

    [Fact]
    public async Task MiDivision_SoloLosDeMiLiga_YGlobalTodos()
    {
        var (uno, _) = await PlayerWithXpAsync("Liga Uno");
        await PlayerWithXpAsync("Liga Dos");
        var (tres, _) = await PlayerWithXpAsync("Liga Tres");
        var tresId = (await tres.GetProfileAsync()).Id;
        using (var scope = backend.Services.CreateScope())
        {
            // Liga Tres juega esta semana en Plata.
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Users.Where(u => u.Id == tresId).ExecuteUpdateAsync(s => s.SetProperty(u => u.LeagueTier, 1));
        }

        var board = new LeaderboardViewModel(uno);
        await board.LoadCommand.ExecuteAsync(null);
        Assert.False(board.IsDivision);
        Assert.Equal(L.Leaderboard_EmptyGlobal, board.EmptyText);
        Assert.Contains(board.Top, e => e.DisplayName == "Liga Tres");

        await board.ShowDivisionCommand.ExecuteAsync(null);
        Assert.True(board.IsDivision);
        Assert.Null(board.Error);
        Assert.Equal(L.Leaderboard_EmptyDivision, board.EmptyText);
        Assert.Contains(board.Top, e => e.DisplayName == "Liga Uno");
        Assert.Contains(board.Top, e => e.DisplayName == "Liga Dos");
        Assert.DoesNotContain(board.Top, e => e.DisplayName == "Liga Tres");
        Assert.NotNull(board.MyRank);
        Assert.Equal(L.Leaderboard_MyRank(board.MyRank!.Value), board.MyRankText);

        // La cabecera: la liga, su meta y el puesto en la división.
        var league = Assert.IsType<LeagueStatusDto>(board.League);
        Assert.Equal(0, league.Tier);
        Assert.Equal(board.MyRank, league.RankInDivision);
        Assert.True(league.DivisionPlayers >= 2);
        Assert.Equal(L.League_Label("Bronce"), board.LeagueTitle);
        Assert.Equal(LeagueGoals.MainGoal(league), board.LeagueGoal);
        Assert.Equal(LeagueGoals.RankLine(league), board.LeagueRank);

        await board.ShowGlobalCommand.ExecuteAsync(null);
        Assert.False(board.IsDivision);
        Assert.Contains(board.Top, e => e.DisplayName == "Liga Tres");

        // Liga Tres ve su propia división (Plata), sin los de Bronce.
        var plata = new LeaderboardViewModel(tres);
        await plata.ShowDivisionCommand.ExecuteAsync(null);
        Assert.Equal("Liga Tres", Assert.Single(plata.Top).DisplayName);
        Assert.Equal(L.League_Label("Plata"), plata.LeagueTitle);
    }

    [Fact]
    public async Task HomeYPerfil_MuestranLaMetaSemanal()
    {
        var (api, nav) = await PlayerWithXpAsync("Liga Meta");

        var home = new HomeViewModel(api, new GameFlow(), nav);
        await home.LoadCommand.ExecuteAsync(null);
        var league = Assert.IsType<LeagueStatusDto>(home.League);
        Assert.Equal(home.Profile!.WeeklyXp, league.WeeklyXp);
        Assert.Equal(150, league.PromoteAtXp);
        Assert.Equal(league.WeeklyXp < 150
            ? L.League_GoalPromote(150 - league.WeeklyXp, "Plata")
            : L.League_GoalPromoted("Plata"), home.LeagueGoal);
        Assert.Equal(L.League_Label("Bronce"), home.LeagueLabel);
        Assert.Equal(LeagueGoals.RankLine(league), home.LeagueRank);
        Assert.InRange(home.LeagueProgress, 0.0001, 1.0);

        var profile = new ProfileViewModel(api, nav);
        await profile.LoadCommand.ExecuteAsync(null);
        Assert.Equal(home.LeagueGoal, profile.LeaguePromotion);
        Assert.Null(profile.LeagueStay); // en Bronce no se baja
        Assert.Equal(L.League_Label("Bronce"), profile.LeagueTitle);
        Assert.NotNull(profile.LeagueEnds);
    }

    [Fact]
    public async Task SinSesion_LaDivisionNoSeCarga_YLaPantallaLoExplica()
    {
        var api = backend.NewApiClient(out _); // sin entrar
        var board = new LeaderboardViewModel(api);
        await board.ShowDivisionCommand.ExecuteAsync(null);
        Assert.NotNull(board.Error);
        Assert.Null(board.League);

        await board.ShowGlobalCommand.ExecuteAsync(null); // el global es público
        Assert.Null(board.Error);
    }
}
