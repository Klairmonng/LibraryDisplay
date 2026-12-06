using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Editing;
using LibraryDisplay.Core.Import;
using LibraryDisplay.Core.Layout;
using LibraryDisplay.Core.Tests.Storage;

namespace LibraryDisplay.Core.Tests.Import;

public sealed class CsvReaderTests
{
    [Fact]
    public void Read_BomCrLfAndQuotedFields_ParsesCleanly()
    {
        var csv = "\uFEFFTitle,Author,Notes\r\n" +
                  "\"The Hobbit, or There and Back Again\",\"Tolkien, J. R. R.\",\"Line 1\r\nLine \"\"2\"\"\"\r\n" +
                  "Под игото,Иван Вазов,\n\n";

        var records = CsvReader.Read(csv);

        Assert.Equal(3, records.Count);
        Assert.Equal(1, records[0].RowNumber);
        Assert.Equal(["Title", "Author", "Notes"], records[0].Fields);
        Assert.Equal(2, records[1].RowNumber);
        Assert.Equal("The Hobbit, or There and Back Again", records[1].Fields[0]);
        Assert.Equal("Tolkien, J. R. R.", records[1].Fields[1]);
        Assert.Equal("Line 1\r\nLine \"2\"", records[1].Fields[2]);
        Assert.Equal(3, records[2].RowNumber);
        Assert.Equal(["Под игото", "Иван Вазов", ""], records[2].Fields);
    }

    [Fact]
    public void Read_Empty_ReturnsEmpty()
    {
        Assert.Empty(CsvReader.Read(""));
        Assert.Empty(CsvReader.Read(null));
    }
}

public sealed class CsvImportParserTests
{
    private static Book Existing(string title, string authors, string? isbn13 = null, BookFormat format = BookFormat.Paperback) => new()
    {
        Id = 1,
        Title = title,
        Authors = authors,
        Format = format,
        Isbn13 = isbn13,
        Source = BookSource.Manual,
        SpineColor = Rgb.NeutralGrey,
        GenreId = 1,
        AddedAt = DateTimeOffset.UnixEpoch,
    };

    [Fact]
    public void BuildPreview_Goodreads_StripsExcelIsbnsMapsTbrAndIgnoresReview()
    {
        const string csv =
            "Book Id,Title,Author,Additional Authors,ISBN,ISBN13,Binding,Number of Pages,Bookshelves,Exclusive Shelf,My Review\r\n" +
            "1,The Hobbit,J. R. R. Tolkien,\"Alan Lee, Christopher Tolkien\",=\"054792822X\",=\"9780547928227\",Hardcover,310,\"fantasy, read\",read,\"Loved it!\"\r\n" +
            "2,Под игото,Иван Вазов,,=\"\",=\"\",Paperback,456,\"класика, to-read\",to-read,\"Ще я прочета\"\r\n";

        var preview = CsvImportParser.BuildPreview(csv, []);

        Assert.Equal(CsvSourceFormat.Goodreads, preview.Format);
        Assert.Equal(2, preview.Rows.Count);
        Assert.Equal(0, preview.InvalidRowCount);

        var hobbit = preview.Rows[0];
        Assert.Equal("The Hobbit", hobbit.Title);
        Assert.Equal("J. R. R. Tolkien; Alan Lee; Christopher Tolkien", hobbit.Authors);
        Assert.Equal("9780547928227", hobbit.Isbn13);
        Assert.Equal("054792822X", hobbit.Isbn10);
        Assert.Equal(BookFormat.Hardcover, hobbit.Format);
        Assert.Equal(310, hobbit.PageCount);
        Assert.Equal(ReadingStatus.Owned, hobbit.ReadingStatus);
        Assert.Equal(string.Empty, hobbit.Summary);
        Assert.Equal("fantasy", hobbit.GenreHint);

        var podIgoto = preview.Rows[1];
        Assert.Equal("Под игото", podIgoto.Title);
        Assert.Equal("Иван Вазов", podIgoto.Authors);
        Assert.Null(podIgoto.Isbn13);
        Assert.Equal(ReadingStatus.ToBeRead, podIgoto.ReadingStatus);
        Assert.Equal("класика", podIgoto.GenreHint);
        Assert.Equal(string.Empty, podIgoto.Summary);
        Assert.Contains("to-read", preview.AvailableShelves);
        Assert.Contains("fantasy", preview.AvailableShelves);
    }

