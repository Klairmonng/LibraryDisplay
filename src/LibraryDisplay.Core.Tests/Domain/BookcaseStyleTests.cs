using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Storage;

namespace LibraryDisplay.Core.Tests.Domain;

public sealed class BookcaseStyleTests
{
    [Fact]
    public void Concrete_ContainsExactlyFiveNonAutoStyles()
    {
        Assert.Equal(
            [BookcaseStyle.ClassicOak, BookcaseStyle.DarkStudy, BookcaseStyle.Gothic, BookcaseStyle.SciFi, BookcaseStyle.Modern],
            BookcaseStyles.Concrete);
        Assert.DoesNotContain(BookcaseStyle.Auto, BookcaseStyles.Concrete);
    }

    [Theory]
    [InlineData(BookcaseStyle.Auto, "auto", "Automatic (by genre)")]
    [InlineData(BookcaseStyle.ClassicOak, "classic_oak", "Classic oak")]
    [InlineData(BookcaseStyle.DarkStudy, "dark_study", "Dark study")]
    [InlineData(BookcaseStyle.Gothic, "gothic", "Gothic fantasy")]
    [InlineData(BookcaseStyle.SciFi, "scifi", "Sci-fi industrial")]
    [InlineData(BookcaseStyle.Modern, "modern", "Modern minimal")]
    public void DbValueAndDisplayName_EveryStyle_RoundTripsAndMatchesContract(BookcaseStyle style, string dbValue, string displayName)
    {
        Assert.Equal(dbValue, style.ToDbValue());
        Assert.Equal(style, BookcaseStyles.FromDbValue(dbValue));
        Assert.Equal(displayName, style.DisplayName());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("unknown")]
    [InlineData("CLASSIC_OAK")]
    public void FromDbValue_UnknownOrNull_DefaultsToAuto(string? value)
    {
        Assert.Equal(BookcaseStyle.Auto, BookcaseStyles.FromDbValue(value));
    }

    [Theory]
    [InlineData("Fantasy", BookcaseStyle.Gothic)]
    [InlineData("Horror", BookcaseStyle.Gothic)]
    [InlineData("Science Fiction", BookcaseStyle.SciFi)]
    [InlineData("Sci-Fi", BookcaseStyle.SciFi)]
    [InlineData("Science & Nature", BookcaseStyle.SciFi)]
    [InlineData("Comics & Graphic Novels", BookcaseStyle.SciFi)]
    [InlineData("Historical Fiction", BookcaseStyle.DarkStudy)]
    [InlineData("Classics", BookcaseStyle.DarkStudy)]
    [InlineData("Mystery & Thriller", BookcaseStyle.DarkStudy)]
    [InlineData("Biography & Memoir", BookcaseStyle.DarkStudy)]
    [InlineData("Non-fiction", BookcaseStyle.DarkStudy)]
    [InlineData("Romance", BookcaseStyle.Modern)]
    [InlineData("Poetry", BookcaseStyle.Modern)]
    [InlineData("Literary Fiction", BookcaseStyle.Modern)]
    [InlineData("Self-help", BookcaseStyle.Modern)]
    [InlineData("Young Adult", BookcaseStyle.Modern)]
    [InlineData("Children's", BookcaseStyle.Modern)]
    [InlineData("Other", BookcaseStyle.ClassicOak)]
    [InlineData("Cookbooks", BookcaseStyle.ClassicOak)]
    public void SuggestForGenre_EnglishNames_MapToExpectedPreset(string name, BookcaseStyle expected)
    {
        var genre = new Genre(1, name, 0, [], name == "Other");

        Assert.Equal(expected, BookcaseStyles.SuggestForGenre(genre));
    }

    [Theory]
    [InlineData("Фентъзи", BookcaseStyle.Gothic)]
    [InlineData("УЖАСИ И ХОРЪР", BookcaseStyle.Gothic)]
    [InlineData("Научна фантастика", BookcaseStyle.SciFi)]
    [InlineData("Фантастика", BookcaseStyle.SciFi)]
    [InlineData("Комикси и манга", BookcaseStyle.SciFi)]
    [InlineData("Българска класика", BookcaseStyle.DarkStudy)]
    [InlineData("Исторически романи", BookcaseStyle.DarkStudy)]
    [InlineData("Криминален трилър", BookcaseStyle.DarkStudy)]
    [InlineData("Биографии и мемоари", BookcaseStyle.DarkStudy)]
    [InlineData("Философия", BookcaseStyle.DarkStudy)]
    [InlineData("Поезия", BookcaseStyle.Modern)]
    [InlineData("Романс", BookcaseStyle.Modern)]
    [InlineData("Детска литература", BookcaseStyle.Modern)]
    [InlineData("Юношеска проза", BookcaseStyle.Modern)]
    [InlineData("Психология и самопомощ", BookcaseStyle.Modern)]
    [InlineData("Кулинария", BookcaseStyle.ClassicOak)]
    public void SuggestForGenre_BulgarianCyrillicNames_MapToExpectedPreset(string name, BookcaseStyle expected)
    {
        var genre = new Genre(1, name, 0, [], false);

        Assert.Equal(expected, BookcaseStyles.SuggestForGenre(genre));
    }

    [Fact]
    public void SuggestForGenre_UnmatchedName_UsesFoldedKeywords()
    {
        var gothicByKeyword = new Genre(1, "Любими", 0, ["МАГИЯ", "приключения"], false);
        var sciFiByKeyword = new Genre(2, "Бъдеще", 1, ["Антиутопия"], false);
        var darkStudyByKeyword = new Genre(3, "Загадки", 2, ["детектив"], false);
        var modernByKeyword = new Genre(4, "Сборник", 3, ["Стихове"], false);

        Assert.Equal(BookcaseStyle.Gothic, BookcaseStyles.SuggestForGenre(gothicByKeyword));
        Assert.Equal(BookcaseStyle.SciFi, BookcaseStyles.SuggestForGenre(sciFiByKeyword));
        Assert.Equal(BookcaseStyle.DarkStudy, BookcaseStyles.SuggestForGenre(darkStudyByKeyword));
        Assert.Equal(BookcaseStyle.Modern, BookcaseStyles.SuggestForGenre(modernByKeyword));
    }

    [Fact]
    public void SuggestForGenre_EveryDefaultGenre_ResolvesToConcreteStyle()
    {
        foreach (var (name, keywords) in DefaultGenres.All)
        {
            var genre = new Genre(1, name, 0, keywords, name == DefaultGenres.OtherName);
            var suggested = BookcaseStyles.SuggestForGenre(genre);

            Assert.Contains(suggested, BookcaseStyles.Concrete);
            if (genre.IsOther)
            {
                Assert.Equal(BookcaseStyle.ClassicOak, suggested);
            }
        }
    }

    [Fact]
    public void Resolve_FollowsGlobalThenGenreThenAutoPrecedence()
    {
        var autoFantasy = new Genre(1, "Fantasy", 0, [], false);
        var customFantasy = autoFantasy with { Style = BookcaseStyle.Modern };

        Assert.Equal(BookcaseStyle.Gothic, BookcaseStyles.Resolve(autoFantasy, BookcaseStyle.Auto));
        Assert.Equal(BookcaseStyle.Modern, BookcaseStyles.Resolve(customFantasy, BookcaseStyle.Auto));
        Assert.Equal(BookcaseStyle.SciFi, BookcaseStyles.Resolve(customFantasy, BookcaseStyle.SciFi));
        Assert.Equal(BookcaseStyle.DarkStudy, BookcaseStyles.Resolve(autoFantasy, BookcaseStyle.DarkStudy));
    }
}
