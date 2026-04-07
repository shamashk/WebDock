# Web Dock

Dock any web app to any edge of any monitor as a persistent, always-visible panel. When another window is maximised, it stops at the dock boundary — exactly like the Windows Taskbar.

![Windows 11 · .NET 8 · WPF](https://img.shields.io/badge/Windows%2011-.NET%208%20WPF-blue)

## What it does

Web Dock hosts any URL (todo app, dashboard, chat client, calendar) in an embedded Chromium panel that reserves screen space using the same `SHAppBarMessage` API the Windows Taskbar uses. Other windows never overlap it.

- Any URL — one dock per instance
- Any screen edge — left, right, top, or bottom
- Any monitor — pick from all connected displays
- Drag the inner handle to resize
- Persists login sessions and cookies (WebView2 profile)
- Start with Windows option via registry auto-start
- System tray icon with Settings and Exit

## Requirements

| Requirement | Notes |
|---|---|
| Windows 10 (1903+) or Windows 11 | AppBar API + WebView2 runtime |
| .NET 8 SDK | `dotnet --version` to check |
| WebView2 Runtime | Pre-installed on Windows 11; auto-downloads on Windows 10 |

## Build

```bash
cd WebDock
dotnet build -c Release
```

Output: `bin\Release\net8.0-windows\WebDock.exe`

**Publish as a single self-contained exe** (~150 MB, no .NET install required):

```bash
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

## Usage

1. Run `WebDock.exe` — the dock appears on the right edge of your primary monitor.
2. Click the **⚙** settings button to configure:
   - **URL** — the web app to display
   - **Monitor** — which display to dock to
   - **Position** — Left / Right / Top / Bottom
   - **Width/Height** — thickness of the panel in pixels (min 150)
   - **Start with Windows** — adds/removes the auto-start registry entry
3. Drag the grip handle on the inner edge to resize.
4. The tray icon (system clock area) gives quick access to Settings and Exit.

## Settings storage

Configuration is saved to `%APPDATA%\WebDock\settings.json`. Delete this file to reset to defaults.

## How it works

Web Dock registers a Windows AppBar via `SHAppBarMessage` — the same Win32 API used by the Taskbar. This carves out a reserved strip of the work area so maximised windows stop short of the dock. The web content is rendered by an embedded WebView2 (Chromium) control, which keeps its own browser profile (cookies, sessions) in `<exe dir>\WebDock.exe.WebView2\`.

## Known limitations

- One URL per instance — not a tab manager
- Full-screen apps hide the dock (Windows behaviour; it reappears when the full-screen app closes)
- Dark palette is hardcoded — no theming

## License

MIT
