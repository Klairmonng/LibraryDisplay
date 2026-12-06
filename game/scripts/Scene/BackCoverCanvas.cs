using System.Text;
using Godot;
using LibraryDisplay.Core.Colors;
using LibraryDisplay.Core.Domain;

namespace LibraryDisplay.Game.Scene;

/// <summary>
/// On-demand procedural back cover rendered when a book is pulled out for inspection: spine colour with cloth grain,
/// thin publisher border rule, title &amp; author header, wrapped blurb (or colophon emblem when summary is empty),
/// format/page-count footer, and a synthetic EAN-13 barcode when <see cref="Book.Isbn13"/> is present.
/// </summary>
public partial class BackCoverCanvas : Node2D
{
    private static readonly Color BarcodePaper = new("#F5F2EB");
    private static readonly Color BarcodeInk = new("#181818");

    // Standard ISO/IEC 15420 EAN-13 left parity masks and L-codes.
    private static readonly string[] EanParity =
    [
        "LLLLLL", "LLGLGG", "LLGGLG", "LLGGGL", "LGLLGG",
        "LGGLLG", "LGGGLL", "LGLGLG", "LGLGGL", "LGGLGL",
    ];

    private static readonly string[] EanLCodes =
    [
        "0001101", "0011001", "0010011", "0111101", "0100011",
        "0110001", "0101111", "0111011", "0110111", "0001011",
    ];

    private Book _book = null!;
    private FontLibrary _fonts = null!;
    private Texture2D _noise = null!;
    private float _w;
    private float _h;

    public void Setup(Book book, Vector2I pixelSize, FontLibrary fonts, Texture2D noise)
    {
        _book = book;
        _fonts = fonts;
        _noise = noise;
        _w = pixelSize.X;
        _h = pixelSize.Y;
    }

    public override void _Draw()
    {
        var language = _book.Language ?? string.Empty;
        var background = _book.SpineColor.ToColor();
        var ink = TextContrast.TextColorFor(_book.SpineColor).ToColor();
        var muted = new Color(ink, 0.72f);

        DrawTextureRect(_noise, new Rect2(0, 0, _w, _h), tile: true, modulate: background);
        DrawSpineFoldShadow();

        // Thin publisher border rule (double hairline on hardcovers).
        var inset = _w * 0.065f;
        var frame = new Rect2(inset, inset, _w - (2 * inset), _h - (2 * inset));
        DrawRect(frame, new Color(ink, 0.34f), filled: false, width: Math.Max(1.2f, _w * 0.005f));
        if (_book.Format == BookFormat.Hardcover)
        {
            DrawRect(frame.Grow(-_w * 0.018f), new Color(ink, 0.18f), filled: false, width: Math.Max(1f, _w * 0.003f));
        }

        var margin = _w * 0.115f;
        var contentWidth = _w - (2 * margin);
        var y = _h * 0.10f;

        // Title & author header.
        var titleFont = _book.Format == BookFormat.Audiobook ? _fonts.SansBold : _fonts.SerifBold;
        var authorFont = _book.Format == BookFormat.Audiobook ? _fonts.Sans : _fonts.SerifItalic;

        using var title = FitParagraph(_book.Title, titleFont, contentWidth, (int)(_w * 0.072f), (int)(_w * 0.044f), maxLines: 2, language, HorizontalAlignment.Center);
        title.Draw(GetCanvasItem(), new Vector2(margin, y), ink);
        y += title.GetSize().Y + (_h * 0.012f);

        if (!string.IsNullOrWhiteSpace(_book.Authors))
        {
            var authorsText = _book.Authors.Replace("; ", ", ", StringComparison.Ordinal);
            using var author = new TextLine
            {
                Width = contentWidth,
                Alignment = HorizontalAlignment.Center,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            };
            author.AddString(authorsText, authorFont, Math.Max(9, (int)(_w * 0.046f)), language);
            author.Draw(GetCanvasItem(), new Vector2(margin, y), new Color(ink, 0.85f));
            y += author.GetSize().Y + (_h * 0.022f);
        }
        else
        {
            y += _h * 0.018f;
        }

        // Centered divider rule under header.
        var ruleW = _w * 0.24f;
        DrawRect(new Rect2((_w - ruleW) / 2f, y, ruleW, Math.Max(1.2f, _h * 0.003f)), new Color(ink, 0.42f));
        y += _h * 0.036f;

        var isbnDigits = ExtractDigits(_book.Isbn13);
        var hasBarcode = isbnDigits.Length > 0;
        var barcodeW = _w * 0.37f;
        var barcodeH = _h * 0.125f;
        var footerTop = hasBarcode ? _h - (_h * 0.085f) - barcodeH - (_h * 0.025f) : _h - (_h * 0.135f);

        // Summary blurb or tasteful colophon emblem when summary is empty.
        var blurbAvailable = Math.Max(20f, footerTop - y);
        if (!string.IsNullOrWhiteSpace(_book.Summary))
        {
            DrawBlurb(_book.Summary.Trim(), margin, y, contentWidth, blurbAvailable, language, new Color(ink, 0.90f));
        }
        else
        {
            DrawColophon(margin, y, contentWidth, blurbAvailable, language, ink, muted);
        }

        // Format + page-count footer (bottom-left).
        var footerWidth = hasBarcode ? Math.Max(_w * 0.32f, contentWidth - barcodeW - (_w * 0.04f)) : contentWidth;
        var metaText = FooterMetadata();
        if (!string.IsNullOrEmpty(metaText))
        {
            using var meta = new TextParagraph
            {
                Width = footerWidth,
                Alignment = HorizontalAlignment.Left,
                MaxLinesVisible = 2,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            };
            meta.AddString(metaText, _fonts.Sans, Math.Max(8, (int)(_w * 0.034f)), language);
            var metaBottom = _h - (_h * 0.088f);
            meta.Draw(GetCanvasItem(), new Vector2(margin, metaBottom - meta.GetSize().Y), muted);
        }

        // Synthetic EAN-13 barcode box in bottom-right corner when ISBN-13 is present.
        if (hasBarcode)
        {
            var box = new Rect2(_w - margin - barcodeW, _h - (_h * 0.085f) - barcodeH, barcodeW, barcodeH);
            DrawBarcode(box, isbnDigits);
        }
    }

