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
                string ours = null;
                if (rede) { ours = Nosso(); key = "rede|" + ours; }
                lock (lk)
                {
                    Ex v;
                    if (errs.TryGetValue(key, out v)) { v.N++; if (rede && x is System.Net.WebException) v.Ult = msg; return; }
                    if (errs.Count >= 300) { if (descartados.Count < 100000) descartados.Add(key); return; }   // v1.66: conta os que ficaram de fora
                }
                // primeira vez: onde foi lancada e qual metodo do BunoTunner chamou (a pilha ainda esta inteira)
                string site = "";
                try { MethodBase tm = x.TargetSite; if (tm != null) site = (tm.DeclaringType != null ? tm.DeclaringType.Name + "." : "") + tm.Name; } catch (Exception) { }
                if (ours == null) ours = Nosso();
                // v1.62: esperada e tratada (desktop sem zona termica ACPI no WMI): nao entra no relatorio
                if (ours == "AcpiTemp.Refresh0" && x is System.Management.ManagementException && ((System.Management.ManagementException)x).ErrorCode == System.Management.ManagementStatus.NotSupported) return;
                lock (lk)
                {
                    Ex v;
                    if (errs.TryGetValue(key, out v)) { v.N++; return; }
                    v = new Ex(); v.N = 1; v.First = DateTime.Now.ToString("HH:mm:ss");
                    if (rede) { v.Rede = true; v.Text = (ours.Length > 0 ? ours : "?") + ": falha de conexão (exceções em cadeia: " + x.GetType().Name + "…)"; v.Ult = msg; }
                    else v.Text = (ours.Length > 0 ? ours : "?") + ": " + x.GetType().Name + (site.Length > 0 && site != ours ? " em " + site : "") + " — " + msg;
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
            foreach (Ex v in l) if (top.Contains(v)) r.Add(v.First + "  " + (v.N + "x").PadLeft(6) + "  " + v.Text + (v.Rede && v.Ult.Length > 0 ? " — última: " + v.Ult : ""));
            if (total > max) r.Add("(+" + (total - max) + " tipos de exceção menos frequentes)");
            if (desc > 0) r.Add("(+" + desc + " descartados: tipos de exceção que chegaram depois do limite de 300)");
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
        static List<string> SpdLinhas()
        {
            List<string> d = new List<string>();
            try
            {
                List<PerfilDoPente> pf = SpdLeitor.Obter();
                if (pf.Count == 0) d.Add("Perfil do pente: não lido (" + (SpdLeitor.Nota.Length > 0 ? SpdLeitor.Nota : "sem resposta") + ")");
                else
                {
                    bool amd = SpdLeitor.CpuAmd(); CultureInfo br = new CultureInfo("pt-BR");
                    Dictionary<string, int> cnt = new Dictionary<string, int>(); List<string> ord = new List<string>();
                    foreach (PerfilDoPente pp in pf)
                    {
                        string ls;
                        if (pp.Perfis.Count == 0) ls = "sem perfil XMP/EXPO (só JEDEC)";
                        else
                        {
                            PerfilMemoria pm = SpdPerfil.Principal(pp.Perfis, amd); List<string> ps = new List<string>();
                            foreach (PerfilMemoria x in pp.Perfis)
                                ps.Add(x.Tipo + " " + x.Numero + " " + x.MTs + " MT/s " + x.CL + "-" + x.Trcd + "-" + x.Trp + "-" + x.Tras + " " + x.Vdd.ToString("0.00", br) + " V" +
                                       (double.IsNaN(x.Vddq) ? "" : " (VDDQ " + x.Vddq.ToString("0.00", br) + " V, VPP " + x.Vpp.ToString("0.00", br) + " V)") + (x == pm && pp.Perfis.Count > 1 ? " (principal)" : ""));
                            ls = string.Join("; ", ps.ToArray());
                        }
                        string ck = (pp.Peca.Length > 0 ? pp.Peca : "?") + "\x01" + ls;
                        if (!cnt.ContainsKey(ck)) { cnt[ck] = 0; ord.Add(ck); }
                        cnt[ck]++;
                    }
                    foreach (string ck in ord) { int ci = ck.IndexOf('\x01'); d.Add("Perfil do pente " + ck.Substring(0, ci) + (cnt[ck] > 1 ? " (" + cnt[ck] + " pentes)" : "") + ": " + ck.Substring(ci + 1)); }
                }
            }
            catch (Exception ex) { d.Add("Perfil do pente: não lido (" + ex.GetType().Name + ")"); }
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
                d.Add("Idioma do Windows: " + CultureInfo.InstalledUICulture.Name + " · formato regional: " + CultureInfo.CurrentCulture.Name);
                return prod.Length > 0 ? "OK|" + prod + (dv.Length > 0 ? " " + dv : "") : "AVISO|nome do Windows não lido";
            });
            // v1.59: arquivos embutidos no .exe (imagens, shaders, traducao, DLLs) e copia protegida das tarefas agendadas
            add("Arquivos embutidos e instalação", delegate(List<string> d)
            {
                List<string> falta = new List<string>();
                foreach (string set in new string[] { "Padrao", "Steampunk", "Neon", "GTA", "Realistic", "Matrix" })
                {
                    int c = Res.Names("Icones." + set + ".").Count;
                    if (c < 14) falta.Add("ícones " + set + " (" + c + " de 14)");
                }
                foreach (string f in new string[] { "Traducao.txt", "OcShortcut.ico", "XFastRam.payload.bin", "Vulkan.sbv.spv", "Vulkan.sbf.spv", "Vulkan.sfv.spv", "Vulkan.sff.spv", "SsdFx.base.png", "SsdFx.plat.png", "SsdFx.arm.png" })
                    if (!Res.Has(f)) falta.Add(f);
                int dll = 0;
                foreach (string r in typeof(Res).Assembly.GetManifestResourceNames()) if (r.EndsWith(".dll.gz", StringComparison.OrdinalIgnoreCase) || r.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) dll++;
                int n = Res.Count, tr = Lang.Count;
                d.Add(n + " arquivos de src/Recursos · " + dll + " DLLs embutidas · tradução: " + tr + " textos");
                // v1.60: instalado em Program Files ou portable, e para onde apontam as tarefas
                string cp;
                if (Instalacao.IsInstalled) cp = "instalado em " + Instalacao.Dir + " (configurações em " + Instalacao.Dados + ")";
                else if (File.Exists(Instalacao.Exe))
                {
                    string v = ""; try { v = FileVersionInfo.GetVersionInfo(Instalacao.Exe).FileVersion; } catch (Exception) { }
                    cp = "rodando portable de " + Instalacao.Dados + "; há uma instalação em " + Instalacao.Dir + " (versão " + v + ")";
                }
                else cp = "rodando portable de " + Instalacao.Dados + " (não instalado)";
                d.Add("Programa: " + cp);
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
                        if (!File.Exists(cmd)) { sem++; obs = " (o arquivo não existe: o Windows não consegue abrir o BunoTunner por esta tarefa)"; }
                    }
                    // v1.64: como foi a ultima execucao
                    string ult = "";
                    if (t.Length > 2 && t[2].Length > 0)
                    {
                        string[] u = t[2].Split('|'); int code; bool okc;
                        if (u.Length == 2 && int.TryParse(u[1], out code))
                        {
                            string res = Instalacao.Resultado(code, out okc);
                            if (u[0].Length == 0) ult = " · nunca rodou";
                            else { ult = " · última execução " + u[0] + ": " + res; if (!okc) falhou++; }
                        }
                    }
                    // v1.64: atalho de OC: o icone e o atalho na area de trabalho
                    if (t[0].StartsWith("BunoTunner\\OC - "))
                    {
                        oc++;
                        string nome = t[0].Substring("BunoTunner\\OC - ".Length), lnk = "";
                        try { lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), nome + ".lnk"); } catch (Exception) { }
                        if (lnk.Length == 0 || !File.Exists(lnk)) { ocSemLnk++; ult += " · atalho \"" + nome + "\" não está na área de trabalho (movido ou apagado)"; }
                    }
                    d.Add("Tarefa " + t[0] + " → " + (inst ? "BunoTunner instalado" : cmd + obs) + ult);
                }
                if (oc > 0) d.Add("Ícone dos atalhos de OC: " + (File.Exists(OcShortcut.IconFile) ? "ok" : "não encontrado (" + OcShortcut.IconFile + "; volta ao criar um atalho)"));
                if (Instalacao.Corrigidas.Length > 0) d.Add("Corrigida(s) agora (passaram para o BunoTunner instalado): " + Instalacao.Corrigidas);
                string perr = Settings.Get("prot.err", "");
                if (perr.Length > 0 && fora > 0) d.Add("A última tentativa de passar as tarefas para o instalado falhou: " + perr);
                if (Instalacao.IsInstalled && !Instalacao.Mantido) d.Add("(a conferência das tarefas roda ~8 s depois de abrir; ainda não rodou nesta sessão)");
                if (falta.Count > 0) return "FALHOU|faltando: " + string.Join(", ", falta.ToArray());
                if (sem > 0) return "AVISO|" + fora + " tarefa(s) apontando para um BunoTunner.exe fora de Program Files (" + sem + " para um arquivo que não existe)";
                if (fora > 0) return "AVISO|" + fora + " tarefa(s) apontando para um BunoTunner.exe fora de Program Files";
                if (falhou > 0) return "AVISO|" + falhou + " tarefa(s) com erro na última execução (veja os detalhes)";   // v1.64
                if (oc > 0 && !File.Exists(OcShortcut.IconFile)) return "AVISO|ícone dos atalhos de OC não encontrado";
                if (falta.Count > 0) return "FALHOU|faltando: " + string.Join(", ", falta.ToArray());
                return "OK|" + n + " arquivos, " + dll + " DLLs, " + tr + " traduções";
            });
            // v1.64: o .exe em uso e o oficial desta versao? as configuracoes abrem? a pasta Dados aceita gravar?
            add("Programa (arquivo oficial e configurações)", delegate(List<string> d)
            {
                List<string> av = new List<string>();
                string res;
                string mine = "";
                try { mine = Instalacao.Sha256(Application.ExecutablePath); } catch (Exception ex) { d.Add("SHA-256 do BunoTunner.exe: não consegui ler (" + ex.Message + ")"); }
                string pub = null, why = null, tag = Xp.Version;
                try
                {
                    HttpWebRequest rq = Net.Req("https://api.github.com/repos/Buno-o/BunoTunner/releases/tags/" + tag, 15000); rq.Accept = "application/vnd.github+json";
                    using (WebResponse rs = rq.GetResponse())
                    using (StreamReader sr = new StreamReader(rs.GetResponseStream(), Encoding.UTF8))
                    {
                        Match m = Regex.Match(sr.ReadToEnd(), "\"name\"\\s*:\\s*\"BunoTunner\\.exe\".*?\"digest\"\\s*:\\s*\"sha256:([0-9a-fA-F]{64})\"", RegexOptions.Singleline);
                        if (m.Success) pub = m.Groups[1].Value.ToLowerInvariant(); else why = "a " + tag + " publicada não informa o SHA-256";
                    }
                    Diag.Net("api.github.com", "ok");
                }
                catch (Exception ex)
                {
                    WebException we = ex as WebException; HttpWebResponse hr = we == null ? null : we.Response as HttpWebResponse;
                    why = hr != null && (int)hr.StatusCode == 404 ? "a " + tag + " não está publicada no GitHub (versão de teste?)" : "o GitHub não respondeu (" + ex.Message + ")";
                    Diag.Net("api.github.com", hr != null ? ((int)hr.StatusCode).ToString() : ex.Message);
                    Net.Close(ex);
                }
                if (pub != null && mine.Length > 0)
                {
                    if (pub == mine) { d.Add("BunoTunner.exe: é o oficial da " + tag + " (SHA-256 igual ao publicado no GitHub)"); res = "arquivo oficial"; }
                    else { d.Add("BunoTunner.exe: DIFERENTE do publicado no GitHub para a " + tag + " (arquivo alterado, corrompido ou compilado à parte)"); av.Add("BunoTunner.exe diferente do publicado no GitHub"); res = "arquivo diferente do oficial"; }
                }
                else { d.Add("BunoTunner.exe: não conferido — " + (why ?? "sem o SHA-256 do arquivo")); res = "arquivo não conferido"; }
                // configuracoes
                string ini = Path.Combine(Instalacao.Dados, "BunoTunner.ini");
                foreach (string f in new string[] { ini, ini + ".bak" })
                {
                    string nm = Path.GetFileName(f);
                    if (!File.Exists(f)) { d.Add(nm + ": não existe" + (f == ini ? " (ainda nada salvo?)" : " (cópia de segurança: aparece na 2ª gravação)")); continue; }
                    try
                    {
                        int ok = 0, bad = 0;
                        foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
                        {
                            if (line.Trim().Length == 0) continue;
                            if (line.IndexOf('=') > 0) ok++; else bad++;
                        }
                        d.Add(nm + ": " + ok + " configurações" + (bad > 0 ? ", " + bad + " linha(s) inválida(s)" : "") + " · gravado em " + File.GetLastWriteTime(f).ToString("dd/MM/yyyy HH:mm"));
                        if (bad > 0) av.Add(nm + " com " + bad + " linha(s) inválida(s)");
                        if (ok == 0 && f == ini) av.Add(nm + " vazio");
                    }
                    catch (Exception ex) { d.Add(nm + ": não abre (" + ex.Message + ")"); av.Add(nm + " não abre"); }
                }
                try
                {
                    string t = Path.Combine(Instalacao.Dados, "teste-gravacao.tmp");
                    File.WriteAllText(t, "BunoTunner"); bool lido = File.ReadAllText(t) == "BunoTunner"; File.Delete(t);
                    d.Add("Pasta das configurações (" + Instalacao.Dados + "): grava e lê " + (lido ? "ok" : "com diferença"));
                    if (!lido) av.Add("a pasta das configurações não devolveu o que foi gravado");
                }
                catch (Exception ex) { d.Add("Pasta das configurações (" + Instalacao.Dados + "): não aceita gravar (" + ex.Message + ")"); av.Add("a pasta das configurações não aceita gravar"); }
                if (av.Count > 0) return "AVISO|" + string.Join(" · ", av.ToArray());
                return "OK|" + res + " · configurações ok";
            });
            add("CPU", delegate(List<string> d)
            {
                List<string[]> w = Wmi("SELECT Name, Manufacturer, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, SocketDesignation FROM Win32_Processor",
                    "Name", "Manufacturer", "NumberOfCores", "NumberOfLogicalProcessors", "MaxClockSpeed", "SocketDesignation");
                if (w.Count == 0) return "FALHOU|o WMI (Win32_Processor) não respondeu";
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
                if (w.Count > 1) d.Add("Processadores físicos: " + w.Count);
                d.Add("Fabricante: " + cpuVendor + " · clock máximo (WMI): " + p[4] + " MHz");
                return "OK|" + p[2] + " núcleos / " + p[3] + " threads";
            });
            add("Placa-mãe (WMI + SMBIOS, chipset, BIOS" + (IsAmdCpu() ? ", AGESA" : "") + ")", delegate(List<string> d)   // v1.56: AGESA so em AMD
            {
                MoboData m = MoboInfo.Collect();
                mobo = m; socket = m.Socket;
                Pc("Placa-mãe", (m.Brand + " " + m.Model).Trim() + (m.Rev.Length > 0 ? " (rev " + m.Rev + ")" : "") + (m.Laptop ? " · notebook" : ""));
                Pc("Chipset", m.Chipset);
                Pc("BIOS", (m.BiosVendor + " " + m.BiosVer).Trim() + (m.BiosDate.Length > 0 ? " (" + m.BiosDate + ")" : ""));
                string agSrc = "";
                if (m.Agesa.Length > 0) Pc("AGESA", m.Agesa + " (lido do firmware)");
                else if (cpuVendor == "AMD" && MoboWeb.HasReader(m))
                {
                    // v1.56: o AGESA que a BIOS nao informa e procurado ja aqui (antes esta etapa dava aviso mesmo quando o site tinha)
                    try { find = MoboWeb.Find(m); } catch (Exception) { find = null; }
                    string a = FwScan.FromVendor(m, find, out agSrc);
                    if (a.Length > 0)
                    {
                        m.Agesa = a; m.AgesaSrc = agSrc;
                        Pc("AGESA", a + " — " + agSrc);
                        foreach (string[] r in m.Rows) if (r[0] == "Versão do AGESA (AMD)") r[1] = a + " — " + agSrc;
                    }
                    else agSrc = "";
                }
                foreach (string[] r in m.Rows)
                {
                    if (r[0].StartsWith("---")) { d.Add(r[0]); continue; }
                    if (Regex.IsMatch(r[0], "série|serial|UUID", RegexOptions.IgnoreCase)) continue;
                    d.Add(r[0] + ": " + r[1]);
                }
                if (m.Model.Length == 0) return "FALHOU|modelo da placa não identificado";
                if (m.Chipset.Length == 0) return "AVISO|chipset não identificado (" + m.Model + ")";
                if (cpuVendor == "AMD" && m.Agesa.Length == 0) return "AVISO|AGESA não informado pela BIOS" + (MoboWeb.HasReader(m) ? (find != null && find.SemResposta ? " e o site da " + m.Brand + " não respondeu (2 tentativas)" : " nem encontrado nas descrições do site") : "");   // v1.62
                return "OK|" + (m.Brand + " " + m.Model).Trim() + (agSrc.Length > 0 ? " · AGESA pelo site" : "");
            });
            add("Memória RAM — módulos", delegate(List<string> d)
            {
                List<RamMod> mods = RamInfo.Collect();
                List<string> spdL = SpdLinhas();
                if (mods.Count == 0) { d.AddRange(spdL); return "FALHOU|nenhum módulo lido (WMI Win32_PhysicalMemory)"; }
                long tot = 0; List<string> parts = new List<string>();
                foreach (RamMod r in mods)
                {
                    tot += r.Cap;
                    string pn = (r.Maker + " " + r.Part).Trim();
                    d.Add(RamInfo.Label(r.Slot, r.Bank) + ": " + Gb(r.Cap) + " " + r.Type + " " + (r.Conf > 0 ? r.Conf : r.Speed) + " MT/s" + (r.Speed > 0 && r.Conf > 0 && r.Conf > r.Speed ? " (padrão JEDEC " + r.Speed + ", rodando com XMP/EXPO)" : r.Speed > 0 && r.Conf > 0 && r.Conf < r.Speed ? " (o módulo suporta " + r.Speed + ")" : "") +
                        (pn.Length > 0 ? " — " + pn : "") + (r.Volt > 0 ? " — " + (r.Volt / 1000.0).ToString("0.00", CultureInfo.InvariantCulture) + " V" : "") + (r.Rank > 0 ? " — " + r.Rank + " rank" : "") + (r.Ecc ? " — ECC" : ""));
                    if (pn.Length > 0 && !parts.Contains(pn)) parts.Add(pn);
                }
                d.AddRange(spdL);
                RamMod f = mods[0];
                Pc("RAM", Gb(tot) + " " + f.Type + " " + (f.Conf > 0 ? f.Conf : f.Speed) + " MT/s — " + mods.Count + " módulo" + (mods.Count > 1 ? "s" : "") + (parts.Count > 0 ? " (" + string.Join(" / ", parts.ToArray()) + ")" : ""));
                return "OK|" + mods.Count + " módulo(s), " + Gb(tot);
            });
            add("Memória RAM — timings", delegate(List<string> d)
            {
                MemRead.Result r = MemRead.Read();
                List<string> kv = new List<string>();
                foreach (KeyValuePair<string, string> x in r.V) kv.Add(x.Key + " " + x.Value);
                if (kv.Count > 0)
                {
                    d.Add(string.Join(" · ", kv.ToArray()));
                    d.Add("Fonte: " + r.Source + (r.Kind.Length > 0 ? " (" + r.Kind + ")" : ""));
                    string main = MainTimings(r.V);   // v1.55: CL-tRCD-tRP-tRAS (antes pegava os 6 primeiros valores da lista)
                    if (main.Length > 0) PcAdd("RAM", " · " + main);
                }
                if (r.Note.Length > 0) d.Add("Obs.: " + r.Note);
                if (kv.Count >= 4) return "OK|" + kv.Count + " valores (" + r.Source + ")";
                if (kv.Count > 0) return "AVISO|só " + kv.Count + " valores (" + r.Source + ")";
                if (!PawnIo.Installed()) return "AVISO|precisa do PawnIO para ler os timings direto do processador (botão \"PawnIO\" no topo do programa)";   // v1.57
                return "FALHOU|" + (r.Note.Length > 0 ? r.Note : "nenhum timing lido");
            });
            add("GPU — placas, driver e VBIOS", delegate(List<string> d)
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
                            if (r[0].StartsWith("Driver") && drv.Length == 0) drv = r[1];
                            if (r[0] == "VBIOS") vb = r[1];
                        }
                    }
                    catch (Exception ex) { d.Add("  erro ao ler as especificações: " + ex.GetType().Name + " — " + ex.Message); }
                    names.Add(g.Name + (drv.Length > 0 ? " · driver " + drv : "") + (vb.Length > 0 ? " · VBIOS " + vb : ""));
                    string v = g.Nv ? "NV" : g.Vendor == "AMD" ? "AMD" : g.Vendor == "Intel" ? "INTEL" : (g.Vendor ?? "GPU").ToUpperInvariant();
                    if (!vend.Contains(v)) vend.Add(v);
                }
                foreach (string[] w in Wmi("SELECT Name, DriverVersion, DriverDate FROM Win32_VideoController", "Name", "DriverVersion", "DriverDate"))
                    d.Add("Windows: " + w[0] + " — driver " + w[1] + (w[2].Length >= 8 ? " (" + w[2].Substring(6, 2) + "/" + w[2].Substring(4, 2) + "/" + w[2].Substring(0, 4) + ")" : ""));
                if (gs.Count == 0) return "FALHOU|nenhuma GPU encontrada pelos leitores do BunoTunner";
                Pc("GPU", string.Join(" + ", names.ToArray()));
                gpuShort = string.Join("+", vend.ToArray());
                return "OK|" + gs.Count + " GPU(s)";
            });
            add("GPU — overclock, ventoinha e tensão (só os limites, nada é aplicado)", delegate(List<string> d)
            {
                int ok = 0, n = 0, ns = 0; List<string> why = new List<string>(), nsName = new List<string>();
                foreach (Gpu g in Snap(SensorHub.Gpus))
                {
                    n++;
                    GpuOc oc = g.Oc;
                    if (oc != null) { try { oc.Refresh(); } catch (Exception) { } }   // v1.57: so le os limites (antes so a GPU selecionada na pagina era lida)
                    if (oc == null && g.OcUnsupported) { ns++; nsName.Add(g.Name); d.Add(g.Name + ": sem overclock — " + g.OcWhy); continue; }   // v1.56
                    if (oc != null && !oc.Core.Ok && !oc.Mem.Ok && !oc.Power.Ok && !oc.Temp.Ok && !oc.CanFan && VoltCount(oc) == 0)
                    {
                        // v1.57: nada ajustavel: integrada = nao suportado; dedicada = aviso (ajuste manual desligado no driver?)
                        if (g.Integrated) { ns++; nsName.Add(g.Name); d.Add(g.Name + ": sem overclock — GPU integrada: o driver não oferece ajustes" + (oc.Note.Length > 0 ? " (" + oc.Note + ")" : "")); continue; }
                        d.Add(g.Name + ": nenhum ajuste liberado pelo driver" + (oc.Note.Length > 0 ? " — " + oc.Note : ""));
                        why.Add(g.Name + ": nenhum ajuste liberado pelo driver");
                        continue;
                    }
                    if (oc == null) { d.Add(g.Name + ": sem controle de OC — " + g.OcWhy); why.Add(g.Name + ": " + g.OcWhy); continue; }
                    ok++;
                    Func<string, OcCap, string> cap = delegate(string nm, OcCap c) { return nm + " " + (c.Ok ? c.Min + ".." + c.Max + " " + c.Unit + " (agora " + c.Cur + ")" : "indisponível" + (c.Why.Length > 0 ? " — " + c.Why : "")); };
                    d.Add(g.Name + ": " + oc.Backend + (oc.Note.Length > 0 ? " (" + oc.Note + ")" : ""));
                    d.Add("  " + cap("Core", oc.Core) + " | " + cap("Memória", oc.Mem));
                    d.Add("  " + cap("Energia", oc.Power) + " | " + cap("Temperatura", oc.Temp));
                    d.Add("  Ventoinha: " + (oc.CanFan ? "controle disponível" : "sem controle") + (oc.FanInfo.Length > 0 ? " (" + oc.FanInfo + ")" : "") + " · travar clock: " + (oc.CanLock ? "sim" : "não"));
                    try
                    {
                        List<string> vs = new List<string>();
                        foreach (VoltCtl v in oc.Volts()) vs.Add(v.Name + " " + (v.Ok ? v.Min + ".." + v.Max + " " + v.Unit + " (agora " + v.Cur + ")" : "indisponível" + (v.Why.Length > 0 ? " — " + v.Why : "")));
                        string vn = oc.VoltNote();
                        d.Add("  Tensão: " + (vs.Count > 0 ? string.Join(" · ", vs.ToArray()) : "nenhum controle") + (vs.Count == 0 && vn.Length > 0 ? " · " + vn : ""));   // v1.57: a nota so vale sem controles
                        double? cv = oc.CoreVolt();
                        if (cv.HasValue) d.Add("  Tensão do núcleo agora: " + cv.Value.ToString("0.000", CultureInfo.InvariantCulture) + " V");
                    }
                    catch (Exception ex) { d.Add("  Tensão: erro ao ler — " + ex.GetType().Name + " — " + ex.Message); }
                }
                if (n == 0) return "N/SUP|nenhuma GPU";
                int sup = n - ns;
                string nsTxt = ns > 0 ? " (sem overclock no driver: " + string.Join(", ", nsName.ToArray()) + ")" : "";
                if (sup == 0) return "N/SUP|nenhuma GPU com overclock pelo driver" + nsTxt;
                if (ok == sup) return "OK|" + ok + " de " + sup + " GPU(s) compatível(is) com OC disponível" + nsTxt;
                return (ok > 0 ? "AVISO|" + ok + " de " + sup + " com OC — " : "FALHOU|") + string.Join("; ", why.ToArray()) + nsTxt;
            });
            add("Bibliotecas das GPUs (NVML, NvAPI, ADL, IGCL)", delegate(List<string> d)
            {
                bool nv = false, amd = false, intel = false;
                foreach (Gpu g in Snap(SensorHub.Gpus)) { if (g.Nv || g.Vendor == "NVIDIA") nv = true; else if (g.Vendor == "AMD") amd = true; else if (g.Vendor == "Intel" && !Gpu.IntelIntegrated(g.Name)) intel = true; }   // v1.56: IGCL so faz falta na Intel Arc dedicada
                string sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
                string nvml = null; try { nvml = Nvml.Driver(); } catch (Exception) { }
                bool nvapi = File.Exists(Path.Combine(sys, "nvapi64.dll")) || File.Exists(Path.Combine(sys, "nvapi.dll"));
                bool adl = File.Exists(Path.Combine(sys, "atiadlxx.dll")), igcl = Igcl.LibFound || File.Exists(Path.Combine(sys, "ControlLib.dll"));   // v1.56: o programa tambem acha a DLL no DriverStore
                string line = "NVML " + (!string.IsNullOrEmpty(nvml) ? "ok (" + nvml + ")" : "—") + " · NvAPI " + (nvapi ? "ok" : "—") + " · ADL " + (adl ? "ok" : "—") + " · IGCL " + (igcl ? "ok" : "—");
                Pc("Bibliotecas", line + " · PawnIO " + (PawnIo.Installed() ? "instalado" : "não instalado"));
                d.Add(line);
                List<string> miss = new List<string>();
                if (nv && string.IsNullOrEmpty(nvml)) miss.Add("NVML não respondeu");
                if (nv && !nvapi) miss.Add("nvapi64.dll ausente");
                if (amd && !adl) miss.Add("atiadlxx.dll ausente");
                if (intel && !igcl) miss.Add("ControlLib.dll ausente (necessária para a Intel Arc)");
                return miss.Count == 0 ? "OK|" + line : "FALHOU|" + string.Join("; ", miss.ToArray());
            });
            add("PawnIO (driver dos sensores da placa e dos timings)", delegate(List<string> d)
            {
                return PawnIo.Installed() ? "OK|instalado" : "AVISO|não instalado (sensores da placa-mãe e timings da RAM ficam limitados)";
            });
            add("Sensores", delegate(List<string> d)
            {
                List<Sn> all = Snap(SensorHub.GpuSensors); all.AddRange(Snap(SensorHub.PcSensors));
                if (all.Count == 0) return "FALHOU|nenhum sensor" + (string.IsNullOrEmpty(SensorHub.Error) ? "" : " — " + SensorHub.Error);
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
                    d.Add(k.TrimEnd() + ": " + (c[0] - c[2]) + " sensores" + (c[2] > 0 ? " (+" + c[2] + " de reserva do Windows, desligados: o leitor padrão já lê esses tipos)" : "")
                        + (c[3] > 0 ? " · " + c[3] + " sem leitura nesta placa (normal)" : "") + (c[1] > 0 ? " (" + c[1] + " sem valor agora)" : ""));
                }
                if (slOrdem.Count > 0)
                {
                    d.Add("Sem leitura nesta placa (normal: o driver não informa ou a reserva do Windows espera o driver):");
                    foreach (string grp in slOrdem) d.Add("  " + grp + ": " + string.Join(", ", semLeitura[grp].ToArray()));
                }
                if (semValor.Count > 0 && tarde)
                {
                    d.Add("Sem valor depois de " + Startup.Seconds.ToString("0") + " s aberto (" + semValor.Count + "):");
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
                        bool temp = sn.IsRealTemp && !grp.StartsWith("Armazenamento") && !grp.StartsWith("Bateria");
                        bool clk = sn.Type == "Clock" && grp.StartsWith("Processador") && (sn.Name ?? "").StartsWith("Core #");
                        if (!temp && !clk) continue;
                        float? lv = sn.Last; if (!lv.HasValue) continue;
                        trav.Add(grp.TrimEnd() + " > " + sn.Name + " = " + sn.Fmt(lv) + " há " + ((int)(agora - sn.Mudou).TotalSeconds) + " s");
                    }
                    if (trav.Count > 0)
                    {
                        d.Add("Mesmo valor por 60 s ou mais (pode ser normal com o PC parado; se repetir com o PC em uso, a leitura travou) (" + trav.Count + "):");
                        for (int i = 0; i < trav.Count && i < 20; i++) d.Add("  " + trav[i]);
                    }
                    else d.Add("Leituras travadas: nenhuma (temperaturas e clocks dos núcleos mudando)");
                }
                // v1.67: icones de sensor na bandeja (so le o .ini: nao cria nem muda icone)
                try
                {
                    List<TrayIconDef> ti = TrayIcons.Saved();
                    if (ti.Count == 0) d.Add("Ícones na bandeja: nenhum");
                    else
                    {
                        HashSet<string> ks = new HashSet<string>(); foreach (Sn sn in all) ks.Add(sn.Key);
                        List<string> falta = new List<string>(), fontes = new List<string>();
                        foreach (TrayIconDef td in ti)
                        {
                            if (!ks.Contains(td.Key)) falta.Add(TrayIcons.KeyName(td.Key));
                            string fo = td.FontName + (td.Bold ? " negrito" : "") + (TrayIcons.FontOk(td.FontName) ? "" : " (não instalada" + (TrayIcons.FontOk("Tahoma") ? ": sai em Tahoma)" : ")"));
                            if (!fontes.Contains(fo)) fontes.Add(fo);
                        }
                        bool ligado = Settings.Get("trayico.on", "1") == "1";
                        d.Add("Ícones na bandeja: " + ti.Count + " (" + (ligado ? "ligados" : "desligados") + "; " + (ti.Count - falta.Count) + " sensor(es) achado(s), " + falta.Count + " não achado(s)"
                            + (falta.Count > 0 && !tarde ? " - programa aberto há menos de 30 s, a fase 2 pode não ter chegado" : "") + "; fonte: " + string.Join(", ", fontes.ToArray()) + ")"
                            + (ligado && Settings.Get("trayico.hide", "0") == "1" ? " · ícone normal do BunoTunner escondido" : ""));
                        foreach (string nf in falta) d.Add("  não achado: " + nf);
                    }
                }
                catch (Exception ex) { d.Add("Ícones na bandeja: não deu para ler (" + ex.GetType().Name + ")"); }
                if (!string.IsNullOrEmpty(SensorHub.Error)) d.Add("Erro informado: " + SensorHub.Error);
                return none * 3 > all.Count ? "AVISO|" + all.Count + " sensores, " + none + " sem valor" : "OK|" + all.Count + " sensores em " + go.Count + " grupos";   // (v1.64: "none" nao conta a reserva desligada nem o que a placa nao informa)
            });
            add("Sensores da placa-mãe (Super I/O / controlador embarcado)", delegate(List<string> d)
            {
                int n = 0; List<string> chips = new List<string>();
                foreach (Sn sn in Snap(SensorHub.PcSensors))
                {
                    string c = SensorHub.BoardChip(sn.Group);   // v1.55: antes procurava o nome errado do grupo (aviso falso)
                    if (c == null) continue;
                    n++; if (!chips.Contains(c)) chips.Add(c);
                }
                if (n > 0) return "OK|" + string.Join(", ", chips.ToArray()) + " — " + n + " sensores";
                if (mobo != null && mobo.Laptop) return "N/SUP|notebook sem controlador de sensores reconhecido";
                return "AVISO|nenhum chip Super I/O encontrado" + (PawnIo.Installed() ? "" : " — precisa do PawnIO (botão \"PawnIO\" no topo do programa)");
            });
            add("Ventoinhas", delegate(List<string> d)
            {
                int fans = 0, ctl = 0, gf = 0;
                foreach (Sn sn in Snap(SensorHub.PcSensors)) { if (sn.Type == "Fan") fans++; else if (sn.Type == "Control") ctl++; }
                foreach (Gpu g in Snap(SensorHub.Gpus)) if (g.Oc != null && g.Oc.CanFan) gf++;
                d.Add("Leitura de RPM no PC: " + fans + " · controles no PC: " + ctl + " · GPUs com controle: " + gf);
                if (fans + ctl == 0 && !PawnIo.Installed() && (mobo == null || !mobo.Laptop))   // v1.57
                    return "AVISO|ventoinhas da placa-mãe não lidas: precisa do PawnIO (botão \"PawnIO\" no topo do programa)" + (gf > 0 ? " · " + gf + " GPU(s) com controle" : "");
                if (fans + ctl + gf > 0) return "OK|" + fans + " com RPM, " + ctl + " controláveis no PC, " + gf + " GPU(s)";
                if (mobo != null && mobo.Laptop) return "N/SUP|notebook: as ventoinhas são controladas pelo próprio notebook (EC do fabricante), sem leitura pelo Windows";   // v1.56
                return "AVISO|nenhuma ventoinha encontrada";
            });
            add("Discos (Windows, S.M.A.R.T., NVMe, RAID)", delegate(List<string> d)
            {
                string err;
                List<DiskInfo> l = StoragePage.ReadAll(out err);
                if (l.Count == 0) return "FALHOU|" + (err ?? "nenhum disco");
                // v1.59: na ordem do numero do disco (antes saia 0, 2, 1)
                l.Sort(delegate(DiskInfo a, DiskInfo b) { int x, y; bool ax = int.TryParse(a.Id, out x), by = int.TryParse(b.Id, out y); return ax && by ? x.CompareTo(y) : ax ? -1 : by ? 1 : string.CompareOrdinal(a.Id, b.Id); });
                List<string> sum = new List<string>(); int smart = 0, nvme = 0, nvOk = 0, bad = 0;
                foreach (DiskInfo x in l)
                {
                    if (x.Smart.Count > 0) smart++;
                    if (x.Bus == "NVMe") { nvme++; if (x.NvUsed >= 0) nvOk++; }
                    string h = StoragePage.Health(x);
                    if (h == "Ruim" || h == "Atenção") bad++;
                    List<string> letters = new List<string>(); bool raid = false;
                    foreach (DiskInfo.Part p in x.Parts) { if (p.Letter.Length > 0 && !letters.Contains(p.Letter + ":")) letters.Add(p.Letter + ":"); if (p.Raid.Length > 0) raid = true; }
                    d.Add("Disco " + x.Id + ": " + x.Name + " · " + x.Bus + " · " + x.Media + " · " + DiskInfo.Bin(x.Size) + " · firmware " + x.Fw + " · saúde " + h +
                        (double.IsNaN(x.Life) ? "" : " · vida " + x.Life.ToString("0") + "%") + (double.IsNaN(x.Temp) ? "" : " · " + x.Temp.ToString("0") + " °C") +
                        (double.IsNaN(x.Hours) ? "" : " · " + x.Hours.ToString("0") + " h ligado") +
                        (x.Bus == "NVMe" && x.Smart.Count == 0 ? " · S.M.A.R.T.: " + (x.NvUsed >= 0 ? "pelo log NVMe" : "log NVMe não lido") :   // v1.62: NVMe nao tem a tabela de atributos do SATA
                         " · S.M.A.R.T. " + x.Smart.Count + " atributos" + (x.Bus == "NVMe" ? " · log NVMe " + (x.NvUsed >= 0 ? "ok" : "não lido") : "")) +
                        (letters.Count > 0 ? " · " + string.Join(" ", letters.ToArray()) : "") + (raid ? " · RAID/Espaço de Armazenamento" : "") + (x.Reason.Length > 0 ? " · motivo: " + x.Reason : ""));
                    if (x.Media != "RAM") sum.Add(x.Name + " " + DiskInfo.Bin(x.Size) + " (" + x.Bus + ")");
                }
                Pc("Discos", string.Join(" · ", sum.ToArray()));
                string tail = (bad > 0 ? " · " + bad + " com saúde Atenção/Ruim" : "");
                if (nvme > nvOk) return "AVISO|" + l.Count + " discos; log NVMe não lido em " + (nvme - nvOk) + " de " + nvme + tail;
                return "OK|" + l.Count + " discos, S.M.A.R.T. em " + smart + (nvme > 0 ? ", log NVMe " + nvOk + "/" + nvme : "") + tail;
            });
            add("Internet / rede (só a lista de adaptadores)", delegate(List<string> d)
            {
                int up = 0;
                foreach (System.Net.NetworkInformation.NetworkInterface ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                {
                    try
                    {
                        if (ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Tunnel) continue;
                        bool on = ni.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up;
                        if (on) up++;
                        d.Add(ni.Description + " · " + ni.NetworkInterfaceType + " · " + (on ? (ni.Speed / 1000000) + " Mb/s" : "desconectado"));
                    }
                    catch (Exception) { }
                }
                return up > 0 ? "OK|" + up + " adaptador(es) conectado(s)" : "AVISO|nenhum adaptador conectado";
            });
            // v1.64: curvas/modos de ventoinha e alertas salvos que apontam para algo que nao existe mais (ex.: depois de trocar GPU ou driver)
            add("Ventoinhas e alertas salvos (só confere)", delegate(List<string> d)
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
                    if (!canais.Contains(ch)) { av.Add("ventoinha \"" + nome + "\" (" + (kv[1] == "2" ? "curva" : "fixa") + ") não existe mais neste PC"); continue; }
                    if (kv[1] == "2")
                    {
                        curvas++;
                        FanCurve f = null; try { f = FanCurve.Load(Settings.Get("fan.curve." + ch, "")); } catch (Exception) { }
                        if (f == null) av.Add("curva da ventoinha \"" + nome + "\" não abre");
                        else if (f.Src.StartsWith("sn:") && !keys.Contains(f.Src.Substring(3))) av.Add("curva da ventoinha \"" + nome + "\" usa o sensor \"" + f.Src.Substring(3).Replace("~:~", " > ") + "\", que não existe mais (a curva fica sem temperatura)");
                    }
                }
                d.Add("Ventoinhas com modo salvo: " + modos + " (" + curvas + " com curva)");
                int alertas = 0;
                string al = Settings.Get("alerts", "");
                if (al.Length > 0)
                    foreach (string e in al.Split(new string[] { "~|~" }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        string[] p = e.Split(new string[] { "~=~" }, StringSplitOptions.None);
                        if (p.Length != 2) continue;
                        alertas++;
                        if (!keys.Contains(p[0])) av.Add("alerta do sensor \"" + p[0].Replace("~:~", " > ") + "\" não dispara: o sensor não existe mais");
                    }
                d.Add("Alertas salvos: " + alertas);
                foreach (string a in av) d.Add("  " + a);
                if (av.Count > 0) return "AVISO|" + av.Count + " item(ns) apontando para ventoinha/sensor que não existe mais";
                return "OK|" + modos + " ventoinha(s) com modo salvo, " + alertas + " alerta(s), tudo encontrado";
            });
            // v1.64: overlay: RivaTuner, leitura de FPS, atalho e arquivos .bto
            add("Overlay (RivaTuner, FPS, atalho, .bto)", delegate(List<string> d)
            {
                List<string> av = new List<string>();
                d.Add("Overlay: " + (Overlay.On ? (Overlay.Hidden ? "ligado (escondido)" : "ligado") : "desligado"));
                string rv = null; try { rv = Rtss.Versao(); } catch (Exception) { }
                d.Add("RivaTuner (RTSS): " + (rv != null ? "aberto e conversando com o BunoTunner (memória compartilhada v" + rv + ")" : "fechado (o overlay usa a janela própria do BunoTunner)"));
                if (FpsMon.Running) d.Add("Leitura de FPS (ETW): funcionando");
                else if (!string.IsNullOrEmpty(FpsMon.Error)) { d.Add("Leitura de FPS (ETW): " + FpsMon.Error); if (Overlay.On) av.Add("a leitura de FPS não inicia: " + FpsMon.Error); }
                else d.Add("Leitura de FPS (ETW): parada (só liga com o overlay ligado)");
                if (Overlay.KeyVk == 0) d.Add("Atalho do overlay: nenhum");
                else
                {
                    d.Add("Atalho do overlay: " + Overlay.KeyName() + " — " + (Overlay.KeyOk ? "aceito pelo Windows" : "RECUSADO pelo Windows (outro programa já usa essa combinação)"));
                    if (!Overlay.KeyOk) av.Add("o atalho " + Overlay.KeyName() + " foi recusado pelo Windows");
                }
                int bto = 0, ruins = 0;
                try
                {
                    foreach (string f in Directory.GetFiles(Instalacao.Dados, "*.bto", SearchOption.TopDirectoryOnly))
                    {
                        bto++;
                        if (!Instalacao.EhBto(f)) { ruins++; d.Add("  " + Path.GetFileName(f) + ": não é uma configuração do BunoTunner (1ª linha diferente)"); }
                    }
                }
                catch (Exception) { }
                d.Add("Configurações do overlay (.bto) em Dados: " + bto + (ruins > 0 ? " (" + ruins + " com problema)" : ""));
                if (ruins > 0) av.Add(ruins + " arquivo(s) .bto com problema");
                if (av.Count > 0) return "AVISO|" + string.Join(" · ", av.ToArray());
                return "OK|RTSS " + (rv != null ? "aberto" : "fechado") + " · FPS " + (FpsMon.Running ? "lendo" : "parado") + " · " + bto + " .bto";
            });
            // v1.64: APIs que o benchmark grafico usa (so confere se existem; nao abre o render)
            add("APIs gráficas do benchmark (DirectX 12, Vulkan, OpenGL)", delegate(List<string> d)
            {
                List<string> l = new List<string>();
                string dx = ApiCheck.Dx12(), vk = ApiCheck.Vulkan(), gl = ApiCheck.OpenGl();
                d.Add("DirectX 12: " + dx); d.Add("Vulkan: " + vk); d.Add("OpenGL: " + gl);
                foreach (string[] x in new string[][] { new string[] { "DirectX 12", dx }, new string[] { "Vulkan", vk }, new string[] { "OpenGL", gl } })
                    if (!x[1].StartsWith("ok")) l.Add(x[0]);
                if (l.Count == 3) return "AVISO|nenhuma API gráfica respondeu";
                if (l.Count > 0) return "OK|sem " + string.Join(" e ", l.ToArray()) + " (o benchmark usa as outras)";
                return "OK|DirectX 12, Vulkan e OpenGL disponíveis";
            });
            add("Afinidade de processos (lista de processos)", delegate(List<string> d)
            {
                Process[] ps = Process.GetProcesses();
                int n = ps.Length, denied = 0;
                foreach (Process p in ps) { TimeSpan t; if (!AffinityPage.CpuTime(p.Id, out t)) denied++; p.Dispose(); }   // v1.55: sem excecao
                d.Add(n + " processos · sem acesso nem para consulta limitada: " + denied + " (normal: Ocioso do sistema e alguns processos protegidos)");
                return n > 0 ? "OK|" + n + " processos (" + (n - denied) + " acessíveis)" : "FALHOU|lista de processos vazia";
            });
            add("Desinstalador (programas instalados)", delegate(List<string> d)
            {
                List<string[]> l = Installed();
                return l.Count > 0 ? "OK|" + l.Count + " programas no registro" : "FALHOU|nenhum programa encontrado no registro";
            });
            add("Driver do chipset", delegate(List<string> d)
            {
                foreach (string[] p in Installed())
                    if (Regex.IsMatch(p[0], @"^AMD Chipset Software|Intel\(R\) Chipset Device Software|^Intel Chipset Device Software", RegexOptions.IgnoreCase))
                    {
                        string c = p[0] + (p[1].Length > 0 ? " " + p[1] : "");
                        Pc("Driver do chipset", c);
                        return "OK|" + c;
                    }
                // v1.56: sem o pacote: driver do chipset em uso (SMBus/LPC/eSPI). A Intel instala so arquivos .inf (nao aparece em Programas)
                string inUse = "";
                foreach (string[] w in Wmi("SELECT DeviceName, DriverVersion FROM Win32_PnPSignedDriver WHERE DeviceName LIKE '%SMBus%' OR DeviceName LIKE '%LPC%' OR DeviceName LIKE '%eSPI%'", "DeviceName", "DriverVersion"))
                    if (w[0].Length > 0 && (cpuVendor.Length == 0 || w[0].IndexOf(cpuVendor, StringComparison.OrdinalIgnoreCase) >= 0)) { inUse = (w[0] + " " + w[1]).Trim(); break; }
                if (inUse.Length > 0) { d.Add("Driver em uso: " + inUse); Pc("Driver do chipset", inUse + " (do Windows)"); }
                if (cpuVendor == "Intel" && inUse.Length > 0) return "OK|drivers do chipset instalados pelo Windows (normal na Intel: o pacote só instala arquivos .inf) — " + inUse;
                return "AVISO|pacote de drivers do chipset não encontrado" + (cpuVendor == "AMD" ? " (no Ryzen o AMD Chipset Software é recomendado)" : " (pode estar usando só os drivers do Windows Update)") + (inUse.Length > 0 ? " — em uso: " + inUse : "");
            });
            add("BIOS no site do fabricante (só lê a lista, não baixa nada)", delegate(List<string> d)
            {
                if (mobo == null) return "N/SUP|placa-mãe não lida";
                if (!MoboWeb.HasReader(mobo)) return "N/SUP|sem leitor de BIOS para " + ((mobo.Brand + " " + mobo.Model).Trim().Length > 0 ? (mobo.Brand + " " + mobo.Model).Trim() : "esta placa");
                BiosFind r = find ?? MoboWeb.Find(mobo);   // v1.56: reaproveita a lista lida na etapa da placa-mae
                d.Add("Página: " + r.Page + (r.Search ? " (busca)" : "") + (r.Rev.Length > 0 ? " · " + r.Rev + (r.RevGuess ? " (revisão não informada pelo Windows)" : "") : ""));
                if (r.Files.Count > 0)
                {
                    BiosFile f = r.Files[0];
                    d.Add("Mais nova no site: " + (f.Version.Length > 0 ? f.Version : f.Title) + (f.Beta ? " (beta)" : "") + (f.DateText.Length > 0 ? " · " + f.DateText : "") + (f.Size.Length > 0 ? " · " + f.Size : ""));
                    bool found = false; foreach (BiosFile x in r.Files) if (FwScan.SameVer(x, mobo.BiosVer)) found = true;
                    d.Add("BIOS instalada (" + mobo.BiosVer + ") " + (found ? "encontrada na lista" : "não encontrada na lista (o fabricante tirou do site)"));
                }
                if (cpuVendor == "AMD" && mobo.AgesaSrc.Length > 0 && mobo.AgesaSrc != "firmware") d.Add("AGESA pelo site: " + mobo.Agesa + " — " + mobo.AgesaSrc);
                else if (cpuVendor == "AMD" && mobo.Agesa.Length == 0) d.Add("AGESA pelo site: " + (r.SemResposta ? "o site não respondeu" : "não encontrado nas descrições"));
                if (r.Files.Count == 0 && r.SemResposta) return "AVISO|o site da " + mobo.Brand + " não respondeu (2 tentativas) — para baixar manualmente: " + r.Page;   // v1.62
                return r.Files.Count > 0 ? "OK|" + r.Files.Count + " BIOS na lista (" + mobo.Brand + ")" : "FALHOU|lista vazia (" + mobo.Brand + ")";
            });
            return s;
        }

        static string Tag(string st) { return st == "OK" ? "[  OK  ]" : st == "FALHOU" ? "[FALHOU]" : st == "N/SUP" ? "[N/SUP ]" : "[AVISO ]"; }
        public static string Line(string name, string st, string text, long ms) { return Tag(st) + " " + name + " — " + text + "  (" + Ms(ms) + ")"; }
        public void Add(string name, string st, string text, long ms, List<string> d)
        {
            if (st == "OK") Ok++; else if (st == "FALHOU") Fail++; else if (st == "N/SUP") NotSup++; else Warn++;
            res.AppendLine(Line(name, st, text, ms));
            if (d.Count > 0) { det.AppendLine("[" + name + "]"); foreach (string l in d) det.AppendLine("  " + l); det.AppendLine(); }
        }

        public string Report(float dpi, bool cancelled)
        {
            StringBuilder sb = new StringBuilder();
            bool admin = false; try { admin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); } catch (Exception) { }
            string theme = Xp.Theme >= 0 && Xp.Theme < Xp.ThemeNames.Length ? Xp.ThemeNames[Xp.Theme] : "?";
            sb.AppendLine("===== BunoTunner " + Xp.Version + " — Relatório de diagnóstico =====");
            sb.AppendLine("Código: BT-" + Xp.Version.TrimStart('v') + " · " + (winShort.Length > 0 ? winShort : "W?") + " · " + (cpuVendor.Length > 0 ? cpuVendor : "CPU?") +
                (socket.Length > 0 ? "-" + Regex.Replace(socket, @"\s+", "") : "") + " · " + (gpuShort.Length > 0 ? gpuShort : "GPU?") + " · tema " + theme + " · idioma " + (Lang.Cur == 1 ? "EN" : "PT"));
            sb.AppendLine("Gerado em: " + DateTime.Now.ToString("dd/MM/yyyy HH:mm") + " · administrador: " + (admin ? "sim" : "NÃO") + " · escala da tela: " + Math.Round(dpi / 96f * 100) + "% · programa aberto há " + Startup.Seconds.ToString("0") + " s");
            sb.AppendLine("Resumo: " + Ok + " OK · " + Fail + " falharam · " + Warn + " avisos · " + NotSup + " não suportados" + (cancelled ? " · CANCELADO (relatório parcial)" : ""));
            sb.AppendLine("Só leitura: nada foi alterado no PC. Sem números de série, nome de usuário ou nome do PC.");
            // v1.60: logo depois de abrir, parte dos sensores (discos, rede) ainda nao teve a 2a leitura
            if (Startup.Seconds < 15) sb.AppendLine("Atenção: relatório gerado " + Startup.Seconds.ToString("0") + " s depois de abrir o programa; alguns sensores (discos, rede) ainda podem aparecer \"sem valor agora\". Para um retrato completo, gere de novo depois de ~15 s.");
            sb.AppendLine();
            sb.AppendLine("---- PC ----");
            foreach (string k in pcOrder) sb.AppendLine(k.PadRight(18) + ": " + pc[k]);
            sb.AppendLine();
            sb.AppendLine("---- Resultado das funções ----");
            sb.Append(res);
            sb.AppendLine();
            sb.AppendLine("---- Detalhes ----");
            sb.Append(det);
            sb.AppendLine("---- Exceções registradas desde que o programa abriu (a maioria é tratada e normal; servem de pista) ----");
            List<string> er = Diag.Errors(40);
            if (er.Count == 0) sb.AppendLine("(nenhuma)"); else foreach (string l in er) sb.AppendLine(l);
            sb.AppendLine();
            List<string> nt = Diag.Notes();
            if (nt.Count > 0)
            {
                sb.AppendLine("---- Avisos internos ----");
                foreach (string l in nt) sb.AppendLine(l);
                sb.AppendLine();
            }
            sb.AppendLine("---- Sites consultados (só o nome do site e o resultado) ----");
            List<string> nets = Diag.Nets();
            if (nets.Count == 0) sb.AppendLine("(nenhum)"); else foreach (string l in nets) sb.AppendLine(l);
            sb.AppendLine();
            sb.AppendLine("---- Tempos ----");
            foreach (string l in Diag.Times()) sb.AppendLine(l);
            sb.AppendLine("Abertura do programa:");
            foreach (string l in Startup.Text().Replace("\r", "").Split('\n')) if (l.Trim().Length > 0) sb.AppendLine("  " + l.TrimEnd());
            return Privacy(sb.ToString());
        }
        // tira nome de usuario, nome do PC e pastas pessoais
        public static string Privacy(string s)
        {
            try
            {
                string prof = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (prof.Length > 3) s = Regex.Replace(s, Regex.Escape(prof), "%USERPROFILE%", RegexOptions.IgnoreCase);
                string u = Environment.UserName ?? "";
                if (u.Length >= 3) s = Regex.Replace(s, @"(?<![A-Za-z0-9])" + Regex.Escape(u) + @"(?![A-Za-z0-9])", "<usuário>", RegexOptions.IgnoreCase);
                string m = Environment.MachineName ?? "";
                if (m.Length >= 3) s = Regex.Replace(s, @"(?<![A-Za-z0-9])" + Regex.Escape(m) + @"(?![A-Za-z0-9])", "<pc>", RegexOptions.IgnoreCase);
            }
            catch (Exception) { }
            return s;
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
            Text = "Relatório de diagnóstico — BunoTunner " + Xp.Version; Size = new Size(720, 600); StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false; MaximizeBox = false; MinimizeBox = false;
            Panel body = new Panel(); body.Dock = DockStyle.Fill; Controls.Add(body);
            lblHead = UI.Lbl(body, "", 12, 8, Xp.UiBold, Xp.Text); lblHead.Tag = "nolang"; lblHead.AutoSize = false; lblHead.AutoEllipsis = true; lblHead.SetBounds(12, 8, 680, 18);
            lblHead.Text = Lang.T("Testando as funções do BunoTunner (só leitura)...");
            pb.SetBounds(12, 30, 680, 18); body.Controls.Add(pb);
            tb.ReadOnly = true; tb.WordWrap = false; tb.ScrollBars = RichTextBoxScrollBars.Both; tb.DetectUrls = false; tb.HideSelection = false;
            tb.BackColor = Xp.EditBg; tb.ForeColor = Xp.Text; tb.BorderStyle = BorderStyle.FixedSingle;
            try { tb.Font = new Font("Consolas", 9f); } catch (Exception) { tb.Font = new Font(FontFamily.GenericMonospace, 9f); }
            tb.SetBounds(12, 56, 680, 400); body.Controls.Add(tb);
            DNote note = new DNote(); note.Kind = 0; note.SetBounds(12, 462, 680, 34); body.Controls.Add(note);
            note.Text = Lang.T("Só leitura: nada é alterado no PC (sem OC, ventoinha, tensão ou downloads). Números de série, nome de usuário e nome do PC não entram no relatório.");
            bSave = UI.Btn(body, "Salvar na Área de Trabalho", 12, 504, 190, delegate { Save(); });
            bCopy = UI.Btn(body, "Copiar relatório", 208, 504, 150, delegate
            {
                try { Clipboard.SetText(report ?? tb.Text); lblHead.Text = Lang.T("Relatório copiado. Cole na conversa com o desenvolvedor."); } catch (Exception) { }
            });
            bClose = UI.Btn(body, "Cancelar", 602, 504, 90, delegate
            {
                if (done) { Close(); return; }
                run.Cancel = true; bClose.Enabled = false; lblHead.Text = Lang.T("Cancelando... (termina a etapa atual)");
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
        void Begin()
        {
            float dpi = 96f; try { using (Graphics g = CreateGraphics()) dpi = g.DpiX; } catch (Exception) { }
            dpi = EscalaReal(dpi);
            Th.Thread t = new Th.Thread(delegate()
            {
                Lang.ForcePt = true;   // v1.55: o relatorio sai inteiro em portugues, mesmo com o programa em ingles
                List<KeyValuePair<string, Func<List<string>, string>>> steps = run.Steps();
                for (int i = 0; i < steps.Count; i++)
                {
                    if (run.Cancel) break;
                    string name = steps[i].Key;
                    int ii = i;
                    Ui(delegate
                    {
                        lblHead.Text = Lang.T("Testando as funções do BunoTunner (só leitura)...") + " " + (ii + 1) + "/" + steps.Count + " — " + name;
                        pb.Value = ii * 100 / steps.Count;
                    });
                    List<string> d = new List<string>();
                    Stopwatch sw = Stopwatch.StartNew();
                    string r;
                    try { r = steps[i].Value(d) ?? "FALHOU|sem resposta"; }
                    catch (Exception ex) { r = "FALHOU|erro: " + ex.GetType().Name + " — " + ex.Message; }
                    long ms = sw.ElapsedMilliseconds;
                    int p = r.IndexOf('|');
                    string st = p > 0 ? r.Substring(0, p) : "OK", tx = p > 0 ? r.Substring(p + 1) : r;
                    run.Add(name, st, tx, ms, d);
                    string line = DiagRun.Privacy(DiagRun.Line(name, st, tx, ms));
                    Ui(delegate { tb.AppendText(line + "\n"); });
                }
                string rep = run.Report(dpi, run.Cancel);
                Ui(delegate
                {
                    report = rep.Replace("\r\n", "\n").Replace("\n", "\r\n"); done = true;
                    pb.Value = 100;
                    lblHead.ForeColor = run.Fail > 0 ? Color.FromArgb(192, 57, 43) : Xp.Good;
                    lblHead.Text = (run.Cancel ? Lang.T("Relatório cancelado (parcial):") : Lang.T("Relatório pronto:")) + " " + run.Ok + " OK · " + run.Fail + " " + Lang.Pick("falharam", "failed") +
                        " · " + run.Warn + " " + Lang.Pick("avisos", "warnings") + " · " + run.NotSup + " " + Lang.Pick("não suportados", "not supported");
                    tb.Text = report.Replace("\r\n", "\n");
                    tb.SelectionStart = 0; tb.ScrollToCaret();
                    bSave.Enabled = bCopy.Enabled = true;
                    bClose.Enabled = true; bClose.Text = Lang.T("Fechar");
                });
            });
            t.IsBackground = true; t.Name = "Diagnostico"; t.Start();
        }
        void Save()
        {
            try
            {
                string f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "BunoTunner_diagnostico_" + DateTime.Now.ToString("yyyy-MM-dd_HHmm") + ".txt");
                File.WriteAllText(f, report ?? tb.Text, new UTF8Encoding(true));
                lblHead.Text = Lang.T("Relatório salvo na Área de Trabalho:") + " " + Path.GetFileName(f);
                MoboWeb.Reveal(f);
            }
            catch (Exception ex) { Dlg.Show(this, Lang.Pick("Não foi possível salvar: ", "Could not save: ") + ex.Message, "BunoTunner"); }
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
                if (!File.Exists(Sys("d3d12.dll"))) return "não existe neste Windows";
                Guid g = new Guid("189819f1-1db6-4b57-be54-1821339b85f7");   // ID3D12Device; ppDevice nulo = so testa, nao cria
                int r = D3D12Test(IntPtr.Zero, 0xb000, ref g, IntPtr.Zero);
                return r >= 0 ? "ok (a placa padrão aceita o nível 11_0)" : "a placa padrão recusou (0x" + r.ToString("X8") + ")";
            }
            catch (Exception ex) { return "não respondeu (" + ex.Message + ")"; }
        }
        public static string Vulkan()
        {
            IntPtr m = IntPtr.Zero;
            try
            {
                m = LoadLibraryW("vulkan-1.dll");
                if (m == IntPtr.Zero) return "vulkan-1.dll não encontrado (driver da placa sem Vulkan)";
                IntPtr f = GetProcAddress(m, "vkEnumerateInstanceVersion");
                if (f == IntPtr.Zero) return "ok (Vulkan 1.0)";
                uint v; int r = ((DVer)Marshal.GetDelegateForFunctionPointer(f, typeof(DVer)))(out v);
                return r == 0 ? "ok (Vulkan " + ((v >> 22) & 0x7F) + "." + ((v >> 12) & 0x3FF) + "." + (v & 0xFFF) + ")" : "vulkan-1.dll respondeu com erro " + r;
            }
            catch (Exception ex) { return "não respondeu (" + ex.Message + ")"; }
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
            if (!File.Exists(Sys("opengl32.dll"))) return "opengl32.dll não existe";
            return l.Count > 0 ? "ok (driver OpenGL: " + string.Join(", ", l.ToArray()) + ")" : "só o OpenGL básico do Windows (nenhuma placa com driver OpenGL)";
        }
    }
}
