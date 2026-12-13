using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using ViWer.Core.Models;
using static ViWer.Core.Interop.NativeMethods;

namespace ViWer.Core.Interop;

/// <summary>user32 wrappers for the window calls ViWer needs. Most return false on failure.</summary>
public static class WindowInterop
{
    /// <summary>Lists every top-level window handle; filtering happens afterwards.</summary>
    public static IReadOnlyList<nint> EnumerateTopLevelWindowHandles()
    {
        var handles = new List<nint>(256);
        NativeMethods.EnumWindows(
            (hwnd, _) =>
            {
                handles.Add(hwnd);
                return true;
            },
            nint.Zero);
        return handles;
    }

    /// <summary>True while the handle still refers to a window (it may belong to another process).</summary>
    public static bool IsWindow(nint hwnd) => hwnd != nint.Zero && NativeMethods.IsWindow(hwnd);

    public static bool IsWindowVisible(nint hwnd) => hwnd != nint.Zero && NativeMethods.IsWindowVisible(hwnd);

    public static bool IsMinimized(nint hwnd) => NativeMethods.IsIconic(hwnd);

    public static bool IsMaximized(nint hwnd) => NativeMethods.IsZoomed(hwnd);

    public static nint GetForegroundWindow() => NativeMethods.GetForegroundWindow();

    /// <summary>Reads the caption from Windows' cache, so a busy target cannot block it.</summary>
    public static string GetTitle(nint hwnd)
    {
        if (hwnd == nint.Zero)
        {
            return string.Empty;
        }

        var length = NativeMethods.GetWindowTextLengthW(hwnd);
        if (length <= 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder(length + 2);
        var copied = NativeMethods.GetWindowTextW(hwnd, builder, builder.Capacity);
        return copied <= 0 ? string.Empty : builder.ToString(0, copied);
    }

    public static string GetClassName(nint hwnd)
    {
        var builder = new StringBuilder(256);
        var copied = NativeMethods.GetClassNameW(hwnd, builder, builder.Capacity);
        return copied <= 0 ? string.Empty : builder.ToString(0, copied);
    }

    public static int GetProcessId(nint hwnd)
    {
        NativeMethods.GetWindowThreadProcessId(hwnd, out var pid);
        return (int)pid;
    }

    /// <summary>Window rectangle in physical pixels, including the invisible resize border.</summary>
    public static bool TryGetWindowRect(nint hwnd, out ScreenRect rect)
    {
        rect = default;
        if (!NativeMethods.GetWindowRect(hwnd, out var r))
        {
            return false;
        }

        rect = ScreenRect.FromLtrb(r.Left, r.Top, r.Right, r.Bottom);
        return true;
    }

    /// <summary>Visible frame bounds via DWM, without the shadow margin GetWindowRect includes.</summary>
    public static bool TryGetExtendedFrameBounds(nint hwnd, out ScreenRect rect)
    {
        rect = default;
        var hr = NativeMethods.DwmGetWindowAttribute(
            hwnd,
            DWMWA_EXTENDED_FRAME_BOUNDS,
            out RECT r,
            Marshal.SizeOf<RECT>());

        if (hr != 0 || (r.Right - r.Left) <= 0 || (r.Bottom - r.Top) <= 0)
        {
            return TryGetWindowRect(hwnd, out rect);
        }

        rect = ScreenRect.FromLtrb(r.Left, r.Top, r.Right, r.Bottom);
        return true;
    }

    /// <summary>Client area in screen pixels. Used to place the mirror overlay exactly.</summary>
    public static bool TryGetClientRectOnScreen(nint hwnd, out ScreenRect rect)
    {
        rect = default;
        if (!NativeMethods.GetClientRect(hwnd, out var client))
        {
            return false;
        }

        var origin = new POINT { X = 0, Y = 0 };
        if (!NativeMethods.ClientToScreen(hwnd, ref origin))
        {
            return false;
        }

        rect = new ScreenRect(origin.X, origin.Y, client.Right - client.Left, client.Bottom - client.Top);
        return true;
    }

    public static nint GetWindowLongPtr(nint hwnd, int index) =>
        IntPtr.Size == 8 ? NativeMethods.GetWindowLongPtrW(hwnd, index) : NativeMethods.GetWindowLongW(hwnd, index);

    public static nint SetWindowLongPtr(nint hwnd, int index, nint value) =>
        IntPtr.Size == 8
            ? NativeMethods.SetWindowLongPtrW(hwnd, index, value)
            : NativeMethods.SetWindowLongW(hwnd, index, unchecked((int)value));

    public static (nint Style, nint ExStyle) GetStyles(nint hwnd) =>
        (GetWindowLongPtr(hwnd, GWL_STYLE), GetWindowLongPtr(hwnd, GWL_EXSTYLE));

    public static bool IsTopmost(nint hwnd) =>
        (GetWindowLongPtr(hwnd, GWL_EXSTYLE) & WS_EX_TOPMOST) != 0;

    public static bool TryGetPlacement(nint hwnd, out WindowPlacementData placement)
    {
        placement = new WindowPlacementData();
        var native = new WINDOWPLACEMENT { length = Marshal.SizeOf<WINDOWPLACEMENT>() };
        if (!NativeMethods.GetWindowPlacement(hwnd, ref native))
        {
            return false;
        }

        placement = new WindowPlacementData
        {
            Flags = native.flags,
            ShowCommand = native.showCmd,
            MinPositionX = native.ptMinPosition.X,
            MinPositionY = native.ptMinPosition.Y,
            MaxPositionX = native.ptMaxPosition.X,
            MaxPositionY = native.ptMaxPosition.Y,
            NormalLeft = native.rcNormalPosition.Left,
            NormalTop = native.rcNormalPosition.Top,
            NormalRight = native.rcNormalPosition.Right,
            NormalBottom = native.rcNormalPosition.Bottom,
        };
        return true;
    }

    /// <summary>Sets a window placement. SW_SHOWNOACTIVATE restores a minimized window without focus.</summary>
    public static void SetPlacement(nint hwnd, WindowPlacementData placement)
    {
        var native = new WINDOWPLACEMENT
        {
            length = Marshal.SizeOf<WINDOWPLACEMENT>(),
            flags = placement.Flags,
            showCmd = placement.ShowCommand,
            ptMinPosition = new POINT { X = placement.MinPositionX, Y = placement.MinPositionY },
            ptMaxPosition = new POINT { X = placement.MaxPositionX, Y = placement.MaxPositionY },
            rcNormalPosition = new RECT
            {
                Left = placement.NormalLeft,
                Top = placement.NormalTop,
                Right = placement.NormalRight,
                Bottom = placement.NormalBottom,
            },
        };

        if (!NativeMethods.SetWindowPlacement(hwnd, ref native))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows did not accept the saved window placement.");
        }
    }

