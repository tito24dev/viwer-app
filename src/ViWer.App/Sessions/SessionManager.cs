using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using ViWer.App.Infrastructure;
using ViWer.Core;
using ViWer.Core.Abstractions;
using ViWer.Core.Interop;
using ViWer.Core.Models;
using ViWer.Core.Services;

namespace ViWer.App.Sessions;

/// <summary>Owns every session and is the only place that creates them.</summary>
public sealed class SessionManager : ISessionManager, IDisposable
{
    private readonly IWindowController _controller;
    private readonly IRestoreJournal _journal;
    private readonly IMediaKeyService _media;
    private readonly ILayoutStore _layouts;
    private readonly ISettingsStore _settings;
    private readonly IDialogService _dialogs;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<SessionManager> _logger;
    private readonly Dispatcher _dispatcher;
    private readonly List<ViewerSessionBase> _sessions = new();
    private bool _disposed;

    public SessionManager(
        IWindowController controller,
        IRestoreJournal journal,
        IMediaKeyService media,
        ILayoutStore layouts,
        ISettingsStore settings,
        IDialogService dialogs,
        ILoggerFactory loggerFactory,
        ILogger<SessionManager> logger)
    {
        _controller = controller;
        _journal = journal;
        _media = media;
        _layouts = layouts;
        _settings = settings;
        _dialogs = dialogs;
        _loggerFactory = loggerFactory;
        _logger = logger;
        _dispatcher = System.Windows.Application.Current.Dispatcher;
    }

    public IReadOnlyList<ViewerSessionInfo> Sessions => _sessions.Select(s => s.Info).ToList();

    public event EventHandler? SessionsChanged;

    public event EventHandler<SessionEndedEventArgs>? SessionEnded;

    public async Task<ViewerSessionInfo> StartAsync(
        WindowDescriptor target,
        ViewerOptions options,
        CancellationToken cancellationToken = default)
    {
        if (!_dispatcher.CheckAccess())
        {
            return await _dispatcher
                .InvokeAsync(() => StartAsync(target, options, cancellationToken))
                .Task
                .Unwrap();
        }

        if (target.ProcessId != WindowInterop.GetProcessId(target.Handle))
        {
            throw new ViwerException("The window changed after the list was refreshed. Refresh the list and try again.");
        }

        var existing = _sessions.FirstOrDefault(s => s.Target.Handle == target.Handle);
        if (existing is not null)
        {
            existing.Focus();
            return existing.Info;
        }

        var id = Guid.NewGuid();
        var info = new ViewerSessionInfo(
            id,
            target.Handle,
            target.ProcessId,
            target.AppName,
            target.Title,
            options.Mode,
            DateTimeOffset.UtcNow);

        ViewerSessionBase session;

        if (options.Mode == ViewerMode.RealWindow)
        {
            var snapshot = await Task.Run(() => _controller.Capture(target.Handle), cancellationToken);
            var entry = JournalEntry.FromSnapshot(snapshot);
            _journal.Add(entry);

            var real = new RealWindowSession(
                id,
                target,
                options,
                snapshot,
                entry.Id,
                _controller,
                _journal,
                _media,
                _loggerFactory.CreateLogger<RealWindowSession>(),
                info);

            try
            {
                await real.StartAsync();
            }
            catch
            {
                try
                {
                    await _controller.RestoreAsync(snapshot);
                }
                catch (Exception restoreError)
                {
                    _logger.LogError(restoreError, "Rollback restore failed after a start failure.");
                }

                _journal.Remove(entry.Id);
                throw;
            }

            session = real;
        }
        else
        {
            var engine = new DwmThumbnailEngine(_loggerFactory.CreateLogger<DwmThumbnailEngine>());
            var mirror = new MirrorSession(
                id,
                target,
                options,
                engine,
                _media,
                _layouts,
                _settings,
                _dialogs,
                _loggerFactory.CreateLogger<MirrorSession>(),
                info);

            try
            {
                await mirror.StartAsync();
            }
            catch
            {
                engine.Dispose();
                throw;
            }

            session = mirror;
        }

        session.StopRequested += OnStopRequested;
        session.ModeSwitchRequested += OnModeSwitchRequested;
        session.Ended += OnEnded;
        _sessions.Add(session);
        SessionsChanged?.Invoke(this, EventArgs.Empty);

        _logger.LogInformation(
            "Session {Id} started for {App} in {Mode} mode.",
            id,
            target.AppName,
            options.Mode);

        return info;
    }

