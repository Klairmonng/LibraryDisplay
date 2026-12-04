using Godot;
using LibraryDisplay.Core.Colors;
using LibraryDisplay.Core.Domain;

namespace LibraryDisplay.Game.Scene;

/// <summary>A generated front cover (spec §3.5, no cover image): spine colour, a framed title and the author.</summary>
public partial class CoverCanvas : Node2D
{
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
        var ink = TextContrast.TextColorFor(_book.SpineColor).ToColor();
        DrawTextureRect(_noise, new Rect2(0, 0, _w, _h), tile: true, modulate: _book.SpineColor.ToColor());

        var inset = _w * 0.07f;
        var frame = new Rect2(inset, inset, _w - (2 * inset), _h - (2 * inset));
        DrawRect(frame, new Color(ink, 0.5f), filled: false, width: Math.Max(1.5f, _w * 0.008f));
        DrawRect(frame.Grow(-_w * 0.02f), new Color(ink, 0.25f), filled: false, width: Math.Max(1f, _w * 0.004f));

        // Title: largest size (down to a floor) whose wrapped paragraph fits in four lines and a third of the height.
        var titleWidth = _w * 0.74f;
        TextParagraph title = null!;
        for (var size = (int)(_w * 0.12f); size >= (int)(_w * 0.045f); size = (int)(size * 0.9f))
        {
            title = new TextParagraph { Width = titleWidth, Alignment = HorizontalAlignment.Center };
            title.AddString(_book.Title, _fonts.SerifBold, size, language);
            if (title.GetLineCount() <= 4 && title.GetSize().Y <= _h * 0.36f)
            {
                break;
            }
        }

        title.MaxLinesVisible = 4;
        var titleTop = _h * 0.2f;
        title.Draw(GetCanvasItem(), new Vector2((_w - titleWidth) / 2, titleTop), ink);

        var ruleY = titleTop + Math.Min(title.GetSize().Y, _h * 0.36f) + (_h * 0.05f);
        DrawRect(new Rect2((_w / 2) - (_w * 0.08f), ruleY, _w * 0.16f, Math.Max(1.5f, _h * 0.004f)), new Color(ink, 0.7f));

        if (!string.IsNullOrWhiteSpace(_book.Authors))
        {
            var author = new TextLine { Width = _w * 0.8f, Alignment = HorizontalAlignment.Center, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
            author.AddString(_book.Authors.Replace("; ", ", ", StringComparison.Ordinal), _fonts.Sans, (int)(_w * 0.055f), language);
            author.Draw(GetCanvasItem(), new Vector2(_w * 0.1f, _h * 0.8f), new Color(ink, 0.9f));
        }
    }
}
