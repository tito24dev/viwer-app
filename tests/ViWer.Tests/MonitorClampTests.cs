using ViWer.Core.Calculations;
using ViWer.Core.Models;
using Xunit;

namespace ViWer.Tests;

public sealed class MonitorClampTests
{
    private static readonly MonitorBounds Primary = new(
        @"\\.\DISPLAY1",
        new ScreenRect(0, 0, 1920, 1080),
        new ScreenRect(0, 0, 1920, 1040),
        true);

    private static readonly MonitorBounds Secondary = new(
        @"\\.\DISPLAY2",
        new ScreenRect(1920, 0, 1280, 1024),
        new ScreenRect(1920, 0, 1280, 984),
        false);

    [Fact]
    public void VisibleBox_IsUnchanged()
    {
        var rect = new ScreenRect(100, 100, 800, 600);

        var result = MonitorClamp.Clamp(rect, new[] { Primary, Secondary });

        Assert.Equal(rect, result);
    }

    [Fact]
    public void BoxOnDisconnectedMonitor_MovesOntoPrimary()
    {
        var rect = new ScreenRect(2500, 100, 800, 600);

        var result = MonitorClamp.Clamp(rect, new[] { Primary });

        Assert.True(result.Right <= Primary.WorkArea.Right);
        Assert.True(result.Bottom <= Primary.WorkArea.Bottom);
        Assert.True(result.Left >= Primary.WorkArea.Left);
        Assert.True(result.Top >= Primary.WorkArea.Top);
        Assert.Equal(800, result.Width);
        Assert.Equal(600, result.Height);
    }

    [Fact]
    public void OffscreenBox_MovesToPrimary()
    {
        var rect = new ScreenRect(5000, 4000, 400, 300);

        var result = MonitorClamp.Clamp(rect, new[] { Primary, Secondary });

        Assert.True(result.IntersectsWith(Primary.WorkArea));
        Assert.True(result.Width <= Primary.WorkArea.Width);
    }

    [Fact]
    public void OversizedBox_IsShrunkToFit()
    {
        var rect = new ScreenRect(10, 10, 4000, 3000);

        var result = MonitorClamp.Clamp(rect, new[] { Primary });

        Assert.True(result.Width <= Primary.WorkArea.Width);
        Assert.True(result.Height <= Primary.WorkArea.Height);
        Assert.True(result.IntersectsWith(Primary.WorkArea));
    }

    [Fact]
    public void NoMonitors_ReturnsInput()
    {
        var rect = new ScreenRect(1, 2, 3, 4);

        Assert.Equal(rect, MonitorClamp.Clamp(rect, Array.Empty<MonitorBounds>()));
    }
}
