namespace MacDock.Core.Shell;

public enum LaunchMode
{
    /// <summary>Run the dock.</summary>
    Normal,

    /// <summary><c>--restore</c>: give the taskbar back and exit (emergency recovery).</summary>
    Restore,

    /// <summary><c>--watchdog &lt;pid&gt;</c>: wait for the dock process to exit, then restore the taskbar.</summary>
    Watchdog,
}

public sealed record CommandLine(LaunchMode Mode, int? WatchdogParentPid = null)
{
    /// <summary>Unknown or malformed arguments fall back to <see cref="LaunchMode.Normal"/>.</summary>
    public static CommandLine Parse(IReadOnlyList<string> args)
    {
        if (args.Count >= 1 && args[0] == "--restore") return new(LaunchMode.Restore);
        if (args.Count >= 2 && args[0] == "--watchdog" && int.TryParse(args[1], out int pid) && pid > 0)
            return new(LaunchMode.Watchdog, pid);
        return new(LaunchMode.Normal);
    }
}

public static class StartupCommand
{
    /// <summary>
    /// Command line for the login entry. MacDock ships no exe (unsigned exes get blocked), so it is started
    /// through the signed dotnet host: <c>"dotnet.exe" "MacDock.dll"</c>.
    /// </summary>
    public static string Build(string hostPath, string dllPath) => $"\"{hostPath}\" \"{dllPath}\"";
}
