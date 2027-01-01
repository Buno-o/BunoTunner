BUNO'S TUNNER  -  GPU Tweaker (Windows XP look, portable)
=============================================================

WHAT IT IS
  Single-file program (BunoTunner.exe). It works without installing and can also install itself in Program Files.
  Fans (%, RPM and curves), graphics card overclocking and voltage (NVIDIA, AMD and Intel), specifications, sensors
  with alerts, in-game overlay and tray icons, RAM timings and XMP/EXPO profile, benchmark and stability tests, disk health,
  process affinity, uninstaller, driver updates, application installer, internet test and Windows optimizations.

HOW TO BUILD THE .EXE (once, ~2 minutes, no need to install Visual Studio)
  1) Download LibreHardwareMonitorLib 0.9.6 and its dependencies (NuGet package or the .zip in the Releases of
     GitHub: LibreHardwareMonitor/LibreHardwareMonitor).
  2) Copy ALL the .dll files to the "libs" folder (next to build.bat).
  3) Double-click build.bat  ->  it creates BunoTunner.exe (uses the compiler that ships with Windows).
  4) Run BunoTunner.exe (it asks for Administrator permission; it is required).
  The final .exe carries the DLLs inside it: you can copy only that file to a USB drive.

REQUIREMENTS
  Windows 10/11 x64 (.NET Framework 4.x, already included) and the driver of your graphics card.
  PawnIO (signed, open-source driver) to read the CPU and motherboard sensors, control the motherboard fans and read the
  RAM timings: the "Install PawnIO" button at the top installs it.

REAL LIMITS (not a program failure)
  - NVIDIA: clocks, power, temperature limit, clock lock and fans through NVML/NvAPI; "Voltage Boost" on GTX 10 and newer; the
    voltage offsets of the RTX 50 need the mVolt+ program (by b00nz), which is not included.
  - AMD (Overdrive8) and Intel Arc (IGCL): what the driver exposes for the card; the rest appears as "unavailable", with the reason.
  - Laptops: the manufacturer usually locks the power limit and the fans.
  - Motherboard fans: only on boards whose sensor chip the LibreHardwareMonitor library knows.
  - Crossbar/Uncore clock: NVIDIA does not expose it in a public API; it cannot be changed.
  - Use at your own risk; start with small values.

DONATIONS (PayPal / LivePix)
  The two icons in the lower right corner open PayPal and LivePix. To change the links, edit
  PayPalUrl and LivePixUrl in src\Principal\JanelaPrincipal.cs (MainForm class) and run build.bat again.

ABOUT FREEZES
  Sensor reading now runs in the background (disks only every 5 s), so the window no longer freezes.
  Opening the program still takes a few seconds (LibreHardwareMonitor scans the hardware once).

IF THE CORE/MEMORY OC FAILS
  The message in the Overclock tab shows the reason for each attempt (NVML, new NVML and NvAPI).
  Send me that message and I will fix it.

VERSION v1.1.0
  - The version appears in the lower left corner of the side panel (Xp.Version in src\Principal\Tema.cs).
  - New "CPU specifications" page (icon below the GPU one). Needs System.Management (already in build.bat).
  - The memory clock is now typed in real MHz; the program sends twice that to the driver (MemFactor = 2).

VERSION v1.2.0 - REDESIGNED SENSORS
  - Cards at the top with the main values (the temperature turns orange/red when it gets hot).
  - Search by name, filter by device and by type, "hide without reading", "only on graph".
  - Click the headers to sort. Double-click (or the checkbox) turns the sensor on/off on the graph.
  - Right-click: show on graph, set an ALERT (sound + red warning in the app's status bar,
    even with the sensors window closed), copy name/value, reset min/max.
  - Graph: window from 1 to 30 min, pause, legend with the current value, the cursor shows the value of each line.
  - Export: current values (CSV), graph history (CSV) and image (PNG).
  - The program remembers your checked sensors, window and alerts in the BunoTunner.ini file (next to the .exe).

VERSION v1.3.0
  THEMES: "Theme" selector in the upper right corner (next to the GPU choice): Luna (Windows XP) or
         Frutiger Aero (Windows 7). The choice is saved in BunoTunner.ini.
  SPECIFICATIONS: CPU and GPU now show features that are on/off (green/red): Secure Boot, UEFI,
         TPM, virtualization, SLAT, DEP, VBS, memory integrity, Hyper-V, Fast Startup, SMT,
         Resizable BAR, Above 4G Decoding, HAGS, Game Mode, ECC, clock limits and more.
         Note: ReBAR and Above 4G are INFERRED from the BAR1 size (NVML): > 256 MB = on.
  BENCHMARK (new icon): stress for the GPU (OpenCL), CPU (integers), FPU (matrices), RAM and SSD, with
         error checking, live graph and automatic stop by temperature.
         - The GPU test uses the OpenCL.dll that comes with the driver. Each dispatch is kept short to avoid triggering the TDR.
         - The SSD test creates a temporary file (deleted on close) and really writes to it: avoid "Until stopped".
  ICONS: fan and GPU redrawn; new benchmark icon (stopwatch).

VERSION v1.4.0
  SENSORS
   - CPU temperature "stuck at 0": the LibreHardwareMonitor driver could not read the CPU
     (common with Windows "Memory integrity"/Core Isolation or Defender blocking the driver).
     Now impossible readings (0 C / 0 V) are discarded, the program uses the Windows "thermal zone"
     as an alternative and the "CPU specifications" page shows the diagnosis ("CPU sensor reading").
     To get all the sensors: turn off Device security > Core isolation > Memory
     integrity (or use a LibreHardwareMonitor version compatible with your Windows) and restart.
   - Sensors window: "Update every [ms]" field (100 to 10000). It also applies to the background reading.
  FANS: now controls ALL of them (GPU, motherboard and coolers that LibreHardwareMonitor can see), several at once,
     with Automatic/Manual/Curve modes (by a chosen temperature), presets, "Identify" and temperature safety.
  CPU OC (new icon): CPU identification, ALL the voltages (read) with an explanation, multiplier/BCLK (reading),
     a plan for the BIOS, Windows limits (maximum frequency, boost, states), PBO/PPT/TDC/EDC/Curve Optimizer
     (AM4 -30, AM5 -50) applied through RyzenAdj IF you put ryzenadj.exe next to the program (or in tools\).
     The program does NOT write voltages/multiplier/BCLK: that is only safe and reliable in the BIOS.
  RAM (new icon): modules, speed, channels, voltage, bandwidth and a sheet with ALL the timings (values noted by you;
     Windows does not report timings) with calculations of real latency, tRFC, tREFI etc. and profiles.
  AFFINITY (new icon): choose the cores of several processes at once, priority, presets and automatic rules.

VERSION v1.5.0
  - Removed the "CPU OC" menu.
  - SENSORS: now it is a SINGLE window (GPU, CPU, motherboard, memory, disks, fans). Categories on the left
    with counts, search (Ctrl+F; Ctrl+A works in all text fields), filter by type, "How to use" button,
    8 main cards at the top and a clickable warning when the driver does not read the CPU.
  - RAM TIMINGS: the program tries to READ the current timings by itself:
      1) Ryzen AM4 (DDR4): reads the memory controller registers (like ZenTimings), validating the values;
      2) CPU-Z: if cpuz_x64.exe (portable) is next to the program or in the tools\ folder, it is run and the report imported
         (works on Intel, AMD and other platforms);
      3) "Import file" / "Paste text": reports from CPU-Z, HWiNFO and similar programs.
    Values typed by you still take priority over the ones read.
  - FANS: CPU / Pump (AIO) / Case / GPU types, quick selection by type, rename (e.g. "CPU_FAN", "AIO pump",
    "Front case"), pumps never below 60%.
  - Windows 7 THEME (Frutiger Aero) redone: glass with reflections, window buttons attached to the top, lighter colors.
  - COMPATIBILITY: the CPU temperature ignores "distance to TjMax"/limits; ACPI thermal zones as an alternative;
    GPUs without LibreHardwareMonitor/NVML support are listed through WMI; build.bat builds 32 or 64 bits according to Windows;
    LibreHardwareMonitor is configured by reflection (accepts different versions). Requires .NET Framework 4.x (Windows 7 SP1 or newer).

VERSION v1.6.0
  - ICONS in the order of the sample image: CPU, GPU, RAM, Fans, GPU OC, Benchmark | Affinity, Sensors.
  - FANS simplified as in the sample image: list, Identify, All automatic, Automatic/Manual mode (with target RPM),
    Apply and safety. Selecting by type (CPU/pumps/case/GPU) and Rename are now in the right-click menu of the list.
  - RAM / TIMINGS: put the ZenTimings folder (with ZenTimings.exe) next to BunoTunner.exe (or in tools\).
    When the Memory tab opens, the program opens ZenTimings minimized, reads the values from its window and closes it.
    (AMD Ryzen only. If ZenTimings is not in the folder, the memory summary still works normally.)
  - Windows 7 THEME (Frutiger Aero): 8 px glass frame with reflections, glow on the title bar, aqua side panel
    with bubbles, checkboxes with a blue highlight on mouse hover.

VERSION v1.7.0
  - The program ALWAYS opens on the CPU specifications tab.
  - Fixed the CS0649 warning (FanCh.TempSrc).
  - RAM: removed ZenTimings, the timings table, manual editing, import/paste and profiles.
    Now there is only a VERY basic, automatic reading, in the CPU-Z/HWiNFO style: tCAS, tRCD, tRP, tRAS, tRC, tRFC and Command Rate,
    read directly from the CPU memory controller through the low-level driver (the same kind of capture those programs use).
    Today this direct reading works on AMD Ryzen CPUs. On other platforms, if cpuz_x64.exe (portable) is next to
    the program (or in tools\), it is used in the background; otherwise the fields show "-" and the source explains the reason.
    Command Rate and tRFC depend on less documented registers: check them with CPU-Z the first time.
  - AMD and Intel GPUs: the Specifications, Overclock and Fans tabs now have their own backend.
      * AMD Radeon: ADL library (atiadlxx.dll from the driver) - Overdrive8 (RDNA 1/2/3/4): maximum core and memory clock
        (shown as an offset), power limit (%), temperature limit and minimum fan speed.
        GCN/Polaris cards (Overdrive 6): fan. Requires "Manual tuning" enabled in AMD Adrenalin.
      * Intel Arc: IGCL library (ControlLib.dll from the Intel driver) - GPU/VRAM offset, power and temperature limits, fan
        (if the driver exposes it). EXPERIMENTAL: the driver validates the limits and refuses out-of-range values.
      * What the card/driver does not expose appears as "(unavailable)" with the reason.
  - NVIDIA laptops: the OC tab now detects what the card really allows (fixed TDP, unknown offset range...), applies only
    what changed, tries old NVML -> new NVML -> NvAPI (v2 and v1 structures) and shows the exact reason for the error.
  - Icon embedded in the .exe (BunoTunner.ico, the golden sphere). Keep the .ico next to build.bat.
  - 4 NEW THEMES (selector at the top, next to the GPU): Dark Mode (Dark / AMOLED), Neon / Cyberpunk, Steampunk, Retro / Vintage
    (besides Luna and Frutiger Aero). The theme is remembered between sessions.

FIXES v1.7.1
  - Removed the CS0649 warnings (theme fields filled by reflection).
  - Memory tab: texts with accents and a layout that does not overflow with the theme fonts.
  - To test a CPU temperature problem: add the line vendoroc=0 to BunoTunner.ini (it turns off the AMD/Intel OC backends).

=== v1.8.0 ===
- The stress tests now open a render window: GPU (FurMark-style fur), CPU (Cinebench-style block render),
  FPU (wave mesh), RAM (memory map) and SSD (block map). It closes when the test stops.
- PawnIO: at each startup the program checks whether the driver is installed (when the LibreHardwareMonitor in libs uses it).
  If it is missing, it explains why and offers to download/install the official PawnIO_setup.exe.
- Memory timings: SMN reading also through the PawnIO module (AmdFamily17). Native Intel is still not supported; use CPU-Z in the folder (plan B).
- Fonts, window, buttons and proportions are now identical in all themes (only colors/shapes change).
- None of this was compiled/tested in the development environment: if there is a compilation error, send the output.

=== v1.8.1 ===
- PawnIO: the notice now appears whenever the driver is not installed.
- Closing the render window stops the test. On the CPU, the render's own threads (all the selected ones) are the load; GPU/FPU/RAM/SSD still use the test engine, and the window is its control.

=== v1.8.2 ===
- The PawnIO check now runs at the start of the program, before opening the window and loading the sensors.

=== v1.9.0 ===
- PawnIO notice at startup (if not installed): explains why and opens the official download in the browser. It appears at every startup while it is not installed.
  (The detection looks for the "PawnIO" service in the registry or C:\Program Files\PawnIO\PawnIOLib.dll.)
- The render windows of the tests are now the load itself:
  GPU = real OpenGL (heavy shader + ~360 thousand fur lines on a torus; shows FPS). If OpenGL fails, it falls back to the OpenCL test.
  CPU = fractal rendered in blocks by the threads (counts iterations). FPU = wave field calculated in floating point (estimated GFLOPS).
  RAM and SSD: the test engine is still the load; the window shows the map. Closing the window stops any test.
- Themes: Dark with a desert run in soft white (original creature, cacti, clouds, stars, birds); Neon with synthwave sun/grid, LEDs and equalizer;
  Steampunk with more copper, spinning gears and animated gauges. "Retro / Vintage" became "Vintage (Windows 95)". The whites of Dark/Neon/Steampunk were replaced by theme tones.
- Not compiled/tested in the development environment.

=== v1.9.1 ===
- Removed the dino/desert animation of the Dark theme.
- PawnIO detection redone (PawnIOLib.dll file or driver device; it no longer relies only on the registry).
- "Install PawnIO" button in the Fans menu (downloads the official installer and runs it as administrator).

=== v1.9.2 ===
- The warning in the OC menu now uses the theme colors (readable in all of them).
- Timings: tries Ring0, then the LibreHardwareMonitor PawnIO module and finally PawnIOLib.dll directly with the module embedded in the DLL; the RAM page shows the exact reason if it fails.
  Requires a recent LibreHardwareMonitorLib.dll (with PawnIO) in libs and running as administrator.
- LookUp button in the CPU and GPU specifications: opens the TechPowerUp search with the model.

=== v1.10.0 ===
- Titles of the benchmark popups without the "(... style)".
- CPU stress redone: 3D ray tracing (spheres, reflections, shadows, 8 samples/pixel) rendered in blocks starting from the center, all threads; real load (counts rays).
- New "GTA VI (Vice City)" theme with a background animation (sunset, skyline, palm trees, car on the waterfront).
- RAM page: "Diagnostics" button shows/copies the full report of the timings reading.

=== v1.11.0 ===
- Timings: automatically looks for the right register (the position varies) - based on your diagnostics. Diagnostics now lists more registers.
- GTA VI theme redone: vibrant sky, glowing sun, skyline, spinning Ferris wheel, helicopter, speedboat, palm trees and car.
- Benchmark: updated descriptions, remembers the last options, Copy/Save CSV/Clear buttons, stability column, time left, sound at the end, tooltips on the options.

=== v1.11.1 ===
- GTA VI: dark veil over the animation and lighter fonts (readable text).
- CPU: ray tracing now shows the render time, last/best time and points (Mrays/s x 100). Right-click in the window saves the render as PNG. Esc closes the window and stops the test.
- Benchmark: Sequence mode (CPU, FPU, RAM, GPU), "vs prev." column (change against the last test of the same kind), render window title with the live rate.

=== v1.12.0 ===
- AMD OC: ADL now also lists cards without a connected monitor, reads the real structure size of the driver and accepts the adapter by name (Radeon/AMD). If it still fails, the message shows the adapters the driver reported. Blank GPU name fixed (uses the Windows name).
- Faster startup: splash screen with the current step; disks (SMART), network, battery and ACPI zones load in the background (the window no longer waits for them). The BunoTunner_startup.log file (next to the .exe) lists the time of each step - if it is still slow, send that file.
- New "Uninstaller" menu (between Affinity and Sensors): lists the programs, uninstalls with the official uninstaller and looks for what was left (folders, shortcuts, registry, startup, services, scheduled tasks). "Forced removal" for what refuses to uninstall; "Choose folder or .exe" for portable programs. Review the list (medium-certainty items come unchecked), folders go to the Recycle Bin, registry keys are saved in BunoTunner_backup before being deleted, optional restore point. System folders are protected.
- Benchmark redone: one block per test (GPU, CPU, FPU, RAM, SSD) with the options inside it and, on the right, the icon that starts/stops the test; "Run sequence" button and shared safety strip.
- build.bat now references Microsoft.VisualBasic.dll (sending to the Recycle Bin).

=== v1.12.1 ===
- Uninstaller: "Choose folder or .exe" now shows the Folder / Exe / Cancel buttons.
- CPU: much heavier render (1280x800, 32 samples per pixel, ~16x more work per image).
- RAM and SSD now have different animations: RAM = module with chips being written/verified and a stream of hex words; SSD = sector strip with a head, live speed graph and 4K access map.

=== v1.12.2 ===
- Esc closes the Sensors window.
- Benchmark: removed the "Live result" panel (only the status line stays).

=== v1.12.3 ===
- Uninstaller: "End processes" button (ends the processes and stops the services of the program). When removing, the processes are ended first; protected or in-use files/folders: takes ownership + gives Administrators full control + removes read-only and tries again; if still in use, schedules the deletion for the next restart. Denied registry keys use reg.exe as an alternative.

=== v1.12.4 ===
- Reduced frame rate: theme animations from ~15 to 8 frames/s and the benchmark render window from ~30 to 20 frames/s (less CPU usage).

=== v1.13.0 ===
- New "Internet" menu (below RAM): real speedometer (ping, download and upload actually measured, 4 connections, Cloudflare server) with a live number; "Show network information" button (internal/external IP, MAC, gateway, DNS, Wi-Fi, provider, city) only shows it after a personal data warning and confirmation.

=== v1.14.0 ===
- New "Storage health" menu (below RAM): lists the disks (NVMe, SATA, HDD) with health, remaining life, live temperature, power-on hours, errors and S.M.A.R.T. attributes; uses Windows itself (Get-StorageReliabilityCounter) plus the LibreHardwareMonitor sensors.
- Timings: besides the direct method (AMD), uses CPU-Z as a universal alternative (Intel and others): searches several folders, "Locate CPU-Z..." and "Download CPU-Z" buttons. CPU-Z is only run to generate the text report.

