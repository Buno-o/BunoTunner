using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

namespace BunoTunner
{
    // ------------------------------------------------------------------
    //  Tela do teste de RAM (v1.74): imagem 4 "RGB a noite", escolhida pelo usuario. NAO simplificar.
    //  A cena foi modelada em 3D com medidas reais e renderizada com path tracing; aqui entram as CAMADAS prontas (src/Recursos/RamFx):
    //    fundo.png            a placa com tudo apagado (820x345)
    //    fatia_dado/error     a luz de cada um dos 4 canais, cortada em 30 fatias ao longo do trajeto (0 = junto do processador)
    //    chip_<estado>        a luz de cada uma das 32 zonas (4 pentes x 8) em cada estado da legenda
    //    mapa.txt             onde cada pedaco esta na folha e na cena
    //  A cada quadro: fundo + fatias (o pulso anda mudando a forca de cada fatia) + zonas. Tudo em contas inteiras, sem GDI+: e barato
    //  (todos os nucleos estao ocupados com o teste) e sai igual em qualquer PC.
    // ------------------------------------------------------------------
    unsafe class RamFx
    {
        public const int AW = 820, AH = 345, NF = 30;
        public static readonly Color Moldura = Color.FromArgb(98, 84, 142);
        struct Ped { public int X, Y, W, H, Px, Py; public int[] A; }   // pedaco: na folha A (largura FW) e na cena
        const int FW = 1024;
        static readonly string[] Est = { "writing", "verifying", "verified", "error" };
        static int[] fundo; static Ped[,,] zona, fatia; static bool tried; static Bitmap painel;
        public static Bitmap Painel { get { Abre(); return painel; } }

