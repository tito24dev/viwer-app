using System.ComponentModel;
using System.Runtime.InteropServices;
using ViWer.Core.Models;
using static ViWer.Core.Interop.NativeMethods;

namespace ViWer.Core.Interop;

/// <summary>Monitor and per-window DPI queries, all in physical pixels.</summary>
public static class MonitorInterop
{
    /// <summary>Every monitor, with its full bounds and its work area (taskbar excluded).</summary>
    public static IReadOnlyList<MonitorBounds> GetMonitors()
    {
        var result = new List<MonitorBounds>();
        NativeMethods.EnumDisplayMonitors(
            nint.Zero,
            nint.Zero,
            (nint monitor, nint hdc, ref RECT rect, nint data) =>
            {
                var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                if (NativeMethods.GetMonitorInfoW(monitor, ref info))
                {
                    result.Add(new MonitorBounds(
                        GetDeviceName(monitor),
                        ScreenRect.FromLtrb(info.rcMonitor.Left, info.rcMonitor.Top, info.rcMonitor.Right, info.rcMonitor.Bottom),
                        ScreenRect.FromLtrb(info.rcWork.Left, info.rcWork.Top, info.rcWork.Right, info.rcWork.Bottom),
                        (info.dwFlags & 1) != 0));
                }

                return true;
            },
            nint.Zero);

        return result;
    }

    public static MonitorBounds? GetMonitorForWindow(nint hwnd)
    {
        var monitor = NativeMethods.MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        if (monitor == nint.Zero)
        {
            return null;
        }

        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!NativeMethods.GetMonitorInfoW(monitor, ref info))
        {
            return null;
        }

        return new MonitorBounds(
            GetDeviceName(monitor),
            ScreenRect.FromLtrb(info.rcMonitor.Left, info.rcMonitor.Top, info.rcMonitor.Right, info.rcMonitor.Bottom),
            ScreenRect.FromLtrb(info.rcWork.Left, info.rcWork.Top, info.rcWork.Right, info.rcWork.Bottom),
            (info.dwFlags & 1) != 0);
    }

    public static double GetDpiScale(nint hwnd) => WindowInterop.GetDpi(hwnd) / 96.0;

    private static string GetDeviceName(nint monitor)
    {
        // The shared MONITORINFO has no device field, so read MONITORINFOEX here. A missing name is
        // harmless: layouts also store the rectangle and clamp to a visible monitor.
        return MonitorNameCache.Get(monitor);
    }
}

/// <summary>Maps HMONITOR values to device names, without widening MONITORINFO for other callers.</summary>
internal static class MonitorNameCache
{
    private static readonly object Gate = new();
    private static readonly Dictionary<nint, string> Map = new();

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MONITORINFOEX
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szDevice;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfoEx(nint hMonitor, ref MONITORINFOEX lpmi);

    public static string Get(nint monitor)
    {
        lock (Gate)
        {
            if (Map.TryGetValue(monitor, out var cached))
            {
                return cached;
            }

            var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>(), szDevice = string.Empty };
            var name = GetMonitorInfoEx(monitor, ref info) ? info.szDevice : string.Empty;
            Map[monitor] = name;
            return name;
        }
    }
}
