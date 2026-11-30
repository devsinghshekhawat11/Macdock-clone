namespace MacDock.App.Shell;

/// <summary>A cross-process lock on a named mutex, released on Dispose (on the same thread).</summary>
internal sealed class NamedLock : IDisposable
{
    /// <summary>Serializes taskbar takeover/restore between the dock, its watchdog and <c>--restore</c>.</summary>
    public const string TaskbarGuardName = @"Local\MacDock.TaskbarGuard";

    private readonly Mutex _mutex;

    private NamedLock(string name)
    {
        _mutex = new Mutex(initiallyOwned: false, name);
        try { _mutex.WaitOne(TimeSpan.FromSeconds(10)); }
        catch (AbandonedMutexException) { /* the previous holder died; we own it now */ }
    }

    public static IDisposable Acquire(string name) => new NamedLock(name);

    public void Dispose()
    {
        try { _mutex.ReleaseMutex(); }
        catch (ApplicationException) { /* wait timed out, so we never owned it */ }
        _mutex.Dispose();
    }
}
