using MacDock.Interop.Native;

namespace MacDock.Interop;

public static class Display
{
    /// <summary>Refresh rate of the primary display in Hz (e.g. 165), or 60 if Windows doesn't report one.</summary>
    public static int PrimaryRefreshRate()
    {
        IntPtr hdc = User32.GetDC(IntPtr.Zero);
        try
        {
            int hz = User32.GetDeviceCaps(hdc, User32.VREFRESH);
            return hz > 1 ? hz : 60; // 0 and 1 mean "hardware default"
        }
        finally { User32.ReleaseDC(IntPtr.Zero, hdc); }
    }
}
