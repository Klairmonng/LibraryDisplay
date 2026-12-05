using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Metadata;
using LibraryDisplay.Core.Search;

namespace LibraryDisplay.Core.Editing;

/// <summary>One cover in the edition grid, with the edition it belongs to.</summary>
public sealed record CoverChoice(EditionInfo Edition, string CoverUrl, string? ThumbUrl, bool FormatMatches)
{
    /// <summary>Caption under the thumbnail: normalised format, publisher, year.</summary>
    public string Caption
    {
        get
        {
            var parts = new List<string> { Edition.Format?.DisplayName() ?? "Format unknown" };
            if (!string.IsNullOrWhiteSpace(Edition.Publisher))
            {
                parts.Add(Edition.Publisher.Trim());
            }

            if (CoverChoices.YearOf(Edition.PublishDate) is { } year)
            {
                parts.Add(year);
            }

            return string.Join(" · ", parts);
        }
    }
}

/// <summary>What the owner most likely holds: the work's title as shown in the results, in this language.</summary>
public sealed record CoverPreference(string? Title, string? Language)
{
    /// <summary>Bulgarian for Cyrillic titles, otherwise English when the work has it, otherwise its first language.</summary>
    public static CoverPreference For(WorkSummary work)
    {
        ArgumentNullException.ThrowIfNull(work);
        var language = Transliterator.ContainsCyrillic(work.Title) ? "bg"
            : work.Languages.Count == 0 || work.Languages.Contains("en") ? "en"
            : work.Languages[0];
        return new CoverPreference(work.Title, language);
    }
}

/// <param name="Items">Covers to offer, best first.</param>
/// <param name="ShowingAllCovers">True when no edition of the wanted format had a cover, so every cover of the work is offered.</param>
public sealed record CoverChoices(IReadOnlyList<CoverChoice> Items, bool ShowingAllCovers)
{
    /// <summary>
    /// Covers for the format the owner has (spec §4.1 step 4, §4.3): editions of that format first, then editions of
    /// unknown format; if none of those has a cover, every cover of the work. Kindle/eBook editions are rarely listed,
    /// so for e-books the work's other covers always follow the e-book ones. Same image twice is shown once;
    /// <paramref name="pinned"/> (the ISBN the owner typed) comes first. Inside each group, editions with the work's own
    /// title and the preferred language come first (so "O Hobbit" and "Der Hobbit" follow "The Hobbit").
    /// </summary>
    public static CoverChoices For(IReadOnlyList<EditionInfo> editions, BookFormat wanted, EditionInfo? pinned = null, CoverPreference? prefer = null)
    {
        ArgumentNullException.ThrowIfNull(editions);
        var withCovers = editions.Where(e => !string.IsNullOrWhiteSpace(e.CoverUrl)).ToList();
        if (prefer is not null)
        {
            var title = TextFolding.FoldWords(prefer.Title);
            withCovers = withCovers
                .OrderBy(e => (title.Length > 0 && TextFolding.FoldWords(e.Title) == title ? 0 : 2)
                    + (prefer.Language is not null && e.Language == prefer.Language ? 0 : 1))
                .ToList(); // stable: catalogue order kept within a rank
        }

        var matching = FormatNormalizer.ForFormat(withCovers, e => e.PhysicalFormat, wanted).ToList();
        var showingAll = false;
        if (wanted == BookFormat.Ebook)
        {
            matching.AddRange(withCovers.Where(e => !matching.Contains(e)));
        }
        else if (matching.Count == 0)
        {
            matching = withCovers;
            showingAll = withCovers.Count > 0;
        }

        if (pinned is not null && !string.IsNullOrWhiteSpace(pinned.CoverUrl))
        {
            matching.Insert(0, pinned);
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var items = new List<CoverChoice>();
        foreach (var edition in matching)
        {
            if (seen.Add(edition.CoverUrl!))
            {
                var format = edition.Format ?? FormatNormalizer.Normalize(edition.PhysicalFormat);
                items.Add(new CoverChoice(edition, edition.CoverUrl!, edition.CoverThumbUrl ?? edition.CoverUrl, format == wanted));
            }
        }

        return new CoverChoices(items, showingAll);
    }

    /// <summary>The first four-digit year in a free-text publish date ("May 2003", "2003-05-01", "1937").</summary>
    public static string? YearOf(string? publishDate)
    {
        if (string.IsNullOrWhiteSpace(publishDate))
        {
            return null;
        }

        for (var i = 0; i + 4 <= publishDate.Length; i++)
        {
            var span = publishDate.AsSpan(i, 4);
            var startsClean = i == 0 || !char.IsAsciiDigit(publishDate[i - 1]);
            var endsClean = i + 4 == publishDate.Length || !char.IsAsciiDigit(publishDate[i + 4]);
            if (startsClean && endsClean && span[0] is '1' or '2' && span.ToString().All(char.IsAsciiDigit))
            {
                return span.ToString();
            }
        }

        return null;
    }
}
