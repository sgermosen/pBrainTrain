using System.Net;
using BrainTrain.Api;
using BrainTrain.Domain;
using Microsoft.EntityFrameworkCore;

namespace BrainTrain.Tests;

/// <summary>The first test of a player costs no lives, so it is paid once, however many times it is opened or sent.</summary>
public class CalibrationTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public CalibrationTests(ApiFactory factory) => _factory = factory;

    private async Task<(HttpClient Client, long UserId)> GuestAsync(ApiFactory? factory = null)
    {
        var client = (factory ?? _factory).CreateClient();
        return (client, (await client.NewGuestAsync()).Profile.Id);
    }

    private static async Task<StartGameResponse> OpenAsync(HttpClient client) =>
        await (await client.StartGameAsync(GameMode.Calibration)).ReadAs<StartGameResponse>();

    /// <summary>Another open test of the same player, as two starts at the same moment leave it.</summary>
    private Task<Guid> OpenACopyAsync(Guid sessionId) => _factory.WithDbAsync(async db =>
    {
        var copy = await db.GameSessions.AsNoTracking().SingleAsync(s => s.Id == sessionId);
        copy.Id = Guid.NewGuid();
        db.GameSessions.Add(copy);
        await db.SaveChangesAsync();
        return copy.Id;
    });

    private static async Task AssertAlreadyDoneAsync(HttpResponseMessage response) => Assert.Equal(
        (HttpStatusCode.Conflict, "already_calibrated"), (response.StatusCode, (await response.ReadProblemAsync()).Title));

    [Fact]
    public async Task OpenedAgain_ItIsTheSameTest()
    {
        var (client, userId) = await GuestAsync();
        var first = await OpenAsync(client);
        var again = await OpenAsync(client);

        Assert.Equal(first.SessionId, again.SessionId);
        Assert.Equal(first.Questions.Select(q => q.Id), again.Questions.Select(q => q.Id));
        Assert.Equal(1, await _factory.WithDbAsync(db => db.GameSessions.CountAsync(s => s.UserId == userId)));
    }

    [Fact]
    public async Task OpenedAgain_ItHasAWholeHourAgain()
    {
        using var factory = new ApiFactory();
        var (client, _) = await GuestAsync(factory);
        await OpenAsync(client);
        factory.Clock.Advance(TimeSpan.FromMinutes(58));
        var again = await OpenAsync(client);
        factory.Clock.Advance(TimeSpan.FromMinutes(58));

        var answers = await factory.AnswersAsync(again.Questions, correct: 6);
        await (await client.SubmitGameAsync(again.SessionId, answers)).ReadAs<GameResultDto>();
    }

    [Fact]
    public async Task OneThatCanNoLongerBeSent_IsReplaced()
    {
        using var factory = new ApiFactory();
        var (client, _) = await GuestAsync(factory);
        var expired = await OpenAsync(client);
        factory.Clock.Advance(TimeSpan.FromMinutes(61));

        var next = await OpenAsync(client);

        Assert.NotEqual(expired.SessionId, next.SessionId);
        var answers = await factory.AnswersAsync(next.Questions, correct: 6);
        await (await client.SubmitGameAsync(next.SessionId, answers)).ReadAs<GameResultDto>();
        await AssertAlreadyDoneAsync(await client.StartGameAsync(GameMode.Calibration));
    }

    [Fact]
    public async Task OnlyTheFirstOneSent_IsPaid()
    {
        var (client, _) = await GuestAsync();
        var test = await OpenAsync(client);
        var copy = await OpenACopyAsync(test.SessionId);
        var answers = await _factory.AnswersAsync(test.Questions, correct: 10);
        await (await client.SubmitGameAsync(test.SessionId, answers)).ReadAs<GameResultDto>();
        var paid = await client.MeAsync();

        await AssertAlreadyDoneAsync(await client.SubmitGameAsync(copy, answers));

        var me = await client.MeAsync();
        Assert.Equal((paid.Xp, paid.Coins, 1), (me.Xp, me.Coins, me.Totals.Sessions));
    }

    [Fact]
    public async Task TwoSentAtTheSameTime_ArePaidOnce()
    {
        var (client, _) = await GuestAsync();
        var test = await OpenAsync(client);
        var copy = await OpenACopyAsync(test.SessionId);
        var answers = await _factory.AnswersAsync(test.Questions, correct: 10);

        _factory.Probe.SaveRace.Arm(2);
        var submits = await Task.WhenAll(
            new[] { test.SessionId, copy }.Select(id => Task.Run(() => client.SubmitGameAsync(id, answers))));

        var paid = await Assert.Single(submits, r => r.StatusCode == HttpStatusCode.OK).ReadAs<GameResultDto>();
        await AssertAlreadyDoneAsync(Assert.Single(submits, r => r.StatusCode != HttpStatusCode.OK));
        var me = await client.MeAsync();
        Assert.Equal((paid.Profile.Xp, paid.Profile.Coins, 1), (me.Xp, me.Coins, me.Totals.Sessions));
    }
}
