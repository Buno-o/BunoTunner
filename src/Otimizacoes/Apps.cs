// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Instalador de apps
// =====================================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Management;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Net;
using Microsoft.Win32;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using LHM = LibreHardwareMonitor.Hardware;
using Th = System.Threading;

namespace BunoTunner
{
    // ---------- instalador de aplicativos (winget; o ArtCraft Launcher e o MultiSocial vem direto do GitHub) ----------
    static class AppInstaller
    {
        public class App
        {
            public string Name, Id, Cat, Desc, Site, Match;
            public string Tip = "";    // v1.70: dica ao passar o mouse no cartao
            // nomes conferidos no codigo do winget (um .exe solto recebe o nome de "Commands" do manifesto: OCCT.exe, rufus.exe) e nos manifestos
            public string[] Links;     // v1.70: "exe|nome do atalho": o winget so descompacta estes (sem instalador); quem cria o atalho e o AppLinks
            public App(string n, string id, string cat, string desc, string site, string match) { Name = n; Id = id; Cat = cat; Desc = desc; Site = site; Match = match; }
        }
        public static readonly string[] Cats = { "Browsers", "Games and launchers", "Communication", "Audio, video and streaming", "Image and 3D", "Hardware and tests", "Utilities", "Office", "Remote access and network", "Development and AI", "Windows components" };
        // Id "@artcraft" = MSI da ultima versao no GitHub; "@multisocial" (v1.72) = instalador da ultima versao no GitHub; "@exitlag" = nao esta no winget: abre o site oficial;
        // "@mfgsm" (v1.63) = nao esta no winget e a licenca (PolyForm Strict) nao permite redistribuir: abre a pagina de versoes no GitHub oficial;
        // "@losslesscut" (v1.70) = o pacote do winget e baixado do repositorio de outra pessoa: abre a pagina de versoes no GitHub do autor;
        // os demais sao ids do winget (repositorio oficial, fonte "winget"), conferidos no microsoft/winget-pkgs
        public static readonly App[] Apps = {
            new App("Brave", "Brave.Brave", "Browsers", "Browser with ad blocker", "", "^Brave"),
            new App("Chrome", "Google.Chrome", "Browsers", "Google's browser", "", "^Google Chrome"),
            new App("Firefox", "Mozilla.Firefox", "Browsers", "Mozilla's browser", "", "^Mozilla Firefox"),
            new App("Opera GX", "Opera.OperaGX", "Browsers", "Browser for gamers", "", "Opera GX"),
            new App("Vivaldi", "Vivaldi.Vivaldi", "Browsers", "Highly customizable browser", "", "^Vivaldi"),
            new App("Tor Browser", "TorProject.TorBrowser", "Browsers", "Anonymous browsing", "", "Tor Browser"),
            new App("Zen Browser", "Zen-Team.Zen-Browser", "Browsers", "Firefox with sidebar tabs", "zen-browser.app", "^Zen Browser"),
            new App("LibreWolf", "LibreWolf.LibreWolf", "Browsers", "Firefox without telemetry", "librewolf.net", "^LibreWolf"),
            new App("Mullvad Browser", "MullvadVPN.MullvadBrowser", "Browsers", "Made with the Tor Project", "mullvad.net", "^Mullvad Browser"),
            new App("Steam", "Valve.Steam", "Games and launchers", "Game store and library", "", "^Steam$"),
            new App("Epic Games", "EpicGames.EpicGamesLauncher", "Games and launchers", "Epic store (free games every week)", "", "Epic Games Launcher"),
            new App("EA app", "ElectronicArts.EADesktop", "Games and launchers", "EA games (FC, Battlefield...)", "", "^EA app"),
            new App("Ubisoft Connect", "Ubisoft.Connect", "Games and launchers", "Ubisoft games", "", "Ubisoft Connect"),
            new App("GOG Galaxy", "GOG.Galaxy", "Games and launchers", "DRM-free games from GOG", "", "GOG GALAXY"),
            new App("Battle.net", "Blizzard.BattleNet", "Games and launchers", "Blizzard games", "", "Battle\\.net"),
            new App("Rockstar Launcher", "RockstarGames.Launcher", "Games and launchers", "GTA V, Red Dead...", "", "Rockstar Games Launcher"),
            new App("Amazon Games", "Amazon.Games", "Games and launchers", "Prime Gaming games", "gaming.amazon.com", "Amazon Games"),
            new App("Playnite", "Playnite.Playnite", "Games and launchers", "All your libraries in one place", "playnite.link", "^Playnite"),
            new App("Heroic", "HeroicGamesLauncher.HeroicGamesLauncher", "Games and launchers", "Epic/GOG/Amazon in a light launcher", "", "^Heroic"),
            new App("Moonlight", "MoonlightGameStreamingProject.Moonlight", "Games and launchers", "Play your PC games remotely", "moonlight-stream.org", "^Moonlight Game Streaming Client"),
            new App("Sunshine", "LizardByte.Sunshine", "Games and launchers", "Streams games to Moonlight", "app.lizardbyte.dev", "^Sunshine"),
            new App("GeForce NOW", "Nvidia.GeForceNow", "Games and launchers", "NVIDIA cloud gaming", "nvidia.com", "^NVIDIA GeForce NOW"),
            new App("Minecraft Launcher", "Mojang.MinecraftLauncher", "Games and launchers", "Official Minecraft launcher", "minecraft.net", "^Minecraft Launcher"),
            new App("Prism Launcher", "PrismLauncher.PrismLauncher", "Games and launchers", "Minecraft mod profiles", "prismlauncher.org", "^Prism Launcher"),
            new App("CurseForge", "Overwolf.CurseForge", "Games and launchers", "Mods for Minecraft and more", "curseforge.com", "^CurseForge"),
            new App("Vortex", "NexusMods.Vortex", "Games and launchers", "Nexus Mods manager", "nexusmods.com", "^Vortex"),
            new App("RetroArch", "Libretro.RetroArch", "Games and launchers", "Many retro emulators in one", "retroarch.com", "^RetroArch"),
            new App("PCSX2", "PCSX2Team.PCSX2", "Games and launchers", "PlayStation 2 emulator", "pcsx2.net", "^PCSX2"),
            new App("chiaki-ng", "StreetPea.chiaki-ng", "Games and launchers", "PS4/PS5 Remote Play", "streetpea.github.io", "^chiaki-ng"),
            new App("Discord", "Discord.Discord", "Communication", "Voice and text chat", "", "^Discord"),
            new App("Telegram", "Telegram.TelegramDesktop", "Communication", "Messaging", "", "Telegram Desktop"),
            new App("Zoom", "Zoom.Zoom", "Communication", "Video meetings", "", "^Zoom"),
            new App("Microsoft Teams", "Microsoft.Teams", "Communication", "Work meetings and chat", "", "Microsoft Teams"),
            new App("TeamSpeak", "TeamSpeakSystems.TeamSpeakClient", "Communication", "Voice for games (servers)", "", "TeamSpeak"),
            new App("Signal", "OpenWhisperSystems.Signal", "Communication", "Encrypted messaging", "", "^Signal"),
            new App("Slack", "SlackTechnologies.Slack", "Communication", "Work chat", "slack.com", "^Slack"),
            new App("Element", "Element.Element", "Communication", "Encrypted chat (Matrix)", "element.io", "^Element"),
            new App("Mumble", "Mumble.Mumble.Client", "Communication", "Low-latency voice for games", "mumble.info", "^Mumble"),
            new App("MultiSocial", "@multisocial", "Communication", "Social networks in tabs", "", "^MultiSocial") { Tip = "WhatsApp, Instagram, X, TikTok and others in one window, separate from your browser. By the author of BunoTunner. The program is in Portuguese." },   // v1.72
            new App("OBS Studio", "OBSProject.OBSStudio", "Audio, video and streaming", "Record and stream", "", "^OBS Studio"),
            new App("Streamlabs", "Streamlabs.Streamlabs", "Audio, video and streaming", "Streaming with alerts and themes", "", "Streamlabs"),
            new App("Spotify", "Spotify.Spotify", "Audio, video and streaming", "Music", "", "^Spotify"),
            new App("VLC Media Player", "VideoLAN.VLC", "Audio, video and streaming", "Plays any video", "", "VLC media player"),
            new App("PotPlayer", "Daum.PotPlayer", "Audio, video and streaming", "Light, full-featured player", "potplayer.tv", "PotPlayer"),
            new App("K-Lite Codec Pack", "CodecGuide.K-LiteCodecPack.Standard", "Audio, video and streaming", "Video codecs + MPC", "codecguide.com", "K-Lite Codec Pack"),
            new App("Audacity", "Audacity.Audacity", "Audio, video and streaming", "Audio editor", "", "^Audacity"),
            new App("VoiceMeeter Potato", "VB-Audio.Voicemeeter.Potato", "Audio, video and streaming", "Virtual audio mixer", "vb-audio.com", "Voicemeeter.*Potato|VoiceMeeter Potato"),
            new App("HandBrake", "HandBrake.HandBrake", "Audio, video and streaming", "Convert/compress videos", "handbrake.fr", "^HandBrake"),
            new App("CapCut", "ByteDance.CapCut", "Audio, video and streaming", "Easy video editor", "capcut.com", "^CapCut"),
            new App("Kdenlive", "KDE.Kdenlive", "Audio, video and streaming", "Free video editor", "", "Kdenlive"),
            new App("foobar2000", "PeterPawlowski.foobar2000", "Audio, video and streaming", "Music player", "", "foobar2000"),
            new App("Stream Deck", "Elgato.StreamDeck", "Audio, video and streaming", "Elgato Stream Deck software", "", "Stream Deck"),
            new App("Iriun Webcam", "Iriun.IriunWebcam", "Audio, video and streaming", "Phone as a webcam", "iriun.com", "Iriun"),
            new App("Kodi", "XBMCFoundation.Kodi", "Audio, video and streaming", "Media center for the TV", "kodi.tv", "^Kodi"),
            new App("Plex", "Plex.Plex", "Audio, video and streaming", "Movies and series library", "plex.tv", "^Plex( \\d.*)?$"),
            new App("FxSound", "FxSound.FxSound", "Audio, video and streaming", "Equalizer and sound booster", "fxsound.com", "^FxSound"),
            new App("Shotcut", "Meltytech.Shotcut", "Audio, video and streaming", "Free video editor", "shotcut.org", "^Shotcut"),
            new App("Subtitle Edit", "Nikse.SubtitleEdit", "Audio, video and streaming", "Create and sync subtitles", "nikse.dk", "^Subtitle Edit"),
            new App("MKVToolNix", "MoritzBunkus.MKVToolNix", "Audio, video and streaming", "Join, split and edit MKV", "mkvtoolnix.download", "^MKVToolNix"),
            new App("Mp3tag", "FlorianHeidenreich.Mp3tag", "Audio, video and streaming", "Edit music tags in batch", "mp3tag.de", "^Mp3tag"),
            new App("LosslessCut", "@losslesscut", "Audio, video and streaming", "Lossless video cutter", "losslesscut.app", "^LosslessCut"),
            new App("GIMP", "GIMP.GIMP.3", "Image and 3D", "Image editor", "", "^GIMP"),
            new App("Krita", "KDE.Krita", "Image and 3D", "Digital painting", "", "^Krita"),
            new App("Inkscape", "Inkscape.Inkscape", "Image and 3D", "Vector drawing", "", "^Inkscape"),
            new App("Paint.NET", "dotPDN.PaintDotNet", "Image and 3D", "Simple image editor", "getpaint.net", "paint\\.net"),
            new App("Blender", "BlenderFoundation.Blender", "Image and 3D", "3D modeling and animation", "", "^Blender"),
            new App("ShareX", "ShareX.ShareX", "Image and 3D", "Screenshots and screen recording", "", "^ShareX"),
            new App("ArtCraft Launcher", "@artcraft", "Image and 3D", "Latest version from GitHub", "getartcraft.com", "ArtCraft"),
            new App("ImageGlass", "DuongDieuPhap.ImageGlass", "Image and 3D", "Light, modern image viewer", "imageglass.org", "^ImageGlass"),
            new App("IrfanView", "IrfanSkiljan.IrfanView", "Image and 3D", "Very fast image viewer", "irfanview.com", "^IrfanView"),
            new App("darktable", "darktable.darktable", "Image and 3D", "RAW photo editor", "darktable.org", "^darktable"),
            new App("Figma", "Figma.Figma", "Image and 3D", "Interface design", "figma.com", "^Figma"),
            new App("Canva", "Canva.Canva", "Image and 3D", "Easy designs from templates", "canva.com", "^Canva"),
            new App("FreeCAD", "FreeCAD.FreeCAD", "Image and 3D", "Free parametric 3D CAD", "freecad.org", "^FreeCAD"),
            new App("Autodesk Fusion", "Autodesk.Fusion", "Image and 3D", "CAD/CAM, free personal use", "autodesk.com", "^Autodesk Fusion") { Tip = "Free for personal use; the other licenses are paid" },
            new App("OrcaSlicer", "SoftFever.OrcaSlicer", "Image and 3D", "3D printing slicer", "orcaslicer.com", "^OrcaSlicer"),
            new App("Cura", "Ultimaker.Cura", "Image and 3D", "3D slicer for many printers", "ultimaker.com", "^Ultimaker Cura"),
            new App("CPU-Z", "CPUID.CPU-Z", "Hardware and tests", "CPU, motherboard and RAM info", "cpuid.com", "CPU-Z"),
            new App("GPU-Z", "TechPowerUp.GPU-Z", "Hardware and tests", "Graphics card info", "techpowerup.com", "GPU-Z"),
            new App("HWiNFO", "REALiX.HWiNFO", "Hardware and tests", "Every sensor in the PC", "hwinfo.com", "HWiNFO"),
            new App("CrystalDiskInfo", "CrystalDewWorld.CrystalDiskInfo", "Hardware and tests", "SSD/HDD health", "crystalmark.info", "CrystalDiskInfo"),
            new App("CrystalDiskMark", "CrystalDewWorld.CrystalDiskMark", "Hardware and tests", "SSD/HDD speed", "crystalmark.info", "CrystalDiskMark"),
            new App("MSI Afterburner", "Guru3D.Afterburner", "Hardware and tests", "Graphics card OC", "", "MSI Afterburner"),
            new App("RivaTuner (RTSS)", "Guru3D.RTSS", "Hardware and tests", "Works with BunoTunner's overlay", "guru3d.com", "RivaTuner Statistics Server"),
            new App("MFG SUPER MOTION", "@mfgsm", "Hardware and tests", "Frame generation for any game (GitHub page)", "mfgsm.com", "MFG SUPER MOTION"),   // v1.63
            new App("OCCT", "OCBase.OCCT.Personal", "Hardware and tests", "Stability test", "ocbase.com", "^OCCT") { Links = new string[] { "OCCT*.exe|OCCT" } },
            new App("FurMark 2", "Geeks3D.FurMark.2", "Hardware and tests", "Graphics card stress test", "geeks3d.com", "FurMark"),
            new App("Cinebench R23", "Maxon.CinebenchR23", "Hardware and tests", "CPU benchmark", "maxon.net", "Cinebench") { Links = new string[] { "Cinebench.exe|Cinebench R23" } },
            new App("DDU", "Wagnardsoft.DisplayDriverUninstaller", "Hardware and tests", "Removes the video driver completely", "wagnardsoft.com", ""),
            new App("NVCleanstall", "TechPowerUp.NVCleanstall", "Hardware and tests", "NVIDIA driver without extras", "techpowerup.com", "NVCleanstall"),
            new App("OpenRGB", "OpenRGB.OpenRGB", "Hardware and tests", "RGB for every brand", "openrgb.org", "OpenRGB"),
            new App("SignalRGB", "WhirlwindFX.SignalRgb", "Hardware and tests", "RGB effects", "signalrgb.com", "SignalRGB"),
            new App("Logitech G HUB", "Logitech.GHUB", "Hardware and tests", "Logitech G peripherals", "logitechg.com", "Logitech G HUB"),
            new App("Corsair iCUE", "Corsair.iCUE.5", "Hardware and tests", "Corsair peripherals and RGB", "", "iCUE"),
            new App("SteelSeries GG", "SteelSeries.GG", "Hardware and tests", "SteelSeries peripherals", "", "SteelSeries GG"),
            new App("NZXT CAM", "NZXT.CAM", "Hardware and tests", "NZXT coolers and RGB", "", "NZXT CAM"),
            new App("CapFrameX", "CXWorld.CapFrameX", "Hardware and tests", "Frame time analysis", "capframex.com", "^CapFrameX"),
            new App("Geekbench 7", "PrimateLabs.Geekbench.7", "Hardware and tests", "CPU and GPU benchmark", "geekbench.com", "^Geekbench 7"),
            new App("Superposition", "Unigine.SuperpositionBenchmark", "Hardware and tests", "GPU benchmark (Unigine)", "benchmark.unigine.com", "^Unigine Superposition Benchmark"),
            new App("LatencyMon", "Resplendence.LatencyMon", "Hardware and tests", "Finds drivers causing stutter", "resplendence.com", "^LatencyMon"),
            new App("Twinkle Tray", "xanderfrangos.twinkletray", "Hardware and tests", "Screen brightness in the tray", "twinkletray.com", "^Twinkle Tray"),
            new App("Logi Options+", "Logitech.OptionsPlus", "Hardware and tests", "Logitech mice and keyboards", "logitech.com", "^Logi Options\\+"),
            new App("Razer Synapse 4", "RazerInc.RazerInstaller.Synapse4", "Hardware and tests", "Razer peripherals", "razer.com", "^Razer Synapse 4"),
            new App("Prime95", "mersenne.prime95", "Hardware and tests", "CPU stress test (very hot)", "mersenne.org", "") { Tip = "Runs the CPU at full power, so it gets very hot: keep an eye on the temperatures. On the first run, choose \"Just stress testing\".", Links = new string[] { "prime95.exe|Prime95" } },
            new App("7-Zip", "7zip.7zip", "Utilities", "Archiver (zip, 7z, rar)", "", "^7-Zip"),
            new App("WinRAR", "RARLab.WinRAR", "Utilities", "RAR archiver", "win-rar.com", "^WinRAR"),
            new App("NanaZip", "M2Team.NanaZip", "Utilities", "Modern 7-Zip (Win 11 menu)", "apps.microsoft.com", ""),
            new App("Everything", "voidtools.Everything", "Utilities", "Instant file search", "voidtools.com", "^Everything"),
            new App("PowerToys", "Microsoft.PowerToys", "Utilities", "Extra tools from Microsoft", "learn.microsoft.com/windows/powertoys", "PowerToys"),
            new App("Notepad++", "Notepad++.Notepad++", "Utilities", "Text editor", "", "Notepad\\+\\+"),
            new App("Revo Uninstaller", "RevoUninstaller.RevoUninstaller", "Utilities", "Uninstalls and cleans leftovers", "revouninstaller.com", "Revo Uninstaller"),
            new App("Bulk Crap Uninstaller", "Klocman.BulkCrapUninstaller", "Utilities", "Uninstalls several at once", "bcuninstaller.com", "BCUninstaller|Bulk Crap Uninstaller"),
            new App("WizTree", "AntibodySoftware.WizTree", "Utilities", "What is filling your disk", "diskanalyzer.com", "WizTree"),
            new App("TreeSize Free", "JAMSoftware.TreeSize.Free", "Utilities", "Folder sizes", "jam-software.com", "TreeSize"),
            new App("Rufus", "Rufus.Rufus", "Utilities", "Windows boot USB drive", "rufus.ie", "") { Links = new string[] { "rufus*.exe|Rufus" } },
            new App("Ventoy", "Ventoy.Ventoy", "Utilities", "USB drive with several ISOs", "ventoy.net", "") { Links = new string[] { "Ventoy2Disk.exe|Ventoy" } },
            new App("balenaEtcher", "Balena.Etcher", "Utilities", "Writes images to USB/SD", "", "balenaEtcher"),
            new App("UniGetUI", "Devolutions.UniGetUI", "Utilities", "Updates all your programs", "marticliment.com", "UniGetUI|WingetUI"),
            new App("Windows Terminal", "Microsoft.WindowsTerminal", "Utilities", "Modern terminal", "", ""),
            new App("Process Explorer", "Microsoft.Sysinternals.ProcessExplorer", "Utilities", "Advanced task manager", "learn.microsoft.com/sysinternals", "") { Links = new string[] { "procexp64.exe|Process Explorer" } },
            new App("Autoruns", "Microsoft.Sysinternals.Autoruns", "Utilities", "Everything that starts with Windows", "learn.microsoft.com/sysinternals", "") { Links = new string[] { "Autoruns64.exe|Autoruns" } },
            new App("Malwarebytes", "Malwarebytes.Malwarebytes", "Utilities", "Anti-malware", "", "Malwarebytes"),
            new App("Bitwarden", "Bitwarden.Bitwarden", "Utilities", "Password manager", "", "^Bitwarden"),
            new App("KeePassXC", "KeePassXCTeam.KeePassXC", "Utilities", "Offline passwords", "", "KeePassXC"),
            new App("qBittorrent", "qBittorrent.qBittorrent", "Utilities", "Ad-free torrent client", "", "qBittorrent"),
            new App("Ditto", "Ditto.Ditto", "Utilities", "Clipboard history", "sabrogden.github.io", "^Ditto"),
            new App("AutoHotkey", "AutoHotkey.AutoHotkey", "Utilities", "Macros and automation", "autohotkey.com", "^AutoHotkey"),
            new App("Files", "FilesCommunity.Files", "Utilities", "File manager with tabs", "files.community", "^Files - Stable"),
            new App("Flow Launcher", "Flow-Launcher.Flow-Launcher", "Utilities", "Quick keyboard launcher", "flowlauncher.com", "^Flow Launcher"),
            new App("Rainmeter", "Rainmeter.Rainmeter", "Utilities", "Desktop widgets and skins", "rainmeter.net", "^Rainmeter"),
            new App("Lively Wallpaper", "rocksdanister.LivelyWallpaper", "Utilities", "Animated wallpapers", "rocksdanister.com", "^Lively Wallpaper"),
            new App("TranslucentTB", "CharlesMilette.TranslucentTB", "Utilities", "Transparent taskbar", "translucenttb.github.io", "^TranslucentTB"),
            new App("EarTrumpet", "File-New-Project.EarTrumpet", "Utilities", "Volume for each program", "eartrumpet.app", "^EarTrumpet"),
            new App("f.lux", "flux.flux", "Utilities", "Warmer screen at night", "justgetflux.com", "^f\\.lux"),
            new App("TeraCopy", "CodeSector.TeraCopy", "Utilities", "Copy files with verification", "codesector.com", "^TeraCopy"),
            new App("Bulk Rename Utility", "TGRMNSoftware.BulkRenameUtility", "Utilities", "Rename many files at once", "bulkrenameutility.co.uk", "^Bulk Rename Utility"),
            new App("Motrix", "agalwood.Motrix", "Utilities", "Download manager", "motrix.app", "^Motrix"),
            new App("Duplicati", "Duplicati.Duplicati", "Utilities", "Encrypted automatic backup", "duplicati.com", "^Duplicati"),
            new App("TestDisk / PhotoRec", "CGSecurity.TestDisk", "Utilities", "Recovers partitions and files", "cgsecurity.org", "") { Tip = "TestDisk recovers partitions; PhotoRec recovers deleted files", Links = new string[] { "testdisk_win.exe|TestDisk", "qphotorec_win.exe|PhotoRec" } },
            new App("LibreOffice", "TheDocumentFoundation.LibreOffice", "Office", "Documents, spreadsheets and slides", "", "^LibreOffice"),
            new App("ONLYOFFICE", "ONLYOFFICE.DesktopEditors", "Office", "Word/Excel compatible", "", "ONLYOFFICE"),
            new App("Acrobat Reader", "Adobe.Acrobat.Reader.64-bit", "Office", "Adobe's PDF reader", "", "Adobe Acrobat"),
            new App("Sumatra PDF", "SumatraPDF.SumatraPDF", "Office", "Lightweight PDF reader", "sumatrapdfreader.org", "SumatraPDF"),
            new App("Thunderbird", "Mozilla.Thunderbird", "Office", "E-mail", "", "Mozilla Thunderbird"),
            new App("Obsidian", "Obsidian.Obsidian", "Office", "Markdown notes", "", "^Obsidian"),
            new App("Notion", "Notion.Notion", "Office", "Notes and organization", "", "^Notion"),
            new App("Google Drive", "Google.GoogleDrive", "Office", "Syncs Drive to your PC", "", "Google Drive"),
            new App("Dropbox", "Dropbox.Dropbox", "Office", "Cloud files", "", "^Dropbox"),
            new App("calibre", "calibre.calibre", "Office", "Ebook library and converter", "calibre-ebook.com", "^calibre"),
            new App("PDFsam Basic", "PDFsam.PDFsam", "Office", "Split, merge and rotate PDFs", "pdfsam.org", "^PDFsam Basic"),
            new App("Joplin", "Joplin.Joplin", "Office", "Notes with encrypted sync", "joplinapp.org", "^Joplin"),
            new App("Todoist", "Doist.Todoist", "Office", "To-do lists", "todoist.com", "^Todoist"),
            new App("Zotero", "DigitalScholar.Zotero", "Office", "Study references and PDFs", "zotero.org", "^Zotero"),
            new App("Cryptomator", "Cryptomator.Cryptomator", "Office", "Encrypts files in the cloud", "cryptomator.org", "^Cryptomator"),
            new App("Parsec", "Parsec.Parsec", "Remote access and network", "Play/access your PC remotely", "parsec.app", "^Parsec"),
            new App("AnyDesk", "AnyDesk.AnyDesk", "Remote access and network", "Remote access", "", "AnyDesk"),
            new App("TeamViewer", "TeamViewer.TeamViewer", "Remote access and network", "Remote access", "", "TeamViewer"),
            new App("Radmin VPN", "Famatech.RadminVPN", "Remote access and network", "Virtual LAN for gaming", "radmin-vpn.com", "Radmin VPN"),
            new App("Tailscale", "Tailscale.Tailscale", "Remote access and network", "Private network between your PCs", "", "Tailscale"),
            new App("ZeroTier", "ZeroTier.ZeroTierOne", "Remote access and network", "Virtual LAN", "", "ZeroTier"),
            new App("WireGuard", "WireGuard.WireGuard", "Remote access and network", "VPN", "", "WireGuard"),
            new App("Cloudflare WARP", "Cloudflare.Warp", "Remote access and network", "Fast DNS/VPN from Cloudflare", "", "Cloudflare WARP"),
            new App("Proton VPN", "Proton.ProtonVPN", "Remote access and network", "Free VPN", "", "Proton ?VPN"),
            new App("ExitLag", "@exitlag", "Remote access and network", "Route optimizer (official site)", "exitlag.com", "ExitLag"),
            new App("LocalSend", "LocalSend.LocalSend", "Remote access and network", "Local network file sharing", "localsend.org", "^LocalSend"),
            new App("Quick Share", "Google.QuickShare", "Remote access and network", "Files to and from Android", "android.com", "^Quick Share from Google"),
            new App("KDE Connect", "KDE.KDEConnect", "Remote access and network", "Phone and PC together", "kdeconnect.kde.org", "^KDE Connect"),
            new App("Syncthing", "BillStewart.SyncthingWindowsSetup", "Remote access and network", "Syncs folders between PCs", "syncthing.net", "^Syncthing"),
            new App("Deskflow", "Deskflow.Deskflow", "Remote access and network", "One mouse for several PCs", "deskflow.org", "^Deskflow"),
            new App("Chrome Remote Desktop", "Google.ChromeRemoteDesktopHost", "Remote access and network", "Remote access with Google", "remotedesktop.google.com", "^Chrome Remote Desktop") { Tip = "Chrome Remote Desktop: use this PC from another device with your Google account" },
            new App("WinSCP", "WinSCP.WinSCP", "Remote access and network", "SFTP/FTP file transfer", "winscp.net", "^WinSCP"),
            new App("PuTTY", "PuTTY.PuTTY", "Remote access and network", "SSH client", "chiark.greenend.org.uk", "^PuTTY release"),
            new App("Angry IP Scanner", "angryziber.AngryIPScanner", "Remote access and network", "Finds devices on your LAN", "angryip.org", "^Angry IP Scanner"),
            new App("Wireshark", "WiresharkFoundation.Wireshark", "Remote access and network", "Network packet analyzer", "wireshark.org", "^Wireshark") { Tip = "Capturing live traffic also needs Npcap (npcap.com)" },
            new App("simplewall", "Henry++.simplewall", "Remote access and network", "Firewall for each program", "", "^simplewall"),
            new App("scrcpy", "Genymobile.scrcpy", "Remote access and network", "Android screen on the PC", "", "") { Tip = "Turn on USB debugging on the phone and connect the cable", Links = new string[] { "scrcpy.exe|scrcpy" } },
            new App("Claude", "Anthropic.Claude", "Development and AI", "Claude app", "", "^Claude"),
            new App("Ollama", "Ollama.Ollama", "Development and AI", "Local AI", "", "^Ollama"),
            new App("VS Code", "Microsoft.VisualStudioCode", "Development and AI", "Code editor", "", "Microsoft Visual Studio Code"),
            new App("Git", "Git.Git", "Development and AI", "Version control", "", "^Git( version|$)"),
            new App("GitHub Desktop", "GitHub.GitHubDesktop", "Development and AI", "Git with a UI", "", "GitHub Desktop"),
            new App("Python 3.13", "Python.Python.3.13", "Development and AI", "Python language", "", "^Python 3\\.13"),
            new App("Node.js LTS", "OpenJS.NodeJS.LTS", "Development and AI", "JavaScript outside the browser", "", "^Node\\.js"),
            new App("ChatGPT", "OpenAI.ChatGPT", "Development and AI", "OpenAI's assistant", "chatgpt.com", "^ChatGPT"),
            new App("LM Studio", "ElementLabs.LMStudio", "Development and AI", "Run AI models on your PC", "lmstudio.ai", "^LM Studio"),
            new App("Cursor", "Anysphere.Cursor", "Development and AI", "Code editor with AI", "cursor.com", "^Cursor( \\(User\\)| \\d|$)"),
            new App("Unity Hub", "Unity.UnityHub", "Development and AI", "Unity game engine", "unity.com", "^Unity Hub"),
            new App("Android Studio", "Google.AndroidStudio", "Development and AI", "Create Android apps", "developer.android.com", "^Android Studio"),
            new App("Docker Desktop", "Docker.DockerDesktop", "Development and AI", "Containers for development", "docker.com", "^Docker Desktop") { Tip = "Free for personal use and small companies; paid for large companies" },
            new App("VirtualBox", "Oracle.VirtualBox", "Development and AI", "Virtual machines", "virtualbox.org", "^Oracle (VM )?VirtualBox"),
            new App("DBeaver", "DBeaver.DBeaver.Community", "Development and AI", "Database client", "dbeaver.io", "^DBeaver"),
            new App("Bruno", "Bruno.Bruno", "Development and AI", "Test APIs offline", "usebruno.com", "^Bruno"),
            new App("PowerShell 7", "Microsoft.PowerShell", "Development and AI", "Current PowerShell", "microsoft.com", "^PowerShell 7"),
            new App("Godot", "GodotEngine.GodotEngine", "Development and AI", "Free game engine", "godotengine.org", "") { Links = new string[] { "Godot_v*.exe|Godot" } },
            new App("Visual C++ 2015-2022", "Microsoft.VCRedist.2015+.x64", "Windows components", "Required by many games", "visualstudio.microsoft.com", "Visual C\\+\\+ (2015-20\\d\\d|v14) Redistributable \\(x64\\)"),
            new App(".NET Desktop Runtime 8", "Microsoft.DotNet.DesktopRuntime.8", "Windows components", "Required by several programs", "", "Desktop Runtime - 8\\."),
            new App("DirectX (runtime)", "Microsoft.DirectX", "Windows components", "Legacy DirectX DLLs for games", "microsoft.com", ""),
            new App("Java (Temurin 21)", "EclipseAdoptium.Temurin.21.JRE", "Windows components", "For Minecraft Java and others", "", "Temurin.*21"),
            new App("Visual C++ 2015-2022 (x86)", "Microsoft.VCRedist.2015+.x86", "Windows components", "For 32-bit programs", "", "Visual C\\+\\+ (v14|2015-20\\d\\d) Redistributable \\(x86\\)") { Tip = "Microsoft Visual C++ 2015-2022 (x86) Redistributable" },
            new App("Visual C++ 2013 (x64)", "Microsoft.VCRedist.2013.x64", "Windows components", "Runtime for older games", "", "^Microsoft Visual C\\+\\+ 2013 Redistributable \\(x64\\) -") { Tip = "Microsoft Visual C++ 2013 (x64) Redistributable" },
            new App("Visual C++ 2013 (x86)", "Microsoft.VCRedist.2013.x86", "Windows components", "Older 32-bit games", "", "^Microsoft Visual C\\+\\+ 2013 Redistributable \\(x86\\) -") { Tip = "Microsoft Visual C++ 2013 (x86) Redistributable" },
            new App("Visual C++ 2012 (x64)", "Microsoft.VCRedist.2012.x64", "Windows components", "Runtime for older games", "", "^Microsoft Visual C\\+\\+ 2012 Redistributable \\(x64\\) -") { Tip = "Microsoft Visual C++ 2012 (x64) Redistributable" },
            new App("Visual C++ 2012 (x86)", "Microsoft.VCRedist.2012.x86", "Windows components", "Older 32-bit games", "", "^Microsoft Visual C\\+\\+ 2012 Redistributable \\(x86\\) -") { Tip = "Microsoft Visual C++ 2012 (x86) Redistributable" },
            new App("Visual C++ 2010 (x64)", "Microsoft.VCRedist.2010.x64", "Windows components", "Runtime for older games", "", "^Microsoft Visual C\\+\\+ 2010 x64 Redistributable") { Tip = "Microsoft Visual C++ 2010 (x64) Redistributable" },
            new App("Visual C++ 2010 (x86)", "Microsoft.VCRedist.2010.x86", "Windows components", "Older 32-bit games", "", "^Microsoft Visual C\\+\\+ 2010 x86 Redistributable") { Tip = "Microsoft Visual C++ 2010 (x86) Redistributable" },
            new App(".NET Desktop Runtime 10", "Microsoft.DotNet.DesktopRuntime.10", "Windows components", "The current .NET (10)", "", "Windows Desktop Runtime( -)? 10\\."),
            new App("WebView2 Runtime", "Microsoft.EdgeWebView2Runtime", "Windows components", "Web pages inside programs", "", "^Microsoft Edge WebView2 Runtime"),
        };
        public const string MfgUrl = "https://github.com/NODIX-TECH/MFG-SUPER-MOTION/releases/latest";   // v1.63
        public const string LosslessUrl = "https://github.com/mifi/lossless-cut/releases/latest";   // v1.70
        static string wg = "winget.exe";
        public static string Wg(string args, int ms, out int c) { return XFastRam.Run2(wg, args, ms, out c); }

