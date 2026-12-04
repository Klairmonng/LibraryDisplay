using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Search;

namespace LibraryDisplay.Core.Metadata;

/// <summary>
/// Suggests a genre from API subjects/categories (spec §4.4): each genre scores one point per subject that contains
/// one of its keywords as whole words (case/diacritics-insensitive, EN + BG). Most points wins; ties → list order;
/// no hits → Other.
/// </summary>
public static class GenreSuggester
{
    public static Genre Suggest(IEnumerable<string> subjects, IReadOnlyList<Genre> genres)
    {
        ArgumentNullException.ThrowIfNull(subjects);
        ArgumentNullException.ThrowIfNull(genres);
        var other = genres.FirstOrDefault(g => g.IsOther)
            ?? throw new ArgumentException("The genre list has no Other genre.", nameof(genres));

        var foldedSubjects = subjects
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => " " + TextFolding.FoldWords(s) + " ")
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (foldedSubjects.Count == 0)
        {
            return other;
        }

        Genre? best = null;
        var bestScore = 0;
        foreach (var genre in genres.Where(g => !g.IsOther).OrderBy(g => g.SortOrder).ThenBy(g => g.Id))
        {
            var keywords = genre.Keywords
                .Select(k => TextFolding.FoldWords(k))
                .Where(k => k.Length > 0)
                .Select(k => " " + k + " ")
                .ToList();
            var score = foldedSubjects.Count(s => keywords.Any(k => s.Contains(k, StringComparison.Ordinal)));
            if (score > bestScore)
            {
                best = genre;
                bestScore = score;
            }
        }

        return best ?? other;
    }
}
