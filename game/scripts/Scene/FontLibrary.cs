using Godot;

namespace LibraryDisplay.Game.Scene;

/// <summary>
/// Fonts with full Cyrillic: bundled Sofia Sans / PT Serif (SIL OFL, spec §3.5) from <c>res://assets/fonts/</c>;
/// if a file is missing, Windows fonts with Cyrillic coverage stand in (Segoe UI, Georgia).
/// </summary>
public sealed class FontLibrary
{
    private const string FontDir = "res://assets/fonts/";

    public FontLibrary()
    {
        SansBold = Load("SofiaSans-Bold.ttf", ["Sofia Sans", "Segoe UI", "Arial"], 700);
        Sans = Load("SofiaSans-Regular.ttf", ["Sofia Sans", "Segoe UI", "Arial"], 400);
        SerifBold = Load("PTSerif-Bold.ttf", ["PT Serif", "Georgia", "Cambria", "Times New Roman"], 700);
        Serif = Load("PTSerif-Regular.ttf", ["PT Serif", "Georgia", "Cambria", "Times New Roman"], 400);
    }

    public Font SansBold { get; }
    public Font Sans { get; }
    public Font SerifBold { get; }
    public Font Serif { get; }

    /// <summary>True when the bundled fonts were found (otherwise system fallbacks are in use).</summary>
    public bool Bundled { get; private set; }

    private Font Load(string bundledFile, string[] systemNames, int weight)
    {
        var path = FontDir + bundledFile;
        if (ResourceLoader.Exists(path) && ResourceLoader.Load<FontFile>(path) is { } file)
        {
            Bundled = true;
            file.GenerateMipmaps = true;
            return file;
        }

        return new SystemFont
        {
            FontNames = systemNames,
            FontWeight = weight,
            AllowSystemFallback = true,
            Antialiasing = TextServer.FontAntialiasing.Gray,
            GenerateMipmaps = true,
            Hinting = TextServer.Hinting.Light,
        };
    }
}
