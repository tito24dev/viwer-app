using ViWer.Core.Models;

namespace ViWer.Core.Calculations;

/// <summary>Converts between fractional crops and source pixels.</summary>
public static class CropMath
{
    /// <summary>Fraction to pixel rectangle, clamped to the source and at least 1x1.</summary>
    public static ScreenRect ToPixels(CropFraction crop, int sourceWidth, int sourceHeight)
    {
        if (sourceWidth <= 0 || sourceHeight <= 0)
        {
            return new ScreenRect(0, 0, 0, 0);
        }

        var f = crop.Normalized();
        var left = Math.Clamp((int)System.Math.Round(f.Left * sourceWidth), 0, sourceWidth - 1);
        var top = Math.Clamp((int)System.Math.Round(f.Top * sourceHeight), 0, sourceHeight - 1);
        var right = Math.Clamp((int)System.Math.Round(f.Right * sourceWidth), left + 1, sourceWidth);
        var bottom = Math.Clamp((int)System.Math.Round(f.Bottom * sourceHeight), top + 1, sourceHeight);
        return ScreenRect.FromLtrb(left, top, right, bottom);
    }

    /// <summary>Pixel rectangle back to fractions. Division is guarded against empty sources.</summary>
    public static CropFraction FromPixels(ScreenRect rect, int sourceWidth, int sourceHeight)
    {
        if (sourceWidth <= 0 || sourceHeight <= 0)
        {
            return CropFraction.Full;
        }

        return new CropFraction(
            rect.Left / (double)sourceWidth,
            rect.Top / (double)sourceHeight,
            rect.Right / (double)sourceWidth,
            rect.Bottom / (double)sourceHeight).Normalized();
    }

    /// <summary>True when the source no longer has the size the crop was drawn against. 8 px absorbs border and DPI rounding.</summary>
    public static bool IsMisaligned(
        int savedWidth,
        int savedHeight,
        int currentWidth,
        int currentHeight,
        int tolerance = 8)
    {
        if (savedWidth <= 0 || savedHeight <= 0 || currentWidth <= 0 || currentHeight <= 0)
        {
            return false;
        }

        return System.Math.Abs(currentWidth - savedWidth) > tolerance ||
               System.Math.Abs(currentHeight - savedHeight) > tolerance;
    }
}
