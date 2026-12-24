using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace BrainTrain.Api.Services;

public sealed record CatalogChoice(int Id, string Text, bool IsCorrect);
public sealed record CatalogQuestion(
    int Id, int CategoryId, QuestionType Type, int Difficulty,
    string Text, string Explanation, string? FunFact, string? ImagePath,
    IReadOnlyList<CatalogChoice> Choices)
{
    public int CorrectChoiceId => Choices.First(c => c.IsCorrect).Id;
    public QuestionDto ToDto() => new(Id, CategoryId, Type, Difficulty, Text, ImagePath,
        Choices.Select(c => new ChoiceDto(c.Id, c.Text)).ToList());
}

/// <summary>
/// <paramref name="QuestionsById"/> has every question, also the ones switched off or replaced: the games that
/// already have one are shown and graded with it. The lists of ids are what a new game can be served: the active
/// questions of the active categories.
/// </summary>
public sealed record CatalogSnapshot(
    IReadOnlyList<CategoryDto> Categories,
    IReadOnlyDictionary<int, CatalogQuestion> QuestionsById,
    IReadOnlyDictionary<int, int[]> QuestionIdsByCategory,
    int[] AllQuestionIds);

/// <summary>
/// All the questions in memory, loaded again from time to time and after every change in the admin panel. The
/// content is small and games only read it: serving it from RAM saves most of the queries of a game.
/// </summary>
public sealed class QuestionCatalog(
    IServiceScopeFactory scopeFactory, IMemoryCache cache, IOptions<GameOptions> options)
{
    private const string Key = "question-catalog";
    private readonly SemaphoreSlim _loading = new(1, 1);
    private readonly Lock _changing = new();
    private int _changes;

    public async ValueTask<CatalogSnapshot> GetAsync(CancellationToken ct = default)
    {
        if (cache.TryGetValue<CatalogSnapshot>(Key, out var cached) && cached is not null)
            return cached;

        await _loading.WaitAsync(ct);
        try
        {
            while (true)
            {
                if (cache.TryGetValue(Key, out cached) && cached is not null)
                    return cached;

                var changes = Volatile.Read(ref _changes);
                var loaded = await LoadAsync(ct);
                if (TryKeep(loaded, changes))
                    return loaded;
            }
        }
        finally
        {
            _loading.Release();
        }
    }

    /// <summary>To be called after every change of the content.</summary>
    public void Invalidate()
    {
        lock (_changing)
        {
            _changes++;
            cache.Remove(Key);
        }
    }

    /// <summary>Not if the content changed while it was loading: it may have been read before that.</summary>
    private bool TryKeep(CatalogSnapshot loaded, int changesBefore)
    {
        lock (_changing)
        {
            if (_changes != changesBefore)
                return false;
            cache.Set(Key, loaded, TimeSpan.FromMinutes(options.Value.CatalogCacheMinutes));
            return true;
        }
    }

    private async Task<CatalogSnapshot> LoadAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var categories = await db.Categories.AsNoTracking()
            .Where(c => c.IsActive)
            .OrderBy(c => c.SortOrder)
            .Select(c => new CategoryDto(c.Id, c.Slug, c.Name, c.Emoji, c.Color, c.Description))
            .ToListAsync(ct);

        var questions = await db.Questions.AsNoTracking()
            .Include(q => q.Choices)
            .ToListAsync(ct);

        var byId = questions.ToDictionary(
            q => q.Id,
            q => new CatalogQuestion(q.Id, q.CategoryId, q.Type, q.Difficulty, q.Text,
                q.Explanation, q.FunFact, q.ImagePath,
                q.Choices.OrderBy(c => c.SortOrder).Select(c => new CatalogChoice(c.Id, c.Text, c.IsCorrect)).ToList()));

        var activeCategories = categories.Select(c => c.Id).ToHashSet();
        var playable = questions.Where(q => q.IsActive && activeCategories.Contains(q.CategoryId)).ToList();
        var byCategory = playable.GroupBy(q => q.CategoryId)
            .ToDictionary(g => g.Key, g => g.Select(q => q.Id).ToArray());

        return new CatalogSnapshot(categories, byId, byCategory, playable.Select(q => q.Id).ToArray());
    }
}
