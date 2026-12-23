using System.Net;
using BrainTrain.Api;
using BrainTrain.Domain;
using Microsoft.EntityFrameworkCore;

namespace BrainTrain.Tests;

/// <summary>
/// Who gets into a duel, and when: only after the challenger has played. Before that, a second account of the
/// challenger could read every answer by playing first.
/// </summary>
public class DuelJoinTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public DuelJoinTests(ApiFactory factory) => _factory = factory;

    private static async Task<HttpClient> GuestAsync(ApiFactory factory)
    {
        var client = factory.CreateClient();
        await client.NewGuestAsync();
        return client;
    }

    private static async Task<DuelStartResponse> RandomAsync(HttpClient client) =>
        await (await client.RandomDuelAsync()).ReadAs<DuelStartResponse>();

    private static Task<string> StoredCodeAsync(ApiFactory factory, Guid duelId) =>
        factory.WithDbAsync(db => db.Duels.Where(d => d.Id == duelId).Select(d => d.Code).SingleAsync());

    [Fact]
    public async Task TheCode_ReachesTheChallengerAfterPlaying()
    {
        var challenger = await GuestAsync(_factory);
        var start = await challenger.CreateDuelAsync();
        Assert.Null(start.Duel.Code);
        Assert.Null((await challenger.DuelAsync(start.Duel.Id)).Code);

        await challenger.PlayDuelAsync(_factory, start);

        Assert.Equal(await StoredCodeAsync(_factory, start.Duel.Id), (await challenger.DuelAsync(start.Duel.Id)).Code);
    }

    [Fact]
    public async Task ACodeGuessedBeforeTheChallengerHasPlayed_OpensNothing()
    {
        var challenger = await GuestAsync(_factory);
        var start = await challenger.CreateDuelAsync();
        var code = await StoredCodeAsync(_factory, start.Duel.Id);
        var rival = await GuestAsync(_factory);

        var early = await rival.JoinDuelAsync(code);

        Assert.Equal((HttpStatusCode.NotFound, "duel_not_found"), (early.StatusCode, (await early.ReadProblemAsync()).Title));
        Assert.Equal(5, (await rival.MeAsync()).Lives.Current);

        await challenger.PlayDuelAsync(_factory, start);
        var joined = await (await rival.JoinDuelAsync(code)).ReadAs<DuelStartResponse>();
        Assert.Equal((start.Duel.Id, DuelStatus.InProgress), (joined.Duel.Id, joined.Duel.Status));
        Assert.Equal(4, (await rival.MeAsync()).Lives.Current);
    }

    [Fact]
    public async Task ARandomMatch_WaitsForTheChallengerToPlay()
    {
        using var factory = new ApiFactory(); // its own public duels
        var challenger = await GuestAsync(factory);
        var open = await RandomAsync(challenger);

        var early = await RandomAsync(await GuestAsync(factory));
        Assert.NotEqual(open.Duel.Id, early.Duel.Id);
        Assert.Equal((true, DuelStatus.WaitingOpponent), (early.Duel.IAmChallenger, early.Duel.Status));

        await challenger.PlayDuelAsync(factory, open);
        var matched = await RandomAsync(await GuestAsync(factory));
        Assert.Equal((open.Duel.Id, false, DuelStatus.InProgress), (matched.Duel.Id, matched.Duel.IAmChallenger, matched.Duel.Status));
    }

    [Fact]
    public async Task TwoRandomRivalsForOneDuel_OneGetsIn_AndTheOtherOpensANewOne()
    {
        using var factory = new ApiFactory(); // its own public duels
        var challenger = await GuestAsync(factory);
        var open = await RandomAsync(challenger);
        await challenger.PlayDuelAsync(factory, open);
        HttpClient[] rivals = [await GuestAsync(factory), await GuestAsync(factory)];

        factory.Probe.SaveRace.Arm(rivals.Length);
        var starts = await Task.WhenAll(rivals.Select(RandomAsync));

        Assert.Single(starts, s => s.Duel.Id == open.Duel.Id && s.Duel.Status == DuelStatus.InProgress);
        Assert.Single(starts, s => s.Duel.Id != open.Duel.Id && s.Duel.Status == DuelStatus.WaitingOpponent);
        foreach (var rival in rivals)
            Assert.Equal(4, (await rival.MeAsync()).Lives.Current); // one life each, also after looking twice
    }

    [Fact]
    public async Task ACodeThatAlreadyExists_IsDrawnAgain()
    {
        var taken = await StoredCodeAsync(_factory, (await (await GuestAsync(_factory)).CreateDuelAsync()).Duel.Id);
        var challenger = await GuestAsync(_factory);

        var draws = 0;
        _factory.Probe.OnSaving = db =>
        {
            foreach (var added in db.ChangeTracker.Entries<Duel>().Where(e => e.State == EntityState.Added))
            {
                if (++draws == 1)
                    added.Entity.Code = taken;
            }
            return Task.CompletedTask;
        };
        DuelStartResponse start;
        try
        {
            start = await challenger.CreateDuelAsync();
        }
        finally
        {
            _factory.Probe.OnSaving = null;
        }

        Assert.Equal(2, draws);
        Assert.NotEqual(taken, await StoredCodeAsync(_factory, start.Duel.Id));
        Assert.Equal(4, start.Lives.Current); // the failed try cost nothing
    }
}
