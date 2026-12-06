using System.Globalization;
using Godot;
using LibraryDisplay.Core.Colors;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Settings;

namespace LibraryDisplay.Game.Scene;

/// <summary>
/// Draws one spine (spec §3.5): spine colour with a faint weave, title and author auto-fitted along the spine in
/// one of six publisher templates (all Cyrillic-capable), black or white text by contrast. Format details: gilt bands
/// (hardcover), headphone mark (audiobook), device edge with a label strip (e-reader). Text runs top-to-bottom unless
/// the setting flips it.
/// </summary>
public partial class SpineCanvas : Node2D
{
    private static readonly Color DeviceColor = new("#2A2B2F");
    private static readonly Color Cream = new("#EFE6D2");
    private static readonly Color DarkInk = new("#2B2118");
    private static readonly Color Gilt = new("#C9A75C");

    // Format-biased pools across the 6 templates:
    // 0 = classic gilded serif, 1 = bold tracked sans, 2 = vintage library label,
    // 3 = modern publisher block, 4 = literary italic-accent serif, 5 = minimalist sans with vertical bar.
    private static readonly int[] HardcoverStyles = [0, 0, 2, 4, 3, 2];
    private static readonly int[] PaperbackStyles = [1, 3, 5, 4, 2, 1];

    private Book _book = null!;
    private FontLibrary _fonts = null!;
    private Texture2D _noise = null!;
    private SpineTextDirection _direction;
    private float _w;
    private float _h;

    public void Setup(Book book, Vector2I pixelSize, FontLibrary fonts, Texture2D noise, SpineTextDirection direction)
    {
        _book = book;
        _fonts = fonts;
        _noise = noise;
        _direction = direction;
        _w = pixelSize.X;
        _h = pixelSize.Y;
    }

    /// <summary>Deterministic publisher spine template (0..5), biased sensibly by book format.</summary>
    public static int StyleOf(Book book)
    {
        ArgumentNullException.ThrowIfNull(book);
        if (book.Format == BookFormat.Audiobook)
        {
            return 1;
        }

        var hash = SceneUnits.Hash(book.Id);
        return book.Format == BookFormat.Hardcover
            ? HardcoverStyles[(int)(hash % (uint)HardcoverStyles.Length)]
            : PaperbackStyles[(int)(hash % (uint)PaperbackStyles.Length)];
    }

