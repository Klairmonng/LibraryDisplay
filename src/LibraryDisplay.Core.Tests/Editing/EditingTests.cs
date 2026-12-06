using System.IO.Pipes;
using System.Net;
using System.Net.Http.Headers;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Editing;
using LibraryDisplay.Core.Infrastructure;
using LibraryDisplay.Core.Ipc;
using LibraryDisplay.Core.Layout;
using LibraryDisplay.Core.Metadata;
using LibraryDisplay.Core.Storage;
using LibraryDisplay.Core.Tests.Metadata;
using LibraryDisplay.Core.Tests.Storage;

namespace LibraryDisplay.Core.Tests.Editing;

internal static class EditingData
{
    public static readonly Genre Fantasy = new(1, "Fantasy", 0, ["fantasy", "фентъзи"], false);
    public static readonly Genre Classics = new(2, "Classics", 1, ["classics", "класика", "българска класика"], false);
    public static readonly Genre Other = new(3, "Other", 2, [], true);
    public static readonly IReadOnlyList<Genre> Genres = [Fantasy, Classics, Other];

    public static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F'];
    public static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D];

    public static EditionInfo Edition(string id, string? physicalFormat, string? cover = null, string? isbn13 = null) => new()
    {
        Source = BookSource.OpenLibrary,
        EditionRef = id,
        WorkRef = "OL27482W",
        Title = "The Hobbit",
        PhysicalFormat = physicalFormat,
        Format = FormatNormalizer.Normalize(physicalFormat),
        CoverUrl = cover,
        CoverThumbUrl = cover is null ? null : cover.Replace("-L.jpg", "-M.jpg", StringComparison.Ordinal),
        Isbn13 = isbn13,
        PageCount = 310,
        Dimensions = new Dimensions(210, 140, 25),
    };
}

public sealed class BookDraftTests
{
    private static readonly WorkSummary Work = new()
    {
        Source = BookSource.OpenLibrary,
        WorkRef = "OL27482W",
        Title = "The Hobbit",
        Authors = ["J. R. R. Tolkien"],
        Languages = ["en"],
        CoverUrl = "https://covers.openlibrary.org/b/id/1-L.jpg",
    };

    [Fact]
    public void FromEdition_SameFormat_TakesIsbnSizeAndWorkAuthors()
    {
        var edition = EditingData.Edition("OL1M", "Hardcover", "https://covers.openlibrary.org/b/id/9-L.jpg", "9780261102217");

        var draft = BookDraftFactory.FromEdition(edition, BookFormat.Hardcover, EditingData.Genres, Work,
            new WorkDetails("<p>Bilbo goes there. And back again. He finds a ring. It matters.</p>", ["Fantasy fiction"]));

        Assert.Equal("9780261102217", draft.Isbn);
        Assert.Equal("OL1M", draft.SourceRef);
        Assert.Equal(210, draft.Dimensions.HeightMm);
        Assert.Equal("J. R. R. Tolkien", draft.Authors);
        Assert.Equal("en", draft.Language);
        Assert.Equal(EditingData.Fantasy.Id, draft.GenreId);
        Assert.Equal("Bilbo goes there. And back again. He finds a ring.", draft.Summary);
        Assert.Equal("https://covers.openlibrary.org/b/id/9-L.jpg", draft.CoverUrl);
        Assert.False(draft.SummaryManual);
    }

    [Fact]
    public void FromEdition_OtherFormatCover_DropsIsbnAndSize()
    {
        var paperback = EditingData.Edition("OL2M", "Paperback", "https://covers.openlibrary.org/b/id/5-L.jpg", "9780547928227");

        var draft = BookDraftFactory.FromEdition(paperback, BookFormat.Ebook, EditingData.Genres, Work);

        Assert.Null(draft.Isbn);
        Assert.True(draft.Dimensions.IsEmpty);
        Assert.Equal("OL27482W", draft.SourceRef);
        Assert.Equal(BookFormat.Ebook, draft.Format);
        Assert.Equal("https://covers.openlibrary.org/b/id/5-L.jpg", draft.CoverUrl);
    }

