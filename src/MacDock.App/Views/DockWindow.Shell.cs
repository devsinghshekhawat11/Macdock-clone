using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using MacDock.Core.Shell;
using MacDock.Interop;

namespace MacDock.App.Views;

/// <summary>
/// Shell integration for the dock window: reserving the screen edge (app bar), reacting to Explorer and
/// fullscreen apps, auto-hide, and the settings menu on the plate.
/// </summary>
public partial class DockWindow
{
    private const uint AppBarCallbackMessage = 0x8000 + 0x4D; // WM_APP + 'M'
    private static readonly TimeSpan HideDelay = TimeSpan.FromSeconds(0.6);
    private static readonly Duration SlideDuration = TimeSpan.FromMilliseconds(200);
    private static readonly Brush RevealStripBrush = CreateHoverZoneBrush();
    private const uint WM_ENDSESSION = 0x0016;
    private const uint WM_DISPLAYCHANGE = 0x007E;

    private readonly Stopwatch _shellClock = Stopwatch.StartNew();
    private readonly DispatcherTimer _autoHideTimer = new() { IsEnabled = false };
    private AutoHideController _autoHide = new(HideDelay);
    private AppBar? _appBar;
    private bool _pointerAtEdge, _pointerOverDock, _menuOpen, _fullscreen;
    private bool? _shownState;

    private void InitAutoHide()
    {
        _autoHide = new AutoHideController(HideDelay) { Enabled = _vm.Settings.AutoHide };
        _autoHideTimer.Tick += (_, _) => { _autoHideTimer.Stop(); EvaluateVisibility(); };
        Closed += (_, _) => _appBar?.Dispose();
    }

