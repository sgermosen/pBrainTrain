using BrainTrain.Domain;

namespace BrainTrain.Api.Services;

/// <param name="LevelUp">The player gained at least one level.</param>
/// <param name="LevelUpCoins">Coins paid for the levels gained, also with the XP of the achievements.</param>
/// <param name="Unlocked">The achievements that the reward completed, already paid.</param>
public sealed record Reward(bool LevelUp, int LevelUpCoins, IReadOnlyList<Achievement> Unlocked);

/// <summary>
/// The pure rules of a reward: what XP and coins do to a player, whatever they come from. The only code that
/// adds either; <see cref="RewardService"/> is the entrance for everything except purchases.
/// </summary>
public static class RewardRules
{
    /// <summary>
    /// Pays a reward and every achievement that the player has completed with it. What an achievement gives
    /// can complete another one (its XP raises the level, its coins count as earned), so it looks again after
    /// each one until nothing changes. The counters of the activity must already be up to date.
    /// </summary>
    /// <param name="locked">The achievements that the player does not have yet, in the order of the catalog.</param>
    /// <param name="correctByCategory">Right answers of the player in each category.</param>
    /// <param name="forLeague">Whether the XP counts for the league too. That of the achievements always does.</param>
    public static Reward Grant(
        User user, int xp, int coins, int coinsPerLevel,
        IEnumerable<Achievement> locked, IReadOnlyDictionary<int, int> correctByCategory, bool forLeague = true)
    {
        var levelBefore = user.Level;
        var levelUpCoins = Pay(user, xp, coins, coinsPerLevel, forLeague);

        var pending = locked.ToList();
        var unlocked = new List<Achievement>();
        while (pending.Find(a => AchievementService.ProgressFor(a, user, correctByCategory) >= a.Threshold) is { } next)
        {
            pending.Remove(next);
            unlocked.Add(next);
            levelUpCoins += Pay(user, next.XpReward, next.CoinReward, coinsPerLevel, forLeague: true);
        }
        return new Reward(user.Level > levelBefore, levelUpCoins, unlocked);
    }

    /// <summary>
    /// Coins that the player gets without XP. A purchase uses it directly: bought coins count as earned, but
    /// complete no achievement on the spot, which a refund could not take back.
    /// </summary>
    public static void AddCoins(User user, int coins)
    {
        user.Coins += coins;
        user.CoinsEarnedTotal += coins;
    }

    /// <summary>Adds XP and coins, and the coins of each level gained with them, which it returns.</summary>
    private static int Pay(User user, int xp, int coins, int coinsPerLevel, bool forLeague)
    {
        user.Xp += xp;
        if (forLeague) user.WeeklyXp += xp;
        var level = ProgressionLogic.LevelForXp(user.Xp);
        var levelUpCoins = Math.Max(0, level - user.Level) * coinsPerLevel;
        user.Level = level;
        AddCoins(user, coins + levelUpCoins);
        return levelUpCoins;
    }
}
