using BrainTrain.Api.Services;
using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BrainTrain.Api.Endpoints;

public static class MeEndpoints
{
    /// <summary>Each device of a player is a call to Google or Apple for every notice: only the ones used last are kept.</summary>
    private const int MaxDevices = 10;

    public static void MapMe(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/me").RequireAuthorization();

        g.MapGet("/", async (HttpContext http, AppDbContext db, GameClock clock, IOptions<GameOptions> opt,
            CancellationToken ct) =>
        {
            var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == http.User.UserId(), ct);
            var now = clock.UtcNow;
            return user is null
                ? Results.Problem(statusCode: 401, title: "user_not_found")
                : Results.Ok(ProfileMapper.ToDto(user, opt.Value, now, clock.DayOf(now)));
        });

        g.MapPatch("/", (UpdateProfileRequest req, HttpContext http, AppDbContext db, GameClock clock,
            IOptions<GameOptions> opt, CancellationToken ct) => ConcurrencyRetry.RunAsync(db, async () =>
        {
            var user = await db.Users.FindAsync([http.User.UserId()], ct);
            if (user is null) return Results.Problem(statusCode: 401, title: "user_not_found");

            if (req.DisplayName is not null)
                user.DisplayName = DisplayNames.Validate(req.DisplayName); // 400 bad_name / name_not_allowed
            if (req.AvatarCode is not null)
            {
                if (!AvatarCatalog.Owns(user, req.AvatarCode))
                    return Results.Problem(statusCode: 400, title: "bad_avatar",
                        detail: "Avatar no disponible: cómpralo en la tienda de avatares.");
                user.AvatarCode = req.AvatarCode;
            }

            await db.SaveChangesAsync(ct);
            var now = clock.UtcNow;
            return Results.Ok(ProfileMapper.ToDto(user, opt.Value, now, clock.DayOf(now)));
        }, ct));

        // Borrar la cuenta y todo lo suyo (B1) → 204. Con email exige la contraseña (400
        // invalid_password); un invitado no. Lleva el límite "auth" (por IP): la contraseña no se
        // puede adivinar a fuerza bruta por aquí. Cuerpo opcional para invitados.
        g.MapPost("/delete", async (DeleteAccountRequest? req, HttpContext http, AccountService accounts,
                CancellationToken ct) =>
            {
                await accounts.DeleteAsync(http.User.UserId(), req?.Password, ct);
                return Results.NoContent();
            })
            .RequireRateLimiting("auth");

        g.MapGet("/lives", async (HttpContext http, AppDbContext db, GameClock clock, IOptions<GameOptions> opt,
            CancellationToken ct) =>
        {
            var userId = http.User.UserId();
            var row = await db.Users.AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => new { u.Lives, u.LivesUpdatedAtUtc, u.PremiumUntilUtc })
                .FirstOrDefaultAsync(ct);
            if (row is null) return Results.Problem(statusCode: 401, title: "user_not_found");

            var now = clock.UtcNow;
            var premium = row.PremiumUntilUtc is { } until && until > now;
            var maxLives = premium ? opt.Value.PremiumMaxLives : opt.Value.MaxLives;
            var regen = premium ? opt.Value.PremiumLifeRegenMinutes : opt.Value.LifeRegenMinutes;
            var (lives, _, secs) = ProgressionLogic.ComputeLives(
                row.Lives, row.LivesUpdatedAtUtc, now, maxLives, regen);
            return Results.Ok(new LivesDto(lives, maxLives, secs));
        });

        g.MapGet("/achievements", async (HttpContext http, AppDbContext db, AchievementService achievements,
            CancellationToken ct) =>
        {
            var userId = http.User.UserId();
            var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
            if (user is null) return Results.Problem(statusCode: 401, title: "user_not_found");

            var all = await achievements.GetCatalogAsync(ct);
            var mine = await db.UserAchievements.AsNoTracking()
                .Where(ua => ua.UserId == userId)
                .ToDictionaryAsync(ua => ua.AchievementId, ua => ua.UnlockedAtUtc, ct);
            var categoryCorrect = await db.UserCategoryStats.AsNoTracking()
                .Where(s => s.UserId == userId)
                .ToDictionaryAsync(s => s.CategoryId, s => s.Correct, ct);

            var list = all.Select(a =>
            {
                var unlocked = mine.TryGetValue(a.Id, out var at);
                return new AchievementDto(
                    a.Code, a.Name, a.Description, a.Emoji, a.Tier, a.XpReward, a.CoinReward,
                    a.Threshold, a.CriteriaType,
                    Math.Min(AchievementService.ProgressFor(a, user, categoryCorrect), a.Threshold),
                    unlocked, unlocked ? at : null);
            }).ToList();

            return Results.Ok(list);
        });

        g.MapPost("/devices", async (DeviceTokenRequest req, HttpContext http, AppDbContext db, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(req.Token) || req.Token.Length > 512)
                return Results.Problem(statusCode: 400, title: "bad_token");
            // El push sale por el canal de la plataforma (C6): GooglePlay → FCM, AppStore → APNs.
            if (req.Platform is not (StorePlatform.GooglePlay or StorePlatform.AppStore))
                return Results.Problem(statusCode: 400, title: "bad_platform",
                    detail: "Plataforma de push no soportada: GooglePlay (FCM) o AppStore (APNs).");
            if (req.Platform == StorePlatform.AppStore && !PushTokens.IsApnsToken(req.Token))
                return Results.Problem(statusCode: 400, title: "bad_token",
                    detail: "El token de APNs va en hexadecimal, tal como lo entrega iOS.");

            var userId = http.User.UserId();
            var existing = await db.DeviceTokens.FirstOrDefaultAsync(d => d.Token == req.Token, ct);
            if (existing is null)
            {
                db.DeviceTokens.Add(new DeviceToken
                {
                    UserId = userId, Platform = req.Platform, Token = req.Token, UpdatedAtUtc = DateTime.UtcNow
                });
            }
            else
            {
                existing.UserId = userId;
                existing.Platform = req.Platform;
                existing.UpdatedAtUtc = DateTime.UtcNow;
            }
            await db.SaveChangesAsync(ct);
            await db.DeviceTokens.Where(d => d.UserId == userId)
                .OrderByDescending(d => d.UpdatedAtUtc).ThenByDescending(d => d.Id)
                .Skip(MaxDevices).ExecuteDeleteAsync(ct);
            return Results.NoContent();
        });
    }
}
