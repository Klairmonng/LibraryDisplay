using System.Globalization;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Metadata;
using LibraryDisplay.Core.Search;

namespace LibraryDisplay.Core.Editing;

/// <summary>
/// The book as the Manager's confirm/edit form shows it (spec §4.1 step 5): every field editable, auto-filled from
/// the catalogue. <see cref="SummaryManual"/> and <see cref="SpineColorManual"/> record that the owner typed or
/// picked the value, so later automatic changes never overwrite it (spec §4.4).
/// </summary>
public sealed record BookDraft
{
    public string Title { get; init; } = string.Empty;
    public string? Subtitle { get; init; }

    /// <summary>"; "-separated, as stored.</summary>
    public string Authors { get; init; } = string.Empty;

    public string? Language { get; init; }
    public BookFormat Format { get; init; } = BookFormat.Paperback;

    /// <summary>As typed: ISBN-10 or ISBN-13, hyphens allowed; normalised on save.</summary>
    public string? Isbn { get; init; }

    public BookSource Source { get; init; } = BookSource.Manual;
    public string? SourceRef { get; init; }
    public int? PageCount { get; init; }
    public Dimensions Dimensions { get; init; }
    public long GenreId { get; init; }
    public Rgb SpineColor { get; init; } = Rgb.NeutralGrey;
    public bool SpineColorManual { get; init; }
    public string Summary { get; init; } = string.Empty;
    public bool SummaryManual { get; init; }
    public string? DescriptionRaw { get; init; }
    public ReadingStatus ReadingStatus { get; init; } = ReadingStatus.Owned;

    /// <summary>Catalogue cover to download on save (null = keep / none).</summary>
    public string? CoverUrl { get; init; }

    /// <summary>Subjects/categories the genre was suggested from (not stored).</summary>
    public IReadOnlyList<string> Subjects { get; init; } = [];

    /// <summary>Summary regenerated from <see cref="DescriptionRaw"/> unless the owner wrote their own.</summary>
    public string AutoSummary => SummaryShortener.Shorten(DescriptionRaw);

    /// <summary>The ISBN-13 the draft will be saved with, or null when blank or invalid.</summary>
    public string? Isbn13 => IsbnParser.TryParse(Isbn, out var isbn) ? isbn.Isbn13 : null;

    /// <summary>Problems that block saving, in form order (empty = can save).</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(Title))
        {
            errors.Add("Enter a title.");
        }
        else if (Title.Trim().Length > BookDraftRules.MaxTitleLength)
        {
            errors.Add($"The title is longer than {BookDraftRules.MaxTitleLength} characters.");
        }

        if (!string.IsNullOrWhiteSpace(Isbn) && !IsbnParser.TryParse(Isbn, out _))
        {
            errors.Add("The ISBN is not valid (check the digits) — or leave it empty.");
        }

        if (PageCount is { } pages && pages is < 1 or > BookDraftRules.MaxPageCount)
        {
            errors.Add($"Pages must be between 1 and {BookDraftRules.MaxPageCount}.");
        }

        if (!string.IsNullOrWhiteSpace(Language) && !BookDraftRules.IsLanguageCode(Language))
        {
            errors.Add("Language must be a two-letter code such as en or bg — or leave it empty.");
        }

        if (Dimensions.HeightMm is { } h && h is < DimensionParser.MinHeightMm or > DimensionParser.MaxHeightMm)
        {
            errors.Add($"Height must be between {DimensionParser.MinHeightMm:0} and {DimensionParser.MaxHeightMm:0} mm.");
        }

