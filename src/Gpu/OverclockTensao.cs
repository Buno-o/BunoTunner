// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Base do overclock das GPUs e tensao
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
    //  Uma placa de video
    // ------------------------------------------------------------------
    // ------------------------------------------------------------------
    //  Overclock / ventoinha por fabricante: NVIDIA (NVML+NvAPI), AMD (ADL Overdrive8) e Intel (IGCL)
    // ------------------------------------------------------------------
    class OcCap
    {
        public bool Ok;
        public int Min, Max, Cur, Def;
        public string Unit = "", Why = "";
    }

    abstract class GpuOc
    {
        public string Backend = "", Note = "";
        public OcCap Core = new OcCap(), Mem = new OcCap(), Power = new OcCap(), Temp = new OcCap();
        public bool CanLock, CanFan;
        public string FanInfo = "";   // v1.57: como o driver libera a ventoinha (mostrado nas Especificacoes e no relatorio)
        public abstract void Refresh();
        public abstract string SetCore(int v);
        public abstract string SetMem(int v);
        public abstract string SetPower(int v);
        public abstract string SetTemp(int v);
        public abstract string ResetAll();
        public virtual bool FanFirst { get { return false; } }   // v1.75: a ventoinha vai por aqui antes do LibreHardwareMonitor
        public virtual string SetFan(int pct) { return "Fan control unavailable."; }
        public virtual string FanAuto() { return "Fan control unavailable."; }
        public virtual int? FanPct() { return null; }
        public virtual int? FanRpm() { return null; }
        public const string NotSup = "not supported";   // resposta de um ajuste que a placa nao tem (nao conta como erro)
        public static bool IsOk(string s) { return s != null && s.StartsWith("OK"); }
        // ---- tensao (submenu "Tensao da GPU"): so o que o driver liberar ----
        public virtual List<VoltCtl> Volts() { return new List<VoltCtl>(); }
        public virtual string SetVolts(List<KeyValuePair<string, int>> v) { return GpuOc.NotSup; }
        public virtual string ResetVolts() { return GpuOc.NotSup; }
        public virtual double? CoreVolt() { return null; }
        public virtual string VoltNote() { return ""; }
    }

    // um controle de tensao (slider) que o driver liberou
    class VoltCtl { public string Key = "", Name = "", Unit = "mV", Tip = "", Why = ""; public int Min, Max, Cur, Def; public bool Ok; }

    // ------------------------------------------------------------------
    //  mVolt+ (github.com/b00nz/mVolt, gratis, codigo fechado): usado so pela linha de comando PUBLICA dele
    //  (--version, --list-gpus, --status, --nvvdd-offsets, --msvdd-offsets, --xoc). Nao vem junto: baixa do release oficial se o usuario pedir.
    // ------------------------------------------------------------------
    static class MVolt
    {
        public const string Url = "https://github.com/b00nz/mVolt/releases/latest/download/mVolt+.exe";
        public static string Dir { get { return Path.Combine(Instalacao.Dados, @"Tools\mVolt+"); } }
        static readonly Dictionary<string, string> verCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public static string Exe()
        {
            string s = Settings.Get("mvolt.path", "");
            try { if (s.Length > 0 && File.Exists(s)) return s; } catch (Exception) { }
            foreach (string f in new string[] { Path.Combine(Dir, "mVolt+.exe"), Path.Combine(Instalacao.Dados, "mVolt+.exe") })
                try { if (File.Exists(f)) return f; } catch (Exception) { }
            return null;
        }
        public static string Run(string args, int ms, out int code)
        {
            code = -1; string e = Exe();
            if (e == null) return "mVolt+ not found";
            return Proc.Run(e, args, ms, out code);
        }
        public static string Version()
        {
            string e = Exe(); if (e == null) return "";
            string v; lock (verCache) if (verCache.TryGetValue(e, out v)) return v;
            int c; string o = Run("--version", 20000, out c);
            Match m = Regex.Match(o ?? "", @"\d+\.\d+(\.\d+)*");
            v = m.Success ? m.Value : "";
            lock (verCache) verCache[e] = v;
            return v;
        }
        public static void Forget() { lock (verCache) verCache.Clear(); }
        public static bool IsRtx50(string name) { return Regex.IsMatch(name ?? "", @"RTX\s*(PRO\s*)?50[5-9]0|RTX\s*5090|Blackwell", RegexOptions.IgnoreCase); }
        // driver 621.01 ou mais novo: offsets de tensao so funcionam com o BIOS override "Voltage offsets" do mVolt+
        public static bool NewDriver(out string ver)
        {
            ver = Nvml.Driver() ?? "";
            double v; return double.TryParse(ver, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v >= 621.01;
        }
        // "--gpu-id <adapter_id>" da placa certa (vazio = so ha uma NVIDIA; null = nao deu para identificar)
        public static string GpuArg(string name, int nvCount)
        {
            int c; string o = Run("--list-gpus", 20000, out c);
            List<string> ids = new List<string>(), names = new List<string>();
            foreach (Match m in Regex.Matches(o ?? "", "\"adapter_id\"\\s*:\\s*\"([^\"]+)\"")) ids.Add(m.Groups[1].Value);
            foreach (Match m in Regex.Matches(o ?? "", "\"name\"\\s*:\\s*\"([^\"]+)\"")) names.Add(m.Groups[1].Value);
            if (ids.Count == 1) return "--gpu-id \"" + ids[0] + "\" ";
            string n = Regex.Replace((name ?? "").ToLower(), "[^a-z0-9]", "");
            int hit = -1, hits = 0;
            for (int i = 0; i < ids.Count && i < names.Count; i++)
            {
                string x = Regex.Replace(names[i].ToLower(), "[^a-z0-9]", "");
                if (x.Length > 0 && (x.Contains(n) || n.Contains(x))) { hit = i; hits++; }
            }
            if (hits == 1) return "--gpu-id \"" + ids[hit] + "\" ";
            if (ids.Count == 0 && nvCount <= 1) return "";
            return null;
        }
        // "maximo aplicado" do trilho, se o --status trouxer um valor de tensao plausivel (senao null)
        public static string MaxOf(string json, string rail)
        {
            if (string.IsNullOrEmpty(json)) return null;
            int i = json.IndexOf("\"" + rail, StringComparison.OrdinalIgnoreCase); if (i < 0) return null;
            string seg = json.Substring(i, Math.Min(800, json.Length - i));
            foreach (Match m in Regex.Matches(seg, "\"([a-z_]*max[a-z_]*)\"\\s*:\\s*(-?[0-9.]+)", RegexOptions.IgnoreCase))
            {
                string k = m.Groups[1].Value.ToLower();
                if (k.Contains("offset") || k.Contains("range") || k.Contains("allowed") || k.Contains("step") || k.Contains("ocp") || k.Contains("amp")) continue;
                double v; if (!double.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) continue;
                if (k.Contains("uv") && v >= 500000 && v <= 2000000) return (v / 1e6).ToString("0.000") + " V";
                if ((k.Contains("mv") || k.Contains("volt")) && v >= 500 && v <= 2000) return (v / 1000.0).ToString("0.000") + " V";
            }
            return null;
        }
    }

    // aviso obrigatorio antes de usar o controle de tensao (1 vez cada vez que o programa abre)
    class VoltWarnForm : XpForm
    {
        public VoltWarnForm()
        {
            Text = "GPU voltage — read before using"; Size = new Size(520, 420); StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; MaximizeBox = false; MinimizeBox = false;
            Panel body = new Panel(); body.Dock = DockStyle.Fill; Controls.Add(body);
            UI.Lbl(body, "⚠", 10, 6, new Font("Segoe UI Symbol", 22f), Color.FromArgb(192, 96, 0));
            UI.Lbl(body, "Changing the graphics card voltage is risky.", 58, 12, new Font(Xp.UiBold.FontFamily, Xp.UiBold.Size + 1.5f, FontStyle.Bold));
            Label t = UI.Lbl(body, "• More voltage = more heat and power, and it can shorten the GPU's life.\n• Wrong values can freeze the PC, cause a black screen, artifacts or permanently damage the card.\n• Every card is different: research your model (VRM, BIOS, safe limits) before changing anything.\n• It may void the manufacturer's warranty.\n• If something goes wrong: restart the PC or use \"Reset all\".", 58, 38, Xp.Ui, Xp.Text);
            t.AutoSize = false; t.SetBounds(58, 38, 430, 128);
            DNote n = new DNote(); n.Kind = 2; n.SetBounds(58, 170, 430, 50); body.Controls.Add(n);
            n.Text = "Use at your own risk. BunoTunner and the mVolt+ author are not responsible for hardware damage, voided warranty or data loss.";
            XpOption chk = UI.Opt(body, "I have read, understood and accept the risks", 58, 232, 360, false); chk.Font = Xp.UiBold;
            XpButton ok = UI.Btn(body, "Continue", 302, 266, 90, delegate { DialogResult = DialogResult.OK; Close(); }); ok.Enabled = false;
            UI.Btn(body, "Cancel", 398, 266, 90, delegate { DialogResult = DialogResult.Cancel; Close(); });
            chk.CheckedChanged += delegate { ok.Enabled = chk.Checked; };
            Height = 266 + 24 + 16 + TB + 12;
        }
    }

    // aba "Tensao da GPU" do menu Overclock
    class VoltPanel : Panel
    {
        Gpu g; GpuOc oc; List<VoltCtl> ctls = new List<VoltCtl>(); List<XpSlider> sl = new List<XpSlider>();
        DNote warn, drvNote; Label lblGpu, lblNow, lblMsg, lblMvSt, lblMvDesc, lblNvMax, lblMsMax; Label[] heads = new Label[6]; Label lblNv, lblMs;
        XpGroup gBasic, gMv; NumericUpDown[] nv = new NumericUpDown[4], ms = new NumericUpDown[4];
        XpOption chkLink, chkXoc; XpButton bApply, bZero, bStatus, bOpen, bGet, bBios;
        Timer tm = new Timer(); bool rtx50, drvShown, linking, mvBusy; static bool accepted;
        ToolTip tip = new ToolTip();

        public VoltPanel()
        {
            Size = new Size(676, 560);
            warn = new DNote(); warn.Kind = 2; warn.SetBounds(0, 0, 676, 50); Controls.Add(warn);
            warn.Text = "WARNING — voltage control: it can cause freezes, black screens, artifacts, faster wear and even damage the card. Research your card's limits before using it. Lasts until restart or until you click \"Reset all\". Use at your own risk: BunoTunner and the mVolt+ author are not responsible for damage.";
            lblGpu = UI.Lbl(this, "", 0, 58, Xp.UiBold, Xp.GroupText); lblGpu.AutoSize = false; lblGpu.AutoEllipsis = true; lblGpu.SetBounds(0, 58, 420, 16);
            lblNow = UI.Lbl(this, "", 420, 58, Xp.Ui); lblNow.AutoSize = false; lblNow.TextAlign = ContentAlignment.TopRight; lblNow.SetBounds(420, 58, 256, 16);
            gBasic = new XpGroup(); gBasic.SetBounds(0, 80, 676, 80); Controls.Add(gBasic);

            gMv = new XpGroup(); gMv.Title = "RTX 50 — hidden voltages (via mVolt+) — EXPERIMENTAL"; gMv.SetBounds(0, 170, 676, 236); Controls.Add(gMv);
            lblMvSt = UI.Lbl(gMv, "", 14, 24, Xp.Ui); lblMvSt.AutoSize = false; lblMvSt.AutoEllipsis = true; lblMvSt.SetBounds(14, 24, 476, 16);
            bGet = UI.Btn(gMv, "Download / choose mVolt+...", 496, 20, 166, delegate { GetMv(); });
            drvNote = new DNote(); drvNote.Kind = 1; drvNote.SetBounds(14, 46, 470, 40); gMv.Controls.Add(drvNote);
            bBios = UI.Btn(gMv, "Open mVolt+ › BIOS override", 490, 54, 172, delegate { OpenMv(); });
            string[] hd = { "Rail", "VMIN", "REL", "ALT/OP", "OV", "Applied maximum" };
            int[] hx = { 14, 176, 268, 360, 452, 552 };
            for (int i = 0; i < 6; i++) heads[i] = UI.Lbl(gMv, hd[i], hx[i], 0, Xp.UiBold);
            lblNv = UI.Lbl(gMv, "NVVDD (core)", 14, 0, Xp.UiBold); lblMs = UI.Lbl(gMv, "MSVDD (fabric/cache)", 14, 0, Xp.UiBold);
            for (int i = 0; i < 4; i++) { nv[i] = Num(gMv, hx[i + 1]); ms[i] = Num(gMv, hx[i + 1]); }
            lblNvMax = UI.Lbl(gMv, "—", 552, 0, Xp.UiBold, Xp.GroupText); lblMsMax = UI.Lbl(gMv, "—", 552, 0, Xp.UiBold, Xp.GroupText);
            tip.SetToolTip(lblNvMax, "Maximum limit the driver is using now (read from mVolt+ --status, when it reports it)."); tip.SetToolTip(lblMsMax, "Maximum limit the driver is using now (read from mVolt+ --status, when it reports it).");
            lblMvDesc = UI.Lbl(gMv, "Values in mV (offset over the limit the driver uses). VMIN = minimum voltage · REL = reliability limit · ALT/OP = operating limit · OV = overvoltage ceiling.", 14, 0, Xp.Ui, Xp.Dim);
            lblMvDesc.AutoSize = false; lblMvDesc.SetBounds(14, 0, 648, 30);
            chkLink = UI.Opt(gMv, "Edit REL and ALT/OP together", 14, 0, 200, false); chkLink.Checked = true;
            chkXoc = UI.Opt(gMv, "XOC mode (extended ceiling above 1.15 V — experts only)", 222, 0, 440, false);
            // REL e ALT/OP juntos
            for (int k = 0; k < 2; k++)
            {
                NumericUpDown[] r = k == 0 ? nv : ms;
                r[1].ValueChanged += delegate { if (chkLink.Checked && !linking) { linking = true; r[2].Value = r[1].Value; linking = false; } };
                r[2].ValueChanged += delegate { if (chkLink.Checked && !linking) { linking = true; r[1].Value = r[2].Value; linking = false; } };
            }

            bApply = UI.Btn(this, "Apply voltages", 0, 0, 124, delegate { Apply(); }); bApply.Height = 28; bApply.Font = Xp.UiBold;
            bZero = UI.Btn(this, "Reset all", 130, 0, 100, delegate { Zero(); }); bZero.Height = 28;
            bStatus = UI.Btn(this, "Read status", 236, 0, 90, delegate { Status(); }); bStatus.Height = 28;
            bOpen = UI.Btn(this, "Open mVolt+...", 332, 0, 110, delegate { OpenMv(); }); bOpen.Height = 28;
            tip.SetToolTip(bZero, "Returns every voltage control on this tab to default (offsets 0 and Voltage Boost 0%).");
            lblMsg = UI.Lbl(this, "", 0, 0, Xp.UiBold, Xp.Good); lblMsg.AutoSize = false; lblMsg.SetBounds(0, 0, 676, 44);
            tm.Interval = 2000; tm.Tick += delegate { if (Visible) UpdateNow(); };
            VisibleChanged += delegate { tm.Enabled = Visible; };
            Relayout();
        }
        NumericUpDown Num(Control p, int x)
        {
            NumericUpDown n = new NumericUpDown(); n.Minimum = -500; n.Maximum = 500; n.Increment = 5; n.SetBounds(x, 0, 80, 22);
            n.Font = Xp.Ui; n.BackColor = Xp.EditBg; n.ForeColor = Xp.Text; n.TextAlign = HorizontalAlignment.Right; n.BorderStyle = BorderStyle.FixedSingle;
            p.Controls.Add(n); return n;
        }
        static int[] Vals(NumericUpDown[] r) { int[] v = new int[4]; for (int i = 0; i < 4; i++) v[i] = (int)r[i].Value; return v; }
        static bool Any(int[] v) { foreach (int x in v) if (x != 0) return true; return false; }
        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();
        // hora em que o Windows ligou (para saber se os offsets salvos sao de antes do reinicio)
        static long BootMin() { try { return (DateTime.UtcNow - TimeSpan.FromMilliseconds(GetTickCount64())).Ticks / TimeSpan.TicksPerMinute; } catch (Exception) { return 0; } }
        static string Csv(int[] v) { string[] s = new string[v.Length]; for (int i = 0; i < v.Length; i++) s[i] = v[i].ToString(CultureInfo.InvariantCulture); return string.Join(",", s); }
        static string Desc(int[] v) { return "VMIN " + Sg(v[0]) + " · REL " + Sg(v[1]) + " · ALT/OP " + Sg(v[2]) + " · OV " + Sg(v[3]) + " mV"; }
        static string Sg(int v) { return v > 0 ? "+" + v : v.ToString(); }
        void Msg(string t, bool bad) { lblMsg.ForeColor = bad ? Xp.Bad : Xp.Good; lblMsg.Text = t; }

        // aviso obrigatorio: true = pode usar
        public bool EnsureAccepted(IWin32Window owner)
        {
            if (accepted) return true;
            using (VoltWarnForm f = new VoltWarnForm()) if (f.ShowDialog(owner) == DialogResult.OK) accepted = true;
            return accepted;
        }

        void Relayout()
        {
            int y = gBasic.Bottom + 10;
            if (rtx50)
            {
                bool nd = drvShown;
                int gy = nd ? 92 : 48;
                for (int i = 0; i < 6; i++) heads[i].Top = gy;
                lblNv.Top = gy + 26; lblMs.Top = gy + 56;
                for (int i = 0; i < 4; i++) { nv[i].Top = gy + 22; ms[i].Top = gy + 52; }
                lblNvMax.Top = gy + 26; lblMsMax.Top = gy + 56;
                lblMvDesc.Top = gy + 82; chkLink.Top = chkXoc.Top = gy + 114;
                gMv.Top = y; gMv.Height = gy + 140;
                y = gMv.Bottom + 10;
            }
            bApply.Top = bZero.Top = bStatus.Top = bOpen.Top = y;
            bStatus.Visible = bOpen.Visible = rtx50;
            lblMsg.Top = y + 34;
        }

        public void Bind(Gpu gpu)
        {
            g = gpu; oc = gpu == null ? null : gpu.Oc;
            List<Control> old = new List<Control>(); foreach (Control c in gBasic.Controls) old.Add(c);
            foreach (Control c in old) { gBasic.Controls.Remove(c); c.Dispose(); }
            ctls.Clear(); sl.Clear();
            if (g == null)
            {
                lblGpu.Text = "No graphics card selected."; gBasic.Title = "Voltage"; gBasic.Height = 40; rtx50 = false; gMv.Visible = false; Relayout(); return;
            }
            string drv = g.Nv ? (Nvml.Driver() ?? "") : "";
            lblGpu.Text = "Card: " + g.Name + (drv.Length > 0 ? "  ·  driver " + drv : "");
            gBasic.Title = (g.Nv ? "Basic — Voltage Boost (all NVIDIA, GTX 10 and newer)" : oc is AmdOc ? "AMD Overdrive8 — voltage" : oc is IntelOc ? "Intel IGCL — voltage" : "Voltage");
            if (oc != null) try { ctls = oc.Volts(); } catch (Exception) { ctls = new List<VoltCtl>(); }
            int y = 24;
            foreach (VoltCtl c in ctls)
            {
                UI.Lbl(gBasic, c.Name, 14, y + 9, Xp.UiBold);
                XpSlider s = new XpSlider(); s.SetBounds(150, y, 300, 34); s.Maximum = c.Ok ? c.Max : 1; s.Minimum = c.Ok ? c.Min : 0; s.Value = c.Ok ? c.Cur : 0; s.Enabled = c.Ok; gBasic.Controls.Add(s);
                XpText t = UI.Txt(gBasic, 460, y + 6, 56, c.Ok ? c.Cur.ToString() : "-"); t.Enabled = c.Ok;
                UI.Bind(s, t);
                UI.Lbl(gBasic, c.Unit, 522, y + 10);
                UI.Lbl(gBasic, c.Ok ? "(" + c.Min + " to " + c.Max + ")" : "(" + "unavailable)", 556, y + 10, Xp.Ui, Xp.Dim);
                tip.SetToolTip(s, c.Ok ? c.Tip : "Unavailable: " + c.Why);
                sl.Add(s);
                y += 38;
                if (c.Tip.Length > 0) { Label d = UI.Lbl(gBasic, c.Tip, 14, y, Xp.Ui, Xp.Dim); d.AutoSize = false; d.SetBounds(14, y, 648, 16); y += 20; }
                if (!c.Ok && c.Why.Length > 0) { UI.Lbl(gBasic, "Unavailable: " + c.Why, 14, y, Xp.Ui, Xp.Bad); y += 20; }
            }
            if (ctls.Count == 0)
            {
                string why = oc == null ? "No overclock access for this GPU. " + g.OcWhy : (oc.VoltNote().Length > 0 ? oc.VoltNote() : "The driver didn't expose any voltage control for this card.");
                Label l = UI.Lbl(gBasic, why, 14, y, Xp.Ui, Xp.Dim); l.AutoSize = false; l.SetBounds(14, y, 648, 32); y += 34;
            }
            gBasic.Height = y + 6;
            rtx50 = g.Nv && MVolt.IsRtx50(g.Name);
            gMv.Visible = rtx50;
            if (rtx50) RefreshMv();
            bApply.Enabled = ctls.Exists(delegate(VoltCtl c) { return c.Ok; }) || rtx50;
            bZero.Enabled = bApply.Enabled;
            Relayout();
            UpdateNow();
        }
        void UpdateNow()
        {
            double? v = null;
            try { if (oc != null) v = oc.CoreVolt(); } catch (Exception) { }
            lblNow.Text = v.HasValue ? "Core voltage now: " + v.Value.ToString("0.000") + " V" : "";
        }

        // ---------- mVolt+ ----------
        void RefreshMv()
        {
            string exe = MVolt.Exe(), drv;
            bool nd = MVolt.NewDriver(out drv);
            drvShown = nd && exe != null; drvNote.Visible = bBios.Visible = drvShown;
            drvNote.Text = "Driver " + drv + ": NVIDIA ignores these offsets until you turn on \"Voltage offsets\" in mVolt+'s BIOS override (software only, it doesn't flash the BIOS).";
            int[] a = Parse(Settings.Get("mvolt.nv", "0,0,0,0")), b = Parse(Settings.Get("mvolt.ms", "0,0,0,0"));
            linking = true; for (int i = 0; i < 4; i++) { nv[i].Value = Clamp(a[i]); ms[i].Value = Clamp(b[i]); } linking = false;
            chkLink.Checked = a[1] == a[2] && b[1] == b[2];
            chkXoc.Checked = false;
            bool have = exe != null;
            long bt; if (have && (Any(a) || Any(b)) && long.TryParse(Settings.Get("mvolt.boot", "0"), out bt) && Math.Abs(bt - BootMin()) > 5)
                Msg("The offsets shown are the last ones you used. The card forgets them when Windows restarts: click Apply to use them again.", false);
            foreach (NumericUpDown n in nv) n.Enabled = have; foreach (NumericUpDown n in ms) n.Enabled = have;
            chkLink.Enabled = chkXoc.Enabled = bOpen.Enabled = bStatus.Enabled = have;
            bGet.Text = (have ? "Change / update..." : "Download / choose mVolt+...");
            if (!have) { lblMvSt.ForeColor = Xp.Bad; lblMvSt.Text = "● mVolt+ not found: click \"Download / choose mVolt+...\"."; }
            else
            {
                lblMvSt.ForeColor = Xp.Good; lblMvSt.Text = "● mVolt+ found at " + exe;
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    string v = ""; try { v = MVolt.Version(); } catch (Exception) { }
                    try { BeginInvoke(new Action(delegate { if (v.Length > 0 && MVolt.Exe() == exe) lblMvSt.Text = "● mVolt+ v" + v + " found at " + exe; })); } catch (Exception) { }
                });
            }
        }
        static decimal Clamp(int v) { return Math.Max(-500, Math.Min(500, v)); }
        static int[] Parse(string s)
        {
            int[] r = new int[4]; string[] p = (s ?? "").Split(',');
            for (int i = 0; i < 4 && i < p.Length; i++) int.TryParse(p[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out r[i]);
            return r;
        }
        int NvCount() { int n = 0; try { foreach (Gpu x in SensorHub.Gpus) if (x.Nv) n++; } catch (Exception) { } return n; }
        // roda o mVolt+ em segundo plano com o --gpu-id da placa certa
        void RunMv(string args, string what, Action<int, string> done)
        {
            if (mvBusy) return;
            if (MVolt.Exe() == null) { Msg("mVolt+ not found.", true); return; }
            mvBusy = true; Cursor = Cursors.WaitCursor; Msg("mVolt+: " + what + "...", false);
            string name = g != null ? g.Name : ""; int cnt = NvCount();
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                int code = -1; string o;
                string ga = MVolt.GpuArg(name, cnt);
                if (ga == null) o = "couldn't identify this card in mVolt+ (there is more than one NVIDIA). Use \"Open mVolt+...\" and pick the card there.";
                else o = MVolt.Run(ga + args, 90000, out code);
                try { BeginInvoke(new Action(delegate { mvBusy = false; Cursor = Cursors.Default; done(code, (o ?? "").Trim()); })); } catch (Exception) { }
            });
        }
        void OpenMv()
        {
            string e = MVolt.Exe(); if (e == null) { GetMv(); return; }
            try { ProcessStartInfo p = new ProcessStartInfo(e); p.UseShellExecute = true; p.WorkingDirectory = Path.GetDirectoryName(e); Proc.Open(p); }
            catch (Exception ex) { Msg(ex.Message, true); }
        }
        // mVolt+ ausente: baixar do release oficial ou escolher um ja baixado
        void GetMv()
        {
            int r = 0;
            using (Form f = new Form())
            {
                f.Text = "mVolt+"; f.FormBorderStyle = FormBorderStyle.FixedDialog; f.StartPosition = FormStartPosition.CenterParent;
                f.MaximizeBox = false; f.MinimizeBox = false; f.ShowInTaskbar = false; f.ClientSize = new Size(470, 150); f.BackColor = Xp.Face; f.Font = Xp.Ui;
                Label l = new Label(); l.ForeColor = Xp.Text; l.SetBounds(14, 12, 442, 86);
                l.Text = "The RTX 50 hidden voltages use mVolt+, a free program by b00nz (github.com/b00nz/mVolt).\n\nIt doesn't ship with BunoTunner. Download the official mVolt+.exe now (GitHub releases page)? The size is shown before downloading.";
                f.Controls.Add(l);
                XpButton b1 = new XpButton(); b1.Text = "Download from GitHub"; b1.SetBounds(14, 108, 130, 28); b1.Click += delegate { r = 1; f.Close(); }; f.Controls.Add(b1);
                XpButton b2 = new XpButton(); b2.Text = "I have it: choose mVolt+.exe..."; b2.SetBounds(150, 108, 200, 28); b2.Click += delegate { r = 2; f.Close(); }; f.Controls.Add(b2);
                XpButton b3 = new XpButton(); b3.Text = "Cancel"; b3.SetBounds(356, 108, 100, 28); b3.Click += delegate { r = 0; f.Close(); }; f.Controls.Add(b3);
                f.ShowDialog(FindForm());
            }
            if (r == 2)
            {
                using (OpenFileDialog od = new OpenFileDialog())
                {
                    od.Filter = "mVolt+ (mVolt*.exe)|mVolt*.exe|Programs (*.exe)|*.exe";
                    if (od.ShowDialog(FindForm()) != DialogResult.OK) return;
                    Settings.Set("mvolt.path", od.FileName); MVolt.Forget(); RefreshMv(); Relayout();
                    Msg("mVolt+ chosen: " + od.FileName, false);
                }
            }
            else if (r == 1) Download();
        }
        void Download()
        {
            Msg("Checking the size of mVolt+.exe on GitHub...", false);
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                long size = -1; string err = null;
                try
                {
                    HttpWebRequest rq = Net.Req(MVolt.Url, 20000); rq.Method = "HEAD";
                    using (WebResponse rs = rq.GetResponse()) size = rs.ContentLength;
                }
                catch (Exception ex) { err = ex.Message; Net.Close(ex); }
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (err != null) { Msg("Could not reach GitHub: " + err, true); return; }
                        string q = "Download the official mVolt+.exe (" + (size > 0 ? (size / 1048576.0).ToString("0.0") + " MB" : "size not reported") + ")\n" + "from github.com/b00nz/mVolt\n" + "to " + MVolt.Dir + " ?";
                        if (MessageBox.Show(FindForm(), q, "BunoTunner - mVolt+", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) { Msg("", false); return; }
                        DoDownload();
                    }));
                }
                catch (Exception) { }
            });
        }
        void DoDownload()
        {
            Msg("Downloading mVolt+.exe...", false); mvBusy = true;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string err = null, dst = Path.Combine(MVolt.Dir, "mVolt+.exe"), part = dst + ".part";
                try
                {
                    Directory.CreateDirectory(MVolt.Dir);
                    try { if (File.Exists(part)) File.Delete(part); } catch (Exception) { }
                    MuCatalog.Download(MVolt.Url, part, delegate(string t) { try { BeginInvoke(new Action(delegate { Msg("Downloading mVolt+.exe: " + t.Trim(), false); })); } catch (Exception) { } });
                    byte[] head = new byte[2];
                    using (FileStream fs = File.OpenRead(part)) fs.Read(head, 0, 2);
                    if (head[0] != (byte)'M' || head[1] != (byte)'Z' || new FileInfo(part).Length < 100000) throw new Exception("the downloaded file is not a valid .exe");
                    if (File.Exists(dst)) File.Delete(dst);
                    File.Move(part, dst);
                    Settings.Set("mvolt.path", dst);
                }
                catch (Exception ex) { err = ex.Message; try { if (File.Exists(part)) File.Delete(part); } catch (Exception) { } }
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        mvBusy = false; MVolt.Forget(); RefreshMv(); Relayout();
                        Msg(err == null ? "mVolt+ downloaded to " + dst : "Failed to download mVolt+: " + err, err != null);
                    }));
                }
                catch (Exception) { }
            });
        }

        // ---------- aplicar / zerar / status ----------
        void Apply()
        {
            if (g == null) return;
            List<KeyValuePair<string, int>> ch = new List<KeyValuePair<string, int>>(); List<string> lines = new List<string>(); bool raise = false;
            for (int i = 0; i < ctls.Count && i < sl.Count; i++)
            {
                VoltCtl c = ctls[i]; if (!c.Ok) continue;
                int v = sl[i].Value; if (v == c.Cur) continue;
                ch.Add(new KeyValuePair<string, int>(c.Key, v)); lines.Add(c.Name + ": " + v + " " + c.Unit);
                if (v > c.Def) raise = true;
            }
            int[] a = Vals(nv), b = Vals(ms); bool xoc = chkXoc.Checked;
            // v1.71: os valores ficam salvos, mas a placa os esquece quando o Windows (ou o driver) reinicia: com algum diferente de 0, Apply sempre manda
            // de novo. Antes comparava so com o arquivo e respondia "the values are already applied" sem aplicar nada
            bool mv = rtx50 && MVolt.Exe() != null && (xoc || Any(a) || Any(b) || Csv(a) != Settings.Get("mvolt.nv", "0,0,0,0") || Csv(b) != Settings.Get("mvolt.ms", "0,0,0,0"));
            if (mv)
            {
                lines.Add("NVVDD  " + Desc(a)); lines.Add("MSVDD  " + Desc(b)); if (xoc) lines.Add("XOC mode on");
                foreach (int x in a) if (x > 0) raise = true; foreach (int x in b) if (x > 0) raise = true; if (xoc) raise = true;
            }
            if (ch.Count == 0 && !mv) { Msg("Nothing changed: the values are already applied.", false); return; }
            if (raise && MessageBox.Show(FindForm(), "Apply these values to the " + g.Name + "?\n\n" + string.Join("\n", lines.ToArray()) + "\n\n" + "Some value goes ABOVE default (more voltage = more heat and risk). Are you sure?", "BunoTunner - Confirm voltages", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
            List<string> res = new List<string>(); bool bad = false;
            if (ch.Count > 0 && oc != null)
            {
                string r = oc.SetVolts(ch); res.Add(r); if (!GpuOc.IsOk(r)) bad = true;
                else foreach (KeyValuePair<string, int> k in ch) foreach (VoltCtl c in ctls) if (c.Key == k.Key) c.Cur = k.Value;
            }
            if (!mv) { Msg((bad ? "Not applied: " : "Applied: ") + string.Join(" · ", lines.ToArray()) + " — " + string.Join(" | ", res.ToArray()), bad); return; }
            string done = string.Join(" | ", res.ToArray());
            RunMv("--nvvdd-offsets " + Csv(a) + " --msvdd-offsets " + Csv(b) + (xoc ? " --xoc" : ""), "applying the offsets", delegate(int code, string o)
            {
                if (code == 0) { Settings.Set("mvolt.nv", Csv(a)); Settings.Set("mvolt.ms", Csv(b)); Settings.Set("mvolt.boot", BootMin().ToString()); }
                string mvR = code == 0 ? "mVolt+ OK" : "mVolt+ refused (" + code + "): " + Short(o);
                Msg((code != 0 ? "Not applied: NVVDD " : bad ? "Partly applied: NVVDD " : "Applied: NVVDD ") + Desc(a) + " · MSVDD " + Desc(b) + (done.Length > 0 ? " — " + done : "") + " — " + mvR + (code == 0 ? " · To go back to default: \"Reset all\"." : ""), bad || code != 0);
            });
        }
        static string Short(string o) { o = Regex.Replace(o ?? "", @"\s+", " ").Trim(); return o.Length > 260 ? o.Substring(0, 260) + "..." : o; }
        void Zero()
        {
            if (g == null) return;
            string r = oc != null ? oc.ResetVolts() : "";
            if (!rtx50 || MVolt.Exe() == null) { Bind(g); Msg("Voltages are back to default." + (r.Length > 0 ? " (" + r + ")" : ""), r.Length > 0 && !GpuOc.IsOk(r) && r != GpuOc.NotSup); return; }
            bool ruim = r.Length > 0 && !GpuOc.IsOk(r) && r != GpuOc.NotSup;   // v1.75: o Voltage Boost recusado era escondido pelo OK do mVolt+
            RunMv("--nvvdd-offsets 0,0,0,0 --msvdd-offsets 0,0,0,0", "resetting the offsets", delegate(int code, string o)
            {
                if (code == 0) { Settings.Set("mvolt.nv", "0,0,0,0"); Settings.Set("mvolt.ms", "0,0,0,0"); }
                Bind(g);
                Msg(ruim ? "Voltage Boost was not reset: " + r + (code == 0 ? ". NVVDD/MSVDD offsets cleared." : ". mVolt+ refused (" + code + "): " + Short(o)) : code == 0 ? "Voltages are back to default (Voltage Boost 0% and NVVDD/MSVDD offsets cleared)." : "mVolt+ refused (" + code + "): " + Short(o), ruim || code != 0);
            });
        }
        void Status()
        {
            RunMv("--status", "reading the status", delegate(int code, string o)
            {
                string a = MVolt.MaxOf(o, "nvvdd"), b = MVolt.MaxOf(o, "msvdd");
                lblNvMax.Text = a ?? "—"; lblMsMax.Text = b ?? "—";
                Msg(code == 0 ? "Status read from mVolt+." : "mVolt+ refused (" + code + ")", code != 0);
                using (Form f = new Form())
                {
                    f.Text = "mVolt+ --status"; f.StartPosition = FormStartPosition.CenterParent; f.ShowInTaskbar = false; f.ClientSize = new Size(620, 440); f.BackColor = Xp.Face; f.MinimizeBox = false;
                    TextBox t = new TextBox(); t.Multiline = true; t.ReadOnly = true; t.ScrollBars = ScrollBars.Both; t.WordWrap = false; t.Font = new Font(FontFamily.GenericMonospace, 9f);
                    t.Dock = DockStyle.Fill; t.Text = (o ?? "").Replace("\r\n", "\n").Replace("\n", "\r\n"); f.Controls.Add(t);
                    f.ShowDialog(FindForm());
                }
            });
        }
    }
}
