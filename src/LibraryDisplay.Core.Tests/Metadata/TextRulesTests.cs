using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Metadata;
using LibraryDisplay.Core.Search;
using LibraryDisplay.Core.Storage;

namespace LibraryDisplay.Core.Tests.Metadata;

public sealed class HtmlTextTests
{
    [Theory]
    [InlineData("<p>Hello&nbsp;<b>world</b></p>", "Hello world")]
    [InlineData("Line one<br/>Line two", "Line one Line two")]
    [InlineData("<p>Първи</p><p>Втори &amp; трети</p>", "Първи Втори & трети")]
    [InlineData("<script>alert(1)</script>Safe", "Safe")]
    [InlineData("<!-- hidden -->Shown", "Shown")]
    [InlineData("A [link](https://openlibrary.org/x) here", "A link here")]
    [InlineData("  many \r\n\t spaces  ", "many spaces")]
    [InlineData("&quot;Quoted&quot; &#1041;", "\"Quoted\" Б")]
    [InlineData(null, "")]
    public void ToPlainText_Input_IsCleaned(string? html, string expected)
    {
        Assert.Equal(expected, HtmlText.ToPlainText(html));
    }
}

public sealed class SummaryShortenerTests
{
    [Fact]
    public void Shorten_FiveShortSentences_KeepsThree()
    {
        const string blurb = "One is here. Two is here! Three is here? Four is here. Five is here.";

        Assert.Equal("One is here. Two is here! Three is here?", SummaryShortener.Shorten(blurb));
    }

    [Fact]
    public void Shorten_Cyrillic_SplitsOnUpperCaseCyrillic()
    {
        const string blurb = "Романът разказва за Бяла черква. Действието е през 1875 г. Героят е Бойчо Огнянов. Има и любов.";

        var summary = SummaryShortener.Shorten(blurb);

        Assert.Equal("Романът разказва за Бяла черква. Действието е през 1875 г. Героят е Бойчо Огнянов.", summary);
    }

    [Fact]
    public void Shorten_LowerCaseAfterPeriod_IsNotASentenceEnd()
    {
        const string blurb = "It costs approx. ten coins. Second one. Third one. Fourth.";

        Assert.Equal("It costs approx. ten coins. Second one. Third one.", SummaryShortener.Shorten(blurb));
    }

    [Fact]
    public void Shorten_Initials_AreNotSentenceEnds()
    {
        const string blurb = "A classic by J. R. R. Tolkien. Another by Ив. Вазов. Third. Fourth.";

        Assert.Equal("A classic by J. R. R. Tolkien. Another by Ив. Вазов. Third.", SummaryShortener.Shorten(blurb));
    }

    [Fact]
    public void Shorten_Html_IsStrippedFirst()
    {
        Assert.Equal("Bilbo goes on an adventure. He meets a dragon.",
            SummaryShortener.Shorten("<p><i>Bilbo</i> goes on an adventure.</p><p>He meets a dragon.</p>"));
    }

    [Fact]
    public void Shorten_ExceedingLength_StopsBeforeTheSentenceThatOverflows()
    {
        var s1 = "First " + new string('a', 200) + ".";
        var s2 = "Second " + new string('b', 200) + ".";
        var s3 = "Third " + new string('c', 200) + ".";

        var summary = SummaryShortener.Shorten($"{s1} {s2} {s3}");

        Assert.Equal($"{s1} {s2}", summary);
        Assert.True(summary.Length <= SummaryShortener.MaxLength);
    }

    [Fact]
    public void Shorten_HugeFirstSentence_CutsAtWordWithEllipsis()
    {
        var words = string.Join(' ', Enumerable.Repeat("думата", 120)) + ".";

        var summary = SummaryShortener.Shorten(words + " Следващо.");

        Assert.EndsWith("думата…", summary, StringComparison.Ordinal);
        Assert.True(summary.Length <= SummaryShortener.MaxLength);
    }

    [Fact]
    public void Shorten_QuotesAfterTerminator_StayWithSentence()
    {
        Assert.Equal("He said \"Go!\" Then left. Bye.", SummaryShortener.Shorten("He said \"Go!\" Then left. Bye. More."));
    }

