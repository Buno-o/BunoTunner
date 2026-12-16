// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  v1.66: icones de sensores na bandeja do Windows (o proprio BunoTunner desenha o numero, sem programa extra)
//  v1.67: janela de escolher sensor refeita (maior, redimensionavel, lista igual a da janela Sensores); so fontes instaladas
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
            loaded = true;
            On = Settings.Get("trayico.on", "1") == "1"; HideMain = Settings.Get("trayico.hide", "0") == "1";
            Defs = Saved();
        }
        // v1.67: a lista como esta no .ini (o relatorio so le, sem mexer nos icones)
        public static List<TrayIconDef> Saved()
        {
            List<TrayIconDef> l = new List<TrayIconDef>();
            foreach (string e in Settings.Get("trayico.list", "").Split(new string[] { "~|~" }, StringSplitOptions.RemoveEmptyEntries))
            {
                int i = e.IndexOf("~=~"); if (i <= 0) continue;
                l.Add(TrayIconDef.Parse(e.Substring(0, i), e.Substring(i + 3)));
            }
            return l;
        }
        // v1.67: sensor salvo que nao existe mais (ou ainda nao apareceu): mostra o nome legivel e nao a chave interna "grupo~:~nome"
        public static string KeyName(string key) { return (key ?? "").Replace("~:~", " / "); }
        public static string Missing(string key) { return KeyName(key) + " " + Lang.T("(não encontrado)"); }
        // so o nome do sensor (lista estreita e titulo); o grupo vai na linha de baixo / na dica
        public static string MissingName(string key) { key = key ?? ""; int i = key.IndexOf("~:~"); return (i >= 0 ? key.Substring(i + 3) : key) + " " + Lang.T("(não encontrado)"); }
        public static string MissingGroup(string key) { key = key ?? ""; int i = key.IndexOf("~:~"); return i >= 0 ? key.Substring(0, i) : ""; }

        // v1.67: so as fontes instaladas (a lista fixa tinha "Arial Narrow", que nao vem com o Windows: cada desenho dava excecao e caia na
        // Tahoma sem avisar) e a FontFamily fica guardada em vez de ser criada a cada desenho
        static string[] fontNames;
        static readonly Dictionary<string, FontFamily> fams = new Dictionary<string, FontFamily>(StringComparer.OrdinalIgnoreCase);
        public static string[] InstalledFonts()
        {
            lock (fams)
            {
                if (fontNames != null) return fontNames;
                List<string> l = new List<string>();
                try
                {
                    using (InstalledFontCollection c = new InstalledFontCollection())
                        foreach (FontFamily f in c.Families)
                        {
                            try { if (!string.IsNullOrEmpty(f.Name) && f.IsStyleAvailable(FontStyle.Regular) && !l.Contains(f.Name)) l.Add(f.Name); }
                            catch (Exception) { }
                        }
                }
                catch (Exception) { }
                l.Sort(StringComparer.OrdinalIgnoreCase);
                fontNames = l.ToArray();
                return fontNames;
            }
        }
        public static bool FontOk(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string[] all = InstalledFonts();
            if (all.Length == 0) return true;   // nao deu para ler a lista do Windows: tenta a fonte direto, como antes
            foreach (string f in all) if (string.Equals(f, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
        static FontFamily Family(string name)
        {
            lock (fams)
            {
                FontFamily ff;
                if (fams.TryGetValue(name ?? "", out ff)) return ff;
                ff = null;
                if (FontOk(name)) { try { ff = new FontFamily(name); } catch (Exception) { } }
                if (ff == null && !string.Equals(name, "Tahoma", StringComparison.OrdinalIgnoreCase)) ff = Family("Tahoma");
                if (ff == null) ff = FontFamily.GenericSansSerif;
                fams[name ?? ""] = ff;
                return ff;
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
                FontFamily ff = Family(d.FontName);   // v1.67: guardada (nao e liberada aqui)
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
                string tip = sn == null ? Cut(KeyName(s.D.Key), 44) + "\n" + Lang.T("(não encontrado)") :Cut(sn.Name, 34) + ": " + sn.Fmt(raw) + (sn.Seen ? "\n" + Lang.T("mín") + " " + sn.Fmt(sn.Min) + " / " + Lang.T("máx") + " " + sn.Fmt(sn.Max) : "");
                tip = Cut(tip, 63);
                if (tip != s.Tip) { try { s.N.Text = tip; } catch (Exception) { } s.Tip = tip; }
                if (!s.N.Visible) { try { s.N.Visible = true; } catch (Exception) { } }
            }
        }
    }

    // ---------- janela de configuracao (botao "Icones na bandeja..." da janela Sensores) ----------
    // v1.67: refeita conforme o molde aprovado. A esquerda era uma ListBox de 246 px montada so ao abrir (sem os sensores que chegam
    // depois, nome cortado, sem tipo nem grupo). Agora: janela maior e redimensionavel; lista com categorias, tipo (Temperatura primeiro),
    // busca sem acento, grupos por aparelho, valor ao vivo, e que acompanha o SensorHub como a janela Sensores (FollowHub).
    // A parte da direita (aparencia do numero) continua a mesma, com miniatura e valor ao vivo na lista de icones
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
        // esquerda: escolher sensor
        ListBox lbCat; ComboBox cbType; XpText txFind; XpOption chkNoRead, chkUsed; XpList lv; Label lblStat;
        List<Sn> list = new List<Sn>();
        readonly Dictionary<Sn, ListViewItem> itemOf = new Dictionary<Sn, ListViewItem>();
        List<int> catMap = new List<int>();
        int hubSeen = -1, lastSeen = -1, nShown, nTotal; bool loading, catBusy, dblBlock;
        // direita: icones escolhidos e aparencia
        XpList li; ImageList pil;
        readonly List<Bitmap> chips = new List<Bitmap>(); readonly List<string> chipSig = new List<string>();
        XpOption chkOn, chkHide, chkTransp, chkBold;
        Label swFg, swBg, swC1, swC2; XpText txL1, txL2; ComboBox cbFont; PictureBox pvBig, pvReal; Label lblSel, lblDev;
        readonly PictureBox[] pvBand = new PictureBox[3]; readonly Label[] lbBand = new Label[3];
        bool filling;

        // categorias: as mesmas areas da janela Sensores ("Coolers" e "Outros" so aparecem quando tem sensor)
        static readonly string[] Areas = { "Todos", "GPU", "CPU", "Placa-mãe", "Memória RAM", "Discos", "Ventoinhas", "Coolers", "Rede", "Outros" };
        static readonly string[] AreaTxt = { "Todos", "GPU", "CPU", "Placa-mãe", "RAM", "Discos", "Ventoinhas", "Coolers", "Rede", "Outros" };
        // filtro de tipo (Temperatura primeiro) e a categoria do sensor (Sn.Category) de cada um; null = todos os tipos
        static readonly string[] TypeTxt = { "Temperatura", "Todos os tipos", "Carga", "Potência", "Clock", "Tensão", "Ventoinha (RPM)", "Controle (%)", "Memória / dados", "Taxa de dados" };
        static readonly string[] TypeCat = { "Temperatura", null, "Uso (%)", "Potência", "Clock", "Voltagem", "Ventoinha", "Controle (%)", "Memória/Dados", "Taxa de dados" };

        TrayIconsForm()
        {
            Text = "Ícones na bandeja"; MinimumSize = new Size(860, 640); Size = new Size(1000, 704); Resizable = true;
            StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false;
            TrayIcons.EnsureLoaded();
            foreach (TrayIconDef d in TrayIcons.Defs) work.Add(d.Clone());
            Font small = new Font(Xp.Ui.FontFamily, 7.25f), small2 = new Font(Xp.Ui.FontFamily, 7.5f);

            Label info = UI.Lbl(this, "Cada sensor escolhido vira um ícone com o número na bandeja do Windows (perto do relógio). Atualiza a cada 1,5 s; passe o mouse no ícone para ver o nome, o valor e o mínimo/máximo.", 12, 38, Xp.Ui, Xp.Dim);
            info.AutoSize = false; info.SetBounds(12, 36, 976, 30); info.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            // ---------------- esquerda: escolher sensor ----------------
            XpGroup gS = new XpGroup(); gS.Title = "Sensores (marque para mostrar na bandeja)"; gS.SetBounds(12, 70, 604, 534); Controls.Add(gS);
            gS.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Bottom | AnchorStyles.Right;
            lbCat = new ListBox(); lbCat.Font = Xp.Ui; lbCat.IntegralHeight = false; lbCat.SetBounds(12, 28, 132, 440); lbCat.BackColor = Xp.EditBg;
            lbCat.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Bottom; gS.Controls.Add(lbCat);
            UI.Lbl(gS, "Tipo:", 154, 31, Xp.UiBold);
            cbType = new ComboBox(); cbType.DropDownStyle = ComboBoxStyle.DropDownList; cbType.Font = Xp.Ui; cbType.SetBounds(194, 27, 128, 22);
            foreach (string t in TypeTxt) cbType.Items.Add(t);
            cbType.MaxDropDownItems = TypeTxt.Length; cbType.SelectedIndex = 0; gS.Controls.Add(cbType);
            UI.Lbl(gS, "Buscar:", 334, 31, Xp.UiBold);
            txFind = UI.Txt(gS, 388, 27, 164, ""); txFind.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            XpButton bClr = UI.Btn(gS, "X", 560, 26, 30, delegate { txFind.Text = ""; txFind.Box.Focus(); }); bClr.Height = 24; bClr.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            chkNoRead = UI.Opt(gS, "Ocultar sem leitura", 154, 58, 190, false); chkNoRead.Checked = true;
            chkUsed = UI.Opt(gS, "Só os que já uso", 350, 58, 220, false);

            lv = new XpList(); lv.SetBounds(154, 84, 436, 386); lv.View = View.Details; lv.FullRowSelect = true; lv.GridLines = false;
            lv.CheckBoxes = true; lv.MultiSelect = true; lv.HideSelection = false; lv.ShowGroups = true; lv.ShowItemToolTips = true;
            lv.BackColor = Xp.EditBg; lv.Font = Xp.Ui;
            lv.Columns.Add("Sensor", 236); lv.Columns.Add("Valor", 90); lv.Columns.Add("Tipo", 90);
            lv.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Bottom | AnchorStyles.Right;
            UI.DoubleBuffer(lv); gS.Controls.Add(lv);
            FitCols(); lv.Resize += delegate { FitCols(); };

            XpButton bAdd = UI.Btn(gS, "Adicionar selecionados →", 154, 478, 190, delegate { AddSelected(); }); bAdd.Height = 28; bAdd.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            Label hint = UI.Lbl(gS, "duplo clique, caixa ao lado do nome ou Ctrl/Shift para vários", 352, 480, small2, Xp.Dim);
            hint.AutoSize = false; hint.SetBounds(352, 478, 240, 28); hint.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            lblStat = UI.Lbl(gS, "", 12, 512, Xp.Ui, Xp.Dim); lblStat.AutoSize = false; lblStat.SetBounds(12, 512, 580, 16); lblStat.Tag = "nolang";
            lblStat.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;

            lbCat.SelectedIndexChanged += delegate { if (!catBusy) Rebuild(); };
            cbType.SelectedIndexChanged += delegate { Rebuild(); };
            txFind.Box.TextChanged += delegate { Rebuild(); };
            chkNoRead.CheckedChanged += delegate { Rebuild(); };
            chkUsed.CheckedChanged += delegate { Rebuild(); };
            // caixinha marcada = icone na bandeja; desmarcar tira o icone
            lv.ItemCheck += delegate(object o, ItemCheckEventArgs e) { if (dblBlock && !loading) e.NewValue = e.CurrentValue; };
            lv.ItemChecked += delegate(object o, ItemCheckedEventArgs e) { if (!loading) Toggle(e.Item); };
            // duplo clique: o ListView trocaria a caixinha (e tiraria o icone de quem ja esta na bandeja); aqui o duplo clique so adiciona
            lv.MouseDown += delegate(object o, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left || e.Clicks < 2) return;
                ListViewHitTestInfo h = lv.HitTest(e.Location);
                if (h.Item == null || h.Location == ListViewHitTestLocations.StateImage) return;
                dblBlock = true; ListViewItem hit = h.Item;
                BeginInvoke(new Action(delegate { dblBlock = false; Sn s = hit.Tag as Sn; if (s != null) AddSn(s); }));
            };
            lv.KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { AddSelected(); e.Handled = true; e.SuppressKeyPress = true; } };

            // ---------------- direita: icones escolhidos + aparencia ----------------
            XpGroup gI = new XpGroup(); gI.Title = "Ícones na bandeja"; gI.SetBounds(624, 70, 364, 168); gI.Anchor = AnchorStyles.Top | AnchorStyles.Right; Controls.Add(gI);
            li = new XpList(); li.SetBounds(12, 26, 258, 130); li.View = View.Details; li.FullRowSelect = true; li.HideSelection = false; li.MultiSelect = false;
            li.BackColor = Xp.EditBg; li.Font = Xp.Ui; li.HeaderStyle = ColumnHeaderStyle.Nonclickable; li.ShowItemToolTips = true;
            li.Columns.Add("Sensor", 172); li.Columns.Add("Agora", 62);
            pil = new ImageList(); pil.ColorDepth = ColorDepth.Depth32Bit; pil.ImageSize = new Size(20, 20);
            li.SmallImageList = pil; UI.DoubleBuffer(li); gI.Controls.Add(li);
            li.SelectedIndexChanged += delegate { ShowSel(); };
            UI.Btn(gI, "Remover", 278, 26, 76, delegate { RemoveSel(); });
            UI.Btn(gI, "Subir", 278, 58, 76, delegate { MoveSel(-1); });
            UI.Btn(gI, "Descer", 278, 90, 76, delegate { MoveSel(1); });
            Label lh = UI.Lbl(gI, "ordem da bandeja", 276, 122, small, Xp.Dim); lh.AutoSize = false; lh.SetBounds(276, 122, 84, 30);

            XpGroup gA = new XpGroup(); gA.Title = "Ícone selecionado"; gA.SetBounds(624, 244, 364, 360); gA.Anchor = AnchorStyles.Top | AnchorStyles.Right | AnchorStyles.Bottom; Controls.Add(gA);
            lblSel = UI.Lbl(gA, "", 12, 24, Xp.UiBold, Xp.GroupText); lblSel.AutoSize = false; lblSel.SetBounds(12, 24, 340, 16); lblSel.Tag = "nolang"; lblSel.AutoEllipsis = true;
            lblDev = UI.Lbl(gA, "", 12, 41, Xp.Ui, Xp.Dim); lblDev.AutoSize = false; lblDev.SetBounds(12, 41, 340, 16); lblDev.Tag = "nolang"; lblDev.AutoEllipsis = true;
            int y0 = 70;
            UI.Lbl(gA, "Cor do número:", 12, y0 + 4); swFg = Swatch(gA, 138, y0, delegate(TrayIconDef d, Color c) { d.Fg = c; }, delegate(TrayIconDef d) { return d.Fg; });
            UI.Lbl(gA, "Fundo:", 12, y0 + 30); swBg = Swatch(gA, 138, y0 + 26, delegate(TrayIconDef d, Color c) { d.Bg = c; }, delegate(TrayIconDef d) { return d.Bg; });
            chkTransp = UI.Opt(gA, "Transparente", 190, y0 + 28, 98, false);
            UI.Lbl(gA, "Limite 1: acima de", 12, y0 + 58); txL1 = UI.Txt(gA, 138, y0 + 54, 48, ""); swC1 = Swatch(gA, 192, y0 + 54, delegate(TrayIconDef d, Color c) { d.C1 = c; }, delegate(TrayIconDef d) { return d.C1; });
            UI.Lbl(gA, "Limite 2: acima de", 12, y0 + 84); txL2 = UI.Txt(gA, 138, y0 + 80, 48, ""); swC2 = Swatch(gA, 192, y0 + 80, delegate(TrayIconDef d, Color c) { d.C2 = c; }, delegate(TrayIconDef d) { return d.C2; });
            UI.Lbl(gA, "Fonte:", 12, y0 + 114);
            cbFont = new ComboBox(); cbFont.DropDownStyle = ComboBoxStyle.DropDownList; cbFont.Font = Xp.Ui; cbFont.SetBounds(62, y0 + 110, 128, 22); cbFont.Tag = "nolang"; cbFont.MaxDropDownItems = 20;
            string[] fl = TrayIcons.InstalledFonts();   // v1.67: so as fontes instaladas
            if (fl.Length == 0) fl = new string[] { "Tahoma", "Segoe UI", "Arial", "Verdana", "Consolas" };   // nao deu para ler a lista: as que vem com o Windows
            foreach (string f in fl) cbFont.Items.Add(f);
            gA.Controls.Add(cbFont);
            chkBold = UI.Opt(gA, "Negrito", 200, y0 + 112, 80, false);
            pvBig = new PictureBox(); pvBig.SetBounds(292, 70, 62, 62); pvBig.BorderStyle = BorderStyle.FixedSingle; pvBig.Paint += PaintBig; gA.Controls.Add(pvBig);
            pvReal = new PictureBox(); pvReal.SetBounds(314, 140, 18, 18); pvReal.Paint += PaintReal; gA.Controls.Add(pvReal);
            Label lr = UI.Lbl(gA, "tamanho real", 276, 162, small, Xp.Dim); lr.AutoSize = false; lr.SetBounds(270, 162, 86, 14); lr.TextAlign = ContentAlignment.MiddleCenter;
            // como fica em cada faixa de valor (normal, acima do limite 1, acima do limite 2)
            UI.Lbl(gA, "Como fica em cada faixa:", 12, 208, Xp.UiBold);
            for (int i = 0; i < 3; i++)
            {
                int ci = i, x = 12 + i * 116;
                PictureBox p = new PictureBox(); p.SetBounds(x, 232, 20, 20);
                p.Paint += delegate(object o, PaintEventArgs e) { PaintBand(ci, e.Graphics); };
                gA.Controls.Add(p); pvBand[i] = p;
                Label bl = UI.Lbl(gA, "", x + 24, 236, small, Xp.Dim); bl.Tag = "nolang"; lbBand[i] = bl;
            }
            Label ap = UI.Lbl(gA, "Valor ao vivo na lista: ícone e número atualizam a cada 1,5 s.", 12, 276, small2, Xp.Dim);
            ap.AutoSize = false; ap.SetBounds(12, 276, 340, 30);
            chkTransp.CheckedChanged += delegate { if (filling) return; TrayIconDef d = Sel(); if (d != null) { d.Transp = chkTransp.Checked; Changed(); } };
            chkBold.CheckedChanged += delegate { if (filling) return; TrayIconDef d = Sel(); if (d != null) { d.Bold = chkBold.Checked; Changed(); } };
            cbFont.SelectedIndexChanged += delegate { if (filling) return; TrayIconDef d = Sel(); if (d != null && cbFont.SelectedItem != null) { d.FontName = (string)cbFont.SelectedItem; Changed(); } };
            txL1.Box.TextChanged += delegate { if (filling) return; TrayIconDef d = Sel(); if (d != null) { d.Lim1 = Lim(txL1.Text); Changed(); } };
            txL2.Box.TextChanged += delegate { if (filling) return; TrayIconDef d = Sel(); if (d != null) { d.Lim2 = Lim(txL2.Text); Changed(); } };

            chkOn = UI.Opt(this, "Mostrar ícones de sensores na bandeja", 12, 616, 420, false); chkOn.Checked = TrayIcons.On;
            chkHide = UI.Opt(this, "Esconder o ícone normal do BunoTunner enquanto houver ícones de sensor", 12, 640, 520, false); chkHide.Checked = TrayIcons.HideMain;
            chkOn.Anchor = AnchorStyles.Bottom | AnchorStyles.Left; chkHide.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            XpButton bOk = UI.Btn(this, "OK", 790, 648, 90, delegate { Commit(); }); bOk.Height = 26; bOk.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            XpButton bNo = UI.Btn(this, "Cancelar", 888, 648, 90, delegate { Close(); }); bNo.Height = 26; bNo.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            KeyPreview = true; KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };

            Timer t2 = new Timer(); t2.Interval = 1500; t2.Tick += delegate { try { Live(); } catch (Exception) { } }; t2.Start();
            FormClosed += delegate { t2.Stop(); t2.Dispose(); li.SmallImageList = null; pil.Dispose(); FreeChips(); };
            FollowHub(); FillIco();
            if (work.Count > 0) SelectIco(0); else ShowSel();
            // tela menor que a janela: comeca do tamanho da tela (o minimo continua 860x640)
            try
            {
                Rectangle wa = Screen.FromPoint(Cursor.Position).WorkingArea;
                if (Width > wa.Width || Height > wa.Height) Size = new Size(Math.Min(Width, wa.Width), Math.Min(Height, wa.Height));
            }
            catch (Exception) { }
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

        // ---------- lista de sensores (esquerda) ----------
        // nome do aparelho no cabecalho do grupo: tira "Processador - ", "Memória RAM - "...; chip da placa-mae (depois de " > ") fica so o chip
        static string Dev(string g)
        {
            if (string.IsNullOrEmpty(g)) return "?";
            int i = g.LastIndexOf(" > ");
            if (i >= 0) return g.Substring(i + 3);
            if (g.StartsWith("NVML - ")) return g.Substring(7) + " (NVML)";
            if (g.StartsWith("Windows - ")) return g.Substring(10) + " (Windows)";
            int j = g.IndexOf(" - ");
            return j >= 0 ? g.Substring(j + 3) : g;
        }
        static string TypeName(Sn s)
        {
            string c = s.Category;
            for (int i = 0; i < TypeCat.Length; i++) if (TypeCat[i] == c) return TypeTxt[i];
            return c;   // Corrente, Outros (aparecem em "Todos os tipos")
        }
        // minusculas e sem acento: "nucleo" acha "núcleo"
        static string Fold(string t)
        {
            if (string.IsNullOrEmpty(t)) return "";
            string d = t.Normalize(NormalizationForm.FormD); StringBuilder sb = new StringBuilder(d.Length);
            foreach (char c in d) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(c));
            return sb.ToString();
        }
        int CatIdx() { int r = lbCat.SelectedIndex; return r >= 0 && r < catMap.Count ? catMap[r] : 0; }
        string CurCat() { int i = cbType.SelectedIndex; return i >= 0 && i < TypeCat.Length ? TypeCat[i] : null; }
        HashSet<string> UsedKeys() { HashSet<string> h = new HashSet<string>(); foreach (TrayIconDef d in work) h.Add(d.Key); return h; }
        int IndexOfKey(string key) { for (int i = 0; i < work.Count; i++) if (work[i].Key == key) return i; return -1; }

        void FitCols()
        {
            if (lv == null || lv.Columns.Count < 3) return;
            int w = lv.Width - 4 - SystemInformation.VerticalScrollBarWidth - lv.Columns[1].Width - lv.Columns[2].Width;
            if (w >= 120 && lv.Columns[0].Width != w) lv.Columns[0].Width = w;
        }

        // a lista acompanha o SensorHub (igual a janela Sensores): sensores da fase 2 (RAM, discos, rede ~3-4 s depois de abrir) e os que
        // aparecem depois entram com a janela aberta
        void FollowHub()
        {
            List<Sn> g = SensorHub.GpuSensors, p = SensorHub.PcSensors;
            int n = g.Count + p.Count;
            if (n == hubSeen) return;
            hubSeen = n;
            List<Sn> all = new List<Sn>(n); all.AddRange(g); all.AddRange(p);
            list = all;
            Rebuild();
        }

        void Live()
        {
            FollowHub();
            int seen = 0; foreach (Sn s in list) if (s.Seen) seen++;
            if (seen != lastSeen) { if (chkNoRead.Checked) Rebuild(); else { lastSeen = seen; RefreshCats(); Status(); } }
            foreach (KeyValuePair<Sn, ListViewItem> kv in itemOf) Util.SetSub(kv.Value, 1, kv.Key.Fmt(kv.Key.Last));
            UpdIco();
            pvBig.Invalidate(); pvReal.Invalidate(); foreach (PictureBox p in pvBand) p.Invalidate();
        }

        void Rebuild()
        {
            if (lv == null || lbCat == null) return;
            string[] words = Fold(txFind.Text).Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            int ai = CatIdx(); string area = ai > 0 ? Areas[ai] : null, cat = CurCat();
            bool only = chkUsed.Checked, noRead = chkNoRead.Checked;
            HashSet<string> used = UsedKeys();
            HashSet<Sn> sel = new HashSet<Sn>();
            foreach (ListViewItem x in lv.SelectedItems) { Sn s0 = x.Tag as Sn; if (s0 != null) sel.Add(s0); }
            Sn top = null, foc = null;
            try { if (lv.TopItem != null) top = lv.TopItem.Tag as Sn; if (lv.FocusedItem != null) foc = lv.FocusedItem.Tag as Sn; } catch (Exception) { }
            loading = true;
            lv.BeginUpdate();
            try
            {
                lv.Items.Clear(); lv.Groups.Clear(); itemOf.Clear();
                Dictionary<string, ListViewGroup> groups = new Dictionary<string, ListViewGroup>();
                int shown = 0, total = 0, seen = 0;
                foreach (Sn s in list)
                {
                    if (s.Seen) seen++;
                    if (noRead && !s.Seen) continue;
                    total++;
                    bool u = used.Contains(s.Key);
                    if (only) { if (!u) continue; }   // "So os que ja uso": todos os que estao na bandeja, de qualquer categoria e tipo
                    else
                    {
                        if (area != null && !s.InArea(area)) continue;
                        if (cat != null && s.Category != cat) continue;
                    }
                    if (words.Length > 0)
                    {
                        string hay = Fold(s.Name + " " + s.Group + " " + Lang.T(s.Group ?? "") + " " + TypeName(s) + " " + Lang.T(TypeName(s)));
                        bool ok = true;
                        foreach (string w in words) if (hay.IndexOf(w, StringComparison.Ordinal) < 0) { ok = false; break; }
                        if (!ok) continue;
                    }
                    ListViewItem it = new ListViewItem(new string[] { s.Name, Lang.T(s.Fmt(s.Last)), Lang.T(TypeName(s)) });
                    it.Tag = s; it.ToolTipText = s.Group + " > " + s.Name;
                    string gk = s.Group ?? "";
                    ListViewGroup g;
                    if (!groups.TryGetValue(gk, out g)) { g = new ListViewGroup(Lang.T(Dev(gk))); g.Tag = g.Header; groups[gk] = g; lv.Groups.Add(g); }
                    it.Group = g; it.Checked = u; Style(it, u);
                    lv.Items.Add(it); itemOf[s] = it; shown++;
                }
                foreach (ListViewGroup g in lv.Groups) g.Header = (string)g.Tag + "  (" + g.Items.Count + ")";
                foreach (KeyValuePair<Sn, ListViewItem> kv in itemOf) if (sel.Contains(kv.Key)) kv.Value.Selected = true;
                ListViewItem fi; if (foc != null && itemOf.TryGetValue(foc, out fi)) fi.Focused = true;
                nShown = shown; nTotal = total; lastSeen = seen;
            }
            finally { lv.EndUpdate(); loading = false; }
            ListViewItem ti; if (top != null && itemOf.TryGetValue(top, out ti)) { try { lv.TopItem = ti; } catch (Exception) { } }
            RefreshCats(); Status();
        }

        // sensor que ja esta na bandeja: linha verde com o nome em negrito
        void Style(ListViewItem it, bool u)
        {
            it.UseItemStyleForSubItems = false;
            if (!u) { foreach (ListViewItem.ListViewSubItem si in it.SubItems) si.ResetStyle(); return; }
            bool dark = Xp.EditBg.GetBrightness() < 0.45f;
            Color bg = dark ? Color.FromArgb(28, 64, 30) : Color.FromArgb(226, 244, 220), fg = dark ? Color.FromArgb(150, 230, 150) : Color.FromArgb(0, 96, 0);
            for (int i = 0; i < it.SubItems.Count; i++)
            {
                ListViewItem.ListViewSubItem si = it.SubItems[i];
                si.BackColor = bg; si.ForeColor = fg; si.Font = i == 0 ? Xp.UiBold : Xp.Ui;
            }
        }

        void RefreshCats()
        {
            int[] n = new int[Areas.Length];
            foreach (Sn s in list)
            {
                if (chkNoRead.Checked && !s.Seen) continue;
                n[0]++;
                for (int i = 1; i < Areas.Length; i++) if (s.InArea(Areas[i])) n[i]++;
            }
            int cur = CatIdx();
            List<int> map = new List<int>();
            for (int i = 0; i < Areas.Length; i++) if ((i != 7 && i != 9) || n[i] > 0 || i == cur) map.Add(i);
            catBusy = true;
            lbCat.BeginUpdate();
            try
            {
                bool same = map.Count == catMap.Count;
                for (int i = 0; same && i < map.Count; i++) same = map[i] == catMap[i];
                if (!same) { lbCat.Items.Clear(); foreach (int a in map) lbCat.Items.Add(""); catMap = map; }
                for (int r = 0; r < map.Count; r++)
                {
                    string t = Lang.T(AreaTxt[map[r]]) + " (" + n[map[r]] + ")";
                    if ((string)lbCat.Items[r] != t) lbCat.Items[r] = t;
                }
                int want = Math.Max(0, map.IndexOf(cur));
                if (lbCat.SelectedIndex != want) lbCat.SelectedIndex = want;
            }
            finally { lbCat.EndUpdate(); catBusy = false; }
        }

        void Status()
        {
            if (lblStat == null) return;
            List<string> f = new List<string>();
            if (chkUsed.Checked) f.Add(Lang.Pick("só os que já uso", "only the ones I use"));
            else
            {
                int ai = CatIdx(); if (ai > 0) f.Add(Lang.T(AreaTxt[ai]));
                if (CurCat() != null) f.Add(Lang.T(TypeTxt[cbType.SelectedIndex]));
            }
            string q = txFind.Text.Trim(); if (q.Length > 0) f.Add(Lang.Pick("busca", "search") + " \"" + q + "\"");
            lblStat.Text = nShown + Lang.Pick(" de ", " of ") + nTotal + Lang.Pick(" sensores", " sensors") + (f.Count > 0 ? " (" + string.Join(", ", f.ToArray()) + ")" : "")
                + "  |  " + work.Count + Lang.Pick(" na bandeja", " in the tray");
        }

        // ---------- adicionar / tirar ----------
        void Toggle(ListViewItem it)
        {
            Sn s = it.Tag as Sn; if (s == null) return;
            bool has = IndexOfKey(s.Key) >= 0;
            if (it.Checked == has) return;   // nada mudou (o ListView tambem avisa ao criar a lista na tela)
            if (it.Checked) AddSn(s); else RemoveKey(s.Key);
        }
        int AddDef(Sn s)
        {
            int i = IndexOfKey(s.Key);
            if (i < 0)
            {
                TrayIconDef d = new TrayIconDef(); d.Key = s.Key;
                // padrao conforme o tipo: temperatura com limites 75/85; o resto so o numero
                if (s.Type == "Temperature") { d.Lim1 = s.Conv(75f); d.Lim2 = s.Conv(85f); }
                work.Add(d); i = work.Count - 1;
            }
            Mark(s, true);
            return i;
        }
        void AddSn(Sn s) { int i = AddDef(s); FillIco(); SelectIco(i); Status(); }
        void AddSelected()
        {
            int last = -1;
            foreach (ListViewItem it in lv.SelectedItems) { Sn s = it.Tag as Sn; if (s != null) last = AddDef(s); }
            if (last < 0) return;
            FillIco(); SelectIco(last); Status();
        }
        void RemoveKey(string key)
        {
            int sel = IcoSel();
            work.RemoveAll(delegate(TrayIconDef d) { return d.Key == key; });
            foreach (Sn s in list) if (s.Key == key) Mark(s, false);
            FillIco();
            if (work.Count > 0) SelectIco(Math.Min(Math.Max(0, sel), work.Count - 1)); else ShowSel();
            Status();
        }
        void Mark(Sn s, bool u)
        {
            ListViewItem it;
            if (itemOf.TryGetValue(s, out it))
            {
                bool was = loading; loading = true;
                try { if (it.Checked != u) it.Checked = u; Style(it, u); }
                finally { loading = was; }
            }
            if (!u && chkUsed.Checked && IsHandleCreated) BeginInvoke(new Action(Rebuild));
        }

        // ---------- icones escolhidos (direita) ----------
        int IcoSel() { return li.SelectedIndices.Count > 0 ? li.SelectedIndices[0] : -1; }
        TrayIconDef Sel() { int i = IcoSel(); return i >= 0 && i < work.Count ? work[i] : null; }
        void SelectIco(int i)
        {
            if (i < 0 || i >= li.Items.Count) { ShowSel(); return; }
            li.Items[i].Selected = true; li.Items[i].Focused = true;
            try { li.EnsureVisible(i); } catch (Exception) { }
        }
        void RemoveSel()
        {
            int i = IcoSel(); if (i < 0 || i >= work.Count) return;
            string key = work[i].Key;
            work.RemoveAt(i);
            if (IndexOfKey(key) < 0) foreach (Sn s in list) if (s.Key == key) Mark(s, false);
            FillIco();
            if (work.Count > 0) SelectIco(Math.Min(i, work.Count - 1)); else ShowSel();
            Status();
        }
        void MoveSel(int dir)
        {
            int i = IcoSel(), j = i + dir; if (i < 0 || j < 0 || j >= work.Count) return;
            TrayIconDef t = work[i]; work[i] = work[j]; work[j] = t; FillIco(); SelectIco(j);
        }
        // E1: sensor salvo que nao existe mais: nome legivel + "(nao encontrado)", nunca a chave interna
        static string IcoName(TrayIconDef d, Sn s) { return s != null ? s.Name : TrayIcons.MissingName(d.Key); }
        static string IcoTip(TrayIconDef d, Sn s) { return s != null ? s.Group + " > " + s.Name : TrayIcons.Missing(d.Key); }

        // valor atual do sensor; demo: "88" quando ainda nao tem leitura (previa grande); na lista e "-" como na bandeja
        static void Preview(TrayIconDef d, Sn s, bool demo, out string txt, out Color c, out float? v)
        {
            v = s != null && s.Last.HasValue ? (float?)s.Conv(s.Last.Value) : null;
            txt = v.HasValue ? TrayIcons.Num(v.Value) : demo ? "88" : "-"; c = TrayIcons.ColorFor(d, v);
        }
        static string Sig(TrayIconDef d, string txt, Color c) { return txt + "|" + c.ToArgb() + "|" + d.Cfg(); }
        static Bitmap Chip(TrayIconDef d, string txt, Color c)
        {
            Bitmap o = new Bitmap(20, 20, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(o))
            {
                g.Clear(Color.FromArgb(32, 32, 36));   // como a barra de tarefas escura (aparece no fundo transparente)
                using (Bitmap b = TrayIcons.Render(d, txt, c, 16)) g.DrawImageUnscaled(b, 2, 2);
            }
            return o;
        }
        // cor do texto da linha: a cor da faixa (mais escura para ler no fundo claro); normal = cor da lista; sensor nao encontrado = cinza
        static Color RowColor(TrayIconDef d, Sn s, float? v)
        {
            if (s == null) return Xp.Dim;
            Color c;
            if (v.HasValue && d.Lim2.HasValue && v.Value > d.Lim2.Value) c = d.C2;
            else if (v.HasValue && d.Lim1.HasValue && v.Value > d.Lim1.Value) c = d.C1;
            else return Color.Empty;
            return Xp.EditBg.GetBrightness() < 0.45f ? c : Color.FromArgb(c.R * 3 / 5, c.G * 3 / 5, c.B * 3 / 5);
        }
        void FreeChips()
        {
            foreach (Bitmap b in chips) { try { b.Dispose(); } catch (Exception) { } }
            chips.Clear(); chipSig.Clear();
        }
        void FillIco()
        {
            li.BeginUpdate();
            try
            {
                li.Items.Clear(); pil.Images.Clear(); FreeChips();
                for (int i = 0; i < work.Count; i++)
                {
                    TrayIconDef d = work[i]; Sn s = TrayIcons.Find(d.Key);
                    string txt; Color c; float? v; Preview(d, s, false, out txt, out c, out v);
                    Bitmap b = Chip(d, txt, c); pil.Images.Add(b); chips.Add(b); chipSig.Add(Sig(d, txt, c));
                    ListViewItem it = new ListViewItem(new string[] { IcoName(d, s), s != null ? Lang.T(s.Fmt(s.Last)) : "-" }, i);
                    it.ToolTipText = IcoTip(d, s); it.ForeColor = RowColor(d, s, v);
                    li.Items.Add(it);
                }
            }
            finally { li.EndUpdate(); }
        }
        // valor ao vivo: miniatura, numero e cor de cada icone; o nome muda quando o sensor aparece (fase 2)
        void UpdIco()
        {
            bool ch = false;
            for (int i = 0; i < work.Count && i < li.Items.Count && i < chips.Count; i++)
            {
                TrayIconDef d = work[i]; Sn s = TrayIcons.Find(d.Key); ListViewItem it = li.Items[i];
                string txt; Color c; float? v; Preview(d, s, false, out txt, out c, out v);
                string sig = Sig(d, txt, c);
                if (sig != chipSig[i])
                {
                    Bitmap nb = Chip(d, txt, c), old = chips[i];
                    pil.Images[i] = nb; chips[i] = nb; chipSig[i] = sig; old.Dispose();
                    it.ForeColor = RowColor(d, s, v); ch = true;
                }
                string nm = IcoName(d, s); if (it.Text != nm) { it.Text = nm; it.ForeColor = RowColor(d, s, v); }
                Util.SetSub(it, 1, s != null ? s.Fmt(s.Last) : "-");
                string tt = IcoTip(d, s); if (it.ToolTipText != tt) it.ToolTipText = tt;
            }
            if (ch) li.Invalidate();
            SelTitle();
        }

        void SelTitle()
        {
            TrayIconDef d = Sel(); string t, t2 = "";
            if (d == null) t = Lang.T("Escolha um sensor à esquerda e clique em Adicionar.");
            else
            {
                Sn s = TrayIcons.Find(d.Key);
                t = IcoName(d, s);
                t2 = s != null ? Lang.T(Dev(s.Group)) + "  (" + s.UName + ")" : Lang.T(TrayIcons.MissingGroup(d.Key));
            }
            if (lblSel.Text != t) lblSel.Text = t;
            if (lblDev.Text != t2) lblDev.Text = t2;
        }
        void ShowSel()
        {
            TrayIconDef d = Sel(); filling = true;
            try
            {
                bool on = d != null;
                foreach (Control c in new Control[] { swFg, swBg, swC1, swC2, txL1, txL2, cbFont, chkTransp, chkBold }) c.Enabled = on;
                SelTitle();
                if (on)
                {
                    swFg.BackColor = d.Fg; swBg.BackColor = d.Bg; swC1.BackColor = d.C1; swC2.BackColor = d.C2;
                    chkTransp.Checked = d.Transp; chkBold.Checked = d.Bold;
                    txL1.Text = LimTxt(d.Lim1); txL2.Text = LimTxt(d.Lim2);
                    // E3: fonte salva que nao esta instalada (o icone ja saia em Tahoma): a escolha passa a ser a Tahoma
                    if (!TrayIcons.FontOk(d.FontName) && TrayIcons.FontOk("Tahoma")) d.FontName = "Tahoma";
                    int fi = -1;
                    for (int i = 0; i < cbFont.Items.Count; i++) if (string.Equals((string)cbFont.Items[i], d.FontName, StringComparison.OrdinalIgnoreCase)) { fi = i; break; }
                    cbFont.SelectedIndex = fi;
                }
            }
            finally { filling = false; }
            pvBig.Invalidate(); pvReal.Invalidate(); Bands();
        }
        void Changed() { pvBig.Invalidate(); pvReal.Invalidate(); Bands(); UpdIco(); }

        // faixas: "normal" sempre; "acima de" so quando o limite esta preenchido
        void Bands()
        {
            TrayIconDef d = Sel();
            for (int i = 0; i < 3; i++)
            {
                float? lim = null;
                if (d != null && i == 1) lim = d.Lim1;
                if (d != null && i == 2) lim = d.Lim2;
                bool vis = d != null && (i == 0 || lim.HasValue);
                string t = !vis ? "" : i == 0 ? Lang.T("normal") : Lang.Pick("acima de ", "above ") + LimTxt(lim);
                if (lbBand[i].Text != t) lbBand[i].Text = t;
                pvBand[i].Visible = vis; lbBand[i].Visible = vis;
                pvBand[i].Invalidate();
            }
        }
        // numero de exemplo de cada faixa: abaixo do menor limite, entre os limites e acima do limite 2
        static float Sample(TrayIconDef d, int band, float? cur)
        {
            if (band == 1 && d.Lim1.HasValue)
            {
                float a = d.Lim1.Value;
                return d.Lim2.HasValue && d.Lim2.Value > a ? (a + d.Lim2.Value) / 2f : a + Math.Max(1f, Math.Abs(a) * 0.06f);
            }
            if (band == 2 && d.Lim2.HasValue) { float b = d.Lim2.Value; return b + Math.Max(1f, Math.Abs(b) * 0.07f); }
            float? lo = d.Lim1;
            if (d.Lim2.HasValue && (!lo.HasValue || d.Lim2.Value < lo.Value)) lo = d.Lim2;
            if (lo.HasValue) return lo.Value - Math.Max(1f, Math.Abs(lo.Value) * 0.1f);
            return cur ?? 88f;
        }
        void PaintBand(int i, Graphics g)
        {
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(32, 32, 36))) g.FillRectangle(tb, 0, 0, 20, 20);
            TrayIconDef d = Sel(); if (d == null) return;
            Sn s = TrayIcons.Find(d.Key);
            float? cur = s != null && s.Last.HasValue ? (float?)s.Conv(s.Last.Value) : null;
            float v = Sample(d, i, cur);
            using (Bitmap b = TrayIcons.Render(d, TrayIcons.Num(v), TrayIcons.ColorFor(d, v), 16)) g.DrawImageUnscaled(b, 2, 2);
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
            string txt; Color c; float? v; Preview(d, TrayIcons.Find(d.Key), true, out txt, out c, out v);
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
            string txt; Color c; float? v; Preview(d, TrayIcons.Find(d.Key), true, out txt, out c, out v);
            using (Bitmap b = TrayIcons.Render(d, txt, c, 16)) e.Graphics.DrawImageUnscaled(b, (r.Width - 16) / 2, (r.Height - 16) / 2);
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