=== v1.15.0 ===
- RAM menu: memory latency test (ns) in the AIDA64 style - random pointer chasing from 4 KB to 256 MB, curve graph (L1/L2/L3/RAM) and large RAM latency value.
- New "Windows optimizations" menu (below the Uninstaller): button that runs the temporary files cleanup (based on CacheCleaner.bat) as administrator. Event logs are only cleared if the option is checked.

=== v1.15.1 ===
- Windows optimizations standardized: each tweak is a line (title, description, button and result). Temporary files cleanup simplified (no log option) and new "Disable/Re-enable memory compression" option (Disable-MMAgent -mc).
- Memory latency: removed the AIDA64 reference from the title.

=== v1.16.0 ===
- Windows optimizations: new lines - Windows 10 right-click menu, Disable MPO, DLSS overlay and Windows mitigations (Spectre/Meltdown), each with an undo button and the current state. They are applied directly to the registry (without opening .bat/.reg files).

=== v1.17.0 ===
- Windows optimizations: Core isolation (Memory integrity), Hibernation and Mouse acceleration (Enhance pointer precision), each with enable/disable and the current state.

=== v1.18.0 ===
- Languages: default = Windows language (Portuguese or English); "Language" selector in the bottom bar (Auto / Portuguese / English). Fixed texts of menus, buttons, titles and tooltips translated; dynamic messages and some long texts still appear in Portuguese.
- Theme and Language moved to the bottom bar.
- GitHub Actions (.github/workflows/build.yml): downloads LibreHardwareMonitor 0.9.6 from NuGet, compiles with build.bat and publishes the .exe as an artifact and Release.

=== v1.18.1 ===
- Full English translation: message windows (popups), button tooltips, window titles (e.g. Sensors), right-click menus, lists, combo boxes, graphs and messages that appear during use (status, errors, results). Changing the language takes effect immediately.
- GitHub Actions fixed: it now downloads the right LibreHardwareMonitor DLL, compiles and publishes the .exe in Releases for each version pushed to main.

=== v1.18.2 ===
- Themes without animation: Neon and GTA VI now have pixel art scenery (city with rain and neon sun; beach with palm trees, sun and a convertible). Steampunk got realistic art with copper pipes, analog gauges, valves and gears; the pipes are also part of the menu dividers and group boxes. Window proportions unchanged.

=== v1.18.3 ===
- Neon, GTA VI and Steampunk themes: softer background behind the texts (better reading contrast).
- Steampunk (and the others): the background art keeps its original proportions (no longer stretched/squashed in 4:3 windows); the excess is cropped around the center.

=== v1.18.4 ===
- Translation: the "Choose folder or .exe..." popup (and any simple window) is now translated; an automatic sweep covers new windows.
- GPU benchmark: respects the card chosen at the top. Windows decides on which card OpenGL opens; if it opens on another one, the test switches by itself to OpenCL on the selected card (with a notice). The GPU card in the page shows which graphics card will be used.
- Benchmark menu redesigned: 2-column grid with one card per test (icon, description, duration and options) and a "Controls and safety" card (temperature limit, progress, sequence and messages).

=== v1.19.0 ===
- Application renamed to BunoTunner (BunoTunner.exe, BunoTunner.cs, BunoTunner.ini; backup/log folders too). If there is an old BunosTunner.ini next to the .exe, the settings are copied automatically.
- Clicking X minimizes the program to the system tray and it keeps working (fans, alerts, etc.). Double-click the tray icon to reopen; right-click: Open / Exit and the option to turn this X behavior on or off.

=== v1.20.0 ===
- Windows optimizations: new first item "Update the drivers of all devices". Scans all the devices (WMI), looks for newer drivers on Windows Update, shows the list for confirmation, creates a restore point, downloads, checks the digital signature and SHA-256 hash of all the downloaded files (if any is altered or untrusted, it aborts without installing) and only then installs. There is also "Check only". The log with the SHA-256 values is in BunoTunner_drivers.log next to the .exe.
- Note: it only uses drivers published on Windows Update; drivers that only exist on the manufacturer's website (some of the latest GPU/chipset ones) do not appear there.

=== v1.20.1 ===
- Update drivers: shows the real Windows Update error (code and explanation, e.g. no internet, service disabled), starts the Windows Update service if it is disabled and tries Microsoft directly first and then the PC's default server.

=== v1.20.2 ===
- Update drivers: fixed the "Member not found" error when reading the list of drivers found on Windows Update.

=== v1.20.3 ===
- The X button closes the program; the - (minimize) button sends it to the tray (option that can be turned on/off in the tray icon menu).
- Layout fixed: the "Update drivers"/"Check only" buttons now have their own line; the Sensors graph toolbar (Window, Normalize, Pause, Clear history) fits the width; bottom bar (Theme/Language) reorganized, with shorter theme names so they are not cut.

=== v1.21.0 ===
- Side panel icons: Windows optimizations now uses the Windows XP symbol (4-color flag), Storage health uses an HDD, and Benchmark uses a flame.

=== v1.21.1 ===
- Overclock icon: digital display "2850 MHz +".

=== v1.21.2 ===
- Storage health icon: HDD with a "SMART" strip and a green check.

=== v1.22.0 ===
- The program now opens in front of other windows (before, it could open behind Explorer).
- New button with the Windows 10 logo in the upper right corner (below the X, in all tabs): turns "Start with Windows" on/off. When on, the button is blue and pressed; when off, gray. It uses a scheduled task at logon with administrator privileges (no permission prompt at each boot, also runs on a laptop on battery) and opens minimized in the tray.

=== v1.22.1 ===
- Memory latency: the test now behaves like AIDA64. The order is still random, but each 4 KB page is fully walked before jumping to another, which takes the TLB miss (address translation) out of the measurement (before, it added several ns and the value was well above AIDA64). The test is also pinned to one core so it does not fluctuate.

=== v1.22.2 ===
- Memory latency redone following the AIDA64 documentation: a single core/thread, dependent reads, 4 KB pages, random access with a minimum stride of 128 bytes (avoids the adjacent-line prefetcher) and "block-random" (jumps randomly inside 4 MB blocks, smaller than the TLB window, and then moves to another block of the 256 MB buffer).

=== v1.22.3 ===
- Memory latency: block-random test blocks reduced from 4 MB to 256 KB (64 pages, they fit in the first-level TLB) to get even closer to AIDA64.

=== v1.22.4 ===
- Memory latency: test block adjusted to 2 MB (4 MB gave 69 ns and 256 KB gave 55 ns, against 65 ns from AIDA64 on the test PC).

v1.23.0
- Update button (down arrow), to the left of the "start with Windows" button: it only checks when clicked. If there is a newer version on GitHub, it asks Yes/No; on Yes it downloads, checks the published SHA-256 and replaces the program (offers to restart).
- The "start with Windows" button now lights up correctly after restarting the PC (the state is queried after the window opens, with a retry).

v1.23.1
- Storage health: now reads the real S.M.A.R.T. attributes (reallocated/pending/uncorrectable sectors, failure predicted by the disk, values below the threshold) and shows the full attribute table. Before, it depended only on the Windows "Healthy" status, which almost never flags a bad HDD.
- Antivirus: the exe now has version information (company/product/copyright), the restart after an update no longer uses "cmd /c" and PowerShell no longer uses "-ExecutionPolicy Bypass". Detections such as "Trojan.Win64.MSIL_Heur.A" / "grayware" are heuristic (false positives) because the program runs as administrator, uses a hardware driver and embeds DLLs.

License
- The BunoTunner code is distributed under the MIT license (LICENSE file).
- Embedded third-party libraries keep their original licenses: LibreHardwareMonitor (MPL-2.0) and its dependencies.

v1.24.0
- Overheating sound alert: 1-second beep when any temperature sensor reaches 95 C. It only sounds again if the sensor drops below 95 C and rises again, and at least 1 minute after the last beep.

v1.25.0 (TEST)
- In-game overlay: transparent window on top of the game, with the theme selected in the app. Configure it in Sensors > "In-game overlay...": choose the sensors (double-click or drag), the order (drag in the list) and the position (corners or "Edit on screen": the overlay appears on the desktop and you drag it by the top; drag the lines to reorder; right-click removes).
- FPS by default: shows the game's graphics API (DX9/DX10/DX11/DX12/Vulkan/OpenGL) and the frames per second, measured by Windows event tracing (ETW, like PresentMon). Needs administrator. Pure Vulkan/OpenGL may have no FPS count in this test version.
- Works in borderless fullscreen/windowed games. Exclusive fullscreen may hide the overlay (a limitation of any overlay that does not inject into the game).

v1.26.0 (TEST)
- Overlay always in the dark theme, regardless of the app theme.
- FPS also for Vulkan and OpenGL (DxgKrnl events). Test: if your game does not show FPS, tell me which API it uses.
- FPS recalculated every 500 ms; the other sensors follow the interval of the Sensors menu.
- Hotkey to show/hide the overlay (default Ctrl+Shift+O, configurable in the menu). The hotkey is not blocked: the key keeps working in the other programs.

v1.27.0 (TEST)
- Memory tab: the latency test is now at the top; summary, modules and timings are below, with a scroll bar.
- Full timings on Intel CPUs (Skylake, Kaby, Coffee and Comet Lake, e.g. i7-7700HQ): tCL, tRCD, tRP, tRAS, tRC, tRFC, Command Rate, tRRD, tFAW, tWR, tWTR, tREFI, tRDRD/tRDWR/tWRRD/tWRWR, power, RTL/IOL etc. What cannot be read shows "-".
- The reading uses the official signed "IntelMCHBAR" module of PawnIO (read-only). Needs PawnIO installed and administrator. No vulnerable driver is used.
- Notice: the IntelMCHBAR module (PawnIO.Modules, by Gen Li / namazso) is licensed under LGPL-2.1 or later: https://github.com/namazso/PawnIO.Modules

v1.27.1 (TEST)
- Memory tab: removed the "Locate CPU-Z" and "Download CPU-Z" buttons; timings now in vertical order inside each of the 3 columns.

v1.28.0 (TEST)
- Full timings also on AMD Ryzen CPUs (Zen 2/3/4/5, DDR4 and DDR5): tCL, tRCD, tRCDWR, tRP, tRAS, tRC, tRFC (and tRFC2/4/sb), tRRD, tFAW, tWR, tWTR, tREFI, tRDRD/tWRWR, tRDWR/tWRRD, power, PHY etc. Read through the same path already used for AMD (SMN).
- The Memory tab list changes according to the platform (Intel, Ryzen DDR4, Ryzen DDR5); what cannot be read shows "-".
- The old methods remain: if the new map fails, the program tries the previous detection and, finally, CPU-Z (if it is in the folder).
- Credits: the Ryzen UMC register map was cross-checked with the ZenTimings / ZenStates-Core project (irusanov, GPL-3.0): https://github.com/irusanov/ZenTimings

v1.28.1
- Sensors menu: removed the "How to use" button.

v1.29.0 (TEST)
- Overlay: size from 50% to 200% and opacity from 50% to 100%, both in steps of 5%. The opacity now affects only the background; texts and values are always 100% opaque.

v1.30.0 (TEST)
- Overlay: new lines "Frametime (ms)", "1% low (FPS)" and "Frametime graph" (graph of the last ~150 frames, dotted line at 16.7 ms = 60 FPS).
- Overlay menu: Esc closes the window; color per sensor (Color button, double-click or right-click), rename, move up/down, reset; ready-made templates (FPS only, FPS + frametime, FPS + graph); top/bottom center positions; compact mode (values only); option to also apply the color to the name; configurable limit (or off) for the temperature to turn red.

v1.31.0 (TEST)
- Frametime graph with a FIXED scale (default 33 ms; configurable: 17, 25, 33, 50 or 100 ms). Peaks above the scale leave the graph instead of resizing it.
- Overlay menu: Ctrl+Z undoes and Ctrl+Y (or Ctrl+Shift+Z) redoes any change (items, colors, names, options and position); Undo/Redo, Clear list and Restore defaults buttons; filter by group in the sensor list; right-click adds all the search results; "apply this color to all"; export and import the configuration (.bto file).
- Removed the position buttons (use "Edit on screen") and the ready-made templates.
- The default sensor update interval is now 500 ms (whoever had saved another value keeps it).

v1.32.0 (TEST)
- Overlay: Frametime, 1% low and the frametime graph (and the scale option) completely removed. Only the FPS and the API remain. Items of these types saved in previous versions are ignored.

v1.32.1 (TEST)
- Overlay: the "click-through" mode is now reasserted at each update and the window answers HTTRANSPARENT outside edit mode, so the overlay never intercepts clicks.

v1.32.2
- Reduced patterns that antivirus programs usually find suspicious, without changing any function: PowerShell without -EncodedCommand (base64), more complete assembly metadata and manifest.

v1.33.0 (TEST)
- Overlay: the show/hide hotkey is now a global Windows hotkey (RegisterHotKey): the combination is reserved for BunoTunner and does not reach the other programs. If the combination is already used by another program, the button shows "(in use!)". This also eliminates the continuous keyboard reading (GetAsyncKeyState).

v1.34.0 (TEST)
- Optimize: new item "GPU and chipset drivers straight from the manufacturer". Queries the NVIDIA website (GeForce cards) and the AMD website (Radeon RX cards and Ryzen chipset), compares with the installed driver and, if there is a newer version, asks, downloads the official installer, checks the digital signature (Authenticode) and opens the normal installation for you to finish. For Intel (graphics/chipset) it opens the Intel Driver & Support Assistant. The "Update drivers" button (Windows Update) stays the same.

v1.35.0 (TEST)
- Overlay: new "Layout" option next to the opacity, with 6 styles: Default (background + border), No background or border (text with a thin dark edge to be readable over any image), Border only, Side bar, Neon and Terminal (green on black). It is part of undo/redo and of export/import. When editing on screen the overlay always appears with the default box so it can be dragged.

v1.36.0 (TEST)
- Overlay: Layout now has 25 styles. Besides the 6 previous ones, there is one for each program theme (Luna, Frutiger Aero, Dark/AMOLED, Neon/Cyberpunk, Steampunk, Vintage Win 95 and GTA VI) and 12 new ones (Glass, Pill, Light minimal, Top bar, Bottom bar, Amber, Cyan HUD, Ocean, Forest, Pink, Paper and Dark strip). The overlay layout and the program theme are chosen independently.

v1.36.1 (TEST)
- Overlay: all texts now have a black outline around them, in all layouts (the thickness follows the overlay size).

v1.37.0 (TEST)
- Overlay: the 25 layouts were redone with more details (header with title, lines and alternating stripes, glass shine, corners/rivets, scan lines, colored dots and capsules behind the values), keeping the same names and the choice independent from the program theme.
- Optimize: the manufacturer's GPU/chipset drivers were merged into "Update drivers" (check Windows Update and/or manufacturer website; "Check only" just lists, without downloading). The Windows tweaks are now divided into categories with a title strip (Cleanup and maintenance, Gaming performance, Windows interface, Advanced security).
- Fans: quick speed buttons (0/25/50/75/100 percent), Enter in the % and RPM fields applies, counter of selected ones, double-click/F2 renames, Ctrl+A selects all, "Invert selection", colors in the list (blue = manual, red = safety or stopped) and the screen remembers the last configuration.

v1.37.1 (TEST)
- Fans: removed the numbering (1, 2, 3) from the titles; the fan list is larger, with the buttons at the top, and the menu follows the window size (the list grows, mode/apply stay at the bottom).

v1.38.0 (TEST)
- Storage health: reorganized screen (more compact disk list, details take the rest of the window), new columns and status colors (OK / Attention / Poor) in the S.M.A.R.T. attributes, text filter, "Show alerts only" and buttons to copy or save the disk report as .txt.
- Benchmark / stress: the 5 tests (GPU, CPU, FPU, RAM, SSD) are now wide lines with the duration and options on the side, and the control card moved to the bottom with the current rate, average, peak, temperature, errors and time of the running test always visible.

v1.39.0 (TEST)
- Internet: new look with colored cards (Ping, Jitter, Download, Upload) whose color strip shows the quality, a text rating of the connection and a history of the latest tests (copy/clear).
- Benchmark: checked what each render window shows. GPU (OpenGL), CPU (block ray tracing) and FPU (wave field) were already drawn from the calculation itself. RAM and SSD were decorative animations; now they show the real state: RAM = map of the 64 MB blocks (writing / verifying / ok / error), pattern in use and words read from memory; SSD = map of the test file with the real head position, current phase and 4K regions actually read. The CPU render now restarts in 0.8 s (2 s before) so the load does not drop between images.

v1.39.1 (TEST)
- Install PawnIO button moved from the fans page to the top bar, next to the graphics card choice.
- Overlay: the render window of the Benchmark itself (OpenGL) is now also measured (FPS and API). Before, the overlay ignored any BunoTunner window and showed -- FPS.

v1.39.2 (TEST)
- Overlay: in the Benchmark GPU render the API now appears as OpenGL (before it appeared as DX11, because the process also loads D3D11).

v1.40.0 (TEST)
- Optimizations: new button at the top of the list, Apply all / Undo all, which applies at once the new Privacy and telemetry section (each tweak also has Apply/Undo and shows its state): Microsoft recommendations, telemetry (DiagTrack, WerSvc, Defender, PowerShell 7), Recall (AI), background apps, location, search with Bing/Cortana (restarts Explorer), Microsoft Store recommendations and Brave (Rewards, Leo, VPN, etc.). The advanced security tweaks are not part of Apply all.

v1.40.1 (TEST)
- Internal fix (compiler warning) in the new privacy section; no visual change.

v1.41.0 (TEST)
- Optimizations: Drivers at the top, then Apply all/Undo all, which now runs ALL the tweaks of the page (including Core isolation and the Spectre/Meltdown mitigations, with confirmation). The Security (advanced) section was removed and its two tweaks moved to Gaming performance (each one keeps its own warning when used individually). Section bars of the Luna (XP) theme with a new blue title-bar look.

v1.41.1 (TEST)
- Drivers: the progress text left the page; clicking Check only or Update drivers opens a popup with what is happening.
- Apply all: new description, and the DLSS overlay is not run.
- Spelling: accents fixed in all the (Portuguese) texts of the program.

v1.41.2 (TEST)
- Drivers: fixed the error when closing the progress popup (X) before the end and opening it again; the process continues normally in the background.

