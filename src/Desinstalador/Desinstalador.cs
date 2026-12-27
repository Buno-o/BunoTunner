// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Desinstalador de programas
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
    //  Helpers de interface
    // ------------------------------------------------------------------
    // ------------------------------------------------------------------
    //  Desinstalador: remove o programa e os restos (pastas, registro, inicializacao, servicos, tarefas)
    // ------------------------------------------------------------------
    class UProg
    {
        public string Name = "", Publisher = "", Version = "", Loc = "", Uninst = "", KeyFull = "", Date = "", Icon = "";
        public long SizeKb;
        public bool Manual;
        public int Img = -1;
    }

    class ULeft
    {
        // tipos (Kind): o texto da tela e o codigo comparado
        public const string Pasta = "Folder", Arquivo = "File", Atalho = "Shortcut", Registro = "Registry", Inicio = "Startup", Servico = "Service", Tarefa = "Task";
        public string Kind = "", Target = "", Extra = "", Why = "";
        public long Size = -1;
        public bool Strong, Installed;   // Installed: e o proprio programa, que ainda esta instalado (vem desmarcado)
    }

    // faixa com os detalhes do programa escolhido (fundo em degrade claro e borda arredondada)
    class UStrip : Panel
    {
        public UStrip() { DoubleBuffered = true; BackColor = Xp.Face; }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            Xp.ClearBack(this, g);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            if (r.Width < 4 || r.Height < 4) return;
            using (GraphicsPath gp = Xp.Round(r, 4))
            {
                using (LinearGradientBrush b = new LinearGradientBrush(r, Xp.EditBg, Xp.Face, 90f)) g.FillPath(b, gp);
                using (Pen p = new Pen(Xp.GroupLine)) g.DrawPath(p, gp);
            }
        }
    }

    class UninstallPage : Panel
    {
        // nomes que nunca podem ser tratados como "pasta/chave do programa": palavras genericas, pastas do sistema e de fabricantes
        static readonly string[] Generic = { "windows", "microsoft", "system", "common", "program", "programs", "update", "updates", "software", "data", "temp", "cache", "setup", "install", "installer", "drivers", "driver", "intel", "amd", "nvidia", "google", "apps", "app", "files", "microsoftedge", "internet", "explorer", "defender", "visual", "runtime",
            "nvidiacorporation", "intelcorporation", "microsoftcorporation", "advancedmicrodevices", "amdsoftware", "ati", "atitechnologies", "realtek", "mozilla", "packages", "commonfiles", "tmp", "logs", "log", "crashdumps", "crashreports",
            "users", "public", "default", "appdata", "local", "locallow", "roaming", "documents", "downloads", "desktop", "programdata", "oem", "windowsapps", "windowspowershell", "dotnet", "packagecache", "googlellc", "microsoftnet", "classes", "policies" };
        ListView lvP = new XpList(), lvL = new XpList();
        ImageList imgP = new ImageList(), imgL = new ImageList();
        XpText txFind; ComboBox cbShow; Label lblMsg, lblSum, lblSelName, lblSelInfo, lblSelPath, lblHint, lblEmpty; PictureBox picSel;
        XpProgress pb; XpGroup g2;
        XpButton bUn, bOpt, bDel;
        ContextMenuStrip mOpt; ToolStripMenuItem oBin, oReg, oRestore;
        ToolTip tipU = new ToolTip();
        UProg lastProg; static int rebootN;
        List<UProg> progs = new List<UProg>();
        UProg sel; bool busy, waiting, filling; volatile bool stopWait; int sortCol; bool sortAsc = true;
        static readonly int MyPid = Process.GetCurrentProcess().Id;

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern uint ExtractIconEx(string file, int index, IntPtr[] large, IntPtr[] small, uint n);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

        public UninstallPage()
        {
            Dock = DockStyle.Fill;
            // ---- barra de cima: busca, filtro, atualizar e adicionar manualmente ----
            txFind = UI.Txt(this, 0, 2, 230, "");
            Util.Cue(txFind.Box, "Search program or publisher...");
            txFind.Box.TextChanged += delegate { FillProgs(); };
            UI.Lbl(this, "Show:", 240, 6);
            cbShow = new ComboBox(); cbShow.DropDownStyle = ComboBoxStyle.DropDownList; cbShow.Font = Xp.Ui; cbShow.SetBounds(290, 2, 178, 22);
            cbShow.Items.AddRange(new object[] { "All programs", "Larger than 500 MB", "Installed in the last 30 days", "Added manually" });
            cbShow.SelectedIndex = 0; cbShow.SelectedIndexChanged += delegate { if (!filling) FillProgs(); };
            Controls.Add(cbShow);
            UI.Btn(this, "Refresh", 474, 1, 72, delegate { LoadProgs(); });
            UI.Btn(this, "Add folder/.exe...", 550, 1, 126, delegate { PickManual(); });

            // ---- lista de programas ----
            imgP.ColorDepth = ColorDepth.Depth32Bit; imgP.ImageSize = new Size(16, 16);
            lvP.SetBounds(0, 30, 676, 230); lvP.View = View.Details; lvP.FullRowSelect = true; lvP.GridLines = true; lvP.HideSelection = false; lvP.MultiSelect = false;
            lvP.BackColor = Xp.EditBg; lvP.Font = Xp.Ui; lvP.SmallImageList = imgP;
            lvP.Columns.Add("Program", 236); lvP.Columns.Add("Publisher", 150); lvP.Columns.Add("Version", 100); lvP.Columns.Add("Size", 74, HorizontalAlignment.Right); lvP.Columns.Add("Installed on", 92);
            UI.DoubleBuffer(lvP);
            lvP.ColumnClick += delegate(object o, ColumnClickEventArgs e) { if (sortCol == e.Column) sortAsc = !sortAsc; else { sortCol = e.Column; sortAsc = e.Column != 3 && e.Column != 4; } FillProgs(); };
            lvP.SelectedIndexChanged += delegate
            {
                sel = lvP.SelectedItems.Count > 0 ? lvP.SelectedItems[0].Tag as UProg : null;
                ShowSel(); UpdateButtons();
            };
            lvP.DoubleClick += delegate { if (sel != null) MainAction(); };
            lvP.KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Enter && sel != null) { e.Handled = true; e.SuppressKeyPress = true; MainAction(); } };
            Controls.Add(lvP);
            BuildProgMenu();

            // ---- faixa do programa escolhido + botao principal ----
            UStrip st = new UStrip(); st.SetBounds(0, 266, 676, 44); Controls.Add(st);
            picSel = new PictureBox(); picSel.SetBounds(7, 6, 32, 32); picSel.SizeMode = PictureBoxSizeMode.Zoom; picSel.BackColor = Color.Transparent; st.Controls.Add(picSel);
            lblSelName = UI.Lbl(st, "", 46, 6, Xp.UiBold);
            lblSelInfo = UI.Lbl(st, "", 120, 6, Xp.Ui, Xp.Dim);
            lblSelPath = UI.Lbl(st, "", 46, 23, Xp.Ui, Xp.Dim); lblSelPath.AutoSize = false; lblSelPath.AutoEllipsis = true; lblSelPath.SetBounds(46, 23, 366, 16);
            lblHint = UI.Lbl(st, "Right-click = more options", 0, 15, Xp.Ui, Xp.Dim); lblHint.AutoSize = false; lblHint.TextAlign = ContentAlignment.TopRight; lblHint.SetBounds(414, 15, 136, 16);
            bUn = UI.Btn(st, "Uninstall...", 556, 9, 112, delegate { if (waiting) { stopWait = true; return; } MainAction(); });
            bUn.Height = 26; bUn.Font = Xp.UiBold;
            tipU.SetToolTip(bUn, "Opens the program's official uninstaller and then searches what was left for you to review.");

            // ---- restos encontrados ----
            g2 = new XpGroup(); g2.Title = "Leftovers found"; g2.SetBounds(0, 316, 676, 196);
            imgL.ColorDepth = ColorDepth.Depth32Bit; imgL.ImageSize = new Size(16, 16);
            foreach (string k in new string[] { ULeft.Pasta, ULeft.Arquivo, ULeft.Atalho, ULeft.Registro, ULeft.Inicio, ULeft.Servico, ULeft.Tarefa }) imgL.Images.Add(k, KindIcon(k));
            lvL.SetBounds(10, 22, 656, 164); lvL.View = View.Details; lvL.CheckBoxes = true; lvL.FullRowSelect = true; lvL.GridLines = true; lvL.HideSelection = false; lvL.MultiSelect = true;
            lvL.BackColor = Xp.EditBg; lvL.Font = Xp.Ui; lvL.SmallImageList = imgL;
            lvL.Columns.Add("Type", 112); lvL.Columns.Add("Location", 352); lvL.Columns.Add("Size", 70, HorizontalAlignment.Right); lvL.Columns.Add("Certainty", 100);
            UI.DoubleBuffer(lvL);
            lvL.ItemChecked += delegate { UpdateSum(); };
            lvL.DoubleClick += delegate { OpenLeft(); };
            g2.Controls.Add(lvL);
            lblEmpty = new Label(); lblEmpty.AutoSize = false; lblEmpty.TextAlign = ContentAlignment.MiddleCenter; lblEmpty.ForeColor = Xp.Dim; lblEmpty.BackColor = Xp.EditBg; lblEmpty.Font = Xp.Ui;
            lblEmpty.Text = "Pick a program and click Uninstall... (or right-click › Only search leftovers).";
            lblEmpty.SetBounds(12, 80, 652, 40); g2.Controls.Add(lblEmpty); lblEmpty.BringToFront();
            Controls.Add(g2);
            BuildLeftMenu();

            // ---- status, total marcado, opcoes e remover ----
            lblMsg = UI.Lbl(this, "", 0, 518, Xp.UiBold, Xp.Dim); lblMsg.AutoSize = false; lblMsg.AutoEllipsis = true; lblMsg.SetBounds(0, 517, 676, 16);
            lblSum = UI.Lbl(this, "", 0, 546, Xp.UiBold, Xp.GroupText); lblSum.AutoSize = false; lblSum.SetBounds(0, 545, 400, 18);
            bOpt = UI.Btn(this, "Options ▾", 414, 539, 96, delegate { mOpt.Show(bOpt, new Point(0, bOpt.Height)); }); bOpt.Height = 26;
            bDel = UI.Btn(this, "Remove checked", 516, 539, 160, delegate { DoRemove(); }); bDel.Height = 26; bDel.Red = true;
            mOpt = new ContextMenuStrip();
            oBin = new ToolStripMenuItem("Folders and files go to the Recycle Bin (recoverable)"); oBin.CheckOnClick = true; oBin.Checked = Settings.Get("unin.bin", "1") == "1";
            oReg = new ToolStripMenuItem("Save a copy (.reg) of registry keys before deleting"); oReg.CheckOnClick = true; oReg.Checked = Settings.Get("unin.reg", "1") == "1";
            oRestore = new ToolStripMenuItem("Create a Windows restore point first"); oRestore.CheckOnClick = true; oRestore.Checked = Settings.Get("unin.restore", "0") == "1";
            oBin.CheckedChanged += delegate { Settings.Set("unin.bin", oBin.Checked ? "1" : "0"); };
            oReg.CheckedChanged += delegate { Settings.Set("unin.reg", oReg.Checked ? "1" : "0"); };
            oRestore.CheckedChanged += delegate { Settings.Set("unin.restore", oRestore.Checked ? "1" : "0"); };
            mOpt.Items.Add(oBin); mOpt.Items.Add(oReg); mOpt.Items.Add(oRestore);
            pb = new XpProgress(); pb.SetBounds(0, 572, 676, 12); Controls.Add(pb);

            Msg("Tip: 'high' certainty items belong to the program; 'medium' ones come unchecked — check them first.", 0);
            ShowSel(); UpdateSum(); UpdateButtons();
            Timer tk = new Timer(); tk.Interval = 100; tk.Tick += delegate { if (busy) pb.Step(); }; tk.Start();
            VisibleChanged += delegate { if (Visible && progs.Count == 0 && !busy) LoadProgs(); };
        }


        // ---------- menus do botao direito ----------
        void BuildProgMenu()
        {
            ContextMenuStrip m = new ContextMenuStrip();
            ToolStripMenuItem miUn = new ToolStripMenuItem("Uninstall and clean leftovers", null, delegate { DoUninstall(false); }); miUn.Font = new Font(m.Font, FontStyle.Bold); miUn.ShortcutKeyDisplayString = "Enter";
            ToolStripMenuItem miForce = new ToolStripMenuItem("Forced removal...", null, delegate { DoUninstall(true); });
            ToolStripMenuItem miScan = new ToolStripMenuItem("Only search leftovers", null, delegate { StartScan(sel, false, false, "Looking for leftovers..."); });
            ToolStripMenuItem miKill = new ToolStripMenuItem("End the program's processes", null, delegate { KillNow(); });
            ToolStripMenuItem miDir = new ToolStripMenuItem("Open install folder", null, delegate { if (sel != null && Directory.Exists(sel.Loc)) try { Proc.Open("explorer.exe", "\"" + sel.Loc + "\""); } catch (Exception) { } });
            ToolStripMenuItem miReg = new ToolStripMenuItem("Open key in Regedit", null, delegate { if (sel != null && sel.KeyFull.Length > 0) OpenRegedit(sel.KeyFull); });
            ToolStripMenuItem miWeb = new ToolStripMenuItem("Search the web", null, delegate
            {
                if (sel == null) return;
                try { Proc.Open("https://www.google.com/search?q=" + Uri.EscapeDataString(sel.Name + (sel.Publisher.Length > 0 ? " " + sel.Publisher : ""))); } catch (Exception) { }
            });
            ToolStripMenuItem miCopy = new ToolStripMenuItem("Copy"); miCopy.Tag = "xpcopy";
            miCopy.DropDownItems.Add(new ToolStripMenuItem("Name", null, delegate { if (sel != null) Util.Clip(sel.Name); }));
            ToolStripMenuItem cDir = new ToolStripMenuItem("Install folder", null, delegate { if (sel != null) Util.Clip(sel.Loc); });
            ToolStripMenuItem cCmd = new ToolStripMenuItem("Uninstall command", null, delegate { if (sel != null) Util.Clip(sel.Uninst); });
            miCopy.DropDownItems.Add(cDir); miCopy.DropDownItems.Add(cCmd);
            miCopy.DropDownItems.Add(new ToolStripMenuItem("Everything (name, version, folder...)", null, delegate { if (sel != null) Util.Clip(Details(sel)); }));
            ToolStripMenuItem miInfo = new ToolStripMenuItem("Details...", null, delegate { if (sel != null) MessageBox.Show(FindForm(), Details(sel), "BunoTunner - " + sel.Name, MessageBoxButtons.OK, MessageBoxIcon.Information); });
            m.Items.Add(miUn); m.Items.Add(miForce); m.Items.Add(miScan); m.Items.Add(new ToolStripSeparator());
            m.Items.Add(miKill); m.Items.Add(miDir); m.Items.Add(miReg); m.Items.Add(miWeb); m.Items.Add(new ToolStripSeparator());
            m.Items.Add(miCopy); m.Items.Add(miInfo);
            m.Opening += delegate(object o, System.ComponentModel.CancelEventArgs e)
            {
                if (sel == null) { e.Cancel = true; return; }
                bool free = !busy;
                bool hasLoc = sel.Loc.Length > 0 && Directory.Exists(sel.Loc);
                miUn.Enabled = free && !sel.Manual && sel.Uninst.Length > 0;
                miForce.Enabled = miScan.Enabled = free;
                miKill.Enabled = free && hasLoc && SafeFolder(sel.Loc);
                miDir.Enabled = hasLoc; miReg.Enabled = sel.KeyFull.Length > 0;
                cDir.Enabled = sel.Loc.Length > 0; cCmd.Enabled = sel.Uninst.Length > 0;
            };
            lvP.ContextMenuStrip = m;
        }
        void BuildLeftMenu()
        {
            ContextMenuStrip m = new ContextMenuStrip();
            ToolStripMenuItem lOpen = new ToolStripMenuItem("Open location (Explorer / Regedit)", null, delegate { OpenLeft(); }); lOpen.Font = new Font(m.Font, FontStyle.Bold);
            ToolStripMenuItem lChk = new ToolStripMenuItem("Check selected", null, delegate { foreach (ListViewItem it in lvL.SelectedItems) it.Checked = true; });
            ToolStripMenuItem lUnchk = new ToolStripMenuItem("Uncheck selected", null, delegate { foreach (ListViewItem it in lvL.SelectedItems) it.Checked = false; });
            ToolStripMenuItem lHigh = new ToolStripMenuItem("Check only high certainty", null, delegate { foreach (ListViewItem it in lvL.Items) { ULeft l = (ULeft)it.Tag; it.Checked = l.Strong && !l.Installed; } });
            ToolStripMenuItem lAll = new ToolStripMenuItem("Check all", null, delegate { foreach (ListViewItem it in lvL.Items) it.Checked = true; });
            ToolStripMenuItem lNone = new ToolStripMenuItem("Uncheck all", null, delegate { foreach (ListViewItem it in lvL.Items) it.Checked = false; });
            ToolStripMenuItem lCopy = new ToolStripMenuItem("Copy path", null, delegate
            {
                List<string> t = new List<string>(); foreach (ListViewItem it in lvL.SelectedItems) { ULeft l = (ULeft)it.Tag; t.Add(l.Target + (l.Extra.Length > 0 && l.Kind == ULeft.Inicio ? "  [" + l.Extra + "]" : "")); }
                Util.Clip(string.Join("\r\n", t.ToArray()));
            });
            lCopy.Tag = "xpcopy";
            ToolStripMenuItem lDrop = new ToolStripMenuItem("Remove from list (don't delete)", null, delegate
            {
                List<ListViewItem> rm = new List<ListViewItem>(); foreach (ListViewItem it in lvL.SelectedItems) rm.Add(it);
                foreach (ListViewItem it in rm) lvL.Items.Remove(it);
                UpdateSum();
            });
            m.Items.Add(lOpen); m.Items.Add(new ToolStripSeparator());
            m.Items.Add(lChk); m.Items.Add(lUnchk); m.Items.Add(lHigh); m.Items.Add(lAll); m.Items.Add(lNone); m.Items.Add(new ToolStripSeparator());
            m.Items.Add(lCopy); m.Items.Add(lDrop);
            m.Opening += delegate(object o, System.ComponentModel.CancelEventArgs e)
            {
                if (lvL.Items.Count == 0 || busy) { e.Cancel = true; return; }
                bool s = lvL.SelectedItems.Count > 0;
                lOpen.Enabled = lvL.SelectedItems.Count == 1; lChk.Enabled = lUnchk.Enabled = lCopy.Enabled = lDrop.Enabled = s;
            };
            lvL.ContextMenuStrip = m;
        }
        static string Details(UProg p)
        {
            return "Program: " + p.Name + "\r\n" + "Publisher: " + (p.Publisher.Length > 0 ? p.Publisher : "-") + "\r\n" + "Version: " + (p.Version.Length > 0 ? p.Version : "-") + "\r\n" +
                   "Size: " + (p.SizeKb > 0 ? Sz(p.SizeKb * 1024) : "-") + "\r\n" + "Installed on: " + (p.Date.Length > 0 ? p.Date : "-") + "\r\n" +
                   "Folder: " + (p.Loc.Length > 0 ? p.Loc : "-") + "\r\n" + "Uninstaller: " + (p.Uninst.Length > 0 ? p.Uninst : "-") + "\r\n" + "Registry: " + (p.KeyFull.Length > 0 ? p.KeyFull : "-");
        }
        // abre o Regedit ja na chave (usa o nome da raiz no idioma do Windows, ex.: "Computador")
        static void OpenRegedit(string full)
        {
            string k = full;
            if (k.StartsWith("HKLM\\")) k = "HKEY_LOCAL_MACHINE\\" + k.Substring(5);
            else if (k.StartsWith("HKCU\\")) k = "HKEY_CURRENT_USER\\" + k.Substring(5);
            try
            {
                using (RegistryKey rk = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Applets\Regedit"))
                {
                    string last = (rk.GetValue("LastKey") as string) ?? "";
                    int i = last.IndexOf('\\');
                    string rootName = "Computer";
                    if (last.Length > 0 && !last.StartsWith("HKEY_", StringComparison.OrdinalIgnoreCase)) rootName = i > 0 ? last.Substring(0, i) : last;
                    rk.SetValue("LastKey", rootName + "\\" + k);
                }
                Proc.Open("regedit.exe", "-m");
            }
            catch (Exception) { }
        }
        void OpenLeft()
        {
            if (lvL.SelectedItems.Count != 1) return;
            ULeft l = (ULeft)lvL.SelectedItems[0].Tag;
            try
            {
                switch (l.Kind)
                {
                    case ULeft.Pasta: if (Directory.Exists(l.Target)) Proc.Open("explorer.exe", "\"" + l.Target + "\""); break;
                    case ULeft.Arquivo: case ULeft.Atalho: if (File.Exists(l.Target)) Proc.Open("explorer.exe", "/select,\"" + l.Target + "\""); break;
                    case ULeft.Registro: case ULeft.Inicio: OpenRegedit(l.Target); break;
                    case ULeft.Servico: Proc.Open("services.msc"); break;
                    case ULeft.Tarefa: Proc.Open("taskschd.msc"); break;
                }
            }
            catch (Exception) { }
        }

        // icones 16x16 dos tipos de resto
        static Bitmap KindIcon(string k)
        {
            Bitmap b = new Bitmap(16, 16);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                switch (k)
                {
                    case ULeft.Pasta:
                        using (SolidBrush t = new SolidBrush(Color.FromArgb(232, 180, 40))) g.FillRectangle(t, 1, 3, 6, 3);
                        using (LinearGradientBrush f = new LinearGradientBrush(new Rectangle(1, 4, 14, 10), Color.FromArgb(255, 222, 120), Color.FromArgb(236, 176, 40), 90f)) g.FillRectangle(f, 1, 5, 14, 9);
                        using (Pen p = new Pen(Color.FromArgb(170, 120, 20))) g.DrawRectangle(p, 1, 5, 13, 8);
                        break;
                    case ULeft.Arquivo: case ULeft.Atalho:
                        g.FillRectangle(Brushes.White, 3, 1, 10, 14);
                        using (Pen p = new Pen(Color.FromArgb(120, 120, 120))) g.DrawRectangle(p, 3, 1, 9, 13);
                        using (Pen p = new Pen(Color.FromArgb(170, 170, 170))) for (int y = 5; y <= 11; y += 3) g.DrawLine(p, 5, y, 10, y);
                        if (k == ULeft.Atalho)
                        {
                            g.FillRectangle(Brushes.White, 1, 8, 7, 7);
                            using (Pen p = new Pen(Color.FromArgb(30, 90, 200), 1.6f)) { g.DrawLine(p, 2, 14, 6, 10); g.DrawLine(p, 3, 10, 6, 10); g.DrawLine(p, 6, 10, 6, 13); }
                        }
                        break;
                    case ULeft.Registro:
                        Color[] cs = { Color.FromArgb(40, 110, 210), Color.FromArgb(60, 160, 200), Color.FromArgb(90, 90, 200) };
                        Rectangle[] rs = { new Rectangle(1, 8, 6, 6), new Rectangle(8, 8, 6, 6), new Rectangle(4, 1, 6, 6) };
                        for (int i = 0; i < 3; i++) { using (SolidBrush s = new SolidBrush(cs[i])) g.FillRectangle(s, rs[i]); using (Pen p = new Pen(Color.FromArgb(30, 50, 110))) g.DrawRectangle(p, rs[i]); }
                        break;
                    case ULeft.Inicio:
                        using (SolidBrush s = new SolidBrush(Color.FromArgb(46, 154, 72))) g.FillEllipse(s, 1, 1, 14, 14);
                        g.FillPolygon(Brushes.White, new Point[] { new Point(6, 4), new Point(12, 8), new Point(6, 12) });
                        break;
                    case ULeft.Servico:
                        using (SolidBrush s = new SolidBrush(Color.FromArgb(110, 110, 120)))
                        {
                            for (int i = 0; i < 8; i++) { double a = i * Math.PI / 4; g.FillEllipse(s, (float)(8 + Math.Cos(a) * 5.5 - 2), (float)(8 + Math.Sin(a) * 5.5 - 2), 4, 4); }
                            g.FillEllipse(s, 2, 2, 12, 12);
                        }
                        g.FillEllipse(Brushes.White, 6, 6, 4, 4);
                        break;
                    case ULeft.Tarefa:
                        g.FillEllipse(Brushes.White, 1, 1, 14, 14);
                        using (Pen p = new Pen(Color.FromArgb(40, 90, 170), 1.4f)) { g.DrawEllipse(p, 1, 1, 13, 13); g.DrawLine(p, 8, 8, 8, 4); g.DrawLine(p, 8, 8, 11, 9); }
                        break;
                }
            }
            return b;
        }
        // icone do programa: "arquivo.exe,indice" ou .ico do DisplayIcon
        static Bitmap IconOf(string spec, bool large)
        {
            if (string.IsNullOrEmpty(spec)) return null;
            string f = spec.Trim(); int idx = 0;
            int c = f.LastIndexOf(',');
            if (c > 2) { int v; if (int.TryParse(f.Substring(c + 1).Trim(), out v)) { idx = v; f = f.Substring(0, c); } }
            f = Environment.ExpandEnvironmentVariables(f.Trim().Trim('"'));
            try { if (!File.Exists(f)) return null; } catch (Exception) { return null; }
            IntPtr[] h = new IntPtr[1];
            try
            {
                uint n = large ? ExtractIconEx(f, idx, h, null, 1) : ExtractIconEx(f, idx, null, h, 1);
                if (n > 0 && h[0] != IntPtr.Zero) using (Icon ic = System.Drawing.Icon.FromHandle(h[0])) return ic.ToBitmap();
            }
            catch (Exception) { }
            finally { if (h[0] != IntPtr.Zero) DestroyIcon(h[0]); }
            return null;
        }
        static string Sz(long b)
        {
            if (b >= 1073741824L) return (b / 1073741824.0).ToString("0.00") + " GB";
            if (b >= 1048576L) return (b / 1048576.0).ToString(b >= 104857600L ? "0" : "0.#") + " MB";
            return Math.Max(1, b / 1024) + " KB";
        }

        void UpdateButtons()
        {
            bool ok = sel != null && !busy;
            if (waiting) { bUn.Enabled = true; bUn.Text = "I'm done"; }
            else { bUn.Enabled = ok; bUn.Text = (sel != null && (sel.Manual || sel.Uninst.Length == 0) ? "Forced removal..." : "Uninstall..."); }
            bDel.Enabled = !busy && lvL.CheckedItems.Count > 0;
        }
        // 0 = normal, 1 = deu certo (verde), 2 = problema (vermelho)
        void Msg(string t, int kind) { lblMsg.Text = t; lblMsg.ForeColor = kind == 1 ? Xp.Good : kind == 2 ? Xp.Bad : Xp.Dim; }
        void Busy(bool b, string t)
        {
            busy = b; pb.Marquee = b; pb.Value = 0; if (t != null) Msg(t, 0);
            UpdateButtons();
        }
        void MainAction()
        {
            if (sel == null || busy) return;
            DoUninstall(sel.Manual || sel.Uninst.Length == 0);
        }
        void ShowSel()
        {
            UProg p = sel;
            if (p == null)
            {
                picSel.Image = null; lblSelName.Text = "No program selected"; lblSelInfo.Text = "";
                lblSelPath.Text = "Pick a program from the list (or add a folder/.exe).";
                return;
            }
            Bitmap ic = IconOf(p.Icon, true);
            if (ic == null) ic = AppIcons.Letter(p.Name.Length > 0 ? p.Name : "?", 32);
            Image old = picSel.Image; picSel.Image = ic; if (old != null) old.Dispose();
            lblSelName.Text = p.Name;
            List<string> inf = new List<string>();
            if (p.Publisher.Length > 0) inf.Add(p.Publisher);
            if (p.Version.Length > 0) inf.Add(p.Version == "(manual)" ? "added manually" : "v" + p.Version);
            if (p.SizeKb > 0) inf.Add(Sz(p.SizeKb * 1024));
            lblSelInfo.Text = inf.Count > 0 ? "· " + string.Join(" · ", inf.ToArray()) : "";
            lblSelInfo.Left = lblSelName.Right + 2;
            string un = p.Uninst.Length == 0 ? "no uninstaller (use Forced removal)" : "uninstaller: " + UninstExe(p.Uninst);
            lblSelPath.Text = (p.Loc.Length > 0 ? p.Loc : "(unknown folder)") + " · " + un;
        }
        static string UninstExe(string cmd)
        {
            string c = cmd.Trim();
            if (Regex.IsMatch(c, "msiexec", RegexOptions.IgnoreCase)) return "Windows Installer (MSI)";
            Match m = Regex.Match(c, "^\"([^\"]+)\"|^(\\S+\\.exe)", RegexOptions.IgnoreCase);
            string f = m.Success ? (m.Groups[1].Success && m.Groups[1].Value.Length > 0 ? m.Groups[1].Value : m.Groups[2].Value) : c;
            try { return Path.GetFileName(f); } catch (Exception) { return f; }
        }
        void UpdateSum()
        {
            int n = lvL.CheckedItems.Count; long t = 0;
            foreach (ListViewItem it in lvL.CheckedItems) { ULeft l = (ULeft)it.Tag; if (l.Size > 0) t += l.Size; }
            lblSum.Text = lvL.Items.Count == 0 ? "" : n == 0 ? "No item checked" : n + " of " + lvL.Items.Count + " checked" + (t > 0 ? " · " + Sz(t) : "");
            lblEmpty.Visible = lvL.Items.Count == 0;
            g2.Title = "Leftovers found" + (lastProg != null && lvL.Items.Count > 0 ? " — " + lastProg.Name + " (" + lvL.Items.Count + ")" : "");
            UpdateButtons();
        }

        // ----- lista de programas instalados -----
        void LoadProgs() { LoadProgs(null, 0); }
        // fim (v1.75) = mensagem que continua na tela depois de reler a lista (o resultado da remocao sumia na hora)
        void LoadProgs(string fim, int cor)
        {
            if (busy) return;
            Busy(true, "Reading the list of installed programs...");
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                List<UProg> l = new List<UProg>();
                try
                {
                    ReadUninstall(Registry.LocalMachine, "HKLM", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", l);
                    ReadUninstall(Registry.LocalMachine, "HKLM", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall", l);
                    ReadUninstall(Registry.CurrentUser, "HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", l);
                }
                catch (Exception) { }
                // icones (um por arquivo, em segundo plano)
                Dictionary<string, Bitmap> ics = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
                foreach (UProg p in l)
                {
                    if (p.Icon.Length == 0 || ics.ContainsKey(p.Icon)) continue;
                    Bitmap b = null; try { b = IconOf(p.Icon, false); } catch (Exception) { }
                    ics[p.Icon] = b;
                }
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        List<UProg> manual = progs.FindAll(delegate(UProg x) { return x.Manual; });
                        progs = l; progs.AddRange(manual);
                        lvP.SmallImageList = null; imgP.Images.Clear();
                        Dictionary<string, int> at = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                        foreach (UProg p in progs)
                        {
                            Bitmap b; int ix;
                            if (p.Icon.Length > 0 && at.TryGetValue(p.Icon, out ix)) { p.Img = ix; continue; }
                            if (p.Icon.Length > 0 && ics.TryGetValue(p.Icon, out b) && b != null) { imgP.Images.Add(b); p.Img = imgP.Images.Count - 1; at[p.Icon] = p.Img; continue; }
                            if (p.Manual && p.Icon.Length > 0) { Bitmap mb = IconOf(p.Icon, false); if (mb != null) { imgP.Images.Add(mb); p.Img = imgP.Images.Count - 1; continue; } }
                            imgP.Images.Add(AppIcons.Letter(p.Name.Length > 0 ? p.Name : "?", 16)); p.Img = imgP.Images.Count - 1;
                        }
                        lvP.SmallImageList = imgP;
                        long tot = 0; foreach (UProg p in l) tot += p.SizeKb;
                        filling = true;
                        int si = cbShow.SelectedIndex; cbShow.Items[0] = "All programs (" + progs.Count + ")"; if (cbShow.SelectedIndex != si) cbShow.SelectedIndex = si;
                        filling = false;
                        FillProgs(); Busy(false, null);
                        if (fim != null) Msg(fim, cor); else Msg("Done: " + l.Count + " programs" + (tot > 0 ? " · " + Sz(tot * 1024) + " in total" : "") + ". Pick one from the list (right-click = more options).", 0);
                    }));
                }
                catch (Exception) { }
            });
        }
        static string V(RegistryKey k, string n) { try { object o = k.GetValue(n); return o == null ? "" : o.ToString().Trim(); } catch (Exception) { return ""; } }
        static void ReadUninstall(RegistryKey root, string hive, string path, List<UProg> into)
        {
            using (RegistryKey rk = root.OpenSubKey(path))
            {
                if (rk == null) return;
                foreach (string sn in rk.GetSubKeyNames())
                {
                    try
                    {
                        using (RegistryKey k = rk.OpenSubKey(sn))
                        {
                            if (k == null) continue;
                            string name = V(k, "DisplayName");
                            if (name.Length == 0 || V(k, "SystemComponent") == "1" || V(k, "ParentKeyName").Length > 0) continue;
                            if (V(k, "ReleaseType") == "Update" || V(k, "ReleaseType") == "Hotfix") continue;
                            UProg p = new UProg();
                            p.Name = name; p.Publisher = V(k, "Publisher"); p.Version = V(k, "DisplayVersion");
                            p.Loc = V(k, "InstallLocation").Trim('"').TrimEnd('\\');
                            p.Uninst = V(k, "UninstallString"); p.KeyFull = hive + "\\" + path + "\\" + sn;
                            p.Icon = V(k, "DisplayIcon");
                            long kb; if (long.TryParse(V(k, "EstimatedSize"), out kb)) p.SizeKb = kb;
                            string d = V(k, "InstallDate");
                            if (d.Length == 8) p.Date = d.Substring(0, 4) + "-" + d.Substring(4, 2) + "-" + d.Substring(6, 2);   // v1.71: ano-mes-dia, como no resto do programa
                            if (p.Loc.Length == 0)
                            {
                                string ico = p.Icon.Trim('"');
                                int c = ico.IndexOf(','); if (c > 0) ico = ico.Substring(0, c);
                                try { if (ico.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(ico)) p.Loc = Path.GetDirectoryName(ico); } catch (Exception) { }
                            }
                            into.Add(p);
                        }
                    }
                    catch (Exception) { }
                }
            }
        }
        void FillProgs()
        {
            string f = txFind.Box.Text.Trim().ToLower();
            int show = cbShow.SelectedIndex; string lim = DateTime.Today.AddDays(-30).ToString("yyyyMMdd");
            List<UProg> l = progs.FindAll(delegate(UProg x)
            {
                if (f.Length > 0 && !x.Name.ToLower().Contains(f) && !x.Publisher.ToLower().Contains(f)) return false;
                if (show == 1) return x.SizeKb >= 500L * 1024;
                if (show == 2) { string k = DateKey(x.Date); return k.Length > 0 && string.CompareOrdinal(k, lim) >= 0; }
                if (show == 3) return x.Manual;
                return true;
            });
            int sc = sortCol; bool asc = sortAsc;
            l.Sort(delegate(UProg a, UProg b)
            {
                int r;
                if (sc == 3) r = a.SizeKb.CompareTo(b.SizeKb);
                else if (sc == 4) r = string.CompareOrdinal(DateKey(a.Date), DateKey(b.Date));
                else
                {
                    string x = sc == 1 ? a.Publisher : sc == 2 ? a.Version : a.Name, y = sc == 1 ? b.Publisher : sc == 2 ? b.Version : b.Name;
                    r = string.Compare(x, y, StringComparison.CurrentCultureIgnoreCase);
                }
                return asc ? r : -r;
            });
            UProg keep = sel;
            lvP.BeginUpdate(); lvP.Items.Clear();
            foreach (UProg p in l)
            {
                ListViewItem it = new ListViewItem(p.Name, p.Img);
                it.SubItems.Add(p.Publisher); it.SubItems.Add(p.Version);
                it.SubItems.Add(p.SizeKb > 0 ? Sz(p.SizeKb * 1024) : "");
                it.SubItems.Add(p.Date);
                it.Tag = p;
                if (p.Manual) it.ForeColor = Xp.Good;
                lvP.Items.Add(it);
                if (keep != null && p == keep) it.Selected = true;
            }
            lvP.EndUpdate();
            for (int i = 0; i < lvP.Columns.Count; i++)
            {
                string t = lvP.Columns[i].Text.TrimEnd(' ', '▲', '▼');
                lvP.Columns[i].Text = t + (i == sortCol ? (sortAsc ? " ▲" : " ▼") : "");
            }
            if (lvP.SelectedItems.Count == 0 && sel != null) { sel = null; ShowSel(); UpdateButtons(); }
            else if (lvP.SelectedItems.Count > 0) lvP.SelectedItems[0].EnsureVisible();
        }
        static string DateKey(string d) { return d.Length == 10 ? d.Replace("-", "") : ""; }

        void PickManual()
        {
            string path = null;
            int r = AskPick();
            if (r == 0) return;
            if (r == 1)
            {
                using (FolderBrowserDialog fd = new FolderBrowserDialog())
                {
                    fd.Description = "Choose the program folder";
                    if (fd.ShowDialog(this) != DialogResult.OK) return;
                    path = fd.SelectedPath;
                }
            }
            else
            {
                using (OpenFileDialog od = new OpenFileDialog())
                {
                    od.Filter = "Programs (*.exe)|*.exe|All|*.*";
                    if (od.ShowDialog(this) != DialogResult.OK) return;
                    path = od.FileName;
                }
            }
            UProg p = new UProg(); p.Manual = true;
            string folder = Directory.Exists(path) ? path : Path.GetDirectoryName(path);
            string nm = Directory.Exists(path) ? new DirectoryInfo(path).Name : Path.GetFileNameWithoutExtension(path);
            try { if (File.Exists(path)) { p.Icon = path; FileVersionInfo vi = FileVersionInfo.GetVersionInfo(path); if (!string.IsNullOrEmpty(vi.ProductName)) nm = vi.ProductName.Trim(); if (!string.IsNullOrEmpty(vi.CompanyName)) p.Publisher = vi.CompanyName.Trim(); } } catch (Exception) { }
            p.Name = nm; p.Loc = folder.TrimEnd('\\'); p.Version = "(manual)";
            if (!SafeFolder(p.Loc)) { MessageBox.Show("This folder is protected by the system and can't be used here:\n" + p.Loc, "BunoTunner", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            Bitmap ib = IconOf(p.Icon, false);
            imgP.Images.Add(ib ?? AppIcons.Letter(p.Name.Length > 0 ? p.Name : "?", 16)); p.Img = imgP.Images.Count - 1;
            progs.Insert(0, p);
            sortCol = -1; txFind.Box.Text = ""; if (cbShow.SelectedIndex != 0 && cbShow.SelectedIndex != 3) cbShow.SelectedIndex = 0;
            sel = p; FillProgs(); ShowSel(); UpdateButtons();
            Msg("Added: " + p.Name + ". Use 'Forced removal' or 'Only search leftovers' (right-click).", 0);
        }

        // pergunta com botoes Pasta / Exe / Cancelar: 1 = pasta, 2 = exe, 0 = cancelar
        int AskPick()
        {
            int res = 0;
            using (Form f = new Form())
            {
                f.Text = "BunoTunner - Add manually"; f.FormBorderStyle = FormBorderStyle.FixedDialog; f.StartPosition = FormStartPosition.CenterParent;
                f.MaximizeBox = false; f.MinimizeBox = false; f.ShowInTaskbar = false; f.ClientSize = new Size(380, 120); f.BackColor = Xp.Face; f.Font = Xp.Ui;
                Label l = new Label(); l.Text = "Use this for programs that do not appear in the list (portable ones, leftovers of something already removed, etc.).\n\nWhat do you want to choose?";
                l.SetBounds(14, 12, 352, 56); l.ForeColor = Xp.Text; f.Controls.Add(l);
                XpButton bp = new XpButton(); bp.Text = "Folder"; bp.SetBounds(30, 80, 100, 28); bp.Click += delegate { res = 1; f.Close(); }; f.Controls.Add(bp);
                XpButton be = new XpButton(); be.Text = "Exe"; be.SetBounds(140, 80, 100, 28); be.Click += delegate { res = 2; f.Close(); }; f.Controls.Add(be);
                XpButton bc = new XpButton(); bc.Text = "Cancel"; bc.SetBounds(250, 80, 100, 28); bc.Click += delegate { res = 0; f.Close(); }; f.Controls.Add(bc);
                f.CancelButton = null;
                f.ShowDialog(this);
            }
            return res;
        }

        // ----- nomes e seguranca -----
        static string Core(string name)
        {
            string s = Regex.Replace(name ?? "", @"\([^)]*\)|\[[^\]]*\]", " ");
            s = Regex.Replace(s, @"\b[vV]?\d+([.\-_]\d+)*\b", " ");
            s = Regex.Replace(s, @"\b(x64|x86|64-bit|32-bit|64bit|32bit|edition|version|versao)\b", " ", RegexOptions.IgnoreCase);
            return Regex.Replace(s, @"\s+", " ").Trim();
        }
        static bool IsGeneric(string n) { foreach (string g in Generic) if (n == g) return true; return false; }
        static bool WeakName(string nc) { return nc.Length < 4 || IsGeneric(nc); }
        // pasta/chave da EMPRESA (ex.: "Corsair" para o "Corsair iCUE"): olha um nivel dentro dela, nunca apaga ela inteira
        static bool VendorDir(string n, string np) { return np.Length >= 4 && (n == np || n.Length >= 4 && np.StartsWith(n) && !IsGeneric(n)); }
        // o texto cita a pasta do programa (com separador depois: "C:\Jogos\Steam" nao casa com "C:\Jogos\SteamVR")
        static bool InDir(string text, string loc)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(loc)) return false;
            int i = 0;
            while ((i = text.IndexOf(loc, i, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                int e = i + loc.Length;
                if (e >= text.Length || "\\\"' <;,/".IndexOf(text[e]) >= 0) return true;
                i = e;
            }
            return false;
        }
        static string[] ProtectedDirs()
        {
            List<string> l = new List<string>();
            l.Add(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            l.Add(Environment.GetFolderPath(Environment.SpecialFolder.System));
            l.Add(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
            l.Add(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
            l.Add(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData));
            l.Add(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            l.Add(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
            l.Add(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
            l.Add(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
            l.Add(Environment.GetFolderPath(Environment.SpecialFolder.Desktop));
            l.Add(Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles));
            l.Add(Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFilesX86));
            l.Add(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu));
            l.Add(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu));
            l.Add(Environment.GetFolderPath(Environment.SpecialFolder.Programs));
            l.Add(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms));
            l.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"));
            try { l.Add(Path.Combine(Directory.GetParent(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)).FullName, "LocalLow")); } catch (Exception) { }
            return l.ToArray();
        }
        // pasta valida para apagar: nao e raiz de disco, nem pasta do sistema, nem uma das pastas-mae protegidas, nem pasta generica/de fabricante dentro delas
        static bool SafeFolder(string p)
        {
            try
            {
                if (string.IsNullOrEmpty(p)) return false;
                string full = Path.GetFullPath(p).TrimEnd('\\');
                if (full.Length < 4 || Path.GetPathRoot(full).TrimEnd('\\').Equals(full, StringComparison.OrdinalIgnoreCase)) return false;
                string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                if (full.StartsWith(win, StringComparison.OrdinalIgnoreCase)) return false;
                string parent = Path.GetDirectoryName(full) ?? "", nm = Util.Norm(Path.GetFileName(full));
                foreach (string d in ProtectedDirs())
                {
                    if (string.IsNullOrEmpty(d)) continue;
                    string dd = d.TrimEnd('\\');
                    if (full.Equals(dd, StringComparison.OrdinalIgnoreCase)) return false;
                    if (parent.Equals(dd, StringComparison.OrdinalIgnoreCase) && IsGeneric(nm)) return false;
                }
                string[] parts = full.Split('\\');
                return parts.Length >= 3;
            }
            catch (Exception) { return false; }
        }
        static bool SafeFile(string p)
        {
            try
            {
                string full = Path.GetFullPath(p);
                string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                return !full.StartsWith(win, StringComparison.OrdinalIgnoreCase) && Path.GetPathRoot(full).TrimEnd('\\').Length < full.TrimEnd('\\').Length;
            }
            catch (Exception) { return false; }
        }
        // chaves que nunca sao apagadas: fora de SOFTWARE, Classes/Policies, a chave inteira de um fabricante e tudo do SOFTWARE\Microsoft
        // (menos a entrada do proprio programa em ...\CurrentVersion\Uninstall\<id>)
        static bool ProtectedKey(string full)
        {
            string sub; RegistryKey root = RegRoot(full, out sub);
            if (root == null || sub.Length < 12 || sub.IndexOf('\\') < 0) return true;
            string[] p = sub.Split('\\');
            if (!p[0].Equals("SOFTWARE", StringComparison.OrdinalIgnoreCase)) return true;
            int i = 1;
            if (p.Length > 1 && p[1].Equals("WOW6432Node", StringComparison.OrdinalIgnoreCase)) i = 2;
            if (p.Length <= i) return true;
            string top = p[i];
            foreach (string b in new string[] { "Classes", "Policies", "RegisteredApplications", "Clients", "Wow6432Node" })
                if (top.Equals(b, StringComparison.OrdinalIgnoreCase)) return true;
            if (top.Equals("Microsoft", StringComparison.OrdinalIgnoreCase))
                return !(p.Length > i + 4 && p[i + 1].Equals("Windows", StringComparison.OrdinalIgnoreCase) && p[i + 2].Equals("CurrentVersion", StringComparison.OrdinalIgnoreCase) && p[i + 3].Equals("Uninstall", StringComparison.OrdinalIgnoreCase));
            if (p.Length == i + 1 && IsGeneric(Util.Norm(top))) return true;
            return false;
        }
        static bool KeyExists(string full)
        {
            if (string.IsNullOrEmpty(full)) return false;
            string sub; RegistryKey root = RegRoot(full, out sub);
            if (root == null) return false;
            try { using (RegistryKey k = root.OpenSubKey(sub)) return k != null; } catch (Exception) { return true; }
        }

        // ----- desinstalar -----
        void DoUninstall(bool force)
        {
            if (sel == null || busy) return;
            UProg p = sel;
            if (!force)
            {
                if (p.Uninst.Length == 0) { Msg("This item has no uninstaller. Use 'Forced removal'.", 2); return; }
                if (MessageBox.Show("Uninstall \"" + p.Name + "\"?\n\n1) The official uninstaller will open (follow its screens).\n2) When it finishes (including the copies it opens in %TEMP%), BunoTunner looks for leftovers for you to review.", "BunoTunner - Uninstall", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                Action go = delegate { LaunchUninstaller(p); };
                if (oRestore.Checked) RestorePoint(p.Name, go); else go();
            }
            else
            {
                if (MessageBox.Show("FORCED REMOVAL of \"" + p.Name + "\"\n\nThis does NOT use the uninstaller: it ends the program's processes, stops its services and lists everything that belongs to it (folder, registry, startup, tasks) for you to delete.\n\nNothing is deleted before you review and confirm the list. Continue?", "BunoTunner - Forced removal", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
                Action go = delegate { StartScan(p, true, true, "Ending processes and searching leftovers..."); };
                if (oRestore.Checked) RestorePoint(p.Name, go); else go();
            }
        }
        static readonly Regex UnRx = new Regex(@"^(au_|un_a|un_\w*|unins\d*|uninst\w*|uninstall\w*|_iu\w*|.*\.tmp)$", RegexOptions.IgnoreCase);
        // v1.75: desinstalador sem aspas e com espaco no caminho ("C:\Program Files\Foo\uninst.exe /S"): o cmd tentava abrir "C:\Program" e nada acontecia.
        // Poe aspas no menor pedaco terminado em .exe/.bat/.cmd que existe no disco
        public static string Aspas(string cmd)
        {
            string c = (cmd ?? "").Trim();
            if (c.Length == 0 || c[0] == '"' || c.IndexOf(' ') < 0) return c;
            foreach (Match m in Regex.Matches(c, @"\.(exe|bat|cmd|com)(?=\s|$)", RegexOptions.IgnoreCase))
            {
                string f = c.Substring(0, m.Index + m.Length);
                try { if (f.IndexOf(' ') >= 0 && File.Exists(Environment.ExpandEnvironmentVariables(f))) return "\"" + f + "\"" + c.Substring(f.Length); } catch (Exception) { }
            }
            return c;
        }
        void LaunchUninstaller(UProg p)
        {
            Busy(true, null); waiting = true; stopWait = false; UpdateButtons();
            Msg("Uninstaller open: finish its screens. The leftover search starts when it ends (or click 'I'm done').", 0);
            string cmd = p.Uninst;
            if (Regex.IsMatch(cmd, @"msiexec", RegexOptions.IgnoreCase)) cmd = Regex.Replace(cmd, @"/I(\s*\{)", "/X$1", RegexOptions.IgnoreCase);
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string err = null; bool waitedKids = false;
                HashSet<int> before = new HashSet<int>();
                foreach (Process x in Process.GetProcesses()) { before.Add(x.Id); x.Dispose(); }
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/c \"" + Aspas(cmd) + "\"");
                    psi.UseShellExecute = false; psi.CreateNoWindow = true;
                    using (Process pr = Process.Start(psi)) { while (!pr.WaitForExit(500)) if (stopWait) break; }
                    // muitos desinstaladores (NSIS, Inno...) se copiam para o %TEMP% e fecham na hora: espera essas copias tambem
                    if (!stopWait) waitedKids = WaitChildren(before, p);
                }
                catch (Exception ex) { err = ex.Message; }
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        waiting = false; Busy(false, null);
                        if (err != null) { Msg("Failed to open the uninstaller: " + err, 2); return; }
                        if (!p.Manual && KeyExists(p.KeyFull))
                        {
                            Msg("The uninstaller finished, but the program still shows as installed (cancelled or needs a restart). Nothing was searched; if you want, use right-click › Only search leftovers.", 2);
                            return;
                        }
                        progs.Remove(p); if (sel == p) sel = null; FillProgs(); ShowSel();
                        StartScan(p, false, false, (waitedKids ? "The official uninstaller finished (BunoTunner also waited for what it opened in %TEMP%). Searching leftovers..." : "The official uninstaller finished. Searching leftovers..."));
                    }));
                }
                catch (Exception) { }
            });
        }
        // espera os processos que o desinstalador abriu (copia no %TEMP%, unins000, Un_A.exe, coisas da pasta do programa). true = esperou algum
        bool WaitChildren(HashSet<int> before, UProg p)
        {
            string tmp = Path.GetTempPath().TrimEnd('\\') + "\\", wtmp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp") + "\\";
            string loc = string.IsNullOrEmpty(p.Loc) ? null : p.Loc.TrimEnd('\\') + "\\";
            DateTime limit = DateTime.Now.AddHours(3); int quiet = 0; bool saw = false;
            while (!stopWait && DateTime.Now < limit)
            {
                bool any = false;
                foreach (Process x in Process.GetProcesses())
                {
                    try
                    {
                        if (!any && !before.Contains(x.Id) && x.Id != MyPid)
                        {
                            string f = ProcTune.PathOf(x.Id);
                            if ((f.Length > 0 && (f.StartsWith(tmp, StringComparison.OrdinalIgnoreCase) || f.StartsWith(wtmp, StringComparison.OrdinalIgnoreCase) || (loc != null && f.StartsWith(loc, StringComparison.OrdinalIgnoreCase)))) || UnRx.IsMatch(x.ProcessName)) any = true;
                        }
                    }
                    catch (Exception) { }
                    finally { x.Dispose(); }
                }
                if (any) { saw = true; quiet = 0; } else if (++quiet >= 3) break;   // 3 s seguidos sem nenhum: terminou
                System.Threading.Thread.Sleep(1000);
            }
            return saw;
        }
        void KillNow()
        {
            if (sel == null) return;
            if (string.IsNullOrEmpty(sel.Loc) || !SafeFolder(sel.Loc)) { Msg("I don't know this program's folder; use 'Add folder/.exe' to point to it.", 2); return; }
            List<string> run = RunningIn(sel);
            if (run.Count == 0) { Msg("No process of this program is running.", 0); return; }
            if (MessageBox.Show("End these processes of \"" + sel.Name + "\"?\n\n" + string.Join(", ", run.ToArray()) + "\n\n" + "Unsaved work in them will be lost.", "BunoTunner", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
            int n = KillProcs(sel);
            Msg(n > 0 ? n + " process(es) ended." : "No process of this program is running.", n > 0 ? 1 : 0);
        }
        // nomes dos processos abertos que rodam da pasta do programa
        static List<string> RunningIn(UProg p)
        {
            List<string> l = new List<string>();
            if (p == null || string.IsNullOrEmpty(p.Loc) || !SafeFolder(p.Loc)) return l;
            string root = p.Loc.TrimEnd('\\') + "\\";
            foreach (Process pr in Process.GetProcesses())
            {
                try { if (pr.Id != MyPid) { string f = ProcTune.PathOf(pr.Id); if (f.StartsWith(root, StringComparison.OrdinalIgnoreCase)) { string n = Path.GetFileName(f); if (!l.Contains(n)) l.Add(n); } } }
                catch (Exception) { }
                finally { pr.Dispose(); }
            }
            return l;
        }
        static int KillProcs(UProg p)
        {
            int n = 0;
            if (string.IsNullOrEmpty(p.Loc) || !SafeFolder(p.Loc)) return 0;
            string root = p.Loc.TrimEnd('\\') + "\\";
            try
            {
                using (RegistryKey sk = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services"))
                    if (sk != null)
                        foreach (string sn in sk.GetSubKeyNames())
                            using (RegistryKey k = sk.OpenSubKey(sn))
                                if (k != null && InDir(V(k, "ImagePath"), p.Loc.TrimEnd('\\'))) { int c; Proc.Run("sc.exe", "stop \"" + sn + "\"", 10000, out c); }
            }
            catch (Exception) { }
            foreach (Process pr in Process.GetProcesses())
            {
                try
                {
                    if (pr.Id == MyPid) continue;
                    string f = ProcTune.PathOf(pr.Id);
                    if (f.StartsWith(root, StringComparison.OrdinalIgnoreCase)) { pr.Kill(); pr.WaitForExit(2000); n++; }
                }
                catch (Exception) { }
                finally { pr.Dispose(); }
            }
            return n;
        }
        // ponto de restauracao em segundo plano (antes travava a janela por ate 2 minutos)
        void RestorePoint(string name, Action then)
        {
            Busy(true, "Creating restore point (may take a minute)...");
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                // v1.71: o Windows so cria 1 ponto por 24 h e, no limite, o comando termina sem erro e so avisa: dizia "created" sem ter criado (mesma
                // checagem dos drivers). Nome do programa sem o espaco ("Buno Tunner")
                int code; string script = "try { $w=$null; Checkpoint-Computer -Description 'BunoTunner - before removing " + name.Replace("'", "").Replace("\"", "") + "' -RestorePointType MODIFY_SETTINGS -ErrorAction Stop -WarningAction SilentlyContinue -WarningVariable w; if ($w) { 'EXISTS' } else { 'OK' } } catch { 'FAIL' }";
                string rp = Proc.Run("powershell.exe", "-NoProfile -NonInteractive -Command \"" + script + "\"", 120000, out code).Trim();
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        Busy(false, null);
                        Msg(rp.EndsWith("OK") ? "Restore point created." : rp.EndsWith("EXISTS") ? "There is already a restore point from the last 24 h (Windows only creates one per day); it works as the point to go back to." : "Could not create the restore point (System Protection may be off). Continuing.", rp.EndsWith("OK") || rp.EndsWith("EXISTS") ? 1 : 2);
                        then();
                    }));
                }
                catch (Exception) { }
            });
        }

        // ----- busca de restos -----
        // forced = remocao forcada (o programa vai ser apagado mesmo); kill = encerra os processos antes de procurar
        void StartScan(UProg p, bool forced, bool kill, string msg)
        {
            if (p == null || busy) return;
            Busy(true, msg);
            lastProg = p;
            lvL.Items.Clear(); UpdateSum();
            bool installed = !forced && !p.Manual && KeyExists(p.KeyFull);
            List<UProg> outros = progs.FindAll(delegate(UProg x) { return x != p && !x.Manual && x.KeyFull != p.KeyFull && KeyExists(x.KeyFull); });
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                List<ULeft> res = new List<ULeft>();
                string err = null; int killed = 0;
                try { if (kill) killed = KillProcs(p); res = Scan(p, installed); Compartilhado(p, res, outros); } catch (Exception ex) { err = ex.Message; }
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        lvL.BeginUpdate();
                        foreach (ULeft l in res)
                        {
                            ListViewItem it = new ListViewItem(l.Kind, l.Kind);
                            it.UseItemStyleForSubItems = false;
                            it.SubItems.Add(l.Target + (l.Extra.Length > 0 ? "   [" + l.Extra + "]" : ""));
                            it.SubItems.Add(l.Size >= 0 ? Sz(l.Size) : "");
                            ListViewItem.ListViewSubItem cs = it.SubItems.Add(l.Installed ? "still installed" : l.Strong ? "high" : "medium");
                            cs.Font = Xp.UiBold; cs.ForeColor = l.Installed ? Xp.Bad : l.Strong ? Xp.Good : Color.FromArgb(214, 140, 0);
                            it.Tag = l; it.Checked = l.Strong && !installed;
                            if (!l.Strong || installed) { it.ForeColor = Xp.Dim; it.SubItems[1].ForeColor = Xp.Dim; }
                            lvL.Items.Add(it);
                        }
                        lvL.EndUpdate();
                        Busy(false, null); UpdateSum();
                        if (err != null) Msg("Search error: " + err, 2);
                        else if (res.Count == 0) Msg("Nothing left: no leftovers found for " + p.Name + ".", 1);
                        else if (installed) Msg("The program is still installed: nothing comes checked. To really remove it use Uninstall or Forced removal.", 2);
                        else Msg((killed > 0 ? killed + " process(es) ended. " : "") + res.Count + " item(s) found. Review them (only high-certainty ones come checked) and click 'Remove checked'.", 1);
                    }));
                }
                catch (Exception) { }
            });
        }
        static long DirSize(string d, ref int budget)
        {
            long t = 0;
            try
            {
                foreach (string f in Directory.GetFiles(d)) { if (--budget < 0) return t; try { t += new FileInfo(f).Length; } catch (Exception) { } }
                foreach (string s in Directory.GetDirectories(d)) { if (budget < 0) return t; if (!Arvore.Link(s)) t += DirSize(s, ref budget); }
            }
            catch (Exception) { }
            return t;
        }

        static bool NameHit(string fname, string nc, string np, out bool strong)
        {
            strong = false;
            string n = Util.Norm(fname);
            if (n.Length == 0 || WeakName(nc) || IsGeneric(n)) return false;
            if (n == nc) { strong = true; return true; }
            if (np.Length >= 4 && n.Length < nc.Length && np.StartsWith(n)) return false;   // nome da empresa, nao do programa
            if (nc.Length >= 6 && (n.StartsWith(nc) || nc.StartsWith(n) && n.Length >= 6)) return true;
            return false;
        }

        // v1.75: pasta ou chave que outro programa AINDA instalado tambem usa nao vem marcada: ao tirar o Python 3.12 com o 3.13 no PC, a pasta "Python"
        // (que guarda os dois) vinha como certeza alta; o mesmo com o PostgreSQL 15 e 16, com os dados
        public static int Compartilhado(UProg p, List<ULeft> res, List<UProg> outros)
        {
            string nc = Util.Norm(Core(p.Name)), loc = (p.Loc ?? "").TrimEnd('\\'); int n = 0;
            foreach (ULeft l in res)
            {
                if (!l.Strong || l.Installed) continue;
                bool dir = l.Kind == ULeft.Pasta, minha = (dir && loc.Length > 0 && string.Equals(l.Target.TrimEnd('\\'), loc, StringComparison.OrdinalIgnoreCase)) || l.Target == p.KeyFull;
                foreach (UProg o in outros)
                {
                    bool nome = !minha && l.Kind != ULeft.Servico && nc.Length > 0 && Util.Norm(Core(o.Name)) == nc && !(loc.Length > 0 && (InDir(l.Target, loc) || InDir(l.Extra, loc)));
                    bool dentro = dir && !string.IsNullOrEmpty(o.Loc) && (o.Loc.TrimEnd('\\') + "\\").StartsWith(l.Target.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
                    if (!nome && !dentro) continue;
                    l.Strong = false; l.Extra = (l.Extra.Length > 0 ? l.Extra + "; " : "") + "also used by " + o.Name; n++; break;
                }
            }
            return n;
        }

        static List<ULeft> Scan(UProg p, bool installed)
        {
            List<ULeft> res = new List<ULeft>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string core = Core(p.Name), nc = Util.Norm(core), np = Util.Norm(p.Publisher);
            string loc = (p.Loc ?? "").TrimEnd('\\');
            bool locOk = loc.Length > 0 && SafeFolder(loc);

            // pasta de instalacao
            if (locOk && Directory.Exists(loc))
            {
                int bud = 40000;
                ULeft l = new ULeft(); l.Kind = ULeft.Pasta; l.Target = loc; l.Strong = true; l.Installed = installed; l.Why = "installation folder"; l.Size = DirSize(loc, ref bud);
                res.Add(l); seen.Add(loc);
            }
            // pastas/arquivos com o nome do programa
            List<string> roots = new List<string>();
            roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
            roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
            roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData));
            roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
            roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
            roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"));
            roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\Windows\Start Menu\Programs"));
            roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Start Menu\Programs"));
            roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory));
            foreach (string root in roots)
            {
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
                ScanDir(root, nc, np, res, seen, 0);
            }
            // registro
            ScanReg(p, nc, np, loc, locOk, installed, res, seen);
            // servicos
            try
            {
                using (RegistryKey sk = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services"))
                    if (sk != null)
                        foreach (string sn in sk.GetSubKeyNames())
                        {
                            try
                            {
                                using (RegistryKey k = sk.OpenSubKey(sn))
                                {
                                    string img = V(k, "ImagePath"), dn = V(k, "DisplayName");
                                    bool byPath = locOk && InDir(img, loc);
                                    bool st; bool byName = NameHit(sn, nc, np, out st) || NameHit(dn, nc, np, out st);
                                    if (!byPath && !byName) continue;
                                    if (img.IndexOf(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase) >= 0 && !byPath) continue;   // driver/servico do Windows com nome parecido
                                    ULeft l = new ULeft(); l.Kind = ULeft.Servico; l.Target = sn; l.Extra = img.Length > 60 ? img.Substring(0, 60) + "..." : img; l.Strong = byPath;
                                    res.Add(l);
                                }
                            }
                            catch (Exception) { }
                        }
            }
            catch (Exception) { }
            // tarefas agendadas
            try
            {
                string td = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32\\Tasks");
                if (Directory.Exists(td))
                    foreach (string f in Directory.GetFiles(td, "*", SearchOption.AllDirectories))
                    {
                        try
                        {
                            string rel = f.Substring(td.Length);
                            if (rel.StartsWith("\\Microsoft\\", StringComparison.OrdinalIgnoreCase)) continue;
                            bool st; bool byName = NameHit(Path.GetFileName(f), nc, np, out st);
                            bool byPath = false;
                            if (!byName && locOk && new FileInfo(f).Length < 200000) byPath = InDir(File.ReadAllText(f), loc);
                            if (!byName && !byPath) continue;
                            ULeft l = new ULeft(); l.Kind = ULeft.Tarefa; l.Target = rel; l.Strong = byPath || st;
                            res.Add(l);
                        }
                        catch (Exception) { }
                    }
            }
            catch (Exception) { }
            return res;
        }
        static void ScanDir(string dir, string nc, string np, List<ULeft> res, HashSet<string> seen, int depth)
        {
            string[] ents;
            try { ents = Directory.GetFileSystemEntries(dir); } catch (Exception) { return; }
            foreach (string e in ents)
            {
                string name = Path.GetFileName(e);
                bool isDir = Directory.Exists(e);
                string baseName = isDir ? name : Path.GetFileNameWithoutExtension(name);
                bool strong;
                if (NameHit(baseName, nc, np, out strong) && !seen.Contains(e) && (isDir ? SafeFolder(e) : SafeFile(e)))
                {
                    ULeft l = new ULeft(); l.Kind = isDir ? ULeft.Pasta : (name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? ULeft.Atalho : ULeft.Arquivo); l.Target = e; l.Strong = strong;
                    if (isDir) { int bud = 30000; l.Size = DirSize(e, ref bud); } else { try { l.Size = new FileInfo(e).Length; } catch (Exception) { } }
                    res.Add(l); seen.Add(e);
                }
                else if (isDir && depth == 0 && VendorDir(Util.Norm(name), np))
                {
                    // pasta da editora (ex.: ...\Editora\Programa): olha um nivel dentro dela
                    ScanDir(e, nc, np, res, seen, 1);
                }
            }
        }
        static void ScanReg(UProg p, string nc, string np, string loc, bool locOk, bool installed, List<ULeft> res, HashSet<string> seen)
        {
            if (p.KeyFull.Length > 0 && KeyExists(p.KeyFull) && seen.Add(p.KeyFull))
            {
                ULeft u = new ULeft(); u.Kind = ULeft.Registro; u.Target = p.KeyFull; u.Strong = true; u.Installed = installed; u.Extra = "entry in Programs and Features"; res.Add(u);
            }
            string[] sw = { @"SOFTWARE", @"SOFTWARE\WOW6432Node" };
            RegistryKey[] hv = { Registry.CurrentUser, Registry.LocalMachine };
            string[] hn = { "HKCU", "HKLM" };
            for (int h = 0; h < 2; h++)
                foreach (string b in sw)
                {
                    try
                    {
                        using (RegistryKey k = hv[h].OpenSubKey(b))
                        {
                            if (k == null) continue;
                            foreach (string sn in k.GetSubKeyNames())
                            {
                                bool st;
                                if (NameHit(sn, nc, np, out st))
                                {
                                    string full = hn[h] + "\\" + b + "\\" + sn;
                                    if (!ProtectedKey(full) && seen.Add(full)) { ULeft l = new ULeft(); l.Kind = ULeft.Registro; l.Target = full; l.Strong = st; res.Add(l); }
                                }
                                else if (VendorDir(Util.Norm(sn), np))
                                {
                                    using (RegistryKey pk = k.OpenSubKey(sn))
                                        if (pk != null)
                                            foreach (string cn in pk.GetSubKeyNames())
                                            {
                                                bool st2;
                                                if (!NameHit(cn, nc, np, out st2)) continue;
                                                string full = hn[h] + "\\" + b + "\\" + sn + "\\" + cn;
                                                if (!ProtectedKey(full) && seen.Add(full)) { ULeft l = new ULeft(); l.Kind = ULeft.Registro; l.Target = full; l.Strong = st2; res.Add(l); }
                                            }
                                }
                            }
                        }
                    }
                    catch (Exception) { }
                }
            // programas que iniciam com o Windows
            string[] runs = { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", @"SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run" };
            for (int h = 0; h < 2; h++)
                foreach (string rp in runs)
                {
                    try
                    {
                        using (RegistryKey k = hv[h].OpenSubKey(rp))
                        {
                            if (k == null) continue;
                            foreach (string vn in k.GetValueNames())
                            {
                                string data = V(k, vn);
                                bool byPath = locOk && InDir(data, loc);
                                bool st; bool byName = NameHit(vn, nc, np, out st);
                                if (!byPath && !byName) continue;
                                ULeft l = new ULeft(); l.Kind = ULeft.Inicio; l.Target = hn[h] + "\\" + rp; l.Extra = vn; l.Strong = byPath || st; res.Add(l);
                            }
                        }
                    }
                    catch (Exception) { }
                }
        }

        // ----- remocao -----
        void DoRemove()
        {
            List<ULeft> items = new List<ULeft>();
            foreach (ListViewItem it in lvL.CheckedItems) items.Add((ULeft)it.Tag);
            if (items.Count == 0) { Msg("No item checked.", 2); return; }
            bool bin = oBin.Checked, bak = oReg.Checked;
            UProg kp = lastProg;
            List<string> run = RunningIn(kp);
            int inst = 0; foreach (ULeft l in items) if (l.Installed) inst++;
            string q = "Remove " + items.Count + " checked item(s)?" + "\n\n" + (bin ? "Folders and files will go to the Recycle Bin." : "Folders and files will be PERMANENTLY DELETED.") + "\n" + (bak ? "A copy of the registry keys will be saved in BunoTunner_backup." : "No registry copy.");
            if (run.Count > 0) q += "\n\n" + "These running programs will be closed first:" + "\n" + string.Join(", ", run.ToArray());
            if (inst > 0) q += "\n\n" + "WARNING: you checked items of a program that is still installed. It will stop working.";
            if (MessageBox.Show(FindForm(), q, "BunoTunner - Remove", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
            Busy(true, "Removing...");
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                int ok = 0; rebootN = 0; List<string> fails = new List<string>(); HashSet<ULeft> gone = new HashSet<ULeft>();
                if (kp != null && run.Count > 0) KillProcs(kp);
                string bdir = Path.Combine(Instalacao.Dados, "BunoTunner_backup\\" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
                int regN = 0;
                foreach (ULeft l in items)
                {
                    try
                    {
                        string err = RemoveOne(l, bin, bak, bdir, ref regN);
                        if (err == null) { ok++; gone.Add(l); } else fails.Add(l.Kind + " " + l.Target + " -> " + err);
                    }
                    catch (Exception ex) { fails.Add(l.Kind + " " + l.Target + " -> " + ex.Message); }
                }
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        Busy(false, null);
                        // v1.71: sai da lista so o que foi removido (antes sumia tudo, inclusive o que falhou e o que nao estava marcado)
                        lvL.BeginUpdate();
                        for (int i = lvL.Items.Count - 1; i >= 0; i--) if (gone.Contains((ULeft)lvL.Items[i].Tag)) lvL.Items.RemoveAt(i);
                        lvL.EndUpdate(); UpdateSum();
                        string fimTx = ok + " item(s) removed" + (fails.Count > 0 ? ", " + fails.Count + " failed." : ".") + (rebootN > 0 ? " " + rebootN + " file(s) in use will be deleted on the next Windows restart." : "") + (bak && regN > 0 ? " Registry copies in BunoTunner_backup." : ""); int fimC = fails.Count > 0 ? 2 : 1; Msg(fimTx, fimC);
                        if (fails.Count > 0)
                            MessageBox.Show(FindForm(), "Could not remove:" + "\n\n" + string.Join("\n", fails.GetRange(0, Math.Min(12, fails.Count)).ToArray()) + "\n\n" + "If the file is in use, close the program (or use 'Forced removal') and try again; or restart the PC.", "BunoTunner", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        LoadProgs(fimTx, fimC);
                    }));
                }
                catch (Exception) { }
            });
        }
        const string SemLixeira = "could not go to the Recycle Bin (in use or cancelled). Close the program and try again, or turn off the Recycle Bin option to delete it for good";
        static string RemoveOne(ULeft l, bool bin, bool bak, string bdir, ref int regN)
        {
            switch (l.Kind)
            {
                case ULeft.Pasta:
                    if (!Directory.Exists(l.Target)) return null;
                    if (!SafeFolder(l.Target)) return "protected folder";
                    try
                    {
                        if (bin) Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(l.Target, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                        else Directory.Delete(l.Target, true);
                        if (!Directory.Exists(l.Target)) return null;
                    }
                    catch (Exception) { }
                    if (bin) return SemLixeira;   // v1.75: prometeu a Lixeira: nao apaga para sempre por conta propria
                    return ForceDelete(l.Target, true);
                case ULeft.Arquivo:
                case ULeft.Atalho:
                    if (!File.Exists(l.Target)) return null;
                    if (!SafeFile(l.Target)) return "protected file";
                    try
                    {
                        if (bin) Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(l.Target, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                        else File.Delete(l.Target);
                        if (!File.Exists(l.Target)) return null;
                    }
                    catch (Exception) { }
                    if (bin) return SemLixeira;   // v1.75: prometeu a Lixeira: nao apaga para sempre por conta propria
                    return ForceDelete(l.Target, false);
                case ULeft.Registro:
                    {
                        if (ProtectedKey(l.Target)) return "protected key";
                        if (bak)
                        {
                            // v1.75: sem a copia prometida a chave nao e apagada
                            Directory.CreateDirectory(bdir); int c; string bf = Path.Combine(bdir, "key_" + (regN + 1) + ".reg");
                            if (!KeyExists(l.Target)) return null;
                            string bo = Proc.Run("reg.exe", "export \"" + l.Target + "\" \"" + bf + "\" /y", 60000, out c);
                            if (c != 0 || !File.Exists(bf)) return "the registry copy failed, so the key was not deleted: " + bo;
                            regN++;
                        }
                        string sub; RegistryKey root = RegRoot(l.Target, out sub);
                        if (root == null) return "protected key";
                        try { root.DeleteSubKeyTree(sub, false); return null; }
                        catch (Exception)
                        {
                            int c; string o = Proc.Run("reg.exe", "delete \"" + l.Target + "\" /f", 15000, out c);
                            return c == 0 ? null : "no registry permission: " + o;
                        }
                    }
                case ULeft.Inicio:
                    {
                        string sub; RegistryKey root = RegRoot(l.Target, out sub);
                        if (root == null) return "invalid key";
                        if (bak) { Directory.CreateDirectory(bdir); File.AppendAllText(Path.Combine(bdir, "startup.txt"), l.Target + "  " + l.Extra + " = " + ReadVal(root, sub, l.Extra) + "\r\n"); }
                        using (RegistryKey k = root.OpenSubKey(sub, true)) if (k != null) k.DeleteValue(l.Extra, false);
                        return null;
                    }
                case ULeft.Servico:
                    {
                        int c;
                        Proc.Run("sc.exe", "stop \"" + l.Target + "\"", 15000, out c);
                        string o = Proc.Run("sc.exe", "delete \"" + l.Target + "\"", 15000, out c);
                        return c == 0 ? null : o;
                    }
                case ULeft.Tarefa:
                    {
                        int c;
                        string o = Proc.Run("schtasks.exe", "/delete /tn \"" + l.Target + "\" /f", 15000, out c);
                        return c == 0 ? null : o;
                    }
            }
            return "unknown type";
        }
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool MoveFileEx(string from, string to, int flags);

        // apagar a forca: toma posse, da controle total ao Administradores, tira somente-leitura e tenta de novo;
        // o que continuar em uso e agendado para apagar no proximo reinicio do Windows
        static string ForceDelete(string path, bool dir)
        {
            int c;
            // v1.71: a propria pasta e um atalho de pasta: apaga so o atalho
            if (dir && Arvore.Link(path))
            {
                try { Directory.Delete(path); } catch (Exception ex) { return ex.Message; }
                return Directory.Exists(path) ? "in use" : null;
            }
            bool longo = false, rec = false;
            // v1.71: takeown /r e icacls /t atravessam atalhos de pasta (junction/symlink) e mudariam as permissoes do destino. Primeiro apaga os
            // atalhos (so eles); a troca de dono da arvore inteira de uma vez so roda se nao sobrou nenhum. Senao, vai pasta por pasta
            if (dir)
            {
                Own(path);
                Arvore t = Arvore.Ler(path, Own);
                foreach (string lk in t.Links) try { Directory.Delete(lk); } catch (Exception) { Own(Path.GetDirectoryName(lk)); try { Directory.Delete(lk); } catch (Exception) { } }
                rec = t.Denied.Count == 0; foreach (string lk in t.Links) if (Arvore.Link(lk)) rec = false;
                foreach (string f in t.Files) if (Arvore.Link(f)) { try { File.Delete(f); } catch (Exception) { } if (Arvore.Link(f)) rec = false; }   // atalho simbolico de arquivo: idem
                if (!rec) { int k = 0; foreach (string sd in t.Dirs) { if (++k > 400) break; Own(sd); } }
            }
            if (!dir || rec)
            {
                Proc.Run("takeown.exe", "/f \"" + path + "\"" + (dir ? " /r" : ""), 60000, out c);
                Proc.Run("icacls.exe", "\"" + path + "\" /grant *S-1-5-32-544:F" + (dir ? " /t" : "") + " /c /q", 60000, out c);
            }
            try
            {
                if (dir)
                {
                    Arvore t = Arvore.Ler(path, null); longo = t.Longo;
                    foreach (string f in t.Files) { try { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); } catch (PathTooLongException) { longo = true; } catch (Exception) { } }
                    try { Directory.Delete(path, true); } catch (PathTooLongException) { longo = true; } catch (Exception) { }
                }
                else { File.SetAttributes(path, FileAttributes.Normal); File.Delete(path); }
            }
            catch (PathTooLongException) { longo = true; }
            catch (Exception) { }
            // v1.66: caminho com mais de 260 caracteres (o .NET 4 nao apaga): o "rd" do Windows apaga com o prefixo \\?\
            if (dir && longo && Directory.Exists(path) && Regex.IsMatch(path, @"^[A-Za-z]:\\"))
                Proc.Run("cmd.exe", "/c rd /s /q \"\\\\?\\" + path.TrimEnd('\\') + "\"", 120000, out c);
            if (dir ? !Directory.Exists(path) : !File.Exists(path)) return null;
            if (dir && longo)
            {
                // v1.66: antes o erro de caminho longo era engolido; agora diz quanto sobrou
                bool sl = false; int n = Sobra(path, ref sl, 0);
                return n + " file(s)/folder(s) not deleted" + (sl ? " (path longer than 260 characters)" : "");
            }
            // ainda em uso: agenda para o reinicio (arquivos primeiro, pastas da mais funda para a mais rasa)
            try
            {
                List<string> files = new List<string>(), dirs = new List<string>();
                if (dir) { Arvore t = Arvore.Ler(path, null); files.AddRange(t.Files); dirs.AddRange(t.Fundo()); dirs.Add(path); }
                else files.Add(path);
                bool ok = true;
                foreach (string f in files) { if (MoveFileEx(f, null, 4)) rebootN++; else ok = false; }
                foreach (string d in dirs) if (!MoveFileEx(d, null, 4)) ok = false;
                return ok ? null : "in use and the deletion could not be scheduled";
            }
            catch (Exception ex) { return ex.Message; }
        }

        // dono e controle total para o grupo Administradores, so nesta pasta (com ela, os arquivos de dentro podem ser apagados)
        static bool Own(string dir)
        {
            int c; Proc.Run("takeown.exe", "/f \"" + dir + "\"", 20000, out c);
            Proc.Run("icacls.exe", "\"" + dir + "\" /grant *S-1-5-32-544:F /c /q", 20000, out c);
            return c == 0;
        }

        // v1.66: conta arquivos e pastas que sobraram (sem parar no caminho longo demais: conta como sobra e marca 'longo')
        static int Sobra(string dir, ref bool longo, int nivel)
        {
            int n = 0;
            if (nivel > 64) return 0;
            try { n += Directory.GetFiles(dir).Length; } catch (PathTooLongException) { longo = true; n++; } catch (Exception) { }
            try { foreach (string d in Directory.GetDirectories(dir)) n += 1 + (Arvore.Link(d) ? 0 : Sobra(d, ref longo, nivel + 1)); } catch (PathTooLongException) { longo = true; n++; } catch (Exception) { }
            return n;
        }

        static string ReadVal(RegistryKey root, string sub, string name)
        {
            try { using (RegistryKey k = root.OpenSubKey(sub)) return k == null ? "" : V(k, name); } catch (Exception) { return ""; }
        }
        static RegistryKey RegRoot(string full, out string sub)
        {
            sub = "";
            int i = full.IndexOf('\\'); if (i < 0) return null;
            string h = full.Substring(0, i); sub = full.Substring(i + 1);
            if (h == "HKLM") return Registry.LocalMachine;
            if (h == "HKCU") return Registry.CurrentUser;
            return null;
        }
    }
}
