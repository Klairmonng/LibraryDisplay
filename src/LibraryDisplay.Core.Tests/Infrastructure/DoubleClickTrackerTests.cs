using LibraryDisplay.Core.Infrastructure;

namespace LibraryDisplay.Core.Tests.Infrastructure;

public sealed class DoubleClickTrackerTests
{
    [Fact]
    public void RegisterClick_FirstClick_ReturnsFalse()
    {
        var tracker = new DoubleClickTracker(500);

        Assert.False(tracker.RegisterClick(1000));
    }

    [Theory]
    [InlineData(1000, 1000)]
    [InlineData(1000, 1250)]
    [InlineData(1000, 1500)]
    public void RegisterClick_WithinThreshold_ReturnsTrue(long firstMs, long secondMs)
    {
        var tracker = new DoubleClickTracker(500);

        Assert.False(tracker.RegisterClick(firstMs));
        Assert.True(tracker.RegisterClick(secondMs));
    }

    [Fact]
    public void RegisterClick_PastThreshold_ReturnsFalse()
    {
        var tracker = new DoubleClickTracker(500);

        Assert.False(tracker.RegisterClick(1000));
        Assert.False(tracker.RegisterClick(1501));
    }

    [Fact]
    public void RegisterClick_TripleClick_FiresOnceAndResets()
    {
        var tracker = new DoubleClickTracker(500);

        Assert.False(tracker.RegisterClick(1000));
        Assert.True(tracker.RegisterClick(1200));
        Assert.False(tracker.RegisterClick(1350));
        Assert.True(tracker.RegisterClick(1500));
    }

    [Fact]
    public void Reset_BetweenClicks_PreventsDoubleClick()
    {
        var tracker = new DoubleClickTracker(500);

        Assert.False(tracker.RegisterClick(1000));
        tracker.Reset();
        Assert.False(tracker.RegisterClick(1100));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-100)]
    public void Constructor_NonPositiveThreshold_Throws(long thresholdMs)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new DoubleClickTracker(thresholdMs));
    }
}
