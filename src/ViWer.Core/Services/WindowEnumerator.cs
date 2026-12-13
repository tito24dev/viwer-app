using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.Logging;
using ViWer.Core.Abstractions;
using ViWer.Core.Interop;
using ViWer.Core.Models;

namespace ViWer.Core.Services;

/// <summary>Builds the picker list off the UI thread. A bad window loses its row, not the whole list.</summary>
public sealed class WindowEnumerator : IWindowEnumerator
{
    private static readonly HashSet<string> ChromiumExecutables = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome.exe",
        "brave.exe",
        "msedge.exe",
        "opera.exe",
        "opera_gx.exe",
        "vivaldi.exe",
        "chromium.exe",
        "thorium.exe",
        "yandex.exe",
        "arc.exe",
    };

    private static readonly HashSet<string> KnownElectronExecutables = new(StringComparer.OrdinalIgnoreCase)
    {
        "code.exe",
        "code - insiders.exe",
        "discord.exe",
        "slack.exe",
        "spotify.exe",
        "notion.exe",
        "obsidian.exe",
        "ms-teams.exe",
        "teams.exe",
        "figma.exe",
        "whatsapp.exe",
        "telegram.exe",
        "signal.exe",
        "1password.exe",
        "postman.exe",
        "gitkraken.exe",
        "linear.exe",
        "todoist.exe",
        "evernote.exe",
    };

    private readonly ILogger<WindowEnumerator> _logger;
    private readonly ConcurrentDictionary<nint, (int Width, int Height)> _minimumSizeCache = new();
    private readonly ConcurrentDictionary<string, string> _friendlyNameCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, bool> _electronCache = new(StringComparer.OrdinalIgnoreCase);

    public WindowEnumerator(ILogger<WindowEnumerator> logger)
    {
        _logger = logger;
    }

    public Task<IReadOnlyList<WindowDescriptor>> EnumerateAsync(CancellationToken cancellationToken = default) =>
        Task.Run<IReadOnlyList<WindowDescriptor>>(() => Enumerate(cancellationToken), cancellationToken);

    private IReadOnlyList<WindowDescriptor> Enumerate(CancellationToken cancellationToken)
    {
        var ownProcessId = Environment.ProcessId;
        var foreground = WindowInterop.GetForegroundWindow();
        var monitors = MonitorInterop.GetMonitors();
        var found = new List<WindowDescriptor>();
        var seenHandles = new HashSet<nint>();

        foreach (var handle in WindowInterop.EnumerateTopLevelWindowHandles())
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            seenHandles.Add(handle);
            var descriptor = TryDescribe(handle, ownProcessId, foreground, monitors);
            if (descriptor is null || !WindowListFilter.Accept(descriptor, ownProcessId))
            {
                continue;
            }

            found.Add(descriptor);
        }

        foreach (var stale in _minimumSizeCache.Keys.Where(h => !seenHandles.Contains(h)).ToList())
        {
            _minimumSizeCache.TryRemove(stale, out _);
        }

        var withMinimums = found
            .Select(w => w with
            {
                MinimumWidth = ProbeMinimumWidth(w),
                MinimumHeight = ProbeMinimumHeight(w),
            })
            .ToList();

        var byProcess = withMinimums.GroupBy(w => w.ProcessId).ToDictionary(g => g.Key, g => g.Count());
        var result = withMinimums
            .Select(w => w with { SiblingWindowCount = byProcess[w.ProcessId] })
            .OrderBy(w => w.AppName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(w => w.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        _logger.LogDebug("Enumerated {Count} pickable windows.", result.Count);
        return result;
    }

    private int ProbeMinimumWidth(WindowDescriptor window) => ProbeMinimumSize(window).Width;

    private int ProbeMinimumHeight(WindowDescriptor window) => ProbeMinimumSize(window).Height;

    private (int Width, int Height) ProbeMinimumSize(WindowDescriptor window)
    {
        if (_minimumSizeCache.TryGetValue(window.Handle, out var cached))
        {
            return cached;
        }

        var value = WindowInterop.TryGetMinimumTrackSize(window.Handle, out var width, out var height)
            ? (width, height)
            : (0, 0);
        _minimumSizeCache[window.Handle] = value;
        return value;
    }

    private WindowDescriptor? TryDescribe(
        nint handle,
        int ownProcessId,
        nint foreground,
        IReadOnlyList<MonitorBounds> monitors)
    {
        try
        {
            if (!WindowInterop.IsWindowVisible(handle))
            {
                return null;
            }

            var title = WindowInterop.GetTitle(handle);
            if (string.IsNullOrWhiteSpace(title))
            {
                return null;
            }

            var processId = WindowInterop.GetProcessId(handle);
            if (processId <= 0 || processId == ownProcessId)
            {
                return null;
            }

            var className = WindowInterop.GetClassName(handle);
            var identity = ProcessInterop.GetIdentity(processId);
            var path = identity.ExecutablePath;
            var file = string.IsNullOrEmpty(path) ? string.Empty : Path.GetFileName(path);
            var appName = string.IsNullOrWhiteSpace(path)
                ? WindowText.GenericAppName
                : _friendlyNameCache.GetOrAdd(path, p =>
                {
                    var name = ProcessInterop.TryGetFriendlyName(p);
                    return string.IsNullOrWhiteSpace(name)
                        ? Path.GetFileNameWithoutExtension(p)
                        : name;
                });
            if (string.IsNullOrWhiteSpace(appName))
            {
                appName = WindowText.GenericAppName;
            }

            var (style, exStyle) = WindowInterop.GetStyles(handle);
            WindowInterop.TryGetExtendedFrameBounds(handle, out var bounds);
            if (bounds.IsEmpty)
            {
                WindowInterop.TryGetWindowRect(handle, out bounds);
            }

            var isChromium = !string.IsNullOrEmpty(file) && ChromiumExecutables.Contains(file);
            var isElectron = !isChromium &&
                             !string.IsNullOrEmpty(file) &&
                             (KnownElectronExecutables.Contains(file) ||
                              (className.Equals("Chrome_WidgetWin_1", StringComparison.OrdinalIgnoreCase) &&
                               _electronCache.GetOrAdd(identity.ExecutablePath, IsElectronOnly)));

            var isFullscreen = IsExclusiveFullscreen(handle, foreground, bounds, style, monitors);

            return new WindowDescriptor
            {
                Handle = handle,
                ProcessId = processId,
                Title = title,
                AppName = appName,
                ExecutablePath = string.IsNullOrEmpty(path) ? WindowText.UnavailablePath : path,
                ClassName = className,
                Bounds = bounds,
                IsVisible = true,
                IsCloaked = WindowInterop.IsCloaked(handle),
                IsMinimized = WindowInterop.IsMinimized(handle),
                IsMaximized = WindowInterop.IsMaximized(handle),
                IsTopmost = (exStyle & NativeMethods.WS_EX_TOPMOST) != 0,
                IsToolWindow = (exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0,
                HasAppWindowStyle = (exStyle & NativeMethods.WS_EX_APPWINDOW) != 0,
                IsElevated = identity.IsElevated,
                ProcessQueryFailed = identity.QueryFailed,
                IsUwp = className.Equals("ApplicationFrameWindow", StringComparison.OrdinalIgnoreCase),
                IsChromiumBrowser = isChromium,
                IsElectronLike = isElectron,
                IsLikelyExclusiveFullscreen = isFullscreen,
                QueryProblem = identity.QueryFailed && !identity.IsElevated
                    ? "Windows did not let ViWer read this process."
                    : null,
            };
        }
        catch (Exception ex)
        {
            // One unreadable window must never break the whole list.
            _logger.LogDebug(ex, "Skipped window 0x{Handle:X} during enumeration.", handle);
            return null;
        }
    }

    /// <summary>Popup window, no thick frame or minimize box, covers a monitor. Chromium in F11 keeps its frame, so it stays out.</summary>
    private static bool IsExclusiveFullscreen(
        nint handle,
        nint foreground,
        ScreenRect bounds,
        nint style,
        IReadOnlyList<MonitorBounds> monitors)
    {
        if (handle != foreground)
        {
            return false;
        }

        if ((style & NativeMethods.WS_POPUP) == 0 ||
            (style & NativeMethods.WS_THICKFRAME) != 0 ||
            (style & NativeMethods.WS_MINIMIZEBOX) != 0)
        {
            return false;
        }

        foreach (var monitor in monitors)
        {
            var area = monitor.Monitor.Width * (long)monitor.Monitor.Height;
            if (area <= 0)
            {
                continue;
            }

            if (bounds.IntersectionArea(monitor.Monitor) >= area * 0.985)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsElectronOnly(string executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            return false;
        }

        try
        {
            var directory = Path.GetDirectoryName(executablePath);
            if (string.IsNullOrEmpty(directory))
            {
                return false;
            }

            // Electron apps ship app.asar (or a resources folder with app.asar) next to the exe.
            return File.Exists(Path.Combine(directory, "resources", "app.asar")) ||
                   File.Exists(Path.Combine(directory, "app.asar"));
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
