using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BrainTrain.Api.Services;

public sealed class GameError(int status, string code, string message) : Exception(message)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
}

public sealed class GameService(
    AppDbContext db,
    QuestionCatalog catalog,
    RewardService rewards,
    DuelService duels,
    GameClock clock,
    IOptions<GameOptions> options)
{
    private readonly GameOptions _opt = options.Value;

    // ---------------------------------------------------------------- start
    public Task<StartGameResponse> StartAsync(long userId, StartGameRequest req, CancellationToken ct) =>
        ConcurrencyRetry.RunAsync(db, () => StartOnceAsync(userId, req, ct), ct);

    private async Task<StartGameResponse> StartOnceAsync(long userId, StartGameRequest req, CancellationToken ct)
    {
        var user = await db.Users.FindAsync([userId], ct)
                   ?? throw new GameError(401, "user_not_found", "Usuario no encontrado.");

        var now = clock.UtcNow;
        var snap = await catalog.GetAsync(ct);

        if (req.Mode == GameMode.Daily)
            return await StartDailyAsync(user, snap, now, ct);
        if (req.Mode == GameMode.Calibration)
            return await StartCalibrationAsync(user, snap, now, ct);
        if (req.Mode == GameMode.Duel)
            throw new GameError(400, "use_duel_endpoints", "Los duelos se inician en /api/v1/duels.");

        // Las partidas normales consumen 1 vida (combustible).
        var (maxLives, regen) = ProgressionLogic.LivesParams(user, _opt, now);
        var (lives, anchor, _) = ProgressionLogic.ComputeLives(
            user.Lives, user.LivesUpdatedAtUtc, now, maxLives, regen);
        if (lives <= 0)
            throw new GameError(409, "no_lives", "Sin vidas. Espera la recarga, canjea monedas o visita la tienda.");

        user.Lives = lives - 1;
        user.LivesUpdatedAtUtc = user.Lives >= maxLives ? now : anchor;

        int[] pool;
        if (req.Mode == GameMode.Category)
        {
            if (req.CategoryId is null || !snap.QuestionIdsByCategory.TryGetValue(req.CategoryId.Value, out pool!))
                throw new GameError(400, "bad_category", "Categoría inválida.");
        }
        else
        {
            pool = snap.AllQuestionIds;
        }

        var difficultyCenter = await AdaptiveDifficultyCenterAsync(user.Id, req.CategoryId, ct);
        var ids = PickQuestions(snap, pool, _opt.QuestionsPerSession, difficultyCenter, Random.Shared);

        var session = new GameSession
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            Mode = req.Mode,
            CategoryId = req.CategoryId,
            QuestionIdsCsv = string.Join(',', ids),
            StartedAtUtc = now,
            TotalCount = ids.Length
        };
        db.GameSessions.Add(session);
        await db.SaveChangesAsync(ct);

        var (livesNow, _, secs) = ProgressionLogic.ComputeLives(
            user.Lives, user.LivesUpdatedAtUtc, now, maxLives, regen);

        return new StartGameResponse(
            session.Id,
            ids.Select(i => snap.QuestionsById[i].ToDto()).ToList(),
            new LivesDto(livesNow, maxLives, secs));
    }

    private async Task<StartGameResponse> StartDailyAsync(User user, CatalogSnapshot snap, DateTime now, CancellationToken ct)
    {
        var today = clock.DayOf(now);
        var alreadyDone = await db.DailyChallengeEntries.AsNoTracking()
            .AnyAsync(d => d.UserId == user.Id && d.DateUtc == today, ct);
        if (alreadyDone)
            throw new GameError(409, "daily_done", "Ya completaste el reto de hoy. ¡Vuelve mañana!");

        var open = await OpenGameAsync(user.Id, GameMode.Daily, since: clock.DayStartUtc(today), ct);

        int[] ids;
        GameSession session;
        if (open is not null)
        {
            session = open;
            ids = ParseIds(open.QuestionIdsCsv);
        }
        else
        {
            ids = DailyQuestionIds(snap, today, _opt.DailyQuestions);
            session = new GameSession
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                Mode = GameMode.Daily,
                QuestionIdsCsv = string.Join(',', ids),
                StartedAtUtc = now,
                TotalCount = ids.Length
            };
            db.GameSessions.Add(session);
            await db.SaveChangesAsync(ct);
        }

        var (maxLives, regen) = ProgressionLogic.LivesParams(user, _opt, now);
        var (livesNow, _, secs) = ProgressionLogic.ComputeLives(
            user.Lives, user.LivesUpdatedAtUtc, now, maxLives, regen);

        return new StartGameResponse(
            session.Id,
            ids.Select(i => snap.QuestionsById[i].ToDto()).ToList(),
            new LivesDto(livesNow, maxLives, secs));
    }

    /// <summary>The game that the player left open, if there is one: starting again does not give another chance.</summary>
    private Task<GameSession?> OpenGameAsync(long userId, GameMode mode, DateTime since, CancellationToken ct) =>
        db.GameSessions
            .Where(s => s.UserId == userId && s.Mode == mode && s.CompletedAtUtc == null && s.StartedAtUtc >= since)
            .OrderByDescending(s => s.StartedAtUtc)
            .FirstOrDefaultAsync(ct);

    /// <summary>
    /// The first test: 10 varied questions (2 of each category) that cost no lives, once per player. It gives the
    /// adaptive difficulty and the radar their first data.
    /// </summary>
    private async Task<StartGameResponse> StartCalibrationAsync(User user, CatalogSnapshot snap, DateTime now, CancellationToken ct)
    {
        if (user.CalibratedAtUtc is not null) throw AlreadyCalibrated();

        var open = await OpenGameAsync(user.Id, GameMode.Calibration, since: now.AddMinutes(-_opt.SessionExpiryMinutes), ct);

        int[] ids;
        GameSession session;
        if (open is not null)
        {
            session = open;
            session.StartedAtUtc = now; // what was left of its hour may not be enough to finish it
            ids = ParseIds(open.QuestionIdsCsv);
        }
        else
        {
            var rng = Random.Shared;
            ids = snap.QuestionIdsByCategory.Values
                .SelectMany(pool => pool.OrderBy(_ => rng.Next()).Take(2))
                .OrderBy(_ => rng.Next())
                .Take(10)
                .ToArray();
            session = new GameSession
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                Mode = GameMode.Calibration,
                QuestionIdsCsv = string.Join(',', ids),
                StartedAtUtc = now,
                TotalCount = ids.Length
            };
            db.GameSessions.Add(session);
        }
        await db.SaveChangesAsync(ct);

        var (maxLives, regen) = ProgressionLogic.LivesParams(user, _opt, now);
        var (livesNow, _, secs) = ProgressionLogic.ComputeLives(
            user.Lives, user.LivesUpdatedAtUtc, now, maxLives, regen);

        return new StartGameResponse(
            session.Id,
            ids.Select(i => snap.QuestionsById[i].ToDto()).ToList(),
            new LivesDto(livesNow, maxLives, secs));
    }

    private static GameError AlreadyCalibrated() => new(409, "already_calibrated", "Ya hiciste tu test inicial.");

    // --------------------------------------------------------------- submit
    public Task<GameResultDto> SubmitAsync(long userId, Guid sessionId, SubmitGameRequest req, CancellationToken ct)
    {
        if (req.Answers is null || req.Answers.Contains(null!))
            throw new GameError(400, "bad_answers", "Faltan las respuestas de la partida.");
        return ConcurrencyRetry.RunAsync(db, () => SubmitOnceAsync(userId, sessionId, req, ct), ct);
    }

    private async Task<GameResultDto> SubmitOnceAsync(long userId, Guid sessionId, SubmitGameRequest req, CancellationToken ct)
    {
        var now = clock.UtcNow;
        // Before the game: with the game first, another submit of it that started and ended between the two
        // reads was paid again, because the player's version was already the new one.
        var user = await db.Users.FindAsync([userId], ct)
                   ?? throw new GameError(401, "user_not_found", "Usuario no encontrado.");

        var session = await db.GameSessions
                          .FirstOrDefaultAsync(s => s.Id == sessionId && s.UserId == userId, ct)
                      ?? throw new GameError(404, "session_not_found", "Partida no encontrada.");

        if (session.CompletedAtUtc is not null)
            throw new GameError(409, "already_submitted", "Esta partida ya fue enviada.");
        if (session.Mode == GameMode.Calibration && user.CalibratedAtUtc is not null)
            throw AlreadyCalibrated(); // two starts at the same moment leave two open tests
        if (now - session.StartedAtUtc > TimeSpan.FromMinutes(_opt.SessionExpiryMinutes))
            throw new GameError(410, "session_expired", "La partida expiró. Inicia una nueva.");
        if (now - session.StartedAtUtc < TimeSpan.FromSeconds(_opt.MinSessionSeconds))
            throw new GameError(422, "too_fast", "Respuestas demasiado rápidas.");

        var snap = await catalog.GetAsync(ct);
        var servedIds = ParseIds(session.QuestionIdsCsv);
        var servedSet = servedIds.ToHashSet();
        var answersByQuestion = new Dictionary<int, int?>();
        foreach (var a in req.Answers)
        {
            // Only answers to questions that were really served count, once each.
            if (servedSet.Contains(a.QuestionId))
                answersByQuestion.TryAdd(a.QuestionId, a.ChoiceId);
        }

        // ------ Grading, on the server: the client does not get the right answers before this ------
        var results = new List<AnswerResultDto>(servedIds.Length);
        var correct = 0;
        var xpFromAnswers = 0;
        var correctByCategory = new Dictionary<int, (int Correct, int Answered)>();

        foreach (var qid in servedIds)
        {
            if (!snap.QuestionsById.TryGetValue(qid, out var q))
                continue; // no longer in the database: there is nothing to grade it with

            answersByQuestion.TryGetValue(qid, out var choiceId);
            var wasCorrect = choiceId is not null && choiceId == q.CorrectChoiceId;
            if (wasCorrect)
            {
                correct++;
                xpFromAnswers += _opt.XpPerDifficulty * q.Difficulty;
            }

            var stat = correctByCategory.GetValueOrDefault(q.CategoryId);
            correctByCategory[q.CategoryId] = (stat.Correct + (wasCorrect ? 1 : 0), stat.Answered + 1);

            results.Add(new AnswerResultDto(qid, q.CorrectChoiceId, wasCorrect, q.Explanation, q.FunFact));
        }

        var total = results.Count;
        var isPerfect = total > 0 && correct == total;
        var isDaily = session.Mode == GameMode.Daily;

        var xp = xpFromAnswers;
        var coins = _opt.SessionCompleteCoins;
        if (isPerfect) { xp += _opt.PerfectBonusXp; coins += _opt.PerfectBonusCoins; }
        if (isDaily) { xp += _opt.DailyBonusXp; coins += _opt.DailyBonusCoins; }

        var today = clock.DayOf(now);
        // A daily challenge is of the day it was served, also when it is finished after midnight.
        var playedOn = isDaily ? clock.DayOf(session.StartedAtUtc) : today;
        if (isDaily)
        {
            var duplicate = await db.DailyChallengeEntries.AsNoTracking()
                .AnyAsync(d => d.UserId == userId && d.DateUtc == playedOn, ct);
            if (duplicate)
                throw new GameError(409, "daily_done", "Ya completaste el reto de hoy.");

            db.DailyChallengeEntries.Add(new DailyChallengeEntry
            {
                UserId = userId,
                DateUtc = playedOn,
                TotalCount = total,
                CorrectCount = correct,
                XpEarned = xp,
                CompletedAtUtc = now
            });
            user.DailyChallengesCompleted++;
        }

        // ------ The player's counters, which decide the achievements of the reward ------
        ProgressionLogic.UpdateStreak(user, playedOn);
        ProgressionLogic.EnsureQuestDay(user, today);
        user.SessionsToday++;
        if (isPerfect) user.PerfectsToday++;
        user.CorrectToday += correct;
        if (session.Mode == GameMode.Calibration)
            user.CalibratedAtUtc = now;

        user.TotalAnswered += total;
        user.TotalCorrect += correct;
        user.SessionsCompleted++;
        if (isPerfect) user.PerfectSessions++;
        await UpsertCategoryStatsAsync(userId, correctByCategory, ct);

        // ------ The reward: the game, the bonus of the duel if this submission wins it, and what follows ------
        var (duelBonusXp, forLeague) = session.DuelId is { } duelId
            ? await duels.RecordScoreAsync(duelId, userId, correct, now, ct)
            : (0, true);
        var reward = await rewards.GrantAsync(user, xp + duelBonusXp, coins, now, ct, forLeague);
        coins += reward.LevelUpCoins;

        session.CompletedAtUtc = now;
        session.CorrectCount = correct;
        session.XpEarned = xp;
        session.CoinsEarned = coins;
        session.IsPerfect = isPerfect;
        await db.SaveChangesAsync(ct);

        var profile = ProfileMapper.ToDto(user, _opt, now, today);
        return new GameResultDto(
            correct, total, xp, coins, isPerfect,
            reward.LevelUp, user.Level, profile.Streak,
            reward.Unlocked.Select(a => new UnlockedAchievementDto(
                a.Code, a.Name, a.Description, a.Emoji, a.Tier, a.XpReward, a.CoinReward)).ToList(),
            results, profile);
    }

    // -------------------------------------------------------------- helpers
    internal static int[] ParseIds(string csv) =>
        csv.Length == 0 ? [] : csv.Split(',').Select(int.Parse).ToArray();

    /// <summary>
    /// Centro de dificultad adaptativa (1..5) según la precisión del usuario:
    /// empieza fácil y sube a medida que domina — refuerzo positivo, no frustración.
    /// </summary>
    private async Task<double> AdaptiveDifficultyCenterAsync(long userId, int? categoryId, CancellationToken ct)
    {
        var q = db.UserCategoryStats.AsNoTracking().Where(s => s.UserId == userId);
        if (categoryId is not null)
            q = q.Where(s => s.CategoryId == categoryId);

        var agg = await q.GroupBy(_ => 1)
            .Select(g => new { Answered = g.Sum(s => s.Answered), Correct = g.Sum(s => s.Correct) })
            .FirstOrDefaultAsync(ct);

        if (agg is null || agg.Answered < 10) return 1.5;
        var acc = (double)agg.Correct / agg.Answered;
        return acc switch
        {
            < 0.40 => 1.5,
            < 0.60 => 2.2,
            < 0.75 => 3.0,
            < 0.88 => 3.8,
            _ => 4.4
        };
    }

    /// <summary>Muestreo aleatorio ponderado hacia la dificultad objetivo.</summary>
    internal static int[] PickQuestions(CatalogSnapshot snap, int[] pool, int count, double difficultyCenter, Random rng)
    {
        if (pool.Length <= count)
            return [.. pool.OrderBy(_ => rng.Next())];

        // Peso gaussiano alrededor del centro de dificultad; sigma amplio para variedad.
        var weighted = pool.Select(id =>
        {
            var d = snap.QuestionsById[id].Difficulty;
            var w = Math.Exp(-Math.Pow(d - difficultyCenter, 2) / (2 * 1.6 * 1.6));
            // "Sorteo exponencial" ponderado: claves aleatorias ~ Exp(w), tomamos las mayores.
            var key = Math.Pow(rng.NextDouble(), 1.0 / Math.Max(w, 1e-6));
            return (id, key);
        });
        return weighted.OrderByDescending(x => x.key).Take(count).Select(x => x.id).ToArray();
    }

    /// <summary>Set determinista del reto diario: igual para todos los jugadores del día.</summary>
    internal static int[] DailyQuestionIds(CatalogSnapshot snap, DateOnly date, int count)
    {
        var rng = new Random(date.DayNumber * 2654435761u.GetHashCode() ^ 0x5EED);
        var sorted = snap.AllQuestionIds.OrderBy(i => i).ToArray();
        return sorted.OrderBy(_ => rng.Next()).Take(Math.Min(count, sorted.Length)).ToArray();
    }

    private async Task UpsertCategoryStatsAsync(
        long userId, Dictionary<int, (int Correct, int Answered)> delta, CancellationToken ct)
    {
        if (delta.Count == 0) return;
        var ids = delta.Keys.ToArray();
        var existing = await db.UserCategoryStats
            .Where(s => s.UserId == userId && ids.Contains(s.CategoryId))
            .ToDictionaryAsync(s => s.CategoryId, ct);

        foreach (var (categoryId, d) in delta)
        {
            if (existing.TryGetValue(categoryId, out var stat))
            {
                stat.Answered += d.Answered;
                stat.Correct += d.Correct;
            }
            else
            {
                db.UserCategoryStats.Add(new UserCategoryStat
                {
                    UserId = userId,
                    CategoryId = categoryId,
                    Answered = d.Answered,
                    Correct = d.Correct
                });
            }
        }
    }
}
