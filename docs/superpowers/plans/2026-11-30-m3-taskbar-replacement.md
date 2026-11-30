# Milestone 3: Taskbar Replacement Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** MacDock hides the Windows taskbar while it runs, reserves the bottom edge so maximized windows stop above the dock, can auto-hide, starts at login, and **always gives the taskbar back**: on quit, crash, logoff, or a hard kill.

**Architecture:** Core gets the decision logic as pure, tested classes: `TaskbarGuard` (hide/restore bookkeeping with an on-disk marker), `AutoHideController` (when the dock is visible), `CommandLine` and `StartupCommand`. Interop gets the Win32 pieces: `TaskbarController`, `AppBar`, `StartupRegistration`. App gets a custom `Program.Main` that handles `--restore` and `--watchdog` without starting WPF, plus the wiring.

**Tech Stack:** as M2. No new packages.

**Spec:** `docs/superpowers/specs/2026-11-24-macdock-design.md` (milestone 3; anti-goal #1 "never leave the user without a taskbar").

## Global Constraints
- Interop stays IL-only with no `unsafe`; classic `[DllImport]`. No synthetic input.
- No apphost exe: anything that launches MacDock (login entry, watchdog) runs `"<dotnet host>" "<MacDock.dll>" [args]`.
- No admin rights. Every system change is reversible and reversed on exit.
- Idle CPU stays < 1%: no polling timers; auto-hide uses mouse events plus one short timer only while a hide is pending.

## Decisions made in this plan
- **Freeing the screen edge:** hiding `Shell_TrayWnd` alone leaves its space reserved, so MacDock also switches the taskbar to auto-hide (`ABM_SETSTATE`) and remembers the previous state. Worst case, if every restore path fails, the user is left with an *auto-hiding* taskbar, which is still usable, never with none.
- **Marker file** `%APPDATA%\MacDock\taskbar-hidden.json` (holds the previous auto-hide state) exists exactly while MacDock owns the taskbar. Restore = "if the marker exists, restore and delete it". Startup, the watchdog, `--restore`, normal exit, crashes and session end all call the same idempotent restore.
- **Watchdog:** at startup MacDock launches `dotnet MacDock.dll --watchdog <pid>`, a process that never loads WPF, waits for the parent to exit, then runs the restore. About 20 MB, worth it for anti-goal #1.
- **Dock placement:** with an AppBar registered, the work area excludes the dock's own strip, so the dock is now placed against the **monitor** bottom, not the work area.
- **AppBar height** = the resting plate (icon size + 18 DIP padding + 6 DIP margin), not the magnified height. With auto-hide on, no space is reserved.
- **Auto-hide timing:** reveal immediately when the pointer touches the bottom 2 px. Hide 0.6 s after the pointer leaves the dock. Stay visible while a context menu is open. Fullscreen apps always hide the dock.
- **Settings** gain `ReplaceTaskbar = true` and `StartAtLogin = false`. The plate's right-click menu toggles Auto-hide, Start at login and "Replace Windows taskbar" (off = the Windows taskbar comes back, which also stands in for the tray icons we don't host yet).
- Explorer restarts (`TaskbarCreated` message) → re-hide the taskbar and re-register the AppBar.

## Review Focus
1. MacDock is killed from Task Manager → the taskbar comes back within ~1 s (watchdog). (Task 1 guard tests; manual)
2. The marker exists at startup (previous crash, watchdog also killed) → restore first, then hide again cleanly; the saved auto-hide state is the *original* one, not "auto-hide on". (Task 1 test)
3. The user already had auto-hide on before MacDock → after quitting it is still on. (Task 1 test)
4. A pointer resting on the dock never hides it; menus keep it open; fullscreen hides it even while the pointer is on it. (Task 2 tests)
5. `--restore` with no marker does nothing harmful; unknown args are ignored. (Task 1 tests)

---

### Task 1: Taskbar guard, command line, startup command

