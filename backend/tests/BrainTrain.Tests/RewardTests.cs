using System.Net;
using BrainTrain.Api;
using BrainTrain.Api.Services;
using BrainTrain.Domain;
using Microsoft.EntityFrameworkCore;

namespace BrainTrain.Tests;

/// <summary>The pure rules: the coins of each level, and achievements that complete one another.</summary>
public class RewardRulesTests
{
    private const int CoinsPerLevel = 20;

    private static Achievement Of(AchievementCriteria criteria, int threshold, int xp = 0, int coins = 0, int? categoryId = null) =>
        new()
        {
            Id = threshold, Code = $"{criteria}-{threshold}", CriteriaType = criteria, Threshold = threshold,
            XpReward = xp, CoinReward = coins, CategoryId = categoryId
        };

    private static Reward Grant(User user, int xp, int coins, params Achievement[] locked) =>
        RewardRules.Grant(user, xp, coins, CoinsPerLevel, locked, new Dictionary<int, int>());

    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 20)]
    [InlineData(4, 60)] // three levels at once
    public void EveryLevelGained_PaysItsCoins(int level, int levelUpCoins)
    {
        var user = new User { WeeklyXp = 5 };
        var xp = ProgressionLogic.XpForLevel(level);

        var reward = Grant(user, xp, coins: 7);

        Assert.Equal((level > 1, levelUpCoins), (reward.LevelUp, reward.LevelUpCoins));
        Assert.Equal((level, xp, 5 + xp), (user.Level, user.Xp, user.WeeklyXp));
        Assert.Equal((7 + levelUpCoins, 7 + levelUpCoins), (user.Coins, user.CoinsEarnedTotal));
    }

    [Fact]
    public void AchievementsThatCompleteOneAnother_AllArriveAtOnce()
    {
        // Each one gives the XP of the next level, and the catalog has them the other way round.
        Achievement Level(int level) => Of(AchievementCriteria.LevelReached, level,
            xp: ProgressionLogic.XpForLevel(level + 1) - ProgressionLogic.XpForLevel(level), coins: 1);
        var user = new User();

        var reward = Grant(user, ProgressionLogic.XpForLevel(2), coins: 0, Level(6), Level(5), Level(4), Level(3), Level(2));

        Assert.Equal([2, 3, 4, 5, 6], reward.Unlocked.Select(a => a.Threshold));
        Assert.Equal((7, 6 * CoinsPerLevel), (user.Level, reward.LevelUpCoins));
        Assert.Equal(6 * CoinsPerLevel + 5, user.Coins);
    }

    [Fact]
    public void TheCoinsOfALevel_CountForTheAchievementOfCoins()
    {
        var reward = Grant(new User(), ProgressionLogic.XpForLevel(2), coins: 0,
            Of(AchievementCriteria.CoinsEarned, CoinsPerLevel), Of(AchievementCriteria.CoinsEarned, CoinsPerLevel + 1));

        Assert.Equal(CoinsPerLevel, Assert.Single(reward.Unlocked).Threshold);
    }

    [Fact]
    public void Mastery_CountsTheAnswersOfItsOwnCategory()
    {
        var reward = RewardRules.Grant(new User { TotalCorrect = 199 }, 0, 0, CoinsPerLevel,
            [Of(AchievementCriteria.CategoryCorrect, 100, categoryId: 1), Of(AchievementCriteria.CategoryCorrect, 100, categoryId: 2),
             Of(AchievementCriteria.CategoryCorrect, 100, categoryId: 3), Of(AchievementCriteria.CategoryCorrect, 100)],
            new Dictionary<int, int> { [1] = 99, [2] = 100 });

        Assert.Equal(2, Assert.Single(reward.Unlocked).CategoryId);
    }
}

/// <summary>What a player is paid does not depend on where the XP came from, and achievements arrive in the game that earns them.</summary>
public class RewardTests : IClassFixture<ApiFactory>
{
    private const int LevelUpCoins = 20; // Game:LevelUpCoins

    private readonly ApiFactory _factory;

    public RewardTests(ApiFactory factory) => _factory = factory;

    private async Task<(HttpClient Client, long UserId)> GuestAsync()
    {
        var client = _factory.CreateClient();
        var auth = await client.NewGuestAsync();
        return (client, auth.Profile.Id);
    }

    /// <summary>One XP short of level 3, which no achievement rewards.</summary>
    private async Task<ProfileDto> AlmostAtLevel3Async(HttpClient client, long userId)
    {
        await _factory.EditUserAsync(userId, s => s
            .SetProperty(u => u.Xp, ProgressionLogic.XpForLevel(3) - 1)
            .SetProperty(u => u.Level, 2));
        return await client.MeAsync();
    }

    private static void AssertReachedLevel3(ProfileDto before, ProfileDto after, int otherCoins)
    {
        Assert.Equal(3, after.Level);
        Assert.Equal(before.Coins + otherCoins + LevelUpCoins, after.Coins);
    }

    // ----------------------------------------------- B13: level-up coins from every source

    [Fact]
    public async Task LevelUp_WithATrainingGame_PaysItsCoins()
    {
        var (client, userId) = await GuestAsync();
        var before = await AlmostAtLevel3Async(client, userId);

        var result = await (await client.TrainAsync("math_sprint", 25)).ReadAs<MinigameResultDto>(); // 50 XP, 5 coins

        AssertReachedLevel3(before, result.Profile, otherCoins: 5);
        Assert.Equal(5 + LevelUpCoins, result.CoinsEarned);
    }

