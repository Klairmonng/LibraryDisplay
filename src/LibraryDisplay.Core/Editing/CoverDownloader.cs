using System.Net;
using System.Net.Http.Headers;
using LibraryDisplay.Core.Metadata;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace LibraryDisplay.Core.Editing;

/// <summary>
/// Downloads cover images (catalogue covers, thumbnails and owner-supplied URLs) with the spec §7/§8 limits:
/// http/https only, 10 MB, must be JPEG/PNG/WebP by content. Answers are cached for the Manager session.
/// Never throws for network failures.
/// </summary>
public sealed partial class CoverDownloader(HttpClient client, ILogger? logger = null, int maxCacheEntries = CoverDownloader.DefaultMaxCacheEntries)
{
    public const int DefaultMaxCacheEntries = 128;

    private readonly ILogger _logger = logger ?? NullLogger.Instance;
    private readonly int _maxCacheEntries = maxCacheEntries >= 0
        ? maxCacheEntries
        : throw new ArgumentOutOfRangeException(nameof(maxCacheEntries), maxCacheEntries, "Cache capacity cannot be negative.");
    private readonly Dictionary<string, byte[]> _cache = new(StringComparer.Ordinal);
    private readonly Queue<string> _cacheOrder = new();
    private readonly Lock _cacheLock = new();

    /// <summary>The HttpClient covers should share: 10 s timeout, generic User-Agent, asks for images.</summary>
    public static HttpClient CreateDefaultClient(HttpMessageHandler? handler = null)
    {
        var http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: true);
        http.Timeout = ProviderHttp.Timeout;
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("LibraryDisplay", "1.0"));
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("image/*"));
        return http;
    }

    public async Task<LookupResult<byte[]>> DownloadAsync(string urlText, CancellationToken cancellationToken = default)
    {
        if (!CoverRules.TryParseImageUrl(urlText, out var url))
        {
            return LookupResult<byte[]>.Fail(LookupStatus.Error, "Enter a web address starting with http:// or https://.");
        }

        var key = url.AbsoluteUri;
        lock (_cacheLock)
        {
            if (_cache.TryGetValue(key, out var cached))
            {
                return LookupResult<byte[]>.Ok(cached);
            }
        }

        var result = await FetchAsync(url, cancellationToken).ConfigureAwait(false);
        if (result.IsOk)
        {
            CachePut(key, result.Value!);
        }

        return result;
    }

    private void CachePut(string key, byte[] bytes)
    {
        if (_maxCacheEntries == 0)
        {
            return;
        }

        lock (_cacheLock)
        {
            if (_cache.ContainsKey(key))
            {
                _cache[key] = bytes;
                return;
            }

            while (_cache.Count >= _maxCacheEntries && _cacheOrder.Count > 0)
            {
                _cache.Remove(_cacheOrder.Dequeue());
            }

            _cache[key] = bytes;
            _cacheOrder.Enqueue(key);
        }
    }

    private async Task<LookupResult<byte[]>> FetchAsync(Uri url, CancellationToken cancellationToken)
    {
        var logUrl = url.GetLeftPart(UriPartial.Path); // no query string: it may carry tokens
        try
        {
            using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return LookupResult<byte[]>.Fail(LookupStatus.NotFound, "No image at that address.");
            }

            if (!response.IsSuccessStatusCode)
            {
                LogHttpFailure(_logger, logUrl, (int)response.StatusCode);
                return LookupResult<byte[]>.Fail(
                    (int)response.StatusCode == 429 ? LookupStatus.QuotaExceeded : LookupStatus.Error,
                    $"The image could not be downloaded (HTTP {(int)response.StatusCode}).");
            }

            if (response.Content.Headers.ContentLength > CoverRules.MaxBytes)
            {
                return LookupResult<byte[]>.Fail(LookupStatus.Error, CoverRules.TooLargeMessage);
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
            {
                if (buffer.Length + read > CoverRules.MaxBytes)
                {
                    return LookupResult<byte[]>.Fail(LookupStatus.Error, CoverRules.TooLargeMessage);
                }

                buffer.Write(chunk, 0, read);
            }

            var bytes = buffer.ToArray();
            if (CoverRules.Sniff(bytes) == ImageKind.Unknown)
            {
                return LookupResult<byte[]>.Fail(LookupStatus.Error, CoverRules.NotImageMessage);
            }

            return LookupResult<byte[]>.Ok(bytes);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return LookupResult<byte[]>.Fail(LookupStatus.Timeout, "The image took too long to download.");
        }
        catch (HttpRequestException ex)
        {
            LogNetworkFailure(_logger, logUrl, ex.Message);
            return LookupResult<byte[]>.Fail(LookupStatus.Offline, "The image could not be downloaded. Are you online?");
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cover download {Url} failed with HTTP {Status}")]
    private static partial void LogHttpFailure(ILogger logger, string url, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cover download {Url} failed: {Error}")]
    private static partial void LogNetworkFailure(ILogger logger, string url, string error);
}
