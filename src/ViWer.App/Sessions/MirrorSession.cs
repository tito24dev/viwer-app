using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using ViWer.App.Infrastructure;
using ViWer.App.Views;
using ViWer.Core;
using ViWer.Core.Abstractions;
using ViWer.Core.Calculations;
using ViWer.Core.Interop;
using ViWer.Core.Models;

namespace ViWer.App.Sessions;

/// <summary>Mirror mode: a DWM thumbnail in ViWer's own window. The source is never moved or restyled.</summary>
internal sealed class MirrorSession : ViewerSessionBase
{
    private readonly IMirrorEngine _engine;
    private readonly IMediaKeyService _media;
    private readonly ILayoutStore _layouts;
    private readonly ISettingsStore _settings;
    private readonly IDialogService _dialogs;
    private readonly ILogger<MirrorSession> _logger;

    private MirrorWindow? _mirror;
    private MirrorOverlayWindow? _overlay;
    private TargetWindowObserver? _observer;
    private DispatcherTimer? _watchTimer;
    private CropFraction? _crop;
    private double _opacity = 1.0;
    private bool _aspectLock;
    private SourceSizeInfo _sourceSize;
    private int _cropSavedWidth;
    private int _cropSavedHeight;
    private bool _misalignmentIgnored;
    private bool _sourceMinimized;
    private bool _statusShownForMinimized;
    private bool _attachFailed;
    private bool _stopped;
    private bool _closed;
    private DateTime _lastSourceCheckUtc = DateTime.MinValue;

    public MirrorSession(
        Guid id,
        WindowDescriptor target,
        ViewerOptions options,
        IMirrorEngine engine,
        IMediaKeyService media,
        ILayoutStore layouts,
        ISettingsStore settings,
        IDialogService dialogs,
        ILogger<MirrorSession> logger,
        ViewerSessionInfo info)
        : base(id, target, options, info)
    {
        _engine = engine;
        _media = media;
        _layouts = layouts;
        _settings = settings;
        _dialogs = dialogs;
        _logger = logger;
    }

    public CropFraction? CurrentCrop => _crop;

    public bool AspectLocked => _aspectLock;

    public override Task StartAsync()
    {
        var layout = Options.Layout;
        var monitors = MonitorInterop.GetMonitors();
        var box = layout is { Width: > 0, Height: > 0 }
            ? MonitorClamp.Clamp(layout.Bounds, monitors)
            : DefaultBox(monitors, Target.Bounds);

        _crop = Options.Crop?.Normalized() ?? layout?.Crop?.Normalized();
        _opacity = Math.Clamp(Options.Opacity, 0.2, 1.0);
        _aspectLock = Options.AspectLock || (layout?.AspectLock ?? false);
        _cropSavedWidth = layout?.SourceWidth ?? 0;
        _cropSavedHeight = layout?.SourceHeight ?? 0;

        _mirror = new MirrorWindow
        {
            ShowInTaskbar = _settings.Current.MirrorShowInTaskbar,
            Topmost = layout?.Topmost ?? Options.Topmost,
            KeyCommand = HandlePauseKey,
        };
        _mirror.CloseRequested += (_, _) => RequestStop();
        _mirror.BoundsChanged += (_, _) => OnMirrorBoundsChanged();
        _mirror.DpiChangedOnMonitor += (_, _) => PositionOverlay();

        _mirror.Show();
        _mirror.ApplyScreenRect(box);

        var host = _mirror.Handle;
        var error = _engine.Attach(host, Target.Handle, _crop, _opacity);
        if (error is null)
        {
            _sourceSize = _engine.GetSourceSize() ?? default;
            UpdateAspect();
        }

        _overlay = new MirrorOverlayWindow { Owner = _mirror };
        _overlay.KeyCommand = HandlePauseKey;
        WireOverlay();
        _overlay.Show();
        _overlay.SetOpacityValue(_opacity);
        _overlay.SetAspectLock(_aspectLock);
        _overlay.SetTopmost(_mirror.Topmost);
        _overlay.SetModeTargetText("Switch to Real Window mode");
        PositionOverlay();

        if (error is not null)
        {
            _attachFailed = true;
            _overlay.ShowStatus("Mirror unavailable", error, "Stop viewing", null);
            _logger.LogWarning("Mirror attach failed for 0x{Handle:X}: {Error}", Target.Handle, error);
        }

        _observer = new TargetWindowObserver(Target.Handle, _logger);
        _observer.BoundsChanged += (_, _) => OnSourceChanged();
        _observer.Destroyed += (_, _) => OnSourceClosed();

        _watchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        _watchTimer.Tick += OnWatchTick;
        _watchTimer.Start();

        CheckSourceState(force: true);
        UpdateMisalignmentBadge();

        _logger.LogInformation(
            "Mirror session started for 0x{Handle:X} at {Box} with crop {Crop}.",
            Target.Handle,
            box,
            _crop?.ToString() ?? "full");

        return Task.CompletedTask;
    }

