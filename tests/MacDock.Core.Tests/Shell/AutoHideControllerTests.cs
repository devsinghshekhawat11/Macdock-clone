using MacDock.Core.Shell;

namespace MacDock.Core.Tests.Shell;

public class AutoHideControllerTests
{
    private static readonly TimeSpan Delay = TimeSpan.FromSeconds(0.6);
    private static TimeSpan S(double s) => TimeSpan.FromSeconds(s);

    private static AutoHideController Enabled() => new(Delay) { Enabled = true };

    [Fact]
    public void Disabled_AlwaysVisible()
        => Assert.True(new AutoHideController(Delay).Update(S(0), false, false, false, false));

    [Fact]
    public void Fullscreen_AlwaysHidden_EvenWhenHovered()
    {
        Assert.False(new AutoHideController(Delay).Update(S(0), false, true, false, fullscreenApp: true));
        Assert.False(Enabled().Update(S(0), true, true, true, fullscreenApp: true));
    }

    [Fact]
    public void Enabled_StartsHidden() => Assert.False(Enabled().Update(S(0), false, false, false, false));

    [Fact]
    public void PointerAtEdge_RevealsImmediately() => Assert.True(Enabled().Update(S(0), true, false, false, false));

    [Fact]
    public void PointerLeaves_HidesAfterDelay()
    {
        var c = Enabled();
        c.Update(S(0), false, true, false, false);
        Assert.True(c.Update(S(1), false, false, false, false));   // just left
        Assert.True(c.Update(S(1.5), false, false, false, false)); // 0.5 s later
        Assert.False(c.Update(S(1.6), false, false, false, false)); // 0.6 s later
    }

    [Fact]
    public void PointerReturnsBeforeDelay_CancelsHide()
    {
        var c = Enabled();
        c.Update(S(0), false, true, false, false);
        c.Update(S(1), false, false, false, false);
        c.Update(S(1.3), false, true, false, false); // back on the dock
        c.Update(S(1.4), false, false, false, false); // leaves again: delay restarts
        Assert.True(c.Update(S(1.9), false, false, false, false));
        Assert.False(c.Update(S(2.0), false, false, false, false));
    }

    [Fact]
    public void MenuOpen_KeepsVisible()
    {
        var c = Enabled();
        c.Update(S(0), false, true, false, false);
        Assert.True(c.Update(S(5), false, false, menuOpen: true, false));
        Assert.True(c.Update(S(10), false, false, menuOpen: true, false));
    }

    [Fact]
    public void NextDeadline_SetWhilePending_NullOtherwise()
    {
        var c = Enabled();
        c.Update(S(0), false, true, false, false);
        Assert.Null(c.NextDeadline);
        c.Update(S(1), false, false, false, false);
        Assert.Equal(S(1.6), c.NextDeadline);
        c.Update(S(1.6), false, false, false, false);
        Assert.Null(c.NextDeadline);
    }
}
