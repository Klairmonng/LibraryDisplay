using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace LibraryDisplay.Core.Metadata;

/// <summary>Spaces out requests to one provider (spec §4.2: max 1 request/second).</summary>
public sealed class RateGate(TimeSpan minInterval, TimeProvider? clock = null) : IDisposable
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private DateTimeOffset _next = DateTimeOffset.MinValue;

    public TimeSpan MinInterval { get; } = minInterval;

    public async Task WaitAsync(CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var wait = _next - _clock.GetUtcNow();
            if (wait > TimeSpan.Zero)
            {
                await Task.Delay(wait, _clock, cancellationToken).ConfigureAwait(false);
            }

            _next = _clock.GetUtcNow() + MinInterval;
        }
        finally
        {
            _lock.Release();
        }
    }

    public void Dispose() => _lock.Dispose();
}

/// <summary>
/// Shared HTTP behaviour for providers (spec §4.2, staff-engineer standards): HTTPS only, generic User-Agent,
/// 10 s timeout, one retry on timeout/5xx, rate gate, session cache, HTTP status → <see cref="LookupStatus"/>.
/// </summary>
public sealed partial class ProviderHttp : IDisposable
{
    public const string UserAgent = "LibraryDisplay/1.0";
    public const int DefaultMaxCacheEntries = 128;
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly HttpClient _client;
    private readonly RateGate _gate;
    private readonly ILogger _logger;
    private readonly int _maxCacheEntries;
    private readonly Dictionary<string, string> _cache = new(StringComparer.Ordinal);
    private readonly Queue<string> _cacheOrder = new();
    private readonly Lock _cacheLock = new();

