using Godot;
using LibraryDisplay.Core.Editing;

namespace LibraryDisplay.Game.Manager;

/// <summary>
/// Cover thumbnails for the search results and edition grid: downloaded (session cache in
/// <see cref="CoverDownloader"/>), decoded off the main thread, turned into textures on the main thread.
/// At most six downloads run at once.
/// </summary>
public sealed class ThumbnailLoader(CoverDownloader downloader) : IDisposable
{
    private readonly Dictionary<string, Texture2D?> _textures = new(StringComparer.Ordinal);

    // Not disposed: loads still in flight release it, and it holds no OS handle unless AvailableWaitHandle is used.
    private readonly SemaphoreSlim _gate = new(6);
    private bool _disposed;

    /// <summary>Loads in flight (screenshot scenarios wait for 0).</summary>
    public int Pending { get; private set; }

    /// <summary>Call from the main thread; resumes on it. Null when there is no usable image.</summary>
    public async Task<Texture2D?> LoadAsync(string? url, CancellationToken cancellationToken = default)
    {
        if (_disposed || string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        if (_textures.TryGetValue(url, out var known))
        {
            return known;
        }

        Pending++;
        try
        {
            await _gate.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            Pending--;
            throw;
        }

        try
        {
            if (_textures.TryGetValue(url, out known))
            {
                return known;
            }

            var bytes = await downloader.DownloadAsync(url, cancellationToken);
            using var image = bytes.IsOk ? await Task.Run(() => ImageImport.DecodeThumbnail(bytes.Value!), cancellationToken) : null;
            if (_disposed)
            {
                return null; // the Manager closed during the download: a texture made now would never be freed
            }

            // Open Library answers a missing cover id with a 1×1 placeholder; DecodeThumbnail refuses it as too small.
            var texture = image is null ? null : ImageTexture.CreateFromImage(image);
            _textures[url] = texture;
            return texture;
        }
        finally
        {
            _gate.Release();
            Pending--;
        }
    }

    /// <summary>Frees the cached textures; Godot reports them as leaked at exit otherwise.</summary>
    public void Dispose()
    {
        _disposed = true;
        foreach (var texture in _textures.Values)
        {
            texture?.Dispose();
        }

        _textures.Clear();
    }
}
