using System.Diagnostics;

namespace MacDock.App;

/// <summary>
/// The safety net for anti-goal #1. A separate process can't be taken down by a crash or a Task Manager
/// "End task" on the dock, so it waits for the dock to exit and then restores the taskbar. If the dock
/// already restored it on a clean exit, the restore is a no-op.
/// </summary>
internal static class Watchdog
{
    public static void Run(int parentPid)
    {
        try
        {
            using var parent = Process.GetProcessById(parentPid);
            parent.WaitForExit();
        }
        catch (ArgumentException) { /* already gone */ }
        catch (InvalidOperationException) { }

        Thread.Sleep(300); // let a clean shutdown finish its own restore first

        // If the user already started a new dock, it owns the taskbar now (it restored our dock's leftover
        // state when it took over). Checked under the guard lock, so it can't change while we restore.
        Program.NewGuard().Restore(skipIf: AnotherDockIsRunning);
    }

    private static bool AnotherDockIsRunning()
    {
        if (!Mutex.TryOpenExisting(App.SingleInstanceMutexName, out var mutex)) return false;
        mutex.Dispose();
        return true;
    }

    /// <summary>
    /// Starts a watchdog for the current process through a short-lived launcher, so the watchdog isn't a
    /// child of the dock and survives Task Manager ending the dock's process tree. Returns whether the
    /// watchdog is running.
    /// </summary>
    public static bool Start()
    {
        using var launcher = StartSelf($"--spawn-watchdog {Environment.ProcessId}");
        if (launcher is null || !launcher.WaitForExit(TimeSpan.FromSeconds(15))) return false;
        return launcher.ExitCode == 0;
    }

    /// <summary>Launcher mode: start the watchdog for <paramref name="dockPid"/>, then exit.</summary>
    public static bool Spawn(int dockPid)
    {
        using var watchdog = StartSelf($"--watchdog {dockPid}");
        return watchdog is not null;
    }

    private static Process? StartSelf(string args)
    {
        var (file, prefix) = SelfLaunch.Command();
        try
        {
            return Process.Start(new ProcessStartInfo(file, prefix + args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            });
        }
        catch (System.ComponentModel.Win32Exception) { return null; }
    }
}

/// <summary>How to start MacDock again (watchdog, login entry). There's no MacDock.exe, so normally it's
/// the dotnet host followed by the path of MacDock.dll.</summary>
internal static class SelfLaunch
{
    public static (string File, string ArgsPrefix) Command()
    {
        string host = Environment.ProcessPath ?? "dotnet";
        bool viaDotnet = Path.GetFileNameWithoutExtension(host).Equals("dotnet", StringComparison.OrdinalIgnoreCase);
        return viaDotnet ? (host, $"\"{typeof(Program).Assembly.Location}\" ") : (host, "");
    }

    public static string LoginCommand()
    {
        var (file, prefix) = Command();
        return string.IsNullOrEmpty(prefix)
            ? $"\"{file}\""
            : Core.Shell.StartupCommand.Build(file, typeof(Program).Assembly.Location);
    }
}