    [Fact]
    public void BuildPreview_StoryGraph_MapsFormatsReadStatusAndTags()
    {
        const string csv =
            "Title,Authors,ISBN/UID,Format,Read Status,Moods,Tags,Owned?\n" +
            "Dune,Frank Herbert,9780441172719,digital,read,\"adventurous, dark\",\"sci-fi, classics\",Yes\n" +
            "Тютюн,Димитър Димов,sg-custom-uid-42,audio,to-read,emotional,българска класика,No\n";

        var preview = CsvImportParser.BuildPreview(csv, []);

        Assert.Equal(CsvSourceFormat.StoryGraph, preview.Format);
        Assert.Equal(2, preview.Rows.Count);

        Assert.Equal("9780441172719", preview.Rows[0].Isbn13);
        Assert.Equal(BookFormat.Ebook, preview.Rows[0].Format);
        Assert.Equal(ReadingStatus.Owned, preview.Rows[0].ReadingStatus);
        Assert.Contains("sci-fi", preview.Rows[0].GenreHint, StringComparison.Ordinal);

        Assert.Null(preview.Rows[1].Isbn13);
        Assert.Null(preview.Rows[1].Warning);
        Assert.Equal(BookFormat.Audiobook, preview.Rows[1].Format);
        Assert.Equal(ReadingStatus.ToBeRead, preview.Rows[1].ReadingStatus);
    }

    [Fact]
    public void BuildPreview_Calibre_ExtractsIdentifiersHtmlCommentsFormatsAndLanguages()
    {
        const string csv =
            "title,authors,identifiers,tags,comments,formats,languages\n" +
            "Good Omens,Terry Pratchett & Neil Gaiman,\"google:abc, isbn:9780060853983\",\"fantasy, humor\",\"<p>The world is ending. <b>Funny</b> apocalypse.</p>\",\"EPUB, PDF\",eng\n" +
            "Железният светилник,Димитър Талев,,\"исторически, за четене\",\"<div>Класически <i>роман</i> за Македония.</div>\",AZW3,bul\n";

        var preview = CsvImportParser.BuildPreview(csv, []);

        Assert.Equal(CsvSourceFormat.Calibre, preview.Format);
        Assert.Equal(2, preview.Rows.Count);

        var omens = preview.Rows[0];
        Assert.Equal("Terry Pratchett; Neil Gaiman", omens.Authors);
        Assert.Equal("9780060853983", omens.Isbn13);
        Assert.Equal(BookFormat.Ebook, omens.Format);
        Assert.Equal("en", omens.Language);
        Assert.Equal("The world is ending. Funny apocalypse.", omens.Summary);
        Assert.Equal(ReadingStatus.Owned, omens.ReadingStatus);

        var svetilnik = preview.Rows[1];
        Assert.Equal("bg", svetilnik.Language);
        Assert.Equal(BookFormat.Ebook, svetilnik.Format);
        Assert.Equal(ReadingStatus.ToBeRead, svetilnik.ReadingStatus);
        Assert.Equal("Класически роман за Македония.", svetilnik.Summary);
    }

    [Fact]
    public void BuildPreview_Generic_FlexibleHeadersAndCyrillicHeaders()
    {
        const string csv =
            "Заглавие,Автор,Формат,Жанр,Статус,Страници,Резюме,Език\n" +
            "Бай Ганьо,Алеко Константинов,Твърди корици,Класика,за четене,220,Сатирични фейлетони.,bg\n";

        var preview = CsvImportParser.BuildPreview(csv, []);

        Assert.Equal(CsvSourceFormat.Generic, preview.Format);
        var row = Assert.Single(preview.Rows);
        Assert.Equal("Бай Ганьо", row.Title);
        Assert.Equal("Алеко Константинов", row.Authors);
        Assert.Equal(BookFormat.Hardcover, row.Format);
        Assert.Equal(ReadingStatus.ToBeRead, row.ReadingStatus);
        Assert.Equal(220, row.PageCount);
        Assert.Equal("Сатирични фейлетони.", row.Summary);
        Assert.Equal("bg", row.Language);
    }

    [Fact]
    public void BuildPreview_LongTitleBadPagesAndBlankRows_SanitizesWithoutAborting()
    {
        var longTitle = new string('А', 340);
        var csv =
            "Title,Author,Pages\n" +
            $"{longTitle},Автор,99999\n" +
            ",Автор без заглавие,200\n" +
            "Нормална книга,Автор,-5\n";

        var preview = CsvImportParser.BuildPreview(csv, []);

        Assert.Equal(1, preview.InvalidRowCount);
        Assert.Equal(2, preview.Rows.Count);
        Assert.Equal(BookDraftRules.MaxTitleLength, preview.Rows[0].Title.Length);
        Assert.Null(preview.Rows[0].PageCount);
        Assert.NotNull(preview.Rows[0].Warning);
        Assert.Null(preview.Rows[1].PageCount);
        Assert.NotNull(preview.Rows[1].Warning);
    }

    [Fact]
    public void BuildPreview_Duplicates_FlagsExistingAndIntraCsvCorrectly()
    {
        var existing = new[]
        {
            Existing("The Hobbit", "J. R. R. Tolkien", isbn13: "9780547928227", format: BookFormat.Paperback),
            Existing("Под игото", "Иван Вазов", isbn13: null, format: BookFormat.Paperback),
        };

        const string csv =
            "Title,Author,ISBN13,Format\n" +
            "The Hobbit,J. R. R. Tolkien,9780547928227,Paperback\n" +   // row 2: existing ISBN+format dup
            "The Hobbit,J. R. R. Tolkien,9780547928227,Hardcover\n" +   // row 3: different format -> NOT dup
            "ПОД ИГОТО,иван вазов,,Paperback\n" +                        // row 4: existing folded title+author dup
            "Нова книга,Автор,,Paperback\n" +                            // row 5: first occurrence -> OK
            "нова книга,АВТОР,,Paperback\n";                             // row 6: intra-CSV dup

        var preview = CsvImportParser.BuildPreview(csv, existing);

        Assert.Equal(new HashSet<int> { 2, 4 }, preview.DuplicateRowNumbers);
        Assert.Equal(new HashSet<int> { 6 }, preview.IntraCsvDuplicateRowNumbers);
    }
}