    public override Task StopAsync(bool restore)
    {
        if (_stopped)
        {
            return Task.CompletedTask;
        }

        _stopped = true;
        PersistLayoutIfAny();
        Cleanup();
        return Task.CompletedTask;
    }

    public override void RestoreSynchronously()
    {
        // Nothing to restore on the source; only ViWer's windows and the thumbnail registration.
        _stopped = true;
        Cleanup();
    }

    public override void Focus()
    {
        if (_mirror is not null && _mirror.IsVisible)
        {
            _mirror.Activate();
        }
    }

    private void WireOverlay()
    {
        if (_overlay is null)
        {
            return;
        }

        _overlay.MediaCommand += (_, command) =>
        {
            if (!_media.Send(command))
            {
                _overlay.ShowHint("The media key could not be sent. Use the media key on the keyboard.", 4);
            }
        };
        _overlay.OpacityChanged += (_, opacity) =>
        {
            _opacity = Math.Clamp(opacity, 0.2, 1.0);
            _engine.Update(_crop, _opacity);
        };
        _overlay.AspectLockChanged += (_, locked) =>
        {
            _aspectLock = locked;
            UpdateAspect();
        };
        _overlay.StopRequested += (_, _) => RequestStop();
        _overlay.SwitchModeRequested += (_, _) => RequestModeSwitch();
        _overlay.ShowOriginalRequested += (_, _) => ShowOriginal();
        _overlay.LayoutsRequested += (_, _) => ShowLayoutsMenu();
        _overlay.ReCropRequested += (_, _) => BeginCrop();
        _overlay.CropCompleted += (_, _) => ApplyPendingCrop();
        _overlay.CropCancelled += (_, _) => _overlay?.EndCrop();
        _overlay.IgnoreMisalignmentRequested += (_, _) =>
        {
            _misalignmentIgnored = true;
            _overlay?.ShowMisalignment(false);
        };
        _overlay.StatusPrimaryClicked += (_, _) =>
        {
            if (_attachFailed)
            {
                RequestStop();
            }
            else
            {
                RestoreSource();
            }
        };
        _overlay.StatusSecondaryClicked += (_, _) => RequestStop();
        _overlay.TopmostToggleRequested += (_, topmost) => ApplyTopmost(topmost);
    }

    /// <summary>Handles the configured playback key while a mirror window has focus.</summary>
    private bool HandlePauseKey(Key key)
    {
        if (!Enum.TryParse<Key>(_settings.Current.PauseKey, ignoreCase: true, out var pauseKey))
        {
            pauseKey = Key.Space;
        }

        if (key != pauseKey)
        {
            return false;
        }

        if (!_media.Send(MediaKeyCommand.PlayPause))
        {
            _overlay?.ShowHint("The pause key could not be sent. Use the media key on the keyboard.", 4);
        }

        return true;
    }

