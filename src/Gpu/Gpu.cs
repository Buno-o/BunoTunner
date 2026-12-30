// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  GPU: lista, especificacoes, registro do Windows e painel do fabricante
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
    // VRAM e versao do driver direto do registro (WMI limita em 4 GB)
    static class GpuReg
    {
        public static void Read(string name, out long vram, out string driver, out string driverDate)
        {
            vram = 0; driver = null; driverDate = null;
            try
            {
                using (RegistryKey cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                {
                    if (cls == null) return;
                    foreach (string sk in cls.GetSubKeyNames())
                    {
                        if (sk.Length != 4) continue;
                        using (RegistryKey k = cls.OpenSubKey(sk))
                        {
                            if (k == null) continue;
                            string desc = Convert.ToString(k.GetValue("DriverDesc"));
                            if (string.IsNullOrEmpty(desc) || !(desc.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf(desc, StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                            object q = k.GetValue("HardwareInformation.qwMemorySize");
                            if (q != null) { try { vram = Convert.ToInt64(q); } catch (Exception) { } }
                            if (vram == 0)
                            {
                                byte[] b = k.GetValue("HardwareInformation.MemorySize") as byte[];
                                if (b != null && b.Length >= 4) vram = BitConverter.ToUInt32(b, 0);
                            }
                            driver = Convert.ToString(k.GetValue("DriverVersion"));
                            driverDate = Convert.ToString(k.GetValue("DriverDate"));
                            return;
                        }
                    }
                }
            }
            catch (Exception) { }
        }
    }

    // ------------------------------------------------------------------
    //  Sensores GENERICOS de GPU pelo proprio Windows (os mesmos do Gerenciador de Tarefas): servem para qualquer marca
    //  (Moore Threads, Lisuan, Zhaoxin, Loongson...) e so entram quando o leitor padrao (NVML / LibreHardwareMonitor) nao le aquele tipo.
    //  Uso por motor e VRAM em uso: contadores "GPU Engine" e "GPU Adapter Memory". Temperatura, ventoinha, potencia e clocks: D3DKMT (WDDM 2.4+),
    //  quando o driver informa.
    // ------------------------------------------------------------------
    static class WinGpu
    {
        public class Ad
        {
            public string Name = "", Luid = ""; public uint Lo; public int Hi; public uint H; public long DedMB;
            public int Bus = -1;   // v1.66: barramento PCI (D3DKMT), para casar com a placa certa quando ha duas de mesmo nome
            public volatile object Util, U3D, UCopy, UDec, UEnc, UComp, VramMB, SharedMB, TempC, FanRpm, PowerPct, CoreMHz, MemMHz;   // float em caixa (null = sem leitura)
        }
        public static readonly List<Ad> All = new List<Ad>();
        [StructLayout(LayoutKind.Sequential)] struct OpenLuid { public uint Lo; public int Hi; public uint hAdapter; }
        [StructLayout(LayoutKind.Sequential)] struct Qai { public uint hAdapter; public int Type; public IntPtr pData; public uint Size; }
        [DllImport("gdi32.dll")] static extern int D3DKMTOpenAdapterFromLuid(ref OpenLuid p);
        [DllImport("gdi32.dll")] static extern int D3DKMTQueryAdapterInfo(ref Qai p);
        [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr f);
        delegate int DEnum(IntPtr s, uint i, out IntPtr a);
        delegate int DDesc(IntPtr s, IntPtr d);
        delegate uint DRel(IntPtr s);
        static T F<T>(IntPtr o, int i) where T : class { return Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(o), i * IntPtr.Size), typeof(T)) as T; }
        static string Key(int hi, uint lo) { return "0x" + ((uint)hi).ToString("X8") + "_0x" + lo.ToString("X8"); }

        // lista as placas pelo DXGI (nome, LUID e VRAM dedicada) e abre cada uma no D3DKMT
        public static void Init()
        {
            try
            {
                Guid g = new Guid("770aae78-f26f-4dba-a829-253c83d1b387"); IntPtr f;
                if (CreateDXGIFactory1(ref g, out f) < 0) return;
                IntPtr d = Marshal.AllocHGlobal(512);
                try
                {
                    for (uint i = 0; i < 16; i++)
                    {
                        IntPtr a; if (F<DEnum>(f, 12)(f, i, out a) < 0) break;
                        try
                        {
                            if (F<DDesc>(a, 10)(a, d) < 0) continue;
                            if ((Marshal.ReadInt32(d, 304) & 2) != 0) continue;   // adaptador de software (Basic Render)
                            Ad x = new Ad(); x.Name = (Marshal.PtrToStringUni(d) ?? "").Trim(); x.DedMB = Marshal.ReadIntPtr(d, 272).ToInt64() >> 20;
                            x.Lo = (uint)Marshal.ReadInt32(d, 296); x.Hi = Marshal.ReadInt32(d, 300); x.Luid = Key(x.Hi, x.Lo);
                            OpenLuid o = new OpenLuid(); o.Lo = x.Lo; o.Hi = x.Hi;
                            try { if (D3DKMTOpenAdapterFromLuid(ref o) >= 0) x.H = o.hAdapter; } catch (Exception) { }
                            if (x.H != 0)
                            {
                                // v1.66: KMTQAITYPE_ADAPTERADDRESS = 6 -> { BusNumber, DeviceNumber, FunctionNumber }
                                IntPtr ab = Marshal.AllocHGlobal(16);
                                try { Marshal.Copy(new byte[16], 0, ab, 16); if (Kmt(x.H, 6, ab, 12)) x.Bus = Marshal.ReadInt32(ab, 0); }
                                finally { Marshal.FreeHGlobal(ab); }
                            }
                            bool dup = false; foreach (Ad y in All) if (y.Luid == x.Luid) dup = true;
                            if (!dup) All.Add(x);
                        }
                        finally { F<DRel>(a, 2)(a); }
                    }
                }
                finally { Marshal.FreeHGlobal(d); F<DRel>(f, 2)(f); }
            }
            catch (Exception) { }
        }
        // v1.66: duas placas de mesmo nome liam as duas o primeiro adaptador. Agora casa pelo barramento PCI quando a placa informa
        // (NVIDIA pelo NVML, AMD pelo ADL) e, pelo nome, so entre os adaptadores ainda nao usados por outra placa
        public static Ad Find(Gpu g, HashSet<Ad> used)
        {
            int bus = g.PciBus();
            if (bus >= 0) foreach (Ad a in All) if (!used.Contains(a) && a.Bus == bus) return a;
            foreach (Ad a in All) if (!used.Contains(a) && string.Equals(a.Name, g.Name, StringComparison.OrdinalIgnoreCase)) return a;
            foreach (Ad a in All) if (!used.Contains(a) && Bench.GpuNameMatch(a.Name, g.Name)) return a;
            return null;
        }

        static bool Kmt(uint h, int type, IntPtr buf, int size)
        {
            Qai q = new Qai(); q.hAdapter = h; q.Type = type; q.pData = buf; q.Size = (uint)size;
            try { return D3DKMTQueryAdapterInfo(ref q) >= 0; } catch (Exception) { return false; }
        }
        // v1.59: agendamento de GPU acelerado por hardware (HAGS) lido do proprio adaptador (WDDM 2.7, KMTQAITYPE_WDDM_2_7_CAPS = 70).
        // -1 = sem leitura, 0 = placa/driver sem suporte, 1 = suportado e desligado, 2 = ligado
        public static int Hags(Ad a)
        {
            if (a == null || a.H == 0) return -1;
            IntPtr b = Marshal.AllocHGlobal(4);
            try
            {
                Marshal.WriteInt32(b, 0);
                if (!Kmt(a.H, 70, b, 4)) return -1;
                int v = Marshal.ReadInt32(b);
                return (v & 1) == 0 ? 0 : ((v & 2) != 0 ? 2 : 1);
            }
            finally { Marshal.FreeHGlobal(b); }
        }

        static DateTime last = DateTime.MinValue; static bool pdhOff;
        static PerformanceCounterCategory catEng, catMem;
        static Dictionary<string, CounterSample> prev = new Dictionary<string, CounterSample>();
        static readonly Regex rxEng = new Regex(@"luid_0x([0-9A-Fa-f]+)_0x([0-9A-Fa-f]+)_phys_(\d+)_eng_(\d+)_engtype_([A-Za-z0-9_]+)", RegexOptions.Compiled);
        static readonly Regex rxMem = new Regex(@"luid_0x([0-9A-Fa-f]+)_0x([0-9A-Fa-f]+)", RegexOptions.Compiled);
        static string KeyOf(Match m) { return Key((int)Convert.ToUInt32(m.Groups[1].Value, 16), Convert.ToUInt32(m.Groups[2].Value, 16)); }

        // chamado pela thread dos sensores; no maximo 1 vez por segundo e so quando alguma placa precisa da leitura generica
        public static void Poll(List<Gpu> gpus)
        {
            if (All.Count == 0 || (DateTime.UtcNow - last).TotalMilliseconds < 900) return;
            last = DateTime.UtcNow;
            bool needUse = false, needKmt = false;
            foreach (Gpu g in gpus)
            {
                if (g.Win == null) continue;
                if (!g.HasNative("Load") || !g.HasNative("SmallData")) needUse = true;
                if (!g.HasNative("Temperature") || !g.HasNative("Fan") || !g.HasNative("Clock")) needKmt = true;
            }
            if (needKmt)
            {
                IntPtr b = Marshal.AllocHGlobal(64);
                try
                {
                    foreach (Ad a in All)
                    {
                        if (a.H == 0) continue;
                        Marshal.Copy(new byte[64], 0, b, 64);
                        if (Kmt(a.H, 62, b, 64))   // KMTQAITYPE_ADAPTERPERFDATA
                        {
                            long mf = Marshal.ReadInt64(b, 8); int fan = Marshal.ReadInt32(b, 48), pw = Marshal.ReadInt32(b, 52), tp = Marshal.ReadInt32(b, 56);
                            a.TempC = tp > 0 && tp < 1500 ? (object)(tp / 10f) : null;
                            a.FanRpm = fan > 0 && fan < 20000 ? (object)(float)fan : null;
                            a.PowerPct = pw > 0 && pw <= 2000 ? (object)(pw / 10f) : null;
                            a.MemMHz = mf > 0 ? (object)(float)(mf / 1e6) : null;
                        }
                        Marshal.Copy(new byte[64], 0, b, 64);
                        if (Kmt(a.H, 61, b, 56))   // KMTQAITYPE_NODEPERFDATA (no 0 = motor 3D)
                        {
                            long cf = Marshal.ReadInt64(b, 8);
                            a.CoreMHz = cf > 0 ? (object)(float)(cf / 1e6) : null;
                        }
                    }
                }
                finally { Marshal.FreeHGlobal(b); }
            }
            if (needUse && !pdhOff)
            {
                try
                {
                    if (catEng == null)
                    {
                        if (!PerformanceCounterCategory.Exists("GPU Engine")) { pdhOff = true; return; }
                        catEng = new PerformanceCounterCategory("GPU Engine");
                        if (PerformanceCounterCategory.Exists("GPU Adapter Memory")) catMem = new PerformanceCounterCategory("GPU Adapter Memory");
                    }
                    // soma de todos os processos por motor; uso total = o motor mais ocupado (como no Gerenciador de Tarefas)
                    Dictionary<string, Dictionary<string, double>> eng = new Dictionary<string, Dictionary<string, double>>();
                    Dictionary<string, CounterSample> cur = new Dictionary<string, CounterSample>();
                    InstanceDataCollection util = catEng.ReadCategory()["Utilization Percentage"];
                    if (util != null)
                        foreach (InstanceData id in util.Values)
                        {
                            CounterSample s = id.Sample; cur[id.InstanceName] = s;
                            CounterSample p; if (!prev.TryGetValue(id.InstanceName, out p)) continue;
                            float v = CounterSample.Calculate(p, s); if (float.IsNaN(v) || v <= 0) continue;
                            Match m = rxEng.Match(id.InstanceName); if (!m.Success) continue;
                            string k = KeyOf(m), e = m.Groups[3].Value + "|" + m.Groups[4].Value + "|" + m.Groups[5].Value;
                            Dictionary<string, double> de; if (!eng.TryGetValue(k, out de)) { de = new Dictionary<string, double>(); eng[k] = de; }
                            double o; de.TryGetValue(e, out o); de[e] = o + v;
                        }
                    prev = cur;
                    Dictionary<string, double> ded = new Dictionary<string, double>(), sha = new Dictionary<string, double>();
                    if (catMem != null)
                    {
                        InstanceDataCollectionCollection mc = catMem.ReadCategory();
                        foreach (string[] cn in new string[][] { new string[] { "Dedicated Usage", "d" }, new string[] { "Shared Usage", "s" } })
                        {
                            InstanceDataCollection c = mc[cn[0]]; if (c == null) continue;
                            foreach (InstanceData id in c.Values)
                            {
                                Match m = rxMem.Match(id.InstanceName); if (!m.Success) continue;
                                Dictionary<string, double> t = cn[1] == "d" ? ded : sha; string k = KeyOf(m);
                                double o; t.TryGetValue(k, out o); t[k] = o + id.RawValue;
                            }
                        }
                    }
                    foreach (Ad a in All)
                    {
                        Dictionary<string, double> de; eng.TryGetValue(a.Luid, out de);
                        double all = 0, d3 = 0, cp = 0, dec = 0, enc = 0, cmp = 0;
                        if (de != null)
                            foreach (KeyValuePair<string, double> kv in de)
                            {
                                string ty = kv.Key.Substring(kv.Key.LastIndexOf('|') + 1).ToUpperInvariant(); double v = Math.Min(100, kv.Value);
                                all = Math.Max(all, v);
                                if (ty == "3D" || ty.StartsWith("GRAPHICS")) d3 = Math.Max(d3, v);
                                else if (ty == "COPY") cp = Math.Max(cp, v);
                                else if (ty.StartsWith("VIDEODECODE")) dec = Math.Max(dec, v);
                                else if (ty.StartsWith("VIDEOENCODE")) enc = Math.Max(enc, v);
                                else if (ty.StartsWith("COMPUTE") || ty.StartsWith("CUDA")) cmp = Math.Max(cmp, v);
                            }
                        a.Util = (float)all; a.U3D = (float)d3; a.UCopy = (float)cp; a.UDec = (float)dec; a.UEnc = (float)enc; a.UComp = (float)cmp;
                        double dv; a.VramMB = ded.TryGetValue(a.Luid, out dv) ? (object)(float)(dv / 1048576.0) : null;
                        a.SharedMB = sha.TryGetValue(a.Luid, out dv) ? (object)(float)(dv / 1048576.0) : null;
                    }
                }
                catch (Exception) { pdhOff = catEng == null; }
            }
        }
        public static float? V(object o) { return o == null ? null : (float?)(float)o; }
    }

    class Gpu
    {
        public string Name, Vendor;
        public WinGpu.Ad Win;   // leitura generica do Windows (reserva quando o leitor padrao nao le)
        public LHM.IHardware Hw;
        public IntPtr H;
        public bool Nv;
        public int NvIndex;
        // v1.66: indice da placa no NvAPI, casado pelo barramento PCI (o NvIndex vem da ordem do NVML, que pode ser outra com 2+ placas NVIDIA)
        int nvApiIdx = -2;
        public int NvApiIndex
        {
            get
            {
                if (nvApiIdx == -2)
                {
                    int i = -1;
                    try { uint? bus = Nv ? Nvml.PciBus(H) : null; if (bus.HasValue) i = NvApi.IndexOfBus(bus.Value); } catch (Exception) { }
                    nvApiIdx = i >= 0 ? i : NvIndex;
                }
                return nvApiIdx;
            }
        }
        // v1.66: barramento PCI da placa (NVIDIA pelo NVML, AMD pelo ADL); -1 = desconhecido
        public int PciBus()
        {
            try
            {
                if (Nv) { uint? b = Nvml.PciBus(H); return b.HasValue ? (int)b.Value : -1; }
                AmdOc ao = Oc as AmdOc; if (ao != null) return ao.Bus;
            }
            catch (Exception) { }
            return -1;
        }
        // v1.76: identidade da placa para os atalhos de overclock. O UUID da NVIDIA e da propria placa; na AMD vale o barramento (muda se trocar de slot)
        string ocId;
        public string OcId
        {
            get
            {
                if (ocId == null) try { if (Nv) ocId = Nvml.Uuid(H) ?? ""; else { int b = PciBus(); ocId = b >= 0 && Vendor == "AMD" ? "PCI-" + b : ""; } } catch (Exception) { ocId = ""; }
                return ocId;
            }
        }
        // as dedicadas primeiro: a integrada na frente da lista ficava com o controle da outra (AMD e Intel)
        public static void AttachAll(List<Gpu> gs) { foreach (Gpu g in gs) if (!g.Integrated) g.AttachOc(); foreach (Gpu g in gs) if (g.Integrated) g.AttachOc(); }
        public GpuOc Oc;          // backend de OC/ventoinha (NVIDIA, AMD ou Intel)
        public string OcWhy = ""; // por que nao ha backend

        // v1.57: GPU integrada (no processador): Intel HD/UHD/Iris/Xe e AMD "Radeon(TM) Graphics"/Vega/780M
        public bool Integrated
        {
            get
            {
                string n = Name ?? "";
                if (Vendor == "Intel") return IntelIntegrated(n);
                if (Vendor == "AMD") return AmdIntegrated(n);
                return false;
            }
        }
        public static bool AmdIntegrated(string n) { return !Regex.IsMatch(n, @"\bRX\b|\bPro\b|\bVII\b|FirePro|Instinct", RegexOptions.IgnoreCase) && Regex.IsMatch(n, @"Graphics|Vega", RegexOptions.IgnoreCase); }
        public bool OcUnsupported;   // v1.56: a GPU nao tem overclock por nenhuma biblioteca publica (nao e erro)
        // Intel Arc dedicada = "Arc A380/A770/B580..."; o resto (HD, UHD, Iris, Xe, "Arc Graphics" do processador) e integrada
        public static bool IntelIntegrated(string name) { return !Regex.IsMatch(name ?? "", @"Arc(\(TM\))?\s*(Pro\s*)?[AB]\d{2,3}", RegexOptions.IgnoreCase); }
        public void AttachOc()
        {
            try
            {
                if (Nv) { Oc = new NvOc(this); return; }
                string why;
                if (Settings.Get("vendoroc", "1") == "0") { OcWhy = "disabled in the .ini (vendoroc=0)"; return; }
                if (Vendor == "AMD") Oc = Adl.Attach(this, out why);
                else if (Vendor == "Intel")
                {
                    Oc = Igcl.Attach(this, out why);
                    // v1.56: Intel integrada (HD/UHD/Iris/Xe): o overclock pelo IGCL so existe nas Intel Arc dedicadas -> "nao suportado", nao erro
                    if (Oc == null && IntelIntegrated(Name))
                    {
                        OcUnsupported = true;
                        why = "Integrated Intel GPU: IGCL overclocking only exists on dedicated Intel Arc cards" + (string.IsNullOrEmpty(why) ? "" : " · " + why);
                    }
                }
                else
                {
                    // Moore Threads, Lisuan, Zhaoxin/Glenfly, Loongson, Matrox...: nenhuma destas marcas publica uma biblioteca de overclock para Windows
                    string br = Brands.Gpu(Name, "");
                    why = (br.Length > 0 ? br : Vendor) + ": the manufacturer does not offer a public overclocking interface on Windows. Use the driver's own control panel.";
                    OcUnsupported = true;
                }
                OcWhy = why ?? "";
            }
            catch (Exception ex) { OcWhy = ex.Message; Oc = null; }
        }
        // O driver NVIDIA expressa o offset da memoria em taxa efetiva (2x o clock mostrado no monitor).
        // O programa converte: o usuario digita MHz reais e o driver recebe o dobro. (Mude para 1 se quiser o valor cru.)
        public const int MemFactor = 2;

        public bool CanFan
        {
            get
            {
                if (Nv) { uint? nf = Nvml.NumFans(H); return !(nf.HasValue && nf.Value == 0); }   // v1.56: 0 ventoinhas = notebook (EC controla)
                if (Hw != null) foreach (LHM.ISensor x in Hw.Sensors) if (x.SensorType.ToString() == "Control" && x.Control != null) return true;
                return Oc != null && Oc.CanFan;
            }
        }
        public override string ToString() { return Name + (Vendor == "NVIDIA" ? "" : "  [" + Vendor + "]"); }

        public float? Lhm(string type, params string[] names)
        {
            if (Hw == null) return null;
            foreach (LHM.ISensor s in Hw.Sensors)
            {
                if (s.SensorType.ToString() != type || !s.Value.HasValue) continue;
                if (names.Length == 0) return s.Value;
                foreach (string n in names)
                    if (s.Name.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0) return s.Value;
            }
            return null;
        }
        static float? F(uint? v) { return v.HasValue ? (float?)v.Value : null; }

        // o leitor padrao (NVML ou LibreHardwareMonitor) le este tipo de sensor nesta placa?
        public bool HasNative(string type)
        {
            if (Nv) return true;   // NVML cobre temperatura, uso, VRAM, clocks, potencia e ventoinha
            if (Hw != null) foreach (LHM.ISensor s in Hw.Sensors) if (s.SensorType.ToString() == type && s.Value.HasValue) return true;
            return false;
        }

        public int? Temp()
        {
            if (Nv) { uint? t = Nvml.Temp(H); if (t.HasValue) return (int)t.Value; }
            float? f = Lhm("Temperature", "Core");
            if (!f.HasValue) f = Lhm("Temperature");
            if (!f.HasValue && Win != null) f = WinGpu.V(Win.TempC);   // reserva: Windows (D3DKMT)
            return f.HasValue ? (int?)Math.Round(f.Value) : null;
        }
        public int? FanPct()
        {
            if (Nv) { uint? v = Nvml.Fan(H, 0); if (v.HasValue) return (int)v.Value; }
            float? f = Lhm("Control", "Fan");
            if (f.HasValue) return (int?)Math.Round(f.Value);
            return Oc != null ? Oc.FanPct() : null;
        }
        public int? FanRpm()
        {
            if (Nv) { uint? v = Nvml.FanRpm(H, 0); if (v.HasValue) return (int)v.Value; }
            float? f = Lhm("Fan");
            if (f.HasValue) return (int?)Math.Round(f.Value);
            int? o = Oc != null ? Oc.FanRpm() : null;
            if (!o.HasValue && Win != null) { float? w = WinGpu.V(Win.FanRpm); if (w.HasValue) o = (int)w.Value; }
            return o;
        }
        // v1.56: o registro guarda a data do driver como mes-dia-ano ("9-2-2026"): mostra no formato de data do Windows
        static string DateFix(string s)
        {
            DateTime dt;
            if (!string.IsNullOrEmpty(s) && DateTime.TryParseExact(s.Trim(), new string[] { "M-d-yyyy", "M/d/yyyy", "MM-dd-yyyy", "MM/dd/yyyy", "yyyy-MM-dd" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                return dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return s;
        }
        public int FanCount()
        {
            if (Nv) { uint? n = Nvml.NumFans(H); if (n.HasValue && n.Value > 0) return (int)n.Value; }
            int c = 0;
            if (Hw != null) foreach (LHM.ISensor s in Hw.Sensors) if (s.SensorType.ToString() == "Fan") c++;
            return c;
        }
        // v1.57: consumo do "package" da GPU: NVIDIA = placa inteira (NVML); AMD/Intel = sensor "Package"/"PPT"/"Total" do LHM
        public float? PackageW(out string src)
        {
            src = "";
            if (Nv) { uint? p = Nvml.Power(H); if (p.HasValue) { src = "NVML: whole board"; return p.Value / 1000f; } }
            foreach (string n in new string[] { "Package", "PPT", "Total", "Board" })
            {
                float? v = Lhm("Power", n);
                if (v.HasValue) { src = "LHM: " + n; return v; }
            }
            float? any = Lhm("Power");
            if (any.HasValue) src = "LHM";
            return any;
        }
        public float? Clk(int type, string lhmName)
        {
            if (Nv) { uint? c = Nvml.Clock(H, type); if (c.HasValue) return c.Value; }
            float? v = Lhm("Clock", lhmName);
            if (!v.HasValue && Win != null) v = type == 0 ? WinGpu.V(Win.CoreMHz) : (type == 2 ? WinGpu.V(Win.MemMHz) : null);
            return v;
        }

        public bool SetFan(int pct, out string msg)
        {
            pct = Math.Max(0, Math.Min(100, pct));
            string nvErr = null;
            if (Nv)
            {
                int n = Math.Max(1, FanCount());
                bool all = true; int last = 0;
                for (int f = 0; f < n; f++)
                {
                    Nvml.SetFanPolicy(H, (uint)f, 1); // 1 = manual
                    int r = Nvml.SetFan(H, (uint)f, (uint)pct);
                    if (r != 0) { all = false; last = r; }
                }
                if (all) { msg = "OK (NVML): fan(s) at " + pct + "%"; return true; }
                nvErr = Nvml.Err(last);
            }
            // v1.75: AMD com Overdrive 8 (RX 5000 em diante): primeiro a funcao certa. O controle do LibreHardwareMonitor usa o Overdrive 5 (placas antigas) e
            // responde "OK" mesmo quando o driver recusa: a funcao daqui nunca era chamada e a seguranca achava que tinha funcionado
            if (Oc != null && Oc.CanFan && Oc.FanFirst)
            {
                string r = Oc.SetFan(pct); msg = r;
                if (GpuOc.IsOk(r)) return true;
                msg = r + ". This card/driver did not accept manual control."; return false;
            }
            int done = 0;
            if (Hw != null)
                foreach (LHM.ISensor s in Hw.Sensors)
                    if (s.SensorType.ToString() == "Control" && s.Control != null)
                    {
                        try { s.Control.SetSoftware(pct); done++; } catch (Exception) { }
                    }
            if (done > 0) { msg = "OK (LibreHardwareMonitor): " + done + " channel(s) at " + pct + "%"; return true; }
            if (Oc != null && Oc.CanFan)
            {
                string r = Oc.SetFan(pct);
                if (GpuOc.IsOk(r)) { msg = r; return true; }
                nvErr = (nvErr != null ? nvErr + " | " : "") + r;
            }
            msg = "Failed" + (nvErr != null ? " - " + nvErr : "") + ". This card/driver did not accept manual control.";
            return false;
        }

        // Offset de clock (MHz). Tenta NVML antigo -> NVML novo -> NvAPI. Retorna resumo.
        public string SetClockOffset(bool core, int mhz)
        {
            List<string> errs = new List<string>();
            int drv = core ? mhz : mhz * MemFactor;
            int r = core ? Nvml.SetGpcOffset(H, drv) : Nvml.SetMemOffset(H, drv);
            if (r == 0) return "OK (NVML)";
            errs.Add("NVML: " + Nvml.Err(r));
            r = Nvml.SetOffsetNew(H, core ? 0 : 2, drv);
            if (r == 0) return "OK (new NVML)";
            errs.Add("NVML2: " + Nvml.Err(r));
            string e = NvApi.SetOffset(NvApiIndex, core ? 0 : 4, drv * 1000);
            if (e == null) return "OK (NvAPI)";
            errs.Add(e);
            return "FAILED - " + string.Join(" | ", errs.ToArray());
        }

        public bool SetFanAuto(out string msg)
        {
            bool ok = false;
            if (Nv)
            {
                int n = Math.Max(1, FanCount());
                ok = true;
                for (int f = 0; f < n; f++)
                {
                    int r1 = Nvml.SetFanPolicy(H, (uint)f, 0);
                    int r2 = Nvml.SetFanDefault(H, (uint)f);
                    if (r1 != 0 && r2 != 0) ok = false;
                }
            }
            bool ff = !Nv && Oc != null && Oc.CanFan && Oc.FanFirst; if (ff) ok = GpuOc.IsOk(Oc.FanAuto());   // v1.75: ver SetFan
            if (!ok && !ff && Hw != null)
                foreach (LHM.ISensor s in Hw.Sensors)
                    if (s.SensorType.ToString() == "Control" && s.Control != null)
                    {
                        try { s.Control.SetDefault(); ok = true; } catch (Exception) { }
                    }
            if (!ok && !ff && Oc != null && Oc.CanFan) ok = GpuOc.IsOk(Oc.FanAuto());
            msg = ok ? "Automatic control (card's original curve) restored." : "Could not restore automatic mode.";
            return ok;
        }

        // Sensores extras lidos direto do NVML (somam com os do LibreHardwareMonitor)
        static Sn Mk(string g, string n, string t, Func<float?> f) { Sn s = new Sn(); s.Group = g; s.Name = n; s.Type = t; s.Get = f; return s; }
        static Sn Res(Sn s, string nativo) { s.Reserva = nativo; return s; }   // v1.64: marca a reserva do Windows (para o relatorio)
        public List<Sn> Virtual()
        {
            List<Sn> l = new List<Sn>();
            if (Win != null)
            {
                // sensores genericos do Windows: so aparecem (tem leitura) quando o leitor padrao nao le aquele tipo
                WinGpu.Ad w = Win; Gpu me = this; string gw = "Windows - " + Name;
                l.Add(Res(Mk(gw, "GPU usage", "Load", delegate { return me.HasNative("Load") ? null : WinGpu.V(w.Util); }), "Load"));
                l.Add(Res(Mk(gw, "3D usage", "Load", delegate { return me.HasNative("Load") ? null : WinGpu.V(w.U3D); }), "Load"));
                l.Add(Res(Mk(gw, "Copy usage", "Load", delegate { return me.HasNative("Load") ? null : WinGpu.V(w.UCopy); }), "Load"));
                l.Add(Res(Mk(gw, "Video decode", "Load", delegate { return me.HasNative("Load") ? null : WinGpu.V(w.UDec); }), "Load"));
                l.Add(Res(Mk(gw, "Video encode", "Load", delegate { return me.HasNative("Load") ? null : WinGpu.V(w.UEnc); }), "Load"));
                l.Add(Res(Mk(gw, "Compute usage", "Load", delegate { return me.HasNative("Load") ? null : WinGpu.V(w.UComp); }), "Load"));
                l.Add(Res(Mk(gw, "VRAM used", "SmallData", delegate { return me.HasNative("SmallData") ? null : WinGpu.V(w.VramMB); }), "SmallData"));
                l.Add(Res(Mk(gw, "Shared memory used", "SmallData", delegate { return me.HasNative("SmallData") ? null : WinGpu.V(w.SharedMB); }), "SmallData"));
                l.Add(Res(Mk(gw, "VRAM in use (%)", "Load", delegate { float? u = WinGpu.V(w.VramMB); return me.HasNative("SmallData") || !u.HasValue || w.DedMB <= 0 ? null : (float?)(100.0 * u.Value / w.DedMB); }), "SmallData"));
                l.Add(Res(Mk(gw, "Temperature", "Temperature", delegate { return me.HasNative("Temperature") ? null : WinGpu.V(w.TempC); }), "Temperature"));
                l.Add(Res(Mk(gw, "Fan (RPM)", "Fan", delegate { return me.HasNative("Fan") ? null : WinGpu.V(w.FanRpm); }), "Fan"));
                l.Add(Res(Mk(gw, "Power (% of limit)", "Load", delegate { return me.HasNative("Power") ? null : WinGpu.V(w.PowerPct); }), "Power"));
                l.Add(Res(Mk(gw, "Core clock", "Clock", delegate { return me.HasNative("Clock") ? null : WinGpu.V(w.CoreMHz); }), "Clock"));
                l.Add(Res(Mk(gw, "Memory clock", "Clock", delegate { return me.HasNative("Clock") ? null : WinGpu.V(w.MemMHz); }), "Clock"));
            }
            if (!Nv) return l;
            IntPtr h = H;
            string g = "NVML - " + Name;
            l.Add(Mk(g, "Core temperature", "Temperature", delegate { return F(Nvml.Temp(h)); }));
            l.Add(Mk(g, "Core usage", "Load", delegate { uint a, b; return Nvml.GetUtil(h, out a, out b) ? (float?)a : null; }));
            l.Add(Mk(g, "Memory controller usage", "Load", delegate { uint a, b; return Nvml.GetUtil(h, out a, out b) ? (float?)b : null; }));
            l.Add(Mk(g, "VRAM used", "SmallData", delegate { ulong t, u; return Nvml.Mem(h, out t, out u) ? (float?)(u / 1048576.0) : null; }));
            l.Add(Mk(g, "VRAM total", "SmallData", delegate { ulong t, u; return Nvml.Mem(h, out t, out u) ? (float?)(t / 1048576.0) : null; }));
            l.Add(Mk(g, "VRAM in use (%)", "Load", delegate { ulong t, u; return Nvml.Mem(h, out t, out u) && t > 0 ? (float?)(100.0 * u / t) : null; }));
            l.Add(Mk(g, "Power (watts)", "Power", delegate { uint? p = Nvml.Power(h); return p.HasValue ? (float?)(p.Value / 1000f) : null; }));
            l.Add(Mk(g, "Power limit (TDP)", "Power", delegate { uint? p = Nvml.PowerLimit(h); return p.HasValue ? (float?)(p.Value / 1000f) : null; }));
            l.Add(Mk(g, "Fan (%)", "Control", delegate { return F(Nvml.Fan(h, 0)); }));
            l.Add(Mk(g, "Fan (RPM)", "Fan", delegate { return F(Nvml.FanRpm(h, 0)); }));
            l.Add(Mk(g, "Core clock", "Clock", delegate { return F(Nvml.Clock(h, 0)); }));
            l.Add(Mk(g, "Clock SM", "Clock", delegate { return F(Nvml.Clock(h, 1)); }));
            l.Add(Mk(g, "Memory clock", "Clock", delegate { return F(Nvml.Clock(h, 2)); }));
            l.Add(Mk(g, "Video clock", "Clock", delegate { return F(Nvml.Clock(h, 3)); }));
            l.Add(Mk(g, "PCIe - generation", "Factor", delegate { return F(Nvml.Pcie(h, false, false)); }));
            l.Add(Mk(g, "PCIe - width (x)", "Factor", delegate { return F(Nvml.Pcie(h, true, false)); }));
            return l;
        }

        static string Fm(uint? v, string suf) { return v.HasValue ? v.Value + suf : null; }

        public List<string[]> Specs()
        {
            List<string[]> s = new List<string[]>();
            Action<string, string> add = delegate(string k, string v) { if (v != null) s.Add(new string[] { k, v }); };
            long regVram = 0;   // v1.56
            add("Name", Name);
            add("Manufacturer", Vendor);
            if (Nv)
            {
                add("NVIDIA driver", Nvml.Driver());
                add("Architecture", Nvml.Arch(H));
                add("Compute capability (CUDA)", Nvml.Compute(H));
                add("CUDA cores", Fm(Nvml.Cores(H), ""));
                add("VBIOS", Nvml.Vbios(H));
                add("UUID", Nvml.Uuid(H));
                ulong t, u;
                if (Nvml.Mem(H, out t, out u)) add("Video memory (VRAM)", (t / 1048576UL) + " MB");
                add("Memory bus", Fm(Nvml.MemBus(H), " bits"));
                uint? g1 = Nvml.Pcie(H, false, false), w1 = Nvml.Pcie(H, true, false), g2 = Nvml.Pcie(H, false, true), w2 = Nvml.Pcie(H, true, true);
                if (g1.HasValue && w1.HasValue) add("PCIe (now)", "Gen " + g1.Value + " x" + w1.Value);
                if (g2.HasValue && w2.HasValue) add("PCIe (card maximum)", "Gen " + g2.Value + " x" + w2.Value);
                string[] cn = { "Core clock", "Clock SM", "Memory clock", "Video clock" };
                for (int i = 0; i < 4; i++)
                {
                    uint? c = Nvml.Clock(H, i), m = Nvml.MaxClock(H, i);
                    if (c.HasValue || m.HasValue) add(cn[i] + " (now / max)", (c.HasValue ? c.Value.ToString() : "?") + " / " + (m.HasValue ? m.Value.ToString() : "?") + " MHz");
                }
                uint? pl = Nvml.PowerLimit(H), pd = Nvml.PowerDefault(H);
                uint pmn, pmx;
                // v1.56: so mostra o que faz sentido (notebooks podem devolver 0 a 5001 W)
                bool prOk = Nvml.PowerRange(H, out pmn, out pmx), anyPow = false;
                if (pl.HasValue && Nvml.PowerSane(pl.Value)) { add("Current power limit", (pl.Value / 1000f).ToString("0") + " W"); anyPow = true; }
                if (pd.HasValue && Nvml.PowerSane(pd.Value)) { add("Default power limit", (pd.Value / 1000f).ToString("0") + " W"); anyPow = true; }
                if (prOk && Nvml.PowerSane(pmn) && Nvml.PowerSane(pmx) && pmx >= pmn) { add("Allowed power range", (pmn / 1000f).ToString("0") + " to " + (pmx / 1000f).ToString("0") + " W"); anyPow = true; }
                if (!anyPow && (pl.HasValue || pd.HasValue || prOk)) add("Power limit", "not reported by the driver (common on laptops: the maker controls the TDP)");
                add("Shutdown temp.", Fm(Nvml.TempThr(H, 0), " \u00B0C"));
                add("Slowdown temp. (throttle)", Fm(Nvml.TempThr(H, 1), " \u00B0C"));
                add("Max GPU temp.", Fm(Nvml.TempThr(H, 3), " \u00B0C"));
                add("Max memory temp.", Fm(Nvml.TempThr(H, 2), " \u00B0C"));
                add("Target temp. (temperature limit)", Fm(Nvml.TempThr(H, 5), " \u00B0C"));
                add("Number of fans", FanCount().ToString());
                uint fmn, fmx;
                if (Nvml.MinMaxFan(H, out fmn, out fmx)) add("Fan range (driver)", fmn + "% to " + fmx + "%");
                int? ps = Nvml.Pstate(H);
                if (ps.HasValue) add("Performance state", "P" + ps.Value);
            }
            else
            {
                add("Sensor reading", "LibreHardwareMonitor" + (Oc != null ? " + " + Oc.Backend : ""));
                long vram; string drv, drvDate;
                GpuReg.Read(Name, out vram, out drv, out drvDate);
                regVram = vram;
                // v1.56: na integrada o driver informa a memoria dedicada e o LHM a compartilhada (antes saiam 2 linhas "Memoria de video")
                float? lvm = Hw != null ? Lhm("SmallData", "Memory Total") : null;
                bool split = vram > 0 && lvm.HasValue && Math.Abs(lvm.Value - vram / 1048576.0) > vram / 1048576.0 * 0.05;
                if (vram > 0) add(split ? "Dedicated video memory (driver)" : "Video memory (VRAM)", (vram / 1048576L) + " MB");
                add("Driver (registry)", drv);
                add("Driver date (registry)", DateFix(drvDate));
                string[] live = { "Temperature|Temperature", "Temperature|Hot Spot|Hot spot temperature", "Clock|Core|Core clock (now)", "Clock|Memory|Memory clock (now)",
                                  "Power|Power draw (now)", "Load|Core|Core usage (now)", "Fan|Fan (RPM now)", "Control|Fan (% now)" };
                foreach (string lv in live)
                {
                    string[] p = lv.Split('|');
                    float? val = p.Length == 3 ? Lhm(p[0], p[1]) : Lhm(p[0]);
                    string label = p[p.Length - 1];
                    if (val.HasValue) add(label, val.Value.ToString("0.#") + (p[0] == "Temperature" ? " \u00B0C" : p[0] == "Clock" ? " MHz" : p[0] == "Power" ? " W" : p[0] == "Load" || p[0] == "Control" ? " %" : ""));
                }
                if (Oc != null)
                {
                    add("--- Overclock / control (" + Oc.Backend + ") ---", " ");
                    Oc.Refresh();
                    Action<string, OcCap> cap = delegate(string k, OcCap c)
                    {
                        if (c.Ok) add(k, "On - range " + c.Min + " to " + c.Max + " " + c.Unit);
                        else add(k, "Unavailable (" + c.Why + ")");
                    };
                    cap("Core clock offset", Oc.Core); cap("Memory clock offset", Oc.Mem);
                    cap("Power limit", Oc.Power); cap("Temperature limit", Oc.Temp);
                    add("Fan control", Oc.CanFan ? "On" : "Unavailable (board/driver does not expose it)");
                    if (Oc.FanInfo.Length > 0) add("Fan via driver", Oc.FanInfo);   // v1.57
                    if (Oc.Note.Length > 0) add("Note", Oc.Note);
                }
                else add("Overclock / fan", "Unavailable (" + (OcWhy.Length > 0 ? OcWhy : "no backend for this manufacturer") + ")");
            }
            if (Hw != null)
            {
                add("Type (LHM)", Hw.HardwareType.ToString());
                float? vm = Lhm("SmallData", "Memory Total");
                if (vm.HasValue && !Nv)
                {
                    double rm = regVram / 1048576.0;
                    if (regVram <= 0) add("Video memory (VRAM)", vm.Value.ToString("0") + " MB");
                    else if (Math.Abs(vm.Value - rm) > rm * 0.05) add("Shared system memory (LHM)", vm.Value.ToString("0") + " MB");
                }
                add("Exposed sensors (LHM)", Hw.Sensors.Length.ToString());
            }

            if (Win != null)
            {
                List<string> wl = new List<string>();
                if (!HasNative("Load")) wl.Add("usage"); if (!HasNative("SmallData")) wl.Add("VRAM in use");
                if (!HasNative("Temperature")) wl.Add("temperature"); if (!HasNative("Clock")) wl.Add("clocks"); if (!HasNative("Fan")) wl.Add("fan");
                add("Generic Windows reading", wl.Count == 0 ? "not needed (the default reader reads everything)" : "fallback active for: " + string.Join(", ", wl.ToArray()) + " (when the driver reports it)");
            }
            add("--- Features (on / off) ---", " ");
            ulong bt, bu;
            if (Nv && Nvml.Bar1(H, out bt, out bu))
            {
                bool big = bt > 268435456UL;
                add("Resizable BAR (Re-Size BAR)", (big ? "On" : "Off") + " (BAR1 = " + (bt / 1048576UL) + " MB)");
                add("Above 4G Decoding", big ? "On (required by the large BAR)" : "Off or unconfirmed (256 MB BAR1)");
            }
            else add("Resizable BAR / Above 4G Decoding", Nv ? "Unavailable" :
                Vendor == "AMD" ? "Unavailable (the exact reading only exists in the NVIDIA driver; check AMD Adrenalin: Smart Access Memory, or the BIOS)" :
                "Unavailable (the exact reading only exists in the NVIDIA driver; check the BIOS)");   // v1.61: a dica do Adrenalin so para AMD
            add("UEFI boot mode (required for ReBAR)", Platform.UefiText());
            add("Hardware-accelerated GPU scheduling (HAGS)", Platform.Hags(Win));
            add("Game Mode", Platform.GameMode());
            if (Nv)
            {
                int? da = Nvml.DisplayActive(H);
                if (da.HasValue) add("Connected monitor / active display", da.Value == 1 ? "On" : "Off");
                int? ecc = Nvml.EccCurrent(H);
                add("Memory ECC", ecc.HasValue ? (ecc.Value == 1 ? "On" : "Off") : "Unavailable (card without ECC)");
                int? gsp = Nvml.Gsp(H);
                if (gsp.HasValue) add("GSP firmware", gsp.Value == 1 ? "On" : "Off");
                int? cm = Nvml.ComputeMode(H);
                if (cm.HasValue) add("Compute mode", cm.Value == 0 ? "Default" : (cm.Value == 2 ? "Forbidden" : "Exclusive"));
                add("Current clock limit", Nvml.Throttle(H));
            }
            return s;
        }
    }

    // ------------------------------------------------------------------
    //  Dados extras da GPU via WMI (driver do Windows, resolucao...)
    // ------------------------------------------------------------------
    static class GpuWmi
    {
        public static List<string[]> Collect(string gpuName)
        {
            List<string[]> l = new List<string[]>();
            Action<string, string> add = delegate(string k, string v) { if (!string.IsNullOrEmpty(v)) l.Add(new string[] { k, v }); };
            try
            {
                using (ManagementObjectSearcher srch = new ManagementObjectSearcher("SELECT * FROM Win32_VideoController"))
                using (ManagementObjectCollection col = srch.Get())
                    foreach (ManagementBaseObject mo in col)
                    {
                        if (!Util.SameName(CpuInfo.P(mo, "Name"), gpuName)) { mo.Dispose(); continue; }
                        add("Driver version (Windows)", CpuInfo.P(mo, "DriverVersion"));
                        string dd = CpuInfo.P(mo, "DriverDate");
                        if (!string.IsNullOrEmpty(dd))
                        {
                            try { add("Driver date", ManagementDateTimeConverter.ToDateTime(dd).ToString("yyyy-MM-dd")); } catch (Exception) { }
                        }
                        string hr = CpuInfo.P(mo, "CurrentHorizontalResolution"), vr = CpuInfo.P(mo, "CurrentVerticalResolution");
                        if (hr != null && vr != null) add("Current resolution", hr + " x " + vr);
                        string rf = CpuInfo.P(mo, "CurrentRefreshRate");
                        if (rf != null) add("Monitor refresh rate", rf + " Hz");
                        add("Video processor", CpuInfo.P(mo, "VideoProcessor"));
                        add("Hardware ID (PNP)", CpuInfo.P(mo, "PNPDeviceID"));
                        mo.Dispose();
                        break;
                    }
            }
            catch (Exception) { }
            return l;
        }
    }

    // v1.53: abre o painel do fabricante da placa de video (no lugar da antiga copia da VBIOS)
    static class GpuPanel
    {
        class App { public string Exe, IdRx, NameRx; public App(string exe, string idRx, string nameRx) { Exe = exe; IdRx = idRx; NameRx = nameRx; } }
        static string PF(string sub) { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), sub); }
        public static string Vendor(Gpu g)
        {
            if (g == null) return "";
            if (g.Nv || g.Vendor == "NVIDIA") return "NVIDIA";
            if (g.Vendor == "AMD" || g.Vendor == "Intel") return g.Vendor;
            return "";
        }
        // em ordem de preferencia: o painel classico primeiro, depois o app novo do fabricante
        static App[] Apps(string v)
        {
            if (v == "NVIDIA") return new App[] {
                new App(PF(@"NVIDIA Corporation\Control Panel Client\nvcplui.exe"), @"NVIDIACorp\.NVIDIAControlPanel", @"NVIDIA Control Panel|Painel de controle( da)? NVIDIA"),
                new App(PF(@"NVIDIA Corporation\NVIDIA App\CEF\NVIDIA App.exe"), @"NVIDIA App\.exe", @"^NVIDIA App$") };
            if (v == "AMD") return new App[] {
                new App(PF(@"AMD\CNext\CNext\RadeonSoftware.exe"), @"RadeonSoftware\.exe|AMD\.RadeonSoftware", @"AMD Software|Radeon Software") };
            if (v == "Intel") return new App[] {
                new App(null, @"IntelGraphicsSoftware", @"Intel.*Graphics Software"),
                new App(null, @"Arc ?Control", @"Arc Control"),
                new App(null, @"AppUp\.IntelGraphicsExperience", @"Graphics Command Center") };
            return new App[0];
        }
        // apps do menu Iniciar (nome | AppID): acha tambem os da Microsoft Store (o Painel de Controle NVIDIA atual vem de la)
        static List<string[]> StartApps()
        {
            List<string[]> l = new List<string[]>();
            int c;
            string o = Proc.Run("powershell.exe", "-NoProfile -NonInteractive -Command \"Get-StartApps | ForEach-Object { $_.Name + '|' + $_.AppID }\"", 30000, out c);
            foreach (string line in o.Replace("\r", "").Split('\n'))
            {
                int p = line.LastIndexOf('|');
                if (p > 0) l.Add(new string[] { line.Substring(0, p).Trim(), line.Substring(p + 1).Trim() });
            }
            return l;
        }
        static string Names(string v)
        {
            if (v == "NVIDIA") return "NVIDIA Control Panel or NVIDIA App";
            if (v == "AMD") return "AMD Software: Adrenalin Edition";
            return "Intel Graphics Software, Arc Control or Graphics Command Center";
        }
        public static void Open(Control owner, Gpu g, Action done)
        {
            string v = Vendor(g);
            if (g == null) { MessageBox.Show(owner, "No GPU selected.", "BunoTunner"); done(); return; }
            if (v.Length == 0)
            {
                MessageBox.Show(owner, "I don't know a control panel for this graphics card: " + g.Name, "BunoTunner");
                done(); return;
            }
            Th.ThreadPool.QueueUserWorkItem(delegate
            {
                string err = null; bool ok = false;
                try
                {
                    App[] apps = Apps(v);
                    List<string[]> start = null;
                    foreach (App a in apps)
                    {
                        if (a.Exe != null && File.Exists(a.Exe)) { Proc.Open(a.Exe); ok = true; break; }
                        if (start == null) start = StartApps();
                        string id = null;
                        foreach (string[] s in start)
                            if (Regex.IsMatch(s[1], a.IdRx, RegexOptions.IgnoreCase) || Regex.IsMatch(s[0], a.NameRx, RegexOptions.IgnoreCase)) { id = s[1]; break; }
                        if (id != null) { Proc.Open("explorer.exe", "shell:AppsFolder\\" + id); ok = true; break; }
                    }
                }
                catch (Exception ex) { err = ex.Message; }
                try
                {
                    if (owner.IsHandleCreated && !owner.IsDisposed)
                        owner.BeginInvoke(new Action(delegate
                        {
                            if (!ok) MessageBox.Show(owner, err != null ? "Could not open the panel: " + err
                                : "The " + v + " control panel was not found (" + Names(v) + ").", "BunoTunner");
                            done();
                        }));
                }
                catch (Exception) { }
            });
        }
    }
}
