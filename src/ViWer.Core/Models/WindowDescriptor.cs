namespace ViWer.Core.Models;

/// <summary>A top-level window, free of Win32 types so the rules and the filter stay testable.</summary>
public sealed record WindowDescriptor
{
    public nint Handle { get; init; }

    public int ProcessId { get; init; }

    public string Title { get; init; } = string.Empty;

    /// <summary>Product / file description, or the executable file name when unavailable.</summary>
    public string AppName { get; init; } = string.Empty;

    public string ExecutablePath { get; init; } = string.Empty;

    public string ClassName { get; init; } = string.Empty;

    public ScreenRect Bounds { get; init; }

    public bool IsVisible { get; init; }

    public bool IsCloaked { get; init; }

    public bool IsMinimized { get; init; }

    public bool IsMaximized { get; init; }

    public bool IsTopmost { get; init; }

    public bool IsToolWindow { get; init; }

    public bool HasAppWindowStyle { get; init; }

    public bool IsElevated { get; init; }

    public bool ProcessQueryFailed { get; init; }

    /// <summary>True when the window belongs to ApplicationFrameHost (a UWP app frame).</summary>
    public bool IsUwp { get; init; }

    public bool IsChromiumBrowser { get; init; }

    /// <summary>Electron-style app: Chromium window class but not a known browser.</summary>
    public bool IsElectronLike { get; init; }

    /// <summary>Heuristic: borderless window covering a whole monitor and owning the foreground.</summary>
    public bool IsLikelyExclusiveFullscreen { get; init; }

    public int SiblingWindowCount { get; init; }

    /// <summary>Minimum track size the app reports through WM_GETMINMAXINFO, or 0 when unknown.</summary>
    public int MinimumWidth { get; init; }

    public int MinimumHeight { get; init; }

    /// <summary>Plain-language reason why some fields could not be resolved.</summary>
    public string? QueryProblem { get; init; }

    public bool HasMinimumSize => MinimumWidth > 0 || MinimumHeight > 0;

    /// <summary>Normalized key used for layouts: full, case-insensitive path.</summary>
    public string LayoutKey =>
        string.IsNullOrWhiteSpace(ExecutablePath) || ExecutablePath == WindowText.UnavailablePath
            ? string.Empty
            : ExecutablePath.ToUpperInvariant();

    public override string ToString() => $"{AppName} [{Title}] 0x{Handle:X}";
}

/// <summary>Placeholders used when a value cannot be read from the target process.</summary>
public static class WindowText
{
    public const string UnavailablePath = "Unavailable";
    public const string GenericAppName = "Unknown app";
}
