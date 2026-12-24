using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BrainTrain.Api.Services;

/// <summary>Lo que hizo una pasada del seed (para el log y las pruebas).</summary>
public sealed record SeedResult(int CategoriesAdded, int QuestionsAdded, int QuestionsLinked, int AchievementsAdded);

/// <summary>
/// Sincroniza el contenido de Data/Seed con la base en cada arranque, en modo "solo agregar":
/// inserta las categorías (por slug), preguntas (por SeedKey) y logros (por código) que falten
/// y NUNCA modifica lo existente: si el admin editó o desactivó algo sembrado, gana su edición.
/// Así el contenido nuevo del seed llega también a las bases que ya existían (antes solo se
/// sembraba una base vacía y, por ejemplo, las preguntas con imagen nunca llegaban).
///
/// SeedKey de una pregunta = la clave explícita del JSON ("key") o "{categoría}-{hash}" con 16
/// hex de SHA-256 de categoría + texto normalizado + imagen (la imagen distingue preguntas de
/// texto idéntico, como los conteos de figuras). Las preguntas que ya estaban sin SeedKey
/// (bases de antes de la columna) se enlazan aquí con su entrada del seed: por esa misma
/// clave calculada o, si el admin les editó el texto, por categoría + imagen + mismas opciones
/// (solo opción múltiple, donde eso las distingue). Las creadas en el admin quedan en NULL.
/// </summary>
public static class SeedService
{
    private sealed record SeedCategory(string Slug, string Name, string Emoji, string Color, string Description);
    private sealed record SeedChoice(string Text, bool IsCorrect);
    private sealed record SeedQuestion(string Category, string Type, int Difficulty, string Text,
        List<SeedChoice> Choices, string Explanation, string? FunFact, string? ImagePath = null, string? Key = null);
    private sealed record SeedQuestionsFile(List<SeedCategory>? Categories, List<SeedQuestion>? Questions);
    private sealed record SeedAchievement(string Code, string Name, string Description, string Emoji,
        string Tier, int XpReward, int CoinReward, string CriteriaType, int Threshold, string? CategorySlug);
    private sealed record SeedAchievementsFile(List<SeedAchievement> Achievements);

    /// <summary>Una pregunta del seed con su clave (Key) y la calculada de su contenido (NaturalKey).</summary>
    private sealed record SeedEntry(SeedQuestion Question, Category Category, string Key, string NaturalKey);

    private const int MaxSeedKeyLength = 64;
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    public static async Task<SeedResult> SeedAsync(AppDbContext db, string contentRoot, ILogger logger, CancellationToken ct = default)
    {
        var seedDir = Path.Combine(contentRoot, "Data", "Seed");
        var questionsPath = Path.Combine(seedDir, "questions.es.json");
        if (!File.Exists(questionsPath))
        {
            logger.LogWarning("No se encontró {Path}; no se sincroniza el contenido inicial", questionsPath);
            return new SeedResult(0, 0, 0, 0);
        }

        var qFile = JsonSerializer.Deserialize<SeedQuestionsFile>(await File.ReadAllTextAsync(questionsPath, ct), JsonOpts)
                    ?? throw new InvalidOperationException("questions.es.json inválido");
        var seedQuestions = new List<SeedQuestion>(qFile.Questions ?? []);

        // Preguntas con imagen (opcional, generadas por tools/generate_image_questions.py).
        var imagesPath = Path.Combine(seedDir, "questions.images.es.json");
        if (File.Exists(imagesPath))
        {
            var extra = JsonSerializer.Deserialize<SeedQuestionsFile>(await File.ReadAllTextAsync(imagesPath, ct), JsonOpts);
            if (extra?.Questions is { Count: > 0 })
                seedQuestions.AddRange(extra.Questions);
        }

        // 1) Categorías que falten (por slug); se guardan primero para tener sus Ids.
        var categories = await db.Categories.ToDictionaryAsync(c => c.Slug, ct);
        var categoriesAdded = 0;
        var nextSort = categories.Count == 0 ? 0 : categories.Values.Max(c => c.SortOrder) + 1;
        foreach (var c in qFile.Categories ?? [])
        {
            if (categories.ContainsKey(c.Slug)) continue;
            var category = new Category
            {
                Slug = c.Slug, Name = c.Name, Emoji = c.Emoji, Color = c.Color,
                Description = c.Description, SortOrder = nextSort++, IsActive = true
            };
            categories[c.Slug] = category;
            db.Categories.Add(category);
            categoriesAdded++;
        }
        if (categoriesAdded > 0)
            await db.SaveChangesAsync(ct);

        // 2) Preguntas.
        var entries = BuildEntries(seedQuestions, categories, logger);
        var (questionsLinked, questionsAdded) = await SyncQuestionsAsync(db, entries, categories, logger, ct);

        // 3) Logros (por código).
        var achievementsAdded = await SyncAchievementsAsync(db, Path.Combine(seedDir, "achievements.es.json"),
            categories, logger, ct);

        var result = new SeedResult(categoriesAdded, questionsAdded, questionsLinked, achievementsAdded);
        if (result != new SeedResult(0, 0, 0, 0))
            logger.LogInformation(
                "Seed sincronizado: +{Cats} categorías, +{Qs} preguntas, {Linked} preguntas existentes enlazadas a su clave, +{As} logros",
                categoriesAdded, questionsAdded, questionsLinked, achievementsAdded);
        return result;
    }

