namespace LibraryDisplay.Core.Editing;

public enum ImageKind
{
    Unknown,
    Jpeg,
    Png,
    Webp,
}

/// <summary>Limits for cover images (spec §5, §7, §8). Decoding/re-encoding happens in Godot (<c>ImageImport</c>).</summary>
public static class CoverRules
{
    public const long MaxBytes = 10L * 1024 * 1024;
    public const int MaxSourcePixels = 4000;
    public const int StoredMaxHeight = 1200;
    public const float JpegQuality = 0.88f;

    /// <summary>Spine-colour sample size (spec §4.4).</summary>
    public const int SampleWidth = 64;
    public const int SampleHeight = 96;

    public const string TooLargeMessage = "That image is larger than 10 MB.";
    public const string NotImageMessage = "That is not a JPEG, PNG or WebP image.";
    public const string DamagedMessage = "That image could not be read (it may be damaged).";

    /// <summary>Accepts absolute http/https URLs only (spec §8).</summary>
    public static bool TryParseImageUrl(string? text, out Uri url)
    {
        url = null!;
        if (string.IsNullOrWhiteSpace(text) || !Uri.TryCreate(text.Trim(), UriKind.Absolute, out var parsed))
        {
            return false;
        }

        if ((parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps) || string.IsNullOrEmpty(parsed.Host))
        {
            return false;
        }

        url = parsed;
        return true;
    }

    /// <summary>Recognises the formats Godot can decode by their magic bytes (never by file name or Content-Type).</summary>
    public static ImageKind Sniff(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
        {
            return ImageKind.Jpeg;
        }

        if (data.Length >= 8 && data[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
        {
            return ImageKind.Png;
        }

        if (data.Length >= 12 && data[..4].SequenceEqual("RIFF"u8) && data[8..12].SequenceEqual("WEBP"u8))
        {
            return ImageKind.Webp;
        }

        return ImageKind.Unknown;
    }

    /// <summary>
    /// Null when the bytes are a JPEG, PNG or WebP whose header declares an acceptable size, otherwise the message to
    /// show. Run it before decoding: the decoder allocates the whole bitmap first (<see cref="ImageHeader"/>).
    /// </summary>
    public static string? CheckHeader(ReadOnlySpan<byte> data)
    {
        var kind = Sniff(data);
        if (kind == ImageKind.Unknown)
        {
            return NotImageMessage;
        }

        return ImageHeader.TryReadSize(data, kind, out var width, out var height) ? CheckDimensions(width, height) : DamagedMessage;
    }

    /// <summary>Null when the decoded size is acceptable, otherwise the message to show.</summary>
    public static string? CheckDimensions(int width, int height)
    {
        if (width < 8 || height < 8)
        {
            return "That image is too small to be a cover.";
        }

        if (width > MaxSourcePixels || height > MaxSourcePixels)
        {
            return $"That image is larger than {MaxSourcePixels} pixels on a side.";
        }

        return null;
    }

    /// <summary>Size the cover is stored at: at most <see cref="StoredMaxHeight"/> tall, aspect kept, never enlarged.</summary>
    public static (int Width, int Height) StoredSize(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (height <= StoredMaxHeight)
        {
            return (width, height);
        }

        var scaledWidth = (int)Math.Max(1, Math.Round(width * (double)StoredMaxHeight / height));
        return (scaledWidth, StoredMaxHeight);
    }
}