    [Fact]
    public void FromEdition_CyrillicSubjects_SuggestsGenre()
    {
        var edition = EditingData.Edition("g1", null) with
        {
            Source = BookSource.GoogleBooks,
            Title = "Под игото",
            Authors = ["Иван Вазов"],
            Language = "bg",
            Subjects = ["Българска класика"],
        };

        var draft = BookDraftFactory.FromEdition(edition, BookFormat.Paperback, EditingData.Genres);

        Assert.Equal(EditingData.Classics.Id, draft.GenreId);
        Assert.Equal("Иван Вазов", draft.Authors);
        Assert.Equal(BookSource.GoogleBooks, draft.Source);
    }

    [Fact]
    public void Manual_NewDraft_IsOtherGenreAndNeedsTitle()
    {
        var draft = BookDraftFactory.Manual(EditingData.Genres);

        Assert.Equal(EditingData.Other.Id, draft.GenreId);
        Assert.Equal(BookSource.Manual, draft.Source);
        Assert.Contains("Enter a title.", draft.Validate());
    }

    [Theory]
    [InlineData("978-0-261-10221-7", null, null, 0)]
    [InlineData("9780261102218", null, null, 1)] // bad checksum
    [InlineData("", 0, null, 1)]
    [InlineData(null, 320, "bgr", 1)]
    [InlineData(null, 320, "bg", 0)]
    public void Validate_FieldRules_ReportsProblems(string? isbn, int? pages, string? language, int expectedErrors)
    {
        var draft = new BookDraft { Title = "Тютюн", Isbn = isbn, PageCount = pages, Language = language, GenreId = 3 };

        Assert.Equal(expectedErrors, draft.Validate().Count);
    }

    [Fact]
    public void ToBook_Isbn10_StoredAsIsbn13AndIsbn10()
    {
        var draft = new BookDraft { Title = "  Тютюн ", Authors = "Димитър Димов ;", Isbn = "0-261-10221-4", GenreId = 3, Language = "BG" };

        var book = draft.ToBook(new DateTimeOffset(2026, 12, 5, 9, 0, 0, TimeSpan.Zero));

        Assert.Equal("Тютюн", book.Title);
        Assert.Equal("Димитър Димов", book.Authors);
        Assert.Equal("9780261102217", book.Isbn13);
        Assert.Equal("0261102214", book.Isbn10);
        Assert.Equal("bg", book.Language);
    }

    [Fact]
    public void ToBook_ManualSummary_KeptEvenWithBlurb()
    {
        var draft = new BookDraft
        {
            Title = "Тютюн",
            GenreId = 3,
            DescriptionRaw = "Роман за тютюневата индустрия. Втора част. Трета. Четвърта.",
            Summary = "Моето резюме.",
            SummaryManual = true,
        };

        Assert.Equal("Моето резюме.", draft.ToBook(DateTimeOffset.UnixEpoch).Summary);
        Assert.Equal("Роман за тютюневата индустрия. Втора част. Трета.", (draft with { SummaryManual = false }).ToBook(DateTimeOffset.UnixEpoch).Summary);
    }

    [Fact]
    public void ToBook_Editing_KeepsIdDateAndCover()
    {
        var existing = new Book
        {
            Id = 42,
            Title = "Old",
            Format = BookFormat.Paperback,
            Source = BookSource.Manual,
            SpineColor = Rgb.NeutralGrey,
            GenreId = 3,
            CoverFile = "42-1.jpg",
            AddedAt = DateTimeOffset.UnixEpoch,
        };

        var book = (BookDraftFactory.FromBook(existing) with { Title = "New" }).ToBook(DateTimeOffset.Now, existing);

        Assert.Equal(42, book.Id);
        Assert.Equal("New", book.Title);
        Assert.Equal("42-1.jpg", book.CoverFile);
        Assert.Equal(DateTimeOffset.UnixEpoch, book.AddedAt);
    }

    [Fact]
    public void FromBook_SummaryDiffersFromBlurb_MarkedManual()
    {
        var book = new Book
        {
            Title = "Под игото",
            Format = BookFormat.Paperback,
            Source = BookSource.Manual,
            SpineColor = Rgb.NeutralGrey,
            GenreId = 3,
            Summary = "Написано от мен.",
            DescriptionRaw = "Роман. За Бяла черква.",
            AddedAt = DateTimeOffset.UnixEpoch,
        };

        Assert.True(BookDraftFactory.FromBook(book).SummaryManual);
        Assert.False(BookDraftFactory.FromBook(book with { Summary = "Роман. За Бяла черква." }).SummaryManual);
    }