    /// <summary>"{categoría}-{16 hex}" de SHA-256 de categoría + texto normalizado + imagen. Estable entre versiones.</summary>
    internal static string ComputeSeedKey(string categorySlug, string text, string? imagePath)
    {
        var slug = categorySlug.Trim().ToLowerInvariant();
        var material = $"{slug}|{NormalizeText(text)}|{imagePath?.Trim().ToLowerInvariant() ?? ""}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(material));
        return $"{slug}-{Convert.ToHexStringLower(hash.AsSpan(0, 8))}";
    }

    /// <summary>Minúsculas, sin acentos y con los espacios colapsados: una corrección trivial no cambia la clave.</summary>
    internal static string NormalizeText(string text)
    {
        var decomposed = text.Trim().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        var lastWasSpace = false;
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                continue;
            if (char.IsWhiteSpace(c))
            {
                if (!lastWasSpace) sb.Append(' ');
                lastWasSpace = true;
                continue;
            }
            sb.Append(char.ToLowerInvariant(c));
            lastWasSpace = false;
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    private static List<SeedEntry> BuildEntries(
        IEnumerable<SeedQuestion> questions, Dictionary<string, Category> categories, ILogger logger)
    {
        var entries = new List<SeedEntry>();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var q in questions)
        {
            if (!categories.TryGetValue(q.Category, out var category))
            {
                logger.LogWarning("Pregunta del seed con categoría desconocida '{Slug}' omitida", q.Category);
                continue;
            }

            var natural = ComputeSeedKey(q.Category, q.Text, q.ImagePath);
            var key = string.IsNullOrWhiteSpace(q.Key) ? natural : q.Key.Trim();
            if (key.Length > MaxSeedKeyLength)
            {
                logger.LogWarning("Clave de seed '{Key}' demasiado larga (máx. {Max}); se usa la calculada", key, MaxSeedKeyLength);
                key = natural;
            }
            if (!keys.Add(key))
            {
                logger.LogWarning("Pregunta del seed con clave repetida '{Key}' omitida: «{Text}»", key, q.Text);
                continue;
            }
            entries.Add(new SeedEntry(q, category, key, natural));
        }
        return entries;
    }

    private static async Task<(int Linked, int Added)> SyncQuestionsAsync(
        AppDbContext db, List<SeedEntry> entries, Dictionary<string, Category> categories, ILogger logger, CancellationToken ct)
    {
        var existingKeys = (await db.Questions.AsNoTracking()
                .Where(q => q.SeedKey != null)
                .Select(q => q.SeedKey!)
                .ToListAsync(ct))
            .ToHashSet(StringComparer.Ordinal);
        var missing = entries.Where(e => !existingKeys.Contains(e.Key)).ToList();
        if (missing.Count == 0)
            return (0, 0);

        var linked = 0;
        var unlinked = await db.Questions.Include(q => q.Choices)
            .Where(q => q.SeedKey == null)
            .OrderBy(q => q.Id)
            .ToListAsync(ct);
        if (unlinked.Count > 0)
        {
            // a) The question as an earlier version loaded it. One whose words were corrected keeps as its
            //    explicit key the one that its old words gave.
            var slugById = categories.Values.ToDictionary(c => c.Id, c => c.Slug);
            var missingByHash = missing.SelectMany(e => new[] { (Hash: e.NaturalKey, Entry: e), (Hash: e.Key, Entry: e) })
                .GroupBy(x => x.Hash).ToDictionary(g => g.Key, g => g.First().Entry);
            foreach (var question in unlinked)
            {
                if (!slugById.TryGetValue(question.CategoryId, out var slug)) continue;
                if (!missingByHash.TryGetValue(ComputeSeedKey(slug, question.Text, question.ImagePath), out var entry)
                    || !existingKeys.Add(entry.Key)) continue;
                question.SeedKey = entry.Key;
                linked++;
            }

            // b) Texto editado en el admin: misma categoría, imagen y opciones (solo opción múltiple
            //    con 3+ opciones; las de verdadero/falso comparten opciones y no se distinguen).
            foreach (var entry in missing.Where(e => !existingKeys.Contains(e.Key) && IsMultipleChoice(e.Question)))
            {
                var candidates = unlinked.Where(q => q.SeedKey == null
                                                     && q.CategoryId == entry.Category.Id
                                                     && q.Type == QuestionType.MultipleChoice
                                                     && string.Equals(q.ImagePath, entry.Question.ImagePath, StringComparison.OrdinalIgnoreCase)
                                                     && SameChoices(q, entry.Question))
                    .Take(2).ToList();
                if (candidates.Count != 1) continue; // ninguna o ambigua: no se adivina
                candidates[0].SeedKey = entry.Key;
                existingKeys.Add(entry.Key);
                linked++;
                logger.LogInformation("Pregunta {Id} enlazada a la semilla {Key} por sus opciones (texto editado en el admin)",
                    candidates[0].Id, entry.Key);
            }
        }

        // c) Lo que sigue faltando es contenido nuevo: se inserta.
        var added = 0;
        foreach (var entry in missing.Where(e => !existingKeys.Contains(e.Key)))
        {
            db.Questions.Add(ToQuestion(entry));
            existingKeys.Add(entry.Key);
            added++;
        }

        if (linked + added > 0)
            await db.SaveChangesAsync(ct);
        return (linked, added);
    }