        return errors;
    }

    /// <summary>
    /// The stored book. <paramref name="existing"/> keeps id, added date and cover when editing; a new book gets
    /// <paramref name="now"/>. Blank text becomes null; the ISBN is normalised to ISBN-13 (+ ISBN-10 when one exists).
    /// </summary>
    public Book ToBook(DateTimeOffset now, Book? existing = null)
    {
        var errors = Validate();
        if (errors.Count > 0)
        {
            throw new InvalidOperationException("The draft is not valid: " + string.Join(" ", errors));
        }

        var isbn = IsbnParser.TryParse(Isbn, out var parsed) ? parsed : null;
        return new Book
        {
            Id = existing?.Id ?? 0,
            Title = Title.Trim(),
            Subtitle = BookDraftRules.Blank(Subtitle),
            Authors = BookDraftRules.NormalizeAuthors(Authors),
            Language = BookDraftRules.Blank(Language)?.ToLowerInvariant(),
            Format = Format,
            Isbn13 = isbn?.Isbn13,
            Isbn10 = isbn?.Isbn10,
            Source = Source,
            SourceRef = BookDraftRules.Blank(SourceRef),
            PageCount = PageCount,
            Dimensions = Dimensions,
            CoverFile = existing?.CoverFile,
            SpineColor = SpineColor,
            SpineColorManual = SpineColorManual,
            GenreId = GenreId,
            Summary = SummaryManual ? Summary.Trim() : AutoSummaryOr(Summary),
            SummaryManual = SummaryManual,
            DescriptionRaw = BookDraftRules.Blank(DescriptionRaw),
            ReadingStatus = ReadingStatus,
            AddedAt = existing?.AddedAt ?? now,
        };
    }

    private string AutoSummaryOr(string fallback)
    {
        var auto = AutoSummary;
        return auto.Length > 0 ? auto : fallback.Trim();
    }
}

/// <summary>Builds drafts from catalogue data, from scratch, or from a stored book.</summary>
public static class BookDraftFactory
{
    /// <summary>
    /// Draft for the format the owner picked, from the edition whose cover they picked (spec §4.1). When that
    /// edition is a different format (Kindle uses print covers; "all covers" fallback), only the work-level data and
    /// the cover are taken — its ISBN and size belong to another format.
    /// </summary>
    public static BookDraft FromEdition(
        EditionInfo edition,
        BookFormat format,
        IReadOnlyList<Genre> genres,
        WorkSummary? work = null,
        WorkDetails? details = null)
    {
        ArgumentNullException.ThrowIfNull(edition);
        ArgumentNullException.ThrowIfNull(genres);
        var sameFormat = edition.Format is null || edition.Format == format;
        var description = FirstText(edition.Description, details?.Description);
        var subjects = edition.Subjects
            .Concat(details?.Subjects ?? [])
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var authors = edition.Authors.Count > 0 ? edition.Authors : work?.Authors ?? [];

        var draft = new BookDraft
        {
            Title = FirstText(edition.Title, work?.Title) ?? string.Empty,
            Subtitle = FirstText(edition.Subtitle, work?.Subtitle),
            Authors = string.Join("; ", authors),
            Language = edition.Language ?? (work?.Languages.Count == 1 ? work.Languages[0] : null),
            Format = format,
            Isbn = sameFormat ? edition.Isbn13 ?? edition.Isbn10 : null,
            Source = edition.Source,
            SourceRef = sameFormat ? edition.EditionRef : edition.WorkRef ?? work?.WorkRef ?? edition.EditionRef,
            PageCount = edition.PageCount,
            Dimensions = sameFormat ? edition.Dimensions : default,
            GenreId = GenreSuggester.Suggest(subjects, genres).Id,
            DescriptionRaw = description,
            CoverUrl = edition.CoverUrl ?? work?.CoverUrl,
            Subjects = subjects,
        };
        return draft with { Summary = draft.AutoSummary };
    }

    /// <summary>Draft from search results alone (no edition picked: the work's cover, no ISBN).</summary>
    public static BookDraft FromWork(WorkSummary work, BookFormat format, IReadOnlyList<Genre> genres, WorkDetails? details = null)
    {
        ArgumentNullException.ThrowIfNull(work);
        ArgumentNullException.ThrowIfNull(genres);
        var subjects = (details?.Subjects ?? []).Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var draft = new BookDraft
        {
            Title = work.Title,
            Subtitle = work.Subtitle,
            Authors = string.Join("; ", work.Authors),
            Language = work.Languages.Count == 1 ? work.Languages[0] : null,
            Format = format,
            Source = work.Source,
            SourceRef = work.WorkRef,
            GenreId = GenreSuggester.Suggest(subjects, genres).Id,
            DescriptionRaw = details?.Description,
            CoverUrl = work.CoverUrl,
            Subjects = subjects,
        };
        return draft with { Summary = draft.AutoSummary };
    }

