using Godot;
using LibraryDisplay.Core.Colors;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Editing;

namespace LibraryDisplay.Game.Manager;

/// <summary>A cover ready to store: re-encoded JPEG (≤ 1200 px tall), its spine colour and a preview image.</summary>
public sealed record ImportedCover(byte[] Jpeg, Rgb SpineColor, Image Preview);

/// <summary>The image was rejected; <see cref="Exception.Message"/> is shown to the owner.</summary>
public sealed class CoverImportException : Exception
{
    public CoverImportException()
    {
    }

    public CoverImportException(string message)
        : base(message)
    {
    }

    public CoverImportException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Validates, decodes and re-encodes cover images (spec §5, §7, §8): JPEG/PNG/WebP by magic bytes, at most 10 MB and
/// 4000 px, decoded by Godot <see cref="Image"/>, stored as a fresh JPEG; the original bytes are never kept.
/// Safe to call off the main thread (only <see cref="Image"/>, no nodes or textures).
/// </summary>
public static class ImageImport
{
    public const int ThumbnailHeight = 240;

    public static ImportedCover Prepare(byte[] data)
    {
        var image = Decode(data);
        if (CoverRules.CheckDimensions(image.GetWidth(), image.GetHeight()) is { } problem)
        {
            throw new CoverImportException(problem);
        }

        image.Convert(Image.Format.Rgb8);
        var (width, height) = CoverRules.StoredSize(image.GetWidth(), image.GetHeight());
        if (width != image.GetWidth() || height != image.GetHeight())
        {
            image.Resize(width, height, Image.Interpolation.Lanczos);
        }

        var jpeg = image.SaveJpgToBuffer(CoverRules.JpegQuality);
        return new ImportedCover(jpeg, SpineColorOf(image), image);
    }

    public static Task<ImportedCover> PrepareAsync(byte[] data) => Task.Run(() => Prepare(data));

    /// <summary>Decoded and shrunk for the result lists; null when it is not a usable image.</summary>
    public static Image? DecodeThumbnail(byte[] data)
    {
        try
        {
            var image = Decode(data);
            if (image.GetHeight() > ThumbnailHeight)
            {
                var width = Math.Max(1, (int)Math.Round(image.GetWidth() * (double)ThumbnailHeight / image.GetHeight()));
                image.Resize(width, ThumbnailHeight, Image.Interpolation.Bilinear);
            }

            return image;
        }
        catch (CoverImportException)
        {
            return null;
        }
    }

    /// <summary>Spine colour from the cover (spec §4.4): k-means on a 64 × 96 sample.</summary>
    public static Rgb SpineColorOf(Image cover)
    {
        ArgumentNullException.ThrowIfNull(cover);
        var sample = (Image)cover.Duplicate();
        sample.Convert(Image.Format.Rgba8);
        sample.Resize(CoverRules.SampleWidth, CoverRules.SampleHeight, Image.Interpolation.Bilinear);
        return SpineColorExtractor.Extract(sample.GetData(), CoverRules.SampleWidth, CoverRules.SampleHeight);
    }

    private static Image Decode(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.LongLength > CoverRules.MaxBytes)
        {
            throw new CoverImportException(CoverRules.TooLargeMessage);
        }

        if (CoverRules.CheckHeader(data) is { } problem)
        {
            throw new CoverImportException(problem);
        }

        var image = new Image();
        var error = CoverRules.Sniff(data) switch
        {
            ImageKind.Jpeg => image.LoadJpgFromBuffer(data),
            ImageKind.Png => image.LoadPngFromBuffer(data),
            ImageKind.Webp => image.LoadWebpFromBuffer(data),
            _ => throw new CoverImportException(CoverRules.NotImageMessage),
        };
        if (error != Error.Ok || image.IsEmpty())
        {
            throw new CoverImportException(CoverRules.DamagedMessage);
        }

        return image;
    }
}
