using System.Net;
using BrainTrain.Api;
using BrainTrain.Api.Services;
using BrainTrain.Domain;
using Microsoft.EntityFrameworkCore;

namespace BrainTrain.Tests;

/// <summary>The pure rules of expiry and abandonment.</summary>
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
        ChallengerUserId = 1, // null = deleted their account, see DuelDeletedPlayerRulesTests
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
        // The challenger can no longer submit: nobody will ever be able to join.
        Assert.Equal(DuelVerdict.Expire, Eval(Duel(DuelStatus.WaitingOpponent, TimeSpan.FromMinutes(61))));
        Assert.Equal(DuelVerdict.None, Eval(Duel(DuelStatus.WaitingOpponent, Window))); // the limit itself is in time
    }

    [Fact]
    public void EnCurso()
    {
        var created = TimeSpan.FromMinutes(90);
        // Both have submitted.
        Assert.Equal(DuelVerdict.Complete, Eval(Duel(DuelStatus.InProgress, created, 5, TimeSpan.FromMinutes(10), 3)));
        Assert.Equal(DuelVerdict.Complete, Eval(Duel(DuelStatus.InProgress, created, 5, TimeSpan.FromMinutes(61), 3)));
        // The rival did not submit within their window: loses.
        Assert.Equal(DuelVerdict.OpponentAbandoned, Eval(Duel(DuelStatus.InProgress, created, 5, TimeSpan.FromMinutes(61))));
        // The rival still can.
        Assert.Equal(DuelVerdict.None, Eval(Duel(DuelStatus.InProgress, created, 5, TimeSpan.FromMinutes(30))));
        Assert.Equal(DuelVerdict.None, Eval(Duel(DuelStatus.InProgress, created, 5, Window)));
        // The limit of the wait for a rival no longer matters.
        Assert.Equal(DuelVerdict.None, Eval(Duel(DuelStatus.InProgress, TimeSpan.FromDays(3), 5, TimeSpan.FromMinutes(5))));
    }

    /// <summary>The rival could join first in earlier versions, which left duels like these in the database.</summary>
    [Theory]
    [InlineData(5, 4)]
    [InlineData(61, 4)]
    [InlineData(61, null)]
    public void InProgressWithoutTheScoreOfTheChallenger_Expires(int joinedMinutesAgo, int? opponentScore) =>
        Assert.Equal(DuelVerdict.Expire, Eval(Duel(DuelStatus.InProgress, TimeSpan.FromDays(3),
            joinedAgo: TimeSpan.FromMinutes(joinedMinutesAgo), opponentScore: opponentScore)));
}

