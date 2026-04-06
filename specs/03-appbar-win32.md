# Web Dock — Windows AppBar & DPI Specification

## What is an AppBar?

An AppBar is a window registered with the Windows Shell via `SHAppBarMessage` (shell32.dll). The Shell:
1. Gives the AppBar an exclusive strip of screen edge it requested.
2. Shrinks the system **work area** so maximised windows stop at the AppBar boundary.
3. Notifies the AppBar when other AppBars or the taskbar move (`ABN_POSCHANGED`).

The Windows Taskbar is itself an AppBar. This is the same API.

## Registration Flow

```
ABM_NEW       Register the window as an AppBar, provide callback message ID.
ABM_QUERYPOS  Propose a RECT; Shell adjusts it to avoid conflicts (e.g., taskbar).
ABM_SETPOS    Commit the adjusted RECT; Shell updates the work area.
```

On exit or edge/monitor change:
```
ABM_REMOVE    Release the work area reservation; work area returns to full screen.
```

## APPBARDATA struct

```c
struct APPBARDATA {
    DWORD  cbSize;           // sizeof(APPBARDATA)
    HWND   hWnd;             // the AppBar window
    UINT   uCallbackMessage; // app-defined message for Shell callbacks
    UINT   uEdge;            // ABE_LEFT=0 TOP=1 RIGHT=2 BOTTOM=3
    RECT   rc;               // proposed/adjusted position (physical px, virtual screen)
    LPARAM lParam;
}
```

## Callback Message (WndProc)

The Shell posts `uCallbackMessage` to the AppBar's HWND with:
- `wParam = ABN_STATECHANGE (0)` — taskbar auto-hide state changed
- `wParam = ABN_POSCHANGED (1)` — taskbar or another AppBar moved → re-run QUERYPOS+SETPOS
- `wParam = ABN_FULLSCREENAPP (2)` — full-screen app launched (`lParam≠0`) or closed (`lParam=0`)

Web Dock handles `ABN_POSCHANGED` by calling `SetPosition(hwnd, isNew:false)` and `ABN_FULLSCREENAPP` close by calling `ABM_ACTIVATE`.

## WM_ACTIVATE / WM_WINDOWPOSCHANGED

Per MSDN, AppBar windows must call `ABM_ACTIVATE` on `WM_ACTIVATE` and `ABM_WINDOWPOSCHANGED` on `WM_WINDOWPOSCHANGED`. These are handled in `AppBarHelper.WndProc`.

## RECT Coordinate Space

All `APPBARDATA.rc` values are in **virtual-screen physical pixels** — the same space used by `Screen.Bounds` (WinForms) and `MonitorFromPoint`. The virtual screen origin is the top-left corner of the leftmost/topmost monitor.

## Edge RECT Calculation

Given `bounds = Screen.Bounds` (physical px) and `thickPx` (physical px thickness):

| Edge   | left                      | top                       | right         | bottom        |
|--------|---------------------------|---------------------------|---------------|---------------|
| Left   | bounds.Left               | bounds.Top                | Left+thickPx  | bounds.Bottom |
| Top    | bounds.Left               | bounds.Top                | bounds.Right  | Top+thickPx   |
| Right  | bounds.Right−thickPx      | bounds.Top                | bounds.Right  | bounds.Bottom |
| Bottom | bounds.Left               | bounds.Bottom−thickPx     | bounds.Right  | bounds.Bottom |

After `ABM_QUERYPOS`, the Shell adjusts `rc` (e.g., trims `bottom` for a Bottom AppBar to leave room above the Taskbar). `ABM_SETPOS` commits the adjusted rect.

## DPI Handling

### Why DPI matters here

`SHAppBarMessage` and `Screen.Bounds` operate in **physical pixels** (virtual screen space).

WPF `Window.Left/Top/Width/Height` operate in **WPF logical units** (device-independent pixels at system DPI scale). WPF internally calls `SetWindowPos` with coordinates multiplied by the system DPI scale factor.

**The bug that occurred:** passing physical pixels directly to WPF properties double-scales them. On a 150% DPI system, a physical y=810 became WPF Top=810 → physical y=810×1.5=1215, pushing the window completely off-screen.

### The fix

```csharp
// System DPI scale from WPF's own composition target
double SystemDpiScale =
    PresentationSource.FromVisual(window)?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;

// Convert physical rect → WPF logical units
window.Left   = physLeft   / SystemDpiScale;
window.Top    = physTop    / SystemDpiScale;
window.Width  = physWidth  / SystemDpiScale;
window.Height = physHeight / SystemDpiScale;
```

### Per-monitor DPI (thickness calculation)

`ThicknessDip` is stored in "96-DPI equivalent pixels". Converting to physical pixels for the target screen:

```csharp
int thicknessPx = (int)(thicknessDip * GetScreenDpi(targetScreen) / 96.0);
```

`GetScreenDpi` uses `MonitorFromPoint` + `GetDpiForMonitor(MDT_EFFECTIVE_DPI)` from `shcore.dll`. This returns the actual effective DPI for the monitor, respecting the user's per-display scale setting.

### Monitor sorting for index stability

`Screen.AllScreens` order is not guaranteed. Web Dock sorts: primary first, then by `Bounds.Left` ascending. `MonitorIndex` in settings refers to this sorted order.

## Callback Message Uniqueness

`RegisterWindowMessage("WebDock_AppBar_Callback_v1")` returns a system-wide unique message ID (in the range 0xC000–0xFFFF). This prevents the AppBar callback from being confused with messages from other applications.
