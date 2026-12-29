using System.Text.RegularExpressions;
using BrainTrain.Api;
using BrainTrain.Api.Services;
using BrainTrain.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrainTrain.Tests;

/// <summary>Requests that only look at something: they write nothing, and cost the same however much has been played.</summary>
public class ReadCostTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public ReadCostTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task TheQuestsOfANewDay_AreShown_WithoutWritingAnything()
    {
        var client = _factory.CreateClient();
        var userId = (await client.NewGuestAsync()).Profile.Id;
        await client.PlayAsync(_factory, correct: 7);
        _factory.Clock.Advance(TimeSpan.FromDays(1));
        var before = await _factory.UserRowAsync(userId);
        Assert.Equal(1, before.SessionsToday); // still the counter of yesterday

        var writes = 0;
        _factory.Probe.OnSaving = _ => { writes++; return Task.CompletedTask; };
        _factory.Probe.OnBulkWriting = _ => { writes++; return Task.CompletedTask; };
        List<QuestDto> quests;
        try
        {
            quests = await client.QuestsAsync();
        }
        finally
        {
            _factory.Probe.OnSaving = null;
            _factory.Probe.OnBulkWriting = null;
        }

        Assert.All(quests, q => Assert.Equal((0, false), (q.Progress, q.Claimed)));
        Assert.Equal(0, writes);
        var after = await _factory.UserRowAsync(userId);
        Assert.Equal((before.Version, before.QuestDateUtc, before.SessionsToday), (after.Version, after.QuestDateUtc, after.SessionsToday));
    }

    [Fact]
    public async Task TheDashboard_FindsTheGamesOfTodayByDate()
    {
        if (TestDatabase.UsesPostgres)
            return; // it reads a table this small whole, with or without the index

        var admin = Admin(_factory);
        var queries = new List<string>();
        _factory.Probe.OnReading = sql =>
        {
            if (sql.Contains("\"GameSessions\"", StringComparison.Ordinal))
                queries.Add(sql);
            return Task.CompletedTask;
        };
        try
        {
            await (await admin.GetAsync("/api/admin/stats")).ReadAs<AdminStatsDto>();
        }
        finally
        {
            _factory.Probe.OnReading = null;
        }

        Assert.NotEmpty(queries);
        foreach (var sql in queries)
            Assert.Matches(@"SEARCH \w+ USING COVERING INDEX \w+ \(StartedAtUtc>", await SqlitePlanAsync(sql));
    }

    [Fact]
    public async Task TheDashboard_CountsThePlayersAndTheGamesOfToday()
    {
        using var factory = new ApiFactory(); // nobody else plays on it
        var admin = Admin(factory);
        Assert.Equal((0, 0), await TodayAsync(admin));

        var (often, once) = (factory.CreateClient(), factory.CreateClient());
        await often.NewGuestAsync();
        await once.NewGuestAsync();
        for (var i = 0; i < 2; i++)
            await often.PlayAsync(factory);
        await (await once.StartGameAsync()).ReadAs<StartGameResponse>();

        Assert.Equal((2, 3), await TodayAsync(admin));
    }

    private static HttpClient Admin(ApiFactory factory)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Admin-Key", ApiFactory.AdminKey);
        return client;
    }

    private static async Task<(int Players, int Games)> TodayAsync(HttpClient admin)
    {
        var stats = await (await admin.GetAsync("/api/admin/stats")).ReadAs<AdminStatsDto>();
        return (stats.DauToday, stats.SessionsToday);
    }

    private Task<string> SqlitePlanAsync(string sql) => _factory.WithDbAsync(async db =>
    {
        await db.Database.OpenConnectionAsync();
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = "EXPLAIN QUERY PLAN " + sql;
        foreach (var name in Regex.Matches(sql, @"@\w+").Select(m => m.Value).Distinct())
        {
            var parameter = command.CreateParameter();
            (parameter.ParameterName, parameter.Value) = (name, DateTime.UtcNow);
            command.Parameters.Add(parameter);
        }
        await using var reader = await command.ExecuteReaderAsync();
        var steps = new List<string>();
        while (await reader.ReadAsync())
            steps.Add(reader.GetString(reader.GetOrdinal("detail")));
        return string.Join('\n', steps);
    });

    [Fact]
    public async Task TheReview_LooksAtTheLast50FinishedGames()
    {
        var client = _factory.CreateClient();
        var userId = (await client.NewGuestAsync()).Profile.Id;
        var ids = (await _factory.Services.GetRequiredService<QuestionCatalog>().GetAsync()).AllQuestionIds;
        var (oldest, others) = (ids[0], ids[1]);
        await AddGameAsync(userId, minutesAgo: 60, oldest);
        for (var i = 1; i < 50; i++)
            await AddGameAsync(userId, minutesAgo: 60 - i, others);
        for (var i = 0; i < 50; i++)
            await AddGameAsync(userId, minutesAgo: 5, others, completed: false);

        var pack = await ReviewAsync(client);
        Assert.Equal(new[] { oldest, others }.Order(), pack.Questions.Select(q => q.Id).Order());

        await AddGameAsync(userId, minutesAgo: 1, others);
        _factory.Clock.Advance(TimeSpan.FromMinutes(2));

        pack = await ReviewAsync(client);
        Assert.Equal((others, 1), (Assert.Single(pack.Questions).Id, pack.AvailableCount));
    }

    private static async Task<PracticePackDto> ReviewAsync(HttpClient client) =>
        await (await client.GetAsync("/api/v1/practice/pack")).ReadAs<PracticePackDto>();

    private Task<int> AddGameAsync(long userId, int minutesAgo, int questionId, bool completed = true) =>
        _factory.WithDbAsync(db =>
        {
            var started = _factory.Clock.GetUtcNow().UtcDateTime.AddMinutes(-minutesAgo);
            db.GameSessions.Add(new GameSession
            {
                Id = Guid.NewGuid(), UserId = userId, QuestionIdsCsv = questionId.ToString(), TotalCount = 1,
                StartedAtUtc = started, CompletedAtUtc = completed ? started.AddSeconds(30) : null
            });
            return db.SaveChangesAsync();
        });
}
