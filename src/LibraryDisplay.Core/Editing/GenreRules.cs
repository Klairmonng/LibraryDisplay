using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Search;

namespace LibraryDisplay.Core.Editing;

/// <summary>Rules for the Manager's genres editor (spec §4.4).</summary>
public static class GenreRules
{
    public const int MaxNameLength = 40;

    /// <summary>
    /// Null when <paramref name="name"/> can be used, otherwise the message to show. Names must be unique ignoring
    /// case and accents ("fantasy" = "Fantasy", "Фентъзи" = "фентъзи").
    /// </summary>
    public static string? ValidateName(string? name, IEnumerable<Genre> genres, long? exceptId = null)
    {
        ArgumentNullException.ThrowIfNull(genres);
        if (string.IsNullOrWhiteSpace(name))
        {
            return "Enter a name.";
        }

        if (name.Trim().Length > MaxNameLength)
        {
            return $"Keep the name under {MaxNameLength} characters.";
        }

        var folded = TextFolding.FoldWords(name);
        var clash = genres.FirstOrDefault(g => g.Id != exceptId && TextFolding.FoldWords(g.Name) == folded);
        return clash is null ? null : $"There is already a genre called \"{clash.Name}\".";
    }

    /// <summary>Keywords as typed in the editor (comma or new line separated) → distinct, trimmed list.</summary>
    public static IReadOnlyList<string> ParseKeywords(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        return text
            .Split([',', '\n', '\r', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Moves the genre one place up (−1) or down (+1); "Other" always stays last.</summary>
    public static IReadOnlyList<long> Move(IReadOnlyList<Genre> genres, long genreId, int delta)
    {
        ArgumentNullException.ThrowIfNull(genres);
        var ordered = genres.Where(g => !g.IsOther).OrderBy(g => g.SortOrder).ThenBy(g => g.Id).Select(g => g.Id).ToList();
        var index = ordered.IndexOf(genreId);
        var target = index + Math.Sign(delta);
        if (index >= 0 && target >= 0 && target < ordered.Count)
        {
            (ordered[index], ordered[target]) = (ordered[target], ordered[index]);
        }

        ordered.AddRange(genres.Where(g => g.IsOther).Select(g => g.Id));
        return ordered;
    }
}
