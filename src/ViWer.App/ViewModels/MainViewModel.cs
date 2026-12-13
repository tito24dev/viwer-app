using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Data;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using ViWer.App.Infrastructure;
using ViWer.Core;
using ViWer.Core.Abstractions;
using ViWer.Core.Interop;
using ViWer.Core.Models;

namespace ViWer.App.ViewModels;

/// <summary>The picker list, merged in place every two seconds so selection and scroll survive.</summary>
public partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly IWindowEnumerator _enumerator;
    private readonly ICompatibilityAnalyzer _analyzer;
    private readonly ILayoutStore _layouts;
    private readonly ISettingsStore _settings;
    private readonly ISessionManager _sessions;
    private readonly IDialogService _dialogs;
    private readonly IconCache _icons;
    private readonly ILogger<MainViewModel> _logger;
    private readonly DispatcherTimer _refreshTimer;
    private readonly bool _viewerElevated;
    private bool _refreshing;
    private bool _started;

    [ObservableProperty]
    private WindowItemViewModel? _selectedWindow;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private ViewerMode _mode = ViewerMode.RealWindow;

    [ObservableProperty]
    private bool _chromeless = true;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _statusText = "Choose an app, then press View this window.";

    [ObservableProperty]
    private string _countText = string.Empty;

    [ObservableProperty]
    private string? _savedLayoutHint;

    [ObservableProperty]
    private bool _isListEmpty;

    public MainViewModel(
        IWindowEnumerator enumerator,
        ICompatibilityAnalyzer analyzer,
        ILayoutStore layouts,
        ISettingsStore settings,
        ISessionManager sessions,
        IDialogService dialogs,
        IconCache icons,
        ILogger<MainViewModel> logger)
    {
        _enumerator = enumerator;
        _analyzer = analyzer;
        _layouts = layouts;
        _settings = settings;
        _sessions = sessions;
        _dialogs = dialogs;
        _icons = icons;
        _logger = logger;

        WindowsView = CollectionViewSource.GetDefaultView(Windows);
        WindowsView.Filter = FilterWindow;
        Windows.CollectionChanged += OnWindowsCollectionChanged;

        _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _refreshTimer.Tick += async (_, _) => await RefreshQuietlyAsync();

        _viewerElevated = ProcessInterop.IsCurrentProcessElevated();
        _sessions.SessionsChanged += OnSessionsChanged;
    }

    public ObservableCollection<WindowItemViewModel> Windows { get; } = new();

    public ICollectionView WindowsView { get; }

    public bool IsRealWindowMode
    {
        get => Mode == ViewerMode.RealWindow;
        set
        {
            if (value)
            {
                Mode = ViewerMode.RealWindow;
            }
        }
    }

    public bool IsMirrorMode
    {
        get => Mode == ViewerMode.Mirror;
        set
        {
            if (value)
            {
                Mode = ViewerMode.Mirror;
            }
        }
    }

    public bool HasSelection => SelectedWindow is not null;

    public void StartAutoRefresh()
    {
        if (_started)
        {
            return;
        }

        _started = true;
        _refreshTimer.Start();
        RefreshCommand.Execute(null);
    }

    [RelayCommand]
    private Task RefreshAsync() => RefreshCoreAsync(quiet: false);

    private async Task RefreshCoreAsync(bool quiet)
    {
        if (_refreshing)
        {
            return;
        }

        _refreshing = true;
        try
        {
            var selected = SelectedWindow?.Handle ?? nint.Zero;
            var descriptors = await _enumerator.EnumerateAsync();
            Merge(descriptors, selected);
            if (!quiet)
            {
                StatusText = "List updated.";
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Window enumeration failed.");
            if (!quiet)
            {
                StatusText = "Could not read the window list. ViWer keeps trying.";
            }
        }
        finally
        {
            _refreshing = false;
        }
    }

    private async Task RefreshQuietlyAsync()
    {
        if (_refreshing || IsBusy)
        {
            return;
        }

        await RefreshCoreAsync(quiet: true);
    }

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private async Task ConfirmAsync()
    {
        if (SelectedWindow is null)
        {
            return;
        }

        IsBusy = true;
        ConfirmCommand.NotifyCanExecuteChanged();
        try
        {
            var target = SelectedWindow.Descriptor;
            var layout = _settings.Current.AutoApplyLastLayout
                ? _layouts.GetLastUsed(target.ExecutablePath)
                : null;

            var mode = Mode;
            var proceed = false;

            // At most three passes: switch mode once, show the new findings, then continue or stop.
            for (var attempt = 0; attempt < 3 && !proceed; attempt++)
            {
                var warnings = _analyzer.Analyze(
                    target,
                    mode,
                    new AnalysisOptions(_viewerElevated));

                if (warnings.Count == 0)
                {
                    proceed = true;
                    break;
                }

                var decision = _dialogs.ShowWarnings(target, warnings, mode);
                switch (decision)
                {
                    case WarningDecision.Cancel:
                        return;
                    case WarningDecision.RestartElevated:
                        RestartElevated();
                        return;
                    case WarningDecision.SwitchMode:
                        mode = mode == ViewerMode.RealWindow ? ViewerMode.Mirror : ViewerMode.RealWindow;
                        break;
                    case WarningDecision.Continue:
                        proceed = true;
                        break;
                }
            }

            if (!proceed)
            {
                return;
            }

            Mode = mode;
            var options = new ViewerOptions
            {
                Mode = mode,
                Chromeless = mode == ViewerMode.RealWindow && (layout?.Chromeless ?? Chromeless),
                Topmost = true,
                Opacity = layout?.Opacity ?? 1.0,
                AspectLock = layout?.AspectLock ?? false,
                Crop = mode == ViewerMode.Mirror ? layout?.Crop : null,
                Layout = layout,
            };

            await _sessions.StartAsync(target, options);
            _layouts.SetLastMode(target.ExecutablePath, mode);

            StatusText = mode == ViewerMode.RealWindow
                ? $"{target.AppName} is now floating on top. Use its toolbar to stop."
                : $"{target.AppName} is mirrored. The original window is unchanged.";
        }
        catch (ViwerException ex)
        {
            _logger.LogWarning(ex, "Starting the session failed.");
            _dialogs.ShowError("Could not start viewing", ex.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected failure while starting a session.");
            _dialogs.ShowError(
                "Could not start viewing",
                "Something unexpected went wrong. The details are in the ViWer log.");
        }
        finally
        {
            IsBusy = false;
            ConfirmCommand.NotifyCanExecuteChanged();
        }
    }

    private bool CanConfirm() => SelectedWindow is not null && !IsBusy;

    private void Merge(IReadOnlyList<WindowDescriptor> descriptors, nint selectedHandle)
    {
        var existing = Windows.ToDictionary(w => w.Handle);
        var sorted = descriptors
            .OrderBy(d => d.AppName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(d => d.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        for (var index = 0; index < sorted.Count; index++)
        {
            var descriptor = sorted[index];
            if (existing.TryGetValue(descriptor.Handle, out var item))
            {
                var previousPath = item.Descriptor.ExecutablePath;
                item.Update(descriptor);

                // Retry the icon when a previously unreadable path resolves.
                if (item.Icon is null &&
                    (!item.IconRequested ||
                     !string.Equals(previousPath, descriptor.ExecutablePath, StringComparison.OrdinalIgnoreCase)))
                {
                    item.IconRequested = false;
                    _ = LoadIconAsync(item);
                }

                var currentIndex = Windows.IndexOf(item);
                if (currentIndex >= 0 && currentIndex != index)
                {
                    Windows.Move(currentIndex, index);
                }
            }
            else
            {
                var created = new WindowItemViewModel(descriptor);
                Windows.Insert(index, created);
                _ = LoadIconAsync(created);
            }
        }

        while (Windows.Count > sorted.Count)
        {
            Windows.RemoveAt(Windows.Count - 1);
        }

        foreach (var group in Windows.GroupBy(w => w.AppName, StringComparer.CurrentCultureIgnoreCase))
        {
            var show = group.Count() > 1;
            foreach (var item in group)
            {
                item.ShowTitleSubline = show;
            }
        }

        SelectedWindow = selectedHandle != nint.Zero
            ? Windows.FirstOrDefault(w => w.Handle == selectedHandle)
            : null;

        UpdateListState();
    }

    private async Task LoadIconAsync(WindowItemViewModel item)
    {
        if (item.IconRequested)
        {
            return;
        }

        item.IconRequested = true;
        if (item.Descriptor.ExecutablePath == WindowText.UnavailablePath)
        {
            return;
        }

        try
        {
            var icon = await _icons.GetAsync(item.Descriptor.ExecutablePath);
            if (icon is not null)
            {
                item.Icon = icon;
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Icon load failed for {Path}.", item.Descriptor.ExecutablePath);
        }
    }

    private bool FilterWindow(object candidate)
    {
        if (candidate is not WindowItemViewModel item)
        {
            return false;
        }

        var query = SearchText.Trim();
        if (query.Length == 0)
        {
            return true;
        }

        return item.AppName.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
               item.Title.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
               item.PathText.Contains(query, StringComparison.CurrentCultureIgnoreCase);
    }

    private void UpdateListState()
    {
        var visible = WindowsView.Cast<object>().Count();
        IsListEmpty = visible == 0;
        CountText = Windows.Count == 0
            ? "No windows"
            : visible == Windows.Count
                ? $"{Windows.Count} windows"
                : $"{visible} of {Windows.Count} windows";
    }

    partial void OnSearchTextChanged(string value)
    {
        WindowsView.Refresh();
        UpdateListState();
    }

    partial void OnSelectedWindowChanged(WindowItemViewModel? value)
    {
        ConfirmCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(HasSelection));

        if (value is null)
        {
            SavedLayoutHint = null;
            return;
        }

        var target = value.Descriptor;
        var lastMode = _layouts.GetLastMode(target.ExecutablePath);
        if (lastMode.HasValue && lastMode.Value != Mode)
        {
            Mode = lastMode.Value;
        }

        ReapplySelectionHints();
    }

    /// <summary>Recomputes the saved-layout hint after the settings dialog changes the option.</summary>
    public void ReapplySelectionHints()
    {
        if (SelectedWindow is null)
        {
            SavedLayoutHint = null;
            return;
        }

        var target = SelectedWindow.Descriptor;
        if (!string.IsNullOrEmpty(target.LayoutKey) && _settings.Current.AutoApplyLastLayout)
        {
            var layout = _layouts.GetLastUsed(target.ExecutablePath);
            SavedLayoutHint = layout is null ? null : $"Saved layout '{layout.Name}' will be applied.";
        }
        else
        {
            SavedLayoutHint = null;
        }
    }

    partial void OnModeChanged(ViewerMode value)
    {
        OnPropertyChanged(nameof(IsRealWindowMode));
        OnPropertyChanged(nameof(IsMirrorMode));
    }

    partial void OnIsBusyChanged(bool value) => ConfirmCommand.NotifyCanExecuteChanged();

    private void OnWindowsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        UpdateListState();

    private void OnSessionsChanged(object? sender, EventArgs e)
    {
        var count = _sessions.Sessions.Count;
        if (count == 0)
        {
            return;
        }

        StatusText = count == 1
            ? "1 session active."
            : $"{count} sessions active.";
    }

    private void RestartElevated()
    {
        try
        {
            var executable = Environment.ProcessPath;
            if (string.IsNullOrEmpty(executable))
            {
                _dialogs.ShowError("Could not restart", "ViWer could not find its own executable path.");
                return;
            }

            var startInfo = new ProcessStartInfo(executable)
            {
                UseShellExecute = true,
                Verb = "runas",
            };
            Process.Start(startInfo);
            (System.Windows.Application.Current as App)?.ShutdownApplication();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Elevated restart was cancelled or failed.");
            _dialogs.ShowError(
                "Restart was not started",
                "The administrator request was cancelled or blocked by Windows. You can still use Mirror mode.");
        }
    }

    public void Dispose()
    {
        _refreshTimer.Stop();
        Windows.CollectionChanged -= OnWindowsCollectionChanged;
        _sessions.SessionsChanged -= OnSessionsChanged;
    }
}
