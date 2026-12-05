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
    [InlineData("--spike=wallpaper", AppMode.Spike)]
    public void Parse_Mode_Recognised(string arg, AppMode mode)
    {
        Assert.Equal(mode, AppArguments.Parse([arg]).Mode);
    }

    [Fact]
    public void Parse_SpikeArgs_KeepsSpikeNameAndIgnoresUnknown()
    {
        var args = AppArguments.Parse(["--spike=window", "--seconds=30"]);

        Assert.Equal("window", args.Spike);
        Assert.Equal(AppMode.Spike, args.Mode);
    }

    [Fact]
    public void Parse_ScreenshotWithoutScenario_DefaultsToIdle()
    {
        Assert.Equal("idle", AppArguments.Parse(["--screenshot", "--demo"]).Scenario);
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
}
