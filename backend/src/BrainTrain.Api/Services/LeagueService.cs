using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BrainTrain.Api.Services;

/// <summary>
/// Ligas por divisiones y leaderboard semanal. Una división = los jugadores de la misma liga
/// (LeagueTier) que sumaron XP en la semana actual; sin cohortes ni jobs: la liga se evalúa
/// perezosamente al cerrar la semana (<see cref="ProgressionLogic.EnsureCurrentWeek"/>) y aquí
/// se lee su valor vigente (<see cref="ProgressionLogic.EffectiveLeague(int, int, DateOnly, DateOnly)"/>),
/// sin escribir en cada lectura. Las filas de la semana actual ya están evaluadas: cualquier
/// suma de XP pasa antes por EnsureCurrentWeek.
/// </summary>
public sealed class LeagueService(AppDbContext db)
{
    private const int TopSize = 50;

    private sealed record Viewer(int Tier, int WeeklyXp);

    /// <summary>Estado de la liga del jugador: umbrales para subir/no bajar, cierre y puesto en su división.</summary>
    public async Task<LeagueStatusDto> StatusAsync(long userId, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var week = ProgressionLogic.WeekStart(today);
        var me = await ViewerAsync(userId, today, ct)
                 ?? throw new GameError(401, "user_not_found", "Usuario no encontrado.");

        var division = Division(week, me.Tier);
        var ahead = await division.CountAsync(u => u.WeeklyXp > me.WeeklyXp, ct);
        var active = await division.CountAsync(u => u.WeeklyXp > 0, ct);
        var topTier = ProgressionLogic.LeagueNames.Length - 1;

        return new LeagueStatusDto(
            me.Tier,
            ProgressionLogic.LeagueNames[me.Tier],
            me.WeeklyXp,
            PromoteAtXp: me.Tier < topTier ? ProgressionLogic.LeaguePromoteXp[me.Tier] : null,
            NextTierName: me.Tier < topTier ? ProgressionLogic.LeagueNames[me.Tier + 1] : null,
            StayXp: ProgressionLogic.LeagueStayXp[me.Tier],
            WeekEndsUtc: ProgressionLogic.WeekEndsUtc(today),
            // Empates comparten puesto (1 + los que tienen más XP), como MyRank del leaderboard.
            RankInDivision: ahead + 1,
            // Con 0 XP esta semana aún no figura entre los activos, pero cuenta como jugador de la división.
            DivisionPlayers: active + (me.WeeklyXp > 0 ? 0 : 1));
    }

    /// <summary>
    /// Top 50 de la semana: global, o solo la división del jugador (<paramref name="divisionOnly"/>,
    /// exige sesión). MyRank es null si el jugador no sumó XP esta semana.
    /// </summary>
    public async Task<LeaderboardDto> WeeklyAsync(long? viewerId, bool divisionOnly, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var week = ProgressionLogic.WeekStart(today);
        var me = viewerId is { } id ? await ViewerAsync(id, today, ct) : null;

        IQueryable<User> scope;
        if (divisionOnly)
        {
            if (me is null)
                throw new GameError(401, "user_not_found", "Usuario no encontrado.");
            scope = Division(week, me.Tier);
        }
        else
        {
            scope = db.Users.AsNoTracking().Where(u => u.WeekStartUtc == week);
        }

        // Usa los índices (WeekStartUtc[, LeagueTier], WeeklyXp DESC).
        var top = await scope
            .Where(u => u.WeeklyXp > 0)
            .OrderByDescending(u => u.WeeklyXp).ThenBy(u => u.Id)
            .Take(TopSize)
            .Select(u => new { u.DisplayName, u.AvatarCode, u.WeeklyXp, u.Level })
            .ToListAsync(ct);
        var entries = top.Select((u, i) =>
            new LeaderboardEntryDto(i + 1, u.DisplayName, u.AvatarCode, u.WeeklyXp, u.Level)).ToList();

        int? myRank = null;
        if (me is { WeeklyXp: > 0 })
            myRank = 1 + await scope.CountAsync(u => u.WeeklyXp > me.WeeklyXp, ct);

        return new LeaderboardDto(entries, myRank, me?.WeeklyXp ?? 0);
    }

    private IQueryable<User> Division(DateOnly week, int tier) =>
        db.Users.AsNoTracking().Where(u => u.WeekStartUtc == week && u.LeagueTier == tier);

    private async Task<Viewer?> ViewerAsync(long userId, DateOnly today, CancellationToken ct)
    {
        var row = await db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.LeagueTier, u.WeeklyXp, u.WeekStartUtc })
            .FirstOrDefaultAsync(ct);
        if (row is null) return null;
        var (tier, xp) = ProgressionLogic.EffectiveLeague(row.LeagueTier, row.WeeklyXp, row.WeekStartUtc, today);
        return new Viewer(tier, xp);
    }
}
