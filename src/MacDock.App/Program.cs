using MacDock.Core.Shell;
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

            default:
                var app = new App();
                app.InitializeComponent();
                return app.Run();
        }
    }

    internal static TaskbarGuard NewGuard() => new(new TaskbarController(), TaskbarGuard.DefaultMarkerPath);
}
