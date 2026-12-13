namespace ViWer.Core.Models;

/// <summary>Saved <c>WINDOWPLACEMENT</c> values, independent of Win32 types.</summary>
public sealed class WindowPlacementData
{
    public int Flags { get; set; }

    public int ShowCommand { get; set; }

    public int MinPositionX { get; set; }

    public int MinPositionY { get; set; }

    public int MaxPositionX { get; set; }

    public int MaxPositionY { get; set; }

    public int NormalLeft { get; set; }

    public int NormalTop { get; set; }

    public int NormalRight { get; set; }

    public int NormalBottom { get; set; }

    public WindowPlacementData Clone() => (WindowPlacementData)MemberwiseClone();
}

/// <summary>Everything needed to put a foreign window back exactly as it was.</summary>
public sealed class WindowSnapshot
{
    public nint Handle { get; set; }

    public int ProcessId { get; set; }

    public string ExecutablePath { get; set; } = string.Empty;

    public string AppName { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public long Style { get; set; }

    public long ExStyle { get; set; }

    public ScreenRect WindowRect { get; set; }

    public ScreenRect ExtendedFrameBounds { get; set; }

    public WindowPlacementData Placement { get; set; } = new();

    public bool IsTopmost { get; set; }

    public bool IsLayered { get; set; }

    public byte LayeredAlpha { get; set; } = 255;

    public uint LayeredFlags { get; set; }

    public bool HasLayeredAttributes { get; set; }

    public DateTimeOffset CapturedUtc { get; set; } = DateTimeOffset.UtcNow;

    public string? MonitorDeviceName { get; set; }

    public double DpiScale { get; set; } = 1.0;

    public WindowSnapshot Clone() => (WindowSnapshot)MemberwiseClone();
}

/// <summary>One restore-journal record. Serializable and stable across app restarts.</summary>
public sealed class JournalEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public int ProcessId { get; set; }

    public string ExecutablePath { get; set; } = string.Empty;

    public string AppName { get; set; } = string.Empty;

    public long WindowHandle { get; set; }

    public long Style { get; set; }

    public long ExStyle { get; set; }

    public ScreenRect WindowRect { get; set; }

    public ScreenRect ExtendedFrameBounds { get; set; }

    public WindowPlacementData Placement { get; set; } = new();

    public bool IsTopmost { get; set; }

    public bool IsLayered { get; set; }

    public byte LayeredAlpha { get; set; } = 255;

    public uint LayeredFlags { get; set; }

    public bool ChromelessApplied { get; set; }

    public bool TopmostApplied { get; set; }

    public bool OpacityApplied { get; set; }

    public DateTimeOffset CreatedUtc { get; set; } = DateTimeOffset.UtcNow;

    public static JournalEntry FromSnapshot(WindowSnapshot snapshot) => new()
    {
        ProcessId = snapshot.ProcessId,
        ExecutablePath = snapshot.ExecutablePath,
        AppName = snapshot.AppName,
        WindowHandle = snapshot.Handle,
        Style = snapshot.Style,
        ExStyle = snapshot.ExStyle,
        WindowRect = snapshot.WindowRect,
        ExtendedFrameBounds = snapshot.ExtendedFrameBounds,
        Placement = snapshot.Placement.Clone(),
        IsTopmost = snapshot.IsTopmost,
        IsLayered = snapshot.IsLayered,
        LayeredAlpha = snapshot.LayeredAlpha,
        LayeredFlags = snapshot.LayeredFlags,
        CreatedUtc = snapshot.CapturedUtc,
    };

    public WindowSnapshot ToSnapshot() => new()
    {
        Handle = (nint)WindowHandle,
        ProcessId = ProcessId,
        ExecutablePath = ExecutablePath,
        AppName = AppName,
        Style = Style,
        ExStyle = ExStyle,
        WindowRect = WindowRect,
        ExtendedFrameBounds = ExtendedFrameBounds,
        Placement = Placement.Clone(),
        IsTopmost = IsTopmost,
        IsLayered = IsLayered,
        LayeredAlpha = LayeredAlpha,
        LayeredFlags = LayeredFlags,
        HasLayeredAttributes = LayeredFlags != 0,
        CapturedUtc = CreatedUtc,
    };
}

/// <summary>Root of <c>journal.json</c>.</summary>
public sealed class JournalDocument
{
    public int Version { get; set; } = 1;

    public List<JournalEntry> Entries { get; set; } = new();
}
