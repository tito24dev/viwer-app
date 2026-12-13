using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using ViWer.Core.Abstractions;
using ViWer.Core.Interop;
using ViWer.Core.Models;
using static ViWer.Core.Interop.NativeMethods;

namespace ViWer.Core.Services;

/// <summary>Captures, applies and restores Real Window mode changes.</summary>
public sealed class WindowController : IWindowController
{
    private readonly SerializedWindowDispatcher _dispatcher;
    private readonly ILogger<WindowController> _logger;

    public WindowController(SerializedWindowDispatcher dispatcher, ILogger<WindowController> logger)
    {
        _dispatcher = dispatcher;
        _logger = logger;
    }

    public WindowSnapshot Capture(nint handle)
    {
        if (!WindowInterop.IsWindow(handle))
        {
            throw new ViwerException("The window closed before ViWer could read it.");
        }

        var processId = WindowInterop.GetProcessId(handle);
        if (processId <= 0)
        {
            throw new ViwerException("ViWer could not identify the window's process.");
        }

        ProcessInterop.TryGetExecutablePath(processId, out var path, out _);
        var (style, exStyle) = WindowInterop.GetStyles(handle);
        WindowInterop.TryGetWindowRect(handle, out var windowRect);
        WindowInterop.TryGetExtendedFrameBounds(handle, out var frameBounds);
        var hasPlacement = WindowInterop.TryGetPlacement(handle, out var placement);
        var monitor = MonitorInterop.GetMonitorForWindow(handle);

        if (!hasPlacement)
        {
            _logger.LogWarning("GetWindowPlacement failed for 0x{Handle:X} (error {Error}); geometry only.", handle, Marshal.GetLastWin32Error());
        }

        var hasLayered = WindowInterop.TryGetLayered(handle, out var key, out var alpha, out var flags);

        return new WindowSnapshot
        {
            Handle = handle,
            ProcessId = processId,
            ExecutablePath = path,
            AppName = ProcessInterop.TryGetFriendlyName(path),
            Title = WindowInterop.GetTitle(handle),
            Style = style,
            ExStyle = exStyle,
            WindowRect = windowRect,
            ExtendedFrameBounds = frameBounds,
            Placement = placement,
            IsTopmost = (exStyle & WS_EX_TOPMOST) != 0,
            IsLayered = (exStyle & WS_EX_LAYERED) != 0,
            HasLayeredAttributes = hasLayered,
            LayeredAlpha = hasLayered ? alpha : (byte)255,
            LayeredFlags = hasLayered ? flags : 0,
            MonitorDeviceName = monitor?.DeviceName,
            DpiScale = MonitorInterop.GetDpiScale(handle),
        };
    }

    public Task<RealWindowApplyResult> ApplyRealWindowAsync(
        WindowSnapshot snapshot,
        RealWindowOptions options,
        CancellationToken cancellationToken = default) =>
        _dispatcher.RunAsync(
            snapshot.Handle,
            () => ApplyCore(snapshot, options),
            cancellationToken);

    private RealWindowApplyResult ApplyCore(WindowSnapshot snapshot, RealWindowOptions options)
    {
        var handle = snapshot.Handle;
        EnsureSameWindow(snapshot);

        if (WindowInterop.IsMinimized(handle))
        {
            WindowInterop.RestoreWithoutActivation(handle);
        }
        else if (WindowInterop.IsMaximized(handle))
        {
            if (WindowInterop.TryGetPlacement(handle, out var placement))
            {
                placement.ShowCommand = SW_SHOWNOACTIVATE;
                WindowInterop.SetPlacement(handle, placement);
            }
        }

        var warning = (string?)null;
        var approach = ChromelessApproach.None;

        if (options.Chromeless)
        {
            (approach, warning) = ApplyChromeless(handle, snapshot);
        }

        if (options.Topmost)
        {
            if (!WindowInterop.TrySetTopmost(handle, true))
            {
                _logger.LogWarning("SetWindowPos(TOPMOST) failed for 0x{Handle:X}: {Error}", handle, Marshal.GetLastWin32Error());
                warning ??= "Windows did not let ViWer keep this window on top. The app may reset its own z-order.";
            }
        }

        var opacityApplied = false;
        if (options.Opacity < 0.999)
        {
            var result = ApplyOpacityCore(handle, options.Opacity);
            opacityApplied = result.Applied;
            warning = Combine(warning, result.Warning);
        }

        _logger.LogInformation(
            "Real Window mode applied to 0x{Handle:X} '{Title}': chromeless={Approach}, topmost={Topmost}, opacity={Opacity}.",
            handle,
            snapshot.Title,
            approach,
            options.Topmost,
            options.Opacity);

        return new RealWindowApplyResult(approach, warning, opacityApplied);
    }

