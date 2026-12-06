using System.Runtime.Versioning;
using System.Text;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Layout;
using LibraryDisplay.Core.Settings;

namespace LibraryDisplay.Core.Tests.Settings;

/// <summary>Reversible fake so store tests do not depend on DPAPI.</summary>
internal sealed class FakeProtector : ISecretProtector
{
    public string Protect(string secret) => "fake:" + Convert.ToBase64String(Encoding.UTF8.GetBytes(secret));

    public bool TryUnprotect(string protectedBase64, out string secret)
    {
        secret = string.Empty;
        if (!protectedBase64.StartsWith("fake:", StringComparison.Ordinal))
        {
            return false;
        }

        secret = Encoding.UTF8.GetString(Convert.FromBase64String(protectedBase64[5..]));
        return true;
    }
}

public sealed class SettingsStoreTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly SettingsStore _store;

    public SettingsStoreTests()
    {
        _store = new SettingsStore(_temp.File("settings.json"), new FakeProtector());
    }

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void Load_MissingFile_ReturnsDefaults()
    {
        var settings = _store.Load();

        Assert.Equal(DisplayMode.Wallpaper, settings.Mode);
        Assert.Equal(MoodId.Midnight, settings.Mood);
        Assert.Equal("Ctrl+Alt+F", settings.SearchHotkey);
        Assert.Equal(60, settings.MaxFpsWhileAnimating);
        Assert.Equal(BackgroundSetting.Default, settings.BackgroundFor(MoodId.Dusk));
        Assert.Null(settings.ManagerScalePercent);
        Assert.Equal(ShelfAlignment.Alternating, settings.ShelfAlignment);
        Assert.Equal(ShelfFillMode.Spread, settings.ShelfFillMode);
        Assert.Equal(ShelfSortOrder.Rainbow, settings.ShelfSortOrder);
        Assert.Equal(SortDirection.Ascending, settings.SortDirection);
        Assert.Equal(DecorationCategories.All, settings.DecorationCategories);
        Assert.Equal(BookcaseStyle.Auto, settings.GlobalBookcaseStyle);
    }

    [Fact]
    public void SaveThenLoad_ChangedSettings_RoundTrip()
    {
        var saved = AppSettings.Default with
        {
            MonitorDevice = @"\\.\DISPLAY2",
            MonitorIndex = 1,
            Mode = DisplayMode.Window,
            Mood = MoodId.Custom,
            CustomColor = Rgb.ParseHex("#442266"),
            SpineTextDirection = SpineTextDirection.BottomToTop,
            SearchHotkey = "Ctrl+Shift+B",
            StartWithWindows = true,
            PauseOnBattery = true,
            MaxFpsWhileAnimating = 120,
            ManagerScalePercent = 150,
        };
        saved = saved.WithBackground(MoodId.Dusk, new BackgroundSetting(BackgroundStyle.SeeThrough, 35));

        _store.Save(saved);
        var loaded = _store.Load();

        Assert.Equal(@"\\.\DISPLAY2", loaded.MonitorDevice);
        Assert.Equal(1, loaded.MonitorIndex);
        Assert.Equal(DisplayMode.Window, loaded.Mode);
        Assert.Equal(MoodId.Custom, loaded.Mood);
        Assert.Equal(Rgb.ParseHex("#442266"), loaded.CustomColor);
        Assert.Equal(SpineTextDirection.BottomToTop, loaded.SpineTextDirection);
        Assert.Equal("Ctrl+Shift+B", loaded.SearchHotkey);
        Assert.True(loaded.StartWithWindows);
        Assert.True(loaded.PauseOnBattery);
        Assert.Equal(120, loaded.MaxFpsWhileAnimating);
        Assert.Equal(150, loaded.ManagerScalePercent);
        Assert.Equal(new BackgroundSetting(BackgroundStyle.SeeThrough, 35), loaded.BackgroundFor(MoodId.Dusk));
        Assert.Equal(BackgroundSetting.Default, loaded.BackgroundFor(MoodId.Forest));
    }

    [Theory]
    [InlineData(DecorationCategories.None)]
    [InlineData(DecorationCategories.Bookends)]
    [InlineData(DecorationCategories.BrickFigures)]
    [InlineData(DecorationCategories.Bookends | DecorationCategories.Plants)]
    [InlineData(DecorationCategories.Lights | DecorationCategories.Ornaments | DecorationCategories.BrickFigures)]
    [InlineData(DecorationCategories.All)]
    public void SaveThenLoad_LayoutAndStyleSettingsAndDecorationFlags_RoundTrip(DecorationCategories categories)
    {
        var saved = AppSettings.Default with
        {
            ShowDecorations = false,
            ShelfAlignment = ShelfAlignment.Center,
            ShelfFillMode = ShelfFillMode.TopDown,
            ShelfSortOrder = ShelfSortOrder.Author,
            SortDirection = SortDirection.Descending,
            DecorationCategories = categories,
            GlobalBookcaseStyle = BookcaseStyle.Gothic,
        };

        _store.Save(saved);
        var loaded = _store.Load();

        Assert.False(loaded.ShowDecorations);
        Assert.Equal(ShelfAlignment.Center, loaded.ShelfAlignment);
        Assert.Equal(ShelfFillMode.TopDown, loaded.ShelfFillMode);
        Assert.Equal(ShelfSortOrder.Author, loaded.ShelfSortOrder);
        Assert.Equal(SortDirection.Descending, loaded.SortDirection);
        Assert.Equal(categories, loaded.DecorationCategories);
        Assert.Equal(BookcaseStyle.Gothic, loaded.GlobalBookcaseStyle);

        var options = loaded.ToLayoutOptions();
        Assert.Equal(ShelfAlignment.Center, options.Alignment);
        Assert.Equal(ShelfFillMode.TopDown, options.FillMode);
        Assert.Equal(ShelfSortOrder.Author, options.SortOrder);
        Assert.Equal(SortDirection.Descending, options.SortDirection);
        Assert.False(options.ShowDecorations);
        Assert.Equal(categories, options.DecorationCategories);
        Assert.Equal(BookcaseStyle.Gothic, options.GlobalBookcaseStyle);
    }

    [Fact]
    public void Normalized_InvalidLayoutAndStyleEnums_FallBackToDefaultsAndMaskFlags()
    {
        var invalid = AppSettings.Default with
        {
            ShelfAlignment = (ShelfAlignment)99,
            ShelfFillMode = (ShelfFillMode)99,
            ShelfSortOrder = (ShelfSortOrder)99,
            SortDirection = (SortDirection)99,
            DecorationCategories = (DecorationCategories)0xFF,
            GlobalBookcaseStyle = (BookcaseStyle)99,
        };

        var normalized = invalid.Normalized();

        Assert.Equal(ShelfAlignment.Alternating, normalized.ShelfAlignment);
        Assert.Equal(ShelfFillMode.Spread, normalized.ShelfFillMode);
        Assert.Equal(ShelfSortOrder.Rainbow, normalized.ShelfSortOrder);
        Assert.Equal(SortDirection.Ascending, normalized.SortDirection);
        Assert.Equal(DecorationCategories.All, normalized.DecorationCategories);
        Assert.Equal(BookcaseStyle.Auto, normalized.GlobalBookcaseStyle);
    }

    [Fact]
    public void Save_Always_WritesReadableCamelCaseJsonWithoutTempFile()
    {
        _store.Save(AppSettings.Default.WithBackground(MoodId.Midnight, new BackgroundSetting(BackgroundStyle.SeeThrough, 60)));

        var json = File.ReadAllText(_store.FilePath);
        Assert.Contains("\"mode\": \"wallpaper\"", json, StringComparison.Ordinal);
        Assert.Contains("\"midnight\"", json, StringComparison.Ordinal);
        Assert.Contains("\"seeThrough\"", json, StringComparison.Ordinal);
        Assert.Contains("\"customColor\": \"#335577\"", json, StringComparison.Ordinal);
        Assert.False(File.Exists(_store.FilePath + ".tmp"));
    }

    [Fact]
    public void Load_DamagedFile_ReturnsDefaultsAndKeepsBadCopy()
    {
        File.WriteAllText(_store.FilePath, "{ not json");

        var settings = _store.Load();

        Assert.Equal(AppSettings.Default.Mood, settings.Mood);
        Assert.False(File.Exists(_store.FilePath));
        Assert.Equal("{ not json", File.ReadAllText(_store.FilePath + ".bad"));
    }

    [Fact]
    public void Load_UnknownEnumValue_TreatedAsDamaged()
    {
        File.WriteAllText(_store.FilePath, """{ "mood": "neon" }""");

        var settings = _store.Load();

        Assert.Equal(MoodId.Midnight, settings.Mood);
        Assert.True(File.Exists(_store.FilePath + ".bad"));
    }

    [Fact]
    public void Load_OutOfRangeValues_AreClamped()
    {
        File.WriteAllText(_store.FilePath, """
            {
              // hand-edited
              "maxFpsWhileAnimating": 1000,
              "monitorIndex": -3,
              "managerScalePercent": 1000,
              "searchHotkey": "  ",
              "backgrounds": { "forest": { "style": "seeThrough", "opacityPercent": 2 } },
            }
            """);

        var settings = _store.Load();

        Assert.Equal(AppSettings.MaxFps, settings.MaxFpsWhileAnimating);
        Assert.Null(settings.MonitorIndex);
        Assert.Equal(ManagerScale.Max, settings.ManagerScalePercent);
        Assert.Equal(AppSettings.DefaultSearchHotkey, settings.SearchHotkey);
        Assert.Equal(new BackgroundSetting(BackgroundStyle.SeeThrough, 10), settings.BackgroundFor(MoodId.Forest));
    }

    [Fact]
    public void Load_MissingProperties_UseDefaults()
    {
        File.WriteAllText(_store.FilePath, """{ "mood": "ember" }""");

        var settings = _store.Load();

        Assert.Equal(MoodId.Ember, settings.Mood);
        Assert.Equal(DisplayMode.Wallpaper, settings.Mode);
        Assert.Equal(AppSettings.DefaultCustomColor, settings.CustomColor);
        Assert.Equal(ShelfAlignment.Alternating, settings.ShelfAlignment);
        Assert.Equal(ShelfFillMode.Spread, settings.ShelfFillMode);
        Assert.Equal(ShelfSortOrder.Rainbow, settings.ShelfSortOrder);
        Assert.Equal(SortDirection.Ascending, settings.SortDirection);
        Assert.Equal(DecorationCategories.All, settings.DecorationCategories);
        Assert.Equal(BookcaseStyle.Auto, settings.GlobalBookcaseStyle);
    }

    [Fact]
    public void GoogleApiKey_SetSaveLoad_DecryptsAndIsNotStoredInPlainText()
    {
        const string key = "AIza-test-key-123";
        var settings = _store.WithGoogleApiKey(AppSettings.Default, "  " + key + " ");

        _store.Save(settings);
        var loaded = _store.Load();

        Assert.Equal(key, _store.ReadGoogleApiKey(loaded));
        Assert.DoesNotContain(key, File.ReadAllText(_store.FilePath), StringComparison.Ordinal);
    }

    [Fact]
    public void GoogleApiKey_Blank_RemovesKey()
    {
        var withKey = _store.WithGoogleApiKey(AppSettings.Default, "abc");

        var cleared = _store.WithGoogleApiKey(withKey, " ");

        Assert.Null(cleared.GoogleApiKeyProtected);
        Assert.Null(_store.ReadGoogleApiKey(cleared));
    }

    [Fact]
    public void GoogleApiKey_UnreadableBlob_ReturnsNull()
    {
        var settings = AppSettings.Default with { GoogleApiKeyProtected = "garbage" };

        Assert.Null(_store.ReadGoogleApiKey(settings));
    }
}

[SupportedOSPlatform("windows")]
public sealed class DpapiSecretProtectorTests
{
    [Fact]
    public void ProtectThenUnprotect_CyrillicSecret_RoundTrips()
    {
        var protector = new DpapiSecretProtector();

        var blob = protector.Protect("ключ-AIza-123");

        Assert.DoesNotContain("AIza", blob, StringComparison.Ordinal);
        Assert.True(protector.TryUnprotect(blob, out var secret));
        Assert.Equal("ключ-AIza-123", secret);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not base64 !!")]
    [InlineData("AAAAAAAAAAAAAAAA")]
    public void TryUnprotect_BadBlob_ReturnsFalse(string blob)
    {
        Assert.False(new DpapiSecretProtector().TryUnprotect(blob, out _));
    }
}
