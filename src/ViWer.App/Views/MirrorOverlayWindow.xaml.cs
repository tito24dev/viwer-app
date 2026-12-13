using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using ViWer.Core.Abstractions;
using ViWer.Core.Interop;
using ViWer.Core.Models;

namespace ViWer.App.Views;

/// <summary>Transparent window over the mirror's client area. All mirror controls live here, never over the thumbnail.</summary>
public partial class MirrorOverlayWindow : Window
{
    private const double CropHandleSize = 9;
    private const double CropGrabRadius = 12;
    private const double TopStripHeight = 110;
    private static readonly TimeSpan IdleHideDelay = TimeSpan.FromMilliseconds(2400);
    private static readonly TimeSpan LeaveHideDelay = TimeSpan.FromMilliseconds(700);

    private readonly DispatcherTimer _toolbarTimer;
    private readonly List<Rectangle> _handles = new();
    private bool _toolbarShown;
    private bool _toolbarBlocked;
    private bool _topmost = true;
    private bool _blockedButtonShown;
    private DateTime _lastActivityUtc = DateTime.UtcNow;
    private DateTime? _leftTopUtc;
    private Point _lastCursor;
    private bool _cursorSeen;
    private bool _statusVisible;
    private bool _suppressOpacity;
    private SourceSizeInfo _cropSource;
    private bool _cropActive;
    private Rect _cropRect;
    private CropDrag _drag;
    private Point _dragStart;
    private Rect _dragStartRect;
    private DateTime _toolbarHintUntilUtc = DateTime.MinValue;

    public MirrorOverlayWindow()
    {
        InitializeComponent();
        _toolbarTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _toolbarTimer.Tick += OnToolbarTimer;
        _toolbarTimer.Start();
    }

    private enum CropDrag
    {
        None,
        New,
        Move,
        Left,
        Right,
        Top,
        Bottom,
        TopLeft,
        TopRight,
        BottomLeft,
        BottomRight,
    }

    public event EventHandler<MediaKeyCommand>? MediaCommand;

    public event EventHandler<double>? OpacityChanged;

    public event EventHandler<bool>? AspectLockChanged;

    public event EventHandler? StopRequested;

    public event EventHandler? ShowOriginalRequested;

    public event EventHandler? SwitchModeRequested;

    public event EventHandler? LayoutsRequested;

    public event EventHandler? CropCompleted;

    public event EventHandler? CropCancelled;

    public event EventHandler? StatusPrimaryClicked;

    public event EventHandler? StatusSecondaryClicked;

    public event EventHandler? ReCropRequested;

    public event EventHandler? IgnoreMisalignmentRequested;

    public event EventHandler<bool>? TopmostToggleRequested;

    /// <summary>Called for an unmodified key while the overlay has focus. True means the key was used.</summary>
    public Func<Key, bool>? KeyCommand { get; set; }

    public nint Handle => new WindowInteropHelper(this).Handle;

    public CropFraction? PendingCrop { get; private set; }

