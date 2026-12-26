using BrainTrain.Api;
using BrainTrain.Api.Services;

namespace BrainTrain.Tests;

/// <summary>
/// Whoever sends their game of a duel gets the right answers. Two friends, or one person with two phones, could pass
/// them on and climb the league duel after duel, so only their first one of each day counts for it.
/// </summary>
public class RepeatedDuelTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public RepeatedDuelTests(ApiFactory factory) => _factory = factory;

    private static async Task<HttpClient> PlayerAsync(ApiFactory factory)
    {
        var client = factory.CreateClient();
        await client.NewGuestAsync();
        return client;
    }

    /// <summary>The XP that did not count for the league. That of the achievements always does, so it cancels out.</summary>
    private static int LeftOut(ProfileDto before, ProfileDto after) =>
        after.Xp - before.Xp - (after.WeeklyXp - before.WeeklyXp);

    /// <summary>A whole duel that <paramref name="rival"/> wins: what they earned with it, and how much of that was left out.</summary>
    private static async Task<(int Earned, int LeftOut)> WinAsync(HttpClient rival, HttpClient challenger, ApiFactory factory)
    {
        var duel = await challenger.PlayNewDuelAsync(factory);
        var before = await rival.MeAsync();
        var game = await rival.PlayDuelAsync(
            factory, await (await rival.JoinDuelAsync(duel.Code)).ReadAs<DuelStartResponse>(), correct: 7);
        return (game.XpEarned + DuelService.WinnerBonusXp, LeftOut(before, game.Profile));
    }

    [Fact]
    public async Task OnlyTheFirstDuelOfTheDayBetweenTheSameTwo_CountsForTheLeague()
    {
        var (ana, beto, caro) = (await PlayerAsync(_factory), await PlayerAsync(_factory), await PlayerAsync(_factory));

        Assert.Equal(0, (await WinAsync(beto, challenger: ana, _factory)).LeftOut);

        var again = await WinAsync(beto, challenger: ana, _factory);
        Assert.Equal(again.Earned, again.LeftOut);
        var theOtherWayRound = await WinAsync(ana, challenger: beto, _factory);
        Assert.Equal(theOtherWayRound.Earned, theOtherWayRound.LeftOut);

        Assert.Equal(0, (await WinAsync(caro, challenger: ana, _factory)).LeftOut);
    }

    /// <summary>The challenger plays without knowing anything, so their own game always counts.</summary>
    [Fact]
    public async Task OfAChallengerWhoWinsAgain_OnlyTheBonusIsLeftOut()
    {
        var (ana, beto) = (await PlayerAsync(_factory), await PlayerAsync(_factory));
        async Task<int> LeftOutOfAVictoryAsync()
        {
            var before = await ana.MeAsync();
            var duel = await ana.PlayNewDuelAsync(_factory, correct: 7);
            await beto.PlayDuelAsync(_factory, await (await beto.JoinDuelAsync(duel.Code)).ReadAs<DuelStartResponse>());
            return LeftOut(before, await ana.MeAsync());
        }

        Assert.Equal(0, await LeftOutOfAVictoryAsync());
        Assert.Equal(DuelService.WinnerBonusXp, await LeftOutOfAVictoryAsync());
    }

    [Fact]
    public async Task TheNextDay_ItCountsAgain()
    {
        using var factory = new ApiFactory();
        factory.Clock.StopAt(new DateTimeOffset(2026, 12, 8, 21, 0, 0, TimeSpan.FromHours(-4))); // a Tuesday
        var (ana, beto) = (await PlayerAsync(factory), await PlayerAsync(factory));
        await WinAsync(beto, challenger: ana, factory);

        factory.Clock.Advance(TimeSpan.FromHours(4));

        Assert.Equal(0, (await WinAsync(beto, challenger: ana, factory)).LeftOut);
        factory.Clock.Advance(TimeSpan.FromMinutes(1));
        var again = await WinAsync(beto, challenger: ana, factory);
        Assert.Equal(again.Earned, again.LeftOut);
    }

    /// <summary>The duels that a rival abandons stay open until somebody looks at them, and one look closes them all.</summary>
    [Fact]
    public async Task OfTheAbandonedDuelsClosedByOneLook_OnlyOneBonusCounts()
    {
        using var factory = new ApiFactory();
        factory.Clock.StopAt(new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.FromHours(-4)));
        var (ana, beto) = (await PlayerAsync(factory), await PlayerAsync(factory));
        for (var i = 0; i < 3; i++)
        {
            await AbandonAsync(beto, challenger: ana, factory);
            factory.Clock.Advance(TimeSpan.FromMinutes(1));
        }
        factory.Clock.Advance(TimeSpan.FromMinutes(60));

        var before = await ana.MeAsync();
        await ana.GetAsync("/api/v1/duels/mine");
        var after = await ana.MeAsync();

        Assert.Equal(3 * DuelService.WinnerBonusXp, after.Xp - before.Xp);
        Assert.Equal(2 * DuelService.WinnerBonusXp, LeftOut(before, after));
    }

    [Fact]
    public async Task ADuelAbandonedYesterday_IsNotTheFirstOfToday()
    {
        using var factory = new ApiFactory();
        factory.Clock.StopAt(new DateTimeOffset(2026, 12, 8, 18, 0, 0, TimeSpan.FromHours(-4)));
        var (ana, beto) = (await PlayerAsync(factory), await PlayerAsync(factory));
        await AbandonAsync(beto, challenger: ana, factory);

        factory.Clock.Advance(TimeSpan.FromHours(20)); // nobody looks at it until today's is made

        Assert.Equal(0, (await WinAsync(beto, challenger: ana, factory)).LeftOut);
    }

    private static async Task AbandonAsync(HttpClient rival, HttpClient challenger, ApiFactory factory)
    {
        var duel = await challenger.PlayNewDuelAsync(factory);
        await (await rival.JoinDuelAsync(duel.Code)).ReadAs<DuelStartResponse>();
    }
}
