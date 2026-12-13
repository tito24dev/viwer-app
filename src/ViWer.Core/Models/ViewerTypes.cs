namespace ViWer.Core.Models;

/// <summary>The two ways ViWer can present a foreign window.</summary>
public enum ViewerMode
{
    /// <summary>Manipulate the target window itself: topmost, movable, optionally chromeless.</summary>
    RealWindow = 0,

    /// <summary>Show a read-only DWM thumbnail copy of the target inside a ViWer window.</summary>
    Mirror = 1,
}

/// <summary>How chromeless was applied to a real window.</summary>
public enum ChromelessApproach
{
    None = 0,
    /// <summary>Outer caption removed, native thick frame kept for resizing.</summary>
    StyleTrim = 1,
    /// <summary>Outer caption removed, ViWer draws its own resize frame and drag handle.</summary>
    ExternalFrame = 2,
}

/// <summary>Options for one viewer session.</summary>
public sealed record ViewerOptions
{
    public ViewerMode Mode { get; init; } = ViewerMode.RealWindow;

    public bool Chromeless { get; init; } = true;

    public bool Topmost { get; init; } = true;

    public double Opacity { get; init; } = 1.0;

    public bool AspectLock { get; init; }

    public CropFraction? Crop { get; init; }

    /// <summary>The saved layout the user chose to apply, if any.</summary>
    public SavedLayout? Layout { get; init; }
}

/// <summary>Options specific to Real Window mode.</summary>
public sealed record RealWindowOptions
{
    public bool Chromeless { get; init; } = true;

    public bool Topmost { get; init; } = true;

    public double Opacity { get; init; } = 1.0;
}

/// <summary>A plain description of a running session, safe to show in the tray menu.</summary>
public sealed record ViewerSessionInfo(
    Guid Id,
    nint Handle,
    int ProcessId,
    string AppName,
    string Title,
    ViewerMode Mode,
    DateTimeOffset StartedUtc);

public sealed record RealWindowApplyResult(
    ChromelessApproach Approach,
    string? Warning,
    bool OpacityApplied);

public sealed record OpacityResult(bool Applied, string? Warning);

/// <summary>Size of the DWM thumbnail source, in source-window pixels.</summary>
public readonly record struct SourceSizeInfo(int Width, int Height);