    [Fact]
    public void FallbackSpineColor_SameTitleAnyCase_SameColour()
    {
        Assert.Equal(BookDraftRules.FallbackSpineColor("Тютюн"), BookDraftRules.FallbackSpineColor("  ТЮТЮН "));
        Assert.Contains(BookDraftRules.FallbackSpineColor("The Hobbit"), BookDraftRules.FallbackPalette);
    }

    [Theory]
    [InlineData("A;B", "A; B")]
    [InlineData(" Tolkien, J. R. R. ; ", "Tolkien, J. R. R.")]
    [InlineData("  ", "")]
    public void NormalizeAuthors_Separators_Normalised(string input, string expected) =>
        Assert.Equal(expected, BookDraftRules.NormalizeAuthors(input));

    [Theory]
    [InlineData("", true, null)]
    [InlineData(" 320 ", true, 320)]
    [InlineData("12a", false, null)]
    public void TryParseOptionalInt_Text_Parsed(string text, bool ok, int? expected)
    {
        Assert.Equal(ok, BookDraftRules.TryParseOptionalInt(text, out var value));
        Assert.Equal(expected, value);
    }
}

public sealed class CoverChoicesTests
{
    private static readonly IReadOnlyList<EditionInfo> Editions =
    [
        EditingData.Edition("pb", "Paperback", "https://c/b/id/1-L.jpg"),
        EditingData.Edition("hc1", "Hardcover", "https://c/b/id/2-L.jpg"),
        EditingData.Edition("unknown", null, "https://c/b/id/3-L.jpg"),
        EditingData.Edition("hc-nocover", "Hardcover"),
        EditingData.Edition("hc2", "hardback", "https://c/b/id/2-L.jpg"), // same image as hc1
        EditingData.Edition("mm", "Mass Market Paperback", "https://c/b/id/4-L.jpg"),
    ];

    [Fact]
    public void For_Hardcover_ExactThenUnknownWithoutDuplicates()
    {
        var choices = CoverChoices.For(Editions, BookFormat.Hardcover);

        Assert.Equal(["hc1", "unknown"], choices.Items.Select(c => c.Edition.EditionRef));
        Assert.Equal([true, false], choices.Items.Select(c => c.FormatMatches));
        Assert.False(choices.ShowingAllCovers);
        Assert.Equal("https://c/b/id/2-M.jpg", choices.Items[0].ThumbUrl);
    }

    [Fact]
    public void For_NoMatchingCovers_OffersAllCoversOfWork()
    {
        var choices = CoverChoices.For(Editions.Where(e => e.EditionRef is "pb" or "mm").ToList(), BookFormat.Audiobook);

        Assert.True(choices.ShowingAllCovers);
        Assert.Equal(["pb", "mm"], choices.Items.Select(c => c.Edition.EditionRef));
    }

    [Fact]
    public void For_Ebook_WorkCoversFollow()
    {
        var choices = CoverChoices.For(Editions, BookFormat.Ebook);

        Assert.False(choices.ShowingAllCovers);
        Assert.Equal(["unknown", "pb", "hc1", "mm"], choices.Items.Select(c => c.Edition.EditionRef));
    }

    [Fact]
    public void For_PinnedIsbnEdition_ComesFirst()
    {
        var pinned = EditingData.Edition("isbn", "Paperback", "https://c/b/id/9-L.jpg");

        var choices = CoverChoices.For(Editions, BookFormat.Paperback, pinned);

        Assert.Equal("isbn", choices.Items[0].Edition.EditionRef);
        Assert.Equal("pb", choices.Items[1].Edition.EditionRef);
    }

    [Fact]
    public void For_NoCoversAtAll_Empty()
    {
        var choices = CoverChoices.For([EditingData.Edition("x", "Hardcover")], BookFormat.Hardcover);

        Assert.Empty(choices.Items);
        Assert.False(choices.ShowingAllCovers);
    }

