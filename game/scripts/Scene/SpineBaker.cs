using System.Security.Cryptography;
using System.Text;
using Godot;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Settings;
using Microsoft.Extensions.Logging;

namespace LibraryDisplay.Game.Scene;

/// <summary>
/// Bakes spine textures once per book and caches them as PNG in <c>spines\</c> (spec §3.5). The file name carries
/// a hash of everything drawn, so a changed title, colour, format, size or text direction re-bakes automatically.
/// </summary>
public sealed class SpineBaker(CanvasBaker canvas, FontLibrary fonts, Texture2D noise, string cacheDirectory, ILogger log)
{
    public const float PixelsPerMm = 5f;
    private const int Version = 3;

    public int CacheHits { get; private set; }
    public int Baked { get; private set; }

    public async Task BakeAsync(IReadOnlyList<BookNode> books, SpineTextDirection direction, Action<BookNode, Texture2D> apply)
    {
        ArgumentNullException.ThrowIfNull(books);
        if (books.Count == 0)
        {
            return;
        }

        Directory.CreateDirectory(cacheDirectory);
        var misses = new List<(BookNode Node, string Path, Vector2I Size)>();
        foreach (var node in books)
        {
            if (node.HasSpineTexture)
            {
                continue;
            }

            var size = PixelSizeOf(node);
            var path = Path.Combine(cacheDirectory, $"{node.Book.Id}-{CacheKey(node.Book, size, direction)}.png");
            if (File.Exists(path) && TryLoad(path) is { } cached)
            {
                apply(node, cached);
                CacheHits++;
                continue;
            }

            misses.Add((node, path, size));
        }

        if (misses.Count == 0)
        {
            return;
        }

        var jobs = misses.Select(m =>
        {
            var spine = new SpineCanvas();
            spine.Setup(m.Node.Book, m.Size, fonts, noise, direction);
            return (m.Size, (Node2D)spine);
        }).ToList();
        var images = await canvas.RenderAsync(jobs);

        for (var i = 0; i < misses.Count; i++)
        {
            var (node, path, _) = misses[i];
            using var image = images[i];
            image.Convert(Image.Format.Rgb8);
            DeleteStale(node.Book.Id, path);
            var error = image.SavePng(path);
            if (error != Error.Ok)
            {
                log.LogWarning("Could not cache spine for book {Id}: {Error}", node.Book.Id, error);
            }

            apply(node, ToTexture(image));
            Baked++;
        }
    }

    private static Vector2I PixelSizeOf(BookNode node)
    {
        var size = node.Placement.Size;
        return new Vector2I(
            Math.Max(10, (int)Math.Round(size.ThicknessMm * PixelsPerMm)),
            Math.Max(40, (int)Math.Round(size.HeightMm * PixelsPerMm)));
    }

    private string CacheKey(Book book, Vector2I size, SpineTextDirection direction)
    {
        var source = string.Join(
            '\u001F',
            Version,
            book.Title,
            book.Authors,
            book.Language ?? string.Empty,
            book.Format.ToDbValue(),
            book.SpineColor.ToHex(),
            size.X,
            size.Y,
            direction,
            fonts.Bundled);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source)))[..12].ToUpperInvariant();
    }

    private void DeleteStale(long bookId, string keep)
    {
        foreach (var file in Directory.EnumerateFiles(cacheDirectory, $"{bookId}-*.png"))
        {
            if (!string.Equals(file, keep, StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    File.Delete(file);
                }
                catch (IOException ex)
                {
                    log.LogDebug(ex, "Stale spine {File} not deleted", Path.GetFileName(file));
                }
            }
        }
    }

    private ImageTexture? TryLoad(string path)
    {
        using var image = Image.LoadFromFile(path);
        if (image is null || image.IsEmpty())
        {
            log.LogWarning("Cached spine {File} unreadable; baking again", Path.GetFileName(path));
            return null;
        }

        return ToTexture(image);
    }

    private static ImageTexture ToTexture(Image image)
    {
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }
}