v1.42.0 (TEST)
- All the lists of the program: right-click (or Ctrl+C) copies only the selected row (several rows if several are selected).
- Lists with few rows (RAM modules, disks, fans, test history, affinity rules, S.M.A.R.T. attributes) now have the exact height for the number of rows; what was below moves up.
- Overlay: click-through reinforced (the style is reasserted if Windows or the game changes it, and clicking the overlay never activates its window).

v1.42.1 (TEST)
- Storage health: the S.M.A.R.T. attribute list went back to a fixed size (it had 1 row and hid the report). The other lists with automatic height no longer shrink when empty nor get stuck at a small size.

v1.42.3 (TEST)
- Fans: the menu now stacks right below the list (list, tip, mode, apply, message), without empty space; the list has the exact height for the number of fans.
- Drivers: if the user tries to close the progress popup before the end, a safety warning appears (closing does not interrupt the operation; do not turn off the PC).

v1.42.4 (TEST)
- Fans: removed the comment texts around it (tip below the list, counter of selected ones, RPM tip and Enter tip); the explanations moved to the tooltips.

v1.43.0 (TEST)
- GPU benchmark: new render in the golden "furball" style, with a dark polar-web background and a pixelated golden sphere in the center.
- The HUD is now drawn over the render: title and resolution and GPU data (name, OpenGL version, manufacturer) in the upper left corner; large FPS, GPU temperature and temperature history graph in the upper right corner (minimum and maximum); golden title, time, errors and average FPS at the lower left. All values are real.

v1.43.1 (TEST)
- Fixed a compiler warning in the GPU benchmark HUD (v1.43.0 was not published as stable).

v1.43.2 (TEST)
- GPU benchmark: HUD now drawn at the real window resolution (smooth text, no pixelation). Furball with normal blending (no longer blows out to white) and pixelated golden sphere visible in the center.

v1.43.3 (TEST)
- GPU benchmark closer to the sample: opaque pixelated golden sphere in the center (hides the fur behind it), ring of long brown->golden->cream fur around it and a polar-web background drawn by a shader.
- Much heavier test: 250,000 hairs (thicker lines, 2 passes) + background shader with a fixed ALU load (1200 iterations per pixel), the same for all cards so the FPS is comparable. The FPS depends on the window size (as in FurMark).

v1.43.4 (TEST)
- GPU benchmark: new "Fur" field below the duration to choose the number of hairs in the render (50 thousand, 100 thousand, 250 thousand, 500 thousand or 1 million). Default 250 thousand; the choice is remembered. The "Card:" line moved below the description.

v1.44.0 (TEST)
- CPU benchmark: new ray tracing render of a mirrored gold sphere on grass, with a forest and a low sun in the background (procedural scene). The sphere's reflections (sky, trees, grass), the soft sun shadows, the ambient occlusion and the golden light reflected on the grass are calculated by the CPU.
- The blocks are rendered in a clockwise spiral, from the center to the edge.
- Much heavier test: 1024x1024 image with 256 samples per pixel (32 before), grass with several noise octaves and several rays per point.

v1.44.1 (TEST)
- CPU render closer to the reference photo: dense dark forest in the background (treetops with sun spots, trunks in two layers, sky only in the openings), finer and lighter grass, and a darker distant lawn area.

v1.45.0 (TEST)
- Sensors: right-click a sensor > "Unit of measure" to change the unit (temperature C/F/K; data KB/MB/GB/TB; rate B/s, KB/s, MB/s, Mb/s, Gb/s; MHz/GHz; W/mW/kW; V/mV; RPM; etc.). "Unit of measure (all of this type)" applies to all sensors of the same type.
- The conversion is done in a single place (when showing the value): list, graphs (tooltip), bar alerts and overlay use the same unit. The choice is saved and also applies to the Overlay (which also has the same right-click menu).

v1.45.1 (TEST)
- Internet test: large values (e.g. "253.4 Mbps") are no longer cut; the font shrinks by itself to fit the card.
- Single instance: if BunoTunner is already open (or in the tray) and the user opens it again from the Start menu, a second copy does not open; the existing window appears.

v1.45.2 (TEST)
- Optimizations: the "Apply all tweaks (1 click)" block got its own green strip ("All tweaks") and more space, separate from the blue Drivers block, to make it clear that they are different functions.

v1.45.3 (TEST)
- Optimizations: the Drivers strip is now green and the "Apply all tweaks" block got its own blue strip, "Tweaks and DeBloat", both with the description on the right side.

v1.46.0 (TEST)
- Privacy: "Disable telemetry" no longer fails on the Defender item (sample submission): it now writes the Defender policy to the registry (works with Tamper Protection or another antivirus) and only tries Set-MpPreference as a complement.
- FPU benchmark: new golden look - large mesh deformed by the wave field calculated in floating point, over a golden cosmic background (galaxies, stars, rings and g and R tensors), golden HUD. Larger window.

v1.47.0 (TEST)
- RAM menu: new "Clear Memory" block: empties the working set of the processes, the Standby list, the system file cache and the Modified page list (you choose which), shows how much was freed, has a configurable GLOBAL HOTKEY (Ctrl/Shift/Alt + key, works with the program in the tray) and automatic cleaning when the RAM in use goes over a limit.
- RAM menu: new "Timer Resolution" block: shows minimum/maximum/current and lets you request 0.5 ms to 15.625 ms (Start/Stop), with an option to apply it when the program opens.
- Functions implemented directly on the Windows APIs (NtSetSystemInformation, SetSystemFileCacheSize, NtSetTimerResolution), inspired by the Memory Cleaner app.

v1.47.1 (TEST)
- RAM > Clear Memory / Timer Resolution: layout reorganized into sections (What to clean, Hotkey and automatic cleaning), tooltips on each option, timer state on the button line, and the hotkey is now chosen as in the Overlay (click the button and press the combination; Esc cancels, Del removes). All functions were kept.

v1.47.2 (TEST)
- RAM: new layout as in the sample (Hotkey and automatic cleaning above "What to clean"), with dividers between the blocks (Timer / Latency / Summary) and more spacing. Removed the result and state texts: the cleaning result appears for a few seconds on the button itself and the hotkey state in the button text; the timer minimum/maximum/current moved to the tooltip of the resolution box.

v1.48.0 (TEST)
- RAM test render redesigned: at the top, the motherboard art with the memory sticks and glass pipes; energy spheres move inside the pipes (faster the higher the RAM speed) and lightning runs along the pipes and up the sticks. A thin strip at the bottom of the art shows the real state of each 64 MB block. Below, a green theme with a grid and a scroll legend; pattern, pass, blocks and the words read from memory are still real and the same as before. Larger RAM render window (880x700).

v1.48.1 (TEST)
- RAM render: art redone without the blurs where the spheres were drawn (the pipe texture is now preserved); sphere paths redrawn over the pipes and the parts that went up the memory sticks removed; new pipe segments up to the stick connector and at the left ends.

v1.48.2 (TEST)
- Benchmark: new test order (CPU, GPU, RAM, SSD, FPU); the SSD icon is now the same as the S.M.A.R.T. one; "Fur" became "Filaments" in the GPU test (texts, tooltips and translation); control card reorganized: current rate and statistics on the left, progress bar next to the temperature limit, and the sequence and message on the line below.

v1.49.0 (TEST)
- Benchmark: removed the "Run sequence" button. SSD render redesigned: bright progress bar for the phase at the top, speed graph with gradient bars (green, yellow, orange, red) and, on the right, a pixel art HDD with the platter spinning and the needle swinging slightly (more agitated in the random 4K phase). Larger SSD render window (880x700).

v1.49.1 (TEST)
- RAM: removed the latency graph (ns x block size); the list of memory sticks (slots) now takes its place, next to the latency value; the timings moved up, since the list no longer takes its own strip.

v1.49.2 (TEST)
- RAM: Timer resolution and Memory latency are now side by side on the same row, as in the sample (proportions, spacing and borders); timer state ("Active") in the block header, option to apply on startup with the text in two lines, resized boxes and buttons. The memory stick list is right below the Summary.

v1.49.3 (TEST)
- RAM: layout redone exactly as in the sample: Timer resolution and Latency stacked to the right of the Clear memory block; "What to clean" options in one column; hotkey and automatic cleaning repositioned; stick list and Summary right below. The "Clear memory now" button is in the free space below Latency, to the right of the options.

v1.49.4 (TEST)
- RAM: layout redone by measuring each position in the sample (Timer and Latency blocks on the right, without overlapping, automatic cleaning texts in two lines as in the sample, Summary with its own height so borders are not hidden).

v1.49.5 (TEST)
- RAM: removed the "Clear memory now" button (the hotkey and automatic cleaning remain). The latency graph (ns x block size) is back, below the Latency block.
- Clear memory hotkey: the saved hotkey now appears on the button when the program opens (before, it showed "(none)" until it was set again, although it was registered).

v1.49.6 (TEST)
- RAM: the "ns x block size" graph was removed again; the Latency block is as in the sample (large value, "Measure latency" and bar).

v1.49.7 (TEST)
- RAM: Timer resolution and Latency blocks redone with measurements taken pixel by pixel from the sample image (position, size, titles, buttons and bar).

v1.49.8 (TEST)
- RAM: fixed the bug that hid the Timer resolution and Latency blocks (they were behind the Clear memory block); they now appear in front, in the place shown in the sample.

v1.49.9 (TEST)
- OC menu: removed the message about Crossbar / Uncore / Fabric clock.

v1.49.10 (TEST)
- New pixel art icons: CPU (side menu and Benchmark) and FPU (Benchmark).

v1.49.11 (TEST)
- New pixel art icons: Sensors, GPU, RAM, Storage health (SMART), Internet, Fans, Overclock, Benchmark, Affinity, Uninstaller and Optimizations (side menu and wherever they are used).

v1.49.12 (TEST)
- Fans menu: the empty lower part is now transparent (shows the theme background instead of a plain rectangle).

v1.49.13 (TEST)
- Steampunk theme: more contrast in the texts (darker normal text, secondary text, titles, OK and error).

v1.49.14 (TEST)
- Steampunk theme: new steampunk icons (side menu and Benchmark: CPU, FPU, GPU, RAM, SSD/SMART, Internet, Fans, OC, Benchmark, Affinity, Uninstaller, Optimizations, Sensors). The other themes keep the previous icons.

v1.49.15 (TEST)
- Overlay, "Theme: Steampunk" layout redesigned: dark leather panel with a brass frame, header with gears, rivets in the corners, values in dark dials with amber text and light labels (much more readable).

v1.49.16 (TEST)
- Side menu: when the mouse stays over an icon, the tooltip shows the icon at native resolution (from the selected theme) above the description. Icons redone from the original images (default and Steampunk).

v1.49.17 (TEST)
- Neon/Cyberpunk and Dark/AMOLED themes: new cyberpunk icons (side menu, tooltips and Benchmark).

v1.49.18 (TEST)
- GTA VI (Vice City) theme: new themed icons (side menu, tooltips and Benchmark).

