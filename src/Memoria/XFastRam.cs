// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  XFast RAM (disco em RAM) e efeitos visuais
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
    //  Janela de render do teste de estresse (visual como FurMark / Cinebench)
    // ------------------------------------------------------------------
    // animacao do teste de RAM: esferas de energia andando pelos canos da placa-mãe e raios entre os pentes
    class RamFx
    {
        public const int AW = 856, AH = 360;
        // cena desenhada por codigo (canos e esferas usam EXATAMENTE os mesmos trajetos, entao nenhuma esfera sai do cano):
        // CPU (controlador de memoria) a esquerda -> 4 canais de vidro -> 4 pentes de RAM em pe
        const float TW = 24f, SLAB_W = 70f, SLAB_TOP = 16f, SLAB_BASE = 170f, PORT_X = 132f, END_Y = 184f;
        static readonly float[] DX = { 330f, 470f, 610f, 750f }, LY = { 214f, 244f, 274f, 304f };

        class Pth { public PointF[] P; public float[] C; public float L; }
        static Pth[] paths;
        static Pth[] Paths
        {
            get
            {
                if (paths != null) return paths;
                Pth[] r = new Pth[4];
                for (int i = 0; i < 4; i++)
                {
                    PointF[] v = { new PointF(PORT_X, LY[i]), new PointF(DX[i], LY[i]), new PointF(DX[i], END_Y) };
                    PointF[] f = Fillet(v, Math.Min(30f, LY[i] - END_Y - 6f));
                    Pth p = new Pth(); p.P = f; p.C = new float[f.Length];
                    for (int k = 1; k < f.Length; k++) { float dx = f[k].X - f[k - 1].X, dy = f[k].Y - f[k - 1].Y; p.C[k] = p.C[k - 1] + (float)Math.Sqrt(dx * dx + dy * dy); }
                    p.L = p.C[f.Length - 1]; r[i] = p;
                }
                paths = r; return r;
            }
        }
        static float Dist(PointF a, PointF b) { float dx = a.X - b.X, dy = a.Y - b.Y; return (float)Math.Sqrt(dx * dx + dy * dy); }
        // arredonda as quinas da poligonal com curvas de Bezier
        static PointF[] Fillet(PointF[] v, float r)
        {
            List<PointF> o = new List<PointF>(); o.Add(v[0]);
            for (int i = 1; i < v.Length - 1; i++)
            {
                PointF a = v[i - 1], c = v[i], b = v[i + 1]; float d1 = Dist(a, c), d2 = Dist(c, b), rr = Math.Min(r, Math.Min(d1, d2) - 1f);
                PointF pa = new PointF(c.X + (a.X - c.X) / d1 * rr, c.Y + (a.Y - c.Y) / d1 * rr), pb = new PointF(c.X + (b.X - c.X) / d2 * rr, c.Y + (b.Y - c.Y) / d2 * rr);
                o.Add(pa);
                for (int q = 1; q < 14; q++) { float t = q / 14f, u = 1 - t; o.Add(new PointF(u * u * pa.X + 2 * u * t * c.X + t * t * pb.X, u * u * pa.Y + 2 * u * t * c.Y + t * t * pb.Y)); }
                o.Add(pb);
            }
            o.Add(v[v.Length - 1]); return o.ToArray();
        }
        static PointF PtAt(Pth p, float s, out PointF tan)
        {
            if (s < 0) s = 0; if (s > p.L) s = p.L;
            int i = 1; while (i < p.C.Length - 1 && p.C[i] < s) i++;
            float seg = Math.Max(0.001f, p.C[i] - p.C[i - 1]), u = (s - p.C[i - 1]) / seg;
            tan = new PointF((p.P[i].X - p.P[i - 1].X) / seg, (p.P[i].Y - p.P[i - 1].Y) / seg);
            return new PointF(p.P[i - 1].X + (p.P[i].X - p.P[i - 1].X) * u, p.P[i - 1].Y + (p.P[i].Y - p.P[i - 1].Y) * u);
        }

        static Bitmap art, over; static bool built;
        public static Bitmap Art { get { Build(); return art; } }     // fundo: placa, pentes, CPU e o corpo dos canos
        public static Bitmap Over { get { Build(); return over; } }   // por cima das esferas: brilho do vidro e as luvas dos canos
        static void Build()
        {
            if (built) return; built = true;
            try
            {
                const int S = 2;
                art = new Bitmap(AW * S, AH * S, PixelFormat.Format32bppRgb); over = new Bitmap(AW * S, AH * S, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(art)) { g.SmoothingMode = SmoothingMode.AntiAlias; g.ScaleTransform(S, S); DrawBack(g); }
                using (Graphics g = Graphics.FromImage(over)) { g.SmoothingMode = SmoothingMode.AntiAlias; g.ScaleTransform(S, S); DrawOver(g); }
            }
            catch (Exception) { art = null; over = null; }
        }

        static GraphicsPath RR(float x, float y, float w, float h, float r)
        {
            GraphicsPath p = new GraphicsPath(); float d = r * 2;
            p.AddArc(x, y, d, d, 180, 90); p.AddArc(x + w - d, y, d, d, 270, 90); p.AddArc(x + w - d, y + h - d, d, d, 0, 90); p.AddArc(x, y + h - d, d, d, 90, 90); p.CloseFigure(); return p;
        }

        static void DrawBack(Graphics g)
        {
            RectangleF all = new RectangleF(0, 0, AW, AH);
            using (LinearGradientBrush bg = new LinearGradientBrush(all, Color.FromArgb(34, 22, 12), Color.FromArgb(12, 8, 5), 90f)) g.FillRectangle(bg, all);
            // trilhas de cobre e vias da placa
            Random r = new Random(5);
            using (Pen tp = new Pen(Color.FromArgb(70, 46, 20), 2f))
            {
                tp.LineJoin = LineJoin.Round;
                for (int i = 0; i < 46; i++)
                {
                    float x = (float)r.NextDouble() * AW, y = (float)r.NextDouble() * AH; List<PointF> l = new List<PointF>(); l.Add(new PointF(x, y));
                    for (int k = 0; k < 3; k++) { if (k % 2 == 0) x += ((float)r.NextDouble() - 0.5f) * 220; else y += ((float)r.NextDouble() - 0.5f) * 120; l.Add(new PointF(x, y)); }
                    g.DrawLines(tp, l.ToArray());
                    using (SolidBrush vb = new SolidBrush(Color.FromArgb(120, 80, 36))) g.FillEllipse(vb, l[l.Count - 1].X - 3, l[l.Count - 1].Y - 3, 6, 6);
                }
            }
            // capacitores e indutores (VRM) no canto de cima
            for (int i = 0; i < 6; i++)
            {
                float cx = 172 + i * 26, cy = 40;
                using (LinearGradientBrush cb = new LinearGradientBrush(new RectangleF(cx - 9, cy - 20, 18, 40), Color.FromArgb(150, 150, 160), Color.FromArgb(50, 50, 58), 0f)) g.FillRectangle(cb, cx - 9, cy - 20, 18, 40);
                using (SolidBrush cb2 = new SolidBrush(Color.FromArgb(200, 150, 40))) g.FillEllipse(cb2, cx - 9, cy - 24, 18, 8);
                using (SolidBrush cb3 = new SolidBrush(Color.FromArgb(70, 70, 80))) g.FillEllipse(cb3, cx - 7, cy - 22, 14, 4);
            }
            for (int i = 0; i < 3; i++)
            {
                float cx = 176 + i * 52, cy = 100;
                using (LinearGradientBrush cb = new LinearGradientBrush(new RectangleF(cx, cy, 40, 30), Color.FromArgb(64, 64, 72), Color.FromArgb(24, 24, 30), 90f)) g.FillRectangle(cb, cx, cy, 40, 30);
                using (Pen cp = new Pen(Color.FromArgb(150, 110, 40), 1f)) g.DrawRectangle(cp, cx, cy, 40, 30);
            }
            // soquetes + pentes de RAM
            for (int i = 0; i < 4; i++)
            {
                float x = DX[i];
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(14, 12, 12))) g.FillRectangle(sb, x - SLAB_W / 2 - 6, SLAB_BASE - 2, SLAB_W + 12, 16);
                using (Pen pp = new Pen(Color.FromArgb(200, 150, 50), 1.5f)) for (int k = 0; k < 18; k++) g.DrawLine(pp, x - SLAB_W / 2 + 2 + k * 3.9f, SLAB_BASE + 2, x - SLAB_W / 2 + 2 + k * 3.9f, SLAB_BASE + 10);
                PointF[] side = { new PointF(x + SLAB_W / 2, SLAB_TOP + 4), new PointF(x + SLAB_W / 2 + 10, SLAB_TOP - 4), new PointF(x + SLAB_W / 2 + 10, SLAB_BASE - 8), new PointF(x + SLAB_W / 2, SLAB_BASE) };
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(40, 46, 56))) g.FillPolygon(sb, side);
                RectangleF face = new RectangleF(x - SLAB_W / 2, SLAB_TOP, SLAB_W, SLAB_BASE - SLAB_TOP);
                using (LinearGradientBrush fb = new LinearGradientBrush(face, Color.FromArgb(150, 162, 178), Color.FromArgb(62, 70, 84), 0f)) g.FillRectangle(fb, face);
                using (Pen ep = new Pen(Color.FromArgb(210, 220, 235), 1.5f)) g.DrawRectangle(ep, face.X, face.Y, face.Width, face.Height);
                using (LinearGradientBrush rg = new LinearGradientBrush(new RectangleF(x - SLAB_W / 2, SLAB_TOP, SLAB_W, 9), Color.FromArgb(255, 210, 90), Color.FromArgb(190, 110, 20), 0f)) g.FillRectangle(rg, x - SLAB_W / 2 + 2, SLAB_TOP + 2, SLAB_W - 4, 7);
                for (int c = 0; c < 2; c++)
                    for (int rw = 0; rw < 4; rw++)
                    {
                        float cx = x - 31 + c * 32, cy = SLAB_TOP + 22 + rw * 30;
                        using (SolidBrush cb = new SolidBrush(Color.FromArgb(24, 28, 36))) g.FillRectangle(cb, cx, cy, 28, 24);
                        using (Pen cp = new Pen(Color.FromArgb(110, 120, 135), 1f)) g.DrawRectangle(cp, cx, cy, 28, 24);
                        using (SolidBrush cd = new SolidBrush(Color.FromArgb(70, 80, 95))) g.FillEllipse(cd, cx + 3, cy + 3, 4, 4);
                    }
            }
            // CPU / controlador de memoria
            RectangleF cpu = new RectangleF(12, 60, PORT_X - 12, 270);
            using (GraphicsPath gp = RR(cpu.X - 4, cpu.Y - 4, cpu.Width + 8, cpu.Height + 8, 10))
            {
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(20, 16, 12))) g.FillPath(sb, gp);
                using (Pen p = new Pen(Color.FromArgb(120, 84, 36), 2f)) g.DrawPath(p, gp);
            }
            using (GraphicsPath gp = RR(cpu.X, cpu.Y, cpu.Width, cpu.Height, 8))
            {
                using (LinearGradientBrush cb = new LinearGradientBrush(cpu, Color.FromArgb(206, 208, 214), Color.FromArgb(104, 108, 118), 45f)) g.FillPath(cb, gp);
                using (Pen p = new Pen(Color.FromArgb(240, 242, 248), 1.5f)) g.DrawPath(p, gp);
            }
            using (Pen lp = new Pen(Color.FromArgb(90, 40, 40, 50), 1f)) for (int i = 1; i < 6; i++) g.DrawLine(lp, cpu.X + 8, cpu.Y + i * 44, cpu.Right - 8, cpu.Y + i * 44);
            using (Font f = new Font("Tahoma", 15f, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                using (StringFormat sf = new StringFormat())   // v1.58: liberado apos o uso
                {
                    sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                    using (SolidBrush tb = new SolidBrush(Color.FromArgb(70, 50, 24))) { g.DrawString("CPU", f, tb, new RectangleF(cpu.X, cpu.Y + 70, cpu.Width, 30), sf); g.DrawString("IMC", f, tb, new RectangleF(cpu.X, cpu.Y + 100, cpu.Width, 30), sf); }
                }
            }
            // canos: sombra, aro escuro e corpo de vidro
            Pth[] ps = Paths;
            foreach (Pth p in ps)
            {
                PointF[] sh = new PointF[p.P.Length]; for (int i = 0; i < sh.Length; i++) sh[i] = new PointF(p.P[i].X + 5, p.P[i].Y + 8);
                using (Pen pn = new Pen(Color.FromArgb(120, 0, 0, 0), TW + 6)) { pn.LineJoin = LineJoin.Round; pn.StartCap = LineCap.Flat; pn.EndCap = LineCap.Flat; g.DrawLines(pn, sh); }
            }
            foreach (Pth p in ps)
            {
                using (Pen pn = new Pen(Color.FromArgb(54, 40, 26), TW + 4)) { pn.LineJoin = LineJoin.Round; g.DrawLines(pn, p.P); }
                using (Pen pn = new Pen(Color.FromArgb(34, 50, 58), TW)) { pn.LineJoin = LineJoin.Round; g.DrawLines(pn, p.P); }
                using (Pen pn = new Pen(Color.FromArgb(52, 74, 84), TW * 0.62f)) { pn.LineJoin = LineJoin.Round; g.DrawLines(pn, p.P); }
            }
        }

        static void Ring(Graphics g, Pth p, float s)
        {
            PointF tg; PointF c = PtAt(p, s, out tg);
            float nx = -tg.Y, ny = tg.X, h = TW / 2 + 4;
            using (Pen dk = new Pen(Color.FromArgb(70, 40, 6), 10f)) g.DrawLine(dk, c.X - nx * h, c.Y - ny * h, c.X + nx * h, c.Y + ny * h);
            using (Pen am = new Pen(Color.FromArgb(226, 156, 40), 7f)) g.DrawLine(am, c.X - nx * h, c.Y - ny * h, c.X + nx * h, c.Y + ny * h);
            using (Pen hl = new Pen(Color.FromArgb(255, 226, 140), 2f)) g.DrawLine(hl, c.X - nx * (h - 1) - tg.X * 1.5f, c.Y - ny * (h - 1) - tg.Y * 1.5f, c.X + nx * (h - 1) - tg.X * 1.5f, c.Y + ny * (h - 1) - tg.Y * 1.5f);
        }

        static void DrawOver(Graphics g)
        {
            foreach (Pth p in Paths)
            {
                PointF[] hl = new PointF[p.P.Length]; for (int i = 0; i < hl.Length; i++) hl[i] = new PointF(p.P[i].X - TW * 0.24f, p.P[i].Y - TW * 0.24f);
                using (Pen pn = new Pen(Color.FromArgb(120, 255, 255, 255), 3f)) { pn.LineJoin = LineJoin.Round; g.DrawLines(pn, hl); }
                for (int i = 0; i < hl.Length; i++) hl[i] = new PointF(p.P[i].X + TW * 0.28f, p.P[i].Y + TW * 0.28f);
                using (Pen pn = new Pen(Color.FromArgb(46, 190, 225, 255), 2f)) { pn.LineJoin = LineJoin.Round; g.DrawLines(pn, hl); }
                Ring(g, p, 6f); Ring(g, p, p.L - 6f); Ring(g, p, p.L * 0.42f);
            }
        }

        // ---------- animacao ----------
        int[] cnt; double ph, lastT = -1, now;
        float[] chipPh = new float[4 * 8];

        public RamFx()
        {
            Pth[] ps = Paths; cnt = new int[ps.Length];
            for (int i = 0; i < ps.Length; i++) cnt[i] = Math.Max(2, (int)(ps[i].L / 56));
            Random r = new Random(9); for (int i = 0; i < chipPh.Length; i++) chipPh[i] = (float)(r.NextDouble() * 6.28);
        }

        public void Step(double t, double rate)
        {
            double dt = lastT < 0 ? 0 : Math.Max(0, Math.Min(0.2, t - lastT)); lastT = t; now = t;
            ph += dt * (40 + Math.Min(Math.Max(rate, 0), 30) * 3.5);
        }

        public void Draw(Graphics g, RectangleF d, bool err)
        {
            float sc = d.Width / AW;
            SmoothingMode old = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
            Pth[] ps = Paths;
            // pulso de energia dentro de cada cano
            using (Pen pu = new Pen(Color.White, 4f * sc))
            {
                pu.StartCap = LineCap.Round; pu.EndCap = LineCap.Round;
                for (int i = 0; i < ps.Length; i++)
                {
                    float dir = (i % 2 == 0) ? 1f : -1f;
                    float head = (float)((((dir * ph * 1.5 + i * 97) % ps[i].L) + ps[i].L) % ps[i].L);
                    for (int k = 0; k < 8; k++)
                    {
                        float s1 = head - dir * k * 8, s2 = s1 - dir * 8; if (s1 < 0 || s2 < 0 || s1 > ps[i].L || s2 > ps[i].L) continue;
                        PointF tg; PointF a = PtAt(ps[i], s1, out tg), b = PtAt(ps[i], s2, out tg);
                        pu.Color = Color.FromArgb((int)(70 * (1 - k / 8f)), 255, 226, 130); pu.Width = (6f - 3f * k / 8f) * sc;
                        g.DrawLine(pu, d.X + a.X * sc, d.Y + a.Y * sc, d.X + b.X * sc, d.Y + b.Y * sc);
                    }
                }
            }
            // atividade dos chips de cada pente
            for (int i = 0; i < 4; i++)
                for (int c = 0; c < 2; c++)
                    for (int rw = 0; rw < 4; rw++)
                    {
                        int ci = i * 8 + c * 4 + rw;
                        double v = Math.Sin(now * (3.2 + (ci % 5) * 0.7) + chipPh[ci]); if (v < 0.25) continue;
                        int a = (int)(190 * (v - 0.25) / 0.75);
                        Color col = err && ci % 3 == 0 ? Color.FromArgb(a, 255, 70, 40) : Color.FromArgb(a, 255, 200, 70);
                        float cx = DX[i] - 31 + c * 32, cy = SLAB_TOP + 22 + rw * 30;
                        using (SolidBrush cb = new SolidBrush(col)) g.FillRectangle(cb, d.X + (cx + 1) * sc, d.Y + (cy + 1) * sc, 26 * sc, 22 * sc);
                    }
            // esferas: SEMPRE no centro do cano
            int idx = 0;
            for (int i = 0; i < ps.Length; i++)
            {
                float dir = (i % 2 == 0) ? 1f : -1f;
                for (int k = 0; k < cnt[i]; k++, idx++)
                {
                    float s = (float)((((ps[i].L * k / cnt[i] + dir * ph) % ps[i].L) + ps[i].L) % ps[i].L);
                    float fade = Math.Min(1f, Math.Min(s / 20f, (ps[i].L - s) / 20f)); if (fade <= 0.02f) continue;
                    PointF tg; PointF c = PtAt(ps[i], s, out tg);
                    float cx = d.X + c.X * sc, cy = d.Y + c.Y * sc, rr = 9.5f * sc; int al = (int)(255 * fade);
                    bool red = err && idx % 3 == 0;
                    Color glow = red ? Color.FromArgb(255, 70, 40) : Color.FromArgb(255, 190, 50);
                    Color hi = red ? Color.FromArgb(255, 190, 170) : Color.FromArgb(255, 246, 175), edge = red ? Color.FromArgb(150, 20, 10) : Color.FromArgb(170, 92, 10);
                    using (GraphicsPath gp = new GraphicsPath())
                    {
                        gp.AddEllipse(cx - rr * 1.7f, cy - rr * 1.7f, rr * 3.4f, rr * 3.4f);
                        using (PathGradientBrush pg = new PathGradientBrush(gp))
                        {
                            pg.CenterColor = Color.FromArgb((int)(80 * fade), glow); pg.SurroundColors = new Color[] { Color.FromArgb(0, glow) };
                            g.FillPath(pg, gp);
                        }
                    }
                    using (GraphicsPath gp = new GraphicsPath())
                    {
                        gp.AddEllipse(cx - rr, cy - rr, rr * 2, rr * 2);
                        using (PathGradientBrush pg = new PathGradientBrush(gp))
                        {
                            pg.CenterPoint = new PointF(cx - rr * 0.3f, cy - rr * 0.35f); pg.CenterColor = Color.FromArgb(al, hi); pg.SurroundColors = new Color[] { Color.FromArgb(al, edge) };
                            g.FillPath(pg, gp);
                        }
                    }
                    using (SolidBrush sp = new SolidBrush(Color.FromArgb((int)(190 * fade), 255, 255, 235)))
                        g.FillEllipse(sp, cx - rr * 0.55f, cy - rr * 0.6f, rr * 0.5f, rr * 0.4f);
                }
            }
            g.SmoothingMode = old;
        }
    }

    // animacao do teste de SSD: HD com o disco girando e a agulha balancando (tres camadas: base, disco e agulha)
    class SsdFx
    {
        const float W = 446f, CX = 222.5f, CY = 209f, DD = 384, AX = 119, AY = 282, AW = 212, AH = 211, PX = 178, PY = 435;
        public const int PW = 446, PH = 608;
        static Bitmap bBase, bPlat, bArm; static bool tried;
        // imagens em src/Recursos/SsdFx/*.png (embutidas no .exe)
        static Bitmap Load(string name) { Bitmap b = Res.Image("SsdFx." + name + ".png"); if (b == null) throw new FileNotFoundException(name); return b; }
        public static void Draw(Graphics g, Rectangle dst, double ang, double armAng)
        {
            if (!tried)
            {
                tried = true;
                try { bBase = Load("base"); bPlat = Load("plat"); bArm = Load("arm"); } catch (Exception) { bBase = null; }
            }
            if (bBase == null || bPlat == null || bArm == null) return;
            float s = dst.Width / W;
            InterpolationMode oi = g.InterpolationMode; PixelOffsetMode op = g.PixelOffsetMode;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(bBase, dst);
            GraphicsState st = g.Save();
            g.TranslateTransform(dst.X + CX * s, dst.Y + CY * s); g.RotateTransform((float)ang);
            g.DrawImage(bPlat, -DD / 2f * s, -DD / 2f * s, DD * s, DD * s);
            g.Restore(st);
            st = g.Save();
            g.TranslateTransform(dst.X + PX * s, dst.Y + PY * s); g.RotateTransform((float)armAng);
            g.DrawImage(bArm, (AX - PX) * s, (AY - PY) * s, AW * s, AH * s);
            g.Restore(st);
            g.InterpolationMode = oi; g.PixelOffsetMode = op;
        }
    }

    static class XfPayload
    {
        // ImDisk Virtual Disk Driver 64 bits (Olof Lagerkvist / LTR Data, licenca permissiva, binarios assinados): imdisk.sys, awealloc.sys, imdisk.exe, imdisk.cpl
        public static byte[] Bytes() { return Res.Bytes("XFastRam.payload.bin"); }   // src/Recursos/XFastRam/payload.bin (embutido no .exe)
    }

    // ------------------------------------------------------------------
    //  XFast RAM (RAM Disk): disco na memoria RAM, igual ao ASRock XFast RAM (driver AsrRamDisk: miniport SCSI/Storport que reserva
    //  paginas fisicas com MmAllocatePagesForMdl). Aqui o disco e criado pelo driver ImDisk (assinado) embutido no programa (64 bits), instalado sob demanda;
    //  o conteudo e a reserva somem ao reiniciar. Nao depende da geracao da DDR nem do fabricante da CPU (AMD/Intel): e tudo do Windows.
    //  Redirecionamentos (cache de navegadores, pasta TEMP) sao desfeitos ao remover o disco; se o PC reiniciar sem remover, um RunOnce e a
    //  limpeza na abertura do BunoTunner desfazem tudo.
    // ------------------------------------------------------------------
    static class XFastRam
    {
        [StructLayout(LayoutKind.Sequential)] struct XfMemSt { public uint Len, Load; public ulong TotPhys, AvPhys, TotPage, AvPage, TotVirt, AvVirt, AvExt; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref XfMemSt m);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, string l, uint flags, uint timeout, out IntPtr res);

        public static void Mem(out long totalMb, out long freeMb)
        {
            XfMemSt m = new XfMemSt(); m.Len = (uint)Marshal.SizeOf(typeof(XfMemSt)); totalMb = 0; freeMb = 0;
            if (GlobalMemoryStatusEx(ref m)) { totalMb = (long)(m.TotPhys / 1048576UL); freeMb = (long)(m.AvPhys / 1048576UL); }
        }
        public static string ImDisk()
        {
            try
            {
                string[] c = { Path.Combine(SysDir(), "imdisk.exe"), Path.Combine(Environment.SystemDirectory, "imdisk.exe"), @"C:\Program Files\ImDisk\imdisk.exe", @"C:\Program Files (x86)\ImDisk\imdisk.exe" };
                foreach (string p in c) if (File.Exists(p)) return p;
                string path = Environment.GetEnvironmentVariable("PATH") ?? "";
                foreach (string d in path.Split(';')) { try { if (d.Length > 0 && File.Exists(Path.Combine(d.Trim('"'), "imdisk.exe"))) return Path.Combine(d.Trim('"'), "imdisk.exe"); } catch (Exception) { } }
            }
            catch (Exception) { }
            return null;
        }
        // pasta System32 real (um processo 32 bits num Windows 64 bits seria redirecionado para SysWOW64)
        static string SysDir()
        {
            string w = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess) return Path.Combine(w, "Sysnative");
            return Path.Combine(w, "System32");
        }
        static bool ServiceExists(string n)
        {
            try { using (RegistryKey b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)) using (RegistryKey k = b.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + n)) return k != null; }
            catch (Exception) { return false; }
        }
        static bool StartSvc(string n)
        {
            int c; Run2("sc.exe", "start " + n, 20000, out c);
            for (int i = 0; i < 10; i++)
            {
                string q = Run2("sc.exe", "query " + n, 10000, out c);
                if (q.IndexOf("RUNNING", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                System.Threading.Thread.Sleep(300);
            }
            return false;
        }
        // arquivos embutidos (ImDisk 64 bits): nome -> bytes
        static Dictionary<string, byte[]> Unpack()
        {
            Dictionary<string, byte[]> r = new Dictionary<string, byte[]>();
            byte[] all = XfPayload.Bytes(); if (all == null) throw new FileNotFoundException("payload.bin"); int o = 0;
            while (o < all.Length)
            {
                int nl = all[o++]; string name = Encoding.ASCII.GetString(all, o, nl); o += nl;
                int raw = BitConverter.ToInt32(all, o), zl = BitConverter.ToInt32(all, o + 4); o += 8;
                byte[] outb = new byte[raw];
                using (System.IO.Compression.DeflateStream ds = new System.IO.Compression.DeflateStream(new MemoryStream(all, o, zl), System.IO.Compression.CompressionMode.Decompress))
                { int got = 0; while (got < raw) { int n = ds.Read(outb, got, raw - got); if (n <= 0) break; got += n; } }
                o += zl; r[name] = outb;
            }
            return r;
        }
        public static bool DriverReady() { return ImDisk() != null && ServiceExists("ImDisk") && ServiceExists("AWEAlloc"); }
        // instala (se faltar) e inicia os drivers ImDisk + AWEAlloc embutidos no programa; nao precisa baixar nada
        public static bool Install(out string msg)
        {
            msg = "";
            try
            {
                if (!Environment.Is64BitOperatingSystem) { msg = "The built-in driver is for 64-bit Windows only."; return false; }
                string sd = SysDir(), drv = Path.Combine(sd, "drivers"); Dictionary<string, byte[]> f = Unpack();
                if (!(ServiceExists("ImDisk") && File.Exists(Path.Combine(sd, "imdisk.exe"))))
                {
                    File.WriteAllBytes(Path.Combine(drv, "imdisk.sys"), f["imdisk.sys"]);
                    File.WriteAllBytes(Path.Combine(sd, "imdisk.cpl"), f["imdisk.cpl"]); File.WriteAllBytes(Path.Combine(sd, "imdisk.exe"), f["imdisk.exe"]);
                    if (!ServiceExists("ImDisk"))
                    {
                        int c; string o = Run2("sc.exe", "create ImDisk type= kernel start= demand error= normal binPath= \"\\SystemRoot\\System32\\drivers\\imdisk.sys\" DisplayName= \"ImDisk Virtual Disk Driver\"", 20000, out c);
                        if (c != 0) { msg = "Failed to register the ImDisk driver (code " + c + ").\n" + o; return false; }
                    }
                }
                if (!ServiceExists("AWEAlloc"))
                {
                    File.WriteAllBytes(Path.Combine(drv, "awealloc.sys"), f["awealloc.sys"]);
                    int c; string o = Run2("sc.exe", "create AWEAlloc type= kernel start= demand error= normal binPath= \"\\SystemRoot\\System32\\drivers\\awealloc.sys\" DisplayName= \"AWE Memory Allocation Driver\"", 20000, out c);
                    if (c != 0) { msg = "Failed to register the AWEAlloc driver (code " + c + ").\n" + o; return false; }
                }
                bool a = StartSvc("AWEAlloc"), b = StartSvc("ImDisk");
                if (!b) { msg = "The ImDisk driver was installed but did not start. If Windows blocked it (Core isolation / Memory integrity), restart the PC and try again."; return false; }
                msg = a ? "ImDisk driver installed and started." : "ImDisk driver installed; AWEAlloc (physical memory) did not start, virtual mode is still available.";
                return true;
            }
            catch (Exception ex) { msg = "Could not install the driver: " + ex.Message; return false; }
        }
        // roda um comando como SYSTEM (tarefa agendada temporaria): a conta SYSTEM tem o privilegio "Bloquear paginas na memoria" que o modo AWE exige
        static string RunSys(string exe, string args, int timeoutMs, out int code)
        {
            code = -1;
            // v1.59: o script que roda como SYSTEM fica na pasta segura (Arquivos de Programas): antes ficava em %ProgramData%,
            // onde um programa sem admin poderia trocar o arquivo antes da tarefa rodar
            string cmd = PastaSegura.Arquivo("xf-sys.cmd"), log = PastaSegura.Arquivo("xf-sys.log"); int c;
            File.WriteAllText(cmd, "@echo off\r\n\"" + exe + "\" " + args + " < nul > \"" + log + "\" 2>&1\r\n>> \"" + log + "\" echo EXITCODE=%errorlevel%\r\n", Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage));
            Run2("schtasks.exe", "/create /tn BunoTunnerXF /tr \"" + cmd + "\" /sc once /st 00:00 /ru SYSTEM /rl HIGHEST /f", 20000, out c);
            if (c != 0) return "Could not create the system task (schtasks code " + c + ").";
            Run2("schtasks.exe", "/run /tn BunoTunnerXF", 20000, out c);
            string txt = ""; DateTime end = DateTime.Now.AddMilliseconds(timeoutMs);
            while (DateTime.Now < end)
            {
                System.Threading.Thread.Sleep(400);
                // v1.66: o log sai na pagina de codigo OEM do console (850 no Brasil), como o .cmd; antes era lido como ANSI (1252) e os acentos saiam trocados
                try { using (FileStream fs = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (StreamReader sr = new StreamReader(fs, Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage))) txt = sr.ReadToEnd(); } catch (Exception) { continue; }
                if (txt.Contains("EXITCODE=")) break;
            }
            Run2("schtasks.exe", "/delete /tn BunoTunnerXF /f", 20000, out c);
            try { File.Delete(cmd); } catch (Exception) { }
            Match m = Regex.Match(txt, @"EXITCODE=(-?\d+)"); if (m.Success) code = int.Parse(m.Groups[1].Value);
            return Regex.Replace(txt, @"EXITCODE=-?\d+\s*", "").Trim();
        }
        // executa um programa sem prender a janela: entrada fechada (nada fica esperando tecla) e tempo limite de verdade
        public static string Run2(string exe, string args, int timeoutMs, out int code) { return Run2(exe, args, timeoutMs, out code, null); }
        public const int Stopped = -7171;   // v1.71: codigo de quem parou de esperar a pedido do usuario (o processo continua sozinho)
        public static string Run2(string exe, string args, int timeoutMs, out int code, Func<bool> stop)
        {
            code = -1; bool soltar = true;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(exe, args);
                psi.UseShellExecute = false; psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true; psi.RedirectStandardError = true; psi.RedirectStandardInput = true;
                StringBuilder sb = new StringBuilder();
                Process p = Process.Start(psi);
                try
                {
                    p.OutputDataReceived += delegate(object o, DataReceivedEventArgs e) { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                    p.ErrorDataReceived += delegate(object o, DataReceivedEventArgs e) { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                    p.BeginOutputReadLine(); p.BeginErrorReadLine();
                    try { p.StandardInput.Close(); } catch (Exception) { }
                    DateTime fim = DateTime.UtcNow.AddMilliseconds(timeoutMs);
                    while (stop != null && !p.WaitForExit(200))
                    {
                        // nao fecha o processo nem a saida dele: matar um instalador no meio deixaria o programa pela metade
                        if (stop()) { code = Stopped; soltar = false; return ""; }
                        if (DateTime.UtcNow >= fim) break;
                    }
                    if (!p.WaitForExit(stop == null ? timeoutMs : 0)) { try { p.Kill(); } catch (Exception) { } lock (sb) return sb.ToString().Trim() + "\n(timed out)"; }
                    p.WaitForExit();
                    code = p.ExitCode; lock (sb) return sb.ToString().Trim();
                }
                finally { if (soltar) p.Dispose(); }
            }
            catch (Exception ex) { return "Error running " + exe + ": " + ex.Message; }
        }
        // RAM Disks ativos: { letra, tamanho em bytes, unidade }
        public static List<string[]> RamDisks()
        {
            List<string[]> r = new List<string[]>(); List<string> seen = new List<string>();
            string im = ImDisk();
            if (im != null)
            {
                int c; string o = Run2(im, "-l -n", 10000, out c);
                foreach (string ln in o.Replace("\r", "").Split('\n'))
                {
                    int n; if (!int.TryParse(ln.Trim(), out n)) continue;
                    string d = Run2(im, "-l -u " + n, 10000, out c); Match m = Regex.Match(d, @"(?<![A-Za-z])([A-Za-z]):"); string letter = m.Success ? m.Groups[1].Value.ToUpperInvariant() : "";
                    long sz = 0; try { if (letter.Length == 1) sz = new DriveInfo(letter).TotalSize; } catch (Exception) { }
                    if (letter.Length > 0) seen.Add(letter);
                    r.Add(new string[] { letter, sz.ToString(), n.ToString() });
                }
            }
            string own = DiskLetter();
            if (own.Length == 1 && DiskReady() && !seen.Contains(own.ToUpperInvariant())) { long sz = 0; try { sz = new DriveInfo(own).TotalSize; } catch (Exception) { } r.Add(new string[] { own.ToUpperInvariant(), sz.ToString(), "" }); }
            return r;
        }
        public static string DiskLetter() { return Settings.Get("xf.disk", ""); }
        public static bool DiskReady() { string l = DiskLetter(); try { return l.Length == 1 && new DriveInfo(l).IsReady; } catch (Exception) { return false; } }
        public static long DiskMb() { try { return new DriveInfo(DiskLetter()).TotalSize / 1048576L; } catch (Exception) { return 0; } }
        public static List<string> FreeLetters()
        {
            List<string> l = new List<string>(); List<string> used = new List<string>();
            foreach (DriveInfo d in DriveInfo.GetDrives()) used.Add(d.Name.Substring(0, 1).ToUpperInvariant());
            for (char c = 'Z'; c >= 'D'; c--) if (!used.Contains(c.ToString())) l.Add(c.ToString());
            return l;
        }

        // ---- pastas que podem ir para o RAM Disk ----
        public class Target { public string Key, Name; public Target(string k, string n) { Key = k; Name = n; } }
        public static readonly Target[] Targets = {
            new Target("chrome", "Google Chrome cache"), new Target("edge", "Microsoft Edge cache"), new Target("firefox", "Mozilla Firefox cache"),
            new Target("ie", "Internet Explorer / Windows cache (INetCache)"), new Target("temp", "User temporary folder (TEMP/TMP)") };
        static string LocalApp { get { return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); } }
        static List<string> Dirs(string key)
        {
            List<string> r = new List<string>();
            try
            {
                if (key == "chrome" || key == "edge")
                {
                    string ud = key == "chrome" ? Path.Combine(LocalApp, @"Google\Chrome\User Data") : Path.Combine(LocalApp, @"Microsoft\Edge\User Data");
                    if (!Directory.Exists(ud)) return r;
                    foreach (string prof in Directory.GetDirectories(ud))
                    {
                        string n = Path.GetFileName(prof);
                        if (n != "Default" && !n.StartsWith("Profile ")) continue;
                        foreach (string sub in new string[] { "Cache", "Code Cache" }) { string p = Path.Combine(prof, sub); if (Directory.Exists(p)) r.Add(p); }
                    }
                }
                else if (key == "firefox")
                {
                    string pr = Path.Combine(LocalApp, @"Mozilla\Firefox\Profiles");
                    if (Directory.Exists(pr)) foreach (string prof in Directory.GetDirectories(pr)) { string p = Path.Combine(prof, "cache2"); if (Directory.Exists(p)) r.Add(p); }
                }
                else if (key == "ie")
                {
                    string p = Path.Combine(LocalApp, @"Microsoft\Windows\INetCache"); if (Directory.Exists(p)) r.Add(p);
                }
            }
            catch (Exception) { }
            return r;
        }
        static bool IsLink(string p) { try { return (File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0; } catch (Exception) { return false; } }

        // ---- estado salvo (para desfazer mesmo depois de um reinicio) ----
        const string Sep = "~|~";
        static List<string[]> Links()
        {
            List<string[]> l = new List<string[]>();
            foreach (string e in Settings.Get("xf.links", "").Split(new string[] { Sep }, StringSplitOptions.RemoveEmptyEntries))
            { string[] p = e.Split('>'); if (p.Length == 2) l.Add(p); }
            return l;
        }
        static void SaveLinks(List<string[]> l)
        {
            List<string> s = new List<string>(); foreach (string[] p in l) s.Add(p[0] + ">" + p[1]);
            Settings.Set("xf.links", string.Join(Sep, s.ToArray()));
        }
        static string RevertScript { get { return Path.Combine(Path.Combine(Instalacao.Dir, "Dados"), "xf-revert.cmd"); } }   // v1.59: pasta segura (v1.60: Program Files\BunoTunner\Dados)
        const string RunOnceKey = @"Software\Microsoft\Windows\CurrentVersion\RunOnce", RunOnceName = "BunoTunnerXFastRevert";
        static void WriteRunOnce(List<string[]> links)
        {
            try
            {
                string sc = RevertScript; Directory.CreateDirectory(Path.GetDirectoryName(sc));
                StringBuilder sb = new StringBuilder("@echo off\r\nchcp 65001 >nul\r\n");
                // v1.71: sair da conta e entrar de novo sem reiniciar: o RAM Disk continua ligado, entao nao desfaz nada e fica para a proxima entrada
                // (o RunOnce so vale uma vez). Antes os atalhos de cache eram desfeitos com o disco ainda ativo
                string dl = DiskLetter();
                if (dl.Length == 1)
                    sb.Append("if not exist \"").Append(dl).Append(":\\XFastRAM\\\" goto revert\r\n")
                      .Append("reg add \"HKCU\\").Append(RunOnceKey).Append("\" /v ").Append(RunOnceName).Append(" /t REG_SZ /d \"cmd.exe /c \\\"\\\"").Append(sc).Append("\\\"\\\"\" /f >nul\r\nexit /b\r\n:revert\r\n");
                foreach (string[] p in links)
                    sb.Append("rmdir \"").Append(p[0]).Append("\"\r\nif not exist \"").Append(p[0]).Append("\" if exist \"").Append(p[1]).Append("\" move \"").Append(p[1]).Append("\" \"").Append(p[0]).Append("\" >nul\r\n");
                sb.Append("del \"%~f0\"\r\n");
                File.WriteAllText(sc, sb.ToString(), new UTF8Encoding(false));
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunOnceKey)) k.SetValue(RunOnceName, "cmd.exe /c \"\"" + sc + "\"\"");
            }
            catch (Exception) { }
        }
        static void ClearRunOnce()
        {
            try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunOnceKey, true)) if (k != null) k.DeleteValue(RunOnceName, false); } catch (Exception) { }
            try { if (File.Exists(RevertScript)) File.Delete(RevertScript); } catch (Exception) { }
        }
        static void Broadcast() { try { IntPtr r; SendMessageTimeout((IntPtr)0xFFFF, 0x1A, IntPtr.Zero, "Environment", 2, 2000, out r); } catch (Exception) { } }

        // desfaz os redirecionamentos (junctions e TEMP); nao mexe no disco
        public static void RevertAll()
        {
            foreach (string[] p in Links())
            {
                try
                {
                    if (Directory.Exists(p[0]) && IsLink(p[0])) Directory.Delete(p[0]);
                    if (!Directory.Exists(p[0]) && Directory.Exists(p[1])) Directory.Move(p[1], p[0]);
                }
                catch (Exception) { }
            }
            Settings.Set("xf.links", "");
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Volatile Environment", true))
                    if (k != null) foreach (string n in new string[] { "TEMP", "TMP" }) { object v = k.GetValue(n); if (v != null && Settings.Get("xf.env", "") != "" && v.ToString().StartsWith(Settings.Get("xf.env", ""), StringComparison.OrdinalIgnoreCase)) k.DeleteValue(n, false); }
            }
            catch (Exception) { }
            if (Settings.Get("xf.env", "") != "") { Settings.Set("xf.env", ""); Broadcast(); }
            ClearRunOnce();
        }
        // chamado ao abrir o BunoTunner: se o PC reiniciou, o disco sumiu e os redirecionamentos precisam voltar ao normal
        public static void Housekeeping()
        {
            if (Settings.Get("xf.links", "") == "" && Settings.Get("xf.env", "") == "" && DiskLetter() == "") return;
            if (!DiskReady()) { RevertAll(); Settings.Set("xf.disk", ""); }
        }

        static long ParseMb(string t, out bool ok)
        {
            ok = false; t = (t ?? "").Trim().ToUpperInvariant().Replace(" ", "").Replace(",", ".");
            double mult = 1; if (t.EndsWith("GB")) { mult = 1024; t = t.Substring(0, t.Length - 2); } else if (t.EndsWith("G")) { mult = 1024; t = t.Substring(0, t.Length - 1); }
            else if (t.EndsWith("MB")) t = t.Substring(0, t.Length - 2); else if (t.EndsWith("M")) t = t.Substring(0, t.Length - 1);
            double v; if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v) || v <= 0) return 0;
            ok = true; return (long)Math.Round(v * mult);
        }
        public static long ParseSizeMb(string t) { bool ok; long v = ParseMb(t, out ok); return ok ? v : 0; }

        // cria o disco e aplica os redirecionamentos escolhidos; devolve o texto do resultado
        public static bool Apply(string letter, long mb, string fs, string label, bool awe, List<string> keys, out string msg)
        {
            msg = "";
            string im = ImDisk();
            if (im == null || !ServiceExists("AWEAlloc") || (awe && !StartSvc("AWEAlloc"))) { if (!Install(out msg)) return false; im = ImDisk(); }
            if (im == null) { msg = "The ImDisk driver is not installed."; return false; }
            StartSvc("ImDisk");
            if (DiskReady()) { msg = "There is already an active RAM Disk (" + DiskLetter() + ":). Remove it before creating another one."; return false; }
            label = (label ?? "").Replace("\"", "").Replace("/", "").Trim(); if (label.Length == 0) label = "RAMDisk";
            string args = "-a -t " + (awe ? "file" : "vm") + " -s " + mb + "M -m " + letter + ":" + (awe ? " -o awe" : "");
            int code; string o = awe ? RunSys(im, args, 120000, out code) : Run2(im, args, 120000, out code);
            if (code != 0) { msg = "ImDisk could not create the disk (code " + code + ").\n" + o; try { Run2(im, "-D -m " + letter + ":", 20000, out code); } catch (Exception) { } return false; }
            Settings.Set("xf.disk", letter);
            System.Threading.Thread.Sleep(800);
            int fc; string fo = Run2("format.com", letter + ": /fs:" + fs.ToLowerInvariant() + " /q /y /v:" + label, 180000, out fc);
            if (fc != 0 || !Directory.Exists(letter + @":\")) { msg = "The disk was created but formatting failed (code " + fc + ").\n" + fo; try { Run2(im, "-D -m " + letter + ":", 30000, out code); } catch (Exception) { } Settings.Set("xf.disk", ""); return false; }
            string root = letter + @":\XFastRAM";
            try { Directory.CreateDirectory(root); } catch (Exception) { }
            List<string[]> links = new List<string[]>(); List<string> bad = new List<string>();
            foreach (string key in keys)
            {
                if (key == "temp")
                {
                    try
                    {
                        string t = Path.Combine(root, "Temp"); Directory.CreateDirectory(t);
                        using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Volatile Environment")) { k.SetValue("TEMP", t); k.SetValue("TMP", t); }
                        Settings.Set("xf.env", t); Broadcast();
                    }
                    catch (Exception ex) { bad.Add("TEMP: " + ex.Message); }
                    continue;
                }
                int n = 0;
                foreach (string dir in Dirs(key))
                {
                    string bak = dir + ".buno-xfast", target = Path.Combine(Path.Combine(root, key), (n++).ToString());
                    try
                    {
                        if (IsLink(dir) || Directory.Exists(bak)) continue;
                        Directory.Move(dir, bak);
                        Directory.CreateDirectory(target);
                        int c2; string o2 = Run2("cmd.exe", "/c mklink /J \"" + dir + "\" \"" + target + "\"", 15000, out c2);
                        if (c2 != 0) { Directory.Move(bak, dir); bad.Add(dir + ": " + o2); continue; }
                        links.Add(new string[] { dir, bak });
                    }
                    catch (Exception ex)
                    {
                        try { if (!Directory.Exists(dir) && Directory.Exists(bak)) Directory.Move(bak, dir); } catch (Exception) { }
                        bad.Add(Path.GetFileName(dir) + ": " + ex.Message + " (close the program that uses this folder)");
                    }
                }
            }
            SaveLinks(links); WriteRunOnce(links);
            msg = "RAM Disk " + letter + ": created with " + FmtMb(mb) + " (" + fs.ToUpperInvariant() + ", " + (awe ? "physical memory" : "virtual memory") + ").";
            if (links.Count > 0) msg += "\n" + links.Count + " cache folder(s) redirected.";
            if (bad.Count > 0) msg += "\nCould not redirect:\n- " + string.Join("\n- ", bad.ToArray());
            return true;
        }
        public static bool Remove(out string msg)
        {
            msg = ""; string l = DiskLetter();
            RevertAll();
            if (l.Length == 0) { msg = "Redirections undone."; return true; }
            string im = ImDisk(); int code = 0; string o = "";
            if (im != null && DiskReady()) o = Run2(im, "-D -m " + l + ":", 30000, out code);
            Settings.Set("xf.disk", "");
            if (code != 0) { msg = "Redirections undone, but ImDisk did not remove the disk " + l + ": (code " + code + ").\n" + o; return false; }
            msg = "RAM Disk " + l + ": removed and memory given back to Windows.";
            return true;
        }
        public static string FmtMb(long mb) { return mb >= 1024 ? (mb / 1024.0).ToString("0.##", CultureInfo.InvariantCulture) + " GB" : mb + " MB"; }
    }

    // resultado do teste de SSD (estilo CrystalDiskMark): leitura e escrita dos 4 testes
    class SsdResultForm : XpForm
    {
        string text;
        SsdResultForm(string drive, int mb, long errs)
        {
            Text = "SSD result"; Size = new Size(520, 340); StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false;
            Panel body = new Panel(); body.Dock = DockStyle.Fill; Controls.Add(body);
            UI.Lbl(body, "Drive " + drive + "   -   test file of " + mb + " MB   -   " + Bench.SsdPasses + " pass(es), best value", 10, 6, Xp.Ui, Xp.Dim);
            UI.Lbl(body, "Test", 14, 34, Xp.UiBold, Xp.GroupText); UI.Lbl(body, "Read (MB/s)", 150, 34, Xp.UiBold, Xp.GroupText); UI.Lbl(body, "Write (MB/s)", 330, 34, Xp.UiBold, Xp.GroupText);
            StringBuilder sb = new StringBuilder("BunoTunner - SSD " + drive + " (" + mb + " MB)\r\nTest\tRead MB/s\tWrite MB/s\r\n");
            for (int t = 0; t < 4; t++)
            {
                int y = 62 + t * 42; bool rnd = t >= 2;
                string r = Bench.SsdMbs[t * 2].ToString("0.00"), w = Bench.SsdMbs[t * 2 + 1].ToString("0.00");
                UI.Lbl(body, Bench.SsdNames[t], 14, y + 4, Xp.UiBold, Xp.Text);
                UI.Lbl(body, r, 150, y, Xp.Big, Xp.Good); UI.Lbl(body, w, 330, y, Xp.Big, Xp.Good);
                sb.Append(Bench.SsdNames[t] + "\t" + r + "\t" + w);
                if (rnd)
                {
                    UI.Lbl(body, Bench.SsdIops[t * 2].ToString("0") + " IOPS", 150, y + 22, Xp.Ui, Xp.Dim); UI.Lbl(body, Bench.SsdIops[t * 2 + 1].ToString("0") + " IOPS", 330, y + 22, Xp.Ui, Xp.Dim);
                    sb.Append("\t(" + Bench.SsdIops[t * 2].ToString("0") + " / " + Bench.SsdIops[t * 2 + 1].ToString("0") + " IOPS)");
                }
                sb.Append("\r\n");
            }
            string note = (errs > 0 ? errs + " verification error(s) while reading!  " : "") + Bench.SsdInfo;
            if (note.Length > 0) { Label ln = UI.Lbl(body, note, 14, 236, Xp.Ui, errs > 0 ? Xp.Bad : Xp.Dim); ln.AutoSize = false; ln.SetBounds(14, 236, 480, 32); sb.Append(note + "\r\n"); }
            text = sb.ToString();
            UI.Btn(body, "Copy", 300, 272, 90, delegate { try { Clipboard.SetText(text); } catch (Exception) { } });
            UI.Btn(body, "Close", 400, 272, 90, delegate { Close(); });
            KeyPreview = true; KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };
        }
        public static void ShowIt(IWin32Window owner, string drive, int mb, long errs)
        {
            using (SsdResultForm f = new SsdResultForm(drive ?? "?", mb, errs)) f.ShowDialog(owner);
        }
    }

    class XFastRamForm : XpForm
    {
        ComboBox cbSize, cbLetter, cbFs, cbTech; XpText txLabel; XpOption[] chk; Label lblMem, lblDrv, lblStatus; XpButton btnApply, btnRemove, btnInst;
        long totMb, freeMb;
        static ComboBox Cmb(Control p, int x, int y, int w, bool edit)
        {
            ComboBox c = new ComboBox(); c.DropDownStyle = edit ? ComboBoxStyle.DropDown : ComboBoxStyle.DropDownList; c.SetBounds(x, y, w, 24); c.Font = Xp.Ui; p.Controls.Add(c); return c;
        }
        public XFastRamForm()
        {
            Text = "XFast RAM - RAM Disk"; Size = new Size(580, 586); StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false;
            Panel body = new Panel(); body.Dock = DockStyle.Fill; Controls.Add(body);
            Label info = UI.Lbl(body, "Reserves part of your RAM as a very fast disk (ASRock XFast RAM style). Works with any DDR generation and with AMD and Intel processors. When Windows restarts the disk and everything on it disappear and the system goes back to normal.", 8, 6, Xp.Ui, Xp.Dim);
            info.AutoSize = false; info.SetBounds(8, 6, 548, 50);
            UI.Lbl(body, "Memory (total / free):", 8, 64); lblMem = UI.Lbl(body, "-", 190, 64, Xp.UiBold, Xp.GroupText);
            UI.Lbl(body, "RAM Disk driver (ImDisk):", 8, 86); lblDrv = UI.Lbl(body, "-", 190, 86, Xp.UiBold, Xp.GroupText);
            UI.Lbl(body, "Disk size:", 8, 118); cbSize = Cmb(body, 190, 114, 120, true);
            UI.Lbl(body, "Drive:", 340, 118); cbLetter = Cmb(body, 400, 114, 70, false);
            UI.Lbl(body, "File system:", 8, 150); cbFs = Cmb(body, 190, 146, 120, false); cbFs.Items.AddRange(new object[] { "NTFS", "exFAT", "FAT32" }); cbFs.SelectedIndex = 0;
            UI.Lbl(body, "Disk name:", 340, 150); txLabel = UI.Txt(body, 430, 146, 126, "RAMDisk");
            UI.Lbl(body, "Allocation type:", 8, 182); cbTech = Cmb(body, 190, 178, 366, false);
            cbTech.Items.Add("Virtual memory (default; Windows may page it)"); cbTech.Items.Add("Physical memory (AWE; stays fixed in RAM)"); cbTech.SelectedIndex = 0;
            UI.Lbl(body, "Send to the RAM Disk (undone on remove or reboot):", 8, 220, Xp.UiBold);
            chk = new XpOption[XFastRam.Targets.Length]; int y = 244;
            for (int i = 0; i < chk.Length; i++) { chk[i] = UI.Opt(body, XFastRam.Targets[i].Name, 20, y, 520, false); y += 24; }
            Label hint = UI.Lbl(body, "Close the browsers before applying. The TEMP folder applies to programs opened afterwards (WinRAR, 7-Zip, installers...); some only pick it up after signing out and in.", 8, y + 4, Xp.Ui, Xp.Dim);
            hint.AutoSize = false; hint.SetBounds(8, y + 4, 548, 36);
            y += 48;
            btnApply = UI.Btn(body, "Create / apply", 8, y, 150, delegate { DoApply(); });
            btnRemove = UI.Btn(body, "Remove (undo everything)", 164, y, 170, delegate { DoRemove(); });
            btnInst = UI.Btn(body, "Install driver", 340, y, 110, delegate { DoInstall(); });
            UI.Btn(body, "Close", 456, y, 100, delegate { Close(); });
            lblStatus = UI.Lbl(body, "", 8, y + 34, Xp.Ui, Xp.Dim); lblStatus.AutoSize = false; lblStatus.SetBounds(8, y + 34, 548, 76);
            KeyPreview = true; KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };
            RefreshState(true);
        }
        void RefreshState(bool first)
        {
            XFastRam.Mem(out totMb, out freeMb);
            lblMem.Text = XFastRam.FmtMb(totMb) + " / " + XFastRam.FmtMb(freeMb);
            bool im = XFastRam.DriverReady(), on = XFastRam.DiskReady();
            lblDrv.Text = im ? "Installed" : "Built into the program (installs on create)"; lblDrv.ForeColor = im ? Xp.Good : Xp.Dim;
            btnInst.Enabled = !im;
            if (first)
            {
                long max = Math.Max(64, freeMb - 512); cbSize.Items.Clear();
                foreach (long m in new long[] { 256, 512, 1024, 2048, 4096, 8192, 16384, 32768, 65536 }) if (m <= max) cbSize.Items.Add(XFastRam.FmtMb(m));
                long def = Math.Max(64, Math.Min(max, totMb / 4)); cbSize.Text = XFastRam.FmtMb(def >= 1024 ? def / 512 * 512 : def);
                cbLetter.Items.Clear(); foreach (string l in XFastRam.FreeLetters()) cbLetter.Items.Add(l + ":");
                int r = cbLetter.Items.IndexOf("R:"); cbLetter.SelectedIndex = r >= 0 ? r : (cbLetter.Items.Count > 0 ? 0 : -1);
                for (int i = 0; i < chk.Length; i++) chk[i].Checked = Settings.Get("xf.opt." + XFastRam.Targets[i].Key, i == 4 ? "0" : "1") == "1";
            }
            btnApply.Enabled = !on; btnRemove.Enabled = on || Settings.Get("xf.links", "") != "";
            if (on) { lblStatus.ForeColor = Xp.Good; lblStatus.Text = "RAM Disk active at " + XFastRam.DiskLetter() + ": (" + XFastRam.FmtMb(XFastRam.DiskMb()) + ")"; }
            else if (!im) { lblStatus.ForeColor = Xp.Dim; lblStatus.Text = "The RAM Disk driver (ImDisk, signed) is built into the program and is installed automatically the first time you create the disk."; }
        }
        void DoApply()
        {
            bool ok; long mb = XFastRam.ParseSizeMb(cbSize.Text); ok = mb > 0;
            if (!ok || cbLetter.SelectedIndex < 0) { MessageBox.Show(this, "Enter a valid size (e.g. 2 GB or 2048) and choose the drive.", "XFast RAM"); return; }
            XFastRam.Mem(out totMb, out freeMb);
            bool awe = cbTech.SelectedIndex == 1; long limit = awe ? freeMb - 512 : totMb * 85 / 100;
            if (mb < 16 || mb > limit) { MessageBox.Show(this, "The size must be between 16 MB and " + XFastRam.FmtMb(Math.Max(16, limit)) + " (free now: " + XFastRam.FmtMb(freeMb) + ").", "XFast RAM"); return; }
            if (mb > totMb / 2 && MessageBox.Show(this, "The disk will take more than half of your memory (" + XFastRam.FmtMb(mb) + " of " + XFastRam.FmtMb(totMb) + "). Windows and the programs may become slow. Continue?", "XFast RAM", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            if (!XFastRam.DriverReady() && MessageBox.Show(this, "The RAM Disk driver (ImDisk, signed) built into the program will be installed. Continue?", "XFast RAM", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            string fs = (string)cbFs.SelectedItem; if (fs == "FAT32" && mb > 32768) fs = "NTFS";
            List<string> keys = new List<string>();
            for (int i = 0; i < chk.Length; i++) { Settings.Set("xf.opt." + XFastRam.Targets[i].Key, chk[i].Checked ? "1" : "0"); if (chk[i].Checked) keys.Add(XFastRam.Targets[i].Key); }
            string letter = ((string)cbLetter.SelectedItem).Substring(0, 1), lab = txLabel.Text;
            Cursor = Cursors.WaitCursor; btnApply.Enabled = false; btnRemove.Enabled = false; btnInst.Enabled = false;
            lblStatus.ForeColor = Xp.Dim; lblStatus.Text = "Creating the RAM Disk... please wait (may take a few seconds).";
            System.Threading.Thread th = new System.Threading.Thread(delegate()
            {
                string m2; bool ok2;
                try { ok2 = XFastRam.Apply(letter, mb, fs, lab, awe, keys, out m2); } catch (Exception ex) { ok2 = false; m2 = "Error: " + ex.Message; }
                try { BeginInvoke(new Action(delegate { Cursor = Cursors.Default; RefreshState(false); lblStatus.ForeColor = ok2 ? Xp.Good : Xp.Bad; lblStatus.Text = m2; })); } catch (Exception) { }
            });
            th.IsBackground = true; th.Start();
        }
        void DoInstall()
        {
            Cursor = Cursors.WaitCursor; string msg; bool done;
            try { done = XFastRam.Install(out msg); } finally { Cursor = Cursors.Default; }
            RefreshState(false); lblStatus.ForeColor = done ? Xp.Good : Xp.Bad; lblStatus.Text = msg;
        }
        void DoRemove()
        {
            Cursor = Cursors.WaitCursor; string msg; bool done;
            try { done = XFastRam.Remove(out msg); } finally { Cursor = Cursors.Default; }
            RefreshState(false); lblStatus.ForeColor = done ? Xp.Good : Xp.Bad; lblStatus.Text = msg;
            cbLetter.Items.Clear(); foreach (string l in XFastRam.FreeLetters()) cbLetter.Items.Add(l + ":"); int r = cbLetter.Items.IndexOf("R:"); cbLetter.SelectedIndex = r >= 0 ? r : (cbLetter.Items.Count > 0 ? 0 : -1);
        }
    }
}
