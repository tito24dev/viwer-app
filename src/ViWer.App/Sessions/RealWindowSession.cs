using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using ViWer.App.Infrastructure;
using ViWer.App.Views;
using ViWer.Core;
using ViWer.Core.Abstractions;
using ViWer.Core.Interop;
using ViWer.Core.Models;

namespace ViWer.App.Sessions;

/// <summary>Real Window mode: the target itself goes topmost and optionally loses its frame.</summary>
internal sealed class RealWindowSession : ViewerSessionBase
{
    private readonly IWindowController _controller;
    private readonly IRestoreJournal _journal;
    private readonly IMediaKeyService _media;
    private readonly ILogger<RealWindowSession> _logger;
    private readonly WindowSnapshot _snapshot;
    private readonly Guid _journalId;

    private TargetWindowObserver? _observer;
    private MiniToolbarWindow? _toolbar;
    private ResizeFrameWindow? _frame;
    private DispatcherTimer? _watchTimer;
    private ChromelessApproach _approach;
    private bool _stopping;
    private bool _closed;
    private bool _chromeUpdateQueued;
    private bool _moving;
    private ScreenRect? _pendingMove;
    private bool _aspectLock;
    private double _aspect = 16.0 / 9.0;
    private int _minWidth = 120;
    private int _minHeight = 80;
    private DateTime _lastTopmostAssertUtc = DateTime.MinValue;
    private string? _pendingHint;

    public RealWindowSession(
        Guid id,
        WindowDescriptor target,
        ViewerOptions options,
        WindowSnapshot snapshot,
        Guid journalId,
        IWindowController controller,
        IRestoreJournal journal,
        IMediaKeyService media,
        ILogger<RealWindowSession> logger,
        ViewerSessionInfo info)
        : base(id, target, options, info)
    {
        _controller = controller;
        _journal = journal;
        _media = media;
        _logger = logger;
        _snapshot = snapshot;
        _journalId = journalId;
    }

    public override async Task StartAsync()
    {
        var apply = await _controller.ApplyRealWindowAsync(
            _snapshot,
            new RealWindowOptions
            {
                Chromeless = Options.Chromeless,
                Topmost = Options.Topmost,
                Opacity = Options.Opacity,
            });

        _approach = apply.Approach;
        _minWidth = Math.Max(100, Target.MinimumWidth);
        _minHeight = Math.Max(60, Target.MinimumHeight);
        _pendingHint = apply.Warning;

        _toolbar = new MiniToolbarWindow();
        _toolbar.OpacityChanged += OnOpacityChanged;
        _toolbar.AspectLockChanged += OnAspectLockChanged;
        _toolbar.MediaCommand += (_, command) => _media.Send(command);
        _toolbar.StopRequested += (_, _) => RequestStop();
        _toolbar.SwitchModeRequested += (_, _) => RequestModeSwitch();
        _toolbar.DragDelta += OnDragDelta;
        _toolbar.SetOpacityValue(Options.Opacity);
        _toolbar.SetModeTarget("Switch to Mirror mode");
        _toolbar.SetAspectLock(false);
        _toolbar.Begin(CurrentBounds(), WindowInterop.GetDpi(Target.Handle) / 96.0);

        if (_approach == ChromelessApproach.ExternalFrame)
        {
            _frame = new ResizeFrameWindow();
            _frame.SetMinimumSize(_minWidth, _minHeight);
            _frame.ResizeRequested += (_, e) => QueueMove(e.Bounds);
            _frame.MinimumSizeReached += (_, _) =>
                _toolbar?.ShowHint($"This app will not shrink below {_minWidth} x {_minHeight} pixels.");
            _frame.TrackTarget(CurrentBounds());
        }

        _observer = new TargetWindowObserver(Target.Handle, _logger);
        _observer.BoundsChanged += (_, _) => QueueChromeUpdate();
        _observer.ForegroundChanged += (_, _) => AssertTopmostIfLost();
        _observer.Destroyed += (_, _) => OnTargetClosed();

        _watchTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _watchTimer.Tick += OnWatchTick;
        _watchTimer.Start();

        QueueChromeUpdate();

        if (!string.IsNullOrWhiteSpace(_pendingHint))
        {
            _toolbar.ShowHint(_pendingHint);
        }

        _logger.LogInformation(
            "Real window session started for 0x{Handle:X}. Chromeless={Approach}.",
            Target.Handle,
            _approach);
    }

    public override async Task StopAsync(bool restore)
    {
        if (_stopping)
        {
            return;
        }

        _stopping = true;
        _watchTimer?.Stop();
        _observer?.Dispose();
        CloseOwnWindows();

        if (restore && WindowInterop.IsWindow(Target.Handle))
        {
            try
            {
                await _controller.RestoreAsync(_snapshot);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Restoring window 0x{Handle:X} failed.", Target.Handle);
            }
        }

        _journal.Remove(_journalId);
        _logger.LogInformation("Real window session stopped for 0x{Handle:X}.", Target.Handle);
    }

