using System.Globalization;
using System.Text.Json;
using LibraryDisplay.Core.Domain;

namespace LibraryDisplay.Core.Metadata;

/// <summary>Open Library (default, keyless) — spec §4.2, ADR-004.</summary>
public sealed class OpenLibraryProvider(ProviderHttp http) : IMetadataProvider
{
    public const int SearchLimit = 20;
    public const int EditionLimit = 200;
    private const int MaxAuthorLookups = 5;
    private const string Base = "https://openlibrary.org";
    private const string CoverBase = "https://covers.openlibrary.org/b/id/";
    private const string SearchFields = "key,title,subtitle,author_name,first_publish_year,language,cover_i,edition_count,isbn";

    /// <summary>MARC/Open Library language codes → ISO 639-1 (the ones book data realistically contains).</summary>
    private static readonly Dictionary<string, string> Languages = new(StringComparer.Ordinal)
    {
        ["eng"] = "en", ["bul"] = "bg", ["rus"] = "ru", ["ger"] = "de", ["fre"] = "fr", ["spa"] = "es", ["por"] = "pt",
        ["ita"] = "it", ["dut"] = "nl", ["pol"] = "pl", ["cze"] = "cs", ["slo"] = "sk", ["slv"] = "sl", ["srp"] = "sr",
        ["hrv"] = "hr", ["mac"] = "mk", ["ukr"] = "uk", ["gre"] = "el", ["tur"] = "tr", ["rum"] = "ro", ["hun"] = "hu",
        ["swe"] = "sv", ["nor"] = "no", ["dan"] = "da", ["fin"] = "fi", ["jpn"] = "ja", ["chi"] = "zh", ["kor"] = "ko",
        ["ara"] = "ar", ["heb"] = "he", ["lat"] = "la",
    };

    public BookSource Source => BookSource.OpenLibrary;

    public async Task<LookupResult<IReadOnlyList<WorkSummary>>> SearchAsync(string query, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        var url = new Uri($"{Base}/search.json?q={Uri.EscapeDataString(query.Trim())}&fields={SearchFields}&limit={SearchLimit}");
        var result = await http.GetJsonAsync(url, url.AbsoluteUri, cancellationToken).ConfigureAwait(false);
        if (!result.IsOk)
        {
            return LookupResult<IReadOnlyList<WorkSummary>>.Fail(result.Status, result.Message);
        }

        using var document = result.Value!;
        return LookupResult<IReadOnlyList<WorkSummary>>.Ok(ParseSearch(document.RootElement));
    }

    public async Task<LookupResult<IReadOnlyList<EditionInfo>>> GetEditionsAsync(string workRef, CancellationToken cancellationToken = default)
    {
        var key = WorkKey(workRef);
        var url = new Uri($"{Base}/works/{key}/editions.json?limit={EditionLimit}");
        var result = await http.GetJsonAsync(url, url.AbsoluteUri, cancellationToken).ConfigureAwait(false);
        if (!result.IsOk)
        {
            return LookupResult<IReadOnlyList<EditionInfo>>.Fail(result.Status, result.Message);
        }

        using var document = result.Value!;
        var editions = Json.Array(document.RootElement, "entries").Select(e => ParseEdition(e)).OfType<EditionInfo>().ToList();
        return LookupResult<IReadOnlyList<EditionInfo>>.Ok(editions);
    }

    public async Task<LookupResult<WorkDetails>> GetWorkDetailsAsync(string workRef, CancellationToken cancellationToken = default)
    {
        var url = new Uri($"{Base}/works/{WorkKey(workRef)}.json");
        var result = await http.GetJsonAsync(url, url.AbsoluteUri, cancellationToken).ConfigureAwait(false);
        if (!result.IsOk)
        {
            return LookupResult<WorkDetails>.Fail(result.Status, result.Message);
        }

        using var document = result.Value!;
        return LookupResult<WorkDetails>.Ok(ParseWork(document.RootElement));
    }

