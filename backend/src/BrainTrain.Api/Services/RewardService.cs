using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BrainTrain.Api.Services;

/// <summary>
/// Gives players what they earn. Games, training, focus sessions, quests and duels all pay through here, so
/// a level is worth the same coins and an achievement arrives at once wherever the XP came from.
/// </summary>
public sealed class RewardService(
    AppDbContext db, AchievementService achievements, GameClock clock, IOptions<GameOptions> options)
{
    /// <summary>
    /// Pays XP and coins to a tracked player, with the level-ups and achievements that follow. Call it when the
    /// counters of the activity are up to date: they decide the achievements. It does not save, so that the
    /// reward is stored together with what earned it.
    /// </summary>
    public async Task<Reward> GrantAsync(
        User user, int xp, int coins, DateTime now, CancellationToken ct, bool forLeague = true)
    {
        ProgressionLogic.EnsureCurrentWeek(user, clock.DayOf(now));

        // Local, and not the result of the queries: it includes what this operation has changed and not saved
        // yet, such as the answers of the game that is being paid or an achievement of an earlier reward.
        await db.UserAchievements.Where(ua => ua.UserId == user.Id).LoadAsync(ct);
        var owned = db.UserAchievements.Local.Where(ua => ua.UserId == user.Id).Select(ua => ua.AchievementId).ToHashSet();
        var locked = (await achievements.GetCatalogAsync(ct)).Where(a => !owned.Contains(a.Id)).ToList();

        var correctByCategory = new Dictionary<int, int>();
        if (locked.Exists(a => a.CriteriaType == AchievementCriteria.CategoryCorrect))
        {
            await db.UserCategoryStats.Where(s => s.UserId == user.Id).LoadAsync(ct);
            correctByCategory = db.UserCategoryStats.Local.Where(s => s.UserId == user.Id)
                .ToDictionary(s => s.CategoryId, s => s.Correct);
        }

        var reward = RewardRules.Grant(user, xp, coins, options.Value.LevelUpCoins, locked, correctByCategory, forLeague);
        db.UserAchievements.AddRange(reward.Unlocked.Select(a =>
            new UserAchievement { UserId = user.Id, AchievementId = a.Id, UnlockedAtUtc = now }));
        return reward;
    }
}
