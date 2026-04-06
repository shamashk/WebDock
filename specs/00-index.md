# Web Dock — Specs Index

| File | Contents |
|---|---|
| [01-overview.md](01-overview.md) | Purpose, problem statement, key design decisions, non-goals |
| [02-architecture.md](02-architecture.md) | Project structure, component responsibilities, data flow, thread model |
| [03-appbar-win32.md](03-appbar-win32.md) | Windows AppBar API, DPI handling, RECT coordinate space, registration flow |
| [04-settings.md](04-settings.md) | Settings schema, field reference, file location, reset procedure |
| [05-ui.md](05-ui.md) | Window layout, drag handle, title bar, settings panel, colour palette |
| [06-build-and-run.md](06-build-and-run.md) | Prerequisites, build commands, publish, NuGet dependencies |
| [07-known-issues-and-decisions.md](07-known-issues-and-decisions.md) | Known bugs, architectural decision log, future work |

## Quick Reference

**Settings file:** `%APPDATA%\WebDock\settings.json`

**Auto-start registry:** `HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Run` → `WebDock`

**WebView2 session data:** `<exe dir>\TodoDock.exe.WebView2\`

**Build:**
```bash
dotnet build -c Release          # → bin\Release\net8.0-windows\TodoDock.exe
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

**Kill before rebuild:**
```powershell
Get-Process -Name TodoDock -ErrorAction SilentlyContinue | Stop-Process -Force
```

**Core Win32 APIs used:**
- `shell32.dll` → `SHAppBarMessage` (AppBar registration + work area)
- `user32.dll` → `RegisterWindowMessage`, `MonitorFromPoint`, `GetCursorPos`
- `shcore.dll` → `GetDpiForMonitor` (per-monitor effective DPI)
- `advapi32` (via .NET) → Registry read/write for auto-start