    /// <summary>Moves/resizes the overlay to cover the mirror's client rectangle in physical pixels.</summary>
    public void FollowMirror(ScreenRect clientRect)
    {
        var handle = Handle;
        if (handle != nint.Zero)
        {
            WindowInterop.TrySetBounds(handle, clientRect, topmost: true);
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
            ? "Aspect ratio locked. Click to unlock."
            : "Lock the aspect ratio of the visible area";
    }

    public void SetModeTargetText(string tooltip) => ModeButton.ToolTip = tooltip;

    /// <summary>Shows the current topmost state on the pin button.</summary>
    public void SetTopmost(bool topmost)
    {
        _topmost = topmost;
        TopmostButton.Content = topmost ? "\uE718" : "\uE77A";
        TopmostButton.ToolTip = topmost
            ? "Keep this box on top: on. Click to turn it off."
            : "Keep this box on top: off. Click to turn it on.";
    }

    private void OnTopmostToggle(object sender, RoutedEventArgs e)
    {
        _topmost = !_topmost;
        SetTopmost(_topmost);
        TopmostToggleRequested?.Invoke(this, _topmost);
    }

    public void ShowHint(string message, double seconds = 0)
    {
        ToolbarHint.Text = message;
        ToolbarHint.Visibility = Visibility.Visible;
        _toolbarHintUntilUtc = DateTime.UtcNow.AddSeconds(seconds <= 0 ? 5 : seconds);
        ShowToolbar();
    }

    public void ShowToolbar()
    {
        if (_toolbarBlocked || _statusVisible || _cropActive)
        {
            return;
        }

        HideBlockedButton();
        if (_toolbarShown)
        {
            return;
        }

        _toolbarShown = true;
        Toolbar.Visibility = Visibility.Visible;
        Toolbar.BeginAnimation(OpacityProperty, null);
        Toolbar.Opacity = 0;

        // HoldEnd keeps the final opacity. Stop would snap back to 0.
        Toolbar.BeginAnimation(
            OpacityProperty,
            new DoubleAnimation(0, 0.98, TimeSpan.FromMilliseconds(130)));
    }

    public void HideToolbar()
    {
        if (!_toolbarShown)
        {
            return;
        }

        _toolbarShown = false;
        Toolbar.BeginAnimation(OpacityProperty, null);
        Toolbar.Opacity = 0;
        Toolbar.Visibility = Visibility.Collapsed;
    }

    private void ShowBlockedButton()
    {
        if (_blockedButtonShown)
        {
            return;
        }

        _blockedButtonShown = true;
        BlockedButton.Visibility = Visibility.Visible;
    }

    private void HideBlockedButton()
    {
        if (!_blockedButtonShown)
        {
            return;
        }

        _blockedButtonShown = false;
        BlockedButton.Visibility = Visibility.Collapsed;
    }

    public void ShowStatus(string title, string? message, string? primary, string? secondary)
    {
        StatusTitle.Text = title;
        StatusMessage.Text = message ?? string.Empty;
        StatusMessage.Visibility = string.IsNullOrWhiteSpace(message) ? Visibility.Collapsed : Visibility.Visible;
        StatusPrimary.Content = primary;
        StatusPrimary.Visibility = primary is null ? Visibility.Collapsed : Visibility.Visible;
        StatusSecondary.Content = secondary;
        StatusSecondary.Visibility = secondary is null ? Visibility.Collapsed : Visibility.Visible;
        StatusCard.Visibility = Visibility.Visible;
        _statusVisible = true;
        HideToolbar();
        HideBlockedButton();
    }

    public void HideStatus()
    {
        StatusCard.Visibility = Visibility.Collapsed;
        _statusVisible = false;
    }

    public void ShowMisalignment(bool visible) =>
        MisalignBadge.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

    public void OpenLayoutsMenu(ContextMenu menu)
    {
        menu.PlacementTarget = LayoutsButton;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    public void BeginCrop(CropFraction? crop, SourceSizeInfo sourceSize)
    {
        _cropSource = sourceSize;
        _cropActive = true;
        PendingCrop = null;
        CropLayer.Visibility = Visibility.Visible;
        CropInfoPill.Visibility = Visibility.Visible;
        HideToolbar();
        HideBlockedButton();

        var width = ActualWidth <= 0 ? Width : ActualWidth;
        var height = ActualHeight <= 0 ? Height : ActualHeight;
        var fraction = (crop ?? CropFraction.Full).Normalized();
        _cropRect = new Rect(
            fraction.Left * width,
            fraction.Top * height,
            Math.Max(24, fraction.WidthFraction * width),
            Math.Max(24, fraction.HeightFraction * height));

        // If the crop is full, start with a small inset so the user sees a box immediately.
        if (fraction.IsFull)
        {
            _cropRect = new Rect(width * 0.08, height * 0.08, width * 0.84, height * 0.84);
        }

        EnsureHandles();
        UpdateCropVisuals();

        Activate();
        Focus();
        Keyboard.Focus(this);
    }

    public void EndCrop()
    {
        _cropActive = false;
        _drag = CropDrag.None;
        ReleaseMouseCapture();
        CropLayer.Visibility = Visibility.Collapsed;
    }

    public void SetCropInfo(string text) => CropInfo.Text = text;

    private void OnToolbarTimer(object? sender, EventArgs e)
    {
        if (_cropActive || _statusVisible)
        {
            return;
        }

        if (DateTime.UtcNow > _toolbarHintUntilUtc && ToolbarHint.Visibility == Visibility.Visible)
        {
            ToolbarHint.Visibility = Visibility.Collapsed;
        }

        if (!WindowInterop.TryGetCursorPosition(out var cursor))
        {
            return;
        }

        var local = PointFromScreen(new Point(cursor.X, cursor.Y));
        var inTopStrip = local.Y >= 0 && local.Y <= TopStripHeight && local.X >= 0 && local.X <= ActualWidth;
        var moved = !_cursorSeen ||
                    Math.Abs(local.X - _lastCursor.X) > 0.75 ||
                    Math.Abs(local.Y - _lastCursor.Y) > 0.75;
        _cursorSeen = true;
        _lastCursor = local;

        if (inTopStrip && moved)
        {
            _lastActivityUtc = DateTime.UtcNow;
        }

        var overToolbar = IsOver(Toolbar, local);
        var overBlockedButton = IsOver(BlockedButton, local);
        if (inTopStrip || overToolbar || overBlockedButton)
        {
            _leftTopUtc = null;
        }
        else
        {
            _leftTopUtc ??= DateTime.UtcNow;
        }

        var idle = DateTime.UtcNow - _lastActivityUtc;
        var leftFor = _leftTopUtc is { } left ? DateTime.UtcNow - left : TimeSpan.Zero;

        if (_toolbarBlocked)
        {
            HideToolbar();
            var showLock = inTopStrip && (moved || idle < IdleHideDelay || overBlockedButton);
            if (showLock)
            {
                ShowBlockedButton();
            }
            else
            {
                HideBlockedButton();
            }

            return;
        }

        HideBlockedButton();

        if (overToolbar)
        {
            ShowToolbar();
            return;
        }

        if (inTopStrip && (moved || idle < IdleHideDelay))
        {
            ShowToolbar();
            return;
        }

        if (_toolbarShown && (leftFor > LeaveHideDelay || idle > IdleHideDelay))
        {
            HideToolbar();
        }
    }

    private bool IsOver(FrameworkElement element, Point windowPoint)
    {
        if (element.Visibility != Visibility.Visible || element.ActualWidth <= 0 || element.ActualHeight <= 0)
        {
            return false;
        }

        try
        {
            var origin = element.TranslatePoint(new Point(0, 0), Root);
            return new Rect(origin, new Size(element.ActualWidth, element.ActualHeight)).Contains(windowPoint);
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private void OnBlockToolbar(object sender, RoutedEventArgs e)
    {
        _toolbarBlocked = true;
        _lastActivityUtc = DateTime.UtcNow;
        HideToolbar();
        ShowBlockedButton();
    }

    private void OnUnblockToolbar(object sender, RoutedEventArgs e)
    {
        _toolbarBlocked = false;
        _lastActivityUtc = DateTime.UtcNow;
        HideBlockedButton();
        ShowToolbar();
    }

    private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        Toolbar.MaxWidth = Math.Max(180, ActualWidth - 16);
        CropInfoPill.MaxWidth = Math.Max(120, ActualWidth - 20);
        StatusCard.MaxWidth = Math.Max(200, ActualWidth - 24);
        if (_cropActive)
        {
            _cropRect = ClampRect(_cropRect, ActualWidth, ActualHeight);
            UpdateCropVisuals();
        }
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

    private void OnCrop(object sender, RoutedEventArgs e) =>
        ReCropRequested?.Invoke(this, EventArgs.Empty);

    private void OnLayouts(object sender, RoutedEventArgs e) =>
        LayoutsRequested?.Invoke(this, EventArgs.Empty);

    private void OnSwitchMode(object sender, RoutedEventArgs e) =>
        SwitchModeRequested?.Invoke(this, EventArgs.Empty);

    private void OnShowOriginal(object sender, RoutedEventArgs e) =>
        ShowOriginalRequested?.Invoke(this, EventArgs.Empty);

    private void OnStop(object sender, RoutedEventArgs e) =>
        StopRequested?.Invoke(this, EventArgs.Empty);

    private void OnPrevious(object sender, RoutedEventArgs e) =>
        MediaCommand?.Invoke(this, MediaKeyCommand.PreviousTrack);

    private void OnPlayPause(object sender, RoutedEventArgs e) =>
        MediaCommand?.Invoke(this, MediaKeyCommand.PlayPause);

    private void OnNext(object sender, RoutedEventArgs e) =>
        MediaCommand?.Invoke(this, MediaKeyCommand.NextTrack);

    private void OnStatusPrimary(object sender, RoutedEventArgs e) =>
        StatusPrimaryClicked?.Invoke(this, EventArgs.Empty);

    private void OnStatusSecondary(object sender, RoutedEventArgs e) =>
        StatusSecondaryClicked?.Invoke(this, EventArgs.Empty);

    private void OnRecrop(object sender, RoutedEventArgs e) =>
        ReCropRequested?.Invoke(this, EventArgs.Empty);

    private void OnIgnoreMisalignment(object sender, RoutedEventArgs e) =>
        IgnoreMisalignmentRequested?.Invoke(this, EventArgs.Empty);

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!_cropActive)
        {
            if (Keyboard.Modifiers == ModifierKeys.None &&
                !e.IsRepeat &&
                KeyCommand?.Invoke(e.Key) == true)
            {
                e.Handled = true;
            }

            return;
        }

        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            if (TryBuildCrop(out var crop))
            {
                PendingCrop = crop;
                EndCrop();
                CropCompleted?.Invoke(this, EventArgs.Empty);
            }
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            EndCrop();
            CropCancelled?.Invoke(this, EventArgs.Empty);
        }
        else if (e.Key == Key.R && Keyboard.Modifiers == ModifierKeys.None)
        {
            e.Handled = true;
            _cropRect = new Rect(0, 0, ActualWidth, ActualHeight);
            UpdateCropVisuals();
        }
    }

    private bool TryBuildCrop(out CropFraction crop)
    {
        crop = CropFraction.Full;
        if (ActualWidth <= 0 || ActualHeight <= 0 || _cropRect.Width < 8 || _cropRect.Height < 8)
        {
            return false;
        }

        crop = new CropFraction(
            _cropRect.Left / ActualWidth,
            _cropRect.Top / ActualHeight,
            _cropRect.Right / ActualWidth,
            _cropRect.Bottom / ActualHeight).Normalized();
        return true;
    }

    private void EnsureHandles()
    {
        if (_handles.Count > 0)
        {
            return;
        }

        for (var i = 0; i < 8; i++)
        {
            var handle = new Rectangle
            {
                Width = CropHandleSize,
                Height = CropHandleSize,
                Fill = Brushes.White,
                Stroke = new SolidColorBrush(Color.FromRgb(0x4C, 0xC2, 0xFF)),
                StrokeThickness = 1,
                IsHitTestVisible = false,
            };
            _handles.Add(handle);
            CropCanvas.Children.Add(handle);
        }
    }

    private void UpdateCropVisuals()
    {
        if (ActualWidth <= 0 || ActualHeight <= 0)
        {
            return;
        }

        var crop = _cropRect;
        SetRect(DimTop, 0, 0, ActualWidth, crop.Top);
        SetRect(DimBottom, 0, crop.Bottom, ActualWidth, Math.Max(0, ActualHeight - crop.Bottom));
        SetRect(DimLeft, 0, crop.Top, crop.Left, crop.Height);
        SetRect(DimRight, crop.Right, crop.Top, Math.Max(0, ActualWidth - crop.Right), crop.Height);
        SetRect(CropSelection, crop.Left, crop.Top, crop.Width, crop.Height);

        var half = CropHandleSize / 2;
        var points = new[]
        {
            new Point(crop.Left, crop.Top),
            new Point(crop.Right, crop.Top),
            new Point(crop.Left, crop.Bottom),
            new Point(crop.Right, crop.Bottom),
            new Point(crop.Left + (crop.Width / 2), crop.Top),
            new Point(crop.Right, crop.Top + (crop.Height / 2)),
            new Point(crop.Left + (crop.Width / 2), crop.Bottom),
            new Point(crop.Left, crop.Top + (crop.Height / 2)),
        };

        for (var i = 0; i < _handles.Count && i < points.Length; i++)
        {
            Canvas.SetLeft(_handles[i], points[i].X - half);
            Canvas.SetTop(_handles[i], points[i].Y - half);
        }

        if (_cropSource.Width > 0 && _cropSource.Height > 0)
        {
            var pixelWidth = Math.Max(1, (int)Math.Round(crop.Width / ActualWidth * _cropSource.Width));
            var pixelHeight = Math.Max(1, (int)Math.Round(crop.Height / ActualHeight * _cropSource.Height));
            CropInfo.Text = $"{pixelWidth} x {pixelHeight}  -  {RatioText(pixelWidth, pixelHeight)}";
        }
        else
        {
            CropInfo.Text = "Select the part to keep";
        }
    }

    private static string RatioText(int width, int height)
    {
        var divisor = Gcd(width, height);
        var w = width / divisor;
        var h = height / divisor;
        if (w > 40 || h > 40)
        {
            return $"{(double)width / height:0.##}:1";
        }

        return $"{w}:{h}";
    }

    private static int Gcd(int a, int b)
    {
        while (b != 0)
        {
            (a, b) = (b, a % b);
        }

        return Math.Max(1, a);
    }

    private static void SetRect(FrameworkElement element, double x, double y, double width, double height)
    {
        Canvas.SetLeft(element, x);
        Canvas.SetTop(element, y);
        element.Width = Math.Max(0, width);
        element.Height = Math.Max(0, height);
    }

    private void OnCropDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left)
        {
            return;
        }

