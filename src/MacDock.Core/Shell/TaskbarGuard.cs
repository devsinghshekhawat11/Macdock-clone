using System.Text.Json;

namespace MacDock.Core.Shell;

/// <summary>
/// Takes the taskbar over and, above all, gives it back. A marker file exists exactly while MacDock owns
/// the taskbar and records the user's original auto-hide setting. Every exit path (quit, crash, logoff,
/// the watchdog after a kill, <c>--restore</c>, the next startup) calls the same idempotent
/// <see cref="Restore"/>, so whichever runs first wins and the rest are no-ops.
/// </summary>
public sealed class TaskbarGuard(ITaskbarController taskbar, string markerPath)
{
    private sealed record Marker(bool WasAutoHide);

    /// <summary>Default marker location: <c>%APPDATA%\MacDock\taskbar-hidden.json</c>.</summary>
    public static string DefaultMarkerPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MacDock", "taskbar-hidden.json");

    public bool OwnsTaskbar => File.Exists(markerPath);

    /// <summary>Hides the taskbar and frees its screen edge (by turning on auto-hide).</summary>
    public void TakeOver()
    {
        // A marker left by a crashed run holds the *original* setting; restore it first so we don't
        // record "auto-hide on" (our own change) as the user's preference.
        Restore();

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(markerPath))!);
        File.WriteAllText(markerPath, JsonSerializer.Serialize(new Marker(taskbar.IsAutoHide)));
        taskbar.SetAutoHide(true);
        taskbar.Hide();
    }

    /// <summary>Shows the taskbar and restores the original auto-hide setting, if we own it. Never throws.</summary>
    public void Restore()
    {
        try
        {
            if (!File.Exists(markerPath)) return;

            bool wasAutoHide = false; // unreadable marker: assume the Windows default
            try { wasAutoHide = JsonSerializer.Deserialize<Marker>(File.ReadAllText(markerPath))?.WasAutoHide ?? false; }
            catch (JsonException) { }

            taskbar.Show();
            taskbar.SetAutoHide(wasAutoHide);
            File.Delete(markerPath);
        }
        catch (IOException) { taskbar.Show(); }
        catch (UnauthorizedAccessException) { taskbar.Show(); }
    }
}
