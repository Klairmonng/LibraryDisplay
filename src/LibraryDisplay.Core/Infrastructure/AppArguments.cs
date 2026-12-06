namespace LibraryDisplay.Core.Infrastructure;

public enum AppMode
{
    /// <summary>The always-on 3D library (default).</summary>
    Display,

    /// <summary><c>--manager</c>: the add/edit window (M4).</summary>
    Manager,

    /// <summary><c>--search</c>: compact search fallback (spec §3.8).</summary>
    Search,

    /// <summary><c>--screenshot &lt;scenario&gt; --out &lt;file.png&gt;</c>: render one frame and exit (spec §9).</summary>
    Screenshot,
}

public enum ManagerSection
{
    Add,
    Library,
    Import,
    Genres,
    Settings,
}

/// <summary>Wire/CLI names for <see cref="ManagerSection"/>.</summary>
public static class ManagerSections
{
    public static string WireName(ManagerSection section) => section switch
    {
        ManagerSection.Add => "add",
        ManagerSection.Library => "library",
        ManagerSection.Import => "import",
        ManagerSection.Genres => "genres",
        ManagerSection.Settings => "settings",
        _ => throw new ArgumentOutOfRangeException(nameof(section), section, null),
    };

    public static ManagerSection? Parse(string? value, StringComparison comparison = StringComparison.Ordinal)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Equals("add", comparison))
        {
            return ManagerSection.Add;
        }

        if (trimmed.Equals("library", comparison))
        {
            return ManagerSection.Library;
        }

        if (trimmed.Equals("import", comparison))
        {
            return ManagerSection.Import;
        }

        if (trimmed.Equals("genres", comparison))
        {
            return ManagerSection.Genres;
        }

        if (trimmed.Equals("settings", comparison))
        {
            return ManagerSection.Settings;
        }

        return null;
    }
}

/// <summary>
/// Command-line options (the part after Godot's <c>--</c>). Accepts <c>--name value</c> and <c>--name=value</c>.
/// </summary>
public sealed record AppArguments
{
    public AppMode Mode { get; init; } = AppMode.Display;

    /// <summary>Use (and seed) a sample library instead of the user's own.</summary>
    public bool Demo { get; init; }

    /// <summary>Normal resizable window instead of covering the chosen monitor.</summary>
    public bool Windowed { get; init; }

    /// <summary><c>--wallpaper</c>: embed behind the desktop icons whatever Settings says (for trying it out).</summary>
    public bool Wallpaper { get; init; }

    /// <summary>Screenshot scenario such as "idle", "mood-dusk", "last", "multi", "empty".</summary>
    public string Scenario { get; init; } = "idle";

    public string? OutPath { get; init; }

    /// <summary>Overrides the data folder (tests, screenshots).</summary>
    public string? DataRoot { get; init; }

    /// <summary><c>--section &lt;add|library|genres|settings&gt;</c>: Manager page to open (null = default / keep current).</summary>
    public ManagerSection? ManagerSection { get; init; }

    /// <summary>Options for a Manager started from this process (tray): same sample library / data folder and optional page.</summary>
    public IReadOnlyList<string> ManagerArguments(ManagerSection? section = null)
    {
        var args = new List<string> { "--manager" };
        if (Demo)
        {
            args.Add("--demo");
        }

        if (!string.IsNullOrWhiteSpace(DataRoot))
        {
            args.Add("--data");
            args.Add(DataRoot);
        }

        if (section is { } target)
        {
            args.Add("--section");
            args.Add(ManagerSections.WireName(target));
        }

        return args;
    }

    public static AppArguments Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var result = new AppArguments();
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            if (!arg.StartsWith("--", StringComparison.Ordinal))
            {
                continue;
            }

            var body = arg[2..];
            string name;
            string? value = null;
            var equals = body.IndexOf('=', StringComparison.Ordinal);
            if (equals >= 0)
            {
                name = body[..equals];
                value = body[(equals + 1)..];
            }
            else
            {
                name = body;
                if (i + 1 < args.Count && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    value = args[i + 1];
                }
            }

            var consumedNext = equals < 0 && value is not null;
            switch (name.ToUpperInvariant())
            {
                case "MANAGER":
                    result = result with { Mode = AppMode.Manager };
                    consumedNext = false;
                    break;
                case "SEARCH":
                    result = result with { Mode = AppMode.Search };
                    consumedNext = false;
                    break;
                case "SCREENSHOT":
                    result = result with { Mode = AppMode.Screenshot, Scenario = string.IsNullOrWhiteSpace(value) ? "idle" : value.Trim() };
                    break;
                case "OUT":
                    result = result with { OutPath = value };
                    break;
                case "DATA":
                    result = result with { DataRoot = value };
                    break;
                case "SECTION":
                    result = result with { ManagerSection = ManagerSections.Parse(value, StringComparison.OrdinalIgnoreCase) };
                    break;
                case "DEMO":
                    result = result with { Demo = true };
                    consumedNext = false;
                    break;
                case "WINDOWED":
                    result = result with { Windowed = true };
                    consumedNext = false;
                    break;
                case "WALLPAPER":
                    result = result with { Wallpaper = true };
                    consumedNext = false;
                    break;
                default:
                    consumedNext = false; // unknown options are ignored
                    break;
            }

            if (consumedNext)
            {
                i++;
            }
        }

        return result;
    }
}
