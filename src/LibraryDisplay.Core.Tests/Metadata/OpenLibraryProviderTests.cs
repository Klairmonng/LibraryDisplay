using System.Net;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Metadata;

namespace LibraryDisplay.Core.Tests.Metadata;

public sealed class OpenLibraryProviderTests
{
    private static (OpenLibraryProvider Provider, FakeHandler Handler) Create(Action<FakeHandler> routes)
    {
        var handler = new FakeHandler();
        routes(handler);
        return (new OpenLibraryProvider(Fixtures.Http(handler)), handler);
    }

    [Fact]
    public async Task SearchAsync_Hobbit_ParsesWorks()
    {
        var (provider, handler) = Create(h => h.RouteFixture("search.json", "OpenLibrary/search-hobbit.json"));

        var result = await provider.SearchAsync("the hobbit", TestContext.Current.CancellationToken);

        Assert.True(result.IsOk);
        var first = result.Value![0];
        Assert.Equal("OL27482W", first.WorkRef);
        Assert.Equal("The Hobbit", first.Title);
        Assert.Equal(["J.R.R. Tolkien"], first.Authors);
        Assert.Equal("https://covers.openlibrary.org/b/id/14627509-L.jpg", first.CoverUrl);
        Assert.Equal("https://covers.openlibrary.org/b/id/14627509-M.jpg", first.CoverThumbUrl);
        Assert.True(first.EditionCount > 100);
        Assert.Contains("en", first.Languages);
        Assert.StartsWith("https://openlibrary.org/search.json?q=the%20hobbit", handler.Requests[0].AbsoluteUri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchAsync_Cyrillic_ParsesBulgarianWork()
    {
        var (provider, handler) = Create(h => h.RouteFixture("search.json", "OpenLibrary/search-pod-igoto.json"));

        var result = await provider.SearchAsync("под игото", TestContext.Current.CancellationToken);

        var work = Assert.Single(result.Value!);
        Assert.Equal("Под игото", work.Title);
        Assert.Equal(["Иван Минчов Вазов"], work.Authors);
        Assert.Equal(1912, work.FirstPublishYear);
        Assert.Contains("bg", work.Languages);
        Assert.Contains("%D0%BF%D0%BE%D0%B4%20%D0%B8%D0%B3%D0%BE%D1%82%D0%BE", handler.Requests[0].AbsoluteUri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchAsync_NoHits_ReturnsEmptyOk()
    {
        var (provider, _) = Create(h => h.RouteFixture("search.json", "OpenLibrary/search-empty.json"));

        var result = await provider.SearchAsync("xqzvkplmnb", TestContext.Current.CancellationToken);

        Assert.True(result.IsOk);
        Assert.Empty(result.Value!);
    }

    [Fact]
    public async Task GetEditionsAsync_Hobbit_NormalisesFormatsAndSizes()
    {
        var (provider, handler) = Create(h => h.RouteFixture("/works/OL27482W/editions.json", "OpenLibrary/editions-hobbit.json"));

        var result = await provider.GetEditionsAsync("/works/OL27482W", TestContext.Current.CancellationToken);

        var editions = result.Value!;
        Assert.Equal(50, editions.Count);
        Assert.Contains(editions, e => e.Format == BookFormat.Hardcover && e.PhysicalFormat == "Capa Dura");
        Assert.Contains(editions, e => e.Format == BookFormat.Hardcover && e.PhysicalFormat == "gebundene Ausgabe");
        Assert.Contains(editions, e => e.Format == BookFormat.Audiobook);
        Assert.Contains(editions, e => e.Format is null && e.PhysicalFormat is null);
        Assert.All(editions, e => Assert.Equal("OL27482W", e.WorkRef));
        var german = editions.First(e => e.Dimensions.HeightMm == 210 && e.Language == "de");
        Assert.Equal(135, german.Dimensions.WidthMm);
        Assert.Equal(35, german.Dimensions.ThicknessMm);
        Assert.Equal(384, german.PageCount);
        Assert.Contains("limit=200", handler.Requests[0].Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetEditionsAsync_ForFormat_ExactThenUnknown()
    {
        var (provider, _) = Create(h => h.RouteFixture("editions.json", "OpenLibrary/editions-hobbit.json"));
        var editions = (await provider.GetEditionsAsync("OL27482W", TestContext.Current.CancellationToken)).Value!;

        var hardcovers = FormatNormalizer.ForFormat(editions, e => e.PhysicalFormat, BookFormat.Hardcover);

        Assert.Equal(BookFormat.Hardcover, hardcovers[0].Format);
        Assert.Null(hardcovers[^1].Format);
        Assert.DoesNotContain(hardcovers, e => e.Format == BookFormat.Paperback);
    }

    [Fact]
    public async Task GetWorkDetailsAsync_Hobbit_ReadsObjectDescriptionAndSubjects()
    {
        var (provider, _) = Create(h => h.RouteFixture("/works/OL27482W.json", "OpenLibrary/work-hobbit.json"));

        var result = await provider.GetWorkDetailsAsync("OL27482W", TestContext.Current.CancellationToken);

        Assert.StartsWith("The Hobbit is a tale of high adventure", result.Value!.Description, StringComparison.Ordinal);
        Assert.Contains("Fantasy", result.Value.Subjects);
    }

    [Fact]
    public async Task LookupIsbnAsync_Known_ReturnsEdition()
    {
        var (provider, handler) = Create(h => h.RouteFixture("/isbn/9780547928227.json", "OpenLibrary/isbn-9780547928227.json"));

        var result = await provider.LookupIsbnAsync("978-0-547-92822-7", TestContext.Current.CancellationToken);

        var e = result.Value!;
        Assert.Equal("OL33891995M", e.EditionRef);
        Assert.Equal("OL27482W", e.WorkRef);
        Assert.Equal("9780547928227", e.Isbn13);
        Assert.Equal("054792822X", e.Isbn10);
        Assert.Equal(BookFormat.Paperback, e.Format);
        Assert.Equal(300, e.PageCount);
        Assert.Equal("en", e.Language);
        Assert.Equal("Mariner Books", e.Publisher);
        Assert.Equal("https://covers.openlibrary.org/b/id/12003329-L.jpg", e.CoverUrl);
        Assert.StartsWith("Bilbo Baggins", e.Description, StringComparison.Ordinal);
        Assert.EndsWith("/isbn/9780547928227.json", handler.Requests[0].AbsolutePath, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LookupIsbnAsync_RecordForDifferentIsbn_IsNotFound()
    {
        var (provider, _) = Create(h => h.RouteFixture("/isbn/", "OpenLibrary/isbn-9780547928227.json"));

        var result = await provider.LookupIsbnAsync("9780306406157", TestContext.Current.CancellationToken);

        Assert.Equal(LookupStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task LookupIsbnAsync_InvalidIsbn_NoRequest()
    {
        var (provider, handler) = Create(_ => { });

        var result = await provider.LookupIsbnAsync("123", TestContext.Current.CancellationToken);

        Assert.Equal(LookupStatus.NotFound, result.Status);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task LookupIsbnAsync_404_IsNotFound()
    {
        var (provider, _) = Create(h => h.Route("/isbn/", HttpStatusCode.NotFound));

        Assert.Equal(LookupStatus.NotFound, (await provider.LookupIsbnAsync("9780306406157", TestContext.Current.CancellationToken)).Status);
    }

    [Fact]
    public async Task LookupIsbnAsync_NoByStatementWithAuthorKey_ResolvesAuthor()
    {
        var (provider, handler) = Create(h => h
            .RouteFixture("/isbn/9780261102217.json", "OpenLibrary/isbn-9780261102217.json")
            .RouteFixture("/authors/OL26320A.json", "OpenLibrary/author-tolkien.json"));

        var result = await provider.LookupIsbnAsync("9780261102217", TestContext.Current.CancellationToken);

        Assert.True(result.IsOk);
        Assert.Equal(["J.R.R. Tolkien"], result.Value!.Authors);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task LookupIsbnAsync_NoByStatementOrAuthors_ResolvesAuthorFromWork()
    {
        var (provider, handler) = Create(h => h
            .RouteFixture("/isbn/9780547928227.json", "OpenLibrary/isbn-9780547928227.json")
            .RouteFixture("/works/OL27482W.json", "OpenLibrary/work-hobbit.json")
            .RouteFixture("/authors/OL26320A.json", "OpenLibrary/author-tolkien.json"));

        var result = await provider.LookupIsbnAsync("9780547928227", TestContext.Current.CancellationToken);

        Assert.True(result.IsOk);
        Assert.Equal(["J.R.R. Tolkien"], result.Value!.Authors);
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    public async Task LookupIsbnAsync_NoByStatementCyrillicAuthor_ResolvesBulgarianName()
    {
        var (provider, _) = Create(h => h
            .RouteFixture("/isbn/9789545281235.json", "OpenLibrary/isbn-cyrillic-author.json")
            .RouteFixture("/authors/OL199812A.json", "OpenLibrary/author-vazov.json"));

        var result = await provider.LookupIsbnAsync("9789545281235", TestContext.Current.CancellationToken);

        Assert.True(result.IsOk);
        Assert.Equal("Под игото", result.Value!.Title);
        Assert.Equal(["Иван Минчов Вазов"], result.Value.Authors);
    }

    [Fact]
    public async Task LookupIsbnAsync_WithByStatement_KeepsByStatementWithoutExtraRequests()
    {
        const string json = """
            {"key":"/books/OL7353617M","title":"The Fellowship of the Ring","by_statement":"J. R. R. Tolkien.","authors":[{"key":"/authors/OL26320A"}],"isbn_13":["9780261102217"]}
            """;
        var (provider, handler) = Create(h => h.Route("/isbn/9780261102217.json", HttpStatusCode.OK, json));

        var result = await provider.LookupIsbnAsync("9780261102217", TestContext.Current.CancellationToken);

        Assert.True(result.IsOk);
        Assert.Equal(["J. R. R. Tolkien"], result.Value!.Authors);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task LookupIsbnAsync_NoAuthorAnywhere_ReturnsEmptyAuthors()
    {
        const string json = """
            {"key":"/books/OL7353617M","title":"Anonymous","isbn_13":["9780261102217"]}
            """;
        var (provider, handler) = Create(h => h.Route("/isbn/9780261102217.json", HttpStatusCode.OK, json));

        var result = await provider.LookupIsbnAsync("9780261102217", TestContext.Current.CancellationToken);

        Assert.True(result.IsOk);
        Assert.Empty(result.Value!.Authors);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task LookupIsbnAsync_AuthorEndpointFails_ReturnsEditionWithEmptyAuthors()
    {
        var (provider, _) = Create(h => h.RouteFixture("/isbn/9780261102217.json", "OpenLibrary/isbn-9780261102217.json"));

        var result = await provider.LookupIsbnAsync("9780261102217", TestContext.Current.CancellationToken);

        Assert.True(result.IsOk);
        Assert.Empty(result.Value!.Authors);
    }

    [Theory]
    [InlineData("OL27482W")]
    [InlineData("/works/OL27482W")]
    public async Task GetEditionsAsync_KeyForms_Accepted(string key)
    {
        var (provider, handler) = Create(h => h.RouteFixture("editions.json", "OpenLibrary/editions-hobbit.json"));

        await provider.GetEditionsAsync(key, TestContext.Current.CancellationToken);

        Assert.Equal("/works/OL27482W/editions.json", handler.Requests[0].AbsolutePath);
    }

    [Theory]
    [InlineData("../admin")]
    [InlineData("OL27482M")]
    [InlineData("OLW")]
    public async Task GetEditionsAsync_BadKey_Throws(string key)
    {
        var (provider, _) = Create(_ => { });

        await Assert.ThrowsAsync<ArgumentException>(() => provider.GetEditionsAsync(key, TestContext.Current.CancellationToken));
    }

    [Fact(Explicit = true)]
    [Trait("Category", "Live")]
    public async Task Live_SearchPodIgoto_FindsVazov()
    {
        using var client = ProviderHttp.CreateDefaultClient();
        var provider = new OpenLibraryProvider(new ProviderHttp(client, new RateGate(TimeSpan.FromSeconds(1))));

        var result = await provider.SearchAsync("под игото", TestContext.Current.CancellationToken);

        Assert.Contains(result.Value!, w => w.Authors.Any(a => a.Contains("Вазов", StringComparison.Ordinal)));
    }
}

public sealed class ProviderHttpTests
{
    private static readonly Uri Url = new("https://example.test/data.json");

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "", LookupStatus.NotFound)]
    [InlineData(HttpStatusCode.TooManyRequests, "", LookupStatus.QuotaExceeded)]
    [InlineData(HttpStatusCode.Forbidden, "{\"error\":{\"errors\":[{\"reason\":\"dailyLimitExceeded\",\"message\":\"Quota exceeded\"}]}}", LookupStatus.QuotaExceeded)]
    [InlineData(HttpStatusCode.Forbidden, "{\"error\":{\"message\":\"Requests from referer are blocked\"}}", LookupStatus.Unauthorized)]
    [InlineData(HttpStatusCode.BadRequest, "{\"error\":{\"message\":\"API key not valid. Please pass a valid API key.\"}}", LookupStatus.Unauthorized)]
    [InlineData(HttpStatusCode.BadRequest, "{}", LookupStatus.Error)]
    [InlineData(HttpStatusCode.InternalServerError, "", LookupStatus.Error)]
    public async Task GetJsonAsync_HttpStatus_MapsToLookupStatus(HttpStatusCode code, string body, LookupStatus expected)
    {
        using var http = Fixtures.Http(new FakeHandler().Route("example.test", code, body));

        var result = await http.GetJsonAsync(Url, "u", TestContext.Current.CancellationToken);

        Assert.Equal(expected, result.Status);
    }

    [Fact]
    public async Task GetJsonAsync_ServerError_RetriesOnce()
    {
        var calls = 0;
        var handler = new FakeHandler().Route("example.test", () =>
            ++calls == 1
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"ok\":true}") });
        using var http = Fixtures.Http(handler);

        var result = await http.GetJsonAsync(Url, "u", TestContext.Current.CancellationToken);

        Assert.True(result.IsOk);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task GetJsonAsync_NotFound_DoesNotRetry()
    {
        var handler = new FakeHandler().Route("example.test", HttpStatusCode.NotFound);
        using var http = Fixtures.Http(handler);

        await http.GetJsonAsync(Url, "u", TestContext.Current.CancellationToken);

        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task GetJsonAsync_Offline_ReturnsOffline()
    {
        var handler = new FakeHandler().Route("example.test", () => throw new HttpRequestException("no network", null, null));
        using var http = Fixtures.Http(handler);

        var result = await http.GetJsonAsync(Url, "u", TestContext.Current.CancellationToken);

        Assert.Equal(LookupStatus.Offline, result.Status);
    }

    [Fact]
    public async Task GetJsonAsync_Timeout_RetriesThenReportsTimeout()
    {
        var handler = new FakeHandler().Route("example.test", () => throw new TaskCanceledException("timeout"));
        using var http = Fixtures.Http(handler);

        var result = await http.GetJsonAsync(Url, "u", TestContext.Current.CancellationToken);

        Assert.Equal(LookupStatus.Timeout, result.Status);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task GetJsonAsync_SameUrlTwice_ServedFromSessionCache()
    {
        var handler = new FakeHandler().Route("example.test", HttpStatusCode.OK, "{\"a\":1}");
        using var http = Fixtures.Http(handler);

        (await http.GetJsonAsync(Url, "u", TestContext.Current.CancellationToken)).Value!.Dispose();
        (await http.GetJsonAsync(Url, "u", TestContext.Current.CancellationToken)).Value!.Dispose();

        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task GetJsonAsync_ExceedsCacheLimit_EvictsOldestEntry()
    {
        var handler = new FakeHandler().Route("example.test", HttpStatusCode.OK, "{\"a\":1}");
        using var http = new ProviderHttp(ProviderHttp.CreateDefaultClient(handler), new RateGate(TimeSpan.Zero), maxCacheEntries: 2);
        var ct = TestContext.Current.CancellationToken;
        var u1 = new Uri("https://example.test/1");
        var u2 = new Uri("https://example.test/2");
        var u3 = new Uri("https://example.test/3");

        (await http.GetJsonAsync(u1, "u1", ct)).Value!.Dispose();
        (await http.GetJsonAsync(u2, "u2", ct)).Value!.Dispose();
        (await http.GetJsonAsync(u3, "u3", ct)).Value!.Dispose(); // evicts u1

        (await http.GetJsonAsync(u2, "u2", ct)).Value!.Dispose(); // cached
        Assert.Equal(3, handler.Requests.Count);

        (await http.GetJsonAsync(u1, "u1", ct)).Value!.Dispose(); // evicted -> refetched
        Assert.Equal(4, handler.Requests.Count);
    }

    [Fact]
    public async Task GetJsonAsync_Http_IsRefused()
    {
        var handler = new FakeHandler();
        using var http = Fixtures.Http(handler);

        var result = await http.GetJsonAsync(new Uri("http://example.test/x"), "u", TestContext.Current.CancellationToken);

        Assert.Equal(LookupStatus.Error, result.Status);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task GetJsonAsync_InvalidJson_IsError()
    {
        using var http = Fixtures.Http(new FakeHandler().Route("example.test", HttpStatusCode.OK, "<html>"));

        Assert.Equal(LookupStatus.Error, (await http.GetJsonAsync(Url, "u", TestContext.Current.CancellationToken)).Status);
    }

    [Fact]
    public async Task RateGate_SecondCall_WaitsForInterval()
    {
        using var gate = new RateGate(TimeSpan.FromMilliseconds(150));
        await gate.WaitAsync(TestContext.Current.CancellationToken);
        var watch = System.Diagnostics.Stopwatch.StartNew();

        await gate.WaitAsync(TestContext.Current.CancellationToken);

        Assert.True(watch.ElapsedMilliseconds >= 120, $"waited {watch.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void CreateDefaultClient_HasGenericUserAgentAndTimeout()
    {
        using var client = ProviderHttp.CreateDefaultClient();

        Assert.Equal("LibraryDisplay/1.0", client.DefaultRequestHeaders.UserAgent.ToString());
        Assert.Equal(TimeSpan.FromSeconds(10), client.Timeout);
    }
}
