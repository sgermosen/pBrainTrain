using System.Globalization;

namespace BrainTrain.App.Core;

/// <summary>
/// Textos de la liga semanal a partir de <see cref="LeagueStatusDto"/>: la meta para subir, el mínimo para
/// no bajar, el puesto en la división y cuánto falta para que cierre la semana. Los nombres de las ligas
/// salen del nivel (en el idioma de la app); el del servidor queda de respaldo.
/// </summary>
public static class LeagueGoals
{
    /// <summary>Nombre de la liga en el idioma de la app.</summary>
    public static string LeagueName(LeagueStatusDto league) => L.League_Name(league.Tier) ?? league.Name;

    /// <summary>Nombre de la liga siguiente (null en la más alta).</summary>
    public static string? NextLeagueName(LeagueStatusDto league) =>
        league.PromoteAtXp is null ? null : L.League_Name(league.Tier + 1) ?? league.NextTierName;

    /// <summary>¿Bajaría de liga si la semana cerrara ahora? (Bronce nunca baja.)</summary>
    public static bool AtRisk(LeagueStatusDto league) => league.StayXp > 0 && league.WeeklyXp < league.StayXp;

    /// <summary>"Gana X XP más para subir a Oro", "¡Ascenso asegurado!…" o "¡Estás en la liga más alta!".</summary>
    public static string PromotionLine(LeagueStatusDto league)
    {
        if (league.PromoteAtXp is not { } promoteAt || NextLeagueName(league) is not { } next)
            return L.League_GoalTop;
        return league.WeeklyXp >= promoteAt
            ? L.League_GoalPromoted(next)
            : L.League_GoalPromote(promoteAt - league.WeeklyXp, next);
    }

    /// <summary>"Mantén Y XP para no bajar: te faltan Z", "Ya aseguraste quedarte…" o null en Bronce (no baja).</summary>
    public static string? StayLine(LeagueStatusDto league)
    {
        if (league.StayXp <= 0)
            return null;
        return AtRisk(league)
            ? L.League_GoalStay(league.StayXp, league.StayXp - league.WeeklyXp)
            : L.League_GoalSafe;
    }

    /// <summary>
    /// La meta más importante para Home: no bajar si está en riesgo; si no, subir (o la liga más alta).
    /// </summary>
    public static string MainGoal(LeagueStatusDto league) =>
        AtRisk(league) ? StayLine(league)! : PromotionLine(league);

    /// <summary>
    /// Avance hacia la meta principal (0 a 1): hacia el mínimo si está en riesgo, si no hacia el ascenso.
    /// En la liga más alta, hacia el mínimo para seguir en ella.
    /// </summary>
    public static double Progress(LeagueStatusDto league)
    {
        var target = AtRisk(league) || league.PromoteAtXp is null ? league.StayXp : league.PromoteAtXp.Value;
        return target <= 0 ? 1 : Math.Clamp((double)league.WeeklyXp / target, 0, 1);
    }

    /// <summary>"Puesto #3 de 12 en tu división".</summary>
    public static string RankLine(LeagueStatusDto league) =>
        L.League_Rank(Math.Max(1, league.RankInDivision), Math.Max(1, league.DivisionPlayers));

    /// <summary>"La semana cierra en 2 d 5 h" (con <paramref name="nowUtc"/> para poder probarlo).</summary>
    public static string EndsLine(LeagueStatusDto league, DateTime nowUtc) =>
        L.League_EndsIn(Duration(league.WeekEndsUtc - nowUtc));

    /// <summary>Duración corta e igual en los tres idiomas: "2 d 5 h", "3 h 20 min" o "15 min".</summary>
    internal static string Duration(TimeSpan left)
    {
        if (left < TimeSpan.Zero) left = TimeSpan.Zero;
        var c = CultureInfo.InvariantCulture;
        if (left.TotalDays >= 1)
            return string.Create(c, $"{(int)left.TotalDays} d {left.Hours} h");
        if (left.TotalHours >= 1)
            return string.Create(c, $"{left.Hours} h {left.Minutes} min");
        return string.Create(c, $"{(int)Math.Ceiling(left.TotalMinutes)} min");
    }
}
