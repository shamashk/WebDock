# Web Dock — Architecture

## Project Structure

```
TodoDock/
├── specs/                    ← this folder
├── TodoDock.csproj           ← .NET 8 WPF + WinForms + WebView2
├── App.xaml / App.xaml.cs    ← WPF application entry point
├── AppEdge.cs                ← enum: Left=0, Top=1, Right=2, Bottom=3
├── Settings.cs               ← persistent user config (load/save JSON)
├── AppBarHelper.cs           ← Win32 AppBar registration + DPI-aware positioning
├── MainWindow.xaml           ← UI layout (DockPanel root, settings panel, WebView2)
└── MainWindow.xaml.cs        ← UI logic, drag-resize, settings apply, tray icon
```

## Component Responsibilities

### `AppEdge` (enum)
Maps directly to Windows `ABE_*` constants so it can be cast directly to `uint` for `APPBARDATA.uEdge`. Values: `Left=0, Top=1, Right=2, Bottom=3`.

### `Settings`
Plain POCO with four properties. Serialised to/from `%APPDATA%\WebDock\settings.json` using `System.Text.Json` with `JsonStringEnumConverter` (so `Edge` is stored as `"Right"` not `2`).

Load is called once at field initialisation (`private Settings _settings = Settings.Load()`). Save is called after every user action that changes state.

### `AppBarHelper`
The core Win32 interop layer. Owns the AppBar lifecycle:

```
Register()  →  ABM_NEW + ABM_QUERYPOS + ABM_SETPOS + ApplyWindowRect()
Update()    →  ABM_REMOVE + [update fields] + Register() path
Preview()   →  CalcWindowRect() + ApplyWindowRect()  (no ABM calls)
Unregister()→  ABM_REMOVE + unhook WndProc
```

Also owns the `WndProc` hook that handles AppBar shell callbacks (`ABN_POSCHANGED`, `ABN_FULLSCREENAPP`) and Win32 messages (`WM_ACTIVATE`, `WM_WINDOWPOSCHANGED`).

Static helper `GetScreenDpi(Screen)` uses `MonitorFromPoint` + `GetDpiForMonitor` from `shcore.dll` to get per-monitor effective DPI.

### `MainWindow.xaml`
Root layout is a `DockPanel`. The drag handle is the first child; its `DockPanel.Dock` attachment property is set at runtime by `ApplyEdgeLayout()` so it always appears on the inner edge of the panel. The remaining space is a `Grid` with three rows: title bar, collapsible settings panel, WebView2.

### `MainWindow.xaml.cs`
Orchestrates everything:
- Startup: loads settings → creates `AppBarHelper` → navigates WebView2 → syncs UI controls
- Settings apply: validates inputs → calls `AppBarHelper.Update()` → saves
- Drag resize: `GetCursorPos` (physical pixels) → `DragDelta()` → `AppBarHelper.Preview()` → on release, `AppBarHelper.Update()` + save
- Monitor list: `Screen.AllScreens` sorted primary-first then by `Bounds.Left`
- Auto-start: reads/writes `HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Run`
- Tray icon: `System.Windows.Forms.NotifyIcon` with Settings + Exit menu items

## Data Flow

```
User drags handle
  → GetCursorPos() [physical px]
  → DragDelta() [signed physical px delta]
  → ClampThicknessPx() [min/max enforced]
  → AppBarHelper.Preview(thickPx)
      → CalcWindowRect() [physical px rect for current edge]
      → ApplyWindowRect() [÷ SystemDpiScale → Window.Left/Top/Width/Height]

User releases mouse
  → newThickDip = thickPx ÷ (screenDpi / 96)
  → AppBarHelper.Update(screen, edge, thickDip)
      → ABM_REMOVE + ABM_NEW + ABM_QUERYPOS + ABM_SETPOS
      → ApplyWindowRect()
  → Settings.Save()
```

## Thread Model

Everything runs on the WPF UI thread. The tray icon's click handlers use `Dispatcher.Invoke` to marshal back to the UI thread.
