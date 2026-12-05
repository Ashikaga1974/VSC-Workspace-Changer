# VSCodeWorkspaceSwitcher

[![Release](https://img.shields.io/github/v/release/Ashikaga1974/VSC-Workspace-Changer)](../../releases)
![Stack](https://img.shields.io/badge/Stack-.NET%2010%20%2B%20WPF-blue)
![Platform](https://img.shields.io/badge/Platform-Windows-lightgrey)
![License](https://img.shields.io/badge/License-MIT-green)
[![Buy Me a Coffee](https://img.shields.io/badge/Buy%20Me%20a%20Coffee-support-FFDD00?logo=buy-me-a-coffee&logoColor=black)](https://buymeacoffee.com/buellsunited)

A small WPF widget for Windows that scans for `.code-workspace` files under
configurable root directories and lists them as a quick switcher bar. It shows
the currently running VS Code workspace and lets you switch between workspaces
with a click.

## Features

- **Quick switcher**: press **Ctrl+Alt+W** anywhere to open a search overlay on the
  monitor under the mouse. Type, pick with ↑/↓, press Enter: the workspace opens, or its
  window comes to the front if it is already open. Esc or a click elsewhere closes it.
  The shortcut can be changed or turned off under **Settings → Behavior → Quick
  switcher**; a hint appears there if another application already uses it
- **Workspace scan** across multiple root directories with configurable depth
- **Groups** to organize workspaces by topic; the group header shows *open / total*
  and its context menu can **open all** workspaces of the group at once (already
  open ones are skipped) or **bring all** open ones **to the front**
- **Per-workspace overrides**: custom name, sort order, hide
- **Git fetch & pull** (works with any host – GitHub, GitLab, self-hosted – since it
  only uses the git CLI and your existing credential setup):
  - Right-click a tile → **Fetch**, or **Pull** (enabled when the tile shows ▼).
  - Click the **▼ N** on a tile (▲ N = unpushed commits) to pull those commits.
  - The **⇊** button in the footer fetches all non-hidden repositories at once.
  - Pull is always fast-forward only (`git pull --ff-only --no-rebase`, also when
    `pull.rebase` is configured) and only runs on a clean working tree – untracked
    files count as changes. Diverged branches are reported, never merged or rebased.
  - A single fetch/pull may show your credential manager's login window; *fetch all*
    never does and lists repositories that need a login instead.
  - SSH: if you configured nothing yourself (`GIT_SSH`, `GIT_SSH_COMMAND`,
    `core.sshCommand`), the app runs ssh in batch mode so it never waits for a hidden
    passphrase prompt. Keys with a passphrase therefore need a running ssh-agent that
    GUI apps can reach; a server's host key must have been confirmed once in a terminal.
  - **Fetch on start** (right-click a tile → *Fetch on start*): the repository is fetched
    once after the app starts, after a delay (default 60 s, so VPN and ssh-agent are
    up), without a login window. A small circular-arrows symbol at the tile's right edge
    shows the state: dimmed = waiting, spinning = running (also for a manual
    fetch/pull), plain = fetched, red **!** = failed – the tooltip names time and reason,
    a click fetches again (a login window may appear). Failed repositories also show as
    a red counter on the footer **⇊**.
  - Apart from *fetch on start*, there is no background fetch – network access happens
    only when you click.
  - **Settings → General → Git**: timeout of a single fetch/pull including a possible
    login (1–15 min, default 5), timeout per repository of *fetch all* (15–300 s,
    default 60), how many repositories *fetch all* fetches at once (1–8, default 4) and
    the delay of *fetch on start* (0–300 s, default 60).
- **Pending-work filter**: when workspaces have uncommitted changes or unpushed
  commits, small chips above the footer show how many (e.g. *2 uncommitted*,
  *▲ 1 unpushed*). Clicking a chip filters the list to those workspaces; clicking
  it again shows everything. Upright widget only. "Unpushed" relies on the branch's
  upstream, so a branch that was never pushed is not counted
- **Quick actions** (right-click → *Open in*): open a terminal in the workspace,
  show it in Explorer, open the repository's web page (from `remote.origin.url`;
  GitHub, GitLab, Gitea, Bitbucket, Azure DevOps …) or copy its path. The folder
  is the git repository root, or the folder of the `.code-workspace` file when
  there is no repository. The terminal (Windows Terminal, PowerShell 7, Windows
  PowerShell, Command Prompt, Git Bash) is chosen under **Settings → General →
  System**; if it is not installed, Windows PowerShell opens instead.
- **Display modes**: vertical widget at the screen edge, or an elongated
  taskbar mode along the bottom edge
- **Auto-hide** to the screen edge, revealed by touching the edge or a
  configurable mouse gesture (modifier + mouse button)
- **Theming** (light/dark/system), adjustable opacity and window height
- Optional **stacking** on top of the "Token Monitor for CC in Win" widget
- **Tray icon** for control

## Screenshots

| Screenshot | What you see |
|---|---|
| <img src="docs/Main.PNG" alt="Main window"> | **Main window** — the vertical widget: a title bar with the version and the pin / open-empty-window / settings / close icons, a search box, and the workspace list. Each tile shows the workspace name, its Git branch with a status dot (yellow = uncommitted changes), and a green dot marking the workspace currently open in VS Code. Tiles sit under collapsible group headers that carry a count; the footer has the workspace / open counts plus the "show hidden" (eye) and refresh buttons. |
| <img src="docs/Groups.PNG" alt="Groups and other windows"> | **Groups & other VS Code windows** — workspaces sorted into a custom group (here `c#`). The "*N* more VSCode windows open" section at the bottom is expanded and lists other running VS Code windows (e.g. an empty window), so you can switch to those too. |
| <img src="docs/Context.PNG" alt="Workspace context menu"> | **Context menu** — right-click a tile to open it, use the *Open in* quick actions (terminal, Explorer, browser, copy path), pin it, assign it to a group, rename it or restore the original name, change or reset the tile color, or hide it. |
| <img src="docs/Settings.PNG" alt="Settings, General tab"> | **Settings — General** — the language picker (with a live "% translated" hint), the root folders scanned for `.code-workspace` files, the scan depth, the two refresh intervals, and autostart. Every setting carries a one-line description beneath its control. |
| <img src="docs/Dark_Theme.PNG" alt="Settings, Appearance tab in dark theme"> | **Settings — Appearance (dark theme)** — theme selector, compact single-line tiles, window opacity and height, and how many other VS Code windows to list before the view scrolls. |
| <img src="docs/Edge.PNG" alt="Widget hidden at the screen edge"> | **Auto-hide at the screen edge** — with auto-hide enabled the widget tucks to the screen edge as a thin strip and slides back in when the mouse touches the edge, or via the configured mouse gesture (modifier + mouse button). |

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
