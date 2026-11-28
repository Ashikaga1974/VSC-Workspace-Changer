# VSCodeWorkspaceSwitcher

[![Buy Me a Coffee](https://img.shields.io/badge/Buy%20Me%20a%20Coffee-support-FFDD00?logo=buy-me-a-coffee&logoColor=black)](https://buymeacoffee.com/buellsunited)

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

## Languages

The app ships with English and German and can be switched at runtime under
**Settings → Language**, without a restart. Languages are plain JSON catalogs:
the built-in ones are embedded, and you can add or override them with files in
your user folder — no SDK, no rebuild.

### Add your own language

1. Open **Settings → Language** and click **Open language folder**. This opens
   `%LOCALAPPDATA%\VSCodeWorkspaceSwitcher\lang\` (created on first use).
2. Click **New language from template** and enter a BCP-47 culture code (e.g.
   `fr`). This writes `template.fr.json` into that folder — every key present,
   with the English text as context.
3. Rename the file if you like, then edit it in any text editor: set
   `meta.culture` and `meta.name`, and translate the values under `strings`.
   Keep the keys and the `{0}`, `{1}` placeholders unchanged.
4. Back in Settings, click **Reload**. Your language appears in the dropdown and
   a completeness hint (`N% translated`) shows how many keys are still missing.

Robustness: broken JSON or missing keys never crash the app — unknown or missing
keys fall back to the built-in English value. A file whose `meta.culture` matches
a built-in language (`de`, `en`) overrides it key by key, so you can also fix a
single translation without copying the whole catalog.

See [docs/example-lang.json](docs/example-lang.json) for a minimal catalog
example and [docs/i18n-concept.md](docs/i18n-concept.md) for the full design.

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

## Support

VSCodeWorkspaceSwitcher is free and open source, developed and maintained in my
spare time. If it's useful to you, a contribution is welcome — but never
required. No feature will ever be paywalled.

[![Buy Me a Coffee](https://cdn.buymeacoffee.com/buttons/v2/default-yellow.png)](https://buymeacoffee.com/buellsunited)