public sealed class CsvBulkImporterTests : DatabaseTestBase
{
    private readonly FakeClock _clock = new(new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero));

    [Fact]
    public void Import_GoodreadsWithShelfFilterAndDuplicates_InsertsAtomicallyWithMetadata()
    {
        var existing = Books.Insert(NewBook("Под игото") with { Isbn13 = null, Authors = "Иван Вазов" });
        Assert.True(existing > 0);

        const string csv =
            "Title,Author,ISBN13,Binding,Number of Pages,Bookshelves,Exclusive Shelf\n" +
            "The Hobbit,J. R. R. Tolkien,=\"9780547928227\",Hardcover,310,\"fantasy, read\",read\n" +
            "Железният светилник,Димитър Талев,=\"\",Paperback,420,\"класика, to-read\",to-read\n" +
            "Под игото,Иван Вазов,=\"\",Paperback,456,\"класика, read\",read\n" +
            "Ignored Book,Someone,=\"\",Paperback,100,dropped,dropped\n" +
            ",Missing Title,=\"\",Paperback,100,read,read\n";

        var preview = CsvImportParser.BuildPreview(csv, Books.GetAll());
        var genres = Genres.GetAll();
        var options = new CsvImportOptions
        {
            SelectedShelves = ["read", "to-read"],
            SkipDuplicates = true,
            ImportTbrAsToBeRead = true,
        };

        var result = CsvBulkImporter.Import(preview, options, genres, Books, _clock);

        Assert.Equal(2, result.ImportedCount);
        Assert.Equal(1, result.SkippedDuplicates);
        Assert.Equal(1, result.SkippedFiltered);
        Assert.Equal(1, result.SkippedInvalid);
        Assert.Equal(2, result.ImportedBookIds.Count);

        var hobbit = Books.Get(result.ImportedBookIds[0])!;
        Assert.Equal("The Hobbit", hobbit.Title);
        Assert.Equal(BookSource.Manual, hobbit.Source);
        Assert.Equal("csv:goodreads", hobbit.SourceRef);
        Assert.Equal(genres.Single(g => g.Name == "Fantasy").Id, hobbit.GenreId);
        Assert.Equal(ReadingStatus.Owned, hobbit.ReadingStatus);
        Assert.Equal(BookGeometry.Estimate(BookFormat.Hardcover, 310), hobbit.Dimensions);
        Assert.Equal(BookDraftRules.FallbackSpineColor("The Hobbit"), hobbit.SpineColor);
        Assert.Equal(_clock.GetUtcNow(), hobbit.AddedAt);

        var svetilnik = Books.Get(result.ImportedBookIds[1])!;
        Assert.Equal("Железният светилник", svetilnik.Title);
        Assert.Equal(genres.Single(g => g.Name == "Classics").Id, svetilnik.GenreId);
        Assert.Equal(ReadingStatus.ToBeRead, svetilnik.ReadingStatus);
    }

    [Fact]
    public void Import_TbrAsOwnedAndDefaultGenreAndFormat_AppliesOptions()
    {
        const string csv =
            "Title,Author,Status\n" +
            "Загадъчна книга,Неизвестен Автор,to-read\n";

        var genres = Genres.GetAll();
        var history = genres.Single(g => g.Name == "History");
        var preview = CsvImportParser.BuildPreview(csv, []);
        var options = new CsvImportOptions
        {
            ImportTbrAsToBeRead = false,
            DefaultGenreId = history.Id,
            DefaultFormat = BookFormat.Ebook,
        };

        var result = CsvBulkImporter.Import(preview, options, genres, Books, _clock);

        var imported = Books.Get(Assert.Single(result.ImportedBookIds))!;
        Assert.Equal(ReadingStatus.Owned, imported.ReadingStatus);
        Assert.Equal(history.Id, imported.GenreId);
        Assert.Equal(BookFormat.Ebook, imported.Format);
    }

    [Fact]
    public void CsvBulkImporter_EmptySelectedShelves_ImportsNothing()
    {
        const string csv =
            "Title,Author,Exclusive Shelf,Bookshelves\n" +
            "Dune,Frank Herbert,read,sci-fi\n";

        var preview = CsvImportParser.BuildPreview(csv, []);
        var result = CsvBulkImporter.Import(
            preview,
            new CsvImportOptions { SelectedShelves = [] },
            Genres.GetAll(),
            Books,
            _clock);

        Assert.Equal(0, result.ImportedCount);
        Assert.Equal(1, result.SkippedFiltered);
        Assert.Empty(Books.GetAll());
    }
}
