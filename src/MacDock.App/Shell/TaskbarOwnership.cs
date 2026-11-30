using System.Diagnostics;
using MacDock.Core.Shell;
using MacDock.Interop;

namespace MacDock.App.Shell;

/// <summary>Owns the "replace the Windows taskbar" state for the running dock: guard plus watchdog.</summary>
public sealed class TaskbarOwnership : IDisposable
{
    private readonly TaskbarController _taskbar = new();
    private readonly TaskbarGuard _guard;
    private Process? _watchdog;

    public TaskbarOwnership() => _guard = new TaskbarGuard(_taskbar, TaskbarGuard.DefaultMarkerPath);

    public bool IsActive { get; private set; }

    public void Activate()
    {
        if (_watchdog is null || _watchdog.HasExited)
        {
            _watchdog?.Dispose();
            _watchdog = Watchdog.Start();
        }
        _guard.TakeOver();
        IsActive = true;
    }

    /// <summary>Gives the taskbar back. Safe to call any number of times, from any exit path.</summary>
    public void Deactivate()
    {
        IsActive = false;
        _guard.Restore();
    }

    /// <summary>Re-applies the takeover after Explorer restarted or re-showed the taskbar.</summary>
    public void Reassert()
    {
        if (!IsActive) return;
        if (_guard.OwnsTaskbar)
        {
            if (!_taskbar.IsAutoHide) _taskbar.SetAutoHide(true);
            _taskbar.EnforceHidden();
        }
        else _guard.TakeOver();
    }

    public void EnforceHidden()
    {
        if (IsActive) _taskbar.EnforceHidden();
    }

    public void Dispose()
    {
        Deactivate();
        _watchdog?.Dispose(); // the watchdog keeps running and exits once we're gone
    }
}