    public override void _Draw()
    {
        var language = _book.Language ?? string.Empty;
        if (_book.Format == BookFormat.Ebook)
        {
            DrawEReaderEdge(language);
            return;
        }

        var background = _book.SpineColor.ToColor();
        var spineInk = TextContrast.TextColorFor(_book.SpineColor).ToColor();
        var darkSpine = spineInk.Luminance > 0.5f;
        var accent = darkSpine ? Gilt : new Color(DarkInk, 0.72f);
        DrawTextureRect(_noise, new Rect2(0, 0, _w, _h), tile: true, modulate: background);
        DrawEdgeShading();

        var style = StyleOf(_book);
        var startPad = _h * 0.065f;
        var endPad = _h * 0.065f;

        if (_book.Format == BookFormat.Hardcover && style is not (3 or 5))
        {
            var bands = style == 0
                ? new[] { 0.042f, 0.058f, 0.942f, 0.958f }
                : new[] { 0.046f, 0.954f };
            foreach (var along in bands)
            {
                DrawAcrossRule(_h * along, Math.Max(2f, _h * 0.004f), accent, 0f);
            }

            startPad = endPad = _h * 0.095f;
        }

        if (_book.Format == BookFormat.Audiobook)
        {
            var mark = Math.Min(_w * 0.55f, _h * 0.085f);
            DrawHeadphones(AlongToY(_h - (_h * 0.05f) - (mark / 2)), mark, spineInk);
            endPad = (_h * 0.05f) + (mark * 1.5f);
        }

        if (style == 3 && _book.Format != BookFormat.Audiobook)
        {
            var bandHeight = _h * 0.13f;
            DrawPublisherBlock(background, spineInk, darkSpine, bandHeight);
            endPad = Math.Max(endPad, bandHeight + (_h * 0.035f));
        }

        var acrossOffset = 0f;
        if (style == 5 && _book.Format != BookFormat.Audiobook)
        {
            var barX = _w * 0.08f;
            var barW = Math.Max(2f, _w * 0.065f);
            var y0 = AlongToY(startPad * 0.7f);
            var y1 = AlongToY(_h - (endPad * 0.7f));
            var barColor = darkSpine ? Gilt.Lerp(spineInk, 0.35f) : new Color(spineInk, 0.32f);
            DrawRect(new Rect2(barX, Math.Min(y0, y1), barW, Math.Abs(y1 - y0)), barColor);
            acrossOffset = _w * 0.065f;
        }

        var (titleFont, authorFont, titleText, acrossShare, authorAlpha) = StyleTypography(style);
        var layout = LayoutText(titleText, titleFont, authorFont, language, startPad, endPad, _w * acrossShare);

        try
        {
            var titleInk = spineInk;
            if (style == 0)
            {
                var ruleColor = _book.Format == BookFormat.Hardcover ? new Color(accent, 0.7f) : new Color(spineInk, 0.55f);
                DrawAcrossRule(startPad * 0.72f, Math.Max(1.5f, _h * 0.0028f), ruleColor, _w * 0.16f);
                DrawAcrossRule(_h - (endPad * 0.72f), Math.Max(1.5f, _h * 0.0028f), ruleColor, _w * 0.16f);
                if (layout.Title is not null && layout.Author is not null)
                {
                    var mid = (layout.TitleStart + layout.TitleLength + layout.AuthorStart) / 2f;
                    DrawDiamond(AlongToY(mid), Math.Min(_w * 0.22f, _h * 0.012f), accent);
                }
            }
            else if (style == 1 && _book.Format != BookFormat.Audiobook)
            {
                DrawAcrossRule(startPad * 0.65f, Math.Max(1.5f, _h * 0.003f), new Color(spineInk, 0.45f), _w * 0.14f);
            }
            else if (style == 2 && layout.Title is not null)
            {
                // Pasted cream/dark vintage library label with double border behind the title only.
                var panel = darkSpine ? Cream : DarkInk;
                titleInk = darkSpine ? DarkInk : Cream;
                var pad = layout.TitleFontSize * 0.58f;
                var a = AlongToY(layout.TitleStart - pad);
                var b = AlongToY(layout.TitleStart + layout.TitleLength + pad);
                var top = Math.Min(a, b);
                var label = new Rect2(_w * 0.09f, top, _w * 0.82f, Math.Abs(b - a));
                DrawRect(label, panel);
                var outerStroke = Math.Max(1f, _w * 0.022f);
                var innerInset = Math.Max(2f, _w * 0.045f);
                DrawRect(label.Grow(-outerStroke * 0.5f), new Color(titleInk, 0.48f), filled: false, width: outerStroke);
                DrawRect(label.Grow(-innerInset), new Color(titleInk, 0.26f), filled: false, width: Math.Max(1f, _w * 0.014f));
            }
            else if (style == 4)
            {
                var hairline = new Color(spineInk, 0.45f);
                DrawAcrossRule(startPad * 0.68f, Math.Max(1f, _h * 0.002f), hairline, _w * 0.30f);
                DrawAcrossRule(_h - (endPad * 0.68f), Math.Max(1f, _h * 0.002f), hairline, _w * 0.30f);
                if (layout.Title is not null && layout.Author is not null)
                {
                    var mid = (layout.TitleStart + layout.TitleLength + layout.AuthorStart) / 2f;
                    DrawAcrossRule(mid, Math.Max(1.2f, _h * 0.0022f), new Color(spineInk, 0.55f), _w * 0.22f);
                }
            }

            DrawLayout(layout, titleInk, new Color(spineInk, authorAlpha), acrossOffset);
        }
        finally
        {
            layout.Dispose();
        }
    }

    private (Font TitleFont, Font AuthorFont, string TitleText, float AcrossShare, float AuthorAlpha) StyleTypography(int style)
    {
        if (_book.Format == BookFormat.Audiobook)
        {
            return (_fonts.SansBold, _fonts.Sans, _book.Title, 0.78f, 0.88f);
        }

        return style switch
        {
            0 => (_fonts.SerifBold, _fonts.Serif, _book.Title, 0.78f, 0.90f),
            1 => (_fonts.SansTracked, _fonts.Sans, _book.Title.ToUpper(CultureInfo.InvariantCulture), 0.74f, 0.78f),
            2 => (_fonts.SerifBold, _fonts.SerifItalic, _book.Title, 0.64f, 0.90f),
            3 => (_fonts.SansExtraBold, _fonts.Sans, _book.Title, 0.76f, 0.85f),
            4 => (_fonts.SerifBold, _fonts.SerifItalic, _book.Title, 0.78f, 0.88f),
            _ => (_fonts.SansCondensed, _fonts.Sans, _book.Title, 0.68f, 0.82f),
        };
    }

