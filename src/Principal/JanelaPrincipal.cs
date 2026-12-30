// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Janela principal (barra lateral, paginas, atualizacao)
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
    class MainForm : XpForm
    {
        ComboBox cmb = new ComboBox();
        Gpu cur;
        Panel pgFan, pgOc, pgSpec, pgCpu, pgBench, pgRam, pgAff, pgUnin, pgNet, pgSto, pgOpt; MoboPage pgMobo;
        FanPage fanPage; RamPage ramPage; AffinityPage affPage;
        XpIconButton btnRam, btnAff, btnUnin, btnNet, btnSto, btnOpt, btnMobo;
        Label lblGpuSel;
        ListView lvCpu = new XpList(); BrandHeader hdrCpu = new BrandHeader(), hdrGpu = new BrandHeader() { IsGpu = true };
        List<ListViewItem> cpuLive = new List<ListViewItem>();
        ListViewItem gpuLiveSep, gpuPkgItem;   // v1.64: consumo (package) da GPU ao vivo, dentro da lista (antes um rotulo embaixo)
        Timer timer = new Timer();
        Label status = new Label();
        string statusText, statusNow;   // v1.75: statusNow = texto do momento (procurando/baixando atualizacao, relendo tudo): o Tick de 1 s o apagava
        SensorForm sensForm;
        XpIconButton btnFan, btnOc, btnSpec, btnCpu, btnBench;
        ToolTip tip = new ToolTip();
        // benchmark
        ComboBox cbBThr, cbBRam, cbBDrive, cbBSize, cbBPass, cbTheme;
        Label lblTheme, lblBRate, lblBAvg, lblBPeak, lblBTemp, lblBErr, lblBTime, lblBMsg;
        XpOption chkBSafe; XpText txBTemp; XpProgress pbBench;
        XpGraph grBench = new XpGraph(); ListView lvBench = new XpList(); Timer tmBench = new Timer();
        Sn bsnRate, bsnTemp; float? bRateNow, bTempNow;
        RenderForm rf; bool bExt; string bU = ""; double bSc = 1; Action bFallback; bool bRunning; int bKind, bDurSec, bN, gpuGen; long bLast; DateTime bStart, bLastT; double bSum, bPeak, bTempMax;
        static readonly string[] BName = { "GPU", "CPU", "FPU", "RAM", "SSD" };
        static readonly string[] BUnit = { "GFLOPS", "Mrays/s", "GFLOPS", "GB/s", "MB/s" };
        static readonly double[] BScale = { 1e-9, 1e-6, 1e-9, 1e-9, 1e-6 };
        const string PayPalUrl = "https://www.paypal.com/donate/?business=LYD3FYNZCDRLE&no_recurring=0&item_name=Thanks%21&currency_code=BRL&source=qr";
        const string LivePixUrl = "https://livepix.gg/buno";

        // overclock
        XpSlider slCore, slMem, slPow, slTemp;
        XpText txCore, txMem, txPow, txTemp, txLockC1, txLockC2, txLockM1, txLockM2;
        Label rgCore, rgMem, rgPow, rgTemp, lblOcMsg, lblClocks, lblUCore, lblUMem, lblUPow, lblUTemp, lblOcInfo;
        XpGroup grpOc; XpButton btnOcApply, btnOcReset; VoltPanel voltPanel;
        List<Control> ocLock = new List<Control>();
        // specs
        ListView lvSpec = new XpList();

        public MainForm()
        {
            Text = "BunoTunner";
            // v1.52: 50 px a mais para o botao da placa-mae na barra lateral. Em telas baixas (ex.: 1366x768 com a barra de tarefas)
            // a janela fica com a altura antiga e os botoes da barra lateral ficam um pouco menores e mais juntos
            // v1.54: mais 34 px para o botao do relatorio de diagnostico (embaixo de Sensores); telas baixas: botoes menores e mais juntos
            bool compact = false;
            try { compact = Screen.PrimaryScreen.WorkingArea.Height < 790; } catch (Exception) { }
            sbPitch = compact ? 43 : 50; sbSize = compact ? 41 : 48;
            Size = new Size(772, compact ? 706 : 790);

            Startup.Mark("MainForm: start");
            SensorHub.Open();
            Startup.Mark("SensorHub.Open done");

            tip.InitialDelay = 200; tip.ReshowDelay = 100; tip.AutoPopDelay = 8000;

            Panel right = new Panel(); right.Dock = DockStyle.Fill; right.Padding = new Padding(8);
            TaskPane left = new TaskPane(); left.Dock = DockStyle.Left; left.Width = 72; left.SepY = 12 + 6 * sbPitch - 2;
            Panel bar = new Panel(); bar.Dock = DockStyle.Bottom; bar.Height = 30; bar.BackColor = Xp.Face;
            status.AutoSize = false; status.BackColor = Color.Transparent; status.TextAlign = ContentAlignment.MiddleLeft;
            statusText = SensorHub.Status(); status.SetBounds(6, 7, 250, 16); status.AutoEllipsis = true; status.Text = statusText;
            bar.Controls.Add(status);

            // doacoes (canto inferior direito)
            XpIconButton bPay = new XpIconButton("paypal", 24), bLive = new XpIconButton("livepix", 24);
            bPay.Top = 3; bLive.Top = 3;
            bar.Controls.Add(bPay); bar.Controls.Add(bLive);
            // v1.75: o Theme fica encostado nos icones de doacao (antes sobrava no meio da barra, do tempo da opcao de idioma); o texto de status usa o espaco que sobrou
            EventHandler place = delegate
            {
                bLive.Left = bar.Width - 32; bPay.Left = bar.Width - 62;
                if (cbTheme == null) return;
                cbTheme.Left = bPay.Left - 8 - cbTheme.Width; lblTheme.Left = cbTheme.Left - lblTheme.PreferredWidth - 4;
                status.Width = Math.Max(60, lblTheme.Left - 10 - status.Left);
            };
            bar.Resize += place; place(null, EventArgs.Empty);
            bPay.Click += delegate { Donate(PayPalUrl, "PayPal"); };
            bLive.Click += delegate { Donate(LivePixUrl, "LivePix"); };
            tip.SetToolTip(bPay, "Support BunoTunner via PayPal");
            tip.SetToolTip(bLive, "Support BunoTunner via LivePix");

            Controls.Add(right);
            Controls.Add(left);
            Controls.Add(bar);

            // painel lateral: so icones (a descricao aparece ao passar o mouse)
            btnFan = IconBtn(left, "fan", 12, SbY(6), "Fans\nAutomatic, manual (% and RPM) and temperature curve", delegate { ShowPage(pgFan); });
            btnOc = IconBtn(left, "oc", 12, SbY(7), "Overclock\nCore clock, memory clock, TDP, temperature limit and clock locking", delegate { ShowPage(pgOc); });
            btnSpec = IconBtn(left, "gpu", 12, SbY(1), "GPU specifications\nAll graphics card data", delegate { ShowPage(pgSpec); });
            btnCpu = IconBtn(left, "cpuimg", 12, SbY(0), "CPU specifications\nProcessor, cores, cache, clocks and instruction sets", delegate { ShowPage(pgCpu); });
            btnBench = IconBtn(left, "bench", 12, SbY(8), "Benchmark / Stress test\nGPU, CPU, FPU, RAM and SSD with error checking and temperature limit", delegate { ShowPage(pgBench); });
            btnRam = IconBtn(left, "ram", 12, SbY(2), "RAM\nSpeed, channels, voltage, modules and basic timings (tCAS, tRCD, tRP, tRAS, tRC, tRFC, Command Rate)", delegate { ShowPage(pgRam); });
            btnMobo = IconBtn(left, "mobo", 12, SbY(3), "Motherboard\nModel, maker, chipset, BIOS, slots, supported memory and ports; official page and latest BIOS", delegate { ShowPage(pgMobo); });
            btnSto = IconBtn(left, "health", 12, SbY(4), "Storage health\nRemaining life, temperature and S.M.A.R.T. of NVMe/SATA SSDs and HDDs", delegate { ShowPage(pgSto); });
            btnNet = IconBtn(left, "net", 12, SbY(5), "Internet\nSpeed test (ping, download, upload) and network information", delegate { ShowPage(pgNet); });
            btnAff = IconBtn(left, "aff", 12, SbY(9), "Process affinity\nChoose which cores each program runs on; presets and automatic rules", delegate { ShowPage(pgAff); });
            btnUnin = IconBtn(left, "trash", 12, SbY(10), "Uninstaller\nRemoves programs completely: leftover folders, registry, startup entries, services and tasks; also removes what refuses to uninstall", delegate { ShowPage(pgUnin); });
            btnOpt = IconBtn(left, "opt", 12, SbY(11), "Windows optimizations\nTemp cleanup, memory compression and other tweaks", delegate { ShowPage(pgOpt); });
            IconBtn(left, "chart", 12, SbY(12), "Sensors\nEverything in one window: GPU, CPU, motherboard, memory, disks and fans, with graph, search and alerts", delegate { OpenSensors(); });
            // v1.54: botao pequeno do relatorio de diagnostico
            ReportBtn bRep = new ReportBtn(); bRep.SetBounds(36 - 14, SbY(12) + sbSize + 5, 28, 28); left.Controls.Add(bRep);
            bRep.Click += delegate { OpenDiag(); };
            tip.SetToolTip(bRep, "Diagnostic report\nCreates a report with the PC specs and the result of each BunoTunner function (read-only: it changes nothing on the PC). To send to the developer when something doesn't work.");

            // topo: escolha da GPU
            lblGpuSel = UI.Lbl(right, "Graphics card:", 0, 6, Xp.UiBold);
            cmb.DropDownStyle = ComboBoxStyle.DropDownList; cmb.Font = Xp.Ui;
            cmb.SetBounds(95, 2, 330, 22);
            right.Controls.Add(cmb);
            // PawnIO (ao lado da escolha da GPU)
            XpButton bPawn = new XpButton(); bPawn.Text = PawnIo.Installed() ? "PawnIO installed" : "Install PawnIO";
            bPawn.SetBounds(440, 2, 140, 22); bPawn.Enabled = !PawnIo.Installed();
            bPawn.Click += delegate { PawnIo.InstallNow(this); };
            right.Controls.Add(bPawn);
            tip.SetToolTip(bPawn, "PawnIO: driver used by LibreHardwareMonitor to read CPU/motherboard sensors and control motherboard fans. Click to download and install.");
            // iniciar com o Windows (canto superior direito, mesmo tamanho dos botoes PayPal/LivePix)
            bWin = new XpIconButton("win10", 24); bWin.Top = 2;
            right.Controls.Add(bWin); bWin.BringToFront();
            right.Resize += delegate { bWin.Left = right.ClientSize.Width - 32; };
            bWin.Left = 676 - 24;
            SetAutoBtn(false);
            bWin.Click += delegate { ToggleAutoStart(); };
            // botao de atualizacao (a esquerda do "iniciar com o Windows")
            bUpd = new XpIconButton("update", 24); bUpd.Top = 2;
            right.Controls.Add(bUpd); bUpd.BringToFront();
            right.Resize += delegate { bUpd.Left = right.ClientSize.Width - 62; };
            bUpd.Left = 676 - 54;
            tip.SetToolTip(bUpd, "Check for updates\nLooks for a newer BunoTunner version and, if you want, downloads and installs it.");
            bUpd.Click += delegate { CheckUpdate(); };
            // botao de atualizar tudo (entre o PawnIO e o de atualizacao)
            bRef = new XpIconButton("refresh", 24); bRef.Top = 2;
            right.Controls.Add(bRef); bRef.BringToFront();
            right.Resize += delegate { bRef.Left = right.ClientSize.Width - 92; };
            bRef.Left = 676 - 84;
            tip.SetToolTip(bRef, "Refresh everything\nReads GPU, CPU, RAM, disks, overclock and sensors again. Use it after changing clocks or another setting in another program.");
            bRef.Click += delegate { RefreshAll(); };
            lblTheme = UI.Lbl(bar, "Theme:", 264, 8, Xp.UiBold);
            cbTheme = new ComboBox(); cbTheme.DropDownStyle = ComboBoxStyle.DropDownList; cbTheme.Font = Xp.Ui; cbTheme.SetBounds(306, 4, 160, 22); cbTheme.DropDownWidth = 230;
            foreach (int ti in Xp.MenuOrder) cbTheme.Items.Add(Xp.ThemeNames[ti]);
            cbTheme.SelectedIndex = Math.Max(0, Array.IndexOf(Xp.MenuOrder, Xp.Theme));
            bar.Controls.Add(cbTheme);
            lblTheme.SizeChanged += place; place(null, EventArgs.Empty);   // a largura do rotulo muda com a letra de cada tema
            cbTheme.SelectedIndexChanged += delegate
            {
                int tix = Xp.MenuOrder[Math.Max(0, cbTheme.SelectedIndex)];
                Xp.SetTheme(tix);
                Settings.Set("theme", Xp.ThemeIds[tix]);
                Xp.ApplyAll();
                Invalidate(true);
            };
            tip.SetToolTip(cbTheme, "Changes the program's look: Vintage (Win 95), Luna (Win XP), Frutiger Aero (Win 7), Realistic (Win 10), Dark, SteamPunk, CyberPunk, GTA VI or Matrix");
            foreach (Gpu g in SensorHub.Gpus) cmb.Items.Add(g);

            // v1.56: a altura 586 era da janela de 706 px; com a janela mais alta (756/790) a ancora guardava a diferenca como margem vazia embaixo
            Panel host = new Panel(); host.SetBounds(0, 34, 676, 586 + Math.Max(0, Height - 706));
            host.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            right.Controls.Add(host);
            fanPage = new FanPage(); pgFan = fanPage; pgOc = BuildOcPage(); pgSpec = BuildSpecPage(); pgCpu = BuildCpuPage(); pgBench = BuildBenchPage();
            ramPage = new RamPage(); pgRam = ramPage; affPage = new AffinityPage(); pgAff = affPage; pgUnin = new UninstallPage(); pgNet = new NetPage(); pgSto = new StoragePage(); pgOpt = new OptPage(); pgMobo = new MoboPage();
            host.Controls.Add(pgFan); host.Controls.Add(pgOc); host.Controls.Add(pgSpec); host.Controls.Add(pgCpu); host.Controls.Add(pgBench); host.Controls.Add(pgRam); host.Controls.Add(pgAff); host.Controls.Add(pgUnin); host.Controls.Add(pgNet); host.Controls.Add(pgSto); host.Controls.Add(pgOpt); host.Controls.Add(pgMobo);
            Shown += delegate
            {
                Startup.Mark("window shown");
                Startup.CloseSplash();
                Startup.Save();
                Instalacao.TarefasMudaram += RefreshAutoBtn;   // v1.61: a manutencao das tarefas corrigiu a de iniciar com o Windows
                RefreshAutoBtn();
                Overlay.Init();
                MemClean.Init(); ramPage.ShowHk();
                try { File.Delete(Application.ExecutablePath + ".old"); } catch (Exception) { }
                bool trayStart = false;
                foreach (string a in Environment.GetCommandLineArgs()) if (a == "--tray") trayStart = true;
                if (trayStart && tray != null && Settings.Get("tray", "1") == "1") Hide();
                else
                {
                    ForceFront();
                    // v1.71: com a janela ja aberta (antes vinha primeiro, ate ao iniciar com o Windows na bandeja) e com a instalacao automatica
                    BeginInvoke(new Action(delegate { try { PawnIo.CheckAtStartup(this); } catch (Exception) { } }));
                }
                StartGpuExtras();
                ramPage.LoadAsync(); ramPage.ReadAtStart();   // v1.72: modulos e timings ja na abertura
                // WMI e lento: coleta a CPU em segundo plano para nao travar a janela
                // v1.66: uma excecao aqui (thread do pool) fechava o programa inteiro
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    List<string[]> rows;
                    try { rows = CpuInfo.Collect(); }
                    catch (Exception ex) { rows = new List<string[]>(); rows.Add(new string[] { "Warning", "Failed to read the CPU: " + ex.Message }); }
                    try { BeginInvoke(new Action(delegate { FillCpu(rows); })); } catch (Exception) { }
                });
            };
            Startup.Mark("MainForm: pages created");
            ShowPage(pgCpu);

            cmb.SelectedIndexChanged += delegate { LoadGpu(); };
            if (cmb.Items.Count > 0) cmb.SelectedIndex = PreferredGpu();   // v1.57: a dedicada primeiro
            else
            {
                MessageBox.Show("No graphics card was detected.\nInstall or update the graphics driver and open BunoTunner as administrator.", "BunoTunner");
            }

            timer.Interval = 1000;
            timer.Tick += delegate { try { Tick(); } catch (Exception) { } };
            timer.Start();
            FormClosing += OnClosing;
            FormClosed += delegate { Encerra(); };
            InitTray();
        }

        int sbPitch = 50, sbSize = 48;
        int SbY(int i) { return 12 + i * sbPitch; }
        XpIconButton IconBtn(Control parent, string kind, int x, int y, string tipText, EventHandler h)
        {
            XpIconButton b = new XpIconButton(kind, sbSize);
            b.Location = new Point(x + (48 - sbSize) / 2, y);
            b.Click += h;
            parent.Controls.Add(b);
            iconTip.SetIconTip(b, tipText);
            return b;
        }
        IconTip iconTip = new IconTip();

        void Donate(string url, string nome)
        {
            if (string.IsNullOrEmpty(url)) { MessageBox.Show("The link for " + nome + " has not been set up yet.\nComing soon!", "BunoTunner"); return; }
            try { Proc.Open(url); } catch (Exception ex) { MessageBox.Show(ex.Message, "BunoTunner"); }
        }

        static readonly string[] PageNames = { "Fans", "Overclock", "GPU specifications", "CPU specifications", "Benchmark", "RAM", "Affinity", "Uninstaller", "Internet", "Disks", "Optimizations", "Motherboard" };
        // v1.55: mede a 1a abertura de cada pagina ate a tela ficar pronta (desenhada e sem nada pendente), nao so a troca
        readonly List<Panel> opened = new List<Panel>();
        void ShowPage(Panel p)
        {
            bool first = p != null && !opened.Contains(p);
            if (first) opened.Add(p);
            Stopwatch sw = Stopwatch.StartNew();
            ShowPage0(p);
            if (!first) return;
            string nm = null;
            for (int i = 0; i < PageNames.Length; i++) if (PageOf(i) == p) { nm = PageNames[i]; break; }
            if (nm == null) return;
            EventHandler h = null;
            h = delegate { Application.Idle -= h; Diag.Time("Open the page " + nm + " (1st time, until ready)", sw.ElapsedMilliseconds); };
            Application.Idle += h;
        }
        Panel PageOf(int i) { Panel[] pages = { pgFan, pgOc, pgSpec, pgCpu, pgBench, pgRam, pgAff, pgUnin, pgNet, pgSto, pgOpt, pgMobo }; return pages[i]; }
        void ShowPage0(Panel p)
        {
            Panel[] pages = { pgFan, pgOc, pgSpec, pgCpu, pgBench, pgRam, pgAff, pgUnin, pgNet, pgSto, pgOpt, pgMobo };
            XpIconButton[] btns = { btnFan, btnOc, btnSpec, btnCpu, btnBench, btnRam, btnAff, btnUnin, btnNet, btnSto, btnOpt, btnMobo };
            for (int i = 0; i < pages.Length; i++)
            {
                pages[i].Visible = p == pages[i];
                if (btns[i] != null) { btns[i].Selected = p == pages[i]; btns[i].Invalidate(); }
            }
            lblGpuSel.Visible = cmb.Visible = p != pgCpu && p != pgRam && p != pgAff && p != pgUnin && p != pgNet && p != pgSto && p != pgOpt && p != pgMobo;
            if (p == pgMobo) pgMobo.LoadOnce();
            if (p == pgBench) BenchOpened();   // v1.66
        }

        // v1.54: relatorio de diagnostico (uma janela por vez)
        DiagForm diagForm;
        void OpenDiag()
        {
            if (diagForm != null && !diagForm.IsDisposed) { if (diagForm.WindowState == FormWindowState.Minimized) diagForm.WindowState = FormWindowState.Normal; diagForm.BringToFront(); return; }
            diagForm = new DiagForm();
            diagForm.Show(this);
        }

        void OpenSensors()
        {
            if (sensForm == null || sensForm.IsDisposed)
            {
                List<Sn> all = new List<Sn>();
                all.AddRange(SensorHub.GpuSensors); all.AddRange(SensorHub.PcSensors);
                sensForm = new SensorForm("BunoTunner - Sensors (GPU, CPU, motherboard, memory, disks, fans...)", all);
                sensForm.Show();
            }
            else { if (sensForm.WindowState == FormWindowState.Minimized) sensForm.WindowState = FormWindowState.Normal; sensForm.BringToFront(); }
        }

        void OcRow(Control parent, string title, int y, XpSlider s, XpText t, out Label unit, out Label range)
        {
            UI.Lbl(parent, title, 14, y, Xp.UiBold);
            s.SetBounds(14, y + 14, 400, 34); parent.Controls.Add(s);
            t.Location = new Point(424, y + 20); t.Width = 56; parent.Controls.Add(t);
            unit = UI.Lbl(parent, "MHz", 486, y + 24);
            range = UI.Lbl(parent, "", 530, y + 24, Xp.Ui, Xp.Dim);
            UI.Bind(s, t);
        }

        Panel BuildOcPage()
        {
            Panel p = new Panel(); p.Dock = DockStyle.Fill;
            // submenus: clocks/limites (o de sempre) e tensao da GPU
            XpTabStrip tabs = new XpTabStrip(); tabs.Tabs = new string[] { "Clocks and limits", "GPU voltage" }; tabs.SetBounds(0, 0, 676, 24); p.Controls.Add(tabs);
            Panel pc = new Panel(); pc.SetBounds(0, 26, 676, 560); p.Controls.Add(pc);
            voltPanel = new VoltPanel(); voltPanel.Location = new Point(0, 26); voltPanel.Visible = false; p.Controls.Add(voltPanel);
            tabs.Changed += delegate
            {
                if (tabs.Sel == 1 && !voltPanel.EnsureAccepted(FindForm())) { tabs.Sel = 0; return; }
                pc.Visible = tabs.Sel == 0; voltPanel.Visible = tabs.Sel == 1;
                if (tabs.Sel == 1) try { voltPanel.Bind(cur); } catch (Exception) { }
            };
            XpGroup g = new XpGroup(); g.Title = "Overclock / limits"; g.SetBounds(0, 0, 676, 432);
            grpOc = g;
            Label warn = new Label();
            warn.SetBounds(14, 22, 648, 34); warn.Tag = "warn"; warn.BackColor = Xp.EditBg; warn.BorderStyle = BorderStyle.FixedSingle;
            warn.ForeColor = Xp.Text;
            warn.Text = "  WARNING: overclocking can cause crashes and artifacts. Go in small steps and test stability.\n  Lasts until reboot or until you click Reset. Works on NVIDIA, AMD (Overdrive8) and Intel Arc.";
            warn.Font = Xp.Ui; g.Controls.Add(warn);

            slCore = new XpSlider(); txCore = new XpText();
            slMem = new XpSlider(); txMem = new XpText();
            slPow = new XpSlider(); txPow = new XpText();
            slTemp = new XpSlider(); txTemp = new XpText();
            OcRow(g, "Core Clock (offset)", 66, slCore, txCore, out lblUCore, out rgCore);
            OcRow(g, "Memory Clock (offset)", 118, slMem, txMem, out lblUMem, out rgMem);
            OcRow(g, "Power Limit / TDP", 170, slPow, txPow, out lblUPow, out rgPow);
            OcRow(g, "Temp Limit (thermal target)", 222, slTemp, txTemp, out lblUTemp, out rgTemp);

            ocLock.Clear();
            ocLock.Add(UI.Lbl(g, "Lock core clock (MHz):  min", 14, 282));
            txLockC1 = UI.Txt(g, 210, 278, 50, ""); ocLock.Add(txLockC1); ocLock.Add(UI.Lbl(g, "max", 268, 282)); txLockC2 = UI.Txt(g, 292, 278, 50, ""); ocLock.Add(txLockC2);
            ocLock.Add(UI.Btn(g, "Lock", 352, 276, 70, delegate { LockClocks(true); }));
            ocLock.Add(UI.Lbl(g, "Lock memory clock (MHz):  min", 14, 312));
            txLockM1 = UI.Txt(g, 210, 308, 50, ""); ocLock.Add(txLockM1); ocLock.Add(UI.Lbl(g, "max", 268, 312)); txLockM2 = UI.Txt(g, 292, 308, 50, ""); ocLock.Add(txLockM2);
            ocLock.Add(UI.Btn(g, "Lock", 352, 306, 70, delegate { LockClocks(false); }));
            ocLock.Add(UI.Btn(g, "Unlock all", 432, 291, 110, delegate { UnlockClocks(); }));

            btnOcApply = UI.Btn(g, "Apply", 14, 352, 120, delegate { ApplyOc(); }); btnOcApply.Height = 28;
            btnOcReset = UI.Btn(g, "Reset all", 144, 352, 120, delegate { ResetOc(); }); btnOcReset.Height = 28;
            btnOcLink = UI.Btn(g, "Create shortcut", 274, 352, 120, delegate { CreateOcShortcut(); }); btnOcLink.Height = 28;
            tip.SetToolTip(btnOcLink, "Creates a desktop icon that applies these OC values with one click (without opening BunoTunner). It can be pinned to the taskbar and Start.\nWith more than one graphics card, a single shortcut can hold the values of each one: apply the overclock on every card first.");
            lblOcMsg = UI.Lbl(g, "", 14, 386, Xp.UiBold, Xp.Good);
            lblOcMsg.AutoSize = false; lblOcMsg.SetBounds(14, 386, 648, 42);
            pc.Controls.Add(g);

            XpGroup c = new XpGroup(); c.Title = "Current clocks and support of this card"; c.SetBounds(0, 438, 676, 120);
            lblClocks = UI.Lbl(c, "-", 14, 20);
            lblOcInfo = UI.Lbl(c, "", 14, 42, Xp.Ui, Xp.Dim);
            lblOcInfo.AutoSize = false; lblOcInfo.SetBounds(14, 42, 648, 62);
            pc.Controls.Add(c);
            return p;
        }

        void LockClocks(bool core)
        {
            if (cur == null || !cur.Nv) return;
            int mn = UI.Int(core ? txLockC1 : txLockM1, 0), mx = UI.Int(core ? txLockC2 : txLockM2, 0);
            if (mn <= 0 || mx < mn) { lblOcMsg.ForeColor = Xp.Bad; lblOcMsg.Text = "Enter valid min and max."; return; }
            int r = core ? Nvml.LockGpu(cur.H, (uint)mn, (uint)mx) : Nvml.LockMem(cur.H, (uint)mn, (uint)mx);
            lblOcMsg.ForeColor = r == 0 ? Xp.Good : Xp.Bad;   // v1.71: a cor ficava a da mensagem anterior
            lblOcMsg.Text = r == 0 ? (core ? "Core" : "Memory") + " clock locked." : "Failed: " + Nvml.Err(r);
        }

        void UnlockClocks()
        {
            if (cur == null || !cur.Nv) return;
            int a = Nvml.UnlockGpu(cur.H), b = Nvml.UnlockMem(cur.H);
            // v1.71: dizia "unlocked" com so uma das duas liberada. Placa que nao tem um dos bloqueios (nao suportado) nao conta como falha
            bool na = a == NvOc.NvNotSup, nb = b == NvOc.NvNotSup, ok = (a == 0 && (b == 0 || nb)) || (na && b == 0);
            lblOcMsg.ForeColor = ok ? Xp.Good : Xp.Bad;
            lblOcMsg.Text = ok ? "Clocks unlocked." : a == 0 ? "Core clock unlocked; memory clock failed: " + Nvml.Err(b) : b == 0 ? "Memory clock unlocked; core clock failed: " + Nvml.Err(a) : "Failed: " + Nvml.Err(na ? b : a);
        }

        // Configura um slider a partir da capacidade lida do driver
        void OcSetup(XpSlider s, XpText t, Label rg, Label unit, OcCap c, string tipText)
        {
            s.Enabled = t.Enabled = c.Ok;
            unit.Text = c.Unit.Length > 0 ? c.Unit : unit.Text;
            if (c.Ok)
            {
                s.Minimum = c.Min; s.Maximum = c.Max;
                s.Value = Math.Max(c.Min, Math.Min(c.Max, c.Cur));
                t.Text = s.Value.ToString();
                rg.Text = "(" + c.Min + " to " + c.Max + ")";
            }
            else
            {
                s.Minimum = 0; s.Maximum = 1; s.Value = 0; t.Text = "-";
                rg.Text = "(unavailable)";
            }
            tip.SetToolTip(s, c.Ok ? tipText : "Unavailable: " + c.Why);
        }

        void ApplyOc()
        {
            GpuOc oc = cur == null ? null : cur.Oc;
            if (oc == null) { lblOcMsg.ForeColor = Xp.Bad; lblOcMsg.Text = "Overclock unavailable for this GPU. " + (cur != null ? cur.OcWhy : ""); return; }
            List<string> lines = new List<string>();
            bool bad = false;
            Action<string, string> add = delegate(string k, string r) { lines.Add(k + ": " + r); if (!GpuOc.IsOk(r) && !r.StartsWith(GpuOc.NotSup)) bad = true; };
            if (oc.Core.Ok) { add("Core", oc.SetCore(slCore.Value)); }
            if (oc.Mem.Ok) { add("Mem", oc.SetMem(slMem.Value)); }
            if (oc.Power.Ok && slPow.Value != oc.Power.Cur) { string r = oc.SetPower(slPow.Value); if (GpuOc.IsOk(r)) oc.Power.Cur = slPow.Value; add("TDP", r); }
            if (oc.Temp.Ok && slTemp.Value != oc.Temp.Cur) { string r = oc.SetTemp(slTemp.Value); if (GpuOc.IsOk(r)) oc.Temp.Cur = slTemp.Value; add("Temp", r); }
            if (lines.Count == 0) lines.Add("No adjustments available on this card.");
            lblOcMsg.ForeColor = bad ? Xp.Bad : Xp.Good;
            lblOcMsg.Text = string.Join("\n", lines.ToArray());
        }

        XpButton btnOcLink;
        void CreateOcShortcut()
        {
            GpuOc oc = cur == null ? null : cur.Oc;
            if (oc == null) { lblOcMsg.ForeColor = Xp.Bad; lblOcMsg.Text = "Overclock unavailable for this GPU. " + (cur != null ? cur.OcWhy : ""); return; }
            if (!Instalacao.IsInstalled) { Instalacao.PedirInstalar(this); return; }   // v1.60: atalhos de OC so com o programa instalado (v1.71: avisa antes de pedir o nome)
            OcShortcut.Profile p = new OcShortcut.Profile();
            // v1.76: com mais de uma placa que aceita overclock, um atalho so pode guardar os valores de cada uma
            List<OcShortcut.Card> cs = new List<OcShortcut.Card>(); List<bool> mexida = new List<bool>();
            foreach (Gpu x in SensorHub.Gpus)
            {
                if (x.Oc == null) continue;
                if (x != cur) try { x.Oc.Refresh(); } catch (Exception) { continue; }
                bool m; OcShortcut.Card c = CardDe(x, x == cur, out m); if (x != cur && c.Summary().Length == 0) continue;
                if (x == cur) { cs.Insert(0, c); mexida.Insert(0, true); } else { cs.Add(c); mexida.Add(m); }
            }
            if (cs.Count == 0) { bool m; cs.Add(CardDe(cur, true, out m)); mexida.Add(true); }
            string name;
            if (cs.Count == 1)
            {
                p.Cards.Add(cs[0]);
                name = PromptForm.Ask(this, "Create OC shortcut", "Shortcut name (shown under the desktop icon):" + "\n" + p.Summary(), OcCardsForm.Nome(cs[0]));
            }
            else name = OcCardsForm.Ask(this, cs, mexida, p.Cards);
            if (string.IsNullOrEmpty(name) || p.Cards.Count == 0) return;
            p.Name = name;
            bool ok; string r = OcShortcut.Create(p, out ok);
            lblOcMsg.ForeColor = ok ? Xp.Good : Xp.Bad; lblOcMsg.Text = r;
        }
        // os valores de uma placa para o atalho: na selecionada, os da tela; nas outras, o que esta aplicado agora. mudou = diferente do original
        OcShortcut.Card CardDe(Gpu g, bool tela, out bool mudou)
        {
            GpuOc oc = g.Oc; OcShortcut.Card c = new OcShortcut.Card(); c.Gpu = g.Name; c.Id = g.OcId;
            if (oc.Core.Ok) c.Core = tela ? slCore.Value : oc.Core.Cur;
            if (oc.Mem.Ok) c.Mem = tela ? slMem.Value : oc.Mem.Cur;
            if (oc.Power.Ok) { c.Pow = tela ? slPow.Value : oc.Power.Cur; if (oc.Power.Unit.Length > 0) c.PowUnit = oc.Power.Unit; }
            if (oc.Temp.Ok) c.Temp = tela ? slTemp.Value : oc.Temp.Cur;
            Func<OcCap, int?, bool> dif = delegate(OcCap k, int? v) { return v.HasValue && v.Value != k.Def; };
            mudou = dif(oc.Core, c.Core) || dif(oc.Mem, c.Mem) || (oc.Power.Def != 0 || oc.Power.Unit == "%") && dif(oc.Power, c.Pow) || oc.Temp.Def > 0 && dif(oc.Temp, c.Temp);
            return c;
        }
        // pedido vindo de um atalho de OC com o programa aberto
        void OcFromShortcut()
        {
            OcShortcut.Profile p = OcShortcut.TakeRequest();
            if (p == null) return;
            bool bad, feito; List<Gpu> us = new List<Gpu>();
            string r = OcShortcut.ApplyAll(SensorHub.Gpus, p, out bad, out feito, us);
            if (cur != null && us.Contains(cur)) { try { LoadOc(); } catch (Exception) { } }
            lblOcMsg.ForeColor = bad ? Xp.Bad : Xp.Good; lblOcMsg.Text = "Shortcut \"" + p.Name + "\": " + r;
            try { if (tray != null && tray.Visible) tray.ShowBalloonTip(4000, (!feito ? "OC NOT applied: " : bad ? "OC applied with warnings: " : "OC applied: ") + p.Name, r.Length > 240 ? r.Substring(0, 240) : r, bad ? ToolTipIcon.Warning : ToolTipIcon.Info); } catch (Exception) { }
        }

        void ResetOc()
        {
            GpuOc oc = cur == null ? null : cur.Oc;
            if (oc == null) return;
            string r = oc.ResetAll();
            LoadOc();
            lblOcMsg.ForeColor = GpuOc.IsOk(r) ? Xp.Good : Xp.Bad;
            lblOcMsg.Text = GpuOc.IsOk(r) ? "Original values restored." : "Reset: " + r;
        }

        // le do driver o que a GPU atual permite e prepara a pagina de OC
        void LoadOc()
        {
            if (voltPanel != null && voltPanel.Visible) try { voltPanel.Bind(cur); } catch (Exception) { }
            GpuOc oc = cur == null ? null : cur.Oc;
            bool any = oc != null;
            foreach (Control c in ocLock) c.Enabled = any && oc.CanLock && cur.Nv;
            btnOcApply.Enabled = btnOcReset.Enabled = any; if (btnOcLink != null) btnOcLink.Enabled = any;
            if (any)
            {
                oc.Refresh();
                grpOc.Title = "Overclock / limits - " + oc.Backend;
                OcSetup(slCore, txCore, rgCore, lblUCore, oc.Core, "Core clock offset, in MHz above default");
                OcSetup(slMem, txMem, rgMem, lblUMem, oc.Mem, "Memory clock offset, in MHz");
                OcSetup(slPow, txPow, rgPow, lblUPow, oc.Power, "Power limit (TDP)");
                OcSetup(slTemp, txTemp, rgTemp, lblUTemp, oc.Temp, "Temperature limit");
                List<string> info = new List<string>();
                if (!oc.Core.Ok) info.Add("Core: " + oc.Core.Why);
                else if (oc.Core.Why.Length > 0) info.Add("Core: " + oc.Core.Why);
                if (!oc.Mem.Ok) info.Add("Memory: " + oc.Mem.Why);
                else if (oc.Mem.Why.Length > 0) info.Add("Memory: " + oc.Mem.Why);
                if (!oc.Power.Ok) info.Add("TDP: " + oc.Power.Why);
                if (!oc.Temp.Ok) info.Add("Temperature: " + oc.Temp.Why);
                if (oc.Note.Length > 0 && (!oc.Core.Ok || !oc.Mem.Ok)) info.Add(oc.Note);
                lblOcInfo.Text = info.Count == 0 ? "This card exposes all the settings above. " + oc.Note : string.Join("\n", info.ToArray());
                lblOcMsg.Text = "";
            }
            else
            {
                grpOc.Title = "Overclock / limits";
                XpSlider[] ss = { slCore, slMem, slPow, slTemp }; XpText[] tt = { txCore, txMem, txPow, txTemp }; Label[] rr = { rgCore, rgMem, rgPow, rgTemp };
                for (int i = 0; i < 4; i++) { ss[i].Enabled = tt[i].Enabled = false; ss[i].Minimum = 0; ss[i].Maximum = 1; ss[i].Value = 0; tt[i].Text = "-"; rr[i].Text = "(unavailable)"; }
                string why = cur == null ? "" : cur.OcWhy;
                lblOcInfo.Text = "Overclock unavailable for this GPU. " + why;
                lblOcMsg.ForeColor = Xp.Bad;
                lblOcMsg.Text = "No overclock backend for this GPU. " + why;
            }
        }

        // ---------------- pagina de especificacoes ----------------
        Panel BuildSpecPage()
        {
            Panel p = new Panel(); p.Dock = DockStyle.Fill;
            XpGroup g = new XpGroup(); g.Title = "Selected GPU specifications"; g.Dock = DockStyle.Fill; g.Padding = new Padding(10, 22, 10, 40);
            lvSpec.Dock = DockStyle.Fill; lvSpec.View = View.Details; lvSpec.FullRowSelect = true; lvSpec.GridLines = true;
            lvSpec.BackColor = Xp.EditBg; lvSpec.Font = Xp.Ui;
            lvSpec.Columns.Add("Property", 250); lvSpec.Columns.Add("Value", 380);
            g.Controls.Add(lvSpec);
            hdrGpu.Dock = DockStyle.Top; g.Controls.Add(hdrGpu);
            XpButton copy = new XpButton(); copy.Text = "Copy all"; copy.SetBounds(10, 0, 110, 24);
            copy.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            g.Controls.Add(copy);
            // v1.53: botao ao lado do "Copiar tudo" abre o painel do fabricante (antes era a copia da VBIOS, removida)
            XpButton panelBtn = new XpButton(); panelBtn.Text = "GPU panel"; panelBtn.SetBounds(126, 0, 140, 24);
            panelBtn.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            g.Controls.Add(panelBtn);
            // v1.64: o consumo (package) da GPU fica na lista, na secao "--- Ao vivo ---" (igual a CPU), e nao mais num rotulo aqui embaixo
            lvSpec.ShowItemToolTips = true;
            g.Resize += delegate { int y = g.Height - 32; copy.Top = y; panelBtn.Top = y; };
            tip.SetToolTip(panelBtn, "GPU panel\nOpens the maker's panel for the selected card: NVIDIA Control Panel (or NVIDIA App), AMD Software: Adrenalin Edition or Intel Graphics Software / Arc Control.");
            panelBtn.Click += delegate
            {
                panelBtn.Enabled = false;
                GpuPanel.Open(this, cur, delegate { panelBtn.Enabled = true; });
            };
            hdrGpu.Look.Click += delegate { if (cur == null) { MessageBox.Show(this, "No GPU selected.", "BunoTunner"); return; } Tpu.Open(cur.Name, true, this); };
            copy.Click += delegate
            {
                StringBuilder sb = new StringBuilder();
                foreach (ListViewItem it in lvSpec.Items) sb.AppendLine(it.Text + ": " + it.SubItems[1].Text);
                try { Clipboard.SetText(sb.ToString()); } catch (Exception) { }
            };
            p.Controls.Add(g);
            return p;
        }

        // ---------------- helpers de lista / combos ----------------
        static void AddSpec(ListView lv, string[] r)
        {
            lv.Items.Add(SpecItem(r));
        }
        // v1.64: o item pronto (cor conforme o valor), para poder inserir antes da secao "Ao vivo"
        static ListViewItem SpecItem(string[] r)
        {
            ListViewItem it = new ListViewItem(r);
            string v = r.Length > 1 ? r[1] : "";
            if (r[0].StartsWith("---")) it.ForeColor = Xp.GroupText;
            else if (Platform.Is(v, Platform.On)) it.ForeColor = Xp.Good;
            else if (Platform.Is(v, Platform.Off)) it.ForeColor = Xp.Bad;
            else if (Platform.Is(v, Platform.NA)) it.ForeColor = Xp.Dim;
            return it;
        }

        ComboBox Combo(Control parent, int x, int y, int w, params string[] items)
        {
            ComboBox c = new ComboBox(); c.DropDownStyle = ComboBoxStyle.DropDownList; c.Font = Xp.Ui; c.SetBounds(x, y, w, 22);
            foreach (string s in items) c.Items.Add(s);
            if (items.Length > 0) c.SelectedIndex = 0;
            parent.Controls.Add(c);
            return c;
        }

        void StartGpuExtras()
        {
            Gpu g = cur;
            if (g == null) return;
            int gen = gpuGen;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                List<string[]> rows = GpuWmi.Collect(g.Name);
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (gen != gpuGen) return;
                        // v1.64: entram antes da secao "Ao vivo", que fica sempre no fim
                        int at = gpuLiveSep != null ? lvSpec.Items.IndexOf(gpuLiveSep) : -1;
                        foreach (string[] r in rows) { if (at >= 0) lvSpec.Items.Insert(at++, SpecItem(r)); else AddSpec(lvSpec, r); }
                    }));
                }
                catch (Exception) { }
            });
        }

        // ---------------- pagina de benchmark / estresse ----------------
        XpIconButton[] bBtn = new XpIconButton[5];
        ComboBox[] cbDurK = new ComboBox[5]; ComboBox cbBFur, cbBApi; static readonly int[] FurSteps = { 50000, 100000, 250000, 500000, 1000000, -1 };
        ComboBox cbBThrF;
        XpButton btnBSeq; double bCpuTime;
        // v1.66: ponto final nos testes de GPU, FPU e RAM (duracao / passadas) + janela "Resultado do teste" + erros WHEA
        static readonly int[] DurSecs = { 300, 600, 900, 1800, 3600, 0 };   // 5, 10, 15, 30 min, 1 hora, sem fim
        Label lblRamEst, lblBWatch; string bWho = ""; int bWatch, bPassN; double bTempRam; DateTime bPassT; bool bSemFim, bTempHit, bMarkChecked; int bFirstErr = -1, bRamTarget; double bRamPassSec; DateTime bBeat; string bNote = "";

        // v1.73 (layout 2, escolhido pelo usuario): um cartao por teste, todos do mesmo tamanho, ocupando a pagina inteira. As opcoes ficam
        // sempre em 3 colunas iguais e na mesma ordem: com o que roda (Threads/API/Drive), tamanho (Filaments/Size) e quanto dura
        // (Duration/Passes). A descricao curta fica a direita; a completa, na dica do icone e da descricao. O icone e o do tema em uso
        static readonly int[] BenchPos = { 1, 0, 4, 2, 3 };   // posicao de cada teste (indice: 0 GPU, 1 CPU, 2 FPU, 3 RAM, 4 SSD) -> CPU, GPU, RAM, SSD, FPU
        static readonly int[] BenchCol = { 100, 216, 332 }; const int BenchColW = 106;
        int BenchPitch { get { return sbPitch < 50 ? 105 : 121; } }   // telas baixas: a janela e menor (706 px), os cartoes tambem
        int BenchY { get { return sbPitch < 50 ? 26 : 34; } }         // linha dos rotulos; as caixas ficam 16 px abaixo
        XpGroup BenchBlock(int k, string title, string desc, string icon, string tipText)
        {
            int y = BenchY, h = BenchPitch - 6;
            XpGroup g = new XpGroup(); g.Title = title; g.SetBounds(0, BenchPos[k] * BenchPitch, 676, h); g.TabIndex = BenchPos[k];
            XpIconButton b = new XpIconButton(icon, 64); b.Location = new Point(16, y - 4); b.Badge = 1;
            int kk = k;
            b.Click += delegate { ToggleBench(kk); };
            tip.SetToolTip(b, tipText);
            g.Controls.Add(b); bBtn[k] = b;
            SepV ln = new SepV(); ln.SetBounds(452, 24, 1, h - 37); g.Controls.Add(ln);
            Label d = UI.Lbl(g, desc, 466, y, Xp.Ui, Xp.Dim);
            d.AutoSize = false; d.SetBounds(466, k == 0 ? Math.Max(22, y - 8) : y, 204, k == 0 ? BenchPitch - 77 : 44);   // GPU: em cima do nome da placa
            tip.SetToolTip(d, tipText);
            cbDurK[k] = Combo(g, BenchCol[2], y + 16, BenchColW, "30 s", "1 min", "5 min", "10 min", "Until stopped"); cbDurK[k].SelectedIndex = 1; cbDurK[k].Visible = false;   // CPU e SSD terminam sozinhos: sem duracao na tela
            return g;
        }
        // rotulo + caixa de opcoes em uma das 3 colunas do cartao
        ComboBox BenchOpt(XpGroup g, int col, string cap, params string[] items)
        {
            UI.Lbl(g, cap, BenchCol[col], BenchY);
            return Combo(g, BenchCol[col], BenchY + 16, BenchColW, items);
        }
        // o teste nao tem escolha nessa coluna: mostra o que ele usa, no mesmo lugar
        void BenchInfo(XpGroup g, int col, string cap, string val)
        {
            UI.Lbl(g, cap, BenchCol[col], BenchY); UI.Lbl(g, val, BenchCol[col], BenchY + 20, Xp.Ui, Xp.Dim);
        }

        // "Taxa atual" em fonte grande: se o numero + unidade (ex.: "334,8 GFLOPS") nao cabe, usa uma fonte menor em vez de cortar a unidade
        Font rateSmall;
        void SetRate(string t)
        {
            Font f = Xp.Big;
            if (TextRenderer.MeasureText(t, Xp.Big).Width > lblBRate.Width)
            {
                if (rateSmall == null || rateSmall.FontFamily.Name != Xp.Big.FontFamily.Name) rateSmall = new Font(Xp.Big.FontFamily, Xp.Big.Size * 0.72f, Xp.Big.Style);
                f = rateSmall;
            }
            if (lblBRate.Font != f) lblBRate.Font = f;
            if (lblBRate.Text != t) lblBRate.Text = t;
        }

        Panel BuildBenchPage()
        {
            Panel p = new Panel(); p.Dock = DockStyle.Fill;

            XpGroup gC = BenchBlock(1, "CPU  -  3D ray tracing (Cinebench style)", "Renders a scene on all cores, block by block. Points = Mrays/s x 100.", "cpuimg", "Start / stop the CPU stress.\nRenders a 3D scene on all cores, block by block, and checks the calculations.\nPoints = Mrays/s x 100. It ends by itself when the picture is ready.");
            cbBThr = BenchOpt(gC, 0, "Threads:", "All", "Half", "1");
            BenchInfo(gC, 2, "Duration:", "1 full render");
            p.Controls.Add(gC);

            XpGroup gG = BenchBlock(0, "GPU  -  3D render (FurMark style)", "Window with a filament ball; shows the FPS. Close the window to stop.", "gpu", "Start / stop the GPU stress.\nOpenGL, Vulkan or DirectX 12 window with a filament ball; shows the FPS.\nClose the window to stop.");
            cbBApi = BenchOpt(gG, 0, "API:", "OpenGL", "Vulkan", "DirectX 12"); { int ai; if (!int.TryParse(Settings.Get("benchApi", "0"), out ai) || ai < 0 || ai > 2) ai = 0; cbBApi.SelectedIndex = ai; }
            tip.SetToolTip(cbBApi, "Graphics API of the render. Vulkan and DirectX 12 run in a separate process (if the driver fails, BunoTunner stays open) and open on the selected card. The scene is the same in all three, but compare the FPS only within the same API and the same number of filaments.");
            cbBFur = BenchOpt(gG, 1, "Filaments:", "50 thousand", "100 thousand", "250 thousand", "500 thousand", "1 million", "EXTREME"); cbBFur.SelectedIndex = 2;
            tip.SetToolTip(cbBFur, "Number of filaments in the render. More filaments = heavier test (lower FPS). EXTREME: fills the VRAM with hundreds of millions of filaments and uses a very heavy shader; goes past the card's TDP and leaves the FPS very low (on purpose).");
            UI.Lbl(gG, "Card:", 466, BenchPitch - 49);
            lblBGpu = UI.Lbl(gG, cur != null ? cur.Name : "-", 466, BenchPitch - 35, Xp.UiBold, Xp.GroupText);
            lblBGpu.AutoSize = false; lblBGpu.SetBounds(466, BenchPitch - 35, 202, 27);   // nome comprido: 2 linhas
            tip.SetToolTip(lblBGpu, "The card is the one chosen at the top. If OpenGL opens on another one, the test switches to OpenCL on the chosen card.");
            p.Controls.Add(gG);

            XpGroup gR = BenchBlock(3, "RAM  -  write and read with verification", "Fills the free memory and runs 9 tests; any difference counts as an error.", "ram", "Start / stop the RAM stress.\nUses as much free memory as possible and runs a battery of 9 tests: address XOR pattern, walking bits,\npseudo-random, moving inversions, AB-BA mirror, block move, modulo 20 and retention.\nAny difference counts as an error.");
            BenchInfo(gR, 0, "Memory:", "All free memory");
            cbBRam = Combo(gR, BenchCol[0], BenchY + 16, 70, "25%", "50%", "70%"); cbBRam.SelectedIndex = 1; cbBRam.Visible = false;   // fixo: o teste usa o maximo possivel
            p.Controls.Add(gR);

            XpGroup gS = BenchBlock(4, "SSD  -  CrystalDiskMark style", "4 read and write tests. The temporary file is deleted at the end.", "health", "Start / stop the SSD stress.\nSEQ1M Q8T1, SEQ1M Q1T1, RND4K Q32T1 and RND4K Q1T1 (read and write, 3 to 5 s each).\nThe temporary file is deleted at the end.");
            cbBDrive = BenchOpt(gS, 0, "Drive:");
            FillBenchDrives();
            cbBSize = BenchOpt(gS, 1, "Size:", "512 MB", "1 GB", "2 GB", "4 GB", "8 GB"); cbBSize.SelectedIndex = 1;
            cbBPass = BenchOpt(gS, 2, "Passes:", "1", "2", "3", "5", "9"); { int pi; if (!int.TryParse(Settings.Get("benchPass", "2"), out pi) || pi < 0 || pi > 4) pi = 2; cbBPass.SelectedIndex = pi; }
            tip.SetToolTip(cbBPass, "How many times the set of 4 tests repeats. Each test's result is the best value among the passes (like CrystalDiskMark).");
            p.Controls.Add(gS);

            XpGroup gF = BenchBlock(2, "FPU  -  floating-point wave field", "Sine/cosine calculation on all cores; shows estimated GFLOPS.", "fpuimg", "Start / stop the FPU stress.\nWave calculation with sine/cosine on all cores; shows estimated GFLOPS.");
            cbBThrF = BenchOpt(gF, 0, "Threads:", "All", "Half", "1");
            cbBThr.SelectedIndexChanged += delegate { if (cbBThrF.SelectedIndex != cbBThr.SelectedIndex) cbBThrF.SelectedIndex = cbBThr.SelectedIndex; };
            cbBThrF.SelectedIndexChanged += delegate { if (cbBThr.SelectedIndex != cbBThrF.SelectedIndex) cbBThr.SelectedIndex = cbBThrF.SelectedIndex; };
            p.Controls.Add(gF);

            // v1.66: ponto final dos testes (a 3a coluna)
            DurCol(gG, 0, "bench.dur.gpu", "How long the GPU test runs. At the end the \"Test result\" opens. \"Endless\": runs until you click the icon.");
            DurCol(gF, 2, "bench.dur.fpu", "How long the FPU test runs. At the end the \"Test result\" opens. \"Endless\": runs until you click the icon.");
            UI.Lbl(gR, "Passes:", BenchCol[2], BenchY);
            ComboBox cr = cbDurK[3]; cr.Items.Clear(); cr.Items.AddRange(new object[] { "1", "2", "3", "4", "Endless" }); cr.Visible = true;
            { int ri; if (!int.TryParse(Settings.Get("bench.pass.ram", "1"), out ri) || ri < 0 || ri > 4) ri = 1; cr.SelectedIndex = ri; }
            cr.SelectedIndexChanged += delegate { Settings.Set("bench.pass.ram", cr.SelectedIndex.ToString()); };
            tip.SetToolTip(cr, "How many times the whole battery of 9 tests runs (1 pass = the 9 tests over all the tested memory). At the end the \"Test result\" opens.");
            lblRamEst = UI.Lbl(gR, "", BenchCol[2], BenchY + 41, new Font(Xp.Ui.FontFamily, 7.25f), Xp.Dim);
            UpdRamEst();

            // cartao de controle: so a seguranca. v1.68 (F3, pedido do usuario): a barra, a taxa, media/pico/temperatura/erros/tempo e a
            // linha de status sairam da tela (o "Resultado do teste" mostra tudo no fim e a janela do render mostra os numeros); por tras
            // tudo continua sendo calculado (controles fora da tela, no grupo g3)
            XpGroup gK = new XpGroup(); gK.Title = "Controls and safety"; gK.SetBounds(0, 5 * BenchPitch + 4, 676, 53); gK.TabIndex = 5;
            chkBSafe = UI.Opt(gK, "Stop if above", 16, 24, 104, false); chkBSafe.Checked = true;
            txBTemp = UI.Txt(gK, 126, 24, 40, "95");
            txBTemp.Box.Leave += delegate { txBTemp.Text = BenchLimit().ToString(); };
            UI.Lbl(gK, "\u00B0C", 171, 26);
            lblBWatch = UI.Lbl(gK, "", 200, 26, null, Xp.Dim);   // v1.75: quantos sensores o limite vigia em cada teste neste PC
            tip.SetToolTip(chkBSafe, "Stops the test when any temperature of the part being tested reaches this value.\nCPU and FPU: all processor sensors. RAM: the sticks that have a sensor, plus the processor.\nSSD: the drive being tested. GPU: the selected card.");
            pbBench = new XpProgress(); pbBench.SetBounds(300, 29, 364, 18);
            btnBSeq = UI.Btn(gK, "Run sequence (CPU, FPU, RAM, GPU)", 12, 170, 316, delegate { ToggleSeq(); });
            btnBSeq.Height = 28; btnBSeq.Visible = false;   // botao removido da tela (a logica da sequencia continua no codigo)
            tip.SetToolTip(btnBSeq, "Runs CPU, FPU, RAM and GPU one after another, each with its block's duration (the SSD is left out to avoid wear).");
            p.Controls.Add(gK);
            BenchRestore();

            XpGroup g3 = new XpGroup(); g3.Title = "Live result"; g3.SetBounds(0, 380, 676, 204);
            g3.Controls.Add(pbBench);
            UI.Lbl(g3, "Current rate", 14, 22, Xp.UiBold);
            lblBRate = UI.Lbl(g3, "-", 14, 36, Xp.Big, Xp.GroupText);
            string[] caps = { "Average:", "Peak:", "Temperature:", "Errors:", "Time:" };
            Label[] vals = new Label[5], capL = new Label[5];
            for (int i = 0; i < 5; i++)
            {
                capL[i] = UI.Lbl(g3, caps[i], 14, 68 + i * 15, Xp.UiBold);
                vals[i] = UI.Lbl(g3, "-", 100, 68 + i * 15);
            }
            lblBAvg = vals[0]; lblBPeak = vals[1]; lblBTemp = vals[2]; lblBErr = vals[3]; lblBTime = vals[4];
            lblBMsg = UI.Lbl(g3, "Click a test icon to start.", 14, 146, Xp.Ui, Xp.Dim);
            lblBMsg.AutoSize = false; lblBMsg.SetBounds(14, 146, 232, 54);
            grBench.SetBounds(252, 22, 412, 100); grBench.Window = 120;
            g3.Controls.Add(grBench);
            lvBench.SetBounds(252, 126, 412, 50); lvBench.View = View.Details; lvBench.FullRowSelect = true; lvBench.GridLines = true;
            lvBench.BackColor = Xp.EditBg; lvBench.Font = Xp.Ui;
            lvBench.Columns.Add("Test", 38); lvBench.Columns.Add("Dur.", 38); lvBench.Columns.Add("Average", 82); lvBench.Columns.Add("Peak", 82);
            lvBench.Columns.Add("Errors", 36); lvBench.Columns.Add("Max T", 40); lvBench.Columns.Add("Stab.", 46); lvBench.Columns.Add("vs prev.", 50);
            g3.Controls.Add(lvBench);
            XpButton bCopy = UI.Btn(g3, "Copy", 252, 178, 72, delegate { BenchCopy(); });
            XpButton bCsv = UI.Btn(g3, "Save CSV", 330, 178, 84, delegate { BenchCsv(); });
            XpButton bClr = UI.Btn(g3, "Clear", 420, 178, 64, delegate { lvBench.Items.Clear(); });
            bCopy.Height = bCsv.Height = bClr.Height = 22;
            // "Resultado ao vivo" fica fora da tela (os controles continuam existindo e sendo atualizados). v1.68 (F3): a taxa, as
            // estatisticas e a linha de status tambem sairam do cartao de controle; o que o usuario precisa saber vira janela (MessageBox)
            lblBRate.AutoSize = false; lblBRate.SetBounds(14, 36, 232, 30);

            tmBench.Interval = 1000;
            tmBench.Tick += delegate { BenchPulso(); };
            return p;
        }

        // v1.68 (F3): o que ia so na linha de status do cartao (que saiu da tela) e o usuario precisa saber vira janela
        void BenchAviso(string m, bool aviso)
        {
            lblBMsg.Text = m;
            MessageBox.Show(this, m, "BunoTunner - Benchmark", MessageBoxButtons.OK, aviso ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        }
        // durante o teste (timer do Benchmark): a janela abre depois de sair do Tick, com a troca para OpenCL ja feita
        void BenchAvisoDepois(string m)
        {
            try { BeginInvoke(new Action(delegate { MessageBox.Show(rf != null && !rf.IsDisposed ? (IWin32Window)rf : this, m, "BunoTunner - Benchmark", MessageBoxButtons.OK, MessageBoxIcon.Information); })); } catch (Exception) { }
        }

        void ToggleSeq()
        {
            if (bRunning) { StopBench("Interrupted by the user."); return; }
            bQueue = new Queue<int>(new int[] { 1, 2, 3, 0 }); bSeqRun = true;
            ToggleBench(-1);
        }

        bool bGlChecked; DateTime bGpuT0; Label lblBGpu;
        double bSq; Queue<int> bQueue = new Queue<int>(); bool bSeqRun;
        void BenchRestore()
        {
            try
            {
                int fv;
                if (int.TryParse(Settings.Get("benchFur", "2"), out fv) && fv >= 0 && fv < cbBFur.Items.Count) cbBFur.SelectedIndex = fv;
                string st = Settings.Get("bench", "");
                string[] a = st.Split(',');
                if (a.Length < 7) return;
                int v;
                if (int.TryParse(a[1], out v) && v >= 0 && v < 5) { cbDurK[1].SelectedIndex = v; cbDurK[4].SelectedIndex = v; }   // v1.66: GPU/FPU/RAM tem chave propria
                if (int.TryParse(a[2], out v) && v >= 0 && v < cbBThr.Items.Count) cbBThr.SelectedIndex = v;
                if (int.TryParse(a[3], out v) && v >= 0 && v < cbBRam.Items.Count) cbBRam.SelectedIndex = v;
                if (int.TryParse(a[4], out v) && v >= 0 && v < cbBSize.Items.Count) cbBSize.SelectedIndex = v;
                chkBSafe.Checked = a[5] == "1";
                if (a[6].Length > 0 && a[6].Length < 4) txBTemp.Box.Text = a[6];
            }
            catch (Exception) { }
        }
        void BenchSave(int kind)
        {
            try
            {
                Settings.Set("bench", string.Join(",", new string[] { kind.ToString(), cbDurK[kind].SelectedIndex.ToString(), cbBThr.SelectedIndex.ToString(), cbBRam.SelectedIndex.ToString(), cbBSize.SelectedIndex.ToString(), chkBSafe.Checked ? "1" : "0", txBTemp.Box.Text }));
            }
            catch (Exception) { }
        }
        string BenchText(string sep)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(string.Join(sep, new string[] { "Test", "Duration", "Average", "Peak", "Errors", "Max temp", "Stability", "Variation" }));
            for (int i = lvBench.Items.Count - 1; i >= 0; i--)
            {
                List<string> c = new List<string>();
                foreach (ListViewItem.ListViewSubItem x in lvBench.Items[i].SubItems) c.Add(x.Text);
                sb.AppendLine(string.Join(sep, c.ToArray()));
            }
            return sb.ToString();
        }
        void BenchCopy()
        {
            if (lvBench.Items.Count == 0) { lblBMsg.Text = "No result to copy yet."; return; }
            try { Clipboard.SetText(BenchText("\t")); lblBMsg.Text = "Results copied."; } catch (Exception) { }
        }
        void BenchCsv()
        {
            if (lvBench.Items.Count == 0) { lblBMsg.Text = "No result to save yet."; return; }
            using (SaveFileDialog sd = new SaveFileDialog())
            {
                sd.Filter = "CSV|*.csv"; sd.FileName = "benchmark_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".csv";
                if (sd.ShowDialog(this) != DialogResult.OK) return;
                try { File.WriteAllText(sd.FileName, BenchText(";"), new UTF8Encoding(true)); lblBMsg.Text = "Saved to " + sd.FileName; }
                catch (Exception ex) { lblBMsg.Text = "Failed to save: " + ex.Message; BenchAviso(lblBMsg.Text, true); }
            }
        }

        void BenchLock(bool run)
        {
            for (int i = 0; i < 5; i++) { bBtn[i].Enabled = !run || i == bKind; cbDurK[i].Enabled = !run; }
            cbBThrF.Enabled = !run; cbBThr.Enabled = !run; cbBFur.Enabled = !run; cbBApi.Enabled = !run; cbBRam.Enabled = !run; cbBDrive.Enabled = !run; cbBSize.Enabled = !run; cbBPass.Enabled = !run;
        }

        // v1.71: limite de temperatura em uso: enquanto o numero esta sendo digitado ("9" a caminho de "90") vale o ultimo valido
        int bLimit = 95;
        int BenchLimit() { int v = UI.Int(txBTemp, 0); if (v >= 40 && v <= 115) bLimit = v; return bLimit; }
        // discos fisicos do drive em teste, para ler a temperatura DELE (antes era a do primeiro disco do PC)
        List<int> bDisks = new List<int>();
        // configuracao do teste em andamento: a "Variation" so compara com uma corrida igual
        class BTag { public double Avg; public string Cfg; }
        string BenchCfg()
        {
            string c = bKind + "|" + bU + "|";
            if (bKind == 0) return c + (bExt ? cbBApi.SelectedIndex + "|" + cbBFur.SelectedIndex : "OpenCL") + "|" + Bench.GpuName;
            if (bKind == 4) return c + (cbBDrive.SelectedItem as string) + "|" + cbBSize.SelectedIndex;
            return bKind == 3 ? c : c + cbBThr.SelectedIndex;
        }
        void ToggleBench(int pick)
        {
            if (bRunning) { StopBench("Interrupted by the user."); return; }
            if (pick < 0)
            {
                if (!bSeqRun || bQueue.Count == 0) { bSeqRun = false; return; }
                pick = bQueue.Dequeue();
            }
            else bSeqRun = false;
            if (Bench.Alive) { BenchAviso("Ending the previous test... try again in a moment.", false); return; }
            if (rf != null && !rf.IsDisposed) rf.Close();   // v1.73: a imagem pronta do teste de CPU anterior ainda pode estar aberta
            int kind = pick;
            bCpuTime = 0;
            // v1.66: GPU e FPU rodam o tempo escolhido (ou sem fim); RAM, o numero de passadas; CPU e SSD terminam sozinhos
            bDurSec = (kind == 0 || kind == 2) ? DurSecs[Math.Max(0, Math.Min(DurSecs.Length - 1, cbDurK[kind].SelectedIndex))] : 0;
            bRamTarget = kind == 3 && cbDurK[3].SelectedIndex >= 0 && cbDurK[3].SelectedIndex < 4 ? cbDurK[3].SelectedIndex + 1 : 0;
            bSemFim = ((kind == 0 || kind == 2) && bDurSec == 0) || (kind == 3 && bRamTarget == 0);
            Bench.RamPassTarget = bRamTarget;
            Bench.FurCount = FurSteps[Math.Max(0, Math.Min(FurSteps.Length - 1, cbBFur.SelectedIndex))];
            Settings.Set("benchFur", cbBFur.SelectedIndex.ToString());
            Bench.GpuApi = Math.Max(0, cbBApi.SelectedIndex); Settings.Set("benchApi", Bench.GpuApi.ToString());
            int cores = Bench.LogicalAll; Bench.ResetPin();
            int thr = cbBThr.SelectedIndex == 0 ? cores : (cbBThr.SelectedIndex == 1 ? Math.Max(1, cores / 2) : 1);   // CPU e FPU compartilham
            int ramPct = new int[] { 25, 50, 70 }[cbBRam.SelectedIndex];
            int mb = new int[] { 512, 1024, 2048, 4096, 8192 }[cbBSize.SelectedIndex];
            Bench.SsdPasses = new int[] { 1, 2, 3, 5, 9 }[cbBPass.SelectedIndex]; Settings.Set("benchPass", cbBPass.SelectedIndex.ToString());
            string drive = cbBDrive.SelectedItem as string;
            if (kind == 4)
            {
                if (drive == null) { BenchAviso("No drive available for the SSD test.", true); return; }
            }
            bDisks = kind == 4 && drive.Length > 0 ? StoragePage.VolumeDisks(drive.Substring(0, 1)) : new List<int>();
            BenchSave(kind); bGlChecked = false; bGpuT0 = DateTime.UtcNow;
            string gname = cur != null ? cur.Name : null; Bench.GpuName = gname ?? "";
            bExt = kind <= 2; bU = BUnit[kind]; bSc = BScale[kind];
            if (kind == 0) { bU = "FPS"; bSc = 1.0; }
            bFallback = delegate { Bench.Start(kind, thr, ramPct, drive, mb, gname); };
            if (bExt)
            {
                Bench.Stop = false; Th.Interlocked.Exchange(ref Bench.Counter, 0); Th.Interlocked.Exchange(ref Bench.Errors, 0); Bench.Extra = ""; Bench.Fail = null; Bench.Note = null; Bench.DriverLost = false;
            }
            else Bench.Start(kind, thr, ramPct, drive, mb, gname);
            bKind = kind; bRunning = true; bStart = DateTime.UtcNow; bLastT = bStart; bLast = 0;
            bSum = 0; bSq = 0; bPeak = 0; bTempMax = 0; bN = 0; bRateNow = null; bTempNow = null;
            bWho = ""; bWatch = 0; bTempRam = 0; bPassN = SensorHub.Passes; bPassT = DateTime.UtcNow; SensorHub.Teste(true, BenchTemps.Fisicos(bDisks, SensorHub.PcSensors));
            bFirstErr = -1; bTempHit = false; bRamPassSec = 0; bNote = ""; bMsgSet = null; bBeat = DateTime.UtcNow;
            // v1.66 (N1): erros de hardware do Windows so durante o teste + marcador para o aviso de "o PC reiniciou durante o teste"
            try { Whea.Start(); } catch (Exception) { }
            try { BenchMarker.Set(BName[kind]); } catch (Exception) { }
            if (kind == 3) { int[] tp = Bench.RamThreadPasses; bRamEstSec = Bench.RamTotal > 0 ? RamPassSec(Bench.RamTotal, tp != null ? Math.Max(1, tp.Length) : 1) : 0; }

            bsnRate = new Sn(); bsnRate.Group = "Benchmark"; bsnRate.Name = "Rate (" + bU + ")"; bsnRate.Type = "Data"; bsnRate.Get = delegate { return bRateNow; };
            bsnTemp = new Sn(); bsnTemp.Group = "Benchmark"; bsnTemp.Name = "Temperature"; bsnTemp.Type = "Temperature"; bsnTemp.Get = delegate { return bTempNow; };
            grBench.Items.Clear();
            Series s1 = new Series(); s1.Sn = bsnRate; s1.Color = Color.FromArgb(0, 200, 0);
            Series s2 = new Series(); s2.Sn = bsnTemp; s2.Color = Color.FromArgb(255, 140, 0);
            grBench.Items.Add(s1); grBench.Items.Add(s2);

            BenchLock(true);
            try
            {
                if (rf != null && !rf.IsDisposed) rf.Close();
                rf = new RenderForm(kind, thr);
                rf.Cv.Unit = bU; rf.Cv.Total = bDurSec;
                rf.FormClosed += delegate { rf = null; if (bRunning) StopBench("Render window closed: test interrupted."); };
                rf.Show(this);
            }
            catch { rf = null; }
            bBtn[kind].Badge = 2; bBtn[kind].Invalidate(); btnBSeq.Text = "Stop all";
            pbBench.Marquee = bSemFim; pbBench.Value = 0;   // v1.66: com ponto final a barra anda pelo tempo/passadas
            lblBMsg.Text = "Running...";
            tmBench.Start(); BenchVigia(true);
        }

        // v1.75: a mais quente de TODOS os sensores da parte testada (antes: um sensor so do processador, e no teste de RAM os pentes nao entravam)
        float? BenchTemp(int kind, out string who)
        {
            who = "";
            if (kind == 0)
            {
                int? t = cur == null ? null : cur.Temp();
                bWatch = t.HasValue ? 1 : 0; if (t.HasValue) who = "GPU Core";
                return t.HasValue ? (float?)t.Value : null;
            }
            // leitura parada ha mais de 20 s = numero velho: melhor "sem leitura" do que um valor que nao muda
            int ps = SensorHub.Passes; if (ps != bPassN) { bPassN = ps; bPassT = DateTime.UtcNow; }
            if ((DateTime.UtcNow - bPassT).TotalSeconds > 20) return null;
            List<Sn> pc = SensorHub.PcSensors, l;
            if (kind == 4)
            {
                // sem saber qual e o disco (RAM Disk): sem leitura, em vez da temperatura de outro
                List<int> fis = BenchTemps.Fisicos(bDisks, pc); SensorHub.Teste(true, fis); l = BenchTemps.Disco(pc, fis);
            }
            else
            {
                l = BenchTemps.Cpu(pc);
                if (kind == 3) { List<Sn> rm = BenchTemps.Ram(pc); Sn rq = BenchTemps.Quente(rm); if (rq != null) bTempRam = Math.Max(bTempRam, rq.Last.Value); l.AddRange(rm); }
            }
            Sn q = BenchTemps.Quente(l); if (q == null) return null;
            bWatch = Math.Max(bWatch, l.Count); who = BenchTemps.Nome(q); return q.Last;
        }
        // passou do limite: para o teste. Vale tambem enquanto a cena e montada (ja usa todos os nucleos)
        bool BenchLimite(float? t, string who)
        {
            if (t.HasValue && t.Value > bTempMax) { bWho = who; bTempMax = t.Value; }
            if (!chkBSafe.Checked || !t.HasValue || t.Value < BenchLimit()) return false;
            bTempHit = true; StopBench("Stopped for safety: " + who + " at " + t.Value.ToString("0") + " \u00B0C."); return true;
        }
        // "CPU and FPU: 10 sensors   RAM: via CPU (pentes sem sensor)   SSD: 1 sensor   GPU: 1 sensor"
        void UpdBenchWatch()
        {
            if (lblBWatch == null || bRunning) return;
            List<Sn> pc = SensorHub.PcSensors; string drv = cbBDrive.SelectedItem as string;
            if (drv != bWatchDrv) { bWatchDrv = drv; bWatchDisks = !string.IsNullOrEmpty(drv) ? StoragePage.VolumeDisks(drv.Substring(0, 1)) : new List<int>(); }
            Func<int, string> n = delegate(int c) { return c == 0 ? "no sensor" : c == 1 ? "1 sensor" : c + " sensors"; };
            int rm = BenchTemps.Ram(pc).Count, cp = BenchTemps.Cpu(pc).Count;
            string t = "CPU/FPU: " + n(cp) + "    RAM: " + (rm > 0 ? n(rm) + " + CPU" : cp > 0 ? "via CPU" : "no sensor") + "    SSD: " + n(BenchTemps.Disco(pc, BenchTemps.Fisicos(bWatchDisks, pc)).Count) + "    GPU: " + n(cur != null && cur.Temp().HasValue ? 1 : 0);
            if (lblBWatch.Text != t) lblBWatch.Text = t;
        }
        string bWatchDrv; List<int> bWatchDisks = new List<int>();

        // v1.75: a conferencia (tempo, temperatura, fim) nao depende so do timer da janela: com o PC no limite ele pode ficar sem a vez.
        // Um relogio de outra thread chama se passar de 1,8 s sem nenhuma
        Th.Timer bVigia; int bPulso, bPedido;   // bPulso = Environment.TickCount da ultima conferencia
        void BenchPulso() { bPulso = Environment.TickCount; try { BenchTick(); } catch (Exception) { } }
        void BenchVigia(bool on)
        {
            if (bVigia != null) { bVigia.Dispose(); bVigia = null; }
            if (!on) return;
            bPulso = Environment.TickCount; bPedido = 0;
            bVigia = new Th.Timer(delegate
            {
                if (!bRunning || unchecked(Environment.TickCount - bPulso) < 1800 || Th.Interlocked.CompareExchange(ref bPedido, 1, 0) != 0) return;
                try { BeginInvoke(new Action(delegate { try { if (bRunning) BenchPulso(); } finally { bPedido = 0; } })); } catch (Exception) { bPedido = 0; }
            }, null, 1000, 500);
        }
        void BenchTick()
        {
            if (!bRunning) return;
            if (bExt && bKind == 0 && !bGlChecked && rf != null && rf.Gl != null && rf.Gl.State == 1 && rf.Gl.Renderer.Length > 0)
            {
                bGlChecked = true;
                string want = cur != null ? cur.Name : null;
                if (want != null && cmb.Items.Count > 1 && !Bench.GpuNameMatch(rf.Gl.Renderer, want))
                {
                    // o Windows escolhe a placa do OpenGL; para respeitar a placa selecionada, usa o OpenCL nela
                    // v1.75: tambem no Vulkan e no DirectX 12, que usavam outra placa sem avisar quando a escolhida nao tem a API
                    string got = rf.Gl.Renderer;
                    rf.Gl.StopRender();
                    bExt = false; bU = BUnit[0]; bSc = BScale[0]; bLast = 0; bLastT = DateTime.UtcNow;
                    if (rf.Cv != null) rf.Cv.Unit = bU;
                    lblBMsg.Text = rf.Gl.ApiName + " opened on card '" + got + "', different from the selected one ('" + want + "'): using the OpenCL test on the selected card."; bNote = lblBMsg.Text;
                    bFallback();
                    BenchAvisoDepois(bNote);
                    return;
                }
            }
            if (bExt && bKind == 0 && rf != null && rf.Gl != null && rf.Gl.State == 2)
            {
                // v1.71: ja tinha desenhado e parou = o driver caiu (ou o render quebrou) NO MEIO do teste: o teste falhou. Antes trocava para o
                // OpenCL e podia terminar em "Done." com 0 erros. A troca continua so para quem nem consegue abrir
                if (Th.Interlocked.Read(ref Bench.Counter) > 0)
                {
                    string why = rf.Gl.ApiName + ": " + rf.Gl.Error; Bench.DriverLost = Bench.IsLost(rf.Gl.Error);
                    StopBench(BEndFail + (Bench.DriverLost ? "the graphics driver stopped responding during the test (" : "the render stopped during the test (") + why + ")");
                    return;
                }
                bExt = false; bU = BUnit[0]; bSc = BScale[0]; bLast = 0; bLastT = DateTime.UtcNow;
                if (rf.Cv != null) rf.Cv.Unit = bU;
                lblBMsg.Text = rf.Gl.ApiName + " unavailable (" + rf.Gl.Error + "): using the OpenCL test."; bNote = lblBMsg.Text;
                bFallback();
                BenchAvisoDepois(bNote);
                return;
            }
            DateTime now = DateTime.UtcNow;
            double dt = (now - bLastT).TotalSeconds;
            if (dt < 0.5) return;
            // v1.73: teste de CPU: enquanto monta a cena nao ha raios para contar, entao o tempo e a media so comecam com o render
            int cf = bKind == 1 && rf != null && rf.Cv != null ? rf.Cv.Fase : 1;
            string who; float? t;
            if (cf == 0) { if (Bench.Fail != null) { StopBench(BEndFail + Bench.Fail); return; } t = BenchTemp(bKind, out who); if (BenchLimite(t, who)) return; bStart = now; bLastT = now; bLast = Th.Interlocked.Read(ref Bench.Counter); return; }
            // v1.74: teste de GPU: montar os filamentos (e encher a VRAM no EXTREME) leva alguns segundos com 0 FPS: nao entram no tempo nem na media (limite de 60 s, se o driver travar ali)
            if (bExt && bKind == 0 && rf != null && rf.Gl != null && rf.Gl.State == 0 && (now - bGpuT0).TotalSeconds < 60) { t = BenchTemp(bKind, out who); if (BenchLimite(t, who)) return; bStart = now; bLastT = now; bLast = Th.Interlocked.Read(ref Bench.Counter); return; }
            double elapsed = (now - bStart).TotalSeconds;
            long c = Th.Interlocked.Read(ref Bench.Counter);
            double rate = (c - bLast) / dt * bSc; if (cf > 1) rate = bN > 0 ? bSum / bN : rate;   // tirando o granulado: mantem a media na tela
            bLast = c; bLastT = now;
            t = BenchTemp(bKind, out who);
            bRateNow = (float)rate; bTempNow = t;
            bsnRate.Poll(); bsnTemp.Poll();
            foreach (Series se in grBench.Items)
            {
                if (!se.Sn.Last.HasValue) continue;
                se.Add(se.Sn.Last.Value, now);
            }
            grBench.Invalidate();
            if (elapsed > 1.5 && cf == 1) { bSum += rate; bSq += rate * rate; bN++; if (rate > bPeak) bPeak = rate; }

            string u = bU;
            if (Bench.Note != null) { bNote = Bench.Note; Bench.Note = null; BenchAvisoDepois(bNote); }
            long errs = Th.Interlocked.Read(ref Bench.Errors);
            if (rf != null && !rf.IsDisposed)
            {
                rf.Text = "BunoTunner - " + BName[bKind] + ": " + rate.ToString("0.0") + " " + bU + " (Esc closes and stops)"; rf.Invalidate(new Rectangle(0, 0, rf.Width, 32));
                rf.Cv.Rate = rate; rf.Cv.Media = bN > 0 ? bSum / bN : rate; rf.Cv.Temp = t.HasValue ? t.Value : double.NaN; rf.Cv.Elapsed = elapsed; rf.Cv.Errors = errs; rf.Cv.Extra = Bench.Extra; rf.Cv.WErr = Whea.Ok ? Whea.Count : -1;
            }
            SetRate(rate.ToString("0.0") + " " + u);
            lblBAvg.Text = bN > 0 ? (bSum / bN).ToString("0.0") + " " + u : "-";
            lblBPeak.Text = bPeak.ToString("0.0") + " " + u;
            if (t.HasValue) { if (t.Value > bTempMax) bWho = who; bTempMax = Math.Max(bTempMax, t.Value); lblBTemp.Text = t.Value.ToString("0") + " \u00B0C  (max " + bTempMax.ToString("0") + ")"; }
            else lblBTemp.Text = "-";
            // v1.66: "Erros: 0 no calculo | 0 do Windows (WHEA)" (sem leitura do log do Windows = so o calculo)
            if (errs > 0 && bFirstErr < 0) bFirstErr = (int)elapsed;
            bool wok = Whea.Ok; int wn = wok ? Whea.Count : 0;
            // v1.71: o teste de GPU nao confere contas: so os erros do Windows
            string et = bKind == 0 ? (wok ? wn + " from Windows (WHEA)" : "-") : errs + " in the calculation" + (wok ? "  |  " + wn + " from Windows (WHEA)" : "");
            if (lblBErr.Tag as string != et) { lblBErr.Tag = et; lblBErr.Text = et; }
            lblBErr.ForeColor = errs > 0 || wn > 0 ? Xp.Bad : Xp.Text;
            int es = (int)elapsed;
            if (bKind == 3 && bRamPassSec <= 0 && Bench.RamCycle >= 1)
            {
                // 1a passada completa: o "≈ N min cada" passa a usar o tempo real (e fica guardado para a proxima estimativa)
                bRamPassSec = elapsed; SaveRamRate(bRamPassSec);
                lblRamEst.Text = "≈ " + Math.Max(1, (int)Math.Round(bRamPassSec / 60)) + " min each";
            }
            string tt = BenchTime(es);
            if (lblBTime.Tag as string != tt) { lblBTime.Tag = tt; lblBTime.Text = tt; }
            if ((DateTime.UtcNow - bBeat).TotalSeconds >= 60) { bBeat = DateTime.UtcNow; try { BenchMarker.Beat(); } catch (Exception) { } }
            string ex = Bench.Extra;
            BenchStatus(!string.IsNullOrEmpty(ex) ? ex : (bNote.Length > 0 ? bNote : null));
            if (bKind == 4) pbBench.Value = Math.Max(0, Math.Min(100, Bench.SsdProg)); else if (bKind == 1) pbBench.Value = rf != null && rf.Cv != null ? Math.Max(0, Math.Min(100, rf.Cv.Progress)) : 0; else if (bDurSec > 0) pbBench.Value = (int)(100 * elapsed / bDurSec);
            else if (bKind == 3 && bRamTarget > 0) pbBench.Value = (int)(100 * Math.Min(1.0, (Bench.RamCycle * 9 + Bench.RamTest) / (9.0 * bRamTarget))); else pbBench.Step();

            if (bKind == 1 && rf != null && rf.Cv != null && rf.Cv.LastPassSec > 0) { bCpuTime = rf.Cv.LastPassSec; StopBench(BEndOk); return; }
            if (Bench.Fail != null) { StopBench(BEndFail + Bench.Fail); return; }
            if (BenchLimite(t, who)) return;
            if (bDurSec > 0 && elapsed >= bDurSec) { StopBench(BEndOk); return; }
            if (elapsed > 3 && !bExt && !Bench.Alive) { StopBench((bKind == 4 && Bench.SsdDone) || (bKind == 3 && bRamTarget > 0 && Bench.RamPassesDone >= bRamTarget) ? BEndOk : "Test ended."); return; }
        }

        string BenchDelta()
        {
            if (bN < 1) return "-";
            double avg = bSum / bN; string cfg = BenchCfg();
            foreach (ListViewItem x in lvBench.Items)
                if (x.Tag is BTag && ((BTag)x.Tag).Cfg == cfg)
                {
                    double pv = ((BTag)x.Tag).Avg;
                    if (pv > 0) { double d = (avg - pv) / pv * 100; return (d >= 0 ? "+" : "") + d.ToString("0.0") + "%"; }
                }
            return "-";
        }

        string BenchStab()
        {
            if (bN < 3) return "-";
            double m = bSum / bN, vr2 = bSq / bN - m * m;
            if (m <= 0) return "-";
            double sd = Math.Sqrt(Math.Max(0, vr2));
            return Math.Max(0, 100 * (1 - sd / m)).ToString("0") + "%";
        }

        // como o teste terminou (o texto da tela e o codigo comparado)
        const string BEndOk = "Done.", BEndFail = "Failed: ";
        void StopBench(string msg)
        {
            bool wasRun = bRunning;
            bool okEnd = msg.StartsWith(BEndOk);
            if (!okEnd && bSeqRun) { bSeqRun = false; bQueue.Clear(); msg += " (sequence cancelled)"; }
            Bench.Stop = true; bRunning = false; tmBench.Stop(); BenchVigia(false); SensorHub.Teste(false, null);
            // v1.73: teste de CPU ate o fim: a janela fica aberta com a imagem pronta (antes fechava em menos de 1 s). Fecha com Esc ou no proximo teste
            if (okEnd && bKind == 1 && !bSeqRun && rf != null && !rf.IsDisposed)
            {
                rf.Text = "BunoTunner - Render finished (Esc closes, right-click saves the image)"; rf.Invalidate(new Rectangle(0, 0, rf.Width, 32)); rf.Cv.Pronto();
            }
            else
            {
                try { if (rf != null && !rf.IsDisposed) rf.Close(); } catch { }
                rf = null;
            }
            BenchLock(false);
            for (int bi = 0; bi < 5; bi++) { bBtn[bi].Badge = 1; bBtn[bi].Invalidate(); }
            btnBSeq.Text = bSeqRun && okEnd && bQueue.Count > 0 ? "Stop all" : "Run sequence (CPU, FPU, RAM, GPU)";
            pbBench.Marquee = false;
            double el = (DateTime.UtcNow - bStart).TotalSeconds;
            long errs = Th.Interlocked.Read(ref Bench.Errors);
            string u = bU;
            ListViewItem it = new ListViewItem(new string[] {
                BName[bKind], ((int)el) + " s",
                bN > 0 ? (bSum / bN).ToString("0.0") + " " + u : "-", bPeak.ToString("0.0") + " " + u,
                bKind == 0 ? "-" : errs.ToString(), bTempMax > 0 ? bTempMax.ToString("0") : "-", BenchStab(), BenchDelta() });
            if (errs > 0 || (bKind == 0 && Bench.DriverLost)) it.ForeColor = Xp.Bad;
            it.Tag = new BTag { Avg = bN > 0 ? bSum / bN : 0.0, Cfg = BenchCfg() };
            lvBench.Items.Insert(0, it);
            if (wasRun && msg.StartsWith(BEndOk)) { try { System.Media.SystemSounds.Asterisk.Play(); } catch (Exception) { } }
            if (bKind == 1 && bN > 0) msg += "  CPU score: " + (bSum / bN * 100).ToString("0") + " pts (" + (cbBThr.SelectedIndex == 2 ? "1 thread" : "multi") + ").";
            if (okEnd && bSeqRun)
            {
                if (bQueue.Count > 0)
                {
                    Timer nt = new Timer(); nt.Interval = 2500;
                    nt.Tick += delegate { nt.Stop(); nt.Dispose(); if (bSeqRun && !bRunning) ToggleBench(-1); };
                    nt.Start(); msg += "  Next test in a moment...";
                }
                else { bSeqRun = false; msg += "  Sequence finished."; }
            }
            string endMsg = msg + (errs > 0 ? "  WARNING: " + errs + " calculation/verification error(s) - unstable system!" : "");
            lblBMsg.Text = endMsg; bMsgSet = null;
            // v1.66 (N1/N3): o "Resultado do teste" substitui as janelas de resultado da CPU e do SSD (a tabela do SSD continua num botao).
            // A ultima leitura dos erros WHEA roda fora da tela; depois abre a janela
            try { Whea.Stop(); } catch (Exception) { }
            try { BenchMarker.Clear(); } catch (Exception) { }
            if (bKind == 3 && okEnd && Bench.RamPassesDone >= 1) { double pp = el / Bench.RamPassesDone; SaveRamRate(pp); lblRamEst.Text = "≈ " + Math.Max(1, (int)Math.Round(pp / 60)) + " min each"; }
            if (wasRun)
            {
                BenchResult r = MakeResult(msg, el, errs, okEnd);
                int wg = Whea.Gen;
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    try { Whea.Snap w = Whea.Final(wg); r.WheaOk = w.Ok; r.WheaCount = w.Count; r.WheaSummary = w.Summary; r.WheaKinds = w.Kinds; r.WheaFirst = w.First; } catch (Exception) { }
                    try { BeginInvoke(new Action(delegate { BenchEnd(r, endMsg); })); } catch (Exception) { }
                });
            }
        }

        // ---- v1.66: ponto final, linha de tempo/status e "Resultado do teste" ----
        void DurCol(XpGroup g, int k, string key, string tipText)
        {
            UI.Lbl(g, "Duration:", BenchCol[2], BenchY);
            ComboBox c = cbDurK[k]; c.Items.Clear(); c.Items.AddRange(new object[] { "5 min", "10 min", "15 min", "30 min", "1 hour", "Endless" });
            c.Visible = true;
            int di; if (!int.TryParse(Settings.Get(key, "1"), out di) || di < 0 || di >= DurSecs.Length) di = 1;   // padrao 10 min
            c.SelectedIndex = di;
            c.SelectedIndexChanged += delegate { Settings.Set(key, c.SelectedIndex.ToString()); };
            tip.SetToolTip(c, tipText);
        }
        double bRamEstSec; string bMsgSet;
        // segundos de uma passada da RAM: tempo real da ultima vez (bytes testados por segundo) ou uma estimativa pelo tamanho; +5 s da espera da retencao
        double RamPassSec(long total, int th)
        {
            double rate;
            if (!double.TryParse(Settings.Get("bench.ramrate", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out rate) || rate < 1e6) rate = Math.Min(th * 1.28e8, 8e8);
            return total / rate + 5;
        }
        void SaveRamRate(double passSec)
        {
            try { if (Bench.RamTotal > 0 && passSec > 6) Settings.Set("bench.ramrate", (Bench.RamTotal / (passSec - 5)).ToString("0", CultureInfo.InvariantCulture)); } catch (Exception) { }
        }
        // "≈ N min cada" embaixo das passadas (pelo tamanho da memoria que o teste vai usar agora)
        void UpdRamEst()
        {
            if (lblRamEst == null || bRunning) return;
            try
            {
                int th, nPer; long tot = Bench.RamPlan(out th, out nPer);
                lblRamEst.Text = tot <= 0 ? "" : "≈ " + Math.Max(1, (int)Math.Round(RamPassSec(tot, th) / 60)) + " min each";
            }
            catch (Exception) { lblRamEst.Text = ""; }
        }
        string BenchTime(int es)
        {
            string t = BenchResultForm.Mmss(es);
            if (bDurSec > 0) return t + " / " + BenchResultForm.Mmss(bDurSec) + "   (left: " + BenchResultForm.Mmss(bDurSec - es) + ")";
            if (bKind == 3 && bRamTarget > 0)
            {
                int done = Bench.RamPassesDone, cur = Math.Min(bRamTarget, done + 1);
                double per = done > 0 ? es / (double)done : (bRamPassSec > 0 ? bRamPassSec : bRamEstSec);
                return t + "   (pass " + cur + "/" + bRamTarget + (per > 0 ? ", left ≈ " + BenchResultForm.Mmss((int)Math.Max(0, per * bRamTarget - es)) : "") + ")";
            }
            return t;
        }
        string EndHint()
        {
            if (bKind == 1) return "When the render finishes the \"Test result\" opens.";
            if (bKind == 4) return "When the tests finish the \"Test result\" opens; click the icon to stop earlier.";
            if (bSemFim) return "Endless: click the icon to stop and see the \"Test result\".";
            if (bKind == 3) return "After " + bRamTarget + " pass(es), \"Test result\" opens; click the icon to stop earlier.";
            return "On reaching " + BenchResultForm.Mmss(bDurSec) + ", \"Test result\" opens; click the icon to stop earlier.";
        }
        // linha de status do cartao de controle: o que o teste informa + quando ele termina (so o texto do teste se nao couber em 2 linhas)
        void BenchStatus(string b)
        {
            string h = EndHint();
            string t = b == null ? BName[bKind] + " running...  " + h : b.TrimEnd() + (b.TrimEnd().EndsWith(".") ? "" : ".") + "  " + h;
            if (b != null)
                try { if (TextRenderer.MeasureText(t, lblBMsg.Font, new Size(lblBMsg.Width, 2000), TextFormatFlags.WordBreak).Height > lblBMsg.Height + 2) t = b; } catch (Exception) { }
            if (t != bMsgSet) { bMsgSet = t; lblBMsg.Text = t; }
        }
        BenchResult MakeResult(string msg, double el, long errs, bool okEnd)
        {
            BenchResult r = new BenchResult();
            r.Kind = bKind; r.Name = BName[bKind]; r.ElapsedSec = (int)el; r.TargetSec = bDurSec; r.SemFim = bSemFim;
            bool fail = msg.StartsWith(BEndFail);
            if (bTempHit) r.State = 2;
            else if (fail) { r.State = 3; r.Why = msg.Length > BEndFail.Length ? msg.Substring(BEndFail.Length) : ""; }
            else if (okEnd || bSemFim) r.State = 0;
            else r.State = 1;
            r.DriverLost = bKind == 0 && fail && Bench.DriverLost;
            string u = bU, avg = bN > 0 ? (bSum / bN).ToString("0.0") : "-", pk = bPeak.ToString("0.0");
            string thr = (cbBThr.SelectedIndex == 2 ? "1 thread" : cbBThr.SelectedIndex == 1 ? "half of the threads" : "all threads");
            switch (bKind)
            {
                case 0:
                    {
                        string fur = cbBFur.SelectedItem as string ?? "";
                        r.Config = (bExt ? (cbBApi.SelectedItem as string ?? "") : "OpenCL") + "  -  " + (!bExt ? "compute load" : cbBFur.SelectedIndex == cbBFur.Items.Count - 1 ? fur : fur + " filaments");
                        r.RateCap = (u == "FPS" ? "Average / peak FPS:" : "Average / peak performance:");
                        break;
                    }
                case 1:
                    r.Config = thr; r.RateCap = "Average / peak performance:";
                    if (bN > 0) r.Extra.Add(new string[] { "Score:", (bSum / bN * 100).ToString("0") + " pts (" + (cbBThr.SelectedIndex == 2 ? "1 thread" : "multi") + ")" });
                    if (bCpuTime > 0) r.Extra.Add(new string[] { "Render:", "finished in " + bCpuTime.ToString("0.0") + " s" });
                    break;
                case 2: r.Config = thr; r.RateCap = "Average / peak performance:"; break;
                case 3:
                    {
                        int[] tp = Bench.RamThreadPasses; int th = tp != null ? tp.Length : 0;
                        r.Config = ((Bench.RamTotal / 1073741824.0).ToString("0.0") + " GB on " + th + " thread(s)");
                        r.Passes = bRamTarget; r.PassesDone = Math.Min(Math.Max(0, Bench.RamPassesDone), bRamTarget > 0 ? bRamTarget : int.MaxValue);
                        if (bRamTarget == 0) r.Extra.Add(new string[] { "Completed passes:", Bench.RamPassesDone.ToString() });
                        r.RateCap = "Average / peak speed:";
                        r.Extra.Add(new string[] { "Memory verified:", (System.Threading.Interlocked.Read(ref Bench.RamChecked) / 1073741824.0).ToString("0.0") + " GB" });
                        break;
                    }
                case 4:
                    {
                        string drv = cbBDrive.SelectedItem as string ?? "?";
                        r.Config = "drive " + drv.TrimEnd('\\') + "  -  " + (cbBSize.SelectedItem as string ?? "") + "  -  " + Bench.SsdPasses + " pass(es)";
                        for (int k = 0; k < 4; k++)
                            if (Bench.SsdMbs[k * 2] > 0 || Bench.SsdMbs[k * 2 + 1] > 0)
                                r.Extra.Add(new string[] { Bench.SsdNames[k] + ":", Bench.SsdMbs[k * 2].ToString("0") + " / " + Bench.SsdMbs[k * 2 + 1].ToString("0") + " MB/s  (" + "read / write)" });
                        if (Bench.SsdDone) { r.SsdDrive = drv; r.SsdMb = Bench.SsdMb; r.SsdAll = Bench.SsdVerMb >= Bench.SsdMb; }
                        if (Bench.SsdVerMb > 0) r.Extra.Add(new string[] { "Data checked:", Bench.SsdVerMb.ToString("N0") + " of " + Bench.SsdMb.ToString("N0") + " MB" });
                        break;
                    }
            }
            if (bKind != 4 && bN > 0) r.RateVal = avg + " " + u + "  /  " + pk + " " + u;
            if (bKind <= 2 && bN >= 3)
            {
                double m = bSum / bN, sd = Math.Sqrt(Math.Max(0, bSq / bN - m * m));
                if (m > 0) { double vr = 100 * sd / m; r.Variation = vr.ToString("0.0") + " %"; r.VarWarn = vr >= 10 && (u != "FPS" || m >= 10);   /* v1.75: com poucos quadros por segundo (EXTREME) a conta de quadros inteiros ja da 20-30% de variacao */ }
            }
            r.TempCap = (bKind == 0 ? "Maximum GPU temperature:" : bKind == 4 ? "Maximum drive temperature:" : bKind == 3 ? "Maximum temperature:" : "Maximum CPU temperature:");
            r.TempWho = bWho; r.TempN = bWatch;
            if (bKind == 3) r.Extra.Add(new string[] { "RAM stick temperature:", bTempRam > 0 ? bTempRam.ToString("0") + " \u00B0C (maximum)" : "the sticks have no sensor" });
            r.TempRead = bTempMax > 0; r.TempMax = bTempMax; r.SafeOn = chkBSafe.Checked; r.TempLimit = BenchLimit(); r.TempHit = bTempHit;
            r.CalcErrors = errs; r.FirstErrSec = bFirstErr; r.VerifyErrors = bKind == 3 || bKind == 4;
            return r;
        }
        void BenchEnd(BenchResult r, string endMsg)
        {
            // N1: "Passou: 0 erros de hardware do Windows" ou "o calculo passou, mas o Windows registrou N erro(s)..."
            if (r.WheaOk)
            {
                if (r.WheaCount > 0)
                    endMsg += r.CalcErrors == 0 ? (r.Kind == 0 ? "  During the test" : "  The calculation passed, but") + " Windows logged " + r.WheaSummary + (r.Kind == 0 ? "" : " during the test") + ": unstable."
                                                : "  Windows also logged " + r.WheaSummary + ".";
                else if (r.State == 0 && r.CalcErrors == 0) endMsg += "  Passed: 0 hardware errors from Windows.";
            }
            if (!bRunning) lblBMsg.Text = endMsg;
            try { BenchResultForm.ShowIt(FindForm(), r); } catch (Exception) { }
        }
        // ao abrir o Benchmark: se ficou o marcador de um teste (o programa nao fechou normalmente), procura no log do Windows se o PC reiniciou
        void BenchOpened()
        {
            if (!bRunning) UpdRamEst();
            if (bMarkChecked || bRunning) return;
            bMarkChecked = true;
            if (!BenchMarker.Exists) return;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string m = null;
                try { m = BenchMarker.Check(); } catch (Exception) { }
                if (m == null) return;
                try { BeginInvoke(new Action(delegate { if (!bRunning) lblBMsg.Text = m; MessageBox.Show(this, m, "BunoTunner - Benchmark", MessageBoxButtons.OK, MessageBoxIcon.Warning); })); } catch (Exception) { }
            });
        }

        // ---------------- pagina de especificacoes da CPU ----------------
        Panel BuildCpuPage()
        {
            Panel p = new Panel(); p.Dock = DockStyle.Fill;
            XpGroup g = new XpGroup(); g.Title = "CPU specifications"; g.Dock = DockStyle.Fill; g.Padding = new Padding(10, 22, 10, 40);
            lvCpu.Dock = DockStyle.Fill; lvCpu.View = View.Details; lvCpu.FullRowSelect = true; lvCpu.GridLines = true;
            lvCpu.BackColor = Xp.EditBg; lvCpu.Font = Xp.Ui;
            lvCpu.Columns.Add("Property", 250); lvCpu.Columns.Add("Value", 380);
            lvCpu.Items.Add(new ListViewItem(new string[] { "Reading CPU information...", "" }));
            g.Controls.Add(lvCpu);
            hdrCpu.Dock = DockStyle.Top; g.Controls.Add(hdrCpu);   // fabricante, nome, principais informacoes, logotipo e LookUp
            hdrCpu.Set(Brands.Cpu(CpuId.Vendor, CpuNameStr()), Brands.Short(CpuNameStr(), Brands.Cpu(CpuId.Vendor, CpuNameStr())), null);
            XpButton copy = new XpButton(); copy.Text = "Copy all"; copy.SetBounds(10, 0, 110, 24);
            copy.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            g.Controls.Add(copy);
            g.Resize += delegate { copy.Top = g.Height - 32; };
            hdrCpu.Look.Click += delegate { Tpu.Open(CpuNameStr(), false, this); };
            copy.Click += delegate
            {
                StringBuilder sb = new StringBuilder();
                foreach (ListViewItem it in lvCpu.Items) sb.AppendLine(it.Text + ": " + it.SubItems[1].Text);
                try { Clipboard.SetText(sb.ToString()); } catch (Exception) { }
            };
            p.Controls.Add(g);
            return p;
        }

        static string CpuNameStr()
        {
            try { using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0")) return Convert.ToString(k.GetValue("ProcessorNameString")).Trim(); }
            catch (Exception) { return ""; }
        }

        void FillCpu(List<string[]> rows)
        {
            string cn = CpuNameStr(), cb = Brands.Cpu(BrandHeader.Val(rows, "Manufacturer"), cn);
            List<string[]> ci = new List<string[]>();
            string nc = BrandHeader.Val(rows, "Physical cores"), nt = BrandHeader.Val(rows, "Threads (logical processors)");
            if (nc.Length > 0) ci.Add(new string[] { "Cores / threads", nc + (nt.Length > 0 ? " / " + nt : "") });
            ci.AddRange(BrandHeader.Pick(rows, "Base clock", "Base clock", "Cache L2", "Cache L2", "Cache L3", "Cache L3", "Socket", "Socket", "Architecture", "Architecture"));
            hdrCpu.Set(cb, Brands.Short(cn, cb), ci);
            lvCpu.BeginUpdate();
            lvCpu.Items.Clear(); cpuLive.Clear();
            foreach (string[] r in rows) AddSpec(lvCpu, r);
            ListViewItem sep = new ListViewItem(new string[] { "--- Live ---", "" });
            sep.ForeColor = Xp.GroupText;
            lvCpu.Items.Add(sep);
            string[] live = { "Total usage", "Temperature", "Package power", "Average core clock", "CPU sensor reading" };
            foreach (string n in live)
            {
                ListViewItem it = new ListViewItem(new string[] { n, "-" });
                lvCpu.Items.Add(it); cpuLive.Add(it);
            }
            lvCpu.EndUpdate();
        }

        string CpuVal(string type, params string[] names)
        {
            foreach (string nm in names)
                foreach (Sn s in SensorHub.PcSensors)
                    if (s.Group.StartsWith("Processor") && s.Type == type && (type != "Temperature" || s.IsRealTemp) && s.Last.HasValue && s.Name.IndexOf(nm, StringComparison.OrdinalIgnoreCase) >= 0)
                        return s.Fmt(s.Last);
            return "-";
        }

        string CpuDiag()
        {
            bool drv = false, acpi = false;
            foreach (Sn s in SensorHub.PcSensors)
                if (s.Group.StartsWith("Processor") && s.Type == "Temperature" && s.Seen)
                {
                    if (s.Group.Contains("Thermal zone")) acpi = true; else drv = true;
                }
            if (drv) return "OK - sensor driver working";
            if (acpi) return (PawnIo.Installed() ? "The driver is not reading this CPU" : "PawnIO is not installed") + " - using the Windows thermal zone (open Sensors for help)";
            return PawnIo.Installed() ? "No temperature reading (open Sensors for help)" : "No temperature reading: PawnIO is not installed (\"Install PawnIO\" button at the top)";
        }

        void UpdateCpuLive()
        {
            if (cpuLive.Count != 5) return;
            cpuLive[4].SubItems[1].Text = CpuDiag();
            cpuLive[0].SubItems[1].Text = CpuVal("Load", "CPU Total");
            cpuLive[1].SubItems[1].Text = CpuVal("Temperature", "Package", "Tdie", "Tctl", "Core Max", "Core");
            cpuLive[2].SubItems[1].Text = CpuVal("Power", "Package");
            float sum = 0; int cnt = 0;
            foreach (Sn s in SensorHub.PcSensors)
                if (s.Group.StartsWith("Processor") && s.Type == "Clock" && s.Name.StartsWith("Core #") && s.Last.HasValue) { sum += s.Last.Value; cnt++; }
            cpuLive[3].SubItems[1].Text = cnt > 0 ? (sum / cnt).ToString("0") + " MHz" : "-";
        }

        // v1.57: PC com integrada + dedicada: comeca pela dedicada (antes a integrada AMD/Intel vinha primeiro)
        int PreferredGpu()
        {
            for (int i = 0; i < cmb.Items.Count; i++) { Gpu g = cmb.Items[i] as Gpu; if (g != null && !g.Integrated) return i; }
            return 0;
        }

        // ---------------- troca de GPU ----------------
        void LoadGpu()
        {
            cur = cmb.SelectedItem as Gpu;
            if (cur == null) return;
            if (lblBGpu != null) lblBGpu.Text = cur.Name;
            fanPage.SetGpu(cur);

            LoadOc();
            lvSpec.Items.Clear();
            gpuGen++;
            List<string[]> specs = cur.Specs();
            foreach (string[] row in specs) AddSpec(lvSpec, row);
            // v1.64: secao ao vivo no fim da lista, igual a da CPU
            gpuLiveSep = new ListViewItem(new string[] { "--- Live ---", "" }); gpuLiveSep.ForeColor = Xp.GroupText; lvSpec.Items.Add(gpuLiveSep);
            gpuPkgItem = new ListViewItem(new string[] { "Package power", "-" }); lvSpec.Items.Add(gpuPkgItem);
            UpdateGpuPkg(cur);
            string gb = Brands.Gpu(cur.Name, ""); if (gb.Length == 0 && cur.Vendor != "Other") gb = cur.Vendor ?? "";
            hdrGpu.Set(gb, Brands.Short(cur.Name, gb), BrandHeader.Pick(specs, "Video memory (VRAM)", "VRAM", "Architecture", "Architecture", "CUDA cores", "CUDA cores",
                "NVIDIA driver", "Driver", "Driver (registry)", "Driver", "Memory bus", "Bus width", "PCIe (card maximum)", "PCIe", "Default power limit", "Default TDP"));
            if (IsHandleCreated) StartGpuExtras();
        }

        // ---------------- loop de 1 segundo ----------------
        void Tick()
        {
            string at = SensorHub.AlertText;
            if (at != null) { if (status.Text != at) status.Text = at; status.ForeColor = Xp.Bad; }
            else { string st = statusNow ?? statusText; if (status.Text != st) status.Text = st; status.ForeColor = Xp.Text; }
            if (pgCpu.Visible) UpdateCpuLive();
            if (pgBench.Visible) UpdBenchWatch();
            fanPage.Tick(pgFan.Visible);
            Gpu g = cur; if (g == null) return;
            if (pgSpec.Visible) UpdateGpuPkg(g);   // v1.57
            if (pgOc.Visible)
            {
                float? clk = g.Clk(0, "Core"), sm = g.Clk(1, "Shader"), mem = g.Clk(2, "Memory"), vid = g.Clk(3, "Video");
                lblClocks.Text = "Core: " + (clk.HasValue ? clk.Value.ToString("0") : "-") + " MHz     SM: " + (sm.HasValue ? sm.Value.ToString("0") : "-") +
                    " MHz     Memory: " + (mem.HasValue ? mem.Value.ToString("0") : "-") + " MHz     Video: " + (vid.HasValue ? vid.Value.ToString("0") : "-") + " MHz";
            }
        }

        // v1.57: "182,4 W / 350 W (52% do limite)" (v1.64: na linha "Consumo do pacote" da lista)
        void UpdateGpuPkg(Gpu g)
        {
            ListViewItem it = gpuPkgItem;
            if (it == null || it.ListView == null) return;
            string src; float? w = null;
            try { w = g.PackageW(out src); } catch (Exception) { src = ""; }
            string lim = "";
            if (w.HasValue && g.Nv)
            {
                uint? pl = null; try { pl = Nvml.PowerLimit(g.H); } catch (Exception) { }
                if (pl.HasValue && Nvml.PowerSane(pl.Value)) lim = " / " + (pl.Value / 1000f).ToString("0") + " W (" + (w.Value * 100000f / pl.Value).ToString("0") + "% of the limit)";
            }
            string t = w.HasValue ? w.Value.ToString("0.0") + " W" + lim : "-";
            if (it.SubItems[1].Text != t) it.SubItems[1].Text = t;
            string tt = "GPU power now. Updates every second. NVIDIA: whole card (NVML). AMD and Intel: LibreHardwareMonitor's \"Package\" sensor." + (string.IsNullOrEmpty(src) ? "" : " (" + src + ")");
            if (it.ToolTipText != tt) it.ToolTipText = tt;   // de onde veio a leitura (NVML / sensor do LHM)
        }

        // ---------------- atualizar tudo ----------------
        // lista os drives fixos do Benchmark de SSD (mantem o drive escolhido se ele ainda existir)
        void FillBenchDrives()
        {
            string keep = cbBDrive.SelectedItem as string;
            cbBDrive.Items.Clear();
            DriveInfo[] drives = new DriveInfo[0];
            try { drives = DriveInfo.GetDrives(); } catch (Exception) { }
            foreach (DriveInfo d in drives)
            {
                try { if ((d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable) && d.IsReady) cbBDrive.Items.Add(d.Name); } catch (Exception) { }
            }
            if (cbBDrive.Items.Count > 0)
            {
                int si = keep != null ? cbBDrive.Items.IndexOf(keep) : -1;
                if (si < 0) { try { si = cbBDrive.Items.IndexOf(Path.GetPathRoot(Environment.SystemDirectory)); } catch (Exception) { si = -1; } }
                cbBDrive.SelectedIndex = si >= 0 ? si : 0;
            }
        }
        void RefreshAll()
        {
            if (refBusy) return;
            refBusy = true; bRef.Enabled = false;
            status.Text = statusNow = "Refreshing everything...";
            try { SensorHub.RefreshNow(); } catch (Exception) { }
            try { LoadGpu(); } catch (Exception) { }
            try { ramPage.ReadAsync(); ramPage.LoadAsync(); } catch (Exception) { }
            try { ((StoragePage)pgSto).Reload(); } catch (Exception) { }
            try { pgMobo.Reload(); } catch (Exception) { }
            try { if (!bRunning) FillBenchDrives(); } catch (Exception) { }
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                List<string[]> rows = null;
                try { rows = CpuInfo.Collect(); } catch (Exception) { }
                try { BeginInvoke(new Action(delegate { if (rows != null) FillCpu(rows); })); } catch (Exception) { }
            });
            Timer done = new Timer(); done.Interval = 2000;
            done.Tick += delegate { done.Stop(); done.Dispose(); refBusy = false; bRef.Enabled = true; if (!updBusy) statusNow = null; status.Text = statusNow ?? statusText; };
            done.Start();
        }

        // ---------------- iniciar com o Windows ----------------
        XpIconButton bWin, bUpd, bRef; bool refBusy;
        void RefreshAutoBtn()
        {
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                bool on = AutoStart.IsOn();
                try { BeginInvoke(new Action(delegate { SetAutoBtn(on); })); } catch (Exception) { }
            });
        }

        // ---------------- atualizacao (GitHub Releases) ----------------
        const string UpdApi = "https://api.github.com/repos/Buno-o/BunoTunner/releases/latest";
        bool updBusy;
        void SetStatus(string s) { try { BeginInvoke(new Action(delegate { if (updBusy) status.Text = statusNow = s; })); } catch (Exception) { } }
        void CheckUpdate()
        {
            if (updBusy) return;
            updBusy = true; bUpd.Enabled = false;
            string oldStatus = statusText;
            status.Text = statusNow = "Looking for updates...";
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string tag = null, url = null, sha = null, err = null;
                try
                {
                    HttpWebRequest rq = Net.Req(UpdApi, 15000); rq.Accept = "application/vnd.github+json";
                    using (WebResponse rs = rq.GetResponse())
                    using (StreamReader sr = new StreamReader(rs.GetResponseStream(), Encoding.UTF8))
                    {
                        string js = sr.ReadToEnd();
                        Match m = Regex.Match(js, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
                        if (m.Success) tag = m.Groups[1].Value;
                        m = Regex.Match(js, "\"browser_download_url\"\\s*:\\s*\"([^\"]*BunoTunner\\.exe)\"");
                        if (m.Success) url = m.Groups[1].Value;
                        m = Regex.Match(js, "\"name\"\\s*:\\s*\"BunoTunner\\.exe\".*?\"digest\"\\s*:\\s*\"sha256:([0-9a-fA-F]{64})\"", RegexOptions.Singleline);
                        if (m.Success) sha = m.Groups[1].Value;
                    }
                    if (tag == null || url == null) err = "The latest version was not found.";
                }
                catch (Exception ex) { err = ex.Message; Net.Close(ex); }
                try { BeginInvoke(new Action(delegate { UpdateAnswer(tag, url, sha, err, oldStatus); })); } catch (Exception) { }
            });
        }
        static Version VerOf(string s)
        {
            Version v; return Version.TryParse((s ?? "").Trim().TrimStart('v', 'V'), out v) ? v : new Version(0, 0);
        }
        void UpdateAnswer(string tag, string url, string sha, string err, string oldStatus)
        {
            statusNow = null; status.Text = oldStatus; updBusy = false; bUpd.Enabled = true;
            if (err != null) { MessageBox.Show(this, "Could not check for updates:\n" + err, "BunoTunner", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            if (VerOf(tag) <= VerOf(Xp.Version)) { MessageBox.Show(this, "You already have the latest version (" + Xp.Version + ").", "BunoTunner", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            if (MessageBox.Show(this, "New version available: " + tag + " (current: " + Xp.Version + ").\n\nDownload and update now?", "BunoTunner", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            updBusy = true; bUpd.Enabled = false;
            string cur = Application.ExecutablePath, tmp = cur + ".new";
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string e2 = null;
                try
                {
                    // v1.59: sem o SHA-256 publicado pelo GitHub nao da para conferir o arquivo: nao atualiza
                    if (sha == null) throw new Exception("GitHub did not provide the SHA-256 of the file, so there is no way to check that it arrived complete and is the original. For safety the update was not done; download it from the project's releases page.");
                    HttpWebRequest rq = Net.Req(url, 30000);
                    using (WebResponse rs = rq.GetResponse())
                    using (Stream ins = rs.GetResponseStream())
                    using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write))
                    {
                        long total = rs.ContentLength, got = 0; byte[] buf = new byte[81920]; int n; int lastPct = -1;
                        while ((n = ins.Read(buf, 0, buf.Length)) > 0)
                        {
                            fs.Write(buf, 0, n); got += n;
                            int pct = total > 0 ? (int)(got * 100 / total) : 0;
                            if (pct != lastPct) { lastPct = pct; SetStatus("Downloading update... " + pct + "%"); }
                        }
                    }
                    FileInfo fi = new FileInfo(tmp);
                    byte[] head = new byte[2];
                    using (FileStream hs = File.OpenRead(tmp)) hs.Read(head, 0, 2);
                    if (fi.Length < 500000 || head[0] != 'M' || head[1] != 'Z') throw new Exception("The downloaded file is invalid.");
                    if (sha != null)
                    {
                        string h;
                        using (System.Security.Cryptography.SHA256 sh = System.Security.Cryptography.SHA256.Create())
                        using (FileStream hs = File.OpenRead(tmp)) h = BitConverter.ToString(sh.ComputeHash(hs)).Replace("-", "").ToLower();
                        if (h != sha.ToLower()) throw new Exception("The downloaded file's SHA-256 does not match the one published on GitHub; the file was discarded.");
                    }
                }
                catch (Exception ex) { e2 = ex.Message; Net.Close(ex); try { File.Delete(tmp); } catch (Exception) { } }
                try { BeginInvoke(new Action(delegate { UpdateDone(e2, tag, cur, tmp, sha != null, oldStatus); })); } catch (Exception) { }
            });
        }
        void UpdateDone(string err, string tag, string cur, string tmp, bool hashOk, string oldStatus)
        {
            statusNow = null; status.Text = oldStatus; updBusy = false; bUpd.Enabled = true;
            if (err != null) { MessageBox.Show(this, "Failed to download the update:\n" + err, "BunoTunner", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            string old = cur + ".old";
            try
            {
                if (File.Exists(old)) File.Delete(old);
                File.Move(cur, old);          // um .exe em uso pode ser renomeado
                File.Move(tmp, cur);
            }
            catch (Exception)
            {
                try { if (!File.Exists(cur) && File.Exists(old)) File.Move(old, cur); } catch (Exception) { }
                string alt = Path.Combine(Path.GetDirectoryName(cur), "BunoTunner_" + tag + ".exe");
                try { if (File.Exists(alt)) File.Delete(alt); File.Move(tmp, alt); } catch (Exception) { alt = tmp; }
                MessageBox.Show(this, "The new version was downloaded, but the current file could not be replaced.\nIt was saved at:\n" + alt, "BunoTunner", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (MessageBox.Show(this, "Updated to " + tag + (hashOk ? " (SHA-256 verified)." : ".") + "\n\nRestart BunoTunner now?", "BunoTunner", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try
            {
                Proc.Open(new ProcessStartInfo(cur, "--restart " + Process.GetCurrentProcess().Id));
            }
            catch (Exception) { }
            Close();
        }
        void SetAutoBtn(bool on)
        {
            bWin.Kind = on ? "win10on" : "win10"; bWin.Selected = on; bWin.Invalidate();
            tip.SetToolTip(bWin, on ? "Start with Windows: ON\nClick to turn off." : "Start with Windows: off\nClick to turn on (opens in the tray when you log in to Windows).");
        }
        void ToggleAutoStart()
        {
            bool want = bWin.Kind != "win10on";
            if (want && !Instalacao.IsInstalled) { Instalacao.PedirInstalar(this); return; }   // v1.60: tarefas so com o programa instalado
            bWin.Enabled = false;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string err;
                bool ok = AutoStart.Set(want, out err);
                bool now = AutoStart.IsOn();
                string[] outra = ok && want ? AutoStart.ContaDiferente() : null;   // v1.66: UAC aprovado com a senha de outra conta
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        bWin.Enabled = true; SetAutoBtn(now);
                        if (!ok) MessageBox.Show(this, "Could not change the start with Windows setting:\n" + err, "BunoTunner", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        else if (outra != null)
                            MessageBox.Show(this, ("Warning: BunoTunner is running as administrator with the account \"" + outra[0] + "\", which is different from the account signed in to Windows (\"" + outra[1] + "\").\n\n" +
                                "The start-with-Windows task was created for \"" + outra[0] + "\": it only opens BunoTunner when that account signs in to Windows, not yours.\n\n" +
                                "Since BunoTunner needs administrator rights, this cannot be switched automatically. To open on your account, it must be an administrator: sign in with it, open BunoTunner and turn \"Start with Windows\" on again."),
                                "BunoTunner", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }));
                }
                catch (Exception) { }
            });
        }

        // ---------------- abrir na frente ----------------
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool attach);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        // o Windows nao deixa um programa elevado (administrador) passar na frente de um nao elevado (ex.: Explorer); isto contorna
        void ForceFront()
        {
            try
            {
                uint pid; uint ft = GetWindowThreadProcessId(GetForegroundWindow(), out pid), me = GetCurrentThreadId();
                if (ft != me) AttachThreadInput(me, ft, true);
                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                TopMost = true; TopMost = false;
                BringToFront(); Activate(); SetForegroundWindow(Handle);
                if (ft != me) AttachThreadInput(me, ft, false);
            }
            catch (Exception) { }
        }

        // ---------------- bandeja do sistema ----------------
        NotifyIcon tray; bool trayTold;
        void InitTray()
        {
            try
            {
                tray = new NotifyIcon();
                tray.Icon = Icon; tray.Text = "BunoTunner";
                ContextMenuStrip cm = new ContextMenuStrip();
                cm.Items.Add("Open BunoTunner", null, delegate { ShowFromTray(); });
                ToolStripMenuItem mi = new ToolStripMenuItem("The - (minimize) button sends it to the tray");
                mi.CheckOnClick = true; mi.Checked = Settings.Get("tray", "1") == "1";
                mi.CheckedChanged += delegate { Settings.Set("tray", mi.Checked ? "1" : "0"); };
                cm.Items.Add(mi);
                cm.Items.Add(new ToolStripSeparator());
                cm.Items.Add("Exit", null, delegate { Close(); });
                tray.ContextMenuStrip = cm;
                tray.DoubleClick += delegate { ShowFromTray(); };
                tray.Visible = true;
                Program.ListenShow(this, delegate { ShowFromTray(); });
                Program.ListenOc(this, delegate { OcFromShortcut(); });
                try { TrayIcons.Attach(tray, cm, delegate { ShowFromTray(); }); } catch (Exception) { }   // v1.66: icones de sensores (mesmo menu)
            }
            catch (Exception) { tray = null; }
        }
        // botao "-" da janela: vai para a bandeja (se a opcao estiver ligada); o X fecha o programa
        protected override void OnMinimizeClick()
        {
            if (tray == null || Settings.Get("tray", "1") != "1") { base.OnMinimizeClick(); return; }
            Hide();
            if (!trayTold)
            {
                trayTold = true;
                try { tray.ShowBalloonTip(2500, "BunoTunner", "Still running in the tray. Double-click the icon to open.", ToolTipIcon.Info); } catch (Exception) { }
            }
        }
        void ShowFromTray()
        {
            RefreshAutoBtn();
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
        }

        // v1.75: fechamento cancelado (outra janela ocupada) deixava o programa aberto sem sensores, curvas nem bandeja. E o Windows avisa que VAI
        // desligar antes de ter certeza: se outro programa segurar o desligamento, continuamos funcionando; o encerramento de verdade vem no FormClosed
        void OnClosing(object s, FormClosingEventArgs e)
        {
            if (e.Cancel) return;
            if (e.CloseReason == CloseReason.WindowsShutDown) { Settings.Flush(); return; }
            Encerra();
        }
        bool encerrado;
        void Encerra()
        {
            if (encerrado) return;
            encerrado = true; timer.Stop();
            try { fanPage.RestoreAll(); } catch (Exception) { }   // primeiro as ventoinhas: no desligamento o Windows da poucos segundos
            Settings.Flush();
            try { TrayIcons.Shutdown(); } catch (Exception) { }   // v1.66: os icones de sensores so existem com o programa aberto
            if (tray != null) { try { tray.Visible = false; tray.Dispose(); } catch (Exception) { } tray = null; }
            Bench.Stop = true;
            try { Whea.Stop(); BenchMarker.Clear(); } catch (Exception) { }   // v1.66: fechou normalmente: sem aviso de "o PC reiniciou"
            try { affPage.Shutdown(); } catch (Exception) { }
            if (sensForm != null && !sensForm.IsDisposed) sensForm.Close();
            SensorHub.Close();
        }
    }
}