        static void Tls() { try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch (Exception) { } }

        public static bool FindWinget()
        {
            int c; string o = XFastRam.Run2("winget.exe", "--version", 30000, out c);
            if (c == 0 && o.Length > 0 && o.Length < 40) { wg = "winget.exe"; return true; }
            string p = Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? "", @"Microsoft\WindowsApps\winget.exe");
            if (File.Exists(p)) { o = XFastRam.Run2(p, "--version", 30000, out c); if (c == 0 && o.Length > 0 && o.Length < 40) { wg = p; return true; } }
            return false;
        }

        // se o winget nao existe (Windows 10 antigo / LTSC), baixa o App Installer oficial da Microsoft e instala
        public static bool BootstrapWinget(Action<string> log)
        {
            log("winget not found. Downloading Microsoft's App Installer...");
            // Windows 10 LTSC / Server nao tem as dependencias do App Installer (VCLibs e UI.Xaml): instala antes, senao o Add-AppxPackage falha
            string ar = Arch();
            string[][] deps = {
                new string[] { "https://aka.ms/Microsoft.VCLibs." + ar + ".14.00.Desktop.appx", "BunoTunner-vclibs.appx" },
                new string[] { "https://github.com/microsoft/microsoft-ui-xaml/releases/download/v2.8.6/Microsoft.UI.Xaml.2.8." + ar + ".appx", "BunoTunner-uixaml.appx" } };
            foreach (string[] dp in deps)
            {
                string df = null;
                try
                {
                    df = PastaSegura.Arquivo(dp[1]);   // v1.59: pasta segura (antes %TEMP%)
                    Tls(); using (WebClient w = new WebClient()) { w.Headers[HttpRequestHeader.UserAgent] = "BunoTunner"; w.DownloadFile(dp[0], df); }
                    int dc; XFastRam.Run2("powershell.exe", "-NoProfile -NonInteractive -Command \"$ProgressPreference='SilentlyContinue'; Add-AppxPackage -Path '" + df + "'\"", 300000, out dc);
                }
                catch (Exception) { }   // ja instalada (versao igual ou maior) ou sem internet: segue e o passo seguinte diz se deu certo
                try { if (df != null) File.Delete(df); } catch (Exception) { }
            }
            string f;
            try { f = PastaSegura.Arquivo("BunoTunner-winget.msixbundle"); Tls(); using (WebClient w = new WebClient()) w.DownloadFile("https://aka.ms/getwinget", f); }
            catch (Exception ex) { log("Failed to download App Installer: " + ex.Message); return false; }
            int c; string o = XFastRam.Run2("powershell.exe", "-NoProfile -NonInteractive -Command \"$ProgressPreference='SilentlyContinue'; Add-AppxPackage -ForceApplicationShutdown -Path '" + f + "'\"", 300000, out c);
            try { File.Delete(f); } catch (Exception) { }
            if (c != 0) log("Could not install App Installer: " + Last(o));
            return FindWinget();
        }

