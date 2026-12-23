using BrainTrain.Infrastructure;
using Microsoft.Extensions.Options;

namespace BrainTrain.Api.Services;

/// <summary>
/// Focus sessions (flow, breathing, NSDR). The XP is symbolic and capped per day: they are there for the
/// habit, not to climb the weekly table.
/// </summary>
public sealed class FocusService(AppDbContext db, AchievementService achievements, IOptions<GameOptions> options)
{
    private const int MaxSeconds = 4 * 3600;

    private readonly GameOptions _opt = options.Value;

    public Task<FocusResultDto> CompleteAsync(long userId, FocusCompleteRequest req, CancellationToken ct) =>
        ConcurrencyRetry.RunAsync(db, () => CompleteOnceAsync(userId, req, ct), ct);

    private async Task<FocusResultDto> CompleteOnceAsync(long userId, FocusCompleteRequest req, CancellationToken ct)
    {
        if (req.Seconds < _opt.FocusMinSeconds)
            throw new GameError(422, "too_short", $"Una sesión cuenta a partir de {_opt.FocusMinSeconds / 60} minutos.");
        if (req.Seconds > MaxSeconds)
            throw new GameError(422, "too_long", "Sesión inválida.");

        var user = await db.Users.FindAsync([userId], ct)
                   ?? throw new GameError(401, "user_not_found", "Usuario no encontrado.");

        var now = DateTime.UtcNow;
        var today = DateOnly.FromDateTime(now);
        if (user.FocusDateUtc != today)
        {
            user.FocusDateUtc = today;
            user.FocusXpToday = 0;
        }

        var xp = Math.Min(_opt.FocusXpPerSession, Math.Max(0, _opt.FocusDailyXpCap - user.FocusXpToday));
        ProgressionLogic.EnsureCurrentWeek(user, today);
        ProgressionLogic.UpdateStreak(user, today); // looking after the mind keeps the streak too
        user.FocusXpToday += xp;
        user.Xp += xp;
        user.WeeklyXp += xp;
        user.Level = ProgressionLogic.LevelForXp(user.Xp);
        await achievements.EvaluateAsync(user, ct);
        await db.SaveChangesAsync(ct);

        return new FocusResultDto(
            xp, Math.Max(0, _opt.FocusDailyXpCap - user.FocusXpToday),
            new StreakDto(user.StreakDays, user.BestStreakDays, user.LastActivityDateUtc == today),
            ProfileMapper.ToDto(user, _opt, now));
    }
}
