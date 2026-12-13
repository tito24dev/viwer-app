namespace ViWer.Core.Models;

/// <summary>A rectangle in physical screen pixels (virtual-screen coordinates).</summary>
public readonly record struct ScreenRect(int Left, int Top, int Width, int Height)
{
    public int Right => Left + Width;

    public int Bottom => Top + Height;

    public bool IsEmpty => Width <= 0 || Height <= 0;

    public static ScreenRect FromLtrb(int left, int top, int right, int bottom) =>
        new(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));

    public ScreenRect Inflate(int amount) =>
        new(Left - amount, Top - amount, Width + (amount * 2), Height + (amount * 2));

    public bool Contains(int x, int y) => x >= Left && y >= Top && x < Right && y < Bottom;

    /// <summary>True when the two rectangles overlap by at least one pixel.</summary>
    public bool IntersectsWith(ScreenRect other) =>
        Left < other.Right && other.Left < Right && Top < other.Bottom && other.Top < Bottom;

    public int IntersectionArea(ScreenRect other)
    {
        var left = Math.Max(Left, other.Left);
        var top = Math.Max(Top, other.Top);
        var right = Math.Min(Right, other.Right);
        var bottom = Math.Min(Bottom, other.Bottom);
        return right <= left || bottom <= top ? 0 : (right - left) * (bottom - top);
    }

    public override string ToString() => $"{Left},{Top} {Width}x{Height}";
}

/// <summary>A point in physical screen pixels.</summary>
public readonly record struct ScreenPoint(int X, int Y);

/// <summary>A monitor and its work area, in physical pixels.</summary>
public sealed record MonitorBounds(
    string DeviceName,
    ScreenRect Monitor,
    ScreenRect WorkArea,
    bool IsPrimary);
