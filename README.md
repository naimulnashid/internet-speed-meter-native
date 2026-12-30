# <img src="src/SpeedMeter.App/Assets/app-icon.svg" alt="Internet Speed Meter app icon: a green down arrow and an amber up arrow on a dark tile" width="40" height="40" align="absmiddle"> Internet Speed Meter

[![CI](https://github.com/naimulnashid/internet-speed-meter-native/actions/workflows/ci.yml/badge.svg)](https://github.com/naimulnashid/internet-speed-meter-native/actions/workflows/ci.yml)
[![Latest release](https://img.shields.io/github/v/release/naimulnashid/internet-speed-meter-native)](https://github.com/naimulnashid/internet-speed-meter-native/releases/latest)
[![MIT license](https://img.shields.io/github/license/naimulnashid/internet-speed-meter-native)](LICENSE)
[![Website](https://img.shields.io/badge/website-live-00E676)](https://internet-speed-meter-native-site.vercel.app/)

A native Windows app that shows live download and upload speed on the taskbar,
in the clock's own size, keeps a **permanent history of what the connection
has done**, and runs a speed test of what it can do. No browser, no server,
no account.

> **Status:** in active development, built for my own setup. Updates can change the history log format, so copy the history folder before updating; `speedmeter stats` shows where it is.

## Screenshots

Every number is invented: the history comes from `speedmeter demo-data`, and
the pictures from `scripts\Snapshot.ps1` (see [Development](#development)).
The Speed and Test pages follow your GitHub theme. The
[project site](https://internet-speed-meter-native-site.vercel.app/) draws
every chart live.

<details open>
<summary><b>Speed</b>: today's and all-time peaks, the best sustained averages, the daily peak</summary>

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/screenshots/speed-light.webp">
  <img src="docs/screenshots/speed.webp" alt="The Speed page: today's and all-time peak down and up, the best sustained 10 seconds, 1 minute and 5 minutes, how many days are on record, the daily peak as bars with a 30-day range menu, and the daily peak of every day as lines">
</picture>

</details>

<details>
<summary><b>Test</b>: the server, size and connections, the dial, the results and every previous run</summary>

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/screenshots/test-light.webp">
  <img src="docs/screenshots/test.webp" alt="The Test page, top to bottom: drop-downs for the server, test size and connections above a dial from 1 Mbps to 1 Gbps; the download and upload charts; latency, jitter and packet loss; the connection; and a sortable table of previous runs beside what the meter saw">
</picture>

</details>

<details open>
<summary><b>Details panel</b>: one click from the taskbar, on a dark and a light one</summary>

![The details panel, on a dark and a light taskbar: the live rates, the last minute as a graph, the session's totals, and links to the dashboard and the speed test](docs/screenshots/flyout.webp)

</details>

## Features

**On the taskbar**

- Two stacked lines beside the clock, ↓ and ↑, in the clock's font and size.
  They ride the taskbar when it auto-hides and stay above it when Start opens.
- Where the taskbar has no room (vertical, crowded), the numbers move into the
  tray icon, drawn pixel by pixel so "9.4M" still reads at 16 px.
- A click opens a panel with the current rates, the last minute as a graph and
  this session's totals.
- Bytes (MB/s) or bits (Mbps), everywhere at once.

**The Speed page**

- The peak second today and of all time, each way; a click goes to its chart.
- The best sustained 10 s, 1 min and 5 min download averages.
- The fastest second of every day, over a week or a month as bars, and of
  every day on record as lines.
- These are observed speeds, what actually crossed the adapter, not a line rate.

**The Test page**

- A speed test against the nearest Cloudflare datacentre, or a server in
  Tokyo, Frankfurt, London, New York or Los Angeles.
- 125, 310 or 620 MB, over six connections or one.
- Latency idle and under load, so bufferbloat shows; jitter; and packet loss
  from ICMP.
- Every run is kept, sorts by any column, and stands beside the fastest second
  the meter itself saw at the adapter: two independent measurements that
  should agree.

**Both**

- Dark, light, or as Windows is set; page zoom; CSV export.
- Small where it matters: the part that runs all day uses about 30 MB of
  private memory and takes one sample a second.

## Installation and getting started

Windows 10 (2004) or 11, x64. No administrator rights.

### From a release

Download `InternetSpeedMeter-<version>-win-x64.zip` from
[Releases](https://github.com/naimulnashid/internet-speed-meter-native/releases),
extract it, and in that folder run:

```powershell
powershell -ExecutionPolicy Bypass -File .\Install.ps1
```

The build is not signed, so Windows may ask before running it.

### From source

Needs the .NET 10 SDK. From the root of a clone:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\Install.ps1
```

Either way it installs to `%LOCALAPPDATA%\Programs\Internet Speed Meter`
(about 210 MB: it carries its own .NET and Windows App SDK), adds a Start menu
entry and an Installed apps entry, starts with Windows, and starts now.
`-NoStartup` leaves start-with-Windows off.

### First install, updates and resets

On a first install it asks where to keep the history and the one-second
samples, suggesting a drive other than the system one, so the history survives
a Windows reset. **After a reset, give it the same folders**: it says how much
history it found there and carries on with it.

To update, run the installer again: the folders and settings are kept.
`-HistoryFolder` and `-RawFolder` answer without asking, or move the folders
of an existing install (the files already there stay where they are).

### Coming from the earlier meter

This is the successor to the
[C# meter and its web dashboard](https://github.com/naimulnashid/internet-speed-meter),
and reads the same `settings.ini`, history and `speedtests.jsonl`: everything
they recorded carries on here. On first start it offers to stop the older
meter, since two meters must not record at once, and the installer moves
start-with-Windows over to this app.

### Uninstall

Use Settings > Apps, or `Install.ps1 -Uninstall`. **Uninstalling never deletes
the history.**

## Configuration

Nothing has to be configured. The menus set the usual things; the rest is in
`%AppData%\InternetSpeedMeter\settings.ini`, plain `key=value`:

| Key | Default | |
|---|---|---|
| `units` | `bytes` | `bytes` or `bits` |
| `adapter` | `auto` | `auto` (busiest), `all` (summed), or an adapter id |
| `taskbartext` / `traynumbers` | `1` / `0` | where the numbers are shown |
| `side` | `left` | which end of the taskbar the text sits at |
| `record` | `1` | `0` stops recording |
| `logfolder` | `%LocalAppData%\InternetSpeedMeter\history` | minute history, kept forever |
| `rawfolder` | `%LocalAppData%\InternetSpeedMeter\raw` | one-second samples; empty for minutes only |
| `rawretentiondays` | `14` | how long one-second samples are kept |
| `activethresholdbps` | `51200` | combined rate at which a second counts as active |

Point `logfolder` at another drive if the history should survive a Windows
reset. A reset erases `settings.ini` too, so the installer asks again.

## Usage

| | |
|---|---|
| Click the taskbar numbers or the tray icon | details panel |
| Double-click either, or *Open Internet Speed Meter* | the dashboard, on its Speed page |
| Right-click either | the menu: open, run a speed test, what to show and where, adapter, units, icon layout, start at login, exit |
| The dashboard's ⚙ menu | theme, units, refresh, start at login, notifications, zoom, export history as CSV, open the folders, exit |
| `F5` or `Ctrl+R` | refresh the page |
| `Ctrl` with `+`, `-`, `0` or the wheel | page zoom |

Closing the dashboard leaves the meter running. *Exit*, from either menu,
stops both.

### Command line

`speedmeter.exe` (built from `src\SpeedMeter.Cli`) reads the same history:

```text
speedmeter sample [seconds] [file]          the adapters, then a line a second of what the meter sees
speedmeter stats                            where the history is, and its records
speedmeter export-csv <from> <to> [file] [--raw]
speedmeter speedtest [--profile standard|thorough|heavy] [--single] [--server <id>] [--save]
speedmeter demo-data <folder>               an invented history, for screenshots (a new or empty folder)
```

## Tech stack and architecture

C# on .NET 10. One exe runs as two processes, so the part that runs all day
never loads the window's framework:

```mermaid
flowchart LR
  A["Network adapter"] -->|once a second| M["The meter<br/>WinForms and GDI, about 30 MB"]
  M --> T["Taskbar text, tray icon, details panel"]
  M --> H[("History<br/>minutes and one-second samples")]
  M <-->|shared memory, named pipe| D["The dashboard<br/>WinUI 3, only while open"]
  H --> D
  D -->|only when you start one| S["Speed test server"]
```

- `src\SpeedMeter.Core` has no UI: settings, sampling, the recorder and
  reader, statistics, the speed test.
- `src\SpeedMeter.App` is the app: the meter (in `Meter\`) and the dashboard.
- `src\SpeedMeter.Cli` is the command line.

### The history on disk

Two fixed-width binary logs, little-endian, append-only:

| File | Record | Fields |
|---|---|---|
| `history/YYYY-MM.bin` | 40 bytes a minute | u32 unix minute, u64 down bytes, u64 up bytes, u32 fastest second down, u32 fastest second up, u16 samples, u16 active samples, u8 adapter, u8 flags, 6 reserved |
| `raw/YYYY-MM-DD.bin` | 16 bytes a second | u32 unix second, u32 down bytes, u32 up bytes, u16 elapsed ms, u8 adapter, u8 flags |

Flags: 1 connected, 2 gap (a stretched window, such as a resume from sleep),
4 adapter changed, 8 meter started (minutes only). `adapters.tsv` beside the
minute files names each adapter byte; `speedtests.jsonl` holds one speed test
per line. If a write is ever cut short, the broken piece is set aside in a
`.torn` file beside the log. *Export history as CSV* (or
`speedmeter export-csv`) turns any of it into a spreadsheet.

## Security and privacy

- **Where data lives**: the history and speed tests are in the folder you
  chose, settings in `%AppData%\InternetSpeedMeter`, and window preferences in
  `%LocalAppData%\Internet Speed Meter Native`. The history holds speeds,
  amounts and adapter names, never sites or apps; a saved speed test also
  names your provider and rough location. None of it is encrypted.
- **Nothing leaves the PC except a speed test you start.** It moves the amount
  it says it will (310 MB for Thorough, the default) to and from the server
  you chose: speed.cloudflare.com, or one of five public
  [LibreSpeed](https://librespeed.org) servers. The first test also asks
  speed.cloudflare.com who your provider is.
- **No accounts, no telemetry, no update checks**, and no credentials to store.
- **No administrator rights**: it installs and runs as you.
- **Known limitation**: a history folder in a cloud-synced location is copied
  wherever that service puts it, which is your choice.

To report a vulnerability, see [SECURITY.md](SECURITY.md).

## Development

From the root of a clone, in PowerShell, with the .NET 10 SDK:

```powershell
dotnet build SpeedMeterNative.slnx
dotnet test --project tests\SpeedMeter.Core.Tests\SpeedMeter.Core.Tests.csproj
```

**The screenshots** are drawn by the Debug build from an invented history:

```powershell
dotnet run --project src\SpeedMeter.Cli -- demo-data demo-data
dotnet build src\SpeedMeter.App\SpeedMeter.App.csproj -c Debug -p:Platform=x64
powershell -ExecutionPolicy Bypass -File scripts\Snapshot.ps1 -Views 'speed=speed' -FullPage 1707
powershell -ExecutionPolicy Bypass -File scripts\Snapshot.ps1 -Views 'test=test'
```

They land in `screenshots\` (git-ignored); add `-Theme light` for the light
ones. The copies here are `speed.png` and `test.page.png` as WebP. `SpeedMeter.exe --preview-icon out.png`
and `--preview-flyout out.png` draw the tray icon at every size and the details
panel, on both taskbar themes.

**The project site** is built with Astro, by `npm ci` and `npm run build` in
`site\`; see [site/README.md](site/README.md).

A **release build** is what `scripts\Install.ps1` publishes: a self-contained
`dotnet publish` of `src\SpeedMeter.App` in Release.

## Contributing, license and support

Issues and pull requests are welcome; see [CONTRIBUTING.md](CONTRIBUTING.md).
Please leave your own speeds, addresses and adapter names out of reports.

Released under the [MIT](LICENSE) license. Geist and Geist Mono are bundled
under the SIL Open Font License (`src/SpeedMeter.App/Assets/Fonts/OFL.txt`).
The line icons are [Lucide](https://lucide.dev)'s (`src/SpeedMeter.App/Assets/Lucide-LICENSE.txt`).

Questions and bug reports go to the
[issue tracker](https://github.com/naimulnashid/internet-speed-meter-native/issues).