    private (ChromelessApproach Approach, string? Warning) ApplyChromeless(nint handle, WindowSnapshot snapshot)
    {
        var (style, exStyle) = WindowInterop.GetStyles(handle);
        var trimmed = (style & ~(WS_CAPTION | WS_SYSMENU)) | WS_THICKFRAME;

        if (trimmed == style)
        {
            return (ChromelessApproach.StyleTrim, null);
        }

        WindowInterop.SetWindowLongPtr(handle, GWL_STYLE, (nint)trimmed);
        WindowInterop.SetWindowLongPtr(handle, GWL_EXSTYLE, exStyle);

        // FRAMECHANGED makes Windows recompute the non-client area after the style change.
        if (!NativeMethods.SetWindowPos(
                handle,
                nint.Zero,
                0,
                0,
                0,
                0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED))
        {
            var error = Marshal.GetLastWin32Error();
            _logger.LogWarning("FRAMECHANGED failed for 0x{Handle:X}: {Error}", handle, error);
        }

        if (HasUsableResizeBorder(handle))
        {
            return (ChromelessApproach.StyleTrim, null);
        }

        return (
            ChromelessApproach.ExternalFrame,
            "This app has no usable resize border after the frame was removed. ViWer draws its own resize frame and drag handle.");
    }

    /// <summary>At least 3 px of frame on each side means the native resize edges still work.</summary>
    private static bool HasUsableResizeBorder(nint handle)
    {
        if (!WindowInterop.TryGetWindowRect(handle, out var window) ||
            !WindowInterop.TryGetClientRectOnScreen(handle, out var client))
        {
            return false;
        }

        var left = client.Left - window.Left;
        var top = client.Top - window.Top;
        var right = window.Right - client.Right;
        var bottom = window.Bottom - client.Bottom;
        return left >= 3 && top >= 3 && right >= 3 && bottom >= 3;
    }

    public Task RestoreAsync(WindowSnapshot snapshot, CancellationToken cancellationToken = default) =>
        _dispatcher.RunAsync(snapshot.Handle, () => RestoreCore(snapshot), cancellationToken);

    public void RestoreSynchronously(WindowSnapshot snapshot) => RestoreCore(snapshot);

    private void RestoreCore(WindowSnapshot snapshot)
    {
        var handle = snapshot.Handle;
        if (!WindowInterop.IsWindow(handle))
        {
            _logger.LogInformation("Window 0x{Handle:X} is gone; nothing to restore.", handle);
            return;
        }

        if (WindowInterop.GetProcessId(handle) != snapshot.ProcessId)
        {
            _logger.LogWarning("Handle 0x{Handle:X} now belongs to another process; restore skipped.", handle);
            return;
        }

        // Restore styles first: SetPlacement recalculates the frame from WS_THICKFRAME.
        WindowInterop.SetWindowLongPtr(handle, GWL_STYLE, (nint)snapshot.Style);
        WindowInterop.SetWindowLongPtr(handle, GWL_EXSTYLE, (nint)snapshot.ExStyle);

        if (snapshot.IsLayered && snapshot.HasLayeredAttributes)
        {
            NativeMethods.SetLayeredWindowAttributes(handle, 0, snapshot.LayeredAlpha, snapshot.LayeredFlags);
        }

        try
        {
            WindowInterop.SetPlacement(handle, snapshot.Placement);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not restore the saved placement of 0x{Handle:X}.", handle);
        }

        var placement = snapshot.Placement;
        var wasMaximizedOrMinimized = placement.ShowCommand is SW_SHOWMAXIMIZED or SW_SHOWMINIMIZED or SW_SHOWMINNOACTIVE;
        if (!wasMaximizedOrMinimized)
        {
            NativeMethods.SetWindowPos(
                handle,
                snapshot.IsTopmost ? HWND_TOPMOST : HWND_NOTOPMOST,
                snapshot.WindowRect.Left,
                snapshot.WindowRect.Top,
                snapshot.WindowRect.Width,
                snapshot.WindowRect.Height,
                SWP_NOACTIVATE | SWP_FRAMECHANGED | SWP_NOOWNERZORDER);
        }
        else
        {
            WindowInterop.TrySetTopmost(handle, snapshot.IsTopmost);
        }

        if (!snapshot.IsLayered)
        {
            var (_, currentEx) = WindowInterop.GetStyles(handle);
            if ((currentEx & WS_EX_LAYERED) != 0)
            {
                WindowInterop.RemoveLayered(handle, removeStyle: true);
            }
        }

        _logger.LogInformation("Window 0x{Handle:X} '{Title}' restored.", handle, snapshot.Title);
    }

