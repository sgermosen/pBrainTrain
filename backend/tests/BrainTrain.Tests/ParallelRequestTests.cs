using System.Net;
using System.Net.Http.Json;
using BrainTrain.Api;
using BrainTrain.Api.Services;
using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrainTrain.Tests;

/// <summary>
/// Requests of one player at the same time (a double tap, two devices, a purchase while a game ends).
/// The gate makes all of them read the same row before any of them writes, so without a version on
/// that row the last one to write erases the others.
/// </summary>
public class ParallelRequestTests : IClassFixture<ApiFactory>
{
    private const string Coins300 = "braintrain.coins.pack300";

    /// <summary>A request can lose one round to each of the others, so five always fit in the five tries of the API.</summary>
    private const int Rivals = 5;

    private readonly ApiFactory _factory;

    public ParallelRequestTests(ApiFactory factory) => _factory = factory;

    private async Task<HttpResponseMessage[]> RaceAsync(params Func<Task<HttpResponseMessage>>[] requests)
    {
        _factory.Probe.SaveRace.Arm(requests.Length);
        return await Task.WhenAll(requests.Select(r => Task.Run(r)));
    }

    private Task<HttpResponseMessage[]> RaceAsync(int times, Func<Task<HttpResponseMessage>> request) =>
        RaceAsync(Enumerable.Repeat(request, times).ToArray());

    private static async Task AssertRejectedAsync(IEnumerable<HttpResponseMessage> responses, HttpStatusCode status, string code)
    {
        foreach (var response in responses)
        {
            Assert.Equal(status, response.StatusCode);
            Assert.Equal(code, (await response.ReadProblemAsync()).Title);
        }
    }

    private static List<HttpResponseMessage> Rejected(IEnumerable<HttpResponseMessage> responses) =>
        responses.Where(r => r.StatusCode != HttpStatusCode.OK).ToList();

    private async Task<(HttpClient Client, long UserId)> GuestAsync()
    {
        var client = _factory.CreateClient();
        var auth = await client.NewGuestAsync();
        return (client, auth.Profile.Id);
    }

    // ------------------------------------------------------------------ lives

    [Fact]
    public async Task StartsWithOneLifeLeft_OpenOneGame()
    {
        var (client, userId) = await GuestAsync();
        for (var i = 0; i < 4; i++)
            await (await client.StartGameAsync()).ReadAs<StartGameResponse>();

        var starts = await RaceAsync(Rivals, () => client.StartGameAsync());

        Assert.Equal(1, starts.Count(r => r.StatusCode == HttpStatusCode.OK));
        await AssertRejectedAsync(Rejected(starts), HttpStatusCode.Conflict, "no_lives");
        Assert.Equal(0, (await client.MeAsync()).Lives.Current);
        Assert.Equal(5, await _factory.WithDbAsync(db => db.GameSessions.CountAsync(s => s.UserId == userId)));
    }

    [Fact]
    public async Task DuelsWithOneLifeLeft_OpenOneDuel()
    {
        var (client, userId) = await GuestAsync();
        for (var i = 0; i < 4; i++)
            await (await client.StartGameAsync()).ReadAs<StartGameResponse>();

        var duels = await RaceAsync(3, () => client.PostJson("/api/v1/duels", new DuelCreateRequest(false)));

        Assert.Equal(1, duels.Count(r => r.StatusCode == HttpStatusCode.OK));
        await AssertRejectedAsync(Rejected(duels), HttpStatusCode.Conflict, "no_lives");
        Assert.Equal(1, await _factory.WithDbAsync(db => db.Duels.CountAsync(d => d.ChallengerUserId == userId)));
    }

    [Fact]
    public async Task AdRewardsForOneMissingLife_GiveOneLife()
    {
        var (client, userId) = await GuestAsync();
        await (await client.StartGameAsync()).ReadAs<StartGameResponse>();

        var rewards = await RaceAsync(3, () => client.PostJson("/api/v1/ads/reward-life", new { }));

        Assert.Equal(1, rewards.Count(r => r.StatusCode == HttpStatusCode.OK));
        await AssertRejectedAsync(Rejected(rewards), HttpStatusCode.Conflict, "lives_full");
        Assert.Equal(1, (await _factory.UserRowAsync(userId)).AdRewardsToday);
    }