    private void DrawPublisherBlock(Color background, Color ink, bool darkSpine, float bandHeight)
    {
        var y0 = AlongToY(_h - bandHeight);
        var y1 = AlongToY(_h);
        var top = Math.Min(y0, y1);
        var blockColor = darkSpine ? background.Lightened(0.16f) : background.Darkened(0.20f);
        DrawRect(new Rect2(0, top, _w, Math.Abs(y1 - y0)), blockColor);
        DrawAcrossRule(_h - bandHeight, Math.Max(1.5f, _h * 0.003f), new Color(ink, 0.55f), 0f);

        var centerY = AlongToY(_h - (bandHeight * 0.5f));
        var markSize = Math.Min(_w * 0.22f, bandHeight * 0.24f);
        var markColor = new Color(ink, 0.72f);
        DrawDiamond(centerY, markSize, markColor);
        var tickY = Math.Max(1f, _h * 0.002f);
        DrawRect(new Rect2(_w * 0.18f, centerY - (tickY / 2), _w * 0.16f, tickY), new Color(ink, 0.45f));
        DrawRect(new Rect2(_w * 0.66f, centerY - (tickY / 2), _w * 0.16f, tickY), new Color(ink, 0.45f));
    }

    private void DrawDiamond(float centerY, float radius, Color color)
    {
        var cx = _w / 2f;
        var points = new[]
        {
            new Vector2(cx, centerY - radius),
            new Vector2(cx + radius, centerY),
            new Vector2(cx, centerY + radius),
            new Vector2(cx - radius, centerY),
        };
        DrawColoredPolygon(points, color);
    }

    private sealed record TextLayout(TextLine? Title, float TitleStart, float TitleLength, int TitleFontSize, TextLine? Author, float AuthorStart) : IDisposable
    {
        public void Dispose()
        {
            Title?.Dispose();
            Author?.Dispose();
        }
    }

    /// <summary>
    /// Fits title (start of the spine) and first author (end of the spine) along the strip. The title wins: it
    /// shrinks only to 85 % to keep the author, then stands alone (centred) shrinking to 55 %, and only then is
    /// ellipsised.
    /// </summary>
    private TextLayout LayoutText(string titleText, Font titleFont, Font authorFont, string language, float startPad, float endPad, float acrossMax)
    {
        var available = _h - startPad - endPad;
        var maxSize = (int)Math.Min(110, _h * 0.08f);
        var baseSize = FitAcross(titleFont, acrossMax, maxSize);
        var author = FirstAuthor(_book.Authors);

        if (!string.IsNullOrEmpty(author))
        {
            for (var size = baseSize; size >= Math.Max(7, (int)(baseSize * 0.85f)); size = Smaller(size))
            {
                var title = Line(titleText, titleFont, size, language);
                var titleLength = title.GetSize().X;
                var authorSize = Math.Max(7, (int)Math.Round(size * 0.72f));
                var authorLine = Line(author, authorFont, authorSize, language);
                var authorLength = authorLine.GetSize().X;
                if (titleLength + (size * 1.2f) + authorLength <= available)
                {
                    return new TextLayout(title, startPad, titleLength, size, authorLine, _h - endPad - authorLength);
                }

                title.Dispose();
                authorLine.Dispose();
            }
        }

        var minAlone = Math.Max(7, (int)(baseSize * 0.55f));
        for (var size = baseSize; size >= minAlone; size = Smaller(size))
        {
            var title = Line(titleText, titleFont, size, language);
            var titleLength = title.GetSize().X;
            if (titleLength <= available)
            {
                return new TextLayout(title, startPad + ((available - titleLength) / 2), titleLength, size, null, 0);
            }

            title.Dispose();
        }

        var fallback = Line(titleText, titleFont, minAlone, language);
        fallback.Width = available;
        fallback.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        var length = Math.Min(fallback.GetSize().X, available);
        return new TextLayout(fallback, startPad + ((available - length) / 2), length, minAlone, null, 0);
    }

    private static int Smaller(int size) => Math.Min(size - 1, (int)(size * 0.94f));

    private void DrawLayout(TextLayout layout, Color titleInk, Color authorInk, float acrossOffset)
    {
        // A soft halo in the opposite tone keeps letters crisp over the weave and the edge shading.
        var titleHalo = titleInk.Luminance > 0.5f ? new Color(0, 0, 0, 0.35f) : new Color(1, 1, 1, 0.22f);
        var authorHalo = authorInk.Luminance > 0.5f ? new Color(0, 0, 0, 0.32f) : new Color(1, 1, 1, 0.20f);
        BeginStrip(acrossOffset);
        if (layout.Title is { } title)
        {
            var at = new Vector2(layout.TitleStart, -title.GetSize().Y / 2);
            title.DrawOutline(GetCanvasItem(), at, Math.Max(2, layout.TitleFontSize / 9), titleHalo);
            title.Draw(GetCanvasItem(), at, titleInk);
        }

        if (layout.Author is { } author)
        {
            var at = new Vector2(layout.AuthorStart, -author.GetSize().Y / 2);
            author.DrawOutline(GetCanvasItem(), at, Math.Max(2, layout.TitleFontSize / 12), authorHalo);
            author.Draw(GetCanvasItem(), at, authorInk);
        }

        EndStrip();
    }

