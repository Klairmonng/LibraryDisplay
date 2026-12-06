using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Layout;
using LibraryDisplay.Core.Search;

namespace LibraryDisplay.Core.Tests.Search;

public sealed class TransliteratorTests
{
    [Theory]
    [InlineData("вазов", "vazov")]
    [InlineData("под игото", "pod igoto")]
    [InlineData("щастие", "shtastie")]
    [InlineData("юнак и ягода", "yunak i yagoda")]
    [InlineData("цар", "tsar")]
    [InlineData("жълт чай", "zhalt chay")]
    [InlineData("йовков", "yovkov")]
    [InlineData("българия", "balgaria")]
    [InlineData("софия е", "sofia e")]
    [InlineData("мария", "maria")]
    [InlineData("армията", "armiyata")]
    [InlineData("tolkien", "tolkien")]
    public void ToLatin_Bulgarian_StreamlinedSystem(string cyrillic, string latin)
    {
        Assert.Equal(latin, Transliterator.ToLatin(cyrillic));
    }

    [Theory]
    [InlineData("Под игото", true)]
    [InlineData("The Hobbit", false)]
    [InlineData("Hobbit — Хобит", true)]
    public void ContainsCyrillic_Text_Detected(string text, bool expected)
    {
        Assert.Equal(expected, Transliterator.ContainsCyrillic(text));
    }
}

public sealed class LibrarySearchTests
{
    private static readonly Genre Classics = new(1, "Classics", 0, [], false);
    private static readonly Genre Fantasy = new(2, "Fantasy", 1, [], false);
    private static readonly Genre Other = new(3, "Other", 2, [], true);
    private static readonly Genre[] Genres = [Classics, Fantasy, Other];

    private static readonly Book[] Books =
    [
        Book(1, "Под игото", "Иван Вазов", Classics),
        Book(2, "Тютюн", "Димитър Димов", Classics),
        Book(3, "The Hobbit", "J. R. R. Tolkien", Fantasy, subtitle: "or There and Back Again"),
        Book(4, "Хобит", "Дж. Р. Р. Толкин", Fantasy),
        Book(5, "Les Misérables", "Victor Hugo", Classics),
        Book(6, "Fantastic Beasts", "Newt Scamander", Fantasy),
        Book(7, "A Classic Tale", "Ivan Vazov", Other),
        Book(8, "Чичовци", "Иван Вазов", Classics),
    ];

    private static IReadOnlyList<SearchResult> Query(string text, int max = 8) => LibrarySearch.Query(text, Books, Genres, max);

    [Theory]
    [InlineData("vazov")]
    [InlineData("Вазов")]
    [InlineData("VAZOV")]
    public void Query_Author_LatinOrCyrillic_FindsVazov(string text)
    {
        var titles = Query(text).Select(r => r.Book!.Title).ToList();

        Assert.Equal(["A Classic Tale", "Под игото", "Чичовци"], titles);
    }

    [Theory]
    [InlineData("под игото")]
    [InlineData("pod igoto")]
    [InlineData("Pod Igoto")]
    [InlineData("pod")]
    public void Query_Title_BothScripts_FindPodIgoto(string text)
    {
        var first = Query(text)[0];

        Assert.Equal("Под игото", first.Book!.Title);
        Assert.Equal(SearchMatch.TitleStart, first.Match);
    }

    [Fact]
    public void Query_LatinDiacritics_Ignored()
    {
        Assert.Equal("Les Misérables", Query("miserables")[0].Book!.Title);
    }

    [Fact]
    public void Query_Ranking_TitleStartBeforeWordStartBeforeAuthorBeforeGenreBeforeSubstring()
    {
        var hobbitBooks = new[]
        {
            Book(10, "Hobbit Tales", "Someone", Other),               // title start
            Book(11, "The Hobbit", "Someone", Other),                 // title word start
            Book(12, "Maps", "Hobbiton Press", Other),                // author word start
            Book(13, "Unhobbitlike", "Someone", Other),               // substring
        };
        var genres = new[] { new Genre(9, "Hobbit Lore", 0, [], false), Other };

        var results = LibrarySearch.Query("hobbit", hobbitBooks, genres);

        Assert.Equal(
            [SearchMatch.TitleStart, SearchMatch.TitleWordStart, SearchMatch.AuthorWordStart, SearchMatch.GenreName, SearchMatch.Substring],
            results.Select(r => r.Match));
        Assert.True(results[3].IsGenre);
    }

