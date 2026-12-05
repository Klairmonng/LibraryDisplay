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

    /// <summary><c>--spike=…</c>: M0 spike harness (temporary).</summary>
    Spike,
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

    public string? Spike { get; init; }

    /// <summary>Options for a Manager started from this process (tray): same sample library / data folder.</summary>
    public IReadOnlyList<string> ManagerArguments()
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
                case "SPIKE":
                    result = result with { Mode = AppMode.Spike, Spike = value ?? "window" };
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
                    consumedNext = false; // unknown options are ignored (e.g. spike-only --seconds)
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