    private void DrawSpineFoldShadow()
    {
        // When looking at the back cover from −X, the spine edge is on the right (u = 1).
        var foldWidth = Math.Max(4, (int)(_w * 0.045f));
        for (var i = 0; i < foldWidth; i++)
        {
            var t = 1f - ((float)i / foldWidth);
            DrawRect(new Rect2(_w - 1 - i, 0, 1, _h), new Color(0, 0, 0, 0.22f * t * t));
        }
    }

    private void DrawBlurb(string summary, float margin, float top, float width, float available, string language, Color ink)
    {
        var maxSize = Math.Max(10, (int)(_w * 0.044f));
        var minSize = Math.Max(8, (int)(_w * 0.030f));
        TextParagraph? chosen = null;
        for (var size = maxSize; size >= minSize; size = Math.Min(size - 1, (int)(size * 0.92f)))
        {
            var candidate = new TextParagraph { Width = width, Alignment = HorizontalAlignment.Left };
            candidate.AddString(summary, _fonts.Serif, size, language);
            if (candidate.GetSize().Y <= available || size == minSize)
            {
                chosen = candidate;
                break;
            }

            candidate.Dispose();
        }

        if (chosen is null)
        {
            return;
        }

        using (chosen)
        {
            if (chosen.GetSize().Y > available)
            {
                var lineHeight = chosen.GetSize().Y / Math.Max(1, chosen.GetLineCount());
                chosen.MaxLinesVisible = Math.Max(1, (int)(available / Math.Max(1f, lineHeight)));
                chosen.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            }

            chosen.Draw(GetCanvasItem(), new Vector2(margin, top), ink);
        }
    }

    private void DrawColophon(float margin, float top, float width, float available, string language, Color ink, Color muted)
    {
        var centerX = _w / 2f;
        var centerY = top + (available * 0.46f);
        var radius = Math.Min(_w * 0.075f, available * 0.16f);
        var stroke = Math.Max(1.2f, _w * 0.0045f);
        var ornament = new Color(ink, 0.45f);

        // Centered publisher diamond & flanking rules.
        var outer = new[]
        {
            new Vector2(centerX, centerY - radius),
            new Vector2(centerX + radius, centerY),
            new Vector2(centerX, centerY + radius),
            new Vector2(centerX - radius, centerY),
        };
        DrawPolyline([outer[0], outer[1], outer[2], outer[3], outer[0]], ornament, stroke, antialiased: true);
        var inner = radius * 0.42f;
        DrawColoredPolygon(
            [
                new Vector2(centerX, centerY - inner),
                new Vector2(centerX + inner, centerY),
                new Vector2(centerX, centerY + inner),
                new Vector2(centerX - inner, centerY),
            ],
            new Color(ink, 0.35f));

        var lineLen = _w * 0.14f;
        var gap = radius + (_w * 0.03f);
        DrawLine(new Vector2(centerX - gap - lineLen, centerY), new Vector2(centerX - gap, centerY), ornament, stroke);
        DrawLine(new Vector2(centerX + gap, centerY), new Vector2(centerX + gap + lineLen, centerY), ornament, stroke);

        if (!string.IsNullOrWhiteSpace(_book.Subtitle))
        {
            using var sub = FitParagraph(_book.Subtitle.Trim(), _fonts.SerifItalic, width * 0.88f, (int)(_w * 0.040f), (int)(_w * 0.030f), maxLines: 3, language, HorizontalAlignment.Center);
            sub.Draw(GetCanvasItem(), new Vector2(margin + (width * 0.06f), centerY + radius + (_h * 0.035f)), muted);
        }
    }

