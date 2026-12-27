// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Afinidade e prioridade de processos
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
    //  Afinidade de processos: nucleos, prioridades de CPU / RAM / disco / GPU, GPU preferida, presets e regras
    // ------------------------------------------------------------------
    // topologia de TODOS os processadores logicos (todos os grupos do Windows, inclusive PCs com mais de 64 threads):
    // nucleo de cada CPU, tipo (P / E / LP E nas Intel hibridas, pela EfficiencyClass e pelo L3) e o CCD com V-Cache (Ryzen X3D)
    static class CpuTopo
    {
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetLogicalProcessorInformationEx(int rel, IntPtr buf, ref uint len);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetSystemCpuSetInformation(IntPtr info, uint len, out uint ret, IntPtr proc, uint flags);
        public class Lp { public int Idx, Group, Num, Core, Eff; public uint SetId; public bool First, P, E, LpE, V; }
        public class CoreI { public int Idx, Group, Eff; public long Mask; public List<Lp> Lps = new List<Lp>(); }
        public static readonly List<Lp> Lps = new List<Lp>();
        public static readonly List<CoreI> Cores = new List<CoreI>();
        public static int Groups = 1, VMB;
        public static bool Hybrid, X3D, HasSets, Ok;
        public static int Count { get { return Lps.Count; } }

        static CpuTopo() { try { Build(); } catch (Exception) { } if (Lps.Count == 0) Fallback(); }

        static void Fallback()
        {
            Lps.Clear(); Cores.Clear(); Groups = 1;
            int n = Math.Max(1, Math.Min(64, Environment.ProcessorCount));
            for (int i = 0; i < n; i++) { Lp l = new Lp(); l.Idx = i; l.Num = i; l.Core = i; l.First = true; Lps.Add(l); CoreI c = new CoreI(); c.Idx = i; c.Mask = 1L << i; c.Lps.Add(l); Cores.Add(c); }
        }

        static void Build()
        {
            uint len = 0; GetLogicalProcessorInformationEx(0xFFFF, IntPtr.Zero, ref len);
            if (len == 0 || len > 16 * 1024 * 1024) return;
            IntPtr buf = Marshal.AllocHGlobal((int)len);
            List<long[]> l3 = new List<long[]>();   // grupo, mascara, tamanho
            SortedDictionary<int, long> act = new SortedDictionary<int, long>();
            try
            {
                if (!GetLogicalProcessorInformationEx(0xFFFF, buf, ref len)) return;
                int off = 0;
                while (off + 8 <= (int)len)
                {
                    int rel = Marshal.ReadInt32(buf, off), sz = Marshal.ReadInt32(buf, off + 4);
                    if (sz <= 0) break;
                    if (rel == 0)   // nucleo
                    {
                        int eff = Marshal.ReadByte(buf, off + 9), gc = Math.Max(1, (int)Marshal.ReadInt16(buf, off + 30));
                        for (int i = 0; i < gc && 32 + 16 * i + 16 <= sz; i++)
                        {
                            CoreI c = new CoreI(); c.Eff = eff; c.Mask = Marshal.ReadInt64(buf, off + 32 + 16 * i); c.Group = Marshal.ReadInt16(buf, off + 40 + 16 * i);
                            if (c.Mask != 0) Cores.Add(c);
                        }
                    }
                    else if (rel == 2 && Marshal.ReadByte(buf, off + 8) == 3 && sz >= 56)   // cache L3
                        l3.Add(new long[] { Marshal.ReadInt16(buf, off + 48), Marshal.ReadInt64(buf, off + 40), (uint)Marshal.ReadInt32(buf, off + 12) });
                    else if (rel == 4)   // grupos
                    {
                        int ag = Marshal.ReadInt16(buf, off + 10);
                        for (int g = 0; g < ag && 32 + 48 * g + 48 <= sz; g++) act[g] = Marshal.ReadInt64(buf, off + 32 + 48 * g + 40);
                    }
                    off += sz;
                }
            }
            finally { Marshal.FreeHGlobal(buf); }
            if (Cores.Count == 0) return;
            if (act.Count == 0) { long m = 0; foreach (CoreI c in Cores) if (c.Group == 0) m |= c.Mask; act[0] = m; }
            Groups = act.Count;
            // processadores logicos em ordem (grupo, numero)
            Cores.Sort(delegate(CoreI a, CoreI b) { if (a.Group != b.Group) return a.Group.CompareTo(b.Group); return Low(a.Mask).CompareTo(Low(b.Mask)); });
            for (int ci = 0; ci < Cores.Count; ci++) Cores[ci].Idx = ci;
            foreach (KeyValuePair<int, long> g in act)
                for (int b = 0; b < 64; b++)
                {
                    if (((g.Value >> b) & 1) == 0) continue;
                    Lp l = new Lp(); l.Group = g.Key; l.Num = b; l.Idx = Lps.Count; l.Core = -1;
                    foreach (CoreI c in Cores) if (c.Group == g.Key && ((c.Mask >> b) & 1) != 0) { l.Core = c.Idx; l.Eff = c.Eff; l.First = Low(c.Mask) == b; c.Lps.Add(l); break; }
                    if (l.Core < 0) { l.First = true; }
                    Lps.Add(l);
                }
            Ok = true;
            int max = 0, min = 255; foreach (CoreI c in Cores) { max = Math.Max(max, c.Eff); min = Math.Min(min, c.Eff); }
            Hybrid = max != min;
            bool amd = (Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? "").IndexOf("AuthenticAMD", StringComparison.OrdinalIgnoreCase) >= 0;
            if (Hybrid)
            {
                foreach (Lp l in Lps) l.P = l.Eff == max;
                // L3 dos P-cores: E-cores ligados a ele sao normais; os de fora sao LP E-cores (notebooks Core Ultra). AMD (Zen 5c): todos E
                foreach (Lp l in Lps)
                {
                    if (l.P) continue;
                    bool main = amd;
                    foreach (long[] k in l3) if (k[0] == l.Group && ((k[1] >> l.Num) & 1) != 0) foreach (Lp p in Lps) if (p.P && p.Group == l.Group && ((k[1] >> p.Num) & 1) != 0) { main = true; break; }
                    if (l3.Count == 0) main = true;
                    if (main) l.E = true; else l.LpE = true;
                }
            }
            long big = 0; foreach (long[] k in l3) big = Math.Max(big, k[2]);
            if (amd && big >= 64L * 1024 * 1024)
            {
                foreach (long[] k in l3) if (k[2] == big) foreach (Lp l in Lps) if (l.Group == k[0] && ((k[1] >> l.Num) & 1) != 0) l.V = true;
                foreach (Lp l in Lps) if (l.V) X3D = true;
                VMB = (int)(big / (1024 * 1024));
            }
            // IDs dos "CPU Sets" (para escolher CPUs de qualquer grupo; Windows 10+)
            try
            {
                uint need; GetSystemCpuSetInformation(IntPtr.Zero, 0, out need, IntPtr.Zero, 0);
                if (need > 0 && need < 16 * 1024 * 1024)
                {
                    IntPtr b2 = Marshal.AllocHGlobal((int)need);
                    try
                    {
                        if (GetSystemCpuSetInformation(b2, need, out need, IntPtr.Zero, 0))
                        {
                            int o = 0;
                            while (o + 20 <= (int)need)
                            {
                                int sz = Marshal.ReadInt32(b2, o); if (sz <= 0) break;
                                if (Marshal.ReadInt32(b2, o + 4) == 0)
                                {
                                    uint id = (uint)Marshal.ReadInt32(b2, o + 8); int g = Marshal.ReadInt16(b2, o + 12), n = Marshal.ReadByte(b2, o + 14);
                                    foreach (Lp l in Lps) if (l.Group == g && l.Num == n) { l.SetId = id; HasSets = true; }
                                }
                                o += sz;
                            }
                        }
                    }
                    finally { Marshal.FreeHGlobal(b2); }
                }
            }
            catch (Exception) { }
        }
        static int Low(long m) { for (int i = 0; i < 64; i++) if (((m >> i) & 1) != 0) return i; return 64; }

        // ---- selecao de CPUs (bool por processador logico) e o texto salvo: mascaras hex por grupo, separadas por virgula ----
        public static bool[] All() { bool[] s = new bool[Count]; for (int i = 0; i < s.Length; i++) s[i] = true; return s; }
        public static bool[] Where(Func<Lp, bool> f) { bool[] s = new bool[Count]; foreach (Lp l in Lps) s[l.Idx] = f(l); return s; }
        public static int Bits(bool[] s) { int c = 0; if (s != null) foreach (bool b in s) if (b) c++; return c; }
        public static bool IsAll(bool[] s) { return s != null && Bits(s) == Count; }
        public static bool Same(bool[] a, bool[] b) { if (a == null || b == null || a.Length != b.Length) return false; for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false; return true; }
        public static string Enc(bool[] s)
        {
            if (s == null) return "";
            long[] m = new long[Math.Max(1, Groups)];
            foreach (Lp l in Lps) if (s[l.Idx] && l.Group < m.Length) m[l.Group] |= 1L << l.Num;
            string[] t = new string[m.Length]; for (int i = 0; i < m.Length; i++) t[i] = m[i].ToString("X");
            return string.Join(",", t);
        }
        public static bool[] Dec(string t)
        {
            if (string.IsNullOrEmpty(t)) return null;
            string[] p = t.Split(','); bool[] s = new bool[Count];
            for (int g = 0; g < p.Length; g++)
            {
                long m; if (!long.TryParse(p[g].Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out m)) continue;
                foreach (Lp l in Lps) if (l.Group == g && ((m >> l.Num) & 1) != 0) s[l.Idx] = true;
            }
            return s;
        }
        public static bool[] FromMask(int group, long m) { bool[] s = new bool[Count]; foreach (Lp l in Lps) if (l.Group == group && ((m >> l.Num) & 1) != 0) s[l.Idx] = true; return s; }
        public static string Ranges(bool[] s)
        {
            if (s == null) return "-";
            if (IsAll(s)) return "All (" + Count + ")";
            StringBuilder sb = new StringBuilder(); int i = 0;
            while (i < s.Length)
            {
                if (!s[i]) { i++; continue; }
                int j = i; while (j + 1 < s.Length && s[j + 1]) j++;
                if (sb.Length > 0) sb.Append(","); sb.Append(i == j ? i.ToString() : i + "-" + j); i = j + 1;
            }
            return sb.Length == 0 ? "-" : sb.ToString();
        }
        public static string Kind(Lp l)
        {
            string k = l.P ? "P-core" : l.E ? "E-core" : l.LpE ? "LP E-core" : "";
            if (l.V) k = (k.Length > 0 ? k + ", " : "") + "V-Cache";
            return k;
        }
        public static string Info()
        {
            if (!Ok) return (Count + " logical processors");
            List<string> l = new List<string>();
            if (Hybrid)
            {
                int pc = 0, pt = 0, ec = 0, lc = 0;
                foreach (CoreI c in Cores) { if (c.Lps.Count == 0) continue; Lp f = c.Lps[0]; if (f.P) { pc++; pt += c.Lps.Count; } else if (f.E) ec++; else if (f.LpE) lc++; }
                l.Add(pc + " P-cores" + (pt > pc ? " (" + pt + " threads)" : "") + ", " + ec + " E-cores" + (lc > 0 ? ", " + lc + " LP E-cores" : ""));
            }
            else l.Add(Cores.Count + " cores" + (Count > Cores.Count ? " / " + Count + " threads" : ""));
            if (X3D) { int vc = 0; foreach (CoreI c in Cores) if (c.Lps.Count > 0 && c.Lps[0].V) vc++; l.Add("V-Cache: " + vc + " cores" + ", L3 " + VMB + " MB"); }
            if (Groups > 1) l.Add(Groups + " processor groups");
            return string.Join(" | ", l.ToArray());
        }
    }

    // leitura e ajuste das prioridades de um processo (CPU, memoria, disco, GPU, modo de eficiencia, aumento dinamico) e dos nucleos
    static class ProcTune
    {
        [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr OpenProcess(uint acc, bool inh, int pid);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder sb, ref int size);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetProcessInformation(IntPtr h, int cls, IntPtr info, int size);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetProcessInformation(IntPtr h, int cls, IntPtr info, int size);
        [DllImport("ntdll.dll")] static extern int NtSetInformationProcess(IntPtr h, int cls, ref int info, int len);
        [DllImport("ntdll.dll")] static extern int NtQueryInformationProcess(IntPtr h, int cls, ref int info, int len, out int ret);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetProcessPriorityBoost(IntPtr h, bool disable);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetProcessPriorityBoost(IntPtr h, out bool disabled);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetPriorityClass(IntPtr h, uint cls);
        [DllImport("kernel32.dll", SetLastError = true)] static extern uint GetPriorityClass(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetProcessAffinityMask(IntPtr h, UIntPtr mask);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetProcessAffinityMask(IntPtr h, out UIntPtr pm, out UIntPtr sm);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetProcessDefaultCpuSets(IntPtr h, uint[] ids, uint count);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetProcessDefaultCpuSets(IntPtr h, uint[] ids, uint count, out uint req);
        [DllImport("gdi32.dll")] static extern int D3DKMTSetProcessSchedulingPriorityClass(IntPtr h, int cls);
        [DllImport("gdi32.dll")] static extern int D3DKMTGetProcessSchedulingPriorityClass(IntPtr h, out int cls);
        public const uint QLimited = 0x1000, Query = 0x400, SetInfo = 0x200;

        // indices dos combos: CPU 1..5 = Ociosa..Alta; RAM 1..5 = Muito baixa..Normal; disco 1..3 = Muito baixa..Normal; GPU 1..5 = Ociosa..Alta (0 = manter)
        static readonly uint[] CpuCls = { 0, 0x40, 0x4000, 0x20, 0x8000, 0x80 };
        public static int CpuIdx(uint cls) { for (int i = 1; i < CpuCls.Length; i++) if (CpuCls[i] == cls) return i; return cls == 0x100 ? 6 : -1; }
        public static readonly string[] PrioNames = { "Keep current", "Low", "Below normal", "Normal", "Above normal", "High" };
        public static readonly string[] MemNames = { "Keep current", "Very low", "Low", "Medium", "Below normal", "Normal" };
        public static readonly string[] IoNames = { "Keep current", "Very low", "Low", "Normal" };
        public static string PrioText(int idx) { return idx >= 1 && idx <= 5 ? PrioNames[idx] : idx == 6 ? "Realtime" : "-"; }

        public class St { public int Cpu = -1, Mem = -1, Io = -1, Gpu = -1, Eco = -1, Boost = -1; public bool[] Sel; public string Path = ""; }

        public static string PathOf(int pid)
        {
            IntPtr h = OpenProcess(QLimited, false, pid); if (h == IntPtr.Zero) return "";
            try { StringBuilder sb = new StringBuilder(1024); int n = sb.Capacity; return QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString() : ""; }
            finally { CloseHandle(h); }
        }
        // so o que a lista precisa (rapido): prioridade da CPU e da GPU e os nucleos
        public static void Quick(int pid, St s)
        {
            IntPtr h = OpenProcess(QLimited, false, pid); if (h == IntPtr.Zero) return;
            try
            {
                s.Cpu = CpuIdx(GetPriorityClass(h));
                int g; if (D3DKMTGetProcessSchedulingPriorityClass(h, out g) >= 0 && g >= 0 && g <= 5) s.Gpu = g + 1;
                s.Sel = ReadCpus(h);
            }
            catch (Exception) { }
            finally { CloseHandle(h); }
        }
        public static St Read(int pid)
        {
            St s = new St(); Quick(pid, s); s.Path = PathOf(pid);
            IntPtr h = OpenProcess(QLimited, false, pid); if (h == IntPtr.Zero) return s;
            IntPtr b = Marshal.AllocHGlobal(16);
            try
            {
                Marshal.WriteInt32(b, 0, 0);
                if (GetProcessInformation(h, 0, b, 4)) s.Mem = Marshal.ReadInt32(b, 0);   // ProcessMemoryPriority (1..5)
                Marshal.WriteInt32(b, 0, 1); Marshal.WriteInt32(b, 4, 0); Marshal.WriteInt32(b, 8, 0);
                if (GetProcessInformation(h, 4, b, 12)) s.Eco = (Marshal.ReadInt32(b, 4) & 1) != 0 && (Marshal.ReadInt32(b, 8) & 1) != 0 ? 1 : 0;   // ProcessPowerThrottling
                bool dis; if (GetProcessPriorityBoost(h, out dis)) s.Boost = dis ? 0 : 1;
            }
            catch (Exception) { }
            finally { Marshal.FreeHGlobal(b); CloseHandle(h); }
            IntPtr h2 = OpenProcess(Query, false, pid);
            if (h2 != IntPtr.Zero) { try { int io = 0, r; if (NtQueryInformationProcess(h2, 33, ref io, 4, out r) >= 0 && io >= 0 && io <= 3) s.Io = io; } catch (Exception) { } finally { CloseHandle(h2); } }
            return s;
        }
        static bool[] ReadCpus(IntPtr h)
        {
            if (CpuTopo.Groups > 1 && CpuTopo.HasSets)
            {
                uint req; uint[] ids = new uint[CpuTopo.Count];
                if (GetProcessDefaultCpuSets(h, ids, (uint)ids.Length, out req) && req > 0)
                {
                    bool[] s = new bool[CpuTopo.Count];
                    for (int i = 0; i < req && i < ids.Length; i++) foreach (CpuTopo.Lp l in CpuTopo.Lps) if (l.SetId == ids[i]) s[l.Idx] = true;
                    return s;
                }
                if (req == 0) return CpuTopo.All();
            }
            UIntPtr pm, sm; if (!GetProcessAffinityMask(h, out pm, out sm)) return null;
            return CpuTopo.FromMask(0, (long)pm.ToUInt64());
        }

        // aplica o que estiver definido no preset (valor 0 / -1 = manter). Devolve null ou o erro
        public static string Apply(int pid, AffPreset p)
        {
            List<string> err = new List<string>();
            IntPtr h = OpenProcess(SetInfo | QLimited | Query, false, pid);
            if (h == IntPtr.Zero) h = OpenProcess(SetInfo | QLimited, false, pid);
            if (h == IntPtr.Zero) return "access denied";
            IntPtr b = Marshal.AllocHGlobal(16);
            try
            {
                bool[] sel = CpuTopo.Dec(p.Sel);
                if (sel != null && CpuTopo.Bits(sel) > 0 && !SetCpus(h, sel)) err.Add("cores");
                if (p.Prio >= 1 && p.Prio <= 5 && !SetPriorityClass(h, CpuCls[p.Prio])) err.Add("CPU");
                if (p.Mem >= 1 && p.Mem <= 5) { Marshal.WriteInt32(b, 0, p.Mem); if (!SetProcessInformation(h, 0, b, 4)) err.Add("RAM"); }
                if (p.Io >= 1 && p.Io <= 3) { int io = p.Io - 1; if (NtSetInformationProcess(h, 33, ref io, 4) < 0) err.Add("disk"); }
                if (p.GPrio >= 1 && p.GPrio <= 5) { if (D3DKMTSetProcessSchedulingPriorityClass(h, p.GPrio - 1) < 0) err.Add("GPU"); }
                if (p.Eco >= 0) { Marshal.WriteInt32(b, 0, 1); Marshal.WriteInt32(b, 4, p.Eco == 2 ? 0 : 1); Marshal.WriteInt32(b, 8, p.Eco == 1 ? 1 : 0); if (!SetProcessInformation(h, 4, b, 12)) err.Add("EcoQoS"); }
                if (p.Boost >= 0 && !SetProcessPriorityBoost(h, p.Boost == 0)) err.Add("boost");
            }
            catch (Exception ex) { err.Add(ex.Message); }
            finally { Marshal.FreeHGlobal(b); CloseHandle(h); }
            if (p.GPref >= 0) { string path = PathOf(pid); if (path.Length > 0) GpuPref.Set(path, p.GPref); }
            return err.Count == 0 ? null : "failed: " + string.Join(", ", err.ToArray());
        }
        static bool SetCpus(IntPtr h, bool[] sel)
        {
            if (CpuTopo.Groups > 1 && CpuTopo.HasSets)
            {
                if (CpuTopo.IsAll(sel)) return SetProcessDefaultCpuSets(h, null, 0);
                List<uint> ids = new List<uint>(); foreach (CpuTopo.Lp l in CpuTopo.Lps) if (sel[l.Idx]) ids.Add(l.SetId);
                return SetProcessDefaultCpuSets(h, ids.ToArray(), (uint)ids.Count);
            }
            long m = 0; foreach (CpuTopo.Lp l in CpuTopo.Lps) if (l.Group == 0 && sel[l.Idx]) m |= 1L << l.Num;
            return m != 0 && SetProcessAffinityMask(h, (UIntPtr)(ulong)m);
        }
        // padrao do Windows: todos os nucleos, prioridade normal, RAM normal, disco normal, GPU normal, sem modo de eficiencia, com boost
        public static AffPreset Defaults()
        {
            AffPreset d = new AffPreset(); d.Name = "default"; d.Sel = CpuTopo.Enc(CpuTopo.All()); d.Prio = 3; d.Mem = 5; d.Io = 3; d.GPrio = 3; d.Boost = 1;
            d.Eco = 2;      // v1.71: 2 = o Windows decide (0 desligava tambem a eficiencia automatica do Windows)
            d.GPref = 0;    // v1.71: placa de video tambem volta para "o Windows decide"
            return d;
        }
    }

    // GPU preferida por programa (a mesma opcao de Configuracoes > Sistema > Tela > Graficos)
    static class GpuPref
    {
        const string Key = @"Software\Microsoft\DirectX\UserGpuPreferences";
        public static int Get(string exe)
        {
            if (string.IsNullOrEmpty(exe)) return -1;
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Key))
                {
                    string v = k == null ? null : k.GetValue(exe) as string;
                    if (v == null) return 0;
                    // v1.75: o Windows 11 tambem grava "uma placa especifica" (GpuPreference=1073741824): lido so o 1o digito, virava "economia de energia"
                    Match m = Regex.Match(v, "GpuPreference=(\\d+)"); int g; if (!m.Success) return 0;
                    return int.TryParse(m.Groups[1].Value, out g) && g <= 2 ? g : -1;
                }
            }
            catch (Exception) { return -1; }
        }
        public static void Set(string exe, int v)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Key))
                {
                    // o valor guarda outras opcoes do Windows tambem (ex.: SwapEffectUpgradeEnable, AutoHDREnable): so troca a GpuPreference
                    string old = k.GetValue(exe) as string ?? "";
                    string rest = Regex.Replace(old, "GpuPreference=\\d+;?", "");
                    string nv = v <= 0 ? rest : "GpuPreference=" + v + ";" + rest;
                    if (nv.Trim().Length == 0) { if (k.GetValue(exe) != null) k.DeleteValue(exe, false); }
                    else k.SetValue(exe, nv);
                }
            }
            catch (Exception) { }
        }
        // nomes das placas que o Windows usa para "economia de energia" (1) e "alto desempenho" (2)
        [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr f);
        delegate int DEnumPref(IntPtr s, uint i, int pref, ref Guid riid, out IntPtr a);
        delegate int DDesc(IntPtr s, IntPtr d);
        delegate uint DRel(IntPtr s);
        static T F<T>(IntPtr o, int i) where T : class { return Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(o), i * IntPtr.Size), typeof(T)) as T; }
        static string[] names;
        public static string[] Names()
        {
            if (names != null) return names;
            string[] r = { "", "", "" };
            try
            {
                Guid g6 = new Guid("c1b6694f-ff09-44a9-b03c-77900a0a1d17"), ga = new Guid("29038f61-3839-4626-91fd-086879011a05"); IntPtr f;
                if (CreateDXGIFactory1(ref g6, out f) >= 0)
                {
                    IntPtr d = Marshal.AllocHGlobal(512);
                    try
                    {
                        for (int pref = 1; pref <= 2; pref++)
                            for (uint i = 0; i < 8; i++)
                            {
                                IntPtr a; if (F<DEnumPref>(f, 29)(f, i, pref, ref ga, out a) < 0) break;
                                try
                                {
                                    if (F<DDesc>(a, 10)(a, d) < 0) continue;
                                    if ((Marshal.ReadInt32(d, 304) & 2) != 0) continue;   // software
                                    r[pref] = (Marshal.PtrToStringUni(d) ?? "").Trim(); break;
                                }
                                finally { F<DRel>(a, 2)(a); }
                            }
                    }
                    finally { Marshal.FreeHGlobal(d); F<DRel>(f, 2)(f); }
                }
            }
            catch (Exception) { }
            if (r[1].Length == 0 || r[2].Length == 0)
            {
                List<string> l = new List<string>(); foreach (WinGpu.Ad a in WinGpu.All) l.Add(a.Name);
                if (r[1].Length == 0 && l.Count > 0) r[1] = l[0];
                if (r[2].Length == 0 && l.Count > 0) r[2] = l[l.Count - 1];
            }
            return names = r;
        }
    }

    // uso da GPU por processo (contadores "GPU Engine" e "GPU Process Memory", os mesmos do Gerenciador de Tarefas)
    static class ProcGpu
    {
        static Dictionary<string, CounterSample> prev = new Dictionary<string, CounterSample>();
        static readonly object lk = new object();
        public class Use { public float Max; public Dictionary<string, float> Eng = new Dictionary<string, float>(); public long DedMB, ShMB; }
        static DateTime offAt = DateTime.MinValue;   // v1.71: uma falha do contador para a leitura por 30 s (antes desligava a coluna GPU ate reabrir o programa)
        public static Dictionary<int, Use> Sample()
        {
            Dictionary<int, Use> r = new Dictionary<int, Use>();
            if ((DateTime.UtcNow - offAt).TotalSeconds < 30) return r;
            lock (lk)
            {
                try
                {
                    InstanceDataCollectionCollection all = new PerformanceCounterCategory("GPU Engine").ReadCategory();
                    InstanceDataCollection util = all["Utilization Percentage"];
                    Dictionary<string, CounterSample> now = new Dictionary<string, CounterSample>();
                    if (util != null)
                        foreach (InstanceData d in util.Values)
                        {
                            string n = d.InstanceName; now[n] = d.Sample;
                            CounterSample p; if (!prev.TryGetValue(n, out p)) continue;
                            float v; try { v = CounterSample.Calculate(p, d.Sample); } catch (Exception) { continue; }
                            Match m = Regex.Match(n, @"pid_(\d+)_.*engtype_(\w+)"); if (!m.Success) continue;
                            int pid = int.Parse(m.Groups[1].Value); string et = m.Groups[2].Value;
                            Use u; if (!r.TryGetValue(pid, out u)) { u = new Use(); r[pid] = u; }
                            float c; u.Eng.TryGetValue(et, out c); u.Eng[et] = c + v;
                        }
                    prev = now;
                    foreach (Use u in r.Values) foreach (float v in u.Eng.Values) u.Max = Math.Max(u.Max, Math.Min(100f, v));
                }
                catch (Exception) { offAt = DateTime.UtcNow; prev = new Dictionary<string, CounterSample>(); }
                try
                {
                    InstanceDataCollectionCollection mem = new PerformanceCounterCategory("GPU Process Memory").ReadCategory();
                    foreach (string cn in new string[] { "Dedicated Usage", "Shared Usage" })
                    {
                        InstanceDataCollection c = mem[cn]; if (c == null) continue;
                        foreach (InstanceData d in c.Values)
                        {
                            Match m = Regex.Match(d.InstanceName, @"pid_(\d+)_"); if (!m.Success) continue;
                            int pid = int.Parse(m.Groups[1].Value); Use u; if (!r.TryGetValue(pid, out u)) { u = new Use(); r[pid] = u; }
                            long mb = d.RawValue >> 20; if (cn[0] == 'D') u.DedMB += mb; else u.ShMB += mb;
                        }
                    }
                }
                catch (Exception) { }
            }
            return r;
        }
    }

    class ProcRow { public int Pid; public string Name = "", Path = ""; public double Cpu, Gpu = -1; public long Mem; public ProcTune.St St = new ProcTune.St(); public bool Win; }

    // preset: nucleos + prioridades. 0 / -1 = manter o que o processo ja tem
    class AffPreset
    {
        public string Name, Sel = ""; public int Prio, Mem, Io, GPrio, GPref = -1, Eco = -1, Boost = -1; public bool Auto;   // Eco: 0 desligado, 1 ligado, 2 o Windows decide
        public AffPreset Clone() { return (AffPreset)MemberwiseClone(); }
    }

    // regra automatica: guarda os PROPRIOS ajustes (Cfg); Preset = so o nome de onde vieram (informativo, versoes antigas)
    class AffRule { public string Proc, Preset = ""; public bool On = true; public DateTime Last = DateTime.MinValue; public AffPreset Cfg; }

    // presets e regras (salvos nas configuracoes) e a aplicacao automatica das regras
    static class AffStore
    {
        public static readonly List<AffPreset> Presets = new List<AffPreset>();
        public static readonly List<AffRule> Rules = new List<AffRule>();
        public static readonly object Lk = new object();
        static readonly HashSet<int> applied = new HashSet<int>();
        static readonly Dictionary<int, int> tries = new Dictionary<int, int>();   // v1.71: tentativas de cada processo (logo ao abrir ele ainda pode recusar)
        public static bool RulesOn { get { return Settings.Get("aff.rulesOn", "0") == "1"; } set { Settings.Set("aff.rulesOn", value ? "1" : "0"); } }
        static readonly string[] Blocked = { "system", "idle", "registry", "smss", "csrss", "wininit", "services", "lsass", "winlogon", "memory compression", "secure system" };
        public static bool IsBlocked(string name) { return Array.IndexOf(Blocked, (name ?? "").ToLower()) >= 0; }
        static bool loaded;

        public static void Load()
        {
            lock (Lk)
            {
                loaded = true;
                Presets.Clear(); Rules.Clear();
                foreach (string e in Settings.Get("aff.presets", "").Split(new string[] { "~|~" }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] p = e.Split(new string[] { "~=~" }, StringSplitOptions.None);
                    if (p.Length < 3) continue;
                    AffPreset a = new AffPreset(); a.Name = p[0]; a.Sel = p[1];
                    int v; int.TryParse(p[2], out a.Prio);
                    if (p.Length >= 9)
                    {
                        if (int.TryParse(p[3], out v)) a.Mem = v; if (int.TryParse(p[4], out v)) a.Io = v; if (int.TryParse(p[5], out v)) a.GPrio = v;
                        if (int.TryParse(p[6], out v)) a.GPref = v; if (int.TryParse(p[7], out v)) a.Eco = v; if (int.TryParse(p[8], out v)) a.Boost = v;
                    }
                    Presets.Add(a);
                }
                // presets prontos para ESTE processador (nao sao salvos; nao podem ser excluidos)
                List<KeyValuePair<string, bool[]>> au = new List<KeyValuePair<string, bool[]>>();
                bool smt = false; foreach (CpuTopo.Lp l in CpuTopo.Lps) if (!l.First) smt = true;
                if (CpuTopo.Ok && smt) au.Add(new KeyValuePair<string, bool[]>("Auto: Physical cores", CpuTopo.Where(delegate(CpuTopo.Lp l) { return l.First; })));
                if (CpuTopo.Ok) au.Add(new KeyValuePair<string, bool[]>("Auto: Threads (physical + threads)", CpuTopo.All()));
                if (CpuTopo.Hybrid)
                {
                    au.Add(new KeyValuePair<string, bool[]>("Auto: P-cores", CpuTopo.Where(delegate(CpuTopo.Lp l) { return l.P && l.First; })));
                    bool pht = false; foreach (CpuTopo.Lp l in CpuTopo.Lps) if (l.P && !l.First) pht = true;
                    if (pht) au.Add(new KeyValuePair<string, bool[]>("Auto: P-cores + HT", CpuTopo.Where(delegate(CpuTopo.Lp l) { return l.P; })));
                    au.Add(new KeyValuePair<string, bool[]>("Auto: E-cores", CpuTopo.Where(delegate(CpuTopo.Lp l) { return l.E; })));
                    au.Add(new KeyValuePair<string, bool[]>("Auto: LP E-cores", CpuTopo.Where(delegate(CpuTopo.Lp l) { return l.LpE; })));
                }
                if (CpuTopo.X3D)
                {
                    au.Add(new KeyValuePair<string, bool[]>("Auto: V-Cache (physical)", CpuTopo.Where(delegate(CpuTopo.Lp l) { return l.V && l.First; })));
                    au.Add(new KeyValuePair<string, bool[]>("Auto: V-Cache (physical + threads)", CpuTopo.Where(delegate(CpuTopo.Lp l) { return l.V; })));
                }
                foreach (KeyValuePair<string, bool[]> k in au)
                {
                    if (CpuTopo.Bits(k.Value) == 0) continue;
                    bool dup = false; foreach (AffPreset x in Presets) if (x.Name == k.Key) dup = true;
                    if (dup) continue;
                    AffPreset a = new AffPreset(); a.Name = k.Key; a.Sel = CpuTopo.Enc(k.Value); a.Auto = true; Presets.Add(a);
                }
                foreach (string e in Settings.Get("aff.rules", "").Split(new string[] { "~|~" }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] p = e.Split(new string[] { "~=~" }, StringSplitOptions.None);
                    if (p.Length < 2) continue;
                    AffRule r = new AffRule(); r.Proc = p[0]; r.Preset = p[1]; r.On = p.Length < 3 || p[2] != "0";
                    if (p.Length >= 11 && p[3] == "cfg")
                    {
                        AffPreset c = new AffPreset(); c.Name = ""; c.Sel = p[4]; int v;
                        if (int.TryParse(p[5], out v)) c.Prio = v; if (int.TryParse(p[6], out v)) c.Mem = v; if (int.TryParse(p[7], out v)) c.Io = v; if (int.TryParse(p[8], out v)) c.GPrio = v;
                        if (int.TryParse(p[9], out v)) c.GPref = v; if (int.TryParse(p[10], out v)) c.Eco = v; if (p.Length >= 12 && int.TryParse(p[11], out v)) c.Boost = v;
                        r.Cfg = c;
                    }
                    Rules.Add(r);
                }
                // v1.50 criava um preset "Regra: X" para cada regra: agora a regra guarda os proprios ajustes e o preset sai da lista
                bool mig = false;
                foreach (AffRule r in Rules)
                {
                    if (r.Cfg != null) continue;
                    AffPreset src = null; foreach (AffPreset x in Presets) if (x.Name == r.Preset) src = x;
                    if (src == null) continue;
                    r.Cfg = src.Clone(); r.Cfg.Name = ""; r.Cfg.Auto = false; mig = true;
                }
                int removed = Presets.RemoveAll(delegate(AffPreset x) { return !x.Auto && (x.Name.StartsWith("Regra: ") || x.Name.StartsWith("Rule: ")); });
                if (mig || removed > 0) SaveLocked();
            }
        }
        public static AffPreset CfgOf(AffRule r) { return r.Cfg ?? Find(r.Preset); }
        static string Lv(string[] names, int i) { return i >= 1 && i < names.Length ? names[i] : null; }
        // resumo dos ajustes (coluna "Configuracao da regra")
        public static string Summary(AffPreset a)
        {
            if (a == null) return "(no settings — edit the rule)";
            List<string> l = new List<string>();
            bool[] sel = CpuTopo.Dec(a.Sel);
            if (sel != null && CpuTopo.Bits(sel) > 0)
            {
                string nm = null;
                if (CpuTopo.IsAll(sel)) nm = "All cores";
                else lock (Lk) foreach (AffPreset p in Presets) if (p.Auto && CpuTopo.Same(CpuTopo.Dec(p.Sel), sel)) { nm = p.Name.Replace("Auto: ", "") + " (" + CpuTopo.Ranges(sel) + ")"; break; }
                l.Add(nm ?? CpuTopo.Bits(sel) + " cores (" + CpuTopo.Ranges(sel) + ")");
            }
            string t;
            if ((t = Lv(ProcTune.PrioNames, a.Prio)) != null) l.Add("CPU " + t);
            if ((t = Lv(ProcTune.MemNames, a.Mem)) != null) l.Add("RAM " + t);
            if ((t = Lv(ProcTune.IoNames, a.Io)) != null) l.Add("Disk " + t);
            if (a.GPref == 0) l.Add("GPU Windows decides"); else if (a.GPref == 1) l.Add("GPU Power saving"); else if (a.GPref == 2) l.Add("GPU High perf.");
            if ((t = Lv(ProcTune.PrioNames, a.GPrio)) != null) l.Add("GPU prio. " + t);
            if (a.Eco == 1) l.Add("EcoQoS");
            if (a.Boost == 0) l.Add("Priority boost off"); else if (a.Boost == 1 && l.Count == 0) l.Add("Priority boost on");   // v1.71: dizia "No changes"
            return l.Count == 0 ? "No changes" : string.Join(" · ", l.ToArray());
        }
        public static AffRule RuleFor(string proc)
        {
            string pn = (proc ?? "").ToLower(); if (!pn.EndsWith(".exe")) pn += ".exe";
            lock (Lk) foreach (AffRule r in Rules) if (r.Proc.ToLower() == pn || r.Proc.ToLower() + ".exe" == pn) return r;
            return null;
        }
        public static void EnsureLoaded() { if (!loaded) Load(); }
        public static void Save() { lock (Lk) SaveLocked(); }
        static void SaveLocked()
        {
            {
                List<string> l = new List<string>();
                foreach (AffPreset a in Presets) if (!a.Auto) l.Add(Util.SemSep(a.Name) + "~=~" + a.Sel + "~=~" + a.Prio + "~=~" + a.Mem + "~=~" + a.Io + "~=~" + a.GPrio + "~=~" + a.GPref + "~=~" + a.Eco + "~=~" + a.Boost);
                Settings.Set("aff.presets", string.Join("~|~", l.ToArray()));
                List<string> r = new List<string>();
                foreach (AffRule x in Rules)
                {
                    string e = x.Proc + "~=~" + Util.SemSep(x.Preset) + "~=~" + (x.On ? "1" : "0");   // v1.66: mesmo nome limpo do preset
                    AffPreset c = x.Cfg; if (c != null) e += "~=~cfg~=~" + c.Sel + "~=~" + c.Prio + "~=~" + c.Mem + "~=~" + c.Io + "~=~" + c.GPrio + "~=~" + c.GPref + "~=~" + c.Eco + "~=~" + c.Boost;
                    r.Add(e);
                }
                Settings.Set("aff.rules", string.Join("~|~", r.ToArray()));
            }
        }
        public static AffPreset Find(string name) { lock (Lk) foreach (AffPreset a in Presets) if (a.Name == name) return a; return null; }
        // nome do preset cujos nucleos batem com a selecao (para a coluna "Nucleos")
        public static string NameOf(bool[] sel)
        {
            if (sel == null) return "-";
            if (CpuTopo.IsAll(sel)) return CpuTopo.Ranges(sel);
            lock (Lk) foreach (AffPreset a in Presets) if (CpuTopo.Same(CpuTopo.Dec(a.Sel), sel)) return a.Name;
            return CpuTopo.Ranges(sel);
        }
        public static int ActiveRules() { int n = 0; lock (Lk) foreach (AffRule r in Rules) if (r.On) n++; return n; }
        // chamada a cada atualizacao da lista de processos: aplica as regras nos processos que acabaram de abrir
        public static string ApplyRules(List<ProcRow> rows)
        {
            if (!RulesOn) return null;
            AffRule[] rs; lock (Lk) rs = Rules.ToArray();
            if (rs.Length == 0) return null;
            HashSet<int> alive = new HashSet<int>(); foreach (ProcRow r in rows) alive.Add(r.Pid);
            string msg = null;
            lock (applied)
            {
                applied.RemoveWhere(delegate(int pid) { return !alive.Contains(pid); });
                foreach (int pid in new List<int>(tries.Keys)) if (!alive.Contains(pid)) tries.Remove(pid);
                foreach (ProcRow r in rows)
                {
                    if (applied.Contains(r.Pid) || IsBlocked(r.Name)) continue;
                    foreach (AffRule rule in rs)
                    {
                        if (!rule.On) continue;
                        string pn = rule.Proc.ToLower(); if (pn.EndsWith(".exe")) pn = pn.Substring(0, pn.Length - 4);
                        if (pn != r.Name.ToLower()) continue;
                        AffPreset a = CfgOf(rule); if (a == null) continue;
                        string e = ProcTune.Apply(r.Pid, a);
                        // v1.71: falhou na abertura do programa: tenta de novo nas proximas atualizacoes (ate 4 vezes) em vez de contar como aplicada
                        if (e != null) { int n; tries.TryGetValue(r.Pid, out n); tries[r.Pid] = ++n; if (n < 4) continue; }
                        if (e == null) rule.Last = DateTime.Now;
                        applied.Add(r.Pid);
                        msg = (e == null ? "Rule applied: " : e == "access denied" ? "Rule NOT applied: " : "Rule applied in part: ") + r.Name + " (PID " + r.Pid + ")" + (e != null ? " (" + e + ")" : "");
                    }
                }
            }
            return msg;
        }
    }

    class ProcSorter : System.Collections.IComparer
    {
        int col; bool asc;
        public ProcSorter(int c, bool a) { col = c; asc = a; }
        public int Compare(object x, object y)
        {
            ProcRow p = (ProcRow)((ListViewItem)x).Tag, q = (ProcRow)((ListViewItem)y).Tag;
            int r;
            switch (col)
            {
                case 1: r = p.Pid.CompareTo(q.Pid); break;
                case 2: r = p.Cpu.CompareTo(q.Cpu); break;
                case 3: r = p.Gpu.CompareTo(q.Gpu); break;
                case 4: r = p.Mem.CompareTo(q.Mem); break;
                case 5: r = string.Compare(((ListViewItem)x).SubItems[5].Text, ((ListViewItem)y).SubItems[5].Text, StringComparison.OrdinalIgnoreCase); break;
                case 6: r = p.St.Cpu.CompareTo(q.St.Cpu); break;
                case 7: r = p.St.Gpu.CompareTo(q.St.Gpu); break;
                default: r = string.Compare(p.Name, q.Name, StringComparison.OrdinalIgnoreCase); break;
            }
            if (r == 0) r = p.Pid.CompareTo(q.Pid);
            return asc ? r : -r;
        }
    }

    // caixinha de um nucleo na grade (faixa colorida do tipo + uma caixinha por thread)
    class CoreBox : Panel
    {
        public Color Kind = Color.Gray;
        public CoreBox() { DoubleBuffered = true; }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (SolidBrush b = new SolidBrush(Xp.EditBg)) g.FillRectangle(b, r);
            using (Pen p = new Pen(Kind)) g.DrawRectangle(p, r);
            using (SolidBrush b = new SolidBrush(Kind)) g.FillRectangle(b, 0, 0, 4, Height);
        }
    }

    class AffinityPage : Panel
    {
        ListView lvP = new XpList(); ImageList ims = new ImageList();
        XpText txFilter; XpOption chkPause, chkWin, chkRules; Label lblCount, lblMsg, lblInfo; XpButton bHw; bool hwBusy;
        Dictionary<int, ListViewItem> pidItem = new Dictionary<int, ListViewItem>();
        Dictionary<string, int> iconIdx = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        List<ProcRow> lastRows = new List<ProcRow>();
        Dictionary<int, TimeSpan> prevCpu = new Dictionary<int, TimeSpan>(); DateTime prevT = DateTime.UtcNow;
        bool busy; int sortCol; bool sortAsc = true;
        Timer timer = new Timer();
        ToolTip tip = new ToolTip();
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        delegate bool EnumProc(IntPtr h, IntPtr l);

        void HwStart()
        {
            if (hwBusy) return;
            if (MessageBox.Show(this, "WARNING: SAVE YOUR WORK. Bloat Cleaner will close the browser, Discord, Steam, the NVIDIA panel, the tray, the Start menu/search and every non-essential service and program (only the Windows core, the network, Explorer and benchmark/monitoring programs stay). There will be no sound. Services are only stopped, nothing is disabled: to go back to normal, restart the PC.\n\nContinue?", "BunoTunner - Bloat Cleaner", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
            hwBusy = true; bHw.Enabled = false;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string r;
                try { r = HwMin.Run(delegate(string t) { try { BeginInvoke(new Action(delegate { Msg(t, false); })); } catch (Exception) { } }); }
                catch (Exception ex) { r = "Error: " + ex.Message; }
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        hwBusy = false; bHw.Enabled = true; Msg("Bloat Cleaner finished.", false);
                        MessageBox.Show(this, r, "BunoTunner - Bloat Cleaner", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }));
                }
                catch (Exception) { }
            });
        }

        public AffinityPage()
        {
            Size = new Size(676, 586); Dock = DockStyle.Fill;
            AffStore.EnsureLoaded();
            tip.InitialDelay = 300; tip.AutoPopDelay = 9000;
            UI.Lbl(this, "Filter:", 0, 6, Xp.UiBold);
            txFilter = UI.Txt(this, 50, 2, 130, "");
            txFilter.Box.TextChanged += delegate { pidItem.Clear(); lvP.Items.Clear(); Fill(lastRows); };
            UI.Btn(this, "Refresh", 186, 1, 70, delegate { Refresh2(); });
            chkPause = UI.Opt(this, "Pause", 264, 4, 70, false);
            chkWin = UI.Opt(this, "Only apps with a window", 336, 4, 140, false);
            chkWin.Checked = Settings.Get("aff.onlyWin", "0") == "1";
            chkWin.CheckedChanged += delegate { Settings.Set("aff.onlyWin", chkWin.Checked ? "1" : "0"); pidItem.Clear(); lvP.Items.Clear(); Fill(lastRows); };
            tip.SetToolTip(chkWin, "Shows only programs with an open window (hides Windows services and background processes).");
            UI.Btn(this, "Presets and rules...", 478, 1, 118, delegate { using (PresetsForm f = new PresetsForm()) f.ShowDialog(FindForm()); Refresh2(); });
            bHw = UI.Btn(this, "Bloat Cleaner", 600, 1, 76, delegate { HwStart(); });
            bHw.Red = true; bHw.Font = Xp.UiBold;
            tip.SetToolTip(bHw, "Closes every non-essential service and program (keeps the Windows core, the network and Explorer) for benchmarks. Nothing is disabled permanently: after a restart everything goes back to normal.");
            Label hint = UI.Lbl(this, "Double-click a process to set cores, priorities and GPU. Right-click for quick shortcuts.", 0, 30, Xp.Ui, Xp.Dim);
            hint.AutoSize = false; hint.SetBounds(0, 30, 676, 16);

            lvP.SetBounds(0, 50, 676, 466); lvP.View = View.Details; lvP.FullRowSelect = true; lvP.GridLines = true;
            lvP.MultiSelect = true; lvP.HideSelection = false; lvP.BackColor = Xp.EditBg; lvP.Font = Xp.Ui;
            ims.ColorDepth = ColorDepth.Depth32Bit; ims.ImageSize = new Size(16, 16); lvP.SmallImageList = ims;
            ims.Images.Add(AppIcons.Letter("?", 16));
            lvP.Columns.Add("Process", 150); lvP.Columns.Add("PID", 50); lvP.Columns.Add("CPU", 50); lvP.Columns.Add("GPU", 46); lvP.Columns.Add("Memory", 70);
            lvP.Columns.Add("Cores", 116); lvP.Columns.Add("CPU prio.", 92); lvP.Columns.Add("GPU prio.", 82);
            UI.DoubleBuffer(lvP);
            lvP.ColumnClick += delegate(object o, ColumnClickEventArgs e)
            {
                if (sortCol == e.Column) sortAsc = !sortAsc; else { sortCol = e.Column; sortAsc = e.Column == 0 || e.Column == 5; }
                lvP.ListViewItemSorter = new ProcSorter(sortCol, sortAsc); lvP.Sort();
            };
            lvP.ListViewItemSorter = new ProcSorter(0, true);
            lvP.DoubleClick += delegate { Configure(); };
            lvP.KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Configure(); } };
            Controls.Add(lvP);
            BuildMenu();

            UI.Btn(this, "Configure...", 0, 522, 96, delegate { Configure(); });
            UI.Btn(this, "Restore defaults", 102, 522, 120, delegate { Restore(Targets()); });
            chkRules = UI.Opt(this, "", 232, 526, 230, false);
            chkRules.Checked = AffStore.RulesOn;
            chkRules.CheckedChanged += delegate { AffStore.RulesOn = chkRules.Checked; RulesText(); };
            tip.SetToolTip(chkRules, "When a process with a rule starts, its preset is applied automatically. Rules are in \"Presets and rules...\".");
            lblCount = UI.Lbl(this, "", 560, 527, Xp.Ui, Xp.Dim); lblCount.AutoSize = false; lblCount.SetBounds(560, 527, 116, 16); lblCount.TextAlign = ContentAlignment.TopRight;
            RuleLine ln = new RuleLine(); ln.SetBounds(0, 551, 676, 2); Controls.Add(ln);
            lblMsg = UI.Lbl(this, "", 0, 556, Xp.UiBold, Xp.Good); lblMsg.AutoSize = false; lblMsg.AutoEllipsis = true; lblMsg.SetBounds(0, 556, 676, 15);
            lblInfo = UI.Lbl(this, "", 0, 571, Xp.Ui, Xp.Dim); lblInfo.AutoSize = false; lblInfo.AutoEllipsis = true; lblInfo.SetBounds(0, 571, 676, 15);
            string[] gn = GpuPref.Names();
            lblInfo.Text = "CPU: " + CpuTopo.Info() + (gn[1].Length > 0 && gn[2].Length > 0 && gn[1] != gn[2] ? "   |   GPU: " + gn[1] + " + " + gn[2] : gn[2].Length > 0 ? "   |   GPU: " + gn[2] : "");
            RulesText();
            timer.Interval = 2500;
            timer.Tick += delegate { if ((Visible && !chkPause.Checked) || AffStore.RulesOn) Refresh2(); };
            timer.Start();
            VisibleChanged += delegate { if (Visible) { RulesText(); Refresh2(); } };
        }

        public void Shutdown() { timer.Stop(); }
        // v1.71: a caixa acompanha quando a regra e criada ou ligada em outra janela (ficava desmarcada com as regras ligadas)
        void RulesText()
        {
            string t = "Automatic rules on (" + AffStore.ActiveRules() + ")"; if (chkRules.Text != t) chkRules.Text = t;
            if (chkRules.Checked != AffStore.RulesOn) chkRules.Checked = AffStore.RulesOn;
        }
        void Msg(string t, bool err) { lblMsg.ForeColor = err ? Xp.Bad : Xp.Good; lblMsg.Text = t; }

        // ---------- menu do botao direito ----------
        void BuildMenu()
        {
            ContextMenuStrip m = new ContextMenuStrip(); m.RenderMode = ToolStripRenderMode.System;
            ToolStripMenuItem cfg = new ToolStripMenuItem("Configure... (double-click)", null, delegate { Configure(); }); cfg.Font = new Font(m.Font, FontStyle.Bold);
            m.Items.Add(cfg);
            m.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem pc = new ToolStripMenuItem("CPU priority"), pg = new ToolStripMenuItem("GPU priority"), pp = new ToolStripMenuItem("Apply preset");
            for (int i = 1; i <= 5; i++)
            {
                int k = i;
                pc.DropDownItems.Add(new ToolStripMenuItem(ProcTune.PrioNames[i], null, delegate { AffPreset a = new AffPreset(); a.Prio = k; ApplyAll(a, Targets()); }));
                pg.DropDownItems.Add(new ToolStripMenuItem(ProcTune.PrioNames[i], null, delegate { AffPreset a = new AffPreset(); a.GPrio = k; ApplyAll(a, Targets()); }));
            }
            m.Items.Add(pc); m.Items.Add(pg); m.Items.Add(pp);
            m.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem same = new ToolStripMenuItem("", null, delegate { SelectSameName(); });
            ToolStripMenuItem rule = new ToolStripMenuItem("", null, delegate
            {
                List<ProcRow> t = Sel(); AffRule ex = t.Count > 0 ? AffStore.RuleFor(t[0].Name) : null;
                if (ex == null) { Configure(true); return; }
                using (ProcConfigForm f = new ProcConfigForm(ex)) f.ShowDialog(FindForm());
                RulesText(); Refresh2();
            });
            m.Items.Add(same); m.Items.Add(rule);
            m.Items.Add(new ToolStripMenuItem("Restore defaults", null, delegate { Restore(Targets()); }));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(new ToolStripMenuItem("Open file location", null, delegate
            {
                List<ProcRow> t = Sel(); if (t.Count == 0) return;
                string p = t[0].Path.Length > 0 ? t[0].Path : ProcTune.PathOf(t[0].Pid);
                if (p.Length > 0) try { Proc.Open("explorer.exe", "/select,\"" + p + "\""); } catch (Exception) { }
            }));
            m.Items.Add(new ToolStripMenuItem("End process", null, delegate { Kill(); }));
            m.Opening += delegate(object o, System.ComponentModel.CancelEventArgs e)
            {
                List<ProcRow> t = Sel(); if (t.Count == 0) { e.Cancel = true; return; }
                string n = t[0].Name; int c = 0; foreach (ProcRow r in lastRows) if (string.Equals(r.Name, n, StringComparison.OrdinalIgnoreCase)) c++;
                same.Text = "Select all \"" + n + "\" (" + c + ")"; same.Enabled = c > 1;
                rule.Text = AffStore.RuleFor(n) != null ? "Edit rule for " + n + ".exe..." : "Create rule for " + n + ".exe...";
                foreach (ToolStripMenuItem x in new ToolStripMenuItem[] { pc, pg })
                    for (int i = 0; i < x.DropDownItems.Count; i++) ((ToolStripMenuItem)x.DropDownItems[i]).Checked = (x == pc ? t[0].St.Cpu : t[0].St.Gpu) == i + 1;
                pp.DropDownItems.Clear();
                lock (AffStore.Lk) foreach (AffPreset a in AffStore.Presets) { AffPreset k = a; pp.DropDownItems.Add(new ToolStripMenuItem(a.Name, null, delegate { ApplyAll(k, Targets()); })); }
            };
            lvP.ContextMenuStrip = m;
        }
        void SelectSameName()
        {
            List<ProcRow> t = Sel(); if (t.Count == 0) return;
            string n = t[0].Name;
            foreach (ListViewItem it in lvP.Items) it.Selected = string.Equals(((ProcRow)it.Tag).Name, n, StringComparison.OrdinalIgnoreCase);
        }
        void Kill()
        {
            List<ProcRow> t = Sel(); if (t.Count == 0) return;
            string names = t.Count == 1 ? t[0].Name + " (PID " + t[0].Pid + ")" : t.Count + " processes";
            if (MessageBox.Show(this, "End " + names + "?\n\n" + "Anything not saved in that program will be lost.", "BunoTunner", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            int ok = 0;
            foreach (ProcRow r in t) { if (AffStore.IsBlocked(r.Name)) continue; try { using (Process p = Process.GetProcessById(r.Pid)) { p.Kill(); ok++; } } catch (Exception) { } }
            Msg(ok + " process(es) ended.", ok == 0); Refresh2();
        }

        List<ProcRow> Sel() { List<ProcRow> l = new List<ProcRow>(); foreach (ListViewItem it in lvP.SelectedItems) l.Add((ProcRow)it.Tag); return l; }
        List<ProcRow> Targets() { return Sel(); }
        void Configure() { Configure(false); }
        void Configure(bool rule)
        {
            List<ProcRow> t = Sel();
            if (t.Count == 0) { Msg("Select a process in the list.", true); return; }
            using (ProcConfigForm f = new ProcConfigForm(t, lastRows, null, rule))
                if (f.ShowDialog(FindForm()) == DialogResult.OK && f.Result != null) Msg(f.Result, f.ResultErr);
            RulesText(); Refresh2();
        }
        void ApplyAll(AffPreset a, List<ProcRow> t)
        {
            if (t.Count == 0) { Msg("Select a process in the list.", true); return; }
            int ok = 0, skip = 0, fail = 0; string err = "";
            foreach (ProcRow r in t)
            {
                if (AffStore.IsBlocked(r.Name)) { skip++; continue; }
                string e = ProcTune.Apply(r.Pid, a);
                if (e == null) ok++; else { fail++; if (err.Length == 0) err = r.Name + ": " + e; }
            }
            Msg(ok + " process(es) changed" + (skip > 0 ? ", " + skip + " system process(es) skipped" : "") + (fail > 0 ? ", " + fail + " failed (" + err + ")" : "") + ".", ok == 0);
            Refresh2();
        }
        void Restore(List<ProcRow> t) { ApplyAll(ProcTune.Defaults(), t); }

        // ---------- lista de processos ----------
        public void Refresh2()
        {
            RulesText();
            if (busy) return;
            busy = true;
            bool vis = Visible;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try { Collect(vis); } catch (Exception) { }
                finally { busy = false; }
            });
        }

        // v1.55: tempo de CPU com consulta limitada (abre tambem processos protegidos do sistema, sem gerar excecao)
        [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr h, out long created, out long exited, out long kernel, out long user);
        public static bool CpuTime(int pid, out TimeSpan t)
        {
            t = TimeSpan.Zero;
            if (pid <= 0) return false;
            IntPtr h = ProcTune.OpenProcess(ProcTune.QLimited, false, pid);
            if (h == IntPtr.Zero) return false;
            try
            {
                long c, e, k, u;
                if (!GetProcessTimes(h, out c, out e, out k, out u)) return false;
                t = TimeSpan.FromTicks(k + u);
                return true;
            }
            finally { ProcTune.CloseHandle(h); }
        }

        void Collect(bool vis)
        {
            List<ProcRow> rows = new List<ProcRow>();
            DateTime now = DateTime.UtcNow;
            double wall = (now - prevT).TotalSeconds; if (wall <= 0.2) wall = 1;
            Dictionary<int, TimeSpan> cur = new Dictionary<int, TimeSpan>();
            HashSet<uint> win = new HashSet<uint>();
            if (vis)
                try
                {
                    EnumWindows(delegate(IntPtr h, IntPtr l)
                    {
                        if (IsWindowVisible(h) && GetWindow(h, 4) == IntPtr.Zero && GetWindowTextLength(h) > 0) { uint p; GetWindowThreadProcessId(h, out p); win.Add(p); }
                        return true;
                    }, IntPtr.Zero);
                }
                catch (Exception) { }
            Dictionary<int, ProcGpu.Use> gpu = vis ? ProcGpu.Sample() : new Dictionary<int, ProcGpu.Use>();
            foreach (Process p in Process.GetProcesses())
            {
                try
                {
                    ProcRow r = new ProcRow(); r.Pid = p.Id; r.Name = p.ProcessName; r.Win = win.Contains((uint)p.Id);
                    try { r.Mem = p.WorkingSet64; } catch (Exception) { }
                    if (vis) ProcTune.Quick(r.Pid, r.St);
                    ProcGpu.Use u; if (gpu.TryGetValue(r.Pid, out u)) r.Gpu = u.Max; else if (gpu.Count > 0) r.Gpu = 0;
                    TimeSpan t;
                    if (CpuTime(r.Pid, out t))   // v1.55: antes p.TotalProcessorTime dava "Acesso negado" (excecao) a cada atualizacao nos processos protegidos
                    {
                        cur[r.Pid] = t; TimeSpan pt;
                        if (prevCpu.TryGetValue(r.Pid, out pt)) r.Cpu = (t - pt).TotalSeconds / wall / Math.Max(Environment.ProcessorCount, CpuTopo.Count) * 100.0;
                    }
                    rows.Add(r);
                }
                catch (Exception) { }
                finally { p.Dispose(); }
            }
            prevCpu = cur; prevT = now;
            string rm = AffStore.ApplyRules(rows);
            // icones dos programas (uma vez por caminho)
            Dictionary<string, Bitmap> newIcons = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
            if (vis)
                foreach (ProcRow r in rows)
                {
                    if (iconIdx.ContainsKey(r.Name) || newIcons.ContainsKey(r.Name)) continue;
                    r.Path = ProcTune.PathOf(r.Pid);
                    Bitmap b = null;
                    try { if (r.Path.Length > 0) using (Icon ic = Icon.ExtractAssociatedIcon(r.Path)) if (ic != null) using (Bitmap bb = ic.ToBitmap()) b = AppIcons.Scale(bb, 16); } catch (Exception) { }
                    newIcons[r.Name] = b ?? AppIcons.Letter(r.Name.Length > 0 ? r.Name : "?", 16);
                }
            if (vis) { try { BeginInvoke(new Action(delegate { foreach (KeyValuePair<string, Bitmap> kv in newIcons) if (!iconIdx.ContainsKey(kv.Key)) { ims.Images.Add(kv.Value); iconIdx[kv.Key] = ims.Images.Count - 1; } Fill(rows); if (rm != null) Msg(rm, false); })); } catch (Exception) { } }
        }

        static string Pct(double v) { return v < 0 ? "-" : v.ToString(v < 10 ? "0.0" : "0") + "%"; }
        void Fill(List<ProcRow> rows)
        {
            lastRows = rows;
            string f = txFilter.Text.Trim().ToLower();
            HashSet<int> alive = new HashSet<int>();
            lvP.BeginUpdate();
            foreach (ProcRow r in rows)
            {
                if (f.Length > 0 && r.Name.ToLower().IndexOf(f) < 0) continue;
                if (chkWin.Checked && !r.Win) continue;
                alive.Add(r.Pid);
                string[] t = { r.Name, r.Pid.ToString(), Pct(r.Cpu), Pct(r.Gpu), (r.Mem >> 20).ToString("N0") + " MB", AffStore.NameOf(r.St.Sel), ProcTune.PrioText(r.St.Cpu), ProcTune.PrioText(r.St.Gpu) };
                int ii; if (!iconIdx.TryGetValue(r.Name, out ii)) ii = 0;
                ListViewItem it;
                if (!pidItem.TryGetValue(r.Pid, out it)) { it = new ListViewItem(t, ii); it.Tag = r; pidItem[r.Pid] = it; lvP.Items.Add(it); }
                else
                {
                    ProcRow old = (ProcRow)it.Tag; if (r.Path.Length == 0) r.Path = old.Path;
                    it.Tag = r; if (it.ImageIndex != ii) it.ImageIndex = ii;
                    for (int i = 0; i < t.Length; i++) if (it.SubItems[i].Text != t[i]) it.SubItems[i].Text = t[i];
                }
            }
            List<int> gone = new List<int>();
            foreach (KeyValuePair<int, ListViewItem> kv in pidItem) if (!alive.Contains(kv.Key)) gone.Add(kv.Key);
            foreach (int pid in gone) { lvP.Items.Remove(pidItem[pid]); pidItem.Remove(pid); }
            lvP.EndUpdate();
            lvP.Sort();
            lblCount.Text = lvP.Items.Count + " processes";
        }
    }

    // janela do duplo clique: nucleos, prioridades e GPU de um processo (ou de um preset, no modo de edicao de preset)
    class ProcConfigForm : XpForm
    {
        List<ProcRow> targets, all; AffPreset editing; public string Result; public bool ResultErr;
        XpOption chkSame, chkRule; XpOption[] cpu; Label lblCnt; XpText txName;
        AffRule ruleEdit; bool ruleExisted;
        ComboBox cbCpu, cbMem, cbIo, cbGpu; XpOption chkEco, chkBoost; XpOption[] rbPref; XpProgress[] bars; Label[] barTxt; Label lblVram;
        Panel[] pages; Timer tm = new Timer(); string exe = ""; ToolTip tip = new ToolTip();
        static readonly string[] Eng = { "3D", "Copy", "VideoEncode", "VideoDecode" };
        static readonly string[] EngName = { "3D", "Copy", "Video encode", "Video decode" };

        public ProcConfigForm(List<ProcRow> t, List<ProcRow> allRows, AffPreset preset, bool ruleOn) : this(t, allRows, preset, ruleOn, null) { }
        // editor de uma regra automatica (os ajustes ficam so na regra, nao viram preset)
        public ProcConfigForm(AffRule rule) : this(null, null, (rule.Cfg ?? AffStore.CfgOf(rule) ?? ProcTune.Defaults()).Clone(), false, rule) { }
        ProcConfigForm(List<ProcRow> t, List<ProcRow> allRows, AffPreset preset, bool ruleOn, AffRule rule)
        {
            targets = t ?? new List<ProcRow>(); all = allRows ?? new List<ProcRow>(); editing = preset; ruleEdit = rule;
            bool pm = editing != null;
            ProcRow p0 = targets.Count > 0 ? targets[0] : null;
            ProcTune.St st = p0 != null ? ProcTune.Read(p0.Pid) : new ProcTune.St();
            exe = st.Path;
            Text = ruleEdit != null ? "Edit automatic rule — " + ruleEdit.Proc : pm ? "Preset — " + (editing.Name ?? "") : "Configure process — " + (targets.Count == 1 ? p0.Name + ".exe" : targets.Count + " processes");
            Size = new Size(640, 610); StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false;
            Panel body = new Panel(); body.Dock = DockStyle.Fill; Controls.Add(body);
            tip.InitialDelay = 300; tip.AutoPopDelay = 9000;
            int y = 6;
            if (ruleEdit != null)
            {
                PictureBox pic = new PictureBox(); pic.SetBounds(8, y + 4, 32, 32); pic.SizeMode = PictureBoxSizeMode.Zoom; pic.BackColor = Color.Transparent;
                try { string ep = RuleExe(ruleEdit.Proc); if (ep.Length > 0) using (Icon ic = Icon.ExtractAssociatedIcon(ep)) pic.Image = ic.ToBitmap(); } catch (Exception) { }
                if (pic.Image == null) pic.Image = AppIcons.Letter(ruleEdit.Proc.Length > 0 ? ruleEdit.Proc : "?", 32);
                body.Controls.Add(pic);
                UI.Lbl(body, "Process:", 48, y + 4, Xp.UiBold);
                txName = UI.Txt(body, 116, y, 200, ruleEdit.Proc);
                UI.Btn(body, "Choose .exe...", 322, y - 1, 104, delegate
                {
                    using (OpenFileDialog od = new OpenFileDialog())
                    {
                        od.Filter = "Programs (*.exe)|*.exe";
                        if (od.ShowDialog(this) == DialogResult.OK) txName.Text = Path.GetFileName(od.FileName);
                    }
                });
                chkRule = UI.Opt(body, "Rule enabled", 440, y + 2, 150, false); chkRule.Font = Xp.UiBold; chkRule.Checked = ruleEdit.On;
                y += 30;
                UI.Lbl(body, "Base:", 48, y + 4, Xp.UiBold);
                ComboBox cbBase = new ComboBox(); cbBase.DropDownStyle = ComboBoxStyle.DropDownList; cbBase.Font = Xp.Ui; cbBase.SetBounds(116, y, 200, 22);
                cbBase.Items.Add("— load from a preset —");
                List<AffPreset> pres = new List<AffPreset>(); lock (AffStore.Lk) pres.AddRange(AffStore.Presets);
                foreach (AffPreset a in pres) cbBase.Items.Add(a.Name);
                cbBase.SelectedIndex = 0; body.Controls.Add(cbBase);
                cbBase.SelectedIndexChanged += delegate { int i = cbBase.SelectedIndex - 1; if (i >= 0 && i < pres.Count) SetUi(pres[i]); };
                UI.Lbl(body, "(optional: copies a preset's settings)", 322, y + 4, Xp.Ui, Xp.Dim);
                y += 28;
                Label info = UI.Lbl(body, "Last applied: " + (ruleEdit.Last == DateTime.MinValue ? "—" : ruleEdit.Last.ToString("MMM d HH:mm", CultureInfo.InvariantCulture)) + " · the settings below belong to this rule only (they don't show in the preset list).", 8, y, Xp.Ui, Xp.Dim);
                info.AutoSize = false; info.SetBounds(8, y, 608, 16);
                y += 22;
            }
            else if (pm)
            {
                UI.Lbl(body, "Preset name:", 8, y + 4, Xp.UiBold);
                txName = UI.Txt(body, 116, y, 300, editing.Name ?? ""); y += 32;
            }
            else
            {
                PictureBox pic = new PictureBox(); pic.SetBounds(8, y, 32, 32); pic.SizeMode = PictureBoxSizeMode.Zoom; pic.BackColor = Color.Transparent;
                try { if (exe.Length > 0) using (Icon ic = Icon.ExtractAssociatedIcon(exe)) pic.Image = ic.ToBitmap(); } catch (Exception) { }
                if (pic.Image == null) pic.Image = AppIcons.Letter(p0.Name.Length > 0 ? p0.Name : "?", 32);
                body.Controls.Add(pic);
                Label n = UI.Lbl(body, p0.Name + ".exe", 48, y, new Font(Xp.UiBold.FontFamily, Xp.UiBold.Size + 2f, FontStyle.Bold));
                UI.Lbl(body, "PID " + p0.Pid + (targets.Count > 1 ? "  (+" + (targets.Count - 1) + ")" : ""), n.Right + 8, y + 3, Xp.Ui, Xp.Dim);
                Label path = UI.Lbl(body, exe, 48, y + 19, Xp.Ui, Xp.Dim); path.AutoSize = false; path.AutoEllipsis = true; path.SetBounds(48, y + 19, 420, 15);
                Label use = UI.Lbl(body, "CPU " + p0.Cpu.ToString("0.0") + "%  ·  GPU " + (p0.Gpu < 0 ? "-" : p0.Gpu.ToString("0") + "%") + "\nRAM " + (p0.Mem >> 20).ToString("N0") + " MB", 470, y, Xp.Ui, Xp.Text);
                use.AutoSize = false; use.SetBounds(470, y, 150, 32); use.TextAlign = ContentAlignment.TopRight;
                y += 40;
                int same = 0; foreach (ProcRow r in all) if (string.Equals(r.Name, p0.Name, StringComparison.OrdinalIgnoreCase)) same++;
                chkSame = UI.Opt(body, "Also apply to the other processes \"" + p0.Name + "\" (" + same + ")", 8, y, 500, false);
                chkSame.Checked = same > 1; chkSame.Enabled = same > 1; y += 24;
            }
            XpTabStrip tabs = new XpTabStrip(); tabs.Tabs = new string[] { "Cores", "Priorities", "GPU" }; tabs.SetBounds(8, y, 608, 24); body.Controls.Add(tabs); y += 24;
            pages = new Panel[3];
            for (int i = 0; i < 3; i++)
            {
                Panel pg = new Panel(); pg.SetBounds(8, y, 608, 372); pg.BackColor = Xp.EditBg; pg.BorderStyle = BorderStyle.FixedSingle; pg.AutoScroll = i == 0; pg.Visible = i == 0;
                body.Controls.Add(pg); pages[i] = pg;
            }
            tabs.Changed += delegate { for (int i = 0; i < 3; i++) pages[i].Visible = i == tabs.Sel; };
            y += 378;
            BuildCores(pages[0], pm ? (CpuTopo.Dec(editing.Sel) ?? CpuTopo.All()) : (st.Sel ?? CpuTopo.All()));
            BuildPrio(pages[1], pm ? editing : null, st);
            BuildGpu(pages[2], pm ? editing : null, st, p0);
            if (ruleEdit != null)
            {
                UI.Btn(body, "Test now (apply to running)", 8, y, 210, delegate { TestRule(); });
                UI.Btn(body, "Save rule", 424, y, 100, delegate { SaveRule(); }).Font = Xp.UiBold;
                UI.Btn(body, "Cancel", 530, y, 86, delegate { Close(); });
            }
            else if (!pm)
            {
                ruleExisted = AffStore.RuleFor(p0.Name) != null;
                chkRule = UI.Opt(body, "Apply every time " + p0.Name + ".exe opens (saves an automatic rule only)", 8, y, 560, false);
                chkRule.Checked = ruleOn || ruleExisted; y += 26;
                UI.Btn(body, "Save as preset...", 8, y, 140, delegate { SaveAsPreset(); });
                UI.Btn(body, "Restore defaults", 154, y, 120, delegate { Restore(); });
                UI.Btn(body, "Apply", 438, y, 86, delegate { Apply(); });
                UI.Btn(body, "Close", 530, y, 86, delegate { Close(); });
            }
            else
            {
                UI.Btn(body, "Save", 438, y, 86, delegate { SavePreset(); });
                UI.Btn(body, "Cancel", 530, y, 86, delegate { Close(); });
            }
            Height = y + 30 + TB + 12;
            if (!pm) { tm.Interval = 1500; tm.Tick += delegate { GpuTick(); }; tm.Start(); GpuTick(); }
            FormClosed += delegate { tm.Stop(); };
        }

        // ---------- aba Nucleos ----------
        void BuildCores(Panel pg, bool[] sel)
        {
            cpu = new XpOption[CpuTopo.Count];
            int y = 8;
            Func<CpuTopo.CoreI, string> kindOf = delegate(CpuTopo.CoreI c)
            {
                CpuTopo.Lp f = c.Lps.Count > 0 ? c.Lps[0] : null; if (f == null) return "";
                if (CpuTopo.Hybrid) return f.P ? "P" : f.E ? "E" : "LP";
                if (CpuTopo.X3D) return f.V ? "V" : "N";
                return "N";
            };
            string[] order = CpuTopo.Hybrid ? new string[] { "P", "E", "LP" } : CpuTopo.X3D ? new string[] { "V", "N" } : new string[] { "N" };
            for (int grp = 0; grp < CpuTopo.Groups; grp++)
                foreach (string k in order)
                {
                    List<CpuTopo.CoreI> cs = new List<CpuTopo.CoreI>();
                    foreach (CpuTopo.CoreI c in CpuTopo.Cores) if (c.Group == grp && c.Lps.Count > 0 && kindOf(c) == k) cs.Add(c);
                    if (cs.Count == 0) continue;
                    Color col = k == "P" ? Color.FromArgb(47, 111, 214) : k == "E" ? Color.FromArgb(46, 154, 72) : k == "LP" ? Color.FromArgb(130, 130, 130) : k == "V" ? Color.FromArgb(140, 70, 200) : Xp.GroupText;
                    bool smt = false; foreach (CpuTopo.CoreI c in cs) if (c.Lps.Count > 1) smt = true;
                    string title = k == "P" ? "P-cores" : k == "E" ? "E-cores" : k == "LP" ? "LP E-cores" : k == "V" ? "3D V-Cache CCD" : (CpuTopo.X3D ? "Other CCD" : "Cores");
                    string sub = k == "P" ? "performance" : k == "E" ? "efficiency" : k == "LP" ? "low power, outside the main L3" : k == "V" ? "L3 " + CpuTopo.VMB + " MB" : "";
                    sub += (sub.Length > 0 ? ", " : "") + (smt ? "2 threads per core" : "1 thread per core");
                    if (CpuTopo.Groups > 1) title = "Group " + grp + " — " + title;
                    Label h = UI.Lbl(pg, title, 8, y, Xp.UiBold, col);
                    UI.Lbl(pg, "— " + sub, h.Right + 4, y, Xp.Ui, Xp.Dim);
                    y += 20;
                    int x = 8, rowH = 0;
                    foreach (CpuTopo.CoreI c in cs)
                    {
                        int bh = 18 + c.Lps.Count * 20;
                        if (x + 92 > 590) { x = 8; y += rowH + 6; rowH = 0; }
                        CoreBox b = new CoreBox(); b.Kind = col; b.SetBounds(x, y, 90, bh); pg.Controls.Add(b);
                        UI.Lbl(b, (k == "P" ? "P-core " : k == "E" ? "E-core " : k == "LP" ? "LP E " : "Core ") + c.Idx, 8, 2, Xp.Ui, Xp.Dim);
                        for (int i = 0; i < c.Lps.Count; i++)
                        {
                            CpuTopo.Lp l = c.Lps[i];
                            XpOption o = UI.Opt(b, "CPU " + l.Idx, 8, 18 + i * 20, 78, false); o.BackColor = Xp.EditBg;
                            o.Checked = sel != null && l.Idx < sel.Length && sel[l.Idx];
                            o.CheckedChanged += delegate { Count(); };
                            tip.SetToolTip(o, "CPU " + l.Idx + (CpuTopo.Groups > 1 ? " (" + "group " + l.Group + ", " + l.Num + ")" : "") + " - " + (l.First ? "1st thread" : "2nd thread") + (CpuTopo.Kind(l).Length > 0 ? " - " + CpuTopo.Kind(l) : ""));
                            cpu[l.Idx] = o;
                        }
                        x += 96; rowH = Math.Max(rowH, bh);
                    }
                    y += rowH + 10;
                }
            for (int i = 0; i < cpu.Length; i++) if (cpu[i] == null) { cpu[i] = new XpOption(); cpu[i].Checked = sel == null || sel[i]; }
            // atalhos: so os que valem para este processador
            List<KeyValuePair<string, Func<CpuTopo.Lp, bool>>> sc = new List<KeyValuePair<string, Func<CpuTopo.Lp, bool>>>();
            sc.Add(new KeyValuePair<string, Func<CpuTopo.Lp, bool>>("All", delegate(CpuTopo.Lp l) { return true; }));
            sc.Add(new KeyValuePair<string, Func<CpuTopo.Lp, bool>>("None", delegate(CpuTopo.Lp l) { return false; }));
            sc.Add(new KeyValuePair<string, Func<CpuTopo.Lp, bool>>("Invert", null));
            bool anySmt = false; foreach (CpuTopo.Lp l in CpuTopo.Lps) if (!l.First) anySmt = true;
            if (anySmt)
            {
                sc.Add(new KeyValuePair<string, Func<CpuTopo.Lp, bool>>("Physical", delegate(CpuTopo.Lp l) { return l.First; }));
                sc.Add(new KeyValuePair<string, Func<CpuTopo.Lp, bool>>("2nd thread", delegate(CpuTopo.Lp l) { return !l.First; }));
            }
            if (CpuTopo.Hybrid)
            {
                bool pht = false, lp = false; foreach (CpuTopo.Lp l in CpuTopo.Lps) { if (l.P && !l.First) pht = true; if (l.LpE) lp = true; }
                sc.Add(new KeyValuePair<string, Func<CpuTopo.Lp, bool>>("P-cores", delegate(CpuTopo.Lp l) { return l.P && l.First; }));
                if (pht) sc.Add(new KeyValuePair<string, Func<CpuTopo.Lp, bool>>("P-cores + HT", delegate(CpuTopo.Lp l) { return l.P; }));
                sc.Add(new KeyValuePair<string, Func<CpuTopo.Lp, bool>>("E-cores", delegate(CpuTopo.Lp l) { return l.E; }));
                if (lp) sc.Add(new KeyValuePair<string, Func<CpuTopo.Lp, bool>>("LP E-cores", delegate(CpuTopo.Lp l) { return l.LpE; }));
            }
            if (CpuTopo.X3D)
            {
                sc.Add(new KeyValuePair<string, Func<CpuTopo.Lp, bool>>("V-Cache (physical)", delegate(CpuTopo.Lp l) { return l.V && l.First; }));
                if (anySmt) sc.Add(new KeyValuePair<string, Func<CpuTopo.Lp, bool>>("V-Cache (physical + threads)", delegate(CpuTopo.Lp l) { return l.V; }));
            }
            int bx = 8;
            foreach (KeyValuePair<string, Func<CpuTopo.Lp, bool>> s in sc)
            {
                Func<CpuTopo.Lp, bool> f = s.Value;
                int w = TextRenderer.MeasureText(s.Key, Xp.Ui).Width + 18;
                if (bx + w > 590) { bx = 8; y += 28; }
                UI.Btn(pg, s.Key, bx, y, w, delegate
                {
                    foreach (CpuTopo.Lp l in CpuTopo.Lps) cpu[l.Idx].Checked = f == null ? !cpu[l.Idx].Checked : f(l);
                    Count();
                });
                bx += w + 4;
            }
            y += 32;
            lblCnt = UI.Lbl(pg, "", 8, y, Xp.UiBold, Xp.GroupText);
            Label pad = UI.Lbl(pg, " ", 8, y + 18); pad.Height = 6;
            Count();
        }
        bool[] CpuSel() { bool[] s = new bool[cpu.Length]; for (int i = 0; i < s.Length; i++) s[i] = cpu[i].Checked; return s; }
        void Count() { if (lblCnt != null) lblCnt.Text = CpuTopo.Bits(CpuSel()) + " of " + CpuTopo.Count + " CPUs checked"; }

        // ---------- aba Prioridades ----------
        ComboBox Combo(Panel pg, string[] items, int x, int y)
        {
            ComboBox c = new ComboBox(); c.DropDownStyle = ComboBoxStyle.DropDownList; c.Font = Xp.Ui; c.SetBounds(x, y, 180, 22);
            foreach (string s in items) c.Items.Add(s);
            pg.Controls.Add(c); return c;
        }
        Label Desc(Panel pg, string t, int x, int y, int w, int h) { Label l = UI.Lbl(pg, t, x, y, Xp.Ui, Xp.Dim); l.AutoSize = false; l.SetBounds(x, y, w, h); return l; }
        void BuildPrio(Panel pg, AffPreset p, ProcTune.St st)
        {
            int y = 12;
            UI.Lbl(pg, "CPU priority", 10, y + 3, Xp.UiBold);
            cbCpu = Combo(pg, ProcTune.PrioNames, 210, y);
            Desc(pg, "Who Windows serves first when the CPU is busy. \"Realtime\" is not offered (it can freeze the PC).", 210, y + 26, 380, 30);
            y += 66;
            UI.Lbl(pg, "Memory priority (RAM)", 10, y + 3, Xp.UiBold);
            cbMem = Combo(pg, ProcTune.MemNames, 210, y);
            Desc(pg, "When RAM fills up, Windows first pages out the programs with lower priority. Low = this program gives up RAM before the others.", 210, y + 26, 380, 30);
            y += 66;
            UI.Lbl(pg, "Disk priority (I/O)", 10, y + 3, Xp.UiBold);
            cbIo = Combo(pg, ProcTune.IoNames, 210, y);
            Desc(pg, "Order of reads and writes on the SSD/HDD. Low or Very low so downloads, backups and antivirus don't get in the way of the game.", 210, y + 26, 380, 30);
            y += 70;
            chkEco = UI.Opt(pg, "Efficiency mode (EcoQoS)", 10, y, 300, false); chkEco.Font = Xp.UiBold;
            Desc(pg, "Lower clocks, preferably on E-cores — same as Task Manager's \"Efficiency mode\". For background programs.", 28, y + 20, 560, 30);
            y += 56;
            chkBoost = UI.Opt(pg, "Dynamic priority boost", 10, y, 300, false); chkBoost.Font = Xp.UiBold;
            Desc(pg, "Windows gives a temporary boost when the window or process wakes up (Windows default: on).", 28, y + 20, 560, 30);
            if (p != null) { cbCpu.SelectedIndex = Clamp(p.Prio, 5); cbMem.SelectedIndex = Clamp(p.Mem, 5); cbIo.SelectedIndex = Clamp(p.Io, 3); chkEco.Checked = p.Eco == 1; ecoOff = p.Eco == 0 ? 0 : 2; chkBoost.Checked = p.Boost != 0; }
            else
            {
                cbCpu.SelectedIndex = st.Cpu >= 1 && st.Cpu <= 5 ? st.Cpu : 0;
                cbMem.SelectedIndex = st.Mem >= 1 && st.Mem <= 5 ? st.Mem : 0;
                cbIo.SelectedIndex = st.Io >= 0 && st.Io <= 2 ? st.Io + 1 : 0;
                ecoOff = st.Eco == 1 ? 0 : 2; chkEco.Checked = st.Eco == 1; chkBoost.Checked = st.Boost != 0;
            }
        }
        static int Clamp(int v, int max) { return v < 0 ? 0 : v > max ? 0 : v; }

        // ---------- aba GPU ----------
        void BuildGpu(Panel pg, AffPreset p, ProcTune.St st, ProcRow p0)
        {
            string[] gn = GpuPref.Names();
            int y = 10;
            UI.Lbl(pg, "Graphics card used by this program", 10, y, Xp.UiBold, Xp.GroupText); y += 22;
            rbPref = new XpOption[4];
            int now = p != null ? p.GPref : GpuPref.Get(exe);
            string[] opts = { "Let Windows decide", "Power saving" + (gn[1].Length > 0 ? " — " + gn[1] : ""), "High performance" + (gn[2].Length > 0 ? " — " + gn[2] : ""), "Don't change" };
            for (int i = 0; i < 4; i++)
            {
                if (i == 3 && p == null && now >= 0) continue;   // v1.75: com uma placa especifica escolhida no Windows, aparece (marcado) o "nao mudar"
                rbPref[i] = UI.Opt(pg, opts[i], 18, y, 560, true); y += 22;
            }
            int cur = now < 0 ? 3 : now;
            if (cur > 3 || rbPref[cur] == null) cur = 0;
            rbPref[cur].Checked = true;
            Desc(pg, "Same option as Settings › System › Display › Graphics. Takes effect the next time the program starts.", 18, y + 2, 570, 30);
            y += 40;
            UI.Lbl(pg, "GPU priority", 10, y, Xp.UiBold, Xp.GroupText); y += 22;
            cbGpu = Combo(pg, ProcTune.PrioNames, 18, y);
            cbGpu.SelectedIndex = p != null ? Clamp(p.GPrio, 5) : (st.Gpu >= 1 && st.Gpu <= 5 ? st.Gpu : 0);
            Desc(pg, "When two programs use the GPU at the same time (e.g. game + OBS recording), the GPU serves the higher-priority program first.", 18, y + 28, 570, 30);
            y += 68;
            if (p0 == null) return;
            UI.Lbl(pg, "GPU usage now", 10, y, Xp.UiBold, Xp.GroupText); y += 22;
            bars = new XpProgress[4]; barTxt = new Label[4];
            for (int i = 0; i < 4; i++)
            {
                UI.Lbl(pg, EngName[i], 18, y);
                bars[i] = new XpProgress(); bars[i].SetBounds(150, y + 2, 380, 12); pg.Controls.Add(bars[i]);
                barTxt[i] = UI.Lbl(pg, "0%", 540, y); y += 20;
            }
            lblVram = UI.Lbl(pg, "", 18, y + 4, Xp.Ui, Xp.Text);
        }
        void GpuTick()
        {
            if (bars == null || targets.Count == 0) return;
            HashSet<int> pids = new HashSet<int>(); foreach (ProcRow r in targets) pids.Add(r.Pid);
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                Dictionary<int, ProcGpu.Use> u = ProcGpu.Sample();
                float[] v = new float[4]; long ded = 0, sh = 0;
                foreach (KeyValuePair<int, ProcGpu.Use> kv in u)
                {
                    if (!pids.Contains(kv.Key)) continue;
                    for (int i = 0; i < 4; i++) { float x; if (kv.Value.Eng.TryGetValue(Eng[i], out x)) v[i] += x; }
                    ded += kv.Value.DedMB; sh += kv.Value.ShMB;
                }
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (IsDisposed) return;
                        for (int i = 0; i < 4; i++) { bars[i].Value = (int)Math.Round(Math.Min(100, v[i])); barTxt[i].Text = Math.Round(Math.Min(100, v[i])) + "%"; }
                        lblVram.Text = "Video memory of this program: " + (ded >= 1024 ? (ded / 1024.0).ToString("0.0") + " GB" : ded + " MB") + " dedicated · " + sh + " MB shared";
                    }));
                }
                catch (Exception) { }
            });
        }

        // ---------- aplicar / salvar ----------
        int ecoOff = 2;   // v1.75: caixa desmarcada = o Windows decide (0 desliga tambem a eficiencia automatica dele): 0 so se estava ligada aqui ou ja era 0
        AffPreset FromUi()
        {
            AffPreset a = new AffPreset();
            bool[] s = CpuSel(); a.Sel = CpuTopo.Bits(s) > 0 ? CpuTopo.Enc(s) : "";
            a.Prio = cbCpu.SelectedIndex; a.Mem = cbMem.SelectedIndex; a.Io = cbIo.SelectedIndex; a.GPrio = cbGpu.SelectedIndex;
            a.Eco = chkEco.Checked ? 1 : ecoOff; a.Boost = chkBoost.Checked ? 1 : 0;
            a.GPref = -1; for (int i = 0; i < 3; i++) if (rbPref[i] != null && rbPref[i].Checked) a.GPref = i;
            return a;
        }
        List<ProcRow> AllTargets()
        {
            List<ProcRow> l = new List<ProcRow>(targets);
            if (chkSame != null && chkSame.Checked)
            {
                HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase); HashSet<int> have = new HashSet<int>();
                foreach (ProcRow r in targets) { names.Add(r.Name); have.Add(r.Pid); }
                foreach (ProcRow r in all) if (names.Contains(r.Name) && have.Add(r.Pid)) l.Add(r);
            }
            return l;
        }
        bool Run(AffPreset a)
        {
            // v1.75: confere os nucleos do que vai ser aplicado, e quem chamou nao fecha a janela (perdia o que foi escolhido e ainda mexia na regra)
            if (CpuTopo.Bits(CpuTopo.Dec(a.Sel)) == 0) { MessageBox.Show(this, "Check at least one CPU on the Cores tab.", "BunoTunner"); return false; }
            int ok = 0, skip = 0, fail = 0; string err = "";
            foreach (ProcRow r in AllTargets())
            {
                if (AffStore.IsBlocked(r.Name)) { skip++; continue; }
                string e = ProcTune.Apply(r.Pid, a);
                if (e == null) ok++; else { fail++; if (err.Length == 0) err = r.Name + ": " + e; }
            }
            Result = ok + " process(es) changed" + (skip > 0 ? ", " + skip + " system process(es) skipped" : "") + (fail > 0 ? ", " + fail + " failed (" + err + ")" : "") + ".";
            ResultErr = ok == 0;
            return true;
        }
        void Apply()
        {
            AffPreset a = FromUi();
            if (!Run(a)) return;
            if (chkRule != null && chkRule.Checked && targets.Count > 0)
            {
                // so a regra (com os proprios ajustes); nada vai para a lista de presets
                string pn = targets[0].Name + ".exe";
                AffRule rr = AffStore.RuleFor(pn);
                lock (AffStore.Lk)
                {
                    if (rr == null) { rr = new AffRule(); rr.Proc = pn; AffStore.Rules.Add(rr); }
                    AffPreset c = a.Clone(); c.Name = ""; c.Auto = false; rr.Cfg = c; rr.Preset = ""; rr.On = true;
                }
                AffStore.Save(); AffStore.RulesOn = true;
                Result += " " + (ruleExisted ? "Rule updated for" : "Rule created for") + " " + pn + ".";
            }
            else if (chkRule != null && !chkRule.Checked && ruleExisted && targets.Count > 0)
            {
                AffRule rr = AffStore.RuleFor(targets[0].Name);
                if (rr != null) { lock (AffStore.Lk) AffStore.Rules.Remove(rr); AffStore.Save(); Result += " Rule removed from " + rr.Proc + "."; }
            }
            DialogResult = DialogResult.OK; Close();
        }
        void Restore()
        {
            if (!Run(ProcTune.Defaults())) return;
            DialogResult = DialogResult.OK; Close();
        }
        // carrega os ajustes de um preset na tela (editor de regra: "Base")
        void SetUi(AffPreset a)
        {
            bool[] sel = CpuTopo.Dec(a.Sel) ?? CpuTopo.All();
            for (int i = 0; i < cpu.Length; i++) cpu[i].Checked = i < sel.Length && sel[i];
            Count();
            cbCpu.SelectedIndex = Clamp(a.Prio, 5); cbMem.SelectedIndex = Clamp(a.Mem, 5); cbIo.SelectedIndex = Clamp(a.Io, 3); cbGpu.SelectedIndex = Clamp(a.GPrio, 5);
            chkEco.Checked = a.Eco == 1; ecoOff = a.Eco == 0 ? 0 : 2; chkBoost.Checked = a.Boost != 0;
            int g = a.GPref < 0 || a.GPref > 2 ? 3 : a.GPref;
            if (rbPref[g] != null) rbPref[g].Checked = true;
        }
        AffPreset RuleUi() { AffPreset a = FromUi(); if (rbPref[3] != null && rbPref[3].Checked) a.GPref = -1; a.Name = ""; return a; }
        static string ProcName(string s)
        {
            s = (s ?? "").Trim().Trim('"'); try { s = Path.GetFileName(s); } catch (Exception) { }
            if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - 4);
            return s;
        }
        static string RuleExe(string proc)
        {
            string n = ProcName(proc); if (n.Length == 0) return "";
            Process[] ps = new Process[0];
            try { ps = Process.GetProcessesByName(n); } catch (Exception) { }
            string r = "";
            foreach (Process x in ps) { try { if (r.Length == 0) r = ProcTune.PathOf(x.Id); } catch (Exception) { } x.Dispose(); }
            return r;
        }
        void TestRule()
        {
            string n = ProcName(txName.Text);
            if (n.Length == 0) { MessageBox.Show(this, "Enter the process name (e.g. game.exe).", "BunoTunner"); return; }
            if (CpuTopo.Bits(CpuSel()) == 0) { MessageBox.Show(this, "Check at least one CPU on the Cores tab.", "BunoTunner"); return; }
            AffPreset a = RuleUi(); int ok = 0, fail = 0; string err = "";
            Process[] ps = new Process[0];
            try { ps = Process.GetProcessesByName(n); } catch (Exception) { }
            foreach (Process x in ps)
            {
                try { if (!AffStore.IsBlocked(n)) { string e = ProcTune.Apply(x.Id, a); if (e == null) ok++; else { fail++; if (err.Length == 0) err = e; } } } catch (Exception) { }
                x.Dispose();
            }
            MessageBox.Show(this, ps.Length == 0 ? "No process \"" + n + ".exe\" is running right now." : ok + " process(es) changed" + (fail > 0 ? ", " + fail + " failed (" + err + ")" : "") + ".", "BunoTunner");
        }
        void SaveRule()
        {
            string n = ProcName(txName.Text);
            if (n.Length == 0) { MessageBox.Show(this, "Enter the process name (e.g. game.exe).", "BunoTunner"); return; }
            if (AffStore.IsBlocked(n)) { MessageBox.Show(this, "System processes can't have a rule.", "BunoTunner"); return; }
            if (CpuTopo.Bits(CpuSel()) == 0) { MessageBox.Show(this, "Check at least one CPU on the Cores tab.", "BunoTunner"); return; }
            string pn = n + ".exe";
            AffRule other = AffStore.RuleFor(pn);
            if (other != null && other != ruleEdit) { MessageBox.Show(this, "There is already a rule for " + pn + ".", "BunoTunner"); return; }
            lock (AffStore.Lk) { ruleEdit.Proc = pn; ruleEdit.Cfg = RuleUi(); ruleEdit.Preset = ""; ruleEdit.On = chkRule.Checked; }
            AffStore.Save();
            DialogResult = DialogResult.OK; Close();
        }
        void SaveAsPreset()
        {
            string n = PromptForm.Ask(this, "Preset", "Preset name (e.g. Competitive game):", targets.Count > 0 ? targets[0].Name : "");
            if (string.IsNullOrEmpty(n)) return;
            AffPreset a = FromUi(); a.Name = Util.SemSep(n).Trim(); if (a.Name.Length == 0) return;   // v1.66: "~|~"/"~=~" no nome estragavam a lista salva
            lock (AffStore.Lk)
            {
                int i = -1; for (int k = 0; k < AffStore.Presets.Count; k++) if (AffStore.Presets[k].Name == a.Name) i = k;
                if (i >= 0) AffStore.Presets[i] = a; else AffStore.Presets.Add(a);
            }
            AffStore.Save();
            MessageBox.Show(this, "Preset saved: " + a.Name, "BunoTunner");
        }
        void SavePreset()
        {
            string n = Util.SemSep(txName.Text).Trim();   // v1.66: "~|~"/"~=~" no nome estragavam a lista salva
            if (n.Length == 0) { MessageBox.Show(this, "Give the preset a name.", "BunoTunner"); return; }
            if (CpuTopo.Bits(CpuSel()) == 0) { MessageBox.Show(this, "Check at least one CPU on the Cores tab.", "BunoTunner"); return; }
            AffPreset a = FromUi(); a.Name = n;
            if (rbPref[3] != null && rbPref[3].Checked) a.GPref = -1;
            lock (AffStore.Lk)
            {
                int i = AffStore.Presets.IndexOf(editing);
                if (i < 0 || editing.Auto) { i = -1; for (int k = 0; k < AffStore.Presets.Count; k++) if (AffStore.Presets[k].Name == n && !AffStore.Presets[k].Auto) i = k; }
                if (i >= 0) { string old = AffStore.Presets[i].Name; AffStore.Presets[i] = a; if (old != n) foreach (AffRule r in AffStore.Rules) if (r.Preset == old) r.Preset = n; }
                else AffStore.Presets.Add(a);
            }
            AffStore.Save();
            DialogResult = DialogResult.OK; Close();
        }
    }

    // presets (com tudo: nucleos, CPU, RAM, disco, GPU) e regras automaticas
    class PresetsForm : XpForm
    {
        ListView lvPre = new XpList(), lvRule = new XpList(); XpOption chkOn;
        public PresetsForm()
        {
            Text = "Presets and automatic rules"; Size = new Size(680, 560); StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false;
            Panel body = new Panel(); body.Dock = DockStyle.Fill; Controls.Add(body);
            XpGroup g1 = new XpGroup(); g1.Title = "Presets"; g1.SetBounds(8, 6, 648, 250); body.Controls.Add(g1);
            lvPre.SetBounds(10, 22, 628, 180); lvPre.View = View.Details; lvPre.FullRowSelect = true; lvPre.GridLines = true; lvPre.MultiSelect = false; lvPre.HideSelection = false; lvPre.BackColor = Xp.EditBg; lvPre.Font = Xp.Ui;
            lvPre.Columns.Add("Name", 170); lvPre.Columns.Add("Cores", 110); lvPre.Columns.Add("CPU", 70); lvPre.Columns.Add("RAM", 70); lvPre.Columns.Add("Disk", 70); lvPre.Columns.Add("GPU", 66); lvPre.Columns.Add("GPU prio.", 70);
            lvPre.DoubleClick += delegate { Edit(); };
            g1.Controls.Add(lvPre);
            UI.Btn(g1, "New...", 10, 210, 70, delegate { New(); });
            UI.Btn(g1, "Edit...", 84, 210, 70, delegate { Edit(); });
            UI.Btn(g1, "Duplicate", 158, 210, 70, delegate { Dup(); });
            UI.Btn(g1, "Delete", 232, 210, 70, delegate { Del(); });
            UI.Lbl(g1, "⚙ = automatic (calculated for this processor)", 310, 215, Xp.Ui, Xp.Dim);
            XpGroup g2 = new XpGroup(); g2.Title = "Automatic rules"; g2.SetBounds(8, 264, 648, 214); body.Controls.Add(g2);
            chkOn = UI.Opt(g2, "Apply the rules automatically (when the process starts)", 10, 22, 500, false);
            chkOn.Checked = AffStore.RulesOn; chkOn.CheckedChanged += delegate { AffStore.RulesOn = chkOn.Checked; };
            lvRule.SetBounds(10, 46, 628, 128); lvRule.View = View.Details; lvRule.FullRowSelect = true; lvRule.GridLines = true; lvRule.CheckBoxes = true; lvRule.MultiSelect = false; lvRule.HideSelection = false; lvRule.BackColor = Xp.EditBg; lvRule.Font = Xp.Ui;
            lvRule.Columns.Add("Process", 150); lvRule.Columns.Add("Rule settings", 340); lvRule.Columns.Add("Last time", 110);
            lvRule.ItemChecked += delegate(object o, ItemCheckedEventArgs e) { AffRule r = e.Item.Tag as AffRule; if (r != null && r.On != e.Item.Checked) { r.On = e.Item.Checked; AffStore.Save(); } };
            lvRule.DoubleClick += delegate { EditRule(); };
            g2.Controls.Add(lvRule);
            UI.Btn(g2, "Edit...", 10, 180, 80, delegate { EditRule(); });
            UI.Btn(g2, "Remove", 94, 180, 80, delegate { DelRule(); });
            Label hint = UI.Lbl(g2, "New rule: right-click a process › Configure › \"Apply every time it opens\"", 182, 185, Xp.Ui, Xp.Dim);
            hint.AutoSize = false; hint.SetBounds(182, 185, 456, 16); hint.TextAlign = ContentAlignment.TopRight;
            ContextMenuStrip rm = new ContextMenuStrip();
            ToolStripMenuItem rEdit = new ToolStripMenuItem("Edit rule...", null, delegate { EditRule(); }); rEdit.Font = new Font(rm.Font, FontStyle.Bold);
            ToolStripMenuItem rOn = new ToolStripMenuItem("Enabled", null, delegate { AffRule r = SelRule(); if (r == null) return; r.On = !r.On; AffStore.Save(); ShowAll(); });
            rm.Items.Add(rEdit); rm.Items.Add(rOn);
            rm.Items.Add(new ToolStripMenuItem("Apply now to running processes", null, delegate { RunRule(); }));
            rm.Items.Add(new ToolStripSeparator());
            rm.Items.Add(new ToolStripMenuItem("Save as preset...", null, delegate { RuleToPreset(); }));
            rm.Items.Add(new ToolStripSeparator());
            rm.Items.Add(new ToolStripMenuItem("Remove", null, delegate { DelRule(); }));
            rm.Opening += delegate(object o, System.ComponentModel.CancelEventArgs e) { AffRule r = SelRule(); if (r == null) { e.Cancel = true; return; } rOn.Checked = r.On; };
            lvRule.ContextMenuStrip = rm;
            UI.Btn(body, "Close", 570, 486, 86, delegate { Close(); });
            Height = 486 + 30 + TB + 12;
            ShowAll();
        }
        static string Lv(string[] names, int i) { return i >= 1 && i < names.Length ? names[i] : "—"; }
        void ShowAll()
        {
            string sel = lvPre.SelectedItems.Count > 0 ? ((AffPreset)lvPre.SelectedItems[0].Tag).Name : null;
            lvPre.BeginUpdate(); lvPre.Items.Clear();
            lock (AffStore.Lk)
                foreach (AffPreset a in AffStore.Presets)
                {
                    string gp = a.GPref == 0 ? "Windows decides" : a.GPref == 1 ? "Power saving" : a.GPref == 2 ? "High perf." : "—";
                    ListViewItem it = new ListViewItem(new string[] { (a.Auto ? "⚙ " : "") + a.Name, CpuTopo.Ranges(CpuTopo.Dec(a.Sel)), Lv(ProcTune.PrioNames, a.Prio), Lv(ProcTune.MemNames, a.Mem), Lv(ProcTune.IoNames, a.Io), gp, Lv(ProcTune.PrioNames, a.GPrio) });
                    it.Tag = a; lvPre.Items.Add(it); if (a.Name == sel) it.Selected = true;
                }
            lvPre.EndUpdate();
            lvRule.BeginUpdate(); lvRule.Items.Clear();
            lock (AffStore.Lk)
                foreach (AffRule r in AffStore.Rules)
                {
                    ListViewItem it = new ListViewItem(new string[] { r.Proc, AffStore.Summary(AffStore.CfgOf(r)), r.Last == DateTime.MinValue ? "—" : (r.Last.Date == DateTime.Today ? "today " + r.Last.ToString("HH:mm") : r.Last.ToString("MMM d HH:mm", CultureInfo.InvariantCulture)) });
                    it.Tag = r; it.Checked = r.On; lvRule.Items.Add(it);
                }
            lvRule.EndUpdate();
        }
        AffPreset SelPre() { return lvPre.SelectedItems.Count > 0 ? (AffPreset)lvPre.SelectedItems[0].Tag : null; }
        void Open(AffPreset a)
        {
            using (ProcConfigForm f = new ProcConfigForm(null, null, a, false)) f.ShowDialog(this);
            ShowAll();
        }
        void New() { AffPreset a = new AffPreset(); a.Name = "New preset"; a.Sel = CpuTopo.Enc(CpuTopo.All()); a.GPref = -1; Open(a); }
        void Edit() { AffPreset a = SelPre(); if (a == null) return; if (a.Auto) { a = a.Clone(); a.Auto = false; a.Name = a.Name.Replace("Auto: ", ""); } Open(a); }
        void Dup()
        {
            AffPreset a = SelPre(); if (a == null) return;
            AffPreset c = a.Clone(); c.Auto = false; c.Name = a.Name.Replace("Auto: ", "") + " (copy)";
            lock (AffStore.Lk) AffStore.Presets.Add(c);
            AffStore.Save(); ShowAll();
        }
        void Del()
        {
            AffPreset a = SelPre(); if (a == null) return;
            if (a.Auto) { MessageBox.Show(this, "Automatic presets cannot be deleted.", "BunoTunner"); return; }
            lock (AffStore.Lk) AffStore.Presets.Remove(a);
            AffStore.Save(); ShowAll();
        }
        AffRule SelRule() { return lvRule.SelectedItems.Count > 0 ? lvRule.SelectedItems[0].Tag as AffRule : null; }
        // abre o editor completo da regra (nucleos, prioridades e GPU)
        void EditRule()
        {
            AffRule r = SelRule(); if (r == null) return;
            using (ProcConfigForm f = new ProcConfigForm(r)) f.ShowDialog(this);
            ShowAll();
        }
        void RunRule()
        {
            AffRule r = SelRule(); if (r == null) return;
            AffPreset a = AffStore.CfgOf(r); if (a == null) { MessageBox.Show(this, "This rule has no settings. Use Edit.", "BunoTunner"); return; }
            string n = r.Proc; if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - 4);
            int ok = 0; Process[] ps = new Process[0];
            try { ps = Process.GetProcessesByName(n); } catch (Exception) { }
            foreach (Process x in ps) { try { if (!AffStore.IsBlocked(n) && ProcTune.Apply(x.Id, a) == null) ok++; } catch (Exception) { } x.Dispose(); }
            if (ok > 0) { r.Last = DateTime.Now; ShowAll(); }
            MessageBox.Show(this, ps.Length == 0 ? "No process \"" + r.Proc + "\" is running right now." : ok + " process(es) changed" + ".", "BunoTunner");
        }
        void RuleToPreset()
        {
            AffRule r = SelRule(); if (r == null) return;
            AffPreset a = AffStore.CfgOf(r); if (a == null) return;
            string n = PromptForm.Ask(this, "Preset", "Preset name (e.g. Competitive game):", r.Proc.Replace(".exe", ""));
            if (string.IsNullOrEmpty(n)) return;
            AffPreset c = a.Clone(); c.Name = Util.SemSep(n).Trim(); c.Auto = false; if (c.Name.Length == 0) return;   // v1.66
            lock (AffStore.Lk)
            {
                int i = -1; for (int k = 0; k < AffStore.Presets.Count; k++) if (AffStore.Presets[k].Name == c.Name && !AffStore.Presets[k].Auto) i = k;
                if (i >= 0) AffStore.Presets[i] = c; else AffStore.Presets.Add(c);
            }
            AffStore.Save(); ShowAll();
        }
        void DelRule()
        {
            AffRule r = SelRule(); if (r == null) return;
            lock (AffStore.Lk) AffStore.Rules.Remove(r);
            AffStore.Save(); ShowAll();
        }
    }
}