    [Fact]
    public void Query_TiesSortedByTitle()
    {
        var titles = Query("t").Where(r => r.Match == SearchMatch.TitleStart).Select(r => r.Book!.Title).ToList();

        Assert.Equal(["The Hobbit", "Тютюн"], titles);
    }

    [Fact]
    public void Query_GenreName_ReturnsGenreResult()
    {
        var results = Query("fantas");

        Assert.Contains(results, r => r.IsGenre && r.Genre == Fantasy);
        Assert.Equal("Fantastic Beasts", results[0].Book!.Title);
    }

    [Fact]
    public void Query_Subtitle_MatchesAsSubstring()
    {
        var result = Assert.Single(Query("back again"));

        Assert.Equal(SearchMatch.Substring, result.Match);
        Assert.Equal("The Hobbit", result.Book!.Title);
    }

    [Fact]
    public void Query_MaxResults_IsRespected()
    {
        Assert.Equal(2, Query("a", max: 2).Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("!?")]
    [InlineData(null)]
    public void Query_Blank_ReturnsNothing(string? text)
    {
        Assert.Empty(LibrarySearch.Query(text, Books, Genres));
    }

    [Fact]
    public void Query_NoMatch_ReturnsNothing()
    {
        Assert.Empty(Query("zzzz"));
    }

    [Fact]
    public void Query_ResultCarriesGenreOfBook()
    {
        Assert.Equal(Classics, Query("тютюн")[0].Genre);
    }

    [Fact]
    public void Query_ToBeReadBookWithoutRealGenreInCarousel_IsSearchableViaVirtualGenre()
    {
        var scifi = new Genre(99, "Science Fiction", 3, [], false);
        var tbrBook = Book(20, "Железният светилник", "Димитър Талев", scifi) with { ReadingStatus = ReadingStatus.ToBeRead };
        var carouselGenres = new[] { Classics, VirtualGenres.ToBeRead };

        var byTitle = LibrarySearch.Query("светилник", [Books[0], tbrBook], carouselGenres);
        var hit = Assert.Single(byTitle);
        Assert.Equal(tbrBook, hit.Book);
        Assert.Equal(VirtualGenres.ToBeRead, hit.Genre);
        Assert.Equal(SearchMatch.TitleWordStart, hit.Match);
    }

    [Theory]
    [InlineData("to be read")]
    [InlineData("tbr")]
    [InlineData("за четене")]
    public void Query_ToBeReadKeywords_FindVirtualGenreAndTbrBooks(string queryText)
    {
        var tbrBook = Book(21, "Бай Ганьо", "Алеко Константинов", Classics) with { ReadingStatus = ReadingStatus.ToBeRead };
        var genres = new[] { Classics, VirtualGenres.ToBeRead };

        var results = LibrarySearch.Query(queryText, [Books[0], tbrBook], genres);

        Assert.Contains(results, r => r.IsGenre && r.Genre.Id == VirtualGenres.ToBeReadGenreId);
        Assert.Contains(results, r => r.Book?.Id == tbrBook.Id && r.Genre.Id == VirtualGenres.ToBeReadGenreId);
        Assert.DoesNotContain(results, r => r.Book?.Id == Books[0].Id);
    }

    [Fact]
    public void Query_ToBeReadBook_MatchesRealGenreNameWhenPresent()
    {
        var tbrBook = Book(22, "Невероятна история", "Автор", Fantasy) with { ReadingStatus = ReadingStatus.ToBeRead };
        var genres = new[] { Classics, Fantasy, VirtualGenres.ToBeRead };

        var results = LibrarySearch.Query("fantasy", [Books[0], tbrBook], genres);

        Assert.Contains(results, r => r.Book?.Id == tbrBook.Id && r.Genre.Id == VirtualGenres.ToBeReadGenreId);
    }

    private static Book Book(long id, string title, string authors, Genre genre, string? subtitle = null) => new()
    {
        Id = id,
        Title = title,
        Subtitle = subtitle,
        Authors = authors,
        Format = BookFormat.Paperback,
        Source = BookSource.Manual,
        SpineColor = Rgb.NeutralGrey,
        GenreId = genre.Id,
        AddedAt = DateTimeOffset.UnixEpoch,
    };
}

public sealed class TravelPlannerTests
{
    /// <summary>10 single-unit genres: centres 0, 1050, 2100, … (950 mm units + 100 mm gaps).</summary>
    private static CarouselModel Carousel(int units = 10) => new(
        Enumerable.Range(1, units).Select(i => new GenreSection(new Genre(i, "G" + i, i, [], false), 1, [])),
        BookcaseUnitSpec.Default,
        genreGapMm: 100);

