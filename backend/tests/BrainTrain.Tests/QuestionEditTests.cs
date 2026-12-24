using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BrainTrain.Api;
using BrainTrain.Api.Services;
using BrainTrain.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrainTrain.Tests;

/// <summary>The pure rule: which stored option each edited one is. The right one has an asterisk.</summary>
public class QuestionEditRulesTests
{
    private static string? Match(string stored, string edited)
    {
        var choices = Options(stored).Select((o, i) => new Choice { Id = i + 1, Text = o.Text, IsCorrect = o.IsCorrect, SortOrder = i });
        var matches = QuestionEditRules.MatchChoices(choices.Reverse(), Options(edited)); // the database may give them in any order
        return matches is null ? null : string.Join(' ', matches.Select(c => c.Id));
    }

    private static List<AdminChoiceDto> Options(string list) =>
        list.Split('|').Select(o => new AdminChoiceDto(o.TrimEnd('*'), o.EndsWith('*'))).ToList();

    [Theory]
    [InlineData("París*|Roma|Lima", "París*|Roma|Lima", "1 2 3")]
    [InlineData("Paris*|Roma|Lima", "París*|Roma|Lima", "1 2 3")] // a typo in the right one
    [InlineData("Paris*|Rroma|Lma", "París*|Roma|Lima", "1 2 3")] // a typo in each one
    [InlineData("París*|Roma|Lima", "Lima|París*|Roma", "3 1 2")] // another order
    [InlineData("París*|Roma|Lma", "Lima|París*|Roma", "3 1 2")] // another order and a typo
    [InlineData("Lima*|Lima|Roma", "Lima*|Cali|Roma", "1 2 3")] // a repeated text
    public void CorrectedTextsAndAnotherOrder_AreTheSameOptions(string stored, string edited, string ids) =>
        Assert.Equal(ids, Match(stored, edited));

    [Theory]
    [InlineData("París*|Roma|Lima", "París|Roma*|Lima")] // the mark was moved
    [InlineData("París*|Roma|Lima", "Roma*|París|Lima")] // the texts were swapped under the mark
    [InlineData("París*|Roma|Lima", "Roma*|Cali|Lima")]
    [InlineData("París*|Roma", "París*|Roma|Lima")]
    [InlineData("París*|Roma|Lima", "París*|Roma")]
    public void AnotherRightOne_OrOneMoreOrLess_IsAnotherQuestion(string stored, string edited) =>
        Assert.Null(Match(stored, edited));
}

