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
    // ---------- instalador de aplicativos (winget; o ArtCraft Launcher vem direto do GitHub) ----------
    static class AppInstaller
    {
        public class App
        {
            public string Name, Id, Cat, Desc, Site, Match;
            public App(string n, string id, string cat, string desc, string site, string match) { Name = n; Id = id; Cat = cat; Desc = desc; Site = site; Match = match; }
        }
        public static readonly string[] Cats = { "Navegadores", "Jogos e launchers", "Comunicação", "Áudio, vídeo e streaming", "Imagem e 3D", "Hardware e testes", "Utilitários", "Escritório", "Acesso remoto e rede", "Desenvolvimento e IA", "Componentes do Windows" };
        // Id "@artcraft" = MSI da ultima versao no GitHub; "@exitlag" = nao esta no winget: abre o site oficial;
        // "@mfgsm" (v1.63) = nao esta no winget e a licenca (PolyForm Strict) nao permite redistribuir: abre a pagina de versoes no GitHub oficial;
        // os demais sao ids do winget (repositorio oficial, fonte "winget"), conferidos no microsoft/winget-pkgs
        public static readonly App[] Apps = {
            new App("Brave", "Brave.Brave", "Navegadores", "Navegador com bloqueador de anúncios", "", "^Brave"),
            new App("Chrome", "Google.Chrome", "Navegadores", "Navegador do Google", "", "^Google Chrome"),
            new App("Firefox", "Mozilla.Firefox", "Navegadores", "Navegador da Mozilla", "", "^Mozilla Firefox"),
            new App("Opera GX", "Opera.OperaGX", "Navegadores", "Navegador para gamers", "", "Opera GX"),
            new App("Vivaldi", "Vivaldi.Vivaldi", "Navegadores", "Navegador muito personalizável", "", "^Vivaldi"),
            new App("Tor Browser", "TorProject.TorBrowser", "Navegadores", "Navegação anônima", "", "Tor Browser"),
            new App("Steam", "Valve.Steam", "Jogos e launchers", "Loja e biblioteca de jogos", "", "^Steam$"),
            new App("Epic Games", "EpicGames.EpicGamesLauncher", "Jogos e launchers", "Loja da Epic (jogos grátis toda semana)", "", "Epic Games Launcher"),
            new App("EA app", "ElectronicArts.EADesktop", "Jogos e launchers", "Jogos da EA (FC, Battlefield...)", "", "^EA app"),
            new App("Ubisoft Connect", "Ubisoft.Connect", "Jogos e launchers", "Jogos da Ubisoft", "", "Ubisoft Connect"),
            new App("GOG Galaxy", "GOG.Galaxy", "Jogos e launchers", "Jogos sem DRM da GOG", "", "GOG GALAXY"),
            new App("Battle.net", "Blizzard.BattleNet", "Jogos e launchers", "Jogos da Blizzard", "", "Battle\\.net"),
            new App("Rockstar Launcher", "RockstarGames.Launcher", "Jogos e launchers", "GTA V, Red Dead...", "", "Rockstar Games Launcher"),
            new App("Amazon Games", "Amazon.Games", "Jogos e launchers", "Jogos do Prime Gaming", "gaming.amazon.com", "Amazon Games"),
            new App("Playnite", "Playnite.Playnite", "Jogos e launchers", "Junta todas as bibliotecas num lugar", "playnite.link", "^Playnite"),
            new App("Heroic", "HeroicGamesLauncher.HeroicGamesLauncher", "Jogos e launchers", "Epic/GOG/Amazon em um launcher leve", "", "^Heroic"),
            new App("Discord", "Discord.Discord", "Comunicação", "Chat de voz e texto", "", "^Discord"),
            new App("Telegram", "Telegram.TelegramDesktop", "Comunicação", "Mensagens", "", "Telegram Desktop"),
            new App("Zoom", "Zoom.Zoom", "Comunicação", "Reuniões por vídeo", "", "^Zoom"),
            new App("Microsoft Teams", "Microsoft.Teams", "Comunicação", "Reuniões e chat de trabalho", "", "Microsoft Teams"),
            new App("TeamSpeak", "TeamSpeakSystems.TeamSpeakClient", "Comunicação", "Voz para jogos (servidores)", "", "TeamSpeak"),
            new App("Signal", "OpenWhisperSystems.Signal", "Comunicação", "Mensagens criptografadas", "", "^Signal"),
            new App("OBS Studio", "OBSProject.OBSStudio", "Áudio, vídeo e streaming", "Gravar e fazer live", "", "^OBS Studio"),
            new App("Streamlabs", "Streamlabs.Streamlabs", "Áudio, vídeo e streaming", "Live com alertas e temas", "", "Streamlabs"),
            new App("Spotify", "Spotify.Spotify", "Áudio, vídeo e streaming", "Música", "", "^Spotify"),
            new App("VLC Media Player", "VideoLAN.VLC", "Áudio, vídeo e streaming", "Toca qualquer vídeo", "", "VLC media player"),
            new App("PotPlayer", "Daum.PotPlayer", "Áudio, vídeo e streaming", "Player leve e completo", "potplayer.tv", "PotPlayer"),
            new App("K-Lite Codec Pack", "CodecGuide.K-LiteCodecPack.Standard", "Áudio, vídeo e streaming", "Codecs de vídeo + MPC", "codecguide.com", "K-Lite Codec Pack"),
            new App("Audacity", "Audacity.Audacity", "Áudio, vídeo e streaming", "Editor de áudio", "", "^Audacity"),
            new App("VoiceMeeter Potato", "VB-Audio.Voicemeeter.Potato", "Áudio, vídeo e streaming", "Mixer de áudio virtual", "vb-audio.com", "Voicemeeter.*Potato|VoiceMeeter Potato"),
            new App("HandBrake", "HandBrake.HandBrake", "Áudio, vídeo e streaming", "Converter/comprimir vídeos", "handbrake.fr", "^HandBrake"),
            new App("CapCut", "ByteDance.CapCut", "Áudio, vídeo e streaming", "Editor de vídeo fácil", "capcut.com", "^CapCut"),
            new App("Kdenlive", "KDE.Kdenlive", "Áudio, vídeo e streaming", "Editor de vídeo gratuito", "", "Kdenlive"),
            new App("foobar2000", "PeterPawlowski.foobar2000", "Áudio, vídeo e streaming", "Player de música", "", "foobar2000"),
            new App("Stream Deck", "Elgato.StreamDeck", "Áudio, vídeo e streaming", "Software do Elgato Stream Deck", "", "Stream Deck"),
            new App("Iriun Webcam", "Iriun.IriunWebcam", "Áudio, vídeo e streaming", "Celular como webcam", "iriun.com", "Iriun"),
            new App("GIMP", "GIMP.GIMP.3", "Imagem e 3D", "Editor de imagens", "", "^GIMP"),
            new App("Krita", "KDE.Krita", "Imagem e 3D", "Pintura digital", "", "^Krita"),
            new App("Inkscape", "Inkscape.Inkscape", "Imagem e 3D", "Desenho vetorial", "", "^Inkscape"),
            new App("Paint.NET", "dotPDN.PaintDotNet", "Imagem e 3D", "Editor de imagens simples", "getpaint.net", "paint\\.net"),
            new App("Blender", "BlenderFoundation.Blender", "Imagem e 3D", "Modelagem e animação 3D", "", "^Blender"),
            new App("ShareX", "ShareX.ShareX", "Imagem e 3D", "Prints e gravação de tela", "", "^ShareX"),
            new App("ArtCraft Launcher", "@artcraft", "Imagem e 3D", "Última versão do GitHub", "getartcraft.com", "ArtCraft"),
            new App("CPU-Z", "CPUID.CPU-Z", "Hardware e testes", "Informações da CPU, placa-mãe e RAM", "cpuid.com", "CPU-Z"),
            new App("GPU-Z", "TechPowerUp.GPU-Z", "Hardware e testes", "Informações da placa de vídeo", "techpowerup.com", "GPU-Z"),
            new App("HWiNFO", "REALiX.HWiNFO", "Hardware e testes", "Todos os sensores do PC", "hwinfo.com", "HWiNFO"),
            new App("CrystalDiskInfo", "CrystalDewWorld.CrystalDiskInfo", "Hardware e testes", "Saúde do SSD/HD", "crystalmark.info", "CrystalDiskInfo"),
            new App("CrystalDiskMark", "CrystalDewWorld.CrystalDiskMark", "Hardware e testes", "Velocidade do SSD/HD", "crystalmark.info", "CrystalDiskMark"),
            new App("MSI Afterburner", "Guru3D.Afterburner", "Hardware e testes", "OC da placa de vídeo", "", "MSI Afterburner"),
            new App("RivaTuner (RTSS)", "Guru3D.RTSS", "Hardware e testes", "Liga com o overlay do BunoTunner", "guru3d.com", "RivaTuner Statistics Server"),
            new App("MFG SUPER MOTION", "@mfgsm", "Hardware e testes", "Geração de quadros em qualquer jogo (página no GitHub)", "mfgsm.com", "MFG SUPER MOTION"),   // v1.63
            new App("OCCT", "OCBase.OCCT.Personal", "Hardware e testes", "Teste de estabilidade", "ocbase.com", "^OCCT"),
            new App("FurMark 2", "Geeks3D.FurMark.2", "Hardware e testes", "Estresse da placa de vídeo", "geeks3d.com", "FurMark"),
            new App("Cinebench R23", "Maxon.CinebenchR23", "Hardware e testes", "Benchmark da CPU", "maxon.net", "Cinebench"),
            new App("DDU", "Wagnardsoft.DisplayDriverUninstaller", "Hardware e testes", "Remove driver de vídeo por completo", "wagnardsoft.com", ""),
            new App("NVCleanstall", "TechPowerUp.NVCleanstall", "Hardware e testes", "Driver NVIDIA sem extras", "techpowerup.com", "NVCleanstall"),
            new App("OpenRGB", "OpenRGB.OpenRGB", "Hardware e testes", "RGB de todas as marcas", "openrgb.org", "OpenRGB"),
            new App("SignalRGB", "WhirlwindFX.SignalRgb", "Hardware e testes", "Efeitos RGB", "signalrgb.com", "SignalRGB"),
            new App("Logitech G HUB", "Logitech.GHUB", "Hardware e testes", "Periféricos Logitech G", "logitechg.com", "Logitech G HUB"),
            new App("Corsair iCUE", "Corsair.iCUE.5", "Hardware e testes", "Periféricos e RGB Corsair", "", "iCUE"),
            new App("SteelSeries GG", "SteelSeries.GG", "Hardware e testes", "Periféricos SteelSeries", "", "SteelSeries GG"),
            new App("NZXT CAM", "NZXT.CAM", "Hardware e testes", "Coolers e RGB NZXT", "", "NZXT CAM"),
            new App("7-Zip", "7zip.7zip", "Utilitários", "Compactador (zip, 7z, rar)", "", "^7-Zip"),
            new App("WinRAR", "RARLab.WinRAR", "Utilitários", "Compactador RAR", "win-rar.com", "^WinRAR"),
            new App("NanaZip", "M2Team.NanaZip", "Utilitários", "7-Zip moderno (menu do Win 11)", "apps.microsoft.com", ""),
            new App("Everything", "voidtools.Everything", "Utilitários", "Busca de arquivos instantânea", "voidtools.com", "^Everything"),
            new App("PowerToys", "Microsoft.PowerToys", "Utilitários", "Ferramentas extras da Microsoft", "learn.microsoft.com/windows/powertoys", "PowerToys"),
            new App("Notepad++", "Notepad++.Notepad++", "Utilitários", "Editor de texto", "", "Notepad\\+\\+"),
            new App("Revo Uninstaller", "RevoUninstaller.RevoUninstaller", "Utilitários", "Desinstala e limpa restos", "revouninstaller.com", "Revo Uninstaller"),
            new App("Bulk Crap Uninstaller", "Klocman.BulkCrapUninstaller", "Utilitários", "Desinstala vários de uma vez", "bcuninstaller.com", "BCUninstaller|Bulk Crap Uninstaller"),
            new App("WizTree", "AntibodySoftware.WizTree", "Utilitários", "O que está ocupando o disco", "diskanalyzer.com", "WizTree"),
            new App("TreeSize Free", "JAMSoftware.TreeSize.Free", "Utilitários", "Tamanho das pastas", "jam-software.com", "TreeSize"),
            new App("Rufus", "Rufus.Rufus", "Utilitários", "Pendrive de boot do Windows", "rufus.ie", ""),
            new App("Ventoy", "Ventoy.Ventoy", "Utilitários", "Pendrive com várias ISOs", "ventoy.net", ""),
            new App("balenaEtcher", "Balena.Etcher", "Utilitários", "Grava imagens em pendrive/SD", "", "balenaEtcher"),
            new App("UniGetUI", "MartiCliment.UniGetUI", "Utilitários", "Atualiza todos os programas", "marticliment.com", "UniGetUI|WingetUI"),
            new App("Windows Terminal", "Microsoft.WindowsTerminal", "Utilitários", "Terminal moderno", "", ""),
            new App("Process Explorer", "Microsoft.Sysinternals.ProcessExplorer", "Utilitários", "Gerenciador de tarefas avançado", "learn.microsoft.com/sysinternals", ""),
            new App("Autoruns", "Microsoft.Sysinternals.Autoruns", "Utilitários", "Tudo que inicia com o Windows", "learn.microsoft.com/sysinternals", ""),
            new App("Malwarebytes", "Malwarebytes.Malwarebytes", "Utilitários", "Antimalware", "", "Malwarebytes"),
            new App("Bitwarden", "Bitwarden.Bitwarden", "Utilitários", "Gerenciador de senhas", "", "^Bitwarden"),
            new App("KeePassXC", "KeePassXCTeam.KeePassXC", "Utilitários", "Senhas offline", "", "KeePassXC"),
            new App("qBittorrent", "qBittorrent.qBittorrent", "Utilitários", "Torrent sem anúncios", "", "qBittorrent"),
            new App("LibreOffice", "TheDocumentFoundation.LibreOffice", "Escritório", "Texto, planilha e apresentação", "", "^LibreOffice"),
            new App("ONLYOFFICE", "ONLYOFFICE.DesktopEditors", "Escritório", "Compatível com Word/Excel", "", "ONLYOFFICE"),
            new App("Acrobat Reader", "Adobe.Acrobat.Reader.64-bit", "Escritório", "Leitor de PDF da Adobe", "", "Adobe Acrobat"),
            new App("Sumatra PDF", "SumatraPDF.SumatraPDF", "Escritório", "Leitor de PDF leve", "sumatrapdfreader.org", "SumatraPDF"),
            new App("Thunderbird", "Mozilla.Thunderbird", "Escritório", "E-mail", "", "Mozilla Thunderbird"),
            new App("Obsidian", "Obsidian.Obsidian", "Escritório", "Notas em Markdown", "", "^Obsidian"),
            new App("Notion", "Notion.Notion", "Escritório", "Notas e organização", "", "^Notion"),
            new App("Google Drive", "Google.GoogleDrive", "Escritório", "Sincroniza o Drive no PC", "", "Google Drive"),
            new App("Dropbox", "Dropbox.Dropbox", "Escritório", "Arquivos na nuvem", "", "^Dropbox"),
            new App("Parsec", "Parsec.Parsec", "Acesso remoto e rede", "Jogar/acessar o PC à distância", "parsec.app", "^Parsec"),
            new App("AnyDesk", "AnyDesk.AnyDesk", "Acesso remoto e rede", "Acesso remoto", "", "AnyDesk"),
            new App("TeamViewer", "TeamViewer.TeamViewer", "Acesso remoto e rede", "Acesso remoto", "", "TeamViewer"),
            new App("Radmin VPN", "Famatech.RadminVPN", "Acesso remoto e rede", "LAN virtual para jogar", "radmin-vpn.com", "Radmin VPN"),
            new App("Tailscale", "Tailscale.Tailscale", "Acesso remoto e rede", "Rede privada entre seus PCs", "", "Tailscale"),
            new App("ZeroTier", "ZeroTier.ZeroTierOne", "Acesso remoto e rede", "LAN virtual", "", "ZeroTier"),
            new App("WireGuard", "WireGuard.WireGuard", "Acesso remoto e rede", "VPN", "", "WireGuard"),
            new App("Cloudflare WARP", "Cloudflare.Warp", "Acesso remoto e rede", "DNS/VPN rápido da Cloudflare", "", "Cloudflare WARP"),
            new App("Proton VPN", "Proton.ProtonVPN", "Acesso remoto e rede", "VPN gratuita", "", "Proton ?VPN"),
            new App("ExitLag", "@exitlag", "Acesso remoto e rede", "Otimizador de rota (site oficial)", "exitlag.com", "ExitLag"),
            new App("Claude", "Anthropic.Claude", "Desenvolvimento e IA", "App do Claude", "", "^Claude"),
            new App("Ollama", "Ollama.Ollama", "Desenvolvimento e IA", "IA local", "", "^Ollama"),
            new App("VS Code", "Microsoft.VisualStudioCode", "Desenvolvimento e IA", "Editor de código", "", "Microsoft Visual Studio Code"),
            new App("Git", "Git.Git", "Desenvolvimento e IA", "Controle de versão", "", "^Git( version|$)"),
            new App("GitHub Desktop", "GitHub.GitHubDesktop", "Desenvolvimento e IA", "Git com interface", "", "GitHub Desktop"),
            new App("Python 3.13", "Python.Python.3.13", "Desenvolvimento e IA", "Linguagem Python", "", "^Python 3\\.13"),
            new App("Node.js LTS", "OpenJS.NodeJS.LTS", "Desenvolvimento e IA", "JavaScript fora do navegador", "", "^Node\\.js"),
            new App("Visual C++ 2015-2022", "Microsoft.VCRedist.2015+.x64", "Componentes do Windows", "Exigido por muitos jogos", "visualstudio.microsoft.com", "Visual C\\+\\+ (2015-20\\d\\d|v14) Redistributable \\(x64\\)"),
            new App(".NET Desktop Runtime 8", "Microsoft.DotNet.DesktopRuntime.8", "Componentes do Windows", "Exigido por vários programas", "", "Desktop Runtime - 8\\."),
            new App("DirectX (runtime)", "Microsoft.DirectX", "Componentes do Windows", "DLLs antigas do DirectX para jogos", "microsoft.com", ""),
            new App("Java (Temurin 21)", "EclipseAdoptium.Temurin.21.JRE", "Componentes do Windows", "Para Minecraft Java e outros", "", "Temurin.*21"),
        };
        public const string MfgUrl = "https://github.com/NODIX-TECH/MFG-SUPER-MOTION/releases/latest";   // v1.63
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
            log("winget não encontrado. Baixando o App Installer da Microsoft...");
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
            catch (Exception ex) { log("Falha ao baixar o App Installer: " + ex.Message); return false; }
            int c; string o = XFastRam.Run2("powershell.exe", "-NoProfile -NonInteractive -Command \"$ProgressPreference='SilentlyContinue'; Add-AppxPackage -ForceApplicationShutdown -Path '" + f + "'\"", 300000, out c);
            try { File.Delete(f); } catch (Exception) { }
            if (c != 0) log("Não foi possível instalar o App Installer: " + Last(o));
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
            if (err == null) err = "não achei o arquivo .msi na última versão";
            return null;
        }

        // confere (sem baixar nada) se o aplicativo existe na fonte; devolve null se ok ou o motivo
        public static string Check(App a)
        {
            if (a.Id == "@artcraft") { string err; return ArtUrl(out err) != null ? null : "ArtCraft: " + err; }
            if (a.Id == "@exitlag" || a.Id == "@mfgsm") return null;
            int c; string o = XFastRam.Run2(wg, "show --id " + a.Id + " --exact --source winget --accept-source-agreements --disable-interactivity", 120000, out c);
            return c == 0 ? null : "não encontrado no winget" + (o.Length > 0 ? " (" + Last(o) + ")" : "");
        }

        // instala; devolve {"ok"|"ja"|"erro", mensagem}
        public static string[] Install(App a)
        {
            int c;
            if (a.Id == "@exitlag")
            {
                // o ExitLag nao esta no winget: abre a pagina oficial de download
                try { Proc.Open("https://www.exitlag.com/download"); } catch (Exception ex) { return new string[] { "erro", ex.Message }; }
                return new string[] { "site", "a página oficial de download foi aberta no navegador; instale por lá" };
            }
            if (a.Id == "@mfgsm")
            {
                // v1.63: o MFG SUPER MOTION nao esta no winget e a licenca nao permite redistribuir: abre as versoes no GitHub oficial
                try { Proc.Open(MfgUrl); } catch (Exception ex) { return new string[] { "erro", ex.Message }; }
                return new string[] { "site", "a página de versões no GitHub oficial foi aberta no navegador; baixe e instale por lá" };
            }
            if (a.Id == "@artcraft")
            {
                string err, sha; string url = ArtUrl(out err, out sha);
                if (url == null) return new string[] { "erro", err };
                string f;
                try
                {
                    f = PastaSegura.Arquivo("BunoTunner-" + Path.GetFileName(new Uri(url).LocalPath));   // v1.59: pasta segura (antes %TEMP%)
                    Tls(); using (WebClient w = new WebClient()) { w.Headers[HttpRequestHeader.UserAgent] = "BunoTunner"; w.DownloadFile(url, f); }
                }
                catch (Exception ex) { return new string[] { "erro", "falha ao baixar: " + ex.Message }; }
                // v1.59: so instala (como administrador e em silencio) se a assinatura digital for valida ou o SHA-256 bater com o publicado no GitHub
                string who, st = Assinatura.Status(f, out who);
                bool conf = st == "Valid";
                if (!conf && sha != null) try { conf = Instalacao.Sha256(f) == sha; } catch (Exception) { }
                if (!conf)
                {
                    try { File.Delete(f); } catch (Exception) { }
                    return new string[] { "erro", "o instalador baixado não tem assinatura digital válida (" + (st.Length > 0 ? st : "?") + ") nem SHA-256 publicado que confira; por segurança não foi instalado" };
                }
                string o2 = XFastRam.Run2("msiexec.exe", "/i \"" + f + "\" /qn /norestart", 1200000, out c);
                try { File.Delete(f); } catch (Exception) { }
                return c == 0 || c == 3010 ? new string[] { "ok", Path.GetFileName(url) } : new string[] { "erro", "msiexec código " + c + (o2.Length > 0 ? ": " + Last(o2) : "") };
            }
            string o = XFastRam.Run2(wg, "install --id " + a.Id + " --exact --source winget --silent --accept-package-agreements --accept-source-agreements --disable-interactivity", 1800000, out c);
            if (c == 0) return new string[] { "ok", "" };
            if (c == unchecked((int)0x8A150061) || c == unchecked((int)0x8A15002B)) return new string[] { "ja", "" };
            return new string[] { "erro", "winget código 0x" + c.ToString("X8") + (o.Length > 0 ? ": " + Last(o) : "") };
        }
    }

    // ---------- deteccao de programas instalados (registro + "winget export") e logos ----------
    static class AppDetect
    {
        public static readonly object Lk = new object();
        static List<KeyValuePair<string, string>> reg;   // DisplayName, DisplayIcon
        static HashSet<string> wgIds;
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
            string f = Path.Combine(Path.GetTempPath(), "BunoTunner-winget-export.json");
            try
            {
                int c; AppInstaller.Wg("export -o \"" + f + "\" --accept-source-agreements --disable-interactivity", 90000, out c);
                if (!File.Exists(f)) return;
                HashSet<string> s = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (Match m in Regex.Matches(File.ReadAllText(f), "\"PackageIdentifier\"\\s*:\\s*\"([^\"]+)\"")) s.Add(m.Groups[1].Value);
                lock (Lk) wgIds = s;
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
            string tag = Inst ? Lang.T("Instalado") : App.Id == "@exitlag" ? Lang.T("Site oficial") : App.Id == "@artcraft" || App.Id == "@mfgsm" ? "GitHub" : null;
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
            TextRenderer.DrawText(g, Lang.T(App.Desc), Xp.Ui, new Rectangle(tx, 24, tw, 16), Xp.Dim, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
    }

    // item da lista de categorias (painel azul da esquerda)
    class CatItem : Control
    {
        public string Key, Caption; public int Count; public bool Sel; bool hot;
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
            TextRenderer.DrawText(g, Lang.T(Caption), f, new Rectangle(6, 0, Width - 40, Height), c, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, Count.ToString(), Xp.Ui, new Rectangle(Width - 34, 0, 28, Height), Xp.Dim, TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.NoPadding);
            if (hot && !Sel) using (Pen p = new Pen(Color.FromArgb(120, Xp.SelB))) g.DrawLine(p, 6, Height - 2, Width - 8, Height - 2);
        }
    }

    class AppInstallForm : XpForm
    {
        AppInstaller.App[] apps; List<AppTile> tiles = new List<AppTile>(); Dictionary<string, Label> heads = new Dictionary<string, Label>();
        List<CatItem> cats = new List<CatItem>(); string catSel = "*";
        Panel area, catBox; XpText txtFind; XpOption chkNot; XpButton bInst, bCancel, bAll, bNone; Label lblSt, lblCount, lnkLog; ProgressBar pb; TextBox log; bool busy, logOpen;
        [DllImport("user32.dll")] static extern IntPtr GetSystemMenu(IntPtr h, bool revert);
        [DllImport("user32.dll")] static extern bool EnableMenuItem(IntPtr m, uint id, uint flags);

        public AppInstallForm()
        {
            Text = "Instalar aplicativos"; Size = new Size(900, 680); StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false;
            Panel body = new Panel(); body.Dock = DockStyle.Fill; Controls.Add(body);
            apps = (AppInstaller.App[])AppInstaller.Apps.Clone();
            Array.Sort(apps, delegate(AppInstaller.App x, AppInstaller.App y)
            {
                int cx = Array.IndexOf(AppInstaller.Cats, x.Cat), cy = Array.IndexOf(AppInstaller.Cats, y.Cat);
                return cx != cy ? cx.CompareTo(cy) : string.Compare(x.Name, y.Name, StringComparison.OrdinalIgnoreCase);
            });
            // barra de cima
            UI.Lbl(body, "Buscar:", 8, 12, Xp.UiBold);
            txtFind = UI.Txt(body, 62, 8, 220, "");
            txtFind.Box.TextChanged += delegate { Relayout(); };
            chkNot = UI.Opt(body, "Mostrar só os não instalados", 296, 11, 200, false);
            chkNot.CheckedChanged += delegate { Relayout(); };
            bAll = UI.Btn(body, "Marcar visíveis", 504, 7, 110, delegate { foreach (AppTile t in tiles) if (t.Visible && !t.Inst) { t.Checked = true; t.Invalidate(); } Counts(); });
            bNone = UI.Btn(body, "Desmarcar todos", 620, 7, 116, delegate { foreach (AppTile t in tiles) { t.Checked = false; t.Invalidate(); } Counts(); });
            lblCount = UI.Lbl(body, "", 744, 12, Xp.UiBold, Xp.GroupText); lblCount.AutoSize = false; lblCount.SetBounds(744, 12, 136, 18); lblCount.TextAlign = ContentAlignment.TopRight;
            // categorias
            GradPane tp = new GradPane(); tp.SetBounds(8, 40, 196, 486); body.Controls.Add(tp);
            catBox = new Panel(); catBox.SetBounds(6, 6, 184, 474); catBox.BackColor = Xp.EditBg; tp.Controls.Add(catBox);
            UI.Lbl(catBox, "Categorias", 8, 6, Xp.UiBold, Xp.GroupText);
            int cy0 = 30;
            List<string[]> cl = new List<string[]> { new string[] { "*", "Todos" }, new string[] { "@chk", "Marcados" }, new string[] { "@inst", "Instalados" }, null };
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
                area.Controls.Add(t); tiles.Add(t);
            }
            // base
            lblSt = UI.Lbl(body, "Pronto. Marque os aplicativos e clique em Instalar.", 8, 536, Xp.UiBold, Xp.GroupText); lblSt.AutoSize = false; lblSt.AutoEllipsis = true; lblSt.SetBounds(8, 536, 360, 18);
            pb = new ProgressBar(); pb.SetBounds(374, 535, 506, 16); body.Controls.Add(pb);
            lnkLog = UI.Lbl(body, "▸ Mostrar detalhes (log)", 8, 566, Xp.Ui, Xp.GroupText); lnkLog.Cursor = Cursors.Hand; lnkLog.Font = new Font(Xp.Ui, FontStyle.Underline);
            lnkLog.Click += delegate { ToggleLog(); };
            UI.Lbl(body, "Instalação pelo winget da Microsoft (repositório oficial). Precisa de internet.", 170, 566, Xp.Ui, Xp.Dim);
            log = new TextBox(); log.Multiline = true; log.ReadOnly = true; log.ScrollBars = ScrollBars.Vertical; log.Visible = false;
            log.Font = new Font("Consolas", 8.5f); log.BackColor = Xp.EditBg; log.ForeColor = Xp.Text; body.Controls.Add(log);
            bInst = UI.Btn(body, "Instalar", 676, 590, 110, delegate { Go(); }); bInst.Height = 26;
            bCancel = UI.Btn(body, "Fechar", 792, 590, 88, delegate { Close(); }); bCancel.Height = 26;
            FormClosing += delegate(object o, FormClosingEventArgs e) { if (busy) e.Cancel = true; };
            Shown += delegate { Relayout(); Counts(); LoadState(); };
            area.Resize += delegate { Relayout(); };
        }
        protected override void OnMinimizeClick() { if (!busy) base.OnMinimizeClick(); }

        void ToggleLog()
        {
            logOpen = !logOpen;
            lnkLog.Text = Lang.T(logOpen ? "▾ Esconder detalhes (log)" : "▸ Mostrar detalhes (log)");
            if (logOpen) { area.Height = 486 - 136; log.SetBounds(212, area.Bottom + 6, 668, 130); log.Visible = true; log.BringToFront(); }
            else { log.Visible = false; area.Height = 486; }
            Relayout();
        }

        bool Visible1(AppTile t)
        {
            string f = txtFind.Text.Trim();
            if (f.Length > 0 && t.App.Name.IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0 && Lang.T(t.App.Desc).IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0 && t.App.Desc.IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0) return false;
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
            int w = area.ClientSize.Width - 12, col = 3, tw = (w - (col - 1) * 6) / col, y = 4;
            foreach (Label h in heads.Values) h.Visible = false;
            foreach (string c in AppInstaller.Cats)
            {
                List<AppTile> vis = new List<AppTile>();
                foreach (AppTile t in tiles) if (t.App.Cat == c) { bool v = Visible1(t); t.Visible = v; if (v) vis.Add(t); }
                if (vis.Count == 0) continue;
                Label h = heads[c]; h.Text = Lang.T(c) + "  (" + vis.Count + ")"; h.SetBounds(6 + sp.X, y + sp.Y, w, 20); h.Visible = true; y += 24;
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
            lblCount.Text = n + " " + Lang.T("marcado(s)");
            bInst.Text = Lang.T("Instalar") + (n > 0 ? " (" + n + ")" : "");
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
                try { AppDetect.LoadWinget(); } catch (Exception) { }
                Mark();
            });
        }
        void Set(AppTile t, Bitmap b, bool x) { try { BeginInvoke(new Action(delegate { if (!IsDisposed) { t.Logo = b; t.Invalidate(); } })); } catch (Exception) { } }
        void Mark()
        {
            Dictionary<AppTile, bool> st = new Dictionary<AppTile, bool>();
            foreach (AppTile t in tiles.ToArray()) { string ip; st[t] = AppDetect.Installed(t.App, out ip); }
            try { BeginInvoke(new Action(delegate { if (IsDisposed) return; foreach (KeyValuePair<AppTile, bool> kv in st) if (kv.Key.Inst != kv.Value) { kv.Key.Inst = kv.Value; kv.Key.Invalidate(); } Relayout(); })); } catch (Exception) { }
        }

        void Log(string s) { try { BeginInvoke(new Action(delegate { log.AppendText(s + "\r\n"); })); } catch (Exception) { } }
        void Status(string s) { try { BeginInvoke(new Action(delegate { lblSt.Text = s; })); } catch (Exception) { } }
        void SetBusy(bool b)
        {
            busy = b; bInst.Enabled = !b; bCancel.Enabled = !b; bAll.Enabled = !b; bNone.Enabled = !b;
            foreach (AppTile t in tiles) t.Busy = b;
            try { EnableMenuItem(GetSystemMenu(Handle, false), 0xF060, b ? 0x1u : 0x0u); } catch (Exception) { }   // SC_CLOSE cinza enquanto instala
            Invalidate();
        }

        void Go()
        {
            List<AppInstaller.App> sel = new List<AppInstaller.App>();
            foreach (AppTile t in tiles) if (t.Checked) sel.Add(t.App);
            if (sel.Count == 0) { Dlg.Show(this, "Marque pelo menos um aplicativo.", "Instalar aplicativos"); return; }
            if (!logOpen) ToggleLog();
            log.Clear(); pb.Value = 0; pb.Maximum = sel.Count; SetBusy(true);
            System.Threading.ThreadPool.QueueUserWorkItem(delegate { Work(sel); });
        }

        void Work(List<AppInstaller.App> sel)
        {
            int ok = 0, ja = 0, bad = 0, site = 0;
            try
            {
                Status(Lang.T("Verificando o método de instalação (winget)..."));
                bool needWg = false; foreach (AppInstaller.App a in sel) if (!a.Id.StartsWith("@")) needWg = true;
                if (needWg && !AppInstaller.FindWinget())
                {
                    if (!AppInstaller.BootstrapWinget(delegate(string s) { Log(s); }))
                    {
                        Log("O winget não está disponível neste Windows e não consegui instalá-lo. Atualize o \"Instalador de Aplicativo\" na Microsoft Store e tente de novo.");
                        Status(Lang.T("Falhou: winget indisponível."));
                        try { BeginInvoke(new Action(delegate { SetBusy(false); })); } catch (Exception) { }
                        return;
                    }
                }
                Log("Método OK: " + (needWg ? "winget" : "GitHub / site oficial") + ". Conferindo se os aplicativos existem na fonte...");
                List<AppInstaller.App> okList = new List<AppInstaller.App>();
                foreach (AppInstaller.App a in sel)
                {
                    Status(Lang.T("Conferindo") + ": " + a.Name);
                    string why = AppInstaller.Check(a);
                    if (why == null) okList.Add(a); else { bad++; Log("[indisponível] " + a.Name + ": " + why); try { BeginInvoke(new Action(delegate { pb.Value = Math.Min(pb.Maximum, pb.Value + 1); })); } catch (Exception) { } }
                }
                int n = 0;
                foreach (AppInstaller.App a in okList)
                {
                    n++; Status(Lang.T("Instalando") + " " + n + "/" + okList.Count + ": " + a.Name + "  (" + Lang.T("pode demorar") + ")");
                    string[] r = AppInstaller.Install(a);
                    if (r[0] == "ok") { ok++; Log("[ok] " + a.Name + (r[1].Length > 0 ? " - " + r[1] : "")); }
                    else if (r[0] == "ja") { ja++; Log("[já instalado] " + a.Name); }
                    else if (r[0] == "site") { site++; Log("[site oficial] " + a.Name + ": " + r[1]); }
                    else { bad++; Log("[erro] " + a.Name + ": " + r[1]); }
                    try { BeginInvoke(new Action(delegate { pb.Value = Math.Min(pb.Maximum, pb.Value + 1); })); } catch (Exception) { }
                }
                Status(Lang.T("Concluído") + ": " + ok + " " + Lang.T("instalado(s)") + ", " + ja + " " + Lang.T("já instalado(s)") + ", " + bad + " " + Lang.T("com falha") + (site > 0 ? ", " + site + " " + Lang.T("pelo site oficial") : "") + ".");
            }
            catch (Exception ex) { Log("Erro: " + ex.Message); Status(Lang.T("Falhou") + ": " + ex.Message); }
            try { AppDetect.LoadRegistry(); } catch (Exception) { }
            Mark();
            try { BeginInvoke(new Action(delegate { SetBusy(false); pb.Value = pb.Maximum; foreach (AppTile t in tiles) { t.Checked = false; t.Invalidate(); } Counts(); })); } catch (Exception) { }
        }
    }
}
