// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Sensores (LibreHardwareMonitor, ACPI, CPU)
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
    //  Sensor generico (vem do LibreHardwareMonitor ou do NVML)
    // ------------------------------------------------------------------
    class Sn
    {
        public string Group, Name, Type;
        public Func<float?> Get;
        public LHM.ISensor Ls;
        public bool IsGpu;
        float prevV = float.NaN;
        public DateTime Mudou = DateTime.MinValue;   // v1.64: ultima vez que o valor mudou (UTC)
        public string Reserva;   // v1.64: sensor generico de reserva do Windows: o tipo nativo que o desliga (o leitor padrao ja le esse tipo)
        public string FixFrom; public float FixMul = 1f;   // v1.68 (F5): nome que o LHM deu (mapa errado da placa) e o fator aplicado (BoardFix)
        public string Area
        {
            get
            {
                if (IsGpu) return "GPU";
                if (Group.StartsWith("Processor")) return "CPU";
                if (Group.StartsWith("Motherboard")) return "Motherboard";
                if (Group.StartsWith("RAM")) return "RAM";
                if (Group.StartsWith("Storage")) return "Disks";
                if (Group.StartsWith("Cooler")) return "Coolers";
                if (Group.StartsWith("Network")) return "Network";
                return "Others";
            }
        }
        public bool InArea(string a) { if (a == "Fans") return Type == "Fan" || Type == "Control"; return Area == a; }
        // exclui "distancia ate o TjMax", limites e alarmes (nao sao temperaturas reais)
        public bool IsRealTemp
        {
            get
            {
                if (Type != "Temperature") return false;
                string n = Name.ToLower();
                return n.IndexOf("distance") < 0 && n.IndexOf("tjmax") < 0 && n.IndexOf("limit") < 0 && n.IndexOf("critical") < 0 &&
                       n.IndexOf("warning") < 0 && n.IndexOf("target") < 0 && n.IndexOf("threshold") < 0;
            }
        }
        object lastBox;
        public float? Last { get { object o = lastBox; return o == null ? null : (float?)(float)o; } }
        public float Min, Max;
        bool seen;
        public bool Seen { get { return seen; } }
        public float? AlertAbove;
        public DateTime LastBeep = DateTime.MinValue;
        // chave estavel (sem acentos): configuracoes salvas por versoes antigas continuam valendo
        string kG, kN, kK;
        public string Key
        {
            get
            {
                if (kK != null && object.ReferenceEquals(Group, kG) && object.ReferenceEquals(Name, kN)) return kK;
                kG = Group; kN = Name; kK = NoAcc(Group) + "~:~" + NoAcc(Name); return kK;
            }
        }
        static string NoAcc(string t)
        {
            if (string.IsNullOrEmpty(t)) return t;
            string d = t.Normalize(NormalizationForm.FormD); StringBuilder sb = new StringBuilder(d.Length);
            foreach (char c in d) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }
        public void ResetMinMax() { float? l = Last; if (l.HasValue) { Min = l.Value; Max = l.Value; } }
        public string Category
        {
            get
            {
                switch (Type)
                {
                    case "Temperature": return "Temperature";
                    case "Load": case "Level": return "Usage (%)";
                    case "Clock": case "Frequency": return "Clock";
                    case "Power": case "Energy": return "Power";
                    case "Voltage": return "Voltage";
                    case "Current": return "Current";
                    case "Fan": return "Fan";
                    case "Control": return "Control (%)";
                    case "Data": case "SmallData": return "Memory/Data";
                    case "Throughput": return "Data rate";
                    default: return "Others";
                }
            }
        }
        public void Poll()
        {
            float? v = null;
            try { v = Get(); } catch (Exception) { }
            if (v.HasValue && (float.IsNaN(v.Value) || float.IsInfinity(v.Value))) v = null;
            // leituras impossiveis (driver sem acesso ao sensor): 0 C / 0 V / temperatura absurda -> sem leitura
            if (v.HasValue && Type == "Temperature" && (v.Value <= 0f || v.Value > 150f)) v = null;
            if (v.HasValue && Type == "Voltage" && v.Value == 0f) v = null;
            // porcentagens fora de 0..100 (contadores D3D do Windows as vezes dao -4500293 % ou 237 %): leitura invalida -> descarta
            if (v.HasValue && (Type == "Load" || Type == "Control" || Type == "Level") && (v.Value < 0f || v.Value > 100.5f)) v = null;
            lastBox = v.HasValue ? (object)v.Value : null;
            if (!v.HasValue) return;
            if (v.Value != prevV) { prevV = v.Value; Mudou = DateTime.UtcNow; }   // v1.64: para o relatorio achar leitura travada
            if (!seen) { Min = Max = v.Value; seen = true; }
            else { Min = Math.Min(Min, v.Value); Max = Math.Max(Max, v.Value); }
        }
        public static string Unit(string t)
        {
            switch (t)
            {
                case "Temperature": return "\u00B0C";
                case "Load": case "Control": case "Level": return "%";
                case "Fan": return "RPM";
                case "Clock": return "MHz";
                case "Frequency": return "Hz";
                case "Power": return "W";
                case "Voltage": return "V";
                case "Current": return "A";
                case "Data": return "GB";
                case "SmallData": return "MB";
                case "Throughput": return "B/s";
                case "Flow": return "L/h";
                case "Energy": return "mWh";
                case "Noise": return "dBA";
                case "TimeSpan": return "s";
                default: return "";
            }
        }
        public string Fmt(float? v)
        {
            if (!v.HasValue) return "-";
            return Conv(v.Value).ToString("0.##") + " " + UName;
        }

        // ---------- unidades de medida (escolhidas com o botao direito; salvas e usadas tambem no overlay) ----------
        public class UDef { public string Name; public double Mul, Add; public UDef(string n, double m, double a) { Name = n; Mul = m; Add = a; } }
        static readonly Dictionary<string, UDef[]> UDefs = new Dictionary<string, UDef[]>
        {
            { "Temperature", new UDef[] { new UDef("\u00B0C", 1, 0), new UDef("\u00B0F", 1.8, 32), new UDef("K", 1, 273.15) } },
            { "Data", new UDef[] { new UDef("GB", 1, 0), new UDef("MB", 1024, 0), new UDef("KB", 1048576, 0), new UDef("TB", 1.0 / 1024, 0) } },
            { "SmallData", new UDef[] { new UDef("MB", 1, 0), new UDef("KB", 1024, 0), new UDef("GB", 1.0 / 1024, 0) } },
            { "Throughput", new UDef[] { new UDef("B/s", 1, 0), new UDef("KB/s", 1.0 / 1024, 0), new UDef("MB/s", 1.0 / 1048576, 0), new UDef("Mb/s", 8e-6, 0), new UDef("Gb/s", 8e-9, 0) } },
            { "Clock", new UDef[] { new UDef("MHz", 1, 0), new UDef("GHz", 0.001, 0) } },
            { "Frequency", new UDef[] { new UDef("Hz", 1, 0), new UDef("kHz", 0.001, 0), new UDef("MHz", 1e-6, 0) } },
            { "Power", new UDef[] { new UDef("W", 1, 0), new UDef("mW", 1000, 0), new UDef("kW", 0.001, 0) } },
            { "Energy", new UDef[] { new UDef("mWh", 1, 0), new UDef("Wh", 0.001, 0), new UDef("kWh", 1e-6, 0) } },
            { "Fan", new UDef[] { new UDef("RPM", 1, 0), new UDef("RPS", 1.0 / 60, 0) } },
            { "Voltage", new UDef[] { new UDef("V", 1, 0), new UDef("mV", 1000, 0) } },
            { "Current", new UDef[] { new UDef("A", 1, 0), new UDef("mA", 1000, 0) } },
            { "Flow", new UDef[] { new UDef("L/h", 1, 0), new UDef("L/min", 1.0 / 60, 0) } },
            { "TimeSpan", new UDef[] { new UDef("s", 1, 0), new UDef("min", 1.0 / 60, 0), new UDef("h", 1.0 / 3600, 0) } }
        };
        static Dictionary<string, int> unitSel; static int unitVer;
        int uVer = -1, uCache;
        public static UDef[] Defs(string type) { UDef[] d; return UDefs.TryGetValue(type, out d) ? d : null; }
        static void EnsureUnits()
        {
            if (unitSel != null) return;
            unitSel = new Dictionary<string, int>();
            string v = Settings.Get("units", "");
            foreach (string e in v.Split(new string[] { "~|~" }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] p = e.Split(new string[] { "~=~" }, StringSplitOptions.None); int n;
                if (p.Length == 2 && int.TryParse(p[1], out n)) unitSel[p[0]] = n;
            }
        }
        static void SaveUnits()
        {
            List<string> l = new List<string>();
            foreach (KeyValuePair<string, int> kv in unitSel) l.Add(kv.Key + "~=~" + kv.Value);
            Settings.Set("units", string.Join("~|~", l.ToArray()));
            unitVer++;
        }
        public int UnitIdx
        {
            get
            {
                if (uVer == unitVer) return uCache;
                UDef[] d = Defs(Type); int r = 0;
                if (d != null)
                {
                    EnsureUnits(); int v;
                    if (unitSel.TryGetValue("S|" + Key, out v) || unitSel.TryGetValue("T|" + Type, out v)) r = v >= 0 && v < d.Length ? v : 0;
                }
                uCache = r; uVer = unitVer; return r;
            }
        }
        public string UName { get { UDef[] d = Defs(Type); return d == null ? Unit(Type) : d[UnitIdx].Name; } }
        public float Conv(float v) { UDef[] d = Defs(Type); if (d == null) return v; UDef u = d[UnitIdx]; return (float)(v * u.Mul + u.Add); }
        public static int TypeUnit(string type) { EnsureUnits(); int v; return unitSel.TryGetValue("T|" + type, out v) ? v : 0; }
        public static void SetUnit(Sn s, int i) { EnsureUnits(); unitSel["S|" + s.Key] = i; SaveUnits(); }
        public static void SetTypeUnit(string type, int i)
        {
            EnsureUnits();
            if (i == 0) unitSel.Remove("T|" + type); else unitSel["T|" + type] = i;
            foreach (Sn x in SensorHub.AllSensors.ToArray()) if (x.Type == type) unitSel.Remove("S|" + x.Key);
            SaveUnits();
        }
        public static void ClearUnit(Sn s) { EnsureUnits(); unitSel.Remove("S|" + s.Key); SaveUnits(); }
        // monta o submenu de unidades (todos os sensores selecionados devem ser do mesmo tipo do primeiro)
        public static void FillUnitMenu(ToolStripMenuItem root, List<Sn> sel, bool perType, Action after)
        {
            root.DropDownItems.Clear();
            UDef[] ds = sel.Count > 0 ? Defs(sel[0].Type) : null;
            root.Enabled = ds != null;
            if (ds == null) return;
            Sn s0 = sel[0]; string type = s0.Type;
            for (int i = 0; i < ds.Length; i++)
            {
                int ii = i;
                ToolStripMenuItem it = new ToolStripMenuItem(ds[i].Name);
                it.Checked = perType ? TypeUnit(type) == i : s0.UnitIdx == i;
                it.Click += delegate
                {
                    if (perType) SetTypeUnit(type, ii);
                    else foreach (Sn x in sel) if (x.Type == type) SetUnit(x, ii);
                    if (after != null) after();
                };
                root.DropDownItems.Add(it);
            }
            if (!perType)
            {
                root.DropDownItems.Add(new ToolStripSeparator());
                ToolStripMenuItem d0 = new ToolStripMenuItem("Use the type default");
                d0.Click += delegate { foreach (Sn x in sel) ClearUnit(x); if (after != null) after(); };
                root.DropDownItems.Add(d0);
            }
        }
    }

    // ------------------------------------------------------------------
    //  Informacoes estaticas da CPU (WMI + registro + CPUID do Windows)
    // ------------------------------------------------------------------
    static class CpuInfo
    {
        [DllImport("kernel32.dll")] static extern bool IsProcessorFeaturePresent(uint f);

        public static string P(ManagementBaseObject mo, string name)
        {
            try { object o = mo[name]; return o == null ? null : o.ToString().Trim(); } catch (Exception) { return null; }
        }
        static string Arch(string a)
        {
            switch (a)
            {
                case "0": return "x86"; case "5": return "ARM"; case "6": return "Itanium"; case "9": return "x64"; case "12": return "ARM64";
                default: return a;
            }
        }
        static string Kb(string v) { return (string.IsNullOrEmpty(v) || v == "0") ? null : v + " KB"; }
        static string Mhz(string v) { return string.IsNullOrEmpty(v) ? null : v + " MHz"; }
        static string YesNo(string v) { return v == null ? null : (v.ToLower() == "true" ? "yes" : "no"); }

        public static List<string[]> Collect()
        {
            List<string[]> l = new List<string[]>();
            Action<string, string> add = delegate(string k, string v) { if (!string.IsNullOrEmpty(v)) l.Add(new string[] { k, v }); };
            int coresSum = 0, thrSum = 0;
            try
            {
                using (ManagementObjectSearcher srch = new ManagementObjectSearcher("SELECT * FROM Win32_Processor"))
                using (ManagementObjectCollection col = srch.Get())
                {
                    int n = col.Count, i = 0;
                    foreach (ManagementBaseObject mo in col)
                    {
                        i++;
                        string pre = n > 1 ? "CPU " + i + " - " : "";
                        add(pre + "Name", P(mo, "Name"));
                        add(pre + "Manufacturer", P(mo, "Manufacturer"));
                        add(pre + "Family / model / stepping", P(mo, "Description"));
                        add(pre + "Architecture", Arch(P(mo, "Architecture")));
                        add(pre + "Socket", P(mo, "SocketDesignation"));
                        add(pre + "Physical cores", P(mo, "NumberOfCores"));
                        add(pre + "Threads (logical processors)", P(mo, "NumberOfLogicalProcessors"));
                        int cv, tv;
                        if (int.TryParse(P(mo, "NumberOfCores"), out cv)) coresSum += cv;
                        if (int.TryParse(P(mo, "NumberOfLogicalProcessors"), out tv)) thrSum += tv;
                        if (i == 1) CpuId.Socket = P(mo, "SocketDesignation") ?? "";
                        add(pre + "Base clock", Mhz(P(mo, "MaxClockSpeed")));
                        add(pre + "Current clock (WMI)", Mhz(P(mo, "CurrentClockSpeed")));
                        add(pre + "External clock (BCLK)", Mhz(P(mo, "ExtClock")));
                        add(pre + "Cache L2", Kb(P(mo, "L2CacheSize")));
                        add(pre + "Cache L3", Kb(P(mo, "L3CacheSize")));
                        string aw = P(mo, "AddressWidth");
                        add(pre + "Address width", aw == null ? null : aw + " bits");
                        add(pre + "Processor ID", P(mo, "ProcessorId"));
                        add(pre + "Revision", P(mo, "Revision"));
                        mo.Dispose();
                    }
                }
            }
            catch (Exception ex) { add("Warning", "WMI unavailable: " + ex.Message); }

            if (l.Count <= 1)
            {
                try
                {
                    using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                    {
                        if (k != null)
                        {
                            add("Name", Convert.ToString(k.GetValue("ProcessorNameString")).Trim());
                            add("Identifier", Convert.ToString(k.GetValue("Identifier")));
                            add("Manufacturer", Convert.ToString(k.GetValue("VendorIdentifier")));
                            object mhz = k.GetValue("~MHz");
                            if (mhz != null) add("Base clock", mhz + " MHz");
                        }
                    }
                }
                catch (Exception) { }
                add("Threads (logical processors)", Bench.LogicalAll.ToString());
            }

            string[] fn = { "MMX", "SSE", "SSE2", "SSE3", "SSSE3", "SSE4.1", "SSE4.2", "AVX", "AVX2", "AVX-512" };
            uint[] fid = { 3, 6, 10, 13, 36, 37, 38, 39, 40, 41 };
            StringBuilder sb = new StringBuilder();
            try
            {
                for (int i = 0; i < fn.Length; i++)
                    if (IsProcessorFeaturePresent(fid[i])) { if (sb.Length > 0) sb.Append(", "); sb.Append(fn[i]); }
                add("Instruction sets", sb.ToString());
            }
            catch (Exception) { }

            CpuId.Cores = coresSum; if (thrSum > 0) CpuId.Threads = thrSum;
            add("--- Features and security (on / off) ---", " ");
            if (thrSum > 0 && coresSum > 0)
                add("Hyper-Threading / SMT", thrSum > coresSum ? "On (" + coresSum + " cores, " + thrSum + " threads)" : "Off (1 thread per core)");
            // v1.66: valor estranho do WMI nao derruba mais a lista (o resto continua aparecendo)
            try { l.AddRange(Platform.Fast()); } catch (Exception ex) { add("Warning", "Failed to read the platform resources: " + ex.Message); }
            try { l.AddRange(Platform.Slow()); } catch (Exception ex) { add("Warning", "Failed to read the platform resources (WMI): " + ex.Message); }
            return l;
        }
    }

    // ------------------------------------------------------------------
    //  Central de sensores
    // ------------------------------------------------------------------
    // ------------------------------------------------------------------
    //  Zonas termicas do Windows/ACPI (alternativa quando o driver nao le a CPU)
    // ------------------------------------------------------------------
    static class AcpiTemp
    {
        static Dictionary<string, float> vals = new Dictionary<string, float>();
        static object lk = new object();
        // v1.55: consulta que o Windows nao suporta neste PC (ex.: MSAcpi_ThermalZoneTemperature "Sem suporte") era repetida a cada leitura:
        // agora para na hora (classe inexistente / sem suporte / acesso negado) ou depois de 3 falhas seguidas
        static bool noPerf, noAcpi; static int failPerf, failAcpi;
        static bool Permanent(Exception ex)
        {
            ManagementException me = ex as ManagementException;
            return me != null && (me.ErrorCode == ManagementStatus.NotSupported || me.ErrorCode == ManagementStatus.InvalidClass || me.ErrorCode == ManagementStatus.InvalidNamespace
                || me.ErrorCode == ManagementStatus.AccessDenied || me.ErrorCode == ManagementStatus.InvalidQuery);
        }
        static readonly object rlk = new object();
        public static void Refresh()
        {
            if (!Th.Monitor.TryEnter(rlk)) return;   // v1.57: duas leituras ao mesmo tempo davam o "Sem suporte" 2x
            try { Refresh0(); } finally { Th.Monitor.Exit(rlk); }
        }
        static void Refresh0()
        {
            if (!noPerf)
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\CIMV2", "SELECT * FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation"))
                using (ManagementObjectCollection col = s.Get())
                    foreach (ManagementBaseObject mo in col)
                    {
                        string n = CpuInfo.P(mo, "Name"), hp = CpuInfo.P(mo, "HighPrecisionTemperature"), t = CpuInfo.P(mo, "Temperature");
                        double k, c = double.NaN;
                        if (hp != null && double.TryParse(hp, NumberStyles.Float, CultureInfo.InvariantCulture, out k) && k > 0) c = k / 10.0 - 273.15;
                        else if (t != null && double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out k) && k > 0) c = k - 273.15;
                        if (n != null && !double.IsNaN(c) && c > 0 && c < 150) lock (lk) vals[n] = (float)c;
                        mo.Dispose();
                    }
                failPerf = 0;
            }
            catch (Exception ex) { if (Permanent(ex) || ++failPerf >= 3) noPerf = true; }
            if (!noAcpi)
            try
            {
                using (ManagementObjectSearcher s2 = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM MSAcpi_ThermalZoneTemperature"))
                using (ManagementObjectCollection col2 = s2.Get())
                    foreach (ManagementBaseObject mo in col2)
                    {
                        string n = CpuInfo.P(mo, "InstanceName"), t = CpuInfo.P(mo, "CurrentTemperature");
                        double k;
                        if (n != null && t != null && double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out k) && k > 0)
                        {
                            double c = k / 10.0 - 273.15;
                            if (c > 0 && c < 150) lock (lk) vals["ACPI " + n] = (float)c;
                        }
                        mo.Dispose();
                    }
                failAcpi = 0;
            }
            catch (Exception ex) { if (Permanent(ex) || ++failAcpi >= 3) noAcpi = true; }
        }
        public static float? Get(string n) { lock (lk) { float v; return vals.TryGetValue(n, out v) ? (float?)v : null; } }
        public static List<string> Names() { lock (lk) return new List<string>(vals.Keys); }
    }

    static class SensorHub
    {
        static LHM.Computer pc;
        static List<Sn> all = new List<Sn>();
        public static List<Gpu> Gpus = new List<Gpu>();
        public static List<Sn> GpuSensors = new List<Sn>();
        public static List<Sn> PcSensors = new List<Sn>();
        public static List<Sn> AllSensors { get { return all; } }
        public static string Error;

        static List<LHM.IHardware> hwList = new List<LHM.IHardware>();
        static System.Threading.Thread worker;
        static volatile bool running;
        static int tickNo;
        public static volatile string AlertText;
        public static volatile int IntervalMs = 500;
        static DateTime lastSlow = DateTime.MinValue;
        // forca a proxima passada a reler tambem discos, rede e zonas termicas (que normalmente so atualizam a cada 5 s)
        static DateTime lastStick = DateTime.MinValue;   // v1.72: ultima leitura da temperatura dos pentes
        public static void RefreshNow() { lastSlow = DateTime.MinValue; lastStick = DateTime.MinValue; }
        public static void SetInterval(int ms)
        {
            IntervalMs = Math.Max(100, Math.Min(10000, ms));
            Settings.Set("interval", IntervalMs.ToString());
        }
        static void LoadInterval()
        {
            int v;
            if (int.TryParse(Settings.Get("interval", "500"), out v)) IntervalMs = Math.Max(100, Math.Min(10000, v));
        }

        public static Sn Pick(string groupPrefix, string type, params string[] names)
        {
            foreach (string nm in names)
            {
                foreach (Sn s in PcSensors)
                    if (s.Type == type && (type != "Temperature" || s.IsRealTemp) && s.Group.StartsWith(groupPrefix) && s.Seen && string.Equals(s.Name, nm, StringComparison.OrdinalIgnoreCase)) return s;
                foreach (Sn s in PcSensors)
                    if (s.Type == type && (type != "Temperature" || s.IsRealTemp) && s.Group.StartsWith(groupPrefix) && s.Seen && s.Name.IndexOf(nm, StringComparison.OrdinalIgnoreCase) >= 0) return s;
            }
            return null;
        }
        static string GuessVendor(string n)
        {
            string b = Brands.Gpu(n, "");
            return b.Length > 0 ? b : "Other";
        }
        // true se o driver de sensores esta lendo temperatura real da CPU (e nao so a zona termica do Windows)
        public static bool CpuDriverOk()
        {
            foreach (Sn s in PcSensors)
                if (s.Group.StartsWith("Processor") && !s.Group.Contains("Thermal zone") && s.IsRealTemp && s.Seen) return true;
            return false;
        }
        public static float? CpuTemp()
        {
            Sn s = Pick("Processor", "Temperature", "CPU Package", "Package", "Tdie", "CCD", "Core Max", "Core Average", "Tctl", "Core", "");
            return s != null ? s.Last : null;
        }


        static string Kind(string t)
        {
            switch (t)
            {
                case "Cpu": return "Processor";
                case "Motherboard": return "Motherboard";
                case "SuperIO": return "Motherboard (Super I/O)";
                case "Memory": return "RAM";
                case "Storage": return "Storage (HDD/SSD)";
                case "Cooler": return "Cooler / Water cooler";
                case "Network": return "Network";
                case "Controller": return "Controller";
                case "Battery": return "Battery";
                case "Psu": return "Power supply";
                case "EmbeddedController": return "Embedded controller";
                default: return t;
            }
        }


        static string FallbackGpuName(Gpu g)
        {
            try
            {
                using (ManagementObjectSearcher vs = new ManagementObjectSearcher("SELECT Name FROM Win32_VideoController"))
                using (ManagementObjectCollection vc = vs.Get())
                    foreach (ManagementBaseObject vm in vc)
                    {
                        string vn = CpuInfo.P(vm, "Name");
                        vm.Dispose();
                        if (!string.IsNullOrEmpty(vn) && GuessVendor(vn) == g.Vendor) return vn;
                    }
            }
            catch (Exception) { }
            return g.Vendor + " GPU";
        }

        // v1.55: tipo de hardware de cada grupo de sensores (o Super I/O e o EC ficam DENTRO da placa-mae: "Placa-mãe - <placa> > <chip>")
        static readonly Dictionary<string, string> gtype = new Dictionary<string, string>();
        // chip de sensores da placa pelo grupo do sensor ("EC: nome" para controlador embarcado); null se o grupo nao for de um desses chips
        public static string BoardChip(string g)
        {
            if (string.IsNullOrEmpty(g)) return null;
            string t; lock (gtype) gtype.TryGetValue(g, out t);
            if (t == null)
            {
                if (g.StartsWith("Motherboard (Super I/O) - ")) t = "SuperIO";
                else if (g.StartsWith("Embedded controller - ")) t = "EmbeddedController";
                else if (g.StartsWith("Motherboard - ") && g.IndexOf(" > ") > 0)   // subitem da placa-mae (o LHM so coloca ali o Super I/O e o EC)
                    t = Regex.IsMatch(g.Substring(g.LastIndexOf(" > ") + 3), @"(^|\s)EC(\s|$)|Embedded", RegexOptions.IgnoreCase) ? "EmbeddedController" : "SuperIO";
                else return null;
            }
            if (t != "SuperIO" && t != "EmbeddedController") return null;
            int i = g.LastIndexOf(" > "), j = g.IndexOf(" - ");
            string n = i >= 0 ? g.Substring(i + 3) : j >= 0 ? g.Substring(j + 3) : g;
            return t == "EmbeddedController" ? "EC: " + n : n;
        }

        static void Collect(LHM.IHardware h, string group, List<Sn> into)
        {
            try { lock (gtype) gtype[group] = h.HardwareType.ToString(); } catch (Exception) { }
            foreach (LHM.ISensor s in h.Sensors)
            {
                LHM.ISensor sc = s;
                Sn n = new Sn();
                n.Group = group; n.Name = s.Name; n.Type = s.SensorType.ToString(); n.Ls = s;
                n.Get = delegate { return sc.Value; };
                BoardFix.Apply(n, s);   // v1.68 (F5): nome/fator certos do NCT6687D em placas MSI que o LHM 0.9.6 nao reconhece
                into.Add(n);
            }
            foreach (LHM.IHardware sub in h.SubHardware) Collect(sub, group + " > " + sub.Name, into);
        }

        public static void Open()
        {
            LoadInterval();
            try
            {
                pc = new LHM.Computer();
                // liga cada tipo de hardware por reflexao: funciona mesmo que sua versao do LibreHardwareMonitor nao tenha alguma propriedade
                // v1.55: liga uma parte por vez (o relatorio mostra quanto cada uma demora; a ordem da lista continua a mesma)
                // e a memoria (leitura do SPD dos pentes) foi para a fase 2, em segundo plano: a janela nao espera por ela
                LHM.Computer pc0 = pc;
                Action<string> on = delegate(string pn) { try { PropertyInfo pi = pc0.GetType().GetProperty(pn); if (pi != null && pi.CanWrite) pi.SetValue(pc0, true, null); } catch (Exception) { } };
                on("IsMotherboardEnabled");
                Startup.Mark("LHM configured");
                pc.Open();
                Startup.Mark("LHM opened + motherboard (Super I/O)");
                on("IsCpuEnabled"); Startup.Mark("LHM: CPU");
                on("IsGpuEnabled"); Startup.Mark("LHM: GPU");
                on("IsControllerEnabled"); Startup.Mark("LHM: controllers (coolers/hubs)");
                hwList = new List<LHM.IHardware>(pc.Hardware);
            }
            catch (Exception ex) { Error = ex.Message; pc = null; }

            Nvml.Init();
            Startup.Mark("NVML started");
            List<IntPtr> devs = Nvml.Devices();
            bool[] used = new bool[devs.Count];

            if (pc != null)
            {
                // uma leitura ANTES de listar: o LibreHardwareMonitor so ativa os sensores de RPM das ventoinhas da placa-mãe
                // depois da primeira leitura (antes disso so existiam os de controle em %)
                foreach (LHM.IHardware h in pc.Hardware) { try { UpdateRec(h); } catch (Exception) { } }
                Startup.Mark("first LHM reading (enables fan RPM)");
                foreach (LHM.IHardware h in pc.Hardware)
                {
                    string t = h.HardwareType.ToString();
                    if (t.StartsWith("Gpu"))
                    {
                        Gpu g = new Gpu();
                        g.Hw = h; g.Name = h.Name;
                        g.Vendor = t == "GpuNvidia" ? "NVIDIA" : t == "GpuAmd" ? "AMD" : t == "GpuIntel" ? "Intel" : t;
                        if (t == "GpuNvidia")
                        {
                            for (int i = 0; i < devs.Count && !g.Nv; i++)
                                if (!used[i] && Util.SameName(Nvml.Name(devs[i]), h.Name)) { used[i] = true; g.H = devs[i]; g.Nv = true; g.NvIndex = i; }
                            for (int i = 0; i < devs.Count && !g.Nv; i++)
                                if (!used[i]) { used[i] = true; g.H = devs[i]; g.Nv = true; g.NvIndex = i; }
                        }
                        Gpus.Add(g);
                        Collect(h, g.Name, GpuSensors);
                    }
                    else Collect(h, Kind(t) + " - " + h.Name, PcSensors);
                }
            }
            for (int i = 0; i < devs.Count; i++)
                if (!used[i])
                {
                    Gpu g = new Gpu();
                    g.Nv = true; g.H = devs[i]; g.NvIndex = i; g.Vendor = "NVIDIA"; g.Name = Nvml.Name(devs[i]) ?? "NVIDIA GPU";
                    Gpus.Add(g);
                }
            {
                // placas que o LibreHardwareMonitor/NVML nao enxergam (Moore Threads, Lisuan Tech, Zhaoxin, Loongson, antigas...): vem do WMI do Windows.
                // Se nenhuma GPU foi achada, entram todas; senao so as de marcas que o LHM/NVML nao cobrem (sem repetir nomes).
                bool none = Gpus.Count == 0;
                try
                {
                    using (ManagementObjectSearcher vs = new ManagementObjectSearcher("SELECT * FROM Win32_VideoController"))
                    using (ManagementObjectCollection vc = vs.Get())
                        foreach (ManagementBaseObject vm in vc)
                        {
                            string vn = CpuInfo.P(vm, "Name");
                            if (!string.IsNullOrEmpty(vn) && vn.IndexOf("Basic Display", StringComparison.OrdinalIgnoreCase) < 0 && vn.IndexOf("Remote", StringComparison.OrdinalIgnoreCase) < 0)
                            {
                                string vb = Brands.Gpu(vn, CpuInfo.P(vm, "PNPDeviceID"));
                                bool dup = false; foreach (Gpu eg in Gpus) if (Util.SameName(eg.Name, vn)) dup = true;
                                if (!dup && (none || (vb != "NVIDIA" && vb != "AMD" && vb != "Intel" && vb.Length > 0)))
                                {
                                    Gpu ng = new Gpu(); ng.Name = vn; ng.Vendor = vb.Length > 0 ? vb : "Other"; Gpus.Add(ng);
                                }
                            }
                            vm.Dispose();
                        }
                }
                catch (Exception) { }
            }
            // v1.68 (F5): configuracoes salvas com os nomes antigos dos sensores corrigidos passam para os nomes novos (uma vez so)
            try
            {
                if (BoardFix.Renamed > 0)
                {
                    int mig = BoardFix.MigrateSettings();
                    Diag.Note("Sensors: " + BoardFix.Board + " (Nuvoton NCT6687D) with the names and factors of the B550A_PRO map (LibreHardwareMonitor 0.9.6 does not recognize the motherboard): " + BoardFix.Renamed + " sensor(s) corrected" + (mig > 0 ? ", " + mig + " setting(s) migrated to the new names" : ""));
                }
            }
            catch (Exception) { }
            foreach (Gpu g in Gpus) if (string.IsNullOrEmpty(g.Name) || g.Name.Trim().Length == 0) g.Name = FallbackGpuName(g);
            Startup.Mark("GPUs listed");
            foreach (Gpu g in Gpus) g.AttachOc();
            Startup.Mark("GPU OC (NVML/ADL/IGCL)");
            try
            {
                WinGpu.Init();
                HashSet<WinGpu.Ad> usedAd = new HashSet<WinGpu.Ad>();   // v1.66: um adaptador do Windows para cada placa (casado pelo barramento)
                foreach (Gpu g in Gpus) { g.Win = WinGpu.Find(g, usedAd); if (g.Win != null) usedAd.Add(g.Win); }
            }
            catch (Exception) { }
            Startup.Mark("GPUs in Windows (generic fallback reading)");
            foreach (Gpu g in Gpus) GpuSensors.AddRange(g.Virtual());

            foreach (Sn gs in GpuSensors) gs.IsGpu = true;
            all.AddRange(GpuSensors);
            PcSensors.AddRange(WinMem.Sensors());   // v1.69: uso de RAM direto do Windows, desde a abertura e sem depender da leitura dos pentes
            all.AddRange(PcSensors);
            LoadAlerts();
            running = true;
            worker = new System.Threading.Thread(Loop);
            worker.IsBackground = true;
            worker.Name = "BunoSensors";
            worker.Start();
            Startup.Mark("sensors ready (phase 1)");
            Th.Thread p2 = new Th.Thread(Phase2);
            p2.IsBackground = true; p2.Name = "BunoSensors2"; p2.Start();
        }

        // Fase 2 (em segundo plano): discos (SMART), rede, bateria, fonte e zonas ACPI -> a janela abre sem esperar por eles
        static void On(string pn) { try { PropertyInfo pi = pc.GetType().GetProperty(pn); if (pi != null && pi.CanWrite) pi.SetValue(pc, true, null); } catch (Exception) { } }
        static void Phase2()
        {
            try
            {
                foreach (string pn in new string[] { "IsStorageEnabled", "IsNetworkEnabled", "IsBatteryEnabled", "IsPsuEnabled" })
                {
                    if (pc != null) On(pn);
                    Startup.Mark("phase 2: " + pn);
                }
                List<Sn> zones = new List<Sn>();
                AcpiTemp.Refresh();
                foreach (string zn in AcpiTemp.Names())
                {
                    Sn z = new Sn(); string nn = zn;
                    z.Group = "Processor - Thermal zone (Windows/ACPI)"; z.Name = "Zone " + zn; z.Type = "Temperature";
                    z.Get = delegate { return AcpiTemp.Get(nn); };
                    zones.Add(z);
                }
                Startup.Mark("phase 2 finished (+" + AddNew(zones) + " sensors)");
            }
            catch (Exception ex) { Startup.Mark("phase 2 error: " + DiagRun.FromWin(ex.Message)); }
            try { MemoryPhase(); } catch (Exception ex) { Startup.Doing((string)null); Startup.Mark("memory sticks error: " + DiagRun.FromWin(ex.Message)); SpdLeitor.Desistir("the memory stick reading failed: " + ex.GetType().Name); }
        }
        // junta os aparelhos novos do LHM (e os sensores extras) nas listas. Copia e troca: quem esta lendo nunca ve uma lista sendo alterada
        static int AddNew(List<Sn> extra)
        {
            List<Sn> add = new List<Sn>();
            lock (scanLk)
            {
                List<LHM.IHardware> nh = new List<LHM.IHardware>(hwList);
                if (pc != null)
                    foreach (LHM.IHardware h in pc.Hardware)
                    {
                        string t = h.HardwareType.ToString();
                        if (hwList.Contains(h) || WinMem.Replaces(t, h.Name)) continue;
                        try { Collect(h, Kind(t) + " - " + h.Name, add); nh.Add(h); } catch (Exception) { }
                    }
                if (extra != null) add.AddRange(extra);
                if (add.Count == 0) return 0;
                List<Sn> np = new List<Sn>(PcSensors); np.AddRange(add);
                List<Sn> na = new List<Sn>(all); na.AddRange(add);
                foreach (Sn x in add) LoadAlertFor(x);
                hwList = nh; all = na; PcSensors = np;
            }
            return add.Count;
        }
        // v1.69: pentes de memoria (SPD pelo SMBus) por ultimo: se outro programa estiver com o SMBus preso, so eles esperam. Antes a
        // biblioteca esperava para sempre aqui e o uso de RAM, os discos e a rede nao apareciam
        // v1.70 (H1): uma leitura de cada vez, em fila, TUDO nesta thread: o LHM acha os pentes -> so entao o perfil XMP/EXPO -> a aba RAM ve que
        // chegou (SpdLeitor.Versao) -> pedidos do botao "Read again". Se algo aqui travar, so os pentes ficam sem dados
        static void MemoryPhase()
        {
            if (pc == null) { SpdLeitor.Desistir("LibreHardwareMonitor did not start"); return; }
            Startup.Mark("memory sticks: start");
            bool lhm = LhmSticks();
            if (lhm && !HasSticks())
            {
                // o LHM repete a busca noutra thread por ~10 s quando nao acha de primeira: espera acabar antes de ler o perfil
                Startup.Mark("memory sticks: none found yet, LibreHardwareMonitor searches again for ~10 s");
                for (int i = 0; i < 2 && running && !HasSticks(); i++)
                {
                    Th.Thread.Sleep(8000);
                    if (running) { int n = AddNew(null); if (n > 0) Startup.Mark("memory sticks read (+" + n + " sensors)"); }
                }
            }
            if (!running) return;
            ReadProfile(lhm, false);
            Startup.Save();
            // daqui em diante: sensores que o LHM ativa um pouco depois (2x) e releituras (botao "Read again" ou SMBus que estava ocupado)
            int late = 0, busy = 0;
            while (running)
            {
                bool retry = SpdLeitor.Faltou && busy < 5;
                bool asked = SpdLeitor.Espera(late < 2 ? 8000 : retry ? 15000 : Th.Timeout.Infinite);
                if (!running) return;
                if (late < 2) { late++; AddNew(null); }
                if (!asked && !retry) continue;
                if (!asked) busy++;
                if (!lhm) lhm = LhmSticks();
                ReadProfile(lhm, true);
            }
        }
        static void ReadProfile(bool lhm, bool again)
        {
            if (lhm) SpdLeitor.LerAgora(delegate { return running; }, again);
            else if (running) SpdLeitor.Desistir("the SMBus is in use by another program");
        }
        static bool HasSticks()
        {
            foreach (LHM.IHardware h in pc.Hardware) { string t = h.HardwareType.ToString(); if (t == "Memory" && !WinMem.Replaces(t, h.Name)) return true; }
            return false;
        }
        // busca dos pentes pelo LHM (so com a trava do SMBus na mao). false = outro programa nao soltou o SMBus
        static bool LhmSticks()
        {
            bool noted = false;
            for (int i = 0; i < 40 && running; i++)
            {
                Startup.Doing("memory sticks: waiting for the SMBus lock");
                using (Smbus b = Smbus.Take(3000))
                    if (b != null)
                    {
                        SpdLeitor.Ocupado = false;
                        Startup.Doing(delegate { return "memory sticks: LibreHardwareMonitor search, SMBus controllers found so far: " + SpdLeitor.Barramentos(); });
                        On("IsMemoryEnabled");
                        int n = AddNew(null);
                        Startup.Doing((string)null);
                        Startup.Mark("memory sticks read (+" + n + " sensors, SMBus controllers: " + SpdLeitor.Barramentos() + ")");
                        return true;
                    }
                SpdLeitor.Ocupado = true;
                if (!noted) { noted = true; Startup.Mark("memory sticks: SMBus busy with another program, trying again"); Diag.Note("Memory sticks: the SMBus is in use by another program (RGB or monitoring); trying again every 15 s"); }
                Startup.Doing("memory sticks: SMBus busy with another program, trying again every 15 s");
                Th.Thread.Sleep(15000);
            }
            Startup.Doing((string)null); SpdLeitor.Ocupado = false;
            return false;
        }

        // sensores que o LibreHardwareMonitor so ativa depois (ex.: RPM de uma ventoinha que estava parada): entram na lista sozinhos
        static readonly object scanLk = new object(); static DateTime lastScan = DateTime.MinValue;
        static void Missing(LHM.IHardware h, string group, HashSet<LHM.ISensor> known, List<Sn> into)
        {
            try { lock (gtype) gtype[group] = h.HardwareType.ToString(); } catch (Exception) { }
            foreach (LHM.ISensor s in h.Sensors)
            {
                if (known.Contains(s)) continue;
                known.Add(s); LHM.ISensor sc = s;
                Sn n = new Sn(); n.Group = group; n.Name = s.Name; n.Type = s.SensorType.ToString(); n.Ls = s;
                n.Get = delegate { return sc.Value; };
                BoardFix.Apply(n, s);   // v1.68 (F5)
                into.Add(n);
            }
            foreach (LHM.IHardware sub in h.SubHardware) Missing(sub, group + " > " + sub.Name, known, into);
        }
        static void Rescan()
        {
            if (pc == null) return;
            lock (scanLk)
            {
                HashSet<LHM.ISensor> known = new HashSet<LHM.ISensor>();
                foreach (Sn s in all) if (s.Ls != null) known.Add(s.Ls);
                List<Sn> addPc = new List<Sn>(), addGpu = new List<Sn>();
                foreach (LHM.IHardware h in hwList)
                {
                    string t = h.HardwareType.ToString();
                    if (t.StartsWith("Gpu"))
                    {
                        string gn = h.Name; foreach (Gpu g in Gpus) if (g.Hw == h) { gn = g.Name; break; }
                        Missing(h, gn, known, addGpu);
                    }
                    else Missing(h, Kind(t) + " - " + h.Name, known, addPc);
                }
                if (addPc.Count + addGpu.Count == 0) return;
                foreach (Sn x in addGpu) x.IsGpu = true;
                List<Sn> na = new List<Sn>(all); na.AddRange(addGpu); na.AddRange(addPc);
                if (addPc.Count > 0) { List<Sn> np = new List<Sn>(PcSensors); np.AddRange(addPc); PcSensors = np; }
                if (addGpu.Count > 0) { List<Sn> ng = new List<Sn>(GpuSensors); ng.AddRange(addGpu); GpuSensors = ng; }
                foreach (Sn x in addPc) LoadAlertFor(x);
                foreach (Sn x in addGpu) LoadAlertFor(x);
                all = na;
            }
        }

        // Toda a leitura pesada (LibreHardwareMonitor) roda aqui, fora da tela -> sem travadas
        static void Loop()
        {
            while (running)
            {
                DateTime t0 = DateTime.UtcNow;
                try { UpdateOnce(); } catch (Exception) { }
                if ((DateTime.UtcNow - lastScan).TotalSeconds >= 10) { lastScan = DateTime.UtcNow; try { Rescan(); } catch (Exception) { } }
                tickNo++;
                int wait = IntervalMs - (int)(DateTime.UtcNow - t0).TotalMilliseconds;
                System.Threading.Thread.Sleep(wait < 20 ? 20 : wait);
            }
        }
        static void UpdateRec(LHM.IHardware h)
        {
            h.Update();
            foreach (LHM.IHardware sub in h.SubHardware) UpdateRec(sub);
        }
        public static volatile int Passes;   // v1.75: leituras completas ja feitas: parado = a leitura travou e os valores na tela sao velhos
        // v1.75: identificador da biblioteca: "/nvme/0", "/ssd/1", "/hdd/2" (o ultimo numero e o do disco no Windows)
        public static int DiskNumber(LHM.IHardware h)
        {
            try { string id = h == null ? "" : h.Identifier.ToString(); int n; return int.TryParse(id.Substring(id.LastIndexOf('/') + 1), out n) ? n : -1; } catch (Exception) { return -1; }
        }
        static volatile List<int> testDisks; static DateTime lastTest = DateTime.MinValue;
        // durante um teste do Benchmark: a leitura passa na frente dos nucleos ocupados pelo teste, e o disco testado e lido a cada 2 s (normal: 5 s)
        public static void Teste(bool on, List<int> discos)
        {
            testDisks = on ? discos : null;
            try { if (worker != null) worker.Priority = on ? Th.ThreadPriority.AboveNormal : Th.ThreadPriority.Normal; } catch (Exception) { }
        }
        static void UpdateOnce()
        {
            bool slow = (DateTime.UtcNow - lastSlow).TotalSeconds >= 5;   // discos (SMART) e zonas ACPI so a cada 5 s
            if (slow) { lastSlow = DateTime.UtcNow; AcpiTemp.Refresh(); }
            // v1.72: a temperatura dos pentes e a unica leitura que continua no SMBus depois da abertura: a cada 5 s, nao a cada passada
            bool stick = (DateTime.UtcNow - lastStick).TotalSeconds >= 5;
            List<int> td = testDisks; bool test = td != null && td.Count > 0 && (DateTime.UtcNow - lastTest).TotalSeconds >= 2; if (test) lastTest = DateTime.UtcNow;
            foreach (LHM.IHardware h in hwList)
            {
                if (!running) return;
                string t = h.HardwareType.ToString();
                if (!slow && (t == "Storage" || t == "Network") && !(test && t == "Storage" && td.Contains(DiskNumber(h)))) continue;
                if (t == "Memory")
                {
                    // v1.69: pente lido so com a trava do SMBus na mao; ocupada = fica o ultimo valor (antes parava TODOS os sensores)
                    if (!stick) continue;
                    using (Smbus b = Smbus.Take(30)) if (b != null) { lastStick = DateTime.UtcNow; try { UpdateRec(h); } catch (Exception) { } }
                    continue;
                }
                try { UpdateRec(h); } catch (Exception) { }
            }
            try { WinGpu.Poll(Gpus); } catch (Exception) { }   // leitura generica do Windows (so quando alguma placa precisa)
            foreach (Sn s in all) s.Poll();
            unchecked { Passes++; }

            // alertas (tocam som a cada 15 s enquanto o limite estiver estourado)
            DateTime now = DateTime.UtcNow;
            string txt = null;
            foreach (Sn s in all)
            {
                if (!s.AlertAbove.HasValue || !s.Last.HasValue || s.Last.Value <= s.AlertAbove.Value) continue;
                txt = "ALERT: " + s.Name + " = " + s.Fmt(s.Last) + " (limit " + s.Conv(s.AlertAbove.Value).ToString("0.##") + " " + s.UName + ")";
                if ((now - s.LastBeep).TotalSeconds > 15)
                {
                    s.LastBeep = now;
                    try { System.Media.SystemSounds.Exclamation.Play(); } catch (Exception) { }
                }
            }
            AlertText = txt;
            OverheatBeep(now);
        }

        // aviso sonoro de superaquecimento: bipe de 1 s quando QUALQUER sensor de temperatura chega a 95 C.
        // Para tocar de novo e preciso o sensor ter baixado de 95 C e subido outra vez, e ter passado ao menos 1 minuto do ultimo bipe.
        const float OverheatC = 95f;
        static readonly HashSet<string> overHot = new HashSet<string>();
        static DateTime lastOverheat = DateTime.MinValue;
        static void OverheatBeep(DateTime now)
        {
            bool fresh = false;
            foreach (Sn s in all)
            {
                if (s.Type != "Temperature" || !s.IsRealTemp || !s.Seen || !s.Last.HasValue) continue;
                float v = s.Last.Value; string k = s.Key;
                if (v >= OverheatC && v < 200f) { if (overHot.Add(k)) fresh = true; }
                else if (v < OverheatC) overHot.Remove(k);
            }
            if (!fresh || (now - lastOverheat).TotalSeconds < 60) return;
            lastOverheat = now;
            Th.ThreadPool.QueueUserWorkItem(delegate
            {
                try { Console.Beep(1000, 1000); }
                catch (Exception) { try { System.Media.SystemSounds.Hand.Play(); } catch (Exception) { } }
            });
        }

        static void LoadAlerts()
        {
            string v = Settings.Get("alerts", "");
            if (v.Length == 0) return;
            foreach (string e in v.Split(new string[] { "~|~" }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] p = e.Split(new string[] { "~=~" }, StringSplitOptions.None);
                float f;
                if (p.Length != 2 || !float.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out f)) continue;
                foreach (Sn s in all) if (s.Key == p[0]) { s.AlertAbove = f; break; }
            }
        }

        static void LoadAlertFor(Sn x)
        {
            string v = Settings.Get("alerts", "");
            if (v.Length == 0) return;
            foreach (string e in v.Split(new string[] { "~|~" }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] p = e.Split(new string[] { "~=~" }, StringSplitOptions.None);
                float f;
                if (p.Length == 2 && p[0] == x.Key && float.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out f)) { x.AlertAbove = f; return; }
            }
        }

        public static void SetAlert(Sn s, float? v)
        {
            s.AlertAbove = v;
            // v1.67: a lista era regravada so com os sensores desta sessao: o alerta de um sensor que ainda nao apareceu (fase 2 chega
            // ~3-4 s depois de abrir) ou de um aparelho desconectado era apagado ao mudar qualquer outro alerta. As entradas salvas dos
            // sensores que nao estao na lista agora ficam como estavam
            List<Sn> cur = all;
            HashSet<string> here = new HashSet<string>();
            foreach (Sn x in cur) here.Add(x.Key);
            here.Add(s.Key);
            List<string> l = new List<string>();
            foreach (string e in Settings.Get("alerts", "").Split(new string[] { "~|~" }, StringSplitOptions.RemoveEmptyEntries))
            {
                int i = e.IndexOf("~=~");
                if (i > 0 && !here.Contains(e.Substring(0, i))) l.Add(e);
            }
            foreach (Sn x in cur)
                if (x.AlertAbove.HasValue) l.Add(x.Key + "~=~" + x.AlertAbove.Value.ToString("0.####", CultureInfo.InvariantCulture));
            if (!cur.Contains(s) && s.AlertAbove.HasValue) l.Add(s.Key + "~=~" + s.AlertAbove.Value.ToString("0.####", CultureInfo.InvariantCulture));
            Settings.Set("alerts", string.Join("~|~", l.ToArray()));
        }

        public static string Status()
        {
            bool admin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
            return "Administrator: " + (admin ? "yes" : "NO (run as administrator)") +
                   "   |   NVML: " + (Nvml.Available ? "ok" : "unavailable") +
                   "   |   LibreHardwareMonitor: " + (pc != null ? "ok" : "error - " + Error);
        }

        public static void Close()
        {
            running = false;
            bool parou = true;
            try { if (worker != null) parou = worker.Join(2500); } catch (Exception) { }
            // v1.66: se a leitura ainda esta no meio de uma chamada do NVML, nao desliga o NVML junto (o processo esta fechando de qualquer jeito)
            if (parou) Nvml.Shutdown();
            if (pc != null)
            {
                // v1.69: com limite de tempo (a biblioteca do SPD pode estar presa no SMBus): o programa sempre fecha
                Th.Thread c = new Th.Thread(delegate() { try { pc.Close(); } catch (Exception) { } });
                c.IsBackground = true; c.Start();
                try { c.Join(4000); } catch (Exception) { }
            }
        }
    }

    // ------------------------------------------------------------------
    //  Janela de sensores (GPU e resto do PC): cartoes, filtros, grafico, alertas, exportar
    // ------------------------------------------------------------------
    class TileDef
    {
        public string Title, Group, Type; public string[] Names;
        public TileDef(string title, string group, string type, params string[] names) { Title = title; Group = group; Type = type; Names = names; }
    }

    class SnSorter : System.Collections.IComparer
    {
        int col; bool asc;
        public SnSorter(int c, bool a) { col = c; asc = a; }
        static float N(float? v) { return v.HasValue ? v.Value : float.MinValue; }
        public int Compare(object x, object y)
        {
            Sn p = (Sn)((ListViewItem)x).Tag, q = (Sn)((ListViewItem)y).Tag;
            int r;
            switch (col)
            {
                case 1: r = N(p.Last).CompareTo(N(q.Last)); break;
                case 2: r = p.Min.CompareTo(q.Min); break;
                case 3: r = p.Max.CompareTo(q.Max); break;
                case 4: r = string.Compare(p.Category, q.Category, StringComparison.OrdinalIgnoreCase); break;
                default: r = string.Compare(p.Name, q.Name, StringComparison.OrdinalIgnoreCase); break;
            }
            return asc ? r : -r;
        }
    }
}
