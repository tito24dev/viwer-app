using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Microsoft.Extensions.Logging;
using ViWer.App.Infrastructure;
using ViWer.App.ViewModels;
using ViWer.Core.Abstractions;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace ViWer.App.Views;

public partial class MainWindow : FluentWindow
{
    private readonly MainViewModel _viewModel;
    private readonly ISettingsStore _settings;
    private readonly ILogger<MainWindow> _logger;
    private HwndSource? _source;
    private int _activationMessage;
    private bool _watchingTheme;

    public MainWindow(MainViewModel viewModel, ISettingsStore settings, ILogger<MainWindow> logger)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _settings = settings;
        _logger = logger;
        DataContext = viewModel;
        Loaded += OnLoaded;
        StateChanged += (_, _) => _logger.LogInformation("Main window state changed: {State}.", WindowState);
    }

    /// <summary>Shows the window and brings it to the front. The tray icon calls this.</summary>
    public void ShowFromTray()
    {
        if (!IsVisible)
        {
            Show();
        }

        ShowInTaskbar = true;
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    /// <summary>Creates the handle without showing the window, so a second launch can still reach it.</summary>
    public void PrepareHiddenStart()
    {
        ShowActivated = false;
        ShowInTaskbar = false;
        WindowState = WindowState.Minimized;
        _ = new WindowInteropHelper(this).EnsureHandle();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _logger.LogInformation(
            "Main window loaded. Visible={Visible}, State={State}, Handle=0x{Handle:X}.",
            IsVisible,
            WindowState,
            new WindowInteropHelper(this).Handle);

        if (!_watchingTheme)
        {
            _watchingTheme = true;
            SystemThemeWatcher.Watch(this, WindowBackdropType.Mica, true);
        }

        if (!ThemeService.IsMicaSupported())
        {
            Background = (System.Windows.Media.Brush)FindResource("ViwerWindowBrush");
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _source = (HwndSource)PresentationSource.FromVisual(this)!;
        _activationMessage = SingleInstance.ActivationMessage;
        _source.AddHook(WndProc);
    }

    protected override void OnClosed(EventArgs e)
    {
        _source?.RemoveHook(WndProc);
        _source = null;
        base.OnClosed(e);

        if ((Application.Current as App)?.IsShuttingDown != true && !_settings.Current.CloseToTray)
        {
            (Application.Current as App)?.ShutdownApplication();
        }
    }

    private void OnOpenSettings(object sender, RoutedEventArgs e)
    {
        var dialog = new SettingsDialog(_settings) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            _viewModel.ReapplySelectionHints();
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _logger.LogInformation("Main window is closing. CloseToTray={CloseToTray}.", _settings.Current.CloseToTray);
        if ((Application.Current as App)?.IsShuttingDown != true && _settings.Current.CloseToTray)
        {
            e.Cancel = true;
            Hide();
            ShowInTaskbar = false;
            _logger.LogInformation("Main window hidden to the tray.");
            return;
        }

        base.OnClosing(e);
    }

    private nint WndProc(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == _activationMessage && _activationMessage != 0)
        {
            Dispatcher.BeginInvoke(() =>
            {
                ShowFromTray();
                Topmost = true;
                Topmost = false;
            });
            handled = true;
        }

        return nint.Zero;
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _viewModel.ConfirmCommand.CanExecute(null))
        {
            _viewModel.ConfirmCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnListDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_viewModel.ConfirmCommand.CanExecute(null))
        {
            _viewModel.ConfirmCommand.Execute(null);
        }
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
            return;
        }

        base.OnPreviewKeyDown(e);
    }
}
