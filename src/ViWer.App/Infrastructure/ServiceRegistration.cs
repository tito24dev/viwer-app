using Microsoft.Extensions.DependencyInjection;
using ViWer.App.Sessions;
using ViWer.App.ViewModels;
using ViWer.App.Views;
using ViWer.Core;
using ViWer.Core.Abstractions;
using ViWer.Core.Services;

namespace ViWer.App.Infrastructure;

/// <summary>Composition root. Interfaces live in Core; the session manager lives here because it owns WPF windows.</summary>
public static class ServiceRegistration
{
    public static void Configure(IServiceCollection services, AppPaths paths)
    {
        services.AddSingleton(paths);

        services.AddSingleton<SerializedWindowDispatcher>();
        services.AddSingleton<IWindowEnumerator, WindowEnumerator>();
        services.AddSingleton<IWindowController, WindowController>();
        services.AddSingleton<ICompatibilityAnalyzer, CompatibilityAnalyzer>();
        services.AddSingleton<ILayoutStore, LayoutStore>();
        services.AddSingleton<ISettingsStore, SettingsStore>();
        services.AddSingleton<IRestoreJournal, RestoreJournal>();
        services.AddSingleton<IIconSource, ShellIconSource>();
        services.AddSingleton<IMediaKeyService, MediaKeyService>();
        services.AddSingleton<IHotkeyService, HotkeyService>();

        services.AddSingleton<IconCache>();
        services.AddSingleton<ThemeService>();
        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton<ISessionManager, SessionManager>();
        services.AddSingleton<RecoveryService>();

        services.AddSingleton<MainViewModel>();
        services.AddSingleton<MainWindow>();
        services.AddSingleton<TrayService>();
    }
}
