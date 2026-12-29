using BrainTrain.Api.Services;

namespace BrainTrain.Api.Endpoints;

public static class ContentEndpoints
{
    public static void MapContent(this IEndpointRouteBuilder app)
    {
        // Público y cacheado en el servidor: el contenido es igual para todos.
        app.MapGet("/api/v1/categories", async (QuestionCatalog catalog, CancellationToken ct) =>
                Results.Ok((await catalog.GetAsync(ct)).Categories))
            .CacheOutput("content");

        // Top 50 de la semana. Sin scope (o scope=global): de todos, como siempre (sin sesión
        // también). scope=division: solo la liga del jugador esta semana (exige sesión).
        app.MapGet("/api/v1/leaderboard/weekly", async (HttpContext http, LeagueService leagues, string? scope,
            CancellationToken ct) =>
        {
            var division = scope?.Trim().ToLowerInvariant() switch
            {
                null or "" or "global" => false,
                "division" => true,
                _ => (bool?)null
            };
            if (division is null)
                return Results.Problem(statusCode: 400, title: "bad_scope",
                    detail: "scope admite \"global\" o \"division\".");

            long? viewerId = http.User.Identity?.IsAuthenticated == true ? http.User.UserId() : null;
            if (division.Value && viewerId is null)
                return Results.Problem(statusCode: 401, title: "no_token", detail: "Inicia sesión para ver tu división.");

            return Results.Ok(await leagues.WeeklyAsync(viewerId, division.Value, ct));
        });

        // Liga del jugador: meta para subir, mínimo para no bajar, cierre de la semana y puesto en su división.
        app.MapGet("/api/v1/leagues/me", async (HttpContext http, LeagueService leagues, CancellationToken ct) =>
                Results.Ok(await leagues.StatusAsync(http.User.UserId(), ct)))
            .RequireAuthorization();
    }
}