    [Fact]
    public async Task LevelUp_WithAFocusSession_PaysItsCoins()
    {
        var (client, userId) = await GuestAsync();
        var before = await AlmostAtLevel3Async(client, userId);

        var result = await (await client.FocusAsync()).ReadAs<FocusResultDto>();

        AssertReachedLevel3(before, result.Profile, otherCoins: 0);
    }

    [Fact]
    public async Task LevelUp_WithAQuest_PaysItsCoins_BesidesTheChest()
    {
        var (client, userId) = await GuestAsync();
        var quest = (await client.CompleteQuestsAsync(_factory))[0];
        var before = await AlmostAtLevel3Async(client, userId);

        var claim = await (await client.ClaimAsync(quest)).ReadAs<QuestClaimResponse>();

        AssertReachedLevel3(before, claim.Profile, otherCoins: quest.CoinReward);
        Assert.Equal(quest.CoinReward, claim.CoinsGranted); // what the chest had inside
    }

    [Fact]
    public async Task LevelUp_WithTheXpOfAnAchievement_PaysItsCoins()
    {
        var (client, userId) = await GuestAsync();
        var before = await AlmostAtLevel3Async(client, userId);

        // Every answer blank: the game gives no XP and the level comes from "first game" (50 XP, 10 coins).
        var result = await client.PlayAsync(_factory, correct: 0);

        var achievement = Assert.Single(result.UnlockedAchievements);
        Assert.Equal(("primera_partida", 0), (achievement.Code, result.XpEarned));
        AssertReachedLevel3(before, result.Profile, otherCoins: 2 + achievement.CoinReward);
        Assert.Equal(2 + LevelUpCoins, result.CoinsEarned);
        Assert.True(result.LevelUp);
    }

    [Fact]
    public async Task LevelUp_WithADuelBonus_PaysItsCoins()
    {
        var (winner, winnerId) = await GuestAsync();
        var created = await (await winner.PostJson("/api/v1/duels", new DuelCreateRequest(false))).ReadAs<DuelStartResponse>();
        await (await winner.SubmitGameAsync(created.SessionId, await _factory.AnswersAsync(created.Questions, 7))).ReadAs<GameResultDto>();
        var before = await AlmostAtLevel3Async(winner, winnerId);
        var (rival, _) = await GuestAsync();
        var joined = await (await rival.PostJson("/api/v1/duels/join", new DuelJoinRequest(created.Duel.Code))).ReadAs<DuelStartResponse>();

        await (await rival.SubmitGameAsync(joined.SessionId, new SubmitGameRequest([]))).ReadAs<GameResultDto>();

        var after = await winner.MeAsync();
        Assert.Equal(before.Xp + DuelService.WinnerBonusXp, after.Xp);
        AssertReachedLevel3(before, after, otherCoins: 0);
    }

    [Fact]
    public async Task TwoDuelsWonAtOnce_PayTwoBonuses_AndTheAchievementOfTheLevelOnce()
    {
        var (winner, winnerId) = await GuestAsync();
        for (var i = 0; i < 2; i++)
        {
            var created = await (await winner.PostJson("/api/v1/duels", new DuelCreateRequest(false))).ReadAs<DuelStartResponse>();
            await (await winner.SubmitGameAsync(created.SessionId, await _factory.AnswersAsync(created.Questions, 1))).ReadAs<GameResultDto>();
            var (rival, _) = await GuestAsync();
            await (await rival.PostJson("/api/v1/duels/join", new DuelJoinRequest(created.Duel.Code))).ReadAs<DuelStartResponse>();
        }
        await _factory.EditUserAsync(winnerId, s => s
            .SetProperty(u => u.Xp, ProgressionLogic.XpForLevel(5) - 1)
            .SetProperty(u => u.Level, 4));
        var before = await winner.MeAsync();
        _factory.Clock.Advance(TimeSpan.FromMinutes(61)); // the rivals never play: listing the duels closes both

        Assert.Equal(HttpStatusCode.OK, (await winner.GetAsync("/api/v1/duels/mine")).StatusCode);

        var achievement = await _factory.WithDbAsync(db => db.Achievements.AsNoTracking().SingleAsync(a => a.Code == "nivel_aprendiz"));
        var after = await winner.MeAsync();
        Assert.Equal((5, before.Xp + 2 * DuelService.WinnerBonusXp + achievement.XpReward), (after.Level, after.Xp));
        Assert.Equal(before.Coins + LevelUpCoins + achievement.CoinReward, after.Coins);
    }

    // ---------------------------------------------------------- B12: mastery achievements

    [Fact]
    public async Task MasteryAchievement_ArrivesInTheGameThatCompletesIt()
    {
        var (client, userId) = await GuestAsync();
        var category = await _factory.WithDbAsync(db => db.Categories.AsNoTracking().SingleAsync(c => c.Slug == "logica"));
        await _factory.WithDbAsync(async db =>
        {
            db.UserCategoryStats.Add(new UserCategoryStat { UserId = userId, CategoryId = category.Id, Answered = 120, Correct = 99 });
            return await db.SaveChangesAsync();
        });

        var result = await client.PlayAsync(_factory, correct: 1, GameMode.Category, category.Id);

        Assert.Contains(result.UnlockedAchievements, a => a.Code == "maestro_logica");
    }
}
