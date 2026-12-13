using System.Windows;
using System.Windows.Input;
using ViWer.Core.Abstractions;
using Wpf.Ui.Controls;

namespace ViWer.App.Views;

public partial class SettingsDialog : FluentWindow
{
    private readonly ISettingsStore _store;
    private Key _pauseKey = Key.Space;

    public SettingsDialog(ISettingsStore store)
    {
        InitializeComponent();
        _store = store;

        var settings = store.Current;
        StartMinimizedToggle.IsChecked = settings.StartMinimizedToTray;
        CloseToTrayToggle.IsChecked = settings.CloseToTray;
        TaskbarToggle.IsChecked = settings.MirrorShowInTaskbar;
        AutoApplyToggle.IsChecked = settings.AutoApplyLastLayout;
        _pauseKey = Enum.TryParse<Key>(settings.PauseKey, ignoreCase: true, out var stored)
            ? stored
            : Key.Space;
        PauseKeyBox.Text = _pauseKey.ToString();
        PauseKeyBox.PreviewKeyDown += OnPauseKeyPreview;
    }

    private void OnPauseKeyPreview(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.None or Key.Tab or Key.Escape or Key.System or
            Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl or
            Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin)
        {
            return;
        }

        e.Handled = true;
        _pauseKey = e.Key;
        PauseKeyBox.Text = _pauseKey.ToString();
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        var settings = _store.Current;
        settings.StartMinimizedToTray = StartMinimizedToggle.IsChecked == true;
        settings.CloseToTray = CloseToTrayToggle.IsChecked == true;
        settings.MirrorShowInTaskbar = TaskbarToggle.IsChecked == true;
        settings.AutoApplyLastLayout = AutoApplyToggle.IsChecked == true;
        settings.PauseKey = _pauseKey.ToString();
        _store.Save();
        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
