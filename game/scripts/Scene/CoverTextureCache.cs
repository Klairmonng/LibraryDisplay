using Godot;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Infrastructure;
using LibraryDisplay.Core.Layout;
using Microsoft.Extensions.Logging;

namespace LibraryDisplay.Game.Scene;

/// <summary>
/// Front-cover textures on demand: the stored cover image when there is one, otherwise a generated cover.
/// Keeps the most recently used few in memory (covers are large; only nearby books need one).
/// </summary>
public sealed class CoverTextureCache(CanvasBaker canvas, FontLibrary fonts, Texture2D noise, AppPaths paths, ILogger log, int capacity = 24)
{
    public const float PixelsPerMm = 2.4f;

    private readonly Dictionary<long, LinkedListNode<(long Id, Texture2D Texture)>> _index = [];
    private readonly LinkedList<(long Id, Texture2D Texture)> _lru = new();

    public int Count => _index.Count;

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
                var size = PixelSizeOf(books[i]);
                var cover = new CoverCanvas();
                cover.Setup(books[i], size, fonts, noise);
                return (size, (Node2D)cover);
            }).ToList();
            var images = await canvas.RenderAsync(jobs);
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
        _index[id] = _lru.AddFirst((id, texture));
        while (_lru.Count > capacity && _lru.Last is { } oldest)
        {
            _index.Remove(oldest.Value.Id);
            _lru.RemoveLast();
        }

        return texture;
    }

    private static Vector2I PixelSizeOf(Book book)
    {
        var size = BookGeometry.SizeOf(book);
        return new Vector2I(
            Math.Max(64, (int)Math.Round(size.WidthMm * PixelsPerMm)),
            Math.Max(96, (int)Math.Round(size.HeightMm * PixelsPerMm)));
    }
}
