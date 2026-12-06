using Godot;

namespace LibraryDisplay.Game.Scene;

/// <summary>
/// Fonts with full Cyrillic: bundled Sofia Sans / PT Serif (SIL OFL, spec §3.5) from <c>res://assets/fonts/</c>;
/// if a file is missing, Windows fonts with Cyrillic coverage stand in (Segoe UI, Georgia).
/// </summary>
public sealed class FontLibrary : IDisposable
{
    private const string FontDir = "res://assets/fonts/";

    private readonly List<Font> _owned = [];

    public FontLibrary()
    {
        SansBold = Load("SofiaSans-Bold.ttf", ["Sofia Sans", "Segoe UI", "Arial"], 700);
        Sans = Load("SofiaSans-Regular.ttf", ["Sofia Sans", "Segoe UI", "Arial"], 400);
        SerifBold = Load("PTSerif-Bold.ttf", ["PT Serif", "Georgia", "Cambria", "Times New Roman"], 700);
        Serif = Load("PTSerif-Regular.ttf", ["PT Serif", "Georgia", "Cambria", "Times New Roman"], 400);

        SerifItalic = Track(new FontVariation
        {
            BaseFont = Serif,
            VariationTransform = new Transform2D(new Vector2(1f, 0f), new Vector2(0.22f, 1f), Vector2.Zero),
        });
        SansCondensed = Track(new FontVariation
        {
            BaseFont = SansBold,
            VariationTransform = new Transform2D(new Vector2(0.88f, 0f), new Vector2(0f, 1f), Vector2.Zero),
            SpacingGlyph = -1,
        });
        SansTracked = Track(new FontVariation
        {
            BaseFont = SansBold,
            SpacingGlyph = 2,
        });
        SerifTracked = Track(new FontVariation
        {
            BaseFont = SerifBold,
            SpacingGlyph = 2,
        });
        SansExtraBold = Track(new FontVariation
        {
            BaseFont = SansBold,
            VariationEmbolden = 0.35f,
        });
    }

    public Font SansBold { get; }
    public Font Sans { get; }
    public Font SerifBold { get; }
    public Font Serif { get; }
    public FontVariation SerifItalic { get; }
    public FontVariation SansCondensed { get; }
    public FontVariation SansTracked { get; }
    public FontVariation SerifTracked { get; }
    public FontVariation SansExtraBold { get; }

    /// <summary>True when the bundled fonts were found (otherwise system fallbacks are in use).</summary>
    public bool Bundled { get; private set; }

    public void Dispose()
    {
        foreach (var font in _owned)
        {
            font.Dispose();
        }

        _owned.Clear();
    }

    private T Track<T>(T font)
        where T : Font
    {
        _owned.Add(font);
        return font;
    }

    private Font Load(string bundledFile, string[] systemNames, int weight)
    {
        var path = FontDir + bundledFile;
        if (ResourceLoader.Exists(path) && ResourceLoader.Load<FontFile>(path) is { } file)
        {
            Bundled = true;
            file.GenerateMipmaps = true;
            return file;
        }

        return Track(new SystemFont
        {
            FontNames = systemNames,
            FontWeight = weight,
            AllowSystemFallback = true,
            Antialiasing = TextServer.FontAntialiasing.Gray,
            GenerateMipmaps = true,
            Hinting = TextServer.Hinting.Light,
        });
    }
}
