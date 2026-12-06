using System.Text.Json;
using LibraryDisplay.Core.Domain;

namespace LibraryDisplay.Core.Metadata;

/// <summary>
/// Google Books API v1 with the user's own key (spec §4.2, ADR-004). Google has no "work": every volume is one
/// edition, so a volume id serves as both work and edition reference. The key is sent only to googleapis.com over
/// HTTPS and is never part of a logged URL.
/// </summary>
public sealed class GoogleBooksProvider : IMetadataProvider
{
    public const int SearchLimit = 20;
    private const string Base = "https://www.googleapis.com/books/v1/volumes";
    private readonly ProviderHttp _http;
    private readonly string _apiKey;

    public GoogleBooksProvider(ProviderHttp http, string apiKey)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        _http = http;
        _apiKey = apiKey.Trim();
    }

    public BookSource Source => BookSource.GoogleBooks;

    public async Task<LookupResult<IReadOnlyList<WorkSummary>>> SearchAsync(string query, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        var result = await GetAsync($"?q={Uri.EscapeDataString(query.Trim())}&printType=books&maxResults={SearchLimit}", cancellationToken).ConfigureAwait(false);
        if (!result.IsOk)
        {
            return LookupResult<IReadOnlyList<WorkSummary>>.Fail(result.Status, result.Message);
        }

        using var document = result.Value!;
        var works = Json.Array(document.RootElement, "items").Select(ParseWork).OfType<WorkSummary>().ToList();
        return LookupResult<IReadOnlyList<WorkSummary>>.Ok(works);
    }

    /// <summary>The single volume (with dimensions, which only the per-volume endpoint returns).</summary>
    public async Task<LookupResult<IReadOnlyList<EditionInfo>>> GetEditionsAsync(string workRef, CancellationToken cancellationToken = default)
    {
        var volume = await GetVolumeAsync(workRef, cancellationToken).ConfigureAwait(false);
        return volume.As<IReadOnlyList<EditionInfo>>(v => [v]);
    }

    public async Task<LookupResult<WorkDetails>> GetWorkDetailsAsync(string workRef, CancellationToken cancellationToken = default)
    {
        var volume = await GetVolumeAsync(workRef, cancellationToken).ConfigureAwait(false);
        return volume.As(v => new WorkDetails(v.Description, v.Subjects));
    }

    public async Task<LookupResult<EditionInfo>> LookupIsbnAsync(string isbn13, CancellationToken cancellationToken = default)
    {
        if (!IsbnParser.TryParse(isbn13, out var isbn))
        {
            return LookupResult<EditionInfo>.Fail(LookupStatus.NotFound, "Not a valid ISBN.");
        }

        var result = await GetAsync($"?q=isbn:{isbn.Isbn13}&maxResults=5", cancellationToken).ConfigureAwait(false);
        if (!result.IsOk)
        {
            return LookupResult<EditionInfo>.Fail(result.Status, result.Message);
        }

        using var document = result.Value!;
        var match = Json.Array(document.RootElement, "items")
            .Select(ParseEdition)
            .FirstOrDefault(e => e is not null && (e.Isbn13 == isbn.Isbn13 || (isbn.Isbn10 is not null && e.Isbn10 == isbn.Isbn10)));
        return match is null ? LookupResult<EditionInfo>.Fail(LookupStatus.NotFound) : LookupResult<EditionInfo>.Ok(match);
    }

    internal static WorkSummary? ParseWork(JsonElement item)
    {
        var edition = ParseEdition(item);
        if (edition is null)
        {
            return null;
        }

        return new WorkSummary
        {
            Source = BookSource.GoogleBooks,
            WorkRef = edition.EditionRef,
            Title = edition.Title,
            Subtitle = edition.Subtitle,
            Authors = edition.Authors,
            FirstPublishYear = Year(Json.Str(Json.Obj(item, "volumeInfo"), "publishedDate")),
            Languages = edition.Language is null ? [] : [edition.Language],
            CoverUrl = edition.CoverUrl,
            CoverThumbUrl = edition.CoverThumbUrl,
            EditionCount = 1,
            Isbn13s = edition.Isbn13 is null ? [] : [edition.Isbn13],
        };
    }

    internal static EditionInfo? ParseEdition(JsonElement item)
    {
        var id = Json.Str(item, "id");
        var info = Json.Obj(item, "volumeInfo");
        var title = Json.Str(info, "title");
        if (id is null || title is null)
        {
            return null;
        }

        string? isbn13 = null, isbn10 = null;
        foreach (var identifier in Json.Array(info, "industryIdentifiers"))
        {
            var value = Json.Str(identifier, "identifier")?.Replace("-", string.Empty, StringComparison.Ordinal);
            switch (Json.Str(identifier, "type"))
            {
                case "ISBN_13" when value is not null && IsbnParser.IsValidIsbn13(value):
                    isbn13 ??= value;
                    break;
                case "ISBN_10" when value is not null && IsbnParser.IsValidIsbn10(value):
                    isbn10 ??= value.ToUpperInvariant();
                    break;
            }
        }

        isbn13 ??= isbn10 is null ? null : IsbnParser.ToIsbn13(isbn10);
        var images = Json.Obj(info, "imageLinks");
        var dims = Json.Obj(info, "dimensions");
        var language = Json.Str(info, "language");

        return new EditionInfo
        {
            Source = BookSource.GoogleBooks,
            EditionRef = id,
            WorkRef = id,
            Title = title,
            Subtitle = Json.Str(info, "subtitle"),
            Authors = Json.Strings(info, "authors"),
            Language = language is { Length: 2 } ? language : language?.Split('-')[0],
            PhysicalFormat = null, // Google does not say which binding a volume is
            Format = null,
            Isbn13 = isbn13,
            Isbn10 = isbn10 ?? (isbn13 is null ? null : IsbnParser.ToIsbn10(isbn13)),
            PageCount = Json.Int(info, "pageCount") is > 0 and var pages ? pages : null,
            Dimensions = new Dimensions(
                DimensionParser.ParseLength(Json.Str(dims, "height")),
                DimensionParser.ParseLength(Json.Str(dims, "width")),
                DimensionParser.ParseLength(Json.Str(dims, "thickness"))),
            CoverUrl = Https(Json.Str(images, "large") ?? Json.Str(images, "medium") ?? Json.Str(images, "small") ?? Json.Str(images, "thumbnail")),
            CoverThumbUrl = Https(Json.Str(images, "thumbnail") ?? Json.Str(images, "smallThumbnail")),
            Publisher = Json.Str(info, "publisher"),
            PublishDate = Json.Str(info, "publishedDate"),
            Description = Json.Str(info, "description"),
            Subjects = Json.Strings(info, "categories")
                .SelectMany(c => c.Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                .Where(c => !c.Equals("General", StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList(),
        };
    }

    private async Task<LookupResult<EditionInfo>> GetVolumeAsync(string volumeId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(volumeId);
        if (!volumeId.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
        {
            throw new ArgumentException($"Not a Google Books volume id: '{volumeId}'", nameof(volumeId));
        }

        var result = await GetAsync("/" + volumeId + "?", cancellationToken).ConfigureAwait(false);
        if (!result.IsOk)
        {
            return LookupResult<EditionInfo>.Fail(result.Status, result.Message);
        }

        using var document = result.Value!;
        var edition = ParseEdition(document.RootElement);
        return edition is null ? LookupResult<EditionInfo>.Fail(LookupStatus.NotFound) : LookupResult<EditionInfo>.Ok(edition);
    }

    /// <param name="pathAndQuery">Starts with "?" or "/{id}?"; the key is appended here and kept out of the log URL.</param>
    private Task<LookupResult<JsonDocument>> GetAsync(string pathAndQuery, CancellationToken cancellationToken)
    {
        var separator = pathAndQuery.EndsWith('?') ? string.Empty : "&";
        var logUrl = Base + pathAndQuery + separator + "key=***";
        var url = new Uri(Base + pathAndQuery + separator + "key=" + Uri.EscapeDataString(_apiKey));
        return _http.GetJsonAsync(url, logUrl, cancellationToken);
    }

    private static string? Https(string? url)
    {
        if (url is null)
        {
            return null;
        }

        var https = url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? "https://" + url[7..] : url;
        return https.Replace("&edge=curl", string.Empty, StringComparison.Ordinal);
    }

    private static int? Year(string? publishedDate) =>
        publishedDate is { Length: >= 4 } && int.TryParse(publishedDate.AsSpan(0, 4), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var year)
            ? year
            : null;
}
