using MacDock.Core.Shell;
using MacDock.Interop.Native;

namespace MacDock.Interop;

/// <summary>Hides/shows the Windows taskbar (on every monitor) and reads/writes its auto-hide setting.</summary>
public sealed class TaskbarController : ITaskbarController
{
    private const string PrimaryClass = "Shell_TrayWnd";
    private const string SecondaryClass = "Shell_SecondaryTrayWnd";

    public bool IsAvailable => User32.FindWindow(PrimaryClass, null) != IntPtr.Zero;

    public bool IsAutoHide
    {
        get
        {
            var data = AppBarNative.New(User32.FindWindow(PrimaryClass, null));
            return ((int)AppBarNative.SHAppBarMessage(AppBarNative.ABM_GETSTATE, ref data) & AppBarNative.ABS_AUTOHIDE) != 0;
        }
    }

    public void SetAutoHide(bool on)
    {
        var data = AppBarNative.New(User32.FindWindow(PrimaryClass, null));
        data.lParam = on ? AppBarNative.ABS_AUTOHIDE : AppBarNative.ABS_ALWAYSONTOP;
        AppBarNative.SHAppBarMessage(AppBarNative.ABM_SETSTATE, ref data);
    }

    public void Hide()
    {
        foreach (var hwnd in TaskbarWindows()) User32.ShowWindow(hwnd, User32.SW_HIDE);
    }

    public void Show()
    {
        foreach (var hwnd in TaskbarWindows()) User32.ShowWindow(hwnd, User32.SW_SHOWNA);
    }

    /// <summary>Re-hides the taskbar if Explorer has shown it again (it sometimes does, e.g. after display changes).</summary>
    public void EnforceHidden()
    {
        foreach (var hwnd in TaskbarWindows())
            if (User32.IsWindowVisible(hwnd)) User32.ShowWindow(hwnd, User32.SW_HIDE);
    }

    private static List<IntPtr> TaskbarWindows()
    {
        var result = new List<IntPtr>();
        IntPtr primary = User32.FindWindow(PrimaryClass, null);
        if (primary != IntPtr.Zero) result.Add(primary);
        // One Shell_SecondaryTrayWnd per extra monitor.
        for (IntPtr hwnd = IntPtr.Zero; (hwnd = User32.FindWindowEx(IntPtr.Zero, hwnd, SecondaryClass, null)) != IntPtr.Zero;)
            result.Add(hwnd);
        return result;
    }
}