/// <summary>Duels expire and are abandoned lazily: when they are listed, joined, matched or played.</summary>
public class DuelExpiryTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public DuelExpiryTests(ApiFactory factory) => _factory = factory;

    private static async Task<HttpClient> GuestAsync(ApiFactory factory, string? name = null)
    {
        var client = factory.CreateClient();
        await client.NewGuestAsync(name);
        return client;
    }

    /// <summary>A duel that its challenger has already played.</summary>
    private async Task<(HttpClient Challenger, DuelDto Duel)> PlayedDuelAsync(int correct = 0)
    {
        var challenger = await GuestAsync(_factory, "Retadora");
        return (challenger, await challenger.PlayNewDuelAsync(_factory, correct));
    }

    private async Task<(HttpClient Rival, DuelStartResponse Start)> JoinAsync(DuelDto duel)
    {
        var rival = await GuestAsync(_factory, "Rival");
        return (rival, await (await rival.JoinDuelAsync(duel.Code)).ReadAs<DuelStartResponse>());
    }

    private static Task<Duel> RowAsync(ApiFactory factory, Guid duelId) =>
        factory.WithDbAsync(db => db.Duels.AsNoTracking().SingleAsync(d => d.Id == duelId));

    private async Task<HttpStatusCode> LateSubmitAsync(HttpClient client, DuelStartResponse start) =>
        (await client.SubmitGameAsync(start.SessionId, await _factory.AnswersAsync(start.Questions, 7))).StatusCode;

    [Fact]
    public async Task EsperandoRivalMasDe48h_Expira_SinBonoNiReembolso_YNoSePuedeUnir()
    {
        var (c1, played) = await PlayedDuelAsync(correct: 4);
        var userId = (await c1.MeAsync()).Id;
        var before = await _factory.UserRowAsync(userId);
        _factory.Clock.Advance(TimeSpan.FromHours(49));

        var c2 = await GuestAsync(_factory);
        var join = await c2.JoinDuelAsync(played.Code);
        Assert.Equal(HttpStatusCode.Conflict, join.StatusCode);
        Assert.Equal("duel_expired", (await join.ReadProblemAsync()).Title);
        Assert.Equal(5, (await c2.MeAsync()).Lives.Current); // joining an expired duel costs no life

        var duel = await c1.DuelAsync(played.Id);
        Assert.Equal(DuelStatus.Expired, duel.Status);
        Assert.Equal(4, duel.MyScore);
        var after = await _factory.UserRowAsync(userId); // the row: after 49 h the profile shows every life regenerated
        Assert.Equal((before.Xp, before.Lives), (after.Xp, after.Lives)); // no bonus and no refund
    }

    [Fact]
    public async Task RetadorQueNoEnviaSinRival_ExpiraAlPasarSuVentana()
    {
        var c1 = await GuestAsync(_factory);
        var start = await c1.CreateDuelAsync();
        _factory.Clock.Advance(TimeSpan.FromMinutes(61));

        Assert.Equal(HttpStatusCode.Gone, await LateSubmitAsync(c1, start));
        var duel = await c1.DuelAsync(start.Duel.Id);
        Assert.Equal((DuelStatus.Expired, null), (duel.Status, duel.Code));
    }

    /// <summary>In earlier versions the rival could join, and play, before the challenger did.</summary>
    [Theory]
    [InlineData(4)]
    [InlineData(null)]
    public async Task ADuelTheRivalStartedFirst_Expires_AndBothCanListTheirDuels(int? opponentScore)
    {
        var (challenger, rival) = (await GuestAsync(_factory), await GuestAsync(_factory));
        var duel = (await challenger.CreateDuelAsync()).Duel;
        var (before, rivalId) = (await challenger.MeAsync(), (await rival.MeAsync()).Id);
        var now = _factory.Clock.GetUtcNow().UtcDateTime;
        await _factory.WithDbAsync(db => db.Duels.Where(d => d.Id == duel.Id).ExecuteUpdateAsync(s => s
            .SetProperty(d => d.Status, DuelStatus.InProgress)
            .SetProperty(d => d.OpponentUserId, rivalId)
            .SetProperty(d => d.OpponentJoinedAtUtc, now)
            .SetProperty(d => d.OpponentScore, opponentScore)));
        _factory.Clock.Advance(TimeSpan.FromMinutes(61));

        foreach (var player in new[] { challenger, rival })
            Assert.Equal(DuelStatus.Expired, (await player.DuelAsync(duel.Id)).Status);
        Assert.Equal(before.Xp, (await challenger.MeAsync()).Xp);
    }

    [Fact]
    public async Task RivalQueNoEnvia_PierdePorAbandono_YElRetadorGanaElBono()
    {
        var (c1, played) = await PlayedDuelAsync(correct: 3);
        var (c2, join) = await JoinAsync(played);
        _factory.Clock.Advance(TimeSpan.FromMinutes(61));
        var before = await c1.MeAsync();

        var duel = await c1.DuelAsync(played.Id);
        Assert.Equal(DuelStatus.Complete, duel.Status);
        Assert.Equal(3, duel.MyScore);
        Assert.Equal(0, duel.TheirScore);
        Assert.Equal(before.Xp + DuelService.WinnerBonusXp, (await c1.MeAsync()).Xp);

        // Listing it again does not pay the bonus again.
        await c1.DuelAsync(played.Id);
        Assert.Equal(before.Xp + DuelService.WinnerBonusXp, (await c1.MeAsync()).Xp);

        // The rival cannot submit any more (the same window as session_expired) and sees the defeat.
        Assert.Equal(HttpStatusCode.Gone, await LateSubmitAsync(c2, join));
        var theirs = await c2.DuelAsync(played.Id);
        Assert.Equal(0, theirs.MyScore);
        Assert.Equal(3, theirs.TheirScore);
    }

    [Fact]
    public async Task RivalQueGana_CobraElBonoAlEnviar_AunqueLaVentanaDelRetadorHayaPasado()
    {
        var (_, played) = await PlayedDuelAsync(correct: 1);
        _factory.Clock.Advance(TimeSpan.FromMinutes(31));
        var (c2, join) = await JoinAsync(played);
        _factory.Clock.Advance(TimeSpan.FromMinutes(30)); // each window starts with their own game
        var before = await c2.MeAsync();

        var result = await c2.PlayDuelAsync(_factory, join, correct: 2);
        var achievementsXp = result.UnlockedAchievements.Sum(a => a.XpReward); // the first game unlocks some
        Assert.Equal(before.Xp + result.XpEarned + achievementsXp + DuelService.WinnerBonusXp, result.Profile.Xp);

        var duel = await c2.DuelAsync(played.Id);
        Assert.Equal(DuelStatus.Complete, duel.Status);
        Assert.Equal(2, duel.MyScore);
        Assert.Equal(1, duel.TheirScore);
    }

    [Fact]
    public async Task NadieEnvia_Expira_SinBono()
    {
        using var factory = new ApiFactory(); // its own public pool
        var c1 = await GuestAsync(factory);
        var c2 = await GuestAsync(factory);
        var start = await (await c1.RandomDuelAsync()).ReadAs<DuelStartResponse>();
        factory.Clock.Advance(TimeSpan.FromMinutes(61));

        // Whoever looks for a rival closes the ones that nobody will ever play.
        var other = await (await c2.RandomDuelAsync()).ReadAs<DuelStartResponse>();
        Assert.NotEqual(start.Duel.Id, other.Duel.Id);
        Assert.Equal(DuelStatus.Expired, (await RowAsync(factory, start.Duel.Id)).Status);
        Assert.Equal((0, 0), ((await c1.MeAsync()).Xp, (await c2.MeAsync()).Xp));
    }

    [Fact]
    public async Task EnviosSimultaneos_QueDejaronAmbosPuntajes_SeCierranAlListar()
    {
        var (c1, played) = await PlayedDuelAsync(correct: 2);
        var (c2, _) = await JoinAsync(played);
        // Both scores in a duel that nobody has closed.
        await _factory.WithDbAsync(db => db.Duels.Where(d => d.Id == played.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.OpponentScore, 6)));
        var before = await c2.MeAsync();

        var duel = await c1.DuelAsync(played.Id);
        Assert.Equal(DuelStatus.Complete, duel.Status);
        Assert.Equal(before.Xp + DuelService.WinnerBonusXp, (await c2.MeAsync()).Xp);
    }

    [Fact]
    public async Task EmparejamientoAleatorio_NuncaTomaVencidosNiPropios()
    {
        using var factory = new ApiFactory(); // its own public pool: no duels of other tests
        var c1 = await GuestAsync(factory);
        var stale = await (await c1.RandomDuelAsync()).ReadAs<DuelStartResponse>();
        await c1.PlayDuelAsync(factory, stale, correct: 1);
        factory.Clock.Advance(TimeSpan.FromHours(49));

        // Nobody is matched with themselves: this creates another duel.
        var own = await (await c1.RandomDuelAsync()).ReadAs<DuelStartResponse>();
        Assert.NotEqual(stale.Duel.Id, own.Duel.Id);
        Assert.Equal(DuelStatus.WaitingOpponent, own.Duel.Status);
        await c1.PlayDuelAsync(factory, own);
        var another = await (await c1.RandomDuelAsync()).ReadAs<DuelStartResponse>();
        Assert.True(another.Duel.IAmChallenger); // not even now that it can be joined

        // Another player joins the open one, not the expired one.
        var c2 = await GuestAsync(factory);
        var matched = await (await c2.RandomDuelAsync()).ReadAs<DuelStartResponse>();
        Assert.Equal(own.Duel.Id, matched.Duel.Id);
        Assert.Equal(DuelStatus.InProgress, matched.Duel.Status);

        // Matching has already marked the old one as Expired in the database.
        Assert.Equal(DuelStatus.Expired, (await RowAsync(factory, stale.Duel.Id)).Status);
    }
}