v1.49.19 (TEST)
- Update drivers: now checks the graphics driver (Arc, Iris Xe, UHD/HD) and the chipset (Chipset Device Software) directly on the Intel website, compares them with the installed ones and downloads the official installer (checks Intel's digital signature). If the website does not give the direct link, it opens the official download page.

v1.49.20 (TEST)
- Tooltip of the side icons: it never leaves the screen now (it repositions itself to fit, inside the working area of the monitor).
- Icons: removed the white outline (Neon/Dark sensors) and the leftover bars/lines at the edges (default icons and other themes). In Neon/Dark the FPU icon has its original green button again.

v1.49.21 (TEST)
- Neon/Dark: Sensors, Uninstaller and Optimizations icons replaced by the hand-edited versions.

v1.49.22 (TEST)
- Steampunk: icons replaced by the hand-edited versions (no background, whole, not cropped).

v1.49.23 (TEST)
- Update Intel drivers: the Intel website refused (403) the query. It now tries with full browser headers, then with Windows' curl.exe and then with PowerShell; if everything fails, it opens the official page.

v1.49.24 (TEST)
- Update Intel drivers: the installed chipset version is now also identified by the Intel INF drivers (when the "Chipset Device Software" program is not installed).

v1.49.25 (TEST)
- Check/update drivers popup: now always stays on top of all windows (including the app itself); the confirmation questions also appear on top of it.

v1.49.26 (TEST)
- Intel drivers: the installed chipset version now also reads the "SetupChipset" program (Intel Chipset Device Software), even if installed only for the user, and uses the highest version found.

v1.49.27 (TEST)
- Themes with a background image (Neon, Steampunk, GTA VI): fixed the background that got corrupted when scrolling the pages up and down (everything is now repainted after scrolling).

v1.49.28 (TEST)
- Steampunk theme: look redone according to the sample sent (brass plates in the group titles with a double copper pipe, brass buttons and option bars with rivets, brass title bar and side menu, stone wall in the background). Texts and other themes were not changed.

v1.49.29 (TEST)
- Steampunk theme: removed the background art (only the plain color stays) and the lines/dots under the block titles.

v1.49.30 (TEST)
- Steampunk theme: removed the ball/empty plate next to the titles (Timer resolution, Memory latency), the copper line under them and the ball under the apply-automatically checkbox.

v1.49.31 (TEST)
- RAM: layout according to the sample sent: percentage field (95%) moved away and without a cut corner; Timer resolution and Memory latency lower; Start/Stop buttons spaced out; latency bar without a cut corner; pipe divider (Steampunk theme) between the two blocks.

v1.49.32 (TEST)
- GTA VI and Neon/Cyberpunk themes: removed the background image (only the plain color stays) for easier reading.

v1.49.33 (TEST)
- Optimization: new "Ultimate Performance power plan" tweak (powercfg -duplicatescheme + -setactive: creates it and activates it right away; undo goes back to Balanced and removes the created one). It is part of "Apply all" and "Undo all".

v1.49.34 (TEST)
- CPU benchmark: scene redone to look like the photo sent (mirrored golden sphere on a lawn, low sun on the right side, forest with trunks and garden lights in the background, same color palette) and heavier test (384 samples per pixel, 5 reflections per ray, 4 occlusion rays on the lawn).

v1.49.35 (TEST)
- Affinity/Priority: new red "HWBot Minimo" button (from the HWBot-Minimo script): closes all non-essential services and programs (keeps the Windows core, network, Explorer and benchmark programs), in 3 passes, lowers the priority of Explorer and cleans the memory. It only stops them (nothing is disabled): after restarting the PC, everything goes back to normal. Asks for confirmation first.

v1.49.36 (TEST)
- The "HWBot Minimo" button (Affinity/Priority tab) was renamed to "Bloat Cleaner".

v1.49.37 (TEST)
- Overlay: new frametime items calculated by ETW (the same source as the FPS): "Current frametime (ms)", "Average frametime (ms)", "1% low (FPS)" and "0.1% low (FPS)" (10 s window; needs administrator, 64-bit). Add them from the overlay item list.
- Overlay: more visual control - font family, bold values (on/off), black outline (on/off) and global color for names and values (there is a "Default colors" button). Everything is part of export/import, undo/redo and "Restore defaults".

v1.49.38 (TEST)
- Overlay menu: removed the footer tip and the button rows (Color, Rename, Move up, Move down, Reset, Name color, Value color, Default colors). Everything is in the right-click menu of a list item.
- Right-click > "Color...": the program asks "Name color", "Value color" or "All" and opens the color picker. Each item now has independent name and value colors. "Rename...", "Reset color and name" and "Remove" are still in the menu; the order is changed by dragging.
- Right-click > "Graph" (on/off): the item gets, in the overlay itself, a line graph with the recent history of its values (works for sensors, FPS and frametime).

v1.49.39 (TEST)
- Overlay menu: layout redone according to the sample sent. "Enable overlay" became shorter, with the "Show" field (Only in games / DirectX / Always) next to it, without the label; the hotkey moved to the second line ("Hotkey:" label + narrower button); "Restore defaults", "Edit on screen", "Export..." and "Import..." repositioned below the left list; "Red temperature" and "Font" under the right list, with "Bold values", "Black outline" and "Compact" stacked on the side. Removed from the window: Undo, Redo, Clear list, Close and "Also apply the color to the name" (Ctrl+Z/Ctrl+Y and Esc still work).

v1.49.40 (TEST)
- Overlay menu: the "Layout:" label moved to the left so it does not sit on top of the field.

v1.49.41 (TEST)
- Overlay: new "Header title" field (second line of the overlay window) to change the text written on the top bar of any layout/theme that has a bar (READY_, NEON, VAPOR, VICE CITY, BunoTunner...). Each layout keeps its own title (max. 24 characters); clearing the field restores the original text. It is part of export/import, undo/redo and "Restore defaults".
- Amber overlay: the top bar was yellow with black letters (with a black outline, hard to read); now it is dark amber with light amber letters.

v1.49.42 (TEST)
- Frutiger Aero theme (whole program): the windows are translucent (desktop visible behind, 88% opacity) and ask Windows for the glass-type blur. To adjust it, in the configuration file: aero.opacity (50 to 100) and aero.glass (0 turns it off).
- Overlay: new "Value outline" (next to "Header title"): when on, each value sits inside a light rounded box with a dark border; when off, only the value with the letter outline.
- Luna (XP) overlay: blue of the bar and border the same as Windows XP + very small minimize and close buttons in the corner (decorative).
- Vintage (Win 95) overlay: Win95 navy blue (0,0,128) + small minimize and close buttons in the corner (decorative).
- Frutiger Aero overlay: translucent glass background, light bar with a dark title and glow (readable).
- Light minimal overlay: darker bar title, with a light glow, without the black outline.
v1.49.43 (TEST)
- Frutiger Aero theme (program): much lighter transparency (95% instead of 88%) and the Windows blur is off by default (aero.blur=1 turns it on; aero.opacity from 50 to 100 adjusts it).
- Overlay "Value outline": now, when on, it REMOVES the light box behind the values (the one of the Frutiger Aero and Win95 layouts) and leaves only a thick dark outline close to the letters. When off, the layout is as before.

v1.49.44 (TEST)
- Luna (XP) overlay: the top bar now uses exactly the same blue gradient (5 tones) as the title bar of the windows in the program's XP theme, and the border uses the same blue (0,60,220).

v1.49.45 (TEST)
- Luna (XP) overlay: removed the alternating color stripes; the background is plain, in the original XP color.
- Overlay: the "Header title" of all layouts with a bar now comes filled with "GitHub.com/Buno-o" by default; the user can change it at any time (clearing the field goes back to the default).

v1.49.46 (TEST)
- Frutiger Aero overlay: very small minimize and close buttons in the upper right corner of the bar (blue and red glass, Windows 7 style; decorative).

v1.49.47 (TEST)
- New "Realistic (Win 10)" theme: flat, light look (light gray, blue highlight 0,120,215, square corners, Segoe UI font) with new realistic icons in the side menu, tooltips and Benchmark tab (GPU, CPU, fire for the FPU, RAM, HDD, fan, frequency counter, internet, core grid, trash can, Windows logo, sensor monitor and benchmark screen). It also got a "Theme: Realistic (Win 10)" overlay layout at the end of the list.
- Themes renamed and reordered in the selector: Vintage (Win 95), Luna (Win XP), Frutiger Aero (Win 7), Realistic (Win 10), Dark, SteamPunk, CyberPunk, GTA VI. The previously chosen theme is kept.

v1.49.48 (TEST)
- Realistic (Win 10) theme: Benchmark and FPU icons swapped (fire is now Benchmark/Stress; the screen with pi and play is the FPU) and more contrast (darker background, borders, text, buttons, side menu and bars).

v1.49.49 (TEST)
- RAM page: new "XFast RAM..." button next to "Diagnostics" (below the timings). Opens a menu to create a RAM Disk (disk in RAM), ASRock XFast RAM style:
  size, drive, file system (NTFS/exFAT/FAT32), name, allocation type (virtual or physical/AWE).
- Option to send the Chrome, Edge and Firefox caches, INetCache and the user's TEMP folder to the RAM Disk (through an NTFS junction). "Remove" undoes everything.
- When Windows restarts, the disk disappears and the redirections go back to normal (RunOnce + cleanup when the program opens).
- Works with any DDR (2/3/4/5) and AMD or Intel CPU. Uses the free ImDisk Toolkit driver (not included); without it the Create button is disabled.

v1.49.50 (TEST)
- XFast RAM: the RAM Disk driver (ImDisk x64 + AWEAlloc, signed, extracted from the ImDisk Toolkit) is now EMBEDDED in the program; nothing needs to be downloaded. It is installed when creating the disk (or with the "Install driver" button), with confirmation.
- XFast RAM: fixed the creation with "Physical memory (AWE)". The AWE mode requires the "Lock pages in memory" privilege, which the administrator account does not have; the disk is now created as SYSTEM (temporary scheduled task) and the AWEAlloc service is started first.
- Embedded driver: ImDisk (c) Olof Lagerkvist / LTR Data, permissive license (copyright notice kept). 64-bit Windows (x64) only.

v1.49.51 (TEST)
- XFast RAM: fixed the error "ImDisk could not create the disk (code -1)" in Physical memory (AWE) mode. According to the help of imdisk.exe itself, the awe option is only valid for a "file" type disk (without a file, only with -s); the program used the "vm" type. The physical mode now uses "-t file -o awe".

v1.49.52 (TEST)
- XFast RAM: the window no longer freezes when creating the disk (the creation runs in the background, with the message "Creating the RAM Disk... please wait").
- XFast RAM: the external programs (imdisk, format, sc, schtasks) now run with closed input and a real timeout, so nothing waits for a key press. The disk is created and then formatted in a separate step, with its own error message.

v1.49.53 (TEST)
- Benchmark: removed the "Duration" selector from all tests. CPU, FPU, RAM and GPU run for 1 minute and finish by themselves; the SSD finishes when the pass ends.
- SSD benchmark redone in the CrystalDiskMark style: SEQ1M Q8T1, SEQ1M Q1T1, RND4K Q32T1 and RND4K Q1T1, with 1 write pass and 1 read pass each (real request queue, uncached I/O). At the end a window opens with the results of all the tests (MB/s, and IOPS for the 4K ones), with a Copy button.
- SSD benchmark: if the drive has little free space (e.g. 1.5 GB RAM Disk with a 1 GB test), the test size is reduced automatically instead of failing; if the drive refuses uncached I/O, it tries with cache and warns.
- The test animation was not changed.

v1.49.54 (TEST)
- Benchmark: GPU, FPU and RAM now run without a time limit until the user stops/closes them. The CPU runs until the render finishes (1 full pass) and shows the result (time, score, average and peak); the SSD still runs until the 4 tests finish and shows the results.

v1.49.55 (TEST)
- SSD benchmark: more faithful measurement (closer to CrystalDiskMark on very fast disks, such as a RAM Disk). The timer now only starts after the buffers are prepared; each sequential test repeats the pass until it adds up to at least 3 s (the random ones run for 5 s); and the handling of each I/O request became much lighter (it collects several completed requests at once, without system calls).

v1.49.56 (TEST)
- Storage health: the RAM Disk (ImDisk / XFast RAM) now appears in "Your disks" as a virtual disk (type "Virtual RAM", Good health, no S.M.A.R.T.). It did not appear because Windows does not list it as a physical disk.

v1.49.57 (TEST)
- SSD benchmark: new "Passes" selector (1, 2, 3, 5 or 9; default 3, like CrystalDiskMark). The set of 4 tests repeats that number of times and the result of each test is the best value among the passes. Test file size: now from 512 MB to 8 GB.
- SSD benchmark: each test measures at least 5 s and all I/O requests use a single buffer (it fits in the processor cache), which brings the numbers closer to CrystalDiskMark on very fast disks such as the RAM Disk. The read check now uses a fixed header.

v1.49.58 (TEST)
- New "Refresh everything" button (two circular arrows) in the top bar, between PawnIO and the check for updates button. Reads the GPU (specs and overclock), CPU, RAM (timings and modules) and disks (health) again and forces the sensors to be read again, to show changes made in other programs (clock, power limit etc.).

v1.49.59 (TEST)
- Much heavier FPU benchmark: besides the animation calculation, each thread now runs a native floating-point kernel with vector FMA in 12 independent accumulators (Prime95/OCCT AVX style): AVX-512 (512 bits) if the CPU has it, otherwise AVX2+FMA (256 bits), otherwise a scalar loop with 8 chains. Each block is checked bit by bit against the first result (a difference counts as an error). The GFLOPS shown now reflect this load. The animation was not changed.
- Warning: the FPU test now heats the CPU much more; keep the temperature limit on.

v1.49.60 (TEST)
- XFast RAM (Physical memory/AWE): fixed the false error "ImDisk could not create the disk (code -1)" even with the disk created. The script that runs as SYSTEM wrote the exit code with "0>>" together, which cmd reads as an input redirection, so the code never reached the program. The line is now written with the redirection first.

v1.49.61 (TEST)
- Overlay: new "text line" function. In the overlay configuration screen, the "+T" button (or right-click the left list > "Add text line...") asks for a free text and adds a line with it to the overlay. You can reorder it, change its color, edit the text (right-click > Rename...) and remove it like any other item; you can have several lines. In Compact mode the text appears normally.

v1.49.62 (TEST)
- RAM benchmark redone (inspired by TestMem5, own code): removed the "Use (% of free)" field; the test now uses as much free memory as possible (leaving only a reserve for Windows). It runs a battery of 9 tests in cycles: Address XOR pattern, Walking ones, Walking zeros, Pseudo-random, Moving inversions, AB-BA mirror, Block move (Array.Copy), Modulo 20 and Retention (writes, waits 5 s without touching the memory and only then checks). Up to 8 threads.
- RAM test window: the animation was kept and, in the area that was empty (to the right of the memory words), these now appear in real time: current test (n/9) and name, cycle, total verified in GB, errors in the current test and in total, mask of the failing bits (which data lines are wrong) and the last error (block, position, expected and read values).
- Clean temporary files: clicking "Clean" now shows "Empty the recycle bin?" (Yes/No). Yes: deletes the temporary files and empties the recycle bin; No: deletes only the temporary files.
- Refresh everything: now also reads the drive list of the SSD Benchmark again (a new disk appears without restarting the program).

v1.49.63 (TEST)
- Internal fix: removed 2 compiler warnings (unreachable code in the RAM panel and unused field in the overlay). No behavior change.

v1.49.64 (TEST)
- Fixed: after closing the RAM test (X or Esc) the program kept holding the memory. The 64 MB blocks stayed allocated until the .NET garbage collector ran. Now, when the last test thread ends, the references are released, the collector is forced (compacting the large object area) and the memory is given back to Windows.

v1.49.65 (TEST)
- Optimizations: the "Apply all / Undo all" block was replaced by "Install applications": a description and a button that opens a window (it cannot be closed or minimized until the process ends) with 24 applications in alphabetical order, each with a small logo and a checkbox: 7-Zip, ArtCraft Launcher, Audacity, Brave, Chrome, Claude Desktop, Discord, Epic Games, Everything, ExitLag, Firefox, Iriun Webcam, Logitech G HUB, OBS Studio, Ollama, Opera GX, Parsec, Radmin VPN, Spotify, Steam, Stream Deck, VLC, VoiceMeeter Potato and WinRAR. "Install" and "Cancel" buttons in the lower right corner.
- Method: winget (Microsoft's Package Manager), silent and accepting the terms. Before downloading, the program checks whether winget works and whether each chosen application exists in the source; unavailable ones are reported and skipped. If winget does not exist, it downloads Microsoft's official App Installer. ArtCraft Launcher comes straight from GitHub: the .msi of the latest version (x64/ARM64/x86 according to the PC), installed with msiexec. Logos: favicon of each website downloaded when the window opens (without internet a circle with the initial appears).
- New button in Optimizations: "Hidden Windows 11 features (FeatureManagement)": writes 735209102, 1853569164 and 156965516 = 1 (DWORD) to HKLM\SYSTEM\CurrentControlSet\Policies\Microsoft\FeatureManagement\Overrides. It has "Undo" (removes the 3 values) and shows the state.
- Note: "ExitLag" was not confirmed in winget (no stable direct link found); if it does not exist, it appears as unavailable and is skipped.

v1.49.66 (TEST)
- Install applications: logos at a much higher resolution. Each logo is now searched in several sources (Google faviconV2 128 px, the website's apple-touch-icon, Google favicon, DuckDuckGo and favicon.ico), the one with the highest resolution is kept and it is reduced with quality interpolation to 24x24 (before, they were stretched 20x20). If no source has the icon (it may happen with Iriun Webcam), a colored circle with the initial appears.
- "Install applications..." button repositioned: it is no longer cut on the left (the description text does not pass under it).
- The "Applications" strip got its own color (purple), different from the Drivers strip (green) and the others (blue/teal).

v1.49.67 (TEST)
- GPU stress: new "EXTREME" option in the filament combo (below "1 million"). Instead of a single block of filaments, the program finds out how much VRAM is free (NVX/ATI extensions; without them it uses up to 2 GB) and fills up to ~82% of it, in blocks of ~64 MB (2 million filaments each, in VBOs on the card itself, up to tens of billions of vertices in total). Each frame draws several blocks (rotating through all of them, so all the VRAM is touched), each with its own rotation and scale, forming layers of golden fur around the golden sphere. The background shader goes up to 3500 iterations and is split into 16 tiles with glFlush between them, and the number of blocks per frame adjusts itself so each frame takes ~0.4 to 0.9 s: extremely heavy (it goes past the TDP and leaves the FPS very low, on purpose), but with short commands so the driver time limit (TDR) is not exceeded. The golden ball and the theme were kept.
- RAM test: animation redone. The old scene was a ready-made image (hand-drawn pipes and spheres following approximate paths, so some left the pipe). Now the scene is drawn by code: CPU/memory controller on the left, 4 glass channels with bends, 4 standing RAM sticks with blinking chips, and the golden spheres ALWAYS move in the center of the same path as the pipes (they enter the stick and leave the CPU, with golden sleeves on top). The loose lightning was removed. The real test data and the block strip are the same as before.

v1.49.68 (TEST)
- Temporary files cleanup: the recycle bin now shows how many items and MB were deleted (before, it showed 0 because the SHQueryRecycleBin API sometimes returns zero; now the program also counts directly in the $Recycle.Bin folders of each fixed drive and uses the larger value). The recycle bin items and MB are included in the total shown.
- RAM (Ryzen): fixed the DDR4 x DDR5 detection. The program decided by the register value, and on DDR4 with GDM/2T enabled that value looked like "DDR5": the speed appeared as 12908 MT/s and Gear Down Mode was read from the wrong bit (Disabled instead of Enabled), besides showing fields that only exist on DDR5 (tRPpb, tRCpb, tPPD, tMW, tMRR, tSTAB, tECSc...). The generation now comes from the CPU family/model (Zen 4 and later = DDR5; Zen 1/2/3 = DDR4).

v1.49.69 (TEST)
- RAM - voltage: the value shown was the nominal SPD/JEDEC one reported by Windows (e.g. 1.200 V), not the real voltage. The summary now shows the REAL voltage read from the motherboard sensor (DRAM/DIMM/VDDQ) or from the PMIC of DDR5 sticks, updated every second, with the SPD value in parentheses. If the board does not have that sensor, the SPD appears marked as "nominal". The module list column became "Volt (SPD)".
- RAM - layout: the "Clear memory" block no longer sits under the blocks on the right (each block has its own column), "Hotkey:" no longer touches the button, the "Remove" button and the percentage combo are larger, the text "RAM latency (256 MB block)" is no longer cut, "Measure latency" and the progress bar do not overlap, the last "What to clean" option no longer touches the border and the lower blocks have space between them. No information was removed or hidden.
- RAM - module list: grows by itself to show all the sticks (1, 2, 3, 4...) without a scroll bar; the summary and timings move along.
- Sensors - motherboard fans: the "System Fan #x" entries only appeared in % (control) because LibreHardwareMonitor only enables the RPM sensors after the first reading and BunoTunner listed them before that. It now does one reading before listing and, every 10 s, automatically includes sensors that appear later (e.g. a fan that was stopped). It also applies to the fans page.

v1.49.70 (TEST)
- GPU benchmark: new "API:" selector (OpenGL, Vulkan, DirectX 12) in the GPU block. The scene is the same in all three (pixelated golden sphere, filament ball and background with a heavy ALU loop), with the same options from 50 thousand to EXTREME, so the FPS can be compared between the APIs.
- Vulkan and DirectX 12 run in a separate process (BunoTunner.exe itself in "render only" mode), embedded in the test window: if the driver fails, only that process closes and BunoTunner stays open (the test reports the error and switches to OpenCL). Nothing is downloaded: DirectX 12 uses the d3d12.dll and shader compiler of Windows 10/11; Vulkan uses the vulkan-1.dll that comes with the graphics driver (SPIR-V shaders already embedded).
- Vulkan and DirectX 12 open on the card chosen in BunoTunner (by name). In EXTREME, DirectX 12 queries the real VRAM budget of Windows; Vulkan uses the card's memory size. The filaments stay in video memory (copied from an upload buffer).
- In these two APIs the HUD (FPS, temperature, time, load, card and API version) is in a strip below the render. The in-game overlay measures the FPS of the render process and shows the right API.
- The Vulkan render was tested here on a software Vulkan driver (with the validation layers, no errors) and produced the same image as OpenGL. DirectX 12 could not be run here: the structures and the function order were checked against the official headers.

v1.49.71 (TEST)
- Optimizations (security): new item "Disable VBS and the Windows hypervisor (Device Guard / LSA)". Runs "bcdedit /set hypervisorlaunchtype off" and writes 0 to EnableVirtualizationBasedSecurity, RequirePlatformSecurityFeatures, HypervisorEnforcedCodeIntegrity, KernelShadowStacks, CredentialGuard, LsaCfgFlags, RunAsPPL and RunAsPPLBoot. "Windows default" sets the hypervisor back to automatic and removes these values. Asks for confirmation (it reduces security and stops WSL 2, Hyper-V, Docker and the Sandbox). Shows the current state. Restart the PC.

v1.49.72 (TEST)
- CPU and GPU pages: new header in the style of the sample: on the left "Manufacturer" and "Name" in large letters and, below, the main information (CPU: cores/threads, maximum clock, L2 cache, L3 cache, socket and architecture; GPU: VRAM, architecture, CUDA cores, driver, bus, PCIe and default TDP, according to what the card reports); on the right the manufacturer's logo and the LookUp button right below. The full list is still below, with nothing removed.
- Embedded logos (nothing is downloaded): NVIDIA, AMD, Intel, Loongson, Zhaoxin, Hygon, Moore Threads and Lisuan Tech. A brand without a logo appears with its name in a frame.
- Support for more brands: CPU identified by the processor ID and by name (AuthenticAMD, GenuineIntel, HygonGenuine, "Shanghai"/Zhaoxin, CentaurHauls/VIA, Loongson). Hygon (Zen based) now uses the same features as AMD CPUs. GPU identified by the PCI ID (NVIDIA 10DE, AMD 1002, Intel 8086, Moore Threads 1ED5, Zhaoxin 1D17, Loongson 0014) and by name (MTT, Lisuan/7G10...). Cards from brands that LibreHardwareMonitor cannot see (Moore Threads, Lisuan, Zhaoxin, Loongson) now enter the GPU list through Windows WMI even when there is another NVIDIA/AMD/Intel card.

v1.49.73 (TEST)
- GPU: GENERIC Windows reading as a fallback. For each card, if the default reader (NVML on NVIDIA, LibreHardwareMonitor on the others) cannot read a type of sensor, BunoTunner uses the same data as Task Manager: GPU usage (total, 3D, copy, video decode and encode, compute) and VRAM / shared memory in use from the "GPU Engine" and "GPU Adapter Memory" counters; temperature, fan (RPM), power (% of limit) and core and memory clocks from D3DKMT (Windows 10 2004+, when the driver reports them). It works for any brand (Moore Threads, Lisuan, Zhaoxin, Loongson, old cards...). The sensors are in the "Windows - <card>" group and only appear when the default reader does not read them; when the default reading exists, the fallback is not even queried (no extra cost). The temperature, fan and clocks on the main screen also use the fallback. The specifications page shows for which types the fallback is active.
- Overclocking and fan control are still only for NVIDIA, AMD and Intel (Windows has no generic way to do that).

v1.49.74 (TEST)
- New "Matrix" theme: black with phosphorescent green and the 13 menu icons sent (OC, Optimizations, RAM, Sensors, Fans, Affinity, Storage, Benchmark, CPU, Uninstaller, FPU, GPU and Internet) in their places. Contrast checked: main text ~16:1 and descriptions ~9:1 over the background; selected text in almost white green; errors in light red.
- "Realistic" theme: warm acrylic background. The desktop wallpaper behind the window appears blurred and 75% transparent, with 25% of a soft warm tone (peach), and follows the window when it is moved (like Mica in Windows 11). Guaranteed contrast: where the wallpaper is dark, the warm veil gets stronger until the background is light enough for black text (minimum ~12:1). Lists, text boxes, graphs and the side panel still have a solid background. It changes by itself when the wallpaper is changed.
- Why not the "real" Windows blur: with it, the text drawn by the program becomes semi-transparent (dark text disappears), which would make everything unreadable.

v1.49.75 (TEST)
- Benchmark: the SSD test button used an icon drawn by code (the same in all themes). It now uses the SMART/storage icon of each theme (Luna, Steampunk, CyberPunk/Dark, GTA VI, Realistic and Matrix).

v1.49.76 (TEST)
Fixes from the test battery of 2026-11-30 (F01 to F21):
- Language: when switching to English and back to Portuguese, most texts stayed in English. Each text now goes back to the original.
- Language: "Update drivers" and "Clean temporary files" descriptions fully translated (before, they came out half translated).
- Bottom bar: the "Theme:" / "Language:" labels are always aligned to the left of the boxes, without covering the text.
- Memory: when the board has a RAM voltage sensor with an impossible value (e.g. "DIMM" of the MSI Nuvoton NCT6687D reading ~2.2 V on DDR4), the tooltip explains that it was ignored and that the value shown is the nominal one (SPD).
- Sensors: percentages outside 0 to 100% (e.g. D3D Copy -4500293%, D3D 3D 237%) are discarded.
- Sensors: the "CPU fan" card uses the CPU or pump channel that is spinning.
- Vulkan / DirectX 12 benchmark: clicking inside the image and pressing Esc now closes the test.
- OpenGL benchmark: on close, the memory used by the render (hundreds of MB) is given back to Windows.
- Benchmark: the API tooltip says that the FPS is only comparable within the same API.
- Benchmark: "Current rate" uses a smaller font when the number + unit do not fit (before, it cut "GFLOPS").
- Benchmark: the RAM and SSD test descriptions are no longer cut.
- CPU: "Maximum clock" became "Base clock" (Windows reports the base clock, not the turbo).
- Themes: disabled button (e.g. "PawnIO installed" in GTA VI) with a dimmed background and readable text.
- Texts: spelling of "motherboard" fixed in the whole (Portuguese) program; error in the English text about Crossbar/Uncore fixed.
- Disks: "Maximum recorded temperature" no longer appears as 0 C when the disk does not report it.
- Fans and memory list: wider source and manufacturer columns (with a tooltip on mouse hover).
- Optimizations: "Manufacturer website (GPU and chipset)" is no longer cut.
- VBS: "Disable" saves the previous values; the new "Undo" button goes back exactly to them (before, it deleted everything and could turn off LSA protection).
- VBS: if BitLocker is on for the Windows disk, it is suspended only until the next restart before changing bcdedit (avoids asking for the recovery key).
- Installer: without winget (Windows 10 LTSC / Server), it first installs the VCLibs and UI.Xaml dependencies of App Installer.
- More than 64 logical processors: the CPU and FPU benchmarks use all processor groups; the affinity page says that it only applies to group 0.
- Settings: BunoTunner.ini is written to a temporary file and swapped at the end, with a BunoTunner.ini.bak copy (a power failure no longer erases the settings).
- Startup: an error when listing the benchmark drives no longer prevents the program from opening.

v1.49.77 (TEST)
- OC: new "Create shortcut" button on the overclock page. It asks for a name and creates a desktop icon (with its own OC icon) that applies the current values (Core, Memory, TDP and Temp) with one click.
- The shortcut uses a scheduled task "BunoTunner\OC - <name>" with the highest privilege, so the UAC question does not appear. If the task cannot be created, the shortcut opens BunoTunner directly (then Windows asks for permission).
- With BunoTunner closed, the shortcut applies the OC without opening the window and shows a notice in the corner of the screen. With it open, the program itself applies it (the OC page is updated).
- Each shortcut has its own identity: you can pin several to the taskbar and Start (right-click the icon).
- To delete a shortcut: delete the icon and, if you want, the task in Task Scheduler > BunoTunner.

v1.49.78 (TEST)
- Fans: new "Curve" mode (next to Automatic and Fixed). Temperature x % graph with points to drag (double-click adds, right-click removes, 2 to 8 points), sensor choice (CPU, GPU, the higher of the two or any PC temperature), hysteresis, ramp up and ramp down time and 3 ready-made templates (Quiet, Balanced, Performance).
- The red line shows the current temperature and the speed the curve is asking for. Editing the curve with the fans already in "Curve" applies it immediately.
- The safety (100% above the limit temperature) and the pump minimum (60%) still apply in the curve. The curves take effect again when BunoTunner opens and only work while it is open.
- NVIDIA OC: new "V/F curve (undervolt)" mode next to "Fixed offset". Shows the card's voltage x clock curve (dashed default and the new one), with a yellow point to drag: up to that voltage the clock goes up together, above it stays locked. You can also type the voltage and the clock.
- The curve is only applied by the Apply button or by a shortcut: nothing is applied when Windows starts or when the program opens. "Reset all" returns the curve to the default.
- "Create shortcut" detects the mode: in "V/F curve" the shortcut stores the curve's voltage and clock (plus memory, TDP and temperature); in "Fixed offset" it stores the offset as before.
- Shorter warning on the OC page.

v1.49.79 (TEST)
- Fans: when clicking a fan, the "Mode" block now shows its configuration (Automatic, Fixed with its % or its Curve), instead of staying in the mode of the last one applied.
- OC: the "V/F curve (undervolt)" was completely removed. The OC page, the warning and the "Create shortcut" button are again only for the fixed offset, as in v1.49.77.

v1.49.80 (TEST)
Overclock - review of all brands:
- AMD Radeon RX 5000/6000/7000/9000 (Overdrive8): fixed the format used to write the settings (the OC could fail to be applied). It now also uses the "X2" functions of the new drivers, which read the full list of settings.
- AMD Radeon RX 400/500 and Vega (OverdriveN): now have core, memory, power limit and temperature limit OC (before, only the fan).
- Intel Arc: uses the V2 functions of the new drivers (Arc B-series), with the right units reported by the driver. The memory uses the new "memory speed" (the offset one was discontinued by Intel) and takes effect after restarting the PC.
- NVIDIA: reviewed, no changes (NVML with NvAPI as a fallback).
- Chinese GPUs (Moore Threads, Lisuan, Zhaoxin/Glenfly, Loongson) and integrated graphics without OC: clear message that the manufacturer does not offer a public overclocking interface on Windows. Recognizes Glenfly (Arise) GPUs.
Update drivers - all devices:
- Besides Windows Update and the manufacturer's website (GPU/chipset), it now queries the Microsoft Update Catalog by the hardware ID of EACH device of the PC (network, Wi-Fi, Bluetooth, USB, webcam, audio, chipset, GPUs and CPUs of any brand, including Chinese ones). Devices without a driver or with a problem are queried first.
- A driver from the catalog is only installed if: the SHA-1 hash of the file matches the one given by the catalog; the digital signature of the package is valid and from Microsoft; the .inf mentions the device ID; the version is newer than the installed one; and, if the device already has a driver, the driver manufacturer is the same. The installation is done by pnputil (which checks the signature again).
- If Windows Update is down, the search continues in the catalog.

v1.49.81 (TEST)
Update drivers (Microsoft Update Catalog) faster and more complete:
- 6 queries at the same time, reused connection, 15 s timeout with 1 retry.
- One query per chip (e.g. several USB ports of the same controller become a single search).
- 24 h cache: "Check only" and then "Update drivers" on the same day do not repeat the searches.
- No 150-query limit: all the physical devices of the PC are queried.
- Generic drivers that come with Windows (e.g. network card with a 2015 driver) are now replaced by the manufacturer's driver when it is newer (by driver date). It still checks the SHA-1 hash, the Microsoft signature and the device ID in the .inf.
GPUs and CPUs:
- Glenfly logo (Arise GPUs) in the GPU specifications.
- New recognized brands: Jingjia Micro, Innosilicon, Xiangdixian, Matrox, ASPEED, S3 Graphics, VIA, Silicon Motion, Imagination (PowerVR), Qualcomm Adreno and Cirrus Logic GPUs, and virtual machine adapters (VMware, VirtualBox, Hyper-V, Parallels, QEMU). Qualcomm Snapdragon / Microsoft SQ (Windows on ARM), Phytium and HiSilicon Kunpeng CPUs.

v1.49.82 (TEST)
- New logos in the header of the CPU / GPU pages:
  GPU: Matrox, ASPEED, S3 Graphics (Chrome), VIA, Silicon Motion, Cirrus Logic, Imagination / PowerVR, Qualcomm Adreno, Jingjia Micro, Innosilicon, Xiangdixian (besides Glenfly).
  CPU: VIA, Qualcomm Snapdragon, Phytium, HiSilicon / Kunpeng.
- The same brand can have different CPU and GPU logos (Qualcomm: Snapdragon on the CPU, Adreno on the GPU; HiSilicon x Kunpeng; Imagination x PowerVR by the model name).
- For these brands the sensors and information come from the generic Windows reading (GPU usage, VRAM and temperature; CPU temperature from the ACPI thermal zone). Overclock: none of them offers a public interface on Windows, and the app says so on the OC page.

v1.49.83 (TEST)
Windows 11 update through the Microsoft Catalog (inside "Update drivers", no new button):
- "Check only" shows the current Windows (version, build, x64/ARM64 architecture, edition), the latest cumulative update in the catalog for that version (and whether it is already installed) and whether there is a newer version (e.g. 25H2 -> 26H2 through the enablement package KB5121794).
- Uses the normal cumulative update of the month; the optional "Preview" is only reported, not installed.
- Compatibility: Windows 11 only; 24H2/25H2 can go to the new version through a package; old versions (23H2 or earlier) need the full installation; 26H1 does not go to 26H2; LTSC and Server do not receive a new version.
- Prerequisites: the new version is only offered with the latest cumulative update already installed (for 26H2, build .9278 or newer). If the cumulative update is missing, it is installed first; after restarting, run it again for the new version. The "checkpoint" packages required by the cumulative update are downloaded together and DISM installs them in the right order.
- Before downloading: it blocks if there is a pending restart or little space on the Windows disk.
- "Update drivers" asks whether you want to install the Windows update; if Windows Update has not yet offered the package to this PC, it warns: "Windows Update has not released this version for this PC yet. Install anyway?".
- Each file has its SHA-1 hash checked against the catalog's and Microsoft's digital signature checked; it creates a restore point; the downloaded files (they can be several GB) are deleted after the installation.

v1.49.84 (TEST)
Clean temporary files:
- The size now appears in the right unit (B, KB, MB, GB, TB), instead of always in MB.
- Recycle bin: counts only the current user's recycle bin (the only one that is emptied) and the freed value is the difference between before and after emptying. Before, it also added the recycle bins of other accounts of the PC, which are not deleted, and could show more than what was freed.
- Fixed the English translation of the box text (it appeared in Portuguese with the app in English) and of the recycle bin message.

v1.49.85 (TEST)
Update drivers / Windows:
- The Catalog download now shows the progress (%, MB, speed and time left). Before, the cumulative update of several GB showed no message and looked frozen.
- If the internet drops in the middle, it waits for it to come back (up to 3 min) and continues from where it stopped, instead of starting from zero; a connection stalled for 60 s is redone.
- The links of all the Catalog drivers are fetched BEFORE installing the first one: installing a chipset, PCIe or Wi-Fi driver restarts the network for a few seconds and the next ones failed with "The remote name could not be resolved". If it still drops, it waits for the network to come back and tries again.
- Windows restore point: when there is already one from the last 24 h, it shows a clear message (before, the Windows warning came with broken accents).

v1.49.86 (TEST)
Update drivers:
- Catalog drivers that were already downloaded and refused for a reason that does not change (the package does not mention the device ID, it is from another manufacturer, it is not newer, Windows kept the current one or the catalog does not give the link) are stored and do not appear again for the same device. Before, they came back in every check (e.g. ELAN PTP, SMBus/Synaptics, Bluetooth Qualcomm, Thermal subsystem).
- Restore point of the drivers step: when Windows refuses because there is already one from the last 24 h, it now says so (before, it said "created" without having created it).

v1.49.87 (TEST)
Update drivers / Windows:
- The driver confirmation window was hidden behind the progress window (which always stays on top) and could not be clicked. It now opens in front.
- Windows cumulative update: the app relied on the list of installed KBs, which already shows the KB right after DISM, before restarting. Now the Windows build decides: if the package is installed waiting for a restart, it says "RESTART the PC"; if it is not, it shows MISSING and offers to install it.

v1.49.88 (TEST)
Windows update:
- The new version (25H2/26H2) was not found on 24H2: the search depended on words in the catalog title, which does not follow a fixed pattern. It now searches directly for the KBs of the enablement packages (25H2 = KB5054156, 26H2 = KB5121794), with the minimum build of each one as a prerequisite, and chooses the newest version available. If the package is not in the catalog yet, it says that for now it is only available through Windows Update.
- The Windows searches no longer use the 24 h driver cache (a stored empty result hid a recently published KB).

v1.49.89 (TEST)
- Completely removed the Windows update through the Catalog (v1.49.83 to v1.49.88). "Update drivers" is again only about drivers.
- The driver improvements remain: download with resume if the network drops, links fetched before installing, refused drivers do not come back, confirmation in front of the progress window and the correct restore point message.

v1.49.90 (TEST)
Manufacturer website (Intel):
- Intel integrated graphics and chipset gave "the page did not include the version": the Intel website changed its format. The version is now read from several formats ("Latest Version x.y.z <date>", "installs Intel Graphics Driver x.y.z", "utility version x.y.z", the page JSON and the old formats), and links inside JSON (escaped slash) are also found.
- Intel's anti-bot check page is no longer accepted as an answer: in that case it tries curl.exe and Windows PowerShell.

v1.49.91 (TEST)
Overlay - frametime graph:
- The graph now shows one point per FRAME (last ~3 s, up to 360 frames), taken directly from the Windows Present events (ETW, the same method as PresentMon/CapFrameX), instead of one point per overlay update (100-500 ms). Stutters and frame pacing fluctuations appear frame by frame, as in RivaTuner.
- With the frametime graph on and a game in front, the overlay redraws every 50 ms. The other values stay at the normal interval.

v1.49.92 (TEST)
Overlay - continuous frametime line (as in RivaTuner):
- The frametime number still changes at the interval chosen in Sensors, but the LINE now moves all the time: its own timer (~60 times per second) takes the new frames from ETW and redraws only the overlay.
- One point per frame with fixed spacing, the newest frame at the right edge: the line scrolls continuously from right to left (300 frames fit).
- Stable scale from 0 to the top: it rises immediately when a stutter comes and goes down slowly, without jumping at each update. Dotted guide line in the middle, smoothed line.
- The general overlay interval is back to normal (the 50 ms one of v1.49.91 is gone; the line has its own timer).

v1.49.93 (TEST)
Overlay - real-time frametime and integration with RivaTuner (RTSS):
- FIXED: absurd 1% low / 0.1% low (e.g. 1 FPS at 136 FPS) and false peaks in the graph. Windows delivers the events of each CPU core separately and out of order; the app stored them in the order of arrival. It now stores them in the order of each frame's time.
- Windows events (ETW) delivered every 10 ms (before, every 1 s, in batches): the frametime arrives almost instantly.
- Frametime line redrawn at each monitor refresh (60/144/240 Hz, synchronized with the screen) and only the graph strip is redrawn (the rest of the overlay is kept ready).
- RivaTuner Statistics Server: if it is open (just installed and open, nothing to configure in it), FPS, frametime, 1% / 0.1% low and the frametime line come from it, measured inside the game frame by frame. A small "RTSS" mark appears next to "Frametime". When closed, it goes back by itself to the app's own method. The size and look of the overlay do not change.
- Exclusive fullscreen (where the overlay window does not appear): with RTSS open, the same overlay (same order, sensors, names, colors and graphs) is drawn by RTSS inside the game. The overlay hotkey turns it on and off in the same way. The look in this mode follows what RTSS can draw (colored text and graphs).

v1.49.94 (TEST)
- Overlay: without RTSS, the frametime line only filled part of the graph at low FPS (it took only the last 6 s: at 25 FPS that was 150 of the 300 frames, half the width). It now stores up to ~40 s and the graph always shows the last 300 frames, as in RTSS mode.

v1.49.95 (TEST)
Lighter overlay (same look, nothing changed in RTSS mode):
- Draws directly on a fixed surface (32-bit DIB with premultiplied alpha, created once per size) and hands it to the window without creating a bitmap or copying the image at each update (before: new bitmap + GetHbitmap every time, including 60-144x/s for the frametime line).
- The finished overlay is stored and reused; only the frametime line is drawn on top.
- If nothing changed (same texts, colors, graphs, position and size), it does not redraw; it redraws at least every 2 s.

v1.49.96 (TEST)
Process affinity:
- Reads the real core topology from Windows (type of each core, threads and L3 caches).
- New "Shortcuts by core type" box:
  - General: Physical, 2nd thread, 1st half, 2nd half. "Physical" and "2nd thread" now use the real topology (before, they assumed even/odd CPUs, wrong on hybrid Intel).
  - Hybrid Intel: P-cores (1 thread per core), P-cores + HT, E-cores and LP E-cores (Core Ultra laptops: low-power cores outside the main L3).
  - AMD Ryzen X3D: V-Cache (physical) and V-Cache (physical + threads), by the CCD with the larger L3.
  - Buttons that do not apply to the processor are disabled; a line shows what was detected.
- Automatic presets for this processor ("Auto: P-cores", "Auto: V-Cache (physical)"...), which can also be used in the automatic rules. They are neither saved nor deleted; saving with the same name makes it your own preset.
- Tooltip on each CPU of the grid: core number, 1st/2nd thread and type (P/E/LP E/V-Cache).
- Layout reorganized into boxes (Cores, Shortcuts, Apply | Presets, Rules, Benchmark) and the tab now scrolls vertically.

v1.50 (TEST)
Install applications (redesigned):
- New window: search, "Show only not installed", categories on the left (with Checked and Installed), cards with logo, name and description, "Installed" badge and "Install (N)" button. The log is collapsed under "Show details".
- 112 applications in 11 categories (24 before). All the IDs checked in the official winget repository.
- 69 logos embedded in the .exe (they do not depend on the internet). The others: icon of the program itself (if installed) or downloaded once and stored in %LOCALAPPDATA%\BunoTunner\icons.
- Detection of installed apps through the Windows registry and winget.
- FIXED: ExitLag does not exist in winget (the installation failed); it now opens the official download page.
Process affinity (redesigned):
- The page became the process list (with icons and GPU, CPU prio. and GPU prio. columns) and the "Only apps with a window" filter.
- Double-click (or "Configure...") opens the process window with tabs:
  - Cores: cores grouped by type (P / E / LP E / V-Cache), the 2 threads of the same core together, and only the shortcuts valid for the processor.
  - Priorities: CPU, memory (RAM), disk (I/O), efficiency mode (EcoQoS) and dynamic priority boost.
  - GPU: which card the program uses (same option as the Windows Graphics Settings), GPU priority and GPU/VRAM usage of the process.
  - "Apply every time it opens" creates the automatic rule right away.
- Right-click: CPU/GPU priority, apply preset, select all with the same name, create rule, restore, open file location and end process (with confirmation).
- "Presets and rules...": presets store everything (cores, CPU, RAM, disk, GPU, GPU priority, EcoQoS, boost); old presets are still valid. Rules with on/off and "last applied".
- PCs with more than 64 threads (several processor groups): all CPUs appear and are applied through the Windows "CPU Sets".
RAM (redesigned):
- Buttons at the top (Read again, Diagnostics, XFast RAM..., Optimizations...). Summary, modules and timings moved up.
- Clear Memory, Timer resolution and Latency moved to the "Optimizations..." window (same functions), with the new "Clean now" button.
- Line in the summary with the state of the optimizations (automatic Clear Memory, active timer, hotkey).
Others:
- Side bar: fixed the two small lines on the sides of the OC button (it was the separator line passing behind the button; it is now in the gap between Network and Fans).

v1.51 (TEST)
Overclock - new "GPU voltage" submenu (tabs at the top: "Clocks and limits" | "GPU voltage"):
- Mandatory warning the 1st time in each program session ("I have read, understood and accept the risks") and a fixed warning strip in the tab. Use at your own risk: BunoTunner and the mVolt+ author are not responsible for damage.
- NVIDIA (GTX 10 and newer): Voltage Boost (%) through the driver (the same "Core Voltage %" as Afterburner) and the current core voltage.
- AMD (Overdrive8): shows only the voltage controls the driver allows (voltage offset, maximum voltage, V1-V3 points of Vega/RX 5000, offsets per zone), with the range read from the driver.
- Intel Arc: voltage offset through IGCL (same control as Intel Graphics Software), unit and range from the driver.
- RTX 50: hidden voltages through mVolt+ (github.com/b00nz/mVolt), using only its public command line: VMIN / REL / ALT-OP / OV offsets of the NVVDD (core) and MSVDD (fabric/cache) rails, "Edit REL and ALT/OP together", XOC mode, "Read status" and "Open mVolt+...".
  - mVolt+ is not included: BunoTunner offers to download the official mVolt+.exe (shows the size first) to Tools\mVolt+ or to choose one already downloaded.
  - Driver 621.01 or newer: it warns that "Voltage offsets" must be turned on in the mVolt+ BIOS override.
- Confirmation whenever any value goes ABOVE the default; "Reset all" returns Voltage Boost to 0% and the offsets to 0. The voltages are never applied by themselves when Windows or the program opens.
Affinity (presets and rules):
- New automatic preset "Auto: Threads (physical + threads)" (all threads).
- "Apply every time it opens" now creates ONLY the automatic rule: the settings stay inside the rule and no longer appear in the presets (nor in right-click > Apply preset). The "Rule: X" presets of v1.50 are converted automatically.
- Rules: "New rule" removed. "Edit..." now opens the full editor (process, cores, priorities and GPU, "Base" to copy from a preset, "Test now"). "Rule settings" column with the summary. Right-click: edit, turn on/off, apply now, save as preset, remove.
- FIXED: the old "Edit" only changed the name and also moved the rule to the preset selected in the list above.
- Right-click a process with a rule: "Edit rule for X.exe...". Unchecking "Apply every time it opens" removes the rule.
Uninstaller (redesigned + fixes):
- Bar with search, "Show" filter (all, larger than 500 MB, last 30 days, added manually), program icons and sizes in KB/MB/GB.
- Functions in the right-click menu (uninstall, forced removal, only search leftovers, end processes, open folder, open in Regedit, search the web, copy, details); strip with the program data and one main button.
- Leftovers with an icon per type, colored certainty, checked total, right-click (open location, check/uncheck, only high certainty, copy path, remove from list) and the "Options" button (Recycle Bin, .reg copy, restore point - they are saved).
- FIXED: uninstallers that copy themselves to %TEMP% and close immediately (NSIS, Inno...) made the leftover search start with the program still being uninstalled (its folder came checked for deletion). It now waits for these copies too (or "I'm done") and, if the program is still installed, it searches nothing.
- FIXED: "Only search leftovers" on a program still installed checked its own folder and entry; now "still installed" appears and nothing comes checked.
- FIXED: manufacturer/generic folders and keys (e.g. ProgramData\NVIDIA, HKLM\SOFTWARE\Microsoft) could appear in the list when the program name started with the company name; they are now blocked in the search and in the removal.
- FIXED: "C:\Games\Steam" matched services, tasks and startup entries of "C:\Games\SteamVR" (folder comparison without the slash).
- FIXED: "Remove checked" ended the program's processes without warning; it now lists which ones will be ended in the confirmation.
- FIXED: creating the restore point froze the window for up to 2 minutes (it now runs in the background).
Disk health (redesigned):
- Disks as cards (type, capacity, letters, health, life, temperature), summary with boxes (remaining life, temperature, power-on time, written), colored notice, partitions with free space and attribute list with a filter.
- NVMe SSD: reads the health log directly from the disk (media errors, unsafe shutdowns, available spare, critical warning, data written/read, temperature sensors).
- Right-click the disk: refresh (F5), copy/save report, Disk Management, drive properties, optimize drive (TRIM/defragment), check for errors (read-only chkdsk) and copy model/serial number/firmware.
- Right-click the attribute: "What does it mean?", copy row/value/all and "Show alerts only".
- FIXED: capacity in GiB with the name "GB" (1 TB appeared as 931 GB); temperature without the "°"; with 2 disks of the same model the temperature of the first one appeared on the second.

v1.52 (TEST)
Motherboard (new menu in the side bar, between RAM and Disk health; the window is 50 px taller):
- Page in the same style as CPU/GPU: manufacturer, model, revision, serial number, chipset, case type, system (PC/laptop), BIOS (manufacturer, version, date, ROM size, SMBIOS, EC firmware, UEFI, Secure Boot, TPM), socket, processor, memory slots (occupied, maximum memory, installed, ECC, each slot), expansion slots and connectors reported by the BIOS, audio, network, USB/storage controllers and the sensor chip (Super I/O / EC).
- Brand logo downloaded automatically (Wikidata/Wikipedia; if not found, the website icon) and stored in %LOCALAPPDATA%\BunoTunner\logos.
- LookUp: opens the board's official page on the manufacturer's website (MSI and ASRock directly; other brands through the search of the manufacturer's website).
- "BIOS" button (next to LookUp): looks for the newest BIOS for the board on the manufacturer's website (including beta), shows version/date/size next to the installed one and downloads it to Downloads\BunoTunner\BIOS\<model>. ASUS, MSI, ASRock and Gigabyte; if it cannot read the list, it opens the official BIOS page. It only downloads: the update is done by the BIOS itself.
- "Save BIOS (dump)": copies the BIOS stored on the motherboard to a .rom (backup) with AMI's AFU (AMI/Aptio BIOS). AFU is not included: the program opens AMI's page or lets you choose the .exe/.zip already downloaded (zips inside the zip are extracted).
Graphics card:
- "Save BIOS (dump)" next to "Copy all": saves the VBIOS as .rom with NVFlash (NVIDIA) or AMDVBFlash (AMD), chosen/downloaded from the TechPowerUp page. If NVFlash asks for it, it offers to disable the graphics driver for a few seconds and enables it right after. Intel Arc: there is no public tool.
Disk health (S.M.A.R.T. reviewed):
- NVMe SSD: the remaining life now comes from the SSD's own "% used" (the Windows Wear stayed at 0): same percentage as CrystalDiskInfo (e.g. 97%, not 100%).
- SATA SSD: life from the manufacturer's attribute (E7, E9, CA, B1, A9, AD or F8). HDD: "not applicable to HDD" (before, it could show 100%).
- The Windows "Maximum temperature" is the maximum OPERATING temperature: it now appears as "rated up to X °C" (before, "max.").
- Read/write errors: only the UNCORRECTED ones count for the health; the corrected ones (ECC) appear as information.
- "Power cycles" comes from attribute 12 (or the NVMe log); the Windows counter (motor starts/stops) appears only on HDDs, with the right name.
- Full raw attribute value (48 bits) in decimal and hexadecimal; 188 uses only the 1st counter.
- NVMe: time at warning/critical temperature, thermal throttling (TMT1/TMT2: times and seconds), host read/write commands and busy time.
- Hours and temperature from attributes 9 and 194/190 when Windows does not report them.
- Overall health the same as CrystalDiskInfo: attribute below the threshold = Poor; 05/C5/C6 above 0 = Attention; NVMe critical warning/spare = Poor, media errors = Attention; life below 10% = Attention. Temperature and the other attributes are only marked on their own row.
- Temperature alerts by disk type: NVMe 70/80 °C, SATA SSD 60/70 °C, HDD 50/55 °C (box, list and card).
- Windows RAID: the letters of volumes on dynamic disks (mirrored, striped, RAID-5) and Storage Spaces appear on the disks that form the volume.
- Filtered attributes show "(1 of 22)". Attribute names and reasons translated into English.
- FIXED: "Local Disk" appeared as "Location Disk" in English; on the card, "100%" touched the temperature ("100%32 °C").

v1.53 (TEST)
BIOS copy (dump) removed:
- Everything about copying the BIOS is gone: the motherboard "Save BIOS (dump)" button, AMI's AFU, NVFlash, AMDVBFlash and the links/downloads of these tools.
- Graphics card: the button next to "Copy all" became "GPU panel" and opens the control panel of the selected card's manufacturer (NVIDIA Control Panel or NVIDIA App; AMD Software: Adrenalin Edition; Intel Graphics Software, Arc Control or Graphics Command Center). If it is not installed, it just says so (no download link).
Motherboard - latest BIOS and LookUp (addresses checked on the websites):
- Gigabyte: FIXED (before, it never found the list): uses the right page for the model and revision (e.g. Rev. 1.0/1.1) and shows which revision it used; if Windows does not report the board revision, it tells you to check the label before updating.
- ASRock: FIXED on old boards (list in BIOS1/BIOS2; the "Pink Edition" is left out); the official BIOS page opens on the right tab.
- MSI: size in MB (it came in bytes). ASUS: removed the ROG fallback address (the ASUS one already covers ROG boards).
- Dates in English ("Nov 17, 2026") and Gigabyte/ASRock size read from the page.
- BIOS download with a browser identification (some servers refuse programs).
- LookUp: Gigabyte opens the model page and ASUS the official support page of the model (before, it was a search).
- Other brands (Dell, HP, Lenovo, Acer, Samsung, Biostar, Positivo...): notice that BunoTunner does not read their BIOS list; it offers a search ONLY on the official website, warning that the page may not be the download one. Brand without a known official website: nothing is opened (an internet search may lead to third-party BIOS files).

v1.54 (TEST)
Diagnostic report (new):
- Small button below "Sensors" in the side bar (sheet with a green "check"). Opens a window that goes through each BunoTunner function READ-ONLY (it changes nothing on the PC: no OC, fan, voltage, writing or download) and shows [OK] / [FAILED] / [WARN] / [N/SUP] with the time of each step.
- At the end it shows the full report: PC specifications (Windows and build, CPU and microcode, motherboard, chipset, BIOS, AGESA, RAM with modules and timings, GPUs with driver and VBIOS, disks with health/life/temperature/S.M.A.R.T., chipset driver, NVML/NvAPI/ADL/IGCL libraries and PawnIO), the result of each function with the details, the exceptions that happened since the program opened and the startup/loading times.
- "Save to Desktop" (a .txt file with the date and time in the name), "Copy report" and "Close" buttons ("Cancel" while running).
- No serial numbers, UUID, user name, PC name or personal folders in the report.
- The window is 34 px taller to fit the button; on short screens the side bar is a little tighter and the window keeps the old height.
Motherboard:
- New line "AGESA version (AMD)" (right after the BIOS date), read from the firmware tables (SMBIOS/ACPI). In the header, the AGESA appears in place of the BIOS date when it is known.
- If the BIOS does not report the AGESA, it looks for it in the description of the installed BIOS on the manufacturer's website (ASUS, MSI, Gigabyte, ASRock) and shows where it came from; if not found, "not reported by the BIOS".

v1.55 (TEST) - fixes found through the diagnostic report
- MSI motherboard: the BIOS list of the website came empty (the MSI website refused the program's request: error 403). The request now goes like a browser's and, if the website still refuses, with the BunoTunner identification; the same applies to the BIOS download. With the list working, the AGESA appears again through the BIOS description on the website.
- Motherboard: the "Board sensors" section (Super I/O chip / embedded controller) did not appear, because the chip is inside the motherboard in the LibreHardwareMonitor list. The report gave the false warning "no Super I/O chip found" for the same reason.
- Memory slots with the channel when the name repeats (e.g. "DIMM 0 (channel A)" and "DIMM 0 (channel B)").
- Program startup: reading the memory sticks (SPD) moved to the background, together with disks and network (the window no longer waits for it). The LibreHardwareMonitor startup is now marked in parts (motherboard, CPU, GPU, controllers) so the report shows what takes time.
- Windows ACPI temperature: when Windows does not support the query, the program stops trying (before, it repeated it at each reading).
- Optimizations: the status of each item, read before the page opened, was lost; it now appears when the page is opened.
- Affinity: the CPU usage per process is read with a limited query (no "access denied" errors at each update, and it also works for protected processes).
- Diagnostic report: comes entirely in Portuguese even with the program in English; the RAM summary shows the main timings (e.g. CL16-21-21-42 1T GDM on); new "Websites queried" section (only the website name and the result, e.g. "www.msi.com: HTTP 403"); the page time is now that of the 1st opening until the screen is ready.

v1.56 (TEST)
- Empty strip below the pages: since the window became taller, the page area still had the old height; it now goes to the end (pages with scrolling take everything).
- SSD with a Phison controller (e.g. Kingston A400): the remaining life was read inverted (it showed 21% instead of 79%); it now comes from the raw value of attribute 231, as in CrystalDiskInfo.
- Laptop NVIDIA GPU: the false driver power limit (0 to 5001 W) no longer appears nor is allowed in overclocking ("not reported by the driver"); the fan control only appears when the card has its own fan (on a laptop, the laptop itself controls it).
- Integrated Intel (HD/UHD/Iris/Xe): no overclock through IGCL (it only exists on dedicated Intel Arc cards); clear message instead of the error code. Dedicated and shared video memory on separate lines; driver date in day/month/year format.
- Motherboard: a revision with a long manufacturer text (e.g. Samsung) no longer appears as "rev"; the text is in the "Board version (maker's text)" line. Button tooltip without the mention of the dump.
- Diagnostic report: AGESA searched on the website already in the motherboard step (no warning when the website finds it) and shown in the details; "GDM on/off"; no double parentheses; AGESA in the step name only on AMD PCs; integrated Intel without overclock = not supported (not a failure); ControlLib.dll also searched in the DriverStore; Intel chipset driver from the device in use (the Intel package does not appear in Programs); laptop without controllable fans = not supported.

v1.57 (TEST)
- GPU: in the GPU Specifications, live power draw (package) of the selected GPU, updated every second (NVIDIA: whole card, with the % of the power limit; AMD/Intel: LibreHardwareMonitor "Package" sensor).
- Fan of AMD RX 6000 and newer (Overdrive 8): control through the driver's 5-point curve (fixed speed = all 5 points equal, without stopping at idle); "automatic" and "restore defaults" return the driver's curve. The Specifications and the report show whether the driver allows the curve and Zero RPM. (Not tested on a real card.)
- PC with integrated + dedicated GPU: the pages open with the dedicated one selected.
- Without PawnIO: clear message in the RAM timings (asks for PawnIO through the button at the top), in the board sensors and in the fans.
- AGESA: when the installed BIOS is no longer on the manufacturer's website, it uses the closest version by date and says it is an estimate.
- Disks: an old HDD that Windows reports as "Unspecified" now appears as HDD (without "life 100%"); disk name without double spaces.
- Motherboard: revision "Rev 1.xx" without a repeated "Rev". RAM above the JEDEC default shows "JEDEC default 5600, running with XMP/EXPO".
- Report: reads the overclock limits of all GPUs (before, only the selected one); integrated GPU without adjustments = not supported; voltage note only when there is no control; ACPI temperature without a double reading; integrated Intel without double parentheses.

v1.58 (TEST)
- Reorganized code: the single BunoTunner.cs became several files in the src folder (one per part of the program: GPU, Sensors, Fans, Benchmark, Memory, Disks...). The program is still a single portable .exe; build.bat compiles the whole src folder.
- Images and data (theme icons, brand logos, XFastRam/SSD images, Vulkan shader) moved from the code to src\Recursos and are embedded in the .exe. The .exe got smaller and there is no longer a risk of exceeding the compiler's text limit (it was at 95%, now ~3%).
- Fixes for Windows resource leaks in long use: window icon created only once; window outline released at each resize; text drawing objects and process lists (Bloat Cleaner, Explorer restart, program restart) released after use.
- Functions that were copied in two parts of the program are now in a single place (src\Principal\Util.cs); variables and fields that were never used were removed (no compiler warning).

v1.59 (TEST)
- Security: the tasks that run as administrator without asking (start with Windows and OC shortcuts) now use a copy of the program in C:\Program Files\BunoTunner, which only administrators can change. Before, they pointed to the portable .exe (e.g. Downloads), which any program could replace. The copy uses the settings from the folder of your .exe, and the old tasks are switched to it automatically.
- Security: XFast RAM scripts, task XMLs and downloaded installers are in C:\Program Files\BunoTunner\dados (before, %TEMP%/%ProgramData%). ArtCraft is only installed if the digital signature or the SHA-256 published on GitHub matches. The updater only updates if GitHub provides the SHA-256.
- Smaller .exe (~12 MB -> ~6 MB): images became real PNG files in src\Recursos (theme icons at 128 px, identical on screen), embedded DLLs compressed and the translation table moved out of the code (a text file in src\Recursos). The images are only read when the theme needs them (less memory).
- English mode: ~170 texts that appeared in Portuguese were translated (driver updater, Optimizations, RAM, XFast RAM...). The pattern of the RAM test is called "Pattern".
- Report: HAGS read from the driver itself (before, "Unavailable" on Windows 11 with HAGS on); repeated errors in different files become 1 line; disks in order; "USB controllers" with (2x) on repeated names; new step "Embedded files and protected copy"; time of each part of the disk reading.
- Disks: the S.M.A.R.T. reading runs at the same time as the disk list (before, one after the other).
- Fixes: clipping region released in the Realistic theme; app icons released; error response closed in downloads; Gigabyte BIOS F2 no longer matches F20; AGESA name with a space ("V2 PI"); settings written ~0.6 s after the last change (before, each movement of the fan slider rewrote the file); tray icon of the OC shortcut built from the PNG if Windows refuses the .ico.
- Sensors: F1 (or right-click > How to use) opens the help. Overlay: Ctrl+Up/Down changes the order of the selected item.
- Code: unused functions removed; single helpers for internet, processes and WMI (they release everything at the end); quick tests in testes.cmd; GitHub build with Node 24 and DLL cache.

v1.60 (TEST)
- Installation in C:\Program Files\BunoTunner: the first time the .exe runs from another place (e.g. Downloads), it asks whether it can install itself. If yes, it copies the .exe there, takes the settings and opens the installed one; the downloaded .exe is deleted. If no, it stays portable (the question does not come back).
- Settings, .bak, logs and backups are in C:\Program Files\BunoTunner\Dados. On the first start of the installed copy, the newest BunoTunner.ini (from Downloads or from the program folder) goes to Dados; the other copies go to a subfolder of Dados. Downloaded BIOS files stay in Downloads\BunoTunner\BIOS; reports on the Desktop.
- Start with Windows and OC shortcuts only with the program installed (they run as administrator without asking). The separate "protected copy" of v1.59 is gone.
- Report: short names in quotes appear again in the errors (e.g. the DLL); the "Embedded files and installation" step shows whether it is installed and where each task points to; notice when the report is generated a few seconds after opening.
- Overlay: export/import configuration (.bto) opens in the Dados folder.

v1.61 (TEST)
- Overlay: BunoTunner .bto files left in Downloads go to C:\Program Files\BunoTunner\Dados automatically, including when the update is done with the Update button. It searches the folder of the old .exe and, only once, Downloads, Desktop and Documents (without entering subfolders). It only moves BunoTunner .bto files (by the 1st line of the file); a repeated name becomes "name (2).bto", nothing is overwritten; a copy identical to the one already in Dados is just deleted. After that, a .bto saved on purpose in those folders stays where it was saved.
- The folder the program came from is noted in BunoTunner.ini (inst.origem), so the next versions can find it.
- Overlay: export suggests the name BunoTunner-overlay.bto again, and the export/import windows have a title again (v1.60 error).
- Start with Windows: if the old task points to a BunoTunner.exe outside Program Files, the automatic fix tries again in another way when Windows refuses it (directly through the Task Scheduler; the start-with-Windows one is recreated from scratch). The button appears off when the task points to an .exe that no longer exists, and updates by itself when the fix finishes.
- Report: waits for the task check to finish (up to 15 s) and shows the result; says when the .exe of a task does not exist; shows the error of the last fix attempt even in a report generated early; no longer lists normal exceptions of the task check when there are no OC shortcuts.
- Report (GPU): title "--- Features (on / off) ---" without ":"; an Intel GPU no longer mentions AMD Adrenalin in Resizable BAR.

v1.62 (TEST)
- BIOS on the manufacturer's website: when the website does not respond (timeout / no connection), BunoTunner tries once more. If both attempts fail, the "Latest BIOS" button says so and offers to open the official page to download it manually; the report shows WARNING "the website did not respond (2 attempts)" with the page address, instead of FAILED "empty list" (and the AGESA line says the website did not respond).
- Report: the several chained exceptions of a single connection failure become one line ("connection failed", with the last message); "AcpiTemp: Not supported" (normal on desktops) no longer appears.
- Report: an NVMe disk shows "S.M.A.R.T.: from the NVMe log" instead of "0 attributes".
- Report: with the program open for 30 s or more, it lists the names of the sensors that still have no value (to decide whether to hide them from the screen).

v1.63 (TEST)
- Application installer (Hardware and tests): MFG SUPER MOTION (frame generation in any game). It is not in winget and its license (PolyForm Strict) does not allow redistribution: BunoTunner only opens the releases page on the official GitHub (NODIX-TECH/MFG-SUPER-MOTION) so you can download and install it there.

v1.64 (TEST)
- GPU > Specifications: the GPU power draw (package) is now inside the list, in the "--- Live ---" section ("Package power" line), as on the CPU page; the separate text below the list is gone.
- Motherboard: at the top of the page, the AGESA shows only the version (e.g. 1.2.0.Ca). The list and the report still have the full name.
- RAM test: a block that had an error stays red until the test stops (before, it turned green again in the next pass); when stopping in the middle, the half-done block no longer appears as "verified, no error".
- Report, Sensors: the Windows fallback sensors that are off (the default reader already reads these types) no longer count as "no value"; what the card does not report (e.g. power draw of a laptop GPU) appears separately, per card, as normal; and it lists temperature/core clock readings that stayed the same for 60 s or more.
- Report, new checks (read-only): result of the last run of each task (start with Windows and OC shortcuts) and whether the OC shortcut/icon exists; whether the BunoTunner.exe in use is the official one of its version (SHA-256 the same as published on GitHub); whether BunoTunner.ini and .bak open and the Dados folder can be written; fan curves/modes and alerts pointing to a fan/sensor that no longer exists; overlay (RivaTuner connected, FPS reading, hotkey accepted by Windows, .bto files); benchmark APIs (DirectX 12, Vulkan and OpenGL).

v1.65 (TEST)
- Overlay: 18 new layouts, with more colors and backgrounds: Sunset, Northern lights, Galaxy, Carbon fiber, Synthwave (grid), Lava, Ice (light), Gold and black, Camouflage, Matrix, Sea waves, Coffee, Lavender (light), Mint (light), Daytime sky (light), Wine, Lime green (neon) and RGB gamer. New backgrounds: 3-color and diagonal gradients, grid, dots, stripes, carbon fiber, corner glow, stars, waves and rainbow border/bar. The old layouts are the same and in the same position (the chosen layout and the saved .bto files do not change).
- Overlay: the show/hide hotkey appears with the real key (e.g. "[" instead of "OemOpenBrackets").
- Startup: when the splash screen closes, the Windows notices (theme, screen, power) that stayed attached to it are released; this avoids the "the destination thread no longer exists" exception that appeared in the report.

v1.66 (TEST)
- Benchmark: the GPU and FPU tests now have a "Duration" (5, 10, 15 or 30 min, 1 hour or Endless; default 10 min) and the RAM test has "Passes" (1 to 4 or Endless; 1 pass = the whole battery of 9 tests), with "≈ N min each" below (estimated from the memory size and corrected with the real time after the 1st pass). Each test keeps your choice.
- Benchmark, during the test: the bar moves by time/passes, "Time: 03:12 / 10:00 (left: 06:48)", "Errors: 0 in the calculation | 0 from Windows (WHEA)" and the line below says when the test ends.
- Benchmark: "Test result" window at the end of any test: green strip "Stable: no errors found", red "Unstable: errors found" (with "What this means" and what to do), gray "Incomplete test" (stopped before the end; it never says "Stable") or orange "Stopped by temperature". Summary with duration, average/peak, variation, maximum temperature and the safety limit, calculation errors (with the time of the 1st one) and Windows hardware errors; "Copy" button. With "Endless", stopping is the normal end (green or red). It replaces the CPU and SSD result windows; the SSD table (CrystalDiskMark style) is still in the "SSD table..." button.
- Benchmark: Windows hardware errors (WHEA: CPU/cache, PCIe, ECC memory) are counted only during the tests. If the PC restarts or shuts down on its own in the middle of a test, opening the Benchmark again shows "The last test (...) did not finish: the PC restarted/shut down on its own at HH:mm on <date>". None of this runs outside the tests, and the diagnostic report still does not read the Windows logs.
- Sensors: "Tray icons..." button (right after "Uncheck all"). Each chosen sensor becomes an icon with its number in the Windows tray (updates every 1.5 s): number color, background (or transparent), 2 limits with a color (e.g. yellow above 75, red above 85), font and bold. Hovering shows the name, the value and the minimum/maximum; double-click opens BunoTunner; right-click has the same menu as the normal icon. The normal icon can be hidden while there are sensor icons. On Windows 11, a new icon goes behind the "^" arrow: drag it to the taskbar.
- Fix: OC shortcuts and "bring to front" (opening the program again) stopped working if they were used in the first seconds of startup.
- Fix: a strange Windows (WMI) value in the CPU list could close the program at startup.
- Security: the PawnIO installer is downloaded to the protected folder and only runs with a valid digital signature or the same SHA-256 as published on GitHub (before, it went to the temporary folder and ran without a check).
- Security: the driver DLLs (AMD, Intel, NVIDIA, DirectX, Vulkan, OpenCL) are always loaded from System32, never from the .exe folder.
- Two or more NVIDIA cards: overclock and voltage through NvAPI go to the right card (matched by the PCI bus). Two cards with the same name: each one reads its own Windows sensors. The Benchmark no longer confuses similar models (RTX 4070 x 4070 Ti, RX 6600 x 6600 XT, 4080 x 4080 SUPER).
- Sensors: the window shows the sensors that appear after opening (disks, RAM, network, RPM) without having to close and open it again; when closing the program, NVML is not shut down in the middle of a reading.
- Internal commands (PowerShell, schtasks, pnputil...) now respect the timeout: before, a stuck command left the action in "Please wait" forever.
- Start with Windows: warns when the UAC was approved with the password of another administrator account (the task belongs to that account and does not open in yours).
- XFast RAM: error messages with the right accents. Driver updater: a disabled Windows Update is recognized in any Windows language.
- Uninstaller: folders with a very long path (more than 260 characters) are deleted; if anything is left, the screen says how much.
- RAM test: when stopping in the middle, "Verified" no longer adds the block that was not checked.
- Overlay text and Affinity preset name with "~|~" are no longer cut when reopening (the "~" is removed).
- Settings: a truncated BunoTunner.ini (power failure) uses the .bak; values with a line break are stored whole. A fan curve edited in the .ini stays between 0 and 100%. Reading of website JSON with a depth limit.
- Report: real screen scale (before, always 100%), repeated internal notices appear only once, and it says how many exception types were left out of the limit.
- English mode: several sentences built from parts that appeared half in Portuguese were translated.

v1.67 (TEST)
- Overlay: the layout (overlay theme) always went back to "Dark strip" when closing and opening the program (turning the PC off/on, starting with Windows, updating) and when importing a .bto, for any layout after it in the list (the 18 new ones of v1.65 and "Theme: Realistic (Win 10)"). Fixed. NOTE: whoever already lost the layout needs to choose the overlay layout once more, because the previous version already wrote "Dark strip" to BunoTunner.ini; after that it stays saved.
- Tray icons: window redone, larger (1000 x 704) and resizable (drag the borders or the handle in the lower right corner). The sensor list is now the same as in the Sensors window: categories with counts (GPU, CPU, Motherboard, RAM, Disks, Fans, Network), "Type" (starts at Temperature), search (accent-insensitive, the "X" button clears it), "Hide without reading", "Only the ones I use", Sensor | Value | Type columns with the live value and groups per device. To add: tick the box, double-click, or select several (Ctrl/Shift) and click "Add selected"; unticking the box removes the icon. A sensor already in the tray is shown in green. The sensors that appear after opening (disks, RAM, network, ~3 to 4 s later) enter the list with the window open.
- Tray icons: the list of chosen icons shows the thumbnail and the current value (updated every 1.5 s) and there is a "How it looks in each range" preview (normal, above limit 1, above limit 2). The appearance part (colors, limits, font, bold, preview) and the options at the bottom are the same.
- Tray icons: the font list shows only the fonts installed on the PC ("Arial Narrow" does not come with Windows: the icon was shown in Tahoma and the report recorded an error at each drawing). An icon saved with a font that does not exist switches to Tahoma.
- Tray icons: a saved sensor that no longer exists (or has not appeared yet) shows the sensor name with "(not found)", instead of the internal code.
- Sensor alerts: the alert of a sensor that had not appeared yet (disks, RAM and network arrive a few seconds after opening) or of a disconnected device was deleted when changing any other alert. It is now kept.
- Report: the Sensors section says how many sensor icons there are in the tray, whether they are on, how many sensors were found or not and the font used (it only reads, changes nothing).

v1.68 (TEST)
- Tray icons: each icon keeps its configuration again. Before, when opening the window again and clicking OK (even without changing anything), the colors, background, font and bold of the icons already configured went back to the default. Now the checkbox in the list only counts when you click it, and an icon removed and ticked again in the same window comes back with the configuration it had.
- Tray icons: the color change by limit is gone ("Limit 1/2: above" and "How it looks in each range"). The number always stays in the chosen color, with the chosen background (or transparent). The list of chosen icons is larger. The icons already saved keep working.
- Benchmark: the bottom card became "Controls and safety" and has only "Stop if above [95] °C". The progress bar, current rate, average, peak, temperature, errors, time and the message line are gone: at the end of the test the "Test result" window shows everything, and the GPU/CPU render window shows the numbers while it runs. The notices you need to see (previous test still finishing, no drive for the SSD, graphics API unavailable or a different card with the test switching to OpenCL, failure to save) now open in a window. The calculations continue behind the scenes (for the result, the temperature limit and the end by time/passes).
- Sensors (MSI boards with the Nuvoton NCT6687D chip that LibreHardwareMonitor 0.9.6 does not recognize, such as the MPG B550 GAMING PLUS (MS-7C56)): the voltages and two temperatures appeared with swapped names ("DIMM" was Vcore x2, "Vcore" was the SoC, the real DIMM appeared as "Voltage #1" at half value, "CPU" and "PCH" instead of "CPU Core" and "Chipset"). They now appear with the right name and value (the same map that the new LibreHardwareMonitor version uses for this board). Alerts, overlay items (including an old .bto when imported), tray icons, sensors checked in the graph of the Sensors window, chosen units and the source of the fan curves that used the old names move to the new names automatically, only once (the alert of the old "DIMM" becomes a Vcore alert with the converted limit). Nothing is written to the board: only the name and the scale of the reading change.
- Memory: "Voltage" shows the real RAM voltage on these MSI boards (right chip channel, only accepted between 1.10 and 1.65 V). If it cannot be confirmed, "not confirmed (SPD 1.200 V, nominal)" appears instead of a wrong value.
- Memory: "Voltage" also shows the voltage of the profile stored in the memory stick (XMP; DOCP/A-XMP in the BIOS of AMD boards; EXPO on DDR5), read automatically from the stick once, in the background and read-only: "1.352 V (XMP 1: 1.350 V)" with the board sensor, or "1.350 V (XMP 1 profile)" without it. Sticks with different profiles show the range, and each stick in the tooltip (hover the mouse). It is the profile voltage, not the measured one: changing the voltage in the BIOS does not change this number. On a laptop or a board that blocks the reading, it simply does not appear.
- Memory: the real voltage only appears if it is in a possible range for the memory type (DDR2 1.6 to 2.6 V; DDR3 1.2 to 2.1 V; DDR4 1.0 to 1.8 V; DDR5 0.95 to 1.70 V). Before, it was 0.9 to 2.1 V for all of them, and that is how the wrong "2.0 V" passed as DDR4.
- Report: the "RAM — modules" section shows the profile stored in each stick model (e.g. "Memory stick profile AX4U36008G18I-ST41 (4 sticks): XMP 1 3600 MT/s 18-22-22-44 1.35 V (main); XMP 2 3200 MT/s 16-20-20-38 1.35 V").

v1.69 (TEST)
- The program is now in English only. All the screens, tooltips, messages, windows, the overlay, the tray, the installer, the uninstaller, the "Test result" window, the logs and the whole diagnostic report (which used to come only in Portuguese) are written in English. The "Language" option at the bottom, the translation table and the saved language choice are gone (an old choice in BunoTunner.ini is simply ignored). No other function was removed.
- Your saved settings are kept: sensor alerts, chosen units, tray icons, sensors checked in the graph of the Sensors window, overlay items (with their names, colors, graphs and header titles), fan modes, names and curves, and affinity presets and rules move automatically, only once, from the old Portuguese names to the English ones when the program opens. Names you typed yourself are not changed.
- Overlay: a .bto exported by any older version can still be imported (its sensor names are converted during the import). The opposite does not work: older versions do not find the sensors of a .bto exported by v1.69.
- Fans (MSI boards fixed in v1.68): a fan curve controlled by one of the renamed motherboard temperatures ("CPU" or "PCH") was not moved to the new name and was left without a temperature. It is now moved too.
- Dates are always shown as year-month-day (e.g. 2026-12-21). Numbers keep following the Windows regional format.
- This manual is now README.txt (it was LEIA-ME.txt), also in English, with the whole version history. The settings folder is still called "Dados", so nothing is lost when updating.
- RAM usage: it could disappear from the overlay and from its list of sensors (and disks and network with it), and the diagnostic report could stop forever at "RAM - modules". Both had the same cause: the sensor library waited without any time limit for the SMBus (the path used to read the chip of the memory sticks), which RGB and monitoring programs also use. RAM usage is now read directly from Windows since the program opens, the memory sticks are read last, and every wait has a time limit: if another program holds the SMBus, only the data of the sticks (temperature, XMP/EXPO profile) waits, and the program tries again by itself.
- Overlay: in the list of sensors, the RAM and virtual memory items have different names ("RAM Usage", "RAM Used", "Virtual Memory Usage"...); before, both appeared with the same name. The "RAM in use" card of the Sensors window shows the physical RAM (it was showing the virtual memory).
- Diagnostic report: each step has a time limit. A step that does not respond is marked as a warning and the report goes on until the end; Cancel also works during a stuck step.

v1.70 (TEST)
- Memory sticks: on some PCs the reading of the memory sticks stopped forever a few seconds after opening the program: their sensors and the XMP/EXPO profile never appeared, and the diagnostic report blamed "another program". The cause found in the tests is in BunoTunner itself: it was reading the XMP profile at the same moment as the sensor library was looking for the sticks, and each one waited for the other. There is now only one reading at a time, in a queue: first the sensor library, then the XMP/EXPO profile. The RAM page fills in by itself when the profile arrives, whether it was opened before or after, and "Read again" waits for its turn. If this reading ever gets stuck, only the data of the sticks is missing: RAM usage, disks, network, the report and closing the program keep working.
- Install applications: 93 new applications (206 in total), in the same categories:
  Browsers: Zen Browser, LibreWolf, Mullvad Browser.
  Games and launchers: Moonlight, Sunshine, GeForce NOW, Minecraft Launcher, Prism Launcher, CurseForge, Vortex, RetroArch, PCSX2, chiaki-ng.
  Communication: Slack, Element, Mumble.
  Audio, video and streaming: Kodi, Plex, FxSound, Shotcut, Subtitle Edit, MKVToolNix, Mp3tag, LosslessCut.
  Image and 3D: ImageGlass, IrfanView, darktable, Figma, Canva, FreeCAD, Autodesk Fusion, OrcaSlicer, Cura.
  Hardware and tests: CapFrameX, Geekbench 7, Superposition, LatencyMon, Twinkle Tray, Logi Options+, Razer Synapse 4, Prime95.
  Utilities: Ditto, AutoHotkey, Files, Flow Launcher, Rainmeter, Lively Wallpaper, TranslucentTB, EarTrumpet, f.lux, TeraCopy, Bulk Rename Utility, Motrix, Duplicati, TestDisk / PhotoRec.
  Office: calibre, PDFsam Basic, Joplin, Todoist, Zotero, Cryptomator.
  Remote access and network: LocalSend, Quick Share, KDE Connect, Syncthing, Deskflow, Chrome Remote Desktop, WinSCP, PuTTY, Angry IP Scanner, Wireshark, simplewall, scrcpy.
  Development and AI: ChatGPT, LM Studio, Cursor, Unity Hub, Android Studio, Docker Desktop, VirtualBox, DBeaver, Bruno, PowerShell 7, Godot.
  Windows components: Visual C++ 2010, 2012 and 2013 (x64 and x86), Visual C++ 2015-2022 (x86), .NET Desktop Runtime 10, WebView2 Runtime.
- Install applications: Prime95, scrcpy, TestDisk / PhotoRec and Godot have no installer (winget only unpacks them and creates no icon), so BunoTunner creates their shortcuts in the Start menu (normal shortcuts, not "run as administrator"). When you open "Install applications", a shortcut broken by an update is fixed and the shortcut of an application you removed is deleted; only the shortcuts created by BunoTunner are touched. LosslessCut opens the author's official page.
- Install applications: with a long list, the third column was cut and a horizontal scroll bar appeared; the cards now fit.
- Install applications: UniGetUI installs again (its name in the Windows catalog had changed). Some cards have a tip when you hover the mouse (e.g. scrcpy: turn on USB debugging on the phone).
- AMD graphics cards: the voltage control that receives the voltage itself (e.g. RX 6600, 773 to 1150 mV) is now called "Maximum voltage", and the tip says that lowering it is an undervolt. It was called "Voltage offset". Only the name changed.
- Diagnostic report: "RAM - modules" is a warning, not OK, when the memory sticks did not answer; it never waits for them, and the timings show which step is still running and for how long. The NVIDIA driver version is back in the summary, driver dates are year-month-day, and "1 disks" and "board without ECC" were corrected.
- Diagnostic report: with a Windows account called "User", "Admin" or another common word, the report's own sentences came out changed ("<user> name"). The account name and the PC name are still hidden in folders and in Windows messages.

v1.71 (TEST)
- Install applications: OCCT, Cinebench R23, Rufus, Ventoy, Process Explorer and Autoruns install again (winget only unpacks them, and refused to do it when asked by a program running as administrator). BunoTunner creates their Start menu shortcuts, as it already did for Prime95, scrcpy, TestDisk and Godot. If one of them is already in the folder of your Windows account, nothing is duplicated.
- Install applications: "Cancel" button (a stuck installer held the window for up to 30 minutes); the applications that failed stay checked; "Installed" appears right after installing; the search also looks at the tips.
- GPU test: if the graphics driver crashes in the middle of the test, the result is now a failure ("the graphics driver stopped responding"). Before, the program silently switched to the OpenCL test and could end in "Done" with 0 errors. The switch still happens when the chosen API cannot open.
- GPU test: the screen and the result no longer say "0 calculation errors", because this test does not check calculations: they show the driver and the hardware errors logged by Windows. DirectX 12 and Vulkan show the total time, and there is a warning when OpenCL runs on another card.
- CPU test: the calculation is now really checked: after each block, a fixed sample of the scene is redone and compared bit by bit. The score remains comparable.
- SSD test: at the end, the whole test file is read again and compared with what was written (outside the measured time, up to 20 s); before, only 8 bytes of each MB were compared. The temperature is that of the tested drive, not of the first one in the PC. The 4K write has its own name on the screen.
- Benchmark: "Variation" only compares with a test with the same settings; the temperature limit is no longer read while you are typing it.
- Clean temporary files and forced removal in the Uninstaller: they no longer follow folder shortcuts (junctions), which could delete files outside the folder, and one folder without access no longer makes the others be skipped.
- Fans: after the PC wakes from sleep, the fixed speeds and the curves are sent again (the motherboard goes back to automatic while it sleeps). After "Identify", a fan with a curve no longer stays at 100%.
- Fans: if the 100% of the safety is refused, the program says so and tries again every second; a refused fixed speed is also retried. "Set by RPM" no longer turns back into a curve when you reopen the program, "Fixed" shows the minimum applied (pump 60%, CPU and case 20%) and an RPM sensor that appears later is shown.
- RTX 50 voltage: "Apply" sends the offsets again after a restart (it answered "already applied" without applying). NVIDIA "Reset all" goes back to the temperature limit from before the change and says what could not be restored.
- Overclock: messages and colors match what happened (Lock, Unlock, shortcuts, voltage); a shortcut made for a card that is no longer in the PC does not touch the other one; on AMD the shortcut shows the power limit in %.
- Overlay: FPS, frame time and 1% low without RivaTuner were wrong when Windows uses another timer (HPET / useplatformclock). The show/hide hotkey needs Ctrl, Shift or Alt (or F1 to F24), because a single letter stopped working in all of Windows, and clicking elsewhere cancels the capture.
- Memory optimizations: the black strips between the blocks are gone, the timer state is visible, the key has its real name and the result of "Clean now" appears next to the button.
- Sensors: "Graph history (CSV)" has the real time of each reading; Esc in the search clears it; an alert can be set on several sensors at once; the graph axis uses the chosen unit; the cards at the top follow sensors that appear later.
- PawnIO: the notice at startup installs it by itself instead of sending you to download it, comes after the window and does not appear when starting with Windows in the tray. The help for CPU sensors without reading now points to PawnIO.
- Optimizations: descriptions and results are no longer cut (including the BitLocker warning). "Disable telemetry" no longer says "partially applied" on an untouched Windows, the undo of the Store recommendations no longer leaves the file open to every account, and the Ultimate Performance plan is recognized in any language.
- Drivers: on laptops, the NVIDIA driver is searched first in the laptop series (GTX 10 cards have the same name in both). If the Windows Update service was disabled, it goes back to disabled at the end.
- Uninstaller: it only says "Restore point created" when Windows really created it; items that failed or were not checked stay in the list; dates are year-month-day.
- Disks: spin retries, end-to-end errors and reported uncorrectable errors now count for the health of the disk; the other warnings are explained.
- Internet test: a refused or blocked connection is a failure, not a "0.0 Mbps" saved in the history.
- Affinity: "Automatic rules on" follows the other windows, a rule that fails when a program opens is tried again, "Restore defaults" gives the efficiency mode and the graphics card choice back to Windows, and the GPU column recovers after a failed reading.
- Motherboard: "Latest BIOS" says when you already have it; an interrupted download leaves no file behind. CPU specifications: Windows 11 is no longer shown as Windows 10, and "Memory integrity" shows whether it is really running.
- XFast RAM: signing out and in again without restarting no longer undoes the cache shortcuts while the RAM disk is still active.
- Buttons, checkboxes and icons only answer to the left mouse button; quick clicks on buttons and checkboxes all count; Space and Enter work on the selected one.
- Layout: texts that touched or covered boxes in Sensors, Overlay, Benchmark, Fans > Curve and Internet.
- After an update, the program waits longer for the old one to close (sometimes it did not reopen). If the settings cannot be saved, it tries again; if the installation fails halfway, the previous version is put back.

v1.72 (TEST)
- Install applications: MultiSocial (Communication): WhatsApp, Instagram, X, TikTok and other social networks in tabs, by the author of BunoTunner. The installer comes from the latest release on its GitHub and only runs if it matches the SHA-256 published there. "Cancel" also stops the download.
- RAM: the timings are now read when the program opens, together with the modules, the speed and the XMP/EXPO profile, instead of only when the RAM page is opened for the first time. They are read twice and only shown if both readings are equal; if it does not work, the RAM page reads them when it opens, as before. Nothing is saved to a file: every start reads the PC again, so an overclock made in the BIOS shows up.
- RAM: the temperature of the memory sticks is read every 5 seconds instead of on every update. It is the only reading that keeps using the sticks after the program opens, so they stay free for RGB programs. The RAM usage (overlay, tray, sensors) comes from Windows and continues live.
- RAM timings on AMD: the reading now takes turns with the other programs that use the same registers (the sensors of BunoTunner itself and other monitoring programs); two at the same time could give a wrong value.

v1.73 (TEST)
- CPU benchmark: new scene. A polished gold sphere on a lawn after the rain, with a puddle in front of it. Everything is real 3D geometry (937,605 pieces): each blade of grass, each leaf of the trees and each drop of water. The light is simulated: sun through light fog, clouds with volume, reflections on the gold, reflection and refraction in the water, sunlight passing through the leaves.
- CPU benchmark: 128 samples per pixel; at the end, a filter removes the remaining grain without touching the details. Before the render the program builds the scene for a few seconds (this time does not count).
- CPU benchmark: when the render ends, the window stays open with the finished picture (before, it closed in less than 1 second). Esc closes it, right-click saves it as PNG, and starting another test closes it too.
- CPU benchmark: the scene is much heavier than the old one, so the Mrays/s and the points are lower and cannot be compared with results from older versions. Compare only results from v1.73 onwards.
- CPU benchmark: the check for calculation errors now runs over the whole new scene, bit by bit, after each block.
- Benchmark page: new layout. The 5 tests are cards of the same size that fill the page, with larger icons (each theme uses its own). The options are always in the same 3 columns, with boxes of the same width: what the test runs with (Threads, API, Drive), its size (Filaments, Size) and how long it runs (Duration, Passes). The descriptions became shorter; the full text appears when the mouse is over the icon or the description. No test or option was removed.

v1.74 (TEST)
- GPU benchmark: new scene, "Glass fiber": a polished gold ball inside a sphere of glass filaments that carry light to their tips. Two studio lights with real shadows inside the filaments, reflections of the filaments on the ball, glow and film colors. It is the same picture in OpenGL, Vulkan and DirectX 12, with any number of filaments, and it turns all the time.
- GPU benchmark: the new scene is much heavier than the old one, so the FPS is lower and cannot be compared with results from older versions. Compare only results from v1.74 onwards.
- GPU benchmark: the test starts with a light picture and goes to full quality in the first frames. If the card is too slow for it, it stays lighter (so that Windows does not restart the driver) and the load line says "reduced quality: slow card". In EXTREME, the whole ball is drawn again with each block of video memory. In OpenGL, cards without OpenGL 3.3 keep the old scene.
- GPU benchmark: the seconds spent building the filaments (and filling the video memory in EXTREME) no longer count in the time and in the average as 0 FPS. "Average FPS of the test" in the OpenGL window now shows the real average; it was showing the last second.
- RAM benchmark: new scene, a motherboard at night with 4 real-looking memory modules with RGB light. The bar of each module has 8 zones and each zone shows real 64 MB blocks of the test: writing, verifying, verified or error. The light runs through the tracks between the CPU and the modules, faster when the speed is higher; after an error, the module and its tracks turn red. All the numbers, the strip of blocks, the words read from memory and the results are still there.
- SSD benchmark: the disk was redrawn from a 3D model, in the same position. The shadow of the center hub no longer turns with the disc: the light and the shadows stay still. Only the marks and the holes turn with the disc, and the arm moves.

v1.75 (TEST)
- Bottom bar: the Theme box is now on the right, next to the donation icons, and the status text uses the space that was left. "Looking for updates" and the download percentage no longer disappear after 1 second.
- Overlay: blank lines between groups of sensors. "+Blank" adds one below the selected item, as many as you want, and the "Line" box sets its height.
- Overlay: commands in the name of any item or in a text line, like in RivaTuner: /n new line (at the start or at the end: blank line before or after), /s small text, /s=80 size in %, /c=FF0000 color, /r back to normal. The RivaTuner tags \n, <S=80> and <C=FF0000> also work. Names such as "MB/s" stay as text, and what you had already saved does not change.
- Overlay: the window to rename or write a text has one button for each command and a live preview in the layout you use.
- Overlay menu: a little larger, with everything in the same place. Color, rename, graph, line size, up and down are above the list on the right (the right-click menu continues); several items can be selected, moved and dragged together; new items appear below the selected one; Undo and Redo buttons; "Show it on the screen now" shows the real overlay without a game.
- Overlay: changes of layout, colors and font appear right away (it could take 2 seconds). "Reset color, name and size" (was "Reset color and name") no longer erases the text of a text line.
- Fans, MSI boards (NCT6683D, NCT6686D and NCT6687D chips): "Automatic" and closing the program now really give the fan back to the board. Before, it could stay at the last speed until the PC restarted.
- Fans: if the temperature disappears or the reading freezes for about 30 seconds, a curve follows the CPU or GPU temperature; without that one too, the fan goes to 100% until the reading comes back. Before, it stayed at the last speed.
- Fans: if the program is killed or crashes, the fans go back to automatic (at the crash or the next time it opens). When Windows shuts down, the fans come first. If the board is busy, the command is tried again instead of being shown as "OK".
- Fans: on closing, only the fans changed by the program go back to automatic. Curves always go back, because nothing follows the temperature with the program closed.
- Fans, AMD cards (RX 5000 and newer): the speed goes through the correct driver function; the old one answered "OK" even when the driver refused.
- Benchmark, "Stop if above": now works in every test with the temperatures of the part being tested. CPU and FPU: all processor sensors, the hottest one counts. RAM: the sticks that have a sensor, plus the processor. SSD: all the sensors of the drive being tested, read every 2 seconds, also when the letter is in a Storage Space. GPU: the selected card, as before. The line next to it shows how many sensors this PC has for each test.
- Benchmark: with the processor at 100%, drawing the picture could leave the time and temperature check without a turn, and the limit did not act. The check no longer depends on that. The result shows which sensor was the hottest.
- Uninstaller: folders and registry keys that another installed program also uses (Python 3.12 and 3.13, PostgreSQL 15 and 16) no longer come checked. Uninstallers registered without quotes in the path now open. If something cannot go to the Recycle Bin or the registry copy fails, it is not deleted.
- Drivers: a Windows Update failure no longer cancels the catalog drivers, and the failures are counted. The manufacturer installer is saved in a folder that only administrators can change and is deleted at the end.
- GPU benchmark: EXTREME no longer gets stuck in the light stage. If Vulkan or DirectX 12 opens on another card, the program says so and uses OpenCL on the selected one. The FPS variation in Vulkan and DirectX 12 is measured correctly.
- RAM benchmark: without enough free memory, the result no longer shows the numbers of the previous test.
- NVIDIA: "Max GPU temp." and "Max memory temp." were swapped. Intel Arc: "Reset all" also resets the memory. AMD: a PC with integrated and dedicated graphics no longer mixes up the two.
- Overclock shortcuts: a saved value that the card does not accept now is reported, and a shortcut of another program with the same name is not replaced.
- Sensors: double-click adds the sensor to the graph again. Overlay: fonts are no longer searched on every update, and sensors that appear later enter the list.
- Affinity: a specific card chosen in Windows is respected, the window stays open if no CPU is checked, and efficiency mode off leaves the decision to Windows.
- Motherboard: BIOS version of ASUS laptops recognized, ASRock models with "/" in the name found, correct note about the Gigabyte revision, and virtualization is no longer shown as off when Windows is using it.
- Internet test: fast uploads measured less than the real speed. RAM: two channels are recognized on newer Intel laptops.
- Optimizations: undoing Ultimate Performance only deletes the power plan that BunoTunner created.
- Closing: if closing is cancelled, the program keeps working (sensors, curves and tray).

v1.76 (TEST)
- Overclock shortcut: one shortcut can now hold the overclock of several graphics cards, each with its own values. With more than one card, "Create shortcut" shows a list to choose which ones enter: the selected card uses the values on the screen and the others what is applied now. Shortcuts created before continue to work.
- Overclock shortcut: two cards of the same model are told apart (by the card ID on NVIDIA, by the PCI bus on AMD). Before, the shortcut always used the first one. If one card fails or is not in the PC, the others are still applied, and the notice shows each one.
- AMD: with several AMD cards, or with integrated and dedicated graphics, each one now always gets its own overclock control (an RX 6600 could get the one of an RX 6600 XT).

v1.77 (TEST)
- Forced removal: it deletes again when something cannot go to the Recycle Bin. Since v1.75, with the Recycle Bin option on, it gave up without trying by force.
- Forced removal: new deletion engine. It deletes folders without permission or owned by TrustedInstaller/SYSTEM, paths longer than 260 characters, names that Explorer refuses (ending in a dot or space, "nul", "con"), and read-only files.
- Forced removal: a program or .dll in use leaves the folder right away and is erased on the next restart. If another program is holding the folder, BunoTunner shows which one and asks before closing it. What still remains is deleted on the restart. System processes are never closed, and folder links are removed without touching what they point to.
- Forced removal: a folder directly on the root of a drive (D:\MyGame) can be chosen; before it was always "protected". Services are removed before the folders, so they do not reopen the program.
- "Add manually" with an .exe: BunoTunner itself was left inside the chosen folder and prevented its deletion.
- Normal removal of leftovers: if something cannot go to the Recycle Bin, it asks once whether to delete it for good.
