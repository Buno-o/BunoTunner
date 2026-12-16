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
        public bool Boost;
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
                if (n.Contains("pump") || n.Contains("aio") || n.Contains("water") || n.Contains("liquid") || n.Contains("bomba")) return "Bomba/AIO";
                if (n.Contains("cpu") || n.Contains("proc")) return "CPU";
                if (n.Contains("chassis") || n.Contains("system") || n.Contains("sys") || n.Contains("case") || n.Contains("front") || n.Contains("rear") ||
                    n.Contains("top") || n.Contains("cha") || n.Contains("gabinete") || n.Contains("frontal") || n.Contains("traseira")) return "Gabinete";
                return "Outra";
            }
        }
        // minimo de seguranca: bomba de AIO nunca abaixo de 60%
        public int MinPct { get { string r = RoleName; return r == "GPU" ? 0 : (r == "Bomba/AIO" ? 60 : 20); } }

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
            if (Gpu != null) return Gpu.SetFan(pct, out msg);
            if (Ctl != null && Ctl.Control != null)
            {
                try { Ctl.Control.SetSoftware(pct); msg = "OK: " + pct + "%"; return true; }
                catch (Exception ex) { msg = ex.Message; return false; }
            }
            msg = "Esta ventoinha e somente leitura."; return false;
        }
        public bool Auto(out string msg)
        {
            if (Gpu != null) return Gpu.SetFanAuto(out msg);
            if (Ctl != null && Ctl.Control != null)
            {
                try { Ctl.Control.SetDefault(); msg = "OK: automático"; return true; }
                catch (Exception ex) { msg = ex.Message; return false; }
            }
            msg = "Esta ventoinha e somente leitura."; return false;
        }
    }

    static class FanHub
    {
        public static List<FanCh> All = new List<FanCh>();
        static bool built;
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
                FanCh c = new FanCh(); c.Gpu = g; c.Name = "Ventoinhas da GPU"; c.Origin = g.Name; c.Key = "gpu:" + g.Name;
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
        LTip tip = new LTip();

        public FanPage()
        {
            Size = new Size(676, 586); Dock = DockStyle.Fill;   // tamanho inicial = o da area da pagina, para os ancoramentos (Anchor) funcionarem
            SetStyle(ControlStyles.SupportsTransparentBackColor, true); BackColor = Color.Transparent;   // fundo transparente: aparece o fundo do tema (arte) na parte vazia de baixo
            AutoScroll = true;   // com o editor de curva aberto a pagina pode passar da altura da janela
            FanHub.Build();
            tip.InitialDelay = 300; tip.AutoPopDelay = 9000;
            BuildList(); BuildMode(); BuildApply(); BuildMenu();
            LoadUi();
            lv.SelectedIndexChanged += delegate { UpdateSel(); SyncModeToSel(); };
            UpdateSel();
        }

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
            // curvas continuam valendo ao abrir o programa (so enquanto ele estiver aberto)
            foreach (FanCh c in FanHub.All)
                if (c.Controllable && Settings.Get("fan.mode." + c.Key, "") == "2")
                {
                    FanCurve f = FanCurve.Load(Settings.Get("fan.curve." + c.Key, ""));
                    if (f != null) { c.Mode = 2; c.Curve = f; c.CurOut = -1; }
                }
            txSafe.Box.Leave += delegate { int t = Math.Max(60, Math.Min(100, UI.Int(txSafe, 85))); txSafe.Text = t.ToString(); Settings.Set("fan.ui.safet", t.ToString()); };
        }

        void UpdateSel()
        {
            int n = 0, tot = 0;
            foreach (FanCh c in FanHub.All) if (c.Controllable) tot++;
            foreach (ListViewItem it in lv.SelectedItems) { FanCh c = it.Tag as FanCh; if (c != null && c.Controllable) n++; }
            lblSel.Text = n + Lang.Pick(" de ", " of ") + tot + Lang.Pick(" controláveis selecionadas", " controllable selected");
            lblSel.ForeColor = n > 0 ? Xp.GroupText : Xp.Dim;
        }

        public void SetGpu(Gpu g) { }   // v1.58: a GPU guardada aqui nunca era usada; a chamada fica para a pagina continuar igual

        void BuildList()
        {
            XpGroup g = new XpGroup(); gList = g; g.Title = "Ventoinhas detectadas (Ctrl/Shift = várias)"; g.SetBounds(0, 0, 676, 286); g.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            ((XpList)lv).AutoFit = true; ((XpList)lv).SelfLayout = true; ((XpList)lv).Fitted += delegate { Relayout(); }; lv.SetBounds(10, 54, 656, 188); lv.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right; lv.View = View.Details; lv.FullRowSelect = true; lv.GridLines = true;
            lv.MultiSelect = true; lv.HideSelection = false; lv.BackColor = Xp.EditBg; lv.Font = Xp.Ui;
            lv.Columns.Add("Ventoinha", 150); lv.Columns.Add("Tipo", 80); lv.Columns.Add("Origem", 226); lv.Columns.Add("RPM", 60);
            lv.Columns.Add("%", 50); lv.Columns.Add("Modo", 86); lv.ShowItemToolTips = true;
            UI.DoubleBuffer(lv);
            g.Controls.Add(lv);
            foreach (FanCh c in FanHub.All)
            {
                ListViewItem it = new ListViewItem(new string[] { c.Display, c.Controllable ? c.RoleName : c.RoleName + " (só leitura)", c.Origin, "-", "-", "-" });
                it.Tag = c;
                if (!c.Controllable) it.ForeColor = Xp.Dim;
                lv.Items.Add(it); items[c] = it;
            }
            if (FanHub.All.Count == 0)
                lv.Items.Add(new ListViewItem(new string[] { "Nenhuma ventoinha encontrada", "", "A placa-mãe pode não expor as ventoinhas ao Windows", "", "", "" }));
            lblSel = UI.Lbl(g, "", 10, 27, Xp.UiBold, Xp.Dim); lblSel.AutoSize = false; lblSel.SetBounds(10, 27, 400, 18); lblSel.Visible = false;
            lv.DoubleClick += delegate { Rename(); };
            lv.KeyDown += delegate(object o, KeyEventArgs e) { if (e.Control && e.KeyCode == Keys.A) { foreach (ListViewItem x in lv.Items) x.Selected = true; e.Handled = true; } else if (e.KeyCode == Keys.F2) { Rename(); e.Handled = true; } };
            XpButton bId = UI.Btn(g, "Identificar", 420, 22, 100, delegate { Identify(); }); bId.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            XpButton bAuto = UI.Btn(g, "Tudo automático", 526, 22, 140, delegate { AllAuto(); }); bAuto.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            Label h = UI.Lbl(g, "Identificar = liga as selecionadas a 100% por 5 s para você descobrir qual é qual.  Botão direito na lista: selecionar por tipo (CPU, bombas, gabinete) ou renomear (inclua CPU, Bomba ou Gabinete no nome).", 10, 248, Xp.Ui, Xp.Dim);
            lblHint = h; h.Visible = false; h.AutoSize = false; h.SetBounds(10, 248, 656, 32);
            tip.SetToolTip(lv, "Identificar = liga as selecionadas a 100% por 5 s para você descobrir qual é qual. Botão direito: selecionar por tipo ou renomear. RPM = giros por minuto. % = potência enviada. \"só leitura\" = a placa-mãe não permite controle por software. Atalhos: Ctrl+A seleciona tudo; F2 ou duplo clique renomeia.");
            Controls.Add(g);
        }

        void BuildMenu()
        {
            ContextMenuStrip m = new ContextMenuStrip(); m.RenderMode = ToolStripRenderMode.System;
            m.Items.Add("Selecionar todas", null, delegate { foreach (ListViewItem x in lv.Items) x.Selected = true; });
            m.Items.Add("Selecionar só as controláveis", null, delegate
            {
                foreach (ListViewItem x in lv.Items) { FanCh f = x.Tag as FanCh; x.Selected = f != null && f.Controllable; }
            });
            m.Items.Add("Inverter seleção", null, delegate { foreach (ListViewItem x in lv.Items) x.Selected = !x.Selected; });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Selecionar: CPU", null, delegate { SelectRole("CPU"); });
            m.Items.Add("Selecionar: bombas / AIO", null, delegate { SelectRole("Bomba/AIO"); });
            m.Items.Add("Selecionar: gabinete", null, delegate { SelectRole("Gabinete"); });
            m.Items.Add("Selecionar: GPU", null, delegate { SelectRole("GPU"); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Renomear...", null, delegate { Rename(); });
            m.Items.Add("Identificar (100% por 5 s)", null, delegate { Identify(); });
            Lang.Menu(m); lv.ContextMenuStrip = m;
        }

        XpOption optCurve; Panel pnlManual, pnlCurve; FanCurveEditor ed; ComboBox cbSrc; XpText txHyst, txUp, txDown; bool curveLoading;

        void BuildMode()
        {
            XpGroup g = new XpGroup(); g.Title = "Modo das selecionadas"; g.SetBounds(0, 292, 676, 166); g.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right; gMode = g;
            optAuto = UI.Opt(g, "Automático", 14, 22, 110, true);
            optManual = UI.Opt(g, "Fixo", 130, 22, 80, true);
            optCurve = UI.Opt(g, "Curva", 216, 22, 90, true);
            tip.SetToolTip(optAuto, "A placa-mãe ou o driver decide.");
            tip.SetToolTip(optManual, "Velocidade sempre igual.");
            tip.SetToolTip(optCurve, "Velocidade pela temperatura.");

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
            UI.Lbl(m, "RPM alvo:", 12, 54);
            txRpm = UI.Txt(m, 74, 50, 60, "1200");
            txRpm.Box.KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) ByRpm(); };
            XpButton bRpm = UI.Btn(m, "Definir por RPM", 144, 48, 112, delegate { ByRpm(); });
            tip.SetToolTip(bRpm, "Use \"Identificar\" antes para medir o RPM máximo.");

            // ---- curva ----
            pnlCurve = new Panel(); pnlCurve.BackColor = Color.Transparent; pnlCurve.SetBounds(2, 44, 670, 214); pnlCurve.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right; pnlCurve.Visible = false; g.Controls.Add(pnlCurve);
            Panel c = pnlCurve;
            ed = new FanCurveEditor(); ed.SetBounds(10, 2, 440, 188); c.Controls.Add(ed);
            UI.Lbl(c, "Arraste os pontos  ·  duplo clique adiciona  ·  botão direito remove", 10, 194, Xp.Ui, Xp.Dim);
            int rx = 462;
            UI.Lbl(c, "Sensor:", rx, 6, Xp.UiBold);
            cbSrc = new ComboBox(); cbSrc.DropDownStyle = ComboBoxStyle.DropDownList; cbSrc.Font = Xp.Ui; cbSrc.SetBounds(rx, 24, 196, 22); cbSrc.DropDownWidth = 300; c.Controls.Add(cbSrc);
            FillSrc();
            UI.Lbl(c, "Histerese", rx, 60); txHyst = UI.Txt(c, rx + 92, 56, 40, "3"); UI.Lbl(c, "\u00B0C", rx + 136, 60);
            UI.Lbl(c, "Subida", rx, 86); txUp = UI.Txt(c, rx + 92, 82, 40, "2"); UI.Lbl(c, "s", rx + 136, 86);
            UI.Lbl(c, "Descida", rx, 112); txDown = UI.Txt(c, rx + 92, 108, 40, "6"); UI.Lbl(c, "s", rx + 136, 112);
            tip.SetToolTip(txHyst, "Só reduz a velocidade quando a temperatura cair isso abaixo do pico. Evita o sobe e desce.");
            tip.SetToolTip(txUp, "Tempo para ir de 0 a 100%.");
            tip.SetToolTip(txDown, "Tempo para ir de 100 a 0%.");
            string[] pn = { "Silenciosa", "Equilibrada", "Desempenho" };
            for (int k = 0; k < 3; k++)
            {
                int kk = k;
                UI.Btn(c, pn[k], rx, 140 + k * 26, 120, delegate { FanCurve f = FanCurve.Preset(kk); ReadCurveFields(f); ed.Curve = f; ed.Invalidate(); CurveEdited(); }).Height = 24;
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
            curveLoading = true;
            cbSrc.Items.Clear();
            cbSrc.Items.Add(new SrcItem("auto", Lang.T("Automático (CPU ou GPU)")));
            cbSrc.Items.Add(new SrcItem("cpu", "CPU"));
            cbSrc.Items.Add(new SrcItem("gpu", "GPU"));
            cbSrc.Items.Add(new SrcItem("max", Lang.T("Maior entre CPU e GPU")));
            try
            {
                foreach (Sn x in SensorHub.PcSensors)
                    if (x.IsRealTemp && x.Area != "CPU") cbSrc.Items.Add(new SrcItem("sn:" + x.Key, x.Name + "  (" + Lang.T(x.Area) + ")"));
            }
            catch (Exception) { }
            cbSrc.SelectedIndex = 0;
            curveLoading = false;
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
            int si = 0; for (int i = 0; i < cbSrc.Items.Count; i++) if (((SrcItem)cbSrc.Items[i]).Key == f.Src) si = i;
            cbSrc.SelectedIndex = si;
            curveLoading = false;
        }

        // edicao da curva: se as selecionadas ja estao em curva, aplica na hora
        void CurveEdited()
        {
            if (curveLoading) return;
            Settings.Set("fan.curve.last", ed.Curve.Save());
            List<FanCh> sel = Selected(); int n = 0;
            foreach (FanCh c in sel) if (c.Mode == 2) { SetCurve(c, ed.Curve.Clone()); n++; }
            if (n > 0) Msg(Lang.T("Curva atualizada em") + " " + n + " " + Lang.T("ventoinha(s)."), false);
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
                case "cpu": return SensorHub.CpuTemp();
                case "gpu": { Gpu g = c.Gpu ?? (SensorHub.Gpus.Count > 0 ? SensorHub.Gpus[0] : null); int? t = g == null ? null : g.Temp(); return t.HasValue ? (float?)t.Value : null; }
                case "max":
                    {
                        float? a = SensorHub.CpuTemp(); Gpu g = c.Gpu ?? (SensorHub.Gpus.Count > 0 ? SensorHub.Gpus[0] : null); int? b = g == null ? null : g.Temp();
                        if (!a.HasValue) return b.HasValue ? (float?)b.Value : null;
                        return b.HasValue ? Math.Max(a.Value, b.Value) : a.Value;
                    }
            }
            if (src.StartsWith("sn:"))
            {
                string k = src.Substring(3);
                foreach (Sn x in SensorHub.PcSensors) if (x.Key == k) return x.Last;
                foreach (Sn x in SensorHub.GpuSensors) if (x.Key == k) return x.Last;
                return null;
            }
            return TempOf(c);
        }

        void BuildApply()
        {
            XpGroup g = new XpGroup(); g.Title = "Aplicar"; g.SetBounds(0, 464, 676, 80); g.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right; gApply = g;
            UI.Btn(g, "Aplicar nas selecionadas", 10, 20, 170, delegate { ApplySel(); }).Height = 26;
            chkSafe = UI.Opt(g, "Segurança: forcar 100% se a temperatura passar de", 10, 54, 320, false); chkSafe.Checked = true;
            txSafe = UI.Txt(g, 336, 51, 40, "85"); UI.Lbl(g, "\u00B0C", 380, 55);
            chkRestore = UI.Opt(g, "Voltar tudo ao automático ao fechar", 420, 54, 250, false); chkRestore.Checked = true;
            tip.SetToolTip(chkSafe, "Se esquentar demais, as ventoinhas vão a 100% mesmo no modo manual.");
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
            Msg(n > 0 ? n + " ventoinha(s) do tipo \"" + role + "\" selecionada(s)." : "Nenhuma ventoinha controlável do tipo \"" + role + "\" (renomeie as suas para classificar).", n == 0);
        }

        void Rename()
        {
            if (lv.SelectedItems.Count == 0) { Msg("Selecione uma ventoinha para renomear.", true); return; }
            ListViewItem it = lv.SelectedItems[0]; FanCh c = it.Tag as FanCh;
            if (c == null) return;
            string r = PromptForm.Ask(FindForm(), "Renomear ventoinha", "Nome (inclua CPU, Bomba ou Gabinete para definir o tipo):", c.Display);
            if (r == null) return;
            c.Custom = (r == c.Name) ? "" : r;
            Settings.Set("fan.name." + c.Key, c.Custom);
            it.Text = c.Display; it.SubItems[1].Text = Lang.T(c.Controllable ? c.RoleName : c.RoleName + " (só leitura)");
        }

        void ApplySel()
        {
            List<FanCh> sel = Selected();
            if (sel.Count == 0) { Msg("Selecione na lista pelo menos uma ventoinha controlável.", true); return; }
            int ok = 0; string last = "";
            foreach (FanCh c in sel)
            {
                c.Boost = false; c.Last = -1;
                string m;
                if (optCurve.Checked) { ReadCurveFields(ed.Curve); SetCurve(c, ed.Curve.Clone()); c.CurOut = -1; ok++; last = ""; continue; }
                Settings.Set("fan.mode." + c.Key, "");
                if (optAuto.Checked) { c.Mode = 0; if (c.Auto(out m)) ok++; last = m; }
                else
                {
                    c.Mode = 1; c.Manual = sl.Value;
                    if (c.Set(c.Manual, out m)) { ok++; c.Last = Math.Max(c.MinPct, c.Manual); }
                    last = m;
                }
            }
            Msg(ok + Lang.Pick(" de ", " of ") + sel.Count + " ventoinha(s) aplicada(s). " + last, ok == 0);
        }

        void ByRpm()
        {
            int target = UI.Int(txRpm, 0), ok = 0, nomax = 0;
            foreach (FanCh c in Selected())
            {
                if (c.RpmMax <= 0) { nomax++; continue; }
                int pct = (int)Math.Round(target * 100.0 / c.RpmMax);
                c.Mode = 1; c.Manual = Math.Max(c.MinPct, Math.Min(100, pct)); c.Last = -1; c.Boost = false;
                string m; c.Set(c.Manual, out m); ok++;
            }
            if (ok > 0) optManual.Checked = true;
            Msg(ok + " ajustada(s)." + (nomax > 0 ? " " + nomax + " sem RPM máximo medido: use \"Identificar\" antes." : ""), ok == 0);
        }

        void Identify()
        {
            List<FanCh> sel = Selected();
            if (sel.Count == 0) { Msg("Selecione pelo menos uma ventoinha controlável.", true); return; }
            foreach (FanCh c in sel) { string m; c.Set(100, out m); if (!identList.Contains(c)) identList.Add(c); }
            identUntil = DateTime.UtcNow.AddSeconds(5);
            Msg("Selecionadas a 100% por 5 s. Veja/ouça qual acelerou e acompanhe o RPM na lista.", false);
        }

        void AllAuto()
        {
            foreach (FanCh c in FanHub.All) if (c.Controllable) { c.Mode = 0; c.Boost = false; Settings.Set("fan.mode." + c.Key, ""); string m; c.Auto(out m); }
            optAuto.Checked = true;
            Msg("Todas as ventoinhas voltaram ao automático.", false);
        }

        public void RestoreAll()
        {
            if (chkRestore == null || !chkRestore.Checked) return;
            foreach (FanCh c in FanHub.All) if (c.Controllable) { string m; try { c.Auto(out m); } catch (Exception) { } }
        }

        float? TempOf(FanCh c)
        {
            if (c.Gpu != null) { int? t = c.Gpu.Temp(); return t.HasValue ? (float?)t.Value : null; }
            return SensorHub.CpuTemp();
        }

        public void Tick(bool visible)
        {
            DateTime now = DateTime.UtcNow;
            if (identList.Count > 0 && now >= identUntil)
            {
                foreach (FanCh c in identList)
                {
                    int? r = c.RpmNow();
                    if (r.HasValue && r.Value > 0) c.RpmMax = r.Value;
                    string m;
                    if (c.Mode == 1) c.Set(c.Manual, out m); else if (c.Mode == 2) c.CurOut = -1; else c.Auto(out m);
                }
                identList.Clear();
                Msg("Identificação concluída: RPM máximo guardado (usado em \"Definir por RPM\").", false);
            }
            bool safeOn = chkSafe.Checked; int safeT = UI.Int(txSafe, 85);
            foreach (FanCh c in FanHub.All)
            {
                if (!c.Controllable || identList.Contains(c)) continue;
                if (c.Mode == 2 && c.Curve != null) { CurveTick(c, safeOn, safeT); continue; }
                if (c.Mode != 1) continue;
                float? t = TempOf(c);
                if (safeOn && t.HasValue && t.Value >= safeT)
                {
                    if (!c.Boost) { c.Boost = true; string m1; c.Set(100, out m1); Msg("SEGURANÇA: " + c.Display + Lang.Pick(" a 100% (", " at 100% (") + t.Value.ToString("0") + " \u00B0C).", true); }
                    continue;
                }
                if (c.Boost) { if (t.HasValue && t.Value < safeT - 5) { c.Boost = false; c.Last = -1; } else continue; }
                if (c.Last < 0 || Math.Abs(c.Manual - c.Last) >= 1)
                {
                    string m2; c.Set(c.Manual, out m2); c.Last = c.Manual;
                }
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
            if (!t.HasValue) return;   // sem leitura: mantem a ultima velocidade
            if (safeOn && t.Value >= safeT)
            {
                if (!c.Boost) { c.Boost = true; string m1; c.Set(100, out m1); c.CurOut = 100; Msg("SEGURANÇA: " + c.Display + Lang.Pick(" a 100% (", " at 100% (") + t.Value.ToString("0") + " \u00B0C).", true); }
                return;
            }
            if (c.Boost) { if (t.Value < safeT - 5) c.Boost = false; else return; }
            if (float.IsNaN(c.TRef) || t.Value >= c.TRef) c.TRef = t.Value;
            else if (c.TRef - t.Value > c.Curve.Hyst) c.TRef = t.Value + c.Curve.Hyst;
            double target = Math.Max(c.MinPct, Math.Min(100, c.Curve.Eval(c.TRef)));
            double o = c.CurOut < 0 ? target : c.CurOut;
            if (target > o) o = c.Curve.Up <= 0 ? target : Math.Min(target, o + 100.0 / c.Curve.Up);
            else if (target < o) o = c.Curve.Down <= 0 ? target : Math.Max(target, o - 100.0 / c.Curve.Down);
            c.CurOut = o;
            int pct = (int)Math.Round(o);
            if (c.Last != pct) { string m2; if (c.Set(pct, out m2)) c.Last = pct; }
        }


        void UpdateUi()
        {
            foreach (KeyValuePair<FanCh, ListViewItem> kv in items)
            {
                FanCh c = kv.Key; ListViewItem it = kv.Value;
                int? r = c.RpmNow(), p = c.Pct();
                Util.SetSub(it, 3, r.HasValue ? r.Value.ToString() : "-");
                Util.SetSub(it, 4, p.HasValue ? p.Value + "%" : "-");
                Util.SetSub(it, 5, !c.Controllable ? "-" : (c.Boost ? "SEGURANÇA" : (c.Mode == 0 ? "Automático" : c.Mode == 2 ? "Curva" : "Fixo " + c.Manual + "%")));
                Color rc = !c.Controllable ? Xp.Dim : c.Boost ? Xp.Bad : (c.Mode != 0 ? Xp.GroupText : (r.HasValue && r.Value == 0 && p.HasValue && p.Value >= 25 ? Xp.Bad : Xp.Text));   // vermelho = seguranca ou ventoinha parada com potencia
                if (it.ForeColor != rc) it.ForeColor = rc;
            }
        }
    }
}
