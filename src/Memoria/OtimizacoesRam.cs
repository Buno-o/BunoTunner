// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Otimizacoes de RAM (limpeza, timer)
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
    //  Pagina de memoria RAM: resumo + modulos + timings basicos
    // ------------------------------------------------------------------
    // ------------------------------------------------------------------
    //  Limpeza de memoria (working set / standby / cache / modificadas) com atalho global e limpeza automatica
    //  + Timer Resolution (NtSetTimerResolution). Implementado direto sobre as APIs do Windows.
    // ------------------------------------------------------------------
    // "HWBot Minimo": deixa o Windows so com o nucleo + rede + Explorer ate o proximo reinicio (servicos so sao PARADOS, nada e desativado)
    static class HwMin
    {
        static readonly string[] Protegidos = { "cpuz*", "GPU-Z*", "HWiNFO*", "MSIAfterburner*", "PrecisionX*", "EVGA*", "3DMark*", "SystemInfo*", "Cinebench*", "y-cruncher*", "GPUPI*", "geekbench*",
            "super_pi*", "superpi*", "wPrime*", "hwbot*", "BenchMate*", "OCCT*", "aida64*", "Taskmgr", "BunoTunner*" };
        static readonly string[] Criticos = { "Idle", "System", "Secure System", "Registry", "Memory Compression", "smss", "csrss", "wininit", "winlogon", "services", "lsass", "LsaIso", "LogonUI",
            "fontdrvhost", "dwm", "WUDFHost", "conhost", "consent", "WindowsTerminal", "OpenConsole", "powershell", "pwsh",
            "MsMpEng", "NisSrv", "MpDefenderCoreService", "SecurityHealthService", "SgrmBroker", "vmmem", "vmmemWSL", "explorer", "sihost" };
        static readonly string[] Essenciais = { "RpcSs", "RpcEptMapper", "DcomLaunch", "LSM", "SamSs", "Power", "PlugPlay", "BrokerInfrastructure", "SystemEventsBroker", "CoreMessagingRegistrar",
            "Schedule", "EventLog", "gpsvc", "Winmgmt", "Appinfo", "DispBrokerDesktopSvc",
            "WinDefend", "WdNisSvc", "SecurityHealthService", "Sense", "MDCoreSvc", "WaaSMedicSvc", "SgrmBroker", "webthreatdefsvc", "webthreatdefusersvc",
            "Dhcp", "Dnscache", "nsi", "NlaSvc", "netprofm", "Wcmsvc", "WlanSvc", "BFE", "mpssvc", "CryptSvc", "KeyIso",
            "ProfSvc", "UserManager", "StateRepository", "TimeBrokerSvc" };
        static readonly string[] PrioBaixa = { "explorer", "sihost", "taskhostw", "ctfmon" };
        static List<int> prot = new List<int>();

        static bool Ess(string nome)
        {
            string b = Regex.Replace(nome ?? "", "_[0-9a-fA-F]{4,}$", "");
            foreach (string e in Essenciais) if (string.Equals(e, b, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
        static bool Cri(string nome) { foreach (string c in Criticos) if (string.Equals(c, nome, StringComparison.OrdinalIgnoreCase)) return true; return false; }
        static bool Prog(string nome)
        {
            foreach (string p in Protegidos)
                if (Regex.IsMatch(nome, "^" + Regex.Escape(p).Replace("\\*", ".*") + "$", RegexOptions.IgnoreCase)) return true;
            return false;
        }
        static void Ancestrais()
        {
            prot = new List<int>();
            Dictionary<int, int> pai = new Dictionary<int, int>();
            using (ManagementObjectSearcher q = new ManagementObjectSearcher("SELECT ProcessId, ParentProcessId FROM Win32_Process"))
                foreach (ManagementObject o in Wmi.Each(q)) { pai[Convert.ToInt32(o["ProcessId"])] = Convert.ToInt32(o["ParentProcessId"]); o.Dispose(); }
            int cur = Process.GetCurrentProcess().Id, guard = 0;
            while (pai.ContainsKey(cur) && guard++ < 25) { prot.Add(cur); cur = pai[cur]; }
        }
        class Svc { public string Name; public int Pid; public bool CanStop; public string State; }
        static List<Svc> Servicos()
        {
            List<Svc> l = new List<Svc>();
            using (ManagementObjectSearcher q = new ManagementObjectSearcher("SELECT Name, State, AcceptStop, ProcessId FROM Win32_Service"))
                foreach (ManagementObject o in Wmi.Each(q))
                {
                    Svc s = new Svc(); s.Name = Convert.ToString(o["Name"]); s.State = Convert.ToString(o["State"]);
                    s.CanStop = o["AcceptStop"] != null && Convert.ToBoolean(o["AcceptStop"]); s.Pid = o["ProcessId"] == null ? 0 : Convert.ToInt32(o["ProcessId"]);
                    l.Add(s); o.Dispose();
                }
            return l;
        }
        static void Contar(out int procs, out int svcs)
        {
            Process[] ps = Process.GetProcesses(); procs = ps.Length; svcs = 0;
            foreach (Process p in ps) p.Dispose();   // v1.58: a lista de processos e liberada
            foreach (Svc s in Servicos()) if (s.State == "Running") svcs++;
        }
        static void Matar(int pid) { try { using (Process p = Process.GetProcessById(pid)) p.Kill(); } catch (Exception) { } }

        public static string Run(Action<string> st)
        {
            Ancestrais();
            int p0, s0, p1, s1; Contar(out p0, out s0);
            for (int pass = 1; pass <= 3; pass++)
            {
                string pre = "Bloat Cleaner, pass " + pass + " of 3: ";
                st(pre + "stopping services...");
                foreach (Svc s in Servicos())
                {
                    if (s.State == "Stopped" || Ess(s.Name) || !s.CanStop) continue;
                    int c; Proc.Run("sc.exe", "stop " + s.Name, 20000, out c);
                }
                DateTime fim = DateTime.UtcNow.AddSeconds(15);
                do
                {
                    Th.Thread.Sleep(500);
                    bool pend = false; foreach (Svc s in Servicos()) if (s.State == "Stop Pending") { pend = true; break; }
                    if (!pend) break;
                } while (DateTime.UtcNow < fim);
                st(pre + "forcing services that did not stop...");
                Dictionary<int, List<string>> host = new Dictionary<int, List<string>>();
                foreach (Svc s in Servicos())
                {
                    if (s.State == "Stopped" || s.Pid <= 0) continue;
                    if (!host.ContainsKey(s.Pid)) host[s.Pid] = new List<string>();
                    host[s.Pid].Add(s.Name);
                }
                foreach (KeyValuePair<int, List<string>> kv in host)
                {
                    if (prot.Contains(kv.Key)) continue;
                    bool ess = false; foreach (string n in kv.Value) if (Ess(n)) { ess = true; break; }
                    if (ess) continue;
                    string pn; try { using (Process p = Process.GetProcessById(kv.Key)) pn = p.ProcessName; } catch (Exception) { continue; }
                    if (Cri(pn) || Prog(pn)) continue;
                    Matar(kv.Key);
                }
                st(pre + "closing programs and processes...");
                host.Clear();
                foreach (Svc s in Servicos())
                {
                    if (s.State == "Stopped" || s.Pid <= 0) continue;
                    if (!host.ContainsKey(s.Pid)) host[s.Pid] = new List<string>();
                    host[s.Pid].Add(s.Name);
                }
                List<int[]> alvo = new List<int[]>();
                using (ManagementObjectSearcher q = new ManagementObjectSearcher("SELECT ProcessId, Name FROM Win32_Process"))
                    foreach (ManagementObject o in Wmi.Each(q))
                    {
                        int id = Convert.ToInt32(o["ProcessId"]); string nome = Path.GetFileNameWithoutExtension(Convert.ToString(o["Name"])); o.Dispose();
                        if (id <= 4 || prot.Contains(id) || Cri(nome) || Prog(nome)) continue;
                        if (host.ContainsKey(id))
                        {
                            bool ess = false; foreach (string n in host[id]) if (Ess(n)) { ess = true; break; }
                            if (ess) continue;
                        }
                        else if (string.Equals(nome, "svchost", StringComparison.OrdinalIgnoreCase)) continue;
                        alvo.Add(new int[] { id });
                    }
                foreach (int[] a in alvo) Matar(a[0]);
                if (pass < 3) Th.Thread.Sleep(4000);   // pega servicos que religam sozinhos
            }
            st("Bloat Cleaner: lowering the priority of what is left and cleaning the memory...");
            foreach (string n in PrioBaixa)
                foreach (Process p in Process.GetProcessesByName(n)) { try { p.PriorityClass = ProcessPriorityClass.Idle; } catch (Exception) { } p.Dispose(); }
            try { MemClean.Clean(true, false, true, true); } catch (Exception) { }
            Contar(out p1, out s1);
            return "Bloat Cleaner finished.\n\nProcesses: " + p0 + " -> " + p1 + "\nRunning services: " + s0 + " -> " + s1 + "\n\nRestart the PC to bring everything back to normal.";
        }
    }

    static class MemClean
    {
        [StructLayout(LayoutKind.Sequential)]
        struct MemSt { public uint dwLength, dwMemoryLoad; public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        struct TokPriv { public int Count; public long Luid; public int Attr; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MemSt m);
        [DllImport("ntdll.dll")] static extern int NtSetSystemInformation(int cls, ref int info, int len);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetSystemFileCacheSize(IntPtr min, IntPtr max, uint flags);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr h, uint acc, out IntPtr tok);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool LookupPrivilegeValue(string sys, string name, out long luid);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool AdjustTokenPrivileges(IntPtr tok, bool dis, ref TokPriv tp, int len, IntPtr prev, IntPtr ret);
        [DllImport("psapi.dll")] static extern bool EmptyWorkingSet(IntPtr h);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint acc, bool inh, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);

        public static event Action<string> Cleaned;
        static object lk = new object(); static DateTime lastAuto = DateTime.MinValue;
        public static bool Opt(string k, bool def) { return Settings.Get(k, def ? "1" : "0") == "1"; }

        public static void Memory(out long totalMb, out long freeMb, out int load)
        {
            MemSt m = new MemSt(); m.dwLength = (uint)Marshal.SizeOf(typeof(MemSt));
            if (!GlobalMemoryStatusEx(ref m)) { totalMb = 0; freeMb = 0; load = 0; return; }
            totalMb = (long)(m.ullTotalPhys >> 20); freeMb = (long)(m.ullAvailPhys >> 20); load = (int)m.dwMemoryLoad;
        }

        static void Priv(string name)
        {
            try
            {
                IntPtr tok; if (!OpenProcessToken(GetCurrentProcess(), 0x28, out tok)) return;   // ADJUST_PRIVILEGES | QUERY
                try
                {
                    TokPriv tp = new TokPriv(); tp.Count = 1; tp.Attr = 2;
                    if (LookupPrivilegeValue(null, name, out tp.Luid)) AdjustTokenPrivileges(tok, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero);
                }
                finally { CloseHandle(tok); }
            }
            catch (Exception) { }
        }

        static void EmptyAll()
        {
            foreach (Process p in Process.GetProcesses())
            {
                try
                {
                    IntPtr h = OpenProcess(0x0500, false, p.Id);   // SET_QUOTA | QUERY_INFORMATION
                    if (h != IntPtr.Zero) { EmptyWorkingSet(h); CloseHandle(h); }
                }
                catch (Exception) { }
                finally { p.Dispose(); }
            }
        }

        // limpa a memoria conforme as opcoes; devolve o texto do resultado
        public static string Clean(bool ws, bool cache, bool mod, bool sb)
        {
            if (!ws && !cache && !mod && !sb) return "Nothing to clean: tick at least one option in \"What to clean\".";   // v1.71: dizia "Memory cleaned"
            lock (lk)
            {
                long t0, f0, t1, f1; int l0, l1;
                Memory(out t0, out f0, out l0);
                Priv("SeProfileSingleProcessPrivilege"); Priv("SeIncreaseQuotaPrivilege");
                bool denied = false;
                int[] cmds = { ws ? 2 : -1, mod ? 3 : -1, sb ? 4 : -1 };   // MemoryEmptyWorkingSets, MemoryFlushModifiedList, MemoryPurgeStandbyList
                for (int i = 0; i < cmds.Length; i++)
                {
                    if (cmds[i] < 0) continue;
                    int c = cmds[i], r = 0;
                    try { r = NtSetSystemInformation(80, ref c, 4); } catch (Exception) { r = -1; }
                    if (r != 0)
                    {
                        if (cmds[i] == 2) EmptyAll();
                        if (r == unchecked((int)0xC0000061)) denied = true;
                    }
                }
                if (cache) { try { if (!SetSystemFileCacheSize(new IntPtr(-1), new IntPtr(-1), 0)) denied = true; } catch (Exception) { } }
                System.Threading.Thread.Sleep(300);
                Memory(out t1, out f1, out l1);
                long gain = f1 - f0;
                string res = (gain > 0 ? "Freed: " + gain + " MB" : "Memory cleaned") + "  (free: " + f0 + " MB → " + f1 + " MB)";
                if (denied) res += "  - some items need BunoTunner running as administrator";
                return res;
            }
        }

        public static string CleanSaved()
        {
            string r = Clean(Opt("mc_ws", true), Opt("mc_cache", false), Opt("mc_mod", false), Opt("mc_sb", true));
            lastAuto = DateTime.UtcNow;
            Action<string> h = Cleaned; if (h != null) { try { h(r); } catch (Exception) { } }
            return r;
        }

        // ---- atalho global ----
        public static int Mods, Vk; public static bool KeyOk = true; static int regMods = -1, regVk = -1; static bool paused;
        class HotWnd : NativeWindow
        {
            public HotWnd() { CreateParams cp = new CreateParams(); cp.Parent = (IntPtr)(-3); CreateHandle(cp); }
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x312 && m.WParam.ToInt32() == 0x4255)
                {
                    System.Threading.ThreadPool.QueueUserWorkItem(delegate { try { CleanSaved(); System.Media.SystemSounds.Asterisk.Play(); } catch (Exception) { } });
                    return;
                }
                base.WndProc(ref m);
            }
        }
        static HotWnd hw; static Timer autoTm;
        public static string KeyName()
        {
            if (Vk == 0) return "";
            return ((Mods & 1) != 0 ? "Ctrl+" : "") + ((Mods & 2) != 0 ? "Shift+" : "") + ((Mods & 4) != 0 ? "Alt+" : "") + Overlay.TeclaNome(Vk);   // v1.71: o nome que aparece na tecla ("]"), nao o interno ("Oem6")
        }
        public static void SetKey(int mods, int vk) { Mods = mods; Vk = vk; Settings.Set("mc_hk", mods + "," + vk); Apply(); }
        public static void Pause(bool p) { paused = p; Apply(); }
        static void Apply()
        {
            try
            {
                if (hw == null) hw = new HotWnd();
                int vk = paused ? 0 : Vk, mods = paused ? 0 : Mods;
                if (vk == regVk && mods == regMods) return;
                if (regVk > 0) UnregisterHotKey(hw.Handle, 0x4255);
                regVk = vk; regMods = mods; KeyOk = true;
                if (vk == 0) return;
                uint m = 0x4000 | ((mods & 1) != 0 ? 2u : 0u) | ((mods & 2) != 0 ? 4u : 0u) | ((mods & 4) != 0 ? 1u : 0u);
                KeyOk = RegisterHotKey(hw.Handle, 0x4255, m, (uint)vk);
            }
            catch (Exception) { KeyOk = false; }
        }
        // chamado uma vez na inicializacao (thread da interface)
        static bool keyLoaded;
        public static void LoadKey()
        {
            if (keyLoaded) return; keyLoaded = true;
            try
            {
                string[] a = Settings.Get("mc_hk", "0,0").Split(',');
                int m, v; if (a.Length == 2 && int.TryParse(a[0], out m) && int.TryParse(a[1], out v)) { Mods = m; Vk = v; }
            }
            catch (Exception) { }
        }
        public static void Init()
        {
            if (autoTm != null) return;
            try
            {
                LoadKey();
                Apply();
            }
            catch (Exception) { }
            autoTm = new Timer(); autoTm.Interval = 5000;
            autoTm.Tick += delegate
            {
                try
                {
                    if (!Opt("mc_auto", false) || (DateTime.UtcNow - lastAuto).TotalSeconds < 60) return;
                    long t, f; int load; Memory(out t, out f, out load);
                    int lim; if (!int.TryParse(Settings.Get("mc_autopct", "85"), out lim)) lim = 85;
                    if (load >= lim) { lastAuto = DateTime.UtcNow; System.Threading.ThreadPool.QueueUserWorkItem(delegate { try { CleanSaved(); } catch (Exception) { } }); }
                }
                catch (Exception) { }
            };
            autoTm.Start();
            if (Settings.Get("tr_auto", "0") == "1") TimerRes.Start(TimerRes.Selected);
        }
    }

    static class TimerRes
    {
        [DllImport("ntdll.dll")] static extern int NtSetTimerResolution(uint desired, bool set, out uint actual);
        [DllImport("ntdll.dll")] static extern int NtQueryTimerResolution(out uint min, out uint max, out uint cur);
        public static readonly uint[] Steps = { 5000, 6000, 8000, 10000, 20000, 50000, 100000, 156250 };
        // v1.71: no formato de numero do Windows (antes "0,5 ms" com virgula fixa e "15.625 ms" com ponto)
        public static string Ms(uint step) { return (step / 10000.0).ToString("0.###") + " ms"; }
        public static string[] Names { get { string[] n = new string[Steps.Length]; for (int i = 0; i < n.Length; i++) n[i] = Ms(Steps[i]) + (Steps[i] == 156250 ? " (Windows default)" : ""); return n; } }
        public static bool Active; public static uint Req;
        public static int Selected { get { int i; if (!int.TryParse(Settings.Get("tr_idx", "0"), out i) || i < 0 || i >= Steps.Length) i = 0; return i; } }
        public static bool Query(out double minMs, out double maxMs, out double curMs)
        {
            uint a = 0, b = 0, c = 0; minMs = maxMs = curMs = 0;
            try { if (NtQueryTimerResolution(out a, out b, out c) != 0) return false; } catch (Exception) { return false; }
            minMs = a / 10000.0; maxMs = b / 10000.0; curMs = c / 10000.0; return true;
        }
        public static string Start(int idx)
        {
            try
            {
                uint a, b, c;
                if (NtQueryTimerResolution(out a, out b, out c) != 0) return "Could not read the timer resolution.";
                uint want = Steps[Math.Max(0, Math.Min(Steps.Length - 1, idx))];
                if (want < b) want = b; if (want > a) want = a;   // dentro do que o hardware aceita (b = mais fina, a = mais grossa)
                uint act;
                if (NtSetTimerResolution(want, true, out act) != 0) return "Windows refused this resolution.";
                Active = true; Req = want; return null;
            }
            catch (Exception ex) { return ex.Message; }
        }
        public static void Stop()
        {
            try { uint act; if (Active) NtSetTimerResolution(Req, false, out act); } catch (Exception) { }
            Active = false;
        }
    }

    // janela "Otimizacoes..." da pagina RAM: mostra o painel com Clear Memory, Resolucao do timer e Latencia (os controles sao da pagina)
    class RamOptForm : XpForm
    {
        RamPage page; Panel host;
        public RamOptForm(RamPage p, Panel h)
        {
            page = p; host = h;
            Text = "Memory optimizations"; StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false;
            Panel body = new Panel(); body.Dock = DockStyle.Fill; Controls.Add(body);
            host.Location = new Point(8, 8); body.Controls.Add(host);
            UI.Lbl(body, "The same tools that used to be at the top of the RAM page.", 8, host.Bottom + 12, Xp.Ui, Xp.Dim);
            UI.Btn(body, "Close", host.Right - 86, host.Bottom + 8, 86, delegate { Close(); });
            ClientSize = new Size(host.Width + 16 + 8, host.Bottom + 44 + TB);
            // o painel volta para a pagina antes da janela ser descartada (nao pode ser destruido junto)
            FormClosing += delegate { body.Controls.Remove(host); };
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (page.HotkeyKey(keyData)) return true;
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}