    // ------------------------------------------------------------------ coins

    [Fact]
    public async Task RefillAndAvatar_AreBothPaid()
    {
        var (client, _) = await GuestAsync();
        await (await client.BuyAsync(Coins300)).ReadAs<PurchaseResponse>();
        await (await client.StartGameAsync()).ReadAs<StartGameResponse>();

        var responses = await RaceAsync(
            () => client.PostJson("/api/v1/store/refill-with-coins", new { }),
            () => client.PostJson("/api/v1/avatars/buy", new AvatarBuyRequest("unicorn")));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var me = await client.MeAsync();
        Assert.Equal(300 - 100 - 150, me.Coins);
        Assert.Equal(5, me.Lives.Current);
        Assert.Equal("unicorn", me.AvatarCode);
    }

    [Fact]
    public async Task TwoAvatarsWithCoinsForOne_SellOne()
    {
        var (client, userId) = await GuestAsync();
        await (await client.BuyAsync(Coins300)).ReadAs<PurchaseResponse>();

        var responses = await RaceAsync(
            () => client.PostJson("/api/v1/avatars/buy", new AvatarBuyRequest("wolf")),
            () => client.PostJson("/api/v1/avatars/buy", new AvatarBuyRequest("octopus")));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        await AssertRejectedAsync(Rejected(responses), HttpStatusCode.PaymentRequired, "not_enough_coins");
        var row = await _factory.UserRowAsync(userId);
        Assert.Equal(300 - 200, row.Coins);
        Assert.Single(row.OwnedAvatarsCsv.Split(','));
    }

    [Fact]
    public async Task TrainingAndFocus_KeepTheirDailyCaps()
    {
        var (client, userId) = await GuestAsync();

        var training = await RaceAsync(Rivals, () => client.TrainAsync("math_sprint", 30)); // 60 XP each, 300 a day
        var focus = await RaceAsync(Rivals, () => client.FocusAsync()); // 10 XP each, 30 a day

        var trained = await Task.WhenAll(training.Select(r => r.ReadAs<MinigameResultDto>()));
        var focused = await Task.WhenAll(focus.Select(r => r.ReadAs<FocusResultDto>()));
        Assert.Equal(300, trained.Sum(r => r.XpEarned));
        Assert.Equal(30, focused.Sum(r => r.XpEarned));
        var row = await _factory.UserRowAsync(userId);
        Assert.Equal((330, 300, 30, 5), (row.Xp, row.MinigameXpToday, row.FocusXpToday, row.MinigamesToday));
    }

    // -------------------------------------------------------------- purchases

    [Fact]
    public async Task DifferentPurchases_AreAllCredited()
    {
        var (client, userId) = await GuestAsync();

        var responses = await RaceAsync(Rivals, () => client.BuyAsync(Coins300));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(300 * Rivals, (await client.MeAsync()).Coins);
        Assert.Equal(Rivals, await _factory.WithDbAsync(db => db.PurchaseReceipts.CountAsync(r => r.UserId == userId)));
    }

    [Fact]
    public async Task TheSamePurchase_IsCreditedOnce_AndTheOthersAreDuplicates()
    {
        var (client, userId) = await GuestAsync();
        var transaction = PlayerActions.NewTransactionId();

        var responses = await RaceAsync(Rivals, () => client.BuyAsync(Coins300, transaction));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        await AssertRejectedAsync(Rejected(responses), HttpStatusCode.Conflict, "duplicate_receipt");
        Assert.Equal(300, (await client.MeAsync()).Coins);
        Assert.Equal(1, await _factory.WithDbAsync(db => db.PurchaseReceipts.CountAsync(r => r.UserId == userId)));
    }

