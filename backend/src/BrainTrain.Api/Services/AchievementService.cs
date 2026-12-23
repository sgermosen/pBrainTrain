using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace BrainTrain.Api.Services;

/// <summary>The catalog of achievements and how far a player is from each. <see cref="RewardService"/> unlocks them.</summary>
public sealed class AchievementService(AppDbContext db, IMemoryCache cache, IOptions<GameOptions> options)
{
    private const string Key = "achievement-catalog";

    public async Task<IReadOnlyList<Achievement>> GetCatalogAsync(CancellationToken ct)
    {
        if (cache.TryGetValue<IReadOnlyList<Achievement>>(Key, out var list) && list is not null)
            return list;

        list = await db.Achievements.AsNoTracking().OrderBy(a => a.Tier).ThenBy(a => a.Threshold).ToListAsync(ct);
        cache.Set(Key, list, TimeSpan.FromMinutes(options.Value.CatalogCacheMinutes));
        return list;
    }

    /// <summary>How much the player has of what an achievement asks for: it is completed at its Threshold.</summary>
    public static int ProgressFor(Achievement a, User u, IReadOnlyDictionary<int, int> correctByCategory) => a.CriteriaType switch
    {
        AchievementCriteria.SessionsCompleted => u.SessionsCompleted,
        AchievementCriteria.CorrectAnswers => u.TotalCorrect,
        AchievementCriteria.PerfectSessions => u.PerfectSessions,
        AchievementCriteria.StreakDays => u.BestStreakDays,
        AchievementCriteria.DailyChallengesCompleted => u.DailyChallengesCompleted,
        AchievementCriteria.LevelReached => u.Level,
        AchievementCriteria.CoinsEarned => u.CoinsEarnedTotal,
        AchievementCriteria.CategoryCorrect =>
            a.CategoryId is null ? 0 : correctByCategory.GetValueOrDefault(a.CategoryId.Value),
        _ => 0
    };
}
