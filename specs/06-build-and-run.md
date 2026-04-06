# Web Dock — Build & Run

## Prerequisites

| Requirement | Minimum version | Notes |
|---|---|---|
| .NET SDK | 8.0 | `dotnet --version` to check |
| Windows | 10 (1903+) | AppBar API + WebView2 runtime |
| WebView2 Runtime | Any | Pre-installed on Windows 11; auto-downloads on Win 10 |

## Build

```bash
cd C:\git\TodoDock
dotnet build -c Release
```

Output: `bin\Release\net8.0-windows\TodoDock.exe`

**If build fails with "file is locked":** a previous instance is still running.
```powershell
Get-Process -Name TodoDock -ErrorAction SilentlyContinue | Stop-Process -Force
dotnet build -c Release
```

## Run (development)

```bash
.\bin\Release\net8.0-windows\TodoDock.exe
```

Or use `dotnet run` — note this builds a Debug output by default.

## Publish as Single Exe

```bash
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

Output: `publish\TodoDock.exe` (~150 MB self-contained, no .NET install required).

## Project File Summary

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net8.0-windows</TargetFramework>
    <UseWPF>true</UseWPF>
    <UseWindowsForms>true</UseWindowsForms>   <!-- for Screen, NotifyIcon -->
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.Web.WebView2" Version="1.0.*" />
  </ItemGroup>
</Project>
```

## NuGet Dependencies

| Package | Version | Why |
|---|---|---|
| `Microsoft.Web.WebView2` | 1.0.* (latest) | Embedded Chromium for rendering web content |

WinForms (`System.Windows.Forms`) is included via `<UseWindowsForms>true</UseWindowsForms>` — no extra NuGet needed. It provides `Screen`, `NotifyIcon`, `ContextMenuStrip`.

## Known Build Environment Issue

`System.Windows.Forms.Screen.DeviceDpi` is documented for .NET 5+ but may be missing in some net8.0-windows SDK builds. Web Dock uses `GetDpiForMonitor` (Win32 P/Invoke via `shcore.dll`) instead — this always works.

## Auto-Start Registry Entry

Set by the app at user request. To inspect or remove manually:
```
HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\Run
Value: WebDock
```

Or via the Settings panel checkbox inside the app.

## WebView2 Cache Location

```
<exe directory>\TodoDock.exe.WebView2\
```

Contains cookies, login sessions, browser cache. Safe to delete to reset web sessions. The folder is recreated on next launch.
