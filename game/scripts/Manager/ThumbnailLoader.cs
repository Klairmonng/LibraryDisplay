using Godot;
using LibraryDisplay.Core.Editing;

namespace LibraryDisplay.Game.Manager;

/// <summary>
/// Cover thumbnails for the search results and edition grid: downloaded (session cache in
/// <see cref="CoverDownloader"/>), decoded off the main thread, turned into textures on the main thread.
/// At most six downloads run at once.
/// </summary>
public sealed class ThumbnailLoader(CoverDownloader downloader)
{
    private readonly Dictionary<string, Texture2D?> _textures = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _gate = new(6);

    /// <summary>Loads in flight (screenshot scenarios wait for 0).</summary>
    public int Pending { get; private set; }

    /// <summary>Call from the main thread; resumes on it. Null when there is no usable image.</summary>
    public async Task<Texture2D?> LoadAsync(string? url, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(url))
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
            var image = bytes.IsOk ? await Task.Run(() => ImageImport.DecodeThumbnail(bytes.Value!), cancellationToken) : null;

            // Open Library answers a missing cover id with a 1×1 placeholder: treat it as no cover.
            var texture = image is null || image.GetWidth() < 8 ? null : ImageTexture.CreateFromImage(image);
            _textures[url] = texture;
            return texture;
        }
        finally
        {
            _gate.Release();
            Pending--;
        }
    }
}
