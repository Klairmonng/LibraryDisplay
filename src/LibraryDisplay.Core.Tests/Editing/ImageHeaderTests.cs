using System.Buffers.Binary;
using LibraryDisplay.Core.Editing;
using LibraryDisplay.Core.Tests.Metadata;

namespace LibraryDisplay.Core.Tests.Editing;

/// <summary>Crafted image headers; the files in Fixtures/Images were written by Godot's own encoders.</summary>
internal static class ImageBytes
{
    public static byte[] Fixture(string name) => Fixtures.ReadBytes(Path.Combine("Images", name));

    public static byte[] Jpeg(params byte[][] segments) => [0xFF, 0xD8, .. segments.SelectMany(s => s)];

    public static byte[] Segment(byte marker, params byte[] payload)
    {
        var length = payload.Length + 2;
        return [0xFF, marker, (byte)(length >> 8), (byte)length, .. payload];
    }

    /// <summary>A frame header (SOFn): precision, height, width, one component.</summary>
    public static byte[] Frame(byte marker, int width, int height) =>
        Segment(marker, 8, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, 1, 1, 0x11, 0);

    public static byte[] Png(uint width, uint height)
    {
        byte[] data = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D, .. "IHDR"u8, 0, 0, 0, 0, 0, 0, 0, 0, 8, 2, 0, 0, 0];
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(16), width);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(20), height);
        return data;
    }

    public static byte[] Webp(string fourCc, params byte[] payload) =>
        [.. "RIFF"u8, 0, 0, 0, 0, .. "WEBP"u8, .. System.Text.Encoding.ASCII.GetBytes(fourCc), (byte)payload.Length, 0, 0, 0, .. payload];
}

public sealed class ImageHeaderTests
{
    [Theory]
    [InlineData("cover-37x53.png", ImageKind.Png, 37, 53)]
    [InlineData("cover-37x53.jpg", ImageKind.Jpeg, 37, 53)]
    [InlineData("cover-37x53-lossy.webp", ImageKind.Webp, 37, 53)]
    [InlineData("cover-37x53-lossless.webp", ImageKind.Webp, 37, 53)]
    [InlineData("cover-37x53-alpha.webp", ImageKind.Webp, 37, 53)]
    [InlineData("wide-4001x9.png", ImageKind.Png, 4001, 9)]
    [InlineData("wide-4001x9-lossless.webp", ImageKind.Webp, 4001, 9)]
    public void TryReadSize_EncoderOutput_ReadsSize(string file, ImageKind kind, int width, int height)
    {
        var data = ImageBytes.Fixture(file);

        Assert.Equal(kind, CoverRules.Sniff(data));
        Assert.True(ImageHeader.TryReadSize(data, kind, out var w, out var h));
        Assert.Equal((width, height), (w, h));
    }

    [Fact]
    public void TryReadSize_JpegExifAndFillBytes_SkipsToProgressiveFrame()
    {
        // The Exif payload holds an embedded thumbnail's frame header, which must be skipped with its segment.
        var exif = ImageBytes.Segment(0xE1, [.. "Exif\0\0"u8, .. ImageBytes.Frame(0xC0, 160, 120)]);
        var data = ImageBytes.Jpeg(exif, [0xFF, 0xFF], ImageBytes.Frame(0xC2, 640, 960));

        Assert.True(ImageHeader.TryReadSize(data, ImageKind.Jpeg, out var w, out var h));
        Assert.Equal((640, 960), (w, h));
    }

    [Fact]
    public void TryReadSize_JpegHuffmanTableBeforeFrame_NotTakenForFrame()
    {
        // DHT (C4) sits inside the SOFn range; its first bytes would read as a size.
        var data = ImageBytes.Jpeg(ImageBytes.Segment(0xC4, 0, 0x7F, 0xFF, 0x7F, 0xFF, 0), ImageBytes.Frame(0xC0, 800, 1200));

        Assert.True(ImageHeader.TryReadSize(data, ImageKind.Jpeg, out var w, out var h));
        Assert.Equal((800, 1200), (w, h));
    }