        _dragStart = e.GetPosition(CropCanvas);
        _dragStartRect = _cropRect;
        _drag = HitTestCrop(_dragStart);
        if (_drag == CropDrag.New)
        {
            _cropRect = new Rect(_dragStart, new Size(0, 0));
        }

        CropCanvas.CaptureMouse();
        e.Handled = true;
    }

    private void OnCropMove(object sender, MouseEventArgs e)
    {
        var point = e.GetPosition(CropCanvas);
        if (_drag == CropDrag.None)
        {
            CropCanvas.Cursor = CursorFor(_dragStart, point);
            return;
        }

        var dx = point.X - _dragStart.X;
        var dy = point.Y - _dragStart.Y;
        var rect = _dragStartRect;

        switch (_drag)
        {
            case CropDrag.New:
                _cropRect = new Rect(
                    Math.Min(_dragStart.X, point.X),
                    Math.Min(_dragStart.Y, point.Y),
                    Math.Abs(dx),
                    Math.Abs(dy));
                break;
            case CropDrag.Move:
                _cropRect = new Rect(rect.Left + dx, rect.Top + dy, rect.Width, rect.Height);
                break;
            case CropDrag.Left:
                _cropRect = new Rect(rect.Left + dx, rect.Top, rect.Width - dx, rect.Height);
                break;
            case CropDrag.Right:
                _cropRect = new Rect(rect.Left, rect.Top, rect.Width + dx, rect.Height);
                break;
            case CropDrag.Top:
                _cropRect = new Rect(rect.Left, rect.Top + dy, rect.Width, rect.Height - dy);
                break;
            case CropDrag.Bottom:
                _cropRect = new Rect(rect.Left, rect.Top, rect.Width, rect.Height + dy);
                break;
            case CropDrag.TopLeft:
                _cropRect = new Rect(rect.Left + dx, rect.Top + dy, rect.Width - dx, rect.Height - dy);
                break;
            case CropDrag.TopRight:
                _cropRect = new Rect(rect.Left, rect.Top + dy, rect.Width + dx, rect.Height - dy);
                break;
            case CropDrag.BottomLeft:
                _cropRect = new Rect(rect.Left + dx, rect.Top, rect.Width - dx, rect.Height + dy);
                break;
            case CropDrag.BottomRight:
                _cropRect = new Rect(rect.Left, rect.Top, rect.Width + dx, rect.Height + dy);
                break;
        }

        _cropRect = ClampRect(_cropRect, ActualWidth, ActualHeight);
        UpdateCropVisuals();
    }

    private void OnCropUp(object sender, MouseButtonEventArgs e)
    {
        if (_drag != CropDrag.None)
        {
            CropCanvas.ReleaseMouseCapture();
            _drag = CropDrag.None;
            UpdateCropVisuals();
        }
    }

    private CropDrag HitTestCrop(Point point)
    {
        var rect = _cropRect;
        var nearLeft = Math.Abs(point.X - rect.Left) <= CropGrabRadius;
        var nearRight = Math.Abs(point.X - rect.Right) <= CropGrabRadius;
        var nearTop = Math.Abs(point.Y - rect.Top) <= CropGrabRadius;
        var nearBottom = Math.Abs(point.Y - rect.Bottom) <= CropGrabRadius;

        if (nearLeft && nearTop)
        {
            return CropDrag.TopLeft;
        }

        if (nearRight && nearTop)
        {
            return CropDrag.TopRight;
        }

        if (nearLeft && nearBottom)
        {
            return CropDrag.BottomLeft;
        }

        if (nearRight && nearBottom)
        {
            return CropDrag.BottomRight;
        }

        if (nearLeft)
        {
            return CropDrag.Left;
        }

        if (nearRight)
        {
            return CropDrag.Right;
        }

        if (nearTop)
        {
            return CropDrag.Top;
        }

        if (nearBottom)
        {
            return CropDrag.Bottom;
        }

        if (rect.Contains(point))
        {
            return CropDrag.Move;
        }

        return CropDrag.New;
    }

    private Cursor CursorFor(Point start, Point current)
    {
        var mode = HitTestCrop(start);
        return mode switch
        {
            CropDrag.TopLeft or CropDrag.BottomRight => Cursors.SizeNWSE,
            CropDrag.TopRight or CropDrag.BottomLeft => Cursors.SizeNESW,
            CropDrag.Left or CropDrag.Right => Cursors.SizeWE,
            CropDrag.Top or CropDrag.Bottom => Cursors.SizeNS,
            CropDrag.Move => Cursors.SizeAll,
            _ => Cursors.Cross,
        };
    }

    private static Rect ClampRect(Rect rect, double width, double height)
    {
        var w = Math.Clamp(rect.Width, 0, Math.Max(0, width));
        var h = Math.Clamp(rect.Height, 0, Math.Max(0, height));
        var x = Math.Clamp(rect.X, 0, Math.Max(0, width - w));
        var y = Math.Clamp(rect.Y, 0, Math.Max(0, height - h));
        return new Rect(x, y, w, h);
    }
}
