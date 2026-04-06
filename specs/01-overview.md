# Web Dock — Project Overview

## Purpose

Web Dock is a Windows desktop utility that docks any web application to any edge of any monitor as a persistent, always-visible panel. It behaves exactly like the Windows Taskbar: when another window is maximised, it stops at the dock boundary rather than overlapping it.

## Problem It Solves

Users who rely on web-based tools (todo apps, dashboards, chat clients) often want them always visible without consuming taskbar space or being buried under other windows. The native Windows work area API (`SHAppBarMessage`) is the same mechanism the Taskbar itself uses — Web Dock exposes that capability for any URL.

## Key Design Decisions

| Decision | Choice | Reason |
|---|---|---|
| UI framework | WPF (.NET 8) | Better DPI handling, XAML layout, modern WinForms interop |
| Web content | WebView2 (embedded Chromium) | Full web compatibility, persistent session/cookies, no separate browser process to manage |
| Window positioning | `Window.Left/Top/Width/Height` (WPF properties) | WPF applies system DPI scale automatically; raw `SetWindowPos` with physical pixels double-scales on non-100% DPI |
| DPI detection | `GetDpiForMonitor` (shcore.dll) | `Screen.DeviceDpi` not available in all net8.0-windows builds; Win32 API always works |
| Work-area reservation | `SHAppBarMessage` (shell32.dll) | The only documented, system-supported way; used by the Taskbar itself |
| Settings storage | JSON in `%APPDATA%\WebDock\` | Human-readable, easily reset, no registry pollution |
| Monitor ordering | Primary first, then left-to-right by `Bounds.Left` | Stable across reboots as long as hardware doesn't change |

## Non-Goals

- This is not a browser or tab manager — one URL per dock instance.
- No theming engine — dark palette is hardcoded.
- No support for macOS or Linux.
- No installer — run the exe directly from `bin\Release`.
