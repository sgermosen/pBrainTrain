using BrainTrain.Api.Services;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BrainTrain.Api.Endpoints;

/// <summary>Anuncios recompensados, minijuegos de entrenamiento y checkout PayPal del portal.</summary>
public static class ExtrasEndpoints
{
    /// <summary>Un pack de repaso cada 2 minutos por usuario.</summary>
    internal static readonly TimeSpan PracticePackCooldown = TimeSpan.FromMinutes(2);

    /// <summary>Partidas completadas (las más recientes) que se revisan para armar el repaso.</summary>
    private const int PracticeSessionsScanned = 2000;

    public static void MapExtras(this IEndpointRouteBuilder app)
    {
        // ---------- Anuncio recompensado: ver un anuncio → +1 vida (tope diario) ----------
        app.MapPost("/api/v1/ads/reward-life", async (HttpContext http, AppDbContext db,
            IOptions<GameOptions> options, IOptions<AdsOptions> ads, AdRewardService rewards, CancellationToken ct) =>
        {
            var opt = options.Value;
            var user = await db.Users.FindAsync([http.User.UserId()], ct);
            if (user is null) return Results.Problem(statusCode: 401, title: "user_not_found");

            var now = DateTime.UtcNow;
            var today = DateOnly.FromDateTime(now);
            if (user.AdRewardDateUtc != today)
            {
                user.AdRewardDateUtc = today;
                user.AdRewardsToday = 0;
            }
            if (user.AdRewardsToday >= opt.AdRewardLivesPerDay)
                return Results.Problem(statusCode: 429, title: "ad_reward_cap",
                    detail: "Ya canjeaste todas las vidas por anuncios de hoy. ¡Vuelve mañana!");

            var (maxLives, regen) = ProgressionLogic.LivesParams(user, opt, now);
            var (lives, anchor, _) = ProgressionLogic.ComputeLives(
                user.Lives, user.LivesUpdatedAtUtc, now, maxLives, regen);
            if (lives >= maxLives)
                return Results.Problem(statusCode: 409, title: "lives_full", detail: "Ya tienes las vidas completas.");

            // Con Ads:RequireSsv (producción) la vida sale de una recompensa que AdMob le confirmó al
            // servidor (SSV), no de la palabra de la app: se consume junto con la vida, en una sola
            // transacción. Si el aviso de AdMob aún no llegó → 409 ad_not_verified_yet y la app
            // reintenta; la recompensa no se pierde si las vidas están llenas o se llegó al tope.
            await using var tx = ads.Value.RequireSsv ? await db.Database.BeginTransactionAsync(ct) : null;
            if (ads.Value.RequireSsv && !await rewards.TryConsumeAsync(user.Id, now, ct))
                return Results.Problem(statusCode: 409, title: "ad_not_verified_yet",
                    detail: "Todavía no llega la confirmación del anuncio. Inténtalo de nuevo en unos segundos.");

            user.Lives = lives + 1;
            user.LivesUpdatedAtUtc = user.Lives >= maxLives ? now : anchor;
            user.AdRewardsToday++;
            await db.SaveChangesAsync(ct);
            if (tx is not null)
                await tx.CommitAsync(ct);

            var (livesNow, _, secs) = ProgressionLogic.ComputeLives(
                user.Lives, user.LivesUpdatedAtUtc, now, maxLives, regen);
            return Results.Ok(new AdRewardResponse(
                new LivesDto(livesNow, maxLives, secs),
                opt.AdRewardLivesPerDay - user.AdRewardsToday,
                ProfileMapper.ToDto(user, opt, now)));
        }).RequireAuthorization();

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

        // ---------- Práctica offline = REPASO ----------
        // Preguntas CON respuesta y explicación para repasar sin conexión (no otorga XP), pero
        // SOLO de partidas que el propio usuario ya completó: esas respuestas se le revelaron al
        // enviarlas. Antes devolvía cualquier pregunta del banco con su respuesta correcta, un
        // atajo para bajarse el banco entero y hacer trampa en partidas, duelos y el reto diario.
        app.MapGet("/api/v1/practice/pack", async (HttpContext http, AppDbContext db, QuestionCatalog catalog,
            int? count, CancellationToken ct) =>
        {
            var userId = http.User.UserId();
            var user = await db.Users.FindAsync([userId], ct);
            if (user is null) return Results.Problem(statusCode: 401, title: "user_not_found");

            var now = DateTime.UtcNow;
            if (user.PracticePackAtUtc is { } last && now - last < PracticePackCooldown)
            {
                var wait = (int)Math.Ceiling((PracticePackCooldown - (now - last)).TotalSeconds);
                http.Response.Headers.RetryAfter = wait.ToString(System.Globalization.CultureInfo.InvariantCulture);
                return Results.Problem(statusCode: 429, title: "practice_rate_limited",
                    detail: $"Ya descargaste un repaso hace poco. Inténtalo de nuevo en {wait} segundos.");
            }

            // Preguntas vistas = las servidas en partidas COMPLETADAS (las abiertas no cuentan),
            // que sigan activas. Se revisan las últimas partidas (tope de costo por pedido).
            var snap = await catalog.GetAsync(ct);
            var servedCsvs = await db.GameSessions.AsNoTracking()
                .Where(s => s.UserId == userId && s.CompletedAtUtc != null)
                .OrderByDescending(s => s.StartedAtUtc)
                .Take(PracticeSessionsScanned)
                .Select(s => s.QuestionIdsCsv)
                .ToListAsync(ct);
            var seen = servedCsvs.SelectMany(GameService.ParseIds)
                .Distinct()
                .Where(snap.QuestionsById.ContainsKey)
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

            // Un pack vacío ("juega partidas para desbloquear el repaso") no gasta el cupo.
            if (questions.Count > 0)
            {
                user.PracticePackAtUtc = now;
                await db.SaveChangesAsync(ct);
            }
            return Results.Ok(new PracticePackDto(now, questions, seen.Length));
        }).RequireAuthorization();

        // ---------- Sesiones de enfoque (flow/respiración/NSDR) ----------
        // XP simbólico y capado: el incentivo es el hábito, no farmear el leaderboard.
        app.MapPost("/api/v1/focus/complete", async (FocusCompleteRequest req, HttpContext http,
            AppDbContext db, IOptions<GameOptions> options, AchievementService achievements, CancellationToken ct) =>
        {
            var opt = options.Value;
            if (req.Seconds < opt.FocusMinSeconds)
                return Results.Problem(statusCode: 422, title: "too_short",
                    detail: $"Una sesión cuenta a partir de {opt.FocusMinSeconds / 60} minutos.");
            if (req.Seconds > 4 * 3600)
                return Results.Problem(statusCode: 422, title: "too_long", detail: "Sesión inválida.");

            var user = await db.Users.FindAsync([http.User.UserId()], ct);
            if (user is null) return Results.Problem(statusCode: 401, title: "user_not_found");

            var now = DateTime.UtcNow;
            var today = DateOnly.FromDateTime(now);
            if (user.FocusDateUtc != today)
            {
                user.FocusDateUtc = today;
                user.FocusXpToday = 0;
            }

            var xp = Math.Min(opt.FocusXpPerSession, Math.Max(0, opt.FocusDailyXpCap - user.FocusXpToday));
            ProgressionLogic.EnsureCurrentWeek(user, today);
            ProgressionLogic.UpdateStreak(user, today); // cuidar la mente también mantiene la racha
            user.FocusXpToday += xp;
            user.Xp += xp;
            user.WeeklyXp += xp;
            user.Level = ProgressionLogic.LevelForXp(user.Xp);
            await achievements.EvaluateAsync(user, ct);
            await db.SaveChangesAsync(ct);

            return Results.Ok(new FocusResultDto(
                xp, Math.Max(0, opt.FocusDailyXpCap - user.FocusXpToday),
                new StreakDto(user.StreakDays, user.BestStreakDays, user.LastActivityDateUtc == today),
                ProfileMapper.ToDto(user, opt, now)));
        }).RequireAuthorization();

        // ---------- PayPal (portal web) ----------
        app.MapGet("/api/v1/paypal/config", (PayPalCheckoutService paypal) => Results.Ok(paypal.Config()));

        app.MapPost("/api/v1/paypal/create-order", async (PayPalCreateOrderRequest req, HttpContext http,
                PayPalCheckoutService paypal, CancellationToken ct) =>
            Results.Ok(await paypal.CreateOrderAsync(http.User.UserId(), req.ProductId, ct)))
            .RequireAuthorization();

        app.MapPost("/api/v1/paypal/capture", async (PayPalCaptureRequest req, HttpContext http,
                PayPalCheckoutService paypal, CancellationToken ct) =>
            Results.Ok(await paypal.CaptureAsync(http.User.UserId(), req.OrderId, ct)))
            .RequireAuthorization();

        // Webhook de PayPal (C3): reembolsos, contracargos y capturas negadas revocan lo acreditado.
        // Sin sesión: cada evento se verifica con PayPal (verify-webhook-signature) sobre el cuerpo crudo.
        app.MapPost("/api/v1/paypal/webhook", async (HttpContext http, PayPalWebhookService webhooks, CancellationToken ct) =>
        {
            using var reader = new StreamReader(http.Request.Body, System.Text.Encoding.UTF8);
            var body = await reader.ReadToEndAsync(ct);
            return await webhooks.HandleAsync(http.Request.Headers, body, ct)
                ? Results.Ok()
                : Results.Problem(statusCode: 400, title: "invalid_signature", detail: "El evento no viene firmado por PayPal.");
        });
    }
}
