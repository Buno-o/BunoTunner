# BunoTunner

Portable (no installation) Windows utility with a Windows XP look: fan control, GPU overclocking (NVIDIA/AMD/Intel), sensors, benchmark, RAM timings, process affinity, uninstaller, storage health (S.M.A.R.T.), internet test and Windows optimizations.

Utilitario portatil (sem instalacao) para Windows, com visual estilo Windows XP: ventoinhas, overclock de GPU, sensores, benchmark, timings de RAM, afinidade de processos, desinstalador, saude de armazenamento (S.M.A.R.T.), teste de internet e otimizacoes do Windows.

## Download

**[Download the latest version / Baixar a versao mais recente (BunoTunner.exe)](https://github.com/Buno-o/BunoTunner/releases/latest/download/BunoTunner.exe)**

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

BunoTunner does not collect, store or send personal data and has no telemetry. It only accesses the network when you ask for it:

- **Check for updates** button: contacts `api.github.com` and downloads the new `BunoTunner.exe` from this repository's Releases.
- **Windows driver updater**: uses the Windows Update service of your own PC.
- **Internet test**: downloads/uploads test data to the speed-test server.
- Donation buttons open PayPal / LivePix in your browser.

## Building from source / Como compilar

1. Put the LibreHardwareMonitor DLLs (0.9.6) in the `libs` folder (see `libs/COLOQUE-AS-DLLS-AQUI.txt`).
2. Run `build.bat` (uses the `csc.exe` that ships with Windows).

Source layout / Organizacao do codigo: `src/` (one folder per area: `Principal`, `Gpu`, `Sensores`, `Ventoinhas`, `Memoria`, `Discos`, `PlacaMae`, `Benchmark`, `Afinidade`, `Desinstalador`, `Internet`, `Otimizacoes`, `Diagnostico`). Images (PNG), shaders, the translation table (`Traducao.txt`) and other files live in `src/Recursos/` and are embedded into the single `BunoTunner.exe` by `build.bat` (list prepared by `tools/recursos.ps1`, which also compresses the LibreHardwareMonitor DLLs). Quick tests: run `testes.cmd` after `build.bat`.

Full details and version history in `LEIA-ME.txt`.

## License

[MIT](LICENSE). Bundled third-party libraries (LibreHardwareMonitor, MPL-2.0) keep their original licenses.

## Third-party components

- [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) (MPL-2.0) for sensors.
- [PawnIO](https://pawnio.eu) driver and the `IntelMCHBAR` module from [PawnIO.Modules](https://github.com/namazso/PawnIO.Modules) (LGPL-2.1-or-later), used read-only to show Intel memory timings.
- Ryzen memory-controller (UMC) register layout cross-checked against [ZenTimings](https://github.com/irusanov/ZenTimings) / [ZenStates-Core](https://github.com/irusanov/ZenStates-Core) (GPL-3.0) by irusanov. Only register addresses and bit positions were used; no code was copied.