    [Fact]
    public async Task CoinsBoughtWhileAGameEnds_Survive_AndSoDoesTheGame()
    {
        var (client, _) = await GuestAsync();
        var game = await (await client.StartGameAsync()).ReadAs<StartGameResponse>();
        var answers = await _factory.AnswersAsync(game.Questions, correct: 7);

        var responses = await RaceAsync(
            () => client.SubmitGameAsync(game.SessionId, answers),
            () => client.BuyAsync(Coins300));

        var result = await responses[0].ReadAs<GameResultDto>();
        Assert.Equal(300, (await responses[1].ReadAs<PurchaseResponse>()).CoinsGranted);
        var me = await client.MeAsync();
        Assert.Equal(300 + result.CoinsEarned + result.UnlockedAchievements.Sum(a => a.CoinReward), me.Coins);
        Assert.Equal(result.XpEarned + result.UnlockedAchievements.Sum(a => a.XpReward), me.Xp);
        Assert.Equal(1, me.Totals.Sessions);
    }

    [Fact]
    public async Task PurchaseRefundRefillTrainingAndQuestAtOnce_AllCount()
    {
        var (client, userId) = await GuestAsync();
        var quest = (await client.CompleteQuestsAsync(_factory))[0];
        var refunded = PlayerActions.NewTransactionId();
        await (await client.BuyAsync(Coins300, refunded)).ReadAs<PurchaseResponse>();
        await FarFromTheNextLevelAsync(userId);
        await _factory.EditUserAsync(userId, s => s.SetProperty(u => u.Coins, 1000)); // enough for any order of the five
        var before = await client.MeAsync();
        Assert.True(before.Lives.Current < before.Lives.Max);

        var responses = await RaceAsync(
            () => client.BuyAsync(Coins300),
            async () =>
            {
                using var scope = _factory.Services.CreateScope();
                var outcome = await scope.ServiceProvider.GetRequiredService<StoreService>()
                    .RevokeAsync(StorePlatform.Test, refunded, productId: null, recordIfUnknown: false, default);
                Assert.Equal(RevokeOutcome.Revoked, outcome);
                return new HttpResponseMessage(HttpStatusCode.OK);
            },
            () => client.PostJson("/api/v1/store/refill-with-coins", new { }),
            () => client.TrainAsync("math_sprint", 25), // 50 XP and 5 coins
            () => client.ClaimAsync(quest));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var after = await client.MeAsync();
        Assert.Equal(before.Coins + 300 - 300 - 100 + 5 + quest.CoinReward, after.Coins);
        Assert.Equal(before.Xp + 50 + quest.XpReward, after.Xp);
        Assert.Equal(after.Lives.Max, after.Lives.Current);
    }

    // ----------------------------------------------------------------- quests

    /// <summary>Level 3 with no XP into it: a few quests neither raise the level nor complete an achievement, which would add coins.</summary>
    private Task FarFromTheNextLevelAsync(long userId) =>
        _factory.EditUserAsync(userId, s => s.SetProperty(u => u.Xp, 300).SetProperty(u => u.Level, 3));

    [Fact]
    public async Task TheSameQuest_PaysOnce()
    {
        var (client, userId) = await GuestAsync();
        var quest = (await client.CompleteQuestsAsync(_factory))[0];
        await FarFromTheNextLevelAsync(userId);
        var before = await client.MeAsync();

        var claims = await RaceAsync(Rivals, () => client.ClaimAsync(quest));

        Assert.Equal(1, claims.Count(r => r.StatusCode == HttpStatusCode.OK));
        await AssertRejectedAsync(Rejected(claims), HttpStatusCode.Conflict, "already_claimed");
        var after = await client.MeAsync();
        Assert.Equal((before.Coins + quest.CoinReward, before.Xp + quest.XpReward), (after.Coins, after.Xp));
    }

