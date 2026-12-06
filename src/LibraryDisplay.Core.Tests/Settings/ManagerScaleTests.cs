using LibraryDisplay.Core.Settings;

namespace LibraryDisplay.Core.Tests.Settings;

public sealed class ManagerScaleTests
{
    [Theory]
    [InlineData(96, 100)]
    [InlineData(120, 125)]
    [InlineData(144, 150)]
    [InlineData(168, 175)]
    [InlineData(192, 200)]
    [InlineData(288, 300)]
    public void Resolve_Automatic_FollowsWindowsScale(int systemDpi, int expected)
    {
        Assert.Equal(expected, ManagerScale.Resolve(null, systemDpi));
    }

    [Fact]
    public void Resolve_Chosen_WinsOverWindowsScale()
    {
        Assert.Equal(125, ManagerScale.Resolve(125, 192));
    }

    [Theory]
    [InlineData(480, ManagerScale.Max)]
    [InlineData(48, ManagerScale.Min)]
    public void Resolve_ExtremeWindowsScale_StaysInRange(int systemDpi, int expected)
    {
        Assert.Equal(expected, ManagerScale.Resolve(null, systemDpi));
    }

    [Theory]
    [InlineData(130, 125)]
    [InlineData(140, 150)]
    [InlineData(10, ManagerScale.Min)]
    [InlineData(900, ManagerScale.Max)]
    public void Snap_AnyPercent_NearestOfferedSize(int percent, int expected)
    {
        Assert.Equal(expected, ManagerScale.Snap(percent));
    }

    [Fact]
    public void Choices_Always_CoverMinToMaxInSteps()
    {
        Assert.Equal(ManagerScale.Min, ManagerScale.Choices[0]);
        Assert.Equal(ManagerScale.Max, ManagerScale.Choices[^1]);
        Assert.Contains(100, ManagerScale.Choices);
        Assert.Contains(200, ManagerScale.Choices);
        Assert.All(ManagerScale.Choices.Zip(ManagerScale.Choices.Skip(1)), pair => Assert.Equal(ManagerScale.Step, pair.Second - pair.First));
    }
}