        static string Last(string o)
        {
            string r = "";
            foreach (string ln0 in (o ?? "").Replace("\r", "\n").Split('\n'))
            {
                string ln = ln0.Trim();
                if (ln.Length < 3 || ln.IndexOf('█') >= 0 || ln.IndexOf('▒') >= 0 || ln.StartsWith("-") && ln.Length < 4 || ln == "\\" || ln == "|" || ln == "/") continue;
                r = ln;
            }
            return r.Length > 180 ? r.Substring(0, 180) : r;
        }

        static string Arch()
        {
            string a = (Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432") ?? Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE") ?? "").ToUpperInvariant();
            if (a == "ARM64") return "arm64";
            return Environment.Is64BitOperatingSystem ? "x64" : "x86";
        }

        // URL do .msi da versao mais recente do ArtCraft Launcher (API do GitHub; se falhar, usa o redirecionamento de /releases/latest)
        public static string ArtUrl(out string err) { string sha; return ArtUrl(out err, out sha); }
        // v1.59: tambem devolve o SHA-256 que o GitHub publica para o arquivo (quando a API responde)
        public static string ArtUrl(out string err, out string sha)
        {
            err = null; sha = null; string arch = Arch(); Tls();
            try
            {
                using (WebClient w = new WebClient())
                {
                    w.Headers[HttpRequestHeader.UserAgent] = "BunoTunner";
                    string j = w.DownloadString("https://api.github.com/repos/storytold/craft-launcher/releases?per_page=10");
                    System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(j, "\"browser_download_url\"\\s*:\\s*\"([^\"]+windows-" + arch + "\\.msi)\"");
                    if (m.Success)
                    {
                        string u = m.Groups[1].Value;
                        System.Text.RegularExpressions.Match d = System.Text.RegularExpressions.Regex.Match(j, "\"digest\"\\s*:\\s*\"sha256:([0-9a-fA-F]{64})\"[^{}]*?\"browser_download_url\"\\s*:\\s*\"" + System.Text.RegularExpressions.Regex.Escape(u) + "\"");
                        if (d.Success) sha = d.Groups[1].Value.ToLowerInvariant();
                        return u;
                    }
                }
            }
            catch (Exception) { }
            try
            {
                HttpWebRequest rq = Net.Req("https://github.com/storytold/craft-launcher/releases/latest", 30000);
                rq.AllowAutoRedirect = false;
                using (HttpWebResponse rs = (HttpWebResponse)rq.GetResponse())
                {
                    string loc = rs.Headers["Location"]; string tag = loc == null ? "" : loc.Substring(loc.LastIndexOf('/') + 1);
                    if (tag.Length > 0)
                    {
                        string ver = tag.TrimStart('v', 'V');
                        string url = "https://github.com/storytold/craft-launcher/releases/download/" + tag + "/artcraft-launcher-" + ver + "-windows-" + arch + ".msi";
                        HttpWebRequest h = Net.Req(url, 30000); h.Method = "HEAD";
                        using (HttpWebResponse hr = (HttpWebResponse)h.GetResponse()) { if ((int)hr.StatusCode == 200) return url; }
                    }
                }
            }
            catch (Exception ex) { err = ex.Message; Net.Close(ex); }
            if (err == null) err = "could not find the .msi file in the latest release";
            return null;
        }

        // v1.72: MultiSocial (github.com/Buno-o/MultiSocial): instalador da versao mais nova e o SHA-256 que o GitHub publica para ele. O instalador
        // nao tem assinatura digital: sem o SHA-256 nao da para conferir, e ai nao instala. Duas tentativas; se falhar, diz onde baixar a mao
        public const string MsUrl = "https://github.com/Buno-o/MultiSocial/releases/latest";
        public static string MsAsset(string json, out string sha)
        {
            sha = null;
            System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(json, "\"digest\"\\s*:\\s*\"sha256:([0-9a-fA-F]{64})\"[^{}]*?\"browser_download_url\"\\s*:\\s*\"(https://github\\.com/Buno-o/MultiSocial/releases/download/[^\"/]+/MultiSocial-Setup\\.exe)\"", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (!m.Success) return null;
            sha = m.Groups[1].Value.ToLowerInvariant(); return m.Groups[2].Value;
        }
        static string MsSetup(out string err, out string sha)
        {
            err = null; sha = null; Tls();
            for (int k = 0; k < 2 && !Stop; k++)
            {
                if (k > 0) System.Threading.Thread.Sleep(1500);
                try
                {
                    using (WebClient w = new WebClient())
                    {
                        w.Headers[HttpRequestHeader.UserAgent] = "BunoTunner";
                        string u = MsAsset(w.DownloadString("https://api.github.com/repos/Buno-o/MultiSocial/releases/latest"), out sha);
                        if (u != null) return u;
                        err = "the latest release has no installer with a published SHA-256";
                    }
                }
                catch (Exception ex) { err = ex.Message; Net.Close(ex); }
            }
            err = (err ?? "cancelled") + ". You can download it at " + MsUrl;
            return null;
        }

        // v1.72: baixa para a pasta segura, sem prender o botao Cancel (o instalador do MultiSocial tem ~120 MB). null = pronto; "" = cancelado
        static string Baixar(string url, string f)
        {
            Tls(); Exception er = null; bool can = false, parado = false; long ult = DateTime.UtcNow.Ticks, falta = 0;
            using (System.Threading.ManualResetEvent fim = new System.Threading.ManualResetEvent(false)) using (WebClient w = new WebClient())
            {
                w.Headers[HttpRequestHeader.UserAgent] = "BunoTunner";
                w.DownloadProgressChanged += delegate { System.Threading.Interlocked.Exchange(ref ult, DateTime.UtcNow.Ticks); };
                w.DownloadFileCompleted += delegate(object s, System.ComponentModel.AsyncCompletedEventArgs e) { er = e.Error; can = e.Cancelled; fim.Set(); };
                w.DownloadFileAsync(new Uri(url), f);
                while (!fim.WaitOne(200))
                {
                    if (!Stop && !parado && new TimeSpan(DateTime.UtcNow.Ticks - System.Threading.Interlocked.Read(ref ult)).TotalSeconds > 60) parado = true;
                    if (Stop || parado) w.CancelAsync();
                }
                // conexao cortada no meio: o WebClient as vezes diz que terminou; confere o tamanho que o servidor informou
                long tam; if (!can && er == null && w.ResponseHeaders != null && long.TryParse(w.ResponseHeaders["Content-Length"], out tam)) falta = tam - new FileInfo(f).Length;
            }
            if (!can && er == null && falta == 0) return null;
            try { File.Delete(f); } catch (Exception) { }
            return parado ? "the download stopped receiving data" : Stop ? "" : er != null ? er.Message : "the download was interrupted";
        }

        public static volatile bool Stop;   // v1.71: botao Cancel da janela
        static bool Stopping() { return Stop; }

        // confere (sem baixar nada) se o aplicativo existe na fonte; devolve null se ok ou o motivo
        public static string Check(App a)
        {
            if (a.Id == "@artcraft") { string err; return ArtUrl(out err) != null ? null : "ArtCraft: " + err; }
            if (a.Id == "@multisocial")
            {
                if (!Environment.Is64BitOperatingSystem) return "only for 64-bit Windows";
                string ic, e2, h2; if (AppDetect.Installed(a, out ic)) return null;
                return MsSetup(out e2, out h2) != null ? null : e2;
            }
            if (a.Id == "@exitlag" || a.Id == "@mfgsm" || a.Id == "@losslesscut") return null;
            int c; string o = XFastRam.Run2(wg, "show --id " + a.Id + " --exact --source winget --accept-source-agreements --disable-interactivity", 120000, out c, Stopping);
            return c == 0 ? null : "not found in winget" + (o.Length > 0 ? " (" + Last(o) + ")" : "");
        }

        // instala; devolve {"ok"|"already"|"erro", mensagem}
        public static string[] Install(App a)
        {
            int c;
            if (a.Id == "@exitlag")
            {
                // o ExitLag nao esta no winget: abre a pagina oficial de download
                try { Proc.Open("https://www.exitlag.com/download"); } catch (Exception ex) { return new string[] { "error", ex.Message }; }
                return new string[] { "site", "the official download page was opened in the browser; install from there" };
            }
            if (a.Id == "@mfgsm")
            {
                // v1.63: o MFG SUPER MOTION nao esta no winget e a licenca nao permite redistribuir: abre as versoes no GitHub oficial
                try { Proc.Open(MfgUrl); } catch (Exception ex) { return new string[] { "error", ex.Message }; }
                return new string[] { "site", "the releases page on the official GitHub was opened in the browser; download and install it there" };
            }
            if (a.Id == "@losslesscut")
            {
                try { Proc.Open(LosslessUrl); } catch (Exception ex) { return new string[] { "error", ex.Message }; }
                return new string[] { "site", "the author's releases page was opened in the browser; download it there" };
            }
            if (a.Id == "@artcraft")
            {
                string err, sha; string url = ArtUrl(out err, out sha);
                if (url == null) return new string[] { "error", err };
                string f;
                try
                {
                    f = PastaSegura.Arquivo("BunoTunner-" + Path.GetFileName(new Uri(url).LocalPath));   // v1.59: pasta segura (antes %TEMP%)
                    Tls(); using (WebClient w = new WebClient()) { w.Headers[HttpRequestHeader.UserAgent] = "BunoTunner"; w.DownloadFile(url, f); }
                }
                catch (Exception ex) { return new string[] { "error", "download failed: " + ex.Message }; }
                // v1.59: so instala (como administrador e em silencio) se a assinatura digital for valida ou o SHA-256 bater com o publicado no GitHub
                string who, st = Assinatura.Status(f, out who);
                bool conf = st == "Valid";
                if (!conf && sha != null) try { conf = Instalacao.Sha256(f) == sha; } catch (Exception) { }
                if (!conf)
                {
                    try { File.Delete(f); } catch (Exception) { }
                    return new string[] { "error", "the downloaded installer has no valid digital signature (" + (st.Length > 0 ? st : "?") + ") nor a published SHA-256 that matches; for safety it was not installed" };
                }
                string o2 = XFastRam.Run2("msiexec.exe", "/i \"" + f + "\" /qn /norestart", 1200000, out c, Stopping);
                if (c == XFastRam.Stopped) return new string[] { "stop", "" };   // o msiexec ainda usa o arquivo
                try { File.Delete(f); } catch (Exception) { }
                return c == 0 || c == 3010 ? new string[] { "ok", Path.GetFileName(url) } : new string[] { "error", "msiexec code " + c + (o2.Length > 0 ? ": " + Last(o2) : "") };
            }
            if (a.Id == "@multisocial")
            {
                // ja instalado: ele se atualiza sozinho, e o instalador em silencio fecharia o programa aberto
                string ic; if (AppDetect.Installed(a, out ic)) return new string[] { "already", "it updates itself" };
                string err, sha; string url = MsSetup(out err, out sha);
                if (url == null) return Stop ? new string[] { "stop", "nothing was installed" } : new string[] { "error", err };
                string f; try { f = PastaSegura.Arquivo("BunoTunner-MultiSocial-Setup.exe"); } catch (Exception ex) { return new string[] { "error", ex.Message }; }
                string d = Baixar(url, f);
                if (d != null) return d.Length == 0 ? new string[] { "stop", "nothing was installed" } : new string[] { "error", "download failed: " + d };
                bool same = false; try { same = Instalacao.Sha256(f) == sha; } catch (Exception) { }
                if (!same)
                {
                    try { File.Delete(f); } catch (Exception) { }
                    return new string[] { "error", "the downloaded installer does not match the SHA-256 published on GitHub; for safety it was not installed" };
                }
                // instalador NSIS do electron-builder: /S = em silencio, so para esta conta do Windows (ou onde ja estava), sem abrir o programa no fim
                string o3 = XFastRam.Run2(f, "/S", 1200000, out c, Stopping);
                if (c == XFastRam.Stopped) return new string[] { "stop", "" };   // o instalador ainda usa o arquivo
                try { File.Delete(f); } catch (Exception) { }
                if (c != 0) return new string[] { "error", "installer code " + c + (o3.Length > 0 ? ": " + Last(o3) : "") };
                AppDetect.LoadRegistry();
                if (!AppDetect.Installed(a, out ic)) return new string[] { "error", "the installer closed without installing. You can download it at " + MsUrl };
                string[] p = url.Split('/'); return new string[] { "ok", "MultiSocial " + p[p.Length - 2] };
            }
            // v1.70: sem instalador = para todas as contas (Arquivos de Programas\WinGet\Packages): o winget 1.30 recusa a pasta do usuario quando quem
            // pede e um programa aberto como administrador (0x8A15007D), e assim o atalho abre em qualquer conta
            string o = XFastRam.Run2(wg, "install --id " + a.Id + " --exact --source winget" + (a.Links != null ? " --scope machine" : "") + " --silent --accept-package-agreements --accept-source-agreements --disable-interactivity", 1800000, out c, Stopping);
            if (c == XFastRam.Stopped) return new string[] { "stop", "" };
            if (c == 0) return new string[] { "ok", "" };
            // v1.71: ja existe na pasta desta conta (instalado antes, sem ser "para todas as contas"): o winget nao a atualiza a pedido de um
            // programa aberto como administrador. Nao e falha nem ganha copia: o atalho aponta para o que ja esta la
            if (a.Links != null && c == unchecked((int)0x8A15007D) && AppLinks.Folder(a.Id) != null)
                return new string[] { "already", "in the folder of this Windows account (winget only updates it from a program that is not running as administrator)" };
            if (c == unchecked((int)0x8A150061) || c == unchecked((int)0x8A15002B)) return new string[] { "already", "" };
            if (c == unchecked((int)0x8A15010D)) return new string[] { "already", "another version of this program is already installed" };   // v1.75
            return new string[] { "error", "winget code 0x" + c.ToString("X8") + (o.Length > 0 ? ": " + Last(o) : "") };
        }
    }

    // ---------- deteccao de programas instalados (registro + "winget export") e logos ----------
    static class AppDetect
    {
        public static readonly object Lk = new object();
        static List<KeyValuePair<string, string>> reg;   // DisplayName, DisplayIcon
        static HashSet<string> wgIds;
        static readonly HashSet<string> novos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // v1.71: instalados agora, ate o winget ser consultado de novo
        public static void Added(string id) { lock (Lk) novos.Add(id); }
        public static void LoadRegistry()
        {
            List<KeyValuePair<string, string>> l = new List<KeyValuePair<string, string>>();
            string sub = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
            foreach (RegistryHive hv in new RegistryHive[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
                foreach (RegistryView vw in new RegistryView[] { RegistryView.Registry64, RegistryView.Registry32 })
                {
                    try
                    {
                        using (RegistryKey b = RegistryKey.OpenBaseKey(hv, vw))
                        using (RegistryKey k = b.OpenSubKey(sub))
                        {
                            if (k == null) continue;
                            foreach (string n in k.GetSubKeyNames())
                                try
                                {
                                    using (RegistryKey e = k.OpenSubKey(n))
                                    {
                                        string dn = e == null ? null : e.GetValue("DisplayName") as string;
                                        if (string.IsNullOrEmpty(dn)) continue;
                                        if ((e.GetValue("SystemComponent") as int?) == 1 && dn.IndexOf("Visual C++", StringComparison.OrdinalIgnoreCase) < 0) continue;
                                        l.Add(new KeyValuePair<string, string>(dn, e.GetValue("DisplayIcon") as string ?? ""));
                                    }
                                }
                                catch (Exception) { }
                        }
                    }
                    catch (Exception) { }
                }
            lock (Lk) reg = l;
        }
        // pacotes que o winget reconhece como instalados (IDs exatos). Pode levar alguns segundos: roda em segundo plano
        public static void LoadWinget()
        {
            if (!AppInstaller.FindWinget()) return;
            List<string> antes; lock (Lk) antes = new List<string>(novos);
            string f = Path.Combine(Path.GetTempPath(), "BunoTunner-winget-export.json");
            try
            {
                int c; AppInstaller.Wg("export -o \"" + f + "\" --accept-source-agreements --disable-interactivity", 90000, out c);
                if (!File.Exists(f)) return;
                HashSet<string> s = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (Match m in Regex.Matches(File.ReadAllText(f), "\"PackageIdentifier\"\\s*:\\s*\"([^\"]+)\"")) s.Add(m.Groups[1].Value);
                lock (Lk) { wgIds = s; foreach (string id in antes) novos.Remove(id); }
            }
            catch (Exception) { }
            finally { try { File.Delete(f); } catch (Exception) { } }
        }
        // instalado? (devolve o caminho do icone do programa, se o registro tiver)
        public static bool Installed(AppInstaller.App a, out string icon)
        {
            icon = null;
            lock (Lk)
            {
                if (wgIds != null && !a.Id.StartsWith("@") && wgIds.Contains(a.Id)) { FindIcon(a, out icon); return true; }
                if (novos.Contains(a.Id)) { FindIcon(a, out icon); return true; }
                return FindIcon(a, out icon);
            }
        }
        static bool FindIcon(AppInstaller.App a, out string icon)
        {
            icon = null;
            if (reg == null || string.IsNullOrEmpty(a.Match)) return false;
            try
            {
                Regex rx = new Regex(a.Match, RegexOptions.IgnoreCase);
                foreach (KeyValuePair<string, string> kv in reg)
                    if (rx.IsMatch(kv.Key)) { icon = kv.Value; return true; }
            }
            catch (Exception) { }
            return false;
        }
    }

    static class AppIcons
    {
        // logos embutidos (PNG 32x32 em src/Recursos/Apps/<nome>.png), de pacotes de icones de uso livre (Simple Icons / Iconify Logos, CC0)
        static Dictionary<string, Bitmap> mem = new Dictionary<string, Bitmap>();
        static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"BunoTunner\icons"); } }
        static string Safe(string n) { foreach (char c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_'); return n; }
        public static Bitmap Embedded(string name)
        {
            lock (mem)
            {
                Bitmap b; if (mem.TryGetValue(name, out b)) return b;
                b = Res.Image("Apps." + name + ".png");   // v1.59: a imagem lida e liberada (antes ficava uma copia presa a cada logo)
                mem[name] = b; return b;
            }
        }
        // v1.59: so confere se o icone baixado existe (antes abria a imagem e nao liberava)
        public static bool HasCached(string name)
        {
            try { return File.Exists(Path.Combine(Dir, Safe(name) + ".png")); } catch (Exception) { return false; }
        }
        public static Bitmap Cached(string name)
        {
            try
            {
                string f = Path.Combine(Dir, Safe(name) + ".png");
                if (File.Exists(f)) using (FileStream s = File.OpenRead(f)) using (Image im = Image.FromStream(s)) return new Bitmap(im);
            }
            catch (Exception) { }
            return null;
        }
        public static void Save(string name, Bitmap b)
        {
            try { Directory.CreateDirectory(Dir); b.Save(Path.Combine(Dir, Safe(name) + ".png"), System.Drawing.Imaging.ImageFormat.Png); } catch (Exception) { }
        }
        // icone do proprio programa instalado (DisplayIcon do registro: "caminho.exe,0")
        public static Bitmap FromProgram(string displayIcon)
        {
            if (string.IsNullOrEmpty(displayIcon)) return null;
            try
            {
                string p = displayIcon.Trim().Trim('"'); int c = p.LastIndexOf(','); if (c > 2 && !File.Exists(p)) p = p.Substring(0, c).Trim().Trim('"');
                if (!File.Exists(p)) return null;
                if (p.EndsWith(".ico", StringComparison.OrdinalIgnoreCase)) using (Icon ic = new Icon(p, 32, 32)) return ic.ToBitmap();
                using (Icon ic = Icon.ExtractAssociatedIcon(p)) return ic == null ? null : ic.ToBitmap();
            }
            catch (Exception) { return null; }
        }
        public static Bitmap Download(string site)
        {
            if (string.IsNullOrEmpty(site)) return null;
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch (Exception) { }
            int sl = site.IndexOf('/'); string host = sl > 0 ? site.Substring(0, sl) : site;
            string[] urls = {
                "https://t3.gstatic.com/faviconV2?client=SOCIAL&type=FAVICON&fallback_opts=TYPE,SIZE,URL&url=https://" + site + "&size=128",
                "https://" + host + "/apple-touch-icon.png",
                "https://www.google.com/s2/favicons?sz=128&domain_url=https://" + site + "/",
                "https://icons.duckduckgo.com/ip3/" + host + ".ico" };
            Bitmap best = null;
            foreach (string u in urls)
            {
                try
                {
                    byte[] data; using (WebClient w = new WebClient()) { w.Headers[HttpRequestHeader.UserAgent] = "Mozilla/5.0"; data = w.DownloadData(u); }
                    Bitmap bm = Decode(data);
                    if (bm != null && bm.Width >= 16 && (best == null || bm.Width > best.Width)) { if (best != null) best.Dispose(); best = bm; } else if (bm != null) bm.Dispose();
                    if (best != null && best.Width >= 64) break;
                }
                catch (Exception) { }
            }
            if (best == null) return null;
            Bitmap o = Scale(best, 32); best.Dispose(); return o;
        }
        static Bitmap Decode(byte[] data)
        {
            if (data == null || data.Length < 16) return null;
            try
            {
                using (MemoryStream ms = new MemoryStream(data))
                {
                    if (data[0] == 0 && data[1] == 0 && data[2] == 1 && data[3] == 0) using (Icon ic = new Icon(ms, new Size(256, 256))) return new Bitmap(ic.ToBitmap());
                    using (Image im = Image.FromStream(ms)) return new Bitmap(im);
                }
            }
            catch (Exception) { return null; }
        }
        public static Bitmap Scale(Bitmap src, int s)
        {
            Bitmap o = new Bitmap(s, s, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(o))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.SmoothingMode = SmoothingMode.HighQuality;
                float k = Math.Min((float)s / src.Width, (float)s / src.Height); float w = src.Width * k, h = src.Height * k;
                g.DrawImage(src, (s - w) / 2f, (s - h) / 2f, w, h);
            }
            return o;
        }
        public static Bitmap Letter(string name, int s)
        {
            Bitmap b = new Bitmap(s, s);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; int h = 0; foreach (char ch in name) h = h * 31 + ch;
                Color c = Color.FromArgb(70 + Math.Abs(h) % 120, 70 + Math.Abs(h / 7) % 120, 70 + Math.Abs(h / 13) % 120);
                using (SolidBrush sb = new SolidBrush(c)) g.FillEllipse(sb, 0, 0, s - 1, s - 1);
                using (Font f = new Font(Xp.UiBold.FontFamily, s * 0.42f, FontStyle.Bold, GraphicsUnit.Pixel))
                    TextRenderer.DrawText(g, name.Substring(0, 1).ToUpperInvariant(), f, new Rectangle(0, 0, s, s), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
            return b;
        }
    }

    // cartao de um aplicativo: caixinha, logo, nome, descricao e selo (Instalado / Site oficial / GitHub)
    class AppTile : Control
    {
        public AppInstaller.App App; public bool Checked, Inst, Busy; public Bitmap Logo; bool hot;
        public event EventHandler CheckedChanged;
        public AppTile(AppInstaller.App a)
        {
            App = a; SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.StandardDoubleClick, false);   // v1.71: o 2o clique rapido tambem conta
            Height = 46; Cursor = Cursors.Hand;
        }
        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && !Busy) { Checked = !Checked; Invalidate(); EventHandler h = CheckedChanged; if (h != null) h(this, EventArgs.Empty); }
            base.OnMouseClick(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            Color bg = Checked ? Xp.SelA : Xp.EditBg, bd = Checked ? Xp.SelB : (hot ? Xp.Hot : Xp.GroupLine);
            using (GraphicsPath gp = Xp.Round(r, 4))
            {
                using (SolidBrush b = new SolidBrush(bg)) g.FillPath(b, gp);
                using (Pen p = new Pen(bd)) g.DrawPath(p, gp);
            }
            // caixinha
            Rectangle cb = new Rectangle(7, (Height - 13) / 2, 13, 13);
            using (LinearGradientBrush lb = new LinearGradientBrush(cb, Xp.OptA, Xp.OptB, 45f)) g.FillRectangle(lb, cb);
            using (Pen p = new Pen(Xp.OptBorder)) g.DrawRectangle(p, cb);
            if (Checked) using (Pen p = new Pen(Xp.OptMark, 2f)) g.DrawLines(p, new Point[] { new Point(cb.X + 3, cb.Y + 6), new Point(cb.X + 5, cb.Y + 9), new Point(cb.X + 10, cb.Y + 3) });
            // logo
            Bitmap lg = Logo; if (lg != null) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(lg, 27, (Height - 28) / 2, 28, 28); }
            int tx = 62, tw = Width - tx - 6;
            string tag = Inst ? "Installed" : App.Id == "@exitlag" || App.Id == "@losslesscut" ? "Official site" : App.Id == "@artcraft" || App.Id == "@mfgsm" || App.Id == "@multisocial" ? "GitHub" : null;
            int tagW = 0;
            using (Font nf = new Font(Xp.UiBold.FontFamily, Xp.UiBold.Size, FontStyle.Bold))
            {
                Size ns = TextRenderer.MeasureText(g, App.Name, nf, new Size(tw, 20), TextFormatFlags.NoPadding);
                int nameW = Math.Min(ns.Width, tw);
                if (tag != null)
                {
                    using (Font tf = new Font(Xp.Ui.FontFamily, Math.Max(6f, Xp.Ui.Size - 1.2f)))
                    {
                        Size ts = TextRenderer.MeasureText(tag, tf); tagW = ts.Width + 6;
                        nameW = Math.Min(nameW, tw - tagW - 4);
                        Rectangle tr = new Rectangle(tx + nameW + 5, 7, tagW, 15);
                        Color tc = Inst ? Xp.Good : Color.FromArgb(150, 95, 0);
                        using (GraphicsPath tp = Xp.Round(tr, 7)) { using (SolidBrush tb = new SolidBrush(Color.FromArgb(30, tc))) g.FillPath(tb, tp); using (Pen p = new Pen(Color.FromArgb(150, tc))) g.DrawPath(p, tp); }
                        TextRenderer.DrawText(g, tag, tf, tr, tc, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    }
                }
                TextRenderer.DrawText(g, App.Name, nf, new Rectangle(tx, 6, nameW, 18), Xp.Text, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter);
            }
            TextRenderer.DrawText(g, App.Desc, Xp.Ui, new Rectangle(tx, 24, tw, 16), Xp.Dim, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
    }

    // item da lista de categorias (painel azul da esquerda)
    class CatItem : Control
    {
        public string Key, Caption; public int Count; public bool Sel; bool hot;
        protected override void OnClick(EventArgs e) { if (Clique.Ok(e)) base.OnClick(e); }   // v1.71
        public CatItem() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true); BackColor = Color.Transparent; Height = 22; Cursor = Cursors.Hand; }
        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            if (Sel) using (GraphicsPath gp = Xp.Round(r, 3)) { using (SolidBrush b = new SolidBrush(Xp.EditBg)) g.FillPath(b, gp); using (Pen p = new Pen(Xp.SelB)) g.DrawPath(p, gp); }
            Font f = Sel ? Xp.UiBold : Xp.Ui;
            Color c = Sel ? Xp.GroupText : (Xp.Dark ? Xp.PaneText : Xp.GroupText);
            TextRenderer.DrawText(g, Caption, f, new Rectangle(6, 0, Width - 40, Height), c, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, Count.ToString(), Xp.Ui, new Rectangle(Width - 34, 0, 28, Height), Xp.Dim, TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.NoPadding);
            if (hot && !Sel) using (Pen p = new Pen(Color.FromArgb(120, Xp.SelB))) g.DrawLine(p, 6, Height - 2, Width - 8, Height - 2);
        }
    }

    class AppInstallForm : XpForm
    {
        AppInstaller.App[] apps; List<AppTile> tiles = new List<AppTile>(); Dictionary<string, Label> heads = new Dictionary<string, Label>();
        List<CatItem> cats = new List<CatItem>(); string catSel = "*"; readonly ToolTip tip = new ToolTip();
        Panel area, catBox; XpText txtFind; XpOption chkNot; XpButton bInst, bCancel, bAll, bNone; Label lblSt, lblCount, lnkLog; ProgressBar pb; TextBox log; bool busy, logOpen;
        [DllImport("user32.dll")] static extern IntPtr GetSystemMenu(IntPtr h, bool revert);
        [DllImport("user32.dll")] static extern bool EnableMenuItem(IntPtr m, uint id, uint flags);

        public AppInstallForm()
        {
            Text = "Install applications"; Size = new Size(900, 680); StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false;
            Panel body = new Panel(); body.Dock = DockStyle.Fill; Controls.Add(body);
            apps = (AppInstaller.App[])AppInstaller.Apps.Clone();
            Array.Sort(apps, delegate(AppInstaller.App x, AppInstaller.App y)
            {
                int cx = Array.IndexOf(AppInstaller.Cats, x.Cat), cy = Array.IndexOf(AppInstaller.Cats, y.Cat);
                return cx != cy ? cx.CompareTo(cy) : string.Compare(x.Name, y.Name, StringComparison.OrdinalIgnoreCase);
            });
            // barra de cima
            UI.Lbl(body, "Search:", 8, 12, Xp.UiBold);
            txtFind = UI.Txt(body, 62, 8, 220, "");
            txtFind.Box.TextChanged += delegate { Relayout(); };
            chkNot = UI.Opt(body, "Show only not installed", 296, 11, 200, false);
            chkNot.CheckedChanged += delegate { Relayout(); };
            bAll = UI.Btn(body, "Check visible", 504, 7, 110, delegate { foreach (AppTile t in tiles) if (t.Visible && !t.Inst) { t.Checked = true; t.Invalidate(); } Counts(); });
            bNone = UI.Btn(body, "Clear all", 620, 7, 116, delegate { foreach (AppTile t in tiles) { t.Checked = false; t.Invalidate(); } Counts(); });
            lblCount = UI.Lbl(body, "", 744, 12, Xp.UiBold, Xp.GroupText); lblCount.AutoSize = false; lblCount.SetBounds(744, 12, 136, 18); lblCount.TextAlign = ContentAlignment.TopRight;
            // categorias
            GradPane tp = new GradPane(); tp.SetBounds(8, 40, 196, 486); body.Controls.Add(tp);
            catBox = new Panel(); catBox.SetBounds(6, 6, 184, 474); catBox.BackColor = Xp.EditBg; tp.Controls.Add(catBox);
            UI.Lbl(catBox, "Categories", 8, 6, Xp.UiBold, Xp.GroupText);
            int cy0 = 30;
            List<string[]> cl = new List<string[]> { new string[] { "*", "All" }, new string[] { "@chk", "Checked" }, new string[] { "@inst", "Installed" }, null };
            foreach (string c in AppInstaller.Cats) cl.Add(new string[] { c, c });
            foreach (string[] c in cl)
            {
                if (c == null) { RuleLine ln = new RuleLine(); ln.SetBounds(8, cy0 + 4, 168, 2); catBox.Controls.Add(ln); cy0 += 12; continue; }
                CatItem ci = new CatItem(); ci.Key = c[0]; ci.Caption = c[1]; ci.SetBounds(4, cy0, 176, 22); ci.Sel = c[0] == "*";
                ci.Click += delegate(object o, EventArgs e) { catSel = ((CatItem)o).Key; foreach (CatItem x in cats) { x.Sel = x.Key == catSel; x.Invalidate(); } area.AutoScrollPosition = Point.Empty; Relayout(); };
                catBox.Controls.Add(ci); cats.Add(ci); cy0 += 24;
            }
            // cartoes
            area = new Panel(); area.SetBounds(212, 40, 668, 486); area.AutoScroll = true; area.BackColor = Xp.EditBg; area.BorderStyle = BorderStyle.FixedSingle; body.Controls.Add(area);
            UI.DoubleBuffer(area);
            foreach (string c in AppInstaller.Cats)
            {
                Label h = new Label(); h.AutoSize = false; h.Font = Xp.UiBold; h.ForeColor = Xp.GroupText; h.BackColor = Color.Transparent; h.Height = 20; h.Tag = c;
                area.Controls.Add(h); heads[c] = h;
            }
            foreach (AppInstaller.App a in apps)
            {
                AppTile t = new AppTile(a); t.Logo = AppIcons.Embedded(a.Name) ?? AppIcons.Cached(a.Name) ?? AppIcons.Letter(a.Name, 28);
                t.CheckedChanged += delegate { Counts(); };
                if (a.Tip.Length > 0) tip.SetToolTip(t, a.Tip);   // v1.70
                area.Controls.Add(t); tiles.Add(t);
            }
            // base
            lblSt = UI.Lbl(body, "Ready. Check the applications and click Install.", 8, 536, Xp.UiBold, Xp.GroupText); lblSt.AutoSize = false; lblSt.AutoEllipsis = true; lblSt.SetBounds(8, 536, 360, 18);
            pb = new ProgressBar(); pb.SetBounds(374, 535, 506, 16); body.Controls.Add(pb);
            lnkLog = UI.Lbl(body, "▸ Show details (log)", 8, 566, Xp.Ui, Xp.GroupText); lnkLog.Cursor = Cursors.Hand; lnkLog.Font = new Font(Xp.Ui, FontStyle.Underline);
            lnkLog.Click += delegate(object o, EventArgs e) { if (Clique.Ok(e)) ToggleLog(); };
            UI.Lbl(body, "Installed with Microsoft's winget (official repository). Internet required.", 170, 566, Xp.Ui, Xp.Dim);
            log = new TextBox(); log.Multiline = true; log.ReadOnly = true; log.ScrollBars = ScrollBars.Vertical; log.Visible = false;
            log.Font = new Font("Consolas", 8.5f); log.BackColor = Xp.EditBg; log.ForeColor = Xp.Text; body.Controls.Add(log);
            bInst = UI.Btn(body, "Install", 676, 590, 110, delegate { Go(); }); bInst.Height = 26;
            bCancel = UI.Btn(body, "Close", 792, 590, 88, delegate { if (busy) StopNow(); else Close(); }); bCancel.Height = 26;
            FormClosing += delegate(object o, FormClosingEventArgs e) { if (busy) e.Cancel = true; };
            Shown += delegate { Relayout(); Counts(); LoadState(); };
            area.Resize += delegate { Relayout(); };
        }
        protected override void OnMinimizeClick() { if (!busy) base.OnMinimizeClick(); }

        void ToggleLog()
        {
            logOpen = !logOpen;
            lnkLog.Text = (logOpen ? "▾ Hide details (log)" : "▸ Show details (log)");
            if (logOpen) { area.Height = 486 - 136; log.SetBounds(212, area.Bottom + 6, 668, 130); log.Visible = true; log.BringToFront(); }
            else { log.Visible = false; area.Height = 486; }
            Relayout();
        }

        bool Visible1(AppTile t)
        {
            string f = txtFind.Text.Trim();
            if (f.Length > 0 && t.App.Name.IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0 && t.App.Desc.IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0 && t.App.Tip.IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0) return false;
            if (chkNot.Checked && t.Inst) return false;
            if (catSel == "@chk") return t.Checked;
            if (catSel == "@inst") return t.Inst;
            return catSel == "*" || t.App.Cat == catSel;
        }
        void Relayout()
        {
            if (area == null) return;
            area.SuspendLayout();
            Point sp = area.AutoScrollPosition;
            // v1.70: ja desconta a barra de rolagem quando a lista nao cabe (a 3a coluna ficava cortada, com uma barra horizontal embaixo)
            const int col = 3; int alt = 8;
            foreach (string c in AppInstaller.Cats) { int k = 0; foreach (AppTile t in tiles) if (t.App.Cat == c && Visible1(t)) k++; if (k > 0) alt += 28 + ((k + col - 1) / col) * 52; }
            int w = area.Width - 2 - (alt > area.Height - 2 ? SystemInformation.VerticalScrollBarWidth : 0) - 12, tw = (w - (col - 1) * 6) / col, y = 4;
            foreach (Label h in heads.Values) h.Visible = false;
            foreach (string c in AppInstaller.Cats)
            {
                List<AppTile> vis = new List<AppTile>();
                foreach (AppTile t in tiles) if (t.App.Cat == c) { bool v = Visible1(t); t.Visible = v; if (v) vis.Add(t); }
                if (vis.Count == 0) continue;
                Label h = heads[c]; h.Text = c + "  (" + vis.Count + ")"; h.SetBounds(6 + sp.X, y + sp.Y, w, 20); h.Visible = true; y += 24;
                for (int i = 0; i < vis.Count; i++)
                {
                    vis[i].SetBounds(6 + (i % col) * (tw + 6) + sp.X, y + (i / col) * 52 + sp.Y, tw, 46);
                }
                y += ((vis.Count + col - 1) / col) * 52 + 4;
            }
            area.AutoScrollMinSize = new Size(0, y + 4);
            area.ResumeLayout();
            int n = 0; foreach (AppTile t in tiles) if (t.Visible) n++;
            foreach (CatItem ci in cats) { int k = 0; foreach (AppTile t in tiles) if (ci.Key == "*" || (ci.Key == "@chk" ? t.Checked : ci.Key == "@inst" ? t.Inst : t.App.Cat == ci.Key)) k++; if (ci.Count != k) { ci.Count = k; ci.Invalidate(); } }
        }
        void Counts()
        {
            int n = 0; foreach (AppTile t in tiles) if (t.Checked) n++;
            lblCount.Text = n + " checked";
            bInst.Text = "Install" + (n > 0 ? " (" + n + ")" : "");
            foreach (CatItem ci in cats) if (ci.Key == "@chk" && ci.Count != n) { ci.Count = n; ci.Invalidate(); }
            if (catSel == "@chk") Relayout();
        }

        // em segundo plano: quais ja estao instalados (registro na hora; winget em seguida) e os logos que faltam
        void LoadState()
        {
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try { AppDetect.LoadRegistry(); } catch (Exception) { }
                Mark();
                // v1.70: ao mesmo tempo que os logos (com mais aplicativos, na primeira vez o selo "Installed" do winget esperava todos baixarem)
                System.Threading.ThreadPool.QueueUserWorkItem(delegate { try { AppDetect.LoadWinget(); } catch (Exception) { } Mark(); });
                try { AppLinks.Refresh(); } catch (Exception) { }
                try
                {
                    foreach (AppTile t in tiles.ToArray())
                    {
                        if (AppIcons.Embedded(t.App.Name) != null || AppIcons.HasCached(t.App.Name)) continue;
                        string ip; AppDetect.Installed(t.App, out ip);
                        Bitmap b = AppIcons.FromProgram(ip);
                        if (b != null) { Bitmap s = AppIcons.Scale(b, 32); b.Dispose(); Set(t, s, false); continue; }
                        b = AppIcons.Download(t.App.Site);
                        if (b != null) { AppIcons.Save(t.App.Name, b); Set(t, b, false); }
                    }
                }
                catch (Exception) { }
            });
        }
        void Set(AppTile t, Bitmap b, bool x) { try { BeginInvoke(new Action(delegate { if (!IsDisposed) { t.Logo = b; t.Invalidate(); } })); } catch (Exception) { } }
        void Mark()
        {
            Dictionary<AppTile, bool> st = new Dictionary<AppTile, bool>();
            foreach (AppTile t in tiles.ToArray()) { string ip; st[t] = AppDetect.Installed(t.App, out ip); }
            try { BeginInvoke(new Action(delegate { if (IsDisposed) return; foreach (KeyValuePair<AppTile, bool> kv in st) if (kv.Key.Inst != kv.Value) { kv.Key.Inst = kv.Value; kv.Key.Invalidate(); } Relayout(); })); } catch (Exception) { }
        }

        // v1.71: um instalador travado prendia a janela por ate 30 minutos. Cancel para de esperar e nao comeca os proximos; o instalador
        // que ja abriu nao e fechado a forca (deixaria o programa pela metade)
        void StopNow()
        {
            AppInstaller.Stop = true; bCancel.Enabled = false; bCancel.Text = "Stopping...";
            Status("Stopping: the remaining applications will not be installed.");
        }

        void Log(string s) { try { BeginInvoke(new Action(delegate { log.AppendText(s + "\r\n"); })); } catch (Exception) { } }
        void Status(string s) { try { BeginInvoke(new Action(delegate { lblSt.Text = s; })); } catch (Exception) { } }
        void SetBusy(bool b)
        {
            busy = b; bInst.Enabled = !b; bCancel.Enabled = true; bCancel.Text = b ? "Cancel" : "Close"; if (b) AppInstaller.Stop = false; bAll.Enabled = !b; bNone.Enabled = !b;
            foreach (AppTile t in tiles) t.Busy = b;
            try { EnableMenuItem(GetSystemMenu(Handle, false), 0xF060, b ? 0x1u : 0x0u); } catch (Exception) { }   // SC_CLOSE cinza enquanto instala
            Invalidate();
        }

        void Go()
        {
            List<AppInstaller.App> sel = new List<AppInstaller.App>();
            foreach (AppTile t in tiles) if (t.Checked) sel.Add(t.App);
            if (sel.Count == 0) { MessageBox.Show(this, "Tick at least one application.", "Install applications"); return; }
            if (!logOpen) ToggleLog();
            log.Clear(); pb.Value = 0; pb.Maximum = sel.Count; SetBusy(true);
            System.Threading.ThreadPool.QueueUserWorkItem(delegate { Work(sel); });
        }

        void Work(List<AppInstaller.App> sel)
        {
            int ok = 0, ja = 0, bad = 0, site = 0, no = 0; HashSet<AppInstaller.App> done = new HashSet<AppInstaller.App>();
            try
            {
                Status("Checking the install method (winget)...");
                bool needWg = false; foreach (AppInstaller.App a in sel) if (!a.Id.StartsWith("@")) needWg = true;
                if (needWg && !AppInstaller.FindWinget())
                {
                    if (!AppInstaller.BootstrapWinget(delegate(string s) { Log(s); }))
                    {
                        Log("winget is not available on this Windows and I could not install it. Update \"App Installer\" in the Microsoft Store and try again.");
                        Status("Failed: winget unavailable.");
                        try { BeginInvoke(new Action(delegate { SetBusy(false); })); } catch (Exception) { }
                        return;
                    }
                }
                Log("Method OK: " + (needWg ? "winget" : "GitHub / official site") + ". Checking whether the apps exist in the source...");
                List<AppInstaller.App> okList = new List<AppInstaller.App>();
                foreach (AppInstaller.App a in sel)
                {
                    if (AppInstaller.Stop) break;
                    Status("Checking: " + a.Name);
                    string why = AppInstaller.Check(a);
                    if (AppInstaller.Stop) break;
                    if (why == null) okList.Add(a); else { bad++; Log("[unavailable] " + a.Name + ": " + why); try { BeginInvoke(new Action(delegate { pb.Value = Math.Min(pb.Maximum, pb.Value + 1); })); } catch (Exception) { } }
                }
                int n = 0;
                if (AppInstaller.Stop) { no = sel.Count - bad; okList.Clear(); Log("[cancelled] Nothing was installed."); }
                foreach (AppInstaller.App a in okList)
                {
                    if (AppInstaller.Stop) { no++; Log("[cancelled] " + a.Name + ": not started"); continue; }
                    n++; Status("Installing " + n + "/" + okList.Count + ": " + a.Name + "  (" + "may take a while)");
                    string[] r = AppInstaller.Install(a);
                    if (r[0] == "ok") { ok++; Log("[ok] " + a.Name + (r[1].Length > 0 ? " - " + r[1] : "")); }
                    else if (r[0] == "already") { ja++; Log("[already installed] " + a.Name + (r[1].Length > 0 ? " - " + r[1] : "")); }
                    else if (r[0] == "stop") { no++; Log("[cancelled] " + a.Name + ": " + (r[1].Length > 0 ? r[1] : "BunoTunner stopped waiting. Its installer was not closed and may still be running.")); continue; }
                    else if (r[0] == "site") { site++; Log("[official site] " + a.Name + ": " + r[1]); }
                    else { bad++; Log("[error] " + a.Name + ": " + r[1]); }
                    if (r[0] != "error") done.Add(a);
                    if (r[0] == "ok" || r[0] == "already") AppDetect.Added(a.Id);
                    if (a.Links != null && (r[0] == "ok" || r[0] == "already")) foreach (string l in AppLinks.Create(a)) Log("     " + l);   // v1.70
                    try { BeginInvoke(new Action(delegate { pb.Value = Math.Min(pb.Maximum, pb.Value + 1); })); } catch (Exception) { }
                }
                Status((no > 0 ? "Cancelled: " : "Done: ") + ok + " installed" + ", " + ja + " already installed" + ", " + bad + " failed" + (site > 0 ? ", " + site + " via official site" : "") + (no > 0 ? ", " + no + " not installed" : "") + ".");
            }
            catch (Exception ex) { Log("Error: " + ex.Message); Status("Failed: " + ex.Message); }
            try { AppDetect.LoadRegistry(); } catch (Exception) { }
            Mark();
            try { BeginInvoke(new Action(delegate { SetBusy(false); pb.Value = pb.Maximum; foreach (AppTile t in tiles) if (done.Contains(t.App)) { t.Checked = false; t.Invalidate(); } Counts(); })); } catch (Exception) { }   // v1.71: os que falharam continuam marcados
        }
    }
}
