using LibraryDisplay.Core.Infrastructure;

namespace LibraryDisplay.Core.Tests.Infrastructure;

public sealed class WallpaperFitTests
{
    [Theory]
    [InlineData(0, WallpaperFitMode.Center)]
    [InlineData(1, WallpaperFitMode.Fill)] // tile
    [InlineData(2, WallpaperFitMode.Stretch)]
    [InlineData(3, WallpaperFitMode.Fit)]
    [InlineData(4, WallpaperFitMode.Fill)]
    [InlineData(5, WallpaperFitMode.Fill)] // span
    [InlineData(99, WallpaperFitMode.Fill)]
    public void FromWindows_Position_Mode(int position, WallpaperFitMode expected) =>
        Assert.Equal(expected, WallpaperFit.FromWindows(position));

    [Fact]
    public void Place_FillWiderImage_CropsSides()
    {
        var r = WallpaperFit.Place(3840, 1600, 1920, 1080, WallpaperFitMode.Fill);
        Assert.Equal(1.0, r.Height, 6);
        Assert.True(r.Width > 1);
        Assert.Equal((1 - r.Width) / 2, r.X, 6);
        Assert.Equal(0, r.Y, 6);
    }

    [Fact]
    public void Place_FitTallerImage_BarsLeftAndRight()
    {
        var r = WallpaperFit.Place(1000, 1000, 1920, 1080, WallpaperFitMode.Fit);
        Assert.Equal(new NormalizedRect((1 - (1080.0 / 1920)) / 2, 0, 1080.0 / 1920, 1), r);
    }

    [Fact]
    public void Place_CenterSmallImage_NativeSizeInMiddle()
    {
        var r = WallpaperFit.Place(960, 540, 1920, 1080, WallpaperFitMode.Center);
        Assert.Equal(new NormalizedRect(0.25, 0.25, 0.5, 0.5), r);
    }

    [Theory]
    [InlineData(WallpaperFitMode.Stretch, 800, 600)]
    [InlineData(WallpaperFitMode.Fill, 0, 600)]
    public void Place_StretchOrEmpty_WholeScreen(WallpaperFitMode mode, int w, int h) =>
        Assert.Equal(new NormalizedRect(0, 0, 1, 1), WallpaperFit.Place(w, h, 1920, 1080, mode));
}