**Files:** Create `src/MacDock.Core/Shell/{ITaskbarController.cs, TaskbarGuard.cs, CommandLine.cs, StartupCommand.cs}`; modify `src/MacDock.Core/Config/DockSettings.cs`; tests in `tests/MacDock.Core.Tests/Shell/`.

**Interfaces — Produces:**
- `interface ITaskbarController { bool IsAutoHide { get; } void Hide(); void Show(); void SetAutoHide(bool on); }`
- `sealed class TaskbarGuard(ITaskbarController taskbar, string markerPath)` — `bool OwnsTaskbar { get; }`; `void TakeOver()`: first `Restore()` any stale state, then write the marker `{"WasAutoHide": <current>}`, `SetAutoHide(true)`, `Hide()`; `void Restore()`: if the marker exists → `Show()`, `SetAutoHide(marker.WasAutoHide)`, delete the marker; else no-op. Never throws (corrupt marker → `Show()` + `SetAutoHide(false)` + delete).
- `DockSettings` adds `bool ReplaceTaskbar = true, bool StartAtLogin = false`.
- `enum LaunchMode { Normal, Restore, Watchdog }`; `record CommandLine(LaunchMode Mode, int? WatchdogParentPid)` with `static CommandLine Parse(IReadOnlyList<string> args)` (`--restore`, `--watchdog <pid>`; anything else → Normal; `--watchdog` without a valid pid → Normal).
- `static string StartupCommand.Build(string hostPath, string dllPath)` → `"\"host\" \"dll\""`.

- [ ] **Step 1: Failing tests** — `TakeOver_HidesAndEnablesAutoHide_WritesMarker`; `Restore_RestoresOriginalAutoHideOff`; `Restore_RestoresOriginalAutoHideOn`; `Restore_WithoutMarker_DoesNothing`; `Restore_Twice_IsIdempotent`; `TakeOver_WithStaleMarker_KeepsOriginalState` (marker says WasAutoHide=false while the taskbar is currently auto-hide from the crash → after TakeOver + Restore, auto-hide is off); `Restore_CorruptMarker_ShowsTaskbar_AndDeletesMarker`; `Parse_Restore`; `Parse_Watchdog_WithPid`; `Parse_Watchdog_WithoutPid_IsNormal`; `Parse_Unknown_IsNormal`; `StartupCommand_QuotesBothPaths`; config round-trip includes the new settings with their defaults.
- [ ] **Steps 2–4:** fail → implement → pass.
- [ ] **Step 5:** Commit.

### Task 2: Auto-hide controller

**Files:** Create `src/MacDock.Core/Shell/AutoHideController.cs`, `tests/.../Shell/AutoHideControllerTests.cs`

**Interfaces — Produces:** `sealed class AutoHideController(TimeSpan hideDelay)` with `bool Enabled { get; set; }` and `bool Update(TimeSpan now, bool pointerAtEdge, bool pointerOverDock, bool menuOpen, bool fullscreenApp)` returning whether the dock should be visible; `TimeSpan? NextDeadline { get; }` (when the caller should call `Update` again; `null` = nothing pending).
Rules: fullscreen → hidden. Disabled → visible. Otherwise visible if the pointer is at the edge, over the dock, or a menu is open; after those all go false it stays visible until `hideDelay` has passed.

- [ ] **Step 1: Failing tests** — `Disabled_AlwaysVisible`; `Fullscreen_AlwaysHidden_EvenWhenHovered`; `Enabled_StartsHidden`; `PointerAtEdge_RevealsImmediately`; `PointerLeaves_HidesAfterDelay` (visible at +0.5 s, hidden at +0.6 s); `PointerReturnsBeforeDelay_CancelsHide`; `MenuOpen_KeepsVisible`; `NextDeadline_SetWhilePending_NullOtherwise`.
- [ ] **Steps 2–4:** fail → implement → pass.
- [ ] **Step 5:** Commit.

### Task 3: Interop — taskbar, AppBar, login entry

