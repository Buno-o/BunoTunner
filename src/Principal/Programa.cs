// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Entrada do programa, tela de abertura, configuracoes e iniciar com o Windows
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
    //  Entrada. As DLLs do LibreHardwareMonitor ficam embutidas no .exe
    // ------------------------------------------------------------------
    // Registro de tempos da abertura (BunoTunner_startup.log) + tela de abertura
    static class Startup
    {
        static Stopwatch sw = Stopwatch.StartNew();
        static long last;
        static StringBuilder log = new StringBuilder();
        static object lk = new object();
        public static string Status = "Starting...";
        public static void Mark(string what)
        {
            lock (lk)
            {
                long now = sw.ElapsedMilliseconds;
                log.AppendLine(now.ToString().PadLeft(6) + " ms  (+" + (now - last).ToString().PadLeft(5) + ")  " + what);
                last = now;
                Status = what;
            }
        }
        public static double Seconds { get { return sw.ElapsedMilliseconds / 1000.0; } }
        // v1.54: tempos da abertura para o relatorio de diagnostico
        // v1.70 (H1): o passo que ainda esta em andamento sai no fim, com ha quanto tempo esta nele (o relatorio mostra onde parou)
        static Func<string> doing; static long doingAt;
        public static void Doing(Func<string> what) { lock (lk) { doing = what; doingAt = sw.ElapsedMilliseconds; } }
        public static void Doing(string what) { if (what == null) Doing((Func<string>)null); else Doing(delegate { return what; }); }
        public static string Text()
        {
            string s; Func<string> d; long at, now;
            lock (lk) { s = log.ToString(); d = doing; at = doingAt; now = sw.ElapsedMilliseconds; }
            if (d == null) return s;
            string t = "?"; try { t = d(); } catch (Exception) { }
            return s + at.ToString().PadLeft(6) + " ms  (in progress for " + ((now - at) / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " s)  " + t + "\r\n";
        }
        public static void Save()
        {
            try
            {
                string t = Text();
                lock (lk)
                    System.IO.File.WriteAllText(System.IO.Path.Combine(Instalacao.Dados, "BunoTunner_startup.log"),
                        "BunoTunner - startup timings (each line: total time, time of this step)\r\n" + t);
            }
            catch (Exception) { }
        }

        static Th.Thread st; static SplashForm sp;
        public static void ShowSplash()
        {
            try
            {
                Th.ManualResetEvent ready = new Th.ManualResetEvent(false);
                st = new Th.Thread(delegate ()
                {
                    sp = new SplashForm();
                    Th.SynchronizationContext ctx = null;
                    sp.Shown += delegate { ctx = Th.SynchronizationContext.Current; ready.Set(); };
                    try { Application.Run(sp); } catch (Exception) { ready.Set(); }
                    SoltarAvisos(ctx);   // v1.65
                });
                st.SetApartmentState(Th.ApartmentState.STA);
                st.IsBackground = true; st.Start();
                ready.WaitOne(3000);
            }
            catch (Exception) { }
        }
        // v1.65: o thread da tela de abertura acaba quando ela fecha; avisos do Windows (SystemEvents: tema, tela, energia...)
        // que ficaram inscritos nele dariam "InvalidAsynchronousStateException: o thread de destino nao existe mais" a cada aviso.
        // Solta os que apontam para esse thread (se a estrutura interna do .NET for outra, nao faz nada).
        static void SoltarAvisos(Th.SynchronizationContext ctx)
        {
            if (ctx == null) return;
            int n = 0;
            try
            {
                Type se = typeof(Microsoft.Win32.SystemEvents);
                FieldInfo hf = se.GetField("_handlers", BindingFlags.NonPublic | BindingFlags.Static);
                FieldInfo lf = se.GetField("eventLockObject", BindingFlags.NonPublic | BindingFlags.Static);
                System.Collections.IDictionary hs = hf == null ? null : hf.GetValue(null) as System.Collections.IDictionary;
                if (hs == null) return;
                object lk = lf != null ? lf.GetValue(null) : null;
                lock (lk ?? hs)
                    foreach (object lst in hs.Values)
                    {
                        System.Collections.IList l = lst as System.Collections.IList;
                        if (l == null) continue;
                        for (int i = l.Count - 1; i >= 0; i--)
                        {
                            object info = l[i]; if (info == null) continue;
                            FieldInfo cf = info.GetType().GetField("_syncContext", BindingFlags.NonPublic | BindingFlags.Instance);
                            if (cf != null && ReferenceEquals(cf.GetValue(info), ctx)) { l.RemoveAt(i); n++; }
                        }
                    }
            }
            catch (Exception) { }
            if (n > 0) Diag.Note("Startup: " + n + " Windows notice(s) stuck on the startup screen were released");
        }
        public static void CloseSplash()
        {
            try { SplashForm f = sp; if (f != null && f.IsHandleCreated) f.BeginInvoke(new Action(f.Close)); }
            catch (Exception) { }
        }
    }

    class SplashForm : Form
    {
        Timer t = new Timer(); int tick;
        public SplashForm()
        {
            FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = false; TopMost = true; Size = new Size(380, 120);
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            t.Interval = 90; t.Tick += delegate { tick++; Invalidate(); }; t.Start();
        }
        protected override void OnFormClosed(FormClosedEventArgs e) { t.Stop(); t.Dispose(); base.OnFormClosed(e); Application.ExitThread(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Xp.Face);
            using (Pen p = new Pen(Xp.CapFrame, 2)) g.DrawRectangle(p, 1, 1, Width - 3, Height - 3);
            using (Font f = new Font(Xp.Ui.FontFamily, 15f, FontStyle.Bold))
                TextRenderer.DrawText(g, "BunoTunner", f, new Point(18, 14), Xp.Text);
            TextRenderer.DrawText(g, "Loading sensors and hardware...", Xp.Ui, new Point(20, 50), Xp.Text);
            string st = (Startup.Status ?? "");
            if (st.Length > 52) st = st.Substring(0, 52);
            TextRenderer.DrawText(g, st, Xp.Ui, new Point(20, 68), Xp.Dim);
            int x0 = 20, w = Width - 40, bw = 70, pos = (tick * 9) % (w + bw) - bw;
            using (SolidBrush bg = new SolidBrush(Xp.ProgBg)) g.FillRectangle(bg, x0, 94, w, 10);
            g.SetClip(new Rectangle(x0, 94, w, 10));
            using (SolidBrush fg = new SolidBrush(Xp.Prog2)) g.FillRectangle(fg, x0 + pos, 94, bw, 10);
        }
    }

    static class Program
    {
        [STAThread]
        static void Main()
        {
            try { SysDll.Preload(); } catch (Exception) { }   // v1.66: DLLs do driver/Windows sempre do System32
            // processo filho do Benchmark de GPU (Vulkan / DirectX 12): so abre a janela do render, sem o resto do programa
            try
            {
                string[] ra = Environment.GetCommandLineArgs();
                for (int i = 1; i < ra.Length; i++) if (ra[i] == "--render") { Environment.Exit(RChild.Entry(ra)); return; }
            }
            catch (Exception) { }
            // reinicio apos atualizar: espera o processo antigo terminar
            try
            {
                string[] ca = Environment.GetCommandLineArgs();
                for (int i = 1; i + 1 < ca.Length; i++) if (ca[i] == "--restart") { int pid; if (int.TryParse(ca[i + 1], out pid)) try { using (Process rp = Process.GetProcessById(pid)) rp.WaitForExit(60000);   // v1.71: fechar pode passar de 8 s (sensores, ventoinhas); antes o novo desistia por ver o antigo aberto, e o programa nao voltava
                    } catch (Exception) { } }
            }
            catch (Exception) { }
            AppDomain.CurrentDomain.AssemblyResolve += Resolve;
            // v1.60: no instalado (Program Files), traz as configuracoes das pastas antigas para Dados e apaga o .exe baixado que o instalou
            try { Instalacao.MigrarDados(null); } catch (Exception) { }
            try { Instalacao.ApagarAntigo(Environment.GetCommandLineArgs()); } catch (Exception) { }
            // atalho de OC (area de trabalho / barra de tarefas): aplica o overclock salvo e fecha.
            // Se o BunoTunner ja estiver aberto, manda o pedido para ele (assim nao abrem dois leitores de sensores ao mesmo tempo).
            try
            {
                string[] oa = Environment.GetCommandLineArgs();
                if (OcShortcut.IsOcArgs(oa))
                {
                    if (!OcShortcut.SendToRunning(oa)) Environment.ExitCode = OcShortcut.RunHeadless(oa);
                    return;
                }
            }
            catch (Exception) { }
            // instancia unica: se o programa ja estiver aberto (inclusive na bandeja), so traz a janela dele para frente
            try
            {
                bool created;
                // permissao para todos: assim uma copia sem admin enxerga a copia com admin (e vice-versa)
                SecurityIdentifier world = new SecurityIdentifier(WellKnownSidType.WorldSid, null);
                System.Security.AccessControl.MutexSecurity ms = new System.Security.AccessControl.MutexSecurity();
                ms.AddAccessRule(new System.Security.AccessControl.MutexAccessRule(world, System.Security.AccessControl.MutexRights.FullControl, System.Security.AccessControl.AccessControlType.Allow));
                Mx = new System.Threading.Mutex(true, "Local\\BunoTunner_SingleInstance", out created, ms);
                bool createdE;
                System.Security.AccessControl.EventWaitHandleSecurity es = new System.Security.AccessControl.EventWaitHandleSecurity();
                es.AddAccessRule(new System.Security.AccessControl.EventWaitHandleAccessRule(world, System.Security.AccessControl.EventWaitHandleRights.FullControl, System.Security.AccessControl.AccessControlType.Allow));
                ShowEv = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, "Local\\BunoTunner_ShowWindow", out createdE, es);
                if (created) { bool createdO; OcEv = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, OcShortcut.ApplyEvent, out createdO, es); }
                if (!created) { try { ShowEv.Set(); } catch (Exception) { } return; }
            }
            catch (Exception) { }
            // v1.60: rodando fora de Program Files (ex.: Downloads), pergunta uma vez se pode instalar
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                if (Instalacao.Oferecer()) return;
            }
            catch (Exception) { }
            Start();
        }

        public static System.Threading.Mutex Mx; public static System.Threading.EventWaitHandle ShowEv, OcEv;
        // pedidos dos atalhos de OC enquanto o programa esta aberto
        public static void ListenOc(Control c, Action apply)
        {
            if (OcEv == null) return;
            Listen(OcEv, c, apply, "oc-shortcut");
        }
        public static void ListenShow(Control c, Action show)
        {
            if (ShowEv == null) return;
            Listen(ShowEv, c, show, "single-instance");
        }
        // v1.66: o pedido pode chegar antes de a janela existir (atalho clicado nos 1-2 s da abertura): antes o BeginInvoke falhava e a
        // escuta parava pelo resto da sessao. Agora espera o handle da janela e tenta de novo; so para se a janela foi descartada
        static void Listen(System.Threading.EventWaitHandle ev, Control c, Action a, string name)
        {
            System.Threading.Thread t = new System.Threading.Thread(delegate()
            {
                while (true)
                {
                    try { ev.WaitOne(); } catch (Exception) { return; }
                    while (true)
                    {
                        try
                        {
                            if (c.IsDisposed) return;
                            if (c.IsHandleCreated) { c.BeginInvoke(a); break; }
                        }
                        catch (ObjectDisposedException) { return; }
                        catch (Exception) { }
                        System.Threading.Thread.Sleep(100);
                    }
                }
            });
            t.IsBackground = true; t.Name = name; t.Start();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Start()
        {
            try
            {
                try { AppDomain.CurrentDomain.UnhandledException += delegate { FanHub.Emergencia(); }; } catch (Exception) { }   // v1.75: queda do programa: ventoinhas de volta ao automatico
                Diag.Hook();   // v1.54: so registra as excecoes para o relatorio de diagnostico (nao muda o tratamento)
                try { Application.SetCompatibleTextRenderingDefault(false); } catch (Exception) { }   // ja chamado antes da pergunta de instalacao
                try { int mg = MigraIngles.Rodar(); if (mg > 0) Diag.Note("Settings: " + mg + " saved with the names of older versions moved to the new names"); } catch (Exception) { }   // v1.69
                Xp.SetTheme(Xp.IdOf(Settings.Get("theme", "luna")));
                try { XFastRam.Housekeeping(); } catch (Exception) { }
                Application.EnableVisualStyles();
                Startup.Mark("theme loaded");
                Startup.ShowSplash();
                // v1.59: em segundo plano, mantem a copia protegida das tarefas agendadas atualizada (e migra as tarefas antigas)
                System.Threading.ThreadPool.QueueUserWorkItem(delegate { try { System.Threading.Thread.Sleep(8000); Instalacao.Manter(); } catch (Exception) { } });
                Application.Run(new MainForm());
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.ToString(), "BunoTunner - fatal error");
            }
        }

        static Assembly Resolve(object sender, ResolveEventArgs args)
        {
            string n = new AssemblyName(args.Name).Name + ".dll";
            Assembly me = Assembly.GetExecutingAssembly();
            // v1.59: as DLLs vao comprimidas (GZip) dentro do .exe; a versao sem compressao continua aceita
            Stream st = me.GetManifestResourceStream(n + ".gz");
            bool gz = st != null;
            if (!gz) st = me.GetManifestResourceStream(n);
            if (st == null) return null;
            using (st)
            using (Stream src = gz ? (Stream)new System.IO.Compression.GZipStream(st, System.IO.Compression.CompressionMode.Decompress) : st)
            using (MemoryStream ms = new MemoryStream())
            {
                src.CopyTo(ms);
                return Assembly.Load(ms.ToArray());
            }
        }
    }

    static class AutoStart
    {
        const string TaskName = "BunoTunner";
        public static bool IsOn()
        {
            for (int i = 0; i < 3; i++)
            {
                int c; Proc.Run("schtasks.exe", "/query /tn " + TaskName, 20000, out c);
                if (c == 0) return Funciona();
                if (i < 2) System.Threading.Thread.Sleep(1200);   // logo apos o boot o Agendador pode demorar a responder
            }
            return false;
        }
        // v1.61: a tarefa existe, mas aponta para um BunoTunner.exe que nao existe mais (ex.: o baixado, apagado ao instalar) -> conta como desligado
        static bool Funciona()
        {
            try
            {
                foreach (string[] t in Instalacao.Tarefas())
                    if (t[0] == TaskName)
                    {
                        string cmd = Instalacao.Comando(t[1]);
                        return cmd.Length == 0 || Instalacao.ApontaInstalado(cmd) || File.Exists(cmd);
                    }
            }
            catch (Exception) { }
            return true;   // nao deu para conferir: fica como o Agendador disse
        }
        public static bool Set(bool on, out string err)
        {
            err = "";
            int c; string o;
            if (!on)
            {
                o = Proc.Run("schtasks.exe", "/delete /tn " + TaskName + " /f", 20000, out c);
                if (c != 0) err = o;
                return c == 0;
            }
            // v1.59: a tarefa roda a copia protegida (Arquivos de Programas), nao o .exe portable
            string exe = Instalacao.ParaTarefa();
            if (exe == null) { err = Instalacao.PrecisaInstalar; return false; }
            return Instalacao.Registrar(TaskName, Xml(exe), out err);   // v1.59: o XML fica na pasta segura (antes no %TEMP%)
        }
        // v1.66: conta da sessao aberta no Windows (quem esta na frente do PC), que pode ser diferente da conta que aprovou o UAC
        [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool WTSQuerySessionInformationW(IntPtr server, int session, int infoClass, out IntPtr buf, out int bytes);
        [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr p);
        static string Sessao(int infoClass)
        {
            IntPtr b; int n;
            if (!WTSQuerySessionInformationW(IntPtr.Zero, -1, infoClass, out b, out n) || b == IntPtr.Zero) return null;
            try { return Marshal.PtrToStringUni(b); } finally { WTSFreeMemory(b); }
        }
        // v1.66: se o programa roda como administrador com OUTRA conta (senha de outro administrador no UAC), a tarefa fica para essa conta
        // e nao abre na conta do dia a dia. Devolve { conta elevada, conta da sessao } quando sao diferentes; null se sao a mesma ou nao deu para ler
        public static string[] ContaDiferente()
        {
            try
            {
                string elev = WindowsIdentity.GetCurrent().Name ?? "";
                string u = Sessao(5), dom = Sessao(7);   // WTSUserName, WTSDomainName
                if (string.IsNullOrEmpty(u)) return null;
                string ses = string.IsNullOrEmpty(dom) ? u : dom + "\\" + u;
                string eu = elev.IndexOf('\\') >= 0 ? elev.Substring(elev.IndexOf('\\') + 1) : elev;
                if (string.Equals(elev, ses, StringComparison.OrdinalIgnoreCase) || (string.IsNullOrEmpty(dom) && string.Equals(eu, u, StringComparison.OrdinalIgnoreCase))) return null;
                return new string[] { elev, ses };
            }
            catch (Exception) { return null; }
        }
        // XML da tarefa "iniciar com o Windows" (v1.61: separado para a manutencao das tarefas tambem usar)
        public static string Xml(string exe)
        {
            string user = WindowsIdentity.GetCurrent().Name;
            Func<string, string> x = delegate(string s) { return System.Security.SecurityElement.Escape(s); };
            return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
                "<RegistrationInfo><Description>BunoTunner - starts with Windows</Description></RegistrationInfo>\r\n" +
                "<Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + x(user) + "</UserId><Delay>PT5S</Delay></LogonTrigger></Triggers>\r\n" +
                "<Principals><Principal id=\"Author\"><UserId>" + x(user) + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\r\n" +
                "<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>" +
                "<AllowHardTerminate>true</AllowHardTerminate><StartWhenAvailable>true</StartWhenAvailable><AllowStartOnDemand>true</AllowStartOnDemand><Enabled>true</Enabled><Hidden>false</Hidden>" +
                "<ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>7</Priority></Settings>\r\n" +
                "<Actions Context=\"Author\"><Exec><Command>" + x(exe) + "</Command><Arguments>--tray</Arguments><WorkingDirectory>" + x(Path.GetDirectoryName(exe)) + "</WorkingDirectory></Exec></Actions>\r\n</Task>";
        }
    }

    // ------------------------------------------------------------------
    //  Configuracoes salvas ao lado do .exe (BunoTunner.ini) - portable
    // ------------------------------------------------------------------
    static class Settings
    {
        static Dictionary<string, string> d;
        static string path = Path.Combine(Instalacao.Dados, "BunoTunner.ini");   // v1.59: na copia protegida, a pasta do .exe portable
        static void Load()
        {
            d = new Dictionary<string, string>();
            try
            {
                string old = Path.Combine(Instalacao.Dados, "BunosTunner.ini");
                if (!File.Exists(path) && File.Exists(old)) File.Copy(old, path);   // migra as configuracoes do nome antigo
                // arquivo sumiu, ficou vazio ou cortado (queda de energia no meio da gravacao): usa a copia de seguranca
                // v1.66: tambem quando o .ini nao tem nenhuma linha "chave=valor" (antes so com 0 bytes; um arquivo com so o BOM zerava tudo)
                if (Ler(path) == 0 && File.Exists(path + ".bak")) { d.Clear(); Ler(path + ".bak"); }
            }
            catch (Exception) { }
        }
        static int Ler(string src)
        {
            int n = 0;
            try
            {
                if (!File.Exists(src)) return 0;
                foreach (string line in File.ReadAllLines(src, Encoding.UTF8))
                {
                    int i = line.IndexOf('=');
                    if (i > 0) { d[line.Substring(0, i)] = Desesc(line.Substring(i + 1)); n++; }
                }
            }
            catch (Exception) { }
            return n;
        }
        // v1.66: valor com quebra de linha era cortado ao reler. So os valores com quebra de linha sao gravados escapados (\n, \r e \\),
        // com a marca abaixo no comeco: os outros continuam iguais no arquivo (um caminho como C:\Users\nome nao vira quebra de linha)
        const string EscMark = "~esc~";
        static string Esc(string v)
        {
            if (v.IndexOf('\n') < 0 && v.IndexOf('\r') < 0 && !v.StartsWith(EscMark, StringComparison.Ordinal)) return v;
            return EscMark + v.Replace("\\", "\\\\").Replace("\r", "\\r").Replace("\n", "\\n");
        }
        static string Desesc(string v)
        {
            if (!v.StartsWith(EscMark, StringComparison.Ordinal)) return v;
            StringBuilder sb = new StringBuilder(v.Length);
            for (int i = EscMark.Length; i < v.Length; i++)
            {
                char c = v[i];
                if (c == '\\' && i + 1 < v.Length) { char n = v[++i]; sb.Append(n == 'n' ? '\n' : n == 'r' ? '\r' : n); continue; }
                sb.Append(c);
            }
            return sb.ToString();
        }
        public static string Get(string k, string def)
        {
            lock (wlk)
            {
                if (d == null) Load();
                string v;
                return d.TryGetValue(k, out v) ? v : def;
            }
        }
        // v1.64: chaves salvas que comecam com o prefixo (para o relatorio conferir curvas e alertas)
        public static List<string[]> Keys(string prefix)
        {
            List<string[]> r = new List<string[]>();
            lock (wlk)
            {
                if (d == null) Load();
                foreach (KeyValuePair<string, string> kv in d) if (kv.Key.StartsWith(prefix, StringComparison.Ordinal)) r.Add(new string[] { kv.Key, kv.Value });
            }
            return r;
        }
        static readonly object wlk = new object();
        // v1.59: as mudancas sao juntadas e gravadas ~0,6 s depois da ultima (antes cada mudanca regravava o arquivo inteiro:
        // arrastar o controle das ventoinhas gravava dezenas de vezes). Ao fechar o programa, o que faltar e gravado na hora.
        static System.Threading.Timer saveTm;
        static bool dirty, hooked;
        public static void Set(string k, string v)
        {
            if (v == null) v = "";   // v1.66: null era guardado na memoria e voltava "" depois de reabrir
            lock (wlk)
            {
                if (d == null) Load();
                string old;
                if (d.TryGetValue(k, out old) && old == v) return;   // nada mudou
                d[k] = v; dirty = true;
                if (!hooked) { hooked = true; try { AppDomain.CurrentDomain.ProcessExit += delegate { Flush(); }; } catch (Exception) { } }
                try
                {
                    if (saveTm == null) saveTm = new System.Threading.Timer(delegate { Flush(); }, null, 600, System.Threading.Timeout.Infinite);
                    else saveTm.Change(600, System.Threading.Timeout.Infinite);
                }
                catch (Exception) { Flush(); }
            }
        }
        // v1.69: tira uma chave (as antigas, depois de migradas)
        public static void Remove(string k)
        {
            lock (wlk) { if (d == null) Load(); if (d.Remove(k)) dirty = true; }
        }
        // grava agora o que estiver pendente
        public static void Flush()
        {
            lock (wlk)
            {
                if (!dirty || d == null) return;
                dirty = false;
                try
                {
                    List<string> l = new List<string>();
                    foreach (KeyValuePair<string, string> p in d) l.Add(p.Key + "=" + Esc(p.Value));
                    // grava num arquivo temporario e so depois troca pelo verdadeiro (com .bak): uma queda de energia nao apaga as configuracoes
                    string tmp = path + ".tmp";
                    File.WriteAllLines(tmp, l.ToArray(), Encoding.UTF8);
                    if (File.Exists(path)) File.Replace(tmp, path, path + ".bak", true);
                    else File.Move(tmp, path);
                }
                catch (Exception)
                {
                    try { List<string> l2 = new List<string>(); foreach (KeyValuePair<string, string> p in d) l2.Add(p.Key + "=" + Esc(p.Value)); File.WriteAllLines(path, l2.ToArray(), Encoding.UTF8); } catch (Exception)
                    {
                        // v1.71: as duas gravacoes falharam (antivirus, disco cheio): a mudanca continua pendente e tenta de novo daqui a 5 s
                        dirty = true;
                        try { if (saveTm != null) saveTm.Change(5000, System.Threading.Timeout.Infinite); } catch (Exception) { }
                    }
                }
            }
        }
    }
}
