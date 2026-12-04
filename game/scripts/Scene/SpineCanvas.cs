using Godot;
using LibraryDisplay.Core.Colors;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Settings;

namespace LibraryDisplay.Game.Scene;

/// <summary>
/// Draws one spine (spec §3.5): spine colour with a faint weave, title and author auto-fitted along the spine,
/// black or white text by contrast. Format details: gilt bands (hardcover), headphone mark (audiobook),
/// device edge with a label strip (e-reader). Text runs top-to-bottom unless the setting flips it.
/// </summary>
public partial class SpineCanvas : Node2D
{
    private static readonly Color DeviceColor = new("#2A2B2F");
    private static readonly Color Cream = new("#EFE6D2");
    private static readonly Color DarkInk = new("#2B2118");
    private static readonly Color Gilt = new("#C9A75C");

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

    /// <summary>Spine look variant for paper books: 0 sans, 1 serif with rules, 2 paper label.</summary>
    public static int StyleOf(Book book) => (int)(SceneUnits.Hash(book.Id) % 3);

    public override void _Draw()
    {
        var language = _book.Language ?? string.Empty;
        if (_book.Format == BookFormat.Ebook)
        {
            DrawEReaderEdge(language);
            return;
        }

        var background = _book.SpineColor.ToColor();
        var ink = TextContrast.TextColorFor(_book.SpineColor).ToColor();
        var darkSpine = ink.Luminance > 0.5f;
        DrawTextureRect(_noise, new Rect2(0, 0, _w, _h), tile: true, modulate: background);
        DrawEdgeShading();

        var startPad = _h * 0.06f;
        var endPad = _h * 0.06f;
        if (_book.Format == BookFormat.Hardcover)
        {
            var band = darkSpine ? Gilt : new Color(DarkInk, 0.75f);
            foreach (var along in new[] { 0.045f, 0.062f, 0.938f, 0.955f })
            {
                DrawAcrossRule(_h * along, Math.Max(2f, _h * 0.004f), band, 0f);
            }

            startPad = endPad = _h * 0.1f;
        }

        if (_book.Format == BookFormat.Audiobook)
        {
            var mark = Math.Min(_w * 0.55f, _h * 0.085f);
            DrawHeadphones(AlongToY(_h - (_h * 0.05f) - (mark / 2)), mark, ink);
            endPad = (_h * 0.05f) + (mark * 1.5f);
        }

        var style = _book.Format == BookFormat.Audiobook ? 0 : StyleOf(_book);
        var titleFont = style == 0 ? _fonts.SansBold : _fonts.SerifBold;
        var authorFont = style == 0 ? _fonts.Sans : _fonts.Serif;

        if (style == 1)
        {
            var rule = new Color(ink, 0.55f);
            DrawAcrossRule(startPad * 0.7f, Math.Max(1.5f, _h * 0.0025f), rule, _w * 0.18f);
            DrawAcrossRule(_h - (endPad * 0.7f), Math.Max(1.5f, _h * 0.0025f), rule, _w * 0.18f);
        }

        // Spec §12.5: the title uses most of the spine's thickness (less inside a paper label).
        var layout = LayoutText(titleFont, authorFont, language, startPad, endPad, _w * (style == 2 ? 0.66f : 0.8f));
        if (style == 2 && layout.Title is not null)
        {
            // Paper label behind the title, like a pasted spine label.
            var panel = darkSpine ? Cream : DarkInk;
            ink = darkSpine ? DarkInk : Cream;
            var pad = layout.TitleFontSize * 0.6f;
            var a = AlongToY(layout.TitleStart - pad);
            var b = AlongToY(layout.TitleStart + layout.TitleLength + pad);
            var top = Math.Min(a, b);
            var label = new Rect2(_w * 0.1f, top, _w * 0.8f, Math.Abs(b - a));
            DrawRect(label, panel);
            DrawRect(label.Grow(-Math.Max(1f, _w * 0.04f)), new Color(ink, 0.35f), filled: false, width: Math.Max(1f, _w * 0.02f));
        }

        DrawLayout(layout, ink);
    }

    private sealed record TextLayout(TextLine? Title, float TitleStart, float TitleLength, int TitleFontSize, TextLine? Author, float AuthorStart);

    /// <summary>
    /// Fits title (start of the spine) and first author (end of the spine) along the strip. The title wins: it
    /// shrinks only to 85 % to keep the author, then stands alone (centred) shrinking to 55 %, and only then is
    /// ellipsised.
    /// </summary>
    private TextLayout LayoutText(Font titleFont, Font authorFont, string language, float startPad, float endPad, float acrossMax)
    {
        var available = _h - startPad - endPad;
        var maxSize = (int)Math.Min(110, _h * 0.08f);
        var baseSize = FitAcross(titleFont, acrossMax, maxSize);
        var author = FirstAuthor(_book.Authors);

        if (!string.IsNullOrEmpty(author))
        {
            for (var size = baseSize; size >= Math.Max(7, (int)(baseSize * 0.85f)); size = Smaller(size))
            {
                var title = Line(_book.Title, titleFont, size, language);
                var titleLength = title.GetSize().X;
                var authorSize = Math.Max(7, (int)Math.Round(size * 0.72f));
                var authorLine = Line(author, authorFont, authorSize, language);
                var authorLength = authorLine.GetSize().X;
                if (titleLength + (size * 1.2f) + authorLength <= available)
                {
                    return new TextLayout(title, startPad, titleLength, size, authorLine, _h - endPad - authorLength);
                }
            }
        }

        var minAlone = Math.Max(7, (int)(baseSize * 0.55f));
        for (var size = baseSize; size >= minAlone; size = Smaller(size))
        {
            var title = Line(_book.Title, titleFont, size, language);
            var titleLength = title.GetSize().X;
            if (titleLength <= available)
            {
                return new TextLayout(title, startPad + ((available - titleLength) / 2), titleLength, size, null, 0);
            }
        }

        var fallback = Line(_book.Title, titleFont, minAlone, language);
        fallback.Width = available;
        fallback.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        var length = Math.Min(fallback.GetSize().X, available);
        return new TextLayout(fallback, startPad + ((available - length) / 2), length, minAlone, null, 0);
    }

    private static int Smaller(int size) => Math.Min(size - 1, (int)(size * 0.94f));

    private void DrawLayout(TextLayout layout, Color ink)
    {
        // A soft halo in the opposite tone keeps letters crisp over the weave and the edge shading.
        var halo = ink.Luminance > 0.5f ? new Color(0, 0, 0, 0.35f) : new Color(1, 1, 1, 0.22f);
        BeginStrip();
        if (layout.Title is { } title)
        {
            var at = new Vector2(layout.TitleStart, -title.GetSize().Y / 2);
            title.DrawOutline(GetCanvasItem(), at, Math.Max(2, layout.TitleFontSize / 9), halo);
            title.Draw(GetCanvasItem(), at, ink);
        }

        if (layout.Author is { } author)
        {
            var at = new Vector2(layout.AuthorStart, -author.GetSize().Y / 2);
            author.DrawOutline(GetCanvasItem(), at, Math.Max(2, layout.TitleFontSize / 12), halo);
            author.Draw(GetCanvasItem(), at, new Color(ink, 0.9f));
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
        var title = Line(_book.Title, _fonts.SansBold, size, language);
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
    private void BeginStrip()
    {
        if (_direction == SpineTextDirection.BottomToTop)
        {
            DrawSetTransform(new Vector2(_w / 2, _h), -Mathf.Pi / 2);
        }
        else
        {
            DrawSetTransform(new Vector2(_w / 2, 0), Mathf.Pi / 2);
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