    private static bool IsMultipleChoice(SeedQuestion q) => q.Type != "true_false" && q.Choices.Count >= 3;

    private static bool SameChoices(Question question, SeedQuestion seed)
    {
        static IEnumerable<string> Normalized(IEnumerable<(string Text, bool IsCorrect)> choices) =>
            choices.Select(c => $"{(c.IsCorrect ? '+' : '-')}{NormalizeText(c.Text)}").Order(StringComparer.Ordinal);
        return Normalized(question.Choices.Select(c => (c.Text, c.IsCorrect)))
            .SequenceEqual(Normalized(seed.Choices.Select(c => (c.Text, c.IsCorrect))));
    }

    private static Question ToQuestion(SeedEntry entry)
    {
        var q = entry.Question;
        var question = new Question
        {
            CategoryId = entry.Category.Id,
            Type = q.Type == "true_false" ? QuestionType.TrueFalse : QuestionType.MultipleChoice,
            Difficulty = Math.Clamp(q.Difficulty, 1, 5),
            Text = q.Text,
            Explanation = q.Explanation,
            FunFact = q.FunFact,
            ImagePath = q.ImagePath,
            SeedKey = entry.Key,
            IsActive = true
        };
        var order = 0;
        foreach (var choice in q.Choices)
            question.Choices.Add(new Choice { Text = choice.Text, IsCorrect = choice.IsCorrect, SortOrder = order++ });
        return question;
    }

    private static async Task<int> SyncAchievementsAsync(
        AppDbContext db, string path, Dictionary<string, Category> categories, ILogger logger, CancellationToken ct)
    {
        if (!File.Exists(path))
            return 0;

        var file = JsonSerializer.Deserialize<SeedAchievementsFile>(await File.ReadAllTextAsync(path, ct), JsonOpts)
                   ?? throw new InvalidOperationException("achievements.es.json inválido");
        var existing = (await db.Achievements.AsNoTracking().Select(a => a.Code).ToListAsync(ct))
            .ToHashSet(StringComparer.Ordinal);

        var added = 0;
        foreach (var a in file.Achievements)
        {
            if (existing.Contains(a.Code))
                continue; // ya existe: no se toca

            int? categoryId = null;
            if (!string.IsNullOrEmpty(a.CategorySlug))
            {
                if (!categories.TryGetValue(a.CategorySlug, out var category))
                {
                    // Un logro de maestría sin su categoría sería inalcanzable; llegará cuando exista.
                    logger.LogWarning("Logro {Code} omitido: categoría desconocida '{Slug}'", a.Code, a.CategorySlug);
                    continue;
                }
                categoryId = category.Id;
            }

            db.Achievements.Add(new Achievement
            {
                Code = a.Code,
                Name = a.Name,
                Description = a.Description,
                Emoji = a.Emoji,
                Tier = Enum.Parse<AchievementTier>(a.Tier, ignoreCase: true),
                XpReward = a.XpReward,
                CoinReward = a.CoinReward,
                CriteriaType = ParseCriteria(a.CriteriaType),
                Threshold = a.Threshold,
                CategoryId = categoryId
            });
            existing.Add(a.Code);
            added++;
        }

        if (added > 0)
            await db.SaveChangesAsync(ct);
        return added;
    }

    private static AchievementCriteria ParseCriteria(string s) => s switch
    {
        "sessions_completed" => AchievementCriteria.SessionsCompleted,
        "correct_answers" => AchievementCriteria.CorrectAnswers,
        "perfect_sessions" => AchievementCriteria.PerfectSessions,
        "streak_days" => AchievementCriteria.StreakDays,
        "daily_challenges_completed" => AchievementCriteria.DailyChallengesCompleted,
        "category_correct" => AchievementCriteria.CategoryCorrect,
        "level_reached" => AchievementCriteria.LevelReached,
        "coins_earned" => AchievementCriteria.CoinsEarned,
        _ => throw new InvalidOperationException($"criteriaType desconocido: {s}")
    };
}
