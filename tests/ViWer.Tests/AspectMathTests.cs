using ViWer.Core.Calculations;
using ViWer.Core.Models;
using Xunit;

namespace ViWer.Tests;

public sealed class AspectMathTests
{
    [Fact]
    public void HorizontalDrag_DrivesWidth()
    {
        var (width, height) = AspectMath.EnforceAspect(1600, 600, 16.0 / 9.0, ResizeEdge.Right);

        Assert.Equal(1600, width);
        Assert.Equal(900, height);
    }

    [Fact]
    public void VerticalDrag_DrivesHeight()
    {
        var (width, height) = AspectMath.EnforceAspect(500, 720, 16.0 / 9.0, ResizeEdge.Bottom);

        Assert.Equal(1280, width);
        Assert.Equal(720, height);
    }

    [Fact]
    public void CornerDrag_DrivesWidth()
    {
        var (width, height) = AspectMath.EnforceAspect(1000, 300, 4.0 / 3.0, ResizeEdge.BottomLeft);

        Assert.Equal(1000, width);
        Assert.Equal(750, height);
    }

    [Fact]
    public void InvalidAspect_LeavesSizeAlone()
    {
        Assert.Equal((640, 480), AspectMath.EnforceAspect(640, 480, 0, ResizeEdge.Right));
        Assert.Equal((640, 480), AspectMath.EnforceAspect(640, 480, double.NaN, ResizeEdge.Right));
    }

    [Fact]
    public void VisibleAspect_UsesCropNotSource()
    {
        var source = new SourceSizeInfo(1920, 1080);
        var crop = new CropFraction(0, 0, 0.5, 1.0);

        var aspect = AspectMath.GetVisibleAspect(crop, source);

        Assert.Equal(0.5 * 1920.0 / 1080.0, aspect, 6);
    }

    [Fact]
    public void VisibleAspect_IsSafeForEmptySource()
    {
        Assert.Equal(1.0, AspectMath.GetVisibleAspect(null, new SourceSizeInfo(0, 0)));
    }
}
