using System.Globalization;
using LibraryDisplay.Core.Domain;

namespace LibraryDisplay.Core.Metadata;

/// <summary>
/// Maps free-text edition formats (Open Library <c>physical_format</c>, in many languages) to a <see cref="BookFormat"/>
/// (spec §4.3). Case- and accent-insensitive substring rules; first matching rule wins; null = unknown.
/// </summary>
public static class FormatNormalizer
{
    private const CompareOptions Options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
    private static readonly CompareInfo Compare = CultureInfo.InvariantCulture.CompareInfo;

    private static readonly (BookFormat Format, string[] Needles)[] Rules =
    [
        (BookFormat.MassMarket, ["mass market"]),
        (BookFormat.Hardcover, ["hardcover", "hardback", "hard cover", "library binding", "school & library", "leather", "bonded leather", "gebunden", "tapa dura", "capa dura", "твърд"]),
        (BookFormat.Paperback, ["paperback", "softcover", "soft cover", "trade paper", "flexibound", "turtleback", "capa comum", "rústica", "taschenbuch", "мека", "меки"]),
        (BookFormat.Ebook, ["kindle", "ebook", "e-book", "epub", "electronic", "pdf"]),
        (BookFormat.Audiobook, ["audio", "cd", "cassette", "mp3"]),
    ];

    public static BookFormat? Normalize(string? physicalFormat)
    {
        if (string.IsNullOrWhiteSpace(physicalFormat))
        {
            return null;
        }

        var text = physicalFormat.Trim();
        foreach (var (format, needles) in Rules)
        {
            if (needles.Any(n => Contains(text, n)))
            {
                return format;
            }
        }

        // "digital" means an e-book unless it is digital audio (already caught above as audio).
        return Contains(text, "digital") ? BookFormat.Ebook : null;
    }

    /// <summary>
    /// Editions for the chosen format (spec §4.1 step 4): exact matches first, then unknown-format editions,
    /// keeping the input order inside each group. Editions of other known formats are left out.
    /// </summary>
    public static IReadOnlyList<T> ForFormat<T>(IEnumerable<T> editions, Func<T, string?> formatOf, BookFormat wanted)
    {
        ArgumentNullException.ThrowIfNull(editions);
        ArgumentNullException.ThrowIfNull(formatOf);
        var exact = new List<T>();
        var unknown = new List<T>();
        foreach (var edition in editions)
        {
            var format = Normalize(formatOf(edition));
            if (format == wanted)
            {
                exact.Add(edition);
            }
            else if (format is null)
            {
                unknown.Add(edition);
            }
        }

        exact.AddRange(unknown);
        return exact;
    }

    private static bool Contains(string text, string needle) => Compare.IndexOf(text, needle, Options) >= 0;
}
