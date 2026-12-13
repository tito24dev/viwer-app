using ViWer.Core.Calculations;
using ViWer.Core.Models;
using Xunit;

namespace ViWer.Tests;

public sealed class CropMathTests
{
    [Fact]
    public void FullCrop_BecomesWholeSource()
    {
        var rect = CropMath.ToPixels(CropFraction.Full, 1920, 1080);

        Assert.Equal(new ScreenRect(0, 0, 1920, 1080), rect);
    }

    [Fact]
    public void HalfCrop_UsesFractionsAndRounding()
    {
        var crop = new CropFraction(0.25, 0.5, 0.75, 1.0);

        var rect = CropMath.ToPixels(crop, 1000, 800);

        Assert.Equal(250, rect.Left);
        Assert.Equal(400, rect.Top);
        Assert.Equal(750, rect.Right);
        Assert.Equal(800, rect.Bottom);
    }

    [Fact]
    public void InvertedFractions_AreNormalized()
    {
        var crop = new CropFraction(0.8, 0.9, 0.2, 0.1).Normalized();

        Assert.Equal(0.2, crop.Left, 6);
        Assert.Equal(0.1, crop.Top, 6);
        Assert.Equal(0.8, crop.Right, 6);
        Assert.Equal(0.9, crop.Bottom, 6);
    }

    [Fact]
    public void CropIsClampedToAtLeastOnePixel()
    {
        var rect = CropMath.ToPixels(new CropFraction(0.999, 0.999, 1.0, 1.0), 100, 100);

        Assert.True(rect.Width >= 1);
        Assert.True(rect.Height >= 1);
        Assert.True(rect.Right <= 100);
        Assert.True(rect.Bottom <= 100);
    }

    [Fact]
    public void PixelToFraction_RoundTrips()
    {
        var rect = new ScreenRect(100, 50, 400, 300);

        var crop = CropMath.FromPixels(rect, 800, 600);
        var back = CropMath.ToPixels(crop, 800, 600);

        Assert.Equal(rect, back);
    }

    [Fact]
    public void EmptySource_DoesNotThrow()
    {
        Assert.True(CropMath.ToPixels(CropFraction.Full, 0, 0).IsEmpty);
        Assert.Equal(CropFraction.Full, CropMath.FromPixels(new ScreenRect(0, 0, 10, 10), 0, 0));
    }

    [Theory]
    [InlineData(1920, 1080, 1928, 1080, false)]
    [InlineData(1920, 1080, 1929, 1080, true)]
    [InlineData(1920, 1080, 1920, 1071, true)]
    [InlineData(0, 0, 1920, 1080, false)]
    public void Misalignment_UsesEightPixelTolerance(int savedWidth, int savedHeight, int currentWidth, int currentHeight, bool expected)
    {
        Assert.Equal(expected, CropMath.IsMisaligned(savedWidth, savedHeight, currentWidth, currentHeight));
    }
}
