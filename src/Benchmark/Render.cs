// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Benchmark grafico (OpenGL, DirectX 12, Vulkan)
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
    //  Fundos estaticos dos temas (Neon e GTA VI: pixel art; Steampunk: tubos de cobre, manometros e engrenagens)
    // ------------------------------------------------------------------
    static class Fx
    {
        // Fundos dos temas (estaticos, sem animacao): Neon e GTA VI em pixel art, Steampunk em arte realista
        static List<Control> targets = new List<Control>();
        static Bitmap sNeon, sVice, sSteam;
        static bool failed;
        public static bool On { get { return (Xp.Theme >= 3 && Xp.Theme <= 4) || Xp.Theme == 6 || Xp.Theme == 7; } }

        // ---------- Realistic: fundo acrilico (papel de parede atras da janela, desfocado, 75% transparente com tom quente) ----------
        // O Windows nao deixa desenhar texto GDI nitido sobre o desfoque "de verdade" do DWM (o texto escuro some), entao o efeito e
        // feito como o Mica do Windows 11: o papel de parede da area de trabalho, desfocado e alinhado a posicao da janela na tela.
        // Contraste garantido: onde o papel de parede e escuro, o veu quente fica mais forte ate o fundo ficar claro o bastante p/ texto preto.
        static Bitmap acr; static Rectangle acrScreen; static bool acrHooked, acrFail;
        static readonly Color Warm = Color.FromArgb(255, 226, 196), WarmLight = Color.FromArgb(255, 243, 230);
        public static void ResetAcrylic() { Bitmap o = acr; acr = null; acrFail = false; if (o != null) try { o.Dispose(); } catch (Exception) { } }
        static Image Wallpaper()
        {
            string[] cand = new string[2];
            try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop")) cand[0] = k == null ? null : Convert.ToString(k.GetValue("WallPaper")); } catch (Exception) { }
            cand[1] = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper");
            foreach (string f in cand)
            {
                if (string.IsNullOrEmpty(f) || !File.Exists(f)) continue;
                try { using (FileStream fs = File.OpenRead(f)) using (Image im = Image.FromStream(fs)) return new Bitmap(im); } catch (Exception) { }
            }
            return null;
        }
        static Bitmap Acrylic()
        {
            if (acr != null || acrFail) return acr;
            try
            {
                if (!acrHooked)
                {
                    acrHooked = true;
                    Microsoft.Win32.SystemEvents.UserPreferenceChanged += delegate(object s, Microsoft.Win32.UserPreferenceChangedEventArgs e)
                    {
                        if (e.Category != Microsoft.Win32.UserPreferenceCategory.Desktop || Xp.Theme != 7) return;
                        ResetAcrylic(); foreach (Form f in new List<Form>(Xp.Forms)) try { f.Invalidate(true); } catch (Exception) { }
                    };
                }
                Rectangle vs = SystemInformation.VirtualScreen; const int K = 8;   // trabalha em 1/8 da resolucao (o desfoque e forte, nao perde nada)
                int w = Math.Max(16, vs.Width / K), h = Math.Max(16, vs.Height / K);
                Bitmap b = new Bitmap(w, h, PixelFormat.Format32bppRgb);
                Color desk = SystemColors.Desktop;
                using (Image wp = Wallpaper())
                using (Graphics g = Graphics.FromImage(b))
                {
                    g.Clear(desk); g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    if (wp != null)
                        foreach (Screen sc in Screen.AllScreens)
                        {
                            // "Preencher": cobre o monitor sem distorcer, cortando o excesso
                            Rectangle r = new Rectangle((sc.Bounds.X - vs.X) / K, (sc.Bounds.Y - vs.Y) / K, sc.Bounds.Width / K + 1, sc.Bounds.Height / K + 1);
                            double k = Math.Max(r.Width / (double)wp.Width, r.Height / (double)wp.Height);
                            int sw = (int)(r.Width / k), sh = (int)(r.Height / k);
                            g.DrawImage(wp, r, (wp.Width - sw) / 2, (wp.Height - sh) / 2, sw, sh, GraphicsUnit.Pixel);
                        }
                }
                BitmapData bd = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppRgb);
                int[] px = new int[w * h]; Marshal.Copy(bd.Scan0, px, 0, px.Length);
                for (int pass = 0; pass < 3; pass++) { BoxBlur(px, w, h, 4, true); BoxBlur(px, w, h, 4, false); }   // ~ desfoque gaussiano largo
                for (int i = 0; i < px.Length; i++)
                {
                    int c = px[i]; double r = (c >> 16) & 255, gg = (c >> 8) & 255, bb = c & 255;
                    // 75% papel de parede + 25% tom quente
                    r = r * 0.75 + Warm.R * 0.25; gg = gg * 0.75 + Warm.G * 0.25; bb = bb * 0.75 + Warm.B * 0.25;
                    // contraste: luminancia minima ~0,74 (texto preto fica >= 12:1)
                    double L = Lum(r, gg, bb), Lmin = 0.74;
                    if (L < Lmin)
                    {
                        double Lw = Lum(WarmLight.R, WarmLight.G, WarmLight.B), t = (Lmin - L) / Math.Max(0.01, Lw - L);
                        r += (WarmLight.R - r) * t; gg += (WarmLight.G - gg) * t; bb += (WarmLight.B - bb) * t;
                    }
                    px[i] = unchecked((int)0xFF000000) | ((int)Math.Min(255, r) << 16) | ((int)Math.Min(255, gg) << 8) | (int)Math.Min(255, bb);
                }
                Marshal.Copy(px, 0, bd.Scan0, px.Length); b.UnlockBits(bd);
                acr = b; acrScreen = vs;
            }
            catch (Exception) { acrFail = true; acr = null; }
            return acr;
        }
        static double Lin(double c) { c /= 255.0; return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }
        static double Lum(double r, double g, double b) { return 0.2126 * Lin(r) + 0.7152 * Lin(g) + 0.0722 * Lin(b); }
        static void BoxBlur(int[] px, int w, int h, int rad, bool horiz)
        {
            int n = horiz ? w : h, lines = horiz ? h : w; int[] tmp = new int[n * 3];
            for (int l = 0; l < lines; l++)
            {
                for (int i = 0; i < n; i++) { int c = px[horiz ? l * w + i : i * w + l]; tmp[i * 3] = (c >> 16) & 255; tmp[i * 3 + 1] = (c >> 8) & 255; tmp[i * 3 + 2] = c & 255; }
                for (int i = 0; i < n; i++)
                {
                    int sr = 0, sg = 0, sb = 0, cnt = 0;
                    for (int k = -rad; k <= rad; k++) { int j = Math.Max(0, Math.Min(n - 1, i + k)); sr += tmp[j * 3]; sg += tmp[j * 3 + 1]; sb += tmp[j * 3 + 2]; cnt++; }
                    px[horiz ? l * w + i : i * w + l] = unchecked((int)0xFF000000) | ((sr / cnt) << 16) | ((sg / cnt) << 8) | (sb / cnt);
                }
            }
        }
        // o acrilico so vai nas areas com a cor de fundo do tema (nao no painel lateral, listas, graficos...)
        public static bool Acrylic(Control c)
        {
            if (Xp.Theme != 7 || c == null || c.BackColor.ToArgb() != Xp.Face.ToArgb()) return false;
            for (Control p = c; p != null; p = p.Parent) if (p is TaskPane) return false;
            return true;
        }
        // desenha o pedaco do acrilico que fica atras do controle (posicao real na tela)
        public static bool DrawAcrylic(Control c, Graphics g)
        {
            Bitmap a = Acrylic(); if (a == null || !c.IsHandleCreated) return false;
            try
            {
                Point sp = c.PointToScreen(Point.Empty);
                float kx = a.Width / (float)acrScreen.Width, ky = a.Height / (float)acrScreen.Height;
                RectangleF src = new RectangleF((sp.X - acrScreen.X) * kx, (sp.Y - acrScreen.Y) * ky, c.Width * kx, c.Height * ky);
                InterpolationMode oi = g.InterpolationMode; PixelOffsetMode op = g.PixelOffsetMode;
                g.InterpolationMode = InterpolationMode.Bilinear; g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(a, new RectangleF(0, 0, c.Width, c.Height), src, GraphicsUnit.Pixel);
                g.InterpolationMode = oi; g.PixelOffsetMode = op;
                return true;
            }
            catch (Exception) { return false; }
        }
        static Color A(int a, int r, int g, int b) { return Color.FromArgb(Math.Max(0, Math.Min(255, a)), r, g, b); }
        static Color Hex(int rgb) { return Color.FromArgb((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }
        static Color HexA(int a, int rgb) { return Color.FromArgb(a, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }
        static Color Ramp(Color[] st, double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            double f = t * (st.Length - 1);
            int i = (int)f;
            if (i >= st.Length - 1) return st[st.Length - 1];
            return Util.Mix(st[i], st[i + 1], f - i);
        }

        // paginas com rolagem: o Windows move os pixels ja desenhados, mas a arte de fundo e fixa; entao repinta tudo apos rolar
        static readonly HashSet<Control> scrollHooked = new HashSet<Control>();
        public static void HookScroll(Control c)
        {
            ScrollableControl sc = c as ScrollableControl;
            if (sc == null || !sc.AutoScroll || !scrollHooked.Add(c)) return;
            Control cc = c;
            Action redraw = delegate
            {
                if (!On) return;
                try { cc.BeginInvoke(new Action(delegate { if (!cc.IsDisposed) { cc.Invalidate(true); cc.Update(); } })); } catch (Exception) { }
            };
            sc.Scroll += delegate { redraw(); };
            sc.MouseWheel += delegate { redraw(); };
            sc.Disposed += delegate { scrollHooked.Remove(cc); };
        }

        public static void Hook(Control c)
        {
            if (targets.Contains(c)) return;
            targets.Add(c);
            c.Disposed += delegate { targets.Remove(c); };
            if (c.GetType() == typeof(Panel))
            {
                try { typeof(Control).GetProperty("DoubleBuffered", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(c, true, null); } catch (Exception) { }
                c.Paint += delegate(object s, PaintEventArgs e) { Draw(c, e.Graphics); };
            }
        }

        static Bitmap Scene()
        {
            if (failed) return null;
            try
            {
                switch (Xp.Theme)
                {
                    case 3: if (sNeon == null) sNeon = MakeNeon(); return sNeon;
                    case 4: if (sSteam == null) sSteam = MakeSteam(); return sSteam;
                    case 6: if (sVice == null) sVice = MakeVice(); return sVice;
                }
            }
            catch (Exception) { failed = true; }
            return null;
        }

        public static void Draw(Control c, Graphics g)
        {
            if (Xp.Theme == 7) { if (Acrylic(c)) DrawAcrylic(c, g); return; }
            if (!On || Xp.Theme == 3 || Xp.Theme == 4 || Xp.Theme == 6) return; // sem imagem de fundo
            Form f = c.FindForm();
            if (f == null) return;
            Bitmap sc = Scene();
            if (sc == null) return;
            GraphicsState st = g.Save();
            try
            {
                Point p = f.PointToClient(c.PointToScreen(Point.Empty));
                g.TranslateTransform(-p.X, -p.Y);
                Rectangle R = f.ClientRectangle;
                g.InterpolationMode = Xp.Theme == 4 ? InterpolationMode.HighQualityBilinear : InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                // proporcao original preservada: a imagem cobre a janela sem esticar (corta o excesso, centralizado)
                double k = Math.Max(R.Width / (double)sc.Width, R.Height / (double)sc.Height);
                int sw = Math.Min(sc.Width, (int)Math.Ceiling(R.Width / k)), sh = Math.Min(sc.Height, (int)Math.Ceiling(R.Height / k));
                g.DrawImage(sc, R, (sc.Width - sw) / 2, (sc.Height - sh) / 2, sw, sh, GraphicsUnit.Pixel);
                int va = Xp.Theme == 3 ? 212 : Xp.Theme == 6 ? 218 : 165;
                using (SolidBrush veil = new SolidBrush(A(va, Xp.Face.R, Xp.Face.G, Xp.Face.B))) g.FillRectangle(veil, R);
            }
            catch (Exception) { }
            g.Restore(st);
        }

        // ================= pixel art =================
        static readonly int[] Bay = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };

        static void Sky(Bitmap b, int y0, int y1, Color[] st, int levels)
        {
            for (int y = y0; y < y1; y++)
                for (int x = 0; x < b.Width; x++)
                {
                    double f = (y - y0) / (double)(y1 - y0) * levels;
                    int lo = (int)f;
                    if (f - lo > (Bay[(y & 3) * 4 + (x & 3)] + 0.5) / 16.0) lo++;
                    b.SetPixel(x, y, Ramp(st, Math.Min(1.0, lo / (double)levels)));
                }
        }
        static void Rc(Graphics g, Color c, int x, int y, int w, int h)
        {
            using (SolidBrush s = new SolidBrush(c)) g.FillRectangle(s, x, y, w, h);
        }
        static Graphics PxG(Bitmap b)
        {
            Graphics g = Graphics.FromImage(b);
            g.SmoothingMode = SmoothingMode.None;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.CompositingQuality = CompositingQuality.HighSpeed;
            return g;
        }
        static void Disc(Graphics g, int cx, int cy, int r, Color top, Color bot, int cutFrom, int cutStep)
        {
            for (int dy = -r; dy <= r; dy++)
            {
                if (cutStep > 0 && dy > cutFrom && ((dy - cutFrom) % 8) < ((dy - cutFrom) / cutStep + 1)) continue;
                int dx = (int)Math.Sqrt(r * r - dy * dy + 0.0);
                Rc(g, Util.Mix(top, bot, (dy + r) / (2.0 * r)), cx - dx, cy + dy, dx * 2 + 1, 1);
            }
        }
        // linha "pixelada" (sem suavizacao)
        static void PLine(Graphics g, Color c, int x0, int y0, int x1, int y1, int th)
        {
            int dx = Math.Abs(x1 - x0), dy = Math.Abs(y1 - y0), sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1, err = dx - dy;
            using (SolidBrush s = new SolidBrush(c))
                while (true)
                {
                    g.FillRectangle(s, x0, y0, th, th);
                    if (x0 == x1 && y0 == y1) break;
                    int e2 = 2 * err;
                    if (e2 > -dy) { err -= dy; x0 += sx; }
                    if (e2 < dx) { err += dx; y0 += sy; }
                }
        }
        static void PalmPx(Graphics g, int bx, int by, int h, double lean, Color trunk, Color ring, Color leaf, Color leafHi)
        {
            int cx = bx, cy = by;
            for (int i = 0; i <= h; i++)
            {
                double u = i / (double)h;
                cx = bx + (int)(lean * u * u * h * 0.5);
                cy = by - i;
                int w = i < h / 5 ? 4 : 3;
                Rc(g, i % 6 == 0 ? ring : trunk, cx - w / 2, cy, w, 1);
            }
            double[] ang = { 8, 38, 66, 96, 126, 154, 178, -14, 200 };
            double L = h * 0.46;
            for (int k = 0; k < ang.Length; k++)
            {
                double a = ang[k] * Math.PI / 180;
                for (int s = 0; s <= (int)L; s++)
                {
                    double t = s / L;
                    int x = cx + (int)(Math.Cos(a) * L * t);
                    int y = cy - (int)(Math.Sin(a) * L * t) + (int)(L * 0.75 * t * t);
                    Rc(g, leaf, x, y, 2, 2);
                    if (s % 3 == 0 && s > 3)
                    {
                        int d = t < 0.6 ? 3 : 2;
                        Rc(g, leaf, x - d, y + d, 1, 2);
                        Rc(g, leaf, x + d, y + d, 1, 2);
                        Rc(g, leafHi, x, y - 1, 1, 1);
                    }
                }
            }
            Rc(g, leaf, cx - 2, cy - 1, 5, 4);
            Rc(g, ring, cx - 2, cy + 3, 2, 2); Rc(g, ring, cx + 1, cy + 3, 2, 2);
        }

        static Bitmap MakeNeon()
        {
            const int W = 360, H = 250, HZ = 168;
            Bitmap b = new Bitmap(W, H);
            Random r = new Random(7);
            Sky(b, 0, 150, new Color[] { Hex(0x07021a), Hex(0x1a0838), Hex(0x4a0f6e), Hex(0xb0188a), Hex(0xff3d9a) }, 14);
            Color[] wc = { Hex(0x2ef9ff), Hex(0xffd23f), Hex(0xff3da8), Hex(0x9d5cff) };
            using (Graphics g = PxG(b))
            {
                Rc(g, Hex(0xff3d9a), 0, 150, W, HZ - 150);
                for (int i = 0; i < 90; i++)
                {
                    int x = r.Next(W), y = r.Next(120);
                    Color c = r.Next(3) == 0 ? Hex(0x7df9ff) : Color.White;
                    Rc(g, A(255 - y * 2, c.R, c.G, c.B), x, y, 1, 1);
                    if (i % 10 == 0) { Rc(g, A(180, c.R, c.G, c.B), x - 1, y, 3, 1); Rc(g, A(180, c.R, c.G, c.B), x, y - 1, 1, 3); }
                }
                // sol de neon com listras
                Disc(g, 252, 120, 46, Hex(0xffe45c), Hex(0xff2e93), 6, 11);
                // predios ao fundo
                int xx = 0;
                while (xx < W)
                {
                    int w = r.Next(9, 22), h = r.Next(25, 80);
                    Rc(g, Hex(0x2a0b4e), xx, 152 - h, w, h);
                    Rc(g, Hex(0x3e1272), xx, 152 - h, w, 1);
                    for (int wy = 152 - h + 3; wy < 148; wy += 4)
                        for (int wx = xx + 2; wx < xx + w - 2; wx += 4)
                            if (r.Next(5) == 0) Rc(g, Hex(0x8a2aa8), wx, wy, 1, 2);
                    xx += w - (r.Next(3) == 0 ? 3 : 0);
                }
                // predios da frente com janelas e letreiros
                xx = -4;
                while (xx < W)
                {
                    int w = r.Next(14, 34), h = r.Next(50, 118), top = HZ - h;
                    Rc(g, Hex(0x0e0620), xx, top, w, h);
                    Rc(g, Hex(0x2b1257), xx, top, 1, h);
                    Rc(g, Hex(0x1c0c3a), xx, top, w, 1);
                    if (r.Next(3) == 0)
                    {
                        Rc(g, Hex(0x0e0620), xx + w / 2, top - 10, 1, 10);
                        Rc(g, Hex(0xff2040), xx + w / 2, top - 11, 1, 1);
                    }
                    for (int wy = top + 4; wy < HZ - 4; wy += 4)
                        for (int wx = xx + 3; wx < xx + w - 3; wx += 3)
                            if (r.Next(4) == 0) Rc(g, wc[r.Next(4)], wx, wy, 2, 2);
                    if (w >= 20 && r.Next(2) == 0)
                    {
                        Color sc = wc[r.Next(3)];
                        int sx = xx + w - 7, sy = top + 8;
                        Rc(g, A(55, sc.R, sc.G, sc.B), sx - 2, sy - 2, 9, 26);
                        Rc(g, sc, sx, sy, 5, 1); Rc(g, sc, sx, sy + 21, 5, 1); Rc(g, sc, sx, sy, 1, 22); Rc(g, sc, sx + 4, sy, 1, 22);
                        for (int q = 3; q < 20; q += 4) Rc(g, Color.White, sx + 2, sy + q, 1, 2);
                    }
                    xx += w + r.Next(0, 4);
                }
                // rua molhada
                Rc(g, Hex(0x12052a), 0, HZ, W, H - HZ);
                for (int y = HZ + 2; y < H; y += 3)
                {
                    int x1 = r.Next(W), len = r.Next(14, 70);
                    Color c = wc[r.Next(3)];
                    Rc(g, A(70, c.R, c.G, c.B), x1, y, len, 1);
                }
                using (Pen p = new Pen(HexA(190, 0xff2e93), 1f))
                {
                    for (int k = -16; k <= 16; k++) g.DrawLine(p, 180 + k * 3, HZ, 180 + k * 46, H);
                }
                using (Pen p = new Pen(HexA(170, 0x2ef9ff), 1f))
                {
                    for (int i = 1; i <= 9; i++)
                    {
                        int y = HZ + (int)(Math.Pow(i / 9.0, 2) * (H - HZ - 1));
                        g.DrawLine(p, 0, y, W, y);
                    }
                }
                // chuva
                for (int i = 0; i < 140; i++)
                {
                    int x = r.Next(W), y = r.Next(H - 8);
                    Rc(g, HexA(90, 0x9fe8ff), x, y, 1, 2);
                    Rc(g, HexA(60, 0x9fe8ff), x - 1, y + 2, 1, 2);
                }
            }
            return b;
        }

        static Bitmap MakeVice()
        {
            const int W = 360, H = 250, HZ = 142;
            Bitmap b = new Bitmap(W, H);
            Random r = new Random(11);
            Sky(b, 0, HZ, new Color[] { Hex(0x1a0b3d), Hex(0x5a1b7a), Hex(0xc4357e), Hex(0xff6a5c), Hex(0xffb347), Hex(0xffe29a) }, 18);
            Sky(b, HZ, 192, new Color[] { Hex(0xff8a6b), Hex(0xd23a86), Hex(0x6b1b8c), Hex(0x2a0f5c) }, 12);
            using (Graphics g = PxG(b))
            {
                for (int i = 0; i < 40; i++) { int x = r.Next(W), y = r.Next(40); Rc(g, A(230 - y * 4, 255, 255, 255), x, y, 1, 1); }
                // sol
                Disc(g, 180, 126, 48, Hex(0xfff3a0), Hex(0xff5e7e), 4, 9);
                Rc(g, Hex(0xffb347), 0, HZ - 1, W, 1);
                // nuvens em barras
                int[][] cl = { new int[] { 30, 60, 52, 3 }, new int[] { 260, 48, 60, 3 }, new int[] { 70, 84, 38, 2 }, new int[] { 230, 92, 46, 2 }, new int[] { 140, 40, 34, 2 }, new int[] { 300, 100, 40, 2 } };
                foreach (int[] q in cl)
                {
                    Rc(g, HexA(210, 0xff8fb8), q[0], q[1], q[2], q[3]);
                    Rc(g, HexA(210, 0xffd0e0), q[0] + 3, q[1] - 1, q[2] - 8, 1);
                    Rc(g, HexA(160, 0x5a1b7a), q[0] + 6, q[1] + q[3], q[2] - 10, 1);
                }
                // skyline art deco ao fundo
                Color[] pa = { Hex(0xff8fb8), Hex(0x4ee3d0), Hex(0xc9a0ff), Hex(0xffc0a0) };
                int xx = 4;
                while (xx < W - 8)
                {
                    int w = r.Next(10, 20), h = r.Next(14, 46);
                    Color c = Util.Mix(pa[r.Next(4)], Hex(0x8a3a8a), 0.45);
                    Rc(g, c, xx, HZ - h, w, h);
                    Rc(g, Util.Mix(c, Color.White, 0.35), xx, HZ - h, w, 1);
                    Rc(g, Util.Mix(c, Color.Black, 0.3), xx + w - 2, HZ - h, 2, h);
                    if (r.Next(3) == 0) { Rc(g, c, xx + 2, HZ - h - 4, w - 4, 4); Rc(g, Util.Mix(c, Color.White, 0.3), xx + 2, HZ - h - 4, w - 4, 1); }
                    for (int wy = HZ - h + 3; wy < HZ - 2; wy += 3)
                        for (int wx = xx + 2; wx < xx + w - 3; wx += 3)
                            if (r.Next(3) == 0) Rc(g, HexA(200, 0xfff3a0), wx, wy, 1, 1);
                    if (r.Next(6) == 0) { Rc(g, c, xx + w / 2, HZ - h - 14, 1, 14); }
                    xx += w + r.Next(0, 3);
                }
                // reflexo do sol no mar
                for (int y = HZ + 1; y < 190; y += 2)
                {
                    double t = (y - HZ) / 48.0;
                    int w = (int)(70 * (1 - t * 0.6)) + r.Next(-6, 7);
                    int off = r.Next(-3, 4);
                    Rc(g, A((int)(230 - t * 90), 255, 226, 150), 180 - w / 2 + off, y, Math.Max(4, w), 1);
                }
                for (int y = HZ + 4; y < 190; y += 5)
                    Rc(g, HexA(120, 0xffb0c8), r.Next(W), y, r.Next(6, 22), 1);
                // faixa de areia e rua
                Rc(g, Hex(0xf4b8a0), 0, 192, W, 6);
                Rc(g, Hex(0xd88a8a), 0, 196, W, 2);
                Rc(g, Hex(0x2a1546), 0, 198, W, H - 198);
                Rc(g, Hex(0xff3da8), 0, 198, W, 1);
                Rc(g, Hex(0x2ef9ff), 0, 199, W, 1);
                for (int x = 6; x < W; x += 34) Rc(g, Hex(0xfff3a0), x, 226, 18, 2);
                for (int x = 0; x < W; x += 5) Rc(g, Hex(0x3a1c60), x + (x / 5) % 2 * 2, 236 + (x / 5) % 3 * 3, 3, 1);
                // palmeiras (silhuetas)
                Color tr = Hex(0x1c0a33), rg = Hex(0x321452), lf = Hex(0x14072a), lh = Hex(0x4b1f6e);
                PalmPx(g, 38, 214, 132, -0.35, tr, rg, lf, lh);
                PalmPx(g, 96, 210, 84, 0.3, tr, rg, lf, lh);
                PalmPx(g, 324, 216, 150, 0.4, tr, rg, lf, lh);
                PalmPx(g, 276, 208, 78, -0.25, tr, rg, lf, lh);
                // conversivel na orla
                int cx = 196, cy = 212;
                Rc(g, HexA(110, 0x2ef9ff), cx - 2, cy + 11, 66, 2);
                Rc(g, Hex(0x1a0b2e), cx, cy + 3, 62, 8);
                Rc(g, Hex(0x1a0b2e), cx + 4, cy - 1, 18, 4); Rc(g, Hex(0x1a0b2e), cx + 20, cy - 3, 14, 6);
                Rc(g, Hex(0xff3da8), cx, cy + 6, 62, 1);
                Rc(g, Hex(0x7df9ff), cx + 22, cy - 2, 9, 3);
                Rc(g, Hex(0xff2040), cx - 1, cy + 4, 2, 2); Rc(g, Hex(0xfff3a0), cx + 61, cy + 5, 2, 2);
                foreach (int wx in new int[] { cx + 10, cx + 48 })
                {
                    Rc(g, Hex(0x0a0418), wx - 4, cy + 7, 9, 7); Rc(g, Hex(0x0a0418), wx - 3, cy + 6, 7, 9);
                    Rc(g, Hex(0x2ef9ff), wx - 1, cy + 9, 3, 3);
                }
            }
            return b;
        }

        // ================= Steampunk (arte realista, estatica) =================
        static Color Cu(double f)
        {
            return Ramp(new Color[] { Hex(0x3a1c08), Hex(0x8a4a1c), Hex(0xd98a4a), Hex(0xf6c79a), Hex(0xb5601f), Hex(0x5a2c0e), Hex(0x2a1306) }, f);
        }
        static void PipeLine(Graphics g, float x1, float y1, float x2, float y2, float th)
        {
            double dx = x2 - x1, dy = y2 - y1, len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 0.5) return;
            float nx = (float)(-dy / len), ny = (float)(dx / len);
            int n = Math.Max(2, (int)th);
            for (int i = 0; i <= n; i++)
            {
                float o = i - th / 2f;
                using (Pen p = new Pen(Cu(i / (double)n), 1.7f)) g.DrawLine(p, x1 + nx * o, y1 + ny * o, x2 + nx * o, y2 + ny * o);
            }
        }
        static void PipeArc(Graphics g, float cx, float cy, float r, float a0, float sweep, float th)
        {
            int n = Math.Max(2, (int)th);
            for (int i = 0; i <= n; i++)
            {
                float rr = r + i - th / 2f;
                using (Pen p = new Pen(Cu(i / (double)n), 1.7f)) g.DrawArc(p, cx - rr, cy - rr, 2 * rr, 2 * rr, a0, sweep);
            }
        }
        static void Bolt(Graphics g, float x, float y, float r)
        {
            using (SolidBrush d = new SolidBrush(A(200, 30, 16, 4))) g.FillEllipse(d, x - r - 0.6f, y - r - 0.3f, 2 * r + 1.4f, 2 * r + 1.4f);
            RectangleF rc = new RectangleF(x - r, y - r, 2 * r, 2 * r);
            using (LinearGradientBrush lb = new LinearGradientBrush(rc, Hex(0xf5da92), Hex(0x6a4510), 45f)) g.FillEllipse(lb, rc);
            using (SolidBrush h = new SolidBrush(A(200, 255, 245, 210))) g.FillEllipse(h, x - r * 0.5f, y - r * 0.55f, r * 0.5f, r * 0.4f);
        }
        static void Collar(Graphics g, float cx, float cy, float len, float th, bool horiz)
        {
            float w = horiz ? len : th + 10, h = horiz ? th + 10 : len;
            RectangleF rc = new RectangleF(cx - w / 2, cy - h / 2, w, h);
            using (SolidBrush sh = new SolidBrush(A(90, 0, 0, 0))) g.FillRectangle(sh, rc.X + 3, rc.Y + 4, rc.Width, rc.Height);
            using (LinearGradientBrush lb = new LinearGradientBrush(rc, Hex(0xf1d487), Hex(0x6e4a12), horiz ? 90f : 0f))
            {
                ColorBlend cb = new ColorBlend(5);
                cb.Positions = new float[] { 0f, 0.2f, 0.45f, 0.75f, 1f };
                cb.Colors = new Color[] { Hex(0x7a5416), Hex(0xe9c46c), Hex(0xfbe9b0), Hex(0xb98a2a), Hex(0x4e330a) };
                lb.InterpolationColors = cb;
                g.FillRectangle(lb, rc);
            }
            using (Pen e = new Pen(A(230, 40, 22, 6), 1.2f)) g.DrawRectangle(e, rc.X, rc.Y, rc.Width, rc.Height);
            if (horiz) { Bolt(g, cx, rc.Y + 4, 2.4f); Bolt(g, cx, rc.Bottom - 4, 2.4f); }
            else { Bolt(g, rc.X + 4, cy, 2.4f); Bolt(g, rc.Right - 4, cy, 2.4f); }
        }
        static void Joint(Graphics g, float cx, float cy, float r)
        {
            using (SolidBrush sh = new SolidBrush(A(90, 0, 0, 0))) g.FillEllipse(sh, cx - r + 3, cy - r + 4, 2 * r, 2 * r);
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddEllipse(cx - r, cy - r, 2 * r, 2 * r);
                using (PathGradientBrush pb = new PathGradientBrush(gp))
                {
                    pb.CenterColor = Hex(0xfbe9b0); pb.SurroundColors = new Color[] { Hex(0x5a3a0c) };
                    pb.CenterPoint = new PointF(cx - r * 0.35f, cy - r * 0.4f);
                    g.FillPath(pb, gp);
                }
            }
            using (Pen e = new Pen(A(220, 40, 22, 6), 1.2f)) g.DrawEllipse(e, cx - r, cy - r, 2 * r, 2 * r);
            for (int k = 0; k < 6; k++) Bolt(g, cx + (float)Math.Cos(k * Math.PI / 3) * r * 0.62f, cy + (float)Math.Sin(k * Math.PI / 3) * r * 0.62f, 1.8f);
        }
        static PointF[] GearPts(float cx, float cy, float r, int n, double ang)
        {
            PointF[] pts = new PointF[n * 4];
            double w = 2 * Math.PI / n;
            for (int i = 0; i < n; i++)
            {
                double a0 = ang + i * w;
                double[] aa = { a0, a0 + w * 0.16, a0 + w * 0.40, a0 + w * 0.56 };
                float[] rr = { r * 0.84f, r, r, r * 0.84f };
                for (int k = 0; k < 4; k++) pts[i * 4 + k] = new PointF(cx + (float)(Math.Cos(aa[k]) * rr[k]), cy + (float)(Math.Sin(aa[k]) * rr[k]));
            }
            return pts;
        }
        static void GearR(Graphics g, float cx, float cy, float r, int n, double rot, Color lite, Color dark)
        {
            PointF[] pts = GearPts(cx, cy, r, n, rot);
            PointF[] sh = new PointF[pts.Length];
            for (int i = 0; i < pts.Length; i++) sh[i] = new PointF(pts[i].X + r * 0.07f, pts[i].Y + r * 0.1f);
            using (SolidBrush sb = new SolidBrush(A(100, 0, 0, 0))) g.FillPolygon(sb, sh);
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddPolygon(pts);
                using (PathGradientBrush pb = new PathGradientBrush(gp))
                {
                    pb.CenterColor = lite; pb.SurroundColors = new Color[] { dark };
                    pb.CenterPoint = new PointF(cx - r * 0.3f, cy - r * 0.3f);
                    g.FillPath(pb, gp);
                }
            }
            using (Pen e = new Pen(A(230, 38, 20, 6), Math.Max(1.2f, r * 0.02f))) g.DrawPolygon(e, pts);
            float ri = r * 0.72f, rh = r * 0.2f;
            // vazados entre os raios
            using (SolidBrush hole = new SolidBrush(A(200, 22, 12, 4))) g.FillEllipse(hole, cx - ri, cy - ri, 2 * ri, 2 * ri);
            using (Pen p = new Pen(A(255, 120, 74, 24), r * 0.07f)) g.DrawEllipse(p, cx - ri, cy - ri, 2 * ri, 2 * ri);
            using (Pen p = new Pen(A(200, 245, 205, 130), 1.2f)) g.DrawEllipse(p, cx - ri - r * 0.03f, cy - ri - r * 0.03f, 2 * ri, 2 * ri);
            int spokes = n >= 10 ? 6 : 5;
            for (int k = 0; k < spokes; k++)
            {
                double a = rot + k * 2 * Math.PI / spokes;
                float x1 = cx + (float)Math.Cos(a) * rh, y1 = cy + (float)Math.Sin(a) * rh, x2 = cx + (float)Math.Cos(a) * ri, y2 = cy + (float)Math.Sin(a) * ri;
                using (Pen p = new Pen(A(255, 70, 40, 12), r * 0.15f)) g.DrawLine(p, x1 + 1.5f, y1 + 2f, x2 + 1.5f, y2 + 2f);
                using (Pen p = new Pen(Util.Mix(dark, lite, 0.55), r * 0.12f)) g.DrawLine(p, x1, y1, x2, y2);
                using (Pen p = new Pen(A(190, 250, 225, 170), Math.Max(1f, r * 0.03f))) g.DrawLine(p, x1 - 1, y1 - 1, x2 - 1, y2 - 1);
            }
            using (GraphicsPath hp = new GraphicsPath())
            {
                hp.AddEllipse(cx - rh, cy - rh, 2 * rh, 2 * rh);
                using (PathGradientBrush pb = new PathGradientBrush(hp))
                {
                    pb.CenterColor = Hex(0xfbe9b0); pb.SurroundColors = new Color[] { Hex(0x6a4510) };
                    pb.CenterPoint = new PointF(cx - rh * 0.35f, cy - rh * 0.4f);
                    g.FillPath(pb, hp);
                }
            }
            using (Pen e = new Pen(A(230, 38, 20, 6), 1.2f)) g.DrawEllipse(e, cx - rh, cy - rh, 2 * rh, 2 * rh);
            Bolt(g, cx, cy, Math.Max(2.4f, rh * 0.38f));
        }
        static void GaugeR(Graphics g, float cx, float cy, float r, double v, string unit, bool nums)
        {
            using (SolidBrush sh = new SolidBrush(A(100, 0, 0, 0))) g.FillEllipse(sh, cx - r + 5, cy - r + 7, 2 * r, 2 * r);
            RectangleF rb = new RectangleF(cx - r, cy - r, 2 * r, 2 * r);
            using (LinearGradientBrush lb = new LinearGradientBrush(rb, Hex(0xf6dc96), Hex(0x6b4410), 45f))
            {
                ColorBlend cb = new ColorBlend(4);
                cb.Positions = new float[] { 0f, 0.3f, 0.6f, 1f };
                cb.Colors = new Color[] { Hex(0xfbe9b0), Hex(0xc99a3c), Hex(0x7a5416), Hex(0xd8aa50) };
                lb.InterpolationColors = cb;
                g.FillEllipse(lb, rb);
            }
            using (Pen e = new Pen(A(230, 38, 20, 6), 1.5f)) g.DrawEllipse(e, rb.X, rb.Y, rb.Width, rb.Height);
            float r2 = r * 0.86f, r3 = r * 0.8f;
            using (SolidBrush d = new SolidBrush(Hex(0x2a1708))) g.FillEllipse(d, cx - r2, cy - r2, 2 * r2, 2 * r2);
            using (GraphicsPath fp = new GraphicsPath())
            {
                fp.AddEllipse(cx - r3, cy - r3, 2 * r3, 2 * r3);
                using (PathGradientBrush pb = new PathGradientBrush(fp))
                {
                    pb.CenterColor = Hex(0xf9efd0); pb.SurroundColors = new Color[] { Hex(0xc2a972) };
                    g.FillPath(pb, fp);
                }
            }
            using (Pen rz = new Pen(A(210, 176, 32, 22), r * 0.07f)) g.DrawArc(rz, cx - r * 0.7f, cy - r * 0.7f, r * 1.4f, r * 1.4f, 135 + 27 * 8, 54);
            for (int i = 0; i <= 40; i++)
            {
                double a = (135 + i * 6.75) * Math.PI / 180;
                bool major = i % 4 == 0;
                float r1 = r * 0.76f, rt = r * (major ? 0.62f : 0.69f);
                using (Pen tk = new Pen(A(240, 50, 28, 10), major ? Math.Max(1.4f, r * 0.03f) : 1f))
                    g.DrawLine(tk, cx + (float)(Math.Cos(a) * r1), cy + (float)(Math.Sin(a) * r1), cx + (float)(Math.Cos(a) * rt), cy + (float)(Math.Sin(a) * rt));
            }
            if (nums)
                using (Font f = new Font("Georgia", Math.Max(6f, r * 0.15f), FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush tb = new SolidBrush(Hex(0x3a200a)))
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                    for (int i = 0; i <= 10; i += 2)
                    {
                        double a = (135 + i * 27) * Math.PI / 180;
                        g.DrawString((i * 10).ToString(), f, tb, cx + (float)(Math.Cos(a) * r * 0.48), cy + (float)(Math.Sin(a) * r * 0.48), sf);
                    }
                }
            using (Font f2 = new Font("Georgia", Math.Max(6f, r * 0.12f), FontStyle.Italic, GraphicsUnit.Pixel))
            using (SolidBrush tb2 = new SolidBrush(Hex(0x4a2c10)))
            using (StringFormat sf2 = new StringFormat())
            {
                sf2.Alignment = StringAlignment.Center; sf2.LineAlignment = StringAlignment.Center;
                g.DrawString(unit, f2, tb2, cx, cy + r * 0.3f, sf2);
            }
            double na = (135 + v * 270) * Math.PI / 180;
            float cs = (float)Math.Cos(na), sn = (float)Math.Sin(na);
            PointF tip = new PointF(cx + cs * r * 0.7f, cy + sn * r * 0.7f), tail = new PointF(cx - cs * r * 0.2f, cy - sn * r * 0.2f);
            PointF b1 = new PointF(cx - sn * r * 0.05f, cy + cs * r * 0.05f), b2 = new PointF(cx + sn * r * 0.05f, cy - cs * r * 0.05f);
            using (SolidBrush ns = new SolidBrush(A(110, 0, 0, 0))) g.FillPolygon(ns, new PointF[] { new PointF(tip.X + 2, tip.Y + 3), new PointF(b1.X + 2, b1.Y + 3), new PointF(tail.X + 2, tail.Y + 3), new PointF(b2.X + 2, b2.Y + 3) });
            using (SolidBrush nb = new SolidBrush(Hex(0x8a1a10))) g.FillPolygon(nb, new PointF[] { tip, b1, tail, b2 });
            using (GraphicsPath hp = new GraphicsPath())
            {
                float hr = r * 0.09f;
                hp.AddEllipse(cx - hr, cy - hr, 2 * hr, 2 * hr);
                using (PathGradientBrush pb = new PathGradientBrush(hp)) { pb.CenterColor = Hex(0xfbe9b0); pb.SurroundColors = new Color[] { Hex(0x6a4510) }; g.FillPath(pb, hp); }
            }
            using (LinearGradientBrush gl = new LinearGradientBrush(new RectangleF(cx - r * 0.72f, cy - r * 0.8f, r * 1.1f, r * 0.9f), A(120, 255, 255, 255), A(0, 255, 255, 255), 90f))
                g.FillEllipse(gl, cx - r * 0.72f, cy - r * 0.8f, r * 1.1f, r * 0.9f);
            for (int k = 0; k < 4; k++)
            {
                double a = (45 + 90 * k) * Math.PI / 180;
                Bolt(g, cx + (float)Math.Cos(a) * r * 0.93f, cy + (float)Math.Sin(a) * r * 0.93f, Math.Max(1.6f, r * 0.045f));
            }
        }
        static void Valve(Graphics g, float cx, float cy, float r)
        {
            using (SolidBrush sh = new SolidBrush(A(90, 0, 0, 0))) g.FillEllipse(sh, cx - r + 4, cy - r + 6, 2 * r, 2 * r);
            for (int k = 0; k < 3; k++)
            {
                double a = k * Math.PI / 3;
                float dx = (float)Math.Cos(a) * r, dy = (float)Math.Sin(a) * r;
                using (Pen p = new Pen(Hex(0x6a1610), r * 0.14f)) g.DrawLine(p, cx - dx, cy - dy, cx + dx, cy + dy);
                using (Pen p = new Pen(Hex(0xc03a28), r * 0.06f)) g.DrawLine(p, cx - dx - 1, cy - dy - 1, cx + dx - 1, cy + dy - 1);
            }
            using (Pen p = new Pen(Hex(0x6a1610), r * 0.17f)) g.DrawEllipse(p, cx - r, cy - r, 2 * r, 2 * r);
            using (Pen p = new Pen(Hex(0xd24a34), r * 0.07f)) g.DrawEllipse(p, cx - r - 1, cy - r - 1, 2 * r, 2 * r);
            Bolt(g, cx, cy, r * 0.16f);
        }
        static void Puff(Graphics g, float cx, float cy, float r, int a)
        {
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddEllipse(cx - r, cy - r, 2 * r, 2 * r);
                using (PathGradientBrush pb = new PathGradientBrush(gp))
                {
                    pb.CenterColor = A(a, 255, 250, 240); pb.SurroundColors = new Color[] { A(0, 255, 250, 240) };
                    g.FillPath(pb, gp);
                }
            }
        }

        // tubos usados como divisorias dos menus (tema Steampunk)
        public static void HPipe(Graphics g, float x1, float x2, float y, float th)
        {
            PipeLine(g, x1, y, x2, y, th);
            Collar(g, x1 + 3, y, 7, th, false);
            Collar(g, x2 - 3, y, 7, th, false);
            Collar(g, (x1 + x2) / 2, y, 8, th, false);
        }
        public static void VPipe(Graphics g, float x, float y1, float y2, float th)
        {
            PipeLine(g, x, y1, x, y2, th);
            for (float y = y1 + 40; y < y2 - 10; y += 150) Collar(g, x, y, 7, th, true);
        }
        public static void BrassPlate(Graphics g, Rectangle r, bool down, bool hot, bool en, bool rivets)
        {
            SmoothingMode old = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle q = new Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1);
            Color a = down ? Hex(0xa88a52) : hot ? Hex(0xf2e0a6) : Hex(0xe4cf96);
            Color b = down ? Hex(0xd2b87e) : hot ? Hex(0xc6a25e) : Hex(0xab8647);
            if (!en) { a = Hex(0xd2c7aa); b = Hex(0xb8aa84); }
            using (GraphicsPath p = Xp.Round(q, 5))
            {
                using (LinearGradientBrush br = new LinearGradientBrush(q, a, b, 90f)) g.FillPath(br, p);
                using (Pen d = new Pen(A(255, 66, 40, 14), 1.4f)) g.DrawPath(d, p);
            }
            using (Pen l = new Pen(A(150, 255, 244, 200), 1f)) g.DrawLine(l, q.X + 4, q.Y + 2, q.Right - 4, q.Y + 2);
            if (rivets && q.Width >= 60 && q.Height >= 20)
            {
                Bolt(g, q.X + 6, q.Y + 6, 2f); Bolt(g, q.Right - 6, q.Y + 6, 2f);
                Bolt(g, q.X + 6, q.Bottom - 6, 2f); Bolt(g, q.Right - 6, q.Bottom - 6, 2f);
            }
            g.SmoothingMode = old;
        }
        // grupo no estilo do mock: placa de latao no titulo + tubo de cobre duplo correndo ate a borda direita
        public static void GroupBrass(Graphics g, int w, int h, Rectangle plate)
        {
            float y = plate.Y + plate.Height / 2f;
            float x0 = plate.Right - 2;
            using (Pen d = new Pen(A(255, 60, 30, 8), 5f)) g.DrawLine(d, x0, y, w, y);
            using (Pen m = new Pen(Hex(0xc0703a), 3.2f)) g.DrawLine(m, x0, y, w, y);
            using (Pen l = new Pen(A(220, 250, 205, 160), 1f)) g.DrawLine(l, x0, y - 1, w, y - 1);
            using (Pen s = new Pen(A(150, 150, 90, 40), 1f))
            {
                g.DrawLine(s, 1, plate.Bottom, 1, h - 2);
                g.DrawLine(s, w - 2, y, w - 2, h - 2);
                g.DrawLine(s, 1, h - 2, w - 2, h - 2);
            }
            BrassPlate(g, plate, false, false, true, false);
        }
        public static void GroupPipe(Graphics g, int w, int h)
        {
            using (GraphicsPath p = Xp.Round(new Rectangle(2, 10, w - 5, h - 13), 5))
            {
                using (Pen d = new Pen(A(255, 52, 26, 8), 5f)) g.DrawPath(d, p);
                using (Pen m = new Pen(Hex(0xb5601f), 3.2f)) g.DrawPath(m, p);
                g.TranslateTransform(-0.8f, -0.8f);
                using (Pen l = new Pen(A(210, 246, 199, 154), 1f)) g.DrawPath(l, p);
                g.TranslateTransform(0.8f, 0.8f);
            }
            Bolt(g, 3, 11, 2.6f); Bolt(g, w - 3, 11, 2.6f); Bolt(g, 3, h - 4, 2.6f); Bolt(g, w - 3, h - 4, 2.6f);
        }

        static Bitmap MakeSteam()
        {
            const int W = 1000, H = 700;
            Bitmap b = new Bitmap(W, H, PixelFormat.Format32bppPArgb);
            Random r = new Random(5);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                // parede de madeira escura com rebites
                // parede de pedra (blocos com juntas e manchas)
                using (LinearGradientBrush wall = new LinearGradientBrush(new Rectangle(0, 0, W, H), Hex(0x6f685b), Hex(0x4a453b), 90f)) g.FillRectangle(wall, 0, 0, W, H);
                for (int row = 0, yy = 0; yy < H; row++, yy += 110)
                {
                    int off = (row % 2) * 120;
                    for (int xx = -off; xx < W; xx += 240)
                    {
                        int sh = r.Next(-14, 15);
                        using (SolidBrush sb = new SolidBrush(A(70, sh > 0 ? 255 : 0, sh > 0 ? 250 : 0, sh > 0 ? 235 : 0))) g.FillRectangle(sb, xx + 2, yy + 2, 236, 106);
                        using (Pen jp = new Pen(A(150, 24, 20, 14), 3f)) { g.DrawLine(jp, xx, yy, xx + 240, yy); g.DrawLine(jp, xx, yy, xx, yy + 110); }
                        using (Pen hp = new Pen(A(50, 255, 245, 220), 1f)) g.DrawLine(hp, xx + 2, yy + 3, xx + 238, yy + 3);
                    }
                }
                for (int i = 0; i < 1400; i++)
                {
                    int x = r.Next(W), y = r.Next(H), l = r.Next(2, 9);
                    using (SolidBrush sp = new SolidBrush(A(r.Next(14, 40), r.Next(2) == 0 ? 0 : 255, r.Next(2) == 0 ? 0 : 240, r.Next(2) == 0 ? 0 : 220))) g.FillEllipse(sp, x, y, l, l);
                }
                Color gl = Hex(0xd7a75a), gd = Hex(0x4a2c0c);
                // engrenagens de fundo
                GearR(g, 90, 112, 78, 14, 0.2, gl, gd);
                GearR(g, 210, 190, 50, 10, 0.55, gl, gd);
                GearR(g, 862, 98, 70, 13, 0.1, gl, gd);
                GearR(g, 936, 212, 42, 9, 0.4, gl, gd);
                GearR(g, 60, 546, 66, 12, 0.3, gl, gd);
                GearR(g, 160, 630, 40, 9, 0.7, gl, gd);
                GearR(g, 500, 650, 56, 11, 0.15, gl, gd);
                // tubulacao
                PipeLine(g, -10, 49, W + 10, 49, 16);
                for (int x = 70; x < W; x += 230) Collar(g, x, 49, 12, 16, false);
                PipeLine(g, -10, 294, W + 10, 294, 28);
                for (int x = 60; x < W; x += 210) Collar(g, x, 294, 14, 28, false);
                PipeLine(g, 620, 294, 620, H + 10, 24);
                Collar(g, 620, 430, 12, 24, true); Collar(g, 620, 575, 12, 24, true);
                PipeLine(g, 140, -10, 140, 294, 20);
                Collar(g, 140, 120, 12, 20, true); Collar(g, 140, 220, 12, 20, true);
                Joint(g, 140, 294, 24); Joint(g, 620, 294, 26);
                PipeLine(g, -10, 640, 380, 640, 18);
                PipeArc(g, 380, 600, 40, 0, 90, 18);
                PipeLine(g, 420, 600, 420, 470, 18);
                Collar(g, 420, 470, 12, 18, true); Collar(g, 120, 640, 12, 18, false); Collar(g, 260, 640, 12, 18, false);
                // verdigris nas juntas
                for (int i = 0; i < 70; i++)
                {
                    float x = 40 + r.Next(W - 80), y = i % 2 == 0 ? 294 + r.Next(-12, 13) : 49 + r.Next(-6, 7);
                    using (SolidBrush v = new SolidBrush(A(r.Next(25, 55), 70, 170, 140))) g.FillEllipse(v, x, y, r.Next(3, 9), r.Next(2, 5));
                }
                // manometros ligados por derivacoes
                PipeLine(g, 720, 300, 720, 356, 10); GaugeR(g, 720, 408, 52, 0.62, "PSI", true);
                PipeLine(g, 300, 640, 300, 566, 10); GaugeR(g, 300, 520, 44, 0.35, "BAR", true);
                PipeLine(g, 100, 300, 100, 330, 9); GaugeR(g, 100, 366, 36, 0.78, "TEMP", false);
                PipeLine(g, 500, 56, 500, 66, 9); GaugeR(g, 500, 108, 42, 0.5, "VAC", true);
                // valvula com vapor
                PipeLine(g, 860, 290, 860, 252, 8); Valve(g, 860, 232, 30);
                Puff(g, 905, 200, 30, 70); Puff(g, 925, 160, 42, 55); Puff(g, 945, 112, 56, 40); Puff(g, 960, 56, 70, 28);
                PipeLine(g, 380, 56, 380, 80, 8); Valve(g, 380, 104, 22);
                // engrenagens da frente
                GearR(g, 880, 590, 104, 16, 0.05, gl, gd);
                GearR(g, 745, 660, 46, 10, 0.5, gl, gd);
                // vinheta
                using (GraphicsPath vp = new GraphicsPath())
                {
                    vp.AddRectangle(new Rectangle(0, 0, W, H));
                    using (PathGradientBrush pb = new PathGradientBrush(vp))
                    {
                        pb.CenterColor = A(0, 0, 0, 0); pb.SurroundColors = new Color[] { A(150, 0, 0, 0) };
                        pb.FocusScales = new PointF(0.6f, 0.6f);
                        g.FillRectangle(pb, 0, 0, W, H);
                    }
                }
            }
            return b;
        }
    }

    // ------------------------------------------------------------------
    //  Render OpenGL real (carga da GPU): pelos em um toro, estilo FurMark
    // ------------------------------------------------------------------
    class GlCanvas : RenderHost
    {
        [StructLayout(LayoutKind.Sequential)]
        struct PFD
        {
            public ushort nSize, nVersion; public uint dwFlags;
            public byte iPixelType, cColorBits, cRedBits, cRedShift, cGreenBits, cGreenShift, cBlueBits, cBlueShift, cAlphaBits, cAlphaShift, cAccumBits, cAccumRedBits, cAccumGreenBits, cAccumBlueBits, cAccumAlphaBits, cDepthBits, cStencilBits, cAuxBuffers, iLayerType, bReserved;
            public uint dwLayerMask, dwVisibleMask, dwDamageMask;
        }
        [DllImport("gdi32.dll")] static extern int ChoosePixelFormat(IntPtr hdc, ref PFD pfd);
        [DllImport("gdi32.dll")] static extern bool SetPixelFormat(IntPtr hdc, int fmt, ref PFD pfd);
        [DllImport("gdi32.dll")] static extern bool SwapBuffers(IntPtr hdc);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        const string GL = "opengl32.dll";
        [DllImport(GL)] static extern IntPtr wglCreateContext(IntPtr hdc);
        [DllImport(GL)] static extern bool wglMakeCurrent(IntPtr hdc, IntPtr rc);
        [DllImport(GL)] static extern bool wglDeleteContext(IntPtr rc);
        [DllImport(GL)] static extern IntPtr wglGetProcAddress(string n);
        [DllImport(GL)] static extern void glClearColor(float r, float g, float b, float a);
        [DllImport(GL)] static extern void glClear(uint m);
        [DllImport(GL)] static extern void glViewport(int x, int y, int w, int h);
        [DllImport(GL)] static extern void glMatrixMode(uint m);
        [DllImport(GL)] static extern void glLoadIdentity();
        [DllImport(GL)] static extern void glFrustum(double l, double r, double b, double t, double n, double f);
        [DllImport(GL)] static extern void glTranslatef(float x, float y, float z);
        [DllImport(GL)] static extern void glRotatef(float a, float x, float y, float z);
        [DllImport(GL)] static extern void glEnable(uint c);
        [DllImport(GL)] static extern void glDisable(uint c);
        [DllImport(GL)] static extern void glBlendFunc(uint s, uint d);
        [DllImport(GL)] static extern void glLineWidth(float w);
        [DllImport(GL)] static extern void glEnableClientState(uint c);
        [DllImport(GL)] static extern void glDisableClientState(uint c);
        [DllImport(GL)] static extern void glVertexPointer(int size, uint type, int stride, IntPtr p);
        [DllImport(GL)] static extern void glColorPointer(int size, uint type, int stride, IntPtr p);
        [DllImport(GL)] static extern void glDrawArrays(uint mode, int first, int count);
        [DllImport(GL)] static extern void glBegin(uint m);
        [DllImport(GL)] static extern void glEnd();
        [DllImport(GL)] static extern void glVertex2f(float x, float y);
        [DllImport(GL)] static extern IntPtr glGetString(uint n);
        [DllImport(GL)] static extern void glPushMatrix();
        [DllImport(GL)] static extern void glPopMatrix();
        [DllImport(GL)] static extern void glVertex3f(float x, float y, float z);
        [DllImport(GL)] static extern void glDepthMask(byte f);
        [DllImport(GL)] static extern void glColor4f(float r, float g, float b, float a);
        [DllImport(GL)] static extern void glTexCoord2f(float u, float v);
        [DllImport(GL)] static extern void glGenTextures(int n, out uint t);
        [DllImport(GL)] static extern void glBindTexture(uint target, uint t);
        [DllImport(GL)] static extern void glTexParameteri(uint target, uint pn, int v);
        [DllImport(GL)] static extern void glTexImage2D(uint target, int level, int ifmt, int w, int h, int border, uint fmt, uint type, IntPtr px);
        [DllImport(GL)] static extern void glScalef(float x, float y, float z);
        [DllImport(GL)] static extern void glFlush();
        [DllImport(GL)] static extern void glFinish();
        [DllImport(GL)] static extern uint glGetError();
        [DllImport(GL)] static extern void glGetIntegerv(uint pname, int[] p);
        [StructLayout(LayoutKind.Sequential)] struct Vtx { public float X, Y, Z; public uint C; }   // 16 bytes: posicao + cor RGBA em bytes
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DGenBuffers(int n, out uint id);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DBindBuffer(uint target, uint id);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DBufferData(uint target, IntPtr size, IntPtr data, uint usage);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate uint DCreateShader(uint type);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DShaderSource(uint s, int count, [MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.LPStr)] string[] src, IntPtr len);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DCompile(uint s);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DGetiv(uint s, uint pname, out int p);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate uint DCreateProgram();
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DAttach(uint p, uint s);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DLink(uint p);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DUse(uint p);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int DGetUniform(uint p, [MarshalAs(UnmanagedType.LPStr)] string name);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DUniform1f(int loc, float v);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DUniform2f(int loc, float a, float b);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int DSwapInterval(int i);

        public string GlVersion = "", GlVendor = "";   // State, Error, Renderer, Hud e LoadTxt vem de RenderHost
        volatile bool quit;
        public override void StopRender() { quit = true; } volatile int vw = 640, vh = 400;
        Th.Thread th;

        public GlCanvas()
        {
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Black;
        }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }
        protected override void OnResize(EventArgs e) { base.OnResize(e); vw = Math.Max(1, Width); vh = Math.Max(1, Height); }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (th != null) return;
            vw = Math.Max(1, Width); vh = Math.Max(1, Height);
            IntPtr h = Handle;
            th = new Th.Thread(delegate() { Run(h); });
            th.IsBackground = true; th.Name = "GL"; th.Start();
        }
        protected override void Dispose(bool d)
        {
            quit = true;
            if (th != null && th.IsAlive) th.Join(3000);
            base.Dispose(d);
        }

        T Fn<T>(string name) where T : class
        {
            IntPtr p = wglGetProcAddress(name);
            if (p == IntPtr.Zero || p == (IntPtr)1 || p == (IntPtr)2 || p == (IntPtr)3 || p == (IntPtr)(-1)) return null;
            return Marshal.GetDelegateForFunctionPointer(p, typeof(T)) as T;
        }

        // fundo: teia polar + laco pesado de ALU (carga fixa e comparavel entre placas; o resultado entra na cor, entao nao pode ser descartado)
        const string FS =
            "uniform float t; uniform vec2 res; uniform float it;\n" +
            "void main(){ vec2 p=(gl_FragCoord.xy-0.5*res)/res.y; vec2 q=p*3.0; float a=0.0;\n" +
            "for(int i=0;i<6000;i++){ if(float(i)>=it) break; q=vec2(sin(q.y*1.7+t)+q.x*0.3, cos(q.x*1.3-t)-q.y*0.3); a+=length(q)*0.01; }\n" +
            "float r=length(p); float ang=atan(p.y,p.x);\n" +
            "float rl=abs(fract(r*6.0)-0.5); float ring=smoothstep(0.47,0.5,rl);\n" +
            "float sa=abs(fract(ang*3.8197186)-0.5); float spoke=smoothstep(0.46,0.5,sa);\n" +
            "float fade=1.0-smoothstep(0.25,1.3,r)*0.7;\n" +
            "vec3 c=vec3(0.03,0.04,0.06)+vec3(0.10,0.13,0.20)*max(ring,spoke)*fade+vec3(a*0.0001);\n" +
            "gl_FragColor=vec4(c,1.0); }";

        // ---- HUD desenhado sobre o render (texto GDI+ em textura) ----
        Bitmap hudBmp; byte[] hudPx; GCHandle hudPin; uint hudTex; bool hudOk = true; int hudW, hudH, hudPW = 640, hudPH = 480;
        DateTime hudT = DateTime.MinValue, frT = DateTime.UtcNow, tHistT = DateTime.MinValue; int frCnt; double fpsNow;
        List<double> tHist = new List<double>();
        static readonly Color Gold = Color.FromArgb(255, 196, 40), Orange = Color.FromArgb(255, 140, 20);

        void HudRender(int w, int h, string rend)
        {
            hudPW = Math.Max(320, Math.Min(2048, w)); hudPH = Math.Max(240, Math.Min(1024, h));
            float kk = hudPW / 640f;
            int LW = 640, LH = (int)(hudPH / kk);
            BenchCanvas hd = Hud;
            double tmp = hd != null ? hd.Temp : double.NaN;
            if ((DateTime.UtcNow - tHistT).TotalSeconds >= 1)
            {
                tHistT = DateTime.UtcNow;
                if (!double.IsNaN(tmp)) { tHist.Add(tmp); if (tHist.Count > 60) tHist.RemoveAt(0); }
            }
            string ts = double.IsNaN(tmp) ? "--" : tmp.ToString("0");
            int es = hd != null ? (int)hd.Elapsed : 0, tot = hd != null ? (int)hd.Total : 0;
            string tm2 = (es / 60).ToString("00") + ":" + (es % 60).ToString("00") + (tot > 0 ? " / " + (tot / 60).ToString("00") + ":" + (tot % 60).ToString("00") : "");
            long errs = hd != null ? hd.Errors : 0;
            double avgR = hd != null ? hd.Rate : 0;
            using (Graphics g = Graphics.FromImage(hudBmp))
            using (Font fT = new Font("Consolas", 11f, FontStyle.Bold), fS = new Font("Consolas", 8.5f, FontStyle.Bold), fBig = new Font("Consolas", 26f, FontStyle.Bold), fMid = new Font("Consolas", 13f, FontStyle.Bold), fGold = new Font("Consolas", 21f, FontStyle.Bold))
            using (StringFormat far = new StringFormat(StringFormatFlags.NoWrap))
            using (Pen pn = new Pen(Color.FromArgb(200, 200, 200)), pr = new Pen(Color.FromArgb(235, 40, 40)))
            {
                far.Alignment = StringAlignment.Far;
                g.Clear(Color.Transparent);
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.ScaleTransform(kk, kk);
                Color grey = Color.FromArgb(170, 170, 170);
                using (SolidBrush bGold = new SolidBrush(Gold), bOr = new SolidBrush(Orange), bW = new SolidBrush(Color.White), bG = new SolidBrush(grey), bR = new SolidBrush(Color.FromArgb(235, 40, 40)))
                {
                    // esquerda, topo
                    g.DrawString("FURBALL BENCHMARK " + Xp.Version, fT, bOr, 8, 6);
                    g.DrawString(w + "x" + h, fT, bW, 8, 24);
                    string gn = string.IsNullOrEmpty(rend) ? "GPU" : rend;
                    if (gn.Length > 44) gn = gn.Substring(0, 44);
                    g.DrawString("GPU: " + gn, fS, bG, 8, 46);
                    g.DrawString("OpenGL " + GlVersion, fS, bG, 8, 59);
                    g.DrawString(GlVendor, fS, bG, 8, 72);
                    // direita, topo
                    RectangleF rr = new RectangleF(0, 4, LW - 8, 40);
                    g.DrawString(fpsNow.ToString("0") + " FPS", fBig, bW, rr, far);
                    float yy = 44;
                    float vw0 = g.MeasureString(ts + "°C", fMid).Width - 6;
                    g.DrawString("Temp. GPU: ", fMid, bW, new RectangleF(0, yy, LW - 8 - vw0, 22), far);
                    g.DrawString(ts + "°C", fMid, bR, new RectangleF(0, yy, LW - 8, 22), far);
                    // grafico de historico
                    Rectangle gr = new Rectangle(LW - 8 - 170, 70, 170, 56);
                    g.FillRectangle(Brushes.Black, gr);
                    g.DrawRectangle(pn, gr);
                    double mn = 1e9, mx = -1e9;
                    foreach (double v in tHist) { if (v < mn) mn = v; if (v > mx) mx = v; }
                    if (tHist.Count >= 2)
                    {
                        double lo = Math.Min(mn, mx - 10), span = Math.Max(10, mx - lo);
                        Point[] pts = new Point[tHist.Count];
                        for (int i = 0; i < pts.Length; i++)
                            pts[i] = new Point(gr.X + 2 + (int)((gr.Width - 4) * (double)i / 59.0), gr.Bottom - 3 - (int)((gr.Height - 6) * (tHist[i] - lo) / span));
                        g.DrawLines(pr, pts);
                    }
                    string mm = tHist.Count > 0 ? "Mín: " + mn.ToString("0") + "°C   Máx: " + mx.ToString("0") + "°C" : "Temp. GPU: " + ts + "°C";
                    g.DrawString(mm, fS, bR, new RectangleF(0, 130, LW - 8, 16), far);
                    // embaixo, esquerda
                    g.DrawString("THE GOLDEN FURBALL", fGold, bGold, 8, LH - 70);
                    g.DrawString("Tempo: " + tm2 + "    Erros: " + errs, fS, bW, 10, LH - 36);
                    g.DrawString("FPS médio do teste: " + avgR.ToString("0") + "    Carga: " + LoadTxt, fS, bW, 10, LH - 21);
                }
            }
            BitmapData bd = hudBmp.LockBits(new Rectangle(0, 0, 2048, 1024), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                byte[] src = new byte[bd.Stride * 1024];
                Marshal.Copy(bd.Scan0, src, 0, src.Length);
                for (int y = 0; y < hudPH; y++)
                {
                    int o = y * 8192;
                    for (int x = 0; x < hudPW; x++)
                    {
                        int i = o + x * 4;
                        hudPx[i] = src[i + 2]; hudPx[i + 1] = src[i + 1]; hudPx[i + 2] = src[i]; hudPx[i + 3] = src[i + 3];
                    }
                }
            }
            finally { hudBmp.UnlockBits(bd); }
        }

        void Run(IntPtr hwnd)
        {
            IntPtr hdc = IntPtr.Zero, rc = IntPtr.Zero;
            GCHandle hv = default(GCHandle), hc = default(GCHandle);
            try
            {
                hdc = GetDC(hwnd);
                PFD pfd = new PFD();
                pfd.nSize = (ushort)Marshal.SizeOf(typeof(PFD)); pfd.nVersion = 1; pfd.dwFlags = 4 | 0x20 | 1; pfd.iPixelType = 0; pfd.cColorBits = 32; pfd.cDepthBits = 24;
                int fmt = ChoosePixelFormat(hdc, ref pfd);
                if (fmt == 0 || !SetPixelFormat(hdc, fmt, ref pfd)) throw new Exception("formato de pixel OpenGL indisponível");
                rc = wglCreateContext(hdc);
                if (rc == IntPtr.Zero || !wglMakeCurrent(hdc, rc)) throw new Exception("não foi possível criar o contexto OpenGL");
                string rend = "";
                try { rend = Marshal.PtrToStringAnsi(glGetString(0x1F01)); } catch (Exception) { }
                DSwapInterval swap = null;
                try { swap = Fn<DSwapInterval>("wglSwapIntervalEXT"); if (swap != null) swap(0); } catch (Exception) { }

                string ver = "", ven = "";
                try { ver = Marshal.PtrToStringAnsi(glGetString(0x1F02)); ven = Marshal.PtrToStringAnsi(glGetString(0x1F00)); } catch (Exception) { }
                GlVersion = ver ?? ""; GlVendor = ven ?? "";
                uint prog = 0; int lT = -1, lRes = -1, lIt = -1;
                DUse use = null; DUniform1f u1 = null; DUniform2f u2 = null;
                try
                {
                    DCreateShader cs0 = Fn<DCreateShader>("glCreateShader"); DShaderSource ss = Fn<DShaderSource>("glShaderSource"); DCompile co = Fn<DCompile>("glCompileShader");
                    DGetiv gsi = Fn<DGetiv>("glGetShaderiv"), gpi = Fn<DGetiv>("glGetProgramiv");
                    DCreateProgram cp = Fn<DCreateProgram>("glCreateProgram"); DAttach at = Fn<DAttach>("glAttachShader"); DLink lk = Fn<DLink>("glLinkProgram");
                    DGetUniform gu = Fn<DGetUniform>("glGetUniformLocation");
                    use = Fn<DUse>("glUseProgram"); u1 = Fn<DUniform1f>("glUniform1f"); u2 = Fn<DUniform2f>("glUniform2f");
                    if (cs0 != null && ss != null && co != null && cp != null && at != null && lk != null && gu != null && use != null && u1 != null && u2 != null && gsi != null && gpi != null)
                    {
                        uint sh = cs0(0x8B30);
                        ss(sh, 1, new string[] { FS }, IntPtr.Zero); co(sh);
                        int ok; gsi(sh, 0x8B81, out ok);
                        if (ok != 0)
                        {
                            uint pr = cp(); at(pr, sh); lk(pr);
                            gpi(pr, 0x8B82, out ok);
                            if (ok != 0) { prog = pr; lT = gu(pr, "t"); lRes = gu(pr, "res"); lIt = gu(pr, "it"); }
                        }
                    }
                }
                catch (Exception) { prog = 0; }
                bool xt = Bench.FurCount < 0;   // modo EXTREMO: VBOs enormes na VRAM + shader pesado
                int NSTR = xt ? 10000 : Math.Max(10000, Math.Min(1000000, Bench.FurCount)); float SHIT = xt ? 3500f : 1200f;
                LoadTxt = NSTR.ToString("N0", CultureInfo.GetCultureInfo("pt-BR")) + " filamentos" + (prog != 0 ? " + shader " + ((int)SHIT) + " it" : "");

                // pelos: bola de filamentos dourada (esfera)
                int N = NSTR;
                float[] pos = new float[N * 6], col = new float[N * 8];
                Random rnd = new Random(3);
                for (int i = 0; i < N; i++)
                {
                    double z = rnd.NextDouble() * 2 - 1, ph = rnd.NextDouble() * Math.PI * 2, rr = Math.Sqrt(1 - z * z);
                    double nx = rr * Math.Cos(ph), ny = z, nz = rr * Math.Sin(ph);
                    double R0 = 0.5;
                    double u = rnd.NextDouble();
                    double len = 0.28 + u * u * 0.62;
                    double bx = nx * R0, by = ny * R0, bz = nz * R0;
                    double ex = nx * (R0 + len) + (rnd.NextDouble() - 0.5) * 0.1, ey = ny * (R0 + len) + (rnd.NextDouble() - 0.5) * 0.1, ez = nz * (R0 + len) + (rnd.NextDouble() - 0.5) * 0.1;
                    pos[i * 6] = (float)bx; pos[i * 6 + 1] = (float)by; pos[i * 6 + 2] = (float)bz;
                    pos[i * 6 + 3] = (float)ex; pos[i * 6 + 4] = (float)ey; pos[i * 6 + 5] = (float)ez;
                    float tone = (float)rnd.NextDouble();
                    col[i * 8] = 0.32f; col[i * 8 + 1] = 0.17f; col[i * 8 + 2] = 0.04f; col[i * 8 + 3] = 0.85f;
                    col[i * 8 + 4] = 0.85f + 0.15f * tone; col[i * 8 + 5] = 0.62f + 0.3f * tone; col[i * 8 + 6] = 0.18f + 0.4f * tone; col[i * 8 + 7] = 0.8f;
                }
                // esfera dourada pixelada (celulas em unidades de tela)
                const int SC = 26;
                float[,] pal = { { 0.42f, 0.26f, 0.04f }, { 0.62f, 0.4f, 0.06f }, { 0.8f, 0.55f, 0.08f }, { 0.93f, 0.7f, 0.14f }, { 0.98f, 0.8f, 0.25f }, { 1f, 0.9f, 0.5f }, { 1f, 0.97f, 0.78f } };
                List<float> cells = new List<float>();
                for (int cy = 0; cy < SC; cy++)
                    for (int cx = 0; cx < SC; cx++)
                    {
                        double px = (cx + 0.5) / SC * 2 - 1, py = (cy + 0.5) / SC * 2 - 1, d2 = px * px + py * py;
                        if (d2 > 1) continue;
                        double pz = Math.Sqrt(1 - d2);
                        double lt = px * -0.5 + py * 0.55 + pz * 0.65;
                        lt += (((cx * 7 + cy * 13 + cx * cy) % 5) - 2) * 0.05;
                        int lev = (int)Math.Max(0, Math.Min(6, Math.Floor((lt + 0.1) * 5.2)));
                        if (d2 > 0.86) lev = Math.Max(0, lev - 2);
                        cells.Add((float)px); cells.Add((float)py); cells.Add(pal[lev, 0]); cells.Add(pal[lev, 1]); cells.Add(pal[lev, 2]);
                    }
                hv = GCHandle.Alloc(pos, GCHandleType.Pinned); hc = GCHandle.Alloc(col, GCHandleType.Pinned);
                Renderer = rend ?? "";
                Bench.Extra = rend + "  |  bola de filamentos OpenGL (" + LoadTxt + ")";
                // ---- EXTREMO: enche a VRAM com blocos de ~64 MB (2 milhoes de filamentos cada) e desenha varios por quadro ----
                List<uint> vbos = new List<uint>(); int xtDraw = 2, xtRot = 0; const int XSTR = 2000000; const long XCH = (long)XSTR * 2 * 16;
                DBindBuffer bindBuf = null;
                if (xt)
                {
                    DGenBuffers genBuf = Fn<DGenBuffers>("glGenBuffers"); bindBuf = Fn<DBindBuffer>("glBindBuffer"); DBufferData bufData = Fn<DBufferData>("glBufferData");
                    if (genBuf == null || bindBuf == null || bufData == null) throw new Exception("este driver OpenGL não tem VBO (modo Extremo indisponível)");
                    long target = 2L << 30;
                    try
                    {
                        string ext = Marshal.PtrToStringAnsi(glGetString(0x1F03)) ?? ""; int[] q = new int[4];
                        if (ext.IndexOf("GL_NVX_gpu_memory_info", StringComparison.Ordinal) >= 0) { glGetIntegerv(0x9049, q); if (q[0] > 0) target = (long)(q[0] / 1024.0 * 0.82 * 1048576.0); }
                        else if (ext.IndexOf("GL_ATI_meminfo", StringComparison.Ordinal) >= 0) { glGetIntegerv(0x87FB, q); if (q[0] > 0) target = (long)(q[0] / 1024.0 * 0.82 * 1048576.0); }
                        else target = Math.Min(2L << 30, Bench.AvailPhys() / 4);
                    }
                    catch (Exception) { }
                    target = Math.Max(512L << 20, Math.Min(14L << 30, target));
                    LoadTxt = "Extremo: alocando a VRAM..."; Bench.Extra = LoadTxt;
                    Vtx[] tm = new Vtx[(long)XSTR * 2];
                    Random xr = new Random(7);
                    for (int i = 0; i < XSTR; i++)
                    {
                        double z = xr.NextDouble() * 2 - 1, ph = xr.NextDouble() * Math.PI * 2, rr = Math.Sqrt(1 - z * z);
                        double nx = rr * Math.Cos(ph), ny = z, nz = rr * Math.Sin(ph), R0 = 0.30 + xr.NextDouble() * 0.25, u = xr.NextDouble(), len = 0.05 + u * u * 0.9;
                        double tone = Math.Min(1.0, len / 0.9 + xr.NextDouble() * 0.25);
                        tm[i * 2].X = (float)(nx * R0); tm[i * 2].Y = (float)(ny * R0); tm[i * 2].Z = (float)(nz * R0);
                        tm[i * 2 + 1].X = (float)(nx * (R0 + len) + (xr.NextDouble() - 0.5) * 0.12); tm[i * 2 + 1].Y = (float)(ny * (R0 + len) + (xr.NextDouble() - 0.5) * 0.12); tm[i * 2 + 1].Z = (float)(nz * (R0 + len) + (xr.NextDouble() - 0.5) * 0.12);
                        tm[i * 2].C = 82u | (43u << 8) | (10u << 16) | (200u << 24);
                        tm[i * 2 + 1].C = (uint)(217 + 38 * tone) | ((uint)(158 + 77 * tone) << 8) | ((uint)(46 + 100 * tone) << 16) | (190u << 24);
                    }
                    GCHandle th0 = GCHandle.Alloc(tm, GCHandleType.Pinned);
                    try
                    {
                        while (vbos.Count < 256 && (long)(vbos.Count + 1) * XCH <= target && !quit && !Bench.Stop)
                        {
                            while (glGetError() != 0) { }
                            uint id; genBuf(1, out id); bindBuf(0x8892, id);
                            bufData(0x8892, (IntPtr)XCH, th0.AddrOfPinnedObject(), 0x88E4);
                            if (glGetError() != 0) break;   // sem memoria: para aqui
                            vbos.Add(id);
                            Bench.Extra = "Extremo: alocando a VRAM... " + (vbos.Count * XCH >> 20) + " MB";
                        }
                        bindBuf(0x8892, 0);
                    }
                    finally { th0.Free(); }
                    tm = null;
                    if (vbos.Count == 0) throw new Exception("não consegui alocar memória de vídeo para o modo Extremo");
                    LoadTxt = "EXTREMO: " + (vbos.Count * XCH >> 20) + " MB de VRAM, " + ((long)vbos.Count * XSTR).ToString("N0", CultureInfo.GetCultureInfo("pt-BR")) + " filamentos + shader " + (int)SHIT + " it";
                    Bench.Extra = rend + "  |  " + LoadTxt;
                }
                State = 1;
                DateTime t0 = DateTime.UtcNow;
                hudBmp = new Bitmap(2048, 1024, PixelFormat.Format32bppArgb); hudPx = new byte[2048 * 1024 * 4]; hudPin = GCHandle.Alloc(hudPx, GCHandleType.Pinned);
                while (!quit && !Bench.Stop)
                {
                    DateTime frStart = DateTime.UtcNow;
                    float t = (float)(DateTime.UtcNow - t0).TotalSeconds;
                    int w = vw, h = vh;
                    glViewport(0, 0, w, h);
                    glClearColor(0.02f, 0.02f, 0.03f, 1f);
                    glClear(0x4000 | 0x100);
                    glDisable(0xB71); glDisable(0xBE2); glDisable(0xDE1);
                    double asp0 = w / (double)h;
                    glDepthMask(1);
                    glMatrixMode(0x1701); glLoadIdentity(); glMatrixMode(0x1700); glLoadIdentity();
                    float sx = 1f / (float)asp0;
                    if (prog != 0)
                    {
                        use(prog); u1(lT, t); u2(lRes, w, h); u1(lIt, SHIT);
                        if (xt)
                        {
                            // em ladrilhos 4x4 com glFlush entre eles: comandos curtos (nao estoura o limite de tempo do driver / TDR)
                            for (int ty = 0; ty < 4; ty++)
                                for (int tx = 0; tx < 4; tx++)
                                {
                                    float x0 = -1f + tx * 0.5f, y0 = -1f + ty * 0.5f;
                                    glBegin(7); glVertex2f(x0, y0); glVertex2f(x0 + 0.5f, y0); glVertex2f(x0 + 0.5f, y0 + 0.5f); glVertex2f(x0, y0 + 0.5f); glEnd();
                                    glFlush();
                                }
                        }
                        else { glBegin(7); glVertex2f(-1, -1); glVertex2f(1, -1); glVertex2f(1, 1); glVertex2f(-1, 1); glEnd(); }
                        use(0);
                    }
                    else
                    {
                        glColor4f(0.2f, 0.2f, 0.24f, 1f);
                        glBegin(1);
                        for (int sp = 0; sp < 24; sp++)
                        {
                            double an = sp * Math.PI / 12;
                            glVertex2f(0, 0); glVertex2f((float)Math.Cos(an) * 2.2f * sx, (float)Math.Sin(an) * 2.2f);
                        }
                        for (int rg = 1; rg <= 11; rg++)
                        {
                            float rad = rg * 0.2f;
                            for (int sg = 0; sg < 72; sg++)
                            {
                                double a1 = sg * Math.PI / 36, a2 = (sg + 1) * Math.PI / 36;
                                glVertex2f((float)Math.Cos(a1) * rad * sx, (float)Math.Sin(a1) * rad); glVertex2f((float)Math.Cos(a2) * rad * sx, (float)Math.Sin(a2) * rad);
                            }
                        }
                        glEnd();
                    }
                    // esfera pixelada opaca (escreve profundidade: esconde os pelos atras dela)
                    glEnable(0xB71);
                    float cr = 0.30f, cs = cr / SC;
                    glBegin(7);
                    for (int ci = 0; ci < cells.Count; ci += 5)
                    {
                        float qx = cells[ci] * cr * sx, qy = cells[ci + 1] * cr, hx = cs * sx, hy = cs;
                        glColor4f(cells[ci + 2], cells[ci + 3], cells[ci + 4], 1f);
                        glVertex3f(qx - hx, qy - hy, 0.5f); glVertex3f(qx + hx, qy - hy, 0.5f); glVertex3f(qx + hx, qy + hy, 0.5f); glVertex3f(qx - hx, qy + hy, 0.5f);
                    }
                    glEnd();
                    glDepthMask(0);
                    double asp = w / (double)h;
                    glMatrixMode(0x1701); glLoadIdentity(); glFrustum(-asp * 0.1, asp * 0.1, -0.1, 0.1, 0.2, 50);
                    glMatrixMode(0x1700); glLoadIdentity();
                    glTranslatef(0, 0, -3.4f); glRotatef(30f + 12f * (float)Math.Sin(t * 0.4), 1, 0, 0); glRotatef(t * 35f, 0, 1, 0);
                    glEnable(0xBE2); glBlendFunc(0x302, 0x303); glLineWidth(2f);
                    glEnableClientState(0x8074); glEnableClientState(0x8076);
                    if (xt)
                    {
                        // varios blocos por quadro (rodando por todos, para tocar toda a VRAM); cada um com rotacao/escala propria = camadas de pelos
                        int nb = Math.Min(vbos.Count, xtDraw);
                        for (int d = 0; d < nb; d++)
                        {
                            int bi = (xtRot + d) % vbos.Count;
                            bindBuf(0x8892, vbos[bi]);
                            glVertexPointer(3, 0x1406, 16, IntPtr.Zero); glColorPointer(4, 0x1401, 16, (IntPtr)12);
                            glPushMatrix(); glRotatef(bi * 61.8f, (bi % 3) * 0.5f + 0.2f, 1f, (bi % 5) * 0.2f); float sc = 0.78f + 0.5f * ((bi * 7) % 11) / 11f; glScalef(sc, sc, sc);
                            glDrawArrays(1, 0, XSTR * 2);
                            glPopMatrix();
                            glFlush();
                        }
                        bindBuf(0x8892, 0);
                        xtRot = (xtRot + nb) % vbos.Count;
                    }
                    else
                    {
                        glVertexPointer(3, 0x1406, 0, hv.AddrOfPinnedObject());
                        glColorPointer(4, 0x1406, 0, hc.AddrOfPinnedObject());
                        for (int p = 0; p < 2; p++)
                        {
                            glPushMatrix(); glRotatef(p * 0.35f, 0, 1, 0);
                            glDrawArrays(1, 0, N * 2);
                            glPopMatrix();
                        }
                    }
                    glDisableClientState(0x8074); glDisableClientState(0x8076);
                    glLineWidth(1f); glDepthMask(1); glDisable(0xB71);
                    if (xt)
                    {
                        glFinish();   // mede o tempo real do quadro e ajusta quantos blocos desenhar (mira ~0,4 a 0,9 s por quadro: pesadissimo, mas sem travar o driver)
                        double ms = (DateTime.UtcNow - frStart).TotalMilliseconds;
                        if (ms > 900) xtDraw = Math.Max(1, xtDraw * 2 / 3); else if (ms < 400) xtDraw = Math.Min(vbos.Count, xtDraw + 1 + xtDraw / 8);
                        Bench.Extra = rend + "  |  " + LoadTxt + "  |  " + Math.Min(vbos.Count, xtDraw) + " blocos/quadro";
                    }
                    frCnt++;
                    if ((DateTime.UtcNow - frT).TotalSeconds >= 0.5) { fpsNow = frCnt / (DateTime.UtcNow - frT).TotalSeconds; frCnt = 0; frT = DateTime.UtcNow; }
                    if (hudOk)
                    {
                        try
                        {
                            if (hudTex == 0) { glGenTextures(1, out hudTex); glBindTexture(0xDE1, hudTex); glTexParameteri(0xDE1, 0x2801, 0x2601); glTexParameteri(0xDE1, 0x2800, 0x2601); }
                            glBindTexture(0xDE1, hudTex);
                            if ((DateTime.UtcNow - hudT).TotalMilliseconds >= 200 || hudW != w || hudH != h)
                            {
                                hudT = DateTime.UtcNow; hudW = w; hudH = h;
                                HudRender(w, h, rend ?? "");
                                glTexImage2D(0xDE1, 0, 4, 2048, 1024, 0, 0x1908, 0x1401, hudPin.AddrOfPinnedObject());
                            }
                            glMatrixMode(0x1701); glLoadIdentity(); glMatrixMode(0x1700); glLoadIdentity();
                            glDisable(0xB71); glEnable(0xDE1); glEnable(0xBE2); glBlendFunc(0x302, 0x303); glColor4f(1f, 1f, 1f, 1f);
                            float tu = hudPW / 2048f, tv = hudPH / 1024f;
                            glBegin(7);
                            glTexCoord2f(0, 0); glVertex2f(-1, 1); glTexCoord2f(tu, 0); glVertex2f(1, 1);
                            glTexCoord2f(tu, tv); glVertex2f(1, -1); glTexCoord2f(0, tv); glVertex2f(-1, -1);
                            glEnd();
                            glDisable(0xDE1);
                        }
                        catch (Exception) { hudOk = false; }
                    }
                    SwapBuffers(hdc);
                    Th.Interlocked.Increment(ref Bench.Counter);
                }
            }
            catch (Exception ex) { Error = ex.Message; State = 2; }
            finally
            {
                try { if (hv.IsAllocated) hv.Free(); if (hc.IsAllocated) hc.Free(); if (hudPin.IsAllocated) hudPin.Free(); if (hudBmp != null) hudBmp.Dispose(); } catch (Exception) { }
                try { wglMakeCurrent(IntPtr.Zero, IntPtr.Zero); if (rc != IntPtr.Zero) wglDeleteContext(rc); if (hdc != IntPtr.Zero) ReleaseDC(hwnd, hdc); } catch (Exception) { }
                // os arrays dos filamentos (centenas de MB) e o que o driver OpenGL alocou ficavam na memoria do BunoTunner depois de fechar o teste
                Th.ThreadPool.QueueUserWorkItem(delegate { Th.Thread.Sleep(400); Bench.GcRelease(); });
            }
        }
    }

    // base comum dos renders da GPU (OpenGL no proprio processo; Vulkan e DirectX 12 em processo separado)
    abstract class RenderHost : Control
    {
        public volatile int State;   // 0 iniciando, 1 ok, 2 falhou
        public string Error = "", Renderer = "", LoadTxt = "", ApiName = "OpenGL", ApiVer = "";
        public BenchCanvas Hud;
        public volatile float FpsNow;
        public abstract void StopRender();
    }

    // hospeda a janela do processo de render (Vulkan / DirectX 12) e le o relatorio dele pelo stdout
    class ApiHost : RenderHost
    {
        [DllImport("user32.dll")] static extern IntPtr SetParent(IntPtr c, IntPtr p);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
        [DllImport("user32.dll")] static extern bool MoveWindow(IntPtr h, int x, int y, int w, int hh, bool repaint);
        readonly int api; Process proc; volatile bool stopping; IntPtr child; long lastF; DateTime lastT = DateTime.UtcNow;
        public int ChildPid { get { try { return proc != null && !proc.HasExited ? proc.Id : 0; } catch (Exception) { return 0; } } }

        public ApiHost(int api)
        {
            this.api = api; ApiName = api == 2 ? "DirectX 12" : "Vulkan"; ApiVer = ApiName;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Black;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Color.Black);
            if (child != IntPtr.Zero && State != 2) return;
            string t = State == 2 ? ApiName + ": " + Error : Lang.T("Iniciando o render em") + " " + ApiName + "...";
            TextRenderer.DrawText(e.Graphics, t, Xp.UiBold, ClientRectangle, State == 2 ? Color.FromArgb(255, 110, 90) : Color.FromArgb(255, 196, 40), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
        }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (proc != null) return;
            try
            {
                string gpu = (Bench.GpuName ?? "").Replace("\"", "");
                ProcessStartInfo psi = new ProcessStartInfo(Application.ExecutablePath,
                    "--render " + (api == 2 ? "dx12" : "vk") + " --fur " + Bench.FurCount + " --ppid " + Process.GetCurrentProcess().Id + " --gpu \"" + gpu + "\"");
                psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.RedirectStandardOutput = true; psi.RedirectStandardInput = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                proc = Process.Start(psi);
                Th.Thread rd = new Th.Thread(ReadLoop); rd.IsBackground = true; rd.Name = "render-host"; rd.Start();
            }
            catch (Exception ex) { Error = "não consegui abrir o processo de render: " + ex.Message; State = 2; Invalidate(); }
        }
        void Ui(Action a) { try { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); } catch (Exception) { } }
        void ReadLoop()
        {
            try
            {
                string l;
                while ((l = proc.StandardOutput.ReadLine()) != null)
                {
                    if (l.StartsWith("HWND "))
                    {
                        long v; if (long.TryParse(l.Substring(5), out v)) { IntPtr hw = new IntPtr(v); Ui(delegate { Attach(hw); }); }
                    }
                    else if (l.StartsWith("FR "))
                    {
                        long f; if (!long.TryParse(l.Substring(3), out f)) continue;
                        Th.Interlocked.Exchange(ref Bench.Counter, f);
                        double dt = (DateTime.UtcNow - lastT).TotalSeconds;
                        if (dt >= 0.5) { FpsNow = (float)Math.Max(0, (f - lastF) / dt); lastF = f; lastT = DateTime.UtcNow; }
                    }
                    else if (l.StartsWith("INFO "))
                    {
                        string[] p = l.Substring(5).Split('|');
                        if (p.Length >= 3) { Renderer = p[0]; ApiVer = p[1]; LoadTxt = p[2]; }
                    }
                    else if (l == "STATE 1") { State = 1; Ui(delegate { Invalidate(); }); }
                    else if (l.StartsWith("EXTRA ")) Bench.Extra = l.Substring(6);
                    else if (l.StartsWith("ERR ")) Error = l.Substring(4);
                    else if (l == "ESC") Ui(delegate { Form f = FindForm(); if (f != null) f.Close(); });
                }
            }
            catch (Exception) { }
            if (!stopping)
            {
                if (Error.Length == 0) { int c = 0; try { proc.WaitForExit(2000); c = proc.ExitCode; } catch (Exception) { } Error = "o processo de render terminou (código " + c + ")"; }
                State = 2; child = IntPtr.Zero; Ui(delegate { Invalidate(); });
            }
        }
        void Attach(IntPtr hw)
        {
            if (stopping || IsDisposed) return;
            child = hw;
            SetParent(hw, Handle);
            int st = GetWindowLong(hw, -16);
            st = (st & ~unchecked((int)0x80000000) & ~0x00C00000) | 0x40000000 | 0x10000000;   // tira WS_POPUP/legenda, vira WS_CHILD visivel
            SetWindowLong(hw, -16, st);
            SetWindowPos(hw, IntPtr.Zero, 0, 0, Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height), 0x0020 | 0x0004 | 0x0040);
        }
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (child != IntPtr.Zero) MoveWindow(child, 0, 0, Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height), true);
        }
        public override void StopRender()
        {
            if (stopping) return;
            stopping = true;
            Process p = proc; if (p == null) return;
            try { p.StandardInput.WriteLine("Q"); p.StandardInput.Flush(); } catch (Exception) { }
            Th.ThreadPool.QueueUserWorkItem(delegate { try { if (!p.WaitForExit(3000)) p.Kill(); } catch (Exception) { } });
        }
        protected override void Dispose(bool d) { StopRender(); base.Dispose(d); }
    }

    // faixa de informacoes embaixo do render Vulkan / DirectX 12 (o render fica em outro processo, entao o texto e desenhado aqui)
    class ApiHud : Control
    {
        readonly ApiHost h; readonly BenchCanvas cv; readonly Timer tm = new Timer();
        public ApiHud(ApiHost host, BenchCanvas c)
        {
            h = host; cv = c; Height = 58; BackColor = Color.Black;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            tm.Interval = 250; tm.Tick += delegate { Invalidate(); }; tm.Start();
        }
        protected override void Dispose(bool d) { if (d) tm.Dispose(); base.Dispose(d); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Color.Black);
            using (Pen p = new Pen(Color.FromArgb(70, 60, 30))) g.DrawLine(p, 0, 0, Width, 0);
            Color grey = Color.FromArgb(170, 170, 170);
            double tmp = cv != null ? cv.Temp : double.NaN; int es = cv != null ? (int)cv.Elapsed : 0;
            string tm2 = (es / 60).ToString("00") + ":" + (es % 60).ToString("00");
            using (Font fT = new Font("Consolas", 10f, FontStyle.Bold), fS = new Font("Consolas", 8.5f, FontStyle.Bold), fBig = new Font("Consolas", 20f, FontStyle.Bold))
            {
                string l1 = "FURBALL BENCHMARK " + Xp.Version + "   " + h.ApiVer + "   " + Size2();
                TextRenderer.DrawText(g, l1, fT, new Point(8, 5), Color.FromArgb(255, 140, 20));
                TextRenderer.DrawText(g, "GPU: " + (h.Renderer.Length > 0 ? h.Renderer : "-"), fS, new Point(8, 23), grey);
                TextRenderer.DrawText(g, Lang.T("Tempo") + ": " + tm2 + "    " + Lang.T("Erros") + ": " + (cv != null ? cv.Errors : 0) + "    " + Lang.T("Carga") + ": " + h.LoadTxt, fS, new Rectangle(8, 38, Width - 230, 16), Color.White, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                float fpsv = h.FpsNow; TextRenderer.DrawText(g, fpsv.ToString("0") + " FPS", fBig, new Rectangle(Width - 220, 2, 212, 32), Color.White, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                TextRenderer.DrawText(g, Lang.T("Temp. GPU") + ": " + (double.IsNaN(tmp) ? "--" : tmp.ToString("0")) + "°C", fS, new Rectangle(Width - 220, 36, 212, 18), Color.FromArgb(235, 60, 50), TextFormatFlags.Right);
            }
        }
        string Size2() { return h.Width + "x" + h.Height; }
    }

    // =====================================================================
    //  Benchmark de GPU em Vulkan e DirectX 12.
    //  Roda em um PROCESSO SEPARADO (o proprio BunoTunner.exe com --render): se o driver der erro, so esse
    //  processo cai e o BunoTunner continua aberto. A janela do render e encaixada dentro da janela do teste.
    //  Mesma cena do OpenGL: esfera dourada pixelada + bola de filamentos + fundo com laco pesado de ALU.
    // =====================================================================
    static class FurScene
    {
        [StructLayout(LayoutKind.Sequential)] public struct V { public float X, Y, Z; public uint C; }   // 16 bytes: posicao + cor RGBA8
        public const int XSTR = 2000000;   // filamentos por bloco no modo EXTREMO (64 MB)

        // n filamentos = 2n vertices (linhas). Mesmas cores e proporcoes do render OpenGL.
        public static V[] Build(int n, bool xt)
        {
            V[] a = new V[(long)n * 2]; Random r = new Random(xt ? 7 : 3);
            for (int i = 0; i < n; i++)
            {
                double z = r.NextDouble() * 2 - 1, ph = r.NextDouble() * Math.PI * 2, rr = Math.Sqrt(1 - z * z);
                double nx = rr * Math.Cos(ph), ny = z, nz = rr * Math.Sin(ph);
                double R0 = xt ? 0.30 + r.NextDouble() * 0.25 : 0.5;
                double u = r.NextDouble(), len = xt ? 0.05 + u * u * 0.9 : 0.28 + u * u * 0.62, jit = xt ? 0.12 : 0.1;
                double tone = xt ? Math.Min(1.0, len / 0.9 + r.NextDouble() * 0.25) : r.NextDouble();
                a[i * 2].X = (float)(nx * R0); a[i * 2].Y = (float)(ny * R0); a[i * 2].Z = (float)(nz * R0);
                a[i * 2 + 1].X = (float)(nx * (R0 + len) + (r.NextDouble() - 0.5) * jit);
                a[i * 2 + 1].Y = (float)(ny * (R0 + len) + (r.NextDouble() - 0.5) * jit);
                a[i * 2 + 1].Z = (float)(nz * (R0 + len) + (r.NextDouble() - 0.5) * jit);
                a[i * 2].C = 82u | (43u << 8) | (10u << 16) | ((xt ? 200u : 217u) << 24);
                a[i * 2 + 1].C = (uint)(217 + 38 * tone) | ((uint)(158 + 77 * tone) << 8) | ((uint)(46 + 100 * tone) << 16) | ((xt ? 190u : 204u) << 24);
            }
            return a;
        }

        // matrizes 4x4 por linhas (vetor coluna: v' = M * v)
        public static float[] Mul(float[] a, float[] b)
        {
            float[] r = new float[16];
            for (int i = 0; i < 4; i++)
                for (int j = 0; j < 4; j++)
                    r[i * 4 + j] = a[i * 4] * b[j] + a[i * 4 + 1] * b[4 + j] + a[i * 4 + 2] * b[8 + j] + a[i * 4 + 3] * b[12 + j];
            return r;
        }
        public static float[] Ident() { return new float[] { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 }; }
        public static float[] Trans(float x, float y, float z) { float[] r = Ident(); r[3] = x; r[7] = y; r[11] = z; return r; }
        public static float[] Scale(float s) { float[] r = Ident(); r[0] = s; r[5] = s; r[10] = s; return r; }
        public static float[] Rot(float deg, float x, float y, float z)
        {
            double l = Math.Sqrt(x * x + y * y + z * z); if (l < 1e-9) return Ident();
            x = (float)(x / l); y = (float)(y / l); z = (float)(z / l);
            double a = deg * Math.PI / 180.0; float c = (float)Math.Cos(a), s = (float)Math.Sin(a), k = 1 - c;
            return new float[] {
                x * x * k + c,     x * y * k - z * s, x * z * k + y * s, 0,
                y * x * k + z * s, y * y * k + c,     y * z * k - x * s, 0,
                x * z * k - y * s, y * z * k + x * s, z * z * k + c,     0,
                0, 0, 0, 1 };
        }
        // mesma piramide do glFrustum(-asp*0.1, asp*0.1, -0.1, 0.1, 0.2, 50), com profundidade 0..1; yFlip = Vulkan (Y para baixo)
        public static float[] Proj(float asp, bool yFlip)
        {
            const float n = 0.2f, f = 50f;
            float[] r = new float[16];
            r[0] = 2f / asp; r[5] = yFlip ? -2f : 2f; r[10] = f / (n - f); r[11] = n * f / (n - f); r[14] = -1f;
            return r;
        }
        public static float[] Model(float t)
        {
            return Mul(Trans(0, 0, -3.4f), Mul(Rot(30f + 12f * (float)Math.Sin(t * 0.4), 1, 0, 0), Rot(t * 35f, 0, 1, 0)));
        }
        // bloco k do modo EXTREMO: rotacao e escala proprias (camadas de pelos)
        public static float[] Block(int k)
        {
            float sc = 0.78f + 0.5f * ((k * 7) % 11) / 11f;
            return Mul(Rot(k * 61.8f, (k % 3) * 0.5f + 0.2f, 1f, (k % 5) * 0.2f), Scale(sc));
        }
        // constantes do shader: mvp (16) + t + largura + altura + iteracoes = 20 floats (80 bytes)
        public static void Consts(float[] d, float[] mvp, float t, int w, int h, float it)
        {
            Array.Copy(mvp, d, 16); d[16] = t; d[17] = w; d[18] = h; d[19] = it;
        }
    }

    // memoria nao gerenciada para as estruturas das APIs (zerada; liberada no fim)
    sealed class NMem : IDisposable
    {
        readonly List<IntPtr> all = new List<IntPtr>();
        public IntPtr A(int n) { IntPtr p = Marshal.AllocHGlobal(n); byte[] z = new byte[n]; Marshal.Copy(z, 0, p, n); all.Add(p); return p; }
        public IntPtr S(string s) { IntPtr p = Marshal.StringToHGlobalAnsi(s); all.Add(p); return p; }
        public IntPtr Ptrs(params IntPtr[] v) { IntPtr p = A(Math.Max(1, v.Length) * 8); for (int i = 0; i < v.Length; i++) Marshal.WriteIntPtr(p, i * 8, v[i]); return p; }
        public IntPtr Bytes(byte[] b) { IntPtr p = A(b.Length); Marshal.Copy(b, 0, p, b.Length); return p; }
        public void Dispose() { foreach (IntPtr p in all) Marshal.FreeHGlobal(p); all.Clear(); }
        public static void I(IntPtr p, int o, int v) { Marshal.WriteInt32(p, o, v); }
        public static void U(IntPtr p, int o, uint v) { Marshal.WriteInt32(p, o, unchecked((int)v)); }
        public static void L(IntPtr p, int o, long v) { Marshal.WriteInt64(p, o, v); }
        public static void P(IntPtr p, int o, IntPtr v) { Marshal.WriteIntPtr(p, o, v); }
        public static void F(IntPtr p, int o, float v) { Marshal.WriteInt32(p, o, BitConverter.ToInt32(BitConverter.GetBytes(v), 0)); }
    }

    // ---------- processo filho: janela + render + relatorio pelo stdout ----------
    static class RChild
    {
        static readonly object lk = new object();
        public static void Out(string s) { lock (lk) { try { Console.Out.WriteLine(s.Replace('\n', ' ').Replace('\r', ' ')); Console.Out.Flush(); } catch (Exception) { } } }
        public static volatile bool Quit;
        public static long Frames;
        public static volatile string Extra = "";
        public static string Gpu = ""; public static int Fur = 250000;
        public static bool Xt { get { return Fur < 0; } }
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern IntPtr SetFocus(IntPtr h);
        struct RECT { public int L, T, R, B; }
        public static void Size(IntPtr h, out int w, out int hh)
        {
            RECT r; if (h != IntPtr.Zero && GetClientRect(h, out r)) { w = r.R - r.L; hh = r.B - r.T; } else { w = 0; hh = 0; }
        }
        // ajusta quantos blocos desenhar no EXTREMO para cada quadro levar ~0,4 a 0,9 s (pesadissimo, sem estourar o TDR)
        public static int Adapt(int draw, int count, double ms)
        {
            if (ms > 900) return Math.Max(1, draw * 2 / 3);
            if (ms < 400) return Math.Min(count, draw + 1 + draw / 8);
            return draw;
        }

        class Win : NativeWindow
        {
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x14) { m.Result = (IntPtr)1; return; }                           // WM_ERASEBKGND: o render pinta tudo
                if (m.Msg == 0x100 && (long)m.WParam == 0x1B) { Out("ESC"); return; }           // Esc fecha o teste
                if (m.Msg == 0x10) { Quit = true; return; }                                     // WM_CLOSE
                if (m.Msg == 0x21) { m.Result = (IntPtr)1; return; }                            // WM_MOUSEACTIVATE: ativa sem roubar a janela do teste
                if (m.Msg == 0x201 || m.Msg == 0x204) { try { SetFocus(m.HWnd); } catch (Exception) { } }   // clique na imagem: pega o teclado para o Esc funcionar
                base.WndProc(ref m);
            }
        }

        public static int Entry(string[] a)
        {
            string api = ""; int ppid = 0;
            for (int i = 0; i + 1 < a.Length; i++)
            {
                if (a[i] == "--render") api = a[i + 1];
                else if (a[i] == "--fur") int.TryParse(a[i + 1], out Fur);
                else if (a[i] == "--gpu") Gpu = a[i + 1];
                else if (a[i] == "--ppid") int.TryParse(a[i + 1], out ppid);
            }
            Win w = new Win();
            CreateParams cp = new CreateParams();
            cp.Caption = "BunoTunner render"; cp.Style = unchecked((int)0x80000000) | 0x02000000;   // WS_POPUP | WS_CLIPCHILDREN (o BunoTunner encaixa como filha)
            cp.ExStyle = 0x80;                                                                        // WS_EX_TOOLWINDOW (fora da barra de tarefas)
            cp.X = -32000; cp.Y = -32000; cp.Width = 640; cp.Height = 480;
            w.CreateHandle(cp);
            IntPtr h = w.Handle;
            Out("HWND " + h.ToInt64());
            Th.Thread tin = new Th.Thread(delegate()
            {
                try { string l; while ((l = Console.In.ReadLine()) != null) if (l.Trim() == "Q") break; } catch (Exception) { }
                Quit = true;
            });
            tin.IsBackground = true; tin.Start();
            Th.Thread rt = new Th.Thread(delegate()
            {
                try { if (api == "vk") VkR.Run(h); else Dx12R.Run(h); }
                catch (Exception ex) { Out("ERR " + ex.Message); }
                Quit = true;
            });
            rt.IsBackground = true; rt.Name = "render-" + api; rt.Start();
            Timer tm = new Timer(); tm.Interval = 250; string lastX = null; DateTime pc = DateTime.UtcNow;
            tm.Tick += delegate
            {
                Out("FR " + Th.Interlocked.Read(ref Frames));
                string x = Extra; if (x != lastX) { lastX = x; Out("EXTRA " + x); }
                if (ppid > 0 && (DateTime.UtcNow - pc).TotalSeconds >= 1)
                {
                    pc = DateTime.UtcNow;
                    try { using (Process pp = Process.GetProcessById(ppid)) { if (pp.HasExited) Quit = true; } } catch (Exception) { Quit = true; }
                }
                if (Quit) { tm.Stop(); rt.Join(3000); Application.ExitThread(); }
            };
            tm.Start();
            Application.Run();
            try { w.DestroyHandle(); } catch (Exception) { }
            return 0;
        }
    }

    // ---------- DirectX 12 (COM puro, sem bibliotecas) ----------
    static class Dx12R
    {
        [DllImport("d3d12.dll")] static extern int D3D12CreateDevice(IntPtr adapter, int fl, ref Guid riid, out IntPtr dev);
        [DllImport("d3d12.dll", EntryPoint = "D3D12CreateDevice")] static extern int D3D12Test(IntPtr adapter, int fl, ref Guid riid, IntPtr dev);
        [DllImport("d3d12.dll")] static extern int D3D12SerializeRootSignature(IntPtr desc, int ver, out IntPtr blob, out IntPtr err);
        [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr f);
        [DllImport("d3dcompiler_47.dll", CharSet = CharSet.Ansi)] static extern int D3DCompile(string src, IntPtr size, string name, IntPtr defs, IntPtr inc, string entry, string target, uint f1, uint f2, out IntPtr code, out IntPtr err);
        [DllImport("kernel32.dll")] static extern IntPtr CreateEvent(IntPtr a, bool manual, bool init, IntPtr name);
        [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
        [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")] static extern void CopyMem(IntPtr d, IntPtr s, IntPtr n);

        delegate uint DRel(IntPtr s);
        delegate int DQI(IntPtr s, ref Guid g, out IntPtr o);
        delegate IntPtr DBlobPtr(IntPtr s);
        delegate IntPtr DBlobSize(IntPtr s);
        delegate int DEnumAdapters1(IntPtr s, uint i, out IntPtr a);
        delegate int DGetDesc1(IntPtr s, IntPtr desc);
        delegate int DMakeWA(IntPtr s, IntPtr hwnd, uint flags);
        delegate int DCreateSCHwnd(IntPtr s, IntPtr dev, IntPtr hwnd, IntPtr desc, IntPtr fs, IntPtr output, out IntPtr sc);
        delegate int DQueryVMI(IntPtr s, uint node, int group, IntPtr info);
        delegate int DPresent(IntPtr s, uint sync, uint flags);
        delegate int DGetBuffer(IntPtr s, uint i, ref Guid g, out IntPtr r);
        delegate int DResizeBuffers(IntPtr s, uint n, uint w, uint h, int fmt, uint flags);
        delegate uint DCurIdx(IntPtr s);
        delegate int DCreateQueue(IntPtr s, IntPtr desc, ref Guid g, out IntPtr q);
        delegate int DCreateAlloc(IntPtr s, int type, ref Guid g, out IntPtr a);
        delegate int DCreateGPSO(IntPtr s, IntPtr desc, ref Guid g, out IntPtr p);
        delegate int DCreateList(IntPtr s, uint node, int type, IntPtr alloc, IntPtr pso, ref Guid g, out IntPtr l);
        delegate int DCreateHeap(IntPtr s, IntPtr desc, ref Guid g, out IntPtr h);
        delegate uint DIncSize(IntPtr s, int type);
        delegate int DCreateRS(IntPtr s, uint node, IntPtr blob, IntPtr size, ref Guid g, out IntPtr rs);
        delegate void DCreateView(IntPtr s, IntPtr res, IntPtr desc, IntPtr handle);
        delegate int DCreateCommitted(IntPtr s, IntPtr heapProps, int heapFlags, IntPtr desc, int state, IntPtr clear, ref Guid g, out IntPtr r);
        delegate int DCreateFence(IntPtr s, ulong init, int flags, ref Guid g, out IntPtr f);
        delegate int DRemovedReason(IntPtr s);
        delegate IntPtr DHeapStart(IntPtr s, out IntPtr h);
        delegate int DMap(IntPtr s, uint sub, IntPtr range, out IntPtr data);
        delegate void DUnmap(IntPtr s, uint sub, IntPtr range);
        delegate ulong DGpuVA(IntPtr s);
        delegate void DExec(IntPtr s, uint n, IntPtr lists);
        delegate int DSignal(IntPtr s, IntPtr fence, ulong v);
        delegate int DReset0(IntPtr s);
        delegate ulong DCompleted(IntPtr s);
        delegate int DSetEvent(IntPtr s, ulong v, IntPtr ev);
        delegate int DClose(IntPtr s);
        delegate int DListReset(IntPtr s, IntPtr alloc, IntPtr pso);
        delegate void DDraw(IntPtr s, uint vc, uint ic, uint sv, uint si);
        delegate void DCopyBuf(IntPtr s, IntPtr dst, ulong dOff, IntPtr src, ulong sOff, ulong n);
        delegate void DTopo(IntPtr s, int t);
        delegate void DSetN(IntPtr s, uint n, IntPtr p);
        delegate void DSetPtr(IntPtr s, IntPtr p);
        delegate void DRootConsts(IntPtr s, uint idx, uint n, float[] data, uint off);
        delegate void DSetVB(IntPtr s, uint start, uint n, IntPtr views);
        delegate void DOMSetRT(IntPtr s, uint n, ref IntPtr rtv, int single, ref IntPtr dsv);
        delegate void DClearDSV(IntPtr s, IntPtr h, int flags, float d, byte st, uint n, IntPtr rects);
        delegate void DClearRTV(IntPtr s, IntPtr h, float[] c, uint n, IntPtr rects);

        static T F<T>(IntPtr o, int i) where T : class { return Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(o), i * IntPtr.Size), typeof(T)) as T; }
        static void Rel(IntPtr o) { if (o != IntPtr.Zero) F<DRel>(o, 2)(o); }
        static void Ck(int hr, string what) { if (hr < 0) throw new Exception(what + " falhou (0x" + hr.ToString("X8") + ")"); }

        static Guid IID_Factory2 = new Guid("50c83a1c-e072-4c48-87b0-3630fa36a6d0"), IID_Adapter3 = new Guid("645967a4-1392-4310-a798-8053ce3e93fd");
        static Guid IID_Device = new Guid("189819f1-1db6-4b57-be54-1821339b85f7"), IID_Queue = new Guid("0ec870a6-5d7e-4c22-8cfc-5baae07616ed");
        static Guid IID_Alloc = new Guid("6102dee4-af59-4b09-b999-b44d73f09b24"), IID_List = new Guid("5b160d0f-ac1b-4185-8ba8-b3ae42a5a455");
        static Guid IID_Fence = new Guid("0a753dcf-c4d8-4b91-adf6-be5a60d95a76"), IID_Heap = new Guid("8efb471d-616c-4f49-90f7-127bb763fa51");
        static Guid IID_Res = new Guid("696442be-a72e-4059-bc79-5b5c98040fad"), IID_RS = new Guid("c54a6b66-72df-4ee8-8be5-a946a1429214");
        static Guid IID_PSO = new Guid("765a30f3-f624-4c6f-a828-ace948622445"), IID_SC3 = new Guid("94d99bdb-f1f8-4ab0-b236-7da0170edab1");

        const string HLSL = @"cbuffer C : register(b0) { row_major float4x4 mvp; float t; float2 res; float it; };
static const float3 PAL[7] = { float3(0.42,0.26,0.04), float3(0.62,0.40,0.06), float3(0.80,0.55,0.08), float3(0.93,0.70,0.14), float3(0.98,0.80,0.25), float3(1.0,0.90,0.50), float3(1.0,0.97,0.78) };
struct VO { float4 pos : SV_Position; };
VO VB(uint id : SV_VertexID) { VO o; float2 uv = float2((id << 1) & 2, id & 2); o.pos = float4(uv.x * 2.0 - 1.0, 1.0 - uv.y * 2.0, 0.0, 1.0); return o; }
struct PO { float4 c : SV_Target; float d : SV_Depth; };
PO PB(VO i) {
    PO o;
    float2 fc = float2(i.pos.x, res.y - i.pos.y);
    float2 p = (fc - 0.5 * res) / res.y; float2 q = p * 3.0; float a = 0.0;
    int n = (int)min(it, 6000.0);
    [loop] for (int k = 0; k < n; k++) { q = float2(sin(q.y * 1.7 + t) + q.x * 0.3, cos(q.x * 1.3 - t) - q.y * 0.3); a += length(q) * 0.01; }
    float r = length(p); float ang = atan2(p.y, p.x);
    float rl = abs(frac(r * 6.0) - 0.5); float ring = smoothstep(0.47, 0.5, rl);
    float sa = abs(frac(ang * 3.8197186) - 0.5); float spoke = smoothstep(0.46, 0.5, sa);
    float fade = 1.0 - smoothstep(0.25, 1.3, r) * 0.7;
    float3 c = float3(0.03, 0.04, 0.06) + float3(0.10, 0.13, 0.20) * max(ring, spoke) * fade + a * 0.0001;
    float dep = 1.0;
    float cell = max(2.0, floor(res.y / 110.0));
    float2 ci = floor(fc / cell);
    float2 fq = (ci + 0.5) * cell;
    float asp = res.x / res.y;
    float2 nd = fq / res * 2.0 - 1.0;
    float3 d = normalize(float3(nd.x * asp * 0.5, nd.y * 0.5, -1.0));
    float3 Cc = float3(0.0, 0.0, -3.4);
    float b = dot(d, Cc); float h = b * b - (dot(Cc, Cc) - 0.25);
    if (h > 0.0) {
        float tt = b - sqrt(h); float3 P = d * tt; float3 N = normalize(P - Cc);
        float lt = dot(N, normalize(float3(-0.5, 0.55, 0.65)));
        lt += (fmod(ci.x * 7.0 + ci.y * 13.0 + ci.x * ci.y, 5.0) - 2.0) * 0.05;
        int lev = (int)clamp(floor((lt + 0.1) * 5.2), 0.0, 6.0);
        if (N.z < 0.37) lev = max(0, lev - 2);
        c = PAL[lev];
        dep = 0.0;   // como no OpenGL: a esfera fica sempre na frente dos pelos
    }
    o.c = float4(c, 1.0); o.d = dep;
    return o;
}
struct FI { float3 p : POSITION; float4 c : COLOR; };
struct FO { float4 pos : SV_Position; float4 c : COLOR; };
FO VF(FI i) { FO o; o.pos = mul(mvp, float4(i.p, 1.0)); o.c = i.c; return o; }
float4 PF(FO i) : SV_Target { return i.c; }
";

        static IntPtr Compile(string entry, string target)
        {
            IntPtr code, err;
            int hr = D3DCompile(HLSL, (IntPtr)HLSL.Length, "furball", IntPtr.Zero, IntPtr.Zero, entry, target, 1u << 15, 0, out code, out err);
            if (hr < 0)
            {
                string m = "";
                if (err != IntPtr.Zero) { m = Marshal.PtrToStringAnsi(F<DBlobPtr>(err, 3)(err)); Rel(err); }
                throw new Exception("shader " + entry + ": " + m);
            }
            if (err != IntPtr.Zero) Rel(err);
            return code;
        }

        // ---- estado ----
        static IntPtr dev, queue, sc, sc3, alloc, list, fence, fenceEv, rtvHeap, dsvHeap, rs, psoBg, psoFur, depth;
        static IntPtr[] bb = new IntPtr[3];
        static IntPtr rtvStart, dsvStart; static uint rtvInc; static ulong fenceVal;
        static int curW, curH, manualIdx;
        static NMem m = new NMem();

        static void Wait()
        {
            fenceVal++;
            Ck(F<DSignal>(queue, 14)(queue, fence, fenceVal), "Signal");
            if (F<DCompleted>(fence, 8)(fence) < fenceVal)
            {
                Ck(F<DSetEvent>(fence, 9)(fence, fenceVal, fenceEv), "SetEventOnCompletion");
                WaitForSingleObject(fenceEv, 0xFFFFFFFF);
            }
        }

        static IntPtr Committed(int heapType, long width, int height, int format, int dim, int layout, int flags, int state, IntPtr clear)
        {
            IntPtr hp = m.A(20); NMem.I(hp, 0, heapType);
            IntPtr rd = m.A(56);
            NMem.I(rd, 0, dim); NMem.L(rd, 16, width); NMem.I(rd, 24, height); Marshal.WriteInt16(rd, 28, 1); Marshal.WriteInt16(rd, 30, 1);
            NMem.I(rd, 32, format); NMem.I(rd, 36, 1); NMem.I(rd, 44, layout); NMem.I(rd, 48, flags);
            IntPtr r; int hr = F<DCreateCommitted>(dev, 27)(dev, hp, 0, rd, state, clear, ref IID_Res, out r);
            return hr < 0 ? IntPtr.Zero : r;
        }

        static void Targets(int w, int h)
        {
            for (uint i = 0; i < 3; i++)
            {
                IntPtr r; Ck(F<DGetBuffer>(sc, 9)(sc, i, ref IID_Res, out r), "GetBuffer"); bb[i] = r;
                F<DCreateView>(dev, 20)(dev, r, IntPtr.Zero, (IntPtr)(rtvStart.ToInt64() + i * rtvInc));
            }
            IntPtr cv = m.A(20); NMem.I(cv, 0, 40); NMem.F(cv, 4, 1f);
            depth = Committed(1, w, h, 40, 3, 0, 2, 0x10, cv);
            if (depth == IntPtr.Zero) throw new Exception("não consegui criar o buffer de profundidade");
            F<DCreateView>(dev, 21)(dev, depth, IntPtr.Zero, dsvStart);
            curW = w; curH = h; manualIdx = 0;
        }
        static void FreeTargets() { for (int i = 0; i < 3; i++) { Rel(bb[i]); bb[i] = IntPtr.Zero; } Rel(depth); depth = IntPtr.Zero; }

        static IntPtr Pso(IntPtr vs, IntPtr ps, bool fur)
        {
            IntPtr d = m.A(656);
            NMem.P(d, 0, rs);
            NMem.P(d, 8, F<DBlobPtr>(vs, 3)(vs)); NMem.P(d, 16, F<DBlobSize>(vs, 4)(vs));
            NMem.P(d, 24, F<DBlobPtr>(ps, 3)(ps)); NMem.P(d, 32, F<DBlobSize>(ps, 4)(ps));
            for (int i = 0; i < 8; i++)
            {
                int o = 120 + 8 + i * 40;
                NMem.I(d, o, fur ? 1 : 0); NMem.I(d, o + 4, 0);
                NMem.I(d, o + 8, 5); NMem.I(d, o + 12, 6); NMem.I(d, o + 16, 1);     // SRC_ALPHA, INV_SRC_ALPHA, ADD
                NMem.I(d, o + 20, 2); NMem.I(d, o + 24, 1); NMem.I(d, o + 28, 1);     // ONE, ZERO, ADD
                NMem.I(d, o + 32, 4); Marshal.WriteByte(d, o + 36, 0xF);              // NOOP, RGBA
            }
            NMem.U(d, 448, 0xFFFFFFFF);
            NMem.I(d, 452, 3); NMem.I(d, 456, 1); NMem.I(d, 476, 1);                   // SOLID, NONE, DepthClip
            NMem.I(d, 496, 1); NMem.I(d, 500, fur ? 0 : 1); NMem.I(d, 504, fur ? 2 : 8); // profundidade: fundo escreve sempre, pelos testam LESS
            Marshal.WriteByte(d, 512, 0xFF); Marshal.WriteByte(d, 513, 0xFF);
            for (int f = 0; f < 2; f++) { int o = 516 + f * 16; NMem.I(d, o, 1); NMem.I(d, o + 4, 1); NMem.I(d, o + 8, 1); NMem.I(d, o + 12, 8); }
            if (fur)
            {
                IntPtr il = m.A(64);
                NMem.P(il, 0, m.S("POSITION")); NMem.I(il, 12, 6); NMem.I(il, 20, 0);
                NMem.P(il, 32, m.S("COLOR")); NMem.I(il, 44, 28); NMem.I(il, 52, 12);
                NMem.P(d, 552, il); NMem.I(d, 560, 2);
            }
            NMem.I(d, 572, fur ? 2 : 3);
            NMem.I(d, 576, 1); NMem.I(d, 580, 28); NMem.I(d, 612, 40); NMem.I(d, 616, 1);
            IntPtr p; Ck(F<DCreateGPSO>(dev, 10)(dev, d, ref IID_PSO, out p), "CreateGraphicsPipelineState");
            return p;
        }

        public static void Run(IntPtr hwnd)
        {
            if (IntPtr.Size != 8) throw new Exception("o DirectX 12 precisa do BunoTunner rodando em 64 bits");
            IntPtr fac; Ck(CreateDXGIFactory1(ref IID_Factory2, out fac), "CreateDXGIFactory1");
            // placa: a selecionada no BunoTunner (pelo nome); senao a de mais memoria dedicada
            IntPtr adapter = IntPtr.Zero; string aName = ""; long aMem = 0;
            IntPtr desc = m.A(512);
            for (uint i = 0; ; i++)
            {
                IntPtr a; int hr = F<DEnumAdapters1>(fac, 12)(fac, i, out a);
                if (hr < 0) break;
                F<DGetDesc1>(a, 10)(a, desc);
                string nm = Marshal.PtrToStringUni(desc) ?? ""; long mem = Marshal.ReadIntPtr(desc, 272).ToInt64(); int fl = Marshal.ReadInt32(desc, 304);
                Guid gd = IID_Device;
                bool ok = (fl & 2) == 0 && D3D12Test(a, 0xb000, ref gd, IntPtr.Zero) >= 0;
                bool match = RChild.Gpu.Length > 0 && Bench.GpuNameMatch(nm, RChild.Gpu);
                if (ok && (adapter == IntPtr.Zero || match || (!Bench.GpuNameMatch(aName, RChild.Gpu) && mem > aMem)))
                {
                    if (adapter != IntPtr.Zero) Rel(adapter);
                    adapter = a; aName = nm.Trim(); aMem = mem;
                }
                else Rel(a);
            }
            if (adapter == IntPtr.Zero) throw new Exception("nenhuma placa com suporte a DirectX 12");
            Ck(D3D12CreateDevice(adapter, 0xb000, ref IID_Device, out dev), "D3D12CreateDevice");

            IntPtr qd = m.A(16);
            Ck(F<DCreateQueue>(dev, 8)(dev, qd, ref IID_Queue, out queue), "CreateCommandQueue");
            int w, h; RChild.Size(hwnd, out w, out h); w = Math.Max(8, w); h = Math.Max(8, h);
            IntPtr sd = m.A(48);
            NMem.I(sd, 0, w); NMem.I(sd, 4, h); NMem.I(sd, 8, 28); NMem.I(sd, 16, 1); NMem.I(sd, 24, 0x20); NMem.I(sd, 28, 3); NMem.I(sd, 36, 4);
            Ck(F<DCreateSCHwnd>(fac, 15)(fac, queue, hwnd, sd, IntPtr.Zero, IntPtr.Zero, out sc), "CreateSwapChainForHwnd");
            F<DMakeWA>(fac, 8)(fac, hwnd, 2);
            if (F<DQI>(sc, 0)(sc, ref IID_SC3, out sc3) < 0) sc3 = IntPtr.Zero;

            IntPtr hd = m.A(16); NMem.I(hd, 0, 2); NMem.I(hd, 4, 3);
            Ck(F<DCreateHeap>(dev, 14)(dev, hd, ref IID_Heap, out rtvHeap), "CreateDescriptorHeap(RTV)");
            IntPtr hd2 = m.A(16); NMem.I(hd2, 0, 3); NMem.I(hd2, 4, 1);
            Ck(F<DCreateHeap>(dev, 14)(dev, hd2, ref IID_Heap, out dsvHeap), "CreateDescriptorHeap(DSV)");
            F<DHeapStart>(rtvHeap, 9)(rtvHeap, out rtvStart);
            F<DHeapStart>(dsvHeap, 9)(dsvHeap, out dsvStart);
            rtvInc = F<DIncSize>(dev, 15)(dev, 2);
            Targets(w, h);

            // assinatura: 20 constantes de 32 bits (mvp + t + tamanho + iteracoes) para os dois shaders
            IntPtr prm = m.A(32); NMem.I(prm, 0, 1); NMem.I(prm, 8, 0); NMem.I(prm, 12, 0); NMem.I(prm, 16, 20); NMem.I(prm, 24, 0);
            IntPtr rsd = m.A(40); NMem.I(rsd, 0, 1); NMem.P(rsd, 8, prm); NMem.I(rsd, 32, 1);
            IntPtr blob, berr;
            if (D3D12SerializeRootSignature(rsd, 1, out blob, out berr) < 0) throw new Exception("D3D12SerializeRootSignature falhou");
            Ck(F<DCreateRS>(dev, 16)(dev, 0, F<DBlobPtr>(blob, 3)(blob), F<DBlobSize>(blob, 4)(blob), ref IID_RS, out rs), "CreateRootSignature");
            Rel(blob);

            IntPtr vb = Compile("VB", "vs_5_0"), pb = Compile("PB", "ps_5_0"), vf = Compile("VF", "vs_5_0"), pf = Compile("PF", "ps_5_0");
            psoBg = Pso(vb, pb, false); psoFur = Pso(vf, pf, true);
            Rel(vb); Rel(pb); Rel(vf); Rel(pf);

            Ck(F<DCreateAlloc>(dev, 9)(dev, 0, ref IID_Alloc, out alloc), "CreateCommandAllocator");
            Ck(F<DCreateList>(dev, 12)(dev, 0, 0, alloc, IntPtr.Zero, ref IID_List, out list), "CreateCommandList");
            F<DClose>(list, 9)(list);
            Ck(F<DCreateFence>(dev, 36)(dev, 0, 0, ref IID_Fence, out fence), "CreateFence");
            fenceEv = CreateEvent(IntPtr.Zero, false, false, IntPtr.Zero);

            // ---- filamentos na memoria de video ----
            bool xt = RChild.Xt;
            int N = xt ? FurScene.XSTR : Math.Max(10000, Math.Min(1000000, RChild.Fur));
            long chunk = (long)N * 2 * 16;
            List<IntPtr> vbs = new List<IntPtr>(); List<ulong> vas = new List<ulong>();
            long target = chunk;
            if (xt)
            {
                target = Math.Max(512L << 20, aMem * 3 / 4);
                IntPtr a3;
                if (F<DQI>(adapter, 0)(adapter, ref IID_Adapter3, out a3) >= 0)
                {
                    IntPtr vi = m.A(32);
                    if (F<DQueryVMI>(a3, 14)(a3, 0, 0, vi) >= 0)
                    {
                        long budget = Marshal.ReadInt64(vi, 0), used = Marshal.ReadInt64(vi, 8);
                        if (budget > used) target = (long)((budget - used) * 0.82);
                    }
                    Rel(a3);
                }
                target = Math.Max(512L << 20, Math.Min(14L << 30, target));
                RChild.Extra = "EXTREMO: alocando a VRAM...";
            }
            FurScene.V[] tmpl = FurScene.Build(N, xt);
            IntPtr up = Committed(2, chunk, 1, 0, 1, 1, 0, 0xAC3, IntPtr.Zero);
            if (up == IntPtr.Zero) throw new Exception("não consegui criar o buffer de envio (" + (chunk >> 20) + " MB)");
            IntPtr dst; IntPtr rng = m.A(16);
            Ck(F<DMap>(up, 8)(up, 0, rng, out dst), "Map");
            GCHandle gh = GCHandle.Alloc(tmpl, GCHandleType.Pinned);
            try { CopyMem(dst, gh.AddrOfPinnedObject(), (IntPtr)chunk); } finally { gh.Free(); }
            F<DUnmap>(up, 9)(up, 0, IntPtr.Zero);
            tmpl = null;
            while (vbs.Count < (xt ? 256 : 1) && (long)(vbs.Count + 1) * chunk <= Math.Max(chunk, target) && !RChild.Quit)
            {
                IntPtr b = Committed(1, chunk, 1, 0, 1, 1, 0, 0, IntPtr.Zero);   // memoria de video (heap DEFAULT)
                if (b == IntPtr.Zero) break;
                F<DReset0>(alloc, 8)(alloc);
                F<DListReset>(list, 10)(list, alloc, IntPtr.Zero);
                F<DCopyBuf>(list, 15)(list, b, 0, up, 0, (ulong)chunk);
                F<DClose>(list, 9)(list);
                IntPtr lp = m.Ptrs(list); F<DExec>(queue, 10)(queue, 1, lp);
                Wait();
                vbs.Add(b); vas.Add(F<DGpuVA>(b, 11)(b));
                if (xt) RChild.Extra = "EXTREMO: alocando a VRAM... " + ((vbs.Count * chunk) >> 20) + " MB";
            }
            Rel(up);
            if (vbs.Count == 0) throw new Exception("não consegui alocar memória de vídeo para os filamentos");
            CultureInfo br = CultureInfo.GetCultureInfo("pt-BR");
            float SHIT = xt ? 3500f : 1200f;
            string load = xt ? "EXTREMO: " + ((vbs.Count * chunk) >> 20) + " MB de VRAM, " + ((long)vbs.Count * N).ToString("N0", br) + " filamentos + shader " + (int)SHIT + " it"
                             : N.ToString("N0", br) + " filamentos + shader " + (int)SHIT + " it";
            RChild.Out("INFO " + aName.Replace("|", "/") + "|DirectX 12|" + load);
            RChild.Extra = aName + "  |  bola de filamentos DirectX 12 (" + load + ")";
            RChild.Out("STATE 1");

            // ---- laco de render ----
            float[] cs = new float[20]; IntPtr vp = m.A(24), sr = m.A(16), bar = m.A(32), vbv = m.A(16);
            float[] black = { 0.02f, 0.02f, 0.03f, 1f };
            DPresent present = F<DPresent>(sc, 8); DReset0 aReset = F<DReset0>(alloc, 8); DListReset lReset = F<DListReset>(list, 10);
            DSetN barrier = F<DSetN>(list, 26), viewports = F<DSetN>(list, 21), scissors = F<DSetN>(list, 22); DSetVB setVB = F<DSetVB>(list, 44);
            DTopo topo = F<DTopo>(list, 20); DSetPtr setPso = F<DSetPtr>(list, 25), setRS = F<DSetPtr>(list, 30);
            DRootConsts consts = F<DRootConsts>(list, 36); DDraw draw = F<DDraw>(list, 12); DClose close = F<DClose>(list, 9);
            DOMSetRT omrt = F<DOMSetRT>(list, 46); DClearDSV cdsv = F<DClearDSV>(list, 47); DClearRTV crtv = F<DClearRTV>(list, 48);
            DExec exec = F<DExec>(queue, 10); IntPtr lst = m.Ptrs(list);
            DateTime t0 = DateTime.UtcNow; int xtDraw = 2, xtRot = 0;
            while (!RChild.Quit)
            {
                DateTime fs = DateTime.UtcNow;
                RChild.Size(hwnd, out w, out h);
                if (w < 8 || h < 8) { Th.Thread.Sleep(50); continue; }
                if (w != curW || h != curH)
                {
                    Wait(); FreeTargets();
                    Ck(F<DResizeBuffers>(sc, 13)(sc, 0, (uint)w, (uint)h, 0, 0), "ResizeBuffers");
                    Targets(w, h);
                }
                float t = (float)(DateTime.UtcNow - t0).TotalSeconds;
                int idx = sc3 != IntPtr.Zero ? (int)F<DCurIdx>(sc3, 36)(sc3) : manualIdx;
                aReset(alloc); lReset(list, alloc, psoBg);
                NMem.I(bar, 0, 0); NMem.I(bar, 4, 0); NMem.P(bar, 8, bb[idx]); NMem.U(bar, 16, 0xFFFFFFFF); NMem.I(bar, 20, 0); NMem.I(bar, 24, 4);
                barrier(list, 1, bar);
                NMem.F(vp, 0, 0); NMem.F(vp, 4, 0); NMem.F(vp, 8, w); NMem.F(vp, 12, h); NMem.F(vp, 16, 0); NMem.F(vp, 20, 1);
                viewports(list, 1, vp);
                NMem.I(sr, 0, 0); NMem.I(sr, 4, 0); NMem.I(sr, 8, w); NMem.I(sr, 12, h); scissors(list, 1, sr);
                IntPtr rtvH = (IntPtr)(rtvStart.ToInt64() + idx * rtvInc), dsvH = dsvStart;
                omrt(list, 1, ref rtvH, 0, ref dsvH);
                crtv(list, rtvH, black, 0, IntPtr.Zero);
                cdsv(list, dsvH, 1, 1f, 0, 0, IntPtr.Zero);
                setRS(list, rs);
                FurScene.Consts(cs, FurScene.Ident(), t, w, h, SHIT);
                consts(list, 0, 20, cs, 0);
                topo(list, 4);
                if (xt)
                {
                    // fundo em 16 ladrilhos (comandos curtos)
                    for (int ty = 0; ty < 4; ty++)
                        for (int tx = 0; tx < 4; tx++)
                        {
                            NMem.I(sr, 0, w * tx / 4); NMem.I(sr, 4, h * ty / 4); NMem.I(sr, 8, w * (tx + 1) / 4); NMem.I(sr, 12, h * (ty + 1) / 4);
                            scissors(list, 1, sr); draw(list, 3, 1, 0, 0);
                        }
                    NMem.I(sr, 0, 0); NMem.I(sr, 4, 0); NMem.I(sr, 8, w); NMem.I(sr, 12, h); scissors(list, 1, sr);
                }
                else draw(list, 3, 1, 0, 0);
                setPso(list, psoFur); topo(list, 2);
                float[] bas = FurScene.Mul(FurScene.Proj(w / (float)h, false), FurScene.Model(t));
                int nb = xt ? Math.Min(vbs.Count, xtDraw) : 2;
                for (int d = 0; d < nb; d++)
                {
                    int bi = xt ? (xtRot + d) % vbs.Count : 0;
                    NMem.L(vbv, 0, (long)vas[bi]); NMem.U(vbv, 8, (uint)chunk); NMem.I(vbv, 12, 16);
                    setVB(list, 0, 1, vbv);
                    float[] mvp = xt ? FurScene.Mul(bas, FurScene.Block(bi)) : FurScene.Mul(bas, FurScene.Rot(d * 0.35f, 0, 1, 0));
                    FurScene.Consts(cs, mvp, t, w, h, SHIT);
                    consts(list, 0, 20, cs, 0);
                    draw(list, (uint)(N * 2), 1, 0, 0);
                }
                NMem.I(bar, 20, 4); NMem.I(bar, 24, 0);
                barrier(list, 1, bar);
                Ck(close(list), "Close");
                exec(queue, 1, lst);
                int phr = present(sc, 0, 0);
                if (phr < 0)
                {
                    int why = F<DRemovedReason>(dev, 37)(dev);
                    throw new Exception("Present falhou (0x" + phr.ToString("X8") + (why < 0 ? ", dispositivo removido 0x" + why.ToString("X8") : "") + ")");
                }
                manualIdx = (manualIdx + 1) % 3;
                Wait();
                Th.Interlocked.Increment(ref RChild.Frames);
                if (xt)
                {
                    xtRot = (xtRot + nb) % vbs.Count;
                    xtDraw = RChild.Adapt(xtDraw, vbs.Count, (DateTime.UtcNow - fs).TotalMilliseconds);
                    RChild.Extra = aName + "  |  " + load + "  |  " + Math.Min(vbs.Count, xtDraw) + " blocos/quadro";
                }
            }
            try { Wait(); } catch (Exception) { }
        }
    }

    // ---------- Vulkan (funcoes carregadas do vulkan-1.dll do driver) ----------
    static class VkR
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr LoadLibraryA(string n);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr m, string n);
        [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandleA(IntPtr n);
        [DllImport("libdl.so.2")] static extern IntPtr dlopen(string f, int flags);
        [DllImport("libdl.so.2")] static extern IntPtr dlsym(IntPtr h, string n);
        [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")] static extern void CopyMem(IntPtr d, IntPtr s, IntPtr n);
        [DllImport("libc", EntryPoint = "memcpy")] static extern IntPtr memcpy(IntPtr d, IntPtr s, IntPtr n);
        static bool Unix { get { int p = (int)Environment.OSVersion.Platform; return p == 4 || p == 6 || p == 128; } }
        static void Copy(IntPtr d, IntPtr s, long n) { if (Unix) memcpy(d, s, (IntPtr)n); else CopyMem(d, s, (IntPtr)n); }

        delegate IntPtr DGIPA(IntPtr inst, [MarshalAs(UnmanagedType.LPStr)] string name);
        delegate int DCreateInstance(IntPtr ci, IntPtr alloc, out IntPtr inst);
        delegate int DEnumPD(IntPtr inst, ref uint n, IntPtr pds);
        delegate void DPDProps(IntPtr pd, IntPtr props);
        delegate void DQFProps(IntPtr pd, ref uint n, IntPtr props);
        delegate int DCreateSurf(IntPtr inst, IntPtr ci, IntPtr alloc, out ulong s);
        delegate int DSurfSupport(IntPtr pd, uint qfi, ulong s, out uint ok);
        delegate int DSurfCaps(IntPtr pd, ulong s, IntPtr caps);
        delegate int DSurfList(IntPtr pd, ulong s, ref uint n, IntPtr list);
        delegate int DCreateDevice(IntPtr pd, IntPtr ci, IntPtr alloc, out IntPtr dev);
        delegate void DGetQueue(IntPtr dev, uint qfi, uint i, out IntPtr q);
        delegate int DCreate(IntPtr dev, IntPtr ci, IntPtr alloc, out ulong h);
        delegate void DDestroy(IntPtr dev, ulong h, IntPtr alloc);
        delegate int DSwapImages(IntPtr dev, ulong sc, ref uint n, IntPtr imgs);
        delegate void DMemReq(IntPtr dev, ulong h, IntPtr req);
        delegate int DBind(IntPtr dev, ulong h, ulong mem, ulong off);
        delegate int DPipelines(IntPtr dev, ulong cache, uint n, IntPtr ci, IntPtr alloc, out ulong p);
        delegate int DAllocCmd(IntPtr dev, IntPtr ai, out IntPtr cmd);
        delegate int DMapMem(IntPtr dev, ulong mem, ulong off, ulong size, uint flags, out IntPtr data);
        delegate void DUnmapMem(IntPtr dev, ulong mem);
        delegate int DBegin(IntPtr cmd, IntPtr bi);
        delegate int DCmd0(IntPtr cmd);
        delegate int DResetCmd(IntPtr cmd, uint flags);
        delegate void DCmdCopy(IntPtr cmd, ulong src, ulong dst, uint n, IntPtr regions);
        delegate void DCmdCopyImg(IntPtr cmd, ulong img, int layout, ulong buf, uint n, IntPtr regions);
        delegate int DSubmit(IntPtr q, uint n, IntPtr submits, ulong fence);
        delegate int DWaitIdle(IntPtr q);
        delegate int DAcquire(IntPtr dev, ulong sc, ulong timeout, ulong sem, ulong fence, out uint idx);
        delegate int DFences(IntPtr dev, uint n, ref ulong f, uint all, ulong timeout);
        delegate int DResetFences(IntPtr dev, uint n, ref ulong f);
        delegate void DBeginRP(IntPtr cmd, IntPtr bi, uint contents);
        delegate void DEndRP(IntPtr cmd);
        delegate void DBindPipe(IntPtr cmd, uint point, ulong p);
        delegate void DSetVS(IntPtr cmd, uint first, uint n, IntPtr p);
        delegate void DPush(IntPtr cmd, ulong layout, uint stages, uint off, uint size, float[] v);
        delegate void DDraw(IntPtr cmd, uint vc, uint ic, uint fv, uint fi);
        delegate void DBindVB(IntPtr cmd, uint first, uint n, ref ulong buf, ref ulong off);
        delegate int DPresent(IntPtr q, IntPtr pi);

        static DGIPA gipa; static IntPtr inst, pd, dev, queue; static uint qfi;
        static T G<T>(string n) where T : class
        {
            IntPtr p = gipa(inst, n);
            if (p == IntPtr.Zero) throw new Exception("função Vulkan ausente: " + n);
            return Marshal.GetDelegateForFunctionPointer(p, typeof(T)) as T;
        }
        static void Ck(int r, string what) { if (r < 0) throw new Exception(what + " falhou (VkResult " + r + ")"); }

        static readonly string[] SpvB64 = Res.Lines("VkR.SpvB64");   // dados em src/Recursos/VkR.SpvB64.txt (embutido no .exe)

        static NMem m = new NMem();
        static ulong surface, swapchain, renderPass, layout, pipeBg, pipeFur, cmdPool, depthImg, depthMem, depthView, semAcq, fenceF;
        static ulong[] images = new ulong[0], views = new ulong[0], fbs = new ulong[0], semDone = new ulong[0];
        static int colorFmt = 44, curW, curH; static IntPtr memProps, cmd;
        static bool headless;

        static int MemType(uint bits, int want)
        {
            int n = Marshal.ReadInt32(memProps, 0);
            for (int i = 0; i < n; i++)
                if ((bits & (1u << i)) != 0 && (Marshal.ReadInt32(memProps, 4 + i * 8) & want) == want) return i;
            return -1;
        }
        static ulong Alloc(ulong h, bool image, int want, out ulong mem)
        {
            IntPtr req = m.A(24);
            if (image) G<DMemReq>("vkGetImageMemoryRequirements")(dev, h, req); else G<DMemReq>("vkGetBufferMemoryRequirements")(dev, h, req);
            long size = Marshal.ReadInt64(req, 0); uint bits = (uint)Marshal.ReadInt32(req, 16);
            int mt = MemType(bits, want); if (mt < 0 && want != 0) mt = MemType(bits, want & 1);
            if (mt < 0) throw new Exception("nenhum tipo de memória compatível");
            IntPtr ai = m.A(32); NMem.I(ai, 0, 5); NMem.L(ai, 16, size); NMem.I(ai, 24, mt);
            int r = G<DCreate>("vkAllocateMemory")(dev, ai, IntPtr.Zero, out mem);
            if (r < 0) { mem = 0; return 0; }
            r = image ? G<DBind>("vkBindImageMemory")(dev, h, mem, 0) : G<DBind>("vkBindBufferMemory")(dev, h, mem, 0);
            Ck(r, "vkBind*Memory");
            return (ulong)size;
        }
        static ulong Buffer(long size, int usage)
        {
            IntPtr bi = m.A(56); NMem.I(bi, 0, 12); NMem.L(bi, 24, size); NMem.I(bi, 32, usage);
            ulong b; int r = G<DCreate>("vkCreateBuffer")(dev, bi, IntPtr.Zero, out b);
            return r < 0 ? 0 : b;
        }
        static ulong View(ulong img, int fmt, int aspect)
        {
            IntPtr vi = m.A(80); NMem.I(vi, 0, 15); NMem.L(vi, 24, (long)img); NMem.I(vi, 32, 1); NMem.I(vi, 36, fmt);
            NMem.I(vi, 56, aspect); NMem.I(vi, 64, 1); NMem.I(vi, 72, 1);
            ulong v; Ck(G<DCreate>("vkCreateImageView")(dev, vi, IntPtr.Zero, out v), "vkCreateImageView"); return v;
        }
        static ulong Image(int w, int h, int fmt, int usage, int want, out ulong mem)
        {
            IntPtr ii = m.A(88); NMem.I(ii, 0, 14); NMem.I(ii, 20, 1); NMem.I(ii, 24, fmt); NMem.I(ii, 28, w); NMem.I(ii, 32, h); NMem.I(ii, 36, 1);
            NMem.I(ii, 40, 1); NMem.I(ii, 44, 1); NMem.I(ii, 48, 1); NMem.I(ii, 52, 0); NMem.I(ii, 56, usage);
            ulong img; Ck(G<DCreate>("vkCreateImage")(dev, ii, IntPtr.Zero, out img), "vkCreateImage");
            Alloc(img, true, want, out mem);
            if (mem == 0) throw new Exception("sem memória para a imagem " + w + "x" + h);
            return img;
        }
        static void OneShot(Action<IntPtr> rec)
        {
            IntPtr bi = m.A(32); NMem.I(bi, 0, 42); NMem.I(bi, 16, 1);
            G<DResetCmd>("vkResetCommandBuffer")(cmd, 0);
            Ck(G<DBegin>("vkBeginCommandBuffer")(cmd, bi), "vkBeginCommandBuffer");
            rec(cmd);
            Ck(G<DCmd0>("vkEndCommandBuffer")(cmd), "vkEndCommandBuffer");
            IntPtr si = m.A(72); NMem.I(si, 0, 4); NMem.I(si, 40, 1); NMem.P(si, 48, m.Ptrs(cmd));
            Ck(G<DSubmit>("vkQueueSubmit")(queue, 1, si, 0), "vkQueueSubmit");
            Ck(G<DWaitIdle>("vkQueueWaitIdle")(queue), "vkQueueWaitIdle");
        }

        static void DestroyTargets()
        {
            DDestroy dfb = G<DDestroy>("vkDestroyFramebuffer"), dv = G<DDestroy>("vkDestroyImageView");
            foreach (ulong f in fbs) if (f != 0) dfb(dev, f, IntPtr.Zero);
            foreach (ulong v in views) if (v != 0) dv(dev, v, IntPtr.Zero);
            if (depthView != 0) dv(dev, depthView, IntPtr.Zero);
            if (depthImg != 0) G<DDestroy>("vkDestroyImage")(dev, depthImg, IntPtr.Zero);
            if (depthMem != 0) G<DDestroy>("vkFreeMemory")(dev, depthMem, IntPtr.Zero);
            if (headless && images.Length > 0) { G<DDestroy>("vkDestroyImage")(dev, images[0], IntPtr.Zero); if (hlMem != 0) G<DDestroy>("vkFreeMemory")(dev, hlMem, IntPtr.Zero); hlMem = 0; }
            fbs = new ulong[0]; views = new ulong[0]; depthView = depthImg = depthMem = 0;
        }

        static ulong hlMem;
        static void Targets(int w, int h)
        {
            if (headless)
            {
                images = new ulong[] { Image(w, h, colorFmt, 0x10 | 0x1, 1, out hlMem) };
            }
            else
            {
                IntPtr caps = m.A(52);
                Ck(G<DSurfCaps>("vkGetPhysicalDeviceSurfaceCapabilitiesKHR")(pd, surface, caps), "vkGetPhysicalDeviceSurfaceCapabilitiesKHR");
                int minImg = Marshal.ReadInt32(caps, 0), maxImg = Marshal.ReadInt32(caps, 4);
                uint cw = (uint)Marshal.ReadInt32(caps, 8), ch = (uint)Marshal.ReadInt32(caps, 12);
                if (cw != 0xFFFFFFFF) { w = (int)cw; h = (int)ch; }
                int cnt = Math.Max(2, minImg + 1); if (maxImg > 0) cnt = Math.Min(cnt, maxImg);
                int ca = Marshal.ReadInt32(caps, 44); int comp = (ca & 1) != 0 ? 1 : ((ca & 8) != 0 ? 8 : ((ca & 2) != 0 ? 2 : 4));
                uint pmN = 0; DSurfList pml = G<DSurfList>("vkGetPhysicalDeviceSurfacePresentModesKHR");
                pml(pd, surface, ref pmN, IntPtr.Zero); IntPtr pms = m.A((int)Math.Max(1, pmN) * 4); pml(pd, surface, ref pmN, pms);
                int mode = 2; for (int i = 0; i < pmN; i++) { int v = Marshal.ReadInt32(pms, i * 4); if (v == 0) { mode = 0; break; } if (v == 1) mode = 1; }
                IntPtr ci = m.A(104);
                NMem.I(ci, 0, 1000001000); NMem.L(ci, 24, (long)surface); NMem.I(ci, 32, cnt); NMem.I(ci, 36, colorFmt); NMem.I(ci, 40, 0);
                NMem.I(ci, 44, w); NMem.I(ci, 48, h); NMem.I(ci, 52, 1); NMem.I(ci, 56, 0x10); NMem.I(ci, 60, 0);
                NMem.I(ci, 80, Marshal.ReadInt32(caps, 40)); NMem.I(ci, 84, comp); NMem.I(ci, 88, mode); NMem.I(ci, 92, 1); NMem.L(ci, 96, (long)swapchain);
                ulong nsc; Ck(G<DCreate>("vkCreateSwapchainKHR")(dev, ci, IntPtr.Zero, out nsc), "vkCreateSwapchainKHR");
                if (swapchain != 0) G<DDestroy>("vkDestroySwapchainKHR")(dev, swapchain, IntPtr.Zero);
                swapchain = nsc;
                uint n = 0; DSwapImages gi = G<DSwapImages>("vkGetSwapchainImagesKHR");
                gi(dev, swapchain, ref n, IntPtr.Zero); IntPtr ims = m.A((int)n * 8); gi(dev, swapchain, ref n, ims);
                images = new ulong[n]; for (int i = 0; i < n; i++) images[i] = (ulong)Marshal.ReadInt64(ims, i * 8);
                if (semDone.Length != n)
                {
                    DDestroy ds = G<DDestroy>("vkDestroySemaphore"); foreach (ulong s in semDone) if (s != 0) ds(dev, s, IntPtr.Zero);
                    semDone = new ulong[n];
                    IntPtr sci = m.A(24); NMem.I(sci, 0, 9);
                    for (int i = 0; i < n; i++) Ck(G<DCreate>("vkCreateSemaphore")(dev, sci, IntPtr.Zero, out semDone[i]), "vkCreateSemaphore");
                }
            }
            depthImg = Image(w, h, 126, 0x20, 1, out depthMem);
            depthView = View(depthImg, 126, 2);
            views = new ulong[images.Length]; fbs = new ulong[images.Length];
            for (int i = 0; i < images.Length; i++)
            {
                views[i] = View(images[i], colorFmt, 1);
                IntPtr at = m.Ptrs(new IntPtr((long)views[i]), new IntPtr((long)depthView));
                IntPtr fi = m.A(64); NMem.I(fi, 0, 37); NMem.L(fi, 24, (long)renderPass); NMem.I(fi, 32, 2); NMem.P(fi, 40, at);
                NMem.I(fi, 48, w); NMem.I(fi, 52, h); NMem.I(fi, 56, 1);
                Ck(G<DCreate>("vkCreateFramebuffer")(dev, fi, IntPtr.Zero, out fbs[i]), "vkCreateFramebuffer");
            }
            curW = w; curH = h;
        }

        static ulong Shader(string b64)
        {
            byte[] code = Convert.FromBase64String(b64);
            IntPtr ci = m.A(40); NMem.I(ci, 0, 16); NMem.L(ci, 24, code.Length); NMem.P(ci, 32, m.Bytes(code));
            ulong s; Ck(G<DCreate>("vkCreateShaderModule")(dev, ci, IntPtr.Zero, out s), "vkCreateShaderModule"); return s;
        }

        static ulong Pipeline(ulong vs, ulong fs, bool fur)
        {
            IntPtr main = m.S("main");
            IntPtr st = m.A(96);
            NMem.I(st, 0, 18); NMem.I(st, 20, 1); NMem.L(st, 24, (long)vs); NMem.P(st, 32, main);
            NMem.I(st, 48, 18); NMem.I(st, 68, 0x10); NMem.L(st, 72, (long)fs); NMem.P(st, 80, main);
            IntPtr vi = m.A(48); NMem.I(vi, 0, 19);
            if (fur)
            {
                IntPtr bd = m.A(12); NMem.I(bd, 0, 0); NMem.I(bd, 4, 16); NMem.I(bd, 8, 0);
                IntPtr ad = m.A(32); NMem.I(ad, 0, 0); NMem.I(ad, 8, 106); NMem.I(ad, 12, 0); NMem.I(ad, 16, 1); NMem.I(ad, 24, 37); NMem.I(ad, 28, 12);
                NMem.I(vi, 20, 1); NMem.P(vi, 24, bd); NMem.I(vi, 32, 2); NMem.P(vi, 40, ad);
            }
            IntPtr ia = m.A(32); NMem.I(ia, 0, 20); NMem.I(ia, 20, fur ? 1 : 3);
            IntPtr vp = m.A(48); NMem.I(vp, 0, 22); NMem.I(vp, 20, 1); NMem.I(vp, 32, 1);
            IntPtr rs = m.A(64); NMem.I(rs, 0, 23); NMem.I(rs, 28, 0); NMem.I(rs, 32, 0); NMem.I(rs, 36, 0); NMem.F(rs, 56, 1f);
            IntPtr ms = m.A(48); NMem.I(ms, 0, 24); NMem.I(ms, 20, 1);
            IntPtr ds = m.A(104); NMem.I(ds, 0, 25); NMem.I(ds, 20, 1); NMem.I(ds, 24, fur ? 0 : 1); NMem.I(ds, 28, fur ? 1 : 7); NMem.F(ds, 100, 1f);
            IntPtr ba = m.A(32);
            NMem.I(ba, 0, fur ? 1 : 0); NMem.I(ba, 4, 6); NMem.I(ba, 8, 7); NMem.I(ba, 12, 0); NMem.I(ba, 16, 1); NMem.I(ba, 20, 0); NMem.I(ba, 24, 0); NMem.I(ba, 28, 0xF);
            IntPtr cb = m.A(56); NMem.I(cb, 0, 26); NMem.I(cb, 28, 1); NMem.P(cb, 32, ba);
            IntPtr dyn = m.A(8); NMem.I(dyn, 0, 0); NMem.I(dyn, 4, 1);
            IntPtr dy = m.A(32); NMem.I(dy, 0, 27); NMem.I(dy, 20, 2); NMem.P(dy, 24, dyn);
            IntPtr gp = m.A(144);
            NMem.I(gp, 0, 28); NMem.I(gp, 20, 2); NMem.P(gp, 24, st); NMem.P(gp, 32, vi); NMem.P(gp, 40, ia); NMem.P(gp, 56, vp); NMem.P(gp, 64, rs);
            NMem.P(gp, 72, ms); NMem.P(gp, 80, ds); NMem.P(gp, 88, cb); NMem.P(gp, 96, dy); NMem.L(gp, 104, (long)layout); NMem.L(gp, 112, (long)renderPass);
            NMem.I(gp, 136, -1);
            ulong p; Ck(G<DPipelines>("vkCreateGraphicsPipelines")(dev, 0, 1, gp, IntPtr.Zero, out p), "vkCreateGraphicsPipelines");
            return p;
        }

        // hwnd = Zero: teste sem janela (renderiza alguns quadros e grava a imagem em BUNO_VK_OUT)
        public static void Run(IntPtr hwnd)
        {
            if (IntPtr.Size != 8) throw new Exception("o Vulkan precisa do BunoTunner rodando em 64 bits");
            headless = hwnd == IntPtr.Zero;
            IntPtr lib = Unix ? dlopen("libvulkan.so.1", 2) : LoadLibraryA("vulkan-1.dll");
            if (lib == IntPtr.Zero) throw new Exception("vulkan-1.dll não encontrado (driver da placa sem Vulkan)");
            IntPtr gp0 = Unix ? dlsym(lib, "vkGetInstanceProcAddr") : GetProcAddress(lib, "vkGetInstanceProcAddr");
            if (gp0 == IntPtr.Zero) throw new Exception("vkGetInstanceProcAddr ausente");
            gipa = Marshal.GetDelegateForFunctionPointer(gp0, typeof(DGIPA)) as DGIPA;

            // instancia
            IntPtr app = m.A(48); NMem.I(app, 0, 0); NMem.P(app, 16, m.S("BunoTunner")); NMem.I(app, 24, 1); NMem.P(app, 32, m.S("Furball")); NMem.I(app, 40, 1); NMem.I(app, 44, 1 << 22);
            IntPtr ici = m.A(64); NMem.I(ici, 0, 1); NMem.P(ici, 24, app);
            if (!headless) { NMem.I(ici, 48, 2); NMem.P(ici, 56, m.Ptrs(m.S("VK_KHR_surface"), m.S("VK_KHR_win32_surface"))); }
            if (Environment.GetEnvironmentVariable("BUNO_VK_VALIDATE") == "1") { NMem.I(ici, 32, 1); NMem.P(ici, 40, m.Ptrs(m.S("VK_LAYER_KHRONOS_validation"))); }
            DCreateInstance cinst = Marshal.GetDelegateForFunctionPointer(gipa(IntPtr.Zero, "vkCreateInstance"), typeof(DCreateInstance)) as DCreateInstance;
            Ck(cinst(ici, IntPtr.Zero, out inst), "vkCreateInstance");

            if (!headless)
            {
                IntPtr sci = m.A(40); NMem.I(sci, 0, 1000009000); NMem.P(sci, 24, GetModuleHandleA(IntPtr.Zero)); NMem.P(sci, 32, hwnd);
                Ck(G<DCreateSurf>("vkCreateWin32SurfaceKHR")(inst, sci, IntPtr.Zero, out surface), "vkCreateWin32SurfaceKHR");
            }

            // placa: a selecionada no BunoTunner (pelo nome); senao a primeira dedicada
            uint n = 0; DEnumPD epd = G<DEnumPD>("vkEnumeratePhysicalDevices");
            Ck(epd(inst, ref n, IntPtr.Zero), "vkEnumeratePhysicalDevices");
            if (n == 0) throw new Exception("nenhuma placa com Vulkan");
            IntPtr pds = m.A((int)n * 8); epd(inst, ref n, pds);
            IntPtr props = m.A(1024); DPDProps gpp = G<DPDProps>("vkGetPhysicalDeviceProperties");
            DQFProps gqf = G<DQFProps>("vkGetPhysicalDeviceQueueFamilyProperties"); DSurfSupport ssup = headless ? null : G<DSurfSupport>("vkGetPhysicalDeviceSurfaceSupportKHR");
            string pName = ""; int bestScore = -1; uint apiVer = 0;
            for (int i = 0; i < n; i++)
            {
                IntPtr cand = Marshal.ReadIntPtr(pds, i * 8);
                gpp(cand, props);
                string nm = Marshal.PtrToStringAnsi((IntPtr)(props.ToInt64() + 20)) ?? ""; int type = Marshal.ReadInt32(props, 16);
                uint qn = 0; gqf(cand, ref qn, IntPtr.Zero); IntPtr qp = m.A((int)Math.Max(1, qn) * 24); gqf(cand, ref qn, qp);
                int fam = -1;
                for (uint q = 0; q < qn && fam < 0; q++)
                {
                    if ((Marshal.ReadInt32(qp, (int)q * 24) & 1) == 0) continue;
                    uint ok = 1; if (!headless) ssup(cand, q, surface, out ok);
                    if (ok != 0) fam = (int)q;
                }
                if (fam < 0) continue;
                int score = (RChild.Gpu.Length > 0 && Bench.GpuNameMatch(nm, RChild.Gpu) ? 100 : 0) + (type == 2 ? 10 : (type == 1 ? 5 : 1));
                if (score > bestScore) { bestScore = score; pd = cand; qfi = (uint)fam; pName = nm.Trim(); apiVer = (uint)Marshal.ReadInt32(props, 0); }
            }
            if (bestScore < 0) throw new Exception("nenhuma placa Vulkan consegue desenhar nesta janela");
            memProps = m.A(520); G<DPDProps>("vkGetPhysicalDeviceMemoryProperties")(pd, memProps);

            // dispositivo
            IntPtr prio = m.A(4); NMem.F(prio, 0, 1f);
            IntPtr qci = m.A(40); NMem.I(qci, 0, 2); NMem.I(qci, 20, (int)qfi); NMem.I(qci, 24, 1); NMem.P(qci, 32, prio);
            IntPtr dci = m.A(72); NMem.I(dci, 0, 3); NMem.I(dci, 20, 1); NMem.P(dci, 24, qci);
            if (!headless) { NMem.I(dci, 48, 1); NMem.P(dci, 56, m.Ptrs(m.S("VK_KHR_swapchain"))); }
            Ck(G<DCreateDevice>("vkCreateDevice")(pd, dci, IntPtr.Zero, out dev), "vkCreateDevice");
            G<DGetQueue>("vkGetDeviceQueue")(dev, qfi, 0, out queue);

            // formato da tela
            if (headless) colorFmt = 37;
            else
            {
                uint fn = 0; DSurfList sfl = G<DSurfList>("vkGetPhysicalDeviceSurfaceFormatsKHR");
                sfl(pd, surface, ref fn, IntPtr.Zero); IntPtr fl = m.A((int)Math.Max(1, fn) * 8); sfl(pd, surface, ref fn, fl);
                colorFmt = fn > 0 ? Marshal.ReadInt32(fl, 0) : 44;
                for (int i = 0; i < fn; i++) { int f = Marshal.ReadInt32(fl, i * 8), cs0 = Marshal.ReadInt32(fl, i * 8 + 4); if ((f == 44 || f == 37) && cs0 == 0) { colorFmt = f; break; } }
                if (colorFmt == 0) colorFmt = 44;
            }

            // passo de render: cor + profundidade
            IntPtr att = m.A(72);
            NMem.I(att, 4, colorFmt); NMem.I(att, 8, 1); NMem.I(att, 12, 1); NMem.I(att, 16, 0); NMem.I(att, 20, 2); NMem.I(att, 24, 1); NMem.I(att, 28, 0); NMem.I(att, 32, headless ? 6 : 1000001002);
            NMem.I(att, 40, 126); NMem.I(att, 44, 1); NMem.I(att, 48, 1); NMem.I(att, 52, 1); NMem.I(att, 56, 2); NMem.I(att, 60, 1); NMem.I(att, 64, 0); NMem.I(att, 68, 3);
            IntPtr cref = m.A(8); NMem.I(cref, 0, 0); NMem.I(cref, 4, 2);
            IntPtr dref = m.A(8); NMem.I(dref, 0, 1); NMem.I(dref, 4, 3);
            IntPtr sub = m.A(72); NMem.I(sub, 4, 0); NMem.I(sub, 24, 1); NMem.P(sub, 32, cref); NMem.P(sub, 48, dref);
            IntPtr dep = m.A(28); NMem.U(dep, 0, 0xFFFFFFFF); NMem.I(dep, 4, 0); NMem.I(dep, 8, 0x400 | 0x100); NMem.I(dep, 12, 0x400 | 0x100); NMem.I(dep, 16, 0); NMem.I(dep, 20, 0x100 | 0x400);
            IntPtr rpi = m.A(64); NMem.I(rpi, 0, 38); NMem.I(rpi, 20, 2); NMem.P(rpi, 24, att); NMem.I(rpi, 32, 1); NMem.P(rpi, 40, sub); NMem.I(rpi, 48, 1); NMem.P(rpi, 56, dep);
            Ck(G<DCreate>("vkCreateRenderPass")(dev, rpi, IntPtr.Zero, out renderPass), "vkCreateRenderPass");

            // 80 bytes de constantes (mvp + t + tamanho + iteracoes) nos dois estagios
            IntPtr pcr = m.A(12); NMem.I(pcr, 0, 0x11); NMem.I(pcr, 4, 0); NMem.I(pcr, 8, 80);
            IntPtr pli = m.A(48); NMem.I(pli, 0, 30); NMem.I(pli, 32, 1); NMem.P(pli, 40, pcr);
            Ck(G<DCreate>("vkCreatePipelineLayout")(dev, pli, IntPtr.Zero, out layout), "vkCreatePipelineLayout");
            ulong sbv = Shader(SpvB64[0]), sbf = Shader(SpvB64[1]), sfv = Shader(SpvB64[2]), sff = Shader(SpvB64[3]);
            pipeBg = Pipeline(sbv, sbf, false); pipeFur = Pipeline(sfv, sff, true);

            IntPtr cpi = m.A(24); NMem.I(cpi, 0, 39); NMem.I(cpi, 16, 2); NMem.I(cpi, 20, (int)qfi);
            Ck(G<DCreate>("vkCreateCommandPool")(dev, cpi, IntPtr.Zero, out cmdPool), "vkCreateCommandPool");
            IntPtr cai = m.A(32); NMem.I(cai, 0, 40); NMem.L(cai, 16, (long)cmdPool); NMem.I(cai, 24, 0); NMem.I(cai, 28, 1);
            Ck(G<DAllocCmd>("vkAllocateCommandBuffers")(dev, cai, out cmd), "vkAllocateCommandBuffers");
            IntPtr sci2 = m.A(24); NMem.I(sci2, 0, 9); Ck(G<DCreate>("vkCreateSemaphore")(dev, sci2, IntPtr.Zero, out semAcq), "vkCreateSemaphore");
            IntPtr fci = m.A(24); NMem.I(fci, 0, 8); NMem.I(fci, 16, 1); Ck(G<DCreate>("vkCreateFence")(dev, fci, IntPtr.Zero, out fenceF), "vkCreateFence");

            int w, h;
            if (headless) { w = 640; h = 400; } else { RChild.Size(hwnd, out w, out h); w = Math.Max(8, w); h = Math.Max(8, h); }
            Targets(w, h);

            // ---- filamentos na memoria de video (DEVICE_LOCAL), copiados de um buffer de envio ----
            bool xt = RChild.Xt;
            int N = xt ? FurScene.XSTR : Math.Max(10000, Math.Min(1000000, RChild.Fur));
            long chunk = (long)N * 2 * 16;
            long target = chunk;
            if (xt)
            {
                long heap = 0; int hn = Marshal.ReadInt32(memProps, 260);
                for (int i = 0; i < hn; i++) if ((Marshal.ReadInt32(memProps, 264 + i * 16 + 8) & 1) != 0) heap = Math.Max(heap, Marshal.ReadInt64(memProps, 264 + i * 16));
                target = Math.Max(512L << 20, Math.Min(14L << 30, Math.Min(heap * 3 / 4, heap - (1536L << 20))));
                string lim = Environment.GetEnvironmentVariable("BUNO_VK_MAXMB"); long lm; if (lim != null && long.TryParse(lim, out lm)) target = lm << 20;
                RChild.Extra = "EXTREMO: alocando a VRAM...";
            }
            ulong stg = Buffer(chunk, 0x1), stgMem;
            if (stg == 0) throw new Exception("não consegui criar o buffer de envio");
            Alloc(stg, false, 2 | 4, out stgMem);
            if (stgMem == 0) throw new Exception("sem memória para o buffer de envio (" + (chunk >> 20) + " MB)");
            IntPtr map; Ck(G<DMapMem>("vkMapMemory")(dev, stgMem, 0, (ulong)chunk, 0, out map), "vkMapMemory");
            FurScene.V[] tmpl = FurScene.Build(N, xt);
            GCHandle gh = GCHandle.Alloc(tmpl, GCHandleType.Pinned);
            try { Copy(map, gh.AddrOfPinnedObject(), chunk); } finally { gh.Free(); }
            G<DUnmapMem>("vkUnmapMemory")(dev, stgMem);
            tmpl = null;
            List<ulong> vbs = new List<ulong>(), vmems = new List<ulong>();
            IntPtr region = m.A(24); NMem.L(region, 16, chunk);
            DCmdCopy ccopy = G<DCmdCopy>("vkCmdCopyBuffer");
            while (vbs.Count < (xt ? 256 : 1) && (long)(vbs.Count + 1) * chunk <= Math.Max(chunk, target) && !RChild.Quit)
            {
                ulong b = Buffer(chunk, 0x2 | 0x80); if (b == 0) break;
                ulong bm; Alloc(b, false, 1, out bm);
                if (bm == 0) { G<DDestroy>("vkDestroyBuffer")(dev, b, IntPtr.Zero); break; }
                ulong bb2 = b;
                OneShot(delegate(IntPtr c) { ccopy(c, stg, bb2, 1, region); });
                vbs.Add(b); vmems.Add(bm);
                if (xt) RChild.Extra = "EXTREMO: alocando a VRAM... " + ((vbs.Count * chunk) >> 20) + " MB";
            }
            G<DDestroy>("vkDestroyBuffer")(dev, stg, IntPtr.Zero); G<DDestroy>("vkFreeMemory")(dev, stgMem, IntPtr.Zero);
            if (vbs.Count == 0) throw new Exception("não consegui alocar memória de vídeo para os filamentos");
            CultureInfo br = CultureInfo.GetCultureInfo("pt-BR");
            float SHIT = xt ? 3500f : 1200f;
            string ver = "Vulkan " + (apiVer >> 22) + "." + ((apiVer >> 12) & 0x3FF) + "." + (apiVer & 0xFFF);
            string load = xt ? "EXTREMO: " + ((vbs.Count * chunk) >> 20) + " MB de VRAM, " + ((long)vbs.Count * N).ToString("N0", br) + " filamentos + shader " + (int)SHIT + " it"
                             : N.ToString("N0", br) + " filamentos + shader " + (int)SHIT + " it";
            RChild.Out("INFO " + pName.Replace("|", "/") + "|" + ver + "|" + load);
            RChild.Extra = pName + "  |  bola de filamentos " + ver + " (" + load + ")";
            RChild.Out("STATE 1");

            // ---- laco de render ----
            DFences wfen = G<DFences>("vkWaitForFences"); DResetFences rfen = G<DResetFences>("vkResetFences");
            DAcquire acq = headless ? null : G<DAcquire>("vkAcquireNextImageKHR"); DPresent pres = headless ? null : G<DPresent>("vkQueuePresentKHR");
            DResetCmd rcmd = G<DResetCmd>("vkResetCommandBuffer"); DBegin bcmd = G<DBegin>("vkBeginCommandBuffer"); DCmd0 ecmd = G<DCmd0>("vkEndCommandBuffer");
            DBeginRP brp = G<DBeginRP>("vkCmdBeginRenderPass"); DEndRP erp = G<DEndRP>("vkCmdEndRenderPass"); DBindPipe bpipe = G<DBindPipe>("vkCmdBindPipeline");
            DSetVS setVp = G<DSetVS>("vkCmdSetViewport"), setSc = G<DSetVS>("vkCmdSetScissor"); DPush push = G<DPush>("vkCmdPushConstants");
            DDraw draw = G<DDraw>("vkCmdDraw"); DBindVB bvb = G<DBindVB>("vkCmdBindVertexBuffers"); DSubmit submit = G<DSubmit>("vkQueueSubmit");
            DWaitIdle devIdle = G<DWaitIdle>("vkDeviceWaitIdle");
            float[] cs = new float[20];
            IntPtr cbi = m.A(32); NMem.I(cbi, 0, 42); NMem.I(cbi, 16, 1);
            IntPtr clr = m.A(32); NMem.F(clr, 0, 0.02f); NMem.F(clr, 4, 0.02f); NMem.F(clr, 8, 0.03f); NMem.F(clr, 12, 1f); NMem.F(clr, 16, 1f);
            IntPtr rbi = m.A(64); NMem.I(rbi, 0, 43); NMem.L(rbi, 16, (long)renderPass); NMem.I(rbi, 48, 2); NMem.P(rbi, 56, clr);
            IntPtr vpm = m.A(24), scm = m.A(16), waitStage = m.A(4); NMem.I(waitStage, 0, 0x400);
            IntPtr semA = m.A(8), semD = m.A(8), scs = m.A(8), idxp = m.A(4), cmdp = m.Ptrs(cmd);
            IntPtr si = m.A(72); NMem.I(si, 0, 4); NMem.P(si, 32, waitStage); NMem.I(si, 40, 1); NMem.P(si, 48, cmdp);
            IntPtr pi = m.A(64); NMem.I(pi, 0, 1000001001); NMem.I(pi, 16, 1); NMem.P(pi, 24, semD); NMem.I(pi, 32, 1); NMem.P(pi, 40, scs); NMem.P(pi, 48, idxp);
            DateTime t0 = DateTime.UtcNow; int xtDraw = 2, xtRot = 0, hlFrames = 0; bool recreate = false;
            while (!RChild.Quit)
            {
                DateTime fs = DateTime.UtcNow;
                int cw = w, ch = h;
                if (!headless)
                {
                    RChild.Size(hwnd, out cw, out ch);
                    if (cw < 8 || ch < 8) { Th.Thread.Sleep(50); continue; }
                    if (recreate || cw != curW || ch != curH) { devIdle(dev); DestroyTargets(); Targets(cw, ch); recreate = false; }
                }
                w = curW; h = curH;
                ulong fen = fenceF;
                Ck(wfen(dev, 1, ref fen, 1, ulong.MaxValue), "vkWaitForFences");
                uint idx = 0;
                if (!headless)
                {
                    int ar = acq(dev, swapchain, ulong.MaxValue, semAcq, 0, out idx);
                    if (ar == -1000001004) { recreate = true; continue; }
                    if (ar < 0) Ck(ar, "vkAcquireNextImageKHR");
                }
                fen = fenceF; rfen(dev, 1, ref fen);
                float t = (float)(DateTime.UtcNow - t0).TotalSeconds;
                rcmd(cmd, 0);
                Ck(bcmd(cmd, cbi), "vkBeginCommandBuffer");
                NMem.L(rbi, 24, (long)fbs[idx]); NMem.I(rbi, 32, 0); NMem.I(rbi, 36, 0); NMem.I(rbi, 40, w); NMem.I(rbi, 44, h);
                brp(cmd, rbi, 0);
                NMem.F(vpm, 0, 0); NMem.F(vpm, 4, 0); NMem.F(vpm, 8, w); NMem.F(vpm, 12, h); NMem.F(vpm, 16, 0); NMem.F(vpm, 20, 1);
                setVp(cmd, 0, 1, vpm);
                NMem.I(scm, 0, 0); NMem.I(scm, 4, 0); NMem.I(scm, 8, w); NMem.I(scm, 12, h); setSc(cmd, 0, 1, scm);
                bpipe(cmd, 0, pipeBg);
                FurScene.Consts(cs, FurScene.Ident(), t, w, h, SHIT);
                push(cmd, layout, 0x11, 0, 80, cs);
                if (xt)
                {
                    for (int ty = 0; ty < 4; ty++)
                        for (int tx = 0; tx < 4; tx++)
                        {
                            int x0 = w * tx / 4, y0 = h * ty / 4;
                            NMem.I(scm, 0, x0); NMem.I(scm, 4, y0); NMem.I(scm, 8, w * (tx + 1) / 4 - x0); NMem.I(scm, 12, h * (ty + 1) / 4 - y0);
                            setSc(cmd, 0, 1, scm); draw(cmd, 3, 1, 0, 0);
                        }
                    NMem.I(scm, 0, 0); NMem.I(scm, 4, 0); NMem.I(scm, 8, w); NMem.I(scm, 12, h); setSc(cmd, 0, 1, scm);
                }
                else draw(cmd, 3, 1, 0, 0);
                bpipe(cmd, 0, pipeFur);
                float[] bas = FurScene.Mul(FurScene.Proj(w / (float)h, true), FurScene.Model(t));
                int nb = xt ? Math.Min(vbs.Count, xtDraw) : 2;
                for (int d = 0; d < nb; d++)
                {
                    int bi = xt ? (xtRot + d) % vbs.Count : 0;
                    ulong vb = vbs[bi], off = 0; bvb(cmd, 0, 1, ref vb, ref off);
                    float[] mvp = xt ? FurScene.Mul(bas, FurScene.Block(bi)) : FurScene.Mul(bas, FurScene.Rot(d * 0.35f, 0, 1, 0));
                    FurScene.Consts(cs, mvp, t, w, h, SHIT);
                    push(cmd, layout, 0x11, 0, 80, cs);
                    draw(cmd, (uint)(N * 2), 1, 0, 0);
                }
                erp(cmd);
                Ck(ecmd(cmd), "vkEndCommandBuffer");
                if (headless) { NMem.I(si, 16, 0); NMem.I(si, 56, 0); }
                else
                {
                    Marshal.WriteInt64(semA, (long)semAcq); Marshal.WriteInt64(semD, (long)semDone[idx]);
                    NMem.I(si, 16, 1); NMem.P(si, 24, semA); NMem.I(si, 56, 1); NMem.P(si, 64, semD);
                }
                Ck(submit(queue, 1, si, fenceF), "vkQueueSubmit");
                if (!headless)
                {
                    Marshal.WriteInt64(scs, (long)swapchain); NMem.U(idxp, 0, idx);
                    int pr = pres(queue, pi);
                    if (pr == -1000001004 || pr == 1000001003) recreate = true;
                    else if (pr < 0) Ck(pr, "vkQueuePresentKHR");
                }
                Th.Interlocked.Increment(ref RChild.Frames);
                if (xt)
                {
                    fen = fenceF; wfen(dev, 1, ref fen, 1, ulong.MaxValue);
                    xtRot = (xtRot + nb) % vbs.Count;
                    xtDraw = RChild.Adapt(xtDraw, vbs.Count, (DateTime.UtcNow - fs).TotalMilliseconds);
                    RChild.Extra = pName + "  |  " + load + "  |  " + Math.Min(vbs.Count, xtDraw) + " blocos/quadro";
                }
                if (headless && ++hlFrames >= 3) { HeadlessSave(w, h); break; }
            }
            try { devIdle(dev); } catch (Exception) { }
        }

        // teste sem janela: copia a imagem para a memoria do processador e grava um PPM
        static void HeadlessSave(int w, int h)
        {
            ulong fen = fenceF; G<DFences>("vkWaitForFences")(dev, 1, ref fen, 1, ulong.MaxValue);
            long size = (long)w * h * 4;
            ulong buf = Buffer(size, 0x2), mem; Alloc(buf, false, 2 | 4, out mem);
            IntPtr rg = m.A(56); NMem.I(rg, 16, 1); NMem.I(rg, 28, 1); NMem.I(rg, 44, w); NMem.I(rg, 48, h); NMem.I(rg, 52, 1);
            DCmdCopyImg ci = G<DCmdCopyImg>("vkCmdCopyImageToBuffer"); ulong img = images[0];
            OneShot(delegate(IntPtr c) { ci(c, img, 6, buf, 1, rg); });
            IntPtr p; Ck(G<DMapMem>("vkMapMemory")(dev, mem, 0, (ulong)size, 0, out p), "vkMapMemory");
            byte[] px = new byte[size]; Marshal.Copy(p, px, 0, (int)size);
            string path = Environment.GetEnvironmentVariable("BUNO_VK_OUT") ?? "vk.ppm";
            using (FileStream fs = File.Create(path))
            {
                byte[] hd = Encoding.ASCII.GetBytes("P6\n" + w + " " + h + "\n255\n"); fs.Write(hd, 0, hd.Length);
                for (long i = 0; i < (long)w * h; i++) { fs.WriteByte(px[i * 4]); fs.WriteByte(px[i * 4 + 1]); fs.WriteByte(px[i * 4 + 2]); }
            }
        }
    }
}