    private void DrawEReaderEdge(string language)
    {
        DrawRect(new Rect2(0, 0, _w, _h), DeviceColor);

        // Soft highlight along the middle of the edge (rounded device edge).
        for (var i = 0; i < (int)(_w / 2); i++)
        {
            var t = 1f - (i / (_w / 2));
            var alpha = 0.10f * t * t;
            DrawRect(new Rect2((_w / 2) - i - 1, 0, 1, _h), new Color(1, 1, 1, alpha));
            DrawRect(new Rect2((_w / 2) + i, 0, 1, _h), new Color(1, 1, 1, alpha));
        }

        // Label strip in the book's colour with the title.
        var labelColor = _book.SpineColor.ToColor();
        var ink = TextContrast.TextColorFor(_book.SpineColor).ToColor();
        var start = _h * 0.2f;
        var end = _h * 0.8f;
        var a = AlongToY(start);
        var b = AlongToY(end);
        DrawRect(new Rect2(_w * 0.12f, Math.Min(a, b), _w * 0.76f, Math.Abs(b - a)), labelColor);

        var size = FitAcross(_fonts.SansBold, _w * 0.76f * 0.8f, (int)(_h * 0.06f));
        using var title = Line(_book.Title, _fonts.SansBold, size, language);
        var available = (end - start) * 0.9f;
        if (title.GetSize().X > available)
        {
            title.Width = available;
            title.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        }

        var length = Math.Min(title.GetSize().X, available);
        BeginStrip();
        title.Draw(GetCanvasItem(), new Vector2(start + (((end - start) - length) / 2), -title.GetSize().Y / 2), ink);
        EndStrip();

        // Power button near the bottom.
        DrawRect(new Rect2(_w * 0.3f, _h * 0.93f, _w * 0.4f, Math.Max(2f, _h * 0.02f)), new Color("#4A4B50"));
    }

    private void DrawHeadphones(float centerY, float size, Color ink)
    {
        var center = new Vector2(_w / 2, centerY);
        var radius = size * 0.36f;
        var stroke = Math.Max(1.5f, size * 0.09f);
        DrawArc(center, radius, Mathf.Pi, Mathf.Tau, 24, ink, stroke, antialiased: true);
        var cup = new Vector2(size * 0.2f, size * 0.36f);
        DrawRect(new Rect2(center + new Vector2(-radius - (cup.X / 2), -cup.Y * 0.15f), cup), ink);
        DrawRect(new Rect2(center + new Vector2(radius - (cup.X / 2), -cup.Y * 0.15f), cup), ink);
    }

    private void DrawEdgeShading()
    {
        var steps = Math.Max(2, (int)(_w * 0.14f));
        for (var i = 0; i < steps; i++)
        {
            var t = 1f - ((float)i / steps);
            var shade = new Color(0, 0, 0, 0.24f * t * t);
            DrawRect(new Rect2(i, 0, 1, _h), shade);
            DrawRect(new Rect2(_w - 1 - i, 0, 1, _h), shade);
        }
    }

    /// <summary>A line across the spine at a distance along it (measured from where the text starts).</summary>
    private void DrawAcrossRule(float along, float thickness, Color color, float inset)
    {
        var y = AlongToY(along);
        DrawRect(new Rect2(inset, y - (thickness / 2), _w - (2 * inset), thickness), color);
    }

    private float AlongToY(float along) => _direction == SpineTextDirection.BottomToTop ? _h - along : along;

    /// <summary>Switches to strip coordinates: x along the spine from the text start, y across with 0 at the centre.</summary>
    private void BeginStrip(float acrossOffset = 0f)
    {
        if (_direction == SpineTextDirection.BottomToTop)
        {
            DrawSetTransform(new Vector2((_w / 2) + acrossOffset, _h), -Mathf.Pi / 2);
        }
        else
        {
            DrawSetTransform(new Vector2((_w / 2) + acrossOffset, 0), Mathf.Pi / 2);
        }
    }

    private void EndStrip() => DrawSetTransform(Vector2.Zero);

    private static int FitAcross(Font font, float across, int maxSize)
    {
        var ratio = font.GetHeight(100) / 100f;
        var size = (int)(across / Math.Max(0.5f, ratio));
        return Math.Clamp(size, 7, Math.Max(7, maxSize));
    }

    private static TextLine Line(string text, Font font, int size, string language)
    {
        var line = new TextLine();
        line.AddString(text, font, size, language);
        return line;
    }

    private static string FirstAuthor(string authors)
    {
        if (string.IsNullOrWhiteSpace(authors))
        {
            return string.Empty;
        }

        var separator = authors.IndexOf(';', StringComparison.Ordinal);
        return (separator >= 0 ? authors[..separator] : authors).Trim();
    }
}