    public async Task<LookupResult<EditionInfo>> LookupIsbnAsync(string isbn13, CancellationToken cancellationToken = default)
    {
        if (!IsbnParser.TryParse(isbn13, out var isbn))
        {
            return LookupResult<EditionInfo>.Fail(LookupStatus.NotFound, "Not a valid ISBN.");
        }

        var url = new Uri($"{Base}/isbn/{isbn.Isbn13}.json");
        var result = await http.GetJsonAsync(url, url.AbsoluteUri, cancellationToken).ConfigureAwait(false);
        if (!result.IsOk)
        {
            return LookupResult<EditionInfo>.Fail(result.Status, result.Message);
        }

        using var document = result.Value!;
        var edition = ParseEdition(document.RootElement);
        if (edition is null)
        {
            return LookupResult<EditionInfo>.Fail(LookupStatus.NotFound);
        }

        // Open Library sometimes imports a stranger's record for an unknown ISBN: trust it only if the ISBN matches.
        if (edition.Isbn13 != isbn.Isbn13 && (isbn.Isbn10 is null || edition.Isbn10 != isbn.Isbn10))
        {
            return LookupResult<EditionInfo>.Fail(LookupStatus.NotFound);
        }

        if (edition.Authors.Count == 0)
        {
            var authors = await ResolveAuthorsAsync(document.RootElement, edition.WorkRef, cancellationToken).ConfigureAwait(false);
            if (authors.Count > 0)
            {
                edition = edition with { Authors = authors };
            }
        }

        return LookupResult<EditionInfo>.Ok(edition);
    }

    internal static IReadOnlyList<WorkSummary> ParseSearch(JsonElement root)
    {
        var works = new List<WorkSummary>();
        foreach (var doc in Json.Array(root, "docs"))
        {
            var key = Json.Str(doc, "key");
            var title = Json.Str(doc, "title");
            if (key is null || title is null)
            {
                continue;
            }

            var cover = Json.Long(doc, "cover_i");
            works.Add(new WorkSummary
            {
                Source = BookSource.OpenLibrary,
                WorkRef = StripPrefix(key),
                Title = title,
                Subtitle = Json.Str(doc, "subtitle"),
                Authors = Json.Strings(doc, "author_name"),
                FirstPublishYear = Json.Int(doc, "first_publish_year"),
                Languages = Json.Strings(doc, "language").Select(ToIso).OfType<string>().Distinct().ToList(),
                CoverUrl = CoverUrl(cover, "L"),
                CoverThumbUrl = CoverUrl(cover, "M"),
                EditionCount = Json.Int(doc, "edition_count") ?? 0,
                Isbn13s = Json.Strings(doc, "isbn").Where(i => i.Length == 13 && IsbnParser.IsValidIsbn13(i)).Distinct().ToList(),
            });
        }

        return works;
    }

    internal static EditionInfo? ParseEdition(JsonElement e)
    {
        var key = Json.Str(e, "key");
        var title = Json.Str(e, "title");
        if (key is null || title is null)
        {
            return null;
        }

        var isbn13 = Json.Strings(e, "isbn_13").Select(s => s.Replace("-", string.Empty, StringComparison.Ordinal)).FirstOrDefault(IsbnParser.IsValidIsbn13);
        var isbn10 = Json.Strings(e, "isbn_10").Select(s => s.Replace("-", string.Empty, StringComparison.Ordinal)).FirstOrDefault(IsbnParser.IsValidIsbn10);
        if (isbn13 is null && isbn10 is not null)
        {
            isbn13 = IsbnParser.ToIsbn13(isbn10);
        }

        var cover = Json.Array(e, "covers").Where(c => c.ValueKind == JsonValueKind.Number && c.TryGetInt64(out var id) && id > 0)
            .Select(c => (long?)c.GetInt64()).FirstOrDefault();
        var languageKey = Json.Array(e, "languages").Select(l => Json.Str(l, "key")).FirstOrDefault(k => k is not null);
        var physicalFormat = Json.Str(e, "physical_format");

        return new EditionInfo
        {
            Source = BookSource.OpenLibrary,
            EditionRef = StripPrefix(key),
            WorkRef = Json.Array(e, "works").Select(w => Json.Str(w, "key")).OfType<string>().Select(StripPrefix).FirstOrDefault(),
            Title = title,
            Subtitle = Json.Str(e, "subtitle"),
            Authors = Json.Str(e, "by_statement") is { } by ? [by.TrimEnd('.', ' ')] : [],
            Language = languageKey is null ? null : ToIso(StripPrefix(languageKey)),
            PhysicalFormat = physicalFormat,
            Format = FormatNormalizer.Normalize(physicalFormat),
            Isbn13 = isbn13,
            Isbn10 = isbn10 ?? (isbn13 is null ? null : IsbnParser.ToIsbn10(isbn13)),
            PageCount = Json.Int(e, "number_of_pages") is > 0 and var pages ? pages : DimensionParser.ParsePageCount(Json.Str(e, "pagination")),
            Dimensions = DimensionParser.Parse(Json.Str(e, "physical_dimensions")),
            CoverUrl = CoverUrl(cover, "L"),
            CoverThumbUrl = CoverUrl(cover, "M"),
            Publisher = Json.Strings(e, "publishers") is [var publisher, ..] ? publisher : null,
            PublishDate = Json.Str(e, "publish_date"),
            Description = TextValue(e, "description"),
            Subjects = Json.Strings(e, "subjects"),
        };
    }

