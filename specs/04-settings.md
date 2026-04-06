# Web Dock — Settings Specification

## Storage Location

```
%APPDATA%\WebDock\settings.json
```

Full path example: `C:\Users\<username>\AppData\Roaming\WebDock\settings.json`

The directory is created automatically on first save. If the file is missing or corrupt, all defaults apply and the file is recreated on next save.

## Schema

```json
{
  "Url": "https://to-do.office.com/tasks/",
  "ThicknessDip": 380,
  "MonitorIndex": 0,
  "Edge": "Right"
}
```

## Field Reference

| Field | Type | Default | Description |
|---|---|---|---|
| `Url` | string | `https://to-do.office.com/tasks/` | The URL loaded in WebView2. Must be `http://` or `https://`. |
| `ThicknessDip` | double | `380` | Perpendicular size of the dock in 96-DPI device-independent pixels. For Left/Right edges this is the width; for Top/Bottom it is the height. Min: 150. Max: half the target monitor's relevant dimension. |
| `MonitorIndex` | int | `0` | Zero-based index into the monitor list sorted as: primary first, then left-to-right by `Bounds.Left`. Index 0 is always the primary monitor. |
| `Edge` | string (enum) | `"Right"` | Which screen edge to dock to. Valid values: `"Left"`, `"Top"`, `"Right"`, `"Bottom"`. |

## Serialisation Notes

- `Edge` is serialised as a string (via `JsonStringEnumConverter`) for human readability.
- `ThicknessDip` is stored as a `double` — the UI truncates to `int` for display but preserves sub-pixel precision internally.
- `MonitorIndex` out-of-range on load (e.g., monitor disconnected) → falls back to primary screen silently.

## Resetting to Defaults

Delete the file or the entire folder:

```
%APPDATA%\WebDock\
```

The app recreates it with defaults on next launch.

## Auto-Start (Registry)

The "Start with Windows" setting is NOT stored in `settings.json`. It writes directly to:

```
HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\Run
Value name: WebDock
Value data: "C:\path\to\TodoDock.exe"
```

This is read and reflected in the settings panel checkbox each time the panel opens. Toggling the checkbox applies immediately (no Apply button needed for this setting).

## WebView2 Session Data

WebView2 stores cookies, login sessions, and cache in:

```
<exe-directory>\TodoDock.exe.WebView2\
```

This is managed automatically by WebView2. Deleting this folder logs the user out of all sites and clears cached content.