    [Fact]
    public async Task TheThreeQuestsAtOnce_AreAllPaidAndMarked()
    {
        var (client, userId) = await GuestAsync();
        var quests = await client.CompleteQuestsAsync(_factory);
        await FarFromTheNextLevelAsync(userId);
        var before = await client.MeAsync();

        var claims = await RaceAsync(quests.Select<QuestDto, Func<Task<HttpResponseMessage>>>(q => () => client.ClaimAsync(q)).ToArray());

        Assert.All(claims, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var after = await client.MeAsync();
        Assert.Equal((before.Coins + quests.Sum(q => q.CoinReward), before.Xp + quests.Sum(q => q.XpReward)), (after.Coins, after.Xp));
        Assert.All(await client.QuestsAsync(), q => Assert.True(q.Claimed, q.Code));
    }

    // ------------------------------------------------------------------ games

    [Fact]
    public async Task TheSameGameSubmittedAtOnce_PaysOnce()
    {
        var (client, _) = await GuestAsync();
        var game = await (await client.StartGameAsync()).ReadAs<StartGameResponse>();
        var answers = await _factory.AnswersAsync(game.Questions, correct: 7);

        var submits = await RaceAsync(Rivals, () => client.SubmitGameAsync(game.SessionId, answers));

        var paid = Assert.Single(submits, r => r.StatusCode == HttpStatusCode.OK);
        await AssertRejectedAsync(Rejected(submits), HttpStatusCode.Conflict, "already_submitted");
        var result = await paid.ReadAs<GameResultDto>();
        var me = await client.MeAsync();
        Assert.Equal((result.Profile.Xp, result.Profile.Coins, 1), (me.Xp, me.Coins, me.Totals.Sessions));
    }

    /// <summary>
    /// The race the version alone does not catch: the second submit starts and ends between the first
    /// two reads of the first one. Whoever reads the game before the player sees it open and then a
    /// player already up to date, and pays again without any conflict.
    /// </summary>
    [Fact]
    public async Task ASubmitThatFitsBetweenTwoReadsOfAnother_DoesNotPayTwice()
    {
        var (client, _) = await GuestAsync();
        var game = await (await client.StartGameAsync()).ReadAs<StartGameResponse>();
        var answers = await _factory.AnswersAsync(game.Questions, correct: 7);
        HttpResponseMessage? inner = null;
        var reads = 0;
        _factory.Probe.OnReading = async _ =>
        {
            if (Interlocked.Increment(ref reads) == 2)
                inner = await client.SubmitGameAsync(game.SessionId, answers);
        };

        HttpResponseMessage outer;
        try
        {
            outer = await client.SubmitGameAsync(game.SessionId, answers);
        }
        finally
        {
            _factory.Probe.OnReading = null;
        }

        var paid = await inner!.ReadAs<GameResultDto>();
        await AssertRejectedAsync([outer], HttpStatusCode.Conflict, "already_submitted");
        var me = await client.MeAsync();
        Assert.Equal((paid.Profile.Xp, 1), (me.Xp, me.Totals.Sessions));
    }

    [Fact]
    public async Task DuelBonus_ReachesAWinnerWhoIsPlayingSomethingElse()
    {
        var (winner, _) = await GuestAsync();
        var created = await (await winner.PostJson("/api/v1/duels", new DuelCreateRequest(false))).ReadAs<DuelStartResponse>();
        await (await winner.SubmitGameAsync(created.SessionId, await _factory.AnswersAsync(created.Questions, 7))).ReadAs<GameResultDto>();
        var (rival, _) = await GuestAsync();
        var joined = await (await rival.PostJson("/api/v1/duels/join", new DuelJoinRequest(created.Duel.Code))).ReadAs<DuelStartResponse>();
        var rivalAnswers = await _factory.AnswersAsync(joined.Questions, 2);
        var game = await (await winner.StartGameAsync()).ReadAs<StartGameResponse>();
        var answers = await _factory.AnswersAsync(game.Questions, 5);
        var before = await winner.MeAsync();

        var responses = await RaceAsync(
            () => winner.SubmitGameAsync(game.SessionId, answers),
            () => rival.SubmitGameAsync(joined.SessionId, rivalAnswers));

        var result = await responses[0].ReadAs<GameResultDto>();
        await responses[1].ReadAs<GameResultDto>();
        Assert.Equal(before.Xp + result.XpEarned + result.UnlockedAchievements.Sum(a => a.XpReward) + DuelService.WinnerBonusXp,
            (await winner.MeAsync()).Xp);
    }

    [Fact]
    public async Task TwoRivalsForOneDuel_OneGetsIn_AndTheOtherKeepsTheirLife()
    {
        var (challenger, _) = await GuestAsync();
        var created = await (await challenger.PostJson("/api/v1/duels", new DuelCreateRequest(false))).ReadAs<DuelStartResponse>();
        var (first, _) = await GuestAsync();
        var (second, _) = await GuestAsync();

        var joins = await RaceAsync(
            () => first.PostJson("/api/v1/duels/join", new DuelJoinRequest(created.Duel.Code)),
            () => second.PostJson("/api/v1/duels/join", new DuelJoinRequest(created.Duel.Code)));

        Assert.Equal(1, joins.Count(r => r.StatusCode == HttpStatusCode.OK));
        await AssertRejectedAsync(Rejected(joins), HttpStatusCode.Conflict, "duel_taken");
        var lives = new[] { (await first.MeAsync()).Lives.Current, (await second.MeAsync()).Lives.Current };
        Assert.Equal(new[] { 4, 5 }, lives.Order());
    }

    // ---------------------------------------------------------- profile, packs

    [Fact]
    public async Task ReviewPacksAskedAtOnce_KeepTheLimitOfOne()
    {
        var (client, _) = await GuestAsync();
        await client.PlayAsync(_factory, correct: 3);

        var packs = await RaceAsync(3, () => client.GetAsync("/api/v1/practice/pack"));

        Assert.Equal(1, packs.Count(r => r.StatusCode == HttpStatusCode.OK));
        await AssertRejectedAsync(Rejected(packs), HttpStatusCode.TooManyRequests, "practice_rate_limited");
    }

    [Fact]
    public async Task RenameWhileAGameEnds_BothStay()
    {
        var (client, _) = await GuestAsync();
        var game = await (await client.StartGameAsync()).ReadAs<StartGameResponse>();

        var responses = await RaceAsync(
            () => client.SubmitGameAsync(game.SessionId, new SubmitGameRequest([])),
            () => client.PatchAsync("/api/v1/me", JsonContent.Create(new UpdateProfileRequest("Nombre Nuevo", null), options: TestClientExtensions.Json)));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var me = await client.MeAsync();
        Assert.Equal(("Nombre Nuevo", 1), (me.DisplayName, me.Totals.Sessions));
    }

    // ------------------------------------------------------------------ limits

    [Fact]
    public async Task AConflictThatNeverEnds_AnswersARetryable409()
    {
        var (client, _) = await GuestAsync();
        var tries = 0;
        _factory.Probe.OnSaving = _ =>
        {
            tries++;
            throw new DbUpdateConcurrencyException("Somebody else always writes first (simulated).");
        };

        HttpResponseMessage response;
        try
        {
            response = await client.StartGameAsync();
        }
        finally
        {
            _factory.Probe.OnSaving = null;
        }

        await AssertRejectedAsync([response], HttpStatusCode.Conflict, "try_again");
        Assert.NotNull(response.Headers.RetryAfter);
        Assert.Equal(5, tries);
        Assert.Equal(5, (await client.MeAsync()).Lives.Current); // nothing was charged
    }

    // ------------------------------------------------------- unique keys: new accounts

    [Fact]
    public async Task FirstOpeningsOfOneDevice_AreOneGuest()
    {
        var device = $"device-{Guid.NewGuid():N}";

        var responses = await RaceAsync(Rivals, () =>
            _factory.CreateClient().PostJson("/api/v1/auth/guest", new GuestRequest(device, "Invitada")));

        var accounts = await Task.WhenAll(responses.Select(r => r.ReadAs<AuthResponse>()));
        Assert.Single(accounts.Select(a => a.Profile.Id).Distinct());
        Assert.Equal(1, await _factory.WithDbAsync(db => db.Users.CountAsync(u => u.DeviceId == device)));
    }

    [Fact]
    public async Task RegistrationsWithOneEmail_AreOneAccount()
    {
        var email = $"{Guid.NewGuid():N}@example.com";

        var responses = await RaceAsync(Rivals, () =>
            _factory.CreateClient().PostJson("/api/v1/auth/register", new RegisterRequest(email, "una-clave-larga", "Registrada")));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        await AssertRejectedAsync(Rejected(responses), HttpStatusCode.Conflict, "email_taken");
        Assert.Equal(1, await _factory.WithDbAsync(db => db.Users.CountAsync(u => u.Email == email)));
    }
}
