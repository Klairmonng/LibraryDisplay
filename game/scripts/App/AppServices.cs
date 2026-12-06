using LibraryDisplay.Core.Demo;
using LibraryDisplay.Core.Infrastructure;
using LibraryDisplay.Core.Layout;
using LibraryDisplay.Core.Settings;
using LibraryDisplay.Core.Storage;
using Microsoft.Extensions.Logging;

namespace LibraryDisplay.Game.App;

/// <summary>
/// DI-lite service locator for the Display process (architect §1). The only static mutable state in the Godot layer.
/// Filled once by <see cref="Bootstrap"/>; read-only afterwards except <see cref="Settings"/>.
/// </summary>
public static class AppServices
{
    private static ILoggerFactory? _logging;

    public static AppArguments Arguments { get; private set; } = new();
    public static AppPaths Paths { get; private set; } = null!;
    public static LibraryDatabase Database { get; private set; } = null!;

    /// <summary>Null in screenshot mode (settings come from the scenario and are never written).</summary>
    public static SettingsStore? SettingsStore { get; private set; }

    public static AppSettings Settings { get; set; } = AppSettings.Default;
    public static BookcaseUnitSpec UnitSpec => BookcaseUnitSpec.Default;

    /// <summary>
    /// True while the Display is (or is about to be) embedded as the wallpaper: see-through then draws the Windows
    /// wallpaper instead of making the window transparent (spec §3.9).
    /// </summary>
    public static bool WallpaperMode { get; set; }

    /// <summary>True when the library shown is the sample library (demo or screenshot mode).</summary>
    public static bool IsDemo { get; private set; }

    public static ILoggerFactory Logging => _logging ?? throw new InvalidOperationException("Logging not started.");

    public static ILogger<T> Logger<T>() => new Logger<T>(Logging);

    /// <summary>Starts the file log as early as possible so later failures are recorded.</summary>
    public static void StartLogging(AppArguments arguments)
    {
        Arguments = arguments;
        Paths = new AppPaths(ResolveRoot(arguments));
        Paths.EnsureCreated();
        var prefix = arguments.Mode switch
        {
            AppMode.Screenshot => "screenshot",
            AppMode.Manager => "manager",
            _ => "display",
        };
        _logging = new SinkLoggerFactory(new FileLogSink(Paths.Logs, prefix, echoToConsole: Godot.OS.IsDebugBuild() || arguments.Mode == AppMode.Screenshot));
    }

    /// <summary>Opens settings and the library (migrating and backing up), seeding the sample library in demo modes.</summary>
    public static void OpenLibrary(Func<AppSettings, AppSettings>? adjustSettings = null)
    {
        var log = Logger<Bootstrap>();
        IsDemo = Arguments.Demo || Arguments.Mode == AppMode.Screenshot;
        if (Arguments.Mode == AppMode.Screenshot)
        {
            Settings = AppSettings.Default;
        }
        else
        {
            SettingsStore = new SettingsStore(Paths.Settings, new DpapiSecretProtector(), Logger<SettingsStore>());
            Settings = SettingsStore.Load();
        }

        if (adjustSettings is not null)
        {
            Settings = adjustSettings(Settings);
        }

        Database = LibraryDatabase.Open(Paths.Database, Logger<LibraryDatabase>());
        log.LogInformation("Library opened at {Path} (schema {Version})", Paths.Database, Database.SchemaVersion);

        if (IsDemo && ScreenshotLibraryKind(Arguments) != "empty")
        {
            var extra = ScreenshotLibraryKind(Arguments) == "multi" ? 20 : 0;
            var seeded = DemoLibrary.SeedIfEmpty(Database, extraFantasyCopies: extra);
            if (seeded > 0)
            {
                log.LogInformation("Seeded the sample library with {Count} books", seeded);
            }
        }

        if (Arguments.Mode == AppMode.Display && !IsDemo)
        {
            var backup = new BackupService(Paths.Backups, logger: Logger<BackupService>()).BackupIfChanged(Database);
            if (backup is not null)
            {
                log.LogInformation("Backup written: {File}", Path.GetFileName(backup));
            }
        }
    }

    public static void Shutdown()
    {
        _logging?.Dispose();
        _logging = null;
    }

    /// <summary>Which seeded library a screenshot scenario needs: "demo", "multi" (Fantasy over several units) or "empty".</summary>
    public static string ScreenshotLibraryKind(AppArguments arguments) => arguments.Scenario switch
    {
        "multi" => "multi",
        "empty" => "empty",
        "drag" or "drag-hold" => "drag", // writes a manual order: kept apart from the other scenarios' library
        "manager-save" => "manager", // really saves a book
        _ => "demo",
    };

    private static string ResolveRoot(AppArguments arguments)
    {
        if (!string.IsNullOrWhiteSpace(arguments.DataRoot))
        {
            return arguments.DataRoot;
        }

        if (arguments.Mode == AppMode.Screenshot)
        {
            // One folder per seeded library kind: the spine cache is reused across scenario runs.
            return Path.Combine(Path.GetTempPath(), "LibraryDisplay-screenshots", ScreenshotLibraryKind(arguments));
        }

        if (arguments.Demo)
        {
            return Path.Combine(
                System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
                AppPaths.AppFolderName + "-Demo");
        }

        return AppPaths.Default().Root;
    }
}
