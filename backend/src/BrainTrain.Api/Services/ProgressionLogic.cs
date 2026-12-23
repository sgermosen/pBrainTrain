using BrainTrain.Domain;

namespace BrainTrain.Api.Services;

/// <summary>
/// Reglas puras de progresión (sin IO): curva de niveles, vidas con
/// regeneración perezosa, rachas y semanas de leaderboard.
/// Mantenerlas puras permite testearlas de forma exhaustiva y barata.
/// </summary>
public static class ProgressionLogic
{
    /// <summary>XP total acumulado necesario para alcanzar el nivel <paramref name="level"/> (nivel 1 = 0 XP).</summary>
    public static int XpForLevel(int level) => 50 * (level - 1) * level;

    /// <summary>Nivel correspondiente a un XP acumulado. Curva suave: 100, 300, 600, 1000…</summary>
    public static int LevelForXp(int xp)
    {
        if (xp <= 0) return 1;
        return (int)Math.Floor((50d + Math.Sqrt(2500d + 200d * xp)) / 100d);
    }

    /// <summary>
    /// Calcula las vidas efectivas de un usuario en <paramref name="nowUtc"/> aplicando
    /// regeneración perezosa (1 vida cada <paramref name="regenMinutes"/> hasta <paramref name="maxLives"/>).
    /// Devuelve además el nuevo "ancla" temporal y los segundos hasta la próxima vida.
    /// Las vidas compradas pueden superar el máximo: por encima del tope no se regenera ni caduca.
    /// </summary>
    public static (int Lives, DateTime AnchorUtc, int SecondsToNext) ComputeLives(
        int storedLives, DateTime storedAnchorUtc, DateTime nowUtc, int maxLives, int regenMinutes)
    {
        if (storedLives >= maxLives)
            return (storedLives, nowUtc, 0);

        var regen = TimeSpan.FromMinutes(regenMinutes);
        var elapsed = nowUtc - storedAnchorUtc;
        if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;

        var gained = (int)(elapsed.Ticks / regen.Ticks);
        var lives = Math.Min(maxLives, storedLives + gained);
        if (lives >= maxLives)
            return (lives, nowUtc, 0);

        var leftover = TimeSpan.FromTicks(elapsed.Ticks % regen.Ticks);
        var anchor = nowUtc - leftover;
        var secondsToNext = (int)Math.Ceiling((regen - leftover).TotalSeconds);
        return (lives, anchor, secondsToNext);
    }

    /// <summary>¿La membresía Premium está activa en este momento?</summary>
    public static bool IsPremium(User user, DateTime nowUtc) =>
        user.PremiumUntilUtc is { } until && until > nowUtc;

    /// <summary>Parámetros de vidas efectivos según membresía (Premium: más tope y regeneración más rápida).</summary>
    public static (int MaxLives, int RegenMinutes) LivesParams(User user, GameOptions opt, DateTime nowUtc) =>
        IsPremium(user, nowUtc)
            ? (opt.PremiumMaxLives, opt.PremiumLifeRegenMinutes)
            : (opt.MaxLives, opt.LifeRegenMinutes);

    // The days below are days of the game (GameClock), whatever the "Utc" in the names of the columns says.

    /// <summary>
    /// Is <paramref name="today"/> a later day than the stored one, so that what is counted per day starts
    /// again? A stored day can be ahead of today (rows from when days were UTC, a change of
    /// Game:DayOffsetHours): it has already been counted, so everything waits for it to arrive.
    /// </summary>
    public static bool IsNewDay(DateOnly? stored, DateOnly today) => stored is null || stored < today;

    /// <summary>The Monday of the week of <paramref name="date"/>.</summary>
    public static DateOnly WeekStart(DateOnly date)
    {
        var diff = ((int)date.DayOfWeek + 6) % 7; // Monday = 0 … Sunday = 6
        return date.AddDays(-diff);
    }

    /// <summary>Counts an activity of <paramref name="day"/> for the streak; true if it grew.</summary>
    public static bool UpdateStreak(User user, DateOnly day)
    {
        if (!IsNewDay(user.LastActivityDateUtc, day))
            return false;

        user.StreakDays = user.LastActivityDateUtc == day.AddDays(-1)
            ? user.StreakDays + 1
            : 1;
        user.BestStreakDays = Math.Max(user.BestStreakDays, user.StreakDays);
        user.LastActivityDateUtc = day;
        return true;
    }

    // ----- Ligas por divisiones (umbral de XP semanal, evaluación perezosa) -----
    public static readonly string[] LeagueNames = ["Bronce", "Plata", "Oro", "Diamante", "Leyenda"];
    /// <summary>XP semanal necesario para SUBIR desde el tier i.</summary>
    public static readonly int[] LeaguePromoteXp = [150, 300, 500, 800];
    /// <summary>XP semanal mínimo para NO BAJAR estando en el tier i.</summary>
    public static readonly int[] LeagueStayXp = [0, 50, 100, 150, 200];

    /// <summary>
    /// Lazy start of a new week. Closing the old one decides the league with the XP earned in it: no cohorts
    /// and no jobs, just rules like "300 XP this week to reach Oro".
    /// </summary>
    public static void EnsureCurrentWeek(User user, DateOnly today)
    {
        var week = WeekStart(today);
        if (user.WeekStartUtc >= week) return;

        (user.LeagueTier, user.WeeklyXp) = EffectiveLeague(user.LeagueTier, user.WeeklyXp, user.WeekStartUtc, today);
        user.WeekStartUtc = week;
    }

    /// <summary>
    /// The league and weekly XP that count TODAY, without changing anything: what
    /// <see cref="EnsureCurrentWeek"/> would leave. The row of a player without XP this week is still the one
    /// of the last week they played, so its pending promotion or demotion applies and this week's XP is 0.
    /// </summary>
    public static (int Tier, int WeeklyXp) EffectiveLeague(int storedTier, int storedWeeklyXp, DateOnly storedWeekStart, DateOnly today)
    {
        var tier = Math.Clamp(storedTier, 0, LeagueNames.Length - 1);
        if (storedWeekStart >= WeekStart(today))
            return (tier, storedWeeklyXp);

        if (tier < LeaguePromoteXp.Length && storedWeeklyXp >= LeaguePromoteXp[tier])
            tier++;
        else if (tier > 0 && storedWeeklyXp < LeagueStayXp[tier])
            tier--;
        return (tier, 0);
    }

    /// <inheritdoc cref="EffectiveLeague(int, int, DateOnly, DateOnly)"/>
    public static (int Tier, int WeeklyXp) EffectiveLeague(User user, DateOnly today) =>
        EffectiveLeague(user.LeagueTier, user.WeeklyXp, user.WeekStartUtc, today);

    /// <summary>Lazy reset of the counters of the daily quests.</summary>
    public static void EnsureQuestDay(User user, DateOnly today)
    {
        if (!IsNewDay(user.QuestDateUtc, today)) return;
        user.QuestDateUtc = today;
        user.SessionsToday = 0;
        user.PerfectsToday = 0;
        user.CorrectToday = 0;
        user.MinigamesToday = 0;
        user.QuestClaimedMask = 0;
    }
}
