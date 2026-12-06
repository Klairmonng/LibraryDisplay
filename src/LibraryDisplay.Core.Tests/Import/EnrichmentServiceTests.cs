using System.Net;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Editing;
using LibraryDisplay.Core.Import;
using LibraryDisplay.Core.Infrastructure;
using LibraryDisplay.Core.Metadata;
using LibraryDisplay.Core.Tests.Editing;
using LibraryDisplay.Core.Tests.Metadata;
using LibraryDisplay.Core.Tests.Storage;

namespace LibraryDisplay.Core.Tests.Import;

public sealed class EnrichmentServiceTests : DatabaseTestBase
{
    private readonly FakeClock _clock = new(new DateTimeOffset(2026, 12, 6, 14, 0, 0, TimeSpan.Zero));

    private LibraryEditor CreateEditor() => new(Database, new AppPaths(Temp.Path), _clock);

    private static CoverDownloader CreateCoverDownloader(params string[] urls)
    {
        var handler = new FakeHandler();
        foreach (var url in urls)
        {
            handler.Route(url, () => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(EditingData.Jpeg),
            });
        }

        return new CoverDownloader(CoverDownloader.CreateDefaultClient(handler));
    }

    [Fact]
    public async Task EnrichPendingAsync_IsbnAndCyrillicTitleSearch_EnrichesCoverSummaryAndMetadata()
    {
        var editor = CreateEditor();
        var classics = Genres.GetAll().Single(g => g.Name == "Classics").Id;

        var byIsbnId = Books.Insert(NewBook("The Hobbit", classics) with
        {
            Authors = "J. R. R. Tolkien",
            Language = null,
            Isbn13 = "9780547928227",
            PageCount = null,
            Dimensions = default,
            CoverFile = null,
            Summary = "",
        });
        var byTitleId = Books.Insert(NewBook("Под игото", classics) with
        {
            Authors = "Иван Вазов",
            Language = null,
            Isbn13 = null,
            CoverFile = null,
            Summary = "",
        });

        var provider = new FakeMetadataProvider
        {
            IsbnResults =
            {
                ["9780547928227"] = LookupResult<EditionInfo>.Ok(new EditionInfo
                {
                    Source = BookSource.OpenLibrary,
                    EditionRef = "OL1M",
                    WorkRef = "OL1W",
                    Title = "The Hobbit",
                    Language = "en",
                    PageCount = 310,
                    Dimensions = new Dimensions(210, 140, 25),
                    CoverUrl = "https://covers.openlibrary.org/b/id/10-L.jpg",
                }),
            },
            SearchResults =
            {
                ["Под игото Иван Вазов"] = LookupResult<IReadOnlyList<WorkSummary>>.Ok([
                    new WorkSummary
                    {
                        Source = BookSource.OpenLibrary,
                        WorkRef = "OL2W",
                        Title = "Под игото",
                        Authors = ["Иван Вазов"],
                        Languages = ["bg"],
                        CoverUrl = "https://covers.openlibrary.org/b/id/20-L.jpg",
                    },
                ]),
            },
            WorkDetailsResults =
            {
                ["OL1W"] = LookupResult<WorkDetails>.Ok(new WorkDetails("<p>Bilbo goes on an adventure.</p>", ["Fantasy"])),
                ["OL2W"] = LookupResult<WorkDetails>.Ok(new WorkDetails("Роман за Априлското въстание.", ["Класика"])),
            },
        };

        var service = new EnrichmentService(
            Books,
            editor,
            new MetadataAggregator(provider),
            CreateCoverDownloader("covers.openlibrary.org/b/id/10-L.jpg", "covers.openlibrary.org/b/id/20-L.jpg"));

        Assert.Equal(2, service.CountPending());

        var batchNotifies = 0;
        var reports = new List<EnrichmentProgress>();
        var progress = new SyncProgress<EnrichmentProgress>(reports.Add);
        var extracted = Rgb.ParseHex("#224466");

        var summary = await service.EnrichPendingAsync(
            (_, _) => Task.FromResult<EnrichedCover?>(new EnrichedCover(EditingData.Jpeg, extracted)),
            progress,
            () => { batchNotifies++; return Task.CompletedTask; },
            batchNotifySize: 10,
            ct: TestContext.Current.CancellationToken);

        Assert.Equal(2, summary.Completed);
        Assert.Equal(2, summary.Total);
        Assert.Equal(2, summary.Enriched);
        Assert.Equal(0, summary.Failed);
        Assert.Equal(1, batchNotifies); // final flush
        Assert.Equal(2, reports.Count);
        Assert.Equal(0, service.CountPending());

        var hobbit = Books.Get(byIsbnId)!;
        Assert.NotNull(hobbit.CoverFile);
        Assert.Equal("Bilbo goes on an adventure.", hobbit.Summary);
        Assert.Equal("en", hobbit.Language);
        Assert.Equal(310, hobbit.PageCount);
        Assert.Equal(210, hobbit.Dimensions.HeightMm);
        Assert.Equal(extracted, hobbit.SpineColor);

        var podIgoto = Books.Get(byTitleId)!;
        Assert.NotNull(podIgoto.CoverFile);
        Assert.Equal("Роман за Априлското въстание.", podIgoto.Summary);
        Assert.Equal("bg", podIgoto.Language);
        Assert.Equal(extracted, podIgoto.SpineColor);
    }

    [Fact]
    public async Task EnrichPendingAsync_RespectsManualSummaryAndSpineColor()
    {
        var editor = CreateEditor();
        var manualColor = Rgb.ParseHex("#112233");
        var id = Books.Insert(NewBook("Dune") with
        {
            Authors = "Frank Herbert",
            Isbn13 = "9780441172719",
            CoverFile = null,
            SpineColor = manualColor,
            SpineColorManual = true,
            Summary = "",
            SummaryManual = true,
        });

        var provider = new FakeMetadataProvider
        {
            IsbnResults =
            {
                ["9780441172719"] = LookupResult<EditionInfo>.Ok(new EditionInfo
                {
                    Source = BookSource.OpenLibrary,
                    EditionRef = "OL9M",
                    WorkRef = "OL9W",
                    Title = "Dune",
                    Description = "Should not overwrite manual empty summary.",
                    CoverUrl = "https://covers.openlibrary.org/b/id/99-L.jpg",
                }),
            },
        };

        var service = new EnrichmentService(
            Books,
            editor,
            new MetadataAggregator(provider),
            CreateCoverDownloader("covers.openlibrary.org/b/id/99-L.jpg"));

        await service.EnrichPendingAsync(
            (_, _) => Task.FromResult<EnrichedCover?>(new EnrichedCover(EditingData.Jpeg, Rgb.ParseHex("#ABCDEF"))),
            ct: TestContext.Current.CancellationToken);

        var updated = Books.Get(id)!;
        Assert.NotNull(updated.CoverFile);
        Assert.Equal(manualColor, updated.SpineColor);
        Assert.True(updated.SpineColorManual);
        Assert.Equal("", updated.Summary);
        Assert.True(updated.SummaryManual);
    }

    [Fact]
    public async Task EnrichPendingAsync_OneBookFailsAndBatchNotifySize_ContinuesAndNotifiesInBatches()
    {
        var editor = CreateEditor();
        var id1 = Books.Insert(NewBook("Book One") with { Authors = "A", Isbn13 = "9780547928227", CoverFile = null, Summary = "" });
        var id2 = Books.Insert(NewBook("Broken Book") with { Authors = "B", Isbn13 = "9780261102217", CoverFile = null, Summary = "" });
        var id3 = Books.Insert(NewBook("Book Three") with { Authors = "C", Isbn13 = "9780060853983", CoverFile = null, Summary = "" });

        var provider = new FakeMetadataProvider
        {
            IsbnResults =
            {
                ["9780547928227"] = LookupResult<EditionInfo>.Ok(new EditionInfo
                {
                    Source = BookSource.OpenLibrary,
                    EditionRef = "M1",
                    Title = "Book One",
                    Description = "First summary.",
                    CoverUrl = "https://covers.openlibrary.org/b/id/1-L.jpg",
                }),
                ["9780060853983"] = LookupResult<EditionInfo>.Ok(new EditionInfo
                {
                    Source = BookSource.OpenLibrary,
                    EditionRef = "M3",
                    Title = "Book Three",
                    Description = "Third summary.",
                    CoverUrl = "https://covers.openlibrary.org/b/id/3-L.jpg",
                }),
            },
            ThrowOnIsbn = "9780261102217",
        };

        var service = new EnrichmentService(
            Books,
            editor,
            new MetadataAggregator(provider),
            CreateCoverDownloader("covers.openlibrary.org/b/id/1-L.jpg", "covers.openlibrary.org/b/id/3-L.jpg"));

        var notifies = 0;
        var result = await service.EnrichPendingAsync(
            (_, _) => Task.FromResult<EnrichedCover?>(new EnrichedCover(EditingData.Jpeg, Rgb.ParseHex("#334455"))),
            onBatchChanged: () => { notifies++; return Task.CompletedTask; },
            ct: TestContext.Current.CancellationToken,
            batchNotifySize: 1);

        Assert.Equal(3, result.Completed);
        Assert.Equal(2, result.Enriched);
        Assert.Equal(1, result.Failed);
        Assert.Equal(2, notifies);
        Assert.NotNull(Books.Get(id1)!.CoverFile);
        Assert.Null(Books.Get(id2)!.CoverFile);
        Assert.NotNull(Books.Get(id3)!.CoverFile);
    }

    [Fact]
    public async Task EnrichPendingAsync_CancelledMidRun_ResumesRemainingBooksOnNextCall()
    {
        var editor = CreateEditor();
        var id1 = Books.Insert(NewBook("Първа книга") with { Authors = "А", Isbn13 = "9780547928227", CoverFile = null, Summary = "" });
        var id2 = Books.Insert(NewBook("Втора книга") with { Authors = "Б", Isbn13 = "9780060853983", CoverFile = null, Summary = "" });

        var provider = new FakeMetadataProvider
        {
            IsbnResults =
            {
                ["9780547928227"] = LookupResult<EditionInfo>.Ok(new EditionInfo
                {
                    Source = BookSource.OpenLibrary,
                    EditionRef = "M1",
                    Title = "Първа книга",
                    Description = "Първо резюме.",
                    CoverUrl = "https://covers.openlibrary.org/b/id/1-L.jpg",
                }),
                ["9780060853983"] = LookupResult<EditionInfo>.Ok(new EditionInfo
                {
                    Source = BookSource.OpenLibrary,
                    EditionRef = "M2",
                    Title = "Втора книга",
                    Description = "Второ резюме.",
                    CoverUrl = "https://covers.openlibrary.org/b/id/2-L.jpg",
                }),
            },
        };

        var service = new EnrichmentService(
            Books,
            editor,
            new MetadataAggregator(provider),
            CreateCoverDownloader("covers.openlibrary.org/b/id/1-L.jpg", "covers.openlibrary.org/b/id/2-L.jpg"));

        using var cts = new CancellationTokenSource();
        var notifies = 0;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.EnrichPendingAsync(
            (_, _) => Task.FromResult<EnrichedCover?>(new EnrichedCover(EditingData.Jpeg, Rgb.ParseHex("#334455"))),
            progress: new SyncProgress<EnrichmentProgress>(p =>
            {
                if (p.Completed == 1)
                {
                    cts.Cancel(); // cancel right after first book completes
                }
            }),
            onBatchChanged: () => { notifies++; return Task.CompletedTask; },
            ct: cts.Token,
            batchNotifySize: 10));

        Assert.Equal(1, notifies); // flushed partial progress in finally
        Assert.NotNull(Books.Get(id1)!.CoverFile);
        Assert.Null(Books.Get(id2)!.CoverFile);
        Assert.Equal(1, service.CountPending());

        // Second run resumes and only enriches the remaining book.
        var resumed = await service.EnrichPendingAsync(
            (_, _) => Task.FromResult<EnrichedCover?>(new EnrichedCover(EditingData.Jpeg, Rgb.ParseHex("#667788"))),
            ct: TestContext.Current.CancellationToken);

        Assert.Equal(1, resumed.Total);
        Assert.Equal(1, resumed.Enriched);
        Assert.Equal(0, service.CountPending());
        Assert.NotNull(Books.Get(id2)!.CoverFile);
    }

    [Fact]
    public void CountPending_ManualBlankSummaryWithCover_IsNotCounted()
    {
        var editor = CreateEditor();
        Books.Insert(NewBook("Finished") with
        {
            CoverFile = "1-cover.jpg",
            Summary = "",
            SummaryManual = true,
        });

        var service = new EnrichmentService(
            Books,
            editor,
            new MetadataAggregator(new FakeMetadataProvider()),
            CreateCoverDownloader());

        Assert.Equal(0, service.CountPending());
    }

    private sealed class SyncProgress<T>(Action<T> onReport) : IProgress<T>
    {
        public void Report(T value) => onReport(value);
    }

    private sealed class FakeMetadataProvider : IMetadataProvider
    {
        public BookSource Source => BookSource.OpenLibrary;
        public Dictionary<string, LookupResult<EditionInfo>> IsbnResults { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, LookupResult<IReadOnlyList<WorkSummary>>> SearchResults { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, LookupResult<WorkDetails>> WorkDetailsResults { get; } = new(StringComparer.Ordinal);
        public string? ThrowOnIsbn { get; init; }

        public Task<LookupResult<IReadOnlyList<WorkSummary>>> SearchAsync(string query, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(SearchResults.TryGetValue(query, out var hit)
                ? hit
                : LookupResult<IReadOnlyList<WorkSummary>>.Ok([]));
        }

        public Task<LookupResult<IReadOnlyList<EditionInfo>>> GetEditionsAsync(string workRef, CancellationToken cancellationToken = default) =>
            Task.FromResult(LookupResult<IReadOnlyList<EditionInfo>>.Ok([]));

        public Task<LookupResult<WorkDetails>> GetWorkDetailsAsync(string workRef, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(WorkDetailsResults.TryGetValue(workRef, out var hit)
                ? hit
                : LookupResult<WorkDetails>.Fail(LookupStatus.NotFound));
        }

        public Task<LookupResult<EditionInfo>> LookupIsbnAsync(string isbn13, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (ThrowOnIsbn == isbn13)
            {
                throw new InvalidOperationException("Simulated provider crash");
            }

            return Task.FromResult(IsbnResults.TryGetValue(isbn13, out var hit)
                ? hit
                : LookupResult<EditionInfo>.Fail(LookupStatus.NotFound));
        }
    }
}