    [Fact]
    public void Shorten_Ellipsis_EndsSentence()
    {
        Assert.Equal("Wait… What? Yes.", SummaryShortener.Shorten("Wait… What? Yes. No."));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("<p> </p>")]
    public void Shorten_Empty_ReturnsEmpty(string? blurb)
    {
        Assert.Equal(string.Empty, SummaryShortener.Shorten(blurb));
    }

    [Fact]
    public void Shorten_NoTerminator_ReturnsWholeText()
    {
        Assert.Equal("Just a fragment", SummaryShortener.Shorten("Just a fragment"));
    }
}

public sealed class GenreSuggesterTests
{
    private static readonly IReadOnlyList<Genre> Genres = DefaultGenres.All
        .Select((g, i) => new Genre(i + 1, g.Name, i, g.Keywords, g.Name == DefaultGenres.OtherName))
        .ToList();

    [Theory]
    [InlineData("Fantasy", "Fantasy fiction", "Fiction", "Hobbits")]
    [InlineData("Fantasy", "Фентъзи")]
    [InlineData("Science Fiction", "Science fiction, English")]
    [InlineData("Science Fiction", "Научна фантастика")]
    [InlineData("Science Fiction", "SCI-FI")]
    [InlineData("Mystery & Thriller", "Detective and mystery stories", "Crime")]
    [InlineData("Mystery & Thriller", "Криминален роман", "Трилър")]
    [InlineData("Classics", "Българска класика")]
    [InlineData("Children's", "Children's stories")]
    [InlineData("Biography & Memoir", "Мемоари")]
    [InlineData("Self-help", "Self help techniques")]
    [InlineData("Poetry", "Поезия")]
    public void Suggest_Subjects_PicksExpectedGenre(string expected, params string[] subjects)
    {
        Assert.Equal(expected, GenreSuggester.Suggest(subjects, Genres).Name);
    }

    [Fact]
    public void Suggest_MostHitsWins()
    {
        var genre = GenreSuggester.Suggest(["Horror tales", "Ghost stories", "Fantasy"], Genres);

        Assert.Equal("Horror", genre.Name);
    }

    [Fact]
    public void Suggest_Tie_ListOrderWins()
    {
        Assert.Equal("Fantasy", GenreSuggester.Suggest(["Horror", "Fantasy"], Genres).Name);
    }

    [Fact]
    public void Suggest_WholeWordsOnly()
    {
        // "history" must not match inside "prehistory"; "science" not inside "conscience".
        Assert.Equal("Other", GenreSuggester.Suggest(["Prehistory", "Conscience"], Genres).Name);
    }

    [Theory]
    [InlineData]
    [InlineData("Cooking")]
    [InlineData("  ")]
    public void Suggest_NoHits_ReturnsOther(params string[] subjects)
    {
        Assert.True(GenreSuggester.Suggest(subjects, Genres).IsOther);
    }

    [Fact]
    public void Suggest_UserKeyword_IsUsed()
    {
        var custom = Genres.Select(g => g.Name == "Poetry" ? g with { Keywords = [.. g.Keywords, "haiku"] } : g).ToList();

        Assert.Equal("Poetry", GenreSuggester.Suggest(["Haiku"], custom).Name);
    }
}

public sealed class TextFoldingTests
{
    [Theory]
    [InlineData("Café", "cafe")]
    [InlineData("ÉCOLE Ñandú", "ecole nandu")]
    [InlineData("ПОД ИГОТО", "под игото")]
    [InlineData("Йовков", "йовков")]
    [InlineData("Straße", "strase")]
    [InlineData("Łódź", "lodz")]
    [InlineData(null, "")]
    public void Fold_Text_IsLowerWithoutLatinMarks(string? text, string expected)
    {
        Assert.Equal(expected, TextFolding.Fold(text));
    }

    [Theory]
    [InlineData("Sci-Fi!", "sci fi")]
    [InlineData("  Children's   books ", "children s books")]
    [InlineData("Мистерия/Трилър", "мистерия трилър")]
    public void FoldWords_Punctuation_BecomesSingleSpaces(string text, string expected)
    {
        Assert.Equal(expected, TextFolding.FoldWords(text));
    }
}