    private void ApplyTopmost(bool topmost)
    {
        if (_mirror is not null)
        {
            _mirror.Topmost = topmost;
        }

        if (_overlay is not null)
        {
            _overlay.Topmost = topmost;
        }

        _overlay?.SetTopmost(topmost);
    }

    private void OnMirrorBoundsChanged()
    {
        _engine.Update(_crop, _opacity);
        PositionOverlay();
    }

    private void PositionOverlay()
    {
        if (_mirror is null || _overlay is null)
        {
            return;
        }

        if (WindowInterop.TryGetClientRectOnScreen(_mirror.Handle, out var client))
        {
            _overlay.FollowMirror(client);
        }
    }

    private void OnSourceChanged()
    {
        if (DateTime.UtcNow - _lastSourceCheckUtc < TimeSpan.FromMilliseconds(120))
        {
            return;
        }

        _lastSourceCheckUtc = DateTime.UtcNow;
        CheckSourceState(force: false);
    }

    private void OnWatchTick(object? sender, EventArgs e) => CheckSourceState(force: true);

    private void CheckSourceState(bool force)
    {
        if (_stopped || _closed)
        {
            return;
        }

        if (!WindowInterop.IsWindow(Target.Handle))
        {
            OnSourceClosed();
            return;
        }

        if (!_engine.IsAttached)
        {
            return;
        }

        var sourceSize = _engine.GetSourceSize();
        if (sourceSize is { } size &&
            (size.Width != _sourceSize.Width || size.Height != _sourceSize.Height))
        {
            _sourceSize = size;
            _engine.Update(_crop, _opacity);
            UpdateAspect();
            UpdateMisalignmentBadge();
        }

        var minimized = WindowInterop.IsMinimized(Target.Handle);
        if (!force && minimized == _sourceMinimized)
        {
            return;
        }

        _sourceMinimized = minimized;
        if (minimized)
        {
            _engine.SetVisible(false);
            _overlay?.ShowStatus(
                "Source window is minimized",
                $"{Target.AppName} does not send a picture while it is minimized. Restoring it does not take focus from the current app.",
                "Restore window",
                "Stop viewing");
            _statusShownForMinimized = true;
        }
        else if (_statusShownForMinimized)
        {
            _overlay?.HideStatus();
            _engine.SetVisible(true);
            _engine.Update(_crop, _opacity);
            _statusShownForMinimized = false;
        }
    }

    private void RestoreSource()
    {
        if (!WindowInterop.IsWindow(Target.Handle))
        {
            return;
        }

        try
        {
            WindowInterop.RestoreWithoutActivation(Target.Handle);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Restore-without-activation failed for the mirror source.");
        }

        _sourceMinimized = false;
        _statusShownForMinimized = false;
        _overlay?.HideStatus();
        _engine.SetVisible(true);
        CheckSourceState(force: true);
    }

    private void ShowOriginal()
    {
        if (!WindowInterop.IsWindow(Target.Handle))
        {
            return;
        }

        if (WindowInterop.IsMinimized(Target.Handle))
        {
            WindowInterop.RestoreWithoutActivation(Target.Handle);
        }

        WindowInterop.BringToFront(Target.Handle);
        CheckSourceState(force: true);
    }

    private void BeginCrop()
    {
        if (_sourceSize.Width <= 0 || _sourceSize.Height <= 0)
        {
            _overlay?.ShowHint("The mirror is not ready yet, so there is nothing to crop.");
            return;
        }

        _overlay?.BeginCrop(_crop, _sourceSize);
    }

    private void ApplyPendingCrop()
    {
        if (_overlay?.PendingCrop is { } crop)
        {
            _crop = crop.Normalized();
            _engine.Update(_crop, _opacity);
            UpdateAspect();
            _cropSavedWidth = _sourceSize.Width;
            _cropSavedHeight = _sourceSize.Height;
            _misalignmentIgnored = false;
            _overlay.ShowMisalignment(false);
            PersistLayoutIfAny();
            _overlay.ShowHint(_crop?.IsFull == true ? "Crop cleared." : "Crop applied.");
        }
    }

