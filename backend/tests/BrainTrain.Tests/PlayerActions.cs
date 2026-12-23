using BrainTrain.Api;
using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.Extensions.DependencyInjection;

namespace BrainTrain.Tests;

/// <summary>What a player does, through the API, plus direct access to their row.</summary>
public static class PlayerActions
{
    public static async Task<ProfileDto> MeAsync(this HttpClient client) =>
        await (await client.GetAsync("/api/v1/me")).ReadAs<ProfileDto>();

    public static Task<HttpResponseMessage> StartGameAsync(
        this HttpClient client, GameMode mode = GameMode.Quick, int? categoryId = null) =>
        client.PostJson("/api/v1/game/start", new StartGameRequest(mode, categoryId));

    public static Task<HttpResponseMessage> SubmitGameAsync(this HttpClient client, Guid sessionId, SubmitGameRequest answers) =>
        client.PostJson($"/api/v1/game/{sessionId}/submit", answers);

    /// <summary>The first <paramref name="correct"/> questions right and the others blank.</summary>
    public static async Task<SubmitGameRequest> AnswersAsync(
        this ApiFactory factory, IReadOnlyList<QuestionDto> questions, int correct)
    {
        var ids = questions.Select(q => q.Id).ToArray();
        var right = await factory.WithDbAsync(db => db.Choices.AsNoTracking()
            .Where(c => ids.Contains(c.QuestionId) && c.IsCorrect)
            .ToDictionaryAsync(c => c.QuestionId, c => c.Id));
        return new SubmitGameRequest(questions
            .Select((q, i) => new SubmitAnswer(q.Id, i < correct ? right[q.Id] : null)).ToList());
    }

    /// <summary>Starts and submits a whole game.</summary>
    public static async Task<GameResultDto> PlayAsync(
        this HttpClient client, ApiFactory factory, int correct = 0, GameMode mode = GameMode.Quick, int? categoryId = null)
    {
        var game = await (await client.StartGameAsync(mode, categoryId)).ReadAs<StartGameResponse>();
        var answers = await factory.AnswersAsync(game.Questions, correct);
        return await (await client.SubmitGameAsync(game.SessionId, answers)).ReadAs<GameResultDto>();
    }

    public static async Task<DuelStartResponse> CreateDuelAsync(this HttpClient client, bool openToPublic = false) =>
        await (await client.PostJson("/api/v1/duels", new DuelCreateRequest(openToPublic))).ReadAs<DuelStartResponse>();

    /// <summary>Creates a duel and plays it. Only then does it have a code and can a rival join.</summary>
    public static async Task<DuelDto> PlayNewDuelAsync(this HttpClient client, ApiFactory factory, int correct = 0)
    {
        var start = await client.CreateDuelAsync();
        await client.PlayDuelAsync(factory, start, correct);
        return await client.DuelAsync(start.Duel.Id);
    }

    /// <summary>Submits this player's game of a duel.</summary>
    public static async Task<GameResultDto> PlayDuelAsync(
        this HttpClient client, ApiFactory factory, DuelStartResponse start, int correct = 0) =>
        await (await client.SubmitGameAsync(start.SessionId, await factory.AnswersAsync(start.Questions, correct))).ReadAs<GameResultDto>();

    public static Task<HttpResponseMessage> JoinDuelAsync(this HttpClient client, string? code) =>
        client.PostJson("/api/v1/duels/join", new DuelJoinRequest(code!));

    public static Task<HttpResponseMessage> RandomDuelAsync(this HttpClient client) =>
        client.PostJson("/api/v1/duels/random", new { });

    /// <summary>A duel as this player sees it in their list.</summary>
    public static async Task<DuelDto> DuelAsync(this HttpClient client, Guid duelId) =>
        (await (await client.GetAsync("/api/v1/duels/mine")).ReadAs<List<DuelDto>>()).Single(d => d.Id == duelId);

    public static Task<HttpResponseMessage> BuyAsync(this HttpClient client, string productId, string? transactionId = null) =>
        client.PostJson("/api/v1/store/purchase",
            new PurchaseRequest(StorePlatform.Test, productId, transactionId ?? NewTransactionId(), "TEST-OK"));

    public static string NewTransactionId() => $"tx-{Guid.NewGuid():N}";

    public static Task<HttpResponseMessage> TrainAsync(this HttpClient client, string game, int score) =>
        client.PostJson("/api/v1/minigames/submit", new MinigameSubmitRequest(game, score, 60_000));

    public static Task<HttpResponseMessage> FocusAsync(this HttpClient client) =>
        client.PostJson("/api/v1/focus/complete", new FocusCompleteRequest("calm", 300));

    public static async Task<List<QuestDto>> QuestsAsync(this HttpClient client) =>
        await (await client.GetAsync("/api/v1/quests")).ReadAs<List<QuestDto>>();

    public static Task<HttpResponseMessage> ClaimAsync(this HttpClient client, QuestDto quest) =>
        client.PostJson($"/api/v1/quests/{quest.Code}/claim", new { });

    /// <summary>Does everything the six possible quests ask for, so that today's three are complete whichever they are.</summary>
    public static async Task<List<QuestDto>> CompleteQuestsAsync(this HttpClient client, ApiFactory factory)
    {
        for (var i = 0; i < 3; i++)
            await client.PlayAsync(factory, correct: 7);
        await client.PlayAsync(factory, mode: GameMode.Daily);
        await (await client.TrainAsync("math_sprint", 5)).ReadAs<MinigameResultDto>();
        await (await client.TrainAsync("word_search", 3)).ReadAs<MinigameResultDto>();
        await (await client.FocusAsync()).ReadAs<FocusResultDto>();
        var quests = await client.QuestsAsync();
        Assert.All(quests, q => Assert.True(q.Completed, q.Code));
        return quests;
    }

    public static async Task<T> WithDbAsync<T>(this ApiFactory factory, Func<AppDbContext, Task<T>> work)
    {
        using var scope = factory.Services.CreateScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    public static Task<User> UserRowAsync(this ApiFactory factory, long userId) =>
        factory.WithDbAsync(db => db.Users.AsNoTracking().SingleAsync(u => u.Id == userId));

    /// <summary>Edits the player's row behind the API's back.</summary>
    public static Task EditUserAsync(this ApiFactory factory, long userId, Action<UpdateSettersBuilder<User>> set) =>
        factory.WithDbAsync(db => db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(set));
}
