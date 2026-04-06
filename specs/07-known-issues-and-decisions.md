# Web Dock — Known Issues, Decisions & Future Work

## Known Issues

### Mixed-DPI multi-monitor (per-monitor DPI v2)

**Status:** Partially mitigated. Not fully fixed.

**Situation:** When the primary monitor is at 150% DPI and a secondary is at 100% (or vice versa), WPF operates in System-DPI-aware mode (not Per-Monitor-DPI-aware by default). The `SystemDpiScale` used in `ApplyWindowRect()` is always the primary monitor's scale.

**Effect:** On the secondary monitor, `Window.Width` will be in primary-DPI logical units. WPF multiplies by the primary DPI scale, not the secondary one. The physical pixel size of the window may differ slightly from the AppBar RECT. In practice this causes a small gap or overlap at the screen edge on the secondary monitor.

**Full fix:** Add a Per-Monitor DPI v2 manifest:
```xml
<!-- app.manifest -->
<asmv3:windowsSettings>
  <dpiAwareness>PerMonitorV2</dpiAwareness>
</asmv3:windowsSettings>
```
And reference it in the csproj with `<ApplicationManifest>app.manifest</ApplicationManifest>`. This changes WPF layout behaviour significantly — requires retesting all DPI scenarios.

---

### `Screen.DeviceDpi` unavailable

**Status:** Worked around permanently.

`System.Windows.Forms.Screen.DeviceDpi` is documented as .NET 5+ but was missing in the build environment. Replaced with `GetDpiForMonitor` (P/Invoke, `shcore.dll`). This is actually the more correct API — it returns the monitor's effective DPI respecting user scaling preferences.

---

### Bottom/Top dock with thick panels covers usable screen

**Status:** By design — user can reduce thickness in settings.

When a Bottom or Top AppBar is 380px tall (the default designed for Left/Right), it consumes a significant portion of the screen. The settings panel `Thickness` field and drag handle allow reducing this.

---

### Full-screen apps hide the dock

**Status:** Expected Windows behaviour.

When an app goes full-screen, Windows hides all AppBars (including the Taskbar). When the full-screen app closes, `ABN_FULLSCREENAPP` with `lParam=0` is received and the dock calls `ABM_ACTIVATE` to re-activate.

---

### ComboBox dropdown appearance

**Status:** Cosmetic, low priority.

The Monitor `ComboBox` in the settings panel uses default WPF styling. The dropdown popup has a light background even in dark mode. Fixing this requires a full `ControlTemplate` override.

---

## Architectural Decisions Log

### Why `Window.Left/Top/Width/Height` instead of `SetWindowPos`?

`SetWindowPos` takes coordinates in the WPF app's DPI space (96-DPI logical units in System-DPI-aware mode), NOT physical pixels. But `Screen.Bounds` and `APPBARDATA.rc` are in physical pixels. Passing physical pixels to `SetWindowPos` caused double-scaling on non-100% DPI displays — the window was positioned at `physical_px * DPI_scale` instead of `physical_px`, pushing it off-screen.

Setting `Window.Left/Top/Width/Height = physicalPx / SystemDpiScale` lets WPF handle the multiplication correctly.

### Why not use `Topmost` via `SetWindowPos` with `HWND_TOPMOST`?

`Window.Topmost = true` (set in XAML) already sets `HWND_TOPMOST` via WPF's internals. No redundant `SetWindowPos` call is needed. When WPF sets `Window.Left`, it calls `SetWindowPos` internally with `SWP_NOZORDER` — preserving the `HWND_TOPMOST` Z-order.

### Why `DockPanel` for the root layout?

The drag handle must appear on a different edge depending on the dock position (Right dock → handle on Left, Top dock → handle on Bottom, etc.). `DockPanel.SetDock()` can be called at runtime to reposition the handle without rebuilding the visual tree. Alternative (`Grid` with dynamic row/column reassignment) would have been more verbose.

### Why store `ThicknessDip` not `ThicknessPx`?

Physical pixels are DPI-specific. 380px on a 100% DPI monitor is a different visual size than 380px on a 150% DPI monitor. Storing in 96-DPI DIPs means the dock appears the same visual size when moved between monitors of different DPI — a more intuitive user experience.

### Why `RegisterWindowMessage` for the AppBar callback?

AppBar callback messages are posted to the window's HWND. Using a custom registered message (returned by `RegisterWindowMessage`) guarantees uniqueness across all processes. Using a `WM_USER + N` constant could clash with messages from hosted controls (WinForms, WebView2 internal messages).

## Future Work / Potential Features

| Feature | Notes |
|---|---|
| Per-monitor DPI v2 manifest | Fixes the mixed-DPI gap issue completely |
| Multiple dock instances | One settings file per instance; different URLs/edges |
| Hotkey to show/hide | Could use `RegisterHotKey` Win32 API |
| Custom tray icon | Replace `SystemIcons.Application` with a proper icon resource |
| Configurable auto-hide | AppBar supports auto-hide via `ABM_SETAUTOHIDEBAR` |
| Dark-themed ComboBox | Full `ControlTemplate` for the monitor picker |
| Snap to any pixel position | Currently snaps to full screen edge; could allow vertical offset |
