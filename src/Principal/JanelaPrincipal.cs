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
        string statusText;
        SensorForm sensForm;
        XpIconButton btnFan, btnOc, btnSpec, btnCpu, btnBench;
        LTip tip = new LTip();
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

            Startup.Mark("MainForm: início");
            SensorHub.Open();
            Startup.Mark("SensorHub.Open concluído");

            tip.InitialDelay = 200; tip.ReshowDelay = 100; tip.AutoPopDelay = 8000;

            Panel right = new Panel(); right.Dock = DockStyle.Fill; right.Padding = new Padding(8);
            TaskPane left = new TaskPane(); left.Dock = DockStyle.Left; left.Width = 72; left.SepY = 12 + 6 * sbPitch - 2;
            Panel bar = new Panel(); bar.Dock = DockStyle.Bottom; bar.Height = 30; bar.BackColor = Xp.Face;
            status.AutoSize = false; status.BackColor = Color.Transparent; status.TextAlign = ContentAlignment.MiddleLeft;
            statusText = SensorHub.Status(); status.SetBounds(6, 7, 250, 16); status.Text = statusText;
            bar.Controls.Add(status);

            // doacoes (canto inferior direito)
            XpIconButton bPay = new XpIconButton("paypal", 24), bLive = new XpIconButton("livepix", 24);
            bPay.Top = 3; bLive.Top = 3;
            bar.Controls.Add(bPay); bar.Controls.Add(bLive);
            EventHandler place = delegate { bLive.Left = bar.Width - 32; bPay.Left = bar.Width - 62; };
            bar.Resize += place; place(null, EventArgs.Empty);
            bPay.Click += delegate { Donate(PayPalUrl, "PayPal"); };
            bLive.Click += delegate { Donate(LivePixUrl, "LivePix"); };
            tip.SetToolTip(bPay, "Apoie o BunoTunner via PayPal");
            tip.SetToolTip(bLive, "Apoie o BunoTunner via LivePix");

            Controls.Add(right);
            Controls.Add(left);
            Controls.Add(bar);

            // painel lateral: so icones (a descricao aparece ao passar o mouse)
            btnFan = IconBtn(left, "fan", 12, SbY(6), "Ventoinhas\nAutomático, manual (% e RPM) e curva de temperatura", delegate { ShowPage(pgFan); });
            btnOc = IconBtn(left, "oc", 12, SbY(7), "Overclock\nCore clock, memory clock, TDP, limite de temperatura e travar clocks", delegate { ShowPage(pgOc); });
            btnSpec = IconBtn(left, "gpu", 12, SbY(1), "Especificações da GPU\nTodos os dados da placa de video", delegate { ShowPage(pgSpec); });
            btnCpu = IconBtn(left, "cpuimg", 12, SbY(0), "Especificações da CPU\nProcessador, núcleos, cache, clocks e conjuntos de instruções", delegate { ShowPage(pgCpu); });
            btnBench = IconBtn(left, "bench", 12, SbY(8), "Benchmark / Estresse\nGPU, CPU, FPU, RAM e SSD com verificação de erros e limite de temperatura", delegate { ShowPage(pgBench); });
            btnRam = IconBtn(left, "ram", 12, SbY(2), "Memória RAM\nVelocidade, canais, voltagem, módulos e timings básicos (tCAS, tRCD, tRP, tRAS, tRC, tRFC, Command Rate)", delegate { ShowPage(pgRam); });
            btnMobo = IconBtn(left, "mobo", 12, SbY(3), "Placa-mãe\nModelo, fabricante, chipset, BIOS, slots, memória suportada e portas; página oficial e BIOS mais recente", delegate { ShowPage(pgMobo); });
            btnSto = IconBtn(left, "health", 12, SbY(4), "Saúde do armazenamento\nVida útil restante, temperatura e S.M.A.R.T. de SSDs NVMe/SATA e HDs", delegate { ShowPage(pgSto); });
            btnNet = IconBtn(left, "net", 12, SbY(5), "Internet\nTeste de velocidade (ping, download, upload) e informações da rede", delegate { ShowPage(pgNet); });
            btnAff = IconBtn(left, "aff", 12, SbY(9), "Afinidade de processos\nEscolha em quais núcleos cada programa roda; presets e regras automáticas", delegate { ShowPage(pgAff); });
            btnUnin = IconBtn(left, "trash", 12, SbY(10), "Desinstalador\nRemove programas por completo: pastas, registro, inicialização, serviços e tarefas que sobram; também remove o que se recusa a desinstalar", delegate { ShowPage(pgUnin); });
            btnOpt = IconBtn(left, "opt", 12, SbY(11), "Otimizações do Windows\nLimpeza de temporários, compressão de memória e outros ajustes", delegate { ShowPage(pgOpt); });
            IconBtn(left, "chart", 12, SbY(12), "Sensores\nTudo em uma janela: GPU, CPU, placa-mãe, memória, discos e ventoinhas, com gráfico, busca e alertas", delegate { OpenSensors(); });
            // v1.54: botao pequeno do relatorio de diagnostico
            ReportBtn bRep = new ReportBtn(); bRep.SetBounds(36 - 14, SbY(12) + sbSize + 5, 28, 28); left.Controls.Add(bRep);
            bRep.Click += delegate { OpenDiag(); };
            tip.SetToolTip(bRep, "Relatório de diagnóstico\nGera um relatório com as especificações do PC e o resultado de cada função do BunoTunner (só leitura: não muda nada no PC). Para enviar ao desenvolvedor quando algo não funcionar.");

            // topo: escolha da GPU
            lblGpuSel = UI.Lbl(right, "Placa de video:", 0, 6, Xp.UiBold);
            cmb.DropDownStyle = ComboBoxStyle.DropDownList; cmb.Font = Xp.Ui;
            cmb.SetBounds(95, 2, 330, 22);
            right.Controls.Add(cmb);
            // PawnIO (ao lado da escolha da GPU)
            XpButton bPawn = new XpButton(); bPawn.Text = PawnIo.Installed() ? "PawnIO instalado" : "Instalar PawnIO";
            bPawn.SetBounds(440, 2, 140, 22); bPawn.Enabled = !PawnIo.Installed();
            bPawn.Click += delegate { PawnIo.InstallNow(this); };
            right.Controls.Add(bPawn);
            tip.SetToolTip(bPawn, "PawnIO: driver usado pelo LibreHardwareMonitor para ler sensores da CPU/placa-mãe e controlar as ventoinhas da placa-mãe. Clique para baixar e instalar.");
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
            tip.SetToolTip(bUpd, "Verificar atualizações\nProcura uma versão mais nova do BunoTunner e, se você quiser, baixa e instala.");
            bUpd.Click += delegate { CheckUpdate(); };
            // botao de atualizar tudo (entre o PawnIO e o de atualizacao)
            bRef = new XpIconButton("refresh", 24); bRef.Top = 2;
            right.Controls.Add(bRef); bRef.BringToFront();
            right.Resize += delegate { bRef.Left = right.ClientSize.Width - 92; };
            bRef.Left = 676 - 84;
            tip.SetToolTip(bRef, "Atualizar tudo\nLê de novo GPU, CPU, memória RAM, discos, overclock e sensores. Use depois de mudar clock ou outra configuração em outro programa.");
            bRef.Click += delegate { RefreshAll(); };
            lblTheme = UI.Lbl(bar, "Tema:", 264, 8, Xp.UiBold);
            cbTheme = new ComboBox(); cbTheme.DropDownStyle = ComboBoxStyle.DropDownList; cbTheme.Font = Xp.Ui; cbTheme.SetBounds(306, 4, 160, 22); cbTheme.DropDownWidth = 230;
            foreach (int ti in Xp.MenuOrder) cbTheme.Items.Add(Xp.ThemeNames[ti]);
            cbTheme.SelectedIndex = Math.Max(0, Array.IndexOf(Xp.MenuOrder, Xp.Theme));
            bar.Controls.Add(cbTheme);
            Label lblLang = UI.Lbl(bar, "Idioma:", 492, 8, Xp.UiBold);
            ComboBox cbLang = new ComboBox(); cbLang.DropDownStyle = ComboBoxStyle.DropDownList; cbLang.Font = Xp.Ui; cbLang.SetBounds(544, 4, 140, 22); cbLang.DropDownWidth = 170;
            cbLang.Items.AddRange(new object[] { "Auto (Windows)", "Portugu\u00EAs (Brasil)", "English" });
            string lsv = Settings.Get("lang", "auto");
            cbLang.SelectedIndex = lsv == "pt" ? 1 : lsv == "en" ? 2 : 0;
            bar.Controls.Add(cbLang);
            cbLang.Tag = "nolang"; cbTheme.Tag = "nolang";
            // rotulos encostados a esquerda das caixas: em ingles ("Theme:", "Language:") ficam mais largos e cobriam o comeco da caixa
            Action placeLbl = delegate
            {
                lblTheme.Left = cbTheme.Left - lblTheme.PreferredWidth - 4;
                lblLang.Left = cbLang.Left - lblLang.PreferredWidth - 4;
            };
            lblTheme.TextChanged += delegate { placeLbl(); }; lblLang.TextChanged += delegate { placeLbl(); };
            placeLbl();
            cbLang.SelectedIndexChanged += delegate
            {
                Settings.Set("lang", cbLang.SelectedIndex == 1 ? "pt" : cbLang.SelectedIndex == 2 ? "en" : "auto");
                Lang.Init();
                Lang.Reapply();
            };
            cbTheme.SelectedIndexChanged += delegate
            {
                int tix = Xp.MenuOrder[Math.Max(0, cbTheme.SelectedIndex)];
                Xp.SetTheme(tix);
                Settings.Set("theme", Xp.ThemeIds[tix]);
                Xp.ApplyAll();
                Invalidate(true);
            };
            tip.SetToolTip(cbTheme, "Muda o visual do programa: Vintage (Win 95), Luna (Win XP), Frutiger Aero (Win 7), Realistic (Win 10), Dark, SteamPunk, CyberPunk, GTA VI ou Matrix");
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
                Startup.Mark("janela mostrada");
                Lang.Apply(this, tip);
                Lang.StartSweeper();
                Startup.CloseSplash();
                Startup.Save();
                Instalacao.TarefasMudaram += RefreshAutoBtn;   // v1.61: a manutencao das tarefas corrigiu a de iniciar com o Windows
                RefreshAutoBtn();
                Overlay.Init();
                MemClean.Init(); ramPage.ShowHk();
                try { File.Delete(Application.ExecutablePath + ".old"); } catch (Exception) { }
                bool trayStart = false;
                foreach (string a in Environment.GetCommandLineArgs()) if (a == "--tray") trayStart = true;
                if (trayStart && tray != null && Settings.Get("tray", "1") == "1") Hide(); else ForceFront();
                StartGpuExtras();
                ramPage.LoadAsync();
                // WMI e lento: coleta a CPU em segundo plano para nao travar a janela
                // v1.66: uma excecao aqui (thread do pool) fechava o programa inteiro
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    List<string[]> rows;
                    try { rows = CpuInfo.Collect(); }
                    catch (Exception ex) { rows = new List<string[]>(); rows.Add(new string[] { "Aviso", "Falha ao ler a CPU: " + ex.Message }); }
                    try { BeginInvoke(new Action(delegate { FillCpu(rows); })); } catch (Exception) { }
                });
            };
            Startup.Mark("MainForm: páginas criadas");
            ShowPage(pgCpu);

            cmb.SelectedIndexChanged += delegate { LoadGpu(); };
            if (cmb.Items.Count > 0) cmb.SelectedIndex = PreferredGpu();   // v1.57: a dedicada primeiro
            else
            {
                Dlg.Show("Nenhuma placa de video foi detectada.\nRode como administrador e confira a pasta libs.", "BunoTunner");
            }

            timer.Interval = 1000;
            timer.Tick += delegate { try { Tick(); } catch (Exception) { } };
            timer.Start();
            FormClosing += OnClosing;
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
            if (string.IsNullOrEmpty(url)) { Dlg.Show("O link do " + nome + " ainda não foi configurado.\nEm breve!", "BunoTunner"); return; }
            try { Proc.Open(url); } catch (Exception ex) { Dlg.Show(ex.Message, "BunoTunner"); }
        }

        static readonly string[] PageNames = { "Ventoinhas", "Overclock", "Especificações da GPU", "Especificações da CPU", "Benchmark", "Memória RAM", "Afinidade", "Desinstalador", "Internet", "Discos", "Otimizações", "Placa-mãe" };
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
            h = delegate { Application.Idle -= h; Diag.Time("Abrir a página " + nm + " (1ª vez, até ficar pronta)", sw.ElapsedMilliseconds); };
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
                sensForm = new SensorForm("BunoTunner - Sensores (GPU, CPU, placa-mãe, memória, discos, ventoinhas...)", all);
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
            XpTabStrip tabs = new XpTabStrip(); tabs.Tabs = new string[] { "Clocks e limites", "Tensão da GPU" }; tabs.SetBounds(0, 0, 676, 24); p.Controls.Add(tabs);
            Panel pc = new Panel(); pc.SetBounds(0, 26, 676, 560); p.Controls.Add(pc);
            voltPanel = new VoltPanel(); voltPanel.Location = new Point(0, 26); voltPanel.Visible = false; p.Controls.Add(voltPanel);
            tabs.Changed += delegate
            {
                if (tabs.Sel == 1 && !voltPanel.EnsureAccepted(FindForm())) { tabs.Sel = 0; return; }
                pc.Visible = tabs.Sel == 0; voltPanel.Visible = tabs.Sel == 1;
                if (tabs.Sel == 1) try { voltPanel.Bind(cur); } catch (Exception) { }
            };
            XpGroup g = new XpGroup(); g.Title = "Overclock / limites"; g.SetBounds(0, 0, 676, 432);
            grpOc = g;
            Label warn = new Label();
            warn.SetBounds(14, 22, 648, 34); warn.Tag = "warn"; warn.BackColor = Xp.EditBg; warn.BorderStyle = BorderStyle.FixedSingle;
            warn.ForeColor = Xp.Text;
            warn.Text = "  AVISO: overclock pode causar travamentos e artefatos. Vá aos poucos e teste a estabilidade.\n  Vale até reiniciar ou clicar em Redefinir. Funciona em NVIDIA, AMD (Overdrive8) e Intel Arc.";
            warn.Font = Xp.Ui; g.Controls.Add(warn);

            slCore = new XpSlider(); txCore = new XpText();
            slMem = new XpSlider(); txMem = new XpText();
            slPow = new XpSlider(); txPow = new XpText();
            slTemp = new XpSlider(); txTemp = new XpText();
            OcRow(g, "Core Clock (offset)", 66, slCore, txCore, out lblUCore, out rgCore);
            OcRow(g, "Memory Clock (offset)", 118, slMem, txMem, out lblUMem, out rgMem);
            OcRow(g, "Power Limit / TDP", 170, slPow, txPow, out lblUPow, out rgPow);
            OcRow(g, "Temp Limit (alvo térmico)", 222, slTemp, txTemp, out lblUTemp, out rgTemp);

            ocLock.Clear();
            ocLock.Add(UI.Lbl(g, "Travar clock do núcleo (MHz):  min", 14, 282));
            txLockC1 = UI.Txt(g, 210, 278, 50, ""); ocLock.Add(txLockC1); ocLock.Add(UI.Lbl(g, "max", 268, 282)); txLockC2 = UI.Txt(g, 292, 278, 50, ""); ocLock.Add(txLockC2);
            ocLock.Add(UI.Btn(g, "Travar", 352, 276, 70, delegate { LockClocks(true); }));
            ocLock.Add(UI.Lbl(g, "Travar clock da memória (MHz):  min", 14, 312));
            txLockM1 = UI.Txt(g, 210, 308, 50, ""); ocLock.Add(txLockM1); ocLock.Add(UI.Lbl(g, "max", 268, 312)); txLockM2 = UI.Txt(g, 292, 308, 50, ""); ocLock.Add(txLockM2);
            ocLock.Add(UI.Btn(g, "Travar", 352, 306, 70, delegate { LockClocks(false); }));
            ocLock.Add(UI.Btn(g, "Destravar tudo", 432, 291, 110, delegate { UnlockClocks(); }));

            btnOcApply = UI.Btn(g, "Aplicar", 14, 352, 120, delegate { ApplyOc(); }); btnOcApply.Height = 28;
            btnOcReset = UI.Btn(g, "Redefinir tudo", 144, 352, 120, delegate { ResetOc(); }); btnOcReset.Height = 28;
            btnOcLink = UI.Btn(g, "Criar atalho", 274, 352, 120, delegate { CreateOcShortcut(); }); btnOcLink.Height = 28;
            tip.SetToolTip(btnOcLink, "Cria um ícone na área de trabalho que aplica estes valores de OC com um clique (sem abrir o BunoTunner). Dá para fixar na barra de tarefas e no Iniciar.");
            lblOcMsg = UI.Lbl(g, "", 14, 386, Xp.UiBold, Xp.Good);
            lblOcMsg.AutoSize = false; lblOcMsg.SetBounds(14, 386, 648, 42);
            pc.Controls.Add(g);

            XpGroup c = new XpGroup(); c.Title = "Clocks atuais e suporte desta placa"; c.SetBounds(0, 438, 676, 120);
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
            if (mn <= 0 || mx < mn) { lblOcMsg.Text = "Informe min e max válidos."; return; }
            int r = core ? Nvml.LockGpu(cur.H, (uint)mn, (uint)mx) : Nvml.LockMem(cur.H, (uint)mn, (uint)mx);
            lblOcMsg.Text = r == 0 ? "Clock travado." : "Falhou: " + Nvml.Err(r);
        }

        void UnlockClocks()
        {
            if (cur == null || !cur.Nv) return;
            int a = Nvml.UnlockGpu(cur.H), b = Nvml.UnlockMem(cur.H);
            lblOcMsg.Text = (a == 0 || b == 0) ? "Clocks destravados." : "Falhou: " + Nvml.Err(a);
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
                rg.Text = "(" + c.Min + Lang.Pick(" a ", " to ") + c.Max + ")";
            }
            else
            {
                s.Minimum = 0; s.Maximum = 1; s.Value = 0; t.Text = "-";
                rg.Text = "(indisponível)";
            }
            tip.SetToolTip(s, c.Ok ? tipText : "Indisponível: " + c.Why);
        }

        void ApplyOc()
        {
            GpuOc oc = cur == null ? null : cur.Oc;
            if (oc == null) { lblOcMsg.ForeColor = Xp.Bad; lblOcMsg.Text = "Overclock indisponível para esta GPU. " + (cur != null ? cur.OcWhy : ""); return; }
            List<string> lines = new List<string>();
            bool bad = false;
            Action<string, string> add = delegate(string k, string r) { lines.Add(k + ": " + r); if (!GpuOc.IsOk(r) && !r.StartsWith("não suportado")) bad = true; };
            if (oc.Core.Ok) { add("Core", oc.SetCore(slCore.Value)); }
            if (oc.Mem.Ok) { add("Mem", oc.SetMem(slMem.Value)); }
            if (oc.Power.Ok && slPow.Value != oc.Power.Cur) { string r = oc.SetPower(slPow.Value); if (GpuOc.IsOk(r)) oc.Power.Cur = slPow.Value; add("TDP", r); }
            if (oc.Temp.Ok && slTemp.Value != oc.Temp.Cur) { string r = oc.SetTemp(slTemp.Value); if (GpuOc.IsOk(r)) oc.Temp.Cur = slTemp.Value; add("Temp", r); }
            if (lines.Count == 0) lines.Add("Nenhum ajuste disponível nesta placa.");
            lblOcMsg.ForeColor = bad ? Xp.Bad : Xp.Good;
            lblOcMsg.Text = string.Join("\n", lines.ToArray());
        }

        XpButton btnOcLink;
        void CreateOcShortcut()
        {
            GpuOc oc = cur == null ? null : cur.Oc;
            if (oc == null) { lblOcMsg.ForeColor = Xp.Bad; lblOcMsg.Text = "Overclock indisponível para esta GPU. " + (cur != null ? cur.OcWhy : ""); return; }
            OcShortcut.Profile p = new OcShortcut.Profile();
            p.Gpu = cur.Name;
            if (oc.Core.Ok) p.Core = slCore.Value;
            if (oc.Mem.Ok) p.Mem = slMem.Value;
            if (oc.Power.Ok) p.Pow = slPow.Value;
            if (oc.Temp.Ok) p.Temp = slTemp.Value;
            string def = "OC " + Brands.Short(cur.Name, Brands.Gpu(cur.Name, "")) + (p.Core.HasValue ? " " + (p.Core.Value >= 0 ? "+" : "") + p.Core.Value : "") + (p.Mem.HasValue ? " " + (p.Mem.Value >= 0 ? "+" : "") + p.Mem.Value : "");
            string name = PromptForm.Ask(this, Lang.T("Criar atalho do OC"), Lang.T("Nome do atalho (aparece embaixo do ícone na área de trabalho):") + "\n" + p.Summary(), def);
            if (string.IsNullOrEmpty(name)) return;
            p.Name = name;
            if (!Instalacao.IsInstalled) { Instalacao.PedirInstalar(this); return; }   // v1.60: atalhos de OC so com o programa instalado
            bool ok; string r = OcShortcut.Create(p, out ok);
            lblOcMsg.ForeColor = ok ? Xp.Good : Xp.Bad; lblOcMsg.Text = r;
        }
        // pedido vindo de um atalho de OC com o programa aberto
        void OcFromShortcut()
        {
            OcShortcut.Profile p = OcShortcut.TakeRequest();
            if (p == null) return;
            Gpu g = OcShortcut.Pick(SensorHub.Gpus, p.Gpu);
            bool bad = true; string r;
            if (g == null) r = Lang.T("Nenhuma placa de vídeo com overclock disponível foi encontrada.");
            else r = OcShortcut.ApplyTo(g, p, out bad);
            if (g != null && g == cur) { try { LoadOc(); } catch (Exception) { } }
            lblOcMsg.ForeColor = bad ? Xp.Bad : Xp.Good; lblOcMsg.Text = Lang.T("Atalho") + " \"" + p.Name + "\": " + r;
            try { if (tray != null && tray.Visible) tray.ShowBalloonTip(4000, Lang.T("OC aplicado") + ": " + p.Name, r.Length > 240 ? r.Substring(0, 240) : r, bad ? ToolTipIcon.Warning : ToolTipIcon.Info); } catch (Exception) { }
        }

        void ResetOc()
        {
            GpuOc oc = cur == null ? null : cur.Oc;
            if (oc == null) return;
            string r = oc.ResetAll();
            LoadOc();
            lblOcMsg.ForeColor = GpuOc.IsOk(r) ? Xp.Good : Xp.Bad;
            lblOcMsg.Text = GpuOc.IsOk(r) ? "Valores originais restaurados." : "Redefinir: " + r;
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
                grpOc.Title = Lang.T("Overclock / limites - ") + oc.Backend;
                OcSetup(slCore, txCore, rgCore, lblUCore, oc.Core, "Offset do clock do núcleo, em MHz acima do padrão");
                OcSetup(slMem, txMem, rgMem, lblUMem, oc.Mem, "Offset do clock da memória, em MHz");
                OcSetup(slPow, txPow, rgPow, lblUPow, oc.Power, "Limite de potência (TDP)");
                OcSetup(slTemp, txTemp, rgTemp, lblUTemp, oc.Temp, "Limite de temperatura");
                List<string> info = new List<string>();
                if (!oc.Core.Ok) info.Add("Core: " + oc.Core.Why);
                else if (oc.Core.Why.Length > 0) info.Add("Core: " + oc.Core.Why);
                if (!oc.Mem.Ok) info.Add("Memória: " + oc.Mem.Why);
                else if (oc.Mem.Why.Length > 0) info.Add("Memória: " + oc.Mem.Why);
                if (!oc.Power.Ok) info.Add("TDP: " + oc.Power.Why);
                if (!oc.Temp.Ok) info.Add("Temperatura: " + oc.Temp.Why);
                if (oc.Note.Length > 0 && (!oc.Core.Ok || !oc.Mem.Ok)) info.Add(oc.Note);
                lblOcInfo.Text = info.Count == 0 ? "Esta placa expõe todos os ajustes acima. " + oc.Note : string.Join("\n", info.ToArray());
                lblOcMsg.Text = "";
            }
            else
            {
                grpOc.Title = Lang.T("Overclock / limites");
                XpSlider[] ss = { slCore, slMem, slPow, slTemp }; XpText[] tt = { txCore, txMem, txPow, txTemp }; Label[] rr = { rgCore, rgMem, rgPow, rgTemp };
                for (int i = 0; i < 4; i++) { ss[i].Enabled = tt[i].Enabled = false; ss[i].Minimum = 0; ss[i].Maximum = 1; ss[i].Value = 0; tt[i].Text = "-"; rr[i].Text = "(indisponível)"; }
                string why = cur == null ? "" : cur.OcWhy;
                lblOcInfo.Text = "Overclock indisponível para esta GPU. " + why;
                lblOcMsg.ForeColor = Xp.Bad;
                lblOcMsg.Text = "Nenhum backend de overclock para esta GPU. " + why;
            }
        }

        // ---------------- pagina de especificacoes ----------------
        Panel BuildSpecPage()
        {
            Panel p = new Panel(); p.Dock = DockStyle.Fill;
            XpGroup g = new XpGroup(); g.Title = "Especificações da GPU selecionada"; g.Dock = DockStyle.Fill; g.Padding = new Padding(10, 22, 10, 40);
            lvSpec.Dock = DockStyle.Fill; lvSpec.View = View.Details; lvSpec.FullRowSelect = true; lvSpec.GridLines = true;
            lvSpec.BackColor = Xp.EditBg; lvSpec.Font = Xp.Ui;
            lvSpec.Columns.Add("Propriedade", 250); lvSpec.Columns.Add("Valor", 380);
            g.Controls.Add(lvSpec);
            hdrGpu.Dock = DockStyle.Top; g.Controls.Add(hdrGpu);
            XpButton copy = new XpButton(); copy.Text = "Copiar tudo"; copy.SetBounds(10, 0, 110, 24);
            copy.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            g.Controls.Add(copy);
            // v1.53: botao ao lado do "Copiar tudo" abre o painel do fabricante (antes era a copia da VBIOS, removida)
            XpButton panelBtn = new XpButton(); panelBtn.Text = "Painel da GPU"; panelBtn.SetBounds(126, 0, 140, 24);
            panelBtn.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            g.Controls.Add(panelBtn);
            // v1.64: o consumo (package) da GPU fica na lista, na secao "--- Ao vivo ---" (igual a CPU), e nao mais num rotulo aqui embaixo
            lvSpec.ShowItemToolTips = true;
            g.Resize += delegate { int y = g.Height - 32; copy.Top = y; panelBtn.Top = y; };
            tip.SetToolTip(panelBtn, "Painel da GPU\nAbre o painel do fabricante da placa selecionada: Painel de Controle NVIDIA (ou NVIDIA App), AMD Software: Adrenalin Edition ou Intel Graphics Software / Arc Control.");
            panelBtn.Click += delegate
            {
                panelBtn.Enabled = false;
                GpuPanel.Open(this, cur, delegate { panelBtn.Enabled = true; });
            };
            hdrGpu.Look.Click += delegate { if (cur == null) { Dlg.Show(this, "Nenhuma GPU selecionada.", "BunoTunner"); return; } Tpu.Open(cur.Name, true, this); };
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
            else if (v.StartsWith("Ligado")) it.ForeColor = Xp.Good;
            else if (v.StartsWith("Desligado")) it.ForeColor = Xp.Bad;
            else if (v.StartsWith("Indisponível")) it.ForeColor = Xp.Dim;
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
        Label lblRamEst; bool bSemFim, bTempHit, bMarkChecked; int bFirstErr = -1, bRamTarget; double bRamPassSec; DateTime bBeat; string bNote = "";

        // um cartao por teste (grade de 2 colunas): icone que inicia/para, descricao, duracao e opcoes do teste
        static readonly int[] BenchPos = { 1, 0, 4, 2, 3 };   // posicao de cada teste (indice: 0 GPU, 1 CPU, 2 FPU, 3 RAM, 4 SSD) -> CPU, GPU, RAM, SSD, FPU
        XpGroup BenchBlock(int k, string title, string desc, string icon, string tipText, int descW = 300)
        {
            XpGroup g = new XpGroup(); g.Title = title; g.SetBounds(0, BenchPos[k] * 74, 676, 70);
            XpIconButton b = new XpIconButton(icon, 48); b.Location = new Point(12, 19); b.Badge = 1;
            int kk = k;
            b.Click += delegate { ToggleBench(kk); };
            tip.SetToolTip(b, tipText);
            g.Controls.Add(b); bBtn[k] = b;
            Label d = UI.Lbl(g, desc, 72, 20, Xp.Ui, Xp.Dim);
            d.AutoSize = false; d.SetBounds(72, 20, descW, 46);
            cbDurK[k] = Combo(g, 448, 20, 110, "30 s", "1 min", "5 min", "10 min", "Até parar"); cbDurK[k].SelectedIndex = 1; cbDurK[k].Visible = false;   // duracao removida da tela: CPU/FPU/RAM/GPU rodam 1 min, o SSD termina sozinho
            return g;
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

            XpGroup gG = BenchBlock(0, "GPU  -  render 3D (estilo FurMark)", "Janela OpenGL, Vulkan ou DirectX 12 com bola de filamentos e shader; mostra o FPS. Fechar a janela para o teste.", "gpu", "Iniciar / parar o estresse de GPU");
            UI.Lbl(gG, "API:", 384, 24);
            cbBApi = Combo(gG, 448, 20, 110, "OpenGL", "Vulkan", "DirectX 12"); { int ai; if (!int.TryParse(Settings.Get("benchApi", "0"), out ai) || ai < 0 || ai > 2) ai = 0; cbBApi.SelectedIndex = ai; }
            tip.SetToolTip(cbBApi, "API gráfica do render. Vulkan e DirectX 12 rodam em um processo separado (se o driver falhar, o BunoTunner continua aberto) e abrem na placa escolhida. O FPS só é comparável dentro da mesma API: o OpenGL costuma dar bem menos FPS que Vulkan e DirectX 12 na mesma cena.");
            UI.Lbl(gG, "Filamentos:", 384, 48);
            cbBFur = Combo(gG, 448, 44, 110, "50 mil", "100 mil", "250 mil", "500 mil", "1 milhão", "EXTREMO"); cbBFur.SelectedIndex = 2;
            tip.SetToolTip(cbBFur, "Quantidade de filamentos do render. Mais filamentos = teste mais pesado (FPS menor). EXTREMO: enche a VRAM com bilhões de filamentos e usa um shader muito pesado; passa do TDP da placa e deixa o FPS baixíssimo (de propósito).");
            UI.Lbl(gG, "Placa:", 72, 54);
            lblBGpu = UI.Lbl(gG, cur != null ? cur.Name : "-", 112, 54, Xp.UiBold, Xp.GroupText);
            lblBGpu.AutoSize = false; lblBGpu.SetBounds(112, 54, 260, 14);
            tip.SetToolTip(lblBGpu, "A placa e a escolhida la em cima. Se o OpenGL abrir em outra, o teste muda para OpenCL na escolhida.");
            p.Controls.Add(gG);

            XpGroup gC = BenchBlock(1, "CPU  -  ray tracing 3D (estilo Cinebench)", "Renderiza uma cena em todos os núcleos, bloco a bloco. Pontos = Mrays/s x 100.", "cpuimg", "Iniciar / parar o estresse de CPU");
            UI.Lbl(gC, "Threads:", 384, 48);
            cbBThr = Combo(gC, 448, 44, 110, "Todas", "Metade", "1");
            p.Controls.Add(gC);

            XpGroup gF = BenchBlock(2, "FPU  -  campo de ondas em ponto flutuante", "Cálculo de ondas com seno/cosseno em todos os núcleos; mostra GFLOPS estimado.", "fpuimg", "Iniciar / parar o estresse de FPU");
            UI.Lbl(gF, "Threads:", 384, 48);
            cbBThrF = Combo(gF, 448, 44, 110, "Todas", "Metade", "1");
            cbBThr.SelectedIndexChanged += delegate { if (cbBThrF.SelectedIndex != cbBThr.SelectedIndex) cbBThrF.SelectedIndex = cbBThr.SelectedIndex; };
            cbBThrF.SelectedIndexChanged += delegate { if (cbBThr.SelectedIndex != cbBThrF.SelectedIndex) cbBThr.SelectedIndex = cbBThrF.SelectedIndex; };
            p.Controls.Add(gF);

            XpGroup gR = BenchBlock(3, "RAM  -  escrita e leitura com verificação", "Usa o máximo de memória livre e roda uma bateria de 9 testes (endereço XOR padrão, bits caminhando, pseudoaleatório, inversão móvel, espelho AB-BA, movimento de bloco, módulo 20, retenção); qualquer diferença conta como erro.", "ram", "Iniciar / parar o estresse de RAM", 486);
            cbBRam = Combo(gR, 490, 44, 70, "25%", "50%", "70%"); cbBRam.SelectedIndex = 1; cbBRam.Visible = false;   // fixo: o teste usa o maximo possivel
            p.Controls.Add(gR);

            XpGroup gS = BenchBlock(4, "SSD  -  estilo CrystalDiskMark", "SEQ1M Q8T1, SEQ1M Q1T1, RND4K Q32T1 e RND4K Q1T1 (leitura e escrita, 3 a 5 s cada). O arquivo temporário é apagado no fim.", "health", "Iniciar / parar o estresse de SSD");
            UI.Lbl(gS, "Drive:", 384, 48);
            cbBDrive = Combo(gS, 426, 44, 62);
            FillBenchDrives();
            UI.Lbl(gS, "Tamanho:", 496, 48);
            cbBSize = Combo(gS, 556, 44, 90, "512 MB", "1 GB", "2 GB", "4 GB", "8 GB"); cbBSize.SelectedIndex = 1;
            UI.Lbl(gS, "Passadas:", 384, 24);
            cbBPass = Combo(gS, 448, 20, 110, "1", "2", "3", "5", "9"); { int pi; if (!int.TryParse(Settings.Get("benchPass", "2"), out pi) || pi < 0 || pi > 4) pi = 2; cbBPass.SelectedIndex = pi; }
            tip.SetToolTip(cbBPass, "Quantas vezes o conjunto dos 4 testes se repete. O resultado de cada teste é o melhor valor entre as passadas (como no CrystalDiskMark).");
            p.Controls.Add(gS);

            // v1.66: coluna nova x 566-664, a mesma nos 3 blocos (reaproveita os combos de duracao que estavam escondidos)
            DurCol(gG, 0, "bench.dur.gpu", "Quanto tempo o teste da GPU roda. Ao chegar no fim abre o \"Resultado do teste\". \"Sem fim\": roda até você clicar no ícone.");
            DurCol(gF, 2, "bench.dur.fpu", "Quanto tempo o teste de FPU roda. Ao chegar no fim abre o \"Resultado do teste\". \"Sem fim\": roda até você clicar no ícone.");
            UI.Lbl(gR, "Passadas:", 566, 20, Xp.UiBold);
            ComboBox cr = cbDurK[3]; cr.Items.Clear(); cr.Items.AddRange(new object[] { "1", "2", "3", "4", "Sem fim" }); cr.SetBounds(566, 36, 98, 22); cr.Visible = true;
            { int ri; if (!int.TryParse(Settings.Get("bench.pass.ram", "1"), out ri) || ri < 0 || ri > 4) ri = 1; cr.SelectedIndex = ri; }
            cr.SelectedIndexChanged += delegate { Settings.Set("bench.pass.ram", cr.SelectedIndex.ToString()); };
            tip.SetToolTip(cr, "Quantas vezes a bateria inteira de 9 testes roda (1 passada = os 9 testes em toda a memória testada). Ao terminar abre o \"Resultado do teste\".");
            lblRamEst = UI.Lbl(gR, "", 566, 57, new Font(Xp.Ui.FontFamily, 7.25f), Xp.Dim);
            UpdRamEst();

            // cartao de controle: so a seguranca. v1.68 (F3, pedido do usuario): a barra, a taxa, media/pico/temperatura/erros/tempo e a
            // linha de status sairam da tela (o "Resultado do teste" mostra tudo no fim e a janela do render mostra os numeros); por tras
            // tudo continua sendo calculado (controles fora da tela, no grupo g3)
            XpGroup gK = new XpGroup(); gK.Title = "Controle e segurança"; gK.SetBounds(0, 376, 676, 56);
            chkBSafe = UI.Opt(gK, "Parar se passar de", 12, 28, 150, false); chkBSafe.Checked = true;
            txBTemp = UI.Txt(gK, 168, 25, 40, "95");
            UI.Lbl(gK, "\u00B0C", 212, 29);
            pbBench = new XpProgress(); pbBench.SetBounds(300, 29, 364, 18);
            btnBSeq = UI.Btn(gK, "Rodar sequência (CPU, FPU, RAM, GPU)", 12, 170, 316, delegate { ToggleSeq(); });
            btnBSeq.Height = 28; btnBSeq.Visible = false;   // botao removido da tela (a logica da sequencia continua no codigo)
            tip.SetToolTip(btnBSeq, "Roda CPU, FPU, RAM e GPU um após o outro, cada um com a duração do seu bloco (o SSD fica de fora para não gerar desgaste).");
            p.Controls.Add(gK);
            BenchRestore();

            XpGroup g3 = new XpGroup(); g3.Title = "Resultado ao vivo"; g3.SetBounds(0, 380, 676, 204);
            g3.Controls.Add(pbBench);
            UI.Lbl(g3, "Taxa atual", 14, 22, Xp.UiBold);
            lblBRate = UI.Lbl(g3, "-", 14, 36, Xp.Big, Xp.GroupText);
            string[] caps = { "Media:", "Pico:", "Temperatura:", "Erros:", "Tempo:" };
            Label[] vals = new Label[5], capL = new Label[5];
            for (int i = 0; i < 5; i++)
            {
                capL[i] = UI.Lbl(g3, caps[i], 14, 68 + i * 15, Xp.UiBold);
                vals[i] = UI.Lbl(g3, "-", 100, 68 + i * 15);
            }
            lblBAvg = vals[0]; lblBPeak = vals[1]; lblBTemp = vals[2]; lblBErr = vals[3]; lblBTime = vals[4];
            lblBMsg = UI.Lbl(g3, "Clique no ícone de um teste para iniciar.", 14, 146, Xp.Ui, Xp.Dim);
            lblBMsg.AutoSize = false; lblBMsg.SetBounds(14, 146, 232, 54);
            grBench.SetBounds(252, 22, 412, 100); grBench.Window = 120;
            g3.Controls.Add(grBench);
            lvBench.SetBounds(252, 126, 412, 50); lvBench.View = View.Details; lvBench.FullRowSelect = true; lvBench.GridLines = true;
            lvBench.BackColor = Xp.EditBg; lvBench.Font = Xp.Ui;
            lvBench.Columns.Add("Teste", 38); lvBench.Columns.Add("Dur.", 38); lvBench.Columns.Add("Media", 82); lvBench.Columns.Add("Pico", 82);
            lvBench.Columns.Add("Erros", 36); lvBench.Columns.Add("T.max", 40); lvBench.Columns.Add("Estab.", 46); lvBench.Columns.Add("vs ant.", 50);
            g3.Controls.Add(lvBench);
            XpButton bCopy = UI.Btn(g3, "Copiar", 252, 178, 72, delegate { BenchCopy(); });
            XpButton bCsv = UI.Btn(g3, "Salvar CSV", 330, 178, 84, delegate { BenchCsv(); });
            XpButton bClr = UI.Btn(g3, "Limpar", 420, 178, 64, delegate { lvBench.Items.Clear(); });
            bCopy.Height = bCsv.Height = bClr.Height = 22;
            // "Resultado ao vivo" fica fora da tela (os controles continuam existindo e sendo atualizados). v1.68 (F3): a taxa, as
            // estatisticas e a linha de status tambem sairam do cartao de controle; o que o usuario precisa saber vira janela (Dlg)
            lblBRate.AutoSize = false; lblBRate.SetBounds(14, 36, 232, 30);

            tmBench.Interval = 1000;
            tmBench.Tick += delegate { try { BenchTick(); } catch (Exception) { } };
            return p;
        }

        // v1.68 (F3): o que ia so na linha de status do cartao (que saiu da tela) e o usuario precisa saber vira janela
        void BenchAviso(string m, bool aviso)
        {
            lblBMsg.Text = m;
            Dlg.Show(this, m, "BunoTunner - Benchmark", MessageBoxButtons.OK, aviso ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        }
        // durante o teste (timer do Benchmark): a janela abre depois de sair do Tick, com a troca para OpenCL ja feita
        void BenchAvisoDepois(string m)
        {
            try { BeginInvoke(new Action(delegate { Dlg.Show(rf != null && !rf.IsDisposed ? (IWin32Window)rf : this, m, "BunoTunner - Benchmark", MessageBoxButtons.OK, MessageBoxIcon.Information); })); } catch (Exception) { }
        }

        void ToggleSeq()
        {
            if (bRunning) { StopBench("Interrompido pelo usuário."); return; }
            bQueue = new Queue<int>(new int[] { 1, 2, 3, 0 }); bSeqRun = true;
            ToggleBench(-1);
        }

        bool bGlChecked; Label lblBGpu;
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
            sb.AppendLine(string.Join(sep, new string[] { "Teste", "Duração", "Media", "Pico", "Erros", "Temp max", "Estabilidade", "Variação" }));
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
            if (lvBench.Items.Count == 0) { lblBMsg.Text = "Nenhum resultado para copiar ainda."; return; }
            try { Clipboard.SetText(BenchText("\t")); lblBMsg.Text = "Resultados copiados."; } catch (Exception) { }
        }
        void BenchCsv()
        {
            if (lvBench.Items.Count == 0) { lblBMsg.Text = "Nenhum resultado para salvar ainda."; return; }
            using (SaveFileDialog sd = new SaveFileDialog())
            {
                sd.Filter = "CSV|*.csv"; sd.FileName = "benchmark_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".csv";
                if (sd.ShowDialog(this) != DialogResult.OK) return;
                try { File.WriteAllText(sd.FileName, BenchText(";"), new UTF8Encoding(true)); lblBMsg.Text = "Salvo em " + sd.FileName; }
                catch (Exception ex) { lblBMsg.Text = "Falha ao salvar: " + ex.Message; BenchAviso(lblBMsg.Text, true); }
            }
        }

        void BenchLock(bool run)
        {
            for (int i = 0; i < 5; i++) { bBtn[i].Enabled = !run || i == bKind; cbDurK[i].Enabled = !run; }
            cbBThrF.Enabled = !run; cbBThr.Enabled = !run; cbBFur.Enabled = !run; cbBApi.Enabled = !run; cbBRam.Enabled = !run; cbBDrive.Enabled = !run; cbBSize.Enabled = !run; cbBPass.Enabled = !run;
        }

        void ToggleBench(int pick)
        {
            if (bRunning) { StopBench("Interrompido pelo usuário."); return; }
            if (pick < 0)
            {
                if (!bSeqRun || bQueue.Count == 0) { bSeqRun = false; return; }
                pick = bQueue.Dequeue();
            }
            else bSeqRun = false;
            if (Bench.Alive) { BenchAviso("Finalizando o teste anterior... tente de novo em um instante.", false); return; }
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
                if (drive == null) { BenchAviso("Nenhum drive disponível para o teste de SSD.", true); return; }
            }
            BenchSave(kind); bGlChecked = false;
            string gname = cur != null ? cur.Name : null; Bench.GpuName = gname ?? "";
            bExt = kind <= 2; bU = BUnit[kind]; bSc = BScale[kind];
            if (kind == 0) { bU = "FPS"; bSc = 1.0; }
            bFallback = delegate { Bench.Start(kind, thr, ramPct, drive, mb, gname); };
            if (bExt)
            {
                Bench.Stop = false; Th.Interlocked.Exchange(ref Bench.Counter, 0); Th.Interlocked.Exchange(ref Bench.Errors, 0); Bench.Extra = ""; Bench.Fail = null;
            }
            else Bench.Start(kind, thr, ramPct, drive, mb, gname);
            bKind = kind; bRunning = true; bStart = DateTime.UtcNow; bLastT = bStart; bLast = 0;
            bSum = 0; bSq = 0; bPeak = 0; bTempMax = 0; bN = 0; bRateNow = null; bTempNow = null;
            bFirstErr = -1; bTempHit = false; bRamPassSec = 0; bNote = ""; bMsgSet = null; bBeat = DateTime.UtcNow;
            // v1.66 (N1): erros de hardware do Windows so durante o teste + marcador para o aviso de "o PC reiniciou durante o teste"
            try { Whea.Start(); } catch (Exception) { }
            try { BenchMarker.Set(BName[kind]); } catch (Exception) { }
            if (kind == 3) { int[] tp = Bench.RamThreadPasses; bRamEstSec = Bench.RamTotal > 0 ? RamPassSec(Bench.RamTotal, tp != null ? Math.Max(1, tp.Length) : 1) : 0; }

            bsnRate = new Sn(); bsnRate.Group = "Benchmark"; bsnRate.Name = "Taxa (" + bU + ")"; bsnRate.Type = "Data"; bsnRate.Get = delegate { return bRateNow; };
            bsnTemp = new Sn(); bsnTemp.Group = "Benchmark"; bsnTemp.Name = "Temperatura"; bsnTemp.Type = "Temperature"; bsnTemp.Get = delegate { return bTempNow; };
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
                rf.FormClosed += delegate { rf = null; if (bRunning) StopBench("Janela de render fechada: teste interrompido."); };
                rf.Show(this);
            }
            catch { rf = null; }
            bBtn[kind].Badge = 2; bBtn[kind].Invalidate(); btnBSeq.Text = "Parar tudo";
            pbBench.Marquee = bSemFim; pbBench.Value = 0;   // v1.66: com ponto final a barra anda pelo tempo/passadas
            lblBMsg.Text = "Rodando...";
            tmBench.Start();
        }

        float? BenchTemp(int kind)
        {
            if (kind == 0)
            {
                int? t = cur == null ? null : cur.Temp();
                return t.HasValue ? (float?)t.Value : null;
            }
            string pre = kind == 4 ? "Armazenamento" : "Processador";
            string[] names = kind == 4 ? new string[] { "" } : new string[] { "Package", "Tdie", "Tctl", "Core Max", "Core", "" };
            foreach (string nm in names)
                foreach (Sn s in SensorHub.PcSensors)
                    if (s.Group.StartsWith(pre) && s.Type == "Temperature" && s.IsRealTemp && s.Last.HasValue && s.Name.IndexOf(nm, StringComparison.OrdinalIgnoreCase) >= 0)
                        return s.Last;
            return null;
        }

        void BenchTick()
        {
            if (!bRunning) return;
            if (bExt && bKind == 0 && !bGlChecked && rf != null && rf.Gl is GlCanvas && rf.Gl.State == 1 && rf.Gl.Renderer.Length > 0)
            {
                bGlChecked = true;
                string want = cur != null ? cur.Name : null;
                if (want != null && cmb.Items.Count > 1 && !Bench.GpuNameMatch(rf.Gl.Renderer, want))
                {
                    // o Windows escolhe a placa do OpenGL; para respeitar a placa selecionada, usa o OpenCL nela
                    string got = rf.Gl.Renderer;
                    rf.Gl.StopRender();
                    bExt = false; bU = BUnit[0]; bSc = BScale[0]; bLast = 0; bLastT = DateTime.UtcNow;
                    if (rf.Cv != null) rf.Cv.Unit = bU;
                    lblBMsg.Text = "O OpenGL abriu na placa '" + got + "', diferente da selecionada ('" + want + "'): usando o teste OpenCL na placa selecionada."; bNote = lblBMsg.Text;
                    bFallback();
                    BenchAvisoDepois(bNote);
                    return;
                }
            }
            if (bExt && bKind == 0 && rf != null && rf.Gl != null && rf.Gl.State == 2)
            {
                bExt = false; bU = BUnit[0]; bSc = BScale[0]; bLast = 0; bLastT = DateTime.UtcNow;
                if (rf.Cv != null) rf.Cv.Unit = bU;
                lblBMsg.Text = rf.Gl.ApiName + " " + Lang.T("indisponível") + " (" + rf.Gl.Error + "): " + Lang.T("usando o teste OpenCL."); bNote = lblBMsg.Text;
                bFallback();
                BenchAvisoDepois(bNote);
                return;
            }
            DateTime now = DateTime.UtcNow;
            double dt = (now - bLastT).TotalSeconds;
            if (dt < 0.5) return;
            double elapsed = (now - bStart).TotalSeconds;
            long c = Th.Interlocked.Read(ref Bench.Counter);
            double rate = (c - bLast) / dt * bSc;
            bLast = c; bLastT = now;
            float? t = BenchTemp(bKind);
            bRateNow = (float)rate; bTempNow = t;
            bsnRate.Poll(); bsnTemp.Poll();
            foreach (Series se in grBench.Items)
            {
                if (!se.Sn.Last.HasValue) continue;
                se.V.Add(se.Sn.Last.Value);
                if (se.V.Count > XpGraph.Store) se.V.RemoveAt(0);
            }
            grBench.Invalidate();
            if (elapsed > 1.5) { bSum += rate; bSq += rate * rate; bN++; if (rate > bPeak) bPeak = rate; }

            string u = bU;
            long errs = Th.Interlocked.Read(ref Bench.Errors);
            if (rf != null && !rf.IsDisposed)
            {
                rf.Text = "BunoTunner - " + BName[bKind] + ": " + rate.ToString("0.0") + " " + bU + " (Esc fecha e para)"; rf.Invalidate(new Rectangle(0, 0, rf.Width, 32));
                rf.Cv.Rate = rate; rf.Cv.Temp = t.HasValue ? t.Value : double.NaN; rf.Cv.Elapsed = elapsed; rf.Cv.Errors = errs; rf.Cv.Extra = Bench.Extra;
            }
            SetRate(rate.ToString("0.0") + " " + u);
            lblBAvg.Text = bN > 0 ? (bSum / bN).ToString("0.0") + " " + u : "-";
            lblBPeak.Text = bPeak.ToString("0.0") + " " + u;
            if (t.HasValue) { bTempMax = Math.Max(bTempMax, t.Value); lblBTemp.Text = t.Value.ToString("0") + " \u00B0C  (max " + bTempMax.ToString("0") + ")"; }
            else lblBTemp.Text = "-";
            // v1.66: "Erros: 0 no calculo | 0 do Windows (WHEA)" (sem leitura do log do Windows = so o calculo)
            if (errs > 0 && bFirstErr < 0) bFirstErr = (int)elapsed;
            bool wok = Whea.Ok; int wn = wok ? Whea.Count : 0;
            string et = errs + " no cálculo" + (wok ? "  |  " + wn + " do Windows (WHEA)" : "");
            if (lblBErr.Tag as string != et) { lblBErr.Tag = et; lblBErr.Text = et; }
            lblBErr.ForeColor = errs > 0 || wn > 0 ? Xp.Bad : Xp.Text;
            int es = (int)elapsed;
            if (bKind == 3 && bRamPassSec <= 0 && Bench.RamCycle >= 1)
            {
                // 1a passada completa: o "≈ N min cada" passa a usar o tempo real (e fica guardado para a proxima estimativa)
                bRamPassSec = elapsed; SaveRamRate(bRamPassSec);
                lblRamEst.Text = "≈ " + Math.Max(1, (int)Math.Round(bRamPassSec / 60)) + " min cada";
            }
            string tt = BenchTime(es);
            if (lblBTime.Tag as string != tt) { lblBTime.Tag = tt; lblBTime.Text = tt; }
            if ((DateTime.UtcNow - bBeat).TotalSeconds >= 60) { bBeat = DateTime.UtcNow; try { BenchMarker.Beat(); } catch (Exception) { } }
            string ex = Bench.Extra;
            BenchStatus(!string.IsNullOrEmpty(ex) ? ex : (bNote.Length > 0 ? bNote : null));
            if (bKind == 4) pbBench.Value = Math.Max(0, Math.Min(100, Bench.SsdProg)); else if (bKind == 1) pbBench.Value = rf != null && rf.Cv != null ? Math.Max(0, Math.Min(100, rf.Cv.Progress)) : 0; else if (bDurSec > 0) pbBench.Value = (int)(100 * elapsed / bDurSec);
            else if (bKind == 3 && bRamTarget > 0) pbBench.Value = (int)(100 * Math.Min(1.0, (Bench.RamCycle * 9 + Bench.RamTest) / (9.0 * bRamTarget))); else pbBench.Step();

            if (bKind == 1 && rf != null && rf.Cv != null && rf.Cv.LastPassSec > 0) { bCpuTime = rf.Cv.LastPassSec; StopBench("Concluído."); return; }
            if (Bench.Fail != null) { StopBench("Falhou: " + Bench.Fail); return; }
            if (chkBSafe.Checked && t.HasValue && t.Value >= UI.Int(txBTemp, 95)) { bTempHit = true; StopBench("Parado por segurança: temperatura de " + t.Value.ToString("0") + " \u00B0C."); return; }
            if (bDurSec > 0 && elapsed >= bDurSec) { StopBench("Concluído."); return; }
            if (elapsed > 3 && !bExt && !Bench.Alive) { StopBench((bKind == 4 && Bench.SsdDone) || (bKind == 3 && bRamTarget > 0 && Bench.RamPassesDone >= bRamTarget) ? "Concluído." : "Teste finalizado."); return; }
        }

        string BenchDelta()
        {
            if (bN < 1) return "-";
            double avg = bSum / bN;
            foreach (ListViewItem x in lvBench.Items)
                if (x.SubItems[0].Text == BName[bKind] && x.Tag is double)
                {
                    double pv = (double)x.Tag;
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

        void StopBench(string msg)
        {
            bool wasRun = bRunning;
            bool okEnd = msg.StartsWith("Conclu");
            if (!okEnd && bSeqRun) { bSeqRun = false; bQueue.Clear(); msg += " (sequência cancelada)"; }
            Bench.Stop = true; bRunning = false; tmBench.Stop();
            try { if (rf != null && !rf.IsDisposed) rf.Close(); } catch { }
            rf = null;
            BenchLock(false);
            for (int bi = 0; bi < 5; bi++) { bBtn[bi].Badge = 1; bBtn[bi].Invalidate(); }
            btnBSeq.Text = bSeqRun && okEnd && bQueue.Count > 0 ? "Parar tudo" : "Rodar sequência (CPU, FPU, RAM, GPU)";
            pbBench.Marquee = false;
            double el = (DateTime.UtcNow - bStart).TotalSeconds;
            long errs = Th.Interlocked.Read(ref Bench.Errors);
            string u = bU;
            ListViewItem it = new ListViewItem(new string[] {
                BName[bKind], ((int)el) + " s",
                bN > 0 ? (bSum / bN).ToString("0.0") + " " + u : "-", bPeak.ToString("0.0") + " " + u,
                errs.ToString(), bTempMax > 0 ? bTempMax.ToString("0") : "-", BenchStab(), BenchDelta() });
            if (errs > 0) it.ForeColor = Xp.Bad;
            it.Tag = bN > 0 ? bSum / bN : 0.0;
            lvBench.Items.Insert(0, it);
            if (wasRun && msg.StartsWith("Conclu")) { try { System.Media.SystemSounds.Asterisk.Play(); } catch (Exception) { } }
            if (bKind == 1 && bN > 0) msg += "  Pontos CPU: " + (bSum / bN * 100).ToString("0") + " pts (" + (cbBThr.SelectedIndex == 2 ? "1 thread" : "multi") + ").";
            if (okEnd && bSeqRun)
            {
                if (bQueue.Count > 0)
                {
                    Timer nt = new Timer(); nt.Interval = 2500;
                    nt.Tick += delegate { nt.Stop(); nt.Dispose(); if (bSeqRun && !bRunning) ToggleBench(-1); };
                    nt.Start(); msg += "  Próximo teste em instantes...";
                }
                else { bSeqRun = false; msg += "  Sequência concluída."; }
            }
            string endMsg = msg + (errs > 0 ? "  ATENÇÃO: " + errs + " erro(s) de cálculo/verificação - sistema instável!" : "");
            lblBMsg.Text = endMsg; bMsgSet = null;
            // v1.66 (N1/N3): o "Resultado do teste" substitui as janelas de resultado da CPU e do SSD (a tabela do SSD continua num botao).
            // A ultima leitura dos erros WHEA roda fora da tela; depois abre a janela
            try { Whea.Stop(); } catch (Exception) { }
            try { BenchMarker.Clear(); } catch (Exception) { }
            if (bKind == 3 && Bench.RamPassesDone >= 1) { double pp = el / Bench.RamPassesDone; SaveRamRate(pp); lblRamEst.Text = "≈ " + Math.Max(1, (int)Math.Round(pp / 60)) + " min cada"; }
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
            UI.Lbl(g, "Duração:", 566, 21, Xp.UiBold);
            ComboBox c = cbDurK[k]; c.Items.Clear(); c.Items.AddRange(new object[] { "5 min", "10 min", "15 min", "30 min", "1 hora", "Sem fim" });
            c.SetBounds(566, 38, 98, 22); c.Visible = true;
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
                lblRamEst.Text = tot <= 0 ? "" : "≈ " + Math.Max(1, (int)Math.Round(RamPassSec(tot, th) / 60)) + " min cada";
            }
            catch (Exception) { lblRamEst.Text = ""; }
        }
        string BenchTime(int es)
        {
            string t = BenchResultForm.Mmss(es);
            if (bDurSec > 0) return t + " / " + BenchResultForm.Mmss(bDurSec) + "   (restam " + BenchResultForm.Mmss(bDurSec - es) + ")";
            if (bKind == 3 && bRamTarget > 0)
            {
                int done = Bench.RamPassesDone, cur = Math.Min(bRamTarget, done + 1);
                double per = done > 0 ? es / (double)done : (bRamPassSec > 0 ? bRamPassSec : bRamEstSec);
                return t + "   (passada " + cur + "/" + bRamTarget + (per > 0 ? ", restam ≈ " + BenchResultForm.Mmss((int)Math.Max(0, per * bRamTarget - es)) : "") + ")";
            }
            return t;
        }
        string EndHint()
        {
            if (bKind == 1) return "Ao terminar o render abre o \"Resultado do teste\".";
            if (bKind == 4) return "Ao terminar os testes abre o \"Resultado do teste\"; clique no ícone para parar antes.";
            if (bSemFim) return "Sem fim: clique no ícone para parar e ver o \"Resultado do teste\".";
            if (bKind == 3) return "Ao terminar " + bRamTarget + " passada(s) abre o \"Resultado do teste\"; clique no ícone para parar antes.";
            return "Ao chegar em " + BenchResultForm.Mmss(bDurSec) + " abre o \"Resultado do teste\"; clique no ícone para parar antes.";
        }
        // linha de status do cartao de controle: o que o teste informa + quando ele termina (so o texto do teste se nao couber em 2 linhas)
        void BenchStatus(string b)
        {
            string h = EndHint();
            string t = b == null ? BName[bKind] + " rodando...  " + h : b.TrimEnd() + (b.TrimEnd().EndsWith(".") ? "" : ".") + "  " + h;
            if (b != null)
                try { if (TextRenderer.MeasureText(Lang.T(t), lblBMsg.Font, new Size(lblBMsg.Width, 2000), TextFormatFlags.WordBreak).Height > lblBMsg.Height + 2) t = b; } catch (Exception) { }
            if (t != bMsgSet) { bMsgSet = t; lblBMsg.Text = t; }
        }
        BenchResult MakeResult(string msg, double el, long errs, bool okEnd)
        {
            BenchResult r = new BenchResult();
            r.Kind = bKind; r.Name = BName[bKind]; r.ElapsedSec = (int)el; r.TargetSec = bDurSec; r.SemFim = bSemFim;
            bool fail = msg.StartsWith("Falhou");
            if (bTempHit) r.State = 2;
            else if (fail) { r.State = 3; r.Why = msg.Length > 8 ? Lang.T(msg.Substring(8)) : ""; }
            else if (okEnd || bSemFim) r.State = 0;
            else r.State = 1;
            string u = bU, avg = bN > 0 ? (bSum / bN).ToString("0.0") : "-", pk = bPeak.ToString("0.0");
            string thr = Lang.T(cbBThr.SelectedIndex == 2 ? "1 thread" : cbBThr.SelectedIndex == 1 ? "metade das threads" : "todas as threads");
            switch (bKind)
            {
                case 0:
                    {
                        string fur = cbBFur.SelectedItem as string ?? "";
                        r.Config = (bExt ? (cbBApi.SelectedItem as string ?? "") : "OpenCL") + "  -  " + (fur == "EXTREMO" ? "EXTREMO" : Lang.T(fur) + " " + Lang.T("filamentos"));
                        r.RateCap = Lang.T(u == "FPS" ? "FPS médio / pico:" : "Desempenho médio / pico:");
                        break;
                    }
                case 1:
                    r.Config = thr; r.RateCap = Lang.T("Desempenho médio / pico:");
                    if (bN > 0) r.Extra.Add(new string[] { Lang.T("Pontuação:"), (bSum / bN * 100).ToString("0") + " pts (" + (cbBThr.SelectedIndex == 2 ? "1 thread" : "multi") + ")" });
                    if (bCpuTime > 0) r.Extra.Add(new string[] { Lang.T("Render:"), Lang.Pick("concluído em ", "finished in ") + bCpuTime.ToString("0.0") + " s" });
                    break;
                case 2: r.Config = thr; r.RateCap = Lang.T("Desempenho médio / pico:"); break;
                case 3:
                    {
                        int[] tp = Bench.RamThreadPasses; int th = tp != null ? tp.Length : 0;
                        r.Config = Lang.Pick((Bench.RamTotal / 1073741824.0).ToString("0.0") + " GB em " + th + " thread(s)", (Bench.RamTotal / 1073741824.0).ToString("0.0") + " GB on " + th + " thread(s)");
                        r.Passes = bRamTarget; r.PassesDone = Math.Min(Math.Max(0, Bench.RamPassesDone), bRamTarget > 0 ? bRamTarget : int.MaxValue);
                        if (bRamTarget == 0) r.Extra.Add(new string[] { Lang.T("Passadas completas:"), Bench.RamPassesDone.ToString() });
                        r.RateCap = Lang.T("Velocidade média / pico:");
                        r.Extra.Add(new string[] { Lang.T("Memória verificada:"), (System.Threading.Interlocked.Read(ref Bench.RamChecked) / 1073741824.0).ToString("0.0") + " GB" });
                        break;
                    }
                case 4:
                    {
                        string drv = cbBDrive.SelectedItem as string ?? "?";
                        r.Config = "drive " + drv.TrimEnd('\\') + "  -  " + Lang.T(cbBSize.SelectedItem as string ?? "") + "  -  " + Bench.SsdPasses + " " + Lang.T("passada(s)");
                        for (int k = 0; k < 4; k++)
                            if (Bench.SsdMbs[k * 2] > 0 || Bench.SsdMbs[k * 2 + 1] > 0)
                                r.Extra.Add(new string[] { Bench.SsdNames[k] + ":", Bench.SsdMbs[k * 2].ToString("0") + " / " + Bench.SsdMbs[k * 2 + 1].ToString("0") + " MB/s  (" + Lang.Pick("leitura / escrita", "read / write") + ")" });
                        if (Bench.SsdDone) { r.SsdDrive = drv; r.SsdMb = Bench.SsdMb; }
                        break;
                    }
            }
            if (bKind != 4 && bN > 0) r.RateVal = avg + " " + u + "  /  " + pk + " " + u;
            if (bKind <= 2 && bN >= 3)
            {
                double m = bSum / bN, sd = Math.Sqrt(Math.Max(0, bSq / bN - m * m));
                if (m > 0) { double vr = 100 * sd / m; r.Variation = vr.ToString("0.0") + " %"; r.VarWarn = vr >= 10; }
            }
            r.TempCap = Lang.T(bKind == 0 ? "Temperatura máxima da GPU:" : bKind == 4 ? "Temperatura máxima do disco:" : "Temperatura máxima da CPU:");
            r.TempRead = bTempMax > 0; r.TempMax = bTempMax; r.SafeOn = chkBSafe.Checked; r.TempLimit = UI.Int(txBTemp, 95); r.TempHit = bTempHit;
            r.CalcErrors = errs; r.FirstErrSec = bFirstErr; r.VerifyErrors = bKind == 3 || bKind == 4;
            return r;
        }
        void BenchEnd(BenchResult r, string endMsg)
        {
            // N1: "Passou: 0 erros de hardware do Windows" ou "o calculo passou, mas o Windows registrou N erro(s)..."
            if (r.WheaOk)
            {
                if (r.WheaCount > 0)
                    endMsg += r.CalcErrors == 0 ? Lang.Pick("  O cálculo passou, mas o Windows registrou " + r.WheaSummary + " durante o teste: instável.", "  The calculation passed, but Windows logged " + r.WheaSummary + " during the test: unstable.")
                                                : Lang.Pick("  O Windows também registrou " + r.WheaSummary + ".", "  Windows also logged " + r.WheaSummary + ".");
                else if (r.State == 0 && r.CalcErrors == 0) endMsg += "  " + Lang.T("Passou: 0 erros de hardware do Windows.");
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
            XpGroup g = new XpGroup(); g.Title = "Especificações da CPU"; g.Dock = DockStyle.Fill; g.Padding = new Padding(10, 22, 10, 40);
            lvCpu.Dock = DockStyle.Fill; lvCpu.View = View.Details; lvCpu.FullRowSelect = true; lvCpu.GridLines = true;
            lvCpu.BackColor = Xp.EditBg; lvCpu.Font = Xp.Ui;
            lvCpu.Columns.Add("Propriedade", 250); lvCpu.Columns.Add("Valor", 380);
            lvCpu.Items.Add(new ListViewItem(new string[] { "Lendo informações da CPU...", "" }));
            g.Controls.Add(lvCpu);
            hdrCpu.Dock = DockStyle.Top; g.Controls.Add(hdrCpu);   // fabricante, nome, principais informacoes, logotipo e LookUp
            hdrCpu.Set(Brands.Cpu(CpuId.Vendor, CpuNameStr()), Brands.Short(CpuNameStr(), Brands.Cpu(CpuId.Vendor, CpuNameStr())), null);
            XpButton copy = new XpButton(); copy.Text = "Copiar tudo"; copy.SetBounds(10, 0, 110, 24);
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
            string cn = CpuNameStr(), cb = Brands.Cpu(BrandHeader.Val(rows, "Fabricante"), cn);
            List<string[]> ci = new List<string[]>();
            string nc = BrandHeader.Val(rows, "Núcleos físicos"), nt = BrandHeader.Val(rows, "Threads (processadores lógicos)");
            if (nc.Length > 0) ci.Add(new string[] { "Núcleos / threads", nc + (nt.Length > 0 ? " / " + nt : "") });
            ci.AddRange(BrandHeader.Pick(rows, "Clock base", "Clock base", "Cache L2", "Cache L2", "Cache L3", "Cache L3", "Soquete", "Soquete", "Arquitetura", "Arquitetura"));
            hdrCpu.Set(cb, Brands.Short(cn, cb), ci);
            lvCpu.BeginUpdate();
            lvCpu.Items.Clear(); cpuLive.Clear();
            foreach (string[] r in rows) AddSpec(lvCpu, r);
            ListViewItem sep = new ListViewItem(new string[] { "--- Ao vivo ---", "" });
            sep.ForeColor = Xp.GroupText;
            lvCpu.Items.Add(sep);
            string[] live = { "Uso total", "Temperatura", "Consumo do pacote", "Clock médio dos núcleos", "Leitura dos sensores da CPU" };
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
                    if (s.Group.StartsWith("Processador") && s.Type == type && (type != "Temperature" || s.IsRealTemp) && s.Last.HasValue && s.Name.IndexOf(nm, StringComparison.OrdinalIgnoreCase) >= 0)
                        return s.Fmt(s.Last);
            return "-";
        }

        string CpuDiag()
        {
            bool drv = false, acpi = false;
            foreach (Sn s in SensorHub.PcSensors)
                if (s.Group.StartsWith("Processador") && s.Type == "Temperature" && s.Seen)
                {
                    if (s.Group.Contains("Zona térmica")) acpi = true; else drv = true;
                }
            if (drv) return "Ok - driver de sensores funcionando";
            if (acpi) return "Driver SEM leitura da CPU (Integridade de memória/Defender?) - usando zona térmica do Windows";
            return "Sem leitura de temperatura - veja o LEIA-ME (driver bloqueado?)";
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
                if (s.Group.StartsWith("Processador") && s.Type == "Clock" && s.Name.StartsWith("Core #") && s.Last.HasValue) { sum += s.Last.Value; cnt++; }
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
            gpuLiveSep = new ListViewItem(new string[] { "--- Ao vivo ---", "" }); gpuLiveSep.ForeColor = Xp.GroupText; lvSpec.Items.Add(gpuLiveSep);
            gpuPkgItem = new ListViewItem(new string[] { "Consumo do pacote", "-" }); lvSpec.Items.Add(gpuPkgItem);
            UpdateGpuPkg(cur);
            string gb = Brands.Gpu(cur.Name, ""); if (gb.Length == 0 && cur.Vendor != "Outro") gb = cur.Vendor ?? "";
            hdrGpu.Set(gb, Brands.Short(cur.Name, gb), BrandHeader.Pick(specs, "Memória de video (VRAM)", "VRAM", "Arquitetura", "Arquitetura", "Núcleos CUDA", "Núcleos CUDA",
                "Driver NVIDIA", "Driver", "Driver (registro)", "Driver", "Barramento da memória", "Barramento", "PCIe (máximo da placa)", "PCIe", "Limite de potência padrão", "TDP padrão"));
            if (IsHandleCreated) StartGpuExtras();
        }

        // ---------------- loop de 1 segundo ----------------
        void Tick()
        {
            string at = SensorHub.AlertText;
            if (at != null) { if (status.Text != at) status.Text = at; status.ForeColor = Xp.Bad; }
            else { if (status.Text != statusText) status.Text = statusText; status.ForeColor = Xp.Text; }
            if (pgCpu.Visible) UpdateCpuLive();
            fanPage.Tick(pgFan.Visible);
            Gpu g = cur; if (g == null) return;
            if (pgSpec.Visible) UpdateGpuPkg(g);   // v1.57
            if (pgOc.Visible)
            {
                float? clk = g.Clk(0, "Core"), sm = g.Clk(1, "Shader"), mem = g.Clk(2, "Memory"), vid = g.Clk(3, "Video");
                lblClocks.Text = "Núcleo: " + (clk.HasValue ? clk.Value.ToString("0") : "-") + " MHz     SM: " + (sm.HasValue ? sm.Value.ToString("0") : "-") +
                    " MHz     Memória: " + (mem.HasValue ? mem.Value.ToString("0") : "-") + " MHz     Video: " + (vid.HasValue ? vid.Value.ToString("0") : "-") + " MHz";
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
                if (pl.HasValue && Nvml.PowerSane(pl.Value)) lim = " / " + (pl.Value / 1000f).ToString("0") + " W (" + (w.Value * 100000f / pl.Value).ToString("0") + Lang.Pick("% do limite)", "% of the limit)");
            }
            string t = w.HasValue ? w.Value.ToString("0.0") + " W" + lim : "-";
            if (it.SubItems[1].Text != t) it.SubItems[1].Text = t;
            string tt = Lang.Pick("Consumo da GPU agora. Atualiza a cada segundo. NVIDIA: placa inteira (NVML). AMD e Intel: sensor \"Package\" do LibreHardwareMonitor.",
                "GPU power now. Updates every second. NVIDIA: whole card (NVML). AMD and Intel: LibreHardwareMonitor's \"Package\" sensor.") + (string.IsNullOrEmpty(src) ? "" : " (" + src + ")");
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
            status.Text = Lang.T("Atualizando tudo...");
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
            done.Tick += delegate { done.Stop(); done.Dispose(); refBusy = false; bRef.Enabled = true; status.Text = statusText; };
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
        void SetStatus(string s) { try { BeginInvoke(new Action(delegate { status.Text = s; })); } catch (Exception) { } }
        void CheckUpdate()
        {
            if (updBusy) return;
            updBusy = true; bUpd.Enabled = false;
            string oldStatus = status.Text;
            status.Text = Lang.T("Procurando atualizações...");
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
                    if (tag == null || url == null) err = "A versão mais recente não foi encontrada.";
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
            status.Text = oldStatus; updBusy = false; bUpd.Enabled = true;
            if (err != null) { Dlg.Show(this, "Não foi possível verificar atualizações:\n" + err, "BunoTunner", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            if (VerOf(tag) <= VerOf(Xp.Version)) { Dlg.Show(this, "Você já está na versão mais recente (" + Xp.Version + ").", "BunoTunner", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            if (Dlg.Show(this, "Nova versão disponível: " + tag + " (atual: " + Xp.Version + ").\n\nDeseja baixar e atualizar agora?", "BunoTunner", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            updBusy = true; bUpd.Enabled = false;
            string cur = Application.ExecutablePath, tmp = cur + ".new";
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string e2 = null;
                try
                {
                    // v1.59: sem o SHA-256 publicado pelo GitHub nao da para conferir o arquivo: nao atualiza
                    if (sha == null) throw new Exception("O GitHub não informou o SHA-256 do arquivo, então não dá para conferir se ele chegou inteiro e é o original. Por segurança a atualização não foi feita; baixe pela página de versões do projeto.");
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
                            if (pct != lastPct) { lastPct = pct; SetStatus(Lang.T("Baixando atualização...") + " " + pct + "%"); }
                        }
                    }
                    FileInfo fi = new FileInfo(tmp);
                    byte[] head = new byte[2];
                    using (FileStream hs = File.OpenRead(tmp)) hs.Read(head, 0, 2);
                    if (fi.Length < 500000 || head[0] != 'M' || head[1] != 'Z') throw new Exception("O arquivo baixado e inválido.");
                    if (sha != null)
                    {
                        string h;
                        using (System.Security.Cryptography.SHA256 sh = System.Security.Cryptography.SHA256.Create())
                        using (FileStream hs = File.OpenRead(tmp)) h = BitConverter.ToString(sh.ComputeHash(hs)).Replace("-", "").ToLower();
                        if (h != sha.ToLower()) throw new Exception("O SHA-256 do arquivo baixado não confere com o publicado no GitHub; o arquivo foi descartado.");
                    }
                }
                catch (Exception ex) { e2 = ex.Message; Net.Close(ex); try { File.Delete(tmp); } catch (Exception) { } }
                try { BeginInvoke(new Action(delegate { UpdateDone(e2, tag, cur, tmp, sha != null, oldStatus); })); } catch (Exception) { }
            });
        }
        void UpdateDone(string err, string tag, string cur, string tmp, bool hashOk, string oldStatus)
        {
            status.Text = oldStatus; updBusy = false; bUpd.Enabled = true;
            if (err != null) { Dlg.Show(this, "Falha ao baixar a atualização:\n" + err, "BunoTunner", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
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
                Dlg.Show(this, "A nova versão foi baixada, mas não foi possível substituir o arquivo atual.\nEla foi salva em:\n" + alt, "BunoTunner", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (Dlg.Show(this, "Atualizado para " + tag + (hashOk ? " (SHA-256 conferido)." : ".") + "\n\nReiniciar o BunoTunner agora?", "BunoTunner", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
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
            tip.SetToolTip(bWin, on ? "Iniciar com o Windows: LIGADO\nClique para desligar." : "Iniciar com o Windows: desligado\nClique para ligar (abre na bandeja ao entrar no Windows).");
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
                        if (!ok) Dlg.Show(this, "Não foi possível alterar a inicialização com o Windows:\n" + err, "BunoTunner", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        else if (outra != null)
                            MessageBox.Show(this, Lang.Pick(
                                "Atenção: o BunoTunner está rodando como administrador com a conta \"" + outra[0] + "\", diferente da conta aberta no Windows (\"" + outra[1] + "\").\n\n" +
                                "A tarefa de iniciar com o Windows ficou para a conta \"" + outra[0] + "\": ela só abre o BunoTunner quando essa conta entrar no Windows, não na sua.\n\n" +
                                "Como o BunoTunner precisa de administrador, não dá para trocar sozinho. Para abrir na sua conta, ela precisa ser administradora: entre com ela, abra o BunoTunner e ligue de novo o \"Iniciar com o Windows\".",
                                "Warning: BunoTunner is running as administrator with the account \"" + outra[0] + "\", which is different from the account signed in to Windows (\"" + outra[1] + "\").\n\n" +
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
                cm.Items.Add("Abrir BunoTunner", null, delegate { ShowFromTray(); });
                ToolStripMenuItem mi = new ToolStripMenuItem("Botão - (minimizar) envia para a bandeja");
                mi.CheckOnClick = true; mi.Checked = Settings.Get("tray", "1") == "1";
                mi.CheckedChanged += delegate { Settings.Set("tray", mi.Checked ? "1" : "0"); };
                cm.Items.Add(mi);
                cm.Items.Add(new ToolStripSeparator());
                cm.Items.Add("Sair", null, delegate { Close(); });
                Lang.Menu(cm);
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
                try { tray.ShowBalloonTip(2500, "BunoTunner", Lang.T("Continua rodando na bandeja. Clique duas vezes no ícone para abrir."), ToolTipIcon.Info); } catch (Exception) { }
            }
        }
        void ShowFromTray()
        {
            RefreshAutoBtn();
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
        }

        void OnClosing(object s, FormClosingEventArgs e)
        {
            try { TrayIcons.Shutdown(); } catch (Exception) { }   // v1.66: os icones de sensores so existem com o programa aberto
            if (tray != null) { try { tray.Visible = false; tray.Dispose(); } catch (Exception) { } tray = null; }
            Bench.Stop = true;
            try { Whea.Stop(); BenchMarker.Clear(); } catch (Exception) { }   // v1.66: fechou normalmente: sem aviso de "o PC reiniciou"
            timer.Stop();
            try { fanPage.RestoreAll(); affPage.Shutdown(); } catch (Exception) { }
            if (sensForm != null && !sensForm.IsDisposed) sensForm.Close();
            SensorHub.Close();
        }
    }
}
