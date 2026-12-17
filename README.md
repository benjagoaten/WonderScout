<p align="center">
  <img src="docs/images/banner.png" alt="WonderScout by Benjagoat" width="100%">
</p>

<p align="center">
  <b>Find the biggest talents in your Football Manager 27 save before everyone else does.</b><br>
  A free scouting companion that runs next to the game and <b>only reads</b> its memory. It never changes anything in the game or your save.
</p>

<p align="center">
  <a href="../../releases/latest"><b>⬇ Download the latest version</b></a>
</p>

---

## Features

- **Players:** every player in your save, with search (accents optional), filters (nation, age, PA, value,
  position, newgens only, wonderkids, hidden gems) and sorting.
- **Talent score** from 0 to 100, weighing potential, how far ahead of his age a player is, mentality,
  key attributes and physical. You can tune the weights yourself.
- **Player profile:** all attributes (hidden ones too), exact CA/PA, contract, value and club strength, plus
  **training advice** (what to work on) and **traits** that would make him more dangerous, or that he should avoid.
- **Attribute search** like in FM, with a slider for every attribute and **presets** for 10 roles (age 15–17).
- **Youth intake:** every year group, with the strongest nations and the best talents.
- **Club:** any club's squads team by team: first team, B/II team, U21, U19 and so on.
- **Shortlists:** tick several players at once, right-click to add them to a list, and
  **export the list straight into FM** (Recruitment → Shortlists → Import).
- **Notifications** when a new wonderkid or hidden gem appears, with automatic scanning.
- **Connects by itself:** the app notices when FM27 starts and scans as soon as your save is loaded.
- **10 languages:** English, Dansk, Español, Português, Deutsch, Français, Italiano, Türkçe, 中文 and Русский,
  switched live. Values in any in-game currency.
- **Themes:** your club's colours by default, or one of the built-in themes.
- **Welcome guide and tour** for new users, and a **Send feedback** button for bugs and ideas.
- **HTML report** and **CSV export**. Faces, logos and flags from your graphics packs.
- **Newgen faces:** works with the [NG_Regens](https://ngregens.org/) face pack. Run it, then press
  **Reload** under Settings → Graphics.
- **Automatic updates**, and new memory offsets after FM patches without a new version.

## Installation

1. Download **`WonderScout-win-Setup.exe`** from [Releases](../../releases/latest).
2. Run it. No administrator rights and no .NET needed: everything is included.
3. Windows may show *"Windows protected your PC"*, because the app isn't code-signed (that costs money).
   Click **More info → Run anyway**.
4. Start FM27, load your save, and open **WonderScout** from the Start menu or your desktop.

The app updates itself. When a new version has been downloaded, a **Restart** button appears in the menu.
Prefer no installer? Use `WonderScout-win-Portable.zip` instead.

### Which FM versions work?

The app knows the game's memory layout for specific versions (see `config/offsets.json`). After an FM patch it
tries the latest known layout itself and checks every field (`Core/Reading/LayoutCheck.cs`). If everything fits,
it works right away. If the patch moved something, it shows no data until new offsets are downloaded from this repo.

| FM27 version | Steam build | Status |
|---|---|---|
| November 2026 | 26620374 | ✅ tested |
| November 2026 (patch) | 26797085 | ✅ approved automatically |
| December 2026 (patch) | 27314995 | ✅ approved automatically |

## Privacy and safety

- The app opens FM27 with **read-only rights** (`PROCESS_VM_READ | PROCESS_QUERY_INFORMATION`) and never writes
  to the game's memory.
- The only things sent over the internet are update checks and new offsets from GitHub, plus a feedback message
  if you choose to send one (with your log file only if you tick the box). No personal data otherwise.
- Everything else stays on your PC: settings, shortlists and a small log in `%APPDATA%` / `%LOCALAPPDATA%`.
  Scans are never saved to disk.
- Some antivirus programs are wary of apps that read other programs' memory. The code is all here, so you can
  see exactly what it does.

For **single-player** only. Don't use it to cheat in online games.

## For developers

Needs the **.NET 8 SDK** (`winget install Microsoft.DotNet.SDK.8`).

```
dotnet build -c Release -p:Platform=x64
.\src\FM27YouthRadar.App\bin\x64\Release\net8.0-windows\WonderScout.exe
```

**New release** (installer and auto-update via [Velopack](https://velopack.io)):

```
dotnet tool install -g vpk                          # first time only
.\build\release.ps1 -Version 1.0.1                  # builds Releases\WonderScout-win-Setup.exe locally
.\build\release.ps1 -Version 1.0.1 -Publish         # publishes on GitHub (token: see build\release.ps1)
```

Raise the version number for every release. Installed apps pick it up by themselves.

**After an FM patch:** follow `docs/LOCATING.md`, add a new profile to `config/offsets.json` and push to `main`.
The app downloads the file at its next start, so no new version is needed.

**Translations:** the texts are written in Danish in the code and translated in `tools/i18n` (see its README).

**Feedback button:** needs `config/feedback.json` with a Discord webhook (see `config/feedback.example.json`).
The file is kept out of git; without it the button is hidden.

### Layout

```
config/offsets.json              version profiles: RTTI class names + field offsets
docs/LOCATING.md                 how the data was found, and how to do it again after a patch
build/release.ps1                builds the installer and updates (Velopack)
tools/i18n/                      translations for the 10 languages
src/FM27YouthRadar.Core/         the engine: process, memory, signatures, reading, analysis, export
src/FM27YouthRadar.App/          the Windows app (WPF, MVVM)
src/FM27YouthRadar.Cli/          console tool for debugging and research
```

`Directory.Build.props` gives every build a unique file (Windows Smart App Control remembers blocks per file hash).

### Thanks

- FM27's shortlist format (`.fmf`) was decoded from the game's own files. The
  [fmseasonhub-re](https://github.com/chilliesdev/fmseasonhub-re) project was a great starting point for the FM26 format.
- Installer and updates: [Velopack](https://velopack.io).

## Disclaimer

An unofficial fan project. Not affiliated with, endorsed by or connected to Sports Interactive or SEGA.
*Football Manager* is a trademark of Sports Interactive/SEGA. Use at your own risk.