    public override void RestoreSynchronously()
    {
        _watchTimer?.Stop();
        _observer?.Dispose();
        CloseOwnWindows();

        try
        {
            if (WindowInterop.IsWindow(Target.Handle))
            {
                _controller.RestoreSynchronously(_snapshot);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Synchronous restore of 0x{Handle:X} failed.", Target.Handle);
        }
        finally
        {
            _journal.Remove(_journalId);
        }
    }

    public override void Focus()
    {
        if (WindowInterop.IsWindow(Target.Handle))
        {
            WindowInterop.BringToFront(Target.Handle);
        }
    }

    private void OnWatchTick(object? sender, EventArgs e)
    {
        if (!WindowInterop.IsWindow(Target.Handle))
        {
            OnTargetClosed();
            return;
        }

        if (WindowInterop.IsMinimized(Target.Handle))
        {
            _toolbar?.SetAvailable(false);
            _frame?.SetAvailable(false);
            return;
        }

        _toolbar?.SetAvailable(true);
        _frame?.SetAvailable(_approach == ChromelessApproach.ExternalFrame);
        QueueChromeUpdate();
        AssertTopmostIfLost();
    }

    private void QueueChromeUpdate()
    {
        if (_chromeUpdateQueued || _stopping)
        {
            return;
        }

        _chromeUpdateQueued = true;
        System.Windows.Application.Current.Dispatcher.BeginInvoke(
            DispatcherPriority.Background,
            new Action(() =>
            {
                _chromeUpdateQueued = false;
                RefreshChrome();
            }));
    }

    private void RefreshChrome()
    {
        if (!WindowInterop.IsWindow(Target.Handle) || WindowInterop.IsMinimized(Target.Handle))
        {
            return;
        }

        if (!WindowInterop.TryGetExtendedFrameBounds(Target.Handle, out var bounds))
        {
            return;
        }

        _toolbar?.FollowTarget(bounds);
        _frame?.TrackTarget(bounds);

        if (_frame is not null && _aspectLock)
        {
            _frame.SetAspect(true, bounds.Height > 0 ? bounds.Width / (double)bounds.Height : _aspect);
        }

        AssertTopmostIfLost();
    }

    private void AssertTopmostIfLost()
    {
        if (!Options.Topmost || _stopping)
        {
            return;
        }

        var now = DateTime.UtcNow;
        if (now - _lastTopmostAssertUtc < TimeSpan.FromMilliseconds(300))
        {
            return;
        }

        _lastTopmostAssertUtc = now;
        if (WindowInterop.IsWindow(Target.Handle) && !WindowInterop.IsTopmost(Target.Handle))
        {
            _ = ReassertTopmostAsync();
        }
    }

    private async Task ReassertTopmostAsync()
    {
        try
        {
            await _controller.SetTopmostAsync(Target.Handle, true);
        }
        catch (ViwerException ex)
        {
            _logger.LogDebug(ex, "Topmost re-assert failed for 0x{Handle:X}.", Target.Handle);
        }
    }

    private async void OnOpacityChanged(object? sender, double opacity)
    {
        try
        {
            var result = await _controller.SetOpacityAsync(Target.Handle, opacity);
            if (!string.IsNullOrWhiteSpace(result.Warning))
            {
                _toolbar?.ShowHint(result.Warning);
            }
        }
        catch (ViwerException ex)
        {
            _toolbar?.ShowHint(ex.Message);
        }
    }

    private void OnAspectLockChanged(object? sender, bool locked)
    {
        _aspectLock = locked;
        if (WindowInterop.TryGetExtendedFrameBounds(Target.Handle, out var bounds) && bounds.Height > 0)
        {
            _aspect = bounds.Width / (double)bounds.Height;
        }

        _frame?.SetAspect(locked, _aspect);
        if (_frame is null)
        {
            _toolbar?.ShowHint("The app draws its own resize border; the aspect lock applies only to ViWer's frame.");
        }
    }

    private void OnDragDelta(object? sender, (int Dx, int Dy) delta)
    {
        if (!WindowInterop.TryGetExtendedFrameBounds(Target.Handle, out var bounds))
        {
            return;
        }

        QueueMove(new ScreenRect(
            bounds.Left + delta.Dx,
            bounds.Top + delta.Dy,
            bounds.Width,
            bounds.Height));
    }

    private void QueueMove(ScreenRect bounds)
    {
        if (_stopping)
        {
            return;
        }

        if (_moving)
        {
            _pendingMove = bounds;
            return;
        }

        _moving = true;
        _ = MoveAsync(bounds);
    }

    private async Task MoveAsync(ScreenRect bounds)
    {
        try
        {
            await _controller.SetBoundsAsync(Target.Handle, bounds, topmost: true);
        }
        catch (ViwerException ex)
        {
            _toolbar?.ShowHint(ex.Message);
        }
        finally
        {
            _moving = false;
            if (_pendingMove is { } pending && !_stopping)
            {
                _pendingMove = null;
                QueueMove(pending);
            }
        }
    }

    private void OnTargetClosed()
    {
        if (_closed || _stopping)
        {
            return;
        }

        _closed = true;
        _watchTimer?.Stop();
        _observer?.Dispose();
        CloseOwnWindows();
        _journal.Remove(_journalId);
        RaiseEnded("The app was closed.");
    }

    private ScreenRect CurrentBounds() =>
        WindowInterop.TryGetExtendedFrameBounds(Target.Handle, out var bounds)
            ? bounds
            : Target.Bounds;

    private void CloseOwnWindows()
    {
        try
        {
            _frame?.Shutdown();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Closing the resize frame failed.");
        }

        try
        {
            _toolbar?.Shutdown();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Closing the mini toolbar failed.");
        }

        _frame = null;
        _toolbar = null;
    }
}
