// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Relatorio de diagnostico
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
    // registro (sem mudar nada no programa) das excecoes que acontecem durante o uso e de alguns tempos de carregamento
    static class Diag
    {
        class Ex { public string Text, First, Ult = ""; public int N; public bool Rede; }
        static readonly Dictionary<string, Ex> errs = new Dictionary<string, Ex>();
        static readonly HashSet<string> descartados = new HashSet<string>();   // v1.66: tipos que chegaram depois do limite de 300
        static readonly List<string> order = new List<string>();
        static readonly Dictionary<string, long> times = new Dictionary<string, long>();
        static readonly List<string> torder = new List<string>();
        static readonly object lk = new object();
        [ThreadStatic] static bool inside;
        public static void Hook() { try { AppDomain.CurrentDomain.FirstChanceException += OnFirst; } catch (Exception) { } }
        static void OnFirst(object s, System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs e)
        {
            if (inside) return;
            inside = true;
            try
            {
                Exception x = e.Exception;
                string msg = x.Message ?? "";
                if (msg.Length > 160) msg = msg.Substring(0, 160) + "...";
                msg = msg.Replace("\r", " ").Replace("\n", " ");
                // v1.59: o mesmo erro em arquivos diferentes vira uma linha so (ex.: a limpeza de temporarios com arquivos em uso)
                // v1.60: so caminhos de pasta viram '…' (nomes curtos, como o da DLL, continuam aparecendo)
                msg = Regex.Replace(msg, @"'[^']*[\\/][^']*'", "'…'");
                string key = x.GetType().Name + "|" + msg;
                // v1.62: uma unica falha de conexao gera varias excecoes em cadeia (SocketException, ObjectDisposed, WebException...):
                // viram uma linha so por metodo do BunoTunner, com a ultima mensagem
                bool rede = DeRede(x, msg);
                string ours = null, msw = null;   // v1.70 (H4): mensagem do Windows: esconde o nome da conta mesmo que seja uma palavra comum
                if (rede) { ours = Nosso(); key = "net|" + ours; }
                lock (lk)
                {
                    Ex v;
                    if (errs.TryGetValue(key, out v)) { v.N++; if (rede && x is System.Net.WebException) v.Ult = DiagRun.FromWin(msg); return; }
                    if (errs.Count >= 300) { if (descartados.Count < 100000) descartados.Add(key); return; }   // v1.66: conta os que ficaram de fora
                }
                // primeira vez: onde foi lancada e qual metodo do BunoTunner chamou (a pilha ainda esta inteira)
                string site = "";
                try { MethodBase tm = x.TargetSite; if (tm != null) site = (tm.DeclaringType != null ? tm.DeclaringType.Name + "." : "") + tm.Name; } catch (Exception) { }
                if (ours == null) ours = Nosso();
                // v1.62: esperada e tratada (desktop sem zona termica ACPI no WMI): nao entra no relatorio
                if (ours == "DiagRun.Palavras") return;   // v1.70 (H4): o fim da lista de textos do programa
                if (ours == "AcpiTemp.Refresh0" && x is System.Management.ManagementException && ((System.Management.ManagementException)x).ErrorCode == System.Management.ManagementStatus.NotSupported) return;
                msw = DiagRun.FromWin(msg);
                lock (lk)
                {
                    Ex v;
                    if (errs.TryGetValue(key, out v)) { v.N++; return; }
                    v = new Ex(); v.N = 1; v.First = DateTime.Now.ToString("HH:mm:ss");
                    if (rede) { v.Rede = true; v.Text = (ours.Length > 0 ? ours : "?") + ": connection failed (chained exceptions: " + x.GetType().Name + "…)"; v.Ult = msw; }
                    else v.Text = (ours.Length > 0 ? ours : "?") + ": " + x.GetType().Name + (site.Length > 0 && site != ours ? " in " + site : "") + " — " + msw;
                    errs[key] = v; order.Add(key);
                }
            }
            catch (Exception) { }
            finally { inside = false; }
        }
        // metodo do BunoTunner mais proximo na pilha
        static string Nosso()
        {
            string ours = "";
            StackTrace st = new StackTrace(2, false);
            Assembly me = typeof(Diag).Assembly;
            for (int i = 0; i < st.FrameCount && i < 48; i++)
            {
                MethodBase m = st.GetFrame(i).GetMethod();
                if (m == null || m.DeclaringType == null || m.DeclaringType == typeof(Diag) || m.DeclaringType.Assembly != me) continue;
                Type dt = m.DeclaringType;
                while (dt.Name.StartsWith("<") && dt.DeclaringType != null) dt = dt.DeclaringType;
                string mn = m.Name;
                Match an = Regex.Match(mn, @"^<([^>]+)>");
                if (an.Success) mn = an.Groups[1].Value + "(delegate)";
                ours = dt.Name + "." + mn;
                break;
            }
            return ours;
        }
        static bool DeRede(Exception x, string msg)
        {
            string ns = x.GetType().Namespace ?? "";
            if (ns == "System.Net" || ns == "System.Net.Sockets") return true;
            if (x is ObjectDisposedException && Regex.IsMatch(msg, "NetworkStream|SafeHandle|Socket", RegexOptions.IgnoreCase)) return true;
            return x is IOException && x.InnerException is System.Net.Sockets.SocketException;
        }
        public static void Time(string what, long ms) { lock (lk) { if (!times.ContainsKey(what)) torder.Add(what); times[what] = ms; } }
        // v1.59: avisos internos que nao sao excecoes (ex.: a copia protegida nao pode ser atualizada)
        static readonly List<string> notes = new List<string>();
        static readonly HashSet<string> noteSet = new HashSet<string>();   // v1.66: a lista guarda "HH:mm:ss  msg"; o repetido e conferido pela mensagem pura
        public static void Note(string s) { lock (lk) { if (notes.Count < 40 && noteSet.Add(s ?? "")) notes.Add(DateTime.Now.ToString("HH:mm:ss") + "  " + s); } }
        public static List<string> Notes() { lock (lk) return new List<string>(notes); }
        // v1.55: sites consultados (so o nome do site e o resultado)
        static readonly Dictionary<string, int> net = new Dictionary<string, int>();
        static readonly List<string> norder = new List<string>();
        public static void Net(string host, string what)
        {
            string k = host + ": " + what;
            lock (lk)
            {
                int n;
                if (net.TryGetValue(k, out n)) { net[k] = n + 1; return; }
                if (net.Count >= 120) return;
                net[k] = 1; norder.Add(k);
            }
        }
        public static List<string> Nets()
        {
            List<string> r = new List<string>();
            lock (lk) foreach (string k in norder) r.Add(k + (net[k] > 1 ? "  (" + net[k] + "x)" : ""));
            return r;
        }
        public static List<string> Errors(int max)
        {
            List<Ex> l = new List<Ex>(); int desc;
            lock (lk) { foreach (string k in order) l.Add(errs[k]); desc = descartados.Count; }
            int total = l.Count;
            List<Ex> top = new List<Ex>(l);
            top.Sort(delegate(Ex a, Ex b) { return b.N.CompareTo(a.N); });
            if (top.Count > max) top.RemoveRange(max, top.Count - max);
            List<string> r = new List<string>();
            foreach (Ex v in l) if (top.Contains(v)) r.Add(v.First + "  " + (v.N + "x").PadLeft(6) + "  " + v.Text + (v.Rede && v.Ult.Length > 0 ? " — last: " + v.Ult : ""));
            if (total > max) r.Add("(+" + (total - max) + " less frequent exception types)");
            if (desc > 0) r.Add("(+" + desc + " discarded: exception types that arrived after the limit of 300)");
            return r;
        }
        public static List<string> Times()
        {
            List<string> r = new List<string>();
            lock (lk) foreach (string k in torder) r.Add(k + ": " + (times[k] / 1000.0).ToString("0.00", CultureInfo.InvariantCulture) + " s");
            return r;
        }
    }

    // botao pequeno da barra lateral (relatorio de diagnostico): uma folha com um "check" verde
    class ReportBtn : XpButton
    {
        public ReportBtn() { Cursor = Cursors.Hand; }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int w = Math.Max(10, Width * 9 / 20), h = Math.Max(12, Height * 11 / 20);
            int x = (Width - w) / 2 - 2, y = (Height - h) / 2 - 1;
            using (SolidBrush wb = new SolidBrush(Color.White)) g.FillRectangle(wb, x, y, w, h);
            using (Pen p = new Pen(Color.FromArgb(60, 60, 60))) g.DrawRectangle(p, x, y, w, h);
            using (Pen p = new Pen(Color.FromArgb(10, 62, 160), 1.6f)) g.DrawLine(p, x + 3, y + 3, x + w - 3, y + 3);
            using (Pen p = new Pen(Color.FromArgb(110, 110, 110), 1.2f)) { g.DrawLine(p, x + 3, y + 6.5f, x + w - 3, y + 6.5f); g.DrawLine(p, x + 3, y + 10, x + w - 5, y + 10); }
            int c = Math.Max(9, Width * 2 / 5);
            Rectangle cr = new Rectangle(x + w - c / 2, y + h - c / 2 - 1, c, c);
            using (SolidBrush gb = new SolidBrush(Enabled ? Color.FromArgb(46, 158, 62) : Color.FromArgb(150, 170, 150))) g.FillEllipse(gb, cr);
            using (Pen p = new Pen(Color.FromArgb(20, 90, 32))) g.DrawEllipse(p, cr);
            using (Pen p = new Pen(Color.White, 1.6f))
                g.DrawLines(p, new PointF[] { new PointF(cr.X + c * 0.25f, cr.Y + c * 0.52f), new PointF(cr.X + c * 0.43f, cr.Y + c * 0.70f), new PointF(cr.X + c * 0.76f, cr.Y + c * 0.32f) });
        }
    }

    // monta o relatorio: cada etapa so LE (nada de OC, ventoinha, tensao, gravacao ou download)
    class DiagRun
    {
        public volatile bool Cancel;
        public int Ok, Fail, NotSup, Warn;
        readonly StringBuilder res = new StringBuilder(), det = new StringBuilder();
        readonly Dictionary<string, string> pc = new Dictionary<string, string>();
        readonly List<string> pcOrder = new List<string>();
        MoboData mobo; string cpuVendor = "", socket = "", winShort = "", gpuShort = "";
        BiosFind find;   // v1.56: lista de BIOS do site lida uma vez (etapa da placa-mae e etapa da BIOS)
        static bool IsAmdCpu() { return Reg(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "VendorIdentifier").IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0; }

        void Pc(string k, string v) { if (string.IsNullOrEmpty(v)) return; if (!pc.ContainsKey(k)) pcOrder.Add(k); pc[k] = v; }
        void PcAdd(string k, string v) { if (pc.ContainsKey(k)) pc[k] += v; }
        static List<T> Snap<T>(List<T> l)
        {
            for (int i = 0; i < 3; i++) try { return new List<T>(l); } catch (Exception) { Th.Thread.Sleep(20); }
            return new List<T>();
        }
        static string Reg(string key, string name)
        {
            try { object o = Microsoft.Win32.Registry.GetValue(key, name, null); return o == null ? "" : Convert.ToString(o, CultureInfo.InvariantCulture).Trim(); }
            catch (Exception) { return ""; }
        }
        static List<string[]> Wmi(string q, params string[] props)
        {
            List<string[]> l = new List<string[]>();
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(q))
                using (ManagementObjectCollection col = s.Get())
                    foreach (ManagementBaseObject mo in col)
                    {
                        string[] v = new string[props.Length];
                        for (int i = 0; i < props.Length; i++) v[i] = CpuInfo.P(mo, props[i]) ?? "";
                        l.Add(v);
                        mo.Dispose();
                    }
            }
            catch (Exception) { }
            return l;
        }
        static readonly string[] UninstPaths = { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" };
        // programas instalados (so leitura do registro): nome + versao
        static List<string[]> Installed()
        {
            List<string[]> l = new List<string[]>();
            foreach (Microsoft.Win32.RegistryKey root in new Microsoft.Win32.RegistryKey[] { Microsoft.Win32.Registry.LocalMachine, Microsoft.Win32.Registry.CurrentUser })
                foreach (string p in UninstPaths)
                    try
                    {
                        using (Microsoft.Win32.RegistryKey k = root.OpenSubKey(p))
                        {
                            if (k == null) continue;
                            foreach (string sk in k.GetSubKeyNames())
                                try
                                {
                                    using (Microsoft.Win32.RegistryKey s = k.OpenSubKey(sk))
                                    {
                                        if (s == null) continue;
                                        string n = Convert.ToString(s.GetValue("DisplayName", "")).Trim();
                                        if (n.Length > 0) l.Add(new string[] { n, Convert.ToString(s.GetValue("DisplayVersion", "")).Trim() });
                                    }
                                }
                                catch (Exception) { }
                        }
                    }
                    catch (Exception) { }
            return l;
        }
        static string Gb(long b) { return (b / 1073741824.0).ToString(b % 1073741824 == 0 ? "0" : "0.#", CultureInfo.InvariantCulture) + " GB"; }
        static int VoltCount(GpuOc oc) { try { return oc.Volts().Count; } catch (Exception) { return 0; } }
        // v1.55: "CL16-21-21-42 1T GDM on"
        static string MainTimings(Dictionary<string, string> v)
        {
            Dictionary<string, string> m = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string> x in v) if (!m.ContainsKey(x.Key)) m[x.Key] = x.Value;
            Func<string[], string> g = delegate(string[] ks)
            {
                foreach (string k in ks) { string t; if (m.TryGetValue(k, out t) && t != null && t.Trim().Length > 0) return t.Trim(); }
                return null;
            };
            string cl = g(new string[] { "tCAS", "tCL", "CL" }), rcd = g(new string[] { "tRCDRD", "tRCD" }), rp = g(new string[] { "tRP" }), ras = g(new string[] { "tRAS" });
            string cr = g(new string[] { "CR", "tCR", "Cmd2T" }), gdm = g(new string[] { "GDM" });
            if (cl == null) return "";
            string r = "CL" + cl + (rcd != null ? "-" + rcd : "") + (rp != null ? "-" + rp : "") + (ras != null ? "-" + ras : "");
            if (cr != null) r += " " + (Regex.IsMatch(cr, @"^\d$") ? cr + "T" : cr);
            if (gdm != null) r += " GDM " + (Regex.IsMatch(gdm, "^(En|Ativ|On|Lig|1)", RegexOptions.IgnoreCase) ? "on" : Regex.IsMatch(gdm, "^(Dis|Desat|Off|Desl|0)", RegexOptions.IgnoreCase) ? "off" : gdm);   // v1.56: tambem em portugues
            return r;
        }
        static string Ms(long ms) { return (ms / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " s"; }

        // v1.68 (F6): perfil XMP/EXPO gravado nos pentes (SPD pelo SMBus, so leitura, lido uma vez e guardado), uma linha por modelo
        // v1.70 (H1): o relatorio nao le nem espera: mostra o que a fase da memoria ja leu, ou o motivo
        // pente sem resposta = aviso (antes saia OK). Memoria soldada (LPDDR) nao tem SPD no SMBus: normal
        static string RamStatus(string txt, string type, int sticks, string why, bool finished)
        {
            if (why.Length == 0 || (finished && sticks == 0 && type.StartsWith("LPDDR"))) return "OK|" + txt;
            return "WARNING|" + txt + "; memory stick profile " + (sticks > 0 ? "read only in part" : "not read") + ": " + why;
        }
        static List<string> SpdLinhas()
        {
            List<string> d = new List<string>();
            try
            {
                List<PerfilDoPente> pf = SpdLeitor.Obter();
                if (pf.Count == 0) d.Add("Memory stick profile: not read (" + (SpdLeitor.Nota.Length > 0 ? SpdLeitor.Nota : "no response") + ")");
                else
                {
                    bool amd = SpdLeitor.CpuAmd(); CultureInfo inv = CultureInfo.InvariantCulture;
                    Dictionary<string, int> cnt = new Dictionary<string, int>(); List<string> ord = new List<string>();
                    foreach (PerfilDoPente pp in pf)
                    {
                        string ls;
                        if (pp.Perfis.Count == 0) ls = "no XMP/EXPO profile (JEDEC only)";
                        else
                        {
                            PerfilMemoria pm = SpdPerfil.Principal(pp.Perfis, amd); List<string> ps = new List<string>();
                            foreach (PerfilMemoria x in pp.Perfis)
                                ps.Add(x.Tipo + " " + x.Numero + " " + x.MTs + " MT/s " + x.CL + "-" + x.Trcd + "-" + x.Trp + "-" + x.Tras + " " + x.Vdd.ToString("0.00", inv) + " V" +
                                       (double.IsNaN(x.Vddq) ? "" : " (VDDQ " + x.Vddq.ToString("0.00", inv) + " V, VPP " + x.Vpp.ToString("0.00", inv) + " V)") + (x == pm && pp.Perfis.Count > 1 ? " (main)" : ""));
                            ls = string.Join("; ", ps.ToArray());
                        }
                        string ck = (pp.Peca.Length > 0 ? pp.Peca : "?") + "\x01" + ls;
                        if (!cnt.ContainsKey(ck)) { cnt[ck] = 0; ord.Add(ck); }
                        cnt[ck]++;
                    }
                    if (SpdLeitor.Nota.Length > 0) d.Add("Memory stick profile: part of the slots was skipped (" + SpdLeitor.Nota + ")");
                    foreach (string ck in ord) { int ci = ck.IndexOf('\x01'); d.Add("Memory stick profile " + ck.Substring(0, ci) + (cnt[ck] > 1 ? " (" + cnt[ck] + " sticks)" : "") + ": " + ck.Substring(ci + 1)); }
                }
            }
            catch (Exception ex) { d.Add("Memory stick profile: not read (" + ex.GetType().Name + ")"); }
            return d;
        }

        // ---------------- etapas (cada uma devolve "STATUS|texto" e preenche os detalhes) ----------------
        public List<KeyValuePair<string, Func<List<string>, string>>> Steps()
        {
            List<KeyValuePair<string, Func<List<string>, string>>> s = new List<KeyValuePair<string, Func<List<string>, string>>>();
            Action<string, Func<List<string>, string>> add = delegate(string n, Func<List<string>, string> f) { s.Add(new KeyValuePair<string, Func<List<string>, string>>(n, f)); };

            add("Windows", delegate(List<string> d)
            {
                string k = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion";
                string prod = Reg(k, "ProductName"), dv = Reg(k, "DisplayVersion"), build = Reg(k, "CurrentBuild"), ubr = Reg(k, "UBR");
                if (dv.Length == 0) dv = Reg(k, "ReleaseId");
                int b; int.TryParse(build, out b);
                if (b >= 22000) prod = prod.Replace("Windows 10", "Windows 11");
                winShort = (b >= 22000 ? "W11" : b >= 10240 ? "W10" : "W" + Environment.OSVersion.Version.Major + "." + Environment.OSVersion.Version.Minor) + (dv.Length > 0 ? "-" + dv : "");
                Pc("Windows", prod + (dv.Length > 0 ? " " + dv : "") + " (build " + build + (ubr.Length > 0 ? "." + ubr : "") + ") " + (Environment.Is64BitOperatingSystem ? "64 bits" : "32 bits"));
                string net = Reg(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full", "Version");
                Pc(".NET Framework", net);
                d.Add("Windows language: " + CultureInfo.InstalledUICulture.Name + " · regional format: " + CultureInfo.CurrentCulture.Name);
                return prod.Length > 0 ? "OK|" + prod + (dv.Length > 0 ? " " + dv : "") : "WARNING|Windows name not read";
            });
            // v1.59: arquivos embutidos no .exe (imagens, shaders, DLLs) e copia protegida das tarefas agendadas
            add("Embedded files and installation", delegate(List<string> d)
            {
                List<string> falta = new List<string>();
                foreach (string set in new string[] { "Padrao", "Steampunk", "Neon", "GTA", "Realistic", "Matrix" })
                {
                    int c = Res.Names("Icones." + set + ".").Count;
                    if (c < 14) falta.Add("icons " + set + " (" + c + " of 14)");
                }
                foreach (string f in new string[] { "OcShortcut.ico", "XFastRam.payload.bin", "Gpu.fibra.txt", "Vulkan.fv0.spv", "Vulkan.fv1.spv", "Vulkan.ff.spv", "Vulkan.sf.spv", "Vulkan.tv.spv", "Vulkan.cf.spv", "Vulkan.rf.spv", "Vulkan.bf.spv", "Vulkan.zf.spv", "RamFx.mapa.txt", "SsdFx.base.png", "SsdFx.plat.png", "SsdFx.arm.png" })
                    if (!Res.Has(f)) falta.Add(f);
                int dll = 0;
                foreach (string r in typeof(Res).Assembly.GetManifestResourceNames()) if (r.EndsWith(".dll.gz", StringComparison.OrdinalIgnoreCase) || r.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) dll++;
                int n = Res.Count;
                d.Add(n + " files from src/Recursos · " + dll + " embedded DLLs");
                // v1.60: instalado em Program Files ou portable, e para onde apontam as tarefas
                string cp;
                if (Instalacao.IsInstalled) cp = "installed in " + Instalacao.Dir + " (settings in " + Instalacao.Dados + ")";
                else if (File.Exists(Instalacao.Exe))
                {
                    string v = ""; try { v = FileVersionInfo.GetVersionInfo(Instalacao.Exe).FileVersion; } catch (Exception) { }
                    cp = "running portable from " + Instalacao.Dados + "; there is an installation in " + Instalacao.Dir + " (version " + v + ")";
                }
                else cp = "running portable from " + Instalacao.Dados + " (not installed)";
                d.Add("Program: " + cp);
                // v1.61: espera a conferencia das tarefas (roda ~8 s depois de abrir) terminar, para mostrar o resultado dela
                if (Instalacao.IsInstalled) for (int w = 0; w < 150 && !Instalacao.Mantido; w++) Th.Thread.Sleep(100);
                int fora = 0, sem = 0, falhou = 0, oc = 0, ocSemLnk = 0;
                foreach (string[] t in Instalacao.Tarefas())
                {
                    string cmd = Instalacao.Comando(t[1]);
                    bool inst = Instalacao.ApontaInstalado(cmd);
                    string obs = "";
                    if (!inst && cmd.EndsWith("BunoTunner.exe", StringComparison.OrdinalIgnoreCase))
                    {
                        fora++;
                        if (!File.Exists(cmd)) { sem++; obs = " (the file does not exist: Windows cannot open BunoTunner with this task)"; }
                    }
                    // v1.64: como foi a ultima execucao
                    string ult = "";
                    if (t.Length > 2 && t[2].Length > 0)
                    {
                        string[] u = t[2].Split('|'); int code; bool okc;
                        if (u.Length == 2 && int.TryParse(u[1], out code))
                        {
                            string res = Instalacao.Resultado(code, out okc);
                            if (u[0].Length == 0) ult = " · never ran";
                            else { ult = " · last run " + u[0] + ": " + res; if (!okc) falhou++; }
                        }
                    }
                    // v1.64: atalho de OC: o icone e o atalho na area de trabalho
                    if (t[0].StartsWith("BunoTunner\\OC - "))
                    {
                        oc++;
                        string nome = t[0].Substring("BunoTunner\\OC - ".Length), lnk = "";
                        try { lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), nome + ".lnk"); } catch (Exception) { }
                        if (lnk.Length == 0 || !File.Exists(lnk)) { ocSemLnk++; ult += " · shortcut \"" + nome + "\" is not on the desktop (moved or deleted)"; }
                    }
                    d.Add("Task " + t[0] + " → " + (inst ? "installed BunoTunner" : cmd + obs) + ult);
                }
                if (oc > 0) d.Add("OC shortcut icon: " + (File.Exists(OcShortcut.IconFile) ? "ok" : "not found (" + OcShortcut.IconFile + "; it comes back when you create a shortcut)"));
                if (Instalacao.Corrigidas.Length > 0) d.Add("Fixed now (switched to the installed BunoTunner): " + Instalacao.Corrigidas);
                string perr = Settings.Get("prot.err", "");
                if (perr.Length > 0 && fora > 0) d.Add("The last attempt to switch the tasks to the installed copy failed: " + perr);
                if (Instalacao.IsInstalled && !Instalacao.Mantido) d.Add("(the task check runs ~8 s after opening; it has not run in this session yet)");
                if (falta.Count > 0) return "FAILED|missing: " + string.Join(", ", falta.ToArray());
                if (sem > 0) return "WARNING|" + fora + " task(s) pointing to a BunoTunner.exe outside Program Files (" + sem + " to a file that does not exist)";
                if (fora > 0) return "WARNING|" + fora + " task(s) pointing to a BunoTunner.exe outside Program Files";
                if (falhou > 0) return "WARNING|" + falhou + " task(s) with an error in the last run (see the details)";   // v1.64
                if (oc > 0 && !File.Exists(OcShortcut.IconFile)) return "WARNING|OC shortcut icon not found";
                if (falta.Count > 0) return "FAILED|missing: " + string.Join(", ", falta.ToArray());
                return "OK|" + n + " files, " + dll + " DLLs";
            });
            // v1.64: o .exe em uso e o oficial desta versao? as configuracoes abrem? a pasta Dados aceita gravar?
            add("Program (official file and settings)", delegate(List<string> d)
            {
                List<string> av = new List<string>();
                string res;
                string mine = "";
                try { mine = Instalacao.Sha256(Application.ExecutablePath); } catch (Exception ex) { d.Add("SHA-256 of BunoTunner.exe: could not read it (" + FromWin(ex.Message) + ")"); }
                string pub = null, why = null, tag = Xp.Version;
                try
                {
                    HttpWebRequest rq = Net.Req("https://api.github.com/repos/Buno-o/BunoTunner/releases/tags/" + tag, 15000); rq.Accept = "application/vnd.github+json";
                    using (WebResponse rs = rq.GetResponse())
                    using (StreamReader sr = new StreamReader(rs.GetResponseStream(), Encoding.UTF8))
                    {
                        Match m = Regex.Match(sr.ReadToEnd(), "\"name\"\\s*:\\s*\"BunoTunner\\.exe\".*?\"digest\"\\s*:\\s*\"sha256:([0-9a-fA-F]{64})\"", RegexOptions.Singleline);
                        if (m.Success) pub = m.Groups[1].Value.ToLowerInvariant(); else why = "the " + tag + " release does not include the SHA-256";
                    }
                    Diag.Net("api.github.com", "ok");
                }
                catch (Exception ex)
                {
                    WebException we = ex as WebException; HttpWebResponse hr = we == null ? null : we.Response as HttpWebResponse;
                    why = hr != null && (int)hr.StatusCode == 404 ? tag + " is not published on GitHub (test version?)" : "GitHub did not respond (" + FromWin(ex.Message) + ")";
                    Diag.Net("api.github.com", hr != null ? ((int)hr.StatusCode).ToString() : FromWin(ex.Message));
                    Net.Close(ex);
                }
                if (pub != null && mine.Length > 0)
                {
                    if (pub == mine) { d.Add("BunoTunner.exe: this is the official file of " + tag + " (SHA-256 matches the one published on GitHub)"); res = "official file"; }
                    else { d.Add("BunoTunner.exe: DIFFERENT from the one published on GitHub for " + tag + " (file changed, corrupted or compiled separately)"); av.Add("BunoTunner.exe differs from the one published on GitHub"); res = "file differs from the official one"; }
                }
                else { d.Add("BunoTunner.exe: not checked — " + (why ?? "no SHA-256 for the file")); res = "file not checked"; }
                // configuracoes
                string ini = Path.Combine(Instalacao.Dados, "BunoTunner.ini");
                foreach (string f in new string[] { ini, ini + ".bak" })
                {
                    string nm = Path.GetFileName(f);
                    if (!File.Exists(f)) { d.Add(nm + ": does not exist" + (f == ini ? " (nothing saved yet?)" : " (safety copy: it appears on the 2nd save)")); continue; }
                    try
                    {
                        int ok = 0, bad = 0;
                        foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
                        {
                            if (line.Trim().Length == 0) continue;
                            if (line.IndexOf('=') > 0) ok++; else bad++;
                        }
                        d.Add(nm + ": " + ok + " settings" + (bad > 0 ? ", " + bad + " invalid line(s)" : "") + " · saved on " + File.GetLastWriteTime(f).ToString("yyyy-MM-dd HH:mm"));
                        if (bad > 0) av.Add(nm + " with " + bad + " invalid line(s)");
                        if (ok == 0 && f == ini) av.Add(nm + " is empty");
                    }
                    catch (Exception ex) { d.Add(nm + ": does not open (" + FromWin(ex.Message) + ")"); av.Add(nm + " does not open"); }
                }
                try
                {
                    string t = Path.Combine(Instalacao.Dados, "write-test.tmp");
                    File.WriteAllText(t, "BunoTunner"); bool lido = File.ReadAllText(t) == "BunoTunner"; File.Delete(t);
                    d.Add("Settings folder (" + Instalacao.Dados + "): writes and reads " + (lido ? "ok" : "with differences"));
                    if (!lido) av.Add("the settings folder did not return what was written");
                }
                catch (Exception ex) { d.Add("Settings folder (" + Instalacao.Dados + "): does not accept writing (" + FromWin(ex.Message) + ")"); av.Add("the settings folder does not accept writing"); }
                if (av.Count > 0) return "WARNING|" + string.Join(" · ", av.ToArray());
                return "OK|" + res + " · settings ok";
            });
            add("CPU", delegate(List<string> d)
            {
                List<string[]> w = Wmi("SELECT Name, Manufacturer, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, SocketDesignation FROM Win32_Processor",
                    "Name", "Manufacturer", "NumberOfCores", "NumberOfLogicalProcessors", "MaxClockSpeed", "SocketDesignation");
                if (w.Count == 0) return "FAILED|WMI (Win32_Processor) did not respond";
                string[] p = w[0];
                cpuVendor = Brands.Cpu(p[1], p[0]);
                string mc = "";
                try
                {
                    byte[] ub = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "Update Revision", null) as byte[];
                    if (ub != null && ub.Length >= 8) { uint v = BitConverter.ToUInt32(ub, 4); if (v == 0) v = BitConverter.ToUInt32(ub, 0); if (v != 0) mc = "microcode 0x" + v.ToString("X"); }
                }
                catch (Exception) { }
                Pc("CPU", Regex.Replace(p[0], @"\s+", " ").Trim() + " (" + p[2] + "C/" + p[3] + "T" + (p[5].Length > 0 ? ", " + p[5] : "") + (mc.Length > 0 ? ", " + mc : "") + ")");
                if (w.Count > 1) d.Add("Physical processors: " + w.Count);
                d.Add("Manufacturer: " + cpuVendor + " · maximum clock (WMI): " + p[4] + " MHz");
                return "OK|" + p[2] + " cores / " + p[3] + " threads";
            });
            add("Motherboard (WMI + SMBIOS, chipset, BIOS" + (IsAmdCpu() ? ", AGESA" : "") + ")", delegate(List<string> d)   // v1.56: AGESA so em AMD
            {
                MoboData m = MoboInfo.Collect();
                mobo = m; socket = m.Socket;
                Pc("Motherboard", (m.Brand + " " + m.Model).Trim() + (m.Rev.Length > 0 ? " (rev " + m.Rev + ")" : "") + (m.Laptop ? " · notebook" : ""));
                Pc("Chipset", m.Chipset);
                Pc("BIOS", (m.BiosVendor + " " + m.BiosVer).Trim() + (m.BiosDate.Length > 0 ? " (" + m.BiosDate + ")" : ""));
                string agSrc = "";
                if (m.Agesa.Length > 0) Pc("AGESA", m.Agesa + " (read from the firmware)");
                else if (cpuVendor == "AMD" && MoboWeb.HasReader(m))
                {
                    // v1.56: o AGESA que a BIOS nao informa e procurado ja aqui (antes esta etapa dava aviso mesmo quando o site tinha)
                    try { find = MoboWeb.Find(m); } catch (Exception) { find = null; }
                    string a = FwScan.FromVendor(m, find, out agSrc);
                    if (a.Length > 0)
                    {
                        m.Agesa = a; m.AgesaSrc = agSrc;
                        Pc("AGESA", a + " — " + agSrc);
                        foreach (string[] r in m.Rows) if (r[0] == "AGESA version (AMD)") r[1] = a + " — " + agSrc;
                    }
                    else agSrc = "";
                }
                foreach (string[] r in m.Rows)
                {
                    if (r[0].StartsWith("---")) { d.Add(r[0]); continue; }
                    if (Regex.IsMatch(r[0], "série|serial|UUID", RegexOptions.IgnoreCase)) continue;
                    d.Add(r[0] + ": " + r[1]);
                }
                if (m.Model.Length == 0) return "FAILED|motherboard model not identified";
                if (m.Chipset.Length == 0) return "WARNING|chipset not identified (" + m.Model + ")";
                if (cpuVendor == "AMD" && m.Agesa.Length == 0) return "WARNING|AGESA not reported by the BIOS" + (MoboWeb.HasReader(m) ? (find != null && find.SemResposta ? " and the website of " + m.Brand + " did not respond (2 attempts)" : " nor found in the descriptions on the website") : "");   // v1.62
                return "OK|" + (m.Brand + " " + m.Model).Trim() + (agSrc.Length > 0 ? " · AGESA from the website" : "");
            });
            add("RAM — modules", delegate(List<string> d)
            {
                List<RamMod> mods = RamInfo.Collect();
                int spdN = SpdLeitor.Obter().Count; string spdWhy = SpdLeitor.Nota; bool spdEnd = SpdLeitor.Terminou;
                List<string> spdL = SpdLinhas();
                if (mods.Count == 0) { d.AddRange(spdL); return "FAILED|no module read (WMI Win32_PhysicalMemory)"; }
                long tot = 0; List<string> parts = new List<string>();
                foreach (RamMod r in mods)
                {
                    tot += r.Cap;
                    string pn = (r.Maker + " " + r.Part).Trim();
                    d.Add(RamInfo.Label(r.Slot, r.Bank) + ": " + Gb(r.Cap) + " " + r.Type + " " + (r.Conf > 0 ? r.Conf : r.Speed) + " MT/s" + (r.Speed > 0 && r.Conf > 0 && r.Conf > r.Speed ? " (JEDEC default " + r.Speed + ", running with XMP/EXPO)" : r.Speed > 0 && r.Conf > 0 && r.Conf < r.Speed ? " (the module supports " + r.Speed + ")" : "") +
                        (pn.Length > 0 ? " — " + pn : "") + (r.Volt > 0 ? " — " + (r.Volt / 1000.0).ToString("0.00", CultureInfo.InvariantCulture) + " V" : "") + (r.Rank > 0 ? " — " + r.Rank + " rank" : "") + (r.Ecc ? " — ECC" : ""));
                    if (pn.Length > 0 && !parts.Contains(pn)) parts.Add(pn);
                }
                d.AddRange(spdL);
                if (spdN >= mods.Count) spdWhy = "";   // todos os pentes lidos: so um lugar vazio foi pulado
                RamMod f = mods[0];
                Pc("RAM", Gb(tot) + " " + f.Type + " " + (f.Conf > 0 ? f.Conf : f.Speed) + " MT/s — " + mods.Count + " module" + (mods.Count > 1 ? "s" : "") + (parts.Count > 0 ? " (" + string.Join(" / ", parts.ToArray()) + ")" : ""));
                return RamStatus(mods.Count + " module(s), " + Gb(tot), f.Type, spdN, spdWhy, spdEnd);
            });
            add("RAM — timings", delegate(List<string> d)
            {
                MemRead.Result r = MemRead.Read();
                List<string> kv = new List<string>();
                foreach (KeyValuePair<string, string> x in r.V) kv.Add(x.Key + " " + x.Value);
                if (kv.Count > 0)
                {
                    d.Add(string.Join(" · ", kv.ToArray()));
                    d.Add("Source: " + r.Source + (r.Kind.Length > 0 ? " (" + r.Kind + ")" : ""));
                    string main = MainTimings(r.V);   // v1.55: CL-tRCD-tRP-tRAS (antes pegava os 6 primeiros valores da lista)
                    if (main.Length > 0) PcAdd("RAM", " · " + main);
                }
                if (r.Note.Length > 0) d.Add("Note: " + r.Note);
                if (kv.Count >= 4) return "OK|" + kv.Count + " values (" + r.Source + ")";
                if (kv.Count > 0) return "WARNING|only " + kv.Count + " values (" + r.Source + ")";
                if (!PawnIo.Installed()) return "WARNING|PawnIO is required to read the timings directly from the processor (\"PawnIO\" button at the top of the program)";   // v1.57
                return "FAILED|" + (r.Note.Length > 0 ? r.Note : "no timing read");
            });
            add("GPU — graphics cards, driver and VBIOS", delegate(List<string> d)
            {
                List<Gpu> gs = Snap(SensorHub.Gpus);
                List<string> names = new List<string>(), vend = new List<string>();
                foreach (Gpu g in gs)
                {
                    d.Add("[" + g.Name + "]");
                    string drv = "", vb = "";
                    try
                    {
                        foreach (string[] r in g.Specs())
                        {
                            if (Regex.IsMatch(r[0], "UUID|série|serial", RegexOptions.IgnoreCase)) continue;
                            if (r[0].StartsWith("---") && (r[1] ?? "").Trim().Length == 0) d.Add("  " + r[0]);   // v1.61: titulo, sem ":"
                            else d.Add("  " + r[0] + ": " + r[1]);
                            if ((r[0].StartsWith("Driver") || r[0] == "NVIDIA driver") && drv.Length == 0) drv = r[1];   // v1.70 (H3): o rotulo da NVIDIA mudou na v1.69
                            if (r[0] == "VBIOS") vb = r[1];
                        }
                    }
                    catch (Exception ex) { d.Add("  error reading the specifications: " + ex.GetType().Name + " — " + FromWin(ex.Message)); }
                    names.Add(g.Name + (drv.Length > 0 ? " · driver " + drv : "") + (vb.Length > 0 ? " · VBIOS " + vb : ""));
                    string v = g.Nv ? "NV" : g.Vendor == "AMD" ? "AMD" : g.Vendor == "Intel" ? "INTEL" : (g.Vendor ?? "GPU").ToUpperInvariant();
                    if (!vend.Contains(v)) vend.Add(v);
                }
                foreach (string[] w in Wmi("SELECT Name, DriverVersion, DriverDate FROM Win32_VideoController", "Name", "DriverVersion", "DriverDate"))
                    d.Add("Windows: " + w[0] + " — driver " + w[1] + (w[2].Length >= 8 ? " (" + w[2].Substring(0, 4) + "-" + w[2].Substring(4, 2) + "-" + w[2].Substring(6, 2) + ")" : ""));   // v1.70 (H5): ano-mes-dia
                if (gs.Count == 0) return "FAILED|no GPU found by the BunoTunner readers";
                Pc("GPU", string.Join(" + ", names.ToArray()));
                gpuShort = string.Join("+", vend.ToArray());
                return "OK|" + gs.Count + " GPU(s)";
            });
            add("GPU — overclock, fan and voltage (limits only, nothing is applied)", delegate(List<string> d)
            {
                int ok = 0, n = 0, ns = 0; List<string> why = new List<string>(), nsName = new List<string>();
                foreach (Gpu g in Snap(SensorHub.Gpus))
                {
                    n++;
                    GpuOc oc = g.Oc;
                    if (oc != null) { try { oc.Refresh(); } catch (Exception) { } }   // v1.57: so le os limites (antes so a GPU selecionada na pagina era lida)
                    if (oc == null && g.OcUnsupported) { ns++; nsName.Add(g.Name); d.Add(g.Name + ": no overclock — " + g.OcWhy); continue; }   // v1.56
                    if (oc != null && !oc.Core.Ok && !oc.Mem.Ok && !oc.Power.Ok && !oc.Temp.Ok && !oc.CanFan && VoltCount(oc) == 0)
                    {
                        // v1.57: nada ajustavel: integrada = nao suportado; dedicada = aviso (ajuste manual desligado no driver?)
                        if (g.Integrated) { ns++; nsName.Add(g.Name); d.Add(g.Name + ": no overclock — integrated GPU: the driver offers no adjustments" + (oc.Note.Length > 0 ? " (" + oc.Note + ")" : "")); continue; }
                        d.Add(g.Name + ": no adjustment allowed by the driver" + (oc.Note.Length > 0 ? " — " + oc.Note : ""));
                        why.Add(g.Name + ": no adjustment allowed by the driver");
                        continue;
                    }
                    if (oc == null) { d.Add(g.Name + ": no OC control — " + g.OcWhy); why.Add(g.Name + ": " + g.OcWhy); continue; }
                    ok++;
                    Func<string, OcCap, string> cap = delegate(string nm, OcCap c) { return nm + " " + (c.Ok ? c.Min + ".." + c.Max + " " + c.Unit + " (now " + c.Cur + ")" : "unavailable" + (c.Why.Length > 0 ? " — " + c.Why : "")); };
                    d.Add(g.Name + ": " + oc.Backend + (oc.Note.Length > 0 ? " (" + oc.Note + ")" : ""));
                    d.Add("  " + cap("Core", oc.Core) + " | " + cap("Memory", oc.Mem));
                    d.Add("  " + cap("Power", oc.Power) + " | " + cap("Temperature", oc.Temp));
                    d.Add("  Fan: " + (oc.CanFan ? "control available" : "no control") + (oc.FanInfo.Length > 0 ? " (" + oc.FanInfo + ")" : "") + " · clock lock: " + (oc.CanLock ? "yes" : "no"));
                    try
                    {
                        List<string> vs = new List<string>();
                        foreach (VoltCtl v in oc.Volts()) vs.Add(v.Name + " " + (v.Ok ? v.Min + ".." + v.Max + " " + v.Unit + " (now " + v.Cur + ")" : "unavailable" + (v.Why.Length > 0 ? " — " + v.Why : "")));
                        string vn = oc.VoltNote();
                        d.Add("  Voltage: " + (vs.Count > 0 ? string.Join(" · ", vs.ToArray()) : "no control") + (vs.Count == 0 && vn.Length > 0 ? " · " + vn : ""));   // v1.57: a nota so vale sem controles
                        double? cv = oc.CoreVolt();
                        if (cv.HasValue) d.Add("  Core voltage now: " + cv.Value.ToString("0.000", CultureInfo.InvariantCulture) + " V");
                    }
                    catch (Exception ex) { d.Add("  Voltage: error reading — " + ex.GetType().Name + " — " + FromWin(ex.Message)); }
                }
                if (n == 0) return "N/SUP|no GPU";
                int sup = n - ns;
                string nsTxt = ns > 0 ? " (no overclock in the driver: " + string.Join(", ", nsName.ToArray()) + ")" : "";
                if (sup == 0) return "N/SUP|no GPU with overclock through the driver" + nsTxt;
                if (ok == sup) return "OK|" + ok + " of " + sup + " compatible GPU(s) with OC available" + nsTxt;
                return (ok > 0 ? "WARNING|" + ok + " of " + sup + " with OC — " : "FAILED|") + string.Join("; ", why.ToArray()) + nsTxt;
            });
            add("GPU libraries (NVML, NvAPI, ADL, IGCL)", delegate(List<string> d)
            {
                bool nv = false, amd = false, intel = false;
                foreach (Gpu g in Snap(SensorHub.Gpus)) { if (g.Nv || g.Vendor == "NVIDIA") nv = true; else if (g.Vendor == "AMD") amd = true; else if (g.Vendor == "Intel" && !Gpu.IntelIntegrated(g.Name)) intel = true; }   // v1.56: IGCL so faz falta na Intel Arc dedicada
                string sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
                string nvml = null; try { nvml = Nvml.Driver(); } catch (Exception) { }
                bool nvapi = File.Exists(Path.Combine(sys, "nvapi64.dll")) || File.Exists(Path.Combine(sys, "nvapi.dll"));
                bool adl = File.Exists(Path.Combine(sys, "atiadlxx.dll")), igcl = Igcl.LibFound || File.Exists(Path.Combine(sys, "ControlLib.dll"));   // v1.56: o programa tambem acha a DLL no DriverStore
                string line = "NVML " + (!string.IsNullOrEmpty(nvml) ? "ok (" + nvml + ")" : "—") + " · NvAPI " + (nvapi ? "ok" : "—") + " · ADL " + (adl ? "ok" : "—") + " · IGCL " + (igcl ? "ok" : "—");
                Pc("Libraries", line + " · PawnIO " + (PawnIo.Installed() ? "installed" : "not installed"));
                d.Add(line);
                List<string> miss = new List<string>();
                if (nv && string.IsNullOrEmpty(nvml)) miss.Add("NVML did not respond");
                if (nv && !nvapi) miss.Add("nvapi64.dll missing");
                if (amd && !adl) miss.Add("atiadlxx.dll missing");
                if (intel && !igcl) miss.Add("ControlLib.dll missing (required for Intel Arc)");
                return miss.Count == 0 ? "OK|" + line : "FAILED|" + string.Join("; ", miss.ToArray());
            });
            add("PawnIO (driver for the motherboard sensors and the timings)", delegate(List<string> d)
            {
                return PawnIo.Installed() ? "OK|installed" : "WARNING|not installed (motherboard sensors and RAM timings are limited)";
            });
            add("Sensors", delegate(List<string> d)
            {
                List<Sn> all = Snap(SensorHub.GpuSensors); all.AddRange(Snap(SensorHub.PcSensors));
                if (all.Count == 0) return "FAILED|no sensor" + (string.IsNullOrEmpty(SensorHub.Error) ? "" : " — " + SensorHub.Error);
                Dictionary<string, int[]> g = new Dictionary<string, int[]>(); List<string> go = new List<string>();
                int none = 0;
                bool tarde = Startup.Seconds >= 30;   // com 30 s ou mais aberto, "sem valor" nao e mais efeito de abrir cedo
                // v1.64: separa o que fica sem valor de proposito (reserva do Windows desligada) e o que o driver nao informa nesta placa
                Dictionary<string, Gpu> porGrupo = new Dictionary<string, Gpu>();
                foreach (Gpu gp in Snap(SensorHub.Gpus)) { porGrupo["Windows - " + gp.Name] = gp; porGrupo["NVML - " + gp.Name] = gp; }
                Dictionary<string, int[]> nvml = new Dictionary<string, int[]>();   // por grupo NVML: {total, sem valor}
                foreach (Sn sn in all)
                {
                    if (sn.Group == null || !sn.Group.StartsWith("NVML - ")) continue;
                    int[] c; if (!nvml.TryGetValue(sn.Group, out c)) { c = new int[2]; nvml[sn.Group] = c; }
                    c[0]++; float? v = null; try { if (sn.Get != null) v = sn.Get(); } catch (Exception) { }
                    if (!v.HasValue || float.IsNaN(v.Value)) c[1]++;
                }
                Dictionary<string, List<string>> semLeitura = new Dictionary<string, List<string>>(); List<string> slOrdem = new List<string>();
                List<string> semValor = new List<string>();   // v1.62: nomes dos que continuam sem valor (so com 30 s ou mais aberto)
                foreach (Sn sn in all)
                {
                    string k = sn.IsGpu ? "GPU" : (sn.Group ?? "?");
                    int[] c; if (!g.TryGetValue(k, out c)) { c = new int[4]; g[k] = c; go.Add(k); }   // {total, sem valor, reserva desligada, sem leitura nesta placa}
                    c[0]++;
                    float? v = null; try { if (sn.Get != null) v = sn.Get(); } catch (Exception) { }
                    if (v.HasValue && !float.IsNaN(v.Value)) continue;
                    Gpu dono; porGrupo.TryGetValue(sn.Group ?? "", out dono);
                    bool resDesl = false; try { resDesl = sn.Reserva != null && dono != null && dono.HasNative(sn.Reserva); } catch (Exception) { }
                    if (resDesl) { c[2]++; continue; }
                    int[] nv = null; if (sn.Group != null && sn.Group.StartsWith("NVML - ")) nvml.TryGetValue(sn.Group, out nv);
                    // reserva ativa esperando o driver, ou sensor do NVML que esta placa nao informa (se o NVML inteiro estiver sem valor, ai e problema)
                    if (tarde && (sn.Reserva != null || (nv != null && nv[1] < nv[0])))
                    {
                        c[3]++;
                        List<string> lst; if (!semLeitura.TryGetValue(sn.Group, out lst)) { lst = new List<string>(); semLeitura[sn.Group] = lst; slOrdem.Add(sn.Group); }
                        if (!lst.Contains(sn.Name ?? "?")) lst.Add(sn.Name ?? "?");
                        continue;
                    }
                    c[1]++; none++;
                    string nm = ((sn.Group ?? k).TrimEnd() + " > " + (sn.Name ?? "?") + (string.IsNullOrEmpty(sn.Type) ? "" : " (" + sn.Type + ")")).Trim();
                    if (!semValor.Contains(nm)) semValor.Add(nm);
                }
                foreach (string k in go)
                {
                    int[] c = g[k];
                    d.Add(k.TrimEnd() + ": " + (c[0] - c[2]) + " sensors" + (c[2] > 0 ? " (+" + c[2] + " Windows fallback sensors, turned off: the default reader already reads these types)" : "")
                        + (c[3] > 0 ? " · " + c[3] + " with no reading on this graphics card (normal)" : "") + (c[1] > 0 ? " (" + c[1] + " with no value now)" : ""));
                }
                if (slOrdem.Count > 0)
                {
                    d.Add("No reading on this graphics card (normal: the driver does not report it, or the Windows fallback is waiting for the driver):");
                    foreach (string grp in slOrdem) d.Add("  " + grp + ": " + string.Join(", ", semLeitura[grp].ToArray()));
                }
                if (semValor.Count > 0 && tarde)
                {
                    d.Add("No value after " + Startup.Seconds.ToString("0") + " s open (" + semValor.Count + "):");
                    for (int i = 0; i < semValor.Count && i < 40; i++) d.Add("  " + semValor[i]);
                    if (semValor.Count > 40) d.Add("  (+" + (semValor.Count - 40) + ")");
                }
                // v1.64: leitura travada: temperatura real (fora discos/bateria) ou clock de nucleo da CPU com o mesmo valor por 60 s ou mais
                if (Startup.Seconds >= 90)
                {
                    List<string> trav = new List<string>(); DateTime agora = DateTime.UtcNow;
                    foreach (Sn sn in all)
                    {
                        if (!sn.Seen || sn.Mudou == DateTime.MinValue || (agora - sn.Mudou).TotalSeconds < 60) continue;
                        string grp = sn.Group ?? "";
                        bool temp = sn.IsRealTemp && !grp.StartsWith("Storage") && !grp.StartsWith("Battery");
                        bool clk = sn.Type == "Clock" && grp.StartsWith("Processor") && (sn.Name ?? "").StartsWith("Core #");
                        if (!temp && !clk) continue;
                        float? lv = sn.Last; if (!lv.HasValue) continue;
                        trav.Add(grp.TrimEnd() + " > " + sn.Name + " = " + sn.Fmt(lv) + " for " + ((int)(agora - sn.Mudou).TotalSeconds) + " s");
                    }
                    if (trav.Count > 0)
                    {
                        d.Add("Same value for 60 s or more (can be normal with the PC idle; if it happens again with the PC in use, the reading is stuck) (" + trav.Count + "):");
                        for (int i = 0; i < trav.Count && i < 20; i++) d.Add("  " + trav[i]);
                    }
                    else d.Add("Stuck readings: none (core temperatures and clocks are changing)");
                }
                // v1.67: icones de sensor na bandeja (so le o .ini: nao cria nem muda icone)
                try
                {
                    List<TrayIconDef> ti = TrayIcons.Saved();
                    if (ti.Count == 0) d.Add("Tray icons: none");
                    else
                    {
                        HashSet<string> ks = new HashSet<string>(); foreach (Sn sn in all) ks.Add(sn.Key);
                        List<string> falta = new List<string>(), fontes = new List<string>();
                        foreach (TrayIconDef td in ti)
                        {
                            if (!ks.Contains(td.Key)) falta.Add(TrayIcons.KeyName(td.Key));
                            string fo = td.FontName + (td.Bold ? " bold" : "") + (TrayIcons.FontOk(td.FontName) ? "" : " (not installed" + (TrayIcons.FontOk("Tahoma") ? ": shown in Tahoma)" : ")"));
                            if (!fontes.Contains(fo)) fontes.Add(fo);
                        }
                        bool ligado = Settings.Get("trayico.on", "1") == "1";
                        d.Add("Tray icons: " + ti.Count + " (" + (ligado ? "on" : "off") + "; " + (ti.Count - falta.Count) + " sensor(s) found, " + falta.Count + " not found"
                            + (falta.Count > 0 && !tarde ? " - program opened less than 30 s ago, phase 2 may not have arrived yet" : "") + "; font: " + string.Join(", ", fontes.ToArray()) + ")"
                            + (ligado && Settings.Get("trayico.hide", "0") == "1" ? " · normal BunoTunner icon hidden" : ""));
                        foreach (string nf in falta) d.Add("  not found: " + nf);
                    }
                }
                catch (Exception ex) { d.Add("Tray icons: could not read them (" + ex.GetType().Name + ")"); }
                if (!string.IsNullOrEmpty(SensorHub.Error)) d.Add("Reported error: " + SensorHub.Error);
                return none * 3 > all.Count ? "WARNING|" + all.Count + " sensors, " + none + " with no value" : "OK|" + all.Count + " sensors in " + go.Count + " groups";   // (v1.64: "none" nao conta a reserva desligada nem o que a placa nao informa)
            });
            add("Motherboard sensors (Super I/O / embedded controller)", delegate(List<string> d)
            {
                int n = 0; List<string> chips = new List<string>();
                foreach (Sn sn in Snap(SensorHub.PcSensors))
                {
                    string c = SensorHub.BoardChip(sn.Group);   // v1.55: antes procurava o nome errado do grupo (aviso falso)
                    if (c == null) continue;
                    n++; if (!chips.Contains(c)) chips.Add(c);
                }
                if (n > 0) return "OK|" + string.Join(", ", chips.ToArray()) + " — " + n + " sensors";
                if (mobo != null && mobo.Laptop) return "N/SUP|laptop without a recognized sensor controller";
                return "WARNING|no Super I/O chip found" + (PawnIo.Installed() ? "" : " — PawnIO is required (\"PawnIO\" button at the top of the program)");
            });
            add("Fans", delegate(List<string> d)
            {
                int fans = 0, ctl = 0, gf = 0;
                foreach (Sn sn in Snap(SensorHub.PcSensors)) { if (sn.Type == "Fan") fans++; else if (sn.Type == "Control") ctl++; }
                foreach (Gpu g in Snap(SensorHub.Gpus)) if (g.Oc != null && g.Oc.CanFan) gf++;
                d.Add("RPM readings on the PC: " + fans + " · controls on the PC: " + ctl + " · GPUs with control: " + gf);
                if (fans + ctl == 0 && !PawnIo.Installed() && (mobo == null || !mobo.Laptop))   // v1.57
                    return "WARNING|motherboard fans not read: PawnIO is required (\"PawnIO\" button at the top of the program)" + (gf > 0 ? " · " + gf + " GPU(s) with control" : "");
                if (fans + ctl + gf > 0) return "OK|" + fans + " with RPM, " + ctl + " controllable on the PC, " + gf + " GPU(s)";
                if (mobo != null && mobo.Laptop) return "N/SUP|laptop: the fans are controlled by the laptop itself (manufacturer EC), with no reading through Windows";   // v1.56
                return "WARNING|no fan found";
            });
            add("Disks (Windows, S.M.A.R.T., NVMe, RAID)", delegate(List<string> d)
            {
                string err;
                List<DiskInfo> l = StoragePage.ReadAll(out err);
                if (l.Count == 0) return "FAILED|" + (err ?? "no disk");
                // v1.59: na ordem do numero do disco (antes saia 0, 2, 1)
                l.Sort(delegate(DiskInfo a, DiskInfo b) { int x, y; bool ax = int.TryParse(a.Id, out x), by = int.TryParse(b.Id, out y); return ax && by ? x.CompareTo(y) : ax ? -1 : by ? 1 : string.CompareOrdinal(a.Id, b.Id); });
                List<string> sum = new List<string>(); int smart = 0, nvme = 0, nvOk = 0, bad = 0;
                foreach (DiskInfo x in l)
                {
                    if (x.Smart.Count > 0) smart++;
                    if (x.Bus == "NVMe") { nvme++; if (x.NvUsed >= 0) nvOk++; }
                    string h = StoragePage.Health(x);
                    if (h == StoragePage.HRuim || h == StoragePage.HAtencao) bad++;
                    List<string> letters = new List<string>(); bool raid = false;
                    foreach (DiskInfo.Part p in x.Parts) { if (p.Letter.Length > 0 && !letters.Contains(p.Letter + ":")) letters.Add(p.Letter + ":"); if (p.Raid.Length > 0) raid = true; }
                    d.Add("Disk " + x.Id + ": " + x.Name + " · " + x.Bus + " · " + x.Media + " · " + DiskInfo.Bin(x.Size) + " · firmware " + x.Fw + " · health " + h +
                        (double.IsNaN(x.Life) ? "" : " · remaining life " + x.Life.ToString("0") + "%") + (double.IsNaN(x.Temp) ? "" : " · " + x.Temp.ToString("0") + " °C") +
                        (double.IsNaN(x.Hours) ? "" : " · " + x.Hours.ToString("0") + " h powered on") +
                        (x.Bus == "NVMe" && x.Smart.Count == 0 ? " · S.M.A.R.T.: " + (x.NvUsed >= 0 ? "from the NVMe log" : "NVMe log not read") :   // v1.62: NVMe nao tem a tabela de atributos do SATA
                         " · S.M.A.R.T. " + x.Smart.Count + " attributes" + (x.Bus == "NVMe" ? " · NVMe log " + (x.NvUsed >= 0 ? "ok" : "not read") : "")) +
                        (letters.Count > 0 ? " · " + string.Join(" ", letters.ToArray()) : "") + (raid ? " · RAID/Storage Space" : "") + (x.Reason.Length > 0 ? " · reason: " + x.Reason : ""));
                    if (x.Media != "RAM") sum.Add(x.Name + " " + DiskInfo.Bin(x.Size) + " (" + x.Bus + ")");
                }
                Pc("Disks", string.Join(" · ", sum.ToArray()));
                string tail = (bad > 0 ? " · " + bad + " with " + StoragePage.HAtencao + "/" + StoragePage.HRuim + " health" : "");
                if (nvme > nvOk) return "WARNING|" + l.Count + (l.Count == 1 ? " disk" : " disks") + "; NVMe log not read on " + (nvme - nvOk) + " of " + nvme + tail;
                return "OK|" + l.Count + (l.Count == 1 ? " disk" : " disks") + ", S.M.A.R.T. on " + smart + (nvme > 0 ? ", NVMe log " + nvOk + "/" + nvme : "") + tail;
            });
            add("Internet / network (adapter list only)", delegate(List<string> d)
            {
                int up = 0;
                foreach (System.Net.NetworkInformation.NetworkInterface ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                {
                    try
                    {
                        if (ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Tunnel) continue;
                        bool on = ni.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up;
                        if (on) up++;
                        d.Add(ni.Description + " · " + ni.NetworkInterfaceType + " · " + (on ? (ni.Speed / 1000000) + " Mb/s" : "disconnected"));
                    }
                    catch (Exception) { }
                }
                return up > 0 ? "OK|" + up + " adapter(s) connected" : "WARNING|no adapter connected";
            });
            // v1.64: curvas/modos de ventoinha e alertas salvos que apontam para algo que nao existe mais (ex.: depois de trocar GPU ou driver)
            add("Saved fans and alerts (check only)", delegate(List<string> d)
            {
                if (Startup.Seconds < 15) for (int w = 0; w < 150 && Startup.Seconds < 15; w++) Th.Thread.Sleep(100);   // os sensores da 2a fase entram em ~4 s
                List<Sn> all = Snap(SensorHub.GpuSensors); all.AddRange(Snap(SensorHub.PcSensors));
                HashSet<string> keys = new HashSet<string>(), canais = new HashSet<string>();
                foreach (Sn sn in all) keys.Add(sn.Key);
                foreach (Gpu gp in Snap(SensorHub.Gpus)) canais.Add("gpu:" + gp.Name);
                foreach (Sn sn in Snap(SensorHub.PcSensors)) if (sn.Type == "Control" || sn.Type == "Fan") canais.Add(sn.Key);
                List<string> av = new List<string>();
                int modos = 0, curvas = 0;
                foreach (string[] kv in Settings.Keys("fan.mode."))
                {
                    if (kv[1] != "1" && kv[1] != "2") continue;
                    string ch = kv[0].Substring("fan.mode.".Length); modos++;
                    string nome = ch.Replace("~:~", " > ");
                    if (!canais.Contains(ch)) { av.Add("fan \"" + nome + "\" (" + (kv[1] == "2" ? "curve" : "fixed") + ") no longer exists on this PC"); continue; }
                    if (kv[1] == "2")
                    {
                        curvas++;
                        FanCurve f = null; try { f = FanCurve.Load(Settings.Get("fan.curve." + ch, "")); } catch (Exception) { }
                        if (f == null) av.Add("curve of the fan \"" + nome + "\" does not open");
                        else if (f.Src.StartsWith("sn:") && !keys.Contains(f.Src.Substring(3))) av.Add("curve of the fan \"" + nome + "\" uses the sensor \"" + f.Src.Substring(3).Replace("~:~", " > ") + "\", which no longer exists (the curve has no temperature)");
                    }
                }
                d.Add("Fans with a saved mode: " + modos + " (" + curvas + " with a curve)");
                int alertas = 0;
                string al = Settings.Get("alerts", "");
                if (al.Length > 0)
                    foreach (string e in al.Split(new string[] { "~|~" }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        string[] p = e.Split(new string[] { "~=~" }, StringSplitOptions.None);
                        if (p.Length != 2) continue;
                        alertas++;
                        if (!keys.Contains(p[0])) av.Add("alert of the sensor \"" + p[0].Replace("~:~", " > ") + "\" does not trigger: the sensor no longer exists");
                    }
                d.Add("Saved alerts: " + alertas);
                foreach (string a in av) d.Add("  " + a);
                if (av.Count > 0) return "WARNING|" + av.Count + " item(s) pointing to a fan/sensor that no longer exists";
                return "OK|" + modos + " fan(s) with a saved mode, " + alertas + " alert(s), everything found";
            });
            // v1.64: overlay: RivaTuner, leitura de FPS, atalho e arquivos .bto
            add("Overlay (RivaTuner, FPS, shortcut, .bto)", delegate(List<string> d)
            {
                List<string> av = new List<string>();
                d.Add("Overlay: " + (Overlay.On ? (Overlay.Hidden ? "on (hidden)" : "on") : "off"));
                string rv = null; try { rv = Rtss.Versao(); } catch (Exception) { }
                d.Add("RivaTuner (RTSS): " + (rv != null ? "open and talking to BunoTunner (shared memory v" + rv + ")" : "closed (the overlay uses BunoTunner's own window)"));
                if (FpsMon.Running) d.Add("FPS reading (ETW): working");
                else if (!string.IsNullOrEmpty(FpsMon.Error)) { d.Add("FPS reading (ETW): " + FpsMon.Error); if (Overlay.On) av.Add("the FPS reading does not start: " + FpsMon.Error); }
                else d.Add("FPS reading (ETW): stopped (it only starts with the overlay on)");
                if (Overlay.KeyVk == 0) d.Add("Overlay shortcut: none");
                else
                {
                    d.Add("Overlay shortcut: " + Overlay.KeyName() + " — " + (Overlay.KeyOk ? "accepted by Windows" : "REFUSED by Windows (another program already uses this combination)"));
                    if (!Overlay.KeyOk) av.Add("the shortcut " + Overlay.KeyName() + " was refused by Windows");
                }
                int bto = 0, ruins = 0;
                try
                {
                    foreach (string f in Directory.GetFiles(Instalacao.Dados, "*.bto", SearchOption.TopDirectoryOnly))
                    {
                        bto++;
                        if (!Instalacao.EhBto(f)) { ruins++; d.Add("  " + Path.GetFileName(f) + ": not a BunoTunner configuration (different 1st line)"); }
                    }
                }
                catch (Exception) { }
                d.Add("Overlay configurations (.bto) in Dados: " + bto + (ruins > 0 ? " (" + ruins + " with a problem)" : ""));
                if (ruins > 0) av.Add(ruins + " .bto file(s) with a problem");
                if (av.Count > 0) return "WARNING|" + string.Join(" · ", av.ToArray());
                return "OK|RTSS " + (rv != null ? "open" : "closed") + " · FPS " + (FpsMon.Running ? "reading" : "stopped") + " · " + bto + " .bto";
            });
            // v1.64: APIs que o benchmark grafico usa (so confere se existem; nao abre o render)
            add("Benchmark graphics APIs (DirectX 12, Vulkan, OpenGL)", delegate(List<string> d)
            {
                List<string> l = new List<string>();
                string dx = ApiCheck.Dx12(), vk = ApiCheck.Vulkan(), gl = ApiCheck.OpenGl();
                d.Add("DirectX 12: " + dx); d.Add("Vulkan: " + vk); d.Add("OpenGL: " + gl);
                foreach (string[] x in new string[][] { new string[] { "DirectX 12", dx }, new string[] { "Vulkan", vk }, new string[] { "OpenGL", gl } })
                    if (!x[1].StartsWith("ok")) l.Add(x[0]);
                if (l.Count == 3) return "WARNING|no graphics API responded";
                if (l.Count > 0) return "OK|no " + string.Join(" and ", l.ToArray()) + " (the benchmark uses the others)";
                return "OK|DirectX 12, Vulkan and OpenGL available";
            });
            add("Process affinity (process list)", delegate(List<string> d)
            {
                Process[] ps = Process.GetProcesses();
                int n = ps.Length, denied = 0;
                foreach (Process p in ps) { TimeSpan t; if (!AffinityPage.CpuTime(p.Id, out t)) denied++; p.Dispose(); }   // v1.55: sem excecao
                d.Add(n + " processes · no access even for a limited query: " + denied + " (normal: System Idle and some protected processes)");
                return n > 0 ? "OK|" + n + " processes (" + (n - denied) + " accessible)" : "FAILED|empty process list";
            });
            add("Uninstaller (installed programs)", delegate(List<string> d)
            {
                List<string[]> l = Installed();
                return l.Count > 0 ? "OK|" + l.Count + " programs in the registry" : "FAILED|no program found in the registry";
            });
            add("Chipset driver", delegate(List<string> d)
            {
                foreach (string[] p in Installed())
                    if (Regex.IsMatch(p[0], @"^AMD Chipset Software|Intel\(R\) Chipset Device Software|^Intel Chipset Device Software", RegexOptions.IgnoreCase))
                    {
                        string c = p[0] + (p[1].Length > 0 ? " " + p[1] : "");
                        Pc("Chipset driver", c);
                        return "OK|" + c;
                    }
                // v1.56: sem o pacote: driver do chipset em uso (SMBus/LPC/eSPI). A Intel instala so arquivos .inf (nao aparece em Programas)
                string inUse = "";
                foreach (string[] w in Wmi("SELECT DeviceName, DriverVersion FROM Win32_PnPSignedDriver WHERE DeviceName LIKE '%SMBus%' OR DeviceName LIKE '%LPC%' OR DeviceName LIKE '%eSPI%'", "DeviceName", "DriverVersion"))
                    if (w[0].Length > 0 && (cpuVendor.Length == 0 || w[0].IndexOf(cpuVendor, StringComparison.OrdinalIgnoreCase) >= 0)) { inUse = (w[0] + " " + w[1]).Trim(); break; }
                if (inUse.Length > 0) { d.Add("Driver in use: " + inUse); Pc("Chipset driver", inUse + " (from Windows)"); }
                if (cpuVendor == "Intel" && inUse.Length > 0) return "OK|chipset drivers installed by Windows (normal on Intel: the package only installs .inf files) — " + inUse;
                return "WARNING|chipset driver package not found" + (cpuVendor == "AMD" ? " (on Ryzen the AMD Chipset Software is recommended)" : " (it may be using only the Windows Update drivers)") + (inUse.Length > 0 ? " — in use: " + inUse : "");
            });
            add("BIOS on the manufacturer's website (only reads the list, downloads nothing)", delegate(List<string> d)
            {
                if (mobo == null) return "N/SUP|motherboard not read";
                if (!MoboWeb.HasReader(mobo)) return "N/SUP|no BIOS reader for " + ((mobo.Brand + " " + mobo.Model).Trim().Length > 0 ? (mobo.Brand + " " + mobo.Model).Trim() : "this motherboard");
                BiosFind r = find ?? MoboWeb.Find(mobo);   // v1.56: reaproveita a lista lida na etapa da placa-mae
                d.Add("Page: " + r.Page + (r.Search ? " (search)" : "") + (r.Rev.Length > 0 ? " · " + r.Rev + (r.RevGuess ? (r.RevWin.Length > 0 ? " (the board reports Rev. " + r.RevWin + ": no page for it)" : " (revision not reported by Windows)") : "") : ""));
                if (r.Files.Count > 0)
                {
                    BiosFile f = r.Files[0];
                    d.Add("Newest on the website: " + (f.Version.Length > 0 ? f.Version : f.Title) + (f.Beta ? " (beta)" : "") + (f.DateText.Length > 0 ? " · " + f.DateText : "") + (f.Size.Length > 0 ? " · " + f.Size : ""));
                    bool found = false; foreach (BiosFile x in r.Files) if (FwScan.SameVer(x, mobo.BiosVer)) found = true;
                    d.Add("Installed BIOS (" + mobo.BiosVer + ") " + (found ? "found in the list" : "not found in the list (the manufacturer removed it from the website)"));
                }
                if (cpuVendor == "AMD" && mobo.AgesaSrc.Length > 0 && mobo.AgesaSrc != "firmware") d.Add("AGESA from the website: " + mobo.Agesa + " — " + mobo.AgesaSrc);
                else if (cpuVendor == "AMD" && mobo.Agesa.Length == 0) d.Add("AGESA from the website: " + (r.SemResposta ? "the website did not respond" : "not found in the descriptions"));
                if (r.Files.Count == 0 && r.SemResposta) return "WARNING|the website of " + mobo.Brand + " did not respond (2 attempts) — to download manually: " + r.Page;   // v1.62
                return r.Files.Count > 0 ? "OK|" + r.Files.Count + " BIOS versions in the list (" + mobo.Brand + ")" : "FAILED|empty list (" + mobo.Brand + ")";
            });
            return s;
        }

        // comeco do texto que cada etapa devolve ("STATUS|texto"); o que nao for um destes conta como aviso (WARNING)
        const string StOk = "OK", StFail = "FAILED", StNotSup = "N/SUP";
        static string Tag(string st) { return st == StOk ? "[  OK  ]" : st == StFail ? "[FAILED]" : st == StNotSup ? "[N/SUP ]" : "[WARN  ]"; }
        public static string Line(string name, string st, string text, long ms) { return Tag(st) + " " + name + " — " + text + "  (" + Ms(ms) + ")"; }
        public void Add(string name, string st, string text, long ms, List<string> d)
        {
            if (st == StOk) Ok++; else if (st == StFail) Fail++; else if (st == StNotSup) NotSup++; else Warn++;
            res.AppendLine(Line(name, st, text, ms));
            if (d.Count > 0) { det.AppendLine("[" + name + "]"); foreach (string l in d) det.AppendLine("  " + l); det.AppendLine(); }
        }

        // v1.69: roda a etapa numa thread propria. Passou do limite (ou cancelaram): segue com o que ela ja tinha anotado
        public static string Guarded(Func<List<string>, string> f, ref List<string> d, int limitMs, Func<bool> cancel)
        {
            List<string> dd = d; string r = null;
            System.Threading.Thread t = new System.Threading.Thread(delegate()
            {
                try { r = f(dd) ?? "FAILED|no response"; }
                catch (Exception ex) { r = "FAILED|error: " + ex.GetType().Name + " — " + FromWin(ex.Message); }
            });
            t.IsBackground = true; t.Name = "DiagStep"; t.Start();
            Stopwatch sw = Stopwatch.StartNew(); bool end = false;
            while (!(end = t.Join(100))) if (sw.ElapsedMilliseconds >= limitMs || cancel()) break;
            if (end) return r;
            for (int k = 0; k < 5; k++) { try { d = new List<string>(dd); break; } catch (Exception) { d = new List<string>(); } }
            return "WARNING|" + (sw.ElapsedMilliseconds >= limitMs ? "did not respond within " + limitMs / 1000 + " s (skipped)" : "interrupted");
        }
        public string Report(float dpi, bool cancelled)
        {
            StringBuilder sb = new StringBuilder();
            bool admin = false; try { admin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); } catch (Exception) { }
            string theme = Xp.Theme >= 0 && Xp.Theme < Xp.ThemeNames.Length ? Xp.ThemeNames[Xp.Theme] : "?";
            sb.AppendLine("===== BunoTunner " + Xp.Version + " — Diagnostic report =====");
            sb.AppendLine("Code: BT-" + Xp.Version.TrimStart('v') + " · " + (winShort.Length > 0 ? winShort : "W?") + " · " + (cpuVendor.Length > 0 ? cpuVendor : "CPU?") +
                (socket.Length > 0 ? "-" + Regex.Replace(socket, @"\s+", "") : "") + " · " + (gpuShort.Length > 0 ? gpuShort : "GPU?") + " · theme " + theme);
            sb.AppendLine("Generated on: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " · administrator: " + (admin ? "yes" : "NO") + " · screen scale: " + Math.Round(dpi / 96f * 100) + "% · program open for " + Startup.Seconds.ToString("0") + " s");
            sb.AppendLine("Summary: " + Ok + " OK · " + Fail + " failed · " + Warn + " warnings · " + NotSup + " not supported" + (cancelled ? " · CANCELLED (partial report)" : ""));
            sb.AppendLine("Read only: nothing was changed on the PC. No serial numbers, user name or PC name.");
            // v1.60: logo depois de abrir, parte dos sensores (discos, rede) ainda nao teve a 2a leitura
            if (Startup.Seconds < 15) sb.AppendLine("Note: report generated " + Startup.Seconds.ToString("0") + " s after opening the program; some sensors (disks, network) may still show \"no value now\". For a complete picture, generate it again after ~15 s.");
            sb.AppendLine();
            sb.AppendLine("---- PC ----");
            foreach (string k in pcOrder) sb.AppendLine(k.PadRight(18) + ": " + pc[k]);
            sb.AppendLine();
            sb.AppendLine("---- Results by function ----");
            sb.Append(res);
            sb.AppendLine();
            sb.AppendLine("---- Details ----");
            sb.Append(det);
            sb.AppendLine("---- Exceptions recorded since the program opened (most are handled and normal; they serve as clues) ----");
            List<string> er = Diag.Errors(40);
            if (er.Count == 0) sb.AppendLine("(none)"); else foreach (string l in er) sb.AppendLine(l);
            sb.AppendLine();
            List<string> nt = Diag.Notes();
            if (nt.Count > 0)
            {
                sb.AppendLine("---- Internal notices ----");
                foreach (string l in nt) sb.AppendLine(l);
                sb.AppendLine();
            }
            sb.AppendLine("---- Websites queried (only the website name and the result) ----");
            List<string> nets = Diag.Nets();
            if (nets.Count == 0) sb.AppendLine("(none)"); else foreach (string l in nets) sb.AppendLine(l);
            sb.AppendLine();
            sb.AppendLine("---- Timings ----");
            foreach (string l in Diag.Times()) sb.AppendLine(l);
            sb.AppendLine("Program startup:");
            foreach (string l in Startup.Text().Replace("\r", "").Split('\n')) if (l.Trim().Length > 0) sb.AppendLine("  " + l.TrimEnd());
            return Privacy(sb.ToString());
        }
        // tira nome de usuario, nome do PC e pastas pessoais do relatorio inteiro
        public static string Privacy(string s) { return Privacy(s, false); }
        // v1.70 (H4): texto que veio do Windows (mensagem de erro): esconde o nome mesmo quando ele e uma palavra comum
        public static string FromWin(string s) { return Privacy(s, true); }
        static string Privacy(string s, bool win)
        {
            try { return Privacy(s, win, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.UserName ?? "", Environment.UserDomainName ?? "", Environment.MachineName ?? ""); }
            catch (Exception) { return s; }
        }
        const string Ini = @"(?<![A-Za-z0-9])", Fim = @"(?![A-Za-z0-9])";
        // v1.70 (H4): se a conta ou o PC se chama "User", "Admin", "Memory"..., o nome so e trocado onde e mesmo o nome (pastas, \\PC, PC\conta e
        // mensagens do Windows); antes o texto fixo do relatorio saia com "<user>" no meio. Nome que nao e palavra do programa: trocado em tudo
        public static string Privacy(string s, bool win, string prof, string user, string dom, string pcName)
        {
            if (string.IsNullOrEmpty(s)) return s;
            const RegexOptions ic = RegexOptions.IgnoreCase;
            if (prof.Length > 3) s = Regex.Replace(s, Regex.Escape(prof) + Fim, "%USERPROFILE%", ic);
            // pasta de qualquer conta (o programa aberto como administrador por outra conta)
            s = Regex.Replace(s, @"(?<=[A-Z]:[\\/]{1,2}Users[\\/]{1,2})(?!(?:Public|Default|Default User|All Users)[\\/])[^\\/:*?""<>|\r\n]+(?=[\\/])", "<user>", ic);
            if (user.Length > 0)
            {
                string u = Regex.Escape(user), d = @"\.|AzureAD|MicrosoftAccount";
                if (dom.Length > 0) d += "|" + Regex.Escape(dom);
                if (pcName.Length > 0) d += "|" + Regex.Escape(pcName);
                s = Regex.Replace(s, @"(?<=(?:^|[^A-Za-z0-9\\])(?:" + d + @")\\)" + u + Fim, "<user>", ic);
                s = Regex.Replace(s, @"(?<=[A-Z]:[\\/]{1,2}Users[\\/]{1,2})" + u + Fim, "<user>", ic);
                if (win ? user.Length >= 2 : user.Length >= 3 && !Palavras().Contains(user)) s = Regex.Replace(s, Ini + u + Fim, "<user>", ic);
            }
            if (pcName.Length > 0)
            {
                string m = Regex.Escape(pcName);
                s = Regex.Replace(s, @"(?<=\\\\)" + m + Fim + @"|(?<![A-Za-z0-9\\])" + m + @"(?=\\<user>)", "<pc>", ic);
                if (win ? pcName.Length >= 2 : pcName.Length >= 3 && !Palavras().Contains(pcName)) s = Regex.Replace(s, Ini + m + Fim, "<pc>", ic);
            }
            return s;
        }
        // todas as palavras dos textos do proprio programa, lidas dos metadados do .exe (os textos ficam um depois do outro, sem precisar de lista
        // a parte). Ficam de fora os nomes da lista de aplicativos ("Bruno" e um app) e os enderecos de sites
        static HashSet<string> palavras;
        static HashSet<string> Palavras()
        {
            if (palavras != null) return palavras;
            HashSet<string> r = new HashSet<string>(StringComparer.OrdinalIgnoreCase), fora = new HashSet<string>();
            foreach (string w in "user admin administrator guest owner pc computer desktop laptop home windows public default".Split(' ')) r.Add(w);
            try
            {
                foreach (AppInstaller.App a in AppInstaller.Apps) { fora.Add(a.Name); fora.Add(a.Id); fora.Add(a.Desc); fora.Add(a.Site); fora.Add(a.Match); }
                Module mod = typeof(DiagRun).Module; int pos = 1;
                while (pos < 0xFFFFFF)
                {
                    string t = mod.ResolveString(0x70000000 | pos);   // passou do ultimo texto: ArgumentException
                    int n = t.Length * 2 + 1; pos += n + (n < 0x80 ? 1 : n < 0x4000 ? 2 : 4);
                    if (fora.Contains(t)) continue;
                    foreach (string p in t.Split(' ', '\n', '\t'))
                        if (p.IndexOf("://") < 0) foreach (Match x in Regex.Matches(p, "[A-Za-z0-9]{2,}")) r.Add(x.Value);
                }
            }
            catch (Exception) { }
            r.Remove("Buno");   // nome do autor (creditos e atalhos internos): nao e texto do relatorio
            return palavras = r;
        }
    }

    // janela do relatorio de diagnostico (o texto do relatorio fica em portugues, para o desenvolvedor)
    class DiagForm : XpForm
    {
        readonly RichTextBox tb = new RichTextBox();
        readonly XpProgress pb = new XpProgress();
        readonly Label lblHead;
        readonly XpButton bSave, bCopy, bClose;
        readonly DiagRun run = new DiagRun();
        string report; bool done;

        public DiagForm()
        {
            Text = "Diagnostic report — BunoTunner " + Xp.Version; Size = new Size(720, 600); StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false; MaximizeBox = false; MinimizeBox = false;
            Panel body = new Panel(); body.Dock = DockStyle.Fill; Controls.Add(body);
            lblHead = UI.Lbl(body, "", 12, 8, Xp.UiBold, Xp.Text); lblHead.AutoSize = false; lblHead.AutoEllipsis = true; lblHead.SetBounds(12, 8, 680, 18);
            lblHead.Text = "Testing BunoTunner's functions (read-only)...";
            pb.SetBounds(12, 30, 680, 18); body.Controls.Add(pb);
            tb.ReadOnly = true; tb.WordWrap = false; tb.ScrollBars = RichTextBoxScrollBars.Both; tb.DetectUrls = false; tb.HideSelection = false;
            tb.BackColor = Xp.EditBg; tb.ForeColor = Xp.Text; tb.BorderStyle = BorderStyle.FixedSingle;
            try { tb.Font = new Font("Consolas", 9f); } catch (Exception) { tb.Font = new Font(FontFamily.GenericMonospace, 9f); }
            tb.SetBounds(12, 56, 680, 400); body.Controls.Add(tb);
            DNote note = new DNote(); note.Kind = 0; note.SetBounds(12, 462, 680, 34); body.Controls.Add(note);
            note.Text = "Read-only: nothing is changed on the PC (no OC, fans, voltage or downloads). Serial numbers, user name and PC name are not included in the report.";
            bSave = UI.Btn(body, "Save to Desktop", 12, 504, 190, delegate { Save(); });
            bCopy = UI.Btn(body, "Copy report", 208, 504, 150, delegate
            {
                try { Clipboard.SetText(report ?? tb.Text); lblHead.Text = "Report copied. Paste it into your chat with the developer."; } catch (Exception) { }
            });
            bClose = UI.Btn(body, "Cancel", 602, 504, 90, delegate
            {
                if (done) { Close(); return; }
                run.Cancel = true; bClose.Enabled = false; lblHead.Text = "Cancelling... (finishing the current step)";
            });
            bSave.Enabled = bCopy.Enabled = false;
            Height = 504 + 24 + 16 + TB + 12;
            FormClosing += delegate { run.Cancel = true; };
            Shown += delegate { Begin(); };
        }

        void Ui(Action a) { try { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); } catch (Exception) { } }
        // v1.66: o programa nao declara DPI, entao o Graphics.DpiX sempre da 96 (o relatorio dizia 100% em qualquer escala).
        // A escala real fica no registro do usuario (AppliedDPI; LogPixels quando a escala foi digitada)
        static float EscalaReal(float def)
        {
            foreach (string[] kv in new string[][] { new string[] { @"Control Panel\Desktop\WindowMetrics", "AppliedDPI" }, new string[] { @"Control Panel\Desktop", "LogPixels" } })
            {
                try
                {
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey(kv[0]))
                    {
                        object v = k == null ? null : k.GetValue(kv[1]);
                        if (v is int && (int)v >= 72 && (int)v <= 480) return (int)v;
                    }
                }
                catch (Exception) { }
            }
            return def;
        }
        const int StepLimitMs = 120000; string tbCopy = "";   // v1.69: limite por etapa (nenhuma prende o relatorio para sempre)
        void Begin()
        {
            float dpi = 96f; try { using (Graphics g = CreateGraphics()) dpi = g.DpiX; } catch (Exception) { }
            dpi = EscalaReal(dpi);
            Th.Thread t = new Th.Thread(delegate()
            {
                List<KeyValuePair<string, Func<List<string>, string>>> steps = run.Steps();
                for (int i = 0; i < steps.Count; i++)
                {
                    if (run.Cancel) break;
                    string name = steps[i].Key;
                    int ii = i;
                    Ui(delegate
                    {
                        lblHead.Text = "Testing BunoTunner's functions (read-only)... " + (ii + 1) + "/" + steps.Count + " — " + name;
                        pb.Value = ii * 100 / steps.Count;
                    });
                    List<string> d = new List<string>();
                    Stopwatch sw = Stopwatch.StartNew();
                    string r = DiagRun.Guarded(steps[i].Value, ref d, StepLimitMs, delegate { return run.Cancel; });
                    long ms = sw.ElapsedMilliseconds;
                    int p = r.IndexOf('|');
                    string st = p > 0 ? r.Substring(0, p) : "OK", tx = p > 0 ? r.Substring(p + 1) : r;
                    run.Add(name, st, tx, ms, d);
                    string line = DiagRun.Privacy(DiagRun.Line(name, st, tx, ms)); tbCopy += line + "\r\n";
                    Ui(delegate { tb.AppendText(line + "\n"); });
                }
                string rep = null;
                // uma etapa que passou do limite pode terminar agora e mexer nos dados do relatorio: tenta de novo
                for (int k = 0; k < 5 && rep == null; k++) { try { rep = run.Report(dpi, run.Cancel); } catch (InvalidOperationException) { Th.Thread.Sleep(300); } }
                if (rep == null) rep = tbCopy;
                Ui(delegate
                {
                    report = rep.Replace("\r\n", "\n").Replace("\n", "\r\n"); done = true;
                    pb.Value = 100;
                    lblHead.ForeColor = run.Fail > 0 ? Color.FromArgb(192, 57, 43) : Xp.Good;
                    lblHead.Text = (run.Cancel ? "Report cancelled (partial):" : "Report ready:") + " " + run.Ok + " OK · " + run.Fail + " failed" +
                        " · " + run.Warn + " warnings · " + run.NotSup + " not supported";
                    tb.Text = report.Replace("\r\n", "\n");
                    tb.SelectionStart = 0; tb.ScrollToCaret();
                    bSave.Enabled = bCopy.Enabled = true;
                    bClose.Enabled = true; bClose.Text = "Close";
                });
            });
            t.IsBackground = true; t.Name = "Diagnostics"; t.Start();
        }
        void Save()
        {
            try
            {
                string f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "BunoTunner_diagnostics_" + DateTime.Now.ToString("yyyy-MM-dd_HHmm") + ".txt");
                File.WriteAllText(f, report ?? tb.Text, new UTF8Encoding(true));
                lblHead.Text = "Report saved to the Desktop: " + Path.GetFileName(f);
                MoboWeb.Reveal(f);
            }
            catch (Exception ex) { MessageBox.Show(this, "Could not save: " + ex.Message, "BunoTunner"); }
        }
    }

    // v1.64: confere se as APIs graficas do benchmark existem, sem abrir o render (so leitura)
    static class ApiCheck
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryW(string n);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr m, string n);
        [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr m);
        [DllImport("d3d12.dll", EntryPoint = "D3D12CreateDevice")] static extern int D3D12Test(IntPtr adapter, int fl, ref Guid riid, IntPtr dev);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int DVer(out uint v);
        static string Sys(string f) { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), f); }
        public static string Dx12()
        {
            try
            {
                if (!File.Exists(Sys("d3d12.dll"))) return "does not exist in this Windows";
                Guid g = new Guid("189819f1-1db6-4b57-be54-1821339b85f7");   // ID3D12Device; ppDevice nulo = so testa, nao cria
                int r = D3D12Test(IntPtr.Zero, 0xb000, ref g, IntPtr.Zero);
                return r >= 0 ? "ok (the default graphics card accepts level 11_0)" : "the default graphics card refused (0x" + r.ToString("X8") + ")";
            }
            catch (Exception ex) { return "did not respond (" + ex.Message + ")"; }
        }
        public static string Vulkan()
        {
            IntPtr m = IntPtr.Zero;
            try
            {
                m = LoadLibraryW("vulkan-1.dll");
                if (m == IntPtr.Zero) return "vulkan-1.dll not found (graphics driver without Vulkan)";
                IntPtr f = GetProcAddress(m, "vkEnumerateInstanceVersion");
                if (f == IntPtr.Zero) return "ok (Vulkan 1.0)";
                uint v; int r = ((DVer)Marshal.GetDelegateForFunctionPointer(f, typeof(DVer)))(out v);
                return r == 0 ? "ok (Vulkan " + ((v >> 22) & 0x7F) + "." + ((v >> 12) & 0x3FF) + "." + (v & 0xFFF) + ")" : "vulkan-1.dll responded with error " + r;
            }
            catch (Exception ex) { return "did not respond (" + ex.Message + ")"; }
            finally { if (m != IntPtr.Zero) try { FreeLibrary(m); } catch (Exception) { } }
        }
        // driver OpenGL de cada placa (OpenGLDriverName no registro do adaptador de video)
        public static string OpenGl()
        {
            List<string> l = new List<string>();
            try
            {
                using (RegistryKey cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                    if (cls != null)
                        foreach (string sk in cls.GetSubKeyNames())
                        {
                            if (sk.Length != 4) continue;
                            try
                            {
                                using (RegistryKey k = cls.OpenSubKey(sk))
                                {
                                    if (k == null) continue;
                                    object gl = k.GetValue("OpenGLDriverName");
                                    string desc = k.GetValue("DriverDesc") as string;
                                    if (gl != null && !string.IsNullOrEmpty(desc) && !l.Contains(desc)) l.Add(desc);
                                }
                            }
                            catch (Exception) { }
                        }
            }
            catch (Exception) { }
            if (!File.Exists(Sys("opengl32.dll"))) return "opengl32.dll does not exist";
            return l.Count > 0 ? "ok (OpenGL driver: " + string.Join(", ", l.ToArray()) + ")" : "only the basic Windows OpenGL (no graphics card with an OpenGL driver)";
        }
    }
}