    [Fact]
    public void For_Preference_OwnTitleAndLanguageFirst()
    {
        IReadOnlyList<EditionInfo> editions =
        [
            EditingData.Edition("pt", "Hardcover", "https://c/1-L.jpg") with { Title = "O Hobbit", Language = "pt" },
            EditingData.Edition("de", "Hardcover", "https://c/2-L.jpg") with { Title = "Der Hobbit", Language = "de" },
            EditingData.Edition("en-us", "Hardcover", "https://c/3-L.jpg") with { Language = "en" },
            EditingData.Edition("en-untitled-lang", "Hardcover", "https://c/4-L.jpg"),
        ];

        var choices = CoverChoices.For(editions, BookFormat.Hardcover, prefer: new CoverPreference("the hobbit", "en"));

        Assert.Equal(["en-us", "en-untitled-lang", "pt", "de"], choices.Items.Select(c => c.Edition.EditionRef));
    }

    [Fact]
    public void CoverPreference_CyrillicTitle_Bulgarian()
    {
        var work = new WorkSummary { Source = BookSource.OpenLibrary, WorkRef = "W", Title = "Под игото", Languages = ["it", "bg", "en"] };

        Assert.Equal(new CoverPreference("Под игото", "bg"), CoverPreference.For(work));
        Assert.Equal("de", CoverPreference.For(work with { Title = "Der Hobbit", Languages = ["de"] }).Language);
    }

    [Theory]
    [InlineData("May 2003", "2003")]
    [InlineData("2003-05-01", "2003")]
    [InlineData("1937", "1937")]
    [InlineData("12345", null)]
    [InlineData(null, null)]
    public void YearOf_FreeText_FirstYear(string? date, string? expected) => Assert.Equal(expected, CoverChoices.YearOf(date));

    [Fact]
    public void Caption_Edition_FormatPublisherYear()
    {
        var choice = new CoverChoice(EditingData.Edition("x", "hardback") with { Publisher = "Allen & Unwin", PublishDate = "1937" }, "u", null, true);

        Assert.Equal("Hardcover · Allen & Unwin · 1937", choice.Caption);
    }
}

public sealed class CoverRulesTests
{
    [Theory]
    [InlineData("https://example.com/a.jpg", true)]
    [InlineData("http://ciela.com/media/cover.webp?x=1", true)]
    [InlineData("ftp://example.com/a.jpg", false)]
    [InlineData("file:///C:/a.jpg", false)]
    [InlineData("example.com/a.jpg", false)]
    [InlineData("", false)]
    public void TryParseImageUrl_Schemes_OnlyHttp(string text, bool ok) => Assert.Equal(ok, CoverRules.TryParseImageUrl(text, out _));

    [Fact]
    public void Sniff_MagicBytes_Recognised()
    {
        Assert.Equal(ImageKind.Jpeg, CoverRules.Sniff(EditingData.Jpeg));
        Assert.Equal(ImageKind.Png, CoverRules.Sniff(EditingData.Png));
        Assert.Equal(ImageKind.Webp, CoverRules.Sniff("RIFF\0\0\0\0WEBPVP8 "u8));
        Assert.Equal(ImageKind.Unknown, CoverRules.Sniff("<html>"u8));
    }

    [Theory]
    [InlineData(800, 1200, 800, 1200)]
    [InlineData(2000, 3000, 800, 1200)]
    [InlineData(300, 450, 300, 450)]
    public void StoredSize_TallImages_ScaledTo1200(int w, int h, int ew, int eh) => Assert.Equal((ew, eh), CoverRules.StoredSize(w, h));

    [Theory]
    [InlineData(500, 800, true)]
    [InlineData(4001, 800, false)]
    [InlineData(4, 800, false)]
    public void CheckDimensions_Limits(int w, int h, bool ok) => Assert.Equal(ok, CoverRules.CheckDimensions(w, h) is null);
}