    [Theory]
    [InlineData(4, 4, TravelKind.None, 0.0)]
    [InlineData(4, 5, TravelKind.Glide, 0.55)]
    [InlineData(4, 2, TravelKind.Glide, 0.70)]
    [InlineData(4, 7, TravelKind.Rush, 1.0)]
    [InlineData(0, 9, TravelKind.Rush, 1.0)]
    public void Plan_Distance_PicksKindAndDuration(int from, int to, TravelKind kind, double seconds)
    {
        var plan = TravelPlanner.Plan(from, to, Carousel());

        Assert.Equal(kind, plan.Kind);
        Assert.Equal(seconds, plan.DurationSeconds, 6);
    }

    [Fact]
    public void Plan_FarTrips_TakeSameTimeRegardlessOfDistance()
    {
        var c = Carousel(40);

        Assert.Equal(TravelPlanner.Plan(0, 3, c).DurationSeconds, TravelPlanner.Plan(0, 39, c).DurationSeconds);
    }

    [Fact]
    public void Plan_OutOfRangeTarget_IsClamped()
    {
        Assert.Equal(9, TravelPlanner.Plan(0, 50, Carousel()).ToUnit);
    }

    [Theory]
    [InlineData(1, 3)]
    [InlineData(0, 8)]
    [InlineData(9, 1)]
    public void Sample_AnyTrip_StartsAtFromEndsAtTarget(int from, int to)
    {
        var c = Carousel();
        var plan = TravelPlanner.Plan(from, to, c);

        Assert.Equal(c.CenterOf(from), plan.Sample(0).CameraXMm, 6);
        Assert.Equal(c.CenterOf(to), plan.Sample(1).CameraXMm, 6);
    }

    [Fact]
    public void Sample_Rush_StartsSlowAndEndsSlow()
    {
        var c = Carousel();
        var plan = TravelPlanner.Plan(0, 8, c);
        var total = c.CenterOf(8) - c.CenterOf(0);

        Assert.True(plan.Sample(0.1).CameraXMm - c.CenterOf(0) < total * 0.05, "eases in");
        Assert.Equal(c.CenterOf(0) + (total / 2), plan.Sample(0.5).CameraXMm, 6);
        Assert.True(c.CenterOf(8) - plan.Sample(0.9).CameraXMm < total * 0.05, "eases out");
    }

    [Theory]
    [InlineData(0, 9)]
    [InlineData(9, 0)]
    [InlineData(2, 3)]
    public void Sample_Progress_NeverGoesBackwards(int from, int to)
    {
        var plan = TravelPlanner.Plan(from, to, Carousel());
        var direction = Math.Sign(to - from);
        var previous = plan.Sample(0).CameraXMm;

        for (var i = 1; i <= 100; i++)
        {
            var x = plan.Sample(i / 100.0).CameraXMm;
            Assert.True((x - previous) * direction >= -1e-6, $"step {i}");
            previous = x;
        }
    }
}
