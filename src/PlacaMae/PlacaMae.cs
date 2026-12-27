// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Placa-mae: SMBIOS, chipset, BIOS e AGESA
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
    // ------------------------------------------------------------------
    //  Recursos do sistema / firmware (ligado ou desligado)
    // ------------------------------------------------------------------
    static class Platform
    {
        [DllImport("kernel32.dll")] static extern bool GetFirmwareType(out int t);
        [DllImport("kernel32.dll")] static extern bool IsProcessorFeaturePresent(uint f);
        public const string On = "On", Off = "Off", NA = "Unavailable";
        // o valor e um destes estados? (a palavra inteira: "On", "On (...)"; nao vale para um nome como "Onda")
        public static bool Is(string v, string st) { return v.StartsWith(st, StringComparison.Ordinal) && (v.Length == st.Length || !char.IsLetterOrDigit(v[st.Length])); }

        static object Reg(RegistryKey root, string sub, string name)
        {
            try { using (RegistryKey k = root.OpenSubKey(sub)) { if (k != null) return k.GetValue(name); } } catch (Exception) { }
            return null;
        }
        static string Flag(object v, int onValue, string naText)
        {
            if (v == null) return naText;
            try { return Convert.ToInt32(v) == onValue ? On : Off; } catch (Exception) { return naText; }
        }
        static string Feature(uint f)
        {
            try { return IsProcessorFeaturePresent(f) ? On : Off; } catch (Exception) { return NA; }
        }

        // v1.75: com o Hyper-V ligado (integridade da memoria, WSL2) o Windows roda dentro dele e responde "nao": mostrava Off com a opcao ligada na BIOS
        static string Virt()
        {
            string s = Feature(21); if (s != Off) return s;
            object hv = Wmi(@"\\.\root\CIMV2", "SELECT HypervisorPresent FROM Win32_ComputerSystem", "HypervisorPresent");
            try { if (hv != null && Convert.ToBoolean(hv)) return On + " (in use by the Windows hypervisor)"; } catch (Exception) { }
            return s;
        }
        public static string UefiText()
        {
            try
            {
                int t;
                if (GetFirmwareType(out t)) { if (t == 2) return On + " (UEFI)"; if (t == 1) return Off + " (legacy BIOS / CSM)"; }
            }
            catch (Exception) { }
            return NA;
        }
        public static string SecureBoot() { return Flag(Reg(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled"), 1, NA + " (legacy BIOS or unsupported)"); }
        // v1.59: le do adaptador (D3DKMT). No Windows 11 a chave HwSchMode costuma nao existir quando vale o padrao,
        // e antes isso aparecia como "Indisponivel" mesmo em placas com HAGS ligado
        public static string Hags(WinGpu.Ad a)
        {
            int s = WinGpu.Hags(a);
            if (s == 2) return On;
            if (s == 1) return Off;
            if (s == 0) return NA + " (graphics card/driver without support)";
            object v = Reg(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode");
            return v == null ? "Windows default (not read from the driver)" : Flag(v, 2, NA);
        }
        public static string GameMode()
        {
            object v = Reg(Registry.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled");
            return v == null ? "Windows default (unchanged)" : Flag(v, 1, NA);
        }
        static string Hvci()
        {
            object v = Reg(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled");
            return v == null ? Off : Flag(v, 1, NA);
        }
        static string FastStartup() { return Flag(Reg(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled"), 1, NA); }
        static string OsName()
        {
            string k = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
            string n = Convert.ToString(Reg(Registry.LocalMachine, k, "ProductName"));
            string dv = Convert.ToString(Reg(Registry.LocalMachine, k, "DisplayVersion"));
            string b = Convert.ToString(Reg(Registry.LocalMachine, k, "CurrentBuild"));
            // v1.71: no Windows 11 a Microsoft deixou "Windows 10" neste valor do registro: o que vale e o numero do build
            int bn; if (int.TryParse(b, out bn) && bn >= 22000) n = n.Replace("Windows 10", "Windows 11");
            return (n + " " + dv + " (build " + b + ")").Trim();
        }

        // leituras rapidas (registro / API)
        public static List<string[]> Fast()
        {
            List<string[]> l = new List<string[]>();
            l.Add(new string[] { "Operating system", OsName() });
            l.Add(new string[] { "UEFI boot mode", UefiText() });
            l.Add(new string[] { "Secure Boot", SecureBoot() });
            l.Add(new string[] { "Virtualization in firmware (VT-x / AMD-V)", Virt() });
            l.Add(new string[] { "SLAT (nested paging)", Feature(20) });
            l.Add(new string[] { "DEP / NX (execution protection)", Feature(12) });
            l.Add(new string[] { "Fast Startup", FastStartup() });
            return l;
        }

        static object Wmi(string scope, string query, string prop)
        {
            try
            {
                ManagementScope sc = new ManagementScope(scope);
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(sc, new ObjectQuery(query)))
                using (ManagementObjectCollection col = s.Get())
                    foreach (ManagementBaseObject mo in col) { object v = mo[prop]; mo.Dispose(); return v; }
            }
            catch (Exception) { }
            return null;
        }

        // leituras via WMI (lentas - rodar em segundo plano)
        public static List<string[]> Slow()
        {
            List<string[]> l = new List<string[]>();
            string tscope = @"\\.\root\CIMV2\Security\MicrosoftTpm";
            object en = Wmi(tscope, "SELECT * FROM Win32_Tpm", "IsEnabled_InitialValue");
            object ver = Wmi(tscope, "SELECT * FROM Win32_Tpm", "SpecVersion");
            string tpm;
            if (en == null) tpm = NA + " (no TPM or disabled in firmware)";
            else
            {
                tpm = Convert.ToBoolean(en) ? On : Off;
                if (ver != null) tpm += " (v" + ver.ToString().Split(',')[0].Trim() + ")";
            }
            l.Add(new string[] { "TPM", tpm });   // a 1a linha e lida por posicao (pagina Motherboard)

            // v1.71: se a protecao esta RODANDO (antes era so a configuracao do registro). SecurityServicesRunning: 2 = HVCI
            string hvci = Hvci();
            Array run = Wmi(@"\\.\root\Microsoft\Windows\DeviceGuard", "SELECT * FROM Win32_DeviceGuard", "SecurityServicesRunning") as Array;
            if (run == null) hvci += " (setting)";
            else
            {
                bool on = false; foreach (object o in run) if (Convert.ToInt32(o) == 2) on = true;
                hvci = on ? On + " (running)" : Is(hvci, On) ? Off + " (turned on in the settings, but not running: restart pending or an incompatible driver)" : Off;
            }
            l.Add(new string[] { "Memory integrity (HVCI)", hvci });

            object vbs = Wmi(@"\\.\root\Microsoft\Windows\DeviceGuard", "SELECT * FROM Win32_DeviceGuard", "VirtualizationBasedSecurityStatus");
            string vb = NA;
            if (vbs != null)
            {
                int n = Convert.ToInt32(vbs);
                vb = n == 2 ? On + " (running)" : (n == 1 ? On + " (waiting for reboot)" : Off);
            }
            l.Add(new string[] { "Virtualization-based security (VBS)", vb });

            object hv = Wmi(@"\\.\root\CIMV2", "SELECT * FROM Win32_ComputerSystem", "HypervisorPresent");
            l.Add(new string[] { "Hypervisor active (Hyper-V / WSL2)", hv == null ? NA : (Convert.ToBoolean(hv) ? On : Off) });
            return l;
        }
    }

    // ------------------------------------------------------------------
    //  Janela principal
    // ------------------------------------------------------------------
    // ------------------------------------------------------------------
    //  v1.52: Placa-mae - dados (WMI + SMBIOS), pagina oficial, BIOS mais recente (site do fabricante),
    //  copia (dump) da BIOS instalada (AFU da AMI) e da VBIOS da placa de video (NVFlash / AMDVBFlash)
    // ------------------------------------------------------------------

    // leitor de JSON minimo (as APIs de BIOS dos fabricantes respondem em JSON). Objeto = Dictionary, lista = List<object>
    static class MiniJson
    {
        public static object Parse(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            int i = 0;
            try { return Val(s, ref i, 0); } catch (Exception) { return null; }
        }
        static void Ws(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }
        // v1.66: limite de profundidade: um JSON aninhado demais vindo de um site estourava a pilha (no .NET isso fecha o programa sem aviso)
        const int MaxDepth = 64;
        static object Val(string s, ref int i, int depth)
        {
            if (depth > MaxDepth) throw new FormatException();
            Ws(s, ref i);
            if (i >= s.Length) return null;
            char c = s[i];
            if (c == '{')
            {
                Dictionary<string, object> d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                i++; Ws(s, ref i);
                if (i < s.Length && s[i] == '}') { i++; return d; }
                while (i < s.Length)
                {
                    Ws(s, ref i);
                    string k = Str(s, ref i);
                    Ws(s, ref i);
                    if (i < s.Length && s[i] == ':') i++;
                    d[k] = Val(s, ref i, depth + 1);
                    Ws(s, ref i);
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    if (i < s.Length && s[i] == '}') { i++; break; }
                    throw new FormatException();
                }
                return d;
            }
            if (c == '[')
            {
                List<object> l = new List<object>();
                i++; Ws(s, ref i);
                if (i < s.Length && s[i] == ']') { i++; return l; }
                while (i < s.Length)
                {
                    l.Add(Val(s, ref i, depth + 1));
                    Ws(s, ref i);
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    if (i < s.Length && s[i] == ']') { i++; break; }
                    throw new FormatException();
                }
                return l;
            }
            if (c == '"') return Str(s, ref i);
            int st = i;
            while (i < s.Length && ",}] \t\r\n".IndexOf(s[i]) < 0) i++;
            string t = s.Substring(st, i - st);
            if (t == "true") return true;
            if (t == "false") return false;
            if (t == "null") return null;
            double v;
            if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
            return t;
        }
        static string Str(string s, ref int i)
        {
            if (i >= s.Length || s[i] != '"') throw new FormatException();
            i++;
            StringBuilder sb = new StringBuilder();
            while (i < s.Length && s[i] != '"')
            {
                char c = s[i++];
                if (c != '\\' || i >= s.Length) { sb.Append(c); continue; }
                char e = s[i++];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u':
                        if (i + 4 <= s.Length) { int cp; if (int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out cp)) sb.Append((char)cp); i += 4; }
                        break;
                    default: sb.Append(e); break;
                }
            }
            i++;
            return sb.ToString();
        }
    }

    // tabela SMBIOS crua do firmware (GetSystemFirmwareTable 'RSMB'): slots, soquete, memoria maxima, tamanho da ROM...
    static class Smbios
    {
        [DllImport("kernel32.dll", SetLastError = true)] static extern uint GetSystemFirmwareTable(uint sig, uint id, byte[] buf, uint size);
        public class St
        {
            public byte Type; public byte[] F; public List<string> S = new List<string>();
            public string Str(int off)
            {
                if (off >= F.Length) return "";
                int n = F[off];
                return n >= 1 && n <= S.Count ? S[n - 1].Trim() : "";
            }
            public int B(int off) { return off < F.Length ? F[off] : -1; }
            public int W(int off) { return off + 1 < F.Length ? (int)BitConverter.ToUInt16(F, off) : -1; }
            public long D(int off) { return off + 3 < F.Length ? (long)BitConverter.ToUInt32(F, off) : -1L; }
            public long Q(int off) { return off + 7 < F.Length ? BitConverter.ToInt64(F, off) : -1; }
        }
        public static int Major, Minor;
        public static List<St> Read()
        {
            List<St> l = new List<St>();
            try
            {
                const uint sig = 0x52534D42;   // 'RSMB'
                uint n = GetSystemFirmwareTable(sig, 0, null, 0);
                if (n == 0) return l;
                byte[] b = new byte[n];
                if (GetSystemFirmwareTable(sig, 0, b, n) == 0) return l;
                Major = b[1]; Minor = b[2];
                int len = BitConverter.ToInt32(b, 4);
                int p = 8, end = (int)Math.Min((long)b.Length, 8L + len);
                while (p + 4 <= end)
                {
                    byte t = b[p], fl = b[p + 1];
                    if (fl < 4 || p + fl > end) break;
                    St s = new St(); s.Type = t; s.F = new byte[fl]; Array.Copy(b, p, s.F, 0, fl);
                    int q = p + fl;
                    if (q + 1 < end && b[q] == 0 && b[q + 1] == 0) q += 2;   // sem textos
                    else
                    {
                        while (q < end)
                        {
                            int st = q;
                            while (q < end && b[q] != 0) q++;
                            s.S.Add(Encoding.GetEncoding(28591).GetString(b, st, q - st));
                            q++;
                            if (q < end && b[q] == 0) { q++; break; }
                        }
                    }
                    l.Add(s);
                    if (t == 127) break;
                    p = q;
                }
            }
            catch (Exception) { }
            return l;
        }
        public static St First(List<St> l, int type) { foreach (St s in l) if (s.Type == type) return s; return null; }
        public static List<St> All(List<St> l, int type) { List<St> o = new List<St>(); foreach (St s in l) if (s.Type == type) o.Add(s); return o; }
    }

    class MoboData
    {
        public string Maker = "", Brand = "", Model = "", Board = "", Rev = "", RevRaw = "", BiosVendor = "", BiosVer = "", BiosDate = "", Chipset = "", Socket = "", CpuVendor = "";
        public string Agesa = "", AgesaSrc = "";   // v1.54: versao do AGESA (AMD) e de onde veio
        public bool Ami, Laptop;
        public List<string[]> Rows = new List<string[]>(), Head = new List<string[]>();
    }

    static class MoboInfo
    {
        // v1.56: revisao "de verdade" e curta: "1.0", "Rev 1.xx", "REV1.02", "A01", "x.x"
        static bool RevLike(string r)
        {
            r = (r ?? "").Trim();
            return r.Length > 0 && r.Length <= 16 && Regex.IsMatch(r, @"^(rev(ision)?[\s.:]*)?[0-9A-Za-z]{1,5}([.\-][0-9A-Za-z]{1,5}){0,2}$", RegexOptions.IgnoreCase);
        }
        static Dictionary<string, string> Wmi1(string cls, params string[] props)
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string p in props) d[p] = "";
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT " + string.Join(",", props) + " FROM " + cls))
                using (ManagementObjectCollection col = s.Get())
                    foreach (ManagementBaseObject mo in col)
                    {
                        foreach (string p in props) d[p] = CpuInfo.P(mo, p) ?? "";
                        mo.Dispose();
                        break;
                    }
            }
            catch (Exception) { }
            return d;
        }
        static List<string> WmiAll(string query, string prop)
        {
            List<string> l = new List<string>();
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(query))
                using (ManagementObjectCollection col = s.Get())
                    foreach (ManagementBaseObject mo in col) { string v = CpuInfo.P(mo, prop); if (!string.IsNullOrEmpty(v)) l.Add(v); mo.Dispose(); }
            }
            catch (Exception) { }
            return l;
        }
        // textos de preenchimento que o fabricante deixou no firmware ("To be filled by O.E.M.", "Default string"...)
        public static bool Junk(string s)
        {
            if (string.IsNullOrEmpty(s)) return true;
            string u = s.Trim().ToUpperInvariant();
            return u.Length == 0 || u.Contains("O.E.M") || (u.Contains("OEM") && u.Contains("FILL")) || u.Contains("DEFAULT STRING") || u == "NONE" || u == "N/A" || u == "NA" ||
                   u == "SYSTEM PRODUCT NAME" || u == "SYSTEM MANUFACTURER" || u == "SYSTEM VERSION" || u == "SYSTEM SERIAL NUMBER" || u == "BASE BOARD PRODUCT NAME" ||
                   u == "NOT APPLICABLE" || u == "NOT SPECIFIED" || u == "UNKNOWN" || u == "0" || u == "1" || u == "123456789" || u == "X.X" || u == "XX" || u == "REV X.0X" || u == "INVALID";
        }
        static string Pick(string a, string b) { return !Junk(a) ? a.Trim() : (!Junk(b) ? b.Trim() : ""); }

        static readonly string[] BrandMap = {
            @"ASUSTEK|\bASUS\b", "ASUS", @"MICRO-STAR|\bMSI\b", "MSI", @"GIGABYTE", "Gigabyte", @"ASROCK", "ASRock", @"BIOSTAR", "Biostar",
            @"\bEVGA\b", "EVGA", @"ALIENWARE", "Alienware", @"\bDELL\b", "Dell", @"HEWLETT|\bHP\b", "HP", @"LENOVO", "Lenovo", @"\bACER\b", "Acer",
            @"SUPER ?MICRO", "Supermicro", @"\bINTEL\b", "Intel", @"SAMSUNG", "Samsung", @"\bAPPLE\b", "Apple", @"MICROSOFT", "Microsoft",
            @"TOSHIBA|DYNABOOK", "Toshiba", @"FUJITSU", "Fujitsu", @"\bVAIO\b", "VAIO", @"\bSONY\b", "Sony", @"ELITEGROUP|\bECS\b", "ECS", @"FOXCONN", "Foxconn",
            @"ZOTAC", "Zotac", @"\bNZXT\b", "NZXT", @"COLORFUL", "Colorful", @"POSITIVO", "Positivo", @"PC ?WARE", "PCWare", @"\bAFOX\b", "AFOX",
            @"HUANANZHI", "Huananzhi", @"MACHINIST", "Machinist", @"JGINYUE", "JGINYUE", @"MAXSUN", "MAXSUN", @"\bONDA\b", "Onda", @"RAZER", "Razer",
            @"HUAWEI", "Huawei", @"XIAOMI", "Xiaomi", @"\bLG\b|LG ELECTRONICS", "LG", @"MEDION", "Medion", @"AVELL", "Avell", @"MULTILASER", "Multilaser",
            @"FRAMEWORK", "Framework", @"ADVANCED MICRO|\bAMD\b", "AMD", @"CLEVO", "Clevo", @"QUANTA", "Quanta", @"\bGPD\b", "GPD", @"MINISFORUM", "Minisforum",
            @"BEELINK", "Beelink", @"CHUWI", "Chuwi" };
        public static string BrandOf(string maker)
        {
            string u = (maker ?? "").ToUpperInvariant();
            for (int i = 0; i + 1 < BrandMap.Length; i += 2) if (Regex.IsMatch(u, BrandMap[i])) return BrandMap[i + 1];
            string m = Regex.Replace(maker ?? "", @"\b(Inc|Co|Ltd|LLC|Corp|Corporation|Technology|Technologies|Computer|International|Group|Electronics|GmbH|S\.?A|Limited)\b\.?", "", RegexOptions.IgnoreCase);
            m = Regex.Replace(m, @"[,.]+", " ").Trim();
            return Regex.Replace(m, @"\s+", " ");
        }
        // marcas de placa-mae (fora isso, normalmente e notebook ou PC de marca: Dell, HP, Lenovo, Samsung...)
        public static bool BoardMaker(string b)
        {
            return Array.IndexOf(new string[] { "ASUS", "MSI", "Gigabyte", "ASRock", "Biostar", "EVGA", "NZXT", "Colorful", "MAXSUN", "Huananzhi", "Machinist", "JGINYUE",
                "AFOX", "PCWare", "ECS", "Foxconn", "Supermicro", "Zotac", "Onda", "Intel" }, b) >= 0;
        }

        // chipset pelo nome do modelo (B550, X670E, Z790...), pelo controlador LPC/eSPI da Intel ou pelo ID PCI do chipset AMD
        static string ChipsetFromModel(string model)
        {
            Match m = Regex.Match(" " + (model ?? "").ToUpperInvariant() + " ", @"(?<![A-Z0-9])(TRX\d{2}|WRX\d{2}|[ABHQXZW]\d{2,3}E?)(?=M\b|M-|-|\s|I\b|\)|/)");
            if (!m.Success) return "";
            string c = m.Groups[1].Value;
            bool amd = Regex.IsMatch(c, @"^(A320|A520|A620|B350|B450|B550|B650E?|B840|B850|X370|X470|X570|X670E?|X870E?|X399|TRX40|TRX50|WRX80|WRX90|X300|A300)$");
            bool intel = Regex.IsMatch(c, @"^([HBQZ](61|65|67|68|75|77|81|85|87|97|110|150|170|250|270|310|360|365|370|390|410|460|470|490|510|560|570|590|610|660|670|690|710|760|770|790|810|860|890)|X(58|79|99|299)|W(480|580|680|790|880))$");
            if (amd) return "AMD " + c;
            if (intel) return "Intel " + c;
            return "";
        }
        static string Chipset(string brand, bool laptop, string board)
        {
            if (!laptop) { string c = ChipsetFromModel(board); if (c.Length > 0) return c; }
            foreach (string n in WmiAll("SELECT Name FROM Win32_PnPEntity WHERE Name LIKE '%LPC%' OR Name LIKE '%eSPI%'", "Name"))
            {
                Match m = Regex.Match(n, @"\b([HBQZXW]\d{2,3}[A-Z]?)\b");
                if (n.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0 && m.Success) return "Intel " + m.Groups[1].Value;
                if (n.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0) return Regex.Replace(n.Replace("(R)", "").Replace("(TM)", ""), @"\s*(LPC|eSPI).*$", "", RegexOptions.IgnoreCase).Trim();
            }
            List<string> ids = WmiAll("SELECT DeviceID FROM Win32_PnPEntity WHERE DeviceID LIKE 'PCI\\\\VEN_1022%'", "DeviceID");
            int p21 = 0; string amd = "";
            foreach (string id in ids)
            {
                Match m = Regex.Match(id, @"DEV_([0-9A-F]{4})", RegexOptions.IgnoreCase);
                if (!m.Success) continue;
                string dv = m.Groups[1].Value.ToUpperInvariant();
                if (dv == "43F4") p21++;
                else if (dv == "57AD" || dv == "57A3" || dv == "57A4") amd = "AMD X570";
                else if ((dv == "43E9" || dv == "43EB" || dv == "43EE") && amd.Length == 0) amd = "AMD B550 / A520";
                else if ((dv == "43C6" || dv == "43C7" || dv == "43C8" || dv == "43D0" || dv == "43D5") && amd.Length == 0) amd = "AMD 400 series (B450 / X470)";
                else if ((dv == "43B4" || dv == "43B5" || dv == "43B6" || dv == "43B7" || dv == "43B9" || dv == "43BA" || dv == "43BB" || dv == "43BC") && amd.Length == 0) amd = "AMD 300 series (A320 / B350 / X370)";
            }
            if (p21 >= 2) return "AMD X670 / X870E (2x Promontory 21)";
            if (p21 == 1) return "AMD A620 / B650 / B850 / X870 (Promontory 21)";
            return amd;
        }

        static string Chassis(int t, out bool laptop)
        {
            laptop = t == 8 || t == 9 || t == 10 || t == 14 || t == 30 || t == 31 || t == 32;
            switch (t)
            {
                case 3: return "Desktop";
                case 4: return "Low profile desktop";
                case 6: return "Mini tower";
                case 7: return "Tower";
                case 8: case 9: case 10: case 14: return "Notebook";
                case 13: return "All-in-One";
                case 15: return "Space-saving";
                case 17: case 23: return "Server";
                case 30: return "Tablet";
                case 31: case 32: return "Convertible / detachable";
                case 34: case 35: case 36: return "Mini PC";
                default: return "";
            }
        }
        static string MemType(int t)
        {
            switch (t)
            {
                case 18: return "DDR"; case 19: return "DDR2"; case 24: return "DDR3"; case 26: return "DDR4"; case 34: return "DDR5";
                case 27: return "LPDDR"; case 28: return "LPDDR2"; case 29: return "LPDDR3"; case 30: return "LPDDR4"; case 35: return "LPDDR5";
                default: return "";
            }
        }
        static string Gb(double mb) { return mb >= 1024 ? (mb / 1024.0).ToString(mb % 1024 == 0 ? "0" : "0.#", CultureInfo.InvariantCulture) + " GB" : mb.ToString("0", CultureInfo.InvariantCulture) + " MB"; }

        // tipo do slot de expansao (tabela 45 do SMBIOS) -> "PCIe 4.0 x16", "M.2 (chave M)"...
        static string SlotType(int t, int width)
        {
            string[] wn = { "", "", "", "", "", "", "", "", "x1", "x2", "x4", "x8", "x12", "x16", "x32" };
            string w = width >= 0 && width < wn.Length ? wn[width] : "";
            string[] xw = { "", "x1", "x2", "x4", "x8", "x16" };
            if (t >= 0xA5 && t <= 0xAA) return "PCIe " + (t > 0xA5 ? xw[t - 0xA5] : w);
            if (t >= 0xAB && t <= 0xB0) return "PCIe 2.0 " + (t > 0xAB ? xw[t - 0xAB] : w);
            if (t >= 0xB1 && t <= 0xB6) return "PCIe 3.0 " + (t > 0xB1 ? xw[t - 0xB1] : w);
            if (t >= 0xB8 && t <= 0xBD) return "PCIe 4.0 " + (t > 0xB8 ? xw[t - 0xB8] : w);
            if (t >= 0xBE && t <= 0xC3) return "PCIe 5.0 " + (t > 0xBE ? xw[t - 0xBE] : w);
            if (t == 0xC4) return "PCIe 6.0+ " + w;
            switch (t)
            {
                case 0x06: case 0x0E: return "PCI";
                case 0x0F: case 0x10: case 0x11: case 0x13: return "AGP";
                case 0x12: return "PCI-X";
                case 0x14: return "M.2 (key A)";
                case 0x15: return "M.2 (key E, Wi-Fi)";
                case 0x16: return "M.2 (key B)";
                case 0x17: return "M.2 (key M, SSD)";
                case 0x1F: case 0x20: case 0x24: case 0x25: return "U.2";
                case 0x21: case 0x22: case 0x23: return "Mini PCIe";
                default: return w.Length > 0 ? "Slot " + w : "";
            }
        }
        static string PortType(int t, int inner)
        {
            switch (t)
            {
                case 0x10: return "USB";
                case 0x0D: return "PS/2 keyboard";
                case 0x0E: return "PS/2 mouse";
                case 0x1C: return "Video";
                case 0x1D: return "Audio";
                case 0x1F: return "Network";
                case 0x20: return "SATA";
                case 0x21: return "SAS";
                case 0x23: return "Thunderbolt";
                case 0x11: return "FireWire";
                case 0x1E: return "Modem";
                case 0x0F: return "SCSI";
            }
            if (t >= 0x01 && t <= 0x05) return "Parallel";
            if (t >= 0x06 && t <= 0x0C) return "Serial (COM)";
            if (inner == 0x22) return "SATA";
            if (inner == 0x23) return "USB-C";
            if (inner == 0x1F) return "Audio";
            return "Other";
        }
        static string Join(List<string> l, int max)
        {
            // v1.59: nomes repetidos aparecem uma vez com "(2x)" (antes "Controladoras USB: 3:" listava so 2 nomes)
            List<string> u = new List<string>(); Dictionary<string, int> n = new Dictionary<string, int>();
            foreach (string s in l) if (s.Length > 0) { if (!u.Contains(s)) { u.Add(s); n[s] = 0; } n[s]++; }
            for (int i = 0; i < u.Count; i++) if (n[u[i]] > 1) u[i] = u[i] + " (" + n[u[i]] + "x)";
            if (u.Count <= max) return string.Join(", ", u.ToArray());
            return string.Join(", ", u.GetRange(0, max).ToArray()) + " (+" + (u.Count - max) + ")";
        }

        public static MoboData Collect()
        {
            MoboData d = new MoboData();
            List<string[]> R = d.Rows;
            Action<string, string> add = delegate(string k, string v) { if (!string.IsNullOrEmpty(v) && !Junk(v)) R.Add(new string[] { k, v.Trim() }); };
            Action<string> sec = delegate(string t) { R.Add(new string[] { "--- " + t + " ---", " " }); };

            List<Smbios.St> sm = Smbios.Read();
            Smbios.St t0 = Smbios.First(sm, 0), t2 = Smbios.First(sm, 2), t3 = Smbios.First(sm, 3), t4 = Smbios.First(sm, 4);
            Dictionary<string, string> bb = Wmi1("Win32_BaseBoard", "Manufacturer", "Product", "Version", "SerialNumber");
            Dictionary<string, string> cs = Wmi1("Win32_ComputerSystem", "Manufacturer", "Model", "SystemFamily", "SystemSKUNumber");
            Dictionary<string, string> csp = Wmi1("Win32_ComputerSystemProduct", "Version");
            Dictionary<string, string> bi = Wmi1("Win32_BIOS", "Manufacturer", "SMBIOSBIOSVersion", "ReleaseDate");
            Dictionary<string, string> cpu = Wmi1("Win32_Processor", "Name", "Manufacturer", "SocketDesignation");

            string maker = Pick(bb["Manufacturer"], t2 != null ? t2.Str(4) : "");
            string product = Pick(bb["Product"], t2 != null ? t2.Str(5) : "");
            d.RevRaw = (bb["Version"].Length > 0 ? bb["Version"] : (t2 != null ? t2.Str(6) : "")).Trim();
            d.Rev = Junk(d.RevRaw) || !RevLike(d.RevRaw) ? "" : d.RevRaw;
            d.Rev = Regex.Replace(d.Rev, @"^rev(ision)?[\s.:]*", "", RegexOptions.IgnoreCase).Trim();   // v1.57: "Rev 1.xx" -> "1.xx" (o rotulo ja diz Revisao)   // v1.56: ex. Samsung grava "SGL8992A0K-C01-G002-S0001+10.0.15063"
            string serial = Pick(bb["SerialNumber"], t2 != null ? t2.Str(7) : "");
            string sysMaker = Pick(cs["Manufacturer"], ""), sysModel = Pick(cs["Model"], ""), family = Pick(cs["SystemFamily"], ""), sku = Pick(cs["SystemSKUNumber"], "");
            if (BrandOf(sysMaker) == "Lenovo" && !Junk(csp["Version"])) sysModel = csp["Version"].Trim();   // Lenovo: o nome comercial fica em Version
            bool laptop;
            string chassis = Chassis(t3 != null ? (t3.B(5) & 0x7F) : 0, out laptop);
            d.Laptop = laptop;
            d.Maker = maker.Length > 0 ? maker : sysMaker;
            d.Brand = BrandOf(d.Maker);
            d.Board = product;
            bool boardFirst = !laptop && BoardMaker(d.Brand) && product.Length > 0;
            d.Model = boardFirst ? product : (sysModel.Length > 0 ? sysModel : product);
            d.CpuVendor = Brands.Cpu(cpu["Manufacturer"], cpu["Name"]);
            // v1.54: versao do AGESA (AMD), lida das tabelas do firmware (SMBIOS / ACPI)
            if (d.CpuVendor == "AMD") { try { d.Agesa = FwScan.Agesa(); } catch (Exception) { } if (d.Agesa.Length > 0) d.AgesaSrc = "firmware"; }

            // BIOS
            d.BiosVendor = Pick(bi["Manufacturer"], t0 != null ? t0.Str(4) : "");
            d.BiosVer = Pick(bi["SMBIOSBIOSVersion"], t0 != null ? t0.Str(5) : "");
            string bdate = t0 != null ? t0.Str(8) : "";
            Match dm = Regex.Match(bdate, @"^(\d{1,2})/(\d{1,2})/(\d{4})$");
            if (dm.Success) d.BiosDate = int.Parse(dm.Groups[2].Value).ToString("00") + "/" + int.Parse(dm.Groups[1].Value).ToString("00") + "/" + dm.Groups[3].Value;
            else if (bi["ReleaseDate"].Length >= 8) d.BiosDate = bi["ReleaseDate"].Substring(6, 2) + "/" + bi["ReleaseDate"].Substring(4, 2) + "/" + bi["ReleaseDate"].Substring(0, 4);
            if (d.BiosDate.Length == 10) d.BiosDate = d.BiosDate.Substring(6, 4) + "-" + d.BiosDate.Substring(3, 2) + "-" + d.BiosDate.Substring(0, 2);
            d.Ami = d.BiosVendor.IndexOf("American Megatrends", StringComparison.OrdinalIgnoreCase) >= 0 || Regex.IsMatch(d.BiosVendor, @"\bAMI\b");
            string rom = "";
            if (t0 != null && t0.B(9) >= 0)
            {
                int rb = t0.B(9);
                if (rb != 0xFF) { int kb = (rb + 1) * 64; rom = kb >= 1024 ? Gb(kb / 1024.0) : kb + " KB"; }
                else if (t0.W(0x18) > 0) { int e = t0.W(0x18); int sz = e & 0x3FFF; rom = sz + (((e >> 14) & 3) == 1 ? " GB" : " MB"); }
            }
            string ec = "";
            if (t0 != null && t0.B(0x16) >= 0 && t0.B(0x16) != 0xFF) ec = t0.B(0x16) + "." + t0.B(0x17);

            // soquete e memoria
            d.Socket = Pick(t4 != null ? t4.Str(4) : "", cpu["SocketDesignation"]);
            int slots = 0; double maxKb = 0; int ecc = -1;
            foreach (Smbios.St a in Smbios.All(sm, 16))
            {
                if (a.B(5) != 3) continue;   // so a memoria do sistema
                if (a.W(0x0D) > 0) slots += a.W(0x0D);
                long mk = a.D(7);
                if (mk == 0x80000000L && a.Q(0x0F) > 0) maxKb += a.Q(0x0F) / 1024.0;
                else if (mk > 0) maxKb += mk;
                if (ecc < 0) ecc = a.B(6);
            }
            List<string[]> dimms = new List<string[]>(); int used = 0; double totMb = 0; string mtype = ""; int mspeed = 0;
            foreach (Smbios.St m in Smbios.All(sm, 17))
            {
                int sz = m.W(0x0C); double mb = 0;
                if (sz == 0x7FFF && m.D(0x1C) > 0) mb = m.D(0x1C);
                else if (sz > 0 && sz != 0xFFFF) mb = (sz & 0x8000) != 0 ? (sz & 0x7FFF) / 1024.0 : sz;
                string loc = m.Str(0x10); if (loc.Length == 0) loc = m.Str(0x11); else loc = RamInfo.Label(loc, m.Str(0x11));   // v1.55: com o canal
                if (mb <= 0) { dimms.Add(new string[] { loc, "empty" }); continue; }
                used++; totMb += mb;
                string ty = MemType(m.B(0x12)); if (mtype.Length == 0) mtype = ty;
                int sp = m.W(0x20) > 0 && m.F.Length > 0x21 ? m.W(0x20) : m.W(0x15);
                if (sp > 0 && sp != 0xFFFF && mspeed == 0) mspeed = sp;
                string maker2 = m.Str(0x17), part = m.Str(0x1A);
                string v = Gb(mb) + (ty.Length > 0 ? " " + ty : "") + (sp > 0 && sp != 0xFFFF ? " " + sp + " MT/s" : "");
                string mp = ((Junk(maker2) ? "" : maker2) + " " + (Junk(part) ? "" : part)).Trim();
                dimms.Add(new string[] { loc, v + (mp.Length > 0 ? " — " + mp : "") });
            }
            if (slots == 0) slots = dimms.Count;

            // chipset
            d.Chipset = Chipset(d.Brand, laptop, product);

            // ---- linhas ----
            sec("Motherboard");
            add("Manufacturer", maker);
            add("Model", product);
            add("Revision", d.Rev);
            if (d.Rev.Length == 0 && !Junk(d.RevRaw)) add("Board version (maker's text)", d.RevRaw);   // v1.56
            add("Serial number", serial);
            add("Chipset", d.Chipset);
            add("Case", chassis);
            if (sysModel.Length > 0 && !string.Equals(sysModel, product, StringComparison.OrdinalIgnoreCase))
            {
                sec("System (PC / laptop)");
                add("System maker", sysMaker);
                add("System model", sysModel);
                add("System family", family);
                add("SKU", sku);
            }
            sec("BIOS / UEFI");
            add("BIOS vendor", d.BiosVendor);
            add("BIOS version", d.BiosVer);
            add("BIOS date", d.BiosDate);
            if (d.CpuVendor == "AMD") add("AGESA version (AMD)", d.Agesa.Length > 0 ? d.Agesa : "not reported by the BIOS");
            add("ROM size", rom);
            if (Smbios.Major > 0) add("SMBIOS version", Smbios.Major + "." + Smbios.Minor);
            add("Embedded controller (EC) firmware", ec);
            add("UEFI boot mode", Platform.UefiText());
            add("Secure Boot", Platform.SecureBoot());
            try { List<string[]> sl = Platform.Slow(); if (sl.Count > 0) add("TPM", sl[0][1]); } catch (Exception) { }

            sec("Processor and memory");
            add("Socket", d.Socket);
            add("Installed processor", Regex.Replace(cpu["Name"], @"\s+", " "));
            if (slots > 0) add("Memory slots", slots + " (" + used + " in use)");
            if (maxKb > 0) add("Maximum supported memory (reported by the BIOS)", Gb(maxKb / 1024.0));
            if (totMb > 0) add("Installed memory", Gb(totMb) + (mtype.Length > 0 ? " " + mtype : "") + (mspeed > 0 ? " — " + mspeed + " MT/s" : ""));
            if (ecc > 0)
            {
                string es = ecc == 3 ? "no" : ecc == 5 || ecc == 6 ? "ECC" : ecc == 4 ? "parity" : ecc == 7 ? "CRC" : "";
                add("Error correction (ECC)", es);
            }
            foreach (string[] dm2 in dimms) if (dm2[0].Length > 0) R.Add(new string[] { "Slot " + dm2[0], dm2[1] });

            List<Smbios.St> s9 = Smbios.All(sm, 9);
            if (s9.Count > 0)
            {
                int inUse = 0; foreach (Smbios.St s in s9) if (s.B(7) == 4) inUse++;
                sec("Expansion slots (as reported by the BIOS)");
                add("Expansion slots", s9.Count + " (" + inUse + " in use)");
                foreach (Smbios.St s in s9)
                {
                    string ty = SlotType(s.B(5), s.B(6)).Trim();
                    string us = s.B(7) == 4 ? "in use" : s.B(7) == 3 ? "available" : s.B(7) == 5 ? "unavailable" : "";
                    string nm = s.Str(4); if (nm.Length == 0) nm = "Slot " + (R.Count);
                    string v = (ty + (us.Length > 0 ? (ty.Length > 0 ? " — " : "") + us : "")).Trim();
                    R.Add(new string[] { nm, v.Length > 0 ? v : "-" });
                }
            }

            List<Smbios.St> s8 = Smbios.All(sm, 8);
            if (s8.Count > 0)
            {
                Dictionary<string, List<string>> ports = new Dictionary<string, List<string>>();
                List<string> order = new List<string>();
                foreach (Smbios.St s in s8)
                {
                    string k = PortType(s.B(8), s.B(5) == 0 ? s.B(7) : s.B(5));
                    string nm = s.Str(4); if (nm.Length == 0) nm = s.Str(6);
                    if (!ports.ContainsKey(k)) { ports[k] = new List<string>(); order.Add(k); }
                    ports[k].Add(nm);
                }
                sec("Connectors (as reported by the BIOS)");
                foreach (string k in order) R.Add(new string[] { k, ports[k].Count + ": " + Join(ports[k], 10) });
            }

            // dispositivos integrados
            sec("Onboard devices and controllers");
            List<string> snd = new List<string>();
            foreach (string n in WmiAll("SELECT Name FROM Win32_SoundDevice", "Name"))
                if (!Regex.IsMatch(n, @"NVIDIA|AMD High Definition Audio|Intel\(R\) Display Audio|Virtual|Steam Streaming|VB-Audio|Voicemeeter|Broadcast|Oculus|Bluetooth", RegexOptions.IgnoreCase)) snd.Add(n);
            add("Audio", Join(snd, 4));
            List<string> net = new List<string>();
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, PNPDeviceID FROM Win32_NetworkAdapter WHERE PhysicalAdapter = TRUE"))
                using (ManagementObjectCollection col = s.Get())
                    foreach (ManagementBaseObject mo in col)
                    {
                        string n = CpuInfo.P(mo, "Name") ?? "", pn = CpuInfo.P(mo, "PNPDeviceID") ?? "";
                        if (pn.StartsWith("PCI\\", StringComparison.OrdinalIgnoreCase) && !Regex.IsMatch(n, @"Virtual|VPN|Hyper-V|TAP-|WAN Miniport|Bluetooth", RegexOptions.IgnoreCase)) net.Add(n);
                        mo.Dispose();
                    }
            }
            catch (Exception) { }
            add("Network (Ethernet / Wi-Fi)", Join(net, 4));
            List<string> usb = WmiAll("SELECT Name FROM Win32_USBController", "Name");
            if (usb.Count > 0) add("USB controllers", usb.Count + ": " + Join(usb, 3));
            List<string> sto = WmiAll("SELECT Name FROM Win32_IDEController", "Name");
            foreach (string n in WmiAll("SELECT Name FROM Win32_SCSIController", "Name"))
                if (!Regex.IsMatch(n, @"Storage Spaces|iSCSI|Virtual", RegexOptions.IgnoreCase)) sto.Add(n);
            add("Storage controllers", Join(sto, 4));

            // sensores (Super I/O e controlador embarcado, pelo LibreHardwareMonitor)
            Dictionary<string, int[]> chips = new Dictionary<string, int[]>();
            List<string> corder = new List<string>();
            try
            {
                foreach (Sn s in SensorHub.PcSensors)
                {
                    string chip = SensorHub.BoardChip(s.Group);   // v1.55: o chip fica dentro da placa-mae ("Placa-mãe - <placa> > <chip>")
                    if (chip == null) continue;
                    int[] c;
                    if (!chips.TryGetValue(chip, out c)) { c = new int[3]; chips[chip] = c; corder.Add(chip); }
                    if (s.Type == "Temperature") c[0]++; else if (s.Type == "Fan") c[1]++; else if (s.Type == "Voltage") c[2]++;
                }
            }
            catch (Exception) { }
            if (corder.Count > 0)
            {
                sec("Board sensors");
                foreach (string ch in corder)
                {
                    int[] c = chips[ch];
                    string k = ch.StartsWith("EC: ") ? "Embedded controller (EC)" : "Super I/O chip";
                    string nm = ch.StartsWith("EC: ") ? ch.Substring(4) : ch;
                    R.Add(new string[] { k, nm + " — " + c[0] + " temperatures" + ", " + c[1] + " fans" + ", " + c[2] + " voltages" });
                }
            }

            // principais informacoes (grade do cabecalho)
            Action<string, string> head = delegate(string k, string v) { if (!string.IsNullOrEmpty(v) && !Junk(v) && d.Head.Count < 6) d.Head.Add(new string[] { k, v }); };
            head("Chipset", d.Chipset);
            head("Socket", d.Socket);
            head("BIOS", d.BiosVer);
            if (d.Agesa.Length > 0) head("AGESA", FwScan.Ver(d.Agesa)); else head("BIOS date", d.BiosDate);   // v1.54 (v1.64: so a versao no cabecalho)
            if (slots > 0) head("RAM slots", slots + " (" + used + " in use)");
            if (maxKb > 0) head("Max. memory", Gb(maxKb / 1024.0));
            head("Case", chassis);
            head("Revision", d.Rev);
            return d;
        }
    }

    // ------------------------------------------------------------------
    //  v1.54: versao do AGESA (AMD) e relatorio de diagnostico (so leitura)
    // ------------------------------------------------------------------

    // AGESA: muitas placas AMD guardam "AGESA!V9 ComboAm4v2PI 1.2.0.Cc" no SMBIOS (tipo 40 / textos OEM) ou numa tabela ACPI.
    // Quando a BIOS nao informa, procura na descricao da BIOS instalada (ou da ultima anterior que citou o AGESA) no site do fabricante.
    static class FwScan
    {
        [DllImport("kernel32.dll")] static extern uint EnumSystemFirmwareTables(uint sig, byte[] buf, uint size);
        [DllImport("kernel32.dll")] static extern uint GetSystemFirmwareTable(uint sig, uint id, byte[] buf, uint size);
        static byte[] Table(uint sig, uint id)
        {
            try
            {
                uint n = GetSystemFirmwareTable(sig, id, null, 0);
                if (n == 0 || n > 32 * 1024 * 1024) return null;
                byte[] b = new byte[n];
                return GetSystemFirmwareTable(sig, id, b, n) == 0 ? null : b;
            }
            catch (Exception) { return null; }
        }
        // "...AGESA ComboAM5 PI 1.2.0.3..." -> "ComboAM5PI 1.2.0.3" (o ultimo citado no texto)
        public static string Parse(string s)
        {
            if (string.IsNullOrEmpty(s) || s.IndexOf("AGESA", StringComparison.OrdinalIgnoreCase) < 0) return "";
            MatchCollection ms = Regex.Matches(s, @"AGESA([^\r\n]{0,40}?)(\d{1,2}\.\d{1,2}\.\d{1,2}\.[0-9A-Za-z]{1,4}(?:\s?Patch\s?[A-Za-z0-9])?)(?![0-9A-Za-z]|\.\d)", RegexOptions.IgnoreCase);
            if (ms.Count == 0) return "";
            Match m = ms[ms.Count - 1];
            Match nm = Regex.Match(m.Groups[1].Value, @"(?i:combo)[A-Za-z0-9\-]*(?:\s?PI)?|[A-Za-z][A-Za-z0-9]*\s?PI(?:-[A-Za-z0-9]+)?");   // v1.59: aceita "V2 PI" (com espaco)
            return (nm.Success ? Regex.Replace(nm.Value, @"\s+", "") + " " : "") + m.Groups[2].Value;
        }
        // v1.64: so o numero da versao, para o cabecalho ("ComboAm4v2PI 1.2.0.Ca" -> "1.2.0.Ca"; "... 1.2.0.3 Patch A" -> "1.2.0.3 Patch A");
        // sem numero reconhecivel, o texto como veio
        public static string Ver(string a)
        {
            if (string.IsNullOrEmpty(a)) return a ?? "";
            Match m = Regex.Match(a, @"\d{1,2}\.\d{1,2}\.\d{1,2}\.[0-9A-Za-z]{1,4}(?:\s?Patch\s?[A-Za-z0-9])?(?![0-9A-Za-z])", RegexOptions.IgnoreCase);
            return m.Success ? m.Value : a;
        }
        static string cache;
        public static string Agesa()
        {
            if (cache != null) return cache;
            string r = "";
            const uint RSMB = 0x52534D42, ACPI = 0x41435049;
            Encoding lat = Encoding.GetEncoding(28591);
            Func<byte[], string> scan = delegate(byte[] b) { return b == null ? "" : Parse(lat.GetString(b).Replace('\0', ' ')); };
            r = scan(Table(RSMB, 0));
            if (r.Length == 0)
                try
                {
                    uint n = EnumSystemFirmwareTables(ACPI, null, 0);
                    if (n > 0 && n < 65536)
                    {
                        byte[] ids = new byte[n];
                        if (EnumSystemFirmwareTables(ACPI, ids, n) > 0)
                            for (int i = 0; i + 4 <= ids.Length && r.Length == 0; i += 4) r = scan(Table(ACPI, BitConverter.ToUInt32(ids, i)));
                    }
                }
                catch (Exception) { }
            cache = r;
            return r;
        }

        // versao do site x versao instalada: MSI "7C56vAA" = "A.A0"; ASRock "4.00" = "P4.00"; ASUS "3205"; Gigabyte "F20d"
        static string N(string s) { return Regex.Replace((s ?? "").ToLowerInvariant(), "[^0-9a-z]", ""); }
        public static bool SameVer(BiosFile f, string installed)
        {
            string i = N(installed), v = f.Version;
            // v1.75: notebook ASUS informa "GA401IV.220"; o site lista "220"
            Match nb = Regex.Match((installed ?? "").Trim(), @"^(?=[^.]*[A-Za-z])[0-9A-Za-z_\-]{4,}\.(\d{3,4})$");
            if (nb.Success && nb.Groups[1].Value == (v ?? "").Trim()) return true;
            if (i.Length == 0) return false;
            Match msi = Regex.Match(v ?? "", @"^[0-9A-Za-z]{4}v([0-9A-Za-z]+)");
            if (msi.Success) v = msi.Groups[1].Value;
            string s = N(v);
            if (s.Length == 0) s = N(Regex.Match(f.Title ?? "", @"\(([^)]+)\)").Groups[1].Value);
            if (s.Length == 0) return false;
            // v1.59: o "0" a mais so vale quando a versao instalada tem ponto ("1.7" = "1.70", MSI "AA" = "A.A0"); antes a Gigabyte F2 batia com a F20
            bool dot = (installed ?? "").IndexOf('.') >= 0;
            return i == s || (dot && i == s + "0") || (s.Length >= 3 && i.Length == s.Length + 1 && i.EndsWith(s) && char.IsLetter(i[0]));
        }
        // data da BIOS como o MoboInfo guarda ("dd/MM/aaaa" ou, em ingles, "aaaa-MM-dd")
        static DateTime BiosDt(string s)
        {
            DateTime t;
            return DateTime.TryParseExact((s ?? "").Trim(), new string[] { "dd/MM/yyyy", "yyyy-MM-dd" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t : DateTime.MinValue;
        }
        public static string FromVendor(MoboData d, BiosFind r, out string src)
        {
            src = "";
            if (d == null || r == null || r.Files.Count == 0) return "";
            // da mais nova para a mais antiga (pela data, quando todas tem data)
            List<BiosFile> fs = new List<BiosFile>(r.Files);
            bool dated = true;
            foreach (BiosFile f in fs) if (f.Date == DateTime.MinValue) { dated = false; break; }
            if (dated)
            {
                List<BiosFile> orig = new List<BiosFile>(fs);
                fs.Sort(delegate(BiosFile x, BiosFile y) { int c = y.Date.CompareTo(x.Date); return c != 0 ? c : orig.IndexOf(x).CompareTo(orig.IndexOf(y)); });
            }
            int at = -1; bool est = false;
            for (int i = 0; i < fs.Count; i++) if (SameVer(fs[i], d.BiosVer)) { at = i; break; }
            // v1.57: a BIOS instalada pode ter saido do site (ex.: MSI A320M-A PRO 1.70): usa a mais nova com data ate a da instalada
            if (at < 0 && dated)
            {
                DateTime bd = BiosDt(d.BiosDate);
                if (bd != DateTime.MinValue)
                    for (int i = 0; i < fs.Count; i++) if (fs[i].Date <= bd.AddDays(3)) { at = i; est = true; break; }
            }
            if (at < 0) return "";
            for (int i = at; i < fs.Count; i++)
            {
                BiosFile f = fs[i];
                string a = Parse(f.Desc + " " + f.Title);
                if (a.Length == 0) continue;
                string ver = Regex.Replace(f.Version.Length > 0 ? f.Version : f.Title, @"\s*\(\s*beta[^)]*\)", " beta", RegexOptions.IgnoreCase).Trim();   // v1.56: sem parenteses duplos
                src = i == at
                    ? "from the BIOS " + ver + " notes on the " + d.Brand + " website"
                    : "from the " + d.Brand + " website: last version mentioned, in BIOS " + ver + ", older than the installed one";
                if (est) src = "estimated by date (the installed BIOS " + d.BiosVer + " is no longer on the website): " + src;
                return a;
            }
            return "";
        }
        static readonly Dictionary<string, string[]> vend = new Dictionary<string, string[]>();
        // pagina da placa-mae: le a lista de BIOS do site uma vez por placa/versao
        public static string VendorCached(MoboData d, out string src)
        {
            string key = d.Brand + "|" + d.Board + "|" + d.BiosVer;
            string[] v;
            lock (vend) if (vend.TryGetValue(key, out v)) { src = v[1]; return v[0]; }
            string a = "";
            src = "";
            try { a = FromVendor(d, MoboWeb.Find(d), out src); } catch (Exception) { a = ""; src = ""; }
            lock (vend) vend[key] = new string[] { a, src };
            return a;
        }
    }
}
