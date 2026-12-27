// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Pagina de internet (velocidade, latencia)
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
    //  Internet: teste de velocidade real (ping, download, upload) + informacoes da rede (so ao clicar)
    // ------------------------------------------------------------------
    class SpeedGauge : Control
    {
        public double Value;        // alvo (Mbps)
        public string Caption = "", Unit = "Mbps";
        double shown, max = 100;
        static readonly double[] Scales = { 10, 25, 50, 100, 250, 500, 1000, 2500, 5000 };
        Timer tm = new Timer();
        public SpeedGauge()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            tm.Interval = 40;
            tm.Tick += delegate
            {
                if (!Visible) return;
                for (int i = 0; i < Scales.Length - 1 && Value * 1.08 > max && max < Scales[Scales.Length - 1]; i++)
                    foreach (double sc in Scales) if (sc > max) { max = sc; break; }
                double d = Value - shown;
                if (Math.Abs(d) > 0.01) { shown += d * 0.22; Invalidate(); }
            };
            tm.Start();
        }
        public void Reset() { Value = 0; shown = 0; max = 100; Invalidate(); }
        protected override void Dispose(bool disposing) { if (disposing) tm.Dispose(); base.Dispose(disposing); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            Xp.ClearBack(this, g);
            float size = Math.Min(Width, Height * 1.15f) - 24;
            if (size < 60) return;
            float cx = Width / 2f, cy = Height * 0.56f, rad = size / 2f;
            RectangleF box = new RectangleF(cx - rad, cy - rad, rad * 2, rad * 2);
            float start = 135f, sweep = 270f;
            using (Pen track = new Pen(Color.FromArgb(70, Xp.Dim), rad * 0.13f)) { track.StartCap = LineCap.Round; track.EndCap = LineCap.Round; g.DrawArc(track, box, start, sweep); }
            double frac = Math.Max(0, Math.Min(1, shown / max));
            Color col = frac < 0.55 ? Color.FromArgb(40, 190, 80) : frac < 0.8 ? Color.FromArgb(235, 190, 30) : Color.FromArgb(235, 90, 40);
            if (frac > 0.002)
                using (Pen vp = new Pen(col, rad * 0.13f)) { vp.StartCap = LineCap.Round; vp.EndCap = LineCap.Round; g.DrawArc(vp, box, start, (float)(sweep * frac)); }
            using (Pen tk = new Pen(Xp.Text, 1.5f))
            using (Font f = new Font(Xp.Ui.FontFamily, 8f))
                for (int i = 0; i <= 10; i++)
                {
                    double a = (start + sweep * i / 10.0) * Math.PI / 180;
                    float ca = (float)Math.Cos(a), sa = (float)Math.Sin(a);
                    g.DrawLine(tk, cx + ca * rad * 0.80f, cy + sa * rad * 0.80f, cx + ca * rad * 0.70f, cy + sa * rad * 0.70f);
                    if (i % 2 == 0)
                    {
                        string t = (max * i / 10.0).ToString("0");
                        Size ts = TextRenderer.MeasureText(t, f);
                        TextRenderer.DrawText(g, t, f, new Point((int)(cx + ca * rad * 0.58f - ts.Width / 2f), (int)(cy + sa * rad * 0.58f - ts.Height / 2f)), Xp.Dim);
                    }
                }
            double na = (start + sweep * frac) * Math.PI / 180;
            using (Pen np = new Pen(Color.FromArgb(220, 40, 40), 3f)) { np.EndCap = LineCap.Round; g.DrawLine(np, cx, cy, cx + (float)Math.Cos(na) * rad * 0.66f, cy + (float)Math.Sin(na) * rad * 0.66f); }
            g.FillEllipse(Brushes.DimGray, cx - 7, cy - 7, 14, 14);
            using (Font big = new Font(Xp.Ui.FontFamily, Math.Max(16f, rad * 0.26f), FontStyle.Bold))
            {
                string v = shown >= 100 ? shown.ToString("0") : shown.ToString("0.0");
                Size vs = TextRenderer.MeasureText(v, big);
                TextRenderer.DrawText(g, v, big, new Point((int)(cx - vs.Width / 2f), (int)(cy + rad * 0.22f)), Xp.Text);
                Size us = TextRenderer.MeasureText(Unit, Xp.UiBold);
                TextRenderer.DrawText(g, Unit, Xp.UiBold, new Point((int)(cx - us.Width / 2f), (int)(cy + rad * 0.22f + vs.Height - 2)), Xp.Dim);
            }
            string capT = Caption;
            Size cs = TextRenderer.MeasureText(capT, Xp.UiBold);
            TextRenderer.DrawText(g, capT, Xp.UiBold, new Point((int)(cx - cs.Width / 2f), (int)(cy - rad * 1.0f)), Xp.GroupText);
        }
    }

    // cartao de resultado (ping, jitter, download, upload...): valor grande, titulo e faixa de cor de qualidade
    class StatCard : Control
    {
        public string Caption = "", Value = "-"; public bool Small; Color accent = Color.Empty;
        public Color Accent { get { return accent; } set { accent = value; Invalidate(); } }
        public override string Text { get { return Value; } set { Value = value ?? ""; Invalidate(); } }
        public StatCard() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            Xp.ClearBack(this, g);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath gp = new GraphicsPath())
            {
                int d = Math.Max(2, Xp.Rad * 2 + 2);
                gp.AddArc(r.X, r.Y, d, d, 180, 90); gp.AddArc(r.Right - d, r.Y, d, d, 270, 90); gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90); gp.CloseFigure();
                using (LinearGradientBrush fb = new LinearGradientBrush(r, Xp.EditBg, Color.FromArgb(Math.Max(0, Xp.EditBg.R - 14), Math.Max(0, Xp.EditBg.G - 14), Math.Max(0, Xp.EditBg.B - 14)), 90f)) g.FillPath(fb, gp);
                Color ac = accent.IsEmpty ? Xp.Sel : accent;
                g.SetClip(gp);
                using (SolidBrush ab = new SolidBrush(ac)) g.FillRectangle(ab, 0, 0, 5, Height);
                g.ResetClip();
                using (Pen bp = new Pen(Xp.TextBorder)) g.DrawPath(bp, gp);
            }
            TextRenderer.DrawText(g, Caption, Xp.UiBold, new Rectangle(12, 5, Width - 16, 16), Xp.GroupText, TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            Font vf = Small ? Xp.Ui : Xp.Big; Font own = null;
            if (!Small)
            {
                string vt = Value; float sz = Xp.Big.Size; int avail = Width - 18;
                while (sz > 8f && TextRenderer.MeasureText(g, vt, vf, new Size(10000, 100), TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Width > avail)
                {
                    sz -= 0.5f; if (own != null) own.Dispose();
                    own = new Font(Xp.Big.FontFamily, sz, Xp.Big.Style); vf = own;
                }
            }
            TextRenderer.DrawText(g, Value, vf, new Rectangle(Small ? 12 : 15, 22, Width - (Small ? 16 : 17), Height - 24), Xp.Text, TextFormatFlags.Left | TextFormatFlags.NoPrefix | (Small ? TextFormatFlags.WordBreak | TextFormatFlags.Top : TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter));
            if (own != null) own.Dispose();
        }
    }

    class NetPage : Panel
    {
        SpeedGauge gauge = new SpeedGauge();
        StatCard lblPing, lblJit, lblDown, lblUp, lblQual; Label lblMsg, lblHint;
        ListView lvHist = new XpList(); double hPing = double.NaN, hJit = double.NaN, hDown = double.NaN, hUp = double.NaN;
        XpButton bStart, bInfo, bCopy, bHide;
        TextBox tbInfo = new TextBox();
        volatile bool running, cancel;
        long bytes;
        Timer tm = new Timer();

        public NetPage()
        {
            Size = new Size(676, 586); Dock = DockStyle.Fill;   // tamanho inicial = o da area da pagina, para os ancoramentos funcionarem
            XpGroup g1 = new XpGroup(); g1.Title = "Internet speed test"; g1.SetBounds(0, 0, 676, 300); g1.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            gauge.SetBounds(10, 24, 404, 266); gauge.Caption = "Ready"; g1.Controls.Add(gauge);
            lblPing = Card(g1, "Ping", 426, 26, 118, 62); lblJit = Card(g1, "Jitter", 546, 26, 118, 62);
            lblDown = Card(g1, "Download", 426, 94, 118, 62); lblUp = Card(g1, "Upload", 546, 94, 118, 62);
            lblQual = Card(g1, "Connection rating", 426, 162, 238, 60); lblQual.Small = true; lblQual.Text = "Run a test to see whether your connection suits gaming, streaming and calls.";
            bStart = UI.Btn(g1, "Start test", 426, 230, 238, delegate { Toggle(); });
            bStart.Height = 32;
            lblMsg = UI.Lbl(g1, "Measures real ping, download and upload (Cloudflare server).", 426, 268, Xp.Ui, Xp.Dim);
            lblMsg.AutoSize = false; lblMsg.SetBounds(426, 266, 238, 30);
            Controls.Add(g1);

            XpGroup gh = new XpGroup(); gh.Title = "Test history"; gh.SetBounds(0, 306, 676, 118); gh.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            ((XpList)lvHist).AutoFit = true; lvHist.SetBounds(12, 24, 560, 84); lvHist.View = View.Details; lvHist.FullRowSelect = true; lvHist.GridLines = true; lvHist.HideSelection = false;
            lvHist.BackColor = Xp.EditBg; lvHist.Font = Xp.Ui;
            lvHist.Columns.Add("Date and time", 150); lvHist.Columns.Add("Ping", 80); lvHist.Columns.Add("Jitter", 80); lvHist.Columns.Add("Download", 120); lvHist.Columns.Add("Upload", 120);
            UI.DoubleBuffer(lvHist); gh.Controls.Add(lvHist);
            UI.Btn(gh, "Copy", 580, 24, 84, delegate { CopyHist(); }).Height = 26;
            UI.Btn(gh, "Clear", 580, 56, 84, delegate { lvHist.Items.Clear(); SaveHist(); }).Height = 26;
            Controls.Add(gh);
            LoadHist();

            XpGroup g2 = new XpGroup(); g2.Title = "Network information"; g2.SetBounds(0, 430, 676, 156); g2.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            bInfo = UI.Btn(g2, "Show network information", 12, 24, 220, delegate { ShowInfo(); });
            bInfo.Height = 26;
            bCopy = UI.Btn(g2, "Copy", 238, 24, 80, delegate { try { if (tbInfo.Text.Length > 0) Clipboard.SetText(tbInfo.Text); } catch (Exception) { } });
            bHide = UI.Btn(g2, "Hide", 324, 24, 80, delegate { tbInfo.Text = ""; tbInfo.Visible = false; lblHint.Visible = true; });
            bCopy.Height = bHide.Height = 26;
            lblHint = UI.Lbl(g2, "For privacy, nothing is shown until you click. Clicking reveals personal data (IPs, MAC, ISP, city, Wi-Fi name).", 12, 60, Xp.Ui, Xp.Dim);
            lblHint.AutoSize = false; lblHint.SetBounds(12, 58, 650, 36);
            tbInfo.Multiline = true; tbInfo.ReadOnly = true; tbInfo.ScrollBars = ScrollBars.Vertical; tbInfo.Font = new Font("Consolas", 9f);
            tbInfo.BackColor = Xp.EditBg; tbInfo.ForeColor = Xp.Text; tbInfo.SetBounds(12, 56, 652, 90); tbInfo.Visible = false; tbInfo.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            g2.Controls.Add(tbInfo);
            Controls.Add(g2);
            tm.Interval = 200; tm.Tick += delegate { Sample(); };
        }

        StatCard Card(Control parent, string caption, int x, int y, int w, int h)
        {
            StatCard c = new StatCard(); c.Caption = caption; c.SetBounds(x, y, w, h); parent.Controls.Add(c); return c;
        }

        static Color Q(double v, double good, double ok, bool lowerBetter)
        {
            bool g = lowerBetter ? v <= good : v >= good, o = lowerBetter ? v <= ok : v >= ok;
            return g ? Color.FromArgb(40, 190, 80) : o ? Color.FromArgb(235, 190, 30) : Color.FromArgb(235, 90, 40);
        }

        // texto de avaliacao a partir dos resultados
        string Verdict()
        {
            if (double.IsNaN(hDown) && double.IsNaN(hPing)) return "-";
            List<string> l = new List<string>();
            if (!double.IsNaN(hPing)) l.Add(hPing <= 20 ? "Excellent latency for online games" : hPing <= 50 ? "Good latency for games" : hPing <= 100 ? "Fair latency (competitive games may suffer)" : "High latency");
            if (!double.IsNaN(hDown)) l.Add(hDown >= 100 ? "excellent download (4K and fast downloads)" : hDown >= 25 ? "good download for HD streaming" : hDown >= 5 ? "basic download" : "slow download");
            if (!double.IsNaN(hUp) && hUp < 3) l.Add("low upload (video calls and uploads may stutter)");
            return string.Join("; ", l.ToArray()) + ".";
        }

        void LoadHist()
        {
            foreach (string row in Settings.Get("net.hist", "").Split(new string[] { "~|~" }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] f = row.Split('|'); if (f.Length < 5) continue;
                f[0] = Regex.Replace(f[0], @"^(\d\d)/(\d\d)/(\d{4})", "$3-$2-$1");   // v1.69: data gravada ate a v1.68 (dia/mes/ano)
                lvHist.Items.Add(new ListViewItem(f));
            }
        }
        void SaveHist()
        {
            List<string> rows = new List<string>();
            foreach (ListViewItem it in lvHist.Items)
            {
                List<string> f = new List<string>(); foreach (ListViewItem.ListViewSubItem x in it.SubItems) f.Add(x.Text.Replace("|", "/").Replace("~", ""));
                rows.Add(string.Join("|", f.ToArray()));
            }
            Settings.Set("net.hist", string.Join("~|~", rows.ToArray()));
        }
        void AddHist()
        {
            ListViewItem it = new ListViewItem(new string[] { DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                double.IsNaN(hPing) ? "-" : hPing.ToString("0") + " ms", double.IsNaN(hJit) ? "-" : hJit.ToString("0.0") + " ms",
                double.IsNaN(hDown) ? "-" : hDown.ToString("0.0") + " Mbps", double.IsNaN(hUp) ? "-" : hUp.ToString("0.0") + " Mbps" });
            lvHist.Items.Insert(0, it);
            while (lvHist.Items.Count > 10) lvHist.Items.RemoveAt(lvHist.Items.Count - 1);
            SaveHist();
        }
        void CopyHist()
        {
            if (lvHist.Items.Count == 0) return;
            StringBuilder sb = new StringBuilder();
            foreach (ListViewItem it in lvHist.Items) { List<string> f = new List<string>(); foreach (ListViewItem.ListViewSubItem x in it.SubItems) f.Add(x.Text); sb.AppendLine(string.Join("\t", f.ToArray())); }
            try { Clipboard.SetText(sb.ToString()); } catch (Exception) { }
        }

        // ---------- teste ----------
        void Toggle()
        {
            if (running) { cancel = true; lblMsg.Text = "Cancelling..."; return; }
            running = true; cancel = false;
            bStart.Text = "Cancel";
            lblPing.Text = lblJit.Text = lblDown.Text = lblUp.Text = "-"; lblQual.Text = "Measuring...";
            lblPing.Accent = lblJit.Accent = lblDown.Accent = lblUp.Accent = Color.Empty;
            hPing = hJit = hDown = hUp = double.NaN;
            gauge.Reset();
            System.Threading.ThreadPool.QueueUserWorkItem(delegate { Run(); });
        }
        void UI2(Action a) { try { BeginInvoke(a); } catch (Exception) { } }

        volatile string phErr;   // v1.71: ultimo motivo de uma conexao recusada na fase
        void Run()
        {
            string err = null; bool mb = false;   // mb: ja passou do ping (o medidor esta em Mbps)
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;   // TLS 1.2
                ServicePointManager.DefaultConnectionLimit = 32;
                ServicePointManager.Expect100Continue = false;
                // 1) ping
                UI2(delegate { gauge.Caption = "Ping..."; gauge.Unit = "ms"; gauge.Reset(); lblMsg.Text = "Measuring latency..."; });
                List<double> rt = new List<double>();
                for (int i = 0; i < 8 && !cancel; i++)
                {
                    Stopwatch sw = Stopwatch.StartNew();
                    HttpWebRequest rq = (HttpWebRequest)WebRequest.Create("https://speed.cloudflare.com/__down?bytes=0");
                    rq.Timeout = 6000; rq.KeepAlive = true;
                    using (WebResponse rs = rq.GetResponse()) { }
                    sw.Stop();
                    if (i > 0) { rt.Add(sw.Elapsed.TotalMilliseconds); double cur = sw.Elapsed.TotalMilliseconds; UI2(delegate { gauge.Value = cur; }); }
                }
                if (rt.Count > 0)
                {
                    double mn = double.MaxValue, jit = 0; foreach (double d in rt) mn = Math.Min(mn, d);
                    for (int i = 1; i < rt.Count; i++) jit += Math.Abs(rt[i] - rt[i - 1]);
                    jit = rt.Count > 1 ? jit / (rt.Count - 1) : 0;
                    hPing = mn; hJit = jit;
                    UI2(delegate { lblPing.Text = mn.ToString("0") + " ms"; lblJit.Text = jit.ToString("0.0") + " ms"; lblPing.Accent = Q(mn, 30, 80, true); lblJit.Accent = Q(jit, 5, 15, true); });
                }
                // 2) download   3) upload
                if (!cancel) { mb = true; double d = Phase(false); hDown = d; UI2(delegate { lblDown.Text = d.ToString("0.0") + " Mbps"; lblDown.Accent = Q(d, 50, 10, false); }); }
                if (!cancel) { double u = Phase(true); hUp = u; UI2(delegate { lblUp.Text = u.ToString("0.0") + " Mbps"; lblUp.Accent = Q(u, 20, 5, false); }); }
            }
            catch (Exception ex) { err = ex.Message; }
            UI2(delegate
            {
                tm.Stop(); running = false; bStart.Text = "Start test";
                gauge.Caption = err != null ? "Failed" : (cancel ? "Cancelled" : "Done"); gauge.Unit = mb ? "Mbps" : "ms";
                lblMsg.Text = err != null ? "Could not measure (no internet or network block?): " + err : (cancel ? "Test cancelled." : "Test finished.");
                if (err == null && !cancel) { lblQual.Text = Verdict(); AddHist(); } else lblQual.Text = "-";
            });
        }

        long lastB; DateTime lastT; double ema;
        void Sample()
        {
            long b = System.Threading.Interlocked.Read(ref bytes); DateTime now = DateTime.UtcNow;
            double dt = (now - lastT).TotalSeconds;
            if (dt > 0.05)
            {
                double mbps = (b - lastB) * 8.0 / 1e6 / dt;
                ema = ema <= 0 ? mbps : ema * 0.6 + mbps * 0.4;
                gauge.Value = ema; lastB = b; lastT = now;
            }
        }

        // devolve a media (Mbps) depois de 1,5 s de aquecimento
        double Phase(bool up)
        {
            const int Secs = 10, Warm = 1500, N = 4;
            phErr = null;
            System.Threading.Interlocked.Exchange(ref bytes, 0); lastB = 0; ema = 0; lastT = DateTime.UtcNow;
            UI2(delegate { gauge.Reset(); gauge.Caption = up ? "Upload" : "Download"; gauge.Unit = "Mbps"; lblMsg.Text = up ? "Measuring upload..." : "Measuring download..."; tm.Start(); });
            DateTime end = DateTime.UtcNow.AddSeconds(Secs);
            List<HttpWebRequest> reqs = new List<HttpWebRequest>(); object rl = new object();
            List<System.Threading.Thread> ths = new List<System.Threading.Thread>();
            for (int i = 0; i < N; i++)
            {
                System.Threading.Thread t = new System.Threading.Thread(delegate ()
                {
                    byte[] buf = new byte[65536]; new Random().NextBytes(buf);
                    while (!cancel && DateTime.UtcNow < end)
                    {
                        try
                        {
                            HttpWebRequest rq = (HttpWebRequest)WebRequest.Create(up ? "https://speed.cloudflare.com/__up" : "https://speed.cloudflare.com/__down?bytes=50000000");
                            rq.Timeout = 15000; rq.ReadWriteTimeout = 8000; rq.Proxy = WebRequest.DefaultWebProxy;
                            lock (rl) reqs.Add(rq);
                            if (up)
                            {
                                rq.Method = "POST"; rq.ContentType = "application/octet-stream"; rq.AllowWriteStreamBuffering = false; rq.ContentLength = 25000000;
                                // v1.75: o ultimo bloco passava do tamanho anunciado e dava erro: a cada 25 MB a conexao caia e esperava 0,2 s (upload rapido media menos)
                                long sent = 0;
                                using (Stream s = rq.GetRequestStream())
                                    while (sent < 25000000 && !cancel && DateTime.UtcNow < end) { int nb = (int)Math.Min(buf.Length, 25000000 - sent); s.Write(buf, 0, nb); sent += nb; System.Threading.Interlocked.Add(ref bytes, nb); }
                                if (sent >= 25000000) using (rq.GetResponse()) { }   // le a resposta: a mesma conexao serve para o proximo envio
                            }
                            else
                                using (WebResponse rs = rq.GetResponse())
                                using (Stream s = rs.GetResponseStream())
                                {
                                    if ((rs.ContentType ?? "").StartsWith("text/html", StringComparison.OrdinalIgnoreCase)) throw new Exception("a web page came back instead of the test data (Wi-Fi login page or block)");
                                    int n;
                                    while (!cancel && DateTime.UtcNow < end && (n = s.Read(buf, 0, buf.Length)) > 0) System.Threading.Interlocked.Add(ref bytes, n);
                                }
                            rq.Abort();
                        }
                        catch (Exception ex) { if (cancel || DateTime.UtcNow >= end) break; phErr = ex.Message; System.Threading.Thread.Sleep(200); }
                    }
                });
                t.IsBackground = true; t.Start(); ths.Add(t);
            }
            long b0 = 0; DateTime t0 = DateTime.UtcNow.AddMilliseconds(Warm); bool marked = false;
            while (!cancel && DateTime.UtcNow < end)
            {
                if (!marked && DateTime.UtcNow >= t0) { b0 = System.Threading.Interlocked.Read(ref bytes); t0 = DateTime.UtcNow; marked = true; }
                System.Threading.Thread.Sleep(50);
            }
            long b1 = System.Threading.Interlocked.Read(ref bytes); DateTime t1 = DateTime.UtcNow;
            lock (rl) foreach (HttpWebRequest r in reqs) { try { r.Abort(); } catch (Exception) { } }
            foreach (System.Threading.Thread t in ths) t.Join(1500);
            UI2(delegate { tm.Stop(); });
            double secs = (t1 - t0).TotalSeconds;
            double mbps = marked && secs > 0.5 ? (b1 - b0) * 8.0 / 1e6 / secs : 0;
            // v1.71: nada passou = o servidor recusou ou algo bloqueou. Antes virava "0.0 Mbps", salvo no historico como "slow download"
            if (!cancel && mbps < 0.05) throw new Exception((up ? "upload" : "download") + " did not start" + (phErr != null ? " - " + phErr : ""));
            return mbps;
        }

        // ---------- informacoes (so ao clicar) ----------
        void ShowInfo()
        {
            if (MessageBox.Show("WARNING: the following information is PERSONAL.\n\nYour internal and external IP, MAC addresses, ISP, approximate city, Wi-Fi network name and DNS will appear.\nDo not share screenshots of this screen.\n\nShow it anyway?", "BunoTunner - Personal data", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            bInfo.Enabled = false; lblHint.Text = "Collecting information..."; lblHint.Visible = true; tbInfo.Visible = false;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string txt;
                try { txt = Gather(); } catch (Exception ex) { txt = "Error: " + ex.Message; }
                UI2(delegate { tbInfo.Text = txt; tbInfo.Visible = true; lblHint.Visible = false; bInfo.Enabled = true; tbInfo.SelectionStart = 0; });
            });
        }

        static string J(string json, string key)
        {
            Match m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value : "";
        }
        static string Get(string url)
        {
            HttpWebRequest rq = Net.Req(url, 8000);
            try
            {
                using (WebResponse rs = rq.GetResponse())
                using (StreamReader sr = new StreamReader(rs.GetResponseStream())) return sr.ReadToEnd();
            }
            catch (WebException ex) { Net.Close(ex); throw; }
        }
        static string Gather()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("=== This computer ===");
            sb.AppendLine("PC name: " + Environment.MachineName);
            sb.AppendLine("User: " + Environment.UserDomainName + "\\" + Environment.UserName);
            foreach (System.Net.NetworkInformation.NetworkInterface ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback) continue;
                if (ni.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                System.Net.NetworkInformation.IPInterfaceProperties ip = ni.GetIPProperties();
                sb.AppendLine();
                sb.AppendLine("--- Adapter: " + ni.Name + " ---");
                sb.AppendLine("Description: " + ni.Description);
                sb.AppendLine("Type: " + ni.NetworkInterfaceType + "   Link speed: " + (ni.Speed / 1000000) + " Mbps");
                string mac = ni.GetPhysicalAddress().ToString();
                if (mac.Length == 12) mac = Regex.Replace(mac, "(.{2})(?!$)", "$1-");
                sb.AppendLine("MAC: " + mac);
                foreach (System.Net.NetworkInformation.UnicastIPAddressInformation u in ip.UnicastAddresses)
                    sb.AppendLine((u.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? "IPv4: " : "IPv6: ") + u.Address + (u.IPv4Mask != null && u.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? "   mask " + u.IPv4Mask : ""));
                foreach (System.Net.NetworkInformation.GatewayIPAddressInformation gw in ip.GatewayAddresses) sb.AppendLine("Gateway: " + gw.Address);
                foreach (System.Net.IPAddress d in ip.DnsAddresses) sb.AppendLine("DNS: " + d);
                foreach (System.Net.IPAddress d in ip.DhcpServerAddresses) sb.AppendLine("DHCP server: " + d);
                if (!string.IsNullOrEmpty(ip.DnsSuffix)) sb.AppendLine("DNS suffix: " + ip.DnsSuffix);
            }
            int c;
            string wl = Proc.Run("netsh.exe", "wlan show interfaces", 6000, out c);
            if (c == 0 && wl.Length > 20) { sb.AppendLine(); sb.AppendLine("=== Wi-Fi ==="); sb.AppendLine(wl); }
            sb.AppendLine();
            sb.AppendLine("=== Internet (seen from outside) ===");
            try
            {
                string j = Get("https://ipinfo.io/json");
                sb.AppendLine("External IP: " + J(j, "ip"));
                string hn = J(j, "hostname"); if (hn.Length > 0) sb.AppendLine("Reverse host: " + hn);
                sb.AppendLine("Provider (ISP/ASN): " + J(j, "org"));
                sb.AppendLine("City: " + J(j, "city") + " - " + J(j, "region") + " - " + J(j, "country") + "  ZIP: " + J(j, "postal"));
                sb.AppendLine("Approximate location: " + J(j, "loc"));
                sb.AppendLine("Time zone: " + J(j, "timezone"));
            }
            catch (Exception ex) { sb.AppendLine("Could not look up the external IP: " + ex.Message); }
            try { string v6 = Get("https://api64.ipify.org").Trim(); sb.AppendLine("Preferred IP (v6 if available): " + v6); } catch (Exception) { }
            return sb.ToString();
        }
    }
}