**Files:** Create `src/MacDock.Interop/Native/Shell32AppBar.cs`, `TaskbarController.cs`, `AppBar.cs`, `StartupRegistration.cs`; modify `MonitorInfo.cs`, `Native/User32.cs`.

**Interfaces — Produces:**
- `TaskbarController : ITaskbarController` — finds `Shell_TrayWnd` and every `Shell_SecondaryTrayWnd`; `Hide/Show` via `ShowWindow(SW_HIDE/SW_SHOWNA)`; auto-hide via `SHAppBarMessage(ABM_GETSTATE/ABM_SETSTATE)` on the primary taskbar.
- `sealed class AppBar : IDisposable` — `AppBar(IntPtr hwnd, uint callbackMessage)`; `void Reserve(int heightPx)` (ABM_NEW once, then ABM_QUERYPOS/ABM_SETPOS for the bottom edge of the primary monitor); `void Release()` (ABM_REMOVE); `static AppBarNotification? Decode(IntPtr wParam, IntPtr lParam)` → `FullScreen(bool)` / `PositionChanged`.
- `MonitorInfo.PrimaryMonitorPixels()` (rcMonitor).
- `static class StartupRegistration { bool IsEnabled(); void Enable(string command); void Disable(); }` on `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, value `MacDock`.

- [ ] **Step 1:** Implement; `dotnet build -c Release` passes; confirm no `UnverifiableCodeAttribute`.
- [ ] **Step 2:** Commit.

### Task 4: App wiring — Program.Main, watchdog, AppBar, auto-hide, menu

**Files:** Create `src/MacDock.App/Program.cs`, `src/MacDock.App/Watchdog.cs`; modify `MacDock.App.csproj` (`<StartupObject>MacDock.App.Program</StartupObject>`), `App.xaml.cs`, `Views/DockWindow.xaml(.cs)`, `README.md`.

- `Program.Main` ([STAThread]): parse args. `Restore` → `new TaskbarGuard(new TaskbarController(), markerPath).Restore()`, exit 0. `Watchdog` → `Watchdog.Run(pid)`: wait for that process to exit (an already-gone pid returns immediately), sleep 300 ms so a clean shutdown can finish, then restore. `Normal` → `new App().InitializeComponent(); app.Run()`.
- App startup (after the mutex): if `ReplaceTaskbar`, `guard.TakeOver()` and spawn the watchdog (`Environment.ProcessPath` + entry DLL path + `--watchdog <pid>`, `CreateNoWindow`). Restore on `OnExit`, on `SessionEnding`, and inside `ReportCrash` *before* the message box. Sync the login entry with `StartAtLogin` at startup.
- DockWindow: `HwndSource.AddHook` handles the AppBar callback message (fullscreen → hide the window; position changed → re-place) and `RegisterWindowMessage("TaskbarCreated")` (re-run TakeOver and Reserve). Placement uses the monitor bottom. `Reserve(platePx)` when auto-hide is off, `Release()` when on.
- Auto-hide: a 2-DIP alpha-1 reveal strip along the bottom of the window (only while hidden); the dock slides down by its height over 200 ms when hidden and back up when shown. Drive the controller from MouseEnter/MouseLeave, ContextMenu Opened/Closed, and the fullscreen notification; one `DispatcherTimer` scheduled at `NextDeadline`.
- Plate ContextMenu: checkable "Auto-hide dock", "Start at login", "Replace Windows taskbar"; separator; "Quit MacDock". Changes are saved to config and applied right away.
- README: M3 features; **"If you're ever left without a taskbar"**: press Win+R and run `dotnet "<repo>\src\MacDock.App\bin\Release\net8.0-windows\MacDock.dll" --restore`, or right-click the desktop → Personalize → Taskbar → turn off "Automatically hide the taskbar"; manual checklist with Review Focus 1–5, maximize stops above the dock, an Explorer restart is handled, Start at login works after a reboot.

- [ ] **Step 1:** Implement; `dotnet build -c Release` and `dotnet test` pass.
- [ ] **Step 2:** Commit, push, open PR.