    /// <summary>An empty manual entry (spec §4.2 "Manual"): genre Other until the owner picks one.</summary>
    public static BookDraft Manual(IReadOnlyList<Genre> genres, BookFormat format = BookFormat.Paperback)
    {
        ArgumentNullException.ThrowIfNull(genres);
        var other = genres.FirstOrDefault(g => g.IsOther) ?? throw new ArgumentException("The genre list has no Other genre.", nameof(genres));
        return new BookDraft { Format = format, Source = BookSource.Manual, GenreId = other.Id };
    }

    /// <summary>The edit form for a stored book.</summary>
    public static BookDraft FromBook(Book book)
    {
        ArgumentNullException.ThrowIfNull(book);
        return new BookDraft
        {
            Title = book.Title,
            Subtitle = book.Subtitle,
            Authors = book.Authors,
            Language = book.Language,
            Format = book.Format,
            Isbn = book.Isbn13 ?? book.Isbn10,
            Source = book.Source,
            SourceRef = book.SourceRef,
            PageCount = book.PageCount,
            Dimensions = book.Dimensions,
            GenreId = book.GenreId,
            SpineColor = book.SpineColor,
            SpineColorManual = book.SpineColorManual,
            Summary = book.Summary,

            // A stored summary that differs from what the blurb would give was written by the owner.
            SummaryManual = book.SummaryManual || (book.Summary.Length > 0 && book.Summary != SummaryShortener.Shorten(book.DescriptionRaw)),
            DescriptionRaw = book.DescriptionRaw,
            ReadingStatus = book.ReadingStatus,
        };
    }

    private static string? FirstText(params string?[] values) => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim();
}

/// <summary>Small field rules shared by the form and the draft.</summary>
public static class BookDraftRules
{
    public const int MaxTitleLength = 300;
    public const int MaxPageCount = 10000;

    /// <summary>Cozy spine colours for books without a cover (deterministic per title).</summary>
    public static IReadOnlyList<Rgb> FallbackPalette { get; } =
    [
        Rgb.ParseHex("#7A1F1F"), Rgb.ParseHex("#8C4A1C"), Rgb.ParseHex("#B08A2E"), Rgb.ParseHex("#4E6B2F"),
        Rgb.ParseHex("#1F5C4A"), Rgb.ParseHex("#1E4B6E"), Rgb.ParseHex("#2E3A6E"), Rgb.ParseHex("#5A2E6E"),
        Rgb.ParseHex("#6E2E4E"), Rgb.ParseHex("#3B3B3B"),
    ];

    /// <summary>A stable colour from the folded title (same title → same colour on every machine).</summary>
    public static Rgb FallbackSpineColor(string? title)
    {
        var folded = TextFolding.FoldWords(title);
        var hash = 2166136261u; // FNV-1a
        foreach (var c in folded)
        {
            hash = unchecked((hash ^ c) * 16777619u);
        }

        return FallbackPalette[(int)(hash % (uint)FallbackPalette.Count)];
    }

    public static bool IsLanguageCode(string text)
    {
        var t = text.Trim();
        return t.Length == 2 && t.All(char.IsAsciiLetter);
    }

    /// <summary>"A;B" / " A ; B; " → "A; B". Commas are left alone ("Tolkien, J. R. R." is one author).</summary>
    public static string NormalizeAuthors(string? authors)
    {
        if (string.IsNullOrWhiteSpace(authors))
        {
            return string.Empty;
        }

        return string.Join("; ", authors.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    public static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>Parses a form number; blank → null; garbage → false.</summary>
    public static bool TryParseOptionalInt(string? text, out int? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        if (int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            value = parsed;
            return true;
        }

        return false;
    }
}