    /// <param name="client">The process-wide HttpClient; not disposed here.</param>
    public ProviderHttp(HttpClient client, RateGate gate, ILogger? logger = null, int maxCacheEntries = DefaultMaxCacheEntries)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(gate);
        ArgumentOutOfRangeException.ThrowIfNegative(maxCacheEntries);
        _client = client;
        _gate = gate;
        _logger = logger ?? NullLogger.Instance;
        _maxCacheEntries = maxCacheEntries;
    }

    /// <summary>Creates the HttpClient the app should share (10 s timeout, generic User-Agent).</summary>
    public static HttpClient CreateDefaultClient(HttpMessageHandler? handler = null)
    {
        var client = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: true);
        client.Timeout = Timeout;
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("LibraryDisplay", "1.0"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return client;
    }

    /// <summary>
    /// GETs and parses JSON. <paramref name="logUrl"/> is what may be logged (never include an API key).
    /// </summary>
    public async Task<LookupResult<JsonDocument>> GetJsonAsync(Uri url, string logUrl, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (url.Scheme != Uri.UriSchemeHttps)
        {
            return LookupResult<JsonDocument>.Fail(LookupStatus.Error, "Only HTTPS is allowed.");
        }

        var key = url.AbsoluteUri;
        lock (_cacheLock)
        {
            if (_cache.TryGetValue(key, out var cached))
            {
                return LookupResult<JsonDocument>.Ok(JsonDocument.Parse(cached));
            }
        }

        LookupResult<string>? last = null;
        for (var attempt = 0; attempt < 2; attempt++)
        {
            last = await GetOnceAsync(url, logUrl, cancellationToken).ConfigureAwait(false);
            var retryable = last.Status is LookupStatus.Timeout || (last.Status == LookupStatus.Error && last.Message?.StartsWith("HTTP 5", StringComparison.Ordinal) == true);
            if (!retryable)
            {
                break;
            }
        }

        if (!last!.IsOk)
        {
            return LookupResult<JsonDocument>.Fail(last.Status, last.Message);
        }

        try
        {
            var document = JsonDocument.Parse(last.Value!);
            CachePut(key, last.Value!);

            return LookupResult<JsonDocument>.Ok(document);
        }
        catch (JsonException ex)
        {
            LogBadJson(_logger, logUrl, ex.Message);
            return LookupResult<JsonDocument>.Fail(LookupStatus.Error, "The catalogue sent an unreadable answer.");
        }
    }

    public void Dispose() => _gate.Dispose();

    private void CachePut(string key, string value)
    {
        if (_maxCacheEntries == 0)
        {
            return;
        }

        lock (_cacheLock)
        {
            if (_cache.ContainsKey(key))
            {
                _cache[key] = value;
                return;
            }

            while (_cache.Count >= _maxCacheEntries && _cacheOrder.Count > 0)
            {
                _cache.Remove(_cacheOrder.Dequeue());
            }

            _cache[key] = value;
            _cacheOrder.Enqueue(key);
        }
    }

    private async Task<LookupResult<string>> GetOnceAsync(Uri url, string logUrl, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var response = await _client.GetAsync(url, HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                return LookupResult<string>.Ok(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
            }

            var status = (int)response.StatusCode;
            LogHttpFailure(_logger, logUrl, status);
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return response.StatusCode switch
            {
                HttpStatusCode.NotFound => LookupResult<string>.Fail(LookupStatus.NotFound),
                HttpStatusCode.TooManyRequests => LookupResult<string>.Fail(LookupStatus.QuotaExceeded, "HTTP 429"),
                HttpStatusCode.Forbidden when body.Contains("quota", StringComparison.OrdinalIgnoreCase) || body.Contains("rateLimit", StringComparison.OrdinalIgnoreCase)
                    => LookupResult<string>.Fail(LookupStatus.QuotaExceeded, "HTTP 403 quota"),
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => LookupResult<string>.Fail(LookupStatus.Unauthorized, $"HTTP {status}"),
                HttpStatusCode.BadRequest when body.Contains("API key", StringComparison.OrdinalIgnoreCase)
                    => LookupResult<string>.Fail(LookupStatus.Unauthorized, "HTTP 400 API key"),
                _ => LookupResult<string>.Fail(LookupStatus.Error, $"HTTP {status}"),
            };
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            LogTimeout(_logger, logUrl);
            return LookupResult<string>.Fail(LookupStatus.Timeout, "The catalogue did not answer in time.");
        }
        catch (HttpRequestException ex)
        {
            LogOffline(_logger, logUrl, ex.HttpRequestError.ToString());
            return LookupResult<string>.Fail(LookupStatus.Offline, "Could not reach the catalogue. Are you online?");
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "GET {Url} failed with HTTP {Status}")]
    private static partial void LogHttpFailure(ILogger logger, string url, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "GET {Url} timed out")]
    private static partial void LogTimeout(ILogger logger, string url);

    [LoggerMessage(Level = LogLevel.Warning, Message = "GET {Url} failed: {Error}")]
    private static partial void LogOffline(ILogger logger, string url, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "GET {Url} returned invalid JSON: {Error}")]
    private static partial void LogBadJson(ILogger logger, string url, string error);
}

/// <summary>Tolerant JSON readers for provider payloads.</summary>
internal static class Json
{
    public static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? NullIfBlank(v.GetString())
            : null;

    public static int? Int(JsonElement e, string name)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var v))
        {
            return null;
        }

        return v.ValueKind switch
        {
            JsonValueKind.Number when v.TryGetInt32(out var i) => i,
            JsonValueKind.String when int.TryParse(v.GetString(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var i) => i,
            _ => null,
        };
    }

    public static long? Long(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var l) ? l : null;

    public static IReadOnlyList<string> Strings(JsonElement e, string name)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var v) || v.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return v.EnumerateArray()
            .Where(x => x.ValueKind == JsonValueKind.String)
            .Select(x => NullIfBlank(x.GetString()))
            .OfType<string>()
            .ToList();
    }

    public static IEnumerable<JsonElement> Array(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray()
            : [];

    public static JsonElement Obj(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Object ? v : default;

    private static string? NullIfBlank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
