using Godot;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Infrastructure;
using LibraryDisplay.Core.Layout;
using Microsoft.Extensions.Logging;

namespace LibraryDisplay.Game.Scene;

/// <summary>
/// Front-cover and on-demand back-cover textures: stored cover image when available, otherwise generated covers.
/// Keeps the most recently used few in memory (covers are large; only nearby or inspected books need one).
/// </summary>
public sealed class CoverTextureCache(
    CanvasBaker canvas,
    FontLibrary fonts,
    Texture2D noise,
    AppPaths paths,
    ILogger log,
    int capacity = 24,
    int backCapacity = 8) : IDisposable
{
    public const float PixelsPerMm = 2.4f;
    public const float BackPixelsPerMm = 2.0f;

    private readonly Dictionary<long, LinkedListNode<(long Id, Texture2D Texture)>> _index = [];
    private readonly LinkedList<(long Id, Texture2D Texture)> _lru = new();
    private readonly Dictionary<long, LinkedListNode<(long Id, Texture2D Texture)>> _backIndex = [];
    private readonly LinkedList<(long Id, Texture2D Texture)> _backLru = new();
    private bool _disposed;

    public int Count => _index.Count;
    public int BackCount => _backIndex.Count;

    /// <summary>Textures for several books at once (generated covers are rendered in one batch).</summary>
    public async Task<IReadOnlyList<Texture2D>> GetManyAsync(IReadOnlyList<Book> books)
    {
        ArgumentNullException.ThrowIfNull(books);
        var result = new Texture2D?[books.Count];
        var toGenerate = new List<int>();
        for (var i = 0; i < books.Count; i++)
        {
            if (_index.TryGetValue(books[i].Id, out var node))
            {
                _lru.Remove(node);
                _lru.AddFirst(node);
                result[i] = node.Value.Texture;
            }
            else if (LoadFile(books[i]) is { } fromFile)
            {
                result[i] = Remember(books[i].Id, fromFile);
            }
            else
            {
                toGenerate.Add(i);
            }
        }

        if (toGenerate.Count > 0)
        {
            var jobs = toGenerate.Select(i =>
            {
                var size = PixelSizeOf(books[i], PixelsPerMm);
                var cover = new CoverCanvas();
                cover.Setup(books[i], size, fonts, noise);
                return (size, (Node2D)cover);
            }).ToList();
            var images = await canvas.RenderAsync(jobs);
            if (_disposed)
            {
                foreach (var image in images)
                {
                    image.Dispose();
                }

                return [];
            }

            for (var j = 0; j < toGenerate.Count; j++)
            {
                using var image = images[j];
                image.Convert(Image.Format.Rgb8);
                image.GenerateMipmaps();
                result[toGenerate[j]] = Remember(books[toGenerate[j]].Id, ImageTexture.CreateFromImage(image));
            }
        }

        return result.Select(t => t!).ToList();
    }

    /// <summary>On-demand procedural back-cover texture (2.0 px/mm), cached in a small LRU for inspected books.</summary>
    public async Task<Texture2D> GetBackCoverAsync(Book book)
    {
        ArgumentNullException.ThrowIfNull(book);
        if (_backIndex.TryGetValue(book.Id, out var node))
        {
            _backLru.Remove(node);
            _backLru.AddFirst(node);
            return node.Value.Texture;
        }

        var size = PixelSizeOf(book, BackPixelsPerMm);
        var back = new BackCoverCanvas();
        back.Setup(book, size, fonts, noise);
        var images = await canvas.RenderAsync([(size, back)]);
        using var image = images[0];
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(CoverTextureCache));
        }

        image.Convert(Image.Format.Rgb8);
        image.GenerateMipmaps();
        return RememberBack(book.Id, ImageTexture.CreateFromImage(image));
    }

    public void Dispose()
    {
        _disposed = true;
        foreach (var entry in _lru)
        {
            entry.Texture.Dispose();
        }

        _lru.Clear();
        _index.Clear();

        foreach (var entry in _backLru)
        {
            entry.Texture.Dispose();
        }

        _backLru.Clear();
        _backIndex.Clear();
    }

    private ImageTexture? LoadFile(Book book)
    {
        if (string.IsNullOrWhiteSpace(book.CoverFile))
        {
            return null;
        }

        if (paths.CoverPath(book.CoverFile) is not { } path)
        {
            log.LogWarning("Cover file name for book {Id} is not a plain file name; using a generated cover", book.Id);
            return null;
        }

        if (!File.Exists(path))
        {
            log.LogWarning("Cover file for book {Id} is missing; using a generated cover", book.Id);
            return null;
        }

        using var image = Image.LoadFromFile(path);
        if (image is null || image.IsEmpty())
        {
            log.LogWarning("Cover file for book {Id} is unreadable; using a generated cover", book.Id);
            return null;
        }

        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }

    private Texture2D Remember(long id, Texture2D texture)
    {
        if (_index.TryGetValue(id, out var existing))
        {
            texture.Dispose();
            _lru.Remove(existing);
            _lru.AddFirst(existing);
            return existing.Value.Texture;
        }

        _index[id] = _lru.AddFirst((id, texture));
        while (_lru.Count > capacity && _lru.Last is { } oldest)
        {
            _index.Remove(oldest.Value.Id);
            _lru.RemoveLast();
            oldest.Value.Texture.Dispose();
        }

        return texture;
    }

    private Texture2D RememberBack(long id, Texture2D texture)
    {
        if (_backIndex.TryGetValue(id, out var existing))
        {
            texture.Dispose();
            _backLru.Remove(existing);
            _backLru.AddFirst(existing);
            return existing.Value.Texture;
        }

        _backIndex[id] = _backLru.AddFirst((id, texture));
        while (_backLru.Count > backCapacity && _backLru.Last is { } oldest)
        {
            _backIndex.Remove(oldest.Value.Id);
            _backLru.RemoveLast();
            oldest.Value.Texture.Dispose();
        }

        return texture;
    }

    private static Vector2I PixelSizeOf(Book book, float pixelsPerMm)
    {
        var size = BookGeometry.SizeOf(book);
        return new Vector2I(
            Math.Max(64, (int)Math.Round(size.WidthMm * pixelsPerMm)),
            Math.Max(96, (int)Math.Round(size.HeightMm * pixelsPerMm)));
    }
}
