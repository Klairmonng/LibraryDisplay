using LibraryDisplay.Core.Search;

namespace LibraryDisplay.Core.Domain;

/// <summary>Visual bookcase preset; <see cref="Auto"/> resolves per genre from its name and keywords.</summary>
public enum BookcaseStyle
{
    Auto,
    ClassicOak,
    DarkStudy,
    Gothic,
    SciFi,
    Modern,
}

public static class BookcaseStyles
{
    private static readonly (BookcaseStyle Style, string[] Terms)[] GenreRules =
    [
        (BookcaseStyle.SciFi,
        [
            "science fiction", "sci-fi", "scifi", "space opera", "dystopia", "cyberpunk",
            "science", "physics", "astronomy", "comics", "graphic novels", "manga",
            "научна фантастика", "фантастика", "антиутопия", "наука", "физика", "астрономия", "комикси", "манга",
        ]),
        (BookcaseStyle.Gothic,
        [
            "fantasy", "horror", "magic", "dragons", "wizards", "vampires", "ghost",
            "фентъзи", "магия", "ужаси", "хорър",
        ]),
        (BookcaseStyle.DarkStudy,
        [
            "classics", "classic literature", "history", "historical", "mystery", "thriller",
            "crime", "detective", "biography", "memoir", "philosophy", "non-fiction", "nonfiction",
            "класика", "история", "исторически", "криминал", "трилър", "детектив", "мистерия",
            "биография", "мемоари", "философия", "нехудожествена",
        ]),
        (BookcaseStyle.Modern,
        [
            "romance", "love stories", "poetry", "poems", "literary", "contemporary",
            "self-help", "psychology", "young adult", "children",
            "романс", "любовен", "поезия", "стихове", "съвременна", "самопомощ",
            "психология", "юношеска", "детска",
        ]),
    ];

    public static IReadOnlyList<BookcaseStyle> Concrete { get; } =
    [
        BookcaseStyle.ClassicOak,
        BookcaseStyle.DarkStudy,
        BookcaseStyle.Gothic,
        BookcaseStyle.SciFi,
        BookcaseStyle.Modern,
    ];

    public static string ToDbValue(this BookcaseStyle style) => style switch
    {
        BookcaseStyle.Auto => "auto",
        BookcaseStyle.ClassicOak => "classic_oak",
        BookcaseStyle.DarkStudy => "dark_study",
        BookcaseStyle.Gothic => "gothic",
        BookcaseStyle.SciFi => "scifi",
        BookcaseStyle.Modern => "modern",
        _ => throw new ArgumentOutOfRangeException(nameof(style), style, null),
    };

    public static BookcaseStyle FromDbValue(string? value) => value switch
    {
        "classic_oak" => BookcaseStyle.ClassicOak,
        "dark_study" => BookcaseStyle.DarkStudy,
        "gothic" => BookcaseStyle.Gothic,
        "scifi" => BookcaseStyle.SciFi,
        "modern" => BookcaseStyle.Modern,
        _ => BookcaseStyle.Auto,
    };

    public static string DisplayName(this BookcaseStyle style) => style switch
    {
        BookcaseStyle.Auto => "Automatic (by genre)",
        BookcaseStyle.ClassicOak => "Classic oak",
        BookcaseStyle.DarkStudy => "Dark study",
        BookcaseStyle.Gothic => "Gothic fantasy",
        BookcaseStyle.SciFi => "Sci-fi industrial",
        BookcaseStyle.Modern => "Modern minimal",
        _ => throw new ArgumentOutOfRangeException(nameof(style), style, null),
    };

    public static BookcaseStyle Resolve(Genre genre, BookcaseStyle globalStyle = BookcaseStyle.Auto)
    {
        ArgumentNullException.ThrowIfNull(genre);
        if (globalStyle != BookcaseStyle.Auto)
        {
            return globalStyle;
        }

        if (genre.Style != BookcaseStyle.Auto)
        {
            return genre.Style;
        }

        return SuggestForGenre(genre);
    }

    public static BookcaseStyle SuggestForGenre(Genre genre)
    {
        ArgumentNullException.ThrowIfNull(genre);
        if (MatchStyle(TextFolding.Fold(genre.Name)) is { } fromName)
        {
            return fromName;
        }

        var foldedKeywords = genre.Keywords.Select(TextFolding.Fold).ToList();
        foreach (var (style, terms) in GenreRules)
        {
            if (foldedKeywords.Any(k => ContainsAny(k, terms)))
            {
                return style;
            }
        }

        return BookcaseStyle.ClassicOak;
    }

    private static BookcaseStyle? MatchStyle(string foldedText)
    {
        if (foldedText.Length == 0)
        {
            return null;
        }

        foreach (var (style, terms) in GenreRules)
        {
            if (ContainsAny(foldedText, terms))
            {
                return style;
            }
        }

        return null;
    }

    private static bool ContainsAny(string text, string[] terms)
    {
        foreach (var term in terms)
        {
            if (text.Contains(term, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
