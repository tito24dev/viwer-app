using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Diagnostics;
using static ViWer.Core.Interop.NativeMethods;

namespace ViWer.Core.Interop;

/// <summary>Identity of a process, as far as ViWer may inspect it.</summary>
public sealed record ProcessIdentity(int ProcessId, string ExecutablePath, bool IsElevated, bool QueryFailed);

/// <summary>Read-only process inspection with PROCESS_QUERY_LIMITED_INFORMATION. ViWer never writes to another process.</summary>
public static class ProcessInterop
{
    /// <summary>Resolves the image path. A higher-integrity process reports access denied instead of throwing.</summary>
    public static bool TryGetExecutablePath(int processId, out string path, out bool accessDenied)
    {
        path = string.Empty;
        accessDenied = false;

        if (processId <= 0)
        {
            accessDenied = true;
            return false;
        }

        var handle = NativeMethods.OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)processId);
        if (handle == nint.Zero)
        {
            accessDenied = Marshal.GetLastWin32Error() == 5;
            return false;
        }

        try
        {
            var buffer = new StringBuilder(1024);
            var length = buffer.Capacity;
            if (!NativeMethods.QueryFullProcessImageNameW(handle, 0, buffer, ref length) || length <= 0)
            {
                accessDenied = Marshal.GetLastWin32Error() == 5;
                return false;
            }

            path = buffer.ToString(0, length);
            return true;
        }
        finally
        {
            NativeMethods.CloseHandle(handle);
        }
    }

    /// <summary>Reads the elevation flag. A token ViWer cannot open counts as elevated.</summary>
    public static bool IsElevated(int processId, out bool accessDenied)
    {
        accessDenied = false;
        var handle = NativeMethods.OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)processId);
        if (handle == nint.Zero)
        {
            accessDenied = Marshal.GetLastWin32Error() == 5;
            return accessDenied;
        }

        try
        {
            if (!NativeMethods.OpenProcessToken(handle, TOKEN_QUERY, out var token))
            {
                accessDenied = Marshal.GetLastWin32Error() == 5;
                return accessDenied;
            }

            try
            {
                if (!NativeMethods.GetTokenInformation(
                        token,
                        TokenElevation,
                        out TOKEN_ELEVATION elevation,
                        Marshal.SizeOf<TOKEN_ELEVATION>(),
                        out _))
                {
                    return false;
                }

                return elevation.TokenIsElevated != 0;
            }
            finally
            {
                NativeMethods.CloseHandle(token);
            }
        }
        finally
        {
            NativeMethods.CloseHandle(handle);
        }
    }

    public static ProcessIdentity GetIdentity(int processId)
    {
        var pathOk = TryGetExecutablePath(processId, out var path, out _);
        var elevated = IsElevated(processId, out var tokenDenied);
        return new ProcessIdentity(processId, path, elevated || tokenDenied, !pathOk);
    }

    /// <summary>Reads the file description used as the app name, falling back to the file name.</summary>
    public static string TryGetFriendlyName(string executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            return string.Empty;
        }

        try
        {
            var info = FileVersionInfo.GetVersionInfo(executablePath);
            foreach (var candidate in new[] { info.FileDescription, info.ProductName })
            {
                if (!string.IsNullOrWhiteSpace(candidate))
                {
                    return candidate.Trim();
                }
            }
        }
        catch (Exception)
        {
            // Version resources are optional; the caller falls back to the file name.
        }

        try
        {
            return Path.GetFileNameWithoutExtension(executablePath);
        }
        catch (ArgumentException)
        {
            return string.Empty;
        }
    }

    /// <summary>True when ViWer currently runs elevated (used to skip the elevation block).</summary>
    public static bool IsCurrentProcessElevated()
    {
        using var process = Process.GetCurrentProcess();
        var handle = NativeMethods.OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)process.Id);
        if (handle == nint.Zero)
        {
            return false;
        }

        try
        {
            if (!NativeMethods.OpenProcessToken(handle, TOKEN_QUERY, out var token))
            {
                return false;
            }

            try
            {
                return NativeMethods.GetTokenInformation(
                        token,
                        TokenElevation,
                        out TOKEN_ELEVATION elevation,
                        Marshal.SizeOf<TOKEN_ELEVATION>(),
                        out _) && elevation.TokenIsElevated != 0;
            }
            finally
            {
                NativeMethods.CloseHandle(token);
            }
        }
        finally
        {
            NativeMethods.CloseHandle(handle);
        }
    }
}
