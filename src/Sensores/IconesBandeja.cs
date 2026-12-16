// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  v1.66: icones de sensores na bandeja do Windows (o proprio BunoTunner desenha o numero, sem programa extra)
// =====================================================================
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace BunoTunner
{
    // um icone: qual sensor e como desenhar o numero
    class TrayIconDef
    {
        public string Key = "";                                   // Sn.Key do sensor
        public Color Fg = Color.White, Bg = Color.FromArgb(24, 24, 24);
        public bool Transp;                                       // fundo transparente
        public float? Lim1 = null, Lim2 = null;                   // "acima de" (na unidade escolhida para o sensor)
        public Color C1 = Color.FromArgb(255, 215, 0), C2 = Color.FromArgb(255, 64, 48);
        public string FontName = "Tahoma"; public bool Bold = true;

        public TrayIconDef Clone() { return (TrayIconDef)MemberwiseClone(); }
        static string Hx(Color c) { return c.ToArgb().ToString("X8"); }
        static Color Cx(string s, Color def) { int v; return int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v) ? Color.FromArgb(v) : def; }
        static string Fx(float? f) { return f.HasValue ? f.Value.ToString("0.###", CultureInfo.InvariantCulture) : ""; }
        static float? Fp(string s) { float f; return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out f) ? (float?)f : null; }
        // campos separados por virgula (nada de "~": o .ini usa "~|~" e "~=~" como separadores)
        public string Cfg()
        {
            string fn = Util.SemSep(FontName).Replace(",", " ").Trim();
            return string.Join(",", new string[] { Hx(Fg), Hx(Bg), Transp ? "1" : "0", Fx(Lim1), Hx(C1), Fx(Lim2), Hx(C2), fn, Bold ? "1" : "0" });
        }
        public static TrayIconDef Parse(string key, string cfg)
        {
            TrayIconDef d = new TrayIconDef(); d.Key = key ?? "";
            string[] p = (cfg ?? "").Split(',');
            if (p.Length >= 9)
            {
                d.Fg = Cx(p[0], d.Fg); d.Bg = Cx(p[1], d.Bg); d.Transp = p[2] == "1";
                d.Lim1 = Fp(p[3]); d.C1 = Cx(p[4], d.C1); d.Lim2 = Fp(p[5]); d.C2 = Cx(p[6], d.C2);
                if (p[7].Trim().Length > 0) d.FontName = p[7].Trim(); d.Bold = p[8] == "1";
            }
            return d;
        }
    }

    static class TrayIcons
    {
        public static List<TrayIconDef> Defs = new List<TrayIconDef>();
        public static bool On = true, HideMain;
        class Slot { public TrayIconDef D; public NotifyIcon N; public IntPtr H; public Icon Ic; public Sn S; public string Shown = "", Tip = ""; public int Col; }
        static readonly List<Slot> slots = new List<Slot>();
        static NotifyIcon mainTray; static ContextMenuStrip menu; static Action open; static Timer tm; static bool loaded, closed;
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

        public static void EnsureLoaded() { if (!loaded) Load(); }
        public static void Load()
        {
            loaded = true; Defs.Clear();
            On = Settings.Get("trayico.on", "1") == "1"; HideMain = Settings.Get("trayico.hide", "0") == "1";
            foreach (string e in Settings.Get("trayico.list", "").Split(new string[] { "~|~" }, StringSplitOptions.RemoveEmptyEntries))
            {
                int i = e.IndexOf("~=~"); if (i <= 0) continue;
                Defs.Add(TrayIconDef.Parse(e.Substring(0, i), e.Substring(i + 3)));
            }
        }
        public static void Save()
        {
            List<string> l = new List<string>();
            foreach (TrayIconDef d in Defs) l.Add(d.Key.Replace("~|~", "").Replace("~=~", "") + "~=~" + d.Cfg());
            Settings.Set("trayico.list", string.Join("~|~", l.ToArray()));
            Settings.Set("trayico.on", On ? "1" : "0"); Settings.Set("trayico.hide", HideMain ? "1" : "0");
        }
        // chamado pela janela principal depois de criar o icone normal da bandeja: os icones de sensor usam o mesmo menu e abrem o programa
        public static void Attach(NotifyIcon main, ContextMenuStrip cm, Action openApp)
        {
            mainTray = main; menu = cm; open = openApp;
            if (!loaded) Load();
            if (tm == null) { tm = new Timer(); tm.Interval = 1500; tm.Tick += delegate { try { Tick(); } catch (Exception) { } }; tm.Start(); }
            Apply();
        }
        // cria/atualiza os icones conforme Defs (reaproveita os que ja existem: o Windows guarda onde o usuario deixou cada um)
        public static void Apply()
        {
            if (closed || mainTray == null) return;
            int want = On ? Defs.Count : 0;
            while (slots.Count > want) { Slot s = slots[slots.Count - 1]; slots.RemoveAt(slots.Count - 1); Free(s); }
            for (int i = 0; i < want; i++)
            {
                Slot s;
                if (i < slots.Count) s = slots[i];
                else
                {
                    s = new Slot(); s.N = new NotifyIcon();
                    s.N.ContextMenuStrip = menu;
                    s.N.DoubleClick += delegate { if (open != null) open(); };
                    slots.Add(s);
                }
                if (s.D == null || s.D.Key != Defs[i].Key) s.S = null;
                s.D = Defs[i]; s.Shown = null; s.Tip = null;
            }
            try { Tick(); } catch (Exception) { }
            try { mainTray.Visible = !(On && HideMain && slots.Count > 0); } catch (Exception) { }
        }
        static void Free(Slot s)
        {
            try { s.N.Visible = false; s.N.Dispose(); } catch (Exception) { }
            if (s.Ic != null) { try { s.Ic.Dispose(); } catch (Exception) { } }
            if (s.H != IntPtr.Zero) { try { DestroyIcon(s.H); } catch (Exception) { } }
            s.Ic = null; s.H = IntPtr.Zero;
        }
        public static void Shutdown()
        {
            closed = true;
            if (tm != null) { tm.Stop(); tm.Dispose(); tm = null; }
            foreach (Slot s in slots) Free(s);
            slots.Clear();
        }

        public static Sn Find(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            foreach (Sn s in SensorHub.AllSensors.ToArray()) if (s.Key == key) return s;
            return null;
        }
        // numero sem unidade: 2 digitos normal, 3 digitos espremido; 1000 ou mais vira "1,4k"; abaixo de 10 com fracao (tensao) mostra 1 casa
        public static string Num(float v)
        {
            double a = Math.Abs(v);
            if (a >= 999.5) { double k = v / 1000.0; return (Math.Abs(k) < 9.95 ? k.ToString("0.0") : k.ToString("0")) + "k"; }
            if (a < 9.95 && Math.Abs(v - Math.Round(v)) >= 0.05) return v.ToString("0.0");
            return Math.Round(v).ToString("0");
        }
        public static Color ColorFor(TrayIconDef d, float? v)
        {
            if (v.HasValue && d.Lim2.HasValue && v.Value > d.Lim2.Value) return d.C2;
            if (v.HasValue && d.Lim1.HasValue && v.Value > d.Lim1.Value) return d.C1;
            return d.Fg;
        }
        // desenha o numero ocupando o icone inteiro (a fonte e espremida na horizontal quando nao cabe: 3 digitos ficam mais estreitos)
        public static Bitmap Render(TrayIconDef d, string txt, Color fg, int sz)
        {
            Bitmap b = new Bitmap(sz, sz, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.Clear(d.Transp ? Color.Transparent : d.Bg);
                g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                if (string.IsNullOrEmpty(txt)) return b;
                FontFamily ff = null;
                try { ff = new FontFamily(d.FontName); } catch (Exception) { }
                if (ff == null) try { ff = new FontFamily("Tahoma"); } catch (Exception) { ff = FontFamily.GenericSansSerif; }
                using (ff)
                using (GraphicsPath p = new GraphicsPath())
                using (GraphicsPath z = new GraphicsPath())
                {
                    FontStyle st = d.Bold && ff.IsStyleAvailable(FontStyle.Bold) ? FontStyle.Bold : FontStyle.Regular;
                    p.AddString(txt, ff, (int)st, 100f, PointF.Empty, StringFormat.GenericTypographic);
                    z.AddString("0", ff, (int)st, 100f, PointF.Empty, StringFormat.GenericTypographic);   // altura do digito: "-" e "," nao viram um bloco
                    RectangleF bb = p.GetBounds(), b0 = z.GetBounds();
                    if (bb.Width > 0 && b0.Height > 0)
                    {
                        float m = sz >= 20 ? 2f : 1f, th = sz - 2 * m, sy = th / b0.Height, sx = sy, room = sz - (txt.Length > 2 ? 0f : 1f);
                        if (bb.Width * sx > room) sx = room / bb.Width;
                        using (Matrix mx = new Matrix())
                        {
                            mx.Translate((sz - bb.Width * sx) / 2f, m);
                            mx.Scale(sx, sy);
                            mx.Translate(-bb.X, -b0.Y);
                            p.Transform(mx);
                        }
                        using (SolidBrush br = new SolidBrush(fg)) g.FillPath(br, p);
                    }
                }
            }
            return b;
        }
        static string Cut(string s, int n) { return s.Length <= n ? s : s.Substring(0, n); }

        static void Tick()
        {
            if (closed) return;
            int sz = 16;
            try { sz = Math.Max(16, Math.Min(32, SystemInformation.SmallIconSize.Width)); } catch (Exception) { }
            foreach (Slot s in slots)
            {
                if (s.S == null) s.S = Find(s.D.Key);   // sensores da fase 2 aparecem alguns segundos depois de abrir
                Sn sn = s.S;
                float? raw = sn != null ? sn.Last : null;
                float? v = raw.HasValue ? (float?)sn.Conv(raw.Value) : null;
                string txt = v.HasValue ? Num(v.Value) : "-";
                Color c = ColorFor(s.D, v);
                if (txt != s.Shown || c.ToArgb() != s.Col || s.H == IntPtr.Zero)
                {
                    using (Bitmap b = Render(s.D, txt, c, sz))
                    {
                        IntPtr h = b.GetHicon(); Icon ni = Icon.FromHandle(h);
                        try { s.N.Icon = ni; } catch (Exception) { }
                        // o Windows copia o icone: o anterior e liberado (DestroyIcon), senao cada troca vazava um handle
                        if (s.Ic != null) { try { s.Ic.Dispose(); } catch (Exception) { } }
                        if (s.H != IntPtr.Zero) { try { DestroyIcon(s.H); } catch (Exception) { } }
                        s.H = h; s.Ic = ni;
                    }
                    s.Shown = txt; s.Col = c.ToArgb();
                }
                // passar o mouse: nome + valor + min/max da sessao (o .NET 4 da erro com mais de 63 caracteres)
                string tip = sn == null ? Lang.T("Sensor não encontrado") : Cut(sn.Name, 34) + ": " + sn.Fmt(raw) + (sn.Seen ? "\n" + Lang.T("mín") + " " + sn.Fmt(sn.Min) + " / " + Lang.T("máx") + " " + sn.Fmt(sn.Max) : "");
                tip = Cut(tip, 63);
                if (tip != s.Tip) { try { s.N.Text = tip; } catch (Exception) { } s.Tip = tip; }
                if (!s.N.Visible) { try { s.N.Visible = true; } catch (Exception) { } }
            }
        }
    }

    // ---------- janela de configuracao (botao "Icones na bandeja..." da janela Sensores) ----------
    class TrayIconsForm : XpForm
    {
        static TrayIconsForm inst;
        public static void Open(IWin32Window owner)
        {
            if (inst != null && !inst.IsDisposed) { inst.BringToFront(); return; }
            inst = new TrayIconsForm();
            inst.Show(owner);
        }

        List<TrayIconDef> work = new List<TrayIconDef>();
        XpText txFind; ListBox lbAll, lbIco; XpOption chkOn, chkHide, chkTransp, chkBold;
        Label swFg, swBg, swC1, swC2; XpText txL1, txL2; ComboBox cbFont; PictureBox pvBig, pvReal; Label lblSel;
        List<Sn> shown = new List<Sn>(); bool filling;
        static readonly string[] Fonts = { "Tahoma", "Segoe UI", "Arial", "Verdana", "Consolas", "Calibri", "Trebuchet MS", "Arial Narrow", "Impact" };

        class SnItem { public Sn S; public override string ToString() { return S.Name + "  ·  " + Lang.T(S.Group) + "  (" + S.Fmt(S.Last) + ")"; } }

        TrayIconsForm()
        {
            Text = "Ícones na bandeja"; Size = new Size(660, 500); StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false;
            TrayIcons.EnsureLoaded();
            foreach (TrayIconDef d in TrayIcons.Defs) work.Add(d.Clone());

            Label info = UI.Lbl(this, "Cada sensor escolhido vira um ícone com o número na bandeja do Windows (perto do relógio). Atualiza a cada 1,5 s; passe o mouse no ícone para ver o nome, o valor e o mínimo/máximo.", 12, 38, Xp.Ui, Xp.Dim);
            info.AutoSize = false; info.SetBounds(12, 38, 636, 32);

            XpGroup gS = new XpGroup(); gS.Title = "Sensores"; gS.SetBounds(12, 74, 270, 316); Controls.Add(gS);
            UI.Lbl(gS, "Buscar:", 12, 28);
            txFind = UI.Txt(gS, 64, 24, 194, "");
            lbAll = new ListBox(); lbAll.SetBounds(12, 52, 246, 218); lbAll.Font = Xp.Ui; lbAll.IntegralHeight = false; lbAll.HorizontalScrollbar = true; gS.Controls.Add(lbAll);
            XpButton bAdd = UI.Btn(gS, "Adicionar →", 12, 278, 120, delegate { AddSel(); }); bAdd.Height = 26;
            lbAll.DoubleClick += delegate { AddSel(); };
            txFind.Box.TextChanged += delegate { FillAll(); };

            XpGroup gI = new XpGroup(); gI.Title = "Ícones na bandeja"; gI.SetBounds(290, 74, 358, 130); Controls.Add(gI);
            lbIco = new ListBox(); lbIco.SetBounds(12, 24, 244, 96); lbIco.Font = Xp.Ui; lbIco.IntegralHeight = false;
            lbIco.DrawMode = DrawMode.OwnerDrawFixed; lbIco.ItemHeight = 20; lbIco.DrawItem += DrawIco; gI.Controls.Add(lbIco);
            UI.Btn(gI, "Remover", 264, 24, 82, delegate { RemoveSel(); });
            UI.Btn(gI, "Subir", 264, 56, 82, delegate { MoveSel(-1); });
            UI.Btn(gI, "Descer", 264, 88, 82, delegate { MoveSel(1); });
            lbIco.SelectedIndexChanged += delegate { ShowSel(); };

            XpGroup gA = new XpGroup(); gA.Title = "Ícone selecionado"; gA.SetBounds(290, 210, 358, 180); Controls.Add(gA);
            lblSel = UI.Lbl(gA, "", 12, 22, Xp.UiBold, Xp.GroupText); lblSel.AutoSize = false; lblSel.SetBounds(12, 22, 262, 16); lblSel.Tag = "nolang";
            UI.Lbl(gA, "Cor do número:", 12, 46); swFg = Swatch(gA, 130, 42, delegate(TrayIconDef d, Color c) { d.Fg = c; }, delegate(TrayIconDef d) { return d.Fg; });
            UI.Lbl(gA, "Fundo:", 12, 72); swBg = Swatch(gA, 130, 68, delegate(TrayIconDef d, Color c) { d.Bg = c; }, delegate(TrayIconDef d) { return d.Bg; });
            chkTransp = UI.Opt(gA, "Transparente", 186, 70, 92, false);
            UI.Lbl(gA, "Limite 1: acima de", 12, 98); txL1 = UI.Txt(gA, 130, 94, 48, ""); swC1 = Swatch(gA, 186, 94, delegate(TrayIconDef d, Color c) { d.C1 = c; }, delegate(TrayIconDef d) { return d.C1; });
            UI.Lbl(gA, "Limite 2: acima de", 12, 124); txL2 = UI.Txt(gA, 130, 120, 48, ""); swC2 = Swatch(gA, 186, 120, delegate(TrayIconDef d, Color c) { d.C2 = c; }, delegate(TrayIconDef d) { return d.C2; });
            UI.Lbl(gA, "Fonte:", 12, 152);
            cbFont = new ComboBox(); cbFont.DropDownStyle = ComboBoxStyle.DropDownList; cbFont.Font = Xp.Ui; cbFont.SetBounds(62, 148, 130, 22); cbFont.Tag = "nolang";
            foreach (string f in Fonts) cbFont.Items.Add(f);
            gA.Controls.Add(cbFont);
            chkBold = UI.Opt(gA, "Negrito", 200, 150, 80, false);
            pvBig = new PictureBox(); pvBig.SetBounds(282, 22, 64, 64); pvBig.BorderStyle = BorderStyle.FixedSingle; pvBig.Paint += PaintBig; gA.Controls.Add(pvBig);
            pvReal = new PictureBox(); pvReal.SetBounds(306, 94, 18, 18); pvReal.Paint += PaintReal; gA.Controls.Add(pvReal);
            Label lr = UI.Lbl(gA, "tamanho real", 282, 116, new Font(Xp.Ui.FontFamily, 7.25f), Xp.Dim); lr.AutoSize = false; lr.SetBounds(270, 116, 86, 14); lr.TextAlign = ContentAlignment.MiddleCenter;
            chkTransp.CheckedChanged += delegate { if (filling) return; TrayIconDef d = Sel(); if (d != null) { d.Transp = chkTransp.Checked; Changed(); } };
            chkBold.CheckedChanged += delegate { if (filling) return; TrayIconDef d = Sel(); if (d != null) { d.Bold = chkBold.Checked; Changed(); } };
            cbFont.SelectedIndexChanged += delegate { if (filling) return; TrayIconDef d = Sel(); if (d != null && cbFont.SelectedItem != null) { d.FontName = (string)cbFont.SelectedItem; Changed(); } };
            txL1.Box.TextChanged += delegate { if (filling) return; TrayIconDef d = Sel(); if (d != null) { d.Lim1 = Lim(txL1.Text); Changed(); } };
            txL2.Box.TextChanged += delegate { if (filling) return; TrayIconDef d = Sel(); if (d != null) { d.Lim2 = Lim(txL2.Text); Changed(); } };

            chkOn = UI.Opt(this, "Mostrar ícones de sensores na bandeja", 12, 400, 420, false); chkOn.Checked = TrayIcons.On;
            chkHide = UI.Opt(this, "Esconder o ícone normal do BunoTunner enquanto houver ícones de sensor", 12, 424, 440, false); chkHide.Checked = TrayIcons.HideMain;
            XpButton bOk = UI.Btn(this, "OK", 458, 452, 90, delegate { Commit(); }); bOk.Height = 26;
            XpButton bNo = UI.Btn(this, "Cancelar", 558, 452, 90, delegate { Close(); }); bNo.Height = 26;
            KeyPreview = true; KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };
            Timer t = new Timer(); t.Interval = 1500; t.Tick += delegate { try { lbAll.Invalidate(); pvBig.Invalidate(); pvReal.Invalidate(); lbIco.Invalidate(); } catch (Exception) { } }; t.Start();
            FormClosed += delegate { t.Stop(); t.Dispose(); };
            FillAll(); FillIco();
            if (lbIco.Items.Count > 0) lbIco.SelectedIndex = 0; else ShowSel();
        }
        static float? Lim(string t) { float f; t = (t ?? "").Trim().Replace(',', '.'); return float.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out f) ? (float?)f : null; }
        static string LimTxt(float? f) { return f.HasValue ? f.Value.ToString("0.##") : ""; }

        Label Swatch(Control p, int x, int y, Action<TrayIconDef, Color> set, Func<TrayIconDef, Color> get)
        {
            Label l = new Label(); l.SetBounds(x, y, 48, 22); l.BorderStyle = BorderStyle.FixedSingle; l.Cursor = Cursors.Hand; l.Tag = "nolang"; l.Text = "";
            l.Click += delegate
            {
                TrayIconDef d = Sel(); if (d == null) return;
                using (ColorDialog cd = new ColorDialog())
                {
                    cd.FullOpen = true; cd.Color = get(d);
                    if (cd.ShowDialog(this) != DialogResult.OK) return;
                    set(d, cd.Color); l.BackColor = cd.Color; Changed();
                }
            };
            p.Controls.Add(l);
            return l;
        }

        TrayIconDef Sel() { int i = lbIco.SelectedIndex; return i >= 0 && i < work.Count ? work[i] : null; }
        void FillAll()
        {
            string q = txFind.Text.Trim().ToLower();
            string[] words = q.Length == 0 ? new string[0] : q.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            lbAll.BeginUpdate(); lbAll.Items.Clear(); shown.Clear();
            foreach (Sn s in SensorHub.AllSensors.ToArray())
            {
                if (!s.Seen && !s.Last.HasValue) continue;
                string hay = (s.Name + " " + s.Group + " " + Lang.T(s.Group)).ToLower(); bool ok = true;
                foreach (string w in words) if (hay.IndexOf(w) < 0) { ok = false; break; }
                if (!ok) continue;
                SnItem it = new SnItem(); it.S = s; lbAll.Items.Add(it); shown.Add(s);
            }
            lbAll.EndUpdate();
        }
        void FillIco()
        {
            int sel = lbIco.SelectedIndex;
            lbIco.BeginUpdate(); lbIco.Items.Clear();
            foreach (TrayIconDef d in work) { Sn s = TrayIcons.Find(d.Key); lbIco.Items.Add(s != null ? s.Name : d.Key); }
            lbIco.EndUpdate();
            if (sel >= 0 && sel < lbIco.Items.Count) lbIco.SelectedIndex = sel;
        }
        void AddSel()
        {
            SnItem it = lbAll.SelectedItem as SnItem; if (it == null) return;
            TrayIconDef d = new TrayIconDef(); d.Key = it.S.Key;
            // padrao conforme o tipo: temperatura com limites 75/85; o resto so o numero
            if (it.S.Type == "Temperature") { d.Lim1 = it.S.Conv(75f); d.Lim2 = it.S.Conv(85f); }
            work.Add(d); FillIco(); lbIco.SelectedIndex = work.Count - 1;
        }
        void RemoveSel() { int i = lbIco.SelectedIndex; if (i < 0 || i >= work.Count) return; work.RemoveAt(i); FillIco(); if (work.Count > 0) lbIco.SelectedIndex = Math.Min(i, work.Count - 1); else ShowSel(); }
        void MoveSel(int dir)
        {
            int i = lbIco.SelectedIndex, j = i + dir; if (i < 0 || j < 0 || j >= work.Count) return;
            TrayIconDef t = work[i]; work[i] = work[j]; work[j] = t; FillIco(); lbIco.SelectedIndex = j;
        }
        void ShowSel()
        {
            TrayIconDef d = Sel(); filling = true;
            try
            {
                bool on = d != null;
                foreach (Control c in new Control[] { swFg, swBg, swC1, swC2, txL1, txL2, cbFont, chkTransp, chkBold }) c.Enabled = on;
                if (!on) { lblSel.Text = Lang.T("Escolha um sensor à esquerda e clique em Adicionar."); pvBig.Invalidate(); pvReal.Invalidate(); return; }
                Sn s = TrayIcons.Find(d.Key); lblSel.Text = s != null ? s.Name + " (" + s.UName + ")" : d.Key;
                swFg.BackColor = d.Fg; swBg.BackColor = d.Bg; swC1.BackColor = d.C1; swC2.BackColor = d.C2;
                chkTransp.Checked = d.Transp; chkBold.Checked = d.Bold;
                txL1.Text = LimTxt(d.Lim1); txL2.Text = LimTxt(d.Lim2);
                int fi = Array.IndexOf(Fonts, d.FontName); if (fi < 0) { cbFont.Items.Add(d.FontName); fi = cbFont.Items.Count - 1; } cbFont.SelectedIndex = fi;
            }
            finally { filling = false; }
            pvBig.Invalidate(); pvReal.Invalidate();
        }
        void Changed() { pvBig.Invalidate(); pvReal.Invalidate(); lbIco.Invalidate(); }

        // valor atual do sensor (ou 88 se ainda nao tem leitura) para a previa
        static void Preview(TrayIconDef d, out string txt, out Color c)
        {
            Sn s = TrayIcons.Find(d.Key);
            float? v = s != null && s.Last.HasValue ? (float?)s.Conv(s.Last.Value) : null;
            txt = v.HasValue ? TrayIcons.Num(v.Value) : "88"; c = TrayIcons.ColorFor(d, v);
        }
        static void Checker(Graphics g, Rectangle r)
        {
            // xadrez para mostrar o fundo transparente
            using (SolidBrush a = new SolidBrush(Color.FromArgb(200, 200, 200)), b = new SolidBrush(Color.FromArgb(150, 150, 150)))
                for (int y = r.Y; y < r.Bottom; y += 8) for (int x = r.X; x < r.Right; x += 8) g.FillRectangle(((x - r.X) / 8 + (y - r.Y) / 8) % 2 == 0 ? a : b, x, y, Math.Min(8, r.Right - x), Math.Min(8, r.Bottom - y));
        }
        void PaintBig(object o, PaintEventArgs e)
        {
            TrayIconDef d = Sel(); Rectangle r = pvBig.ClientRectangle;
            Checker(e.Graphics, r);
            if (d == null) return;
            string txt; Color c; Preview(d, out txt, out c);
            using (Bitmap b = TrayIcons.Render(d, txt, c, 16))
            {
                e.Graphics.InterpolationMode = InterpolationMode.NearestNeighbor; e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
                e.Graphics.DrawImage(b, new Rectangle(0, 0, r.Width, r.Height));
            }
        }
        void PaintReal(object o, PaintEventArgs e)
        {
            TrayIconDef d = Sel(); Rectangle r = pvReal.ClientRectangle;
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(32, 32, 36))) e.Graphics.FillRectangle(tb, r);   // como a barra de tarefas escura
            if (d == null) return;
            string txt; Color c; Preview(d, out txt, out c);
            using (Bitmap b = TrayIcons.Render(d, txt, c, 16)) e.Graphics.DrawImageUnscaled(b, (r.Width - 16) / 2, (r.Height - 16) / 2);
        }
        void DrawIco(object o, DrawItemEventArgs e)
        {
            e.DrawBackground();
            if (e.Index < 0 || e.Index >= work.Count) return;
            TrayIconDef d = work[e.Index];
            string txt; Color c; Preview(d, out txt, out c);
            Rectangle ir = new Rectangle(e.Bounds.X + 2, e.Bounds.Y + 2, 16, 16);
            if (d.Transp) using (SolidBrush tb = new SolidBrush(Color.FromArgb(32, 32, 36))) e.Graphics.FillRectangle(tb, ir);
            using (Bitmap b = TrayIcons.Render(d, txt, c, 16)) e.Graphics.DrawImageUnscaled(b, ir.X, ir.Y);
            Color fc = (e.State & DrawItemState.Selected) != 0 ? SystemColors.HighlightText : lbIco.ForeColor;
            TextRenderer.DrawText(e.Graphics, Convert.ToString(lbIco.Items[e.Index]), e.Font, new Rectangle(e.Bounds.X + 24, e.Bounds.Y, e.Bounds.Width - 26, e.Bounds.Height), fc, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        void Commit()
        {
            bool before = TrayIcons.On && TrayIcons.Defs.Count > 0;
            TrayIcons.Defs = work; TrayIcons.On = chkOn.Checked; TrayIcons.HideMain = chkHide.Checked;
            TrayIcons.Save(); TrayIcons.Apply();
            bool now = TrayIcons.On && TrayIcons.Defs.Count > 0;
            Close();
            // aviso unico: no Windows 11 icone novo da bandeja fica escondido na setinha "^"
            if (now && !before && Settings.Get("trayico.told", "0") != "1")
            {
                Settings.Set("trayico.told", "1");
                Dlg.Show("No Windows 11, ícone novo da bandeja fica escondido na setinha \"^\" perto do relógio. Para ver sempre, arraste cada ícone da setinha para a barra de tarefas (ou ligue em Configurações > Personalização > Barra de tarefas > Outros ícones da bandeja do sistema).", "BunoTunner", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
    }
}
