using MacDock.Core.Shell;
using MacDock.App.Shell;
using MacDock.Interop;

namespace MacDock.App;

/// <summary>
/// Entry point. The recovery modes run before (and without) WPF so they stay small and can't be broken
/// by anything UI-related: <c>--restore</c> gives the taskbar back, <c>--watchdog</c> waits for the dock
/// to exit and then does the same.
/// </summary>
public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var commandLine = CommandLine.Parse(args);
        switch (commandLine.Mode)
        {
            case LaunchMode.Restore:
                NewGuard().Restore();
                return 0;

            case LaunchMode.Watchdog:
                Watchdog.Run(commandLine.WatchdogParentPid!.Value);
                return 0;

            case LaunchMode.SpawnWatchdog:
                return Watchdog.Spawn(commandLine.WatchdogParentPid!.Value) ? 0 : 1;

            default:
                ConsoleWindow.DetachIfOwned(); // started from the login entry: no console window
                var app = new App();
                app.InitializeComponent();
                return app.Run();
        }
    }

    internal static TaskbarGuard NewGuard() => NewGuard(new TaskbarController());

    internal static TaskbarGuard NewGuard(TaskbarController taskbar) =>
        new(taskbar, TaskbarGuard.DefaultMarkerPath, () => NamedLock.Acquire(NamedLock.TaskbarGuardName));
}
