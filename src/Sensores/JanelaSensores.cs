// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Janela de sensores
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
    class SensorForm : XpForm
    {
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape && txSearch != null && txSearch.Box.Focused && txSearch.Text.Length > 0) { txSearch.Text = ""; return true; }   // v1.71: na busca, Esc limpa (de novo: fecha)
            if (keyData == Keys.Escape) { Close(); return true; }
            if (keyData == Keys.F1) { ShowHelp(); return true; }   // v1.59: a ajuda existia mas nada a abria
            return base.ProcessCmdKey(ref msg, keyData);
        }
        static readonly string[] Cats = { "Temperature", "Usage (%)", "Clock", "Power", "Voltage", "Current", "Fan", "Control (%)", "Memory/Data", "Data rate", "Others" };
        static readonly int[] Wins = { 60, 120, 300, 600, 1800 };
        static readonly Color[] Pal = {
            Color.FromArgb(0,200,0), Color.FromArgb(230,50,50), Color.FromArgb(50,130,255), Color.FromArgb(255,140,0),
            Color.FromArgb(190,70,210), Color.FromArgb(0,180,180), Color.FromArgb(240,60,150), Color.FromArgb(150,150,150),
            Color.FromArgb(120,200,60), Color.FromArgb(200,120,60), Color.FromArgb(90,90,230), Color.FromArgb(0,150,100) };

        string key; List<Sn> list; TileDef[] tiles; Sn[] tileSn; Label[] tileVal;
        XpText txSearch; ComboBox cbType, cbWin; XpOption chkHide, chkOnly, chkNorm;
        ListBox lbCat; Label lblHint; bool hintDriver, catUpdating;
        string[] catNames = { "All", "GPU", "CPU", "Motherboard", "RAM", "Disks", "Fans", "Coolers", "Network", "Others" };
        DateTime openedAt = DateTime.UtcNow;
        const string DefaultHint = "Tip: tick the checkbox (or double-click) to see the sensor on the graph. Right-click = alert, copy... Click the header to sort.";
        ListView lv = new XpList(); XpGraph graph = new XpGraph(); Timer timer = new Timer();
        Label lblInfo; XpButton btnPause; ContextMenuStrip menu, exportMenu; ToolTip tip = new ToolTip();
        Dictionary<Sn, Series> ser = new Dictionary<Sn, Series>();
        Dictionary<Sn, ListViewItem> itemOf = new Dictionary<Sn, ListViewItem>();
        bool loading = true, sortAsc = true;
        int colorIdx, lastSeen = -1, sortCol = -1;
        DateTime infoUntil = DateTime.MinValue;
        XpText txInt; int lastPeriod;
        bool dblBlock;
        HashSet<string> pendPlot = new HashSet<string>();

        static TileDef[] AllTiles()
        {
            return new TileDef[] {
                new TileDef("GPU - temperature", "@GPU", "Temperature", "GPU Core", "Core temperature", "Core", "Hot Spot", ""),
                new TileDef("GPU - usage", "@GPU", "Load", "GPU Core", "Core usage", "Core", ""),
                new TileDef("GPU - power", "@GPU", "Power", "GPU Package", "Power (watts)", "Package", ""),
                new TileDef("CPU - temperature", "Processor", "Temperature", "CPU Package", "Package", "Tdie", "CCD", "Core Max", "Core Average", "Tctl", "Core", ""),
                new TileDef("CPU - usage", "Processor", "Load", "CPU Total", ""),
                new TileDef("CPU - power", "Processor", "Power", "CPU Package", "Package", ""),
                new TileDef("RAM in use", "RAM", "Load", "Memory", ""),
                new TileDef("CPU fan", "@PC", "Fan", "CPU Fan", "CPU", "Fan #1", "") };
        }
        static bool Match(Sn s, TileDef d)
        {
            if (s.Type != d.Type) return false;
            if (!(s.Seen || s.Last.HasValue)) return false;
            if (d.Type == "Temperature" && !s.IsRealTemp) return false;
            if (d.Group == "@GPU") return s.IsGpu;
            if (d.Group == "@PC") return !s.IsGpu;
            return d.Group == null || s.Group.StartsWith(d.Group);
        }
        static Sn Find(List<Sn> list, TileDef d)
        {
            // ventoinha: o canal "CPU Fan" pode estar vazio (0 RPM) quando o cooler esta ligado em outro conector (AIO/Pump, System Fan) -> prefere um que esteja girando
            if (d.Type == "Fan")
            {
                Sn first = null;
                foreach (string nm in new string[] { "CPU Fan", "CPU", "Pump", "AIO" })
                    foreach (Sn s in list)
                        if (Match(s, d) && s.Name.IndexOf(nm, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            if (first == null) first = s;
                            if (s.Last.HasValue && s.Last.Value > 0f) return s;
                        }
                if (first != null && first.Last.HasValue && first.Last.Value > 0f) return first;
            }
            foreach (string nm in d.Names)
            {
                foreach (Sn s in list)
                    if (Match(s, d) && string.Equals(s.Name, nm, StringComparison.OrdinalIgnoreCase)) return s;
                foreach (Sn s in list)
                    if (Match(s, d) && s.Name.IndexOf(nm, StringComparison.OrdinalIgnoreCase) >= 0) return s;
            }
            return null;
        }

        public SensorForm(string title, List<Sn> sensors)
        {
            key = "all"; list = sensors; Text = title;
            Size = new Size(1120, Math.Min(700, Screen.PrimaryScreen.WorkingArea.Height - 30));
            tiles = AllTiles();
            tileSn = new Sn[tiles.Length]; tileVal = new Label[tiles.Length];
            tip.InitialDelay = 300; tip.AutoPopDelay = 9000;
            KeyPreview = true;

            Panel right = new Panel(); right.Dock = DockStyle.Fill;
            Panel left = new Panel(); left.Dock = DockStyle.Left; left.Width = 650; left.Padding = new Padding(0, 0, 6, 0);
            Panel bottom = new Panel(); bottom.Dock = DockStyle.Bottom; bottom.Height = 36;
            Panel filters = new Panel(); filters.Dock = DockStyle.Top; filters.Height = 34;
            Panel top = new Panel(); top.Dock = DockStyle.Top; top.Height = 74;
            Controls.Add(right); Controls.Add(left); Controls.Add(bottom); Controls.Add(filters); Controls.Add(top);
            BuildTiles(top); BuildFilters(filters); BuildList(left); BuildGraphSide(right); BuildBottom(bottom); BuildMenus();

            // preferencias salvas
            chkHide.Checked = Settings.Get(key + ".hide", "1") == "1";
            chkNorm.Checked = Settings.Get(key + ".norm", "1") == "1"; graph.Normalize = chkNorm.Checked;
            int wi;
            if (!int.TryParse(Settings.Get(key + ".win", "1"), out wi) || wi < 0 || wi >= Wins.Length) wi = 1;
            cbWin.SelectedIndex = wi; ApplyWindow();
            string saved = Settings.Get(key + ".plot", null);
            if (saved == null) Essentials();
            else
                foreach (string k in saved.Split(new string[] { "~|~" }, StringSplitOptions.RemoveEmptyEntries))
                {
                    bool achou = false;
                    foreach (Sn s in list)
                        if (s.Key == k) { Plot(s, true); achou = true; break; }
                    if (!achou) pendPlot.Add(k);   // v1.66: sensor que ainda nao existe (fase 2: discos, RAM, rede...) entra no grafico quando aparecer
                }

            EventHandler rb = delegate { if (!catUpdating) Rebuild(); };
            txSearch.Box.TextChanged += rb; lbCat.SelectedIndexChanged += rb; cbType.SelectedIndexChanged += rb;
            chkHide.CheckedChanged += rb; chkOnly.CheckedChanged += rb;
            cbWin.SelectedIndexChanged += delegate { ApplyWindow(); };
            chkNorm.CheckedChanged += delegate { graph.Normalize = chkNorm.Checked; graph.Invalidate(); };
            lv.ItemChecked += OnChecked;
            // v1.75: o duplo clique tambem marca/desmarca a caixinha do Windows: as duas coisas se anulavam e o sensor nao entrava no grafico.
            // Durante o duplo clique a caixinha nao responde e o sensor entra (ou sai) uma vez so (igual a janela dos icones da bandeja)
            lv.ItemCheck += delegate(object o, ItemCheckEventArgs e) { if (dblBlock) e.NewValue = e.CurrentValue; };
            lv.MouseDown += delegate(object o, MouseEventArgs e)
            {
                if (e.Clicks != 2 || e.Button != MouseButtons.Left) return;
                ListViewHitTestInfo h = lv.HitTest(e.Location); if (h.Item == null || h.Location == ListViewHitTestLocations.StateImage) return;
                dblBlock = true; Sn sd = h.Item.Tag as Sn;
                BeginInvoke(new Action(delegate { dblBlock = false; if (sd != null) Plot(sd, !ser.ContainsKey(sd)); }));
            };
            lv.ItemActivate += delegate
            {
                if (dblBlock) return;   // Enter continua por aqui
                foreach (ListViewItem it in lv.SelectedItems) { Sn sn = (Sn)it.Tag; Plot(sn, !ser.ContainsKey(sn)); }
            };
            lv.ColumnClick += delegate(object o, ColumnClickEventArgs e)
            {
                if (sortCol == e.Column) sortAsc = !sortAsc; else { sortCol = e.Column; sortAsc = true; }
                Rebuild();
            };

            KeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.Control && e.KeyCode == Keys.F) { txSearch.Box.Focus(); txSearch.Box.SelectAll(); e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Escape && txSearch.Box.Focused) { txSearch.Text = ""; e.SuppressKeyPress = true; }
            };
            Rebuild();
            timer.Interval = Math.Max(100, SensorHub.IntervalMs); lastPeriod = SensorHub.IntervalMs;
            timer.Tick += delegate { try { Tick2(); } catch (Exception) { } };
            timer.Start();
            FormClosing += delegate { SaveSettings(); };
            FormClosed += delegate { timer.Stop(); };
            Tick2();
        }

        // ---------- construcao da tela ----------
        void BuildTiles(Panel top)
        {
            XpGroup[] tg = new XpGroup[tiles.Length];
            for (int i = 0; i < tiles.Length; i++)
            {
                XpGroup g = new XpGroup(); g.Title = tiles[i].Title; g.Padding = new Padding(4, 20, 4, 2);
                Label v = new Label(); v.Dock = DockStyle.Fill; v.BackColor = Color.Transparent; v.Font = Xp.Big;
                v.ForeColor = Xp.GroupText; v.TextAlign = ContentAlignment.MiddleCenter; v.Text = "-";
                g.Controls.Add(v); top.Controls.Add(g);
                tg[i] = g; tileVal[i] = v;
            }
            EventHandler place = delegate
            {
                int w = (top.Width - 6 * (tg.Length - 1)) / tg.Length;
                for (int j = 0; j < tg.Length; j++) tg[j].SetBounds(j * (w + 6), 4, w, 66);
            };
            top.Resize += place; place(null, EventArgs.Empty);
        }

        void BuildFilters(Panel f)
        {
            UI.Lbl(f, "Search (Ctrl+F):", 4, 10, Xp.UiBold);
            txSearch = UI.Txt(f, 104, 6, 190, "");
            UI.Btn(f, "X", 298, 5, 24, delegate { txSearch.Text = ""; txSearch.Box.Focus(); });
            UI.Lbl(f, "Type:", 326, 10, Xp.UiBold);
            cbType = new ComboBox(); cbType.DropDownStyle = ComboBoxStyle.DropDownList; cbType.Font = Xp.Ui;
            cbType.SetBounds(368, 6, 120, 22); f.Controls.Add(cbType);
            cbType.Items.Add("All types");
            foreach (string c in Cats) cbType.Items.Add(c);
            cbType.SelectedIndex = 0;
            chkHide = UI.Opt(f, "Hide without reading", 500, 8, 140, false);
            chkOnly = UI.Opt(f, "Only on graph", 646, 8, 100, false);
            UI.Btn(f, "Essentials", 756, 5, 84, delegate { Essentials(); });
            UI.Btn(f, "Uncheck all", 846, 5, 110, delegate { ClearPlot(); });
            // v1.66: icones de sensores na bandeja do Windows (numero desenhado pelo proprio BunoTunner)
            XpButton bTray = UI.Btn(f, "Tray icons...", 962, 5, 134, delegate { TrayIconsForm.Open(this); });
            tip.SetToolTip(bTray, "Shows the value of chosen sensors as icons in the Windows tray (next to the clock), each with the color you choose.");
            tip.SetToolTip(txSearch, "Type part of the name. Several words = all must appear (e.g. core temp). Ctrl+A selects all.");
            tip.SetToolTip(txSearch.Box, "Type part of the name. Several words = all must appear (e.g. core temp). Ctrl+A selects all.");
            tip.SetToolTip(cbType, "Filter by measurement type (temperature, usage, clock...)");
        }

        void BuildList(Panel left)
        {
            lv.Dock = DockStyle.Fill; lv.View = View.Details; lv.CheckBoxes = true; lv.FullRowSelect = true; lv.GridLines = true;
            lv.BackColor = Xp.EditBg; lv.Font = Xp.Ui; lv.HideSelection = false; lv.MultiSelect = true;
            lv.Columns.Add("Sensor", 200); lv.Columns.Add("Value", 85); lv.Columns.Add("Min", 70); lv.Columns.Add("Max", 70); lv.Columns.Add("Type", 70);
            UI.DoubleBuffer(lv);
            lbCat = new ListBox(); lbCat.Dock = DockStyle.Left; lbCat.Width = 140; lbCat.Font = Xp.Ui; lbCat.IntegralHeight = false;
            lbCat.BorderStyle = BorderStyle.FixedSingle;
            foreach (string c in catNames) lbCat.Items.Add(c);
            lbCat.SelectedIndex = 0;
            lblHint = new Label(); lblHint.Dock = DockStyle.Top; lblHint.Height = 34; lblHint.Font = Xp.Ui; lblHint.ForeColor = Xp.Dim;
            lblHint.Text = DefaultHint;
            lblHint.Click += delegate(object o, EventArgs e) { if (hintDriver && Clique.Ok(e)) DriverHelp(); };
            left.Controls.Add(lv); left.Controls.Add(lbCat); left.Controls.Add(lblHint);
            tip.SetToolTip(lbCat, "Choose what you want to see: GPU, CPU, motherboard, memory, disks, fans...");
        }
        void BuildGraphSide(Panel right)
        {
            Panel gt = new Panel(); gt.Dock = DockStyle.Top; gt.Height = 30;
            UI.Lbl(gt, "Window:", 4, 9, Xp.UiBold);
            cbWin = new ComboBox(); cbWin.DropDownStyle = ComboBoxStyle.DropDownList; cbWin.Font = Xp.Ui; cbWin.SetBounds(56, 5, 68, 22);
            gt.Controls.Add(cbWin);
            cbWin.Items.AddRange(new object[] { "1 min", "2 min", "5 min", "10 min", "30 min" });
            cbWin.SelectedIndex = 1;
            chkNorm = UI.Opt(gt, "Normalize scale", 128, 6, 124, false); chkNorm.Checked = true;
            btnPause = UI.Btn(gt, "Pause", 256, 3, 66, null);
            btnPause.Click += delegate { graph.Paused = !graph.Paused; btnPause.Text = graph.Paused ? "Continue" : "Pause"; graph.Invalidate(); };
            UI.Btn(gt, "Clear history", 326, 3, 112, delegate { foreach (Series s in graph.Items) s.Clear(); graph.Invalidate(); });
            tip.SetToolTip(chkNorm, "On: each line uses its own scale (0-100%). Off: same scale for all.");
            tip.SetToolTip(graph, "Hover over the graph to see the values at each moment");
            graph.Dock = DockStyle.Fill;
            right.Controls.Add(graph); right.Controls.Add(gt);
        }

        void BuildBottom(Panel b)
        {
            XpButton ex = UI.Btn(b, "Export...", 4, 6, 100, null);
            ex.Click += delegate { exportMenu.Show(ex, new Point(0, ex.Height)); };
            UI.Btn(b, "Reset min/max", 112, 6, 110, delegate { foreach (Sn s in list) s.ResetMinMax(); });
            UI.Lbl(b, "Update every:", 232, 12, Xp.UiBold);
            txInt = UI.Txt(b, 332, 8, 52, SensorHub.IntervalMs.ToString());
            UI.Lbl(b, "ms", 388, 12);
            UI.Btn(b, "OK", 412, 6, 40, delegate { CommitInterval(); });
            txInt.Box.KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; CommitInterval(); } };
            tip.SetToolTip(txInt, "Time between sensor readings (100 to 10000 ms). Lower = smoother, but uses more CPU.");
            tip.SetToolTip(ex, "Saves the values, the history or the graph. F1: how to use the sensors window.");
            UI.Btn(b, "In-game overlay...", 466, 6, 150, delegate { OverlayConfigForm.Open(this); });
            lblInfo = UI.Lbl(b, "", 626, 12, Xp.Ui, Xp.Dim);
            XpButton close = UI.Btn(b, "Close", 0, 6, 90, delegate { Close(); });
            close.Left = b.Width - 96;
            b.Resize += delegate { close.Left = b.Width - 96; };
        }

        void BuildMenus()
        {
            menu = new ContextMenuStrip(); menu.RenderMode = ToolStripRenderMode.System;
            menu.Items.Add("Show / hide on graph", null, delegate { TogglePlot(); });
            menu.Items.Add("Set alert (above...)", null, delegate { SetAlertDlg(); });
            menu.Items.Add("Remove alert", null, delegate { RemoveAlert(); });
            menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem miUnit = new ToolStripMenuItem("Unit of measure"), miUnitAll = new ToolStripMenuItem("Unit of measure (all of this type)");
            menu.Items.Add(miUnit); menu.Items.Add(miUnitAll);
            menu.Opening += delegate
            {
                List<Sn> us = new List<Sn>();
                foreach (ListViewItem it in lv.SelectedItems) us.Add((Sn)it.Tag);
                Sn.FillUnitMenu(miUnit, us, false, null); Sn.FillUnitMenu(miUnitAll, us, true, null);
            };
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Copy name", null, delegate { CopySel(false); });
            menu.Items.Add("Copy value", null, delegate { CopySel(true); });
            menu.Items.Add("Reset min/max of this sensor", null, delegate { foreach (ListViewItem it in lv.SelectedItems) ((Sn)it.Tag).ResetMinMax(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("How to use (F1)", null, delegate { ShowHelp(); });   // v1.59
            lv.ContextMenuStrip = menu;

            exportMenu = new ContextMenuStrip(); exportMenu.RenderMode = ToolStripRenderMode.System;
            exportMenu.Items.Add("Current values (CSV)...", null, delegate { ExportValues(); });
            exportMenu.Items.Add("Graph history (CSV)...", null, delegate { ExportHistory(); });
            exportMenu.Items.Add("Graph image (PNG)...", null, delegate { ExportImage(); });
        }

        // ---------- logica ----------
        void RefreshCats()
        {
            int[] n = new int[catNames.Length];
            foreach (Sn s in list)
            {
                if (chkHide.Checked && !s.Seen) continue;
                n[0]++;
                for (int i = 1; i < catNames.Length; i++) if (s.InArea(catNames[i])) n[i]++;
            }
            catUpdating = true;
            int sel = lbCat.SelectedIndex;
            for (int i = 0; i < catNames.Length; i++)
            {
                string t = catNames[i] + "  (" + n[i] + ")";
                if ((string)lbCat.Items[i] != t) lbCat.Items[i] = t;
            }
            if (lbCat.SelectedIndex != sel) lbCat.SelectedIndex = sel;
            catUpdating = false;
        }

        void ShowHelp()
        {
            MessageBox.Show(
                "HOW TO USE THE SENSORS\n\n" +
                "- Cards on top: the main values (GPU, CPU, RAM, fan) always in view.\n" +
                "- List: choose the category on the left (GPU, CPU, Motherboard, Memory...) and use search (Ctrl+F) and the type filter.\n" +
                "- Tick the checkbox (or double-click) to see the sensor on the graph.\n" +
                "- Right-click: create an ALERT (sound), copy name/value, reset min/max.\n" +
                "- \"Essentials\" ticks the most important sensors at once.\n" +
                "- Graph: hover to see the values; \"Normalize scale\" puts different units side by side.\n" +
                "- \"Update every\" changes the reading speed (in milliseconds).\n" +
                "- Export saves the values/history as CSV or the graph as PNG.",
                "BunoTunner - Sensors", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        void DriverHelp()
        {
            // v1.71: o motivo principal e a falta do PawnIO, que o programa instala sozinho. O texto antigo mandava desligar a "Memory integrity"
            // (o PawnIO e assinado e funciona com ela ligada) e trocar uma DLL que vai dentro do .exe
            if (!PawnIo.Installed())
            {
                if (MessageBox.Show(this,
                    "The CPU sensors (temperature, voltage, power) are read with the PawnIO driver, and it is not installed.\n\n" +
                    "PawnIO is signed, open source and works with Windows \"Memory integrity\" turned on.\n\n" +
                    "Until then the program uses the Windows thermal zones (less accurate).\n\nDownload and install PawnIO now?",
                    "CPU sensors without reading", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes) PawnIo.InstallNow(this, false);
                return;
            }
            if (MessageBox.Show(this,
                "The CPU sensors (temperature, voltage, power) are read with the PawnIO driver. It is installed, but this CPU is not being read.\n\n" +
                "What to try, in this order:\n" +
                "1) Close and reopen BunoTunner; if PawnIO was just installed, restart the PC.\n" +
                "2) See if the antivirus, an anti-cheat or Windows Security blocked the driver.\n" +
                "3) Update BunoTunner: a very new CPU needs a newer sensor library, which comes inside the program.\n\n" +
                "Meanwhile the program uses the Windows thermal zones (less accurate).\n\nOpen the device security screen of Windows Security now?",
                "CPU sensors without reading", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            try { Proc.Open("windowsdefender://coreisolation"); } catch (Exception) { }
        }

        void ApplyWindow()
        {
            int period = Math.Max(100, SensorHub.IntervalMs);
            graph.PeriodMs = period;
            graph.Window = Math.Min(XpGraph.Store, Math.Max(10, Wins[cbWin.SelectedIndex] * 1000 / period));
        }

        void CommitInterval()
        {
            SensorHub.SetInterval(UI.Int(txInt, SensorHub.IntervalMs));
            txInt.Text = SensorHub.IntervalMs.ToString();
            Say("Sensors updating every " + SensorHub.IntervalMs + " ms.");
        }

        void Say(string msg) { lblInfo.Text = msg; infoUntil = DateTime.UtcNow.AddSeconds(6); }

        void Plot(Sn s, bool on)
        {
            ListViewItem it; itemOf.TryGetValue(s, out it);
            Series se;
            if (on)
            {
                if (ser.ContainsKey(s)) return;
                se = new Series(); se.Sn = s; se.Color = Pal[colorIdx++ % Pal.Length];
                ser[s] = se; graph.Items.Add(se);
                if (it != null) { loading = true; it.Checked = true; it.ForeColor = se.Color; loading = false; }
            }
            else
            {
                if (!ser.TryGetValue(s, out se)) return;
                graph.Items.Remove(se); ser.Remove(s);
                if (it != null) { loading = true; it.Checked = false; it.ForeColor = Xp.Text; loading = false; }
            }
            graph.Invalidate();
        }

        void OnChecked(object o, ItemCheckedEventArgs e)
        {
            if (loading) return;
            Sn sn = (Sn)e.Item.Tag;
            Plot(sn, e.Item.Checked);
            if (chkOnly.Checked && !e.Item.Checked) BeginInvoke(new Action(Rebuild));
        }

        void Essentials()
        {
            foreach (TileDef t in tiles) { Sn s = Find(list, t); if (s != null) Plot(s, true); }
            if (chkOnly != null && chkOnly.Checked) Rebuild();
        }

        void ClearPlot()
        {
            foreach (Sn s in new List<Sn>(ser.Keys)) Plot(s, false);
            if (chkOnly.Checked) Rebuild();
        }

        void Rebuild()
        {
            string q = txSearch.Text.Trim().ToLower();
            string[] words = q.Length == 0 ? new string[0] : q.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            string area = (lbCat.SelectedIndex > 0 && lbCat.SelectedIndex < catNames.Length) ? catNames[lbCat.SelectedIndex] : null;
            string cat = cbType.SelectedIndex > 0 && cbType.SelectedIndex <= Cats.Length ? Cats[cbType.SelectedIndex - 1] : null;
            loading = true;
            lv.BeginUpdate();
            lv.Items.Clear(); lv.Groups.Clear(); itemOf.Clear();
            lv.ShowGroups = true;
            Dictionary<string, ListViewGroup> groups = new Dictionary<string, ListViewGroup>();
            int shown = 0;
            foreach (Sn s in list)
            {
                if (area != null && !s.InArea(area)) continue;
                if (cat != null && s.Category != cat) continue;
                if (chkHide.Checked && !s.Seen) continue;
                if (chkOnly.Checked && !ser.ContainsKey(s)) continue;
                if (words.Length > 0)
                {
                    string hay = (s.Name + " " + s.Group).ToLower();
                    bool ok = true;
                    foreach (string w in words) if (hay.IndexOf(w) < 0) { ok = false; break; }
                    if (!ok) continue;
                }
                ListViewItem it = new ListViewItem(new string[] { s.Name, s.Fmt(s.Last), s.Seen ? s.Fmt(s.Min) : "-", s.Seen ? s.Fmt(s.Max) : "-", s.Category });
                it.Tag = s;
                if (true)
                {
                    ListViewGroup g;
                    if (!groups.TryGetValue(s.Group, out g)) { g = new ListViewGroup(s.Group); groups[s.Group] = g; lv.Groups.Add(g); }
                    it.Group = g;
                }
                Series se;
                if (ser.TryGetValue(s, out se)) { it.Checked = true; it.ForeColor = se.Color; }
                lv.Items.Add(it); itemOf[s] = it; shown++;
            }
            if (sortCol >= 0) { lv.ListViewItemSorter = new SnSorter(sortCol, sortAsc); lv.Sort(); }
            else lv.ListViewItemSorter = null;
            lv.EndUpdate();
            loading = false;
            RefreshCats();
            if (lblInfo != null && DateTime.UtcNow > infoUntil) InfoText(shown);
        }

        void InfoText(int shown)
        {
            int alerts = 0;
            foreach (Sn s in list) if (s.AlertAbove.HasValue) alerts++;
            lblInfo.Text = shown + " of " + list.Count + " sensors  |  " + ser.Count + " on the graph  |  " + alerts + " alert(s)";
        }


        // v1.66: a janela copiava a lista na hora de abrir; sensores que entram depois (fase 2 ~3 s depois: discos/RAM/rede; RPM que aparece
        // depois) so apareciam fechando e abrindo de novo. Agora a lista e relida do SensorHub quando ele ganha sensores novos
        int hubSeen = -1; DateTime tileAt = DateTime.UtcNow;
        void FollowHub()
        {
            List<Sn> g = SensorHub.GpuSensors, p = SensorHub.PcSensors;
            int n = g.Count + p.Count;
            if (n == hubSeen) return;
            hubSeen = n; tileAt = DateTime.MinValue;
            if (n == list.Count) return;   // a lista da janela ja e a do SensorHub
            HashSet<Sn> had = new HashSet<Sn>(list);
            List<Sn> all = new List<Sn>(); all.AddRange(g); all.AddRange(p);
            list = all;
            foreach (Sn s in all)
                if (!had.Contains(s) && pendPlot.Contains(s.Key)) { pendPlot.Remove(s.Key); Plot(s, true); }
            Rebuild();
        }

        void Tick2()
        {
            FollowHub();
            if (lastPeriod != SensorHub.IntervalMs)
            {
                lastPeriod = SensorHub.IntervalMs;
                timer.Interval = Math.Max(100, lastPeriod);
                ApplyWindow();
            }
            int seen = 0;
            foreach (Sn s in list) if (s.Seen) seen++;
            if (seen != lastSeen) { lastSeen = seen; if (chkHide.Checked) Rebuild(); else RefreshCats(); }
            bool needHint = !SensorHub.CpuDriverOk() && (DateTime.UtcNow - openedAt).TotalSeconds > 6;
            if (needHint != hintDriver)
            {
                hintDriver = needHint;
                lblHint.ForeColor = needHint ? Xp.Bad : Xp.Dim;
                lblHint.Cursor = needHint ? Cursors.Hand : Cursors.Default;
                lblHint.Text = needHint ? "(!) CPU sensors are not being read by the driver (temperature/voltage/power). Click here to see how to fix it." : DefaultHint;
            }

            bool reacha = (DateTime.UtcNow - tileAt).TotalSeconds >= 10; if (reacha) tileAt = DateTime.UtcNow;
            for (int i = 0; i < tiles.Length; i++)
            {
                // v1.71: procura de novo a cada 10 s ou sem leitura (o cartao ficava preso ao primeiro que respondeu ao abrir, mesmo aparecendo um melhor depois)
                if (tileSn[i] == null || !tileSn[i].Last.HasValue || reacha) tileSn[i] = Find(list, tiles[i]) ?? tileSn[i];
                Sn t = tileSn[i];
                tileVal[i].Text = (t != null && t.Last.HasValue) ? t.Fmt(t.Last) : "-";
                Color c = Xp.GroupText;
                if (t != null && t.Last.HasValue && t.Type == "Temperature")
                    c = t.Last.Value >= 85 ? Xp.Bad : (t.Last.Value >= 70 ? Color.DarkOrange : Xp.GroupText);
                if (tileVal[i].ForeColor != c) tileVal[i].ForeColor = c;
            }

            lv.BeginUpdate();
            foreach (ListViewItem it in lv.Items)
            {
                Sn s = (Sn)it.Tag;
                Util.SetSub(it, 1, s.Fmt(s.Last));
                Util.SetSub(it, 2, s.Seen ? s.Fmt(s.Min) : "-");
                Util.SetSub(it, 3, s.Seen ? s.Fmt(s.Max) : "-");
                bool al = s.AlertAbove.HasValue;
                bool hit = al && s.Last.HasValue && s.Last.Value > s.AlertAbove.Value;
                string nm = (al ? "(!) " : "") + s.Name;
                if (it.Text != nm) it.Text = nm;
                Color bg = hit ? Xp.HitBg : Xp.EditBg;
                if (it.BackColor != bg) it.BackColor = bg;
            }
            lv.EndUpdate();

            DateTime agora = DateTime.Now;
            if (!graph.Paused)
                foreach (Series se in graph.Items)
                {
                    if (!se.Sn.Last.HasValue) continue;
                    se.Add(se.Sn.Last.Value, agora);
                }
            graph.Invalidate();
            if (DateTime.UtcNow > infoUntil) InfoText(lv.Items.Count);
        }

        // ---------- menu de contexto ----------
        void TogglePlot()
        {
            List<Sn> sel = new List<Sn>();
            foreach (ListViewItem it in lv.SelectedItems) sel.Add((Sn)it.Tag);
            bool anyOff = false;
            foreach (Sn s in sel) if (!ser.ContainsKey(s)) anyOff = true;
            foreach (Sn s in sel) Plot(s, anyOff);
        }

        void SetAlertDlg()
        {
            if (lv.SelectedItems.Count == 0) return;
            // v1.71: com varios selecionados o alerta vale para todos os do mesmo tipo (antes so para o primeiro)
            Sn s = (Sn)lv.SelectedItems[0].Tag; List<Sn> al = new List<Sn>(); int skip = 0;
            foreach (ListViewItem it in lv.SelectedItems) { Sn x = (Sn)it.Tag; if (x.Type == s.Type) al.Add(x); else skip++; }
            string cur = s.AlertAbove.HasValue ? s.AlertAbove.Value.ToString("0.##") : "";
            string who = al.Count == 1 ? "\"" + s.Name + "\" goes" : "any of the " + al.Count + " selected sensors goes";
            string r = PromptForm.Ask(this, "Alert", "Notify (sound + status bar) when " + who + " above (" + Sn.Unit(s.Type) + "):", cur);
            if (r == null || r.Length == 0) return;
            float v;
            if (!float.TryParse(r.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) { Say("Invalid value."); return; }
            foreach (Sn x in al) SensorHub.SetAlert(x, v);
            Say("Alert set: " + (al.Count == 1 ? s.Name : al.Count + " sensors") + " > " + v.ToString("0.##") + " " + Sn.Unit(s.Type) + (skip > 0 ? "  (" + skip + " of another type skipped)" : ""));
        }

        void RemoveAlert()
        {
            foreach (ListViewItem it in lv.SelectedItems) SensorHub.SetAlert((Sn)it.Tag, null);
            Say("Alert removed.");
        }

        void CopySel(bool value)
        {
            StringBuilder sb = new StringBuilder();
            foreach (ListViewItem it in lv.SelectedItems)
            {
                Sn s = (Sn)it.Tag;
                sb.AppendLine(value ? s.Name + ": " + s.Fmt(s.Last) : s.Name);
            }
            if (sb.Length == 0) return;
            try { Clipboard.SetText(sb.ToString()); Say("Copied."); } catch (Exception) { }
        }

        // ---------- exportar ----------
        static string Csv(string t) { return (t.IndexOf(';') >= 0 || t.IndexOf('"') >= 0) ? "\"" + t.Replace("\"", "\"\"") + "\"" : t; }

        string AskFile(string filter, string name)
        {
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Filter = filter; d.FileName = name + "_" + key + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
                return d.ShowDialog(this) == DialogResult.OK ? d.FileName : null;
            }
        }

        void ExportValues()
        {
            string f = AskFile("CSV (*.csv)|*.csv", "sensors");
            if (f == null) return;
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("Group;Sensor;Type;Value;Minimum;Maximum;Unit");
                foreach (Sn s in list)
                    if (s.Seen)
                        sb.AppendLine(Csv(s.Group) + ";" + Csv(s.Name) + ";" + s.Category + ";" + (s.Last.HasValue ? s.Last.Value.ToString("0.##") : "") + ";" +
                                      s.Min.ToString("0.##") + ";" + s.Max.ToString("0.##") + ";" + Sn.Unit(s.Type));
                File.WriteAllText(f, sb.ToString(), new UTF8Encoding(true));
                Say("Saved: " + f);
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Export"); }
        }

        void ExportHistory()
        {
            if (graph.Items.Count == 0) { Say("Check sensors for the graph first."); return; }
            string f = AskFile("CSV (*.csv)|*.csv", "history");
            if (f == null) return;
            try
            {
                // v1.71: a hora real de cada leitura (antes "Seconds" contava amostras: com o intervalo de 500 ms o tempo saia em dobro)
                StringBuilder sb = new StringBuilder("Time;Seconds");
                foreach (Series s in graph.Items) sb.Append(";" + Csv(s.Sn.Name + " (" + Sn.Unit(s.Sn.Type) + ")"));
                sb.AppendLine();
                SortedDictionary<DateTime, float?[]> rows = new SortedDictionary<DateTime, float?[]>();
                for (int k = 0; k < graph.Items.Count; k++)
                {
                    Series s = graph.Items[k];
                    for (int i = 0; i < s.V.Count && i < s.T.Count; i++)
                    {
                        float?[] r; if (!rows.TryGetValue(s.T[i], out r)) { r = new float?[graph.Items.Count]; rows[s.T[i]] = r; }
                        r[k] = s.V[i];
                    }
                }
                DateTime last = DateTime.MinValue; foreach (DateTime t in rows.Keys) last = t;
                foreach (KeyValuePair<DateTime, float?[]> r in rows)
                {
                    sb.Append(r.Key.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) + ";" + (r.Key - last).TotalSeconds.ToString("0.0"));
                    foreach (float? v in r.Value) sb.Append(";" + (v.HasValue ? v.Value.ToString("0.##") : ""));
                    sb.AppendLine();
                }
                File.WriteAllText(f, sb.ToString(), new UTF8Encoding(true));
                Say("Saved: " + f);
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Export"); }
        }

        void ExportImage()
        {
            string f = AskFile("PNG (*.png)|*.png", "graph");
            if (f == null) return;
            try
            {
                using (Bitmap bmp = new Bitmap(graph.Width, graph.Height))
                {
                    graph.DrawToBitmap(bmp, new Rectangle(0, 0, graph.Width, graph.Height));
                    bmp.Save(f, ImageFormat.Png);
                }
                Say("Saved: " + f);
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Export"); }
        }

        void SaveSettings()
        {
            List<string> ks = new List<string>();
            foreach (Sn s in ser.Keys) ks.Add(s.Key);
            foreach (string k in pendPlot) if (!ks.Contains(k)) ks.Add(k);   // v1.66: os que ainda nao apareceram continuam salvos
            Settings.Set(key + ".plot", string.Join("~|~", ks.ToArray()));
            Settings.Set(key + ".win", cbWin.SelectedIndex.ToString());
            Settings.Set(key + ".norm", chkNorm.Checked ? "1" : "0");
            Settings.Set(key + ".hide", chkHide.Checked ? "1" : "0");
        }
    }
}
