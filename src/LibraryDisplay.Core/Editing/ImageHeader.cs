using System.Buffers.Binary;

namespace LibraryDisplay.Core.Editing;

/// <summary>
/// Reads an image's pixel size from its header without decoding it, so an oversized image is refused before a
/// decoder allocates its bitmap: a 10 MB PNG can declare 30 000 × 30 000 pixels (3.6 GB once decoded).
/// Fails closed: a header it cannot follow counts as unreadable, never as small. Callers sniff the kind first
/// (<see cref="CoverRules.CheckHeader"/>).
/// </summary>
internal static class ImageHeader
{
    // PNG: 8-byte signature, then the IHDR chunk: length (4), type (4), width (4), height (4), big-endian.
    private const int PngTypeOffset = 12;
    private const int PngWidthOffset = 16;
    private const int PngHeightOffset = 20;
    private const int PngHeaderLength = 24;

    // JPEG markers (ITU T.81 table B.1).
    private const int JpegFirstSegment = 2;
    private const byte MarkerPrefix = 0xFF;
    private const byte Temporary = 0x01;
    private const byte FirstRestart = 0xD0;
    private const byte LastRestart = 0xD7;
    private const byte EndOfImage = 0xD9;
    private const byte StartOfScan = 0xDA;
    private const byte FirstStartOfFrame = 0xC0;
    private const byte LastStartOfFrame = 0xCF;
    private const byte DefineHuffmanTables = 0xC4;
    private const byte JpegExtension = 0xC8;
    private const byte DefineArithmeticCoding = 0xCC;
    private const int SegmentLengthSize = 2;

    // Frame header after the length: precision (1), height (2), width (2).
    private const int FrameHeightOffset = 3;
    private const int FrameWidthOffset = 5;
    private const int FrameHeaderMinLength = 7;

    // WebP: "RIFF", size, "WEBP", then the first chunk: FourCC (4), size (4), payload.
    private const int WebpChunkOffset = 12;
    private const int FourCcLength = 4;
    private const int WebpPayloadOffset = 20;
    private const int Vp8xHeaderLength = 10;
    private const int Vp8xWidthOffset = 4; // after flags (1) and reserved (3)
    private const int Vp8xHeightOffset = 7;
    private const int Vp8lHeaderLength = 5;
    private const byte Vp8lSignature = 0x2F;
    private const int Vp8lBitsOffset = 1;
    private const int Vp8lHeightShift = 14;
    private const int Vp8HeaderLength = 10;
    private const byte Vp8InterframeBit = 0x01; // a still image is one key frame
    private const int Vp8StartCodeOffset = 3; // after the 3-byte frame tag
    private const int Vp8WidthOffset = 6;
    private const int Vp8HeightOffset = 8;
    private const int Vp8DimensionMask = 0x3FFF; // the top 2 bits of each 16-bit size are the scale

    private static ReadOnlySpan<byte> Vp8StartCode => [0x9D, 0x01, 0x2A];

    public static bool TryReadSize(ReadOnlySpan<byte> data, ImageKind kind, out int width, out int height)
    {
        (width, height) = kind switch
        {
            ImageKind.Png => ReadPng(data),
            ImageKind.Jpeg => ReadJpeg(data),
            ImageKind.Webp => ReadWebp(data),
            _ => (0, 0),
        };
        return width > 0 && height > 0;
    }

    private static (int Width, int Height) ReadPng(ReadOnlySpan<byte> data)
    {
        if (data.Length < PngHeaderLength || !data[PngTypeOffset..PngWidthOffset].SequenceEqual("IHDR"u8))
        {
            return (0, 0);
        }

        var width = BinaryPrimitives.ReadUInt32BigEndian(data[PngWidthOffset..]);
        var height = BinaryPrimitives.ReadUInt32BigEndian(data[PngHeightOffset..]);
        return width > int.MaxValue || height > int.MaxValue ? (0, 0) : ((int)width, (int)height);
    }

    /// <summary>Walks the segments after SOI to the first frame header (SOFn).</summary>
    private static (int Width, int Height) ReadJpeg(ReadOnlySpan<byte> data)
    {
        var i = JpegFirstSegment;
        while (i < data.Length)
        {
            if (data[i] != MarkerPrefix)
            {
                return (0, 0);
            }

            while (i < data.Length && data[i] == MarkerPrefix)
            {
                i++; // a marker may be preceded by any number of fill bytes
            }

            if (i >= data.Length)
            {
                return (0, 0);
            }

            var marker = data[i++];
            if (marker is Temporary or (>= FirstRestart and <= LastRestart))
            {
                continue; // these carry no length
            }

            if (marker is EndOfImage or StartOfScan || i + SegmentLengthSize > data.Length)
            {
                return (0, 0); // no frame header before the image data
            }

            var length = BinaryPrimitives.ReadUInt16BigEndian(data[i..]);
            if (length < SegmentLengthSize || length > data.Length - i)
            {
                return (0, 0);
            }

            if (IsStartOfFrame(marker))
            {
                return length < FrameHeaderMinLength
                    ? (0, 0)
                    : (BinaryPrimitives.ReadUInt16BigEndian(data[(i + FrameWidthOffset)..]), BinaryPrimitives.ReadUInt16BigEndian(data[(i + FrameHeightOffset)..]));
            }

            i += length;
        }

        return (0, 0);
    }

    private static bool IsStartOfFrame(byte marker) =>
        marker is >= FirstStartOfFrame and <= LastStartOfFrame and not DefineHuffmanTables and not JpegExtension and not DefineArithmeticCoding;

    private static (int Width, int Height) ReadWebp(ReadOnlySpan<byte> data)
    {
        if (data.Length < WebpPayloadOffset)
        {
            return (0, 0);
        }

        var chunk = data.Slice(WebpChunkOffset, FourCcLength);
        var payload = data[WebpPayloadOffset..];
        if (chunk.SequenceEqual("VP8X"u8))
        {
            // canvas width − 1 and height − 1, 24-bit little-endian
            return payload.Length < Vp8xHeaderLength
                ? (0, 0)
                : (ReadUInt24(payload[Vp8xWidthOffset..]) + 1, ReadUInt24(payload[Vp8xHeightOffset..]) + 1);
        }

        if (chunk.SequenceEqual("VP8L"u8))
        {
            if (payload.Length < Vp8lHeaderLength || payload[0] != Vp8lSignature)
            {
                return (0, 0);
            }

            // 14 bits width − 1, then 14 bits height − 1, least significant bit first
            var bits = BinaryPrimitives.ReadUInt32LittleEndian(payload[Vp8lBitsOffset..]);
            return ((int)(bits & Vp8DimensionMask) + 1, (int)((bits >> Vp8lHeightShift) & Vp8DimensionMask) + 1);
        }

        if (chunk.SequenceEqual("VP8 "u8))
        {
            if (payload.Length < Vp8HeaderLength || (payload[0] & Vp8InterframeBit) != 0 || !payload[Vp8StartCodeOffset..].StartsWith(Vp8StartCode))
            {
                return (0, 0);
            }

            return (BinaryPrimitives.ReadUInt16LittleEndian(payload[Vp8WidthOffset..]) & Vp8DimensionMask,
                BinaryPrimitives.ReadUInt16LittleEndian(payload[Vp8HeightOffset..]) & Vp8DimensionMask);
        }

        return (0, 0);
    }

    private static int ReadUInt24(ReadOnlySpan<byte> data) => data[0] | (data[1] << 8) | (data[2] << 16);
}
