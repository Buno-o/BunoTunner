# BunoTunner

Portable (no installation) Windows utility with a Windows XP look: fan control, GPU overclocking (NVIDIA/AMD/Intel), sensors, benchmark, RAM timings, process affinity, uninstaller, storage health (S.M.A.R.T.), internet test and Windows optimizations.

## Download

**[Download the latest version (BunoTunner.exe)](https://github.com/Buno-o/BunoTunner/releases/latest/download/BunoTunner.exe)**

All versions: [Releases](https://github.com/Buno-o/BunoTunner/releases)

- Single portable `.exe`, Windows 10/11 x64, .NET Framework 4.x (already included in Windows).
- Runs as administrator (needed to read hardware sensors and control fans/clocks).
- The app has an **update check** button (only runs when you click it) that compares your version with the latest release here.

## Code signing policy

Free code signing provided by [SignPath.io](https://signpath.io), certificate by [SignPath Foundation](https://signpath.org).

- Releases are built from the source code in this repository by GitHub Actions (see `.github/workflows/build.yml`) and submitted to SignPath for signing.
- Team roles: author, reviewer and approver: [Buno-o](https://github.com/Buno-o).
- Only binaries built from this repository are signed.

> Status: the signing request to the SignPath Foundation is pending; releases are not signed yet. This notice will be updated once signing is active.

## Privacy policy

BunoTunner does not collect, store or send personal data and has no telemetry. Settings, histories and logs stay on your PC. It has no server of its own; it only contacts the addresses below, and only when you use the function in question. As with any website, the site contacted sees your IP address.

Only when you click:

- **Check for updates**: `api.github.com` and the new `BunoTunner.exe` from this repository's Releases.
- **Update drivers / Check only**: the Windows Update service of your own PC, the Microsoft Update Catalog (`catalog.update.microsoft.com`) and the website of your graphics card and chipset manufacturer (NVIDIA, AMD or Intel). The hardware IDs and the model names are used in the search.
- **Install applications**: Microsoft's winget (which downloads each program from its publisher), `api.github.com` / `github.com` for ArtCraft and MultiSocial and, when winget is missing, `aka.ms` / `github.com` to install it.
- **Install PawnIO**: the official installer from `github.com/namazso/PawnIO.Setup`.
- **GPU voltage (RTX 50)**: `mVolt+.exe` from its author's GitHub, only if you choose to download it.
- **Latest BIOS / LookUp**: the website of your motherboard manufacturer.
- **Internet test**: test data from/to `speed.cloudflare.com`. **Show network information**: `ipinfo.io` and `api64.ipify.org`, to show your public IP.
- Donation buttons, TechPowerUp pages, web searches and official sites open in your browser.

When you open these parts of the program:

- **Install applications** window: icons that are not inside the program and not on your PC yet (Google and DuckDuckGo icon services, or the application's own site). They are saved on your PC.
- **Motherboard** page: on AMD boards whose BIOS does not report the AGESA version, the BIOS list on the manufacturer's website; the brand logo, the first time (Wikidata, Wikipedia or Google's icon service).
- **Diagnostic report**: `api.github.com`, to check that your `BunoTunner.exe` is the published one. The report itself is not sent anywhere: it stays on your PC for you to read, and account and PC names are hidden in it.

## Building from source

1. Put the LibreHardwareMonitor DLLs (0.9.6) in the `libs` folder (see `libs/PUT-THE-DLLS-HERE.txt`).
2. Run `build.bat` (uses the `csc.exe` that ships with Windows).

Source layout: `src/` (one folder per area: `Principal`, `Gpu`, `Sensores`, `Ventoinhas`, `Memoria`, `Discos`, `PlacaMae`, `Benchmark`, `Afinidade`, `Desinstalador`, `Internet`, `Otimizacoes`, `Diagnostico`). Images (PNG), shaders and other files live in `src/Recursos/` and are embedded into the single `BunoTunner.exe` by `build.bat` (list prepared by `tools/recursos.ps1`, which also compresses the LibreHardwareMonitor DLLs). Quick tests: run `testes.cmd` after `build.bat`.

Full details and version history in `README.txt`.

## License

[MIT](LICENSE). Bundled third-party libraries (LibreHardwareMonitor, MPL-2.0) keep their original licenses.

## Third-party components

- [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) (MPL-2.0) for sensors.
- [PawnIO](https://pawnio.eu) driver and the `IntelMCHBAR` module from [PawnIO.Modules](https://github.com/namazso/PawnIO.Modules) (LGPL-2.1-or-later), used read-only to show Intel memory timings.
- Ryzen memory-controller (UMC) register layout cross-checked against [ZenTimings](https://github.com/irusanov/ZenTimings) / [ZenStates-Core](https://github.com/irusanov/ZenStates-Core) (GPL-3.0) by irusanov. Only register addresses and bit positions were used; no code was copied.
