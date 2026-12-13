using ViWer.Core.Models;

namespace ViWer.Core.Abstractions;

/// <summary>Lists the top-level windows a user may pick.</summary>
public interface IWindowEnumerator
{
    Task<IReadOnlyList<WindowDescriptor>> EnumerateAsync(CancellationToken cancellationToken = default);
}

/// <summary>All mutations of a foreign window, serialized per target by the implementation.</summary>
public interface IWindowController
{
    WindowSnapshot Capture(nint handle);

    Task<RealWindowApplyResult> ApplyRealWindowAsync(
        WindowSnapshot snapshot,
        RealWindowOptions options,
        CancellationToken cancellationToken = default);

    Task RestoreAsync(WindowSnapshot snapshot, CancellationToken cancellationToken = default);

    /// <summary>Crash path: restores on the calling thread without the serialized queue.</summary>
    void RestoreSynchronously(WindowSnapshot snapshot);

    Task SetBoundsAsync(
        nint handle,
        ScreenRect bounds,
        bool topmost,
        CancellationToken cancellationToken = default);

    Task SetTopmostAsync(nint handle, bool topmost, CancellationToken cancellationToken = default);

    Task<OpacityResult> SetOpacityAsync(nint handle, double opacity, CancellationToken cancellationToken = default);
}

/// <summary>The mirror renderer. DWM thumbnails are the shipped implementation.</summary>
public interface IMirrorEngine : IDisposable
{
    bool IsAttached { get; }

    /// <summary>Labels the window as a mirror host. Returns a user-readable error, or null on success.</summary>
    string? Attach(nint host, nint source, CropFraction? crop, double opacity);

    void Update(CropFraction? crop, double opacity);

    void SetVisible(bool visible);

    SourceSizeInfo? GetSourceSize();

    void Detach();
}

/// <summary>Produces the pre-session warnings for a target and mode.</summary>
public interface ICompatibilityAnalyzer
{
    IReadOnlyList<CompatibilityWarning> Analyze(
        WindowDescriptor target,
        ViewerMode mode,
        AnalysisOptions options);
}

/// <summary>Persists named layouts per executable and the last-used markers.</summary>
public interface ILayoutStore
{
    AppLayouts GetAppLayouts(string executablePath);

    IReadOnlyList<SavedLayout> GetLayouts(string executablePath);

    SavedLayout? GetLastUsed(string executablePath);

    SavedLayout? FindById(string executablePath, string layoutId);

    void SaveLayout(string executablePath, SavedLayout layout);

    void DeleteLayout(string executablePath, string layoutId);

    void SetLastUsed(string executablePath, string layoutId);

    ViewerMode? GetLastMode(string executablePath);

    void SetLastMode(string executablePath, ViewerMode mode);
}

/// <summary>Sends the system media keys.</summary>
public interface IMediaKeyService
{
    bool Send(MediaKeyCommand command);
}

public enum MediaKeyCommand
{
    PlayPause = 0,
    NextTrack = 1,
    PreviousTrack = 2,
}

/// <summary>Registers the app's global hotkeys on a private message window.</summary>
public interface IHotkeyService : IDisposable
{
    /// <summary>Registers the defaults and returns names of keys that another app already owns.</summary>
    IReadOnlyList<string> RegisterDefaults();

    event EventHandler<MediaKeyCommand>? MediaKeyPressed;

    event EventHandler? EmergencyRestorePressed;
}

/// <summary>Owns every active viewer session.</summary>
public interface ISessionManager
{
    IReadOnlyList<ViewerSessionInfo> Sessions { get; }

    event EventHandler? SessionsChanged;

    Task<ViewerSessionInfo> StartAsync(
        WindowDescriptor target,
        ViewerOptions options,
        CancellationToken cancellationToken = default);

    Task StopAsync(Guid id);

    Task StopAllAsync();

    /// <summary>Crash path: restores synchronously, without awaiting UI work.</summary>
    void RestoreAllSynchronously();

    bool TryGetSession(Guid id, out ViewerSessionInfo info);

    void Focus(Guid id);

    event EventHandler<SessionEndedEventArgs>? SessionEnded;
}

public sealed class SessionEndedEventArgs(ViewerSessionInfo info, string reason) : EventArgs
{
    public ViewerSessionInfo Info { get; } = info;

    public string Reason { get; } = reason;
}

/// <summary>Crash-safe record of the original state of every modified window.</summary>
public interface IRestoreJournal
{
    IReadOnlyList<JournalEntry> Entries { get; }

    void Add(JournalEntry entry);

    void Update(JournalEntry entry);

    void Remove(Guid id);

    void Clear();

    void Reload();
}

/// <summary>User settings with atomic persistence.</summary>
public interface ISettingsStore
{
    AppSettings Current { get; }

    void Save();
}
