using System.Net;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Metadata;

namespace LibraryDisplay.Core.Tests.Metadata;

public sealed class GoogleBooksProviderTests
{
    private const string Key = "test-key-123";

    private static (GoogleBooksProvider Provider, FakeHandler Handler) Create(Action<FakeHandler> routes)
    {
        var handler = new FakeHandler();
        routes(handler);
        return (new GoogleBooksProvider(Fixtures.Http(handler), Key), handler);
    }

    [Fact]
    public async Task SearchAsync_Bulgarian_ParsesVolumes()
    {
        var (provider, handler) = Create(h => h.RouteFixture("volumes?q=", "GoogleBooks/search-tyutyun.json"));

        var result = await provider.SearchAsync("тютюн", TestContext.Current.CancellationToken);

        Assert.Equal(2, result.Value!.Count);
        var work = result.Value[0];
        Assert.Equal(BookSource.GoogleBooks, work.Source);
        Assert.Equal("bgTyutyun01", work.WorkRef);
        Assert.Equal("Тютюн", work.Title);
        Assert.Equal(["Димитър Димов"], work.Authors);
        Assert.Equal(2019, work.FirstPublishYear);
        Assert.Equal(["bg"], work.Languages);
        Assert.Equal(["9789542819363"], work.Isbn13s);
        Assert.StartsWith("https://books.google.com/", work.CoverThumbUrl, StringComparison.Ordinal);
        Assert.DoesNotContain("edge=curl", work.CoverThumbUrl, StringComparison.Ordinal);
        Assert.Empty(result.Value[1].Isbn13s);
        Assert.Equal(1975, result.Value[1].FirstPublishYear);

        var url = handler.Requests[0].AbsoluteUri;
        Assert.StartsWith("https://www.googleapis.com/books/v1/volumes?q=%D1%82", url, StringComparison.Ordinal);
        Assert.EndsWith("&key=" + Key, url, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetEditionsAsync_Volume_HasDimensionsLargeCoverAndSubjects()
    {
        var (provider, handler) = Create(h => h.RouteFixture("volumes/bgTyutyun01", "GoogleBooks/volume-tyutyun.json"));

        var result = await provider.GetEditionsAsync("bgTyutyun01", TestContext.Current.CancellationToken);

        var edition = Assert.Single(result.Value!);
        Assert.Equal(new Dimensions(210, 140, 42), edition.Dimensions);
        Assert.Equal(712, edition.PageCount);
        Assert.Equal("9789542819363", edition.Isbn13);
        Assert.Equal("9542819366", edition.Isbn10);
        Assert.Contains("zoom=4", edition.CoverUrl, StringComparison.Ordinal);
        Assert.Null(edition.Format);
        Assert.Equal(["Fiction", "Literary", "Българска класика"], edition.Subjects);
        Assert.Equal("https://www.googleapis.com/books/v1/volumes/bgTyutyun01?key=" + Key, handler.Requests[0].AbsoluteUri);
    }

    [Fact]
    public async Task GetWorkDetailsAsync_Volume_DescriptionAndCategories()
    {
        var (provider, _) = Create(h => h.RouteFixture("volumes/bgTyutyun01", "GoogleBooks/volume-tyutyun.json"));

        var details = (await provider.GetWorkDetailsAsync("bgTyutyun01", TestContext.Current.CancellationToken)).Value!;

        Assert.Contains("Борис Морев", details.Description, StringComparison.Ordinal);
        Assert.Contains("Българска класика", details.Subjects);
    }

    [Fact]
    public async Task LookupIsbnAsync_Match_ReturnsVolume()
    {
        var (provider, handler) = Create(h => h.RouteFixture("q=isbn:9780547928227", "GoogleBooks/search-hobbit.json"));

        var result = await provider.LookupIsbnAsync("054792822X", TestContext.Current.CancellationToken);

        Assert.Equal("hobbitGB001", result.Value!.EditionRef);
        Assert.Contains("q=isbn:9780547928227", handler.Requests[0].Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LookupIsbnAsync_NoItems_NotFound()
    {
        var (provider, _) = Create(h => h.RouteFixture("q=isbn:", "GoogleBooks/search-empty.json"));

        Assert.Equal(LookupStatus.NotFound, (await provider.LookupIsbnAsync("9780306406157", TestContext.Current.CancellationToken)).Status);
    }

    [Fact]
    public async Task SearchAsync_429_IsQuotaExceeded()
    {
        var (provider, _) = Create(h => h.Route("volumes", HttpStatusCode.TooManyRequests, Fixtures.Read("GoogleBooks/error-quota.json")));

        Assert.Equal(LookupStatus.QuotaExceeded, (await provider.SearchAsync("x", TestContext.Current.CancellationToken)).Status);
    }

    [Fact]
    public async Task SearchAsync_BadKey_IsUnauthorized()
    {
        var (provider, _) = Create(h => h.Route("volumes", HttpStatusCode.BadRequest, Fixtures.Read("GoogleBooks/error-bad-key.json")));

        Assert.Equal(LookupStatus.Unauthorized, (await provider.SearchAsync("x", TestContext.Current.CancellationToken)).Status);
    }

    [Theory]
    [InlineData("../../evil")]
    [InlineData("id?x=1")]
    public async Task GetEditionsAsync_BadVolumeId_Throws(string id)
    {
        var (provider, _) = Create(_ => { });

        await Assert.ThrowsAsync<ArgumentException>(() => provider.GetEditionsAsync(id, TestContext.Current.CancellationToken));
    }
}

/// <summary>In-memory provider for aggregator tests.</summary>
internal sealed class StubProvider(BookSource source) : IMetadataProvider
{
    public LookupResult<IReadOnlyList<WorkSummary>> SearchResult { get; set; } = LookupResult<IReadOnlyList<WorkSummary>>.Ok([]);
    public LookupResult<EditionInfo> IsbnResult { get; set; } = LookupResult<EditionInfo>.Fail(LookupStatus.NotFound);
    public int SearchCalls { get; private set; }

    public BookSource Source => source;

    public Task<LookupResult<IReadOnlyList<WorkSummary>>> SearchAsync(string query, CancellationToken cancellationToken = default)
    {
        SearchCalls++;
        return Task.FromResult(SearchResult);
    }

    public Task<LookupResult<IReadOnlyList<EditionInfo>>> GetEditionsAsync(string workRef, CancellationToken cancellationToken = default) =>
        Task.FromResult(LookupResult<IReadOnlyList<EditionInfo>>.Ok([]));

    public Task<LookupResult<WorkDetails>> GetWorkDetailsAsync(string workRef, CancellationToken cancellationToken = default) =>
        Task.FromResult(LookupResult<WorkDetails>.Ok(new WorkDetails(null, [])));

    public Task<LookupResult<EditionInfo>> LookupIsbnAsync(string isbn13, CancellationToken cancellationToken = default) =>
        Task.FromResult(IsbnResult);
}

public sealed class MetadataAggregatorTests
{
    private static WorkSummary Work(BookSource source, string id, string title, string author, params string[] isbns) => new()
    {
        Source = source,
        WorkRef = id,
        Title = title,
        Authors = [author],
        Isbn13s = isbns,
    };

    private static EditionInfo Edition(BookSource source, string id) => new()
    {
        Source = source,
        EditionRef = id,
        Title = "The Hobbit",
        Isbn13 = "9780547928227",
    };

    [Fact]
    public async Task SearchAsync_BothSources_MergeByIsbn()
    {
        var ol = new StubProvider(BookSource.OpenLibrary)
        {
            SearchResult = LookupResult<IReadOnlyList<WorkSummary>>.Ok([Work(BookSource.OpenLibrary, "OL27482W", "The Hobbit", "J.R.R. Tolkien", "9780547928227") with { CoverUrl = null }]),
        };
        var google = new StubProvider(BookSource.GoogleBooks)
        {
            SearchResult = LookupResult<IReadOnlyList<WorkSummary>>.Ok([
                Work(BookSource.GoogleBooks, "g1", "Hobbit (annotated)", "Douglas Anderson", "9780547928227") with { CoverUrl = "https://g/cover.jpg", Languages = ["en"] },
                Work(BookSource.GoogleBooks, "g2", "Something else", "Someone")]),
        };

        var outcome = await new MetadataAggregator(ol, google).SearchAsync("hobbit", TestContext.Current.CancellationToken);

        Assert.Equal(LookupStatus.Ok, outcome.Status);
        Assert.Equal(["OL27482W", "g2"], outcome.Works.Select(w => w.WorkRef));
        Assert.Equal("https://g/cover.jpg", outcome.Works[0].CoverUrl);
        Assert.Equal(["en"], outcome.Works[0].Languages);
    }

    [Fact]
    public void Merge_SameTitleAndAuthorLastName_WithoutIsbn_Merges()
    {
        var merged = MetadataAggregator.Merge(
            [Work(BookSource.OpenLibrary, "OL1W", "Под игото", "Иван Минчов Вазов") with { FirstPublishYear = 1894 }],
            [Work(BookSource.GoogleBooks, "g1", "ПОД ИГОТО", "Иван Вазов") with { FirstPublishYear = 2010, Isbn13s = ["9789540905068"] }]);

        var work = Assert.Single(merged);
        Assert.Equal("OL1W", work.WorkRef);
        Assert.Equal(1894, work.FirstPublishYear);
        Assert.Equal(["9789540905068"], work.Isbn13s);
    }

    [Fact]
    public async Task SearchAsync_CyrillicQuery_GoogleFirst()
    {
        var ol = new StubProvider(BookSource.OpenLibrary)
        {
            SearchResult = LookupResult<IReadOnlyList<WorkSummary>>.Ok([Work(BookSource.OpenLibrary, "OL9W", "Тютюн и вино", "Някой")]),
        };
        var google = new StubProvider(BookSource.GoogleBooks)
        {
            SearchResult = LookupResult<IReadOnlyList<WorkSummary>>.Ok([Work(BookSource.GoogleBooks, "g1", "Тютюн", "Димитър Димов")]),
        };

        var outcome = await new MetadataAggregator(ol, google).SearchAsync("тютюн", TestContext.Current.CancellationToken);

        Assert.Equal(["g1", "OL9W"], outcome.Works.Select(w => w.WorkRef));
    }

    [Fact]
    public async Task SearchAsync_GoogleQuota_StillReturnsOpenLibraryWithHint()
    {
        var ol = new StubProvider(BookSource.OpenLibrary)
        {
            SearchResult = LookupResult<IReadOnlyList<WorkSummary>>.Ok([Work(BookSource.OpenLibrary, "OL1W", "A", "B")]),
        };
        var google = new StubProvider(BookSource.GoogleBooks) { SearchResult = LookupResult<IReadOnlyList<WorkSummary>>.Fail(LookupStatus.QuotaExceeded) };

        var outcome = await new MetadataAggregator(ol, google).SearchAsync("a", TestContext.Current.CancellationToken);

        Assert.Equal(LookupStatus.Ok, outcome.Status);
        Assert.Single(outcome.Works);
        var issue = Assert.Single(outcome.Issues);
        Assert.Equal("Google Books quota reached — try later or add manually.", issue.Message);
    }

    [Fact]
    public async Task SearchAsync_AllSourcesOffline_ReportsOffline()
    {
        var ol = new StubProvider(BookSource.OpenLibrary) { SearchResult = LookupResult<IReadOnlyList<WorkSummary>>.Fail(LookupStatus.Offline) };

        var outcome = await new MetadataAggregator(ol).SearchAsync("a", TestContext.Current.CancellationToken);

        Assert.Equal(LookupStatus.Offline, outcome.Status);
        Assert.Empty(outcome.Works);
        Assert.Contains("add the book manually", outcome.Issues[0].Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchAsync_NoGoogleKey_OnlyOpenLibrary()
    {
        var ol = new StubProvider(BookSource.OpenLibrary);
        var aggregator = new MetadataAggregator(ol);

        await aggregator.SearchAsync("x", TestContext.Current.CancellationToken);

        Assert.False(aggregator.HasGoogle);
        Assert.Equal(1, ol.SearchCalls);
        Assert.Throws<InvalidOperationException>(() => aggregator.ProviderFor(BookSource.GoogleBooks));
    }

    [Fact]
    public async Task SearchAsync_IsbnQuery_DoesExactLookupAndFillsGaps()
    {
        var ol = new StubProvider(BookSource.OpenLibrary)
        {
            IsbnResult = LookupResult<EditionInfo>.Ok(Edition(BookSource.OpenLibrary, "OL33891995M") with { PageCount = 300 }),
        };
        var google = new StubProvider(BookSource.GoogleBooks)
        {
            IsbnResult = LookupResult<EditionInfo>.Ok(Edition(BookSource.GoogleBooks, "g1") with
            {
                PageCount = 310,
                Dimensions = new Dimensions(210, 140, 20),
                Description = "From Google",
                Language = "en",
            }),
        };

        var outcome = await new MetadataAggregator(ol, google).SearchAsync("978-0-547-92822-7", TestContext.Current.CancellationToken);

        Assert.True(outcome.IsIsbnSearch);
        Assert.Equal(0, ol.SearchCalls);
        var e = outcome.ExactEdition!;
        Assert.Equal("OL33891995M", e.EditionRef);
        Assert.Equal(300, e.PageCount);
        Assert.Equal(new Dimensions(210, 140, 20), e.Dimensions);
        Assert.Equal("From Google", e.Description);
        Assert.Equal("en", e.Language);
    }

    [Fact]
    public async Task LookupIsbnAsync_OnlyGoogleKnowsIt_ReturnsGoogleEdition()
    {
        var ol = new StubProvider(BookSource.OpenLibrary);
        var google = new StubProvider(BookSource.GoogleBooks) { IsbnResult = LookupResult<EditionInfo>.Ok(Edition(BookSource.GoogleBooks, "g1")) };

        var outcome = await new MetadataAggregator(ol, google).LookupIsbnAsync("9780547928227", TestContext.Current.CancellationToken);

        Assert.Equal("g1", outcome.ExactEdition!.EditionRef);
        Assert.Empty(outcome.Issues);
    }

    [Fact]
    public async Task LookupIsbnAsync_NowhereFound_NotFound()
    {
        var outcome = await new MetadataAggregator(new StubProvider(BookSource.OpenLibrary), new StubProvider(BookSource.GoogleBooks))
            .LookupIsbnAsync("9780306406157", TestContext.Current.CancellationToken);

        Assert.Equal(LookupStatus.NotFound, outcome.Status);
        Assert.Null(outcome.ExactEdition);
    }

    [Fact]
    public async Task Aggregator_RealProvidersOnFixtures_IsbnMergeAcrossSources()
    {
        var olHandler = new FakeHandler().RouteFixture("/isbn/9780547928227.json", "OpenLibrary/isbn-9780547928227.json");
        var gHandler = new FakeHandler().RouteFixture("q=isbn:9780547928227", "GoogleBooks/search-hobbit.json");
        var aggregator = new MetadataAggregator(
            new OpenLibraryProvider(Fixtures.Http(olHandler)),
            new GoogleBooksProvider(Fixtures.Http(gHandler), "k"));

        var outcome = await aggregator.SearchAsync("9780547928227", TestContext.Current.CancellationToken);

        var e = outcome.ExactEdition!;
        Assert.Equal(BookSource.OpenLibrary, e.Source);
        Assert.Equal(["J. R. R. Tolkien"], e.Authors); // OL edition has no author names; Google fills them
        Assert.Contains("Fantasy & Magic", e.Subjects);
    }
}
