// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Memoria RAM: modulos e timings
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
    //  Identificacao da CPU, banco de voltagens e utilitarios
    // ------------------------------------------------------------------
    static class CpuId
    {
        public static string Name = "", Vendor = "", Socket = "";
        public static int Cores, Threads, Family, Model;
        static CpuId()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                {
                    if (k != null)
                    {
                        Name = Convert.ToString(k.GetValue("ProcessorNameString")).Trim();
                        string v = Convert.ToString(k.GetValue("VendorIdentifier"));
                        Match fm = Regex.Match(Convert.ToString(k.GetValue("Identifier")), @"Family\s+(\d+)\s+Model\s+(\d+)", RegexOptions.IgnoreCase);
                        if (fm.Success) { Family = int.Parse(fm.Groups[1].Value); Model = int.Parse(fm.Groups[2].Value); }
                        Vendor = Brands.Cpu(v, Name);   // AMD, Intel, Hygon, Zhaoxin, VIA, Loongson
                    }
                }
            }
            catch (Exception) { }
            Threads = Environment.ProcessorCount;
        }
        public static bool Amd { get { return Vendor == "AMD" || Vendor == "Hygon"; } }   // Hygon (Dhyana) usa a mesma base do Zen

        // AM4 / AM5 / soquete Intel / mobile
        public static string Platform()
        {
            string s = (Socket ?? "").ToUpper();
            if (Amd)
            {
                if (s.Contains("AM5")) return "AM5";
                if (s.Contains("AM4")) return "AM4";
                int i = Name.IndexOf("Ryzen", StringComparison.OrdinalIgnoreCase);
                if (i >= 0)
                {
                    int j = i + 5;
                    while (j < Name.Length && !char.IsDigit(Name[j])) j++;
                    // pula o "3/5/7/9" do nivel e procura o numero do modelo (4 digitos)
                    j++;
                    while (j < Name.Length && !char.IsDigit(Name[j])) j++;
                    if (j < Name.Length)
                    {
                        char d = Name[j];
                        bool mobile = Name.IndexOf(" U", StringComparison.Ordinal) >= 0 || Name.IndexOf("HS", StringComparison.Ordinal) >= 0 ||
                                      Name.IndexOf("HX", StringComparison.Ordinal) >= 0 || Name.EndsWith("H") || Name.IndexOf("Mobile", StringComparison.OrdinalIgnoreCase) >= 0;
                        if (mobile) return "Mobile (soldered)";
                        if (d >= '1' && d <= '5') return "AM4";
                        if (d >= '7' && d <= '9') return "AM5";
                    }
                }
                return s.Length > 0 ? s : "AMD (platform not identified)";
            }
            return s.Length > 0 ? s : (Vendor == "Intel" ? "Intel (socket not identified)" : "Unknown");
        }
        public static int CoMin { get { return Platform() == "AM5" ? -50 : -30; } }
        public static int CoMax { get { return 30; } }
    }

    static class Proc
    {
        // v1.59: abre um programa, pasta ou site e libera o objeto do processo na hora (antes ficava preso ate o coletor de lixo)
        public static void Open(string file) { Process p = Process.Start(file); if (p != null) p.Dispose(); }
        public static void Open(string file, string args) { Process p = Process.Start(file, args); if (p != null) p.Dispose(); }
        public static void Open(ProcessStartInfo psi) { Process p = Process.Start(psi); if (p != null) p.Dispose(); }
        // roda um programa e devolve a saida (stdout + stderr) e o codigo de saida
        // v1.66: a saida e lida em segundo plano (igual ao XFastRam.Run2). Antes o ReadToEnd vinha ANTES do WaitForExit: comando travado
        // (PowerShell/WMI/schtasks...) deixava a acao em "Aguarde" para sempre e o stderr cheio (>4 KB) travava o programa chamado
        public static string Run(string exe, string args, int timeoutMs, out int code)
        {
            code = -1;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(exe, args);
                psi.UseShellExecute = false; psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true; psi.RedirectStandardError = true;
                StringBuilder so = new StringBuilder(), se = new StringBuilder();
                System.Threading.ManualResetEvent fo = new System.Threading.ManualResetEvent(false), fe = new System.Threading.ManualResetEvent(false);
                try
                {
                    using (Process p = new Process())
                    {
                        p.StartInfo = psi;
                        p.OutputDataReceived += delegate(object o, DataReceivedEventArgs e) { if (e.Data == null) { try { fo.Set(); } catch (Exception) { } } else lock (so) so.AppendLine(e.Data); };
                        p.ErrorDataReceived += delegate(object o, DataReceivedEventArgs e) { if (e.Data == null) { try { fe.Set(); } catch (Exception) { } } else lock (se) se.AppendLine(e.Data); };
                        p.Start();
                        p.BeginOutputReadLine(); p.BeginErrorReadLine();
                        Stopwatch sw = Stopwatch.StartNew();
                        if (!p.WaitForExit(timeoutMs))
                        {
                            try { p.Kill(); } catch (Exception) { }
                            fo.WaitOne(1000); fe.WaitOne(1000);
                            return Junta(so, se) + "\n(timed out)";
                        }
                        // o resto da saida que ainda estava no caminho (um processo filho que herdou a saida nao prende mais que isto)
                        int left = (int)Math.Max(1000, Math.Min(5000, timeoutMs - sw.ElapsedMilliseconds));
                        fo.WaitOne(left); fe.WaitOne(left);
                        code = p.ExitCode;
                        return Junta(so, se).Trim();
                    }
                }
                finally { fo.Close(); fe.Close(); }
            }
            catch (Exception ex) { return "Error running " + exe + ": " + ex.Message; }
        }
        static string Junta(StringBuilder so, StringBuilder se)
        {
            string a, b;
            lock (so) a = so.ToString();
            lock (se) b = se.ToString();
            return a + b;
        }
    }

    // ------------------------------------------------------------------
    //  Memoria RAM: modulos (WMI), canais, voltagem e planilha de timings
    // ------------------------------------------------------------------
    class RamMod
    {
        public string Slot = "", Bank = "", Maker = "", Part = "", Type = "?";
        public long Cap; public int Speed, Conf, Volt, Rank; public bool Ecc;
    }

    static class RamInfo
    {
        static int I(string s) { int v; return int.TryParse(s, out v) ? v : 0; }
        static string TypeName(int smbios)
        {
            switch (smbios)
            {
                case 20: return "DDR"; case 21: return "DDR2"; case 24: return "DDR3"; case 26: return "DDR4"; case 34: return "DDR5";
                case 27: return "LPDDR"; case 28: return "LPDDR2"; case 29: return "LPDDR3"; case 30: return "LPDDR4"; case 35: return "LPDDR5";
                default: return "?";
            }
        }
        public static List<RamMod> Collect()
        {
            List<RamMod> l = new List<RamMod>();
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT * FROM Win32_PhysicalMemory"))
                using (ManagementObjectCollection col = s.Get())
                    foreach (ManagementBaseObject mo in col)
                    {
                        RamMod m = new RamMod();
                        m.Slot = CpuInfo.P(mo, "DeviceLocator") ?? ""; m.Bank = CpuInfo.P(mo, "BankLabel") ?? "";
                        m.Maker = (CpuInfo.P(mo, "Manufacturer") ?? "").Trim(); m.Part = (CpuInfo.P(mo, "PartNumber") ?? "").Trim();
                        long cap; long.TryParse(CpuInfo.P(mo, "Capacity") ?? "0", out cap); m.Cap = cap;
                        m.Speed = I(CpuInfo.P(mo, "Speed")); m.Conf = I(CpuInfo.P(mo, "ConfiguredClockSpeed")); m.Volt = I(CpuInfo.P(mo, "ConfiguredVoltage"));
                        m.Rank = I(CpuInfo.P(mo, "Attributes")) & 0xF;
                        int sm = I(CpuInfo.P(mo, "SMBIOSMemoryType")); if (sm == 0) sm = I(CpuInfo.P(mo, "MemoryType"));
                        m.Type = TypeName(sm);
                        m.Ecc = I(CpuInfo.P(mo, "TotalWidth")) > I(CpuInfo.P(mo, "DataWidth")) && I(CpuInfo.P(mo, "DataWidth")) > 0;
                        l.Add(m); mo.Dispose();
                    }
            }
            catch (Exception) { }
            return l;
        }
        // v1.55: canal pelo texto "CHANNEL A" (BankLabel/SMBIOS); null se nao houver
        public static string ChanOf(string s)
        {
            string u = (s ?? "").ToUpperInvariant();
            int i = u.IndexOf("CHANNEL");
            if (i < 0) return null;
            int j = i + 7;
            while (j < u.Length && (u[j] == ' ' || u[j] == '_' || u[j] == '-')) j++;
            return j < u.Length && char.IsLetterOrDigit(u[j]) ? u[j].ToString() : null;
        }
        // v1.55: nome do slot com o canal quando o slot sozinho se repete ("DIMM 0" nos canais A e B -> "DIMM 0 (canal A)")
        public static string Label(string slot, string bank)
        {
            slot = (slot ?? "").Trim(); bank = (bank ?? "").Trim();
            if (slot.Length == 0) return bank;
            if (slot.ToUpperInvariant().IndexOf("CHANNEL") >= 0) return slot;
            string c = ChanOf(bank);
            return c != null ? slot + " (" + "channel " + c + ")" : slot;
        }
        public static int Channels(List<RamMod> mods, out bool estimated)
        {
            estimated = false;
            HashSet<string> ch = new HashSet<string>();
            foreach (RamMod m in mods)
            {
                string c = null, u = (m.Slot + " " + m.Bank).ToUpper();
                int i = u.IndexOf("CHANNEL");
                if (i >= 0)
                {
                    int j = i + 7;
                    while (j < u.Length && u[j] == ' ') j++;
                    if (j < u.Length && char.IsLetterOrDigit(u[j])) c = u[j].ToString();
                }
                if (c == null)
                    for (int k = 0; k + 1 < m.Slot.Length; k++)
                    {
                        char a = char.ToUpper(m.Slot[k]), b = m.Slot[k + 1];
                        if (a >= 'A' && a <= 'H' && char.IsDigit(b) && (k == 0 || !char.IsLetter(m.Slot[k - 1]))) { c = a.ToString(); break; }
                    }
                if (c == null) { estimated = true; break; }
                // v1.75: notebooks Intel novos: "Controller0-ChannelA-DIMM0" e "Controller1-ChannelA-DIMM0" sao dois canais (contava 1). LPDDR fica de fora:
                // la cada pente aparece dividido em varios subcanais
                Match cm = Regex.Match(u, @"CONTROLLER\s*(\d+)"); if (cm.Success && (m.Type == "DDR4" || m.Type == "DDR5")) c = cm.Groups[1].Value + c;
                ch.Add(c);
            }
            if (estimated) return mods.Count >= 2 ? 2 : Math.Max(1, mods.Count);
            return Math.Max(1, ch.Count);
        }
        public static string ChannelText(int n)
        {
            switch (n)
            {
                case 1: return "Single channel"; case 2: return "Dual channel"; case 3: return "Triple channel"; case 4: return "Quad channel";
                case 6: return "Hexa channel"; case 8: return "Octa channel"; default: return n + " channels";
            }
        }
    }

    // ------------------------------------------------------------------
    //  Timings basicos (como CPU-Z / HWiNFO): le direto do controlador de memoria da CPU
    //  usando o driver de baixo nivel (Ring0) que o LibreHardwareMonitor ja carrega.
    //  Valores: tCAS, tRCD, tRP, tRAS, tRC, tRFC e Command Rate.
    // ------------------------------------------------------------------
    static class MemRead
    {
        public class Result
        {
            public Dictionary<string, string> V = new Dictionary<string, string>();
            public string Source = "", Note = "", Kind = "";
        }

        // ---------- AMD Zen: registradores UMC via SMN (porta indice/dado 0x60/0x64 da ponte host) ----------
        static MethodInfo mWr, mRd; static bool inited, okRing;
        static void Init()
        {
            if (inited) return;
            inited = true;
            try
            {
                Type t = typeof(LHM.Computer).Assembly.GetType("LibreHardwareMonitor.Hardware.Ring0");
                if (t == null) return;
                BindingFlags f = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                mWr = t.GetMethod("WritePciConfig", f); mRd = t.GetMethod("ReadPciConfig", f);
                okRing = mWr != null && mRd != null;
            }
            catch (Exception) { }
        }
        // v1.72: um registrador SMN e lido em dois passos (escreve o endereco, le o valor). O LibreHardwareMonitor e outros programas fazem o mesmo
        // no mesmo lugar e combinam a vez por esta trava; sem ela, uma leitura no meio da outra devolve o valor de outro registrador.
        // Ocupada por mais de 200 ms: le assim mesmo (como antes) e nao espera de novo nesta leitura
        static System.Threading.Mutex pciMx; static bool pciBusy;
        static bool PciIn()
        {
            if (pciBusy) return false;
            try
            {
                if (pciMx == null)
                {
                    System.Threading.Mutex m;
                    if (!System.Threading.Mutex.TryOpenExisting("Global\\Access_PCI", System.Security.AccessControl.MutexRights.Synchronize | System.Security.AccessControl.MutexRights.Modify, out m)) return false;
                    pciMx = m;
                }
                if (pciMx.WaitOne(200)) return true;
                pciBusy = true; return false;
            }
            catch (System.Threading.AbandonedMutexException) { return true; }   // o outro programa fechou sem soltar: agora e nossa
            catch (Exception) { pciBusy = true; return false; }
        }
        static void PciOut(bool got) { if (got) try { pciMx.ReleaseMutex(); } catch (Exception) { } }

        // LibreHardwareMonitor novo: modulo PawnIO "AmdFamily17" (metodo ReadSmn), achado por reflexao
        static object pawnObj; static MethodInfo pawnRd; static bool pawnTried;
        static bool PawnSmn(uint addr, out uint val)
        {
            val = 0;
            try
            {
                if (!pawnTried)
                {
                    pawnTried = true;
                    foreach (Type t in typeof(LHM.Computer).Assembly.GetTypes())
                    {
                        if (t.Name.IndexOf("AmdFamily17", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        BindingFlags f = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
                        MethodInfo m = null;
                        foreach (MethodInfo mi in t.GetMethods(f))
                        {
                            ParameterInfo[] ps = mi.GetParameters();
                            if (mi.Name == "ReadSmn" && ps.Length >= 1 && ps[0].ParameterType == typeof(uint)) { m = mi; break; }
                        }
                        if (m == null) continue;
                        object o = null;
                        if (!m.IsStatic)
                        {
                            ConstructorInfo c = t.GetConstructor(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, Type.EmptyTypes, null);
                            if (c == null) continue;
                            o = c.Invoke(null);
                        }
                        pawnObj = o; pawnRd = m; break;
                    }
                }
                if (pawnRd == null) return false;
                ParameterInfo[] pp = pawnRd.GetParameters();
                object[] args = new object[pp.Length];
                args[0] = addr;
                for (int i = 1; i < pp.Length; i++) args[i] = pp[i].ParameterType.IsByRef ? (object)0u : (pp[i].ParameterType.IsValueType ? Activator.CreateInstance(pp[i].ParameterType) : null);
                object res; bool pci = PciIn();
                try { res = pawnRd.Invoke(pawnObj, args); } finally { PciOut(pci); }
                if (pawnRd.ReturnType == typeof(uint)) { val = (uint)res; return true; }
                if (pawnRd.ReturnType == typeof(bool) && (bool)res && pp.Length > 1 && args[1] is uint) { val = (uint)args[1]; return true; }
                return false;
            }
            catch (Exception) { return false; }
        }

        // Acesso direto ao PawnIOLib.dll com o modulo AmdFamily17 embutido na DLL do LibreHardwareMonitor
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int DPOpen(out IntPtr h);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int DPLoad(IntPtr h, byte[] blob, UIntPtr size);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int DPExec(IntPtr h, [MarshalAs(UnmanagedType.LPStr)] string name, long[] inp, UIntPtr inN, long[] outp, UIntPtr outN, out UIntPtr ret);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryW(string n);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr m, string n);
        static IntPtr dpH; static DPExec dpExec; static bool dpTried; public static string DiagWhy = "";
        static bool DirectSmn(uint addr, out uint val)
        {
            val = 0;
            try
            {
                if (!dpTried)
                {
                    dpTried = true;
                    string dll = null;
                    foreach (string e in new string[] { Environment.GetEnvironmentVariable("ProgramW6432"), Environment.GetEnvironmentVariable("ProgramFiles") })
                        if (!string.IsNullOrEmpty(e) && File.Exists(Path.Combine(Path.Combine(e, "PawnIO"), "PawnIOLib.dll"))) { dll = Path.Combine(Path.Combine(e, "PawnIO"), "PawnIOLib.dll"); break; }
                    if (dll == null) { DiagWhy += "PawnIOLib.dll not found; "; return false; }
                    Assembly asm = typeof(LHM.Computer).Assembly;
                    byte[] blob = null;
                    foreach (string rn in asm.GetManifestResourceNames())
                        if (rn.EndsWith("AmdFamily17.bin", StringComparison.OrdinalIgnoreCase))
                            using (Stream st = asm.GetManifestResourceStream(rn)) { MemoryStream ms = new MemoryStream(); st.CopyTo(ms); blob = ms.ToArray(); }
                    if (blob == null) { DiagWhy += "the sensor library inside this BunoTunner has no PawnIO module for AMD (install the latest BunoTunner version); "; return false; }
                    IntPtr lib = LoadLibraryW(dll);
                    if (lib == IntPtr.Zero) { DiagWhy += "failed to load PawnIOLib.dll; "; return false; }
                    IntPtr po = GetProcAddress(lib, "pawnio_open"), pl = GetProcAddress(lib, "pawnio_load"), px = GetProcAddress(lib, "pawnio_execute");
                    if (po == IntPtr.Zero || pl == IntPtr.Zero || px == IntPtr.Zero) { DiagWhy += "PawnIOLib.dll without the expected functions; "; return false; }
                    DPOpen fo = (DPOpen)Marshal.GetDelegateForFunctionPointer(po, typeof(DPOpen));
                    DPLoad fl = (DPLoad)Marshal.GetDelegateForFunctionPointer(pl, typeof(DPLoad));
                    IntPtr h;
                    int hr = fo(out h);
                    if (hr < 0) { DiagWhy += "pawnio_open failed (0x" + hr.ToString("X8") + "; run as administrator); "; return false; }
                    hr = fl(h, blob, (UIntPtr)(uint)blob.Length);
                    if (hr < 0) { DiagWhy += "pawnio_load failed (0x" + hr.ToString("X8") + "); "; return false; }
                    dpH = h; dpExec = (DPExec)Marshal.GetDelegateForFunctionPointer(px, typeof(DPExec));
                }
                if (dpExec == null) return false;
                long[] o = new long[1]; UIntPtr ret;
                int r; bool pci = PciIn();
                try { r = dpExec(dpH, "ioctl_read_smn", new long[] { addr }, (UIntPtr)1u, o, (UIntPtr)1u, out ret); } finally { PciOut(pci); }
                if (r < 0) return false;
                val = (uint)o[0];
                return true;
            }
            catch (Exception ex) { DiagWhy += ex.Message + "; "; return false; }
        }

        // ---------- Intel Skylake/Kaby/Coffee/Comet Lake: registradores do controlador (MCHBAR) via modulo PawnIO "IntelMCHBAR" ----------
        // Modulo oficial e assinado do projeto PawnIO.Modules (LGPL-2.1+), so leitura. Os offsets abaixo vem da analise do
        // ASRock Timing Configurator (que usa um driver proprio vulneravel, NAO usado aqui).
        class PawnMod { public IntPtr H; public DPExec Ex; }
        static PawnMod OpenMod(byte[] blob, ref string why)
        {
            string dll = null;
            foreach (string e in new string[] { Environment.GetEnvironmentVariable("ProgramW6432"), Environment.GetEnvironmentVariable("ProgramFiles") })
                if (!string.IsNullOrEmpty(e) && File.Exists(Path.Combine(Path.Combine(e, "PawnIO"), "PawnIOLib.dll"))) { dll = Path.Combine(Path.Combine(e, "PawnIO"), "PawnIOLib.dll"); break; }
            if (dll == null) { why += "PawnIOLib.dll not found (install PawnIO); "; return null; }
            IntPtr lib = LoadLibraryW(dll);
            if (lib == IntPtr.Zero) { why += "failed to load PawnIOLib.dll; "; return null; }
            IntPtr po = GetProcAddress(lib, "pawnio_open"), pl = GetProcAddress(lib, "pawnio_load"), px = GetProcAddress(lib, "pawnio_execute");
            if (po == IntPtr.Zero || pl == IntPtr.Zero || px == IntPtr.Zero) { why += "PawnIOLib.dll without the expected functions; "; return null; }
            DPOpen fo = (DPOpen)Marshal.GetDelegateForFunctionPointer(po, typeof(DPOpen));
            DPLoad fl = (DPLoad)Marshal.GetDelegateForFunctionPointer(pl, typeof(DPLoad));
            IntPtr h;
            int hr = fo(out h);
            if (hr < 0) { why += "pawnio_open failed (0x" + hr.ToString("X8") + "; run as administrator); "; return null; }
            hr = fl(h, blob, (UIntPtr)(uint)blob.Length);
            if (hr < 0) { why += "module pawnio_load failed (0x" + hr.ToString("X8") + "; CPU not supported or MCHBAR disabled); "; return null; }
            PawnMod m = new PawnMod(); m.H = h; m.Ex = (DPExec)Marshal.GetDelegateForFunctionPointer(px, typeof(DPExec));
            return m;
        }

        static byte[] FindBlob(string file)
        {
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                foreach (string rn in asm.GetManifestResourceNames())
                    if (rn.EndsWith(file, StringComparison.OrdinalIgnoreCase))
                        using (Stream st = asm.GetManifestResourceStream(rn)) { MemoryStream ms = new MemoryStream(); st.CopyTo(ms); return ms.ToArray(); }
                string b = Instalacao.Dados;
                foreach (string d in new string[] { b, Path.Combine(b, "libs") })
                { string f = Path.Combine(d, file); if (File.Exists(f)) return File.ReadAllBytes(f); }
            }
            catch (Exception) { }
            return null;
        }

        static PawnMod mch; static bool mchTried; public static string MchWhy = "";
        static bool Mch(uint off, out uint val)
        {
            val = 0;
            try
            {
                if (!mchTried)
                {
                    mchTried = true;
                    byte[] blob = FindBlob("IntelMCHBAR.bin");
                    if (blob == null) { MchWhy += "IntelMCHBAR.bin module missing from this build; "; return false; }
                    mch = OpenMod(blob, ref MchWhy);
                }
                if (mch == null) return false;
                long[] o = new long[1]; UIntPtr ret;
                int r = mch.Ex(mch.H, "ioctl_read_dword", new long[] { off }, (UIntPtr)1u, o, (UIntPtr)1u, out ret);
                if (r < 0) return false;
                val = (uint)o[0];
                return true;
            }
            catch (Exception ex) { MchWhy += ex.Message + "; "; return false; }
        }

        static string I(uint v) { return v.ToString(); }

        static Result NativeIntel()
        {
            Result r = new Result();
            int m = CpuId.Model;
            bool blockA = CpuId.Family == 6 && (m == 0x4E || m == 0x5E || m == 0x8E || m == 0x9E || m == 0xA5 || m == 0xA6);
            if (!blockA)
            {
                r.Note = "this Intel CPU (family " + CpuId.Family + ", model 0x" + m.ToString("X") + ") has no register map in the program yet (supported: Skylake, Kaby, Coffee and Comet Lake)";
                return r;
            }
            uint t70 = 0, ch = 0; bool found = false;
            foreach (uint c in new uint[] { 0u, 0x400u })
            {
                uint v;
                if (!Mch(c + 0x4070, out v) || v == 0 || v == 0xFFFFFFFFu) continue;
                uint cl = (v >> 16) & 0x1F;
                if (cl < 4 || cl > 40) continue;
                t70 = v; ch = c; found = true; break;
            }
            if (!found)
            {
                r.Note = "could not read the memory controller (MCHBAR): " + (PawnIo.Installed() ? "" : "PawnIO not installed; ") + MchWhy + "run as Administrator";
                return r;
            }
            Dictionary<string, string> V = r.V;
            uint tcl = (t70 >> 16) & 0x1F, tcwl = (t70 >> 21) & 0x1F;
            V["tCAS"] = I(tcl); V["tCWL"] = I(tcwl); V["WEODT"] = I((t70 >> 15) & 1); V["tAONPD"] = I((t70 >> 26) & 0x1F);
            uint x;
            uint tras = 0, trp = 0;
            if (Mch(ch + 0x4000, out x) && x != 0 && x != 0xFFFFFFFFu)
            {
                V["tRCD"] = I(x & 0x3F); trp = x & 0x3F; V["tRP"] = I(trp); tras = (x >> 8) & 0x7F; V["tRAS"] = I(tras);
                V["tRTP"] = I((x >> 16) & 0xF); uint wrpre = (x >> 24) & 0x7F; V["tWRPRE"] = I(wrpre);
                if (wrpre > 4 + tcwl) V["tWR"] = I(wrpre - 4 - tcwl);
                V["tRC"] = I(tras + trp);
            }
            if (Mch(ch + 0x4004, out x) && x != 0 && x != 0xFFFFFFFFu) { V["tFAW"] = I(x & 0x3F); V["tRRD_L"] = I((x >> 8) & 0xF); V["tRRD_S"] = I((x >> 12) & 0xF); }
            if (Mch(ch + 0x4008, out x) && x != 0 && x != 0xFFFFFFFFu)
            {
                V["tCKE"] = I(x & 0xF); V["tXP"] = I((x >> 4) & 0xF); V["tXPDLL"] = I((x >> 8) & 0x3F); V["tPRPDEN"] = I((x >> 14) & 3);
                V["tRDPDEN"] = I((x >> 16) & 0x7F); V["tWRPDEN"] = I((x >> 24) & 0x7F);
            }
            string[] sfx = { "sg", "dg", "dr", "dd" };
            string[] grp = { "tRDRD", "tRDWR", "tWRRD", "tWRWR" };
            for (uint g = 0; g < 4; g++)
            {
                if (!Mch(ch + 0x400C + g * 4, out x) || x == 0 || x == 0xFFFFFFFFu) continue;
                for (int b = 0; b < 4; b++)
                {
                    uint mask = (g == 2 && b == 0) ? 0x7Fu : 0x3Fu;
                    V[grp[g] + "_" + sfx[b]] = I((x >> (8 * b)) & mask);
                }
                if (g == 2)
                {
                    uint sg = x & 0x7F, dg = (x >> 8) & 0x3F;
                    if (sg > 6 + tcwl) V["tWTR_L"] = I(sg - 6 - tcwl);
                    if (dg > 6 + tcwl) V["tWTR_S"] = I(dg - 6 - tcwl);
                }
            }
            if (Mch(ch + 0x401C, out x) && x != 0xFFFFFFFFu) { uint c = (x & 0xC) >> 2; V["CR"] = (c == 3 ? 1 : c + 1) + "T"; }
            if (Mch(ch + 0x423C, out x) && x != 0 && x != 0xFFFFFFFFu) { V["tREFI"] = I(x & 0xFFFF); V["tRFC"] = I((x >> 16) & 0x3FF); }
            if (Mch(ch + 0x4238, out x) && x != 0xFFFFFFFFu) { V["OREF_RI"] = I(x & 0xFF); V["tREFIx9"] = I((x >> 25) & 0x7F); }
            if (Mch(ch + 0x4240, out x) && x != 0 && x != 0xFFFFFFFFu)
            { V["tXSDLL"] = I(x & 0xFFF); V["tXS_Offset"] = I((x >> 12) & 0xF); V["tZQOPER"] = I((x >> 16) & 0x3FF); V["tMOD"] = I((x >> 26) & 0x1F); }
            if (Mch(ch + 0x4248, out x) && x != 0 && x != 0xFFFFFFFFu) { V["ZQCS_period"] = I(x & 0x3FF); V["tZQCS"] = I((x >> 10) & 0x3FF); }
            // treino do controlador: RTL / IOL por canal (A = 0x4000.., B = 0x4400..)
            string[] cn = { "A", "B" };
            for (uint k = 0; k < 2; k++)
            {
                uint w;
                if (!Mch(0x5004 + k * 4, out w) || (w & 0xFFFF) == 0 || w == 0xFFFFFFFFu) continue;
                if (Mch(0x4020 + k * 0x400, out x) && x != 0xFFFFFFFFu) { V["RTL_" + cn[k] + "0"] = I(x & 0x7F); V["RTL_" + cn[k] + "1"] = I((x >> 16) & 0x7F); }
                if (Mch(0x4024 + k * 0x400, out x) && x != 0xFFFFFFFFu)
                {
                    V["IOL_" + cn[k] + "0"] = I(x & 0xF); V["IOL_" + cn[k] + "1"] = I((x >> 8) & 0xF);
                    if (k == 0) { V["IOL_off"] = I((x >> 16) & 0x7F); V["RFR_delay"] = I((x >> 24) & 0x7F); }
                }
            }
            r.Kind = "Intel";
            r.Source = "CPU memory controller (Intel, channel " + (ch == 0 ? "A" : "B") + ", via PawnIO IntelMCHBAR)";
            return r;
        }

        static bool Smn(uint addr, out uint val)
        {
            val = 0;
            Init();
            if (okRing && RingSmn(addr, out val)) return true;
            if (PawnSmn(addr, out val)) return true;
            return DirectSmn(addr, out val);
        }
        static bool RingSmn(uint addr, out uint val)
        {
            val = 0;
            System.Threading.Mutex m = null; bool got = false;
            try
            {
                m = new System.Threading.Mutex(false, "Global\\Access_PCI");
                got = m.WaitOne(500);
                if (!got) return false;
                object r1 = mWr.Invoke(null, new object[] { 0u, 0x60u, addr });
                object[] a = new object[] { 0u, 0x64u, 0u };
                object r2 = mRd.Invoke(null, a);
                if (!(r1 is bool) || !(r2 is bool) || !(bool)r1 || !(bool)r2) return false;
                val = (uint)a[2];
                return true;
            }
            catch (Exception) { return false; }
            finally { if (got && m != null) { try { m.ReleaseMutex(); } catch (Exception) { } } if (m != null) m.Close(); }
        }

        static bool T1(uint r, out int cl, out int ras, out int rcd)
        {
            cl = (int)(r & 0x3F); ras = (int)((r >> 8) & 0x7F); rcd = (int)((r >> 16) & 0x3F); int wr = (int)((r >> 24) & 0x3F);
            return (r & 0xC0) == 0 && cl >= 6 && cl <= 70 && rcd >= 6 && rcd <= 70 && wr >= 6 && wr <= 70 && ras >= 15 && ras <= 140 && ras >= rcd;
        }

        // ---------- AMD Ryzen (Zen 2/3/4/5, DDR4 e DDR5): mapa completo dos registradores UMC lidos via SMN ----------
        // Formato: endereco(hex, relativo ao UMC) chave bitAlto/bitBaixo em DDR4 e bitAlto/bitBaixo em DDR5 ("-" = nao existe).
        // Os enderecos e campos seguem a documentacao publica dos registradores (PPR da AMD), como catalogados pelo ZenTimings/ZenStates-Core.
        static readonly string[] AmdMap = {
            "100 ECC 12 12 12 12", "100 BurstLength 9 8 9 8",
            "12C AggrPD 30 30 30 30", "12C PowerDown 28 28 28 28",
            "200 Preamble2t 12 12 - -", "200 GDM 11 11 18 18", "200 Cmd2T 10 10 17 17", "200 BankGroupEn 8 8 16 16",
            "204 tRCDWR 29 24 29 24", "204 tRCD 21 16 21 16", "204 tRAS 14 8 14 8", "204 tCAS 5 0 5 0",
            "208 tRC 7 0 7 0", "208 tRP 21 16 21 16", "208 tRPpb - - 29 24", "208 tRCpb - - 15 8",
            "20C tRTP 28 24 28 24", "20C tRRD_L 12 8 12 8", "20C tRRD_S 4 0 4 0",
            "210 tFAW 6 0 7 0",
            "214 tWTR_L 22 16 22 16", "214 tWTR_S 12 8 12 8", "214 tCWL 5 0 5 0",
            "218 tWR 6 0 7 0",
            "21C TRCPAGE 31 20 31 20", "21C tPPD - - 2 0",
            "220 RDRDBan 31 30 31 30", "220 tRDRDSCL 27 24 29 24", "220 tRDRDSC 19 16 19 16", "220 tRDRDSD 11 8 11 8", "220 tRDRDDD 3 0 3 0",
            "224 WRWRBan 31 30 31 30", "224 tWRWRSCL 29 24 29 24", "224 tWRWRSC 19 16 19 16", "224 tWRWRSD 11 8 11 8", "224 tWRWRDD 3 0 3 0",
            "228 tMW - - 28 24", "228 tRDWR 12 8 13 8", "228 tWRRD 3 0 3 0",
            "22C ZqcsInterval 29 20 29 20", "22C tZQOPER 19 8 19 8", "22C tZQCS 7 0 7 0",
            "230 tREFI 15 0 15 0",
            "234 tMODPDA 29 24 29 24", "234 tMRDPDA 21 16 21 16", "234 tMOD 13 8 13 8", "234 tMRD 5 0 5 0",
            "238 tDLLK 26 16 27 16", "238 tXS 10 0 11 0",
            "240 tMRRI - - 26 24", "240 tMRR - - 21 16", "240 tMRW - - 13 8",
            "244 AggrPwrDownDly 30 25 31 26", "244 PwrDownDly 24 17 19 8", "244 tPD 4 0 4 0",
            "248 tSRX2SRX - - 15 10", "248 tSTAB - - 9 0",
            "250 tSTAG 23 16 26 16", "250 tSTAGsb - - 8 0",
            "254 tCKE 28 24 28 24", "254 tCPDED 19 16 20 16", "254 tXP 5 0 5 0",
            "258 tPHYWRD 26 24 26 24", "258 tPHYRDL 21 16 23 16", "258 tPHYWRL 12 8 15 8", "258 RDDATAEN 6 0 6 0",
            "25C LpExitDly 13 8 13 8", "25C LpDly 5 0 5 0",
            "28C CmdStgCnt 21 11 21 11", "28C RcvrWait 10 0 10 0",
            "2A4 tWRPRE 10 8 10 8", "2A4 tRDPRE 2 0 2 0",
            "2A8 tECSc - - 8 0" };
        static readonly HashSet<string> AmdBool = new HashSet<string> { "ECC", "AggrPD", "PowerDown", "GDM", "BankGroupEn", "Preamble2t" };

        // DDR5 = Zen 4 em diante (familia 25 modelos 16-31, 64-79, 96-127, 160-175; familia 26+). O valor do registrador NAO serve para isso:
        // em DDR4 os bits 8-12 (BGS, 2T, GDM...) elevam o valor e ele parecia "DDR5" (dava velocidade 12908 e GDM lido no bit errado).
        static bool IsDdr5(uint r200)
        {
            int f = CpuId.Family, m = CpuId.Model;
            if (f >= 26) return true;
            if (f == 25) return (m >= 16 && m <= 31) || (m >= 64 && m <= 79) || (m >= 96 && m <= 127) || (m >= 160 && m <= 175);
            if (f > 0) return false;   // Zen / Zen+ / Zen 2 (familia 23): sempre DDR4
            return (r200 & 0xFFFF) >= 1000 && (r200 & 0xFFFF) <= 5200;   // familia desconhecida: palpite pelo valor
        }

        static Result NativeAmdFull()
        {
            Result r = new Result();
            Init();
            Dictionary<uint, uint> cache = new Dictionary<uint, uint>();
            uint off = 0; bool five = false, found = false;
            for (int pass = 0; pass < 2 && !found; pass++)
                for (uint i = 0; i < 8 && !found; i++)
                {
                    uint o = i << 20, r200, r204, df0, d0, d1;
                    if (!Smn(o + 0x50200u, out r200) || !Smn(o + 0x50204u, out r204)) continue;
                    if (r200 == 0 || r200 == 0xFFFFFFFFu || r204 == 0 || r204 == 0xFFFFFFFFu) continue;
                    if (pass == 0)
                    {
                        Smn(o + 0x50DF0u, out df0); Smn(o + 0x50000u, out d0); Smn(o + 0x50008u, out d1);
                        if (((df0 >> 19) & 1) != 0 || ((d0 & 1) == 0 && (d1 & 1) == 0)) continue;   // canal desativado ou sem pente
                    }
                    uint cl = r204 & 0x3F, rcd = (r204 >> 16) & 0x3F, ras = (r204 >> 8) & 0x7F;
                    if (cl < 6 || rcd < 4 || ras < rcd || ras > 127) continue;
                    off = o; five = IsDdr5(r200); found = true;
                    cache[0x200] = r200;
                }
            if (!found) return r;
            Dictionary<string, string> V = r.V;
            foreach (string line in AmdMap)
            {
                string[] f = line.Split(' ');
                int hi = five ? (f[4] == "-" ? -1 : int.Parse(f[4])) : (f[2] == "-" ? -1 : int.Parse(f[2]));
                int lo = five ? (f[5] == "-" ? -1 : int.Parse(f[5])) : (f[3] == "-" ? -1 : int.Parse(f[3]));
                if (hi < 0) continue;
                uint a = Convert.ToUInt32(f[0], 16), reg;
                if (!cache.TryGetValue(a, out reg))
                {
                    if (!Smn(off + 0x50000u + a, out reg)) reg = 0xFFFFFFFFu;
                    cache[a] = reg;
                }
                if (reg == 0xFFFFFFFFu) continue;
                uint v = (reg >> lo) & (uint)((1UL << (hi - lo + 1)) - 1);
                string k = f[1], t;
                if (AmdBool.Contains(k)) t = v == 1 ? "Enabled" : (v == 0 ? "Disabled" : "-");
                else if (k == "Cmd2T") { k = "CR"; t = v == 1 ? "2T" : "1T"; }
                else if (k == "BurstLength") t = "BL" + (2 << (int)Math.Min(v, 3u));
                else if (k == "tWRPRE") t = I(v + 1);
                else if (k == "tRDPRE") t = I(v < 2 ? v + 1 : v);
                else t = I(v);
                V[k] = t;
            }
            // tRFC: registradores 0x50260.. (DDR4: 3 campos no mesmo registrador; DDR5: pares)
            uint[] rf = new uint[4];
            for (uint q = 0; q < 4; q++) if (!Smn(off + 0x50260u + q * 4, out rf[q])) rf[q] = 0;
            if (!five)
            {
                uint t0 = rf[0], t1 = rf[1], reg = t0 != t1 ? (t0 != 0x21060138u ? t0 : t1) : t0;
                if (reg != 0) { V["tRFC"] = I(reg & 0x7FF); V["tRFC2"] = I((reg >> 11) & 0x7FF); V["tRFC4"] = I((reg >> 22) & 0x3FF); }
            }
            else
            {
                foreach (uint reg in rf)
                    if (reg > 0 && reg != 0x00C00138u) { V["tRFC"] = I(reg & 0xFFFF); V["tRFC2"] = I(reg >> 16); break; }
                for (uint q = 0; q < 4; q++)
                {
                    uint x;
                    if (Smn(off + 0x502C0u + q * 4, out x) && (x & 0x7FF) != 0) { V["tRFCsb"] = I(x & 0x7FF); break; }
                }
            }
            if (!V.ContainsKey("tRC") && V.ContainsKey("tRAS") && V.ContainsKey("tRP")) V["tRC"] = I(uint.Parse(V["tRAS"]) + uint.Parse(V["tRP"]));
            // velocidade (BCLK 100 MHz): DDR4 = razao/3 x 200, DDR5 = valor x 2
            uint rr = cache[0x200];
            V["MTs"] = five ? I((rr & 0xFFFF) * 2) : ((rr & 0x7F) / 3.0 * 200.0).ToString("0");
            // troca de grupos de banco
            uint b0, b1, a0, a1;
            if (Smn(off + 0x50050u, out b0) && Smn(off + 0x50058u, out b1)) V["BGS"] = (b0 == 0x87654321u && b1 == 0x87654321u) ? "Disabled" : "Enabled";
            if (Smn(off + 0x500D0u, out a0) && Smn(off + 0x500D4u, out a1)) V["BGSAlt"] = (((a0 >> 4) & 0x7F) > 0 || ((a1 >> 4) & 0x7F) > 0) ? "Enabled" : "Disabled";
            if (!V.ContainsKey("tCAS") || !V.ContainsKey("tRCD")) { V.Clear(); return r; }
            r.Kind = five ? "AMD5" : "AMD4";
            r.Source = "CPU memory controller (AMD Ryzen, " + (five ? "DDR5" : "DDR4") + ", channel " + (char)('A' + (int)(off >> 20)) + ")";
            return r;
        }

        static Result Native()
        {
            Result r = new Result();
            if (CpuId.Vendor == "Intel") return NativeIntel();
            if (!CpuId.Amd) { r.Note = "direct controller reading: only AMD Ryzen and Intel CPUs in this version"; return r; }
            Init();
            try { Result full = NativeAmdFull(); if (full.V.Count >= 8) return full; } catch (Exception) { }
            bool anyRead = false;
            for (int ch = 0; ch < 4; ch++)
            {
                uint off = (uint)ch * 0x100000u;
                uint[] R = new uint[20]; bool[] ok = new bool[20]; int cnt = 0;
                for (int i = 0; i < 20; i++) { ok[i] = Smn(off + 0x50200u + (uint)(i * 4), out R[i]); if (ok[i]) cnt++; }
                if (cnt == 0) continue;
                anyRead = true;
                // procura o registrador de tCL/tRAS/tRCD (a posicao varia entre geracoes/AGESA)
                int i1 = -1, cl = 0, ras = 0, rcd = 0;
                for (int i = 0; i < 20 && i1 < 0; i++) if (ok[i] && T1(R[i], out cl, out ras, out rcd)) i1 = i;
                if (i1 < 0) continue;
                r.V["tCAS"] = cl.ToString(); r.V["tRCD"] = rcd.ToString(); r.V["tRAS"] = ras.ToString();
                for (int k = 0; k < 20; k++)
                {
                    int j = (i1 + 1 + k) % 20;
                    if (j == i1 || !ok[j]) continue;
                    int c = (int)(R[j] & 0xFF), p = (int)((R[j] >> 16) & 0x3F);
                    if (p >= 6 && p <= 70 && c >= ras + p - 3 && c <= ras + p + 8) { r.V["tRP"] = p.ToString(); r.V["tRC"] = c.ToString(); break; }
                }
                uint[] rf = { 0x50260u, 0x50264u, 0x50268u, 0x5025Cu, 0x50270u };
                foreach (uint ra in rf)
                {
                    uint v;
                    if (!Smn(off + ra, out v)) continue;
                    int f1 = (int)(v & 0x7FF), f2 = (int)((v >> 11) & 0x7FF), f3 = (int)((v >> 22) & 0x3FF);
                    if (f1 >= 80 && f1 <= 1500 && f2 >= 40 && f2 <= f1 && f3 >= 20 && f3 <= f2) { r.V["tRFC"] = f1.ToString(); break; }
                }
                uint cfg;
                if (Smn(off + 0x50100u, out cfg)) r.V["CR"] = ((cfg >> 10) & 1) != 0 ? "2T" : "1T";
                r.Source = "CPU memory controller (AMD Ryzen, channel " + (char)('A' + ch) + ")";
                return r;
            }
            // v1.57: sem o PawnIO a leitura nao funciona (antes dizia "registradores nao reconhecidos", o que confundia)
            r.Note = !PawnIo.Installed() ? "PawnIO not installed: install it with the \"PawnIO\" button at the top to read the timings straight from the processor"
                : anyRead ? "controller registers not recognized on this CPU (use the Diagnostics button)"
                : "could not read the memory controller: " + (PawnIo.Installed() ? "" : "PawnIO not installed; ") + DiagWhy + "run as Administrator";
            return r;
        }

        // ---------- Plano B: relatorio do CPU-Z, se o CPU-Z estiver na pasta do programa ----------
        static string FindCpuz()
        {
            string b = Instalacao.Dados;
            string saved = Settings.Get("cpuzpath", "");
            if (saved.Length > 0 && File.Exists(saved)) return saved;
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string desk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string dl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            List<string> dirs = new List<string> { b, Path.Combine(b, "tools"), Path.Combine(b, "cpuz"), Path.Combine(b, "tools\\cpuz"), Path.Combine(b, "libs"),
                Path.Combine(pf, "CPUID\\CPU-Z"), Path.Combine(pf86, "CPUID\\CPU-Z"), desk, dl };
            string[] exes = { "cpuz_x64.exe", "cpuz.exe", "cpuz_x32.exe" };
            foreach (string d in dirs) foreach (string e in exes) { string p = Path.Combine(d, e); if (File.Exists(p)) return p; }
            // pastas "cpu-z*" dentro de Downloads/Desktop (versao portatil extraida)
            foreach (string root in new string[] { desk, dl })
                try
                {
                    foreach (string sub in Directory.GetDirectories(root, "*cpu*z*"))
                        foreach (string e in exes) { string p = Path.Combine(sub, e); if (File.Exists(p)) return p; }
                }
                catch (Exception) { }
            return null;
        }

        static Result FromCpuz()
        {
            Result r = new Result();
            string exe = FindCpuz();
            if (exe == null) return r;
            string tmp = Path.Combine(Path.GetTempPath(), "bunos_cpuz_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            int code;
            Proc.Run(exe, "-txt=" + tmp, 40000, out code);
            string f = tmp + ".txt";
            if (!File.Exists(f)) return r;
            string text = File.ReadAllText(f);
            try { File.Delete(f); } catch (Exception) { }
            string[] lines = text.Replace("\r", "").Split('\n');
            int from = 0, to = lines.Length;
            for (int i = 0; i < lines.Length; i++)
                if (lines[i].IndexOf("Memory Timings", StringComparison.OrdinalIgnoreCase) >= 0) { from = i; to = Math.Min(lines.Length, i + 26); break; }
            string[][] syn = {
                new string[] { "tCAS", @"CAS#?\s*Latency", @"\bTcas\b" }, new string[] { "tRCD", @"RAS#?\s*to\s*CAS#?", @"\bTrcd\b" },
                new string[] { "tRP", @"RAS#?\s*Precharge", @"\bTrp\b" }, new string[] { "tRAS", @"Cycle\s*Time\s*\(tRAS\)", @"\bTras\b" },
                new string[] { "tRC", @"Bank\s*Cycle\s*Time", @"\bTrc\b" }, new string[] { "tRFC", @"Row\s*Refresh\s*Cycle", @"\bTrfc\b" },
                new string[] { "CR", @"Command\s*Rate" } };
            for (int i = from; i < to; i++)
                foreach (string[] sy in syn)
                {
                    if (r.V.ContainsKey(sy[0])) continue;
                    for (int k = 1; k < sy.Length; k++)
                    {
                        Match m = Regex.Match(lines[i], sy[k], RegexOptions.IgnoreCase);
                        if (!m.Success) continue;
                        Match n = Regex.Match(lines[i].Substring(m.Index + m.Length), @"(\d+(?:[.,]\d+)?)\s*(T)?\b");
                        if (!n.Success) continue;
                        string v = n.Groups[1].Value.Replace(',', '.');
                        if (v.EndsWith(".0")) v = v.Substring(0, v.Length - 2);
                        if (sy[0] == "CR") v += "T";
                        r.V[sy[0]] = v; break;
                    }
                }
            r.Source = "CPU-Z report (" + Path.GetFileName(exe) + ")";
            return r;
        }

        // Tenta o controlador de memoria; se nao der, o CPU-Z (se existir)
        public static string Diagnose()
        {
            bool minha = System.Threading.Monitor.TryEnter(vez, 20000);
            try { pciBusy = false; return Diagnose0(); } finally { if (minha) System.Threading.Monitor.Exit(vez); }
        }
        static string Diagnose0()
        {
            StringBuilder sb = new StringBuilder();
            Init();
            sb.AppendLine("CPU: " + CpuId.Vendor);
            sb.AppendLine("PawnIO installed: " + PawnIo.Installed());
            sb.AppendLine("Ring0 (LHM) with PCI: " + okRing);
            sb.AppendLine("CPU family " + CpuId.Family + " model 0x" + CpuId.Model.ToString("X") + "  embedded IntelMCHBAR.bin module: " + (FindBlob("IntelMCHBAR.bin") != null));
            if (CpuId.Vendor == "Intel")
            {
                foreach (uint a in new uint[] { 0x4000, 0x4004, 0x4008, 0x400C, 0x4010, 0x4014, 0x4018, 0x401C, 0x4070, 0x4238, 0x423C, 0x4240, 0x4248, 0x4020, 0x4024, 0x5004, 0x5008 })
                { uint v; sb.AppendLine("MCHBAR+0x" + a.ToString("X") + ": " + (Mch(a, out v) ? "0x" + v.ToString("X8") : "failed")); }
                sb.AppendLine("MCHBAR reasons: " + MchWhy);
            }
            try
            {
                Assembly asm = typeof(LHM.Computer).Assembly;
                sb.AppendLine("LibreHardwareMonitorLib: " + asm.GetName().Version);
                int n = 0;
                foreach (Type t in asm.GetTypes())
                    if (t.Name.IndexOf("Pawn", StringComparison.OrdinalIgnoreCase) >= 0 || t.Name.IndexOf("AmdFamily", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        if (n++ > 14) break;
                        StringBuilder ms = new StringBuilder();
                        foreach (MethodInfo mi in t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
                            if (mi.Name.IndexOf("Smn", StringComparison.OrdinalIgnoreCase) >= 0) ms.Append(mi.Name + " ");
                        sb.AppendLine("  type " + t.FullName + (ms.Length > 0 ? "  [" + ms + "]" : ""));
                    }
                if (n == 0) sb.AppendLine("  no PawnIO type in the sensor library (install the latest BunoTunner version)");
                n = 0;
                foreach (string rn in asm.GetManifestResourceNames())
                    if (rn.IndexOf("Pawn", StringComparison.OrdinalIgnoreCase) >= 0) { if (n++ > 10) break; sb.AppendLine("  feature " + rn); }
            }
            catch (Exception ex) { sb.AppendLine("error inspecting the DLL: " + ex.Message); }
            uint[] addrs = { 0x50200, 0x50204, 0x50208, 0x5020C, 0x50210, 0x50214, 0x50218, 0x5021C, 0x50220, 0x50224, 0x50228, 0x5025C, 0x50260, 0x50264, 0x50268, 0x50100, 0x50230, 0x50000, 0x50008, 0x50DF0 };
            foreach (uint a in addrs)
            {
                uint v1 = 0, v2 = 0, v3 = 0;
                bool o1 = okRing && RingSmn(a, out v1), o2 = PawnSmn(a, out v2), o3 = DirectSmn(a, out v3);
                sb.AppendLine("SMN 0x" + a.ToString("X") + ": " + (o2 ? "0x" + v2.ToString("X8") : (o3 ? "0x" + v3.ToString("X8") : (o1 ? "0x" + v1.ToString("X8") : "failed"))));
            }
            sb.AppendLine("Reasons: " + DiagWhy);
            return sb.ToString();
        }

        // v1.72: uma leitura de cada vez (abertura, aba RAM, relatorio e Diagnostics): duas juntas na primeira vez faziam uma delas achar o driver
        // "ja tentado" antes de ele terminar de abrir, e responder que nao conseguiu ler
        static readonly object vez = new object();
        static Result NativeVez()
        {
            if (!System.Threading.Monitor.TryEnter(vez, 20000)) { Result b = new Result(); b.Note = "another reading of the memory controller has not finished yet"; return b; }
            try { pciBusy = false; return Native(); }
            catch (Exception ex) { Result n = new Result(); n.Note = ex.Message; return n; }
            finally { System.Threading.Monitor.Exit(vez); }
        }

        // v1.72: leitura ao abrir o programa: a MESMA da aba (Native), so do controlador da CPU: nao toca nos pentes nem abre o CPU-Z.
        // Le duas vezes e so entrega se as duas forem iguais. Em qualquer outro caso devolve null e esquece a tentativa: a aba le quando for
        // aberta, do zero, exatamente como antes
        public static Result AtStart()
        {
            if (!PawnIo.Installed()) return null;
            if (!System.Threading.Monitor.TryEnter(vez)) return null;   // a aba ou o relatorio ja estao lendo
            try
            {
                pciBusy = false;
                Result a = Native(); if (a.V.Count < 6) { Esquecer(); return null; }
                Result b = Native();
                return Iguais(a, b) ? b : null;
            }
            catch (Exception) { try { Esquecer(); } catch (Exception) { } return null; }
            finally { System.Threading.Monitor.Exit(vez); }
        }
        static bool Iguais(Result a, Result b)
        {
            if (a.Kind != b.Kind || a.Source != b.Source || a.V.Count != b.V.Count) return false;
            foreach (KeyValuePair<string, string> x in a.V) { string v; if (!b.V.TryGetValue(x.Key, out v) || v != x.Value) return false; }
            return true;
        }
        // o driver que nao abriu (ou nao respondeu) pode ser tentado outra vez
        static void Esquecer()
        {
            if (pawnObj != null) try { MethodInfo c = pawnObj.GetType().GetMethod("Close", Type.EmptyTypes); if (c != null) c.Invoke(pawnObj, null); } catch (Exception) { }
            pawnObj = null; pawnRd = null; pawnTried = false;
            if (dpExec == null) dpTried = false;
            if (mch == null) mchTried = false;
            DiagWhy = ""; MchWhy = "";
        }

        public static Result Read()
        {
            Result n = NativeVez();
            if (n.V.Count >= 6) return n;
            Result z = null;
            try { z = FromCpuz(); } catch (Exception) { }
            if (z != null && z.V.Count > n.V.Count) return z;
            if (n.V.Count > 0) return n;
            if (n.Note.Length == 0) n.Note = "this platform (" + CpuId.Vendor + ") does not expose timings without its own driver" + (FindCpuz() == null ? " and CPU-Z was not found" : " and CPU-Z returned no data");
            return n;
        }
    }
}
