using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Layout;

namespace LibraryDisplay.Core.Settings;

/// <summary>Wallpaper (embedded behind desktop icons) or a normal borderless window (spec §6.1).</summary>
public enum DisplayMode
{
    Wallpaper,
    Window,
}

public enum BackgroundStyle
{
    Solid,
    SeeThrough,
}

/// <summary>Direction of the title/author text along the spine (spec §3.5).</summary>
public enum SpineTextDirection
{
    TopToBottom,
    BottomToTop,
}

/// <summary>Background style of one mood; opacity is a percentage used only for see-through.</summary>
public sealed record BackgroundSetting(BackgroundStyle Style, int OpacityPercent)
{
    public const int MinOpacity = 10;
    public const int MaxOpacity = 90;
    public const int DefaultOpacity = 60;

    public static BackgroundSetting Default { get; } = new(BackgroundStyle.Solid, DefaultOpacity);

    public BackgroundSetting Normalized() => this with { OpacityPercent = Math.Clamp(OpacityPercent, MinOpacity, MaxOpacity) };
}

/// <summary>Contents of settings.json (spec §5). Immutable; change with <c>with</c> and save via <see cref="SettingsStore"/>.</summary>
public sealed record AppSettings
{
    public const int CurrentVersion = 1;
    public const string DefaultSearchHotkey = "Ctrl+Alt+F";
    public const int DefaultMaxFps = 60;
    public const int MinFps = 15;
    public const int MaxFps = 240;

    public static Rgb DefaultCustomColor { get; } = Rgb.ParseHex("#335577");

    public int Version { get; init; } = CurrentVersion;

    /// <summary>Monitor device name such as <c>\\.\DISPLAY2</c>; null = first non-primary monitor.</summary>
    public string? MonitorDevice { get; init; }

    /// <summary>Fallback when the device name is not found (0-based index in the OS monitor list).</summary>
    public int? MonitorIndex { get; init; }

    public DisplayMode Mode { get; init; } = DisplayMode.Wallpaper;
    public MoodId Mood { get; init; } = Moods.DefaultId;
    public Rgb CustomColor { get; init; } = DefaultCustomColor;

    /// <summary>Per-mood background style; moods without an entry use <see cref="BackgroundSetting.Default"/>.</summary>
    public IReadOnlyDictionary<MoodId, BackgroundSetting> Backgrounds { get; init; } =
        new Dictionary<MoodId, BackgroundSetting>();

    public SpineTextDirection SpineTextDirection { get; init; } = SpineTextDirection.TopToBottom;
    public string SearchHotkey { get; init; } = DefaultSearchHotkey;
    public bool StartWithWindows { get; init; }
    public bool PauseOnBattery { get; init; }
    public int MaxFpsWhileAnimating { get; init; } = DefaultMaxFps;

    /// <summary>Bookends, plants, candles, ornaments and brick figures in free shelf space (spec §12.2).</summary>
    public bool ShowDecorations { get; init; } = true;

    public ShelfAlignment ShelfAlignment { get; init; } = ShelfAlignment.Alternating;
    public ShelfFillMode ShelfFillMode { get; init; } = ShelfFillMode.Spread;
    public ShelfSortOrder ShelfSortOrder { get; init; } = ShelfSortOrder.Rainbow;
    public SortDirection SortDirection { get; init; } = SortDirection.Ascending;
    public DecorationCategories DecorationCategories { get; init; } = DecorationCategories.All;
    public BookcaseStyle GlobalBookcaseStyle { get; init; } = BookcaseStyle.Auto;

    /// <summary>Google Books API key encrypted with <see cref="ISecretProtector"/> (base64), or null.</summary>
    public string? GoogleApiKeyProtected { get; init; }

    /// <summary>Manager text and control size in percent (<see cref="ManagerScale"/>); null = the Windows display scale.</summary>
    public int? ManagerScalePercent { get; init; }

    public static AppSettings Default { get; } = new();

    public BackgroundSetting BackgroundFor(MoodId mood) =>
        Backgrounds.TryGetValue(mood, out var setting) ? setting : BackgroundSetting.Default;

    public AppSettings WithBackground(MoodId mood, BackgroundSetting setting)
    {
        var copy = new Dictionary<MoodId, BackgroundSetting>(Backgrounds) { [mood] = setting.Normalized() };
        return this with { Backgrounds = copy };
    }

    public Mood ResolveMood() => Moods.Resolve(Mood, CustomColor);

    public ShelfLayoutOptions ToLayoutOptions() => new()
    {
        Alignment = ShelfAlignment,
        FillMode = ShelfFillMode,
        SortOrder = ShelfSortOrder,
        SortDirection = SortDirection,
        ShowDecorations = ShowDecorations,
        DecorationCategories = DecorationCategories,
        GlobalBookcaseStyle = GlobalBookcaseStyle,
    };

    /// <summary>Clamps out-of-range values (hand-edited files) and fills blanks with defaults.</summary>
    public AppSettings Normalized()
    {
        var backgrounds = new Dictionary<MoodId, BackgroundSetting>();
        foreach (var (mood, setting) in Backgrounds)
        {
            if (Enum.IsDefined(mood) && setting is not null)
            {
                backgrounds[mood] = setting.Normalized();
            }
        }

        return this with
        {
            Version = CurrentVersion,
            MonitorDevice = string.IsNullOrWhiteSpace(MonitorDevice) ? null : MonitorDevice.Trim(),
            MonitorIndex = MonitorIndex is < 0 ? null : MonitorIndex,
            Mode = Enum.IsDefined(Mode) ? Mode : DisplayMode.Wallpaper,
            Mood = Enum.IsDefined(Mood) ? Mood : Moods.DefaultId,
            Backgrounds = backgrounds,
            SpineTextDirection = Enum.IsDefined(SpineTextDirection) ? SpineTextDirection : SpineTextDirection.TopToBottom,
            SearchHotkey = string.IsNullOrWhiteSpace(SearchHotkey) ? DefaultSearchHotkey : SearchHotkey.Trim(),
            MaxFpsWhileAnimating = Math.Clamp(MaxFpsWhileAnimating, MinFps, MaxFps),
            ShelfAlignment = Enum.IsDefined(ShelfAlignment) ? ShelfAlignment : ShelfAlignment.Alternating,
            ShelfFillMode = Enum.IsDefined(ShelfFillMode) ? ShelfFillMode : ShelfFillMode.Spread,
            ShelfSortOrder = Enum.IsDefined(ShelfSortOrder) ? ShelfSortOrder : ShelfSortOrder.Rainbow,
            SortDirection = Enum.IsDefined(SortDirection) ? SortDirection : SortDirection.Ascending,
            DecorationCategories = DecorationCategories & DecorationCategories.All,
            GlobalBookcaseStyle = Enum.IsDefined(GlobalBookcaseStyle) ? GlobalBookcaseStyle : BookcaseStyle.Auto,
            GoogleApiKeyProtected = string.IsNullOrWhiteSpace(GoogleApiKeyProtected) ? null : GoogleApiKeyProtected,
            ManagerScalePercent = ManagerScalePercent is { } percent ? ManagerScale.Snap(percent) : null,
        };
    }
}