    [Fact]
    public void TryReadSize_JpegScanBeforeFrame_Unreadable() =>
        Assert.False(ImageHeader.TryReadSize(ImageBytes.Jpeg(ImageBytes.Segment(0xDA, 1, 2, 3)), ImageKind.Jpeg, out _, out _));

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(0x1000)]
    public void TryReadSize_JpegBadSegmentLength_Unreadable(int length)
    {
        byte[] data = [0xFF, 0xD8, 0xFF, 0xE0, (byte)(length >> 8), (byte)length, 0, 0, 0, 0];

        Assert.False(ImageHeader.TryReadSize(data, ImageKind.Jpeg, out _, out _));
    }

    [Fact]
    public void TryReadSize_JpegZeroHeight_Unreadable() =>
        Assert.False(ImageHeader.TryReadSize(ImageBytes.Jpeg(ImageBytes.Frame(0xC0, 800, 0)), ImageKind.Jpeg, out _, out _));

    [Theory]
    [InlineData("cover-37x53.png", 20)]
    [InlineData("cover-37x53.jpg", 150)]
    [InlineData("cover-37x53-lossy.webp", 25)]
    [InlineData("cover-37x53-alpha.webp", 12)]
    public void TryReadSize_Truncated_Unreadable(string file, int length)
    {
        var data = ImageBytes.Fixture(file)[..length];

        Assert.False(ImageHeader.TryReadSize(data, CoverRules.Sniff(data), out _, out _));
    }

    [Fact]
    public void TryReadSize_PngDeclaringHugeSize_ReadsDeclaredSize()
    {
        Assert.True(ImageHeader.TryReadSize(ImageBytes.Png(30_000, 30_000), ImageKind.Png, out var w, out var h));
        Assert.Equal((30_000, 30_000), (w, h));
    }

    [Fact]
    public void TryReadSize_PngWidthAboveSpecLimit_Unreadable() =>
        Assert.False(ImageHeader.TryReadSize(ImageBytes.Png(0x8000_0000, 10), ImageKind.Png, out _, out _));

    [Fact]
    public void TryReadSize_Vp8xBeyond16Bits_ReadsAll24Bits()
    {
        // canvas 70 000 × 100 000: width − 1 = 0x01116F, height − 1 = 0x01869F
        var data = ImageBytes.Webp("VP8X", 0x10, 0, 0, 0, 0x6F, 0x11, 0x01, 0x9F, 0x86, 0x01);

        Assert.True(ImageHeader.TryReadSize(data, ImageKind.Webp, out var w, out var h));
        Assert.Equal((70_000, 100_000), (w, h));
        Assert.Equal(CoverRules.CheckDimensions(70_000, 100_000), CoverRules.CheckHeader(data));
    }

    [Fact]
    public void TryReadSize_Vp8lShortestHeader_ReadsSize()
    {
        // 25 bytes: signature, then 14 bits width − 1 (36) and 14 bits height − 1 (52)
        var data = ImageBytes.Webp("VP8L", 0x2F, 0x24, 0x00, 0x0D, 0x00);

        Assert.True(ImageHeader.TryReadSize(data, ImageKind.Webp, out var w, out var h));
        Assert.Equal((37, 53), (w, h));
    }

    [Fact]
    public void TryReadSize_Vp8Interframe_Unreadable() =>
        Assert.False(ImageHeader.TryReadSize(ImageBytes.Webp("VP8 ", 0x01, 0, 0, 0x9D, 0x01, 0x2A, 37, 0, 53, 0), ImageKind.Webp, out _, out _));

    [Fact]
    public void TryReadSize_WebpUnknownChunk_Unreadable() =>
        Assert.False(ImageHeader.TryReadSize(ImageBytes.Webp("VP8Q", 0x2F, 0x10, 0x20, 0, 0), ImageKind.Webp, out _, out _));

    [Fact]
    public void TryReadSize_Vp8WithoutStartCode_Unreadable() =>
        Assert.False(ImageHeader.TryReadSize(ImageBytes.Webp("VP8 ", 0, 0, 0, 0x9D, 0x01, 0x2B, 37, 0, 53, 0), ImageKind.Webp, out _, out _));

    [Fact]
    public void TryReadSize_Vp8lWithoutSignature_Unreadable() =>
        Assert.False(ImageHeader.TryReadSize(ImageBytes.Webp("VP8L", 0x2E, 0x24, 0x40, 0x0D, 0), ImageKind.Webp, out _, out _));

    [Fact]
    public void TryReadSize_UnknownKind_Unreadable() =>
        Assert.False(ImageHeader.TryReadSize(ImageBytes.Fixture("cover-37x53.png"), ImageKind.Unknown, out _, out _));
}

public sealed class CoverRulesHeaderTests
{
    [Theory]
    [InlineData("cover-37x53.png")]
    [InlineData("cover-37x53.jpg")]
    [InlineData("cover-37x53-alpha.webp")]
    public void CheckHeader_UsableCover_Accepted(string file) => Assert.Null(CoverRules.CheckHeader(ImageBytes.Fixture(file)));

    [Theory]
    [InlineData("wide-4001x9.png")]
    [InlineData("wide-4001x9-lossless.webp")]
    public void CheckHeader_WiderThanLimit_RejectedBeforeDecode(string file) =>
        Assert.Equal(CoverRules.CheckDimensions(4001, 9), CoverRules.CheckHeader(ImageBytes.Fixture(file)));

    [Fact]
    public void CheckHeader_PngDeclaringHugeSize_Rejected() =>
        Assert.Equal(CoverRules.CheckDimensions(30_000, 30_000), CoverRules.CheckHeader(ImageBytes.Png(30_000, 30_000)));

    [Fact]
    public void CheckHeader_HtmlPage_NotImage() => Assert.Equal(CoverRules.NotImageMessage, CoverRules.CheckHeader("<html>книга</html>"u8));

    [Fact]
    public void CheckHeader_MagicBytesOnly_Damaged() => Assert.Equal(CoverRules.DamagedMessage, CoverRules.CheckHeader(EditingData.Jpeg));
}
