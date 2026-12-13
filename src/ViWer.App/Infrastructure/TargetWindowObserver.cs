using Microsoft.Extensions.Logging;
using ViWer.Core.Interop;

namespace ViWer.App.Infrastructure;

/// <summary>Watches one foreign window: moves, destroy, and foreground changes. Hooks run on ViWer's UI thread.</summary>
public sealed class TargetWindowObserver : IDisposable
{
    private readonly nint _target;
    private readonly WinEventHook _location;
    private readonly WinEventHook _foreground;
    private readonly WinEventHook _destroy;
    private readonly ILogger _logger;
    private bool _disposed;

    public TargetWindowObserver(nint target, ILogger logger)
    {
        _target = target;
        _logger = logger;

        _location = new WinEventHook(WinEventIds.ObjectLocationChange, WinEventIds.ObjectLocationChange);
        _foreground = new WinEventHook(WinEventIds.SystemForeground, WinEventIds.SystemForeground);
        _destroy = new WinEventHook(WinEventIds.ObjectDestroy, WinEventIds.ObjectDestroy);

        _location.WindowEvent += (_, e) =>
        {
            if (e.Handle == _target)
            {
                BoundsChanged?.Invoke(this, EventArgs.Empty);
            }
        };
        _foreground.WindowEvent += (_, _) => ForegroundChanged?.Invoke(this, EventArgs.Empty);
        _destroy.WindowEvent += (_, e) =>
        {
            if (e.Handle == _target)
            {
                Destroyed?.Invoke(this, EventArgs.Empty);
            }
        };

        if (!_location.TryHook() || !_foreground.TryHook() || !_destroy.TryHook())
        {
            _logger.LogWarning("One or more WinEvent hooks could not be installed for 0x{Handle:X}.", target);
        }
    }

    public event EventHandler? BoundsChanged;

    public event EventHandler? ForegroundChanged;

    public event EventHandler? Destroyed;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _location.Dispose();
        _foreground.Dispose();
        _destroy.Dispose();
    }
}
