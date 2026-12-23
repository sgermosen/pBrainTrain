using BrainTrain.Domain;

namespace BrainTrain.Api.Services;

public static class ProfileMapper
{
    /// <param name="today">The game day of <paramref name="nowUtc"/> (<see cref="GameClock.DayOf"/>).</param>
    public static ProfileDto ToDto(User user, GameOptions opt, DateTime nowUtc, DateOnly today)
    {
        var (maxLives, regen) = ProgressionLogic.LivesParams(user, opt, nowUtc);
        var (lives, _, secs) = ProgressionLogic.ComputeLives(
            user.Lives, user.LivesUpdatedAtUtc, nowUtc, maxLives, regen);

        var levelFloor = ProgressionLogic.XpForLevel(user.Level);
        var nextLevel = ProgressionLogic.XpForLevel(user.Level + 1);
        var isPremium = ProgressionLogic.IsPremium(user, nowUtc);
        // League and XP of THIS week: the row of a player who has not played yet still has last week's.
        var (leagueTier, weeklyXp) = ProgressionLogic.EffectiveLeague(user, today);

        return new ProfileDto(
            user.Id, user.DisplayName, user.AvatarCode, user.IsGuest, user.Email,
            user.Xp, user.Level,
            XpIntoLevel: user.Xp - levelFloor,
            XpForNextLevel: nextLevel - levelFloor,
            user.Coins,
            new LivesDto(lives, maxLives, secs),
            new StreakDto(user.StreakDays, user.BestStreakDays,
                ActiveToday: !ProgressionLogic.IsNewDay(user.LastActivityDateUtc, today)),
            weeklyXp,
            new TotalsDto(user.TotalAnswered, user.TotalCorrect, user.SessionsCompleted,
                user.PerfectSessions, user.DailyChallengesCompleted),
            IsPremium: isPremium,
            PremiumUntilUtc: isPremium ? user.PremiumUntilUtc : null,
            ShowAds: !isPremium,
            LeagueTier: leagueTier,
            LeagueName: ProgressionLogic.LeagueNames[leagueTier],
            Calibrated: user.CalibratedAtUtc is not null);
    }
}