/// <summary>
/// What an edit in the admin panel does to the games that already have the question: they keep its id and are
/// graded by the ids of its options, so neither may change meaning.
/// </summary>
public class QuestionEditTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;
    private readonly HttpClient _admin;

    public QuestionEditTests(ApiFactory factory)
    {
        _factory = factory;
        _admin = factory.CreateClient();
        _admin.DefaultRequestHeaders.Add("X-Admin-Key", ApiFactory.AdminKey);
    }

    private async Task<HttpClient> GuestAsync()
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync();
        return client;
    }

    /// <summary>A game that is being played, and its right answers as it was served.</summary>
    private async Task<(HttpClient Client, StartGameResponse Game, SubmitGameRequest RightAnswers)> OpenGameAsync()
    {
        var client = await GuestAsync();
        var game = await (await client.StartGameAsync()).ReadAs<StartGameResponse>();
        return (client, game, await _factory.AnswersAsync(game.Questions, correct: 7));
    }

    private static async Task AssertAllRightAsync(HttpClient client, Guid sessionId, SubmitGameRequest rightAnswers)
    {
        var result = await (await client.SubmitGameAsync(sessionId, rightAnswers)).ReadAs<GameResultDto>();
        Assert.Equal((7, 7), (result.Correct, result.Total));
    }

    private Task<AdminQuestionRequest> StoredAsync(int id) => _factory.WithDbAsync(async db =>
    {
        var q = await db.Questions.AsNoTracking().Include(q => q.Choices).SingleAsync(q => q.Id == id);
        return new AdminQuestionRequest(q.CategoryId, q.Type, q.Difficulty, q.Text, q.Explanation, q.FunFact,
            q.Choices.OrderBy(c => c.SortOrder).Select(c => new AdminChoiceDto(c.Text, c.IsCorrect)).ToList(), q.ImagePath);
    });

    private Task<Question> RowAsync(int id) =>
        _factory.WithDbAsync(db => db.Questions.AsNoTracking().SingleAsync(q => q.Id == id));

    private Task<HttpResponseMessage> EditAsync(int id, AdminQuestionRequest edited) =>
        _admin.PutAsJsonAsync($"/api/admin/questions/{id}", edited, TestClientExtensions.Json);

    private async Task<AdminQuestionDto> CreateAsync(params string[] options) =>
        await (await _admin.PostJson("/api/admin/questions", new AdminQuestionRequest(
                CategoryId: 1, QuestionType.MultipleChoice, Difficulty: 2, Text: $"¿Cuál sigue? {Guid.NewGuid():N}",
                Explanation: "Cada número es el doble del anterior.", FunFact: null,
                Choices: options.Select((text, i) => new AdminChoiceDto(text, i == 0)).ToList())))
            .ReadAs<AdminQuestionDto>();

    private async Task SwitchOffAsync(int id) =>
        Assert.Equal(HttpStatusCode.NoContent, (await _admin.DeleteAsync($"/api/admin/questions/{id}")).StatusCode);

    /// <summary>The same options, with the mark of the right one moved to another.</summary>
    private static AdminQuestionRequest WithAnotherRightOption(AdminQuestionRequest question)
    {
        var right = question.Choices.FindIndex(c => c.IsCorrect);
        var other = (right + 1) % question.Choices.Count;
        return question with { Choices = question.Choices.Select((c, i) => c with { IsCorrect = i == other }).ToList() };
    }

    private static async Task AssertReplacedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("question_replaced", (await response.ReadProblemAsync()).Title);
    }

    // ------------------------------------------------------------------ games in progress

    [Fact]
    public async Task TyposFixedWhileAGameIsPlayed_KeepItsRightAnswersRight()
    {
        var (client, game, rightAnswers) = await OpenGameAsync();
        foreach (var question in game.Questions)
        {
            var stored = await StoredAsync(question.Id);
            var edited = await (await EditAsync(question.Id, stored with
            {
                Text = "Revisada: " + stored.Text,
                Choices = stored.Choices.Select(c => c with { Text = c.Text + "." }).ToList()
            })).ReadAs<AdminQuestionDto>();

            Assert.Equal((question.Id, "Revisada: " + stored.Text), (edited.Id, edited.Text));
            Assert.Equal(stored.Choices.Select(c => (c.Text + ".", c.IsCorrect)), edited.Choices.Select(c => (c.Text, c.IsCorrect)));
        }

        await AssertAllRightAsync(client, game.SessionId, rightAnswers);
    }

    [Fact]
    public async Task AnotherRightOption_IsAnotherQuestion_AndTheOpenGameIsGradedAsItWasServed()
    {
        var (client, game, rightAnswers) = await OpenGameAsync();
        var id = game.Questions[0].Id;
        var edited = WithAnotherRightOption(await StoredAsync(id));

        var replacement = await (await EditAsync(id, edited)).ReadAs<AdminQuestionDto>();

        Assert.NotEqual(id, replacement.Id);
        Assert.True(replacement.IsActive);
        Assert.Equal(edited.Choices, replacement.Choices);
        var old = await RowAsync(id);
        Assert.Equal((false, replacement.Id), (old.IsActive, old.ReplacedById));
        await AssertAllRightAsync(client, game.SessionId, rightAnswers);
    }

    [Fact]
    public async Task AQuestionSwitchedOffWhileItIsPlayed_StillCounts()
    {
        var (client, game, rightAnswers) = await OpenGameAsync();

        await SwitchOffAsync(game.Questions[0].Id);

        await AssertAllRightAsync(client, game.SessionId, rightAnswers);
    }

    [Fact]
    public async Task TheDailyChallengeOfToday_OpensAgain_WithAQuestionThatWasSwitchedOff()
    {
        var client = await GuestAsync();
        var first = await (await client.StartGameAsync(GameMode.Daily)).ReadAs<StartGameResponse>();

        await SwitchOffAsync(first.Questions[0].Id);

        var again = await (await client.StartGameAsync(GameMode.Daily)).ReadAs<StartGameResponse>();
        Assert.Equal(first.SessionId, again.SessionId);
        Assert.Equal(first.Questions.Select(q => q.Id), again.Questions.Select(q => q.Id));
    }

    [Fact]
    public async Task TheRivalOfADuel_PlaysTheQuestionsOfTheChallenger_WhateverHappenedToThem()
    {
        var challenger = await GuestAsync();
        var created = await challenger.CreateDuelAsync();
        var rightAnswers = await _factory.AnswersAsync(created.Questions, correct: 7);
        await challenger.PlayDuelAsync(_factory, created);
        var code = (await challenger.DuelAsync(created.Duel.Id)).Code;

        await (await EditAsync(created.Questions[0].Id, WithAnotherRightOption(await StoredAsync(created.Questions[0].Id)))).ReadAs<AdminQuestionDto>();
        await SwitchOffAsync(created.Questions[1].Id);

        var rival = await GuestAsync();
        var joined = await (await rival.JoinDuelAsync(code)).ReadAs<DuelStartResponse>();
        Assert.Equal(JsonSerializer.Serialize(created.Questions), JsonSerializer.Serialize(joined.Questions));
        await AssertAllRightAsync(rival, joined.SessionId, rightAnswers);
    }

    // ------------------------------------------------------------------ what is served from now on

    [Fact]
    public async Task TheReview_LeavesOutWhatWasReplacedOrSwitchedOff()
    {
        var (client, game, rightAnswers) = await OpenGameAsync();
        await AssertAllRightAsync(client, game.SessionId, rightAnswers);
        var ids = game.Questions.Select(q => q.Id).ToArray();

        await (await EditAsync(ids[0], WithAnotherRightOption(await StoredAsync(ids[0])))).ReadAs<AdminQuestionDto>();
        await SwitchOffAsync(ids[1]);

        var pack = await (await client.GetAsync("/api/v1/practice/pack?count=80")).ReadAs<PracticePackDto>();
        Assert.Equal(ids[2..].Order(), pack.Questions.Select(q => q.Id).Order());
        Assert.Equal(5, pack.AvailableCount);
    }

    [Fact]
    public async Task QuestionsOfASwitchedOffCategory_AreNotServed()
    {
        using var factory = new ApiFactory(); // the category is off for every game of this server
        var categoryId = await factory.WithDbAsync(db => db.Categories.Select(c => c.Id).FirstAsync());
        await factory.WithDbAsync(db => db.Categories.Where(c => c.Id == categoryId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.IsActive, false)));

        var snapshot = await factory.Services.GetRequiredService<QuestionCatalog>().GetAsync();
        Assert.NotEmpty(snapshot.AllQuestionIds);
        Assert.DoesNotContain(snapshot.AllQuestionIds, id => snapshot.QuestionsById[id].CategoryId == categoryId);

        var client = factory.CreateClient();
        await client.NewGuestAsync();
        var start = await client.StartGameAsync(GameMode.Category, categoryId);
        Assert.Equal((HttpStatusCode.BadRequest, "bad_category"), (start.StatusCode, (await start.ReadProblemAsync()).Title));
        Assert.Equal(5, (await client.MeAsync()).Lives.Current);
    }

    [Fact]
    public async Task AQuestionSwitchedOffWhileTheCatalogueLoads_IsNotServed()
    {
        var question = await CreateAsync("2", "4");
        var catalog = _factory.Services.GetRequiredService<QuestionCatalog>();
        catalog.Invalidate();
        TaskCompletionSource read = new(), edited = new();
        _factory.Probe.OnRead = async sql =>
        {
            if (sql.Contains("FROM \"Questions\"", StringComparison.Ordinal) && sql.Contains("\"Choices\"", StringComparison.Ordinal)
                && read.TrySetResult()) // only the first time: the catalogue may have to load again
                await edited.Task;
        };
        CatalogSnapshot loaded;
        try
        {
            var loading = catalog.GetAsync().AsTask();
            await read.Task;
            await SwitchOffAsync(question.Id);
            edited.SetResult();
            loaded = await loading;
        }
        finally
        {
            _factory.Probe.OnRead = null;
            edited.TrySetResult();
        }

        Assert.DoesNotContain(question.Id, loaded.AllQuestionIds);
        Assert.DoesNotContain(question.Id, (await catalog.GetAsync()).AllQuestionIds);
    }

    // ------------------------------------------------------------------ the replaced question

    [Theory]
    [InlineData("2", "4", "8", "16")] // one more
    [InlineData("2", "4")] // one less
    public async Task AnOptionAddedOrRemoved_IsAnotherQuestion(params string[] options)
    {
        var question = await CreateAsync("2", "4", "8");
        var edited = (await StoredAsync(question.Id)) with
        {
            Choices = options.Select((text, i) => new AdminChoiceDto(text, i == 0)).ToList()
        };

        var replacement = await (await EditAsync(question.Id, edited)).ReadAs<AdminQuestionDto>();

        Assert.NotEqual(question.Id, replacement.Id);
        Assert.Equal(options, replacement.Choices.Select(c => c.Text));
        Assert.Equal(["2", "4", "8"], (await StoredAsync(question.Id)).Choices.Select(c => c.Text));
    }

    [Fact]
    public async Task AReplacedQuestion_IsNeitherEditedNorSwitchedOnAgain()
    {
        var question = await CreateAsync("2", "4");
        var stored = await StoredAsync(question.Id);
        await (await EditAsync(question.Id, WithAnotherRightOption(stored))).ReadAs<AdminQuestionDto>();

        await AssertReplacedAsync(await EditAsync(question.Id, stored with { Explanation = "Otra explicación." }));
        await AssertReplacedAsync(await _admin.PostAsync($"/api/admin/questions/{question.Id}/activate", null));

        var row = await RowAsync(question.Id);
        Assert.Equal((false, stored.Explanation), (row.IsActive, row.Explanation));
        var listed = await (await _admin.GetAsync($"/api/admin/questions?page=0&search={Uri.EscapeDataString(stored.Text)}"))
            .ReadAs<List<AdminQuestionDto>>();
        Assert.Equal([(listed[0].Id, true, null), (question.Id, false, (int?)listed[0].Id)],
            listed.Select(q => (q.Id, q.IsActive, q.ReplacedById)));
    }

    [Fact]
    public async Task TheReplacementOfASwitchedOffQuestion_IsOffToo()
    {
        var question = await CreateAsync("2", "4");
        await SwitchOffAsync(question.Id);

        var replacement = await (await EditAsync(question.Id, WithAnotherRightOption(await StoredAsync(question.Id)))).ReadAs<AdminQuestionDto>();

        Assert.False(replacement.IsActive);
        Assert.False((await RowAsync(replacement.Id)).IsActive);
    }

    [Fact]
    public async Task TheSameChangeSavedTwiceAtOnce_LeavesOneReplacement()
    {
        var question = await CreateAsync("2", "4");
        var edited = WithAnotherRightOption(await StoredAsync(question.Id));

        _factory.Probe.SaveRace.Arm(2);
        var responses = await Task.WhenAll(EditAsync(question.Id, edited), EditAsync(question.Id, edited));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        await AssertReplacedAsync(Assert.Single(responses, r => r.StatusCode != HttpStatusCode.OK));
        Assert.Equal(1, await _factory.WithDbAsync(db => db.Questions.CountAsync(q => q.Text == edited.Text && q.IsActive)));
    }
}