    public Task SetBoundsAsync(nint handle, ScreenRect bounds, bool topmost, CancellationToken cancellationToken = default) =>
        _dispatcher.RunAsync(
            handle,
            () =>
            {
                if (!WindowInterop.TrySetBounds(handle, bounds, topmost))
                {
                    var error = Marshal.GetLastWin32Error();
                    throw new ViwerException($"Windows refused to move the window (error {error}).");
                }
            },
            cancellationToken);

    public Task SetTopmostAsync(nint handle, bool topmost, CancellationToken cancellationToken = default) =>
        _dispatcher.RunAsync(
            handle,
            () =>
            {
                if (!WindowInterop.TrySetTopmost(handle, topmost))
                {
                    var error = Marshal.GetLastWin32Error();
                    throw new ViwerException($"Windows refused to change the topmost state (error {error}).");
                }
            },
            cancellationToken);

    public Task<OpacityResult> SetOpacityAsync(nint handle, double opacity, CancellationToken cancellationToken = default) =>
        _dispatcher.RunAsync(
            handle,
            () =>
            {
                var (_, exStyle) = WindowInterop.GetStyles(handle);
                var alreadyLayered = (exStyle & WS_EX_LAYERED) != 0;
                if (opacity >= 0.999 && !alreadyLayered)
                {
                    return new OpacityResult(false, null);
                }

                return ApplyOpacityCore(handle, opacity);
            },
            cancellationToken);

    private OpacityResult ApplyOpacityCore(nint handle, double opacity)
    {
        var (_, exStyle) = WindowInterop.GetStyles(handle);
        var addedLayered = (exStyle & WS_EX_LAYERED) == 0;
        if (addedLayered)
        {
            WindowInterop.SetWindowLongPtr(handle, GWL_EXSTYLE, (nint)(exStyle | WS_EX_LAYERED));
        }

        var clamped = System.Math.Clamp(opacity, 0.15, 1.0);
        var result = WindowInterop.ApplyOpacity(handle, clamped, addedLayered);
        if (!result.Applied)
        {
            _logger.LogWarning("Opacity failed for 0x{Handle:X}: {Warning}", handle, result.Warning);
        }

        return result;
    }

    private static void EnsureSameWindow(WindowSnapshot snapshot)
    {
        if (!WindowInterop.IsWindow(snapshot.Handle))
        {
            throw new ViwerException("The window closed before ViWer could change it.");
        }

        if (WindowInterop.GetProcessId(snapshot.Handle) != snapshot.ProcessId)
        {
            throw new ViwerException("The window closed and its handle was reused by another app. ViWer will not change it.");
        }
    }

    private static string? Combine(string? first, string? second)
    {
        if (string.IsNullOrWhiteSpace(first))
        {
            return second;
        }

        if (string.IsNullOrWhiteSpace(second))
        {
            return first;
        }

        return first + " " + second;
    }
}
