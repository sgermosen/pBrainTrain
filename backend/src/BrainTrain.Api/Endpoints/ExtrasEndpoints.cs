using BrainTrain.Api.Services;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BrainTrain.Api.Endpoints;

/// <summary>Rewarded ads, training games, offline practice, focus sessions and the PayPal checkout of the portal.</summary>
public static class ExtrasEndpoints
{
    /// <summary>One review pack every 2 minutes per player.</summary>
    internal static readonly TimeSpan PracticePackCooldown = TimeSpan.FromMinutes(2);

    /// <summary>The review looks at the latest finished games: a pack costs the same however much they have played.</summary>
    private const int PracticeSessionsScanned = 50;

    public static void MapExtras(this IEndpointRouteBuilder app)
    {
        // ---------- Rewarded ad: watching one gives a life (daily cap) ----------
        app.MapPost("/api/v1/ads/reward-life", async (HttpContext http, AdRewardService rewards, CancellationToken ct) =>
            Results.Ok(await rewards.ClaimLifeAsync(http.User.UserId(), ct)))
            .RequireAuthorization();

        // ---------- SSV de AdMob: AdMob avisa, firmado, que el usuario vio el anuncio recompensado ----------
        // Sin sesión y sin el límite global: AdMob llama desde pocas IPs que comparten todos los
        // jugadores, y la firma se verifica con las claves cacheadas antes de tocar la base.
        // 200 = recibido (también un aviso repetido o sin usuario); firma inválida → 400; sin claves
        // de AdMob → 503, para que AdMob lo reintente.
        app.MapGet("/api/v1/ads/ssv", async (HttpContext http, AdMobSsvVerifier ssv, AdRewardService rewards,
            CancellationToken ct) =>
        {
            SsvCallback? callback;
            try
            {
                callback = await ssv.VerifyAsync(http.Request.QueryString.Value ?? "", ct);
            }
            catch (AdMobKeysUnavailableException)
            {
                return Results.Problem(statusCode: 503, title: "ads_ssv_unavailable",
                    detail: "No se pudieron obtener las claves de verificación de AdMob.");
            }
            if (callback is null)
                return Results.Problem(statusCode: 400, title: "invalid_signature", detail: "El aviso no viene firmado por AdMob.");
            return await rewards.RecordAsync(callback, ct) == SsvOutcome.Malformed
                ? Results.Problem(statusCode: 400, title: "bad_callback", detail: "El aviso no trae transaction_id.")
                : Results.Ok();
        }).DisableRateLimiting();

        // ---------- Minijuegos ----------
        app.MapGet("/api/v1/minigames", () => Results.Ok(
                MinigameService.Catalog.Select(g =>
                    new MinigameDto(g.Code, g.Name, g.Emoji, g.Description, g.MaxXpPerSession)).ToList()))
            .CacheOutput("content");

        app.MapPost("/api/v1/minigames/submit", async (MinigameSubmitRequest req, HttpContext http,
                MinigameService minigames, CancellationToken ct) =>
            Results.Ok(await minigames.SubmitAsync(http.User.UserId(), req, ct)))
            .RequireAuthorization();

        // ---------- Offline practice: a review of what the player has already seen ----------
        app.MapGet("/api/v1/practice/pack", (HttpContext http, AppDbContext db, QuestionCatalog catalog,
                GameClock clock, int? count, CancellationToken ct) =>
            ConcurrencyRetry.RunAsync(db, () => PracticePackAsync(http, db, catalog, clock, count, ct), ct))
            .RequireAuthorization();

        // ---------- Focus sessions (flow, breathing, NSDR) ----------
        app.MapPost("/api/v1/focus/complete", async (FocusCompleteRequest req, HttpContext http,
                FocusService focus, CancellationToken ct) =>
            Results.Ok(await focus.CompleteAsync(http.User.UserId(), req, ct)))
            .RequireAuthorization();

        // ---------- PayPal (portal web) ----------
        app.MapGet("/api/v1/paypal/config", (PayPalCheckoutService paypal) => Results.Ok(paypal.Config()));

        app.MapPost("/api/v1/paypal/create-order", async (PayPalCreateOrderRequest req, HttpContext http,
                PayPalCheckoutService paypal, CancellationToken ct) =>
            Results.Ok(await paypal.CreateOrderAsync(http.User.UserId(), req.ProductId, ct)))
            .RequireAuthorization().RequireRateLimiting("purchases");

        app.MapPost("/api/v1/paypal/capture", async (PayPalCaptureRequest req, HttpContext http,
                PayPalCheckoutService paypal, CancellationToken ct) =>
            Results.Ok(await paypal.CaptureAsync(http.User.UserId(), req.OrderId, ct)))
            .RequireAuthorization().RequireRateLimiting("purchases");

        // Notices of PayPal (C3): charges that were not credited, refunds, chargebacks and denied charges.
        // Without a session: PayPal itself verifies each one (verify-webhook-signature) over the raw body.
        app.MapPost("/api/v1/paypal/webhook", async (HttpContext http, PayPalWebhookService webhooks, CancellationToken ct) =>
        {
            using var reader = new StreamReader(http.Request.Body, System.Text.Encoding.UTF8);
            var body = await reader.ReadToEndAsync(ct);
            return await webhooks.HandleAsync(http.Request.Headers, body, ct)
                ? Results.Ok()
                : Results.Problem(statusCode: 400, title: "invalid_signature", detail: "El evento no viene firmado por PayPal.");
        });
    }