    public async Task StopAsync(Guid id)
    {
        if (!_dispatcher.CheckAccess())
        {
            await _dispatcher.InvokeAsync(() => StopAsync(id)).Task.Unwrap();
            return;
        }

        var session = _sessions.FirstOrDefault(s => s.Id == id);
        if (session is null)
        {
            return;
        }

        await StopSessionAsync(session, "Stopped");
    }

    public async Task StopAllAsync()
    {
        if (!_dispatcher.CheckAccess())
        {
            await _dispatcher.InvokeAsync(StopAllAsync).Task.Unwrap();
            return;
        }

        foreach (var session in _sessions.ToList())
        {
            await StopSessionAsync(session, "Stopped");
        }
    }

    public void RestoreAllSynchronously()
    {
        foreach (var session in _sessions.ToList())
        {
            try
            {
                session.RestoreSynchronously();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Synchronous restore failed for session {Id}.", session.Id);
            }
            finally
            {
                Unhook(session);
            }
        }

        _sessions.Clear();
        SessionsChanged?.Invoke(this, EventArgs.Empty);
    }

    public bool TryGetSession(Guid id, out ViewerSessionInfo info)
    {
        var session = _sessions.FirstOrDefault(s => s.Id == id);
        info = session?.Info ?? new ViewerSessionInfo(
            Guid.Empty,
            nint.Zero,
            0,
            string.Empty,
            string.Empty,
            ViewerMode.RealWindow,
            DateTimeOffset.MinValue);
        return session is not null;
    }

    public void Focus(Guid id) => _sessions.FirstOrDefault(s => s.Id == id)?.Focus();

    /// <summary>Stops one session and starts the other mode for the same target.</summary>
    public async Task SwitchModeAsync(Guid id)
    {
        if (!_dispatcher.CheckAccess())
        {
            await _dispatcher.InvokeAsync(() => SwitchModeAsync(id)).Task.Unwrap();
            return;
        }

        var session = _sessions.FirstOrDefault(s => s.Id == id);
        if (session is null)
        {
            return;
        }

        var target = session.Target;
        var newMode = session.Options.Mode == ViewerMode.RealWindow
            ? ViewerMode.Mirror
            : ViewerMode.RealWindow;

        var options = session.Options with { Mode = newMode };
        if (session is MirrorSession mirror)
        {
            options = options with { Crop = mirror.CurrentCrop, AspectLock = mirror.AspectLocked };
        }
        else
        {
            // Real Window mode has no crop, so reuse the last saved one.
            var layout = _layouts.GetLastUsed(target.ExecutablePath);
            options = options with { Crop = layout?.Crop };
        }

        await StopSessionAsync(session, "Switched mode");

        try
        {
            await StartAsync(target, options);
        }
        catch (ViwerException ex)
        {
            _dialogs.ShowError("Could not switch mode", ex.Message);
        }
    }

    private async Task StopSessionAsync(ViewerSessionBase session, string reason)
    {
        try
        {
            await session.StopAsync(restore: true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Stopping session {Id} failed.", session.Id);
        }

        Unhook(session);
        _sessions.Remove(session);
        SessionEnded?.Invoke(this, new SessionEndedEventArgs(session.Info, reason));
        SessionsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnStopRequested(object? sender, EventArgs e)
    {
        if (sender is ViewerSessionBase session)
        {
            _ = StopAsync(session.Id);
        }
    }

    private void OnModeSwitchRequested(object? sender, EventArgs e)
    {
        if (sender is ViewerSessionBase session)
        {
            _ = SwitchModeAsync(session.Id);
        }
    }

    private void OnEnded(object? sender, SessionEndedEventArgs e)
    {
        if (sender is not ViewerSessionBase session)
        {
            return;
        }

        Unhook(session);
        _sessions.Remove(session);
        SessionEnded?.Invoke(this, e);
        SessionsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Unhook(ViewerSessionBase session)
    {
        session.StopRequested -= OnStopRequested;
        session.ModeSwitchRequested -= OnModeSwitchRequested;
        session.Ended -= OnEnded;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var session in _sessions)
        {
            Unhook(session);
        }

        _sessions.Clear();
    }
}