        static int[] Pixels(Bitmap b)
        {
            int[] r = new int[b.Width * b.Height];
            BitmapData d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try { for (int y = 0; y < b.Height; y++) Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), r, y * b.Width, b.Width); }
            finally { b.UnlockBits(d); }
            return r;
        }
        static int[] Folha(string nome) { using (Bitmap b = Res.Image("RamFx." + nome + ".png")) { if (b == null || (nome != "fundo" && b.Width != FW)) throw new InvalidOperationException(nome); return Pixels(b); } }
        public static bool Abre()
        {
            if (tried) return fundo != null;
            tried = true;
            try
            {
                Dictionary<string, int[]> fo = new Dictionary<string, int[]>();
                foreach (string e in Est) fo["chip " + e] = Folha("chip_" + e);
                fo["fatia dado"] = Folha("fatia_dado"); fo["fatia error"] = Folha("fatia_error");
                Ped[,,] z = new Ped[4, 8, 4], f = new Ped[4, NF, 2];
                foreach (string ln in Encoding.ASCII.GetString(Res.Bytes("RamFx.mapa.txt")).Split('\n'))
                {
                    string[] p = ln.Trim().Split(' '); if (p.Length != 9) continue;   // tipo estado canal_indice x y largura altura x y
                    string[] ci = p[2].Split('_'); int c = int.Parse(ci[0]), i = int.Parse(ci[1]);
                    Ped q = new Ped(); q.X = int.Parse(p[3]); q.Y = int.Parse(p[4]); q.W = int.Parse(p[5]); q.H = int.Parse(p[6]); q.Px = int.Parse(p[7]); q.Py = int.Parse(p[8]); q.A = fo[p[0] + " " + p[1]];
                    if (q.Px < 0 || q.Py < 0 || q.Px + q.W > AW || q.Py + q.H > AH || (q.Y + q.H) * FW > q.A.Length || q.X + q.W > FW) throw new InvalidOperationException("mapa");
                    if (p[0] == "chip") z[c, i, Array.IndexOf(Est, p[1])] = q; else f[c, i, p[1] == "error" ? 1 : 0] = q;
                }
                painel = Res.Image("RamFx.painel.png"); int[] fu = Folha("fundo"); if (fu.Length != AW * AH) throw new InvalidOperationException("fundo");
                zona = z; fatia = f; fundo = fu;
            }
            catch (Exception) { fundo = null; }
            return fundo != null;
        }

        // ---- estado da animacao
        double lastT = -1, fase;
        readonly double[,,] k = new double[4, 8, 4];   // forca de cada estado em cada zona, com passagem suave
        static readonly double[] F0 = { 0.10, 0.42, 0.70, 0.25 };
        // variacao pequena de brilho entre as zonas (como na imagem): verificado 0,9; os outros 1
        static double Forca(int e, int c, int z) { double v = 1 - 0.14 * ((c * 5 + z * 3) % 4) / 3.0; return e == 2 ? 0.9 * v : (e == 1 ? v : 1.0); }

        // cada zona mostra um grupo REAL de blocos de 64 MB: o pente = thread do teste, a altura na barra = posicao do bloco dentro da thread.
        // (e uma divisao so visual: o programa nao tem como saber em qual pente fisico cada bloco esta). Devolve a parte de cada estado (0 a 1)
        public static void Zona(byte[] st, bool[] bad, int per, int c, int z, double[] r)
        {
            r[0] = r[1] = r[2] = r[3] = 0; if (per <= 0 || st.Length < per) return;
            int th = st.Length / per, a = z * per / 8, b = Math.Max(a + 1, (z + 1) * per / 8), ok = 0, w = 0, v = 0;
            for (int t = 0; t < th; t++)
            {
                if (th >= 4 ? t % 4 != c : t != c % th) continue;
                for (int i = t * per + a; i < t * per + b && i < st.Length; i++)
                {
                    if (st[i] == 4 || (i < bad.Length && bad[i])) { r[3] = 1; }
                    else if (st[i] == 1) w++; else if (st[i] == 2) v++; else if (st[i] == 3) ok++;
                }
            }
            if (r[3] > 0) return;                                     // deu erro: fica vermelha ate parar o teste
            if (w + v > 0) { r[0] = w / (double)(w + v); r[1] = 1 - r[0]; }   // gravando / conferindo agora
            else if (ok > 0) r[2] = 1;
        }

        public void Step(double t, double rate, byte[] st, bool[] bad, int per)
        {
            double dt = lastT < 0 ? 0 : Math.Max(0, Math.Min(0.2, t - lastT)); bool ini = lastT < 0; lastT = t;
            fase += dt * (st.Length == 0 ? 0.10 : 0.22 + Math.Min(Math.Max(rate, 0), 60) * 0.012);   // os pulsos andam mais rapido quanto maior a taxa em GB/s
            double s = ini ? 1 : 1 - Math.Exp(-dt / 0.16); double[] a = new double[4];
            for (int c = 0; c < 4; c++) for (int z = 0; z < 8; z++) { Zona(st, bad, per, c, z, a); for (int e = 0; e < 4; e++) k[c, z, e] += (a[e] - k[c, z, e]) * s; }
        }

        // forca da fatia f: 3 pulsos por canal, com cabeca forte e cauda comprida (a mesma conta da imagem)
        public static double Onda(int f, double fase)
        {
            double u = f / (double)(NF - 1), d = (fase - u) * 3; d -= Math.Floor(d);
            return 0.10 + 0.90 * (d < 0.92 ? Math.Pow(Math.Max(0, 1 - d / 0.45), 1.6) : (d - 0.92) / 0.08);
        }

        // soma um pedaco por cima: dst = dst + (cor - dst) * alfa * forca (dst com 6 bits a mais, para as somas nao perderem precisao)
        static void Poe(int* dst, Ped p, double forca)
        {
            int q = (int)(forca * 256 + 0.5); if (q <= 0 || p.A == null) return; if (q > 256) q = 256;
            fixed (int* fa = p.A)
                for (int y = 0; y < p.H; y++)
                {
                    int* s = fa + (p.Y + y) * FW + p.X; int* d = dst + ((p.Py + y) * AW + p.Px) * 3;
                    for (int x = 0; x < p.W; x++, s++, d += 3)
                    {
                        int c = *s, a = (int)((uint)c >> 24) * q; if (a == 0) continue;   // 0 a 65280
                        d[0] += (((c >> 16 & 255) << 6) - d[0]) * a / 65280; d[1] += (((c >> 8 & 255) << 6) - d[1]) * a / 65280; d[2] += (((c & 255) << 6) - d[2]) * a / 65280;
                    }
                }
        }

        int[] soma; Bitmap tela;
        // monta o quadro; foto = null usa o estado do teste. Foto: 4 linhas de 8 letras (v, y, w, e, .), usado para conferir com a imagem escolhida
        public Bitmap Quadro(string[] foto)
        {
            if (!Abre()) return null;
            if (soma == null) { soma = new int[AW * AH * 3]; tela = new Bitmap(AW, AH, PixelFormat.Format32bppRgb); }
            fixed (int* s = soma) fixed (int* fu = fundo)
            {
                for (int i = 0, j = 0; i < AW * AH; i++, j += 3) { int c = fu[i]; s[j] = (c >> 16 & 255) << 6; s[j + 1] = (c >> 8 & 255) << 6; s[j + 2] = (c & 255) << 6; }
                for (int c = 0; c < 4; c++)
                {
                    double er = 0; for (int z = 0; z < 8; z++) er = Math.Max(er, foto == null ? k[c, z, 3] : (foto[c][z] == 'e' ? 1 : 0));
                    int cor = er > 0.5 ? 1 : 0;   // canal com erro: a luz do trajeto tambem fica vermelha
                    for (int f = 0; f < NF; f++) Poe(s, fatia[c, f, cor], Onda(f, F0[c] + fase));
                }
                for (int c = 0; c < 4; c++) for (int z = 0; z < 8; z++) for (int e = 0; e < 4; e++)
                {
                    double v = foto == null ? k[c, z, e] : (foto[c][z] == "wyve"[e] ? 1 : 0);
                    if (v > 0.004) Poe(s, zona[c, z, e], v * Forca(e, c, z));
                }
                BitmapData d = tela.LockBits(new Rectangle(0, 0, AW, AH), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
                try
                {
                    int* q = s;
                    for (int y = 0; y < AH; y++) { int* o = (int*)((byte*)d.Scan0 + (long)y * d.Stride); for (int x = 0; x < AW; x++, q += 3) o[x] = unchecked((int)0xFF000000) | (q[0] + 32 >> 6) << 16 | (q[1] + 32 >> 6) << 8 | (q[2] + 32 >> 6); }
                }
                finally { tela.UnlockBits(d); }
            }
            return tela;
        }
        public void Draw(Graphics g, Rectangle m)
        {
            Bitmap b = Quadro(null); if (b == null) return;
            if (m.Width == AW && m.Height == AH) { g.DrawImageUnscaled(b, m.X, m.Y); return; }
            InterpolationMode oi = g.InterpolationMode; PixelOffsetMode op = g.PixelOffsetMode;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.DrawImage(b, m); g.InterpolationMode = oi; g.PixelOffsetMode = op;
        }
        // moldura fina com um fio claro em cima
        public static void Borda(Graphics g, Rectangle r)
        {
            Color c = Moldura; SmoothingMode o = g.SmoothingMode; g.SmoothingMode = SmoothingMode.None;
            using (Pen a = new Pen(Color.FromArgb(c.R / 2, c.G / 2, c.B / 2))) g.DrawRectangle(a, r.X - 1, r.Y - 1, r.Width + 1, r.Height + 1);
            using (Pen b = new Pen(c)) g.DrawRectangle(b, r.X, r.Y, r.Width - 1, r.Height - 1);
            using (Pen d = new Pen(Color.FromArgb(Math.Min(255, c.R * 27 / 20 + 12), Math.Min(255, c.G * 27 / 20 + 12), Math.Min(255, c.B * 27 / 20 + 12)))) g.DrawLine(d, r.X, r.Y, r.Right - 1, r.Y);
            g.SmoothingMode = o;
        }
    }
}