    /// <summary>
    /// Questions WITH their answer and explanation to review offline (no XP), but ONLY from games this
    /// player has already completed, whose answers were revealed on submit. Any other question would be a
    /// shortcut to download the whole bank and cheat in games, duels and the daily challenge.
    /// </summary>
    private static async Task<IResult> PracticePackAsync(
        HttpContext http, AppDbContext db, QuestionCatalog catalog, GameClock clock, int? count, CancellationToken ct)
    {
        var userId = http.User.UserId();
        var user = await db.Users.FindAsync([userId], ct);
        if (user is null) return Results.Problem(statusCode: 401, title: "user_not_found");

        var now = clock.UtcNow;
        if (user.PracticePackAtUtc is { } last && now - last < PracticePackCooldown)
        {
            var wait = (int)Math.Ceiling((PracticePackCooldown - (now - last)).TotalSeconds);
            http.Response.Headers.RetryAfter = wait.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return Results.Problem(statusCode: 429, title: "practice_rate_limited",
                detail: $"Ya descargaste un repaso hace poco. Inténtalo de nuevo en {wait} segundos.");
        }

        // Served in COMPLETED games, and still served today.
        var snap = await catalog.GetAsync(ct);
        var servedCsvs = await db.GameSessions.AsNoTracking()
            .Where(s => s.UserId == userId && s.CompletedAtUtc != null)
            .OrderByDescending(s => s.StartedAtUtc)
            .Take(PracticeSessionsScanned)
            .Select(s => s.QuestionIdsCsv)
            .ToListAsync(ct);
        var seen = servedCsvs.SelectMany(GameService.ParseIds)
            .Intersect(snap.AllQuestionIds)
            .ToArray();

        var n = Math.Clamp(count ?? 40, 10, 80);
        var questions = seen
            .OrderBy(_ => Random.Shared.Next())
            .Take(n)
            .Select(id => snap.QuestionsById[id])
            .Select(q => new PracticeQuestionDto(
                q.Id, q.CategoryId, q.Type, q.Difficulty, q.Text, q.ImagePath,
                q.Choices.Select(c => new ChoiceDto(c.Id, c.Text)).ToList(),
                q.CorrectChoiceId, q.Explanation, q.FunFact))
            .ToList();

        // An empty pack ("play to unlock your review") does not use up the turn.
        if (questions.Count > 0)
        {
            user.PracticePackAtUtc = now;
            await db.SaveChangesAsync(ct);
        }
        return Results.Ok(new PracticePackDto(now, questions, seen.Length));
    }
}
