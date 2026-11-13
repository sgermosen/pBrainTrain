using BrainTrain.Domain;

namespace BrainTrain.Api.Services;

public static class ProfileMapper
{
    public static ProfileDto ToDto(User user, GameOptions opt, DateTime nowUtc)
    {
        var (maxLives, regen) = ProgressionLogic.LivesParams(user, opt, nowUtc);
        var (lives, _, secs) = ProgressionLogic.ComputeLives(
            user.Lives, user.LivesUpdatedAtUtc, nowUtc, maxLives, regen);

        var levelFloor = ProgressionLogic.XpForLevel(user.Level);
        var nextLevel = ProgressionLogic.XpForLevel(user.Level + 1);
        var today = DateOnly.FromDateTime(nowUtc);
        var isPremium = ProgressionLogic.IsPremium(user, nowUtc);
        // Liga y XP de ESTA semana (si no jugó aún, la fila guarda la semana anterior sin evaluar).
        var (leagueTier, weeklyXp) = ProgressionLogic.EffectiveLeague(user, today);

        return new ProfileDto(
            user.Id, user.DisplayName, user.AvatarCode, user.IsGuest, user.Email,
            user.Xp, user.Level,
            XpIntoLevel: user.Xp - levelFloor,
            XpForNextLevel: nextLevel - levelFloor,
            user.Coins,
            new LivesDto(lives, maxLives, secs),
            new StreakDto(user.StreakDays, user.BestStreakDays, user.LastActivityDateUtc == today),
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
