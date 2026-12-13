using ViWer.Core.Models;

namespace ViWer.Core.Calculations;

/// <summary>Which edge or corner the user is dragging.</summary>
public enum ResizeEdge
{
    Left = 0,
    Right = 1,
    Top = 2,
    Bottom = 3,
    TopLeft = 4,
    TopRight = 5,
    BottomLeft = 6,
    BottomRight = 7,
}

/// <summary>Aspect-ratio math for resizing a mirror. The ratio is the visible, cropped one.</summary>
public static class AspectMath
{
    public static double GetVisibleAspect(CropFraction? crop, SourceSizeInfo source)
    {
        if (source.Width <= 0 || source.Height <= 0)
        {
            return 1.0;
        }

        var f = (crop ?? CropFraction.Full).Normalized();
        var width = System.Math.Max(1.0, f.WidthFraction * source.Width);
        var height = System.Math.Max(1.0, f.HeightFraction * source.Height);
        return width / height;
    }

    /// <summary>Returns a size with exactly <paramref name="aspect"/>. Horizontal edges drive width, vertical edges drive height.</summary>
    public static (int Width, int Height) EnforceAspect(int width, int height, double aspect, ResizeEdge edge)
    {
        width = System.Math.Max(1, width);
        height = System.Math.Max(1, height);

        if (!double.IsFinite(aspect) || aspect <= 0.01)
        {
            return (width, height);
        }

        if (edge is ResizeEdge.Top or ResizeEdge.Bottom)
        {
            var newWidth = System.Math.Max(1, (int)System.Math.Round(height * aspect));
            return (newWidth, height);
        }

        var newHeight = System.Math.Max(1, (int)System.Math.Round(width / aspect));
        return (width, newHeight);
    }
}