public sealed class CoverDownloaderTests
{
    private static HttpResponseMessage Bytes(byte[] data, long? declaredLength = null)
    {
        var content = new ByteArrayContent(data);
        content.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        if (declaredLength is not null)
        {
            content.Headers.ContentLength = declaredLength;
        }

        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    [Fact]
    public async Task DownloadAsync_Jpeg_ReturnedAndCached()
    {
        var handler = new FakeHandler().Route("/cover.jpg", () => Bytes(EditingData.Jpeg));
        var downloader = new CoverDownloader(CoverDownloader.CreateDefaultClient(handler));

        var first = await downloader.DownloadAsync("https://shop.example/cover.jpg", TestContext.Current.CancellationToken);
        var second = await downloader.DownloadAsync("https://shop.example/cover.jpg", TestContext.Current.CancellationToken);

        Assert.True(first.IsOk);
        Assert.Equal(EditingData.Jpeg, second.Value);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task DownloadAsync_HtmlPage_RejectedAsNotImage()
    {
        var handler = new FakeHandler().Route("/page", HttpStatusCode.OK, "<html>книга</html>");
        var downloader = new CoverDownloader(CoverDownloader.CreateDefaultClient(handler));

        var result = await downloader.DownloadAsync("https://shop.example/page", TestContext.Current.CancellationToken);

        Assert.False(result.IsOk);
        Assert.Equal(CoverRules.NotImageMessage, result.Message);
    }

    [Fact]
    public async Task DownloadAsync_DeclaredTooLarge_Rejected()
    {
        var handler = new FakeHandler().Route("/big.jpg", () => Bytes(EditingData.Jpeg, CoverRules.MaxBytes + 1));
        var downloader = new CoverDownloader(CoverDownloader.CreateDefaultClient(handler));

        var result = await downloader.DownloadAsync("https://shop.example/big.jpg", TestContext.Current.CancellationToken);

        Assert.Equal(CoverRules.TooLargeMessage, result.Message);
    }

    [Fact]
    public async Task DownloadAsync_NotHttp_RejectedWithoutRequest()
    {
        var handler = new FakeHandler();
        var downloader = new CoverDownloader(CoverDownloader.CreateDefaultClient(handler));

        var result = await downloader.DownloadAsync("file:///C:/Windows/win.ini", TestContext.Current.CancellationToken);

        Assert.False(result.IsOk);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task DownloadAsync_Missing_NotFound()
    {
        var downloader = new CoverDownloader(CoverDownloader.CreateDefaultClient(new FakeHandler()));

        var result = await downloader.DownloadAsync("https://covers.openlibrary.org/b/id/0-L.jpg", TestContext.Current.CancellationToken);

        Assert.Equal(LookupStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task DownloadAsync_ExceedsCacheLimit_EvictsOldestEntry()
    {
        var handler = new FakeHandler().Route("covers.openlibrary.org", () => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(EditingData.Jpeg),
        });
        var downloader = new CoverDownloader(CoverDownloader.CreateDefaultClient(handler), maxCacheEntries: 2);
        var ct = TestContext.Current.CancellationToken;

        Assert.True((await downloader.DownloadAsync("https://covers.openlibrary.org/b/id/1-L.jpg", ct)).IsOk);
        Assert.True((await downloader.DownloadAsync("https://covers.openlibrary.org/b/id/2-L.jpg", ct)).IsOk);
        Assert.True((await downloader.DownloadAsync("https://covers.openlibrary.org/b/id/3-L.jpg", ct)).IsOk); // evicts 1

        Assert.True((await downloader.DownloadAsync("https://covers.openlibrary.org/b/id/2-L.jpg", ct)).IsOk); // cached
        Assert.Equal(3, handler.Requests.Count);

        Assert.True((await downloader.DownloadAsync("https://covers.openlibrary.org/b/id/1-L.jpg", ct)).IsOk); // evicted -> refetched
        Assert.Equal(4, handler.Requests.Count);
    }
}

public sealed class LibraryFilterTests
{
    private static Book B(long id, string title, string authors, BookFormat format = BookFormat.Paperback, long genre = 3, string? isbn = null) => new()
    {
        Id = id,
        Title = title,
        Authors = authors,
        Format = format,
        Source = BookSource.Manual,
        SpineColor = Rgb.NeutralGrey,
        GenreId = genre,
        Isbn13 = isbn,
        AddedAt = DateTimeOffset.UnixEpoch,
    };

    private static readonly IReadOnlyList<Book> Books =
    [
        B(1, "Тютюн", "Димитър Димов", isbn: "9789540900002"),
        B(2, "The Hobbit", "J. R. R. Tolkien", BookFormat.Hardcover, genre: 1),
        B(3, "Под игото", "Иван Вазов", genre: 2),
        B(4, "Ábsalom", "W. Faulkner", BookFormat.Ebook),
    ];

    [Theory]
    [InlineData("tyutyun", new long[] { 1 })]
    [InlineData("ВАЗОВ", new long[] { 3 })]
    [InlineData("vazov", new long[] { 3 })]
    [InlineData("absalom", new long[] { 4 })]
    [InlineData("0000", new long[] { 1 })]
    [InlineData("", new long[] { 4, 2, 3, 1 })]
    public void Apply_Text_MatchesAcrossScripts(string text, long[] expected) =>
        Assert.Equal(expected, LibraryFilter.Apply(Books, new LibraryFilterOptions(text)).Select(b => b.Id));

    [Fact]
    public void Apply_GenreAndFormat_Narrowed()
    {
        Assert.Equal([2L], LibraryFilter.Apply(Books, new LibraryFilterOptions(GenreId: 1)).Select(b => b.Id));
        Assert.Equal([4L], LibraryFilter.Apply(Books, new LibraryFilterOptions(Format: BookFormat.Ebook)).Select(b => b.Id));
        Assert.Empty(LibraryFilter.Apply(Books, new LibraryFilterOptions("tolkien", GenreId: 2)));
    }
}

public sealed class GenreRulesTests
{
    [Theory]
    [InlineData("fantasy", false)]
    [InlineData("  Фентъзи ", true)]
    [InlineData("", false)]
    [InlineData("Cozy Mysteries", true)]
    public void ValidateName_Names_UniqueIgnoringCase(string name, bool ok) =>
        Assert.Equal(ok, GenreRules.ValidateName(name, EditingData.Genres) is null);

    [Fact]
    public void ValidateName_CyrillicCaseClash_Rejected()
    {
        var genres = EditingData.Genres.Append(new Genre(9, "Фентъзи", 5, [], false)).ToList();

        Assert.NotNull(GenreRules.ValidateName("фентъзи", genres));
        Assert.Null(GenreRules.ValidateName("ФЕНТЪЗИ", genres, exceptId: 9)); // renaming itself
    }

    [Fact]
    public void ParseKeywords_CommasAndLines_DistinctTrimmed() =>
        Assert.Equal(["fantasy", "фентъзи", "magic"], GenreRules.ParseKeywords("fantasy, фентъзи\nmagic; Fantasy,,"));

    [Fact]
    public void Move_UpAndDown_OtherStaysLast()
    {
        Assert.Equal([2L, 1L, 3L], GenreRules.Move(EditingData.Genres, 2, -1));
        Assert.Equal([1L, 2L, 3L], GenreRules.Move(EditingData.Genres, 2, +1)); // already last before Other
        Assert.Equal([1L, 2L, 3L], GenreRules.Move(EditingData.Genres, 3, -1)); // Other never moves
    }
}

public sealed class LibraryEditorTests : DatabaseTestBase
{
    private readonly FakeClock _clock = new(new DateTimeOffset(2026, 12, 5, 9, 0, 0, TimeSpan.Zero));

    private LibraryEditor Editor() => new(Database, new AppPaths(Temp.Path), _clock);

    private BookDraft Draft(string isbn = "9789540905068") => new()
    {
        Title = "Тютюн",
        Authors = "Димитър Димов",
        Format = BookFormat.Paperback,
        Isbn = isbn,
        GenreId = Genres.GetAll().First(g => g.Name == "Classics").Id,
        SpineColor = Rgb.ParseHex("#7A1F1F"),
    };

    [Fact]
    public void Add_WithCover_WritesFileAndLinksIt()
    {
        var editor = Editor();

        var book = editor.Add(Draft(), EditingData.Jpeg);

        Assert.True(book.Id > 0);
        Assert.Equal($"{book.Id}-20261205090000000.jpg", book.CoverFile);
        Assert.Equal(EditingData.Jpeg, File.ReadAllBytes(editor.CoverPath(book)!));
        Assert.Equal(book.CoverFile, Books.Get(book.Id)!.CoverFile);
        Assert.Equal(_clock.GetUtcNow(), Books.Get(book.Id)!.AddedAt);
    }

    [Fact]
    public void Add_NonJpegCover_Throws() =>
        Assert.Throws<ArgumentException>(() => Editor().Add(Draft(), EditingData.Png));

    [Fact]
    public void FindDuplicates_SameIsbnAndFormat_Found()
    {
        var editor = Editor();
        var first = editor.Add(Draft("978-954-09-0506-8"), null);

        Assert.Single(editor.FindDuplicates(Draft()));
        Assert.Empty(editor.FindDuplicates(Draft() with { Format = BookFormat.Hardcover }));
        Assert.Empty(editor.FindDuplicates(Draft(), exceptId: first.Id));
        Assert.Empty(editor.FindDuplicates(Draft() with { Isbn = null }));
    }

    [Fact]
    public void Update_NewCover_ReplacesFileAndDeletesOld()
    {
        var editor = Editor();
        var book = editor.Add(Draft(), EditingData.Jpeg);
        var oldPath = editor.CoverPath(book)!;
        _clock.Advance(TimeSpan.FromMinutes(1));

        var updated = editor.Update(book.Id, Draft() with { Title = "Тютюн (2 тома)" }, new CoverUpdate(EditingData.Jpeg));

        Assert.NotEqual(book.CoverFile, updated.CoverFile);
        Assert.False(File.Exists(oldPath));
        Assert.True(File.Exists(editor.CoverPath(updated)!));
        Assert.Equal("Тютюн (2 тома)", Books.Get(book.Id)!.Title);
    }

    [Fact]
    public void Update_RemoveCover_GeneratedCoverAndFileGone()
    {
        var editor = Editor();
        var book = editor.Add(Draft(), EditingData.Jpeg);
        var path = editor.CoverPath(book)!;

        var updated = editor.Update(book.Id, Draft(), CoverUpdate.Remove);

        Assert.Null(updated.CoverFile);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void Update_GenreChanged_ForgetsShelfSlot()
    {
        var editor = Editor();
        var book = editor.Add(Draft(), null);
        editor.ShelfOrder.SaveGenre(book.GenreId, new Dictionary<long, ShelfSlot> { [book.Id] = new(0, 0) });
        var fantasy = Genres.GetAll().First(g => g.Name == "Fantasy").Id;

        editor.Update(book.Id, Draft() with { GenreId = fantasy });

        Assert.False(editor.ShelfOrder.GetAll().ContainsKey(book.Id));
        Assert.Equal(fantasy, Books.Get(book.Id)!.GenreId);
    }

    [Fact]
    public void Update_ReadingStatusChanged_ForgetsShelfSlotAndPersistsStatus()
    {
        var editor = Editor();
        var book = editor.Add(Draft(), null);
        editor.ShelfOrder.SaveGenre(book.GenreId, new Dictionary<long, ShelfSlot> { [book.Id] = new(0, 0) });

        var updated = editor.Update(book.Id, BookDraftFactory.FromBook(book) with { ReadingStatus = ReadingStatus.ToBeRead });

        Assert.Equal(ReadingStatus.ToBeRead, updated.ReadingStatus);
        Assert.Equal(ReadingStatus.ToBeRead, Books.Get(book.Id)!.ReadingStatus);
        Assert.False(editor.ShelfOrder.GetAll().ContainsKey(book.Id));
    }

    [Fact]
    public void SetReadingStatus_TogglesStatusClearsShelfSlotAndPreservesGenre()
    {
        var editor = Editor();
        var book = editor.Add(Draft(), null);
        editor.ShelfOrder.SaveGenre(book.GenreId, new Dictionary<long, ShelfSlot> { [book.Id] = new(0, 0) });

        var moved = editor.SetReadingStatus(book.Id, ReadingStatus.ToBeRead);

        Assert.Equal(ReadingStatus.ToBeRead, moved.ReadingStatus);
        Assert.Equal(book.GenreId, moved.GenreId);
        Assert.False(editor.ShelfOrder.GetAll().ContainsKey(book.Id));
        Assert.Equal(ReadingStatus.ToBeRead, Books.Get(book.Id)!.ReadingStatus);

        var restored = editor.SetReadingStatus(book.Id, ReadingStatus.Owned);
        Assert.Equal(ReadingStatus.Owned, restored.ReadingStatus);
    }

    [Fact]
    public void LibraryFilter_ByReadingStatus_FiltersCorrectly()
    {
        var editor = Editor();
        var owned = editor.Add(Draft() with { Title = "Под игото", ReadingStatus = ReadingStatus.Owned }, null);
        var tbr = editor.Add(Draft() with { Title = "Тютюн", ReadingStatus = ReadingStatus.ToBeRead }, null);

        var all = Books.GetAll();
        Assert.Equal([owned.Id], LibraryFilter.Apply(all, new LibraryFilterOptions(Status: ReadingStatus.Owned)).Select(b => b.Id));
        Assert.Equal([tbr.Id], LibraryFilter.Apply(all, new LibraryFilterOptions(Status: ReadingStatus.ToBeRead)).Select(b => b.Id));
        Assert.Equal(2, LibraryFilter.Apply(all, new LibraryFilterOptions(Status: null)).Count);
    }

    [Fact]
    public void Delete_BookWithCover_RowAndFileGone()
    {
        var editor = Editor();
        var book = editor.Add(Draft(), EditingData.Jpeg);
        var path = editor.CoverPath(book)!;

        Assert.True(editor.Delete(book.Id));
        Assert.Null(Books.Get(book.Id));
        Assert.False(File.Exists(path));
        Assert.False(editor.Delete(book.Id));
    }

    [Fact]
    public void Delete_CoverNamePointingOutsideCovers_OtherFileKept()
    {
        var editor = Editor();
        var book = editor.Add(Draft(), EditingData.Jpeg);
        var outside = Path.Combine(Temp.Path, "keep.txt");
        File.WriteAllText(outside, "не трий");
        Books.SetCoverFile(book.Id, @"..\keep.txt");

        Assert.Null(editor.CoverPath(Books.Get(book.Id)!));
        Assert.True(editor.Delete(book.Id));
        Assert.True(File.Exists(outside));
    }
}

public sealed class PipeClientTests
{
    [Fact]
    public async Task TrySendAsync_NoDisplay_FalseQuickly()
    {
        var sent = await PipeClient.TrySendAsync("LibraryDisplay.test-" + Guid.NewGuid().ToString("N"), new SettingsChangedMessage(),
            TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken);

        Assert.False(sent);
    }

    [Fact]
    public async Task TrySendAsync_Listening_MessageArrives()
    {
        var name = "LibraryDisplay.test-" + Guid.NewGuid().ToString("N");
        var ct = TestContext.Current.CancellationToken;
        await using var server = new NamedPipeServerStream(name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 4096, 4096);
        var connected = server.WaitForConnectionAsync(ct); // listening before the client connects, as the Display does
        var reading = Task.Run(async () =>
        {
            await connected;
            var messages = new List<IpcMessage>();
            await foreach (var message in IpcFraming.ReadMessagesAsync(server, ct))
            {
                messages.Add(message);
            }

            return messages;
        }, ct);

        var sent = await PipeClient.TrySendAsync(name, new LibraryChangedMessage(7, LibraryChange.Added), TimeSpan.FromSeconds(2), ct);
        var received = await reading;

        Assert.True(sent);
        Assert.Equal([new LibraryChangedMessage(7, LibraryChange.Added)], received);
    }
}

public sealed class PipeServerTests
{
    [Fact]
    public async Task Server_TwoClientsInTurn_BothMessagesHandled()
    {
        var name = "LibraryDisplay.test-" + Guid.NewGuid().ToString("N");
        var ct = TestContext.Current.CancellationToken;
        var received = new System.Collections.Concurrent.ConcurrentQueue<IpcMessage>();
        await using var server = new PipeServer(name, received.Enqueue);
        server.Start();
        await server.Listening;

        Assert.True(await PipeClient.TrySendAsync(name, new LibraryChangedMessage(5, LibraryChange.Added), TimeSpan.FromSeconds(2), ct));
        Assert.True(await PipeClient.TrySendAsync(name, new SettingsChangedMessage(), TimeSpan.FromSeconds(2), ct));
        for (var i = 0; i < 100 && received.Count < 2; i++)
        {
            await Task.Delay(20, ct);
        }

        Assert.Equal([new LibraryChangedMessage(5, LibraryChange.Added), new SettingsChangedMessage()], received.ToArray());
    }

    [Fact]
    public async Task DisposeAsync_Listening_StopsCleanly()
    {
        var server = new PipeServer("LibraryDisplay.test-" + Guid.NewGuid().ToString("N"), _ => { });
        server.Start();
        await server.Listening;

        await server.DisposeAsync();
    }
}
