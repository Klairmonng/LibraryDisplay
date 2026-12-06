using LibraryDisplay.Core.Infrastructure;
using LibraryDisplay.Core.Layout;
using LibraryDisplay.Core.Settings;

namespace LibraryDisplay.Core.Tests.Infrastructure;

public sealed class AppArgumentsTests
{
    [Fact]
    public void Parse_NoArgs_IsDisplay()
    {
        var args = AppArguments.Parse([]);

        Assert.Equal(AppMode.Display, args.Mode);
        Assert.False(args.Demo);
    }

    [Theory]
    [InlineData("--screenshot", "mood-dusk", "--out", "C:\\shots\\a.png")]
    [InlineData("--screenshot=mood-dusk", "--out=C:\\shots\\a.png")]
    public void Parse_Screenshot_BothStyles(params string[] raw)
    {
        var args = AppArguments.Parse(raw);

        Assert.Equal(AppMode.Screenshot, args.Mode);
        Assert.Equal("mood-dusk", args.Scenario);
        Assert.Equal("C:\\shots\\a.png", args.OutPath);
    }

    [Fact]
    public void Parse_Flags_DoNotSwallowNextValue()
    {
        var args = AppArguments.Parse(["--demo", "--windowed", "--data", "D:\\Библиотека"]);

        Assert.True(args.Demo);
        Assert.True(args.Windowed);
        Assert.Equal("D:\\Библиотека", args.DataRoot);
    }

    [Theory]
    [InlineData("--manager", AppMode.Manager)]
    [InlineData("--search", AppMode.Search)]
    public void Parse_Mode_Recognised(string arg, AppMode mode)
    {
        Assert.Equal(mode, AppArguments.Parse([arg]).Mode);
    }

    [Fact]
    public void Parse_UnknownOption_Ignored()
    {
        var args = AppArguments.Parse(["--seconds=30", "--spike=window", "--demo"]);

        Assert.True(args.Demo);
        Assert.Equal(AppMode.Display, args.Mode);
    }

    [Fact]
    public void Parse_ScreenshotWithoutScenario_DefaultsToIdle()
    {
        Assert.Equal("idle", AppArguments.Parse(["--screenshot", "--demo"]).Scenario);
    }

    [Theory]
    [InlineData(ManagerSection.Add, "--manager", "--section", "add")]
    [InlineData(ManagerSection.Library, "--manager", "--section=library")]
    [InlineData(ManagerSection.Import, "--manager", "--section=import")]
    [InlineData(ManagerSection.Genres, "--manager", "--section", "Genres")]
    [InlineData(ManagerSection.Settings, "--manager", "--section=SETTINGS")]
    public void Parse_Section_RecognisesAllSectionsBothStyles(ManagerSection expected, params string[] raw)
    {
        var args = AppArguments.Parse(raw);

        Assert.Equal(AppMode.Manager, args.Mode);
        Assert.Equal(expected, args.ManagerSection);
    }

    [Fact]
    public void Parse_NoSection_IsNull()
    {
        Assert.Null(AppArguments.Parse(["--manager"]).ManagerSection);
    }

    [Theory]
    [InlineData("--manager", "--section", "unknown", "--demo")]
    [InlineData("--manager", "--section", "--demo")]
    [InlineData("--manager", "--section=", "--demo")]
    public void Parse_InvalidOrMissingSection_IsNullAndPreservesFollowingFlags(params string[] raw)
    {
        var args = AppArguments.Parse(raw);

        Assert.Null(args.ManagerSection);
        Assert.True(args.Demo);
    }
}

public sealed class BookcaseUnitSpecTests
{
    [Fact]
    public void Heights_DefaultUnit_AddUp()
    {
        var spec = BookcaseUnitSpec.Default;

        Assert.Equal(1695, spec.TotalHeightMm);
        Assert.Equal(90, spec.ShelfFloorMm(4));
        Assert.Equal(1370, spec.ShelfFloorMm(0));
        Assert.Equal(spec.TotalHeightMm - spec.TopBoardMm, spec.ShelfFloorMm(0) + spec.ShelfClearHeightMm);
    }

    [Fact]
    public void ShelfFloorMm_OutOfRange_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => BookcaseUnitSpec.Default.ShelfFloorMm(5));
    }

    [Theory]
    [InlineData(new string[0], DisplayMode.Wallpaper, WindowPlacement.Wallpaper)]
    [InlineData(new string[0], DisplayMode.Window, WindowPlacement.Borderless)]
    [InlineData(new[] { "--wallpaper" }, DisplayMode.Window, WindowPlacement.Wallpaper)]
    [InlineData(new[] { "--windowed", "--wallpaper" }, DisplayMode.Wallpaper, WindowPlacement.Windowed)]
    [InlineData(new[] { "--demo", "--windowed" }, DisplayMode.Wallpaper, WindowPlacement.Windowed)]
    public void Choose_ArgumentsAndSettings_Placement(string[] raw, DisplayMode mode, WindowPlacement expected)
    {
        var placement = DisplayPlacement.Choose(AppArguments.Parse(raw), new AppSettings { Mode = mode });

        Assert.Equal(expected, placement);
    }

    [Fact]
    public void ManagerArguments_DemoWithDataRoot_ParseBackToManager()
    {
        var display = AppArguments.Parse(["--demo", "--data", @"D:\Данни\lib", "--wallpaper"]);
        var manager = AppArguments.Parse(display.ManagerArguments());
        Assert.Equal(AppMode.Manager, manager.Mode);
        Assert.True(manager.Demo);
        Assert.Equal(@"D:\Данни\lib", manager.DataRoot);
        Assert.False(manager.Wallpaper);
    }

    [Fact]
    public void ManagerArguments_Plain_OnlyManager() =>
        Assert.Equal(["--manager"], new AppArguments().ManagerArguments());

    [Theory]
    [InlineData(ManagerSection.Add, "add")]
    [InlineData(ManagerSection.Library, "library")]
    [InlineData(ManagerSection.Import, "import")]
    [InlineData(ManagerSection.Genres, "genres")]
    [InlineData(ManagerSection.Settings, "settings")]
    public void ManagerArguments_WithSection_IncludesSectionAndRoundTrips(ManagerSection section, string wire)
    {
        var display = AppArguments.Parse(["--demo"]);
        var raw = display.ManagerArguments(section);

        Assert.Equal(["--manager", "--demo", "--section", wire], raw);
        var parsed = AppArguments.Parse(raw);
        Assert.Equal(AppMode.Manager, parsed.Mode);
        Assert.Equal(section, parsed.ManagerSection);
        Assert.True(parsed.Demo);
    }
}
