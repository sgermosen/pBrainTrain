using BrainTrain.Domain;

namespace BrainTrain.Api.Services;

/// <summary>
/// Whether an edited question is still the same one. The games that already have it keep its id and are graded
/// by the ids of its options: an edit can correct their texts, but not which ones there are nor which is right.
/// </summary>
public static class QuestionEditRules
{
    /// <summary>
    /// The stored option that each edited one is: the one with that text or, for the texts that changed, the ones
    /// that are left, in order. Null if it is another question: an option was added or removed, or another is right.
    /// </summary>
    public static IReadOnlyList<Choice>? MatchChoices(IEnumerable<Choice> stored, IReadOnlyList<AdminChoiceDto> edited)
    {
        var left = stored.OrderBy(c => c.SortOrder).ToList();
        if (left.Count != edited.Count)
            return null;

        var sameText = edited.Select(e => Take(c => c.Text == e.Text)).ToList();
        var matches = sameText.Select(c => c ?? Take(_ => true)!).ToList();
        return matches.Zip(edited).All(m => m.First.IsCorrect == m.Second.IsCorrect) ? matches : null;

        Choice? Take(Predicate<Choice> wanted)
        {
            var index = left.FindIndex(wanted);
            if (index < 0)
                return null;
            var choice = left[index];
            left.RemoveAt(index);
            return choice;
        }
    }
}
