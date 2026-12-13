namespace ViWer.Core.Models;

/// <summary>Placement and presentation state saved for one app.</summary>
public sealed class SavedLayout
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Name { get; set; } = "Layout";

    public ViewerMode Mode { get; set; } = ViewerMode.Mirror;

    public bool Chromeless { get; set; } = true;

    public bool Topmost { get; set; } = true;

    /// <summary>Box rectangle in physical pixels at save time.</summary>
    public int Left { get; set; }

    public int Top { get; set; }

    public int Width { get; set; }

    public int Height { get; set; }

    public string? MonitorDeviceName { get; set; }

    public double DpiScale { get; set; } = 1.0;

    public CropFraction? Crop { get; set; }

    public int SourceWidth { get; set; }

    public int SourceHeight { get; set; }

    public double Opacity { get; set; } = 1.0;

    public bool AspectLock { get; set; }

    public DateTimeOffset UpdatedUtc { get; set; } = DateTimeOffset.UtcNow;

    public ScreenRect Bounds => new(Left, Top, Width, Height);
}

/// <summary>All layouts for one executable, plus the two "last used" markers.</summary>
public sealed class AppLayouts
{
    public List<SavedLayout> Layouts { get; set; } = new();

    public string? LastUsedLayoutId { get; set; }

    public ViewerMode? LastMode { get; set; }
}

/// <summary>Versioned root of <c>layouts.json</c>.</summary>
public sealed class LayoutDocument
{
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;

    /// <summary>Keyed by normalized (upper-case) executable path.</summary>
    public Dictionary<string, AppLayouts> Apps { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>User settings, persisted in <c>settings.json</c>.</summary>
public sealed class AppSettings
{
    public int Version { get; set; } = 1;

    public bool StartMinimizedToTray { get; set; }

    public bool CloseToTray { get; set; } = true;

    public bool MirrorShowInTaskbar { get; set; }

    public bool AutoApplyLastLayout { get; set; } = true;

    /// <summary>WPF key name for play/pause while a mirror has focus. Unknown names fall back to Space.</summary>
    public string PauseKey { get; set; } = "Space";
}
