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
        bool reserve = _taskbar.IsActive && !_vm.Settings.AutoHide;
        if (reserve) _appBar?.Reserve(PlateHeightPixels());
        else _appBar?.Release();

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
            // Explorer restarted: it shows its taskbar again and forgets our app bar.
            _taskbar.Reassert();
            _appBar?.Release();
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

        _autoHideTimer.Stop();
        if (_autoHide.NextDeadline is TimeSpan deadline)
        {
            _autoHideTimer.Interval = deadline - _shellClock.Elapsed + TimeSpan.FromMilliseconds(5);
            if (_autoHideTimer.Interval < TimeSpan.Zero) _autoHideTimer.Interval = TimeSpan.Zero;
            _autoHideTimer.Start();
        }

        if (_shownState == visible) return;
        _shownState = visible;

        // Slide the dock below the screen edge; the strip is only catchable while the dock is away.
        RevealStrip.Background = visible || _fullscreen ? null : RevealStripBrush;
        double offset = visible ? 0 : DockArea.ActualHeight + 12;
        DockSlide.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(offset, SlideDuration) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    // ---- Settings menu on the plate ------------------------------------------------------

    private void OnPlateMenuOpened(object sender, RoutedEventArgs e)
    {
        AutoHideItem.IsChecked = _vm.Settings.AutoHide;
        ReplaceTaskbarItem.IsChecked = _vm.Settings.ReplaceTaskbar;
        StartAtLoginItem.IsChecked = _vm.Settings.StartAtLogin;
    }

    private void OnAutoHideClick(object sender, RoutedEventArgs e)
    {
        _vm.UpdateSettings(_vm.Settings with { AutoHide = AutoHideItem.IsChecked });
        _autoHide.Enabled = _vm.Settings.AutoHide;
        ApplyShellState();
    }

    private void OnReplaceTaskbarClick(object sender, RoutedEventArgs e)
    {
        _vm.UpdateSettings(_vm.Settings with { ReplaceTaskbar = ReplaceTaskbarItem.IsChecked });
        if (_vm.Settings.ReplaceTaskbar) _taskbar.Activate();
        else _taskbar.Deactivate();
        ApplyShellState();
    }

    private void OnStartAtLoginClick(object sender, RoutedEventArgs e)
    {
        _vm.UpdateSettings(_vm.Settings with { StartAtLogin = StartAtLoginItem.IsChecked });
        App.SyncStartAtLogin(_vm.Settings.StartAtLogin);
    }
}
