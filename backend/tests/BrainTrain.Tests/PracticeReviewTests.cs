using System.Net;
using BrainTrain.Api;
using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrainTrain.Tests;

/// <summary>A3: la práctica offline es REPASO de partidas completadas, con límite de 1 pack cada 2 minutos.</summary>
public class PracticeReviewTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public PracticeReviewTests(ApiFactory factory) => _factory = factory;

    private async Task<Dictionary<int, int>> CorrectChoicesAsync(IEnumerable<int> questionIds)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var ids = questionIds.ToArray();
        return await db.Choices.AsNoTracking()
            .Where(c => ids.Contains(c.QuestionId) && c.IsCorrect)
            .ToDictionaryAsync(c => c.QuestionId, c => c.Id);
    }

    private static async Task<StartGameResponse> PlayAsync(HttpClient client, GameMode mode, bool submit = true)
    {
        var start = await (await client.PostJson("/api/v1/game/start", new StartGameRequest(mode, null)))
            .ReadAs<StartGameResponse>();
        if (submit)
            await (await client.PostJson($"/api/v1/game/{start.SessionId}/submit", new SubmitGameRequest([])))
                .ReadAs<GameResultDto>();
        return start;
    }

    private async Task ResetCooldownAsync(long userId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Users.Where(u => u.Id == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.PracticePackAtUtc, DateTime.UtcNow.AddMinutes(-3)));
    }

    [Fact]
    public async Task SinPartidasCompletadas_DevuelveVacio_YNoGastaElCupo()
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync();
        await PlayAsync(client, GameMode.Quick, submit: false); // abierta: aún no vio respuestas

        var pack = await (await client.GetAsync("/api/v1/practice/pack")).ReadAs<PracticePackDto>();
        Assert.Empty(pack.Questions);
        Assert.Equal(0, pack.AvailableCount);

        // Vacío no consume el límite: puede volver a pedir enseguida.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/practice/pack")).StatusCode);
    }

    [Fact]
    public async Task SoloTraePreguntasDePartidasCompletadas_ConSuRespuesta()
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync();
        var played = await PlayAsync(client, GameMode.Quick);
        var open = await PlayAsync(client, GameMode.Quick, submit: false);

        var playedIds = played.Questions.Select(q => q.Id).ToHashSet();
        var pack = await (await client.GetAsync("/api/v1/practice/pack?count=80")).ReadAs<PracticePackDto>();

        Assert.Equal(playedIds.Count, pack.AvailableCount);
        Assert.Equal(playedIds.Count, pack.Questions.Count);
        Assert.All(pack.Questions, q => Assert.Contains(q.Id, playedIds));
        Assert.DoesNotContain(pack.Questions, q => open.Questions.Any(o => o.Id == q.Id) && !playedIds.Contains(q.Id));

        var correct = await CorrectChoicesAsync(playedIds);
        Assert.All(pack.Questions, q =>
        {
            Assert.Equal(correct[q.Id], q.CorrectChoiceId);
            Assert.Contains(q.Choices, c => c.Id == q.CorrectChoiceId);
            Assert.False(string.IsNullOrEmpty(q.Explanation));
        });
    }

    [Fact]
    public async Task UnPackCadaDosMinutos()
    {
        var client = _factory.CreateClient();
        var auth = await client.NewGuestAsync();
        await PlayAsync(client, GameMode.Quick);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/practice/pack")).StatusCode);

        var limited = await client.GetAsync("/api/v1/practice/pack");
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal("practice_rate_limited", (await limited.ReadProblemAsync()).Title);
        var retryAfter = int.Parse(limited.Headers.GetValues("Retry-After").Single());
        Assert.InRange(retryAfter, 1, 120);

        // Pasados los 2 minutos vuelve a poder.
        await ResetCooldownAsync(auth.Profile.Id);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/practice/pack")).StatusCode);
    }

    [Fact]
    public async Task LaCantidadVaDe10a80_EntreLasVistas()
    {
        var client = _factory.CreateClient();
        var auth = await client.NewGuestAsync();
        await PlayAsync(client, GameMode.Calibration); // 10 preguntas distintas
        await PlayAsync(client, GameMode.Quick);

        var few = await (await client.GetAsync("/api/v1/practice/pack?count=5")).ReadAs<PracticePackDto>();
        Assert.True(few.AvailableCount >= 10);
        Assert.Equal(10, few.Questions.Count);                 // mínimo 10
        Assert.Equal(10, few.Questions.Select(q => q.Id).Distinct().Count());

        await ResetCooldownAsync(auth.Profile.Id);
        var many = await (await client.GetAsync("/api/v1/practice/pack?count=500")).ReadAs<PracticePackDto>();
        Assert.Equal(Math.Min(80, many.AvailableCount), many.Questions.Count); // máximo 80, sin pasar de las vistas
    }

    [Fact]
    public async Task ExigeSesion()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateClient().GetAsync("/api/v1/practice/pack")).StatusCode);
    }
}