    internal static WorkDetails ParseWork(JsonElement root)
    {
        var subjects = Json.Strings(root, "subjects")
            .Concat(Json.Strings(root, "genres"))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new WorkDetails(TextValue(root, "description"), subjects);
    }

    /// <summary>Open Library text fields are either a string or <c>{"type":"/type/text","value":"…"}</c>.</summary>
    private static string? TextValue(JsonElement e, string name)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var v))
        {
            return null;
        }

        return v.ValueKind switch
        {
            JsonValueKind.String => string.IsNullOrWhiteSpace(v.GetString()) ? null : v.GetString(),
            JsonValueKind.Object => Json.Str(v, "value"),
            _ => null,
        };
    }

    private static string? CoverUrl(long? coverId, string size) =>
        coverId is > 0 ? string.Create(CultureInfo.InvariantCulture, $"{CoverBase}{coverId}-{size}.jpg") : null;

    private static string? ToIso(string code) => Languages.TryGetValue(code, out var iso) ? iso : null;

    private async Task<IReadOnlyList<string>> ResolveAuthorsAsync(JsonElement editionRoot, string? workRef, CancellationToken cancellationToken)
    {
        var keys = ExtractAuthorKeys(editionRoot);
        if (keys.Count == 0 && workRef is not null && TryParseKey(workRef, 'W', out var workKey))
        {
            var workUrl = new Uri($"{Base}/works/{workKey}.json");
            var workResult = await http.GetJsonAsync(workUrl, workUrl.AbsoluteUri, cancellationToken).ConfigureAwait(false);
            if (workResult.IsOk)
            {
                using var workDoc = workResult.Value!;
                keys = ExtractAuthorKeys(workDoc.RootElement);
            }
        }

        if (keys.Count == 0)
        {
            return [];
        }

        var names = new List<string>(keys.Count);
        foreach (var key in keys)
        {
            var authorUrl = new Uri($"{Base}/authors/{key}.json");
            var authorResult = await http.GetJsonAsync(authorUrl, authorUrl.AbsoluteUri, cancellationToken).ConfigureAwait(false);
            if (!authorResult.IsOk)
            {
                continue;
            }

            using var authorDoc = authorResult.Value!;
            var name = Json.Str(authorDoc.RootElement, "name") ?? Json.Str(authorDoc.RootElement, "personal_name");
            if (name is not null && !names.Contains(name, StringComparer.Ordinal))
            {
                names.Add(name);
            }
        }

        return names;
    }

    private static List<string> ExtractAuthorKeys(JsonElement root)
    {
        var keys = new List<string>();
        foreach (var entry in Json.Array(root, "authors"))
        {
            var raw = Json.Str(entry, "key") ?? Json.Str(Json.Obj(entry, "author"), "key");
            if (raw is not null && TryParseKey(raw, 'A', out var key) && !keys.Contains(key, StringComparer.Ordinal))
            {
                keys.Add(key);
                if (keys.Count == MaxAuthorLookups)
                {
                    break;
                }
            }
        }

        return keys;
    }

    private static string StripPrefix(string key) => key[(key.LastIndexOf('/') + 1)..];

    private static string WorkKey(string workRef)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workRef);
        return TryParseKey(workRef, 'W', out var key)
            ? key
            : throw new ArgumentException($"Not an Open Library work key: '{workRef}'", nameof(workRef));
    }

    private static bool TryParseKey(string raw, char suffix, out string key)
    {
        key = StripPrefix(raw.Trim());
        return key.Length >= 4
            && key.StartsWith("OL", StringComparison.Ordinal)
            && key.EndsWith(suffix)
            && !key.AsSpan(2, key.Length - 3).ContainsAnyExceptInRange('0', '9');
    }
}
