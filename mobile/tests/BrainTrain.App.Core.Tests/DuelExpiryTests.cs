using System.Reflection;
using BrainTrain.App.Core;
using BrainTrain.App.Core.ViewModels;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrainTrain.App.Core.Tests;

/// <summary>Textos de la lista de duelos, también el estado Expirado (A5).</summary>
public class DuelTextsTests
{
    private static DuelDto Duel(string status, string? opponent = "Beto", int? mine = null, int? theirs = null) =>
        new(Guid.NewGuid(), "K3PXQ7", status, "Ana", opponent, mine, theirs, true, 7, DateTime.UtcNow);

    [Fact]
    public void Estados_ConSuTexto()
    {
        Assert.Equal(L.Duel_StatusWaiting("K3PXQ7"), DuelTexts.Status(Duel(DuelStatuses.WaitingOpponent, null)));
        Assert.Equal(L.Duel_StatusYourTurn, DuelTexts.Status(Duel(DuelStatuses.InProgress)));
        Assert.Equal(L.Duel_StatusWaitingRival, DuelTexts.Status(Duel(DuelStatuses.InProgress, mine: 4)));
        Assert.Equal(L.Duel_StatusWon(5, 3), DuelTexts.Status(Duel(DuelStatuses.Complete, mine: 5, theirs: 3)));
        Assert.Equal(L.Duel_StatusLost(2, 6), DuelTexts.Status(Duel(DuelStatuses.Complete, mine: 2, theirs: 6)));
        Assert.Equal(L.Duel_StatusTie(4, 4), DuelTexts.Status(Duel(DuelStatuses.Complete, mine: 4, theirs: 4)));
        // Abandono: el que no jugó a tiempo queda con 0 y el duelo se completa.
        Assert.Equal(L.Duel_StatusWon(5, 0), DuelTexts.Status(Duel(DuelStatuses.Complete, mine: 5, theirs: 0)));
    }

    [Fact]
    public void Expirado_ConYSinRival_NoSeComparte()
    {
        var noRival = Duel(DuelStatuses.Expired, opponent: null, mine: 5);
        Assert.Equal(L.Duel_StatusExpiredNoRival, DuelTexts.Status(noRival));
        Assert.Equal($"Ana vs {L.Duel_NoRivalName}", DuelTexts.Title(noRival));
        Assert.False(DuelTexts.CanShare(noRival));

        var nobodyPlayed = Duel(DuelStatuses.Expired);
        Assert.Equal(L.Duel_StatusExpired, DuelTexts.Status(nobodyPlayed));
        Assert.Equal("Ana vs Beto", DuelTexts.Title(nobodyPlayed));

        var waiting = Duel(DuelStatuses.WaitingOpponent, opponent: null);
        Assert.Equal($"Ana vs {L.Duel_WaitingRivalName}", DuelTexts.Title(waiting));
        Assert.True(DuelTexts.CanShare(waiting));
    }

    [Fact]
    public void ADuelWithoutCode_AsksToPlayFirst()
    {
        var notPlayed = Duel(DuelStatuses.WaitingOpponent, opponent: null) with { Code = null };
        Assert.Equal(L.Duel_StatusNotPlayedYet, DuelTexts.Status(notPlayed));
        Assert.False(DuelTexts.CanShare(notPlayed));
    }
}

/// <summary>Duelos vencidos (A5) contra el backend real: la lista los muestra y unirse no cobra vida.</summary>
public class DuelExpiryE2ETests(BackendFixture backend) : IClassFixture<BackendFixture>
{
    private async Task<(ApiClient Api, FakeNav Nav)> GuestAsync(string name)
    {
        var api = backend.NewApiClient(out _);
        var nav = new FakeNav();
        await new OnboardingViewModel(api, new FakeDevice(), nav) { DisplayName = name }.PlayAsGuestCommand.ExecuteAsync(null);
        return (api, nav);
    }

