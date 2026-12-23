using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BrainTrain.Api.Services;

/// <summary>
/// Duelos asíncronos 1v1: crear (con código para compartir o abierto al
/// público), unirse y listar. El puntaje lo registra GameService al enviar la
/// partida (<see cref="RecordScoreAsync"/>); el ganador recibe un bonus de XP.
///
/// Expiración y abandono se evalúan de forma perezosa, sin jobs, al listar, unirse,
/// emparejar y enviar (reglas en <see cref="DuelRules"/>):
///  • esperando rival más de Duels:WaitingExpiryHours (48 h) → Expired;
///  • quien no envía su partida dentro de su ventana de sesión pierde por abandono (puntaje 0)
///    y el otro se lleva el bono; si nadie envía → Expired sin bono.
///
/// Vidas: crear o unirse cuesta una vida y NO se reembolsa, ni si el duelo expira o el rival
/// abandona. La partida del duelo ya otorga al enviarse su XP, monedas y racha normales (la
/// vida pagó esa partida, como cualquier otra), y quien no la envía la pierde igual que al
/// abandonar una partida normal. Reembolsar abriría la puerta a jugar gratis creando duelos
/// que nadie acepta.
/// </summary>
public sealed class DuelService(
    AppDbContext db,
    QuestionCatalog catalog,
    RewardService rewards,
    GameClock clock,
    IOptions<GameOptions> options,
    IOptions<DuelOptions> duelOptions)
{
    public const int WinnerBonusXp = 20;
    /// <summary>Sin 0/O ni 1/I/L, que se confunden al dictarlos o copiarlos (también el código del portal).</summary>
    public const string CodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    private readonly GameOptions _opt = options.Value;
    private readonly TimeSpan _waitingExpiry = TimeSpan.FromHours(duelOptions.Value.WaitingExpiryHours);

    /// <summary>La misma ventana que produce session_expired al enviar la partida.</summary>
    private TimeSpan SessionWindow => TimeSpan.FromMinutes(_opt.SessionExpiryMinutes);

    public Task<DuelStartResponse> CreateAsync(long userId, bool openToPublic, CancellationToken ct) =>
        ConcurrencyRetry.RunAsync(db, () => CreateOnceAsync(userId, openToPublic, ct), ct);

    private async Task<DuelStartResponse> CreateOnceAsync(long userId, bool openToPublic, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var user = await SpendLifeAsync(userId, now, ct);
        var snap = await catalog.GetAsync(ct);
        var ids = GameService.PickQuestions(snap, snap.AllQuestionIds, _opt.QuestionsPerSession, 2.5, Random.Shared);

        var duel = new Duel
        {
            Id = Guid.NewGuid(),
            Code = GenerateCode(),
            ChallengerUserId = userId,
            QuestionIdsCsv = string.Join(',', ids),
            TotalCount = ids.Length,
            IsOpenToPublic = openToPublic,
            Status = DuelStatus.WaitingOpponent,
            CreatedAtUtc = now // = inicio de la partida del retador (misma marca que su sesión)
        };
        db.Duels.Add(duel);

        var session = NewSession(userId, duel, now);
        db.GameSessions.Add(session);
        await db.SaveChangesAsync(ct);

        return await BuildStartResponseAsync(duel, session, user, snap, ct);
    }

    public Task<DuelStartResponse> JoinByCodeAsync(long userId, string code, CancellationToken ct) =>
        ConcurrencyRetry.RunAsync(db, () => JoinByCodeOnceAsync(userId, code, ct), ct);

    private async Task<DuelStartResponse> JoinByCodeOnceAsync(long userId, string code, CancellationToken ct)
    {
        code = (code ?? "").Trim().ToUpperInvariant();
        var duel = await db.Duels.FirstOrDefaultAsync(d => d.Code == code, ct)
                   ?? throw new GameError(404, "duel_not_found", "No existe un duelo con ese código.");

        var now = clock.UtcNow;
        if (await SettleAsync(duel, now, ct))
            await db.SaveChangesAsync(ct); // keeps the closing even if joining is then rejected
        return await JoinAsync(userId, duel, now, ct);
    }

    /// <summary>
    /// Random match: gets into the oldest public duel that can still be played (never one's own nor an
    /// expired one) or opens a new public one. If somebody else gets into it first, it looks again.
    /// </summary>
    public Task<DuelStartResponse> JoinRandomAsync(long userId, CancellationToken ct) =>
        ConcurrencyRetry.RunAsync(db, () => JoinRandomOnceAsync(userId, ct), ct);

    private async Task<DuelStartResponse> JoinRandomOnceAsync(long userId, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var waitingCutoff = now - _waitingExpiry;
        var sessionCutoff = now - SessionWindow;

        // Perezoso: cierra de una vez los públicos que ya no se pueden jugar (mismas reglas que
        // DuelRules para WaitingOpponent: plazo de espera vencido, retador que abandonó o que
        // borró su cuenta).
        await db.Duels
            .Where(d => d.IsOpenToPublic && d.Status == DuelStatus.WaitingOpponent
                        && (d.CreatedAtUtc < waitingCutoff
                            || d.ChallengerUserId == null
                            || (d.ChallengerScore == null && d.CreatedAtUtc < sessionCutoff)))
            .ExecuteUpdateAsync(s => s
                .SetProperty(d => d.Status, DuelStatus.Expired)
                .SetProperty(d => d.CompletedAtUtc, (DateTime?)now), ct);

        var open = await db.Duels
            .Where(d => d.IsOpenToPublic && d.Status == DuelStatus.WaitingOpponent
                        && d.ChallengerUserId != null && d.ChallengerUserId != userId
                        && d.CreatedAtUtc >= waitingCutoff
                        && (d.ChallengerScore != null || d.CreatedAtUtc >= sessionCutoff))
            .OrderBy(d => d.CreatedAtUtc)
            .FirstOrDefaultAsync(ct);

        return open is null
            ? await CreateOnceAsync(userId, openToPublic: true, ct)
            : await JoinAsync(userId, open, now, ct);
    }

    private async Task<DuelStartResponse> JoinAsync(long userId, Duel duel, DateTime now, CancellationToken ct)
    {
        if (duel.ChallengerUserId == userId)
            throw new GameError(409, "own_duel", "No puedes jugar contra ti. Comparte el código 😉");
        if (duel.Status == DuelStatus.Expired)
            throw new GameError(409, "duel_expired", "Ese duelo ya expiró. ¡Crea uno nuevo!");
        if (duel.Status != DuelStatus.WaitingOpponent)
            throw new GameError(409, "duel_taken", "Ese duelo ya tiene rival.");

        var user = await SpendLifeAsync(userId, now, ct);
        duel.OpponentUserId = userId;
        duel.OpponentJoinedAtUtc = now; // = inicio de la partida del rival (misma marca que su sesión)
        duel.Status = DuelStatus.InProgress;

        var session = NewSession(userId, duel, now);
        db.GameSessions.Add(session);
        await db.SaveChangesAsync(ct);

        var snap = await catalog.GetAsync(ct);
        return await BuildStartResponseAsync(duel, session, user, snap, ct);
    }

    public Task<List<DuelDto>> MineAsync(long userId, CancellationToken ct) =>
        ConcurrencyRetry.RunAsync(db, () => MineOnceAsync(userId, ct), ct);

    private async Task<List<DuelDto>> MineOnceAsync(long userId, CancellationToken ct)
    {
        var duels = await db.Duels
            .Include(d => d.Challenger)
            .Include(d => d.Opponent)
            .Where(d => d.ChallengerUserId == userId || d.OpponentUserId == userId)
            .OrderByDescending(d => d.CreatedAtUtc)
            .Take(20)
            .ToListAsync(ct);

        // Perezoso: cierra los vencidos y los abandonados antes de mostrarlos.
        var now = clock.UtcNow;
        var changed = false;
        foreach (var duel in duels)
            changed |= await SettleAsync(duel, now, ct);
        if (changed)
            await db.SaveChangesAsync(ct);

        return duels.Select(d => ToDto(d, userId)).ToList();
    }

    /// <summary>
    /// Stores the score of a player who submits their game of a duel, and closes the duel if that decides it
    /// (both have submitted, or the other one had abandoned). Returns the bonus XP won by THIS player, for
    /// GameService to pay in the same reward as the game; a rival who wins is paid here. Does not save.
    /// </summary>
    internal async Task<int> RecordScoreAsync(Guid duelId, long userId, int score, DateTime now, CancellationToken ct)
    {
        var duel = await db.Duels.FirstOrDefaultAsync(d => d.Id == duelId, ct);
        if (duel is null || duel.Status is DuelStatus.Complete or DuelStatus.Expired)
            return 0;

        if (duel.ChallengerUserId == userId) duel.ChallengerScore = score;
        else if (duel.OpponentUserId == userId) duel.OpponentScore = score;
        else return 0;

        var (_, winnerId) = Settle(duel, now);
        if (winnerId == userId)
            return WinnerBonusXp;
        await PayWinnerAsync(winnerId, now, ct);
        return 0;
    }

    /// <summary>Closes a duel that is already decided and pays its winner; true if it was. Does not save.</summary>
    private async Task<bool> SettleAsync(Duel duel, DateTime now, CancellationToken ct)
    {
        var (closed, winnerId) = Settle(duel, now);
        await PayWinnerAsync(winnerId, now, ct);
        return closed;
    }

    /// <summary>Applies the verdict of <see cref="DuelRules"/>. A draw and an expired duel have no winner.</summary>
    private (bool Closed, long? WinnerId) Settle(Duel duel, DateTime now)
    {
        switch (DuelRules.Evaluate(duel, now, _waitingExpiry, SessionWindow))
        {
            case DuelVerdict.Expire:
                return Close(DuelStatus.Expired, winnerId: null);

            case DuelVerdict.Complete:
                var difference = duel.ChallengerScore!.Value - duel.OpponentScore!.Value;
                return Close(DuelStatus.Complete,
                    winnerId: difference == 0 ? null : difference > 0 ? duel.ChallengerUserId : duel.OpponentUserId);

            case DuelVerdict.ChallengerAbandoned:
                duel.ChallengerScore = 0;
                return Close(DuelStatus.Complete, winnerId: duel.OpponentUserId);

            case DuelVerdict.OpponentAbandoned:
                duel.OpponentScore = 0;
                return Close(DuelStatus.Complete, winnerId: duel.ChallengerUserId);

            default:
                return (false, null);
        }

        (bool, long?) Close(DuelStatus status, long? winnerId)
        {
            duel.Status = status;
            duel.CompletedAtUtc = now;
            return (true, winnerId);
        }
    }

    private async Task PayWinnerAsync(long? winnerId, DateTime now, CancellationToken ct)
    {
        if (winnerId is { } id && await db.Users.FindAsync([id], ct) is { } winner)
            await rewards.GrantAsync(winner, WinnerBonusXp, coins: 0, now, ct);
    }

    public static DuelDto ToDto(Duel d, long viewerId)
    {
        var iAmChallenger = d.ChallengerUserId == viewerId;
        return new DuelDto(
            d.Id, d.Code, d.Status,
            // Quien borró su cuenta queda en null: los demás lo ven como "Jugador eliminado".
            ChallengerName: d.ChallengerUserId is null ? DisplayNames.DeletedPlayer : d.Challenger?.DisplayName ?? "?",
            OpponentName: d.OpponentUserId is not null ? d.Opponent?.DisplayName
                : DuelRules.HadOpponent(d) ? DisplayNames.DeletedPlayer : null,
            MyScore: iAmChallenger ? d.ChallengerScore : d.OpponentScore,
            TheirScore: iAmChallenger ? d.OpponentScore : d.ChallengerScore,
            IAmChallenger: iAmChallenger,
            TotalCount: d.TotalCount,
            CreatedAtUtc: d.CreatedAtUtc);
    }

    // ------------------------------------------------------------- helpers
    private async Task<User> SpendLifeAsync(long userId, DateTime now, CancellationToken ct)
    {
        var user = await db.Users.FindAsync([userId], ct)
                   ?? throw new GameError(401, "user_not_found", "Usuario no encontrado.");
        var (maxLives, regen) = ProgressionLogic.LivesParams(user, _opt, now);
        var (lives, anchor, _) = ProgressionLogic.ComputeLives(user.Lives, user.LivesUpdatedAtUtc, now, maxLives, regen);
        if (lives <= 0)
            throw new GameError(409, "no_lives", "Sin vidas. Espera la recarga, canjea monedas o visita la tienda.");
        user.Lives = lives - 1;
        user.LivesUpdatedAtUtc = user.Lives >= maxLives ? now : anchor;
        return user;
    }

    private static GameSession NewSession(long userId, Duel duel, DateTime now) => new()
    {
        Id = Guid.NewGuid(),
        UserId = userId,
        Mode = GameMode.Duel,
        DuelId = duel.Id,
        QuestionIdsCsv = duel.QuestionIdsCsv,
        StartedAtUtc = now,
        TotalCount = duel.TotalCount
    };

    private async Task<DuelStartResponse> BuildStartResponseAsync(
        Duel duel, GameSession session, User user, CatalogSnapshot snap, CancellationToken ct)
    {
        // Carga nombres para el DTO (challenger/opponent pueden ser el propio user).
        var loaded = await db.Duels.AsNoTracking()
            .Include(d => d.Challenger).Include(d => d.Opponent)
            .FirstAsync(d => d.Id == duel.Id, ct);

        var now = clock.UtcNow;
        var (maxLives, regen) = ProgressionLogic.LivesParams(user, _opt, now);
        var (lives, _, secs) = ProgressionLogic.ComputeLives(user.Lives, user.LivesUpdatedAtUtc, now, maxLives, regen);

        var questions = GameService.ParseIds(duel.QuestionIdsCsv)
            .Where(snap.QuestionsById.ContainsKey)
            .Select(i => snap.QuestionsById[i].ToDto()).ToList();

        return new DuelStartResponse(ToDto(loaded, user.Id), session.Id, questions,
            new LivesDto(lives, maxLives, secs));
    }

    private string GenerateCode()
    {
        Span<char> chars = stackalloc char[6];
        for (var i = 0; i < 6; i++)
            chars[i] = CodeAlphabet[Random.Shared.Next(CodeAlphabet.Length)];
        return new string(chars);
    }
}
