namespace ViWer.Core.Models;

/// <summary>A crop as fractions (0..1) of the source window, so it survives resizes and DPI changes.</summary>
public readonly record struct CropFraction(double Left, double Top, double Right, double Bottom)
{
    public static CropFraction Full => new(0, 0, 1, 1);

    public double WidthFraction => Math.Max(0, Right - Left);

    public double HeightFraction => Math.Max(0, Bottom - Top);

    public bool IsFull =>
        Math.Abs(Left) < 0.0001 && Math.Abs(Top) < 0.0001 &&
        Math.Abs(Right - 1) < 0.0001 && Math.Abs(Bottom - 1) < 0.0001;

    /// <summary>Clamps every edge into 0..1 and swaps inverted edges.</summary>
    public CropFraction Normalized()
    {
        var left = Math.Clamp(double.IsFinite(Left) ? Left : 0, 0, 1);
        var top = Math.Clamp(double.IsFinite(Top) ? Top : 0, 0, 1);
        var right = Math.Clamp(double.IsFinite(Right) ? Right : 1, 0, 1);
        var bottom = Math.Clamp(double.IsFinite(Bottom) ? Bottom : 1, 0, 1);

        if (right < left)
        {
            (left, right) = (right, left);
        }

        if (bottom < top)
        {
            (top, bottom) = (bottom, top);
        }

        return new CropFraction(left, top, right, bottom);
    }

    public override string ToString() =>
        $"{Left:0.###},{Top:0.###},{Right:0.###},{Bottom:0.###}";
}
