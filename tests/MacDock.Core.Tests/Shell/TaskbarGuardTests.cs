using MacDock.Core.Shell;

namespace MacDock.Core.Tests.Shell;

internal sealed class FakeTaskbar(bool autoHide = false) : ITaskbarController
{
    public bool IsAutoHide { get; private set; } = autoHide;
    public bool IsHidden { get; private set; }
    public void Hide() => IsHidden = true;
    public void Show() => IsHidden = false;
    public void SetAutoHide(bool on) => IsAutoHide = on;
}

public sealed class TaskbarGuardTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "macdock-guard-" + Guid.NewGuid().ToString("N"));
    private string Marker => Path.Combine(_dir, "taskbar-hidden.json");

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void TakeOver_HidesAndEnablesAutoHide_WritesMarker()
    {
        var taskbar = new FakeTaskbar();
        var guard = new TaskbarGuard(taskbar, Marker);
        guard.TakeOver();
        Assert.True(taskbar.IsHidden);
        Assert.True(taskbar.IsAutoHide);
        Assert.True(File.Exists(Marker));
        Assert.True(guard.OwnsTaskbar);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Restore_RestoresOriginalAutoHide(bool original)
    {
        var taskbar = new FakeTaskbar(original);
        var guard = new TaskbarGuard(taskbar, Marker);
        guard.TakeOver();
        guard.Restore();
        Assert.False(taskbar.IsHidden);
        Assert.Equal(original, taskbar.IsAutoHide);
        Assert.False(File.Exists(Marker));
        Assert.False(guard.OwnsTaskbar);
    }

    [Fact]
    public void Restore_WithoutMarker_DoesNothing()
    {
        var taskbar = new FakeTaskbar(autoHide: true);
        taskbar.Hide();
        new TaskbarGuard(taskbar, Marker).Restore();
        Assert.True(taskbar.IsHidden); // untouched: we don't own it
        Assert.True(taskbar.IsAutoHide);
    }

    [Fact]
    public void Restore_Twice_IsIdempotent()
    {
        var taskbar = new FakeTaskbar();
        var guard = new TaskbarGuard(taskbar, Marker);
        guard.TakeOver();
        guard.Restore();
        taskbar.SetAutoHide(true); // user changes it afterwards
        guard.Restore();
        Assert.True(taskbar.IsAutoHide);
    }

    [Fact]
    public void TakeOver_WithStaleMarker_KeepsOriginalState()
    {
        // Previous run hid the taskbar (original auto-hide: off), then was killed along with its watchdog.
        var taskbar = new FakeTaskbar(autoHide: false);
        new TaskbarGuard(taskbar, Marker).TakeOver();
        Assert.True(taskbar.IsAutoHide);

        // New run on a fresh guard instance (as after a restart).
        var guard = new TaskbarGuard(taskbar, Marker);
        guard.TakeOver();
        guard.Restore();
        Assert.False(taskbar.IsAutoHide);
        Assert.False(taskbar.IsHidden);
    }

    [Fact]
    public void Restore_CorruptMarker_ShowsTaskbar_AndDeletesMarker()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Marker, "{ garbage");
        var taskbar = new FakeTaskbar(autoHide: true);
        taskbar.Hide();
        new TaskbarGuard(taskbar, Marker).Restore();
        Assert.False(taskbar.IsHidden);
        Assert.False(taskbar.IsAutoHide);
        Assert.False(File.Exists(Marker));
    }
}

public class CommandLineTests
{
    [Fact] public void Parse_Empty_IsNormal() => Assert.Equal(LaunchMode.Normal, CommandLine.Parse([]).Mode);
    [Fact] public void Parse_Restore() => Assert.Equal(LaunchMode.Restore, CommandLine.Parse(["--restore"]).Mode);
    [Fact] public void Parse_Unknown_IsNormal() => Assert.Equal(LaunchMode.Normal, CommandLine.Parse(["--bogus"]).Mode);
    [Fact] public void Parse_Watchdog_WithoutPid_IsNormal() => Assert.Equal(LaunchMode.Normal, CommandLine.Parse(["--watchdog"]).Mode);
    [Fact] public void Parse_Watchdog_BadPid_IsNormal() => Assert.Equal(LaunchMode.Normal, CommandLine.Parse(["--watchdog", "abc"]).Mode);

    [Fact]
    public void Parse_Watchdog_WithPid()
    {
        var cl = CommandLine.Parse(["--watchdog", "1234"]);
        Assert.Equal(LaunchMode.Watchdog, cl.Mode);
        Assert.Equal(1234, cl.WatchdogParentPid);
    }

    [Fact]
    public void StartupCommand_QuotesBothPaths()
        => Assert.Equal("\"C:\\Program Files\\dotnet\\dotnet.exe\" \"C:\\x y\\MacDock.dll\"",
            StartupCommand.Build(@"C:\Program Files\dotnet\dotnet.exe", @"C:\x y\MacDock.dll"));
}
