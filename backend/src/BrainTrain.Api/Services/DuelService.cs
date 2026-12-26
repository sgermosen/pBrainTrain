using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BrainTrain.Api.Services;

/// <summary>
/// Asynchronous 1v1 duels: create (with a code to share or open to everybody), join and list. GameService
/// stores the score when the game is submitted (<see cref="RecordScoreAsync"/>); the winner gets bonus XP.
///
/// The challenger plays first. Until they have a score nobody can join, by code or at random, and they are not
/// even given the code: whoever joined and submitted first would get every right answer, and could pass them on.
///
/// Expiry and abandonment are applied lazily, without jobs, when a duel is listed, joined, matched or played
/// (rules in <see cref="DuelRules"/>):
///  • the challenger does not submit within their session window, or nobody joins in Duels:WaitingExpiryHours
///    (48 h) → Expired, without a bonus;
///  • the rival does not submit within their session window → loses with a 0 and the challenger gets the bonus.
///
/// Lives: creating or joining costs one, which is NOT refunded if the duel expires or the rival abandons it.
/// The game of a duel already gives its normal XP, coins and streak when it is submitted, so the life paid
/// for that game like for any other, and not submitting it loses it like any abandoned game. A refund would
/// let people play for free by creating duels that nobody accepts.
///
/// League: whoever has played a duel has seen its answers. So that two accounts cannot climb by passing them on, only
/// their first duel of the day counts for it: from the second on, what the rival earns and the bonus are XP for the
/// level and not for the league.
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
    /// <summary>Without 0/O and 1/I/L, which are mixed up when said or copied (the code of the portal too).</summary>
    public const string CodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    private readonly GameOptions _opt = options.Value;
    private readonly TimeSpan _waitingExpiry = TimeSpan.FromHours(duelOptions.Value.WaitingExpiryHours);

    /// <summary>The same window that gives session_expired when a game is submitted.</summary>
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
            CreatedAtUtc = now // also the start of the challenger's game: the same instant as the session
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
        var duel = await db.Duels.FirstOrDefaultAsync(d => d.Code == code && d.ChallengerScore != null, ct)
                   ?? throw new GameError(404, "duel_not_found", "No existe un duelo con ese código.");

        var now = clock.UtcNow;
        if (await SettleAsync(duel, now, ct))
            await db.SaveChangesAsync(ct); // keeps the closing even if joining is then rejected
        return await JoinAsync(userId, duel, now, ct);
    }

    /// <summary>
    /// Random match: gets into the oldest public duel that is waiting for a rival (never one's own) or opens a
    /// new one. If somebody else gets into it first, it looks again.
    /// </summary>
    public Task<DuelStartResponse> JoinRandomAsync(long userId, CancellationToken ct) =>
        ConcurrencyRetry.RunAsync(db, () => JoinRandomOnceAsync(userId, ct), ct);

    private async Task<DuelStartResponse> JoinRandomOnceAsync(long userId, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var waitingCutoff = now - _waitingExpiry;
        var sessionCutoff = now - SessionWindow;

        // Closes the public duels that can no longer be played, with the rules of DuelRules for
        // WaitingOpponent: the wait is over, or the challenger abandoned it or deleted the account.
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
                        && d.ChallengerScore != null && d.ChallengerUserId != userId)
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
        duel.OpponentJoinedAtUtc = now; // also the start of the rival's game: the same instant as the session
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

        // Closes the expired and the abandoned ones before showing them.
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
    /// GameService to pay in the same reward as the game, and whether that reward counts for the league; a rival who
    /// wins is paid here. Does not save.
    /// </summary>
    internal async Task<(int BonusXp, bool ForLeague)> RecordScoreAsync(
        Guid duelId, long userId, int score, DateTime now, CancellationToken ct)
    {
        var duel = await db.Duels.FirstOrDefaultAsync(d => d.Id == duelId, ct);
        if (duel is null || duel.Status is DuelStatus.Complete or DuelStatus.Expired)
            return (0, true);

        if (duel.ChallengerUserId == userId) duel.ChallengerScore = score;
        else if (duel.OpponentUserId == userId) duel.OpponentScore = score;
        else return (0, true);

        var (_, winnerId) = Settle(duel, now);
        var forLeague = await IsFirstOfTheDayAsync(duel, ct);
        if (winnerId == userId)
            return (WinnerBonusXp, forLeague);
        await PayWinnerAsync(winnerId, forLeague, now, ct);
        return (0, forLeague);
    }

    /// <summary>Closes a duel that is already decided and pays its winner; true if it was. Does not save.</summary>
    private async Task<bool> SettleAsync(Duel duel, DateTime now, CancellationToken ct)
    {
        var (closed, winnerId) = Settle(duel, now);
        if (winnerId is not null)
            await PayWinnerAsync(winnerId, await IsFirstOfTheDayAsync(duel, ct), now, ct);
        return closed;
    }

    /// <summary>
    /// Whether it is the first duel between these two, whoever made it, that a rival joined that day. The end of a duel
    /// does not say it: several can be closed at the same time, and one that was abandoned is closed days later.
    /// </summary>
    private async Task<bool> IsFirstOfTheDayAsync(Duel duel, CancellationToken ct)
    {
        if (duel.ChallengerUserId is not { } one || duel.OpponentUserId is not { } other || duel.OpponentJoinedAtUtc is not { } joined)
            return true;
        var startOfDay = clock.DayStartUtc(clock.DayOf(joined));
        return !await db.Duels.AnyAsync(d =>
            ((d.ChallengerUserId == one && d.OpponentUserId == other) || (d.ChallengerUserId == other && d.OpponentUserId == one))
            && d.OpponentJoinedAtUtc >= startOfDay && d.OpponentJoinedAtUtc < joined, ct);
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

    private async Task PayWinnerAsync(long? winnerId, bool forLeague, DateTime now, CancellationToken ct)
    {
        if (winnerId is { } id && await db.Users.FindAsync([id], ct) is { } winner)
            await rewards.GrantAsync(winner, WinnerBonusXp, coins: 0, now, ct, forLeague);
    }

    public static DuelDto ToDto(Duel d, long viewerId)
    {
        var iAmChallenger = d.ChallengerUserId == viewerId;
        return new DuelDto(
            d.Id, Code: d.ChallengerScore is null ? null : d.Code, d.Status,
            // Whoever deleted their account is null: the others see "Jugador eliminado".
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
        // With the names of both players.
        var loaded = await db.Duels.AsNoTracking()
            .Include(d => d.Challenger).Include(d => d.Opponent)
            .FirstAsync(d => d.Id == duel.Id, ct);

        var now = clock.UtcNow;
        var (maxLives, regen) = ProgressionLogic.LivesParams(user, _opt, now);
        var (lives, _, secs) = ProgressionLogic.ComputeLives(user.Lives, user.LivesUpdatedAtUtc, now, maxLives, regen);

        var questions = GameService.ParseIds(duel.QuestionIdsCsv)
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
