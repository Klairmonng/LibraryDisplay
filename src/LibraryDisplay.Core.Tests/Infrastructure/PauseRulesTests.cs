using LibraryDisplay.Core.Infrastructure;

namespace LibraryDisplay.Core.Tests.Infrastructure;

public sealed class PauseRulesTests
{
    private static readonly PixelRect Monitor2 = PixelRect.FromSize(3840, 589, 1920, 1080);

    [Theory]
    [InlineData(false, false, false, false, false, PauseReason.None)]
    [InlineData(true, true, true, true, true, PauseReason.Manual)]
    [InlineData(false, true, true, true, true, PauseReason.Locked)]
    [InlineData(false, false, true, true, true, PauseReason.FullScreen)]
    [InlineData(false, false, false, true, true, PauseReason.Battery)]
    [InlineData(false, false, false, true, false, PauseReason.None)]
    public void Decide_Signals_MostSpecificReason(bool manual, bool locked, bool fullScreen, bool battery, bool pauseOnBattery, PauseReason expected) =>
        Assert.Equal(expected, PauseRules.Decide(new PauseSignals(manual, locked, fullScreen, battery), pauseOnBattery));

    [Fact]
    public void CoversMonitor_FullScreenGameOnMonitor_True() =>
        Assert.True(PauseRules.CoversMonitor(Monitor2, Monitor2, "UnityWndClass", ownWindow: false));

    [Fact]
    public void CoversMonitor_MaximisedWithInvisibleBorders_True() =>
        Assert.True(PauseRules.CoversMonitor(new PixelRect(3832, 581, 5768, 1677), Monitor2, "Chrome_WidgetWin_1", ownWindow: false));

    [Fact]
    public void CoversMonitor_OneHundredPixelsShort_False() =>
        Assert.False(PauseRules.CoversMonitor(PixelRect.FromSize(3840, 589, 1820, 1080), Monitor2, "Notepad", ownWindow: false));

    [Fact]
    public void CoversMonitor_FullScreenOnOtherMonitor_False() =>
        Assert.False(PauseRules.CoversMonitor(PixelRect.FromSize(0, 0, 3840, 2160), Monitor2, "UnityWndClass", ownWindow: false));

    [Theory]
    [InlineData("Progman")]
    [InlineData("WorkerW")]
    [InlineData("Shell_SecondaryTrayWnd")]
    public void CoversMonitor_DesktopShell_False(string shellClass) =>
        Assert.False(PauseRules.CoversMonitor(Monitor2, Monitor2, shellClass, ownWindow: false));

    [Fact]
    public void CoversMonitor_OwnWindow_False() =>
        Assert.False(PauseRules.CoversMonitor(Monitor2, Monitor2, "Engine", ownWindow: true));

    [Fact]
    public void OverlapArea_PartlyOverlapping_SharedArea()
    {
        var a = PixelRect.FromSize(0, 0, 100, 100);
        Assert.Equal(2500, a.OverlapArea(PixelRect.FromSize(50, 50, 100, 100)));
        Assert.Equal(0, a.OverlapArea(PixelRect.FromSize(100, 0, 10, 10)));
    }
}
