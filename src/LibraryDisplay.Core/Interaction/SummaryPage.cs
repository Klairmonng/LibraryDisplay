using System.Globalization;
using LibraryDisplay.Core.Domain;

namespace LibraryDisplay.Core.Interaction;

/// <summary>The text on the inside page of an opened book (spec §3.6 Open): plain text only, never markup.</summary>
public sealed record SummaryPage(string Title, string? Subtitle, string Authors, string Details, string Summary, bool HasSummary, string? Language)
{
    public const string NoSummary = "No summary yet. Add one in the Manager.";

    /// <summary>Longest summary shown on the page; longer text is cut at a word with an ellipsis.</summary>
    public const int MaxSummaryChars = 900;

    public static SummaryPage For(Book book, string? genreName = null)
    {
        ArgumentNullException.ThrowIfNull(book);
        var authors = string.Join(", ", book.Authors
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

        var details = new List<string> { book.Format.DisplayName() };
        if (book.PageCount is > 0 and var pages && book.Format is not BookFormat.Audiobook)
        {
            details.Add(string.Create(CultureInfo.InvariantCulture, $"{pages} pages"));
        }

        if (!string.IsNullOrWhiteSpace(genreName))
        {
            details.Add(genreName.Trim());
        }

        if (book.ReadingStatus == ReadingStatus.ToBeRead)
        {
            details.Add(ReadingStatus.ToBeRead.DisplayName());
        }

        var summary = Clean(book.Summary);
        var hasSummary = summary.Length > 0;
        return new SummaryPage(
            Clean(book.Title),
            string.IsNullOrWhiteSpace(book.Subtitle) ? null : Clean(book.Subtitle),
            authors.Length > 0 ? authors : "Unknown author",
            string.Join(" · ", details),
            hasSummary ? Shorten(summary, MaxSummaryChars) : NoSummary,
            hasSummary,
            string.IsNullOrWhiteSpace(book.Language) ? null : book.Language);
    }

    /// <summary>Collapses whitespace runs (keeping paragraph breaks) and drops control characters.</summary>
    private static string Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var paragraphs = text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => string.Join(' ', p.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))
            .Select(p => new string([.. p.Where(c => !char.IsControl(c))]))
            .Where(p => p.Length > 0);
        return string.Join("\n\n", paragraphs);
    }

    private static string Shorten(string text, int max)
    {
        if (text.Length <= max)
        {
            return text;
        }

        var cut = text.LastIndexOf(' ', max - 1);
        return string.Concat(text.AsSpan(0, cut > max / 2 ? cut : max - 1).TrimEnd(",;:. "), "…");
    }
}
