using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using H.NotifyIcon;
using Microsoft.Extensions.Logging;
using ViWer.Core.Abstractions;
using ViWer.Core.Models;

namespace ViWer.App.Infrastructure;

/// <summary>The tray icon and its menu, rebuilt whenever the session list changes.</summary>
public sealed class TrayService : IDisposable
{
    private readonly ISessionManager _sessions;
    private readonly ILogger<TrayService> _logger;
    private readonly TaskbarIcon _icon;
    private bool _disposed;

    public TrayService(ISessionManager sessions, ILogger<TrayService> logger)
    {
        _sessions = sessions;
        _logger = logger;

        _icon = new TaskbarIcon
        {
            ToolTipText = "ViWer",
            IconSource = LoadIcon(),
            ContextMenu = BuildMenu(),
        };

        _icon.TrayLeftMouseUp += (_, _) => ShowMainWindow();
        _icon.TrayMouseDoubleClick += (_, _) => ShowMainWindow();
        // Keep a normal process: ViWer shows windows, not only a tray icon.
        _icon.ForceCreate(enablesEfficiencyMode: false);

        _sessions.SessionsChanged += OnSessionsChanged;
        _sessions.SessionEnded += OnSessionEnded;
    }

    private void OnSessionsChanged(object? sender, EventArgs e) => RebuildMenu();

    private void OnSessionEnded(object? sender, SessionEndedEventArgs e)
    {
        RebuildMenu();
        if (!e.Reason.Contains("closed", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        try
        {
            _icon.ShowNotification("ViWer session ended", e.Reason);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Could not show the tray notification.");
        }
    }

    private void RebuildMenu()
    {
        try
        {
            _icon.ContextMenu = BuildMenu();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Rebuilding the tray menu failed.");
        }
    }

    private ContextMenu BuildMenu()
    {
        var menu = new ContextMenu();

        var show = new MenuItem { Header = "Show ViWer", FontWeight = FontWeights.SemiBold };
        show.Click += (_, _) => ShowMainWindow();
        menu.Items.Add(show);

        var sessions = _sessions.Sessions;
        if (sessions.Count > 0)
        {
            menu.Items.Add(new Separator());
            foreach (var session in sessions)
            {
                var mode = session.Mode == ViewerMode.RealWindow ? "Real Window" : "Mirror";
                var parent = new MenuItem { Header = $"{session.AppName}  ({mode})" };

                var focus = new MenuItem { Header = "Show" };
                focus.Click += (_, _) => _sessions.Focus(session.Id);
                parent.Items.Add(focus);

                var stop = new MenuItem { Header = "Stop viewing" };
                stop.Click += (_, _) => _ = _sessions.StopAsync(session.Id);
                parent.Items.Add(stop);

                menu.Items.Add(parent);
            }
        }

        menu.Items.Add(new Separator());

        var restoreAll = new MenuItem { Header = "Restore all and stop", IsEnabled = sessions.Count > 0 };
        restoreAll.Click += (_, _) => _ = _sessions.StopAllAsync();
        menu.Items.Add(restoreAll);

        var exit = new MenuItem { Header = "Exit" };
        exit.Click += (_, _) => (Application.Current as App)?.ShutdownApplication();
        menu.Items.Add(exit);

        return menu;
    }

    private static void ShowMainWindow() =>
        (Application.Current.MainWindow as Views.MainWindow)?.ShowFromTray();

    private static ImageSource LoadIcon()
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.UriSource = new Uri("pack://application:,,,/Assets/ViWer.ico", UriKind.Absolute);
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        image.Freeze();
        return image;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _sessions.SessionsChanged -= OnSessionsChanged;
        _sessions.SessionEnded -= OnSessionEnded;
        _icon.Dispose();
    }
}