    private void UpdateAspect()
    {
        if (_mirror is null)
        {
            return;
        }

        if (_sourceSize.Width <= 0 || _sourceSize.Height <= 0)
        {
            _mirror.SetAspect(16.0 / 9.0, _aspectLock);
            return;
        }

        _mirror.SetAspect(AspectMath.GetVisibleAspect(_crop, _sourceSize), _aspectLock);
    }

    private void UpdateMisalignmentBadge()
    {
        if (_overlay is null)
        {
            return;
        }

        var misaligned = _crop is not null &&
                         CropMath.IsMisaligned(
                             _cropSavedWidth,
                             _cropSavedHeight,
                             _sourceSize.Width,
                             _sourceSize.Height);

        _overlay.ShowMisalignment(misaligned && !_misalignmentIgnored);
    }

    private void ShowLayoutsMenu()
    {
        if (_overlay is null)
        {
            return;
        }

        var menu = new ContextMenu
        {
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
            FontSize = 12,
        };
        var save = new MenuItem { Header = "Save current layout..." };
        save.Click += (_, _) => SaveLayout();
        menu.Items.Add(save);

        var layouts = _layouts.GetLayouts(Target.ExecutablePath);
        if (layouts.Count > 0)
        {
            menu.Items.Add(new Separator());
            var lastUsed = _layouts.GetLastUsed(Target.ExecutablePath);
            foreach (var layout in layouts.OrderByDescending(l => l.UpdatedUtc))
            {
                var item = new MenuItem
                {
                    Header = layout.Name + (layout.Id == lastUsed?.Id ? "  (last used)" : string.Empty),
                    IsCheckable = true,
                    IsChecked = layout.Id == lastUsed?.Id,
                };
                var captured = layout;
                item.Click += (_, _) => ApplyLayout(captured);
                menu.Items.Add(item);
            }
        }

        menu.Items.Add(new Separator());
        var clear = new MenuItem { Header = "Clear crop" };
        clear.Click += (_, _) =>
        {
            _crop = null;
            _engine.Update(null, _opacity);
            UpdateAspect();
            _misalignmentIgnored = false;
            _overlay?.ShowMisalignment(false);
            PersistLayoutIfAny();
        };
        menu.Items.Add(clear);

        _overlay.OpenLayoutsMenu(menu);
    }

    private void SaveLayout()
    {
        var suggested = $"Layout {_layouts.GetLayouts(Target.ExecutablePath).Count + 1}";
        var name = _dialogs.PromptForName("Save layout", "Name this layout", suggested);
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        var layout = SnapshotLayout();
        layout.Id = Guid.NewGuid().ToString("N");
        layout.Name = name.Trim();
        _layouts.SaveLayout(Target.ExecutablePath, layout);
        _overlay?.ShowHint($"Saved layout '{layout.Name}'.");
    }

    private void ApplyLayout(SavedLayout layout)
    {
        if (_mirror is null)
        {
            return;
        }

        _crop = layout.Crop?.Normalized();
        _opacity = Math.Clamp(layout.Opacity, 0.2, 1.0);
        _aspectLock = layout.AspectLock;
        ApplyTopmost(layout.Topmost);
        _cropSavedWidth = layout.SourceWidth;
        _cropSavedHeight = layout.SourceHeight;
        _misalignmentIgnored = false;

        _engine.Update(_crop, _opacity);
        _overlay?.SetOpacityValue(_opacity);
        _overlay?.SetAspectLock(_aspectLock);
        UpdateAspect();

        if (layout.Width > 0 && layout.Height > 0)
        {
            var box = MonitorClamp.Clamp(layout.Bounds, MonitorInterop.GetMonitors());
            _mirror.ApplyScreenRect(box);
            PositionOverlay();
        }

        UpdateMisalignmentBadge();
        _layouts.SetLastUsed(Target.ExecutablePath, layout.Id);
        _overlay?.ShowHint($"Applied layout '{layout.Name}'.");
    }

