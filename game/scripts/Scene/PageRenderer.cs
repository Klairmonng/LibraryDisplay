using Godot;
using LibraryDisplay.Core.Interaction;

namespace LibraryDisplay.Game.Scene;

/// <summary>Paper for printed books and the case insert; e-ink for the e-reader screen.</summary>
public enum PageStyle
{
    Paper,
    EInk,
}

/// <summary>
/// Renders the summary page of an opened book (spec §3.6, senior-engineer T3.4) into a texture, only when a book is
/// opened: title, subtitle, authors, a details line and the summary, all as plain text with the book's language so
/// Cyrillic gets the right glyphs. The texture is dropped when the book closes.
/// </summary>
public sealed class PageRenderer(CanvasBaker baker, FontLibrary fonts, Texture2D paperNoise)
{
    public const float PixelsPerMm = 4.2f;

    public async Task<Texture2D> RenderAsync(SummaryPage page, Vector2 sizeMm, PageStyle style)
    {
        ArgumentNullException.ThrowIfNull(page);
        var size = new Vector2I(Math.Max(64, (int)(sizeMm.X * PixelsPerMm)), Math.Max(96, (int)(sizeMm.Y * PixelsPerMm)));
        var canvas = new PageCanvas();
        canvas.Setup(page, size, style, fonts, paperNoise);
        var images = await baker.RenderAsync([(size, canvas)]);
        using var image = images[0];
        image.Convert(Image.Format.Rgb8);
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }
}

/// <summary>Draws one summary page; sizes scale with the page width so every format reads alike.</summary>
public partial class PageCanvas : Node2D
{
    private SummaryPage _page = null!;
    private PageStyle _style;
    private FontLibrary _fonts = null!;
    private Texture2D _noise = null!;
    private float _w;
    private float _h;

    public void Setup(SummaryPage page, Vector2I pixelSize, PageStyle style, FontLibrary fonts, Texture2D noise)
    {
        _page = page;
        _style = style;
        _fonts = fonts;
        _noise = noise;
        _w = pixelSize.X;
        _h = pixelSize.Y;
    }

    public override void _Draw()
    {
        var paper = _style == PageStyle.EInk ? new Color("#E6E3DA") : new Color("#F3EAD6");
        var ink = _style == PageStyle.EInk ? new Color("#1E1E1E") : new Color("#2B2118");
        var muted = new Color(ink, 0.62f);
        var language = _page.Language ?? string.Empty;
        DrawRect(new Rect2(0, 0, _w, _h), paper);
        if (_style == PageStyle.Paper)
        {
            // Faint fibre and a soft shade along the gutter (left edge, next to the spine).
            DrawTextureRect(_noise, new Rect2(0, 0, _w, _h), tile: true, modulate: new Color(0.55f, 0.48f, 0.36f, 0.1f));
            for (var i = 0; i < 12; i++)
            {
                DrawRect(new Rect2(i * _w * 0.006f, 0, _w * 0.006f, _h), new Color(0.3f, 0.22f, 0.12f, 0.11f * (1 - (i / 12f))));
            }
        }

        var margin = _w * 0.11f;
        var width = _w - (2 * margin);
        var y = _h * 0.08f;

        // Title: largest size (down to a floor) that fits three lines.
        var title = Fit(_page.Title, _fonts.SerifBold, width, (int)(_w * 0.085f), (int)(_w * 0.05f), 3, language, HorizontalAlignment.Left);
        title.Draw(GetCanvasItem(), new Vector2(margin, y), ink);
        y += title.GetSize().Y + (_w * 0.015f);

        if (_page.Subtitle is { } subtitle)
        {
            var sub = Paragraph(subtitle, _fonts.Serif, width, (int)(_w * 0.045f), language, maxLines: 2);
            sub.Draw(GetCanvasItem(), new Vector2(margin, y), muted);
            y += sub.GetSize().Y + (_w * 0.012f);
        }

        var authors = Paragraph(_page.Authors, _fonts.Sans, width, (int)(_w * 0.05f), language, maxLines: 2);
        authors.Draw(GetCanvasItem(), new Vector2(margin, y), ink);
        y += authors.GetSize().Y + (_w * 0.01f);

        var details = Paragraph(_page.Details, _fonts.Sans, width, (int)(_w * 0.036f), language, maxLines: 2);
        details.Draw(GetCanvasItem(), new Vector2(margin, y), muted);
        y += details.GetSize().Y + (_w * 0.04f);

        DrawRect(new Rect2(margin, y, _w * 0.18f, Math.Max(1.5f, _w * 0.004f)), new Color(ink, 0.45f));
        y += _w * 0.05f;

        // Summary: shrink until it fits the rest of the page; past the floor, trim with an ellipsis.
        var bottom = _h - (_h * 0.07f);
        var available = bottom - y;
        var color = _page.HasSummary ? ink : muted;
        TextParagraph summary = null!;
        for (var size = (int)(_w * 0.05f); size >= (int)(_w * 0.032f); size = (int)(size * 0.92f))
        {
            summary = Paragraph(_page.Summary, _fonts.Serif, width, size, language, maxLines: -1);
            if (summary.GetSize().Y <= available)
            {
                break;
            }
        }

        var lineHeight = summary.GetSize().Y / Math.Max(1, summary.GetLineCount());
        if (summary.GetSize().Y > available)
        {
            summary.MaxLinesVisible = Math.Max(1, (int)(available / lineHeight));
            summary.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        }

        summary.Draw(GetCanvasItem(), new Vector2(margin, y), color);
    }

    private static TextParagraph Paragraph(string text, Font font, float width, int size, string language, int maxLines)
    {
        var paragraph = new TextParagraph { Width = width, Alignment = HorizontalAlignment.Left };
        paragraph.AddString(text, font, size, language);
        if (maxLines > 0)
        {
            paragraph.MaxLinesVisible = maxLines;
            paragraph.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        }

        return paragraph;
    }

    private static TextParagraph Fit(string text, Font font, float width, int largest, int smallest, int maxLines, string language, HorizontalAlignment alignment)
    {
        TextParagraph paragraph = null!;
        for (var size = largest; size >= smallest; size = (int)(size * 0.9f))
        {
            paragraph = new TextParagraph { Width = width, Alignment = alignment };
            paragraph.AddString(text, font, size, language);
            if (paragraph.GetLineCount() <= maxLines)
            {
                return paragraph;
            }
        }

        paragraph.MaxLinesVisible = maxLines;
        paragraph.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        return paragraph;
    }
}
