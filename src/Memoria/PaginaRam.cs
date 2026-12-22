// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Pagina de memoria RAM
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
    class RamPage : Panel
    {
        Label lblType, lblCap, lblSpeed, lblChan, lblVolt, lblRank, lblBw, lblSrc, lblLat;
        Dictionary<string, Label> tl = new Dictionary<string, Label>();
        // "#titulo" abre uma secao; os demais sao pares chave / nome. Chave sem leitura fica "-".
        static readonly string[] SpecIntel = {
            "#", "Main",
            "tCAS", "tCL (CAS):", "tRCD", "tRCD:", "tRP", "tRP:", "tRAS", "tRAS:", "tRC", "tRC:", "tRFC", "tRFC:", "CR", "Command Rate:", "tCWL", "tCWL:", "tFAW", "tFAW:",
            "#", "Activation and write",
            "tRRD_S", "tRRD_S:", "tRRD_L", "tRRD_L:", "tWR", "tWR:", "tRTP", "tRTP:", "tWTR_S", "tWTR_S:", "tWTR_L", "tWTR_L:", "tWRPRE", "tWRPRE:",
            "#", "Refresh and calibration",
            "tREFI", "tREFI:", "tREFIx9", "tREFIx9:", "OREF_RI", "OREF_RI:", "tXSDLL", "tXSDLL:", "tXS_Offset", "tXS Offset:", "tZQOPER", "tZQOPER:",
            "tZQCS", "tZQCS:", "ZQCS_period", "ZQCS period:", "tMOD", "tMOD:",
            "#", "Read / write between banks and ranks",
            "tRDRD_sg", "tRDRD_sg:", "tRDRD_dg", "tRDRD_dg:", "tRDRD_dr", "tRDRD_dr:", "tRDRD_dd", "tRDRD_dd:",
            "tRDWR_sg", "tRDWR_sg:", "tRDWR_dg", "tRDWR_dg:", "tRDWR_dr", "tRDWR_dr:", "tRDWR_dd", "tRDWR_dd:",
            "tWRRD_sg", "tWRRD_sg:", "tWRRD_dg", "tWRRD_dg:", "tWRRD_dr", "tWRRD_dr:", "tWRRD_dd", "tWRRD_dd:",
            "tWRWR_sg", "tWRWR_sg:", "tWRWR_dg", "tWRWR_dg:", "tWRWR_dr", "tWRWR_dr:", "tWRWR_dd", "tWRWR_dd:",
            "#", "Power saving",
            "tCKE", "tCKE:", "tXP", "tXP:", "tXPDLL", "tXPDLL:", "tPRPDEN", "tPRPDEN:", "tRDPDEN", "tRDPDEN:", "tWRPDEN", "tWRPDEN:", "tAONPD", "tAONPD:", "WEODT", "Write Early ODT:",
            "#", "Controller training (RTL / IOL)",
            "RTL_A0", "RTL channel A / DIMM0:", "RTL_A1", "RTL channel A / DIMM1:", "RTL_B0", "RTL channel B / DIMM0:", "RTL_B1", "RTL channel B / DIMM1:",
            "IOL_A0", "IOL channel A / DIMM0:", "IOL_A1", "IOL channel A / DIMM1:", "IOL_B0", "IOL channel B / DIMM0:", "IOL_B1", "IOL channel B / DIMM1:",
            "IOL_off", "IOL offset:", "RFR_delay", "RFR delay:" };
        static readonly string[] SpecBasic = {
            "#", "Main",
            "tCAS", "tCL (CAS):", "tRCD", "tRCD:", "tRP", "tRP:", "tRAS", "tRAS:", "tRC", "tRC:", "tRFC", "tRFC:", "CR", "Command Rate:" };
        // prefixo "4|" = so DDR4, "5|" = so DDR5
        static readonly string[] SpecAmd = {
            "#", "Main",
            "MTs", "Speed (MT/s):", "tCAS", "tCL (CAS):", "tRCD", "tRCDRD:", "tRCDWR", "tRCDWR:", "tRP", "tRP:", "tRAS", "tRAS:", "tRC", "tRC:", "tRFC", "tRFC:", "CR", "Command Rate:",
            "tCWL", "tCWL:", "tFAW", "tFAW:", "GDM", "Gear Down Mode:", "BGS", "Bank Group Swap:", "BGSAlt", "BGS Alt:", "ECC", "ECC:", "BurstLength", "Burst length:",
            "#", "Activation and write",
            "tRRD_S", "tRRD_S:", "tRRD_L", "tRRD_L:", "tWR", "tWR:", "tRTP", "tRTP:", "tWTR_S", "tWTR_S:", "tWTR_L", "tWTR_L:", "tWRPRE", "tWRPRE:", "tRDPRE", "tRDPRE:",
            "5|tRPpb", "tRPpb:", "5|tRCpb", "tRCpb:", "5|tPPD", "tPPD:", "TRCPAGE", "tRCPAGE:", "5|tMW", "tMW:", "4|Preamble2t", "Preamble 2T:",
            "#", "Refresh and calibration",
            "tREFI", "tREFI:", "tRFC2", "tRFC2:", "4|tRFC4", "tRFC4:", "5|tRFCsb", "tRFCsb:", "tSTAG", "tSTAG:", "5|tSTAGsb", "tSTAGsb:", "tXS", "tXS:", "tDLLK", "tDLLK:",
            "tMOD", "tMOD:", "tMODPDA", "tMODPDA:", "tMRD", "tMRD:", "tMRDPDA", "tMRDPDA:", "tZQOPER", "tZQOPER:", "tZQCS", "tZQCS:", "ZqcsInterval", "ZQCS interval:",
            "5|tMRR", "tMRR:", "5|tMRW", "tMRW:", "5|tMRRI", "tMRRI:", "5|tSRX2SRX", "tSRX2SRX:", "5|tSTAB", "tSTAB:", "5|tECSc", "tECSc:",
            "#", "Read / write between banks and ranks",
            "tRDRDSCL", "tRDRDSCL:", "tRDRDSC", "tRDRDSC:", "tRDRDSD", "tRDRDSD:", "tRDRDDD", "tRDRDDD:",
            "tWRWRSCL", "tWRWRSCL:", "tWRWRSC", "tWRWRSC:", "tWRWRSD", "tWRWRSD:", "tWRWRDD", "tWRWRDD:",
            "tRDWR", "tRDWR:", "tWRRD", "tWRRD:", "RDRDBan", "RDRD Ban:", "WRWRBan", "WRWR Ban:",
            "#", "Power saving",
            "tCKE", "tCKE:", "tXP", "tXP:", "tPD", "tPD:", "tCPDED", "tCPDED:", "PowerDown", "Power Down:", "AggrPD", "Aggressive PD:",
            "AggrPwrDownDly", "Aggr PD delay:", "PwrDownDly", "PD delay:", "LpExitDly", "LP exit delay:", "LpDly", "LP delay:",
            "#", "Physical interface (PHY)",
            "tPHYWRD", "tPHYWRD:", "tPHYWRL", "tPHYWRL:", "tPHYRDL", "tPHYRDL:", "RDDATAEN", "RdDataEn:", "CmdStgCnt", "CmdStgCnt:", "RcvrWait", "RcvrWait:" };
        string lastKind = "";
        Label lblTrState; XpProgress pbMc; Label lblMcMem, lblMcRes; ComboBox cbTr, cbMcPct; XpOption chkTrAuto; XpButton btnHk; Timer mcTm; bool hkCap; ToolTip rtip = new ToolTip();

        Label Head(Control g, string t, int x, int y, int w)
        {
            Label l = UI.Lbl(g, t, x, y, Xp.UiBold, Xp.Dim); l.AutoSize = false; l.SetBounds(x, y, w, 16);
            RuleLine ln = new RuleLine(); ln.SetBounds(x, y + 17, w, 2); g.Controls.Add(ln);
            return l;
        }

        // troca o texto de um botao por alguns segundos (retorno de uma acao sem ocupar espaco na tela)
        void Flash(XpButton b, string txt, int ms, Action restore)
        {
            b.Text = txt;
            Timer t = new Timer(); t.Interval = ms;
            t.Tick += delegate { t.Stop(); t.Dispose(); if (!IsDisposed) restore(); };
            t.Start();
        }

        void BuildClean()
        {
            rtip.InitialDelay = 300; rtip.AutoPopDelay = 9000;
            XpGroup g = new XpGroup(); g.Title = "Clear memory"; g.SetBounds(0, 0, 322, 328);
            lblMcMem = UI.Lbl(g, "-", 14, 22, Xp.UiBold, Xp.GroupText); lblMcMem.AutoSize = false; lblMcMem.AutoEllipsis = true; lblMcMem.SetBounds(14, 22, 300, 18);
            pbMc = new XpProgress(); pbMc.SetBounds(14, 45, 294, 11); g.Controls.Add(pbMc);

            Head(g, "Hotkey and automatic cleaning", 13, 68, 296);
            Label lHk = UI.Lbl(g, "Hotkey:", 13, 100); lHk.AutoSize = false; lHk.SetBounds(13, 100, 52, 16);
            btnHk = UI.Btn(g, "", 66, 94, 160, delegate { hkCap = true; MemClean.Pause(true); ShowHk(); });
            btnHk.Height = 27;
            btnHk.LostFocus += delegate { if (hkCap) { hkCap = false; MemClean.Pause(false); ShowHk(); } };
            rtip.SetToolTip(btnHk, "Click and press the combination (Ctrl, Shift or Alt + key, or a key from F1 to F24). Esc cancels and Del removes it. It works even with the program in the tray, and the combination does not reach the other programs.");
            XpButton bRem = UI.Btn(g, "Remove", 230, 94, 78, delegate { MemClean.SetKey(0, 0); hkCap = false; MemClean.Pause(false); ShowHk(); });
            bRem.Height = 27;
            rtip.SetToolTip(bRem, "Deletes the hotkey.");
            XpOption oa = UI.Opt(g, "Clean automatically", 14, 130, 190, false);
            oa.Checked = MemClean.Opt("mc_auto", false);
            oa.CheckedChanged += delegate { Settings.Set("mc_auto", oa.Checked ? "1" : "0"); };
            Label oal = UI.Lbl(g, "when RAM usage exceeds", 32, 148, Xp.Ui, Xp.GroupText); oal.AutoSize = false; oal.SetBounds(32, 148, 180, 15);
            oal.Click += delegate(object o, EventArgs e) { if (Clique.Ok(e)) oa.Checked = !oa.Checked; };
            rtip.SetToolTip(oa, "Checks the memory every 5 seconds and cleans it automatically when it goes over the limit (at most once per minute).");
            rtip.SetToolTip(oal, "Checks the memory every 5 seconds and cleans it automatically when it goes over the limit (at most once per minute).");
            cbMcPct = new ComboBox(); cbMcPct.DropDownStyle = ComboBoxStyle.DropDownList; cbMcPct.Font = Xp.Ui; cbMcPct.SetBounds(232, 136, 76, 22);
            int pct = 85; int.TryParse(Settings.Get("mc_autopct", "85"), out pct);
            for (int v = 60; v <= 95; v += 5) { cbMcPct.Items.Add(v + " %"); if (v == pct) cbMcPct.SelectedIndex = cbMcPct.Items.Count - 1; }
            if (cbMcPct.SelectedIndex < 0) cbMcPct.SelectedIndex = 5;
            cbMcPct.SelectedIndexChanged += delegate { Settings.Set("mc_autopct", (60 + cbMcPct.SelectedIndex * 5).ToString()); };
            g.Controls.Add(cbMcPct);

            Head(g, "What to clean", 13, 172, 296);
            string[][] ops = {
                new string[] { "mc_ws", "1", "Empty the working set of processes", "Asks Windows to give back the RAM that the open programs are not really using. The programs ask again for what they need." },
                new string[] { "mc_cache", "0", "Clear the system file cache", "Empties the file cache of Windows itself." },
                new string[] { "mc_sb", "1", "Clear the Standby list", "Empties the cache of files already read (\"standby\" RAM). It frees a lot of memory, but the files may take a little longer to open the next time." },
                new string[] { "mc_mod", "0", "Clear the Modified page list", "Writes to the disk the modified pages that are still only in RAM and frees their space." } };
            for (int i = 0; i < 4; i++)
            {
                string key = ops[i][0];
                XpOption o = UI.Opt(g, ops[i][2], 14, new int[] { 198, 220, 242, 264 }[i], 296, false);
                o.Checked = MemClean.Opt(key, ops[i][1] == "1");
                o.CheckedChanged += delegate { Settings.Set(key, o.Checked ? "1" : "0"); };
                rtip.SetToolTip(o, ops[i][3]);
            }
            XpButton bNow = UI.Btn(g, "Clean now", 14, 292, 110, delegate { System.Threading.ThreadPool.QueueUserWorkItem(delegate { try { MemClean.CleanSaved(); } catch (Exception) { } }); }); bNow.Height = 26;
            rtip.SetToolTip(bNow, "Cleans now, with the options checked above.");
            // v1.71: o resultado aparecia so na dica do "Total / Free / In use"
            lblMcRes = UI.Lbl(g, "", 130, 291, Xp.Ui, Xp.GroupText); lblMcRes.AutoSize = false; lblMcRes.SetBounds(130, 290, 184, 30); lblMcRes.TextAlign = ContentAlignment.MiddleLeft;
            optHost.Controls.Add(g);
            MemClean.Cleaned += delegate(string r)
            {
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        UpdateMc(); rtip.SetToolTip(lblMcMem, r); rtip.SetToolTip(lblMcRes, r + "\n" + DateTime.Now.ToString("T")); lblMcRes.Text = r;
                    }));
                }
                catch (Exception) { }
            };
            mcTm = new Timer(); mcTm.Interval = 1000; mcTm.Tick += delegate { if (Visible) { UpdateMc(); UpdateTr(); UpdateVolt(); OptStatus(); } }; mcTm.Start();
            UpdateMc();
            ShowHk();
        }

        // atalho: capturado como no overlay (clica no botao e aperta a combinacao)
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (hkCap)
            {
                Keys code = keyData & Keys.KeyCode;
                if (code == Keys.ControlKey || code == Keys.ShiftKey || code == Keys.Menu) return true;
                hkCap = false; MemClean.Pause(false);
                if (code == Keys.Escape) { }
                else if (code == Keys.Delete || code == Keys.Back) MemClean.SetKey(0, 0);
                else
                {
                    int mods = ((keyData & Keys.Control) != 0 ? 1 : 0) | ((keyData & Keys.Shift) != 0 ? 2 : 0) | ((keyData & Keys.Alt) != 0 ? 4 : 0);
                    if (mods == 0 && !(code >= Keys.F1 && code <= Keys.F24)) { Flash(btnHk, "Use Ctrl, Shift or Alt + key", 2500, delegate { ShowHk(); }); return true; }
                    MemClean.SetKey(mods, (int)code);
                }
                ShowHk();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        public void ShowHk()
        {
            if (btnHk == null) return;
            if (hkCap) { btnHk.Text = "Press the shortcut..."; return; }
            MemClean.LoadKey();
            btnHk.Text = MemClean.Vk == 0 ? "Clean memory: (none)" : MemClean.KeyName() + (!MemClean.KeyOk ? " (in use!)" : "");
        }

        void UpdateMc()
        {
            long t, f; int load; MemClean.Memory(out t, out f, out load);
            lblMcMem.Text = "Total: " + t + " MB    Free: " + f + " MB    In use: " + load + " %";
            pbMc.Value = Math.Max(0, Math.Min(100, load));
        }

        void BuildTimerRes()
        {
            XpGroup g = new XpGroup(); g.Title = ""; g.SetBounds(334, 0, 322, 132);
            Head(g, "Timer resolution", 15, 0, 292).Width = 130;   // v1.71: a faixa do titulo cobria o estado ("Active", "Stopped", o motivo da recusa); a linha embaixo continua inteira
            lblTrState = UI.Lbl(g, "", 150, 11, Xp.UiBold, Xp.Dim); lblTrState.AutoSize = false; lblTrState.SetBounds(150, 1, 155, 16); lblTrState.TextAlign = ContentAlignment.MiddleRight; lblTrState.AutoEllipsis = true;
            UI.Lbl(g, "Request:", 15, 35);
            cbTr = new ComboBox(); cbTr.DropDownStyle = ComboBoxStyle.DropDownList; cbTr.Font = Xp.Ui; cbTr.SetBounds(66, 30, 102, 22); cbTr.DropDownWidth = 210;
            foreach (string n in TimerRes.Names) cbTr.Items.Add(n);
            cbTr.SelectedIndex = TimerRes.Selected;
            cbTr.SelectedIndexChanged += delegate { Settings.Set("tr_idx", cbTr.SelectedIndex.ToString()); if (TimerRes.Active) TrStart(); UpdateTr(); };
            g.Controls.Add(cbTr);
            XpButton bi = UI.Btn(g, "Start", 206, 29, 100, delegate { TrStart(); });
            XpButton bp = UI.Btn(g, "Stop", 206, 57, 100, delegate { TimerRes.Stop(); lblTrState.ForeColor = Xp.Dim; UpdateTr(); });
            bi.Height = 23; bp.Height = 23;
            rtip.SetToolTip(bi, "Asks Windows for this timer resolution. It stays active while BunoTunner is open or until you click Stop. Lower resolutions make Windows more responsive (games, audio) but use a little more power. On Windows 11 it may apply only to BunoTunner itself.");
            rtip.SetToolTip(bp, "Goes back to the Windows default (" + TimerRes.Ms(156250) + ").");
            chkTrAuto = UI.Opt(g, "", 13, 66, 18, false);
            chkTrAuto.Checked = Settings.Get("tr_auto", "0") == "1";
            chkTrAuto.CheckedChanged += delegate { Settings.Set("tr_auto", chkTrAuto.Checked ? "1" : "0"); };
            Label la = UI.Lbl(g, "Apply automatically when BunoTunner opens", 32, 70, Xp.Ui, Xp.GroupText); la.AutoSize = false; la.SetBounds(33, 64, 168, 30);
            la.Click += delegate(object o, EventArgs e) { if (Clique.Ok(e)) chkTrAuto.Checked = !chkTrAuto.Checked; };
            foreach (Control c in g.Controls) c.Top += 20;
            optHost.Controls.Add(g); g.BringToFront();
            // canos decorativos no vao entre os blocos (nao passam por cima de nenhum texto)
            PipeBar pv = new PipeBar(); pv.SetBounds(323, 4, 10, 320); optHost.Controls.Add(pv); pv.BringToFront();
            PipeBar ph = new PipeBar(); ph.Horiz = true; ph.SetBounds(328, 133, 328, 9); optHost.Controls.Add(ph); ph.BringToFront();
            UpdateTr();
        }

        void TrStart()
        {
            lblTrState.ForeColor = Xp.Dim;
            string e = TimerRes.Start(cbTr.SelectedIndex);
            if (e != null) { lblTrState.ForeColor = Xp.Bad; lblTrState.Text = e; rtip.SetToolTip(lblTrState, e); }
            UpdateTr();
        }

        void UpdateTr()
        {
            if (cbTr == null) return;
            double a, b, c;
            if (TimerRes.Query(out a, out b, out c))
                rtip.SetToolTip(cbTr, "Minimum: " + a.ToString("0.###") + " ms    Maximum (finest): " + b.ToString("0.###") + " ms    Current: " + c.ToString("0.###") + " ms");
            if (lblTrState != null && !lblTrState.ForeColor.Equals(Xp.Bad))
            {
                lblTrState.ForeColor = TimerRes.Active ? Xp.Good : Xp.Dim;
                lblTrState.Text = TimerRes.Active ? "Active (" + (TimerRes.Req / 10000.0).ToString("0.###") + " ms)" : "Stopped";
            }
        }

        XpGroup grpTim;
        static string[] FilterSpec(string[] spec, string kind)
        {
            List<string> o = new List<string>();
            for (int i = 0; i < spec.Length; i += 2)
            {
                string k = spec[i];
                if (k.Length > 2 && k[1] == '|') { if ((k[0] == '5') != (kind == "AMD5")) continue; k = k.Substring(2); }
                o.Add(k); o.Add(spec[i + 1]);
            }
            return o.ToArray();
        }
        static string[] SpecFor(string kind)
        {
            if (kind == "Intel") return SpecIntel;
            if (kind == "AMD4" || kind == "AMD5") return FilterSpec(SpecAmd, kind);
            return SpecBasic;
        }
        ListView lvMod = new XpList();
        int speed, channels = 1;
        bool reading, readOnce;
        Dictionary<string, string> tim = new Dictionary<string, string>();

        // Clear Memory, Resolucao do timer e Latencia ficam neste painel, mostrado na janela "Otimizacoes..." (os campos e timers continuam aqui)
        Panel optHost = new Panel();
        Label lblOptSt;
        public RamPage()
        {
            Dock = DockStyle.Fill;
            AutoScroll = true;
            optHost.SetBounds(0, 0, 656, 330); optHost.BackColor = Color.Transparent;
            BuildClean(); BuildTimerRes();
            BuildLatency(); BuildBar(); BuildSummary(); BuildMods(); BuildTimings(SpecBasic);
            VisibleChanged += delegate { if (Visible && !readOnce) { readOnce = true; ReadAsync(); } };
        }

        Label Val(Control g, string cap, int x, int y, int w, int off = 128)
        {
            UI.Lbl(g, cap, x, y);
            Label v = UI.Lbl(g, "-", x + off, y, Xp.UiBold, Xp.GroupText);
            v.AutoSize = false; v.AutoEllipsis = true; v.SetBounds(x + off, y, w, 18);
            return v;
        }

        // ---------- latencia de memoria (estilo AIDA64): ponteiro encadeado aleatorio, de 4 KB a 256 MB ----------
        LatGraph latGraph = new LatGraph(); Label lblLatBig, lblLatSub, lblLatSteps; XpProgress pbLat; XpButton bLat; bool latBusy, latStop;
        public static int LatSink;

        void BuildLatency()
        {
            XpGroup g = new XpGroup(); g.Title = ""; g.SetBounds(334, 143, 322, 185);
            Head(g, "Memory latency (ns)", 15, 3, 292).ForeColor = Xp.GroupText;
            lblLatBig = UI.Lbl(g, "- ns", 24, 34, Xp.Big, Xp.GroupText);
            lblLatBig.Font = new Font(Xp.Big.FontFamily, 22f, FontStyle.Bold);
            lblLatSub = UI.Lbl(g, "RAM latency (256 MB block)", 19, 76, Xp.Ui, Xp.Dim);
            lblLatSub.AutoSize = false; lblLatSub.AutoEllipsis = true; lblLatSub.SetBounds(19, 96, 290, 16);
            bLat = UI.Btn(g, "Measure latency", 196, 32, 110, delegate { ToggleLat(); });
            bLat.Height = 28;
            pbLat = new XpProgress(); pbLat.SetBounds(196, 68, 110, 14); g.Controls.Add(pbLat);
            // o grafico (ns x tamanho do bloco) saiu da tela (os dados medidos continuam sendo guardados)
            lblLatSteps = UI.Lbl(g, "", 19, 114, Xp.Ui, Xp.Dim); lblLatSteps.Visible = false;
            foreach (Control c in g.Controls) c.Top += 20;
            optHost.Controls.Add(g); g.BringToFront();
        }

        void ToggleLat()
        {
            if (latBusy) { latStop = true; return; }
            latBusy = true; latStop = false;
            bLat.Text = "Stop"; latGraph.Kb.Clear(); latGraph.Ns.Clear(); latGraph.Invalidate();
            lblLatBig.Text = "..."; lblLatSteps.Text = "Measuring (close other programs for a better result)..."; lblLatSub.Text = "Measuring..."; rtip.SetToolTip(lblLatBig, "Close other programs for a better result."); pbLat.Value = 0;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate { LatRun(); });
        }

        void LatRun()
        {
            Th.Thread me = Th.Thread.CurrentThread;
            Th.ThreadPriority old = me.Priority;
            string err = null;
            IntPtr oldMask = IntPtr.Zero;
            bool pinned = false;
            try
            {
                me.Priority = Th.ThreadPriority.Highest;
                // fixa em um nucleo (fora do 0, que atende interrupcoes) para o resultado nao oscilar
                int cpus = Environment.ProcessorCount;
                if (cpus >= 2 && cpus <= 64)
                {
                    Th.Thread.BeginThreadAffinity();
                    oldMask = SetThreadAffinityMask(GetCurrentThread(), (IntPtr)(1L << (cpus >= 4 ? 2 : 1)));
                    pinned = true;
                }
                long[] kbs = { 4, 8, 16, 32, 64, 128, 256, 512, 1024, 2048, 4096, 8192, 16384, 32768, 65536, 131072, 262144 };
                for (int s = 0; s < kbs.Length && !latStop; s++)
                {
                    double ns = LatMeasure(kbs[s] * 1024L);
                    double kb = kbs[s], v = ns; int pct = (s + 1) * 100 / kbs.Length;
                    try { BeginInvoke(new Action(delegate { latGraph.Kb.Add(kb); latGraph.Ns.Add(v); latGraph.Invalidate(); pbLat.Value = pct; lblLatBig.Text = v.ToString("0.0") + " ns"; })); } catch (Exception) { }
                }
            }
            catch (Exception ex) { err = ex.Message; }
            if (pinned) { try { SetThreadAffinityMask(GetCurrentThread(), oldMask); Th.Thread.EndThreadAffinity(); } catch (Exception) { } }
            me.Priority = old;
            try
            {
                BeginInvoke(new Action(delegate
                {
                    latBusy = false; bLat.Text = "Measure latency"; pbLat.Value = 0;
                    int n = latGraph.Ns.Count;
                    if (n == 0) { lblLatBig.Text = "- ns"; lblLatSteps.Text = err != null ? "Failed: " + err : "Cancelled."; lblLatSub.Text = "RAM latency (256 MB block)  -  " + lblLatSteps.Text; return; }
                    lblLatBig.Text = latGraph.Ns[n - 1].ToString("0.0") + " ns";
                    lblLatSub.Text = "RAM latency (block of " + (latGraph.Kb[n - 1] >= 1024 ? (latGraph.Kb[n - 1] / 1024).ToString("0") + " MB" : latGraph.Kb[n - 1].ToString("0") + " KB") + ")";
                    StringBuilder sb = new StringBuilder();
                    double[] want = { 16, 256, 8192 };
                    string[] nm = { "16 KB", "256 KB", "8 MB" };
                    for (int i = 0; i < want.Length; i++) { int k = latGraph.Kb.IndexOf(want[i]); if (k >= 0) sb.Append(nm[i] + ": " + latGraph.Ns[k].ToString("0.0") + " ns    "); }
                    lblLatSteps.Text = sb.ToString() + (latStop ? "(interrupted)" : "") + (err != null ? " " + err : ""); rtip.SetToolTip(lblLatBig, lblLatSteps.Text);
                }));
            }
            catch (Exception) { }
        }

        [DllImport("kernel32.dll")] static extern IntPtr SetThreadAffinityMask(IntPtr h, IntPtr mask);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();

        // Latencia como descrita na documentacao do AIDA64: um unico nucleo/thread, leituras dependentes (o endereco da proxima
        // leitura vem do dado da anterior), paginas de 4 KB, acesso ALEATORIO com passo minimo de 128 bytes (evita o efeito do
        // prefetcher da linha adjacente) e "block-random": salta aleatoriamente dentro de um bloco menor que a janela do TLB
        // (limita a penalidade de falha de TLB), percorre o bloco e so entao passa para outro bloco do buffer.
        // Mede o tempo medio (ns) de uma leitura em um buffer de 'bytes'.
        const int LatBlock = 2 * 1024 * 1024;   // bloco: 512 paginas de 4 KB (ajustado por medicao contra o AIDA64)
        static double LatMeasure(long bytes)
        {
            int slots = (int)(bytes / 128);                       // posicoes de 128 B
            int blockSlots = (int)(Math.Min(bytes, (long)LatBlock) / 128);
            int blocks = Math.Max(1, slots / blockSlots);
            int[] a = new int[bytes / 4];                         // cada posicao guarda o indice (em ints) da proxima
            int[] seq = new int[slots];
            int[] bo = new int[blocks];
            for (int i = 0; i < blocks; i++) bo[i] = i;
            Random rnd = new Random(12345);
            for (int i = blocks - 1; i > 0; i--) { int j = rnd.Next(i + 1); int tmp = bo[i]; bo[i] = bo[j]; bo[j] = tmp; }
            int[] pos = new int[blockSlots];
            int n = 0;
            for (int q = 0; q < blocks; q++)
            {
                for (int i = 0; i < blockSlots; i++) pos[i] = i;
                for (int i = blockSlots - 1; i > 0; i--) { int j = rnd.Next(i + 1); int tmp = pos[i]; pos[i] = pos[j]; pos[j] = tmp; }
                for (int i = 0; i < blockSlots; i++) seq[n++] = bo[q] * blockSlots + pos[i];
            }
            for (int i = 0; i < slots; i++) a[seq[i] * 32] = seq[(i + 1) % slots] * 32;   // um unico ciclo (32 ints = 128 B)
            seq = null;
            long steps = Math.Max(4000000L, slots * 2L);
            int p = 0;
            for (long i = 0; i < slots; i++) p = a[p];            // aquecimento: uma volta completa (traz o buffer para o cache/TLB se couber)
            double best = double.MaxValue;
            int reps = bytes <= 8L * 1024 * 1024 ? 3 : 2;
            for (int r = 0; r < reps; r++)
            {
                Stopwatch sw = Stopwatch.StartNew();
                for (long i = 0; i < steps; i++) p = a[p];
                sw.Stop();
                best = Math.Min(best, sw.Elapsed.TotalMilliseconds * 1e6 / steps);
            }
            LatSink += p;
            return best;
        }

        // barra no topo da pagina (nao precisa rolar ate o fim para achar os botoes)
        void BuildBar()
        {
            UI.Btn(this, "Read again", 0, 2, 110, delegate { SpdLeitor.Pedir(); ReadAsync(); });   // v1.70 (H1): o perfil dos pentes entra na fila da thread da memoria
            UI.Btn(this, "Diagnostics", 116, 2, 100, delegate
            {
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    string d;
                    try { d = MemRead.Diagnose(); } catch (Exception ex) { d = ex.ToString(); }
                    try { BeginInvoke(new Action(delegate { try { Clipboard.SetText(d); } catch (Exception) { } MessageBox.Show(this, d + "\n(copied to the clipboard)", "BunoTunner - timings diagnostics"); })); } catch (Exception) { }
                });
            });
            UI.Btn(this, "XFast RAM...", 222, 2, 110, delegate { using (XFastRamForm f = new XFastRamForm()) f.ShowDialog(FindForm()); });
            XpButton bo = UI.Btn(this, "Optimizations...", 338, 2, 120, delegate { using (RamOptForm f = new RamOptForm(this, optHost)) f.ShowDialog(FindForm()); OptStatus(); });
            bo.Font = Xp.UiBold;
        }
        // linha do resumo com o estado das otimizacoes (ficam na janela "Otimizacoes...")
        public void OptStatus()
        {
            if (lblOptSt == null) return;
            List<string> l = new List<string>();
            if (MemClean.Opt("mc_auto", false)) l.Add("Automatic Clear Memory above " + Settings.Get("mc_autopct", "85") + "%");
            double mn, mx, cur;
            if (TimerRes.Active && TimerRes.Query(out mn, out mx, out cur)) l.Add("Timer " + cur.ToString("0.###") + " ms active");
            if (MemClean.Vk != 0) l.Add("Shortcut: " + MemClean.KeyName());
            string t = "Optimizations: " + (l.Count == 0 ? "none active" : string.Join("   •   ", l.ToArray()));
            if (lblOptSt.Text != t) lblOptSt.Text = t;
        }
        // atalho do Clear Memory capturado com a janela "Otimizacoes..." aberta
        public bool HotkeyKey(Keys keyData) { if (!hkCap) return false; Message m = new Message(); return ProcessCmdKey(ref m, keyData); }

        void BuildSummary()
        {
            XpGroup g = new XpGroup(); g.Title = "Memory summary"; g.SetBounds(0, 40, 656, 146); grpSum = g;
            lblType = Val(g, "Type:", 14, 24, 190); lblCap = Val(g, "Total capacity:", 14, 46, 190); lblSpeed = Val(g, "Speed:", 14, 68, 190);
            // v1.68: coluna da direita com o valor mais a esquerda (182 -> 214 px) para caber a tensao com o perfil do pente
            lblChan = Val(g, "Channels:", 336, 24, 214, 96); lblVolt = Val(g, "Voltage:", 336, 46, 214, 96); lblRank = Val(g, "Ranks / ECC:", 336, 68, 214, 96);
            lblBw = UI.Lbl(g, "", 14, 94, Xp.Ui, Xp.Dim);
            lblBw.AutoSize = false; lblBw.AutoEllipsis = true; lblBw.SetBounds(14, 94, 630, 20);
            RuleLine rl = new RuleLine(); rl.SetBounds(14, 116, 628, 2); g.Controls.Add(rl);
            lblOptSt = UI.Lbl(g, "", 14, 122, Xp.Ui, Xp.Good); lblOptSt.AutoSize = false; lblOptSt.AutoEllipsis = true; lblOptSt.SetBounds(14, 122, 630, 16);
            lblOptSt.Cursor = Cursors.Hand; lblOptSt.Click += delegate(object o, EventArgs e) { if (Clique.Ok(e)) using (RamOptForm f = new RamOptForm(this, optHost)) f.ShowDialog(FindForm()); OptStatus(); };
            Controls.Add(g);
            OptStatus();
        }

        void BuildMods()
        {
            // a lista cresce/encolhe sozinha para mostrar TODOS os modulos (sem barra de rolagem) e o resto da pagina desce/sobe junto
            ((XpList)lvMod).AutoFit = true; ((XpList)lvMod).SelfLayout = true; ((XpList)lvMod).Fitted += delegate { Relayout(); };
            lvMod.SetBounds(0, 196, 656, 640); lvMod.View = View.Details; lvMod.FullRowSelect = true; lvMod.GridLines = true;
            lvMod.BackColor = Xp.EditBg; lvMod.Font = Xp.Ui;
            lvMod.Columns.Add("Slot", 124); lvMod.Columns.Add("Cap.", 44); lvMod.Columns.Add("Manufacturer", 114); lvMod.Columns.Add("Part number", 142);
            lvMod.Columns.Add("MT/s", 48); lvMod.Columns.Add("Volt (SPD)", 70); lvMod.Columns.Add("Type", 48); lvMod.Columns.Add("Ranks", 42); lvMod.ShowItemToolTips = true;
            lvMod.Items.Add(new ListViewItem(new string[] { "Reading modules...", "", "", "", "", "", "", "" }));
            Controls.Add(lvMod);
        }

        void BuildTimings(string[] TSpec)
        {
            tl.Clear();
            if (grpTim != null) { Controls.Remove(grpTim); grpTim.Dispose(); }
            XpGroup g = new XpGroup(); g.Title = "Current timings (automatic reading)"; grpTim = g;
            int y = 26;
            int pos = 0;
            while (pos < TSpec.Length)
            {
                y += 4;
                UI.Lbl(g, TSpec[pos + 1], 14, y, Xp.UiBold);
                y += 22; pos += 2;
                int start = pos;
                while (pos < TSpec.Length && TSpec[pos] != "#") pos += 2;
                int n = (pos - start) / 2, rows = (n + 2) / 3;   // ordem vertical: preenche a coluna 1, depois a 2, depois a 3
                for (int k = 0; k < n; k++)
                {
                    int col = k / rows, row = k % rows, x = 14 + col * 214, yy = y + row * 20;
                    UI.Lbl(g, TSpec[start + k * 2 + 1], x, yy);
                    Label v = UI.Lbl(g, "-", x + 112, yy, Xp.UiBold, Xp.GroupText);
                    v.AutoSize = false; v.AutoEllipsis = true; v.SetBounds(x + 112, yy, 96, 18);
                    tl[TSpec[start + k * 2]] = v;
                }
                y += rows * 20;
            }
            lblLat = UI.Lbl(g, "", 14, y + 6, Xp.Ui, Xp.Dim);
            lblLat.AutoSize = false; lblLat.AutoEllipsis = true; lblLat.SetBounds(14, y + 6, 630, 20);
            lblSrc = UI.Lbl(g, "Reading timings...", 14, y + 28, Xp.Ui, Xp.Dim);
            lblSrc.AutoSize = false; lblSrc.SetBounds(14, y + 28, 630, 36);
            g.SetBounds(0, 520, 656, y + 70);
            Controls.Add(g);
            Relayout();
        }
        XpGroup grpSum;
        // empilha: barra -> resumo -> lista de modulos -> timings (respeita a rolagem da pagina)
        void Relayout()
        {
            if (grpSum == null) return;
            lvMod.Top = grpSum.Bottom + 10;
            if (grpTim != null) grpTim.Top = lvMod.Bottom + 10;
        }

        public void ReadAsync()
        {
            if (reading) return;
            reading = true;
            lblSrc.ForeColor = Xp.Dim; lblSrc.Text = "Reading timings directly from the memory controller...";
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                MemRead.Result r;
                try { r = MemRead.Read(); } catch (Exception ex) { r = new MemRead.Result(); r.Note = ex.Message; }
                try { BeginInvoke(new Action(delegate { ShowRead(r); })); } catch (Exception) { }
            });
        }

        // v1.72: ao abrir o programa. Se a aba ja foi aberta (ou esta lendo), vale a leitura dela; se nao deu, nada muda na tela
        public void ReadAtStart()
        {
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                MemRead.Result r = null;
                try { r = MemRead.AtStart(); } catch (Exception) { }
                Startup.Mark(r != null ? "RAM timings read (" + r.V.Count + " values)" : "RAM timings: not read at startup, the RAM page reads them when it opens");
                Startup.Save();
                if (r != null) try { BeginInvoke(new Action(delegate { if (!readOnce && !reading) ShowRead(r); })); } catch (Exception) { }
            });
        }

        void ShowRead(MemRead.Result r)
        {
            reading = false;
            tim = r.V;
            string[] want = SpecFor(r.Kind);
            if (r.Kind != lastKind) BuildTimings(want);
            lastKind = r.Kind;
            foreach (KeyValuePair<string, Label> kv in tl)
            {
                string v; tim.TryGetValue(kv.Key, out v);
                kv.Value.Text = v == null ? "-" : v;
            }
            if (r.V.Count > 0) { lblSrc.ForeColor = Xp.Good; lblSrc.Text = "Source: " + r.Source + "."; }
            else { lblSrc.ForeColor = Xp.Bad; lblSrc.Text = "Could not read: " + r.Note + ". Click Diagnostics and send the text."; }
            Recalc();
        }

        void Recalc()
        {
            string v; double cl;
            if (speed > 0 && tim.TryGetValue("tCAS", out v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out cl))
                lblLat.Text = "Actual CAS latency: " + (cl * 2000.0 / speed).ToString("0.00") + " ns  (tCAS x 2000 / MT/s)";
            else lblLat.Text = "";
        }

        // ---------- modulos ----------
        public void LoadAsync()
        {
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                List<RamMod> mods = RamInfo.Collect();
                try { BeginInvoke(new Action(delegate { ShowMods(mods); })); } catch (Exception) { }
            });
        }

        // tensao REAL da memoria: sensor da placa-mãe (DRAM/DIMM/VDDQ) ou o PMIC dos pentes DDR5. O valor do Windows/SPD (ex.: 1,200 V) e so o nominal JEDEC.
        int spdVolt; string memType = ""; List<RamMod> lastMods = new List<RamMod>();
        // v1.68 (F7): faixa possivel da tensao REAL por geracao (antes 0,9 a 2,1 V para todas: o "2,0 V" do Vcore x2 passava como DDR4).
        // So filtra erro de leitura, nao e "tensao recomendada"; fora da faixa nunca aparece como real
        static void Faixa(string tipo, out double lo, out double hi)
        {
            switch (tipo ?? "")
            {
                case "DDR2": lo = 1.6; hi = 2.6; break;
                case "DDR3": lo = 1.2; hi = 2.1; break;
                case "DDR4": lo = 1.0; hi = 1.8; break;
                case "DDR5": lo = 0.95; hi = 1.70; break;
                default: lo = 0.9; hi = 2.1; break;
            }
        }
        // v1.68 (F4): canal corrigido do Nuvoton NCT6687D em placas MSI (BoardFix ou "Voltage #1" x2): trava extra de 1,10 a 1,65 V
        const double MsiLo = 1.10, MsiHi = 1.65;
        static bool NctDimmErrado(Sn s, bool msiAmd)
        {
            // placa MSI com CPU AMD que o LHM pos no mapa padrao: o "DIMM" do NCT6687D e o Vcore x2 (nunca a tensao da memoria)
            return msiAmd && s.FixFrom == null && s.Group != null && s.Group.IndexOf("NCT6687D", StringComparison.OrdinalIgnoreCase) >= 0
                   && s.Group.IndexOf("NCT6687D-R", StringComparison.OrdinalIgnoreCase) < 0 && s.Name.ToUpperInvariant().Contains("DIMM");
        }
        static bool Mem(Sn s)
        {
            string n = s.Name.ToUpperInvariant();
            if (n.Contains("VTT") || n.Contains("VPP") || n.Contains("VREF")) return false;
            return n.Contains("DRAM") || n.Contains("DIMM") || n.Contains("VDDQ") || n.Contains("MEMORY") || n.Contains("MEM VDD") || n.Contains("VDDIO_MEM")
                   || (s.Group.StartsWith("RAM") && (n == "VDD" || n.StartsWith("VDD ")));
        }
        static Sn DramVoltSensor(double lo, double hi, bool msiAmd)
        {
            Sn best = null;
            foreach (Sn s in SensorHub.PcSensors)
            {
                if (s.Type != "Voltage" || !s.Last.HasValue || !Mem(s) || NctDimmErrado(s, msiAmd)) continue;
                float v = s.Last.Value; if (v < lo || v > hi) continue;
                if (s.FixFrom != null && (v < MsiLo || v > MsiHi)) continue;
                string n = s.Name.ToUpperInvariant();
                if (best == null || n.Contains("DRAM") || n.Contains("DIMM")) best = s;
                if (n.Contains("DRAM") || n.Contains("DIMM")) break;
            }
            return best;
        }
        // sensor de memoria que existe mas da valor impossivel para a geracao (ex.: "DIMM" lendo ~2,2 V em DDR4)
        static Sn DramVoltRejected(bool msiAmd)
        {
            foreach (Sn s in SensorHub.PcSensors)
            {
                if (s.Type != "Voltage" || !s.Last.HasValue || NctDimmErrado(s, msiAmd)) continue;
                string n = s.Name.ToUpperInvariant();
                if (n.Contains("VTT") || n.Contains("VPP") || n.Contains("VREF")) continue;
                if (n.Contains("DRAM") || n.Contains("DIMM")) return s;
            }
            return null;
        }
        // "Voltage #1" do NCT6687D no mapa padrao do LHM (em placa MSI com CPU AMD e o DIMM sem o x2)
        static Sn NctVoltage1()
        {
            foreach (Sn s in SensorHub.PcSensors)
                if (s.Type == "Voltage" && s.Name == "Voltage #1" && s.FixFrom == null && s.Group != null && s.Group.IndexOf("NCT6687D", StringComparison.OrdinalIgnoreCase) >= 0
                    && s.Group.IndexOf("NCT6687D-R", StringComparison.OrdinalIgnoreCase) < 0) return s;
            return null;
        }

        // ---------- v1.68 (F6): perfil XMP/EXPO gravado nos pentes ----------
        // v1.70 (H1): a aba nunca le o SPD: so pega o que a fase da memoria (SensorHub.MemoryPhase) ja leu. UpdateVolt passa aqui ao mostrar os
        // modulos e a cada segundo com a aba aberta, entao tanto faz a aba ser aberta antes ou depois da leitura terminar
        List<PerfilDoPente> perfis; int spdVer = -1; Font voltSmall;
        void PegaPerfis()
        {
            int v = SpdLeitor.Versao; if (v == spdVer) return;
            spdVer = v;
            List<PerfilDoPente> r = SpdLeitor.Obter(); if (r.Count > 0) perfis = r;
        }
        sealed class PerfResumo { public PerfilMemoria Main; public bool Multi; public double Min = double.MaxValue, Max; public List<string> Linhas = new List<string>(); }
        static double Nominal(int tipoSpd, int spd) { if (spd > 0) return spd / 1000.0; return tipoSpd == 0x0B ? 1.5 : tipoSpd == 0x12 ? 1.1 : 1.2; }
        PerfResumo Resumo()
        {
            if (perfis == null || perfis.Count == 0) return null;
            bool amd = SpdLeitor.CpuAmd();
            PerfResumo r = new PerfResumo(); HashSet<string> grupos = new HashSet<string>(); bool algum = false; HashSet<RamMod> usados = new HashSet<RamMod>();
            CultureInfo c = CultureInfo.CurrentCulture;
            foreach (PerfilDoPente p in perfis)
            {
                PerfilMemoria m = SpdPerfil.Principal(p.Perfis, amd);
                double v = m != null ? m.Vdd : Nominal(p.TipoSpd, spdVolt);
                grupos.Add(m == null ? "JEDEC" : m.Tipo + "|" + m.Numero + "|" + Math.Round(m.Vdd * 200));
                if (m != null) { algum = true; if (r.Main == null) r.Main = m; }
                r.Min = Math.Min(r.Min, v); r.Max = Math.Max(r.Max, v);
                // casa com a lista do Windows pelo part number (a ordem dos slots do Windows nao e a do SPD)
                string slot = "SPD 0x" + (0x50 + p.Slot).ToString("X2");
                foreach (RamMod w in lastMods) if (p.Peca.Length > 0 && !usados.Contains(w) && string.Equals(w.Part.Trim(), p.Peca, StringComparison.OrdinalIgnoreCase)) { slot = w.Slot; usados.Add(w); break; }
                r.Linhas.Add(slot + (p.Peca.Length > 0 ? "  " + p.Peca : "") + ": " + (m != null ? m.Tipo + " " + m.Numero + ": " + m.Vdd.ToString("0.000", c) + " V (" + m.MTs + " MT/s " + m.CL + "-" + m.Trcd + "-" + m.Trp + "-" + m.Tras + ")"
                                                                                 : "no profile (JEDEC {0} V)".Replace("{0}", v.ToString("0.000", c))));
            }
            if (!algum) return null;   // so JEDEC: como antes
            r.Multi = grupos.Count > 1;
            return r;
        }
        string PerfDica(PerfResumo pr)
        {
            if (pr == null) return "";
            CultureInfo c = CultureInfo.CurrentCulture;
            if (pr.Multi) return "The modules have different profiles:" + "\n" + string.Join("\n", pr.Linhas.ToArray()) + "\n" + "This is the voltage of the profile stored in each module, not the measured one.";
            PerfilMemoria m = pr.Main;
            string d = "{0} profile stored in the module: {1} V ({2} MT/s, {3}).".Replace("{0}", m.Tipo + " " + m.Numero).Replace("{1}", m.Vdd.ToString("0.000", c)).Replace("{2}", m.MTs.ToString())
                                                                                      .Replace("{3}", m.CL + "-" + m.Trcd + "-" + m.Trp + "-" + m.Tras);
            if (!double.IsNaN(m.Vddq) && !double.IsNaN(m.Vpp)) d += " VDDQ " + m.Vddq.ToString("0.00", c) + " V, VPP " + m.Vpp.ToString("0.00", c) + " V.";
            d += " It is not the measured voltage: it is what the manufacturer programmed in the profile, and it stays the same even if you change the voltage in the BIOS. On AMD boards XMP shows up in the BIOS as DOCP, EOCP or A-XMP.";
            if (speed > 0 && m.MTs > 0 && speed < m.MTs * 0.97) d += " " + "The memory is running at {0} MT/s, below the profile ({1} MT/s): XMP/EXPO is probably off in the BIOS, and then the real voltage is the nominal one.".Replace("{0}", speed.ToString()).Replace("{1}", m.MTs.ToString());
            return d;
        }

        void UpdateVolt()
        {
            if (lblVolt == null) return;
            PegaPerfis();
            CultureInfo c = CultureInfo.CurrentCulture;
            double lo, hi; Faixa(memType, out lo, out hi);
            string spd = spdVolt > 0 ? (spdVolt / 1000.0).ToString("0.000", c) + " V" : "";
            bool msiAmd = BoardFix.MsiDefaultMap && SpdLeitor.CpuAmd();
            Sn src = null, bad = null; double real = 0; bool corr = false, naoConf = false; string corrNome = "";
            try
            {
                Sn d = DramVoltSensor(lo, hi, msiAmd);
                if (d != null) { src = d; real = d.Last.Value; corr = d.FixFrom != null; corrNome = "\"" + d.Name + "\""; }
                else
                {
                    // BoardFix (placa da lista): o "DIMM" corrigido existe mas ficou fora da faixa = nao confirmado
                    foreach (Sn s in SensorHub.PcSensors) if (s.FixFrom != null && s.Type == "Voltage" && Mem(s) && s.Last.HasValue) { naoConf = true; bad = s; break; }
                    if (!naoConf && msiAmd)
                    {
                        // MSI + NCT6687D fora da lista, CPU AMD: DIMM real = "Voltage #1" x2, so entre 1,10 e 1,65 V
                        Sn v1 = NctVoltage1();
                        double x = v1 != null && v1.Last.HasValue ? v1.Last.Value * 2.0 : 0;
                        if (x >= MsiLo && x <= MsiHi && x >= lo && x <= hi) { src = v1; real = x; corr = true; corrNome = "\"Voltage #1\" x2"; }
                        else { naoConf = true; bad = v1; }
                    }
                    if (src == null && !naoConf) bad = DramVoltRejected(msiAmd);
                }
            }
            catch (Exception) { }
            PerfResumo pr = null; try { pr = Resumo(); } catch (Exception) { }
            string t, dica;
            if (src != null)
            {
                string rv = real.ToString("0.000", c);
                if (pr != null && pr.Multi) t = "{0} V (different profiles)".Replace("{0}", rv);
                else if (pr != null) t = rv + " V (" + pr.Main.Tipo + " " + pr.Main.Numero + ": " + pr.Main.Vdd.ToString("0.000", c) + " V)";
                else if (corr) t = "{0} V (board sensor, corrected channel)".Replace("{0}", rv);
                else t = rv + " V" + (spd.Length > 0 ? "  (SPD " + spd + ")" : "");
                dica = corr ? "Real voltage read from sensor {0} ({1}) with the channel and factor corrected: LibreHardwareMonitor 0.9.6 does not recognize this MSI board and swaps the channels of the Nuvoton NCT6687D chip (what it calls \"DIMM\" on it is Vcore x2). It is only accepted between 1.10 and 1.65 V and may differ 0.01 to 0.03 V from the BIOS value.".Replace("{0}", corrNome).Replace("{1}", src.Group)
                            : "Actual voltage read from the sensor \"" + src.Name + "\" (" + src.Group + "). The SPD value is only the nominal one stored in the memory stick.";
                if (pr != null) dica += "\n\n" + PerfDica(pr);
            }
            else
            {
                if (pr != null && pr.Multi) t = "{0} to {1} V (different profiles)".Replace("{0}", pr.Min.ToString("0.000", c)).Replace("{1}", pr.Max.ToString("0.000", c));
                else if (pr != null) t = "{0} V ({1} profile)".Replace("{0}", pr.Main.Vdd.ToString("0.000", c)).Replace("{1}", pr.Main.Tipo + " " + pr.Main.Numero);
                else if (naoConf) t = "not confirmed (SPD {0}, nominal)".Replace("{0}", spd.Length > 0 ? spd : "-");
                else t = (spd.Length > 0 ? spd + "  (SPD, nominal)" : "not reported by the BIOS");
                if (naoConf) dica = "The board sensor (DIMM channel of the Nuvoton NCT6687D, corrected for this MSI board) did not give a possible value (1.10 to 1.65 V), so it was not used." + (bad != null ? " (" + bad.Name + " = " + bad.Last.Value.ToString("0.000", c) + " V)" : "");
                else if (bad != null) dica = "The board sensor {0} reads {1} V, outside the possible range for {2} ({3} to {4} V), so it was ignored.".Replace("{0}", "\"" + bad.Name + "\" (" + bad.Group + ")")
                                                 .Replace("{1}", bad.Last.Value.ToString("0.000", c)).Replace("{2}", memType.Length > 0 ? memType : "the memory").Replace("{3}", lo.ToString("0.00", c)).Replace("{4}", hi.ToString("0.00", c));
                else if (pr == null) dica = "The motherboard did not expose a memory voltage sensor; this is the nominal value (SPD/JEDEC) reported by Windows, not the real voltage applied by the BIOS.";
                else dica = "The motherboard did not expose a memory voltage sensor.";
                if (pr != null) dica += "\n\n" + PerfDica(pr);
                else if (naoConf || bad != null) dica += " This is the nominal value (SPD/JEDEC) reported by Windows, not the real voltage applied by the BIOS.";
            }
            // texto comprido (ex.: canal corrigido, faixa de perfis): letra normal (ou menor) em vez de negrito para caber
            Font f = Xp.UiBold;
            if (TextRenderer.MeasureText(t, f).Width > lblVolt.Width) f = Xp.Ui;
            if (TextRenderer.MeasureText(t, f).Width > lblVolt.Width)
            {
                if (voltSmall == null || voltSmall.FontFamily.Name != Xp.Ui.FontFamily.Name) voltSmall = new Font(Xp.Ui.FontFamily, 7.5f);
                f = voltSmall;
            }
            if (lblVolt.Font != f) lblVolt.Font = f;
            if (lblVolt.Text != t) lblVolt.Text = t;
            rtip.SetToolTip(lblVolt, dica);
        }

        void ShowMods(List<RamMod> mods)
        {
            lvMod.Items.Clear();
            if (mods.Count == 0)
            {
                lvMod.Items.Add(new ListViewItem(new string[] { "No module reported by Windows (WMI)", "", "", "", "", "", "", "" }));
                return;
            }
            long total = 0; int maxConf = 0, maxSpd = 0, volt = 0, ranks = 0; bool ecc = false; string type = mods[0].Type;
            foreach (RamMod m in mods)
            {
                total += m.Cap; maxConf = Math.Max(maxConf, m.Conf); maxSpd = Math.Max(maxSpd, m.Speed); if (m.Volt > 0) volt = m.Volt; ranks += m.Rank; ecc |= m.Ecc;
                lvMod.Items.Add(new ListViewItem(new string[] { m.Slot + (m.Bank.Length > 0 ? "  (" + m.Bank + ")" : ""), (m.Cap >> 30) + " GB", m.Maker, m.Part,
                    (m.Conf > 0 ? m.Conf : m.Speed).ToString(), m.Volt > 0 ? (m.Volt / 1000.0).ToString("0.00") + " V" : "-", m.Type, m.Rank > 0 ? m.Rank.ToString() : "?" }));
            }
            bool est; channels = RamInfo.Channels(mods, out est);
            speed = maxConf > 0 ? maxConf : maxSpd;
            lblType.Text = type + "  (" + mods.Count + " module(s))";
            lblCap.Text = (total >> 30) + " GB";
            lblSpeed.Text = speed + " MT/s" + (maxSpd > 0 && maxSpd != speed ? "  (nominal " + maxSpd + ")" : "") + "  =  " + (speed / 2) + " real MHz";
            lblChan.Text = RamInfo.ChannelText(channels) + (est ? "  (estimated)" : "");
            spdVolt = volt; memType = type ?? ""; lastMods = mods; UpdateVolt();
            lblRank.Text = (ranks > 0 ? ranks + " rank(s) in total" : "ranks ?") + "  /  ECC: " + (ecc ? "yes" : "no");
            lblBw.Text = "Theoretical bandwidth: " + (speed * 8.0 * channels / 1000.0).ToString("0.0") + " GB/s  (MT/s x 8 bytes x " + channels + " channel(s)).  " +
                         (type == "DDR5" ? "DDR5: each module has two 32-bit sub-channels." : "");
            Recalc();
        }
    }
}
