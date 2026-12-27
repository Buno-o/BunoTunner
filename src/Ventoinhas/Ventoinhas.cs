// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Ventoinhas: canais, curvas e pagina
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
    //  Ventoinhas de todo o PC (GPU + CPU_FAN + bombas + gabinete + coolers)
    // ------------------------------------------------------------------
    class FanCh
    {
        public string Name, Origin, Key, Custom = "";
        public Gpu Gpu; public Sn Rpm; public LHM.ISensor Ctl;
        public int Mode, Manual = 50, CMinT = 40, CMinP = 30, CMaxT = 80, CMaxP = 100, Last = -1, RpmMax;   // Mode: 0 automatico, 1 fixo, 2 curva
        public bool Boost, BoostOk, Wake;        // BoostOk: o 100% da seguranca foi aceito; Wake: o PC acabou de acordar (ver Set)
        public string Fail = ""; public DateTime Retry = DateTime.MinValue;   // ultima recusa mostrada e quando tentar de novo
        public bool Tocada; public int SemT;     // v1.75: o programa ja mandou velocidade nesta sessao; segundos seguidos sem temperatura
        public FanCurve Curve; public double CurOut = -1; public float TRef = float.NaN;
        public bool Controllable { get { return (Gpu != null && Gpu.CanFan) || Ctl != null; } }
        public string Display { get { return Custom.Length > 0 ? Custom : Name; } }

        // Tipo da ventoinha deduzido pelo nome (voce pode renomear: inclua CPU, Bomba ou Gabinete)
        public string RoleName
        {
            get
            {
                if (Gpu != null) return "GPU";
                string n = (Custom + " " + Name).ToLower();
                if (n.Contains("pump") || n.Contains("aio") || n.Contains("water") || n.Contains("liquid") || n.Contains("bomba")) return "Pump/AIO";
                if (n.Contains("cpu") || n.Contains("proc")) return "CPU";
                if (n.Contains("chassis") || n.Contains("system") || n.Contains("sys") || n.Contains("case") || n.Contains("front") || n.Contains("rear") ||
                    n.Contains("top") || n.Contains("cha") || n.Contains("gabinete") || n.Contains("frontal") || n.Contains("traseira")) return "Case";
                return "Other";
            }
        }
        // minimo de seguranca: bomba de AIO nunca abaixo de 60%
        public int MinPct { get { string r = RoleName; return r == "GPU" ? 0 : (r == "Pump/AIO" ? 60 : 20); } }

        public int? Pct()
        {
            if (Gpu != null) return Gpu.FanPct();
            if (Ctl != null) { float? v = Ctl.Value; return v.HasValue ? (int?)Math.Round(v.Value) : null; }
            return null;
        }
        public int? RpmNow()
        {
            if (Gpu != null) return Gpu.FanRpm();
            return (Rpm != null && Rpm.Last.HasValue) ? (int?)Math.Round(Rpm.Last.Value) : null;
        }
        public bool Set(int pct, out string msg)
        {
            pct = Math.Max(MinPct, Math.Min(100, pct));
            if (Gpu != null)
            {
                if (Wake) { Wake = false; string x; Gpu.SetFanAuto(out x); }
                FanHub.Marca(this);
                return Gpu.SetFan(pct, out msg);
            }
            if (Ctl != null && Ctl.Control != null)
            {
                using (Smbus b = Smbus.Isa(250))   // v1.75: chip ocupado = recusado (e tentado de novo), em vez de "OK" sem ter ido
                {
                    if (b == null) { msg = "the motherboard chip is busy"; return false; }
                    try
                    {
                        FanHub.Marca(this);
                        // v1.71: a biblioteca ignora um valor igual ao ultimo que ela mandou; depois de suspender/acordar a placa-mae ja voltou
                        // ao automatico, entao solta o controle antes para o comando ir de verdade
                        if (Wake) { Solta(); Wake = false; }
                        Ctl.Control.SetSoftware(pct); msg = "OK: " + pct + "%"; return true;
                    }
                    catch (Exception ex) { msg = ex.Message; return false; }
                }
            }
            msg = "This fan is read-only."; return false;
        }
        public bool Auto(out string msg)
        {
            if (Gpu != null) return Gpu.SetFanAuto(out msg);
            if (Ctl != null && Ctl.Control != null)
            {
                using (Smbus b = Smbus.Isa(400))
                {
                    if (b == null) { msg = "the motherboard chip is busy"; return false; }
                    try { Solta(); msg = "OK: automatic"; return true; }
                    catch (Exception ex) { msg = ex.Message; return false; }
                }
            }
            msg = "This fan is read-only."; return false;
        }
        void Solta() { MsiAuto(Ctl); Ctl.Control.SetDefault(); }

        // v1.75: chips NCT6683D / 6686D / 6687D (MSI): a biblioteca 0.9.6 devolve o automatico com "modo & ~modoInicial"; se a ventoinha ja estava
        // no automatico o modo inicial e 0, o bit do manual nunca sai e ela ficava parada na velocidade do comeco (ate reiniciar o PC). A versao nova
        // da biblioteca limpa o bit direto; aqui o modo inicial vira o proprio bit da ventoinha, e a conta da biblioteca passa a limpar ele
        static bool Msi6687(int chip) { return chip == 0xC732 || chip == 0xD440 || chip == 0xD592; }   // o 6687D-R usa outro caminho: fica como esta
        static object Campo(object o, string n)
        {
            for (Type t = o == null ? null : o.GetType(); t != null; t = t.BaseType) { FieldInfo f = t.GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public); if (f != null) return f.GetValue(o); }
            return null;
        }
        public static bool MsiAuto(LHM.ISensor ctl)
        {
            try
            {
                object io = Campo(ctl.Hardware, "_superIO"); if (io == null) return false;
                PropertyInfo cp = io.GetType().GetProperty("Chip"); byte[] ini = Campo(io, "_initialFanControlMode") as byte[]; int i = ctl.Index;
                if (cp == null || ini == null || i < 0 || i > 7 || i >= ini.Length || !Msi6687(Convert.ToInt32(cp.GetValue(io, null)))) return false;
                ini[i] = (byte)(1 << i); return true;
            }
            catch (Exception) { return false; }
        }
    }

    static class FanHub
    {
        public static List<FanCh> All = new List<FanCh>();
        // v1.75: marca no .ini que ha ventoinha na mao do programa. Se ele for morto (queda, Gerenciador de Tarefas), a proxima abertura devolve
        // as ventoinhas ao automatico: a placa de video continuava na velocidade fixa e a tela dizia "Automatic"
        public static void Marca(FanCh c)
        {
            c.Tocada = true;
            if (Settings.Get("fan.dirty", "0") != "1") { Settings.Set("fan.dirty", "1"); Settings.Flush(); }
        }
        // erro fatal em qualquer thread: antes de o Windows fechar o programa, devolve tudo ao automatico
        public static void Emergencia()
        {
            foreach (FanCh c in All.ToArray()) if (c.Tocada) { string m; try { c.Auto(out m); } catch (Exception) { } }
        }
        static bool built;
        // v1.71: sensores de RPM que so aparecem depois da primeira leitura: entram na linha do controle deles, ou como linha nova.
        // Devolve true se a lista mudou
        public static bool Late()
        {
            if (!built) return false;
            HashSet<Sn> seen = new HashSet<Sn>(); HashSet<LHM.ISensor> ctl = new HashSet<LHM.ISensor>();
            foreach (FanCh c in All) { if (c.Rpm != null) seen.Add(c.Rpm); if (c.Ctl != null) ctl.Add(c.Ctl); }
            bool ch = false;
            foreach (Sn s in SensorHub.PcSensors)
            {
                if (s.Type == "Control" && s.Ls != null && s.Ls.Control != null && !ctl.Contains(s.Ls))
                {
                    FanCh c = new FanCh(); c.Ctl = s.Ls; c.Name = s.Name; c.Origin = s.Group; c.Key = s.Key; c.Custom = Settings.Get("fan.name." + c.Key, "");
                    All.Add(c); ctl.Add(s.Ls); ch = true;
                }
            }
            foreach (Sn f in SensorHub.PcSensors)
            {
                if (f.Type != "Fan" || seen.Contains(f)) continue;
                string d = Digits(f.Name); FanCh to = null;
                foreach (FanCh c in All) if (c.Ctl != null && c.Rpm == null && c.Origin == f.Group && (c.Name == f.Name || (d.Length > 0 && Digits(c.Name) == d))) { to = c; break; }
                if (to == null) { to = new FanCh(); to.Name = f.Name; to.Origin = f.Group; to.Key = f.Key; to.Custom = Settings.Get("fan.name." + to.Key, ""); All.Add(to); }
                to.Rpm = f; ch = true;
            }
            return ch;
        }
        static string Digits(string t)
        {
            int e = t.Length - 1;
            while (e >= 0 && !char.IsDigit(t[e])) e--;
            if (e < 0) return "";
            int b = e;
            while (b > 0 && char.IsDigit(t[b - 1])) b--;
            return t.Substring(b, e - b + 1);
        }
        public static void Build()
        {
            if (built) return;
            built = true;
            foreach (Gpu g in SensorHub.Gpus)
            {
                FanCh c = new FanCh(); c.Gpu = g; c.Name = "GPU fans"; c.Origin = g.Name; c.Key = "gpu:" + g.Name;
                All.Add(c);
            }
            List<Sn> used = new List<Sn>();
            foreach (Sn s in SensorHub.PcSensors)
            {
                if (s.Type != "Control" || s.Ls == null || s.Ls.Control == null) continue;
                FanCh c = new FanCh(); c.Ctl = s.Ls; c.Name = s.Name; c.Origin = s.Group; c.Key = s.Key;
                string d = Digits(s.Name);
                foreach (Sn f in SensorHub.PcSensors)
                    if (f.Type == "Fan" && f.Group == s.Group && !used.Contains(f) && (f.Name == s.Name || (d.Length > 0 && Digits(f.Name) == d)))
                    { c.Rpm = f; used.Add(f); break; }
                All.Add(c);
            }
            foreach (Sn f in SensorHub.PcSensors)
            {
                if (f.Type != "Fan" || used.Contains(f)) continue;
                FanCh c = new FanCh(); c.Rpm = f; c.Name = f.Name; c.Origin = f.Group; c.Key = f.Key;
                All.Add(c);
            }
            foreach (FanCh c in All) c.Custom = Settings.Get("fan.name." + c.Key, "");
        }
    }

    // curva de ventoinha: pontos (temperatura C, %), fonte de temperatura, histerese e tempo de subida/descida
    class FanCurve
    {
        public List<PointF> Pts = new List<PointF>();
        public string Src = "auto";
        public int Hyst = 3, Up = 2, Down = 6;   // C, segundos para ir de 0 a 100%, segundos para ir de 100 a 0%
        public static FanCurve Preset(int k)
        {
            FanCurve c = new FanCurve();
            float[][] t = k == 0 ? new float[][] { new float[] { 30, 20 }, new float[] { 50, 30 }, new float[] { 65, 45 }, new float[] { 75, 70 }, new float[] { 85, 100 } }
                       : k == 2 ? new float[][] { new float[] { 30, 40 }, new float[] { 45, 55 }, new float[] { 60, 75 }, new float[] { 70, 90 }, new float[] { 78, 100 } }
                                : new float[][] { new float[] { 30, 30 }, new float[] { 45, 40 }, new float[] { 60, 60 }, new float[] { 72, 80 }, new float[] { 82, 100 } };
            foreach (float[] a in t) c.Pts.Add(new PointF(a[0], a[1]));
            return c;
        }
        public FanCurve Clone() { FanCurve c = new FanCurve(); c.Pts.AddRange(Pts); c.Src = Src; c.Hyst = Hyst; c.Up = Up; c.Down = Down; return c; }
        public float Eval(float t)
        {
            if (Pts.Count == 0) return 100;
            if (t <= Pts[0].X) return Pts[0].Y;
            for (int i = 1; i < Pts.Count; i++)
                if (t <= Pts[i].X) { PointF a = Pts[i - 1], b = Pts[i]; return b.X <= a.X ? b.Y : a.Y + (b.Y - a.Y) * (t - a.X) / (b.X - a.X); }
            return Pts[Pts.Count - 1].Y;
        }
        public string Save()
        {
            StringBuilder sb = new StringBuilder(Src.Replace("|", "") + "|" + Hyst + "|" + Up + "|" + Down + "|");
            for (int i = 0; i < Pts.Count; i++) sb.Append((i > 0 ? "," : "") + (int)Pts[i].X + ":" + (int)Pts[i].Y);
            return sb.ToString();
        }
        public static FanCurve Load(string v)
        {
            try
            {
                string[] a = (v ?? "").Split('|'); if (a.Length < 5) return null;
                FanCurve c = new FanCurve(); c.Src = a[0].Length > 0 ? a[0] : "auto";
                c.Hyst = Math.Max(0, Math.Min(15, int.Parse(a[1]))); c.Up = Math.Max(0, Math.Min(30, int.Parse(a[2]))); c.Down = Math.Max(0, Math.Min(60, int.Parse(a[3])));
                // v1.66: limita os pontos na leitura como o editor limita (20 a 100 C, 0 a 100%): um .ini mexido mostrava "-> 109%"
                foreach (string q in a[4].Split(',')) { string[] xy = q.Split(':'); if (xy.Length == 2) c.Pts.Add(new PointF(Math.Max(20, Math.Min(100, int.Parse(xy[0]))), Math.Max(0, Math.Min(100, int.Parse(xy[1]))))); }
                c.Pts.Sort(delegate(PointF x, PointF y) { return x.X.CompareTo(y.X); });
                return c.Pts.Count >= 2 ? c : null;
            }
            catch (Exception) { return null; }
        }
    }

    // grafico da curva: arrastar pontos, duplo clique adiciona, botao direito remove
    class FanCurveEditor : Control
    {
        public FanCurve Curve = FanCurve.Preset(1);
        public float? LiveT { get; set; }
        public float? LiveP { get; set; }
        public event Action Edited;          // fim de um arraste / ponto adicionado ou removido
        const float TMin = 20, TMax = 100;
        int drag = -1, hover = -1;
        public FanCurveEditor()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
        Rectangle Plot { get { return new Rectangle(34, 8, Math.Max(10, Width - 44), Math.Max(10, Height - 28)); } }
        PointF ToScr(PointF v) { Rectangle r = Plot; return new PointF(r.X + (v.X - TMin) / (TMax - TMin) * r.Width, r.Bottom - v.Y / 100f * r.Height); }
        PointF ToVal(Point m) { Rectangle r = Plot; return new PointF((float)Math.Round(TMin + (m.X - r.X) * (TMax - TMin) / r.Width), (float)Math.Round((r.Bottom - m.Y) * 100f / r.Height)); }
        int Hit(Point m)
        {
            for (int i = 0; i < Curve.Pts.Count; i++) { PointF q = ToScr(Curve.Pts[i]); if (Math.Abs(q.X - m.X) <= 8 && Math.Abs(q.Y - m.Y) <= 8) return i; }
            return -1;
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e); Focus();
            int h = Hit(e.Location);
            if (e.Button == MouseButtons.Right && h >= 0 && Curve.Pts.Count > 2) { Curve.Pts.RemoveAt(h); hover = -1; Invalidate(); if (Edited != null) Edited(); return; }
            if (e.Button == MouseButtons.Left && h >= 0) { drag = h; Capture = true; }
        }
        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left || Hit(e.Location) >= 0 || Curve.Pts.Count >= 8) return;
            PointF v = ToVal(e.Location); v.X = Math.Max(TMin, Math.Min(TMax, v.X)); v.Y = Math.Max(0, Math.Min(100, v.Y));
            foreach (PointF q in Curve.Pts) if (q.X == v.X) return;
            Curve.Pts.Add(v); Curve.Pts.Sort(delegate(PointF a, PointF b) { return a.X.CompareTo(b.X); });
            Invalidate(); if (Edited != null) Edited();
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (drag >= 0)
            {
                PointF v = ToVal(e.Location);
                float lo = drag > 0 ? Curve.Pts[drag - 1].X + 1 : TMin, hi = drag < Curve.Pts.Count - 1 ? Curve.Pts[drag + 1].X - 1 : TMax;
                v.X = Math.Max(lo, Math.Min(hi, v.X)); v.Y = Math.Max(0, Math.Min(100, v.Y));
                Curve.Pts[drag] = v; Invalidate(); return;
            }
            int h = Hit(e.Location);
            if (h != hover) { hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (drag >= 0) { drag = -1; Capture = false; Invalidate(); if (Edited != null) Edited(); }
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (hover >= 0 && drag < 0) { hover = -1; Invalidate(); } }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = Plot;
            using (SolidBrush bg = new SolidBrush(Xp.GraphBg)) g.FillRectangle(bg, ClientRectangle);
            using (Pen gp = new Pen(Xp.GraphGrid))
            using (Font f = new Font(Xp.Ui.FontFamily, 7.5f))
            {
                for (int t = 20; t <= 100; t += 10) { float x = ToScr(new PointF(t, 0)).X; g.DrawLine(gp, x, r.Y, x, r.Bottom); TextRenderer.DrawText(g, t + "\u00B0", f, new Rectangle((int)x - 16, r.Bottom + 2, 32, 14), Xp.GraphText, TextFormatFlags.HorizontalCenter); }
                for (int pc = 0; pc <= 100; pc += 25) { float y = ToScr(new PointF(TMin, pc)).Y; g.DrawLine(gp, r.X, y, r.Right, y); TextRenderer.DrawText(g, pc + "%", f, new Rectangle(0, (int)y - 7, 31, 14), Xp.GraphText, TextFormatFlags.Right); }
            }
            if (Curve.Pts.Count == 0) return;
            List<PointF> line = new List<PointF>();
            line.Add(ToScr(new PointF(TMin, Curve.Pts[0].Y)));
            foreach (PointF q in Curve.Pts) line.Add(ToScr(q));
            line.Add(ToScr(new PointF(TMax, Curve.Pts[Curve.Pts.Count - 1].Y)));
            Color acc = Xp.GroupText;
            List<PointF> area = new List<PointF>(line); area.Add(new PointF(r.Right, r.Bottom)); area.Add(new PointF(r.X, r.Bottom));
            using (SolidBrush fb = new SolidBrush(Color.FromArgb(40, acc))) g.FillPolygon(fb, area.ToArray());
            using (Pen lp = new Pen(acc, 2f)) g.DrawLines(lp, line.ToArray());
            if (LiveT.HasValue)
            {
                float lt = Math.Max(TMin, Math.Min(TMax, LiveT.Value));
                float x = ToScr(new PointF(lt, 0)).X;
                using (Pen dp = new Pen(Color.FromArgb(160, Xp.Bad), 1f) { DashStyle = DashStyle.Dash }) g.DrawLine(dp, x, r.Y, x, r.Bottom);
                float lp2 = LiveP.HasValue ? LiveP.Value : Curve.Eval(lt);
                PointF d = ToScr(new PointF(lt, lp2));
                using (SolidBrush db = new SolidBrush(Xp.Bad)) g.FillEllipse(db, d.X - 4, d.Y - 4, 8, 8);
                using (Font fb2 = new Font(Xp.Ui.FontFamily, 8f, FontStyle.Bold))
                    TextRenderer.DrawText(g, LiveT.Value.ToString("0") + " \u00B0C  \u2192  " + Math.Round(lp2) + "%", fb2, new Rectangle(r.X + 6, r.Y + 2, r.Width - 12, 16), Xp.GraphText, TextFormatFlags.Left);
            }
            for (int i = 0; i < Curve.Pts.Count; i++)
            {
                PointF q = ToScr(Curve.Pts[i]); bool hi = i == drag || i == hover; float rad = hi ? 6 : 4.5f;
                using (SolidBrush pb = new SolidBrush(hi ? Xp.Hot : acc)) g.FillEllipse(pb, q.X - rad, q.Y - rad, rad * 2, rad * 2);
                using (Pen op = new Pen(Xp.GraphBg, 1.5f)) g.DrawEllipse(op, q.X - rad, q.Y - rad, rad * 2, rad * 2);
                if (hi)
                    using (Font fb3 = new Font(Xp.Ui.FontFamily, 8f, FontStyle.Bold))
                    {
                        string t = (int)Curve.Pts[i].X + " \u00B0C  " + (int)Curve.Pts[i].Y + "%";
                        int tx = (int)Math.Min(q.X + 8, r.Right - 80), ty = (int)Math.Max(r.Y, q.Y - 22);
                        TextRenderer.DrawText(g, t, fb3, new Point(tx, ty), Xp.GraphText);
                    }
            }
        }
    }

    // item da lista de fontes de temperatura da curva
    class SrcItem { public string Key, Text; public SrcItem(string k, string t) { Key = k; Text = t; } public override string ToString() { return Text; } }

    class FanPage : Panel
    {
        ListView lv = new XpList();
        XpOption optAuto, optManual, chkSafe, chkRestore;
        XpSlider sl; XpText txPct, txRpm, txSafe;
        Label lblMsg, lblSel, lblHint; XpGroup gList, gMode, gApply;
        Dictionary<FanCh, ListViewItem> items = new Dictionary<FanCh, ListViewItem>();
        List<FanCh> identList = new List<FanCh>();
        DateTime identUntil = DateTime.MinValue;
        ToolTip tip = new ToolTip();

        public FanPage()
        {
            Size = new Size(676, 586); Dock = DockStyle.Fill;   // tamanho inicial = o da area da pagina, para os ancoramentos (Anchor) funcionarem
            SetStyle(ControlStyles.SupportsTransparentBackColor, true); BackColor = Color.Transparent;   // fundo transparente: aparece o fundo do tema (arte) na parte vazia de baixo
            AutoScroll = true;   // com o editor de curva aberto a pagina pode passar da altura da janela
            FanHub.Build();
            tip.InitialDelay = 300; tip.AutoPopDelay = 9000;
            BuildList(); BuildMode(); BuildApply(); BuildMenu();
            LoadUi();
            try { Microsoft.Win32.SystemEvents.PowerModeChanged += delegate(object o, Microsoft.Win32.PowerModeChangedEventArgs e) { if (e.Mode == Microsoft.Win32.PowerModes.Resume) wakeAt = DateTime.UtcNow.AddSeconds(5); }; } catch (Exception) { }
            lv.SelectedIndexChanged += delegate { UpdateSel(); SyncModeToSel(); };
            UpdateSel();
        }

        // v1.71: PC acordou da suspensao: 5 s depois (sensores e driver ja de volta) reenvia o modo de cada ventoinha
        DateTime wakeAt = DateTime.MaxValue, lateAt = DateTime.MinValue;
        void Wake()
        {
            int n = 0;
            foreach (FanCh c in FanHub.All)
            {
                if (!c.Controllable || c.Mode == 0) continue;
                c.Wake = true; c.Last = -1; c.CurOut = -1; c.TRef = float.NaN; c.Boost = false; c.BoostOk = false; c.Retry = DateTime.MinValue; n++;
            }
            if (n > 0) Msg("The PC woke up: the setting of " + n + " fan(s) was sent again.", false);
        }

        // limite de seguranca em uso: enquanto o numero esta sendo digitado ("9" a caminho de "90") vale o ultimo valido
        int safeUse = 85;
        int SafeNow() { int v = UI.Int(txSafe, 0); if (v >= 60 && v <= 100) safeUse = v; return safeUse; }

        // lembra a ultima configuracao da tela (modo, %, seguranca) entre as aberturas do programa
        void LoadUi()
        {
            int v;
            if (int.TryParse(Settings.Get("fan.ui.pct", "50"), out v)) sl.Value = Math.Max(0, Math.Min(100, v));
            chkSafe.Checked = Settings.Get("fan.ui.safe", "1") == "1";
            chkRestore.Checked = Settings.Get("fan.ui.restore", "1") == "1";
            if (int.TryParse(Settings.Get("fan.ui.safet", "85"), out v)) txSafe.Text = Math.Max(60, Math.Min(100, v)).ToString();
            string um = Settings.Get("fan.ui.mode", "0");
            if (um == "1") optManual.Checked = true; else if (um == "2") optCurve.Checked = true; else optAuto.Checked = true;
            sl.ValueChanged += delegate { Settings.Set("fan.ui.pct", sl.Value.ToString()); };
            chkSafe.CheckedChanged += delegate { Settings.Set("fan.ui.safe", chkSafe.Checked ? "1" : "0"); };
            chkRestore.CheckedChanged += delegate { Settings.Set("fan.ui.restore", chkRestore.Checked ? "1" : "0"); };
            EventHandler sm = delegate { Settings.Set("fan.ui.mode", optCurve.Checked ? "2" : optManual.Checked ? "1" : "0"); };
            optManual.CheckedChanged += sm; optCurve.CheckedChanged += sm;
            if (Settings.Get("fan.dirty", "0") == "1")
            {
                foreach (FanCh c in FanHub.All)
                {
                    if (!c.Controllable) continue;
                    // chip MSI: a biblioteca so devolve o que ela mesma pegou nesta sessao: pega (60%) e solta em seguida
                    string m; try { if (c.Ctl != null && FanCh.MsiAuto(c.Ctl)) c.Set(60, out m); c.Auto(out m); c.Tocada = false; } catch (Exception) { }
                }
                Settings.Set("fan.dirty", "0");
            }
            // curvas continuam valendo ao abrir o programa (so enquanto ele estiver aberto)
            foreach (FanCh c in FanHub.All)
                if (c.Controllable && Settings.Get("fan.mode." + c.Key, "") == "2")
                    LoadCurveMode(c);
            txSafe.Box.Leave += delegate { int t = Math.Max(60, Math.Min(100, UI.Int(txSafe, 85))); txSafe.Text = t.ToString(); Settings.Set("fan.ui.safet", t.ToString()); };
        }

        static void LoadCurveMode(FanCh c)
        {
            FanCurve f = FanCurve.Load(Settings.Get("fan.curve." + c.Key, ""));
            if (f != null) { c.Mode = 2; c.Curve = f; c.CurOut = -1; }
        }

        void UpdateSel()
        {
            int n = 0, tot = 0;
            foreach (FanCh c in FanHub.All) if (c.Controllable) tot++;
            foreach (ListViewItem it in lv.SelectedItems) { FanCh c = it.Tag as FanCh; if (c != null && c.Controllable) n++; }
            lblSel.Text = n + " of " + tot + " controllable selected";
            lblSel.ForeColor = n > 0 ? Xp.GroupText : Xp.Dim;
        }

        public void SetGpu(Gpu g) { }   // v1.58: a GPU guardada aqui nunca era usada; a chamada fica para a pagina continuar igual

        void AddRow(FanCh c)
        {
            ListViewItem it = new ListViewItem(new string[] { c.Display, c.Controllable ? c.RoleName : c.RoleName + " (read-only)", c.Origin, "-", "-", "-" });
            it.Tag = c;
            if (!c.Controllable) it.ForeColor = Xp.Dim;
            lv.Items.Add(it); items[c] = it;
        }

        void BuildList()
        {
            XpGroup g = new XpGroup(); gList = g; g.Title = "Detected fans (Ctrl/Shift = several)"; g.SetBounds(0, 0, 676, 286); g.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            ((XpList)lv).AutoFit = true; ((XpList)lv).SelfLayout = true; ((XpList)lv).Fitted += delegate { Relayout(); }; lv.SetBounds(10, 54, 656, 188); lv.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right; lv.View = View.Details; lv.FullRowSelect = true; lv.GridLines = true;
            lv.MultiSelect = true; lv.HideSelection = false; lv.BackColor = Xp.EditBg; lv.Font = Xp.Ui;
            lv.Columns.Add("Fan", 150); lv.Columns.Add("Type", 80); lv.Columns.Add("Source", 226); lv.Columns.Add("RPM", 60);
            lv.Columns.Add("%", 50); lv.Columns.Add("Mode", 86); lv.ShowItemToolTips = true;
            UI.DoubleBuffer(lv);
            g.Controls.Add(lv);
            foreach (FanCh c in FanHub.All) AddRow(c);
            if (FanHub.All.Count == 0)
                lv.Items.Add(new ListViewItem(new string[] { "No fan found", "", "The motherboard may not expose the fans to Windows", "", "", "" }));
            lblSel = UI.Lbl(g, "", 10, 27, Xp.UiBold, Xp.Dim); lblSel.AutoSize = false; lblSel.SetBounds(10, 27, 400, 18); lblSel.Visible = false;
            lv.DoubleClick += delegate { Rename(); };
            lv.KeyDown += delegate(object o, KeyEventArgs e) { if (e.Control && e.KeyCode == Keys.A) { foreach (ListViewItem x in lv.Items) x.Selected = true; e.Handled = true; } else if (e.KeyCode == Keys.F2) { Rename(); e.Handled = true; } };
            XpButton bId = UI.Btn(g, "Identify", 420, 22, 100, delegate { Identify(); }); bId.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            XpButton bAuto = UI.Btn(g, "All automatic", 526, 22, 140, delegate { AllAuto(); }); bAuto.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            Label h = UI.Lbl(g, "Identify = runs the selected fans at 100% for 5 s so you can tell which is which.  Right-click the list: select by type (CPU, pumps, case) or rename (include CPU, Pump or Case in the name).", 10, 248, Xp.Ui, Xp.Dim);
            lblHint = h; h.Visible = false; h.AutoSize = false; h.SetBounds(10, 248, 656, 32);
            tip.SetToolTip(lv, "Identify = runs the selected ones at 100% for 5 s so you can find out which is which. Right-click: select by type or rename. RPM = revolutions per minute. % = power sent. \"read only\" = the motherboard does not allow software control. Shortcuts: Ctrl+A selects all; F2 or double-click renames.");
            Controls.Add(g);
        }

        void BuildMenu()
        {
            ContextMenuStrip m = new ContextMenuStrip(); m.RenderMode = ToolStripRenderMode.System;
            m.Items.Add("Select all", null, delegate { foreach (ListViewItem x in lv.Items) x.Selected = true; });
            m.Items.Add("Select only the controllable ones", null, delegate
            {
                foreach (ListViewItem x in lv.Items) { FanCh f = x.Tag as FanCh; x.Selected = f != null && f.Controllable; }
            });
            m.Items.Add("Invert selection", null, delegate { foreach (ListViewItem x in lv.Items) x.Selected = !x.Selected; });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Select: CPU", null, delegate { SelectRole("CPU"); });
            m.Items.Add("Select: pumps / AIO", null, delegate { SelectRole("Pump/AIO"); });
            m.Items.Add("Select: case", null, delegate { SelectRole("Case"); });
            m.Items.Add("Select: GPU", null, delegate { SelectRole("GPU"); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Rename...", null, delegate { Rename(); });
            m.Items.Add("Identify (100% for 5 s)", null, delegate { Identify(); });
            lv.ContextMenuStrip = m;
        }

        XpOption optCurve; Panel pnlManual, pnlCurve; FanCurveEditor ed; ComboBox cbSrc; XpText txHyst, txUp, txDown; bool curveLoading;

        void BuildMode()
        {
            XpGroup g = new XpGroup(); g.Title = "Mode of the selected fans"; g.SetBounds(0, 292, 676, 166); g.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right; gMode = g;
            optAuto = UI.Opt(g, "Automatic", 14, 22, 110, true);
            optManual = UI.Opt(g, "Fixed", 130, 22, 80, true);
            optCurve = UI.Opt(g, "Curve", 216, 22, 90, true);
            tip.SetToolTip(optAuto, "The motherboard or driver decides.");
            tip.SetToolTip(optManual, "Always the same speed.");
            tip.SetToolTip(optCurve, "Speed follows temperature.");

            // ---- fixo ----
            pnlManual = new Panel(); pnlManual.BackColor = Color.Transparent; pnlManual.SetBounds(2, 44, 670, 90); pnlManual.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right; g.Controls.Add(pnlManual);
            Panel m = pnlManual;
            sl = new XpSlider(); sl.SetBounds(12, 4, 300, 32); sl.Minimum = 0; sl.Maximum = 100; sl.Value = 50; m.Controls.Add(sl);
            txPct = UI.Txt(m, 320, 10, 44, "50"); UI.Lbl(m, "%", 368, 14);
            UI.Bind(sl, txPct);
            int px = 398;
            foreach (int pv in new int[] { 0, 25, 50, 75, 100 })
            {
                int vv = pv;
                UI.Btn(m, pv + "%", px, 6, 50, delegate { sl.Value = vv; optManual.Checked = true; }).Height = 24; px += 54;
            }
            txPct.Box.KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { optManual.Checked = true; ApplySel(); } };
            UI.Lbl(m, "Target RPM:", 12, 54);
            txRpm = UI.Txt(m, 78, 50, 56, "1200");
            txRpm.Box.KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) ByRpm(); };
            XpButton bRpm = UI.Btn(m, "Set by RPM", 144, 48, 112, delegate { ByRpm(); });
            tip.SetToolTip(bRpm, "Use \"Identify\" first to measure the maximum RPM.");

            // ---- curva ----
            pnlCurve = new Panel(); pnlCurve.BackColor = Color.Transparent; pnlCurve.SetBounds(2, 44, 670, 214); pnlCurve.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right; pnlCurve.Visible = false; g.Controls.Add(pnlCurve);
            Panel c = pnlCurve;
            ed = new FanCurveEditor(); ed.SetBounds(10, 2, 440, 188); c.Controls.Add(ed);
            UI.Lbl(c, "Drag the points  ·  double-click adds  ·  right-click removes", 10, 194, Xp.Ui, Xp.Dim);
            int rx = 462;
            UI.Lbl(c, "Sensor:", rx, 6, Xp.UiBold);
            cbSrc = new ComboBox(); cbSrc.DropDownStyle = ComboBoxStyle.DropDownList; cbSrc.Font = Xp.Ui; cbSrc.SetBounds(rx, 24, 196, 22); cbSrc.DropDownWidth = 300; c.Controls.Add(cbSrc);
            FillSrc();
            UI.Lbl(c, "Hysteresis", rx, 60); txHyst = UI.Txt(c, rx + 92, 56, 40, "3"); UI.Lbl(c, "\u00B0C", rx + 136, 60);
            UI.Lbl(c, "Ramp up", rx, 86); txUp = UI.Txt(c, rx + 92, 82, 40, "2"); UI.Lbl(c, "s", rx + 136, 86);
            UI.Lbl(c, "Ramp down", rx, 112); txDown = UI.Txt(c, rx + 92, 108, 40, "6"); UI.Lbl(c, "s", rx + 136, 112);
            tip.SetToolTip(txHyst, "Only lowers the speed when the temperature drops this much below the peak. Avoids up-and-down.");
            tip.SetToolTip(txUp, "Time to go from 0 to 100%.");
            tip.SetToolTip(txDown, "Time to go from 100 to 0%.");
            string[] pn = { "Quiet", "Balanced", "Performance" };
            for (int k = 0; k < 3; k++)
            {
                int kk = k;
                UI.Btn(c, pn[k], rx, 137 + k * 26, 120, delegate { FanCurve f = FanCurve.Preset(kk); ReadCurveFields(f); ed.Curve = f; ed.Invalidate(); CurveEdited(); }).Height = 24;
            }
            ed.Edited += delegate { CurveEdited(); };
            cbSrc.SelectedIndexChanged += delegate { if (!curveLoading) { ed.Curve.Src = SrcKey(); CurveEdited(); } };
            foreach (XpText t in new XpText[] { txHyst, txUp, txDown })
            {
                XpText tt = t;
                tt.Box.Leave += delegate { ReadCurveFields(ed.Curve); CurveEdited(); };
                tt.Box.KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; ReadCurveFields(ed.Curve); CurveEdited(); } };
            }

            EventHandler sw = delegate { ShowModeUi(); };
            optAuto.CheckedChanged += sw; optManual.CheckedChanged += sw; optCurve.CheckedChanged += sw;
            Controls.Add(g);
            ShowModeUi();
        }

        // mostra so os controles do modo escolhido e ajusta a altura do bloco
        void ShowModeUi()
        {
            if (pnlManual == null || pnlCurve == null) return;
            pnlManual.Visible = optManual.Checked;
            pnlCurve.Visible = optCurve.Checked;
            gMode.Height = optCurve.Checked ? 44 + pnlCurve.Height + 6 : optManual.Checked ? 44 + pnlManual.Height : 50;
            if (optCurve.Checked) LoadCurveOfSel();
            Relayout();
        }

        void FillSrc()
        {
            curveLoading = true; string keep = SrcKey(); srcN = SensorHub.PcSensors.Count;
            cbSrc.Items.Clear();
            cbSrc.Items.Add(new SrcItem("auto", "Automatic (CPU or GPU)"));
            cbSrc.Items.Add(new SrcItem("cpu", "CPU"));
            cbSrc.Items.Add(new SrcItem("gpu", "GPU"));
            cbSrc.Items.Add(new SrcItem("max", "Highest of CPU and GPU"));
            try
            {
                foreach (Sn x in SensorHub.PcSensors)
                    if (x.IsRealTemp && x.Area != "CPU") cbSrc.Items.Add(new SrcItem("sn:" + x.Key, x.Name + "  (" + x.Area + ")"));
            }
            catch (Exception) { }
            SelSrc(keep);
            curveLoading = false;
        }
        int srcN = -1;
        // v1.75: sensor salvo que ainda nao apareceu (ou foi desligado) entra como "(unavailable)"; antes virava "auto" e a edicao seguinte gravava isso
        void SelSrc(string key)
        {
            for (int i = 0; i < cbSrc.Items.Count; i++) if (((SrcItem)cbSrc.Items[i]).Key == key) { cbSrc.SelectedIndex = i; return; }
            if (!key.StartsWith("sn:")) { cbSrc.SelectedIndex = 0; return; }
            int k = key.IndexOf("~:~", StringComparison.Ordinal);
            cbSrc.Items.Add(new SrcItem(key, (k > 0 ? key.Substring(k + 3) : key.Substring(3)) + "  (unavailable)")); cbSrc.SelectedIndex = cbSrc.Items.Count - 1;
        }
        string SrcKey() { SrcItem it = cbSrc.SelectedItem as SrcItem; return it == null ? "auto" : it.Key; }

        void ReadCurveFields(FanCurve f)
        {
            f.Hyst = Math.Max(0, Math.Min(15, UI.Int(txHyst, 3))); f.Up = Math.Max(0, Math.Min(30, UI.Int(txUp, 2))); f.Down = Math.Max(0, Math.Min(60, UI.Int(txDown, 6)));
            txHyst.Text = f.Hyst.ToString(); txUp.Text = f.Up.ToString(); txDown.Text = f.Down.ToString();
            f.Src = SrcKey();
        }

        // ao clicar numa ventoinha, o bloco "Modo" mostra a configuracao DELA (automatico, fixo com o % dela ou a curva dela)
        void SyncModeToSel()
        {
            FanCh f = null;
            foreach (FanCh c in Selected()) { f = c; break; }
            if (f == null) return;
            if (f.Mode == 2 && f.Curve != null) { if (!optCurve.Checked) optCurve.Checked = true; else LoadCurveOfSel(); }
            else if (f.Mode == 1) { optManual.Checked = true; sl.Value = Math.Max(sl.Minimum, Math.Min(sl.Maximum, f.Manual)); }
            else optAuto.Checked = true;
        }

        // coloca no editor a curva da primeira selecionada (ou a ultima usada)
        void LoadCurveOfSel()
        {
            if (ed == null) return;
            FanCurve f = null;
            foreach (FanCh c in Selected()) if (c.Curve != null) { f = c.Curve.Clone(); break; }
            if (f == null) f = FanCurve.Load(Settings.Get("fan.curve.last", "")) ?? FanCurve.Preset(1);
            curveLoading = true;
            ed.Curve = f; ed.Invalidate();
            txHyst.Text = f.Hyst.ToString(); txUp.Text = f.Up.ToString(); txDown.Text = f.Down.ToString();
            SelSrc(f.Src);
            curveLoading = false;
        }

        // edicao da curva: se as selecionadas ja estao em curva, aplica na hora
        void CurveEdited()
        {
            if (curveLoading) return;
            Settings.Set("fan.curve.last", ed.Curve.Save());
            List<FanCh> sel = Selected(); int n = 0;
            foreach (FanCh c in sel) if (c.Mode == 2) { SetCurve(c, ed.Curve.Clone()); n++; }
            if (n > 0) Msg("Curve updated on " + n + " fan(s).", false);
        }

        void SetCurve(FanCh c, FanCurve f)
        {
            c.Mode = 2; c.Curve = f; c.Boost = false; c.Last = -1;
            Settings.Set("fan.curve." + c.Key, f.Save()); Settings.Set("fan.mode." + c.Key, "2");
        }

        float? SrcTemp(FanCh c, string src)
        {
            switch (src)
            {
                case "cpu": return parado ? null : SensorHub.CpuTemp();
                case "gpu": return TempGpu(c.Gpu ?? (SensorHub.Gpus.Count > 0 ? SensorHub.Gpus[0] : null));
                case "max":
                    {
                        float? a = parado ? null : SensorHub.CpuTemp(), b = TempGpu(c.Gpu ?? (SensorHub.Gpus.Count > 0 ? SensorHub.Gpus[0] : null));
                        if (!a.HasValue) return b;
                        return b.HasValue ? Math.Max(a.Value, b.Value) : a.Value;
                    }
            }
            if (src.StartsWith("sn:"))
            {
                if (parado) return null;
                string k = src.Substring(3);
                foreach (Sn x in SensorHub.PcSensors) if (x.Key == k) return x.Last;
                foreach (Sn x in SensorHub.GpuSensors) if (x.Key == k) return x.Last;
                return null;
            }
            return TempOf(c);
        }

        void BuildApply()
        {
            XpGroup g = new XpGroup(); g.Title = "Apply"; g.SetBounds(0, 464, 676, 80); g.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right; gApply = g;
            UI.Btn(g, "Apply to selected", 10, 20, 170, delegate { ApplySel(); }).Height = 26;
            chkSafe = UI.Opt(g, "Safety: force 100% if the temperature goes above", 10, 54, 320, false); chkSafe.Checked = true;
            txSafe = UI.Txt(g, 336, 51, 40, "85"); UI.Lbl(g, "\u00B0C", 380, 55);
            chkRestore = UI.Opt(g, "Return everything to automatic on close", 420, 54, 250, false); chkRestore.Checked = true;
            tip.SetToolTip(chkSafe, "If it gets too hot, the fans go to 100% even in manual mode.");
            tip.SetToolTip(chkRestore, "Off = a fan in Fixed mode on the graphics card keeps its speed after closing. Curves always go back to automatic (with the program closed nothing follows the temperature), and so do the motherboard fans.");
            Controls.Add(g);
            lblMsg = UI.Lbl(this, "", 0, 474, Xp.UiBold, Xp.Good);
            lblMsg.AutoSize = false; lblMsg.SetBounds(0, 548, 676, 38); lblMsg.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Relayout();
        }

        // empilha os blocos logo abaixo da lista (sem espaco vazio): lista -> dica -> modo -> aplicar -> mensagem
        void Relayout()
        {
            if (gList == null || gMode == null || gApply == null || lblHint == null) return;
            SuspendLayout();
            gList.Height = lv.Bottom + 10;
            gMode.Top = gList.Bottom + 6;
            gApply.Top = gMode.Bottom + 6;
            if (lblMsg != null) lblMsg.Top = gApply.Bottom + 4;
            ResumeLayout(true);
        }

        void Msg(string t, bool err) { lblMsg.ForeColor = err ? Xp.Bad : Xp.Good; lblMsg.Text = t; }

        List<FanCh> Selected()
        {
            List<FanCh> l = new List<FanCh>();
            foreach (ListViewItem it in lv.SelectedItems) { FanCh c = it.Tag as FanCh; if (c != null && c.Controllable) l.Add(c); }
            return l;
        }

        void SelectRole(string role)
        {
            lv.Focus();
            int n = 0;
            foreach (ListViewItem it in lv.Items)
            {
                FanCh c = it.Tag as FanCh;
                bool on = c != null && c.Controllable && c.RoleName == role;
                it.Selected = on; if (on) n++;
            }
            Msg(n > 0 ? n + " fan(s) of type \"" + role + "\" selected." : "No controllable fan of type \"" + role + "\" (rename yours to classify).", n == 0);
        }

        void Rename()
        {
            if (lv.SelectedItems.Count == 0) { Msg("Select a fan to rename.", true); return; }
            ListViewItem it = lv.SelectedItems[0]; FanCh c = it.Tag as FanCh;
            if (c == null) return;
            string r = PromptForm.Ask(FindForm(), "Rename fan", "Name (include CPU, Pump or Case to set the type):", c.Display);
            if (r == null) return;
            c.Custom = (r == c.Name) ? "" : r;
            Settings.Set("fan.name." + c.Key, c.Custom);
            // v1.75: virou "Pump" com o Fixo abaixo de 60%: o minimo do tipo novo vale na hora
            if (c.Mode == 1 && c.Manual < c.MinPct) { c.Manual = c.MinPct; c.Last = -1; }
            it.Text = c.Display; it.SubItems[1].Text = (c.Controllable ? c.RoleName : c.RoleName + " (read-only)");
        }

        void ApplySel()
        {
            List<FanCh> sel = Selected();
            if (sel.Count == 0) { Msg("Select at least one controllable fan in the list.", true); return; }
            int ok = 0; string last = "";
            foreach (FanCh c in sel)
            {
                string m; identList.Remove(c);   // v1.75: mudou durante o "Identify": essa rotacao nao e a maxima
                // v1.75: automatico recusado: a ventoinha continua como estava (e protegida pela seguranca); antes a tela dizia "Automatic"
                if (optAuto.Checked && !c.Auto(out m)) { last = c.Display + ": " + m; continue; }
                c.Boost = false; c.BoostOk = false; c.Last = -1; c.Fail = ""; c.Retry = DateTime.MinValue;
                if (optCurve.Checked) { ReadCurveFields(ed.Curve); SetCurve(c, ed.Curve.Clone()); c.CurOut = -1; ok++; last = ""; continue; }
                Settings.Set("fan.mode." + c.Key, "");
                if (optAuto.Checked) { c.Mode = 0; ok++; last = "OK: automatic"; }
                else
                {
                    c.Mode = 1; c.Manual = Math.Max(c.MinPct, sl.Value);   // o minimo do tipo (bomba 60%, CPU/gabinete 20%) aparece na lista como e
                    if (c.Set(c.Manual, out m)) { ok++; c.Last = c.Manual; } else FailLater(c, m);
                    last = m + (c.Manual > sl.Value ? " (minimum for this type)" : "");
                }
            }
            Msg(ok + " of " + sel.Count + " fan(s) applied. " + last, ok == 0);
        }

        void ByRpm()
        {
            int target = UI.Int(txRpm, 0), ok = 0, nomax = 0; string bad = "";
            if (target <= 0) { Msg("Type the target RPM as a whole number (e.g. 1200).", true); return; }   // v1.75: "1.200" ou vazio virava 0%
            foreach (FanCh c in Selected())
            {
                if (c.RpmMax <= 0) { nomax++; continue; }
                identList.Remove(c);
                int pct = (int)Math.Round(target * 100.0 / c.RpmMax);
                c.Mode = 1; c.Manual = Math.Max(c.MinPct, Math.Min(100, pct)); c.Last = -1; c.Boost = false; c.BoostOk = false;
                Settings.Set("fan.mode." + c.Key, "");   // deixou de ser curva: nao volta a ela ao reabrir o programa
                string m; if (c.Set(c.Manual, out m)) { ok++; c.Last = c.Manual; } else { FailLater(c, m); bad = " " + c.Display + ": " + m; }
            }
            if (ok > 0) optManual.Checked = true;
            Msg(ok + " adjusted." + bad + (nomax > 0 ? " " + nomax + " no measured max RPM: use \"Identify\" first." : ""), ok == 0);
        }

        // comando recusado: guarda o motivo (para nao repetir a mesma mensagem) e tenta de novo daqui a 5 s
        static void FailLater(FanCh c, string m) { c.Fail = m ?? ""; c.Retry = DateTime.UtcNow.AddSeconds(5); }

        void Identify()
        {
            List<FanCh> sel = Selected();
            if (sel.Count == 0) { Msg("Select at least one controllable fan.", true); return; }
            foreach (FanCh c in sel) { string m; c.Set(100, out m); if (!identList.Contains(c)) identList.Add(c); }
            identUntil = DateTime.UtcNow.AddSeconds(5);
            Msg("Selected ones at 100% for 5 s. See/hear which one sped up and follow the RPM in the list.", false);
        }

        void AllAuto()
        {
            identList.Clear();
            List<string> bad = new List<string>();
            foreach (FanCh c in FanHub.All)
            {
                if (!c.Controllable) continue;
                string m; bool ok = c.Auto(out m);
                if (!ok && (c.Mode != 0 || c.Tocada)) { bad.Add(c.Display); continue; }   // v1.75: recusado: continua no modo em que estava
                c.Mode = 0; c.Boost = false; c.BoostOk = false; Settings.Set("fan.mode." + c.Key, "");
            }
            optAuto.Checked = true;
            Msg(bad.Count == 0 ? "All fans went back to automatic." : "Not accepted by: " + string.Join(", ", bad.ToArray()) + ". The others went back to automatic. Try again in a moment.", bad.Count > 0);
        }

        public void RestoreAll()
        {
            bool all = chkRestore == null || chkRestore.Checked;
            foreach (FanCh c in FanHub.All)
            {
                // v1.75: so as que o programa mexeu (nao desfaz a curva de outro programa). Curva volta sempre: fechado, nada segue a temperatura
                if (!c.Controllable || !c.Tocada || (!all && c.Mode == 1)) continue;
                for (int k = 0; k < 3; k++) { string m; try { if (c.Auto(out m)) break; } catch (Exception) { } System.Threading.Thread.Sleep(60); }
            }
            Settings.Set("fan.dirty", "0");
        }

        float? TempOf(FanCh c)
        {
            if (c.Gpu != null) return TempGpu(c.Gpu);
            return parado ? null : SensorHub.CpuTemp();
        }
        // v1.75: leitura travada (30 s ou 4 intervalos sem uma passada completa): os valores sao velhos e nao servem para a ventoinha.
        // A NVIDIA e lida na hora, direto do driver, e nao depende disso
        bool parado; int passe = -1, semPasse;
        float? TempGpu(Gpu g) { if (g == null || (parado && !g.Nv)) return null; int? t = g.Temp(); return t.HasValue ? (float?)t.Value : null; }

        public void Tick(bool visible)
        {
            DateTime now = DateTime.UtcNow;
            int ps = SensorHub.Passes; if (ps != passe) { passe = ps; semPasse = 0; } else semPasse++;   // conta passadas de 1 s: dormir/acordar nao engana
            parado = semPasse >= Math.Max(30, SensorHub.IntervalMs / 250);
            if (identList.Count > 0 && now >= identUntil)
            {
                foreach (FanCh c in identList)
                {
                    int? r = c.RpmNow();
                    if (r.HasValue && r.Value > 0) c.RpmMax = r.Value;
                    string m;
                    // fixo e curva: o laco abaixo reenvia ja nesta passada (c.Last = -1); sem isso uma curva com o mesmo alvo de antes ficava em 100%
                    if (c.Mode == 0) c.Auto(out m); else { c.Last = -1; c.CurOut = -1; c.BoostOk = false; c.Retry = DateTime.MinValue; }
                }
                identList.Clear();
                Msg("Identification finished: max RPM saved (used in \"Set by RPM\").", false);
            }
            if (now >= wakeAt) { wakeAt = DateTime.MaxValue; Wake(); }
            if (now >= lateAt)
            {
                lateAt = now.AddSeconds(5); int n0 = FanHub.All.Count;
                if (cbSrc != null && srcN != SensorHub.PcSensors.Count && !cbSrc.DroppedDown) FillSrc();   // v1.75: discos e pentes aparecem depois
                if (FanHub.Late())
                {
                    if (items.Count == 0) lv.Items.Clear();   // tira a linha "No fan found"
                    for (int i = n0; i < FanHub.All.Count; i++) { FanCh c = FanHub.All[i]; if (c.Controllable && Settings.Get("fan.mode." + c.Key, "") == "2") LoadCurveMode(c); AddRow(c); }
                    UpdateSel();
                }
            }
            bool safeOn = chkSafe.Checked; int safeT = SafeNow();
            foreach (FanCh c in FanHub.All)
            {
                if (!c.Controllable || identList.Contains(c)) continue;
                if (c.Mode == 2 && c.Curve != null) { CurveTick(c, safeOn, safeT); continue; }
                if (c.Mode != 1) continue;
                float? t = TempOf(c);
                // v1.75: a temperatura existia e sumiu: sem ela a seguranca nao funciona, entao 100% ate voltar
                if (t.HasValue) c.SemT = 1; else if (c.SemT > 0) c.SemT++;
                if (safeOn && !t.HasValue && c.SemT > 30) { SemTemp(c); continue; }
                if (safeOn && t.HasValue && t.Value >= safeT)
                {
                    Secure(c, t.Value, now);
                    continue;
                }
                if (c.Boost) { if (t.HasValue && t.Value < safeT - 5) { c.Boost = false; c.BoostOk = false; c.Last = -1; } else continue; }
                if ((c.Last < 0 || Math.Abs(c.Manual - c.Last) >= 1) && now >= c.Retry) Send(c, c.Manual);
            }
            if (visible) UpdateUi();
            if (visible && ed != null && optCurve.Checked)
            {
                FanCh f0 = null; foreach (FanCh c in Selected()) { f0 = c; break; }
                float? lt = f0 == null ? null : SrcTemp(f0, ed.Curve.Src);
                float? lp = f0 != null && f0.Mode == 2 && f0.CurOut >= 0 ? (float?)(float)f0.CurOut : null;
                if (lt != ed.LiveT || lp != ed.LiveP) { ed.LiveT = lt; ed.LiveP = lp; ed.Invalidate(); }
            }
        }

        // curva: temperatura -> histerese -> % alvo -> rampa de subida/descida (chamado a cada 1 s)
        void CurveTick(FanCh c, bool safeOn, int safeT)
        {
            float? t = SrcTemp(c, c.Curve.Src);
            if (t.HasValue) c.SemT = 0;
            else
            {
                if (c.Last < 0 && !c.Boost && c.CurOut < 0) return;   // nunca leu nada: a ventoinha ainda e da placa
                if (++c.SemT < 30) return;   // falha curta: mantem a ultima velocidade
                // v1.75: o sensor da curva sumiu: segue pela temperatura da CPU/GPU; sem ela tambem, 100% (antes ficava na ultima velocidade para sempre)
                t = TempOf(c);
                if (!t.HasValue) { SemTemp(c); c.CurOut = 100; return; }
                if (c.SemT == 30) Msg(c.Display + ": the curve's sensor stopped responding. Following the " + (c.Gpu != null ? "GPU" : "CPU") + " temperature instead.", true);
            }
            // v1.75: ventoinha da CPU, bomba e placa de video: a seguranca olha tambem a temperatura do que elas resfriam, nao so o sensor da curva
            float q = t.Value; string rn = c.RoleName;
            if (rn == "CPU" || rn == "Pump/AIO" || c.Gpu != null) { float? own = TempOf(c); if (own.HasValue && own.Value > q) q = own.Value; }
            if (safeOn && q >= safeT)
            {
                Secure(c, q, DateTime.UtcNow); c.CurOut = 100;
                return;
            }
            if (c.Boost) { if (q < safeT - 5) { c.Boost = false; c.BoostOk = false; c.Last = -1; } else return; }
            if (float.IsNaN(c.TRef) || t.Value >= c.TRef) c.TRef = t.Value;
            else if (c.TRef - t.Value > c.Curve.Hyst) c.TRef = t.Value + c.Curve.Hyst;
            double target = Math.Max(c.MinPct, Math.Min(100, c.Curve.Eval(c.TRef)));
            double o = c.CurOut < 0 ? target : c.CurOut;
            if (target > o) o = c.Curve.Up <= 0 ? target : Math.Min(target, o + 100.0 / c.Curve.Up);
            else if (target < o) o = c.Curve.Down <= 0 ? target : Math.Max(target, o - 100.0 / c.Curve.Down);
            c.CurOut = o;
            int pct = (int)Math.Round(o);
            if (c.Last != pct && DateTime.UtcNow >= c.Retry) Send(c, pct);
        }

        // manda o % e so marca como aplicado se foi aceito; recusado, avisa uma vez e tenta de novo a cada 5 s
        void Send(FanCh c, int pct)
        {
            string m;
            if (c.Set(pct, out m)) { c.Last = pct; c.Fail = ""; c.Retry = DateTime.MinValue; return; }
            bool rep = c.Fail == (m ?? ""); FailLater(c, m);
            if (!rep) Msg(c.Display + ": " + pct + "% was not accepted (" + (m ?? "").TrimEnd('.') + "). Trying again every 5 s.", true);
        }

        // temperatura acima do limite: 100%. Se o comando for recusado, diz isso (em vez de "at 100%") e insiste a cada passada
        void Secure(FanCh c, float t, DateTime now) { Secure(c, " (" + t.ToString("0") + " \u00B0C)"); }
        void SemTemp(FanCh c) { Secure(c, " (the temperature sensors stopped responding)"); }
        void Secure(FanCh c, string at)
        {
            bool first = !c.Boost; c.Boost = true;
            if (first) c.BoostOk = false; else if (c.BoostOk) return;
            string m; c.BoostOk = c.Set(100, out m);
            if (c.BoostOk) Msg("SECURITY: " + c.Display + " at 100%" + at + ".", true);
            else if (first) Msg("SECURITY: " + c.Display + " could NOT be set to 100%" + at + ": " + (m ?? "").TrimEnd('.') + ". Trying again every second.", true);
        }


        void UpdateUi()
        {
            foreach (KeyValuePair<FanCh, ListViewItem> kv in items)
            {
                FanCh c = kv.Key; ListViewItem it = kv.Value;
                int? r = c.RpmNow(), p = c.Pct();
                Util.SetSub(it, 3, r.HasValue ? r.Value.ToString() : "-");
                Util.SetSub(it, 4, p.HasValue ? p.Value + "%" : "-");
                Util.SetSub(it, 5, !c.Controllable ? "-" : (c.Boost ? "SECURITY" : (c.Mode == 0 ? "Automatic" : c.Mode == 2 ? "Curve" : "Fixed " + c.Manual + "%")));
                Color rc = !c.Controllable ? Xp.Dim : c.Boost ? Xp.Bad : (c.Mode != 0 ? Xp.GroupText : (r.HasValue && r.Value == 0 && p.HasValue && p.Value >= 25 ? Xp.Bad : Xp.Text));   // vermelho = seguranca ou ventoinha parada com potencia
                if (it.ForeColor != rc) it.ForeColor = rc;
            }
        }
    }
}
