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
        Program.NewGuard().Restore();
    }

    /// <summary>Starts a watchdog for the current process.</summary>
    public static Process? Start()
    {
        var (file, prefix) = SelfLaunch.Command();
        try
        {
            return Process.Start(new ProcessStartInfo(file, $"{prefix}--watchdog {Environment.ProcessId}")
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
