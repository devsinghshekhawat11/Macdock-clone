namespace MacDock.Core.Shell;

/// <summary>Controls the Windows taskbar. Implemented with Win32 in MacDock.Interop; faked in tests.</summary>
public interface ITaskbarController
{
    /// <summary>Whether Explorer's taskbar exists right now (it doesn't while Explorer is starting or restarting).</summary>
    bool IsAvailable { get; }

    /// <summary>The taskbar's "Automatically hide" setting (persistent, system-wide for this user).</summary>
    bool IsAutoHide { get; }

    void Hide();

    void Show();

    void SetAutoHide(bool on);
}
