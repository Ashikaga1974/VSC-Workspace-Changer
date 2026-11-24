# VSCodeWorkspaceSwitcher

A small WPF widget for Windows that scans for `.code-workspace` files under
configurable root directories and lists them as a quick switcher bar. It shows
the currently running VS Code workspace and lets you switch between workspaces
with a click.

## Features

- **Workspace scan** across multiple root directories with configurable depth
- **Groups** to organize workspaces by topic
- **Per-workspace overrides**: custom name, sort order, hide
- **Display modes**: vertical widget at the screen edge, or an elongated
  taskbar mode along the bottom edge
- **Auto-hide** to the screen edge, revealed by touching the edge or a
  configurable mouse gesture (modifier + mouse button)
- **Theming** (light/dark/system), adjustable opacity and window height
- Optional **stacking** on top of the "Token Monitor for CC in Win" widget
- **Tray icon** for control

## Requirements

- .NET 10 SDK (target: `net10.0-windows`, WPF)
- Windows

## Download

Grab the latest ZIP from the [Releases page](../../releases), unzip it, and run
`VSCodeWorkspaceSwitcher.exe`. The release build is framework-dependent, so you
need the **.NET 10 Desktop Runtime** installed
([download](https://dotnet.microsoft.com/download/dotnet/10.0)).

## Build & Run

```powershell
dotnet build VSCodeWorkspaceSwitcher.slnx -c Debug
dotnet run --project src/VSCodeWorkspaceSwitcher.App
```

## Tests

```powershell
dotnet test VSCodeWorkspaceSwitcher.slnx
```