    private SavedLayout SnapshotLayout()
    {
        ScreenRect rect = default;
        if (_mirror is not null)
        {
            WindowInterop.TryGetWindowRect(_mirror.Handle, out rect);
        }

        var monitor = _mirror is not null ? MonitorInterop.GetMonitorForWindow(_mirror.Handle) : null;
        var dpi = _mirror is not null ? MonitorInterop.GetDpiScale(_mirror.Handle) : 1.0;

        return new SavedLayout
        {
            Name = "Layout",
            Mode = ViewerMode.Mirror,
            Chromeless = false,
            Topmost = _mirror?.Topmost ?? true,
            Left = rect.Left,
            Top = rect.Top,
            Width = rect.Width,
            Height = rect.Height,
            MonitorDeviceName = monitor?.DeviceName,
            DpiScale = dpi,
            Crop = _crop,
            SourceWidth = _sourceSize.Width,
            SourceHeight = _sourceSize.Height,
            Opacity = _opacity,
            AspectLock = _aspectLock,
            UpdatedUtc = DateTimeOffset.UtcNow,
        };
    }

    /// <summary>Keeps the last-used layout in step with the box. Saving a new layout is always a user action.</summary>
    private void PersistLayoutIfAny()
    {
        var existing = _layouts.GetLastUsed(Target.ExecutablePath);
        if (existing is null || _mirror is null)
        {
            return;
        }

        var current = SnapshotLayout();
        existing.Left = current.Left;
        existing.Top = current.Top;
        existing.Width = current.Width;
        existing.Height = current.Height;
        existing.MonitorDeviceName = current.MonitorDeviceName;
        existing.DpiScale = current.DpiScale;
        existing.Crop = current.Crop;
        existing.SourceWidth = current.SourceWidth;
        existing.SourceHeight = current.SourceHeight;
        existing.Opacity = current.Opacity;
        existing.AspectLock = current.AspectLock;
        existing.Topmost = current.Topmost;
        _layouts.SaveLayout(Target.ExecutablePath, existing);
    }

    private void OnSourceClosed()
    {
        if (_closed || _stopped)
        {
            return;
        }

        _closed = true;
        _watchTimer?.Stop();
        _observer?.Dispose();
        Cleanup();
        RaiseEnded("The source window closed.");
    }

    private void Cleanup()
    {
        _watchTimer?.Stop();
        _watchTimer = null;
        _observer?.Dispose();
        _observer = null;
        _engine.Detach();

        if (_mirror is not null)
        {
            _mirror.AllowClose = true;
        }

        try
        {
            _overlay?.Close();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Closing the mirror overlay failed.");
        }

        try
        {
            _mirror?.Close();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Closing the mirror window failed.");
        }

        _overlay = null;
        _mirror = null;
    }

    private static ScreenRect DefaultBox(IReadOnlyList<MonitorBounds> monitors, ScreenRect sourceBounds)
    {
        var monitor = monitors.FirstOrDefault(m => m.WorkArea.IntersectsWith(sourceBounds))
                      ?? monitors.FirstOrDefault(m => m.IsPrimary)
                      ?? monitors.FirstOrDefault();

        if (monitor is null)
        {
            return new ScreenRect(80, 80, 640, 360);
        }

        var work = monitor.WorkArea;
        var width = Math.Min(720, Math.Max(280, work.Width / 2));
        var height = (int)Math.Round(width * 9.0 / 16.0);
        var left = work.Left + work.Width - width - 28;
        var top = work.Top + 64;
        return MonitorClamp.Clamp(new ScreenRect(left, top, width, height), monitors);
    }
}
