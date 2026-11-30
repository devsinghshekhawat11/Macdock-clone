namespace MacDock.Core.Shell;

/// <summary>
/// Decides whether the dock is visible. Time is passed in rather than read from a clock, so the rules are
/// testable and the view needs no polling: it calls <see cref="Update"/> on pointer/menu/fullscreen
/// changes, plus once at <see cref="NextDeadline"/> when a hide is pending.
/// </summary>
public sealed class AutoHideController(TimeSpan hideDelay)
{
    private bool _visible;
    private TimeSpan? _leftAt; // when the pointer/menu last stopped holding the dock open

    /// <summary>Auto-hide on/off. When off the dock is always visible (except over fullscreen apps).</summary>
    public bool Enabled { get; set; }

    /// <summary>When the caller should call <see cref="Update"/> again, or <c>null</c> if nothing is pending.</summary>
    public TimeSpan? NextDeadline { get; private set; }

    /// <returns>Whether the dock should be visible now.</returns>
    public bool Update(TimeSpan now, bool pointerAtEdge, bool pointerOverDock, bool menuOpen, bool fullscreenApp)
    {
        NextDeadline = null;
        if (fullscreenApp) { _leftAt = null; return _visible = false; }
        if (!Enabled) return _visible = true;

        if (pointerAtEdge || pointerOverDock || menuOpen)
        {
            _leftAt = null;
            return _visible = true;
        }
        if (!_visible) return false;

        // Just disengaged, or still within the grace period: stay up until the delay has passed.
        _leftAt ??= now;
        if (now - _leftAt.Value < hideDelay)
        {
            NextDeadline = _leftAt.Value + hideDelay;
            return true;
        }
        _leftAt = null;
        return _visible = false;
    }
}
