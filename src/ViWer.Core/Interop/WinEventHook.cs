using System.Runtime.InteropServices;
using ViWer.Core.Models;
using static ViWer.Core.Interop.NativeMethods;

namespace ViWer.Core.Interop;

/// <summary>The WinEvent ids ViWer subscribes to. Public so the app layer never needs the raw table.</summary>
public static class WinEventIds
{
    public const uint SystemForeground = 0x0003;

    public const uint ObjectDestroy = 0x8001;

    public const uint ObjectLocationChange = 0x800B;
}

/// <summary>A window event raised by the out-of-context WinEvent hook.</summary>
public sealed class WindowEventArgs(nint handle, uint eventId) : EventArgs
{
    public nint Handle { get; } = handle;

    public uint EventId { get; } = eventId;
}

/// <summary>Out-of-context WinEvent hook. The delegate stays in a field so the callback stays alive.</summary>
public sealed class WinEventHook : IDisposable
{
    private readonly WinEventDelegate _callback;
    private readonly uint _eventMin;
    private readonly uint _eventMax;
    private nint _handle;
    private bool _disposed;

    public WinEventHook(uint eventMin, uint eventMax)
    {
        _eventMin = eventMin;
        _eventMax = eventMax;
        _callback = OnWindowEvent;
    }

    public event EventHandler<WindowEventArgs>? WindowEvent;

    public bool IsHooked => _handle != nint.Zero;

    /// <summary>Installs the hook. Needs a thread with a message loop, such as the WPF UI thread.</summary>
    public bool TryHook()
    {
        if (_handle != nint.Zero)
        {
            return true;
        }

        _handle = NativeMethods.SetWinEventHook(
            _eventMin,
            _eventMax,
            nint.Zero,
            _callback,
            0,
            0,
            WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);

        return _handle != nint.Zero;
    }

    private void OnWindowEvent(
        nint hook,
        uint eventType,
        nint hwnd,
        int idObject,
        int idChild,
        uint thread,
        uint time)
    {
        if (_disposed || hwnd == nint.Zero || idObject != OBJID_WINDOW || idChild != 0)
        {
            return;
        }

        WindowEvent?.Invoke(this, new WindowEventArgs(hwnd, eventType));
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_handle != nint.Zero)
        {
            NativeMethods.UnhookWinEvent(_handle);
            _handle = nint.Zero;
        }
    }
}

public static class InputInterop
{
    /// <summary>Presses and releases one media key. It reaches the app that owns system media controls.</summary>
    public static bool SendMediaKey(ushort virtualKey)
    {
        var inputs = new INPUT[2];
        inputs[0].type = INPUT_KEYBOARD;
        inputs[0].u.ki = new KEYBDINPUT
        {
            wVk = virtualKey,
            dwFlags = KEYEVENTF_EXTENDEDKEY,
        };
        inputs[1].type = INPUT_KEYBOARD;
        inputs[1].u.ki = new KEYBDINPUT
        {
            wVk = virtualKey,
            dwFlags = KEYEVENTF_EXTENDEDKEY | KEYEVENTF_KEYUP,
        };

        return NativeMethods.SendInput(2, inputs, Marshal.SizeOf<INPUT>()) == 2;
    }
}
