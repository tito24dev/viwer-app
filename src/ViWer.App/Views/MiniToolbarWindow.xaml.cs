using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using ViWer.Core.Abstractions;
using ViWer.Core.Interop;
using ViWer.Core.Models;

namespace ViWer.App.Views;

/// <summary>The pill above a real window. It fades in near the target and out after a short idle time.</summary>
public partial class MiniToolbarWindow : Window
{
    private readonly DispatcherTimer _timer;
    private ScreenRect _target;
    private DateTime _lastNearUtc = DateTime.MinValue;
    private bool _available = true;
    private bool _visible;
    private bool _suppressOpacity;
    private bool _fading;
    private nint _dragWindow;
    private ScreenPoint _lastDragPoint;
    private bool _dragging;
    private DateTime _hintUntilUtc = DateTime.MinValue;

    public MiniToolbarWindow()
    {
        InitializeComponent();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _timer.Tick += OnTick;
    }

    public event EventHandler<double>? OpacityChanged;

    public event EventHandler<bool>? AspectLockChanged;

    public event EventHandler<MediaKeyCommand>? MediaCommand;

    public event EventHandler? StopRequested;

    public event EventHandler? SwitchModeRequested;

    public event EventHandler<(int Dx, int Dy)>? DragDelta;

    public nint Handle => new WindowInteropHelper(this).Handle;

    public void Begin(ScreenRect targetBounds, double dpiScale)
    {
        _target = targetBounds;
        Position(targetBounds, dpiScale);
        Show();
        _timer.Start();
    }

    public void FollowTarget(ScreenRect targetBounds)
    {
        _target = targetBounds;
        Position(targetBounds, GetDpiScale());
    }

    public void SetAvailable(bool available)
    {
        _available = available;
        if (!available)
        {
            FadeOut(immediate: true);
        }
    }

    public void SetOpacityValue(double opacity)
    {
        _suppressOpacity = true;
        try
        {
            OpacitySlider.Value = Math.Clamp(opacity * 100, OpacitySlider.Minimum, OpacitySlider.Maximum);
        }
        finally
        {
            _suppressOpacity = false;
        }
    }

    public void SetAspectLock(bool locked)
    {
        AspectButton.Content = locked ? "\uE72E" : "\uE785";
        AspectButton.ToolTip = locked
            ? "Aspect ratio is locked for ViWer's resize frame"
            : "Lock the aspect ratio for ViWer's resize frame";
    }

    public void SetModeTarget(string description)
    {
        ModeButton.ToolTip = description;
    }

    public void ShowHint(string message, double seconds = 5)
    {
        HintText.Text = message;
        HintPill.Visibility = Visibility.Visible;
        _hintUntilUtc = DateTime.UtcNow.AddSeconds(seconds);
        ShowPill();
    }

    public void Shutdown()
    {
        _timer.Stop();
        _timer.Tick -= OnTick;
        Close();
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (DateTime.UtcNow > _hintUntilUtc && HintPill.Visibility == Visibility.Visible)
        {
            HintPill.Visibility = Visibility.Collapsed;
        }

        if (!_available)
        {
            return;
        }

        if (!WindowInterop.TryGetCursorPosition(out var cursor))
        {
            return;
        }

        var ownRect = WindowInterop.TryGetWindowRect(Handle, out var rect) ? rect : default;
        var nearTarget = _target.Inflate(20).Contains(cursor.X, cursor.Y);
        var nearToolbar = !ownRect.IsEmpty && ownRect.Inflate(4).Contains(cursor.X, cursor.Y);

        if (nearTarget || nearToolbar)
        {
            _lastNearUtc = DateTime.UtcNow;
            ShowPill();
        }
        else if (_visible && DateTime.UtcNow - _lastNearUtc > TimeSpan.FromMilliseconds(1300))
        {
            FadeOut(immediate: false);
        }
    }

