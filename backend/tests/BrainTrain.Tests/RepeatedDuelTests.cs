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
        var again = await WinAsync(beto, challenger: ana, factory);
        Assert.Equal(again.Earned, again.LeftOut);
    }
}
