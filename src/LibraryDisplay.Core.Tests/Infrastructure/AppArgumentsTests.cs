using LibraryDisplay.Core.Infrastructure;
using LibraryDisplay.Core.Layout;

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
}