    private void ShowPill()
    {
        if (_visible || _fading)
        {
            return;
        }

        _visible = true;
        var animation = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140))
        {
            FillBehavior = FillBehavior.Stop,
        };
        BeginAnimation(OpacityProperty, animation);
        Opacity = 1;
    }

    private void FadeOut(bool immediate)
    {
        if (!_visible)
        {
            return;
        }

        _visible = false;
        if (immediate)
        {
            BeginAnimation(OpacityProperty, null);
            Opacity = 0;
            return;
        }

        _fading = true;
        var animation = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(180))
        {
            FillBehavior = FillBehavior.Stop,
        };
        animation.Completed += (_, _) =>
        {
            _fading = false;
            Opacity = 0;
        };
        BeginAnimation(OpacityProperty, animation);
    }

    private void Position(ScreenRect target, double dpiScale)
    {
        var handle = Handle;
        if (handle == nint.Zero)
        {
            return;
        }

        var width = (int)Math.Round(490 * dpiScale);
        var height = (int)Math.Round(86 * dpiScale);
        var x = target.Left + ((target.Width - width) / 2);
        var y = target.Top - height + (int)Math.Round(8 * dpiScale);

        var monitor = MonitorInterop.GetMonitors()
            .FirstOrDefault(m => m.WorkArea.Contains(target.Left + (target.Width / 2), target.Top));
        if (monitor is not null)
        {
            if (y < monitor.WorkArea.Top + 4)
            {
                y = target.Top + (int)Math.Round(6 * dpiScale);
            }

            x = Math.Clamp(x, monitor.WorkArea.Left + 4, Math.Max(monitor.WorkArea.Left + 4, monitor.WorkArea.Right - width - 4));
        }

        WindowInterop.TrySetBounds(handle, new ScreenRect(x, y, width, height), topmost: true);
    }

    private double GetDpiScale()
    {
        var handle = Handle;
        return handle == nint.Zero ? 1.0 : MonitorInterop.GetDpiScale(handle);
    }

    private void OnOpacityChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressOpacity)
        {
            return;
        }

        OpacityChanged?.Invoke(this, e.NewValue / 100.0);
    }

    private void OnAspectToggle(object sender, RoutedEventArgs e)
    {
        var locked = AspectButton.Content as string != "\uE72E";
        SetAspectLock(locked);
        AspectLockChanged?.Invoke(this, locked);
    }

    private void OnPrevious(object sender, RoutedEventArgs e) =>
        MediaCommand?.Invoke(this, MediaKeyCommand.PreviousTrack);

    private void OnPlayPause(object sender, RoutedEventArgs e) =>
        MediaCommand?.Invoke(this, MediaKeyCommand.PlayPause);

    private void OnNext(object sender, RoutedEventArgs e) =>
        MediaCommand?.Invoke(this, MediaKeyCommand.NextTrack);

    private void OnSwitchMode(object sender, RoutedEventArgs e) =>
        SwitchModeRequested?.Invoke(this, EventArgs.Empty);

    private void OnStop(object sender, RoutedEventArgs e) =>
        StopRequested?.Invoke(this, EventArgs.Empty);

    private void OnDragStart(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left)
        {
            return;
        }

        _dragWindow = Handle;
        _dragging = WindowInterop.TryGetCursorPosition(out _lastDragPoint);
        if (_dragging)
        {
            DragHandle.CaptureMouse();
        }
    }

    private void OnDragMove(object sender, MouseEventArgs e)
    {
        if (!_dragging || !WindowInterop.TryGetCursorPosition(out var point))
        {
            return;
        }

        var dx = point.X - _lastDragPoint.X;
        var dy = point.Y - _lastDragPoint.Y;
        if (dx == 0 && dy == 0)
        {
            return;
        }

        _lastDragPoint = point;
        DragDelta?.Invoke(this, (dx, dy));
    }

    private void OnDragEnd(object sender, MouseButtonEventArgs e)
    {
        _dragging = false;
        DragHandle.ReleaseMouseCapture();
    }
}
