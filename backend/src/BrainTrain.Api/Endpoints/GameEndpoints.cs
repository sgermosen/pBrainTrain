using BrainTrain.Api.Services;
using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BrainTrain.Api.Endpoints;

public static class GameEndpoints
{
    public static void MapGame(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/game").RequireAuthorization();

        g.MapPost("/start", async (StartGameRequest req, HttpContext http, GameService game, CancellationToken ct) =>
            Results.Ok(await game.StartAsync(http.User.UserId(), req, ct)));

        g.MapPost("/{sessionId:guid}/submit", async (Guid sessionId, SubmitGameRequest req, HttpContext http,
                GameService game, CancellationToken ct) =>
            Results.Ok(await game.SubmitAsync(http.User.UserId(), sessionId, req, ct)));

        // The daily challenge of today: with its result if the player has already done it.
        app.MapGet("/api/v1/daily", async (HttpContext http, AppDbContext db, GameClock clock, CancellationToken ct) =>
        {
            var userId = http.User.UserId();
            var today = clock.Today;
            var entry = await db.DailyChallengeEntries.AsNoTracking()
                .FirstOrDefaultAsync(d => d.UserId == userId && d.DateUtc == today, ct);

            return Results.Ok(entry is null
                ? new DailyStatusDto(today, false, null, null, null, null, null)
                : new DailyStatusDto(today, true, entry.CorrectCount, entry.TotalCount, entry.XpEarned, null, null));
        }).RequireAuthorization();
    }
}