    /// <summary>Moves or resizes a foreign window without taking focus. The app's own minimum size still applies.</summary>
    public static bool TrySetBounds(nint hwnd, ScreenRect bounds, bool topmost, bool activate = false)
    {
        var flags = SWP_NOACTIVATE | SWP_NOOWNERZORDER;
        if (activate)
        {
            flags &= ~SWP_NOACTIVATE;
        }

        return NativeMethods.SetWindowPos(
            hwnd,
            topmost ? HWND_TOPMOST : HWND_NOTOPMOST,
            bounds.Left,
            bounds.Top,
            bounds.Width,
            bounds.Height,
            flags);
    }

    public static bool TrySetTopmost(nint hwnd, bool topmost)
    {
        // NOMOVE|NOSIZE keeps geometry untouched; FRAMECHANGED is not needed for a z-order change.
        return NativeMethods.SetWindowPos(
            hwnd,
            topmost ? HWND_TOPMOST : HWND_NOTOPMOST,
            0,
            0,
            0,
            0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
    }

    /// <summary>Restores a minimized or maximized window without activating it.</summary>
    public static void RestoreWithoutActivation(nint hwnd)
    {
        if (!TryGetPlacement(hwnd, out var placement))
        {
            return;
        }

        if (placement.ShowCommand is SW_SHOWMINIMIZED or SW_MINIMIZE or SW_SHOWMINNOACTIVE)
        {
            placement.ShowCommand = SW_SHOWNOACTIVATE;
            SetPlacement(hwnd, placement);
        }
        else if (placement.ShowCommand is SW_SHOWNORMAL or SW_SHOW || IsMaximized(hwnd))
        {
            // Restore a maximized window before any SetWindowPos call.
            if (IsMaximized(hwnd))
            {
                NativeMethods.ShowWindow(hwnd, SW_RESTORE);
            }
        }
    }

    public static void BringToFront(nint hwnd)
    {
        if (!NativeMethods.SetForegroundWindow(hwnd))
        {
            // Windows refuses foreground changes from a non-foreground process. The window is still
            // brought to the top of the z-order, which is the best a background app can do.
            NativeMethods.SetWindowPos(hwnd, HWND_TOP, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }
    }

    /// <summary>Asks the target for its minimum size. The send is time-boxed, so a hung app cannot freeze ViWer.</summary>
    public static bool TryGetMinimumTrackSize(nint hwnd, out int width, out int height)
    {
        width = 0;
        height = 0;
        var size = Marshal.SizeOf<MINMAXINFO>();
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(new MINMAXINFO(), buffer, false);
            var ok = NativeMethods.SendMessageTimeoutW(
                hwnd,
                WM_GETMINMAXINFO,
                nint.Zero,
                buffer,
                SMTO_ABORTIFHUNG | SMTO_BLOCK,
                150,
                out _);

            if (ok == nint.Zero)
            {
                return false;
            }

            var info = Marshal.PtrToStructure<MINMAXINFO>(buffer);
            width = info.ptMinTrackSize.X;
            height = info.ptMinTrackSize.Y;
            if (width is < 0 or > 10000 || height is < 0 or > 10000)
            {
                width = 0;
                height = 0;
            }

            return width > 0 || height > 0;
        }
        catch (Exception)
        {
            return false;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>Adds WS_EX_LAYERED and sets a constant alpha, then reads it back because some apps manage the style themselves.</summary>
    public static OpacityResult ApplyOpacity(nint hwnd, double opacity, bool addedLayered)
    {
        var alpha = (byte)Math.Clamp(Math.Round(opacity * 255), 0, 255);
        if (!NativeMethods.SetLayeredWindowAttributes(hwnd, 0, alpha, LWA_ALPHA))
        {
            if (addedLayered)
            {
                var ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE);
                SetWindowLongPtr(hwnd, GWL_EXSTYLE, (nint)(ex & ~WS_EX_LAYERED));
            }

            return new OpacityResult(false, "Windows refused to make this window transparent. Opacity stays at 100%.");
        }

        if (NativeMethods.GetLayeredWindowAttributes(hwnd, out _, out var actual, out _) &&
            Math.Abs(actual - alpha) > 3)
        {
            return new OpacityResult(
                true,
                "This app manages its own transparency; the opacity may not look as requested.");
        }

        return new OpacityResult(true, null);
    }

    public static bool TryGetLayered(nint hwnd, out uint colorKey, out byte alpha, out uint flags)
    {
        colorKey = 0;
        alpha = 255;
        flags = 0;
        return NativeMethods.GetLayeredWindowAttributes(hwnd, out colorKey, out alpha, out flags);
    }

    /// <summary>Removes WS_EX_LAYERED (if ViWer added it) and repaints the frame.</summary>
    public static void RemoveLayered(nint hwnd, bool removeStyle)
    {
        if (removeStyle)
        {
            var ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE);
            SetWindowLongPtr(hwnd, GWL_EXSTYLE, (nint)(ex & ~WS_EX_LAYERED));
        }

        NativeMethods.SetWindowPos(hwnd, nint.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
    }

    public static uint GetDpi(nint hwnd)
    {
        var dpi = NativeMethods.GetDpiForWindow(hwnd);
        return dpi == 0 ? 96u : dpi;
    }

    /// <summary>Rounded corners on Windows 11; silently ignored on Windows 10.</summary>
    public static void SetRoundedCorners(nint hwnd)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        {
            return;
        }

        var preference = DWMWCP_ROUND;
        NativeMethods.DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref preference, sizeof(int));
    }

    public static bool IsCloaked(nint hwnd)
    {
        var hr = NativeMethods.DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int));
        return hr == 0 && cloaked != 0;
    }

    public static bool TryGetCursorPosition(out ScreenPoint point)
    {
        if (!NativeMethods.GetCursorPos(out var p))
        {
            point = default;
            return false;
        }

        point = new ScreenPoint(p.X, p.Y);
        return true;
    }

    public static bool PostMessage(nint hwnd, uint message, nint wParam, nint lParam) =>
        NativeMethods.PostMessageW(hwnd, message, wParam, lParam);

    /// <summary>Registers a custom window message. Both instances get the same id for the same name.</summary>
    public static int RegisterWindowMessage(string name) =>
        NativeMethods.RegisterWindowMessageW(name);

    /// <summary>Broadcasts a registered message to every top-level window of this desktop.</summary>
    public static void BroadcastMessage(int message) =>
        NativeMethods.PostMessageW(new nint(0xFFFF), (uint)message, nint.Zero, nint.Zero);
}
