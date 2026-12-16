# WonderScout

En værktøjskasse til **Football Manager 27**: scouting af de største talenter og de nyeste regens
fra ungdomsindtagene. Det kører ved siden af spillet og **læser kun** spillets hukommelse. Det ændrer
aldrig noget i spillet eller dit savegame.

*English summary at the bottom.*

## Funktioner

- **Spillere:** alle spillere i dit save med søgning (også uden accenter), filtre (nation, alder, PA, værdi,
  position, kun regens, wonderkids, skjulte perler) og sortering.
- **Attributsøgning** som i FM, med skydere for alle attributter og **presets** for 10 roller (alder 15–17).
- **Talent-score** fra 0 til 100, der vægter potentiale, alder, mentalitet, nøgleattributter og fysik. Du kan
  selv justere vægtene.
- **Ungdomsindtag:** hver årgang med de stærkeste lande og de bedste talenter.
- **Spillerprofil** med alle attributter (også de skjulte), præcis CA/PA, kontrakt og klubstyrke.
- **Shortlists:** vælg flere spillere ved at trække over cirklerne, højreklik for at tilføje dem til en liste,
  og **eksportér listen direkte til FM** (Rekruttering → Shortlists → Importér).
- **Notifikationer**, når der dukker en ny wonderkid eller skjult perle op, og automatisk scanning.
- **HTML-rapport** og **CSV-eksport**.
- Billeder fra dine face-, logo- og flagpakker.
- **Automatiske opdateringer** som i Discord, og nye offsets efter FM-patches uden ny version.

## Installation

1. Hent **`FM27HelpToolkit-win-Setup.exe`** under [Releases](../../releases).
2. Kør den. Du behøver ikke administratorrettigheder eller .NET, alt er med.
3. Windows viser måske *"Windows beskyttede din pc"*, fordi programmet ikke er kodesigneret (det koster penge).
   Klik **Flere oplysninger → Kør alligevel**.
4. Start FM27, indlæs dit save, og åbn **WonderScout** fra Start-menuen eller skrivebordet.

Appen opdaterer sig selv. Når en ny version er hentet, kommer der en **Genstart**-knap i menuen.

### Hvilke FM-versioner virker?

Appen kender spillets hukommelse for bestemte versioner (se `config/offsets.json`). Efter en FM-patch prøver den
selv den seneste kendte opsætning og kontrollerer felterne (`Core/Reading/LayoutCheck.cs`). Passer alt, virker den
med det samme. Har patchen flyttet noget, viser den ingen data, indtil nye offsets er hentet fra dette repo.

| FM27-version | Steam build | Status |
|---|---|---|
| November 2026 | 26620374 | ✅ testet |
| November 2026 (patch) | 26797085 | ✅ godkendt automatisk |

## Privatliv og sikkerhed

- Programmet åbner FM27 med **kun læse-rettigheder** (`PROCESS_VM_READ | PROCESS_QUERY_INFORMATION`) og skriver
  aldrig i spillets hukommelse.
- Det eneste, der sendes over nettet, er tjek for opdateringer og nye offsets hos GitHub. Der sendes ingen
  personlige data.
- Alt andet bliver på din pc: indstillinger, shortlists og en lille log i `%APPDATA%` / `%LOCALAPPDATA%`.
- Nogle antivirusprogrammer er skeptiske over for programmer, der læser andre programmers hukommelse. Koden ligger
  her, så du kan selv se, hvad den gør.

Til **single-player**. Brug det ikke til at snyde i online-spil.

## For udviklere

Kræver **.NET 8 SDK** (`winget install Microsoft.DotNet.SDK.8`).

```
dotnet build -c Release
.\src\FM27YouthRadar.App\bin\x64\Release\net8.0-windows\"WonderScout.exe"
```

**Ny udgivelse** (installer og auto-update via [Velopack](https://velopack.io)):

```
dotnet tool install -g vpk                       # første gang
.\build\release.ps1 -Version 0.9.1               # bygger Releases\...-Setup.exe lokalt
$env:GITHUB_TOKEN = "<token>"; .\build\release.ps1 -Version 0.9.1 -Publish   # udgiver på GitHub
```

Hæv versionsnummeret for hver udgivelse. Installerede apps henter den selv.

**Efter en FM-patch:** følg `docs/LOCATING.md`, tilføj en ny profil i `config/offsets.json` og push til `main`.
Appen henter filen ved næste start, så der er ikke brug for en ny version.

### Opbygning

```
config/offsets.json              versionsprofiler: RTTI-klassenavne + felt-offsets
docs/LOCATING.md                 hvordan data blev fundet, og hvordan man gør det igen efter en patch
build/release.ps1                bygger installer og opdateringer (Velopack)
src/FM27YouthRadar.Core/         motoren: proces, hukommelse, signaturer, læsning, analyse, eksport
src/FM27YouthRadar.App/          Windows-appen (WPF, MVVM)
src/FM27YouthRadar.Cli/          konsolværktøj til fejlfinding og kalibrering
```

`Directory.Build.props` giver hvert build en unik fil (Windows Smart App Control husker blokeringer pr. fil-hash).

### Tak

- FM27's shortlist-format (`.fmf`) blev afkodet ud fra spillets egne filer. Projektet
  [fmseasonhub-re](https://github.com/chilliesdev/fmseasonhub-re) gav et godt udgangspunkt for FM26-formatet.
- Installer og opdateringer: [Velopack](https://velopack.io).

## Ansvarsfraskrivelse

Et uofficielt fan-projekt. Ikke tilknyttet, godkendt af eller forbundet med Sports Interactive eller SEGA.
*Football Manager* er et varemærke tilhørende Sports Interactive/SEGA. Brug på eget ansvar.

---

## English summary

**WonderScout** is a free, read-only scouting companion for Football Manager 27 (Windows). It reads the running
game's memory, never writes to it, and finds the best young players and newest regens. It has filters, an FM-style
attribute search with role presets, a talent score, youth intake overviews, shortlists you can export straight into
FM, and wonderkid notifications. Download the `Setup.exe` from Releases. It updates itself and fetches new memory
offsets after FM patches. The UI is in Danish. Not affiliated with Sports Interactive or SEGA.
