using MacDock.Interop.Native;

namespace MacDock.Interop;

/// <summary>
/// MacDock runs inside dotnet.exe, a console program, so starting it from the login entry opens a console
/// window that would stay up (and kill the dock when closed). This hides and detaches that console, but
/// only when it was created just for us: started from a terminal, the console is shared and left alone.
/// </summary>
public static class ConsoleWindow
{
    public static void DetachIfOwned()
    {
        var processes = new uint[2];
        if (Kernel32.GetConsoleProcessList(processes, (uint)processes.Length) != 1) return;

        IntPtr console = Kernel32.GetConsoleWindow();
        if (console != IntPtr.Zero) User32.ShowWindow(console, User32.SW_HIDE);
        Kernel32.FreeConsole();
    }
}
