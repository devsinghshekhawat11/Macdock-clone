using MacDock.Core.Shell;
using MacDock.Interop;

namespace MacDock.App.Shell;

/// <summary>Owns the "replace the Windows taskbar" state for the running dock: guard plus watchdog.</summary>
public sealed class TaskbarOwnership : IDisposable
{
    private readonly TaskbarController _taskbar = new();
    private readonly TaskbarGuard _guard;
    private bool _watchdogRunning;

    public TaskbarOwnership() => _guard = Program.NewGuard(_taskbar);

    /// <summary>The user wants the taskbar replaced (it may still be pending until Explorer's taskbar exists).</summary>
    public bool IsActive { get; private set; }

    /// <summary>
    /// Hides the taskbar. Never does so without a watchdog: if one can't be started, the taskbar stays.
    /// If Explorer's taskbar doesn't exist yet (early at login), the takeover waits for TaskbarCreated.
    /// </summary>
    public bool Activate()
    {
        // One watchdog per dock process; it outlives on/off toggles and exits after the dock does.
        if (!_watchdogRunning) _watchdogRunning = Watchdog.Start();
        if (!_watchdogRunning) return false;

        IsActive = true;
        _guard.TakeOver(); // false = taskbar not there yet; Reassert() retries on TaskbarCreated
        return true;
    }

    /// <summary>Gives the taskbar back. Safe to call any number of times, from any exit path and thread.</summary>
    public void Deactivate()
    {
        IsActive = false;
        _guard.Restore();
    }

    /// <summary>Re-applies the takeover after Explorer restarted or re-showed the taskbar.</summary>
    public void Reassert()
    {
        if (!IsActive) return;
        if (_guard.OwnsTaskbar && _taskbar.IsAvailable)
        {
            if (!_taskbar.IsAutoHide) _taskbar.SetAutoHide(true);
            _taskbar.EnforceHidden();
        }
        else _guard.TakeOver();
    }

    /// <summary>Re-hides the taskbar if Explorer showed it, but only while we hold the marker: hiding it
    /// without one would leave nothing for the restore paths to undo.</summary>
    public void EnforceHidden()
    {
        if (IsActive && _guard.OwnsTaskbar) _taskbar.EnforceHidden();
    }

    public void Dispose() => Deactivate();
}
