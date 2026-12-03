namespace LibraryDisplay.Core.Infrastructure;

/// <summary>
/// All on-disk locations used by the app. The root is overridable so tests and screenshot mode
/// never touch the real library in %LOCALAPPDATA%.
/// </summary>
public sealed class AppPaths
{
    public const string AppFolderName = "LibraryDisplay";

    public AppPaths(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        Root = Path.GetFullPath(root);
    }

    /// <summary>The default location: %LOCALAPPDATA%\LibraryDisplay.</summary>
    public static AppPaths Default() =>
        new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppFolderName));

    public string Root { get; }
    public string Database => Path.Combine(Root, "library.db");
    public string Settings => Path.Combine(Root, "settings.json");
    public string Covers => Path.Combine(Root, "covers");
    public string Spines => Path.Combine(Root, "spines");
    public string Backups => Path.Combine(Root, "backups");
    public string Logs => Path.Combine(Root, "logs");

    /// <summary>Creates every folder that does not exist yet.</summary>
    public void EnsureCreated()
    {
        foreach (var dir in new[] { Root, Covers, Spines, Backups, Logs })
        {
            Directory.CreateDirectory(dir);
        }
    }
}
