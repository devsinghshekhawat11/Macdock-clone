using MacDock.Interop.Native;

namespace MacDock.Interop;

/// <summary>What the shell told an app bar via its callback message.</summary>
public abstract record AppBarNotification
{
    /// <summary>A fullscreen app opened (<c>true</c>) or closed (<c>false</c>) on this monitor.</summary>
    public sealed record FullScreen(bool IsOpening) : AppBarNotification;

    /// <summary>Another app bar or the taskbar changed; re-check our position.</summary>
    public sealed record PositionChanged : AppBarNotification;
}

/// <summary>
/// Registers the dock as a shell "app bar" on the bottom edge of the primary monitor, so the work area
/// shrinks and maximized windows stop above the dock (exactly how the real taskbar reserves space).
/// </summary>
public sealed class AppBar(IntPtr hwnd, uint callbackMessage) : IDisposable
{
    private bool _registered;
    private RECT? _lastRect;

    public uint CallbackMessage => callbackMessage;

    /// <summary>
    /// Reserves <paramref name="heightPx"/> physical pixels along the bottom edge. 0 keeps the app bar
    /// registered (so fullscreen notifications still arrive) without taking any space. A call that wouldn't
    /// change the rect does nothing, so position-change notifications can't bounce back and forth.
    /// </summary>
    public void Reserve(int heightPx)
    {
        var data = AppBarNative.New(hwnd);
        if (!_registered)
        {
            data.uCallbackMessage = callbackMessage;
            AppBarNative.SHAppBarMessage(AppBarNative.ABM_NEW, ref data);
            _registered = true;
        }

        var monitor = MonitorInfo.PrimaryMonitorPixels();
        data.uEdge = AppBarNative.ABE_BOTTOM;
        data.rc = new RECT
        {
            Left = (int)monitor.Left,
            Right = (int)monitor.Right,
            Bottom = (int)monitor.Bottom,
            Top = (int)monitor.Bottom - heightPx,
        };
        if (_lastRect is RECT last && last.Equals(data.rc)) return;
        _lastRect = data.rc;
        // The shell may adjust the rect (e.g. for other app bars); then we fix the height and commit.
        AppBarNative.SHAppBarMessage(AppBarNative.ABM_QUERYPOS, ref data);
        data.rc.Top = data.rc.Bottom - heightPx;
        AppBarNative.SHAppBarMessage(AppBarNative.ABM_SETPOS, ref data);
    }

    /// <summary>Gives the reserved space back.</summary>
    public void Release()
    {
        if (!_registered) return;
        var data = AppBarNative.New(hwnd);
        AppBarNative.SHAppBarMessage(AppBarNative.ABM_REMOVE, ref data);
        _registered = false;
        _lastRect = null;
    }

    public void Dispose() => Release();

    public static AppBarNotification? Decode(IntPtr wParam, IntPtr lParam) => (int)wParam switch
    {
        AppBarNative.ABN_FULLSCREENAPP => new AppBarNotification.FullScreen(lParam != IntPtr.Zero),
        AppBarNative.ABN_POSCHANGED => new AppBarNotification.PositionChanged(),
        _ => null,
    };

    /// <summary>The message Explorer broadcasts after it (re)starts; shells must re-apply their changes.</summary>
    public static uint TaskbarCreatedMessage { get; } = User32.RegisterWindowMessage("TaskbarCreated");
}
