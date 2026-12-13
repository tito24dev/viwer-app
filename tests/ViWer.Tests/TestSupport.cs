using Microsoft.Extensions.Logging.Abstractions;
using ViWer.Core;
using ViWer.Core.Models;

namespace ViWer.Tests;

internal sealed class TempRoot : IDisposable
{
    public TempRoot()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "viwer-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public AppPaths AppPaths => new(Path);

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // A log file may still be open; the temp folder is not important.
        }
    }
}

internal static class Logs
{
    public static Microsoft.Extensions.Logging.ILogger<T> For<T>() => NullLogger<T>.Instance;
}

internal static class Fakes
{
    public static WindowDescriptor Window(
        int processId = 100,
        nint? handle = null,
        string appName = "Notepad",
        string title = "Untitled - Notepad",
        string path = @"C:\Windows\notepad.exe",
        string className = "Notepad",
        bool visible = true,
        bool cloaked = false,
        bool tool = false,
        bool appWindow = false,
        bool elevated = false,
        bool queryFailed = false,
        bool uwp = false,
        bool chromium = false,
        bool electron = false,
        bool exclusiveFullscreen = false,
        bool minimized = false,
        bool maximized = false,
        bool topmost = false,
        int siblings = 1,
        int minWidth = 0,
        int minHeight = 0)
    {
        return new WindowDescriptor
        {
            Handle = handle ?? (nint)(0x1000 + processId),
            ProcessId = processId,
            AppName = appName,
            Title = title,
            ExecutablePath = path,
            ClassName = className,
            IsVisible = visible,
            IsCloaked = cloaked,
            IsToolWindow = tool,
            HasAppWindowStyle = appWindow,
            IsElevated = elevated,
            ProcessQueryFailed = queryFailed,
            IsUwp = uwp,
            IsChromiumBrowser = chromium,
            IsElectronLike = electron,
            IsLikelyExclusiveFullscreen = exclusiveFullscreen,
            IsMinimized = minimized,
            IsMaximized = maximized,
            IsTopmost = topmost,
            SiblingWindowCount = siblings,
            MinimumWidth = minWidth,
            MinimumHeight = minHeight,
            Bounds = new ScreenRect(100, 100, 800, 600),
        };
    }

    public static WindowDescriptor ChromiumMirrorTarget() => Window(
        processId: 200,
        appName: "Brave",
        title: "Video - Brave",
        path: @"C:\Program Files\BraveSoftware\Brave-Browser\Application\brave.exe",
        className: "Chrome_WidgetWin_1",
        chromium: true);
}
