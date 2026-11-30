using System.Windows;
using MacDock.App.Shell;
using MacDock.App.Views;
using MacDock.Core.Config;
using MacDock.Core.Dock;
using MacDock.Core.Windows;
using MacDock.Interop;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace MacDock.App;

/// <summary>
/// Composition root: the only place that knows concrete types. Everything else receives its
/// dependencies through constructors, which is what keeps Core testable without Windows.
/// </summary>
public partial class App : Application
{
    internal const string SingleInstanceMutexName = @"Local\MacDock.SingleInstance";

    private Mutex? _singleInstance;
    private IHost? _host;

    // Static so the crash handler can reach it even if startup failed half-way.
    private static TaskbarOwnership? s_taskbar;

    /// <summary>Where unhandled exceptions are written, since a WinExe has no console to show them.</summary>
    public static string CrashLogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MacDock", "crash.log");

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) => { ReportCrash(args.Exception); args.Handled = true; Shutdown(1); };
        AppDomain.CurrentDomain.UnhandledException += (_, args) => ReportCrash(args.ExceptionObject as Exception);

        _singleInstance = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool createdNew);
        if (!createdNew)
        {
            Shutdown();
            return;
        }

        // WPF animations tick at 60 fps unless told otherwise; match the display (e.g. 165 Hz).
        System.Windows.Media.Animation.Timeline.DesiredFrameRateProperty.OverrideMetadata(
            typeof(System.Windows.Media.Animation.Timeline),
            new FrameworkPropertyMetadata { DefaultValue = (int?)Display.PrimaryRefreshRate() });

        var builder = Host.CreateApplicationBuilder(e.Args);
        builder.Services.AddSingleton<IConfigStore>(_ => new JsonConfigStore(JsonConfigStore.DefaultPath));
        builder.Services.AddSingleton<IAppLauncher, ShellAppLauncher>();
        builder.Services.AddSingleton<IIconProvider, ShellIconProvider>();
        builder.Services.AddSingleton<WindowTracker>();
        builder.Services.AddSingleton<IWindowService>(sp => sp.GetRequiredService<WindowTracker>());
        builder.Services.AddSingleton<TaskbarOwnership>();
        builder.Services.AddSingleton<DockViewModel>();
        builder.Services.AddSingleton<DockWindow>();
        _host = builder.Build();

        EnsureConfigFileExists(_host.Services.GetRequiredService<IConfigStore>());

        var settings = _host.Services.GetRequiredService<DockViewModel>().Settings;
        s_taskbar = _host.Services.GetRequiredService<TaskbarOwnership>();
        if (settings.ReplaceTaskbar) s_taskbar.Activate();
        SessionEnding += (_, _) => s_taskbar?.Deactivate();
        SyncStartAtLogin(settings.StartAtLogin);

        var tracker = _host.Services.GetRequiredService<WindowTracker>();
        tracker.Changed += (_, _) => s_taskbar?.EnforceHidden(); // Explorer sometimes re-shows the taskbar
        tracker.Start();
        _host.Services.GetRequiredService<DockWindow>().Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        s_taskbar?.Deactivate();
        _host?.Dispose();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }

    /// <summary>Keeps the login entry in sync with the setting (and with where MacDock now lives).</summary>
    internal static void SyncStartAtLogin(bool enabled)
    {
        try
        {
            if (enabled) StartupRegistration.Enable(SelfLaunch.LoginCommand());
            else StartupRegistration.Disable();
        }
        catch (UnauthorizedAccessException) { }
        catch (System.Security.SecurityException) { }
    }

    private static void ReportCrash(Exception? ex)
    {
        s_taskbar?.Deactivate(); // never leave the user without a taskbar, even while the dialog is up
        string text = $"[{DateTime.Now:O}] {ex}{Environment.NewLine}";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(CrashLogPath)!);
            File.AppendAllText(CrashLogPath, text);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        Console.Error.WriteLine(text); // visible when started with `dotnet run`
        MessageBox.Show($"MacDock hit an error and will close.\n\n{ex?.Message}\n\nDetails: {CrashLogPath}", "MacDock", MessageBoxButton.OK, MessageBoxImage.Error);
    }

    /// <summary>Writes the default config on first run so the user has a file to edit.</summary>
    private static void EnsureConfigFileExists(IConfigStore store)
    {
        if (!File.Exists(JsonConfigStore.DefaultPath))
            store.Save(store.Load());
    }
}
