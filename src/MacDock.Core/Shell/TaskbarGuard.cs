using System.Text.Json;

namespace MacDock.Core.Shell;

/// <summary>
/// Takes the taskbar over and, above all, gives it back. A marker file exists exactly while MacDock owns
/// the taskbar and records the user's original auto-hide setting. Every exit path (quit, crash, logoff,
/// the watchdog after a kill, <c>--restore</c>, the next startup) calls the same idempotent
/// <see cref="Restore"/>, so whichever runs first wins and the rest are no-ops.
/// </summary>
/// <param name="acquireLock">
/// Serializes takeover and restore across processes (the dock, its watchdog, <c>--restore</c>), so a watchdog
/// can't delete the marker of a dock that started a moment ago. The app passes a named mutex; null = none.
/// </param>
public sealed class TaskbarGuard(ITaskbarController taskbar, string markerPath, Func<IDisposable>? acquireLock = null)
{
    private sealed record Marker(bool WasAutoHide);

    private readonly object _sync = new(); // the crash handler can run on any thread

    /// <summary>Default marker location: <c>%APPDATA%\MacDock\taskbar-hidden.json</c>.</summary>
    public static string DefaultMarkerPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MacDock", "taskbar-hidden.json");

    public bool OwnsTaskbar => File.Exists(markerPath);

    /// <summary>
    /// Hides the taskbar and frees its screen edge (by turning on auto-hide). Returns false, changing nothing,
    /// if the taskbar doesn't exist yet or a leftover marker couldn't be applied; try again later.
    /// </summary>
    public bool TakeOver()
    {
        lock (_sync)
        using (acquireLock?.Invoke())
        {
            if (!taskbar.IsAvailable) return false;

            // A marker left by a crashed run holds the *original* setting; restore it first so we don't
            // record "auto-hide on" (our own change) as the user's preference.
            if (!RestoreCore()) return false;

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(markerPath))!);
                // Write-then-rename, so a power cut can't leave an empty marker that reads back as "off".
                string temp = markerPath + ".tmp";
                File.WriteAllText(temp, JsonSerializer.Serialize(new Marker(taskbar.IsAutoHide)));
                File.Move(temp, markerPath, overwrite: true);
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }

            taskbar.SetAutoHide(true);
            taskbar.Hide();
            return true;
        }
    }

    /// <summary>
    /// Shows the taskbar and, if we own it, restores the original auto-hide setting. Never throws. Returns
    /// false if the marker had to be kept (taskbar missing or marker unreadable), so a later restore can finish.
    /// </summary>
    /// <param name="skipIf">Checked under the lock; true = another dock owns the taskbar now, leave it alone.</param>
    public bool Restore(Func<bool>? skipIf = null)
    {
        lock (_sync)
        using (acquireLock?.Invoke())
        {
            if (skipIf?.Invoke() == true) return true;
            return RestoreCore();
        }
    }

    private bool RestoreCore()
    {
        try
        {
            taskbar.Show(); // always safe, and it's what the user needs most
            if (!File.Exists(markerPath)) return true;
            if (!taskbar.IsAvailable) return false; // can't apply the setting yet: keep it for later

            bool wasAutoHide = false; // unreadable marker: assume the Windows default
            try { wasAutoHide = JsonSerializer.Deserialize<Marker>(File.ReadAllText(markerPath))?.WasAutoHide ?? false; }
            catch (JsonException) { }

            taskbar.SetAutoHide(wasAutoHide);
            File.Delete(markerPath);
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }
}
