// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Atalhos de overclock (perfis) e icone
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
    //  Iniciar com o Windows: tarefa agendada no logon com privilegios maximos (o programa exige administrador,
    //  entao a chave Run nao serve: o Windows bloquearia a abertura sem pedir permissao)
    // ------------------------------------------------------------------
    // ------------------------------------------------------------------
    //  Atalho de OC ("Criar atalho"): um icone na area de trabalho que aplica o overclock salvo com 1 clique.
    //  O atalho chama uma tarefa agendada com privilegio maximo (sem a pergunta do UAC); a tarefa roda
    //  "BunoTunner.exe --oc ..." que aplica o OC e fecha. Se o BunoTunner ja estiver aberto, quem aplica e ele.
    // ------------------------------------------------------------------
    // v1.76: "Create shortcut" com mais de uma placa: marca quais entram; cada uma com os seus valores
    class OcCardsForm : XpForm
    {
        XpText tx = new XpText(); XpOption[] ck; XpButton ok; List<OcShortcut.Card> cs; string sug = "", Result; Label lbAv;
        public static string Nome(OcShortcut.Card c) { return "OC " + c.Curto + (c.Core.HasValue ? " " + (c.Core.Value >= 0 ? "+" : "") + c.Core.Value : "") + (c.Mem.HasValue ? " " + (c.Mem.Value >= 0 ? "+" : "") + c.Mem.Value : ""); }
        OcCardsForm(List<OcShortcut.Card> l, List<bool> marcar)
        {
            cs = l; int vis = Math.Min(6, cs.Count), lh = vis * 42; bool rola = cs.Count > vis;
            Text = "Create OC shortcut"; Size = new Size(480, 34 + 156 + lh); StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; KeyPreview = true;
            Panel p = new Panel(); p.Dock = DockStyle.Fill; Controls.Add(p);
            UI.Lbl(p, "One click applies to each card its own values. Cards in this shortcut:", 14, 10);
            Panel q = new Panel(); q.SetBounds(14, 32, 452, lh); q.AutoScroll = rola; p.Controls.Add(q);
            ck = new XpOption[cs.Count];
            for (int i = 0; i < cs.Count; i++)
            {
                int iguais = 0; foreach (OcShortcut.Card c in cs) if (c.Gpu == cs[i].Gpu) iguais++;   // duas do mesmo modelo: o fim do Id diz qual e
                string id = cs[i].Id; string dif = iguais > 1 && id.Length > 0 ? "  (" + (id.StartsWith("GPU-") ? "ID ..." + id.Substring(Math.Max(0, id.Length - 6)) : id.Replace("PCI-", "PCI bus ")) + ")" : "";
                ck[i] = UI.Opt(q, cs[i].Gpu + dif, 0, i * 42, 430, false); ck[i].Checked = marcar[i];
                Label s = UI.Lbl(q, cs[i].Summary() + (marcar[i] ? "" : "  (original values)"), 20, i * 42 + 19, null, Xp.Dim); s.AutoSize = false; s.AutoEllipsis = true; s.SetBounds(20, i * 42 + 19, 410, 16);
                ck[i].CheckedChanged += delegate { Muda(); };
            }
            int y = 32 + lh + 6;
            UI.Lbl(p, "The selected card uses the values on the screen; the others, what is applied now.", 14, y, null, Xp.Dim);
            UI.Lbl(p, "Shortcut name (shown under the desktop icon):", 14, y + 24);
            tx.SetBounds(14, y + 44, 452, tx.Height); p.Controls.Add(tx);
            lbAv = UI.Lbl(p, "", 14, y + 80, null, Xp.Bad);
            ok = UI.Btn(p, "OK", 300, y + 76, 80, delegate { Fim(); }); UI.Btn(p, "Cancel", 386, y + 76, 80, delegate { Close(); });
            tx.Box.KeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Fim(); }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; Close(); }
            };
            KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };
            Muda();
            Shown += delegate { tx.Box.Focus(); tx.Box.SelectAll(); };
        }
        // o nome sugerido acompanha as marcas ate a pessoa escrever o dela
        void Muda()
        {
            int n = 0, u = -1; for (int i = 0; i < ck.Length; i++) if (ck[i].Checked) { n++; u = i; }
            string s = n == 1 ? Nome(cs[u]) : n == 0 ? sug : "OC " + n + " cards";
            if (tx.Text == sug) tx.Text = s; sug = s; ok.Enabled = n > 0; lbAv.Text = n == 0 ? "Check at least one card." : "";
        }
        void Fim() { if (!ok.Enabled || tx.Text.Trim().Length == 0) return; Result = tx.Text.Trim(); DialogResult = DialogResult.OK; Close(); }
        public static string Ask(IWin32Window owner, List<OcShortcut.Card> l, List<bool> marcar, List<OcShortcut.Card> saida)
        {
            using (OcCardsForm f = new OcCardsForm(l, marcar))
            {
                if (f.ShowDialog(owner) != DialogResult.OK) return null;
                for (int i = 0; i < l.Count; i++) if (f.ck[i].Checked) saida.Add(l[i]);
                return f.Result;
            }
        }
    }

    static class OcShortcut
    {
        static byte[] IcoBytes() { return Res.Bytes("OcShortcut.ico"); }   // src/Recursos/OcShortcut.ico (embutido no .exe)

        // v1.76: os valores de UMA placa. Id = UUID (NVIDIA) ou barramento PCI (AMD): separa duas placas do mesmo modelo
        public class Card
        {
            public string Gpu = "", Id = "";
            public int? Core, Mem, Pow, Temp;
            public string PowUnit = "W";   // v1.71: na AMD o limite e em % (dizia "TDP 10 W")
            public string Args()
            {
                StringBuilder sb = new StringBuilder(" --oc-gpu \"" + Gpu.Replace("\"", "") + "\"");
                if (Id.Length > 0) sb.Append(" --oc-id \"" + Id.Replace("\"", "") + "\"");
                if (Core.HasValue) sb.Append(" --oc-core " + Core.Value);
                if (Mem.HasValue) sb.Append(" --oc-mem " + Mem.Value);
                if (Pow.HasValue) sb.Append(" --oc-pow " + Pow.Value);
                if (Temp.HasValue) sb.Append(" --oc-temp " + Temp.Value);
                return sb.ToString();
            }
            public string Summary()
            {
                List<string> l = new List<string>();
                if (Core.HasValue) l.Add("Core " + (Core.Value >= 0 ? "+" : "") + Core.Value + " MHz");
                if (Mem.HasValue) l.Add("Mem " + (Mem.Value >= 0 ? "+" : "") + Mem.Value + " MHz");
                if (Pow.HasValue) l.Add("TDP " + (PowUnit == "%" && Pow.Value >= 0 ? "+" : "") + Pow.Value + " " + PowUnit);
                if (Temp.HasValue) l.Add("Temp " + Temp.Value + " \u00B0C");
                return string.Join(", ", l.ToArray());
            }
            public string Curto { get { return Brands.Short(Gpu, Brands.Gpu(Gpu, "")); } }
        }
        // v1.76: um atalho guarda os valores de quantas placas a pessoa quiser. Cada "--oc-gpu" comeca uma placa; os atalhos antigos (uma so) sao lidos igual
        public class Profile
        {
            public string Name = ""; public List<Card> Cards = new List<Card>();
            public string Args() { StringBuilder sb = new StringBuilder("--oc \"" + Name + "\""); foreach (Card c in Cards) sb.Append(c.Args()); return sb.ToString(); }
            public static Profile Parse(string[] a)
            {
                Profile p = new Profile(); Card c = null;
                for (int i = 0; i + 1 < a.Length; i++)
                {
                    if (a[i] == "--oc") { p.Name = a[++i]; continue; }
                    if (!a[i].StartsWith("--oc-")) continue;
                    if (a[i] == "--oc-gpu" || c == null) { c = new Card(); p.Cards.Add(c); }
                    int v; bool n = int.TryParse(a[i + 1], out v);
                    switch (a[i])
                    {
                        case "--oc-gpu": c.Gpu = a[i + 1]; break;
                        case "--oc-id": c.Id = a[i + 1]; break;
                        case "--oc-core": if (n) c.Core = v; break;
                        case "--oc-mem": if (n) c.Mem = v; break;
                        case "--oc-pow": if (n) c.Pow = v; break;
                        case "--oc-temp": if (n) c.Temp = v; break;
                    }
                    i++;
                }
                return p;
            }
            public string Summary()
            {
                if (Cards.Count == 1) return Cards[0].Summary();
                List<string> l = new List<string>(); foreach (Card c in Cards) l.Add(c.Curto + ": " + c.Summary());
                return string.Join("; ", l.ToArray());
            }
        }

        public static bool IsOcArgs(string[] a) { foreach (string x in a) if (x == "--oc") return true; return false; }

        static string Folder { get { string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BunoTunner"); Directory.CreateDirectory(d); return d; } }
        // v1.64: onde o icone fica, sem criar nada (para o relatorio)
        public static string IconFile { get { return Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BunoTunner"), "oc_shortcut.ico"); } }
        public static string IconPath()
        {
            string f = Path.Combine(Folder, "oc_shortcut.ico");
            try { byte[] b = IcoBytes(); if (b != null && (!File.Exists(f) || new FileInfo(f).Length != b.Length)) File.WriteAllBytes(f, b); } catch (Exception) { }
            return f;
        }
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        // v1.59: o .ico so tem imagens PNG; se o Icon do .NET recusar, monta o icone a partir da imagem mais proxima do tamanho
        public static Icon Ico(int size)
        {
            byte[] b = IcoBytes(); if (b == null) return null;
            try { using (MemoryStream ms = new MemoryStream(b)) return new Icon(ms, size, size); } catch (Exception) { }
            try
            {
                int n = BitConverter.ToUInt16(b, 4), best = -1, bd = int.MaxValue;
                for (int i = 0; i < n && 6 + 16 * i + 16 <= b.Length; i++)
                {
                    int w = b[6 + 16 * i]; if (w == 0) w = 256;
                    int d = Math.Abs(w - size) + (w < size ? 1000 : 0);   // prefere reduzir uma imagem maior
                    if (d < bd) { bd = d; best = i; }
                }
                if (best < 0) return null;
                int len = BitConverter.ToInt32(b, 6 + 16 * best + 8), off = BitConverter.ToInt32(b, 6 + 16 * best + 12);
                if (off < 0 || len <= 0 || off + len > b.Length) return null;
                using (MemoryStream ps = new MemoryStream(b, off, len))
                using (Image im = Image.FromStream(ps))
                using (Bitmap bm = new Bitmap(im, size, size))
                {
                    IntPtr h = bm.GetHicon();
                    try { using (Icon t = Icon.FromHandle(h)) return (Icon)t.Clone(); }
                    finally { try { DestroyIcon(h); } catch (Exception) { } }
                }
            }
            catch (Exception) { return null; }
        }

        static string Safe(string n)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char ch in n ?? "") if (char.IsLetterOrDigit(ch) || ch == ' ' || ch == '-' || ch == '_' || ch == '+' || ch == '.' || ch == '(' || ch == ')') sb.Append(ch);
            string r = Regex.Replace(sb.ToString(), @"\s{2,}", " ").Trim();
            if (r.Length > 60) r = r.Substring(0, 60).Trim();
            return r.Length == 0 ? "OC" : r;
        }

        // ---------- criar ----------
        public static string Create(Profile p, out bool ok)
        {
            ok = false;
            p.Name = Safe(p.Name);
            // v1.59: a tarefa (que roda como administrador sem perguntar) usa a copia protegida em Arquivos de Programas
            string exe = Instalacao.ParaTarefa(), task = @"BunoTunner\OC - " + p.Name, err;
            if (exe == null) return Instalacao.PrecisaInstalar;
            bool viaTask = CreateTask(task, exe, p.Args(), out err);
            string desk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string lnk = Path.Combine(desk, p.Name + ".lnk");
            // v1.75: ja existe um atalho de outro programa com esse nome (ex.: o do jogo): nao troca
            try { if (File.Exists(lnk)) { string alvo = LnkTarget(lnk) ?? ""; if (!alvo.EndsWith("schtasks.exe", StringComparison.OrdinalIgnoreCase) && !alvo.EndsWith("BunoTunner.exe", StringComparison.OrdinalIgnoreCase)) lnk = Path.Combine(desk, p.Name + " (OC).lnk"); } } catch (Exception) { }
            string sch = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.Is64BitProcess || !Environment.Is64BitOperatingSystem ? "System32" : "Sysnative", "schtasks.exe");
            try
            {
                if (viaTask) MakeLnk(lnk, sch, "/run /tn \"" + task + "\"", Path.GetDirectoryName(exe), IconPath(), "BunoTunner: apply the OC " + p.Name + " (" + p.Summary() + ")", "BunoTunner.OC." + Regex.Replace(p.Name, @"[^A-Za-z0-9]", ""), true);
                else MakeLnk(lnk, exe, p.Args(), Path.GetDirectoryName(exe), IconPath(), "BunoTunner: apply the OC " + p.Name + " (" + p.Summary() + ")", "BunoTunner.OC." + Regex.Replace(p.Name, @"[^A-Za-z0-9]", ""), false);
            }
            catch (Exception ex) { return "Could not create the shortcut: " + ex.Message; }
            ok = true;
            return "Shortcut created on the desktop: \"" + p.Name + "\" (" + p.Summary() + "). " +
                   (viaTask ? "One click applies the OC without asking for permission. Right-click the shortcut: Pin to taskbar / Pin to Start."
                            : "Could not create the scheduled task, so Windows will ask for permission (UAC) on each use. (" + err + ")");
        }

        static bool CreateTask(string task, string exe, string args, out string err)
        {
            err = "";
            try
            {
                string user = WindowsIdentity.GetCurrent().Name;
                Func<string, string> x = delegate(string s) { return System.Security.SecurityElement.Escape(s); };
                string xml = "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
                    "<RegistrationInfo><Description>BunoTunner - overclock shortcut (applies and closes)</Description></RegistrationInfo>\r\n" +
                    "<Principals><Principal id=\"Author\"><UserId>" + x(user) + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\r\n" +
                    "<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>" +
                    "<AllowHardTerminate>true</AllowHardTerminate><AllowStartOnDemand>true</AllowStartOnDemand><Enabled>true</Enabled><Hidden>false</Hidden>" +
                    "<ExecutionTimeLimit>PT5M</ExecutionTimeLimit><Priority>4</Priority></Settings>\r\n" +
                    "<Actions Context=\"Author\"><Exec><Command>" + x(exe) + "</Command><Arguments>" + x(args) + "</Arguments><WorkingDirectory>" + x(Path.GetDirectoryName(exe)) + "</WorkingDirectory></Exec></Actions>\r\n</Task>";
                return Instalacao.Registrar(task, xml, out err);   // v1.59: o XML fica na pasta segura (antes no %TEMP%)
            }
            catch (Exception ex) { err = ex.Message; return false; }
        }

        // ---------- .lnk com IShellLink + AppUserModelID proprio (cada atalho pode ser fixado separado na barra de tarefas) ----------
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class CShellLink { }
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder f, int cch, IntPtr fd, int fl);
            void GetIDList(out IntPtr ppidl); void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder n, int cch);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string n);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder d, int cch);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string d);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder a, int cch);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string a);
            void GetHotkey(out short k); void SetHotkey(short k);
            void GetShowCmd(out int c); void SetShowCmd(int c);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder p, int cch, out int i);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string p, int i);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string p, int r);
            void Resolve(IntPtr hwnd, int fl);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string f);
        }
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("0000010b-0000-0000-C000-000000000046")]
        interface IPersistFile
        {
            void GetClassID(out Guid c); [PreserveSig] int IsDirty();
            void Load([MarshalAs(UnmanagedType.LPWStr)] string f, int m);
            void Save([MarshalAs(UnmanagedType.LPWStr)] string f, [MarshalAs(UnmanagedType.Bool)] bool remember);
            void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string f);
            void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string f);
        }
        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct PROPERTYKEY { public Guid fmtid; public uint pid; }
        [StructLayout(LayoutKind.Sequential)] struct PROPVARIANT { public ushort vt; public ushort r1, r2, r3; public IntPtr p; public IntPtr p2; }
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
        interface IPropertyStore
        {
            void GetCount(out uint c); void GetAt(uint i, out PROPERTYKEY k);
            void GetValue(ref PROPERTYKEY k, out PROPVARIANT v);
            void SetValue(ref PROPERTYKEY k, ref PROPVARIANT v);
            void Commit();
        }

        // v1.70: para onde um atalho aponta (para nao apagar nem trocar um atalho que nao e nosso)
        public static string LnkTarget(string lnk)
        {
            IShellLinkW sl = (IShellLinkW)new CShellLink();
            try { ((IPersistFile)sl).Load(lnk, 0); StringBuilder sb = new StringBuilder(1024); sl.GetPath(sb, sb.Capacity, IntPtr.Zero, 0); return Environment.ExpandEnvironmentVariables(sb.ToString()); }
            finally { Marshal.ReleaseComObject(sl); }
        }
        // appId null = sem AppUserModelID (atalho de outro programa)
        public static void MakeLnk(string lnk, string target, string args, string dir, string icon, string desc, string appId, bool minimized)
        {
            IShellLinkW sl = (IShellLinkW)new CShellLink();
            try
            {
                sl.SetPath(target); sl.SetArguments(args); sl.SetWorkingDirectory(dir);
                sl.SetIconLocation(icon, 0); sl.SetDescription(desc.Length > 250 ? desc.Substring(0, 250) : desc);
                sl.SetShowCmd(minimized ? 7 : 1);   // 7 = minimizado: a janelinha do schtasks nao aparece na frente
                if (appId != null) try
                {
                    IPropertyStore ps = (IPropertyStore)sl;
                    PROPERTYKEY k = new PROPERTYKEY(); k.fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"); k.pid = 5;   // System.AppUserModel.ID
                    PROPVARIANT v = new PROPVARIANT(); v.vt = 31; v.p = Marshal.StringToCoTaskMemUni(appId);                  // VT_LPWSTR
                    try { ps.SetValue(ref k, ref v); ps.Commit(); } finally { Marshal.FreeCoTaskMem(v.p); }
                }
                catch (Exception) { }
                ((IPersistFile)sl).Save(lnk, true);
            }
            finally { Marshal.ReleaseComObject(sl); }
        }

        // ---------- aplicar (chamado pelo atalho) ----------
        static string ReqFile { get { return Path.Combine(Folder, "oc_request.txt"); } }
        public const string ApplyEvent = "Local\\BunoTunner_ApplyOc";

        // devolve true se o BunoTunner principal ja esta aberto e recebeu o pedido
        public static bool SendToRunning(string[] args)
        {
            try
            {
                System.Threading.Mutex m;
                if (!System.Threading.Mutex.TryOpenExisting("Local\\BunoTunner_SingleInstance", out m)) return false;
                m.Dispose();
                System.Threading.EventWaitHandle ev;
                if (!System.Threading.EventWaitHandle.TryOpenExisting(ApplyEvent, out ev)) return false;
                List<string> l = new List<string>(); for (int i = 1; i < args.Length; i++) l.Add(args[i]);
                File.WriteAllLines(ReqFile, l.ToArray(), Encoding.UTF8);
                ev.Set(); ev.Dispose();
                return true;
            }
            catch (Exception) { return false; }
        }
        public static Profile TakeRequest()
        {
            try { string[] l = File.ReadAllLines(ReqFile, Encoding.UTF8); File.Delete(ReqFile); List<string> a = new List<string>(); a.Add(""); a.AddRange(l); return Profile.Parse(a.ToArray()); }
            catch (Exception) { return null; }
        }

        // aplica o perfil numa GPU (mesma logica do botao Aplicar da pagina de OC)
        public static string ApplyTo(Gpu g, Card p, out bool bad)
        {
            bad = false;
            GpuOc oc = g == null ? null : g.Oc;
            if (oc == null) { bad = true; return "Overclock unavailable for this GPU." + (g != null ? " " + g.OcWhy : ""); }
            try { oc.Refresh(); } catch (Exception) { }
            List<string> lines = new List<string>(); bool b = false;
            Action<string, string> add = delegate(string k, string r) { lines.Add(k + ": " + r); if (!GpuOc.IsOk(r) && !r.StartsWith(GpuOc.NotSup)) b = true; };
            if (p.Core.HasValue && oc.Core.Ok) add("Core", oc.SetCore(p.Core.Value));
            if (p.Mem.HasValue && oc.Mem.Ok) add("Mem", oc.SetMem(p.Mem.Value));
            if (p.Pow.HasValue && oc.Power.Ok) { string r = oc.SetPower(p.Pow.Value); if (GpuOc.IsOk(r)) oc.Power.Cur = p.Pow.Value; add("TDP", r); }
            if (p.Temp.HasValue && oc.Temp.Ok) { string r = oc.SetTemp(p.Temp.Value); if (GpuOc.IsOk(r)) oc.Temp.Cur = p.Temp.Value; add("Temp", r); }
            // v1.75: valor salvo que o driver nao aceita agora (ex.: ajuste manual desligado no Adrenalin) era pulado sem avisar, e o titulo dizia "OC applied"
            Action<string, bool> falta = delegate(string k, bool f) { if (f) { lines.Add(k + ": not available on this card right now"); b = true; } };
            falta("Core", p.Core.HasValue && !oc.Core.Ok); falta("Mem", p.Mem.HasValue && !oc.Mem.Ok); falta("TDP", p.Pow.HasValue && !oc.Power.Ok); falta("Temp", p.Temp.HasValue && !oc.Temp.Ok);
            if (lines.Count == 0) { lines.Add("No adjustments available on this card."); b = true; }
            bad = b;
            return string.Join("\n", lines.ToArray());
        }
        public static string NotFound(string name) { return string.IsNullOrEmpty(name) ? "No graphics card with overclock available was found." : "The card of this shortcut (" + name + ") was not found, so nothing was applied. Create the shortcut again for the current card."; }
        // v1.76: qual placa do PC recebe cada linha do atalho (null = nao achada). Nunca pela posicao: primeiro a propria placa (Id), depois o nome.
        // Uma placa nao e usada duas vezes. NVIDIA com outro UUID = outra placa do mesmo modelo: nao recebe o overclock desta
        public static Gpu[] Escolhe(List<Gpu> gs, List<Card> cs)
        {
            Gpu[] r = new Gpu[cs.Count]; List<Gpu> livre = new List<Gpu>(); foreach (Gpu g in gs) if (g.Oc != null) livre.Add(g);
            for (int passo = 0; passo < 4; passo++)
                for (int i = 0; i < cs.Count; i++)
                {
                    if (r[i] != null) continue;
                    Card c = cs[i]; Gpu achou = null;
                    foreach (Gpu g in livre)
                    {
                        string id = g.OcId ?? ""; bool outra = c.Id.StartsWith("GPU-") && id.StartsWith("GPU-") && c.Id != id;
                        if (passo == 0 ? c.Id.Length > 0 && c.Id == id && MesmoNome(g.Name, c.Gpu)
                            : passo == 1 ? !outra && c.Gpu.Length > 0 && string.Equals(g.Name, c.Gpu, StringComparison.OrdinalIgnoreCase)
                            : passo == 2 ? !outra && c.Gpu.Length > 0 && Bench.GpuNameMatch(g.Name, c.Gpu)   // o mesmo modelo escrito de outro jeito
                            : c.Gpu.Length == 0 && !g.Integrated) { achou = g; break; }                      // so um atalho sem placa anotada usa a primeira
                    }
                    if (achou == null && passo == 3 && c.Gpu.Length == 0 && livre.Count > 0) achou = livre[0];
                    if (achou != null) { r[i] = achou; livre.Remove(achou); }
                }
            return r;
        }
        static bool MesmoNome(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase) || Bench.GpuNameMatch(a, b); }

        // aplica o atalho inteiro. feito = pelo menos um ajuste entrou; usadas = placas que receberam algo
        public static string ApplyAll(List<Gpu> gs, Profile p, out bool bad, out bool feito, List<Gpu> usadas)
        {
            bad = false; feito = false; List<string> l = new List<string>();
            if (p.Cards.Count == 0) p.Cards.Add(new Card());
            Gpu[] alvo = Escolhe(gs, p.Cards);
            for (int i = 0; i < alvo.Length; i++)
            {
                Card c = p.Cards[i]; bool b = true; string r;
                if (alvo[i] == null) r = p.Cards.Count == 1 ? NotFound(c.Gpu) : "card not found, nothing applied";
                else
                {
                    try { r = ApplyTo(alvo[i], c, out b); } catch (Exception ex) { b = true; r = ex.Message; }   // o erro de uma nao impede as outras
                    if (!b || r.IndexOf(": OK", StringComparison.Ordinal) >= 0) feito = true;
                    if (usadas != null) usadas.Add(alvo[i]);
                }
                bad |= b;
                l.Add(p.Cards.Count == 1 ? r : c.Curto + ": " + (b ? r.Replace("\n", "; ") : "OK"));
            }
            return string.Join("\n", l.ToArray());
        }

        // sem o BunoTunner aberto: liga so o necessario para o OC (NVML / ADL / IGCL), aplica, mostra um aviso e fecha
        public static int RunHeadless(string[] args)
        {
            Profile p = Profile.Parse(args);
            string msg; bool bad = true, feito = false;
            try
            {
                List<Gpu> gs = new List<Gpu>();
                Nvml.Init();
                foreach (IntPtr h in Nvml.Devices())
                {
                    Gpu g = new Gpu(); g.Nv = true; g.H = h; g.NvIndex = gs.Count; g.Vendor = "NVIDIA"; g.Name = Nvml.Name(h) ?? "NVIDIA GPU"; gs.Add(g);
                }
                try
                {
                    using (ManagementObjectSearcher vs = new ManagementObjectSearcher("SELECT Name, PNPDeviceID FROM Win32_VideoController"))
                    using (ManagementObjectCollection vc = vs.Get())
                        foreach (ManagementObject mo in vc)
                            using (mo)
                            {
                                string n = Convert.ToString(mo["Name"]) ?? "", br = Brands.Gpu(n, Convert.ToString(mo["PNPDeviceID"]));
                                if (br == "AMD" || br == "Intel") { Gpu g = new Gpu(); g.Name = n; g.Vendor = br; gs.Add(g); }
                            }
                }
                catch (Exception) { }
                Gpu.AttachAll(gs);
                List<Gpu> us = new List<Gpu>(); msg = ApplyAll(gs, p, out bad, out feito, us);
                if (p.Cards.Count == 1 && us.Count == 1) msg = us[0].Name + "\n" + msg;
            }
            catch (Exception ex) { msg = ex.Message; }
            try { Nvml.Shutdown(); } catch (Exception) { }
            Notify((!feito ? "OC NOT applied" : bad ? "OC applied with warnings" : "OC applied") + ": " + p.Name, msg, bad);
            return bad ? 1 : 0;
        }

        static void Notify(string title, string text, bool bad)
        {
            try
            {
                using (NotifyIcon ni = new NotifyIcon())
                {
                    Icon ic = Ico(32); ni.Icon = ic ?? SystemIcons.Information; ni.Text = "BunoTunner"; ni.Visible = true;
                    ni.ShowBalloonTip(5000, title, text.Length > 240 ? text.Substring(0, 240) : text, bad ? ToolTipIcon.Warning : ToolTipIcon.Info);
                    Timer tm = new Timer(); tm.Interval = 5500; tm.Tick += delegate { tm.Stop(); Application.ExitThread(); };
                    tm.Start(); Application.Run();
                    ni.Visible = false;
                    if (ic != null) ic.Dispose();
                }
            }
            catch (Exception) { }
        }
    }
}