    private void DrawBarcode(Rect2 box, string digits)
    {
        DrawRect(box, BarcodePaper);
        DrawRect(box, new Color(0, 0, 0, 0.25f), filled: false, width: 1f);

        var bits = BuildBarcodeModules(digits);
        var padX = box.Size.X * 0.075f;
        var padTop = box.Size.Y * 0.11f;
        var labelHeight = box.Size.Y * 0.24f;
        var barAreaW = box.Size.X - (2 * padX);
        var shortBarH = box.Size.Y - padTop - labelHeight - (box.Size.Y * 0.08f);
        var guardBarH = shortBarH + (box.Size.Y * 0.09f);
        var moduleW = barAreaW / bits.Length;

        for (var i = 0; i < bits.Length; i++)
        {
            if (bits[i] != '1')
            {
                continue;
            }

            var isGuard = bits.Length == 95 && (i < 3 || (i >= 45 && i < 50) || i >= 92);
            var h = isGuard ? guardBarH : shortBarH;
            var x = box.Position.X + padX + (i * moduleW);
            DrawRect(new Rect2(x, box.Position.Y + padTop, Math.Max(1f, moduleW + 0.15f), h), BarcodeInk);
        }

        var label = FormatIsbnLabel(digits);
        using var text = new TextLine
        {
            Width = box.Size.X - (padX * 0.8f),
            Alignment = HorizontalAlignment.Center,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
        };
        text.AddString(label, _fonts.Sans, Math.Max(7, (int)(box.Size.Y * 0.21f)), string.Empty);
        var textY = box.Position.Y + box.Size.Y - text.GetSize().Y - (box.Size.Y * 0.04f);
        text.Draw(GetCanvasItem(), new Vector2(box.Position.X + (padX * 0.4f), textY), BarcodeInk);
    }

    private string FooterMetadata()
    {
        var format = _book.Format switch
        {
            BookFormat.Hardcover => "Hardcover",
            BookFormat.Paperback => "Paperback",
            BookFormat.MassMarket => "Mass Market",
            BookFormat.Audiobook => "Audiobook",
            _ => string.Empty,
        };
        if (_book.PageCount is > 0 and var pages)
        {
            return string.IsNullOrEmpty(format) ? $"{pages} pp." : $"{format}\n{pages} pp.";
        }

        return format;
    }

    private static string ExtractDigits(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(13);
        foreach (var ch in value)
        {
            if (ch is >= '0' and <= '9')
            {
                sb.Append(ch);
            }
        }

        return sb.ToString();
    }

    private static string BuildBarcodeModules(string digits)
    {
        if (digits.Length == 13)
        {
            var sb = new StringBuilder(95);
            sb.Append("101");
            var parity = EanParity[digits[0] - '0'];
            for (var i = 0; i < 6; i++)
            {
                var lCode = EanLCodes[digits[i + 1] - '0'];
                sb.Append(parity[i] == 'L' ? lCode : InvertReverse(lCode));
            }

            sb.Append("01010");
            for (var i = 0; i < 6; i++)
            {
                sb.Append(Invert(EanLCodes[digits[i + 7] - '0']));
            }

            sb.Append("101");
            return sb.ToString();
        }

        // Deterministic synthetic pattern for non-13-digit ISBNs.
        var fallback = new StringBuilder(67);
        fallback.Append("101");
        for (var i = 0; i < 8; i++)
        {
            var d = digits[i % digits.Length] - '0';
            fallback.Append(EanLCodes[d]);
        }

        fallback.Append("101");
        return fallback.ToString();
    }

    private static string Invert(string bits)
    {
        var chars = new char[bits.Length];
        for (var i = 0; i < bits.Length; i++)
        {
            chars[i] = bits[i] == '0' ? '1' : '0';
        }

        return new string(chars);
    }

    private static string InvertReverse(string bits)
    {
        var chars = new char[bits.Length];
        for (var i = 0; i < bits.Length; i++)
        {
            chars[i] = bits[bits.Length - 1 - i] == '0' ? '1' : '0';
        }

        return new string(chars);
    }

    private static string FormatIsbnLabel(string digits) =>
        digits.Length == 13
            ? $"{digits[0]} {digits[1..7]} {digits[7..13]}"
            : digits;

    private static TextParagraph FitParagraph(string text, Font font, float width, int largest, int smallest, int maxLines, string language, HorizontalAlignment alignment)
    {
        TextParagraph? chosen = null;
        for (var size = largest; size >= smallest; size = Math.Min(size - 1, (int)(size * 0.9f)))
        {
            var candidate = new TextParagraph { Width = width, Alignment = alignment };
            candidate.AddString(text, font, size, language);
            if (candidate.GetLineCount() <= maxLines || size == smallest)
            {
                chosen = candidate;
                break;
            }

            candidate.Dispose();
        }

        chosen ??= new TextParagraph { Width = width, Alignment = alignment };
        chosen.MaxLinesVisible = maxLines;
        chosen.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        return chosen;
    }
}
