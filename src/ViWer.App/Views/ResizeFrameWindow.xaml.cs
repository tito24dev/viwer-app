using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using ViWer.Core.Calculations;
using ViWer.Core.Interop;
using ViWer.Core.Models;

namespace ViWer.App.Views;

public sealed class ResizeRequestEventArgs(ScreenRect bounds) : EventArgs
{
    public ScreenRect Bounds { get; } = bounds;
}

/// <summary>Eight hit zones around a chromeless target. Reports new bounds for the target.</summary>
public partial class ResizeFrameWindow : Window
{
    private const int ThicknessDip = 7;

    private ScreenRect _targetBounds;
    private ScreenRect _startBounds;
    private ScreenPoint _startCursor;
    private ResizeEdge _edge;
    private bool _dragging;
    private bool _aspectLocked;
    private double _aspect = 16.0 / 9.0;
    private int _minWidth = 120;
    private int _minHeight = 80;
    private bool _minimumReported;
    private int _lastSentWidth = -1;
    private int _lastSentHeight = -1;

    public ResizeFrameWindow()
    {
        InitializeComponent();
    }

    public event EventHandler<ResizeRequestEventArgs>? ResizeRequested;

    public event EventHandler? MinimumSizeReached;

    public nint Handle => new WindowInteropHelper(this).Handle;

    public void SetMinimumSize(int width, int height)
    {
        _minWidth = Math.Max(80, width);
        _minHeight = Math.Max(50, height);
    }

    public void SetAspect(bool locked, double aspect)
    {
        _aspectLocked = locked;
        _aspect = aspect > 0.01 ? aspect : 16.0 / 9.0;
    }

    public void TrackTarget(ScreenRect bounds)
    {
        _targetBounds = bounds;
        if (!IsVisible)
        {
            Show();
        }

        var handle = Handle;
        if (handle != nint.Zero)
        {
            WindowInterop.TrySetBounds(handle, bounds, topmost: true);
        }
    }

    public void SetAvailable(bool available)
    {
        if (available)
        {
            if (!IsVisible)
            {
                Show();
            }
        }
        else if (IsVisible)
        {
            Hide();
        }
    }

    public void Shutdown()
    {
        _dragging = false;
        Close();
    }

    private void OnZoneDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || sender is not Border zone)
        {
            return;
        }

        _edge = ParseEdge(zone.Tag as string);
        if (!WindowInterop.TryGetCursorPosition(out _startCursor))
        {
            return;
        }

        _startBounds = _targetBounds;
        _dragging = true;
        _minimumReported = false;
        zone.CaptureMouse();
        e.Handled = true;
    }

    private void OnZoneMove(object sender, MouseEventArgs e)
    {
        if (!_dragging || !WindowInterop.TryGetCursorPosition(out var cursor))
        {
            return;
        }

        var dx = cursor.X - _startCursor.X;
        var dy = cursor.Y - _startCursor.Y;
        var left = _startBounds.Left;
        var top = _startBounds.Top;
        var right = _startBounds.Right;
        var bottom = _startBounds.Bottom;

        if (_edge is ResizeEdge.Left or ResizeEdge.TopLeft or ResizeEdge.BottomLeft)
        {
            left += dx;
        }

        if (_edge is ResizeEdge.Right or ResizeEdge.TopRight or ResizeEdge.BottomRight)
        {
            right += dx;
        }

        if (_edge is ResizeEdge.Top or ResizeEdge.TopLeft or ResizeEdge.TopRight)
        {
            top += dy;
        }

        if (_edge is ResizeEdge.Bottom or ResizeEdge.BottomLeft or ResizeEdge.BottomRight)
        {
            bottom += dy;
        }

        // Left/top edges must not cross the fixed edge.
        left = Math.Min(left, right - 40);
        top = Math.Min(top, bottom - 30);

        var width = Math.Max(40, right - left);
        var height = Math.Max(30, bottom - top);

        var belowMinimum = width < _minWidth || height < _minHeight;
        if (width < _minWidth)
        {
            if (_edge is ResizeEdge.Left or ResizeEdge.TopLeft or ResizeEdge.BottomLeft)
            {
                left = right - _minWidth;
            }

            width = _minWidth;
        }

        if (height < _minHeight)
        {
            if (_edge is ResizeEdge.Top or ResizeEdge.TopLeft or ResizeEdge.TopRight)
            {
                top = bottom - _minHeight;
            }

            height = _minHeight;
        }

        if (belowMinimum && !_minimumReported)
        {
            _minimumReported = true;
            MinimumSizeReached?.Invoke(this, EventArgs.Empty);
        }

        if (_aspectLocked)
        {
            var corner = _edge is ResizeEdge.TopLeft or ResizeEdge.TopRight or ResizeEdge.BottomLeft or ResizeEdge.BottomRight;
            if (corner)
            {
                (width, height) = AspectMath.EnforceAspect(width, height, _aspect, _edge);
                if (_edge is ResizeEdge.TopLeft or ResizeEdge.BottomLeft)
                {
                    left = right - width;
                }
                else
                {
                    right = left + width;
                }

                if (_edge is ResizeEdge.TopLeft or ResizeEdge.TopRight)
                {
                    top = bottom - height;
                }
                else
                {
                    bottom = top + height;
                }
            }
        }

        // Skip unchanged sizes to cut message traffic while the edge is held still.
        if (width == _lastSentWidth && height == _lastSentHeight)
        {
            return;
        }

        _lastSentWidth = width;
        _lastSentHeight = height;
        ResizeRequested?.Invoke(this, new ResizeRequestEventArgs(new ScreenRect(left, top, width, height)));
    }

    private void OnZoneUp(object sender, MouseButtonEventArgs e)
    {
        _dragging = false;
        _lastSentWidth = -1;
        _lastSentHeight = -1;
        if (sender is UIElement element)
        {
            element.ReleaseMouseCapture();
        }
    }

    private static ResizeEdge ParseEdge(string? tag) => tag switch
    {
        "Left" => ResizeEdge.Left,
        "Right" => ResizeEdge.Right,
        "Top" => ResizeEdge.Top,
        "Bottom" => ResizeEdge.Bottom,
        "TopLeft" => ResizeEdge.TopLeft,
        "TopRight" => ResizeEdge.TopRight,
        "BottomLeft" => ResizeEdge.BottomLeft,
        "BottomRight" => ResizeEdge.BottomRight,
        _ => ResizeEdge.Right,
    };
}
