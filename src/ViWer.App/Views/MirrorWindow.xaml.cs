using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using ViWer.Core.Calculations;
using ViWer.Core.Interop;
using ViWer.Core.Models;

namespace ViWer.App.Views;

/// <summary>The mirror box: borderless, topmost, resizable, dragged by its surface. Controls live in the overlay.</summary>
public partial class MirrorWindow : Window
{
    private const int WmSizing = 0x0214;
    private const int WmDpiChanged = 0x02E0;

    private HwndSource? _source;
    private ScreenRect? _pendingRect;
    private bool _applyingRect;

    public MirrorWindow()
    {
        InitializeComponent();
        PreviewKeyDown += OnPreviewKeyDown;
    }

    /// <summary>Called for an unmodified key while the mirror has focus. True means the key was used.</summary>
    public Func<Key, bool>? KeyCommand { get; set; }

    public event EventHandler? BoundsChanged;

    public event EventHandler? CloseRequested;

    public event EventHandler? DpiChangedOnMonitor;

    /// <summary>Set by the session before it closes the window itself.</summary>
    public bool AllowClose { get; set; }

    public bool AspectLocked { get; set; }

    public double VisibleAspectRatio { get; set; } = 16.0 / 9.0;

    public nint Handle => _source?.Handle ?? nint.Zero;

    public void ApplyScreenRect(ScreenRect rect)
    {
        _pendingRect = rect;
        if (_source is null)
        {
            return;
        }

        _applyingRect = true;
        try
        {
            WindowInterop.SetRoundedCorners(_source.Handle);
            WindowInterop.TrySetBounds(_source.Handle, rect, topmost: true);
        }
        finally
        {
            _applyingRect = false;
        }
    }

    public void SetAspect(double aspect, bool locked)
    {
        VisibleAspectRatio = aspect <= 0.01 ? 16.0 / 9.0 : aspect;
        AspectLocked = locked;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _source = (HwndSource)PresentationSource.FromVisual(this)!;
        _source.AddHook(WndProc);
        WindowInterop.SetRoundedCorners(_source.Handle);
        if (_pendingRect is { } rect)
        {
            ApplyScreenRect(rect);
        }
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        Focus();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.None &&
            !e.IsRepeat &&
            KeyCommand?.Invoke(e.Key) == true)
        {
            e.Handled = true;
        }
    }

    protected override void OnLocationChanged(EventArgs e)
    {
        base.OnLocationChanged(e);
        if (!_applyingRect)
        {
            BoundsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        if (!_applyingRect)
        {
            BoundsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!AllowClose)
        {
            e.Cancel = true;
            CloseRequested?.Invoke(this, EventArgs.Empty);
        }

        base.OnClosing(e);
    }

    private void OnSurfaceMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || e.ClickCount != 1)
        {
            return;
        }

        try
        {
            // The mirror is view-only, so grabbing anywhere on the picture moves it. WindowChrome
            // has already claimed the 6 px resize border, so this only runs on the client area.
            DragMove();
        }
        catch (InvalidOperationException)
        {
            // DragMove throws if the mouse is released during the call. Nothing to undo.
        }

        BoundsChanged?.Invoke(this, EventArgs.Empty);
    }

    private nint WndProc(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == WmSizing && AspectLocked && VisibleAspectRatio > 0.01)
        {
            var rect = Marshal.PtrToStructure<NativeRect>(lParam);
            var edge = (ResizeEdge)((int)wParam - 1);
            var width = Math.Max(1, rect.Right - rect.Left);
            var height = Math.Max(1, rect.Bottom - rect.Top);
            var (newWidth, newHeight) = AspectMath.EnforceAspect(width, height, VisibleAspectRatio, edge);

            if (edge is ResizeEdge.Left or ResizeEdge.TopLeft or ResizeEdge.BottomLeft)
            {
                rect.Left = rect.Right - newWidth;
            }
            else
            {
                rect.Right = rect.Left + newWidth;
            }

            if (edge is ResizeEdge.Top or ResizeEdge.TopLeft or ResizeEdge.TopRight)
            {
                rect.Top = rect.Bottom - newHeight;
            }
            else
            {
                rect.Bottom = rect.Top + newHeight;
            }

            Marshal.StructureToPtr(rect, lParam, false);
            handled = true;
            return nint.Zero;
        }

        if (message == WmDpiChanged)
        {
            // Let WPF finish its DPI update, then ask the session to realign the overlay.
            Dispatcher.BeginInvoke(() => DpiChangedOnMonitor?.Invoke(this, EventArgs.Empty));
        }

        return nint.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }
}