    [Fact]
    public async Task DueloSinRival_A48Horas_SeVeExpirado_YNadieSePuedeUnir()
    {
        var (api, nav) = await GuestAsync("Retadora");
        var flow = new GameFlow();
        var duels = new DuelsViewModel(api, flow, nav, new NoopShareService());
        await duels.CreateCommand.ExecuteAsync(null);
        var quiz = new QuizViewModel(api, flow, nav);
        quiz.Start();
        for (var i = 0; i < flow.CurrentGame!.Questions.Count; i++)
        {
            quiz.SelectChoiceCommand.Execute(quiz.Choices[0]);
            await quiz.ConfirmCommand.ExecuteAsync(null);
        }
        quiz.Dispose();
        await duels.LoadCommand.ExecuteAsync(null);
        var code = duels.Duels.Single().Code!;

        // 49 hours go by and nobody takes the challenge (Duels:WaitingExpiryHours = 48).
        using (var scope = backend.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var past = DateTime.UtcNow.AddHours(-49);
            await db.Duels.Where(d => d.Code == code).ExecuteUpdateAsync(s => s.SetProperty(d => d.CreatedAtUtc, past));
        }

        await duels.LoadCommand.ExecuteAsync(null);
        var expired = duels.Duels.Single(d => d.Code == code);
        Assert.Equal(DuelStatuses.Expired, expired.Status);
        Assert.Equal(L.Duel_StatusExpiredNoRival, DuelTexts.Status(expired));
        Assert.False(DuelTexts.CanShare(expired));

        // Quien llega tarde con el código: aviso propio, sin partida y sin gastar vida.
        var (late, lateNav) = await GuestAsync("Tardia");
        var livesBefore = (await late.GetProfileAsync()).Lives.Current;
        var lateDuels = new DuelsViewModel(late, new GameFlow(), lateNav, new NoopShareService()) { JoinCode = code };
        await lateDuels.JoinCommand.ExecuteAsync(null);

        Assert.Equal(L.Duel_Expired, lateDuels.Error);
        Assert.Equal(string.Empty, lateDuels.JoinCode);
        Assert.DoesNotContain("quiz", lateNav.Routes);
        Assert.Equal(livesBefore, (await late.GetProfileAsync()).Lives.Current);
    }
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class LanguageCollection
{
    /// <summary>Las pruebas que cambian el idioma de la app (estado global) no corren junto a otras.</summary>
    public const string Name = "Idioma de la app";
}

/// <summary>Los textos de la app existen y no están vacíos en ES, EN y PT.</summary>
[Collection(LanguageCollection.Name)]
public class LocalizationTests
{
    private static readonly PropertyInfo[] Texts = typeof(L)
        .GetProperties(BindingFlags.Public | BindingFlags.Static)
        .Where(p => p.PropertyType == typeof(string) && p.Name != nameof(L.Language))
        .ToArray();

    [Fact]
    public void CadaTexto_ExisteEnLosTresIdiomas()
    {
        Assert.NotEmpty(Texts);
        try
        {
            foreach (var (code, _) in L.Languages)
            {
                L.SetLanguage(code);
                foreach (var p in Texts)
                    Assert.False(string.IsNullOrWhiteSpace((string?)p.GetValue(null)), $"L.{p.Name} está vacío en '{code}'.");
            }
        }
        finally
        {
            L.SetLanguage("es");
        }
    }

    [Fact]
    public void LosTextosNuevos_EstanTraducidos()
    {
        try
        {
            L.SetLanguage("en");
            Assert.Equal("Play games to unlock your review", L.Practice_EmptyTitle);
            Assert.Equal("Earn 120 more XP to move up to Silver", L.League_GoalPromote(120, L.League_Name(1)!));
            Assert.Equal("🌐 Buy on the web", L.WebStore_Button);
            L.SetLanguage("pt");
            Assert.Equal("Jogue partidas para desbloquear a revisão", L.Practice_EmptyTitle);
            Assert.Equal("Ouro", L.League_Name(2));
            Assert.Equal("Excluir minha conta", L.Settings_DeleteAccount);
            L.SetLanguage("es");
            Assert.Equal("Juega partidas para desbloquear el repaso", L.Practice_EmptyTitle);
            Assert.Equal("Gana 120 XP más para subir a Oro", L.League_GoalPromote(120, L.League_Name(2)!));
            Assert.Equal("Mantén 100 XP para no bajar: te faltan 40", L.League_GoalStay(100, 40));
        }
        finally
        {
            L.SetLanguage("es");
        }
    }
}