    private void InitShell(IntPtr hwnd)
    {
        _appBar = new AppBar(hwnd, AppBarCallbackMessage);
        HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);
        ApplyShellState();
    }

    /// <summary>Brings app bar, placement and visibility in line with the current settings.</summary>
    private void ApplyShellState()
    {
        // The app bar stays registered even when it reserves nothing: only registered app bars are told
        // about fullscreen apps, which auto-hide needs most.
        // By default windows extend under the dock (it floats on top); reserving the strip is opt-in.
        bool reserve = _taskbar.IsActive && _vm.Settings.ReserveSpace && !_vm.Settings.AutoHide;
        _appBar?.Reserve(reserve ? PlateHeightPixels() : 0);

        PlaceOnScreen();
        EvaluateVisibility();
    }

    /// <summary>Height of the resting plate plus its bottom margin, in physical pixels.</summary>
    private int PlateHeightPixels()
    {
        double dips = _vm.Options.IconSize + 18 + 6;
        return (int)Math.Ceiling(dips * VisualTreeHelper.GetDpi(this).DpiScaleY);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if ((uint)msg == AppBarCallbackMessage)
        {
            switch (AppBar.Decode(wParam, lParam))
            {
                case AppBarNotification.FullScreen f:
                    _fullscreen = f.IsOpening;
                    EvaluateVisibility();
                    break;
                case AppBarNotification.PositionChanged:
                    ApplyShellState();
                    break;
            }
            handled = true;
        }
        else if ((uint)msg == AppBar.TaskbarCreatedMessage)
        {
            // Explorer (re)started: it shows its taskbar again and forgets our app bar, along with any
            // fullscreen state it had told us about.
            _taskbar.Reassert();
            _appBar?.Release();
            _fullscreen = false;
            ApplyShellState();
        }
        else if ((uint)msg == WM_DISPLAYCHANGE)
        {
            ApplyShellState(); // resolution or monitor layout changed: re-reserve the new bottom edge
        }
        else if ((uint)msg == WM_ENDSESSION && wParam == IntPtr.Zero && _vm.Settings.ReplaceTaskbar)
        {
            // Sign-out was cancelled after SessionEnding gave the taskbar back: take it over again.
            _taskbar.Activate();
            ApplyShellState();
        }
        return IntPtr.Zero;
    }

    // ---- Auto-hide -----------------------------------------------------------------------

    private void SetPointerOverDock(bool over)
    {
        if (_pointerOverDock == over) return;
        _pointerOverDock = over;
        EvaluateVisibility();
    }

    private void OnRevealStripEnter(object sender, System.Windows.Input.MouseEventArgs e) { _pointerAtEdge = true; EvaluateVisibility(); }
    private void OnRevealStripLeave(object sender, System.Windows.Input.MouseEventArgs e) { _pointerAtEdge = false; EvaluateVisibility(); }
    private void OnDockContextMenuOpening(object sender, ContextMenuEventArgs e) { _menuOpen = true; EvaluateVisibility(); }
    private void OnDockContextMenuClosing(object sender, ContextMenuEventArgs e) { _menuOpen = false; EvaluateVisibility(); }

    private void EvaluateVisibility()
    {
        bool visible = _autoHide.Update(_shellClock.Elapsed, _pointerAtEdge, _pointerOverDock, _menuOpen, _fullscreen);

        // The edge strip is catchable whenever auto-hide is on (also while shown, so a pointer resting
        // below the plate keeps the dock up), but never over a fullscreen app.
        RevealStrip.Background = _autoHide.Enabled && !_fullscreen ? RevealStripBrush : null;

        _autoHideTimer.Stop();
        if (_autoHide.NextDeadline is TimeSpan deadline)
        {
            _autoHideTimer.Interval = deadline - _shellClock.Elapsed + TimeSpan.FromMilliseconds(5);
            if (_autoHideTimer.Interval < TimeSpan.Zero) _autoHideTimer.Interval = TimeSpan.Zero;
            _autoHideTimer.Start();
        }

        if (_shownState == visible) return;
        _shownState = visible;

        // Slide the dock below the screen edge.
        double offset = visible ? 0 : DockArea.ActualHeight + 12;
        DockSlide.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(offset, SlideDuration) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    // ---- Settings menu on the plate ------------------------------------------------------

    private void OnPlateMenuOpened(object sender, RoutedEventArgs e)
    {
        AutoHideItem.IsChecked = _vm.Settings.AutoHide;
        ReserveSpaceItem.IsChecked = _vm.Settings.ReserveSpace;
        ReserveSpaceItem.IsEnabled = !_vm.Settings.AutoHide;
        ReplaceTaskbarItem.IsChecked = _vm.Settings.ReplaceTaskbar;
        StartAtLoginItem.IsChecked = _vm.Settings.StartAtLogin;
    }

    private void OnAutoHideClick(object sender, RoutedEventArgs e)
    {
        _vm.UpdateSettings(_vm.Settings with { AutoHide = AutoHideItem.IsChecked });
        _autoHide.Enabled = _vm.Settings.AutoHide;
        ApplyShellState();
    }

    private void OnReserveSpaceClick(object sender, RoutedEventArgs e)
    {
        _vm.UpdateSettings(_vm.Settings with { ReserveSpace = ReserveSpaceItem.IsChecked });
        ApplyShellState();
    }

    private void OnReplaceTaskbarClick(object sender, RoutedEventArgs e)
    {
        bool replace = ReplaceTaskbarItem.IsChecked;
        if (replace && !_taskbar.Activate())
        {
            replace = false; // no watchdog, no takeover: the taskbar stays and the setting says so
            MessageBox.Show("MacDock couldn't start its safety watchdog, so it left the Windows taskbar in place.",
                "MacDock", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        else if (!replace) _taskbar.Deactivate();
        _vm.UpdateSettings(_vm.Settings with { ReplaceTaskbar = replace });
        ApplyShellState();
    }

    private void OnStartAtLoginClick(object sender, RoutedEventArgs e)
    {
        _vm.UpdateSettings(_vm.Settings with { StartAtLogin = StartAtLoginItem.IsChecked });
        App.SyncStartAtLogin(_vm.Settings.StartAtLogin);
    }
}
