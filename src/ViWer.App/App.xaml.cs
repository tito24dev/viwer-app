using System.IO;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using Serilog.Events;
using ViWer.App.Infrastructure;
using ViWer.App.ViewModels;
using ViWer.App.Views;
using ViWer.Core;
using ViWer.Core.Abstractions;

namespace ViWer.App;

public partial class App : Application
{
    private IHost? _host;
    private SingleInstance? _singleInstance;
    private bool _sessionManagerDisposed;

    public static new App Current => (App)Application.Current;

    public bool IsShuttingDown { get; private set; }

    public IServiceProvider Services =>
        _host?.Services ?? throw new InvalidOperationException("ViWer is still starting.");

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var paths = new AppPaths();
        paths.EnsureCreated();
        ConfigureLogging(paths);

        _singleInstance = SingleInstance.Create();
        if (!_singleInstance.IsFirstInstance)
        {
            SingleInstance.SignalFirstInstance();
            _singleInstance.Dispose();
            _singleInstance = null;
            Shutdown();
            return;
        }

        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        RegisterExceptionHandlers();

        try
        {
            _host = new HostBuilder()
                .UseSerilog(Log.Logger)
                .ConfigureServices(services => ServiceRegistration.Configure(services, paths))
                .Build();

            await _host.StartAsync();

            Services.GetRequiredService<ThemeService>().Initialize();
            Services.GetRequiredService<TrayService>();

            var main = Services.GetRequiredService<MainWindow>();
            MainWindow = main;

            var settings = Services.GetRequiredService<ISettingsStore>().Current;
            if (settings.StartMinimizedToTray)
            {
                main.PrepareHiddenStart();
                Log.Information("ViWer started minimized to the tray.");
            }
            else
            {
                main.Show();
                Log.Information(
                    "Main window shown: visible={Visible}, state={State}, handle=0x{Handle:X}.",
                    main.IsVisible,
                    main.WindowState,
                    new System.Windows.Interop.WindowInteropHelper(main).Handle);
            }

            Services.GetRequiredService<MainViewModel>().StartAutoRefresh();
            RegisterHotkeys();

            Log.Information("ViWer started.");
            _ = OfferRecoveryAsync();
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "ViWer could not start.");
            Log.CloseAndFlush();
            MessageBox.Show(
                "ViWer could not start.\r\n\r\n" + ex.Message + "\r\n\r\n" + paths.LogsDirectory,
                "ViWer",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    public void ShutdownApplication()
    {
        if (IsShuttingDown)
        {
            return;
        }

        IsShuttingDown = true;
        RestoreEverythingSynchronously();

        TryGet<IHotkeyService>()?.Dispose();
        TryGet<TrayService>()?.Dispose();

        Log.Information("ViWer is shutting down.");
        Log.CloseAndFlush();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (!IsShuttingDown)
        {
            RestoreEverythingSynchronously();
        }

        _sessionManagerDisposed = true;
        _host?.Dispose();
        _host = null;
        _singleInstance?.Dispose();
        _singleInstance = null;
        base.OnExit(e);
    }

    private void RegisterHotkeys()
    {
        IHotkeyService hotkeys;
        try
        {
            hotkeys = Services.GetRequiredService<IHotkeyService>();
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Global hotkeys are unavailable.");
            return;
        }

        var conflicts = hotkeys.RegisterDefaults();
        hotkeys.MediaKeyPressed += (_, command) => TryGet<IMediaKeyService>()?.Send(command);
        hotkeys.EmergencyRestorePressed += (_, _) =>
            Dispatcher.BeginInvoke(new Action(() => _ = RestoreEverythingAsync()));

        if (conflicts.Count > 0)
        {
            var text = string.Join(" ", conflicts);
            Log.Warning("Hotkey conflicts: {Conflicts}", text);
            var viewModel = TryGet<MainViewModel>();
            if (viewModel is not null)
            {
                viewModel.StatusText = "Some global hotkeys are already in use: " + text;
            }
        }
    }

    private async Task RestoreEverythingAsync()
    {
        try
        {
            var sessions = TryGet<ISessionManager>();
            if (sessions is not null)
            {
                await sessions.StopAllAsync();
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Emergency restore failed.");
        }
    }

    private void RestoreEverythingSynchronously()
    {
        if (_sessionManagerDisposed)
        {
            return;
        }

        try
        {
            TryGet<ISessionManager>()?.RestoreAllSynchronously();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Synchronous session restore failed.");
        }
    }

    private async Task OfferRecoveryAsync()
    {
        await Task.Delay(700);
        try
        {
            var recovery = TryGet<RecoveryService>();
            if (recovery is not null)
            {
                await recovery.OfferRestoreAsync();
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "The crash-recovery offer failed.");
        }
    }

    private void RegisterExceptionHandlers()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Fatal(e.Exception, "Unhandled UI exception.");
        e.Handled = true;
        RestoreEverythingSynchronously();
        MessageBox.Show(
            "ViWer hit an unexpected error and will close. Every modified window was restored.\r\n\r\n" +
            e.Exception.Message,
            "ViWer",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        Shutdown(1);
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        Log.Fatal(e.ExceptionObject as Exception, "Unhandled domain exception.");
        RestoreEverythingSynchronously();
        Log.CloseAndFlush();
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        Log.Error(e.Exception, "Unobserved task exception.");
        e.SetObserved();
    }

    private T? TryGet<T>()
        where T : class
    {
        try
        {
            return _host?.Services.GetService<T>();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static void ConfigureLogging(AppPaths paths)
    {
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .WriteTo.File(
                Path.Combine(paths.LogsDirectory, "viwer-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 7,
                shared: false)
            .CreateLogger();

        Log.Information("ViWer log started. Root: {Root}", paths.Root);
    }
}
