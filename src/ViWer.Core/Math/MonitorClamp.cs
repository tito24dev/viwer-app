using ViWer.Core.Models;

namespace ViWer.Core.Calculations;

/// <summary>Keeps a restored box on a monitor that still exists.</summary>
public static class MonitorClamp
{
    private const int MinimumVisible = 64;

    /// <summary>Returns the rectangle unchanged when enough of it is visible, else centers it on the best remaining monitor.</summary>
    public static ScreenRect Clamp(ScreenRect rect, IReadOnlyList<MonitorBounds> monitors)
    {
        if (monitors.Count == 0)
        {
            return rect;
        }

        foreach (var monitor in monitors)
        {
            var work = monitor.WorkArea;
            var visibleWidth = System.Math.Max(0, System.Math.Min(rect.Right, work.Right) - System.Math.Max(rect.Left, work.Left));
            var visibleHeight = System.Math.Max(0, System.Math.Min(rect.Bottom, work.Bottom) - System.Math.Max(rect.Top, work.Top));
            var neededWidth = System.Math.Min(MinimumVisible, rect.Width);
            var neededHeight = System.Math.Min(MinimumVisible, rect.Height);

            // A box that no longer fits is centered and shrunk, even when its corner is visible.
            var fits = rect.Width <= work.Width && rect.Height <= work.Height;
            if (fits && visibleWidth >= neededWidth && visibleHeight >= neededHeight)
            {
                return rect;
            }
        }

        MonitorBounds? target = null;
        var bestArea = 0;
        foreach (var monitor in monitors)
        {
            var area = rect.IntersectionArea(monitor.WorkArea);
            if (area > bestArea)
            {
                bestArea = area;
                target = monitor;
            }
        }

        target ??= monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors[0];
        return CenterOn(rect, target.WorkArea);
    }

    /// <summary>Fits a rectangle inside a work area, centered, never larger than the monitor.</summary>
    public static ScreenRect CenterOn(ScreenRect rect, ScreenRect workArea)
    {
        var width = System.Math.Clamp(rect.Width <= 0 ? workArea.Width / 2 : rect.Width, 1, workArea.Width);
        var height = System.Math.Clamp(rect.Height <= 0 ? workArea.Height / 2 : rect.Height, 1, workArea.Height);
        var left = workArea.Left + ((workArea.Width - width) / 2);
        var top = workArea.Top + ((workArea.Height - height) / 2);
        return new ScreenRect(left, top, width, height);
    }
}
