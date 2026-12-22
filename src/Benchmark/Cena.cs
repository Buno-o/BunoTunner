// v1.73: cena do teste de CPU: esfera de ouro num gramado, com uma poca d'agua na frente, depois da chuva.
// Tudo e geometria de verdade (cada folha de grama, folha de arvore e gota), calculada aqui: nao ha foto nem textura. O caminho da luz e
// simulado (path tracing): sol, ceu com nuvens volumetricas, nevoa, reflexo no ouro, reflexo e refracao na agua, luz atravessando as folhas.
// A imagem foi escolhida pelo usuario: NAO simplificar (menos folhas, menos amostras, sem nevoa...) para ganhar velocidade.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Th = System.Threading;

namespace BunoTunner
{
    struct V3
    {
        public float x, y, z;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public V3(float a, float b, float c) { x = a; y = b; z = c; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static V3 operator +(V3 a, V3 b) { return new V3(a.x + b.x, a.y + b.y, a.z + b.z); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static V3 operator -(V3 a, V3 b) { return new V3(a.x - b.x, a.y - b.y, a.z - b.z); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static V3 operator -(V3 a) { return new V3(-a.x, -a.y, -a.z); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static V3 operator *(V3 a, float s) { return new V3(a.x * s, a.y * s, a.z * s); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static V3 operator *(V3 a, V3 b) { return new V3(a.x * b.x, a.y * b.y, a.z * b.z); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Dot(V3 a, V3 b) { return a.x * b.x + a.y * b.y + a.z * b.z; }
        public static V3 Cross(V3 a, V3 b) { return new V3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x); }
        public float Len { get { return (float)Math.Sqrt(x * x + y * y + z * z); } }
        public V3 Norm() { float k = 1f / ((float)Math.Sqrt(x * x + y * y + z * z) + 1e-20f); return new V3(x * k, y * k, z * k); }
        public float Max { get { float m = x > y ? x : y; return m > z ? m : z; } }
        public float Lum { get { return 0.2126f * x + 0.7152f * y + 0.0722f * z; } }
    }

    // sorteio PCG32: o mesmo em qualquer PC, entao a cena e sempre igual
    struct Pcg
    {
        ulong s, inc;
        public Pcg(ulong a, ulong b) { unchecked { s = 0; inc = (b << 1) | 1; Next(); s += a * 0x9E3779B97F4A7C15UL; Next(); } }
        public uint Next() { unchecked { ulong o = s; s = o * 6364136223846793005UL + inc; uint x = (uint)(((o >> 18) ^ o) >> 27); int r = (int)(o >> 59); return (x >> r) | (x << ((32 - r) & 31)); } }
        public float F() { return (Next() >> 8) * (1f / 16777216f); }
        public int Int(int n) { int k = (int)(F() * n); return k < n ? k : n - 1; }
    }

    unsafe class Cena
    {
        const float PI = 3.14159265f;
        const int Grama = 0, Terra = 1, Longe = 2, Folha = 3, Casca = 4, Ouro = 10, Agua = 11;   // materiais

        // ---------- camera, luz e gramado desta cena ----------
        static readonly V3 Cam = new V3(0, 1.22f, -6.3f), Alvo = new V3(0, 0.80f, 0);
        const float Fov = 44, Lente = 0.015f, SolR = 0.0095f, Turb = 1.2f, Cobre = 0.60f, NuvF = 0.30f, Expo = 0.92f;
        const float GH0 = 0.12f, GH1 = 0.30f, GW = 0.020f, GDen = 2300, GLean = 0.6f, GSeca = 0.03f, Alcance = 46;
        const float Nevoa = 0.0035f, NevH = 6, NevG = 0.7f, Rug = 0.02f;
        static readonly V3 NevCor = new V3(1, 0.9f, 0.75f), F0 = new V3(1.00f, 0.655f, 0.215f);
        static readonly V3 SolD = new V3(0.715371966f, 0.207911715f, 0.667095006f), SolE = new V3(19.1340256f, 13.8152132f, 7.21657801f);
        static readonly V3 SolNuv = new V3(16.3880711f, 12.693203f, 7.62678051f), CeuAmb0 = new V3(0.529518902f, 0.615542293f, 0.654328167f), CeuAmb = new V3(0.874496043f, 0.83193326f, 0.711519659f);
        static readonly float CosSol = (float)Math.Cos(SolR);
        V3 sph = new V3(0, 1, 0);

        // ---------- contas de apoio ----------
        [MethodImpl(MethodImplOptions.AggressiveInlining)] static float Sqrt(float x) { return (float)Math.Sqrt(x); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)] static float Mix(float a, float b, float t) { return a + (b - a) * t; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)] static float Clamp(float x, float a, float b) { return x < a ? a : x > b ? b : x; }
        static float Sm(float a, float b, float x) { float t = Clamp((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }
        static V3 Mix(V3 a, V3 b, float t) { return a * (1 - t) + b * t; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)] static float Pow5(float x) { float a = x * x; return a * a * x; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float Hsh(uint n) { unchecked { n = (n ^ (n >> 13)) * 1274126177u; n ^= n >> 16; n *= 2654435761u; n ^= n >> 15; return (n & 0xFFFFFF) * (1f / 16777216f); } }
        static float Noise(float x, float y, float z)
        {
            int i = (int)x, j = (int)y, k = (int)z; if (x < i) i--; if (y < j) j--; if (z < k) k--;
            float u = x - i, v = y - j, w = z - k; u = u * u * u * (u * (u * 6 - 15) + 10); v = v * v * v * (v * (v * 6 - 15) + 10); w = w * w * w * (w * (w * 6 - 15) + 10);
            unchecked
            {
                uint a = (uint)i * 374761393u, b = (uint)j * 668265263u, c = (uint)k * 2147483647u, a1 = a + 374761393u, b1 = b + 668265263u, c1 = c + 2147483647u;
                float p = Hsh(a + b + c), q = Hsh(a + b1 + c), r = Hsh(a + b + c1), s = Hsh(a + b1 + c1);
                p += (Hsh(a1 + b + c) - p) * u; q += (Hsh(a1 + b1 + c) - q) * u; r += (Hsh(a1 + b + c1) - r) * u; s += (Hsh(a1 + b1 + c1) - s) * u;
                p += (q - p) * v; r += (s - r) * v; return p + (r - p) * w;
            }
        }
        static float Fbm(float x, float y, float z, int o) { float s = 0, a = 0.5f, t = 0; for (int i = 0; i < o; i++) { s += a * Noise(x, y, z); t += a; x = x * 2.03f + 17.1f; y = y * 2.03f + 5.3f; z = z * 2.03f + 9.7f; a *= 0.5f; } return s / t; }

        // ---------- relevo e poca ----------
        static float Poca(float x, float z) { float a = (x + 0.15f) / 2.6f, b = (z + 2.55f) / 1.45f; return Sqrt(a * a + b * b) + (Fbm(x * 1.1f + 7, 0, z * 1.1f + 3, 3) - 0.5f) * 0.75f; }   // < 1 = dentro da poca
        static float Alt(float x, float z)
        {
            float r = Sqrt(x * x + z * z), h = 0.10f * (Fbm(x * 0.45f + 2, 0, z * 0.45f + 5, 3) - 0.5f) * Sm(1.2f, 4, r);
            h -= 0.22f * (1 - Sm(0.62f, 1.12f, Poca(x, z)));
            return h + 4 * Sm(16, 60, r) * (Fbm(x * 0.03f + 3.1f, 0, z * 0.03f + 8.7f, 5) - 0.28f);
        }
        static V3 AltN(float x, float z, float e) { return new V3(Alt(x - e, z) - Alt(x + e, z), 2 * e, Alt(x, z - e) - Alt(x, z + e)).Norm(); }

        // ---------- geometria ----------
        [StructLayout(LayoutKind.Sequential)] public struct Tri { public V3 a, e1, e2; public int tipo; }            // tipo: 1 = esfera (a = centro, e1.x = raio), 2 = nao faz sombra (agua)
        [StructLayout(LayoutKind.Sequential)] public struct TriS { public V3 n0, n1, n2; public float t0, t1, t2; public int mat, rnd; }
        // no com as caixas dos dois filhos juntas (64 bytes = uma linha de cache). Filho >= 0: outro no; < 0: folha, ~filho = inicio * 4 + quantidade
        [StructLayout(LayoutKind.Sequential)] internal struct No { public V3 lo0, hi0, lo1, hi1; public int f0, f1, z0, z1; }
        internal struct NoB { public V3 lo, hi; public int dir, ini, n; }
        struct Cx { public V3 lo, hi, c; public int id; }
        [StructLayout(LayoutKind.Sequential)] internal struct Inst { public float m0, m1, m2, m3, m4, m5, m6, m7, m8, m9, m10, m11; public int raiz; public float tom; public int poca; }

        public class Malha
        {
            public Tri[] t = new Tri[1024]; public TriS[] s = new TriS[1024]; public int n; internal No[] no; internal int nNo, raiz; public V3 lo, hi; internal int iniT, iniN;
            public int Add(V3 a, V3 b, V3 c, V3 na, V3 nb, V3 nc, float ta, float tb, float tc, int mat, int rnd)
            {
                if (n == t.Length) { Array.Resize(ref t, n * 2); Array.Resize(ref s, n * 2); }
                Tri q = new Tri(); q.a = a; q.e1 = b - a; q.e2 = c - a; q.tipo = mat == Agua ? 2 : 0; t[n] = q;
                TriS w = new TriS(); w.n0 = na; w.n1 = nb; w.n2 = nc; w.t0 = ta; w.t1 = tb; w.t2 = tc; w.mat = mat; w.rnd = rnd; s[n] = w; return n++;
            }
            public void Esfera(V3 c, float r, int mat) { V3 z = new V3(); int i = Add(c, c, c, z, z, z, 0, 0, 0, mat, 0); t[i].tipo |= 1; t[i].e1 = new V3(r, 0, 0); }
        }
        struct InstM { public Malha m; public V3 X, Y, Z, P; public float tom; public bool poca; }
        List<InstM> im = new List<InstM>(); List<Malha> malhas = new List<Malha>();
        Malha Nova() { Malha m = new Malha(); malhas.Add(m); return m; }
        void Por(Malha m, V3 X, V3 Y, V3 Z, V3 P, float tom) { InstM i = new InstM(); i.m = m; i.X = X; i.Y = Y; i.Z = Z; i.P = P; i.tom = tom; im.Add(i); }
        void Girado(Malha m, float ang, float sx, float sy, V3 P, float tom) { float c = (float)Math.Cos(ang), s = (float)Math.Sin(ang); Por(m, new V3(c * sx, 0, s * sx), new V3(0, sy, 0), new V3(-s * sx, 0, c * sx), P, tom); }

        // caixas em arvore (BVH) pela menor area esperada; as metades grandes sao feitas em paralelo
        static float Eixo(ref V3 v, int k) { return k == 0 ? v.x : k == 1 ? v.y : v.z; }
        static V3 Min(V3 a, V3 b) { return new V3(a.x < b.x ? a.x : b.x, a.y < b.y ? a.y : b.y, a.z < b.z ? a.z : b.z); }
        static V3 Max(V3 a, V3 b) { return new V3(a.x > b.x ? a.x : b.x, a.y > b.y ? a.y : b.y, a.z > b.z ? a.z : b.z); }
        const int NB = 16;
        static void Dividir(NoB[] no, int me, Cx[] b, int s, int n, int folha)
        {
            V3 inf = new V3(1e30f, 1e30f, 1e30f), lo = inf, hi = -inf, cl = inf, ch = -inf;
            for (int i = s; i < s + n; i++) { lo = Min(lo, b[i].lo); hi = Max(hi, b[i].hi); cl = Min(cl, b[i].c); ch = Max(ch, b[i].c); }
            NoB q = new NoB(); q.lo = lo; q.hi = hi;
            if (n <= folha) { q.ini = s; q.n = n; no[me] = q; return; }
            float best = 1e30f; int ba = -1, bs = 0; V3[] bl = new V3[NB], bh = new V3[NB]; int[] bc = new int[NB], rc = new int[NB]; float[] ra = new float[NB];
            for (int a = 0; a < 3; a++)
            {
                float c0 = Eixo(ref cl, a), ex = Eixo(ref ch, a) - c0; if (ex < 1e-9f) continue;
                for (int i = 0; i < NB; i++) { bc[i] = 0; bl[i] = inf; bh[i] = -inf; }
                for (int i = s; i < s + n; i++) { int k = (int)((Eixo(ref b[i].c, a) - c0) / ex * NB); if (k >= NB) k = NB - 1; bc[k]++; bl[k] = Min(bl[k], b[i].lo); bh[k] = Max(bh[k], b[i].hi); }
                V3 l = inf, h = -inf; int c = 0;
                for (int i = NB - 1; i > 0; i--) { c += bc[i]; l = Min(l, bl[i]); h = Max(h, bh[i]); V3 d = h - l; ra[i] = c > 0 ? d.x * d.y + d.y * d.z + d.z * d.x : 0; rc[i] = c; }
                l = inf; h = -inf; c = 0;
                for (int i = 0; i < NB - 1; i++) { c += bc[i]; l = Min(l, bl[i]); h = Max(h, bh[i]); if (c == 0 || rc[i + 1] == 0) continue; V3 d = h - l; float custo = (d.x * d.y + d.y * d.z + d.z * d.x) * c + ra[i + 1] * rc[i + 1]; if (custo < best) { best = custo; ba = a; bs = i; } }
            }
            int mid = s + n / 2;
            if (ba >= 0)
            {
                float c0 = Eixo(ref cl, ba), ex = Eixo(ref ch, ba) - c0; int i = s, j = s + n - 1;
                while (i <= j) { int k = (int)((Eixo(ref b[i].c, ba) - c0) / ex * NB); if (k >= NB) k = NB - 1; if (k <= bs) i++; else { Cx t = b[i]; b[i] = b[j]; b[j] = t; j--; } }
                if (i > s && i < s + n) mid = i;
            }
            int nl = mid - s, nr = n - nl, dir = me + 2 * nl; q.dir = dir; no[me] = q;   // a metade esquerda ocupa no maximo 2*nl-1 nos
            if (n > 20000) Parallel.Invoke(delegate { Dividir(no, me + 1, b, s, nl, folha); }, delegate { Dividir(no, dir, b, mid, nr, folha); });
            else { Dividir(no, me + 1, b, s, nl, folha); Dividir(no, dir, b, mid, nr, folha); }
        }
        // junta as caixas dos filhos no pai; devolve a referencia do no
        static int Juntar(NoB[] b, int i, No[] no, ref int nn, int baseT, int baseN)
        {
            if (b[i].n > 0) return ~((b[i].ini + baseT) * 4 + b[i].n);
            int me = nn++; int e = i + 1, d = b[i].dir; No q = new No(); q.lo0 = b[e].lo; q.hi0 = b[e].hi; q.lo1 = b[d].lo; q.hi1 = b[d].hi; q.f0 = Juntar(b, e, no, ref nn, baseT, baseN); q.f1 = Juntar(b, d, no, ref nn, baseT, baseN); no[me] = q; return me + baseN;
        }
        static void Montar(Malha m)
        {
            Cx[] b = new Cx[m.n];
            for (int i = 0; i < m.n; i++)
            {
                Tri t = m.t[i]; V3 p0 = t.a, p1 = t.a + t.e1, p2 = t.a + t.e2, e = new V3(1e-5f, 1e-5f, 1e-5f); if ((t.tipo & 1) != 0) { float r = t.e1.x; p1 = t.a + new V3(r, r, r); p2 = t.a - new V3(r, r, r); }
                b[i].lo = Min(p0, Min(p1, p2)) - e; b[i].hi = Max(p0, Max(p1, p2)) + e; b[i].c = (b[i].lo + b[i].hi) * 0.5f; b[i].id = i;
            }
            NoB[] nb = new NoB[2 * m.n + 2]; Dividir(nb, 0, b, 0, m.n, 3); m.lo = nb[0].lo; m.hi = nb[0].hi;
            Tri[] t2 = new Tri[m.n]; TriS[] s2 = new TriS[m.n]; for (int i = 0; i < m.n; i++) { t2[i] = m.t[b[i].id]; s2[i] = m.s[b[i].id]; } m.t = t2; m.s = s2;
            m.no = new No[m.n + 1]; m.nNo = 0; m.raiz = Juntar(nb, 0, m.no, ref m.nNo, 0, 0);
        }

        void Terreno(Malha m, float R)
        {
            const int N = 300, M = N + 1; V3[] p = new V3[M * M], n = new V3[M * M];
            Parallel.For(0, M, delegate(int j) { for (int i = 0; i <= N; i++) { float u = i / (float)N * 2 - 1, v = j / (float)N * 2 - 1, x = R * u * (0.03f + 0.97f * u * u), z = R * v * (0.03f + 0.97f * v * v); p[j * M + i] = new V3(x, Alt(x, z), z); n[j * M + i] = AltN(x, z, 0.02f + 0.01f * (Math.Abs(x) + Math.Abs(z))); } });
            for (int j = 0; j < N; j++) for (int i = 0; i < N; i++) { int a = j * M + i, b = a + 1, c = a + M, d = c + 1; int mt = Math.Max(Math.Abs(p[a].x), Math.Abs(p[a].z)) > Alcance * 0.97f ? Longe : Terra; m.Add(p[a], p[c], p[b], n[a], n[c], n[b], 0, 0, 0, mt, 0); m.Add(p[b], p[c], p[d], n[b], n[c], n[d], 0, 0, 0, mt, 0); }
        }

        // uma folha de grama: tira curva de 5 triangulos que afina ate a ponta. As que nasceriam dentro da esfera abrem ao redor dela
        static readonly float[] FT = { 0, 0.36f, 0.72f, 1 }, FL = { 0.75f, 1, 0.72f, 0 };
        void Lamina(Malha m, V3 p, float a, float L, float w, float curva, int rnd, bool perto)
        {
            V3 dir = new V3((float)Math.Cos(a), 0, (float)Math.Sin(a)), lado = new V3(-(float)Math.Sin(a + 0.18f), 0, (float)Math.Cos(a + 0.18f)); V3* c = stackalloc V3[4], nl = stackalloc V3[4], nr = stackalloc V3[4]; float* hw = stackalloc float[4];
            for (int i = 0; i < 4; i++)
            {
                float t = FT[i]; c[i] = p + (dir * (curva * L * t * t) + new V3(0, L * (t - 0.42f * curva * t * t), 0));
                if (perto) { V3 q = c[i] - sph; float r = q.Len; if (r < 1.012f && c[i].y > 0 && r > 0.4f) c[i] = sph + q * (1.012f / r); }
                hw[i] = 0.5f * w * FL[i];
            }
            for (int i = 0; i < 4; i++) { V3 tn = (c[i < 3 ? i + 1 : 3] - c[i < 3 ? i : 2]).Norm(), n = V3.Cross(lado, tn).Norm(); if (n.y < 0) n = -n; nl[i] = (n - lado * 0.55f).Norm(); nr[i] = (n + lado * 0.55f).Norm(); }
            for (int i = 0; i < 2; i++) { V3 a0 = c[i] - lado * hw[i], b0 = c[i] + lado * hw[i], a1 = c[i + 1] - lado * hw[i + 1], b1 = c[i + 1] + lado * hw[i + 1]; m.Add(a0, b0, a1, nl[i], nr[i], nl[i + 1], FT[i], FT[i], FT[i + 1], Grama, rnd); m.Add(b0, b1, a1, nr[i], nr[i + 1], nl[i + 1], FT[i], FT[i + 1], FT[i + 1], Grama, rnd); }
            m.Add(c[2] - lado * hw[2], c[2] + lado * hw[2], c[3], nl[2], nr[2], (nl[3] + nr[3]).Norm(), FT[2], FT[2], 1, Grama, rnd);
        }
        // tufos de 9 folhas que abrem para fora do centro deles; perto da poca a grama fica mais baixa e rala
        void Gramado(Malha m, ulong semente, float x0, float x1, float z0, float z1, float den, float hs, float ws, bool perto)
        {
            Pcg r = new Pcg(semente, 5); int n = (int)((x1 - x0) * (z1 - z0) * den);
            for (int k = 0; k < n / 9; k++)
            {
                float cx = Mix(x0, x1, r.F()), cz = Mix(z0, z1, r.F()), th = 0.75f + 0.5f * r.F(); int tr = (int)(r.F() * 60);
                for (int i = 0; i < 9; i++)
                {
                    float a = r.F() * 2 * PI, q = Sqrt(r.F()) * 0.085f, x = cx + (float)Math.Cos(a) * q, z = cz + (float)Math.Sin(a) * q; float h1 = r.F(), h2 = r.F(), h3 = r.F(); float L = Mix(GH0, GH1, h1 * h2 * 0.5f + 0.5f * h3) * th * hs, curva = GLean * (0.25f + 1.1f * r.F()), ang = a + (r.F() - 0.5f) * 1.6f; if (r.F() < 0.35f) ang = 0.7f + (r.F() - 0.5f) * 1.5f;
                    float y = 0; if (perto) { y = Alt(x, z); float p = Poca(x, z); if (p < 0.98f && r.F() > 0.05f) continue; if (p < 0.80f) continue; L *= 0.55f + 0.45f * Sm(0.95f, 1.5f, p); if (x * x + z * z < 0.12f) continue; }
                    int rd = (tr + (int)(r.F() * 175)) & 255; if (r.F() < GSeca) rd = 240 + (int)(r.F() * 15);
                    Lamina(m, new V3(x, y - 0.01f, z), ang, L, GW * ws * (0.7f + 0.6f * r.F()), curva, rd, perto);
                }
            }
        }

        // ---------- arvores: galhos que se dividem, com uma folha de 2 triangulos por ponta ----------
        static V3 Dir(ref Pcg r) { float z = r.F() * 2 - 1, a = r.F() * 2 * PI, q = Sqrt(1 - z * z); return new V3(q * (float)Math.Cos(a), z, q * (float)Math.Sin(a)); }
        static void Tubo(Malha m, V3 a, V3 b, float ra, float rb, int lados)
        {
            V3 d = (b - a).Norm(), u = V3.Cross(Math.Abs(d.y) < 0.9f ? new V3(0, 1, 0) : new V3(1, 0, 0), d).Norm(), w = V3.Cross(d, u);
            for (int i = 0; i < lados; i++) { float a0 = 2 * PI * i / lados, a1 = 2 * PI * (i + 1) / lados; V3 n0 = u * (float)Math.Cos(a0) + w * (float)Math.Sin(a0), n1 = u * (float)Math.Cos(a1) + w * (float)Math.Sin(a1), p0 = a + n0 * ra, p1 = a + n1 * ra, q0 = b + n0 * rb, q1 = b + n1 * rb; m.Add(p0, p1, q0, n0, n1, n0, 0, 0, 1, Casca, 0); m.Add(p1, q1, q0, n1, n1, n0, 0, 1, 1, Casca, 0); }
        }
        static void UmaFolha(Malha m, V3 p, V3 d, V3 n, float s, int rnd)
        {
            d = d.Norm(); V3 sd = V3.Cross(d, n).Norm(); n = V3.Cross(sd, d); V3 ponta = p + d * s, meio = p + d * (s * 0.42f), l = meio + (sd * (s * 0.30f) + n * (s * 0.08f)), r = meio + (sd * (-s * 0.30f) + n * (s * 0.08f)), nl = (n + sd * -0.35f).Norm(), nr = (n + sd * 0.35f).Norm();
            m.Add(p, l, ponta, nl, nl, nl, 0, 0.5f, 1, Folha, rnd); m.Add(p, ponta, r, nr, nr, nr, 0, 1, 0.5f, Folha, rnd);
        }
        static void Galho(Malha m, ref Pcg r, V3 p, V3 d, float L, float rad, int nv, float ls, int nl)
        {
            int sg = nv > 2 ? 4 : 2; V3 q = p; float rr = rad;
            for (int i = 0; i < sg; i++)
            {
                V3 nd = (d + (Dir(ref r) * 0.20f + new V3(0, nv < 3 ? -0.02f : 0.05f, 0))).Norm(), e = q + nd * (L / sg); float r1 = rad * (1 - 0.45f * (i + 1) / sg); Tubo(m, q, e, rr, r1, nv > 3 ? 9 : nv > 1 ? 6 : 3);
                if (nv <= 1) for (int k = 0; k < nl; k++)
                {
                    V3 c = q + (e - q) * r.F(), o = Dir(ref r); c = c + o * (0.32f * ls * r.F());
                    int cor = (int)(r.F() * 255); float tam = ls * (0.6f + 0.6f * r.F()); V3 vira = Dir(ref r) + new V3(0, 1.1f, 0); UmaFolha(m, c, o + new V3(0, -0.25f, 0), vira, tam, cor);
                }
                q = e; d = nd; rr = r1;
                if (nv > 0 && (nv < 4 || i > 0)) { int nb = nv == 4 ? 3 : 2; for (int k = 0; k < nb; k++) { V3 s = Dir(ref r); s = (s - d * V3.Dot(s, d)).Norm(); float an = 0.65f + 0.35f * r.F(); float L2 = L * (0.56f + 0.16f * r.F()); Galho(m, ref r, q, (d * (float)Math.Cos(an) + s * (float)Math.Sin(an)).Norm(), L2, r1 * 0.62f, nv - 1, ls, nl); } }
            }
        }
        Malha Arvore(ulong semente, float L, float rad, int nv, float ls, int nl) { Malha m = Nova(); Pcg r = new Pcg(semente, 9); Galho(m, ref r, new V3(0, -0.3f, 0), new V3(0, 1, 0), L, rad, nv, ls, nl); return m; }

        void Montagem()
        {
            Pcg r = new Pcg(109, 1); V3 X1 = new V3(1, 0, 0), Y1 = new V3(0, 1, 0), Z1 = new V3(0, 0, 1), zero = new V3(); sph.y = 0.955f + Alt(0, 0);
            Malha mt = Nova(), ms = Nova(), mn = Nova(); Malha[] kg = new Malha[6], kf = new Malha[3], tr = new Malha[4]; for (int i = 0; i < 6; i++) kg[i] = Nova(); for (int i = 0; i < 3; i++) kf[i] = Nova();
            ms.Esfera(zero, 1, Ouro);
            // cada malha tem o proprio sorteio: podem ser feitas ao mesmo tempo
            Parallel.Invoke(delegate { Terreno(mt, 170); }, delegate { Gramado(mn, 11, -4, 4, -5, 2, GDen, 1, 1, true); }, delegate { for (int i = 0; i < 6; i++) Gramado(kg[i], (ulong)(50 + i), 0, 1, 0, 1, GDen, 1, 1, false); for (int i = 0; i < 3; i++) Gramado(kf[i], (ulong)(80 + i), 0, 1, 0, 1, GDen * 0.42f, 1.05f, 1.55f, false); });
            // gotas de chuva nas folhas
            for (int q = 0; q < 7; q++)
            {
                Malha m = q == 6 ? mn : kg[q]; int n0 = m.n / 5, nd = (int)(n0 * 0.10f);
                for (int i = 0; i < nd; i++) { int b = (int)(r.F() * n0) * 5; b += r.F() < 0.5f ? 2 : 4; Tri t = m.t[b]; float u = r.F() * 0.75f; V3 p = t.a + t.e2 * u + t.e1 * (0.5f * (1 - u)); if (q == 6 && Poca(p.x, p.z) < 1) continue; float g = r.F(), rad = 0.004f + 0.009f * g * g * g; m.Esfera(p + new V3(0, rad * 0.5f, 0), rad, Agua); }
            }
            Por(mt, X1, Y1, Z1, zero, 0); Girado(ms, 0, 1, 1, sph, 0); Por(mn, X1, Y1, Z1, zero, 0);
            // resto do gramado: blocos de 1x1 girados, acompanhando o relevo; longe, menos folhas e mais largas
            const int F = (int)Alcance;
            for (int z = -10; z < F; z++) for (int x = -F; x < F; x++)
            {
                if (x >= -4 && x < 4 && z >= -5 && z < 2) continue; float cx = x + 0.5f, cz = z + 0.5f, dx = cx - Cam.x, dz = cz - Cam.z; if (dz < -1.5f && Math.Abs(dx) > 5) continue; if (dz > 0 && Math.Abs(dx) > dz * 1.4f + 7) continue;
                Malha k = Sqrt(dx * dx + dz * dz) < 15 ? kg[r.Int(6)] : kf[r.Int(3)]; int g = r.Int(4); float c = g == 0 ? 1 : g == 2 ? -1 : 0, s = g == 1 ? 1 : g == 3 ? -1 : 0, hy = Alt(cx, cz), sx = Alt(cx + 0.5f, cz) - Alt(cx - 0.5f, cz), sz = Alt(cx, cz + 0.5f) - Alt(cx, cz - 0.5f), sy = 0.85f + 0.35f * r.F();
                V3 X = new V3(c, 0, s), Z = new V3(-s, 0, c); X.y = X.x * sx + X.z * sz; Z.y = Z.x * sx + Z.z * sz; Por(k, X, new V3(0, sy, 0), Z, new V3(cx, hy, cz) - (X * 0.5f + Z * 0.5f), r.F() - 0.5f);
            }
            tr[0] = Arvore(7, 3.4f, 0.30f, 4, 0.42f, 5); tr[1] = Arvore(21, 3.8f, 0.33f, 4, 0.42f, 5); tr[2] = Arvore(33, 3.1f, 0.26f, 4, 0.42f, 5); tr[3] = Arvore(48, 1.4f, 0.10f, 3, 0.30f, 7);
            for (int i = 0; i < 28; i++)
            {
                float a = Mix(-1.15f, 1.15f, (i + r.F() * 0.9f) / 28), ds = 30 + 15 * r.F(); if (a > 0.35f && a < 0.9f && r.F() < 0.7f) continue; float x = Cam.x + (float)Math.Sin(a) * ds, z = Cam.z + (float)Math.Cos(a) * ds, s = Mix(0.80f, 1.35f, r.F());
                float tom = r.F() - 0.5f, sy = s * Mix(0.95f, 1.25f, r.F()), g = r.F() * 6.28f; Girado(tr[r.Int(3)], g, s, sy, new V3(x, Alt(x, z) - 0.15f, z), tom);
            }
            for (int i = 0; i < 30; i++) { float a = Mix(-1.2f, 1.2f, r.F()), ds = 31 + 15 * r.F(), x = Cam.x + (float)Math.Sin(a) * ds, z = Cam.z + (float)Math.Cos(a) * ds, s = Mix(0.5f, 1.0f, r.F()); float tom = r.F() - 0.5f, g = r.F() * 6.28f; Girado(tr[3], g, s * 1.3f, s * 0.8f, new V3(x, Alt(x, z) - 0.4f, z), tom); }
            for (int i = 0; i < 26; i++) { float a = PI + Mix(-1.5f, 1.5f, (i + r.F()) / 26), ds = 15 + 12 * r.F(), x = (float)Math.Sin(a) * ds, z = Cam.z + (float)Math.Cos(a) * ds, s = Mix(0.8f, 1.2f, r.F()); float tom = r.F() - 0.5f, g = r.F() * 6.28f; Girado(tr[r.Int(3)], g, s, s, new V3(x, Alt(x, z) - 0.15f, z), tom); }   // atras da camera: aparecem no reflexo da esfera
            // agua da poca
            Malha w = Nova(); float y = Alt(-0.15f, -2.55f) + 0.155f; w.Add(new V3(-6, y, -7), new V3(-6, y, 0.6f), new V3(6, y, 0.6f), Y1, Y1, Y1, 0, 0, 0, Agua, 0); w.Add(new V3(-6, y, -7), new V3(6, y, 0.6f), new V3(6, y, -7), Y1, Y1, Y1, 0, 0, 0, Agua, 0); Por(w, X1, Y1, Z1, zero, 0);
            InstM ul = im[im.Count - 1]; ul.poca = true; im[im.Count - 1] = ul;
        }
        public List<Malha> Malhas { get { return malhas; } }   // para os testes
        public int NInst { get { return inst == null ? im.Count : inst.Length; } }

        // ---------- ceu: espalhamento da luz do sol no ar (Rayleigh + Mie) e nuvens volumetricas ----------
        // Fica pronto antes do render em dois mapas: um do ceu inteiro (para a luz do ambiente e os reflexos) e um fino da parte que a camera ve
        const int CW = 1024, CH = 256, JG = 4096, JL = 312, JH = 345;   // janela: +-27 graus de lado e ate 30 graus de altura, na grade de 4096
        float[] ceu, jan;
        static readonly V3 bR = new V3(5.8e-6f, 13.5e-6f, 33.1e-6f), bO = new V3(0.65e-6f, 1.88e-6f, 0.085e-6f); const float bM = 21e-6f * Turb, Rt = 6360e3f;
        static float Exp(float x) { return (float)Math.Exp(x); }
        static float ForaAr(V3 o, V3 d) { float b = V3.Dot(o, d), c = V3.Dot(o, o) - (Rt + 60e3f) * (Rt + 60e3f), q = b * b - c; return q < 0 ? -1 : -b + Sqrt(q); }
        static V3 Trans(V3 p, V3 l) { float t = ForaAr(p, l) / 10, oR = 0, oM = 0; for (int i = 0; i < 10; i++) { float h = (p + l * (t * (i + 0.5f))).Len - Rt; if (h < 0) h = 0; oR += Exp(-h / 7994) * t; oM += Exp(-h / 1200) * t; } float m = bM * 1.1f * oM; return new V3(Exp(-(bR.x + bO.x) * oR - m), Exp(-(bR.y + bO.y) * oR - m), Exp(-(bR.z + bO.z) * oR - m)); }
        // luz espalhada pelo ar numa direcao (sem a fase, que depende do angulo com o sol e e aplicada depois)
        static void Ar(V3 d, out V3 sr, out V3 sm)
        {
            V3 o = new V3(0, Rt + 50, 0); if (d.y < 0.002f) { d.y = 0.002f; d = d.Norm(); } float t = ForaAr(o, d), oR = 0, oM = 0, ant = 0; sr = new V3(); sm = new V3();
            for (int i = 0; i < 24; i++)
            {
                float e = t * (float)Math.Pow((i + 1) / 24f, 2.2f), st = e - ant; V3 p = o + d * ((e + ant) * 0.5f); ant = e; float h = p.Len - Rt, hr = Exp(-h / 7994) * st, hm = Exp(-h / 1200) * st; oR += hr; oM += hm; float m = bM * 1.1f * oM;
                V3 q = new V3(Exp(-(bR.x + bO.x) * oR - m), Exp(-(bR.y + bO.y) * oR - m), Exp(-(bR.z + bO.z) * oR - m)) * Trans(p, SolD); sr = sr + q * hr; sm = sm + q * hm;
            }
        }
        static V3 Fase(V3 sr, V3 sm, float mu) { const float g = 0.76f; float k = 1 + g * g - 2 * g * mu, pr = 3 / (16 * PI) * (1 + mu * mu), pm = 3 / (8 * PI) * ((1 - g * g) * (1 + mu * mu)) / ((2 + g * g) * k * Sqrt(k)); return (sr * bR * (pr * 1.7f) + sm * (bM * pm)) * 20; }
        static float DensNuvem(float x, float y, float z)
        {
            float h = (y - 1.4f) * (1 / 1.7f); if (h < 0 || h > 1) return 0; float perf = Sm(0, 0.12f, h) * (1 - Sm(0.35f, 1.0f, h)), lim = (1 - Cobre) + (1 - perf) * 0.22f;
            // 4 oitavas; para assim que as que faltam nao conseguem mais passar do limite (o resultado e o mesmo)
            float px = x * NuvF + 31.7f, py = y * NuvF * 1.1f, pz = z * NuvF + 11.3f, a = 0.5f, s = 0, falta = 0.9375f; for (int i = 0; i < 4; i++) { s += a * Noise(px, py, pz); falta -= a; if (s + falta <= lim * 0.9375f) return 0; px = px * 2.03f + 17.1f; py = py * 2.03f + 5.3f; pz = pz * 2.03f + 9.7f; a *= 0.5f; }
            float d = s / 0.9375f - lim; if (d <= 0) return 0; float f = NuvF * 6.1f, w = 1 - Clamp(d * 6, 0, 1); return Clamp(d * 5.5f - (w > 0 ? w * Fbm(x * f, y * f, z * f, 3) * 0.55f : 0), 0, 1);
        }
        static V3 Nuvens(V3 d, V3 fundo, float sorte)
        {
            if (d.y < 0.012f) return fundo; float t0 = 1.4f / d.y, t1 = Math.Min(3.1f / d.y, t0 + 14); if (t0 > 60) return fundo;
            const int N = 56; float dt = (t1 - t0) / N, T = 1, t = t0 + dt * sorte, mu = V3.Dot(d, SolD), tm = 0, tw = 0, k1 = 1.36f - 1.2f * mu, k2 = 1.04f + 0.4f * mu, fase = 0.55f * 0.64f / (k1 * Sqrt(k1)) + 0.45f * 0.96f / (k2 * Sqrt(k2)); V3 c = new V3(), amb = CeuAmb0 + new V3(0.1f, 0.1f, 0.1f);
            for (int i = 0; i < N && T > 0.01f; i++, t += dt)
            {
                V3 p = d * t; float q = DensNuvem(p.x, p.y, p.z); if (q <= 0) continue; float od = 0, st = 0.07f; V3 lp = p; for (int k = 0; k < 6; k++) { lp = lp + SolD * st; od += DensNuvem(lp.x, lp.y, lp.z) * st; st *= 1.55f; } od *= 9;
                float luz = 0.75f * Exp(-od) + 0.35f * Exp(-od * 0.22f), borda = 1 - 0.55f * Exp(-q * 3), h = (p.y - 1.4f) * (1 / 1.7f), a = 1 - Exp(-9 * q * dt);
                c = c + (SolNuv * (luz * borda * fase / (4 * PI) * 3.4f) + amb * (0.45f + 0.75f * h)) * (T * a); tm += t * T * a; tw += T * a; T *= 1 - a;
            }
            if (tw > 0) { float f = Exp(-(tm / tw) / 26); c = c * f + fundo * (tw * (1 - f)); }
            return fundo * T + c;
        }
        // uma linha do mapa: o ar muda devagar de lado (calculado a cada 'passo' colunas e ligado por retas); as nuvens sao calculadas em cada ponto
        static void LinhaCeu(float[] m, int y, int w, int h, int x0, int n, int passo)
        {
            float el = (y + 0.5f) / h * PI / 2, ce = (float)Math.Cos(el), se = (float)Math.Sin(el); int np = n / passo + 2; V3[] r = new V3[np], s = new V3[np];
            for (int i = 0; i < np; i++) { float az = (x0 + i * passo + 0.5f) / w * 2 * PI; Ar(new V3(ce * (float)Math.Sin(az), se, ce * (float)Math.Cos(az)), out r[i], out s[i]); }
            Pcg g = new Pcg((ulong)y, 77); if (x0 < 0) for (int i = 0; i < w + x0; i++) g.Next();
            for (int i = 0; i < n; i++)
            {
                if (x0 < 0 && i == -x0) g = new Pcg((ulong)y, 77);
                float az = (x0 + i + 0.5f) / w * 2 * PI, u = (i % passo) / (float)passo; int j = i / passo; V3 d = new V3(ce * (float)Math.Sin(az), se, ce * (float)Math.Cos(az)), b = Fase(Mix(r[j], r[j + 1], u), Mix(s[j], s[j + 1], u), V3.Dot(d, SolD)); b = Nuvens(d, b, g.F()); int k = (y * n + i) * 3; m[k] = b.x; m[k + 1] = b.y; m[k + 2] = b.z;
            }
        }
        void Ceu() { ceu = new float[CW * CH * 3]; jan = new float[JL * 2 * JH * 3]; Parallel.For(0, CH + JH, delegate(int i) { if (Parou) return; if (i < CH) LinhaCeu(ceu, i, CW, CH, 0, CW, 16); else LinhaCeu(jan, i - CH, JG, JG / 4, -JL, JL * 2, 48); }); }

        // ---------- preparacao ----------
        Tri[] T; TriS[] TS; No[] nos; Inst[] inst; int topo;
        public Func<bool> Parar; volatile bool parou; public bool Parou { get { if (!parou && Parar != null && Parar()) parou = true; return parou; } }   // teste parado no meio da montagem: desiste logo (e nao volta atras)
        public void Preparar()
        {
            Parallel.Invoke(delegate { Ceu(); }, delegate { Montagem(); Parallel.ForEach(malhas, delegate(Malha m) { if (!Parou) Montar(m); }); if (!Parou) Juntar(); });
            Camera();
        }
        void Juntar()
        {
            int nt = 0, nn = 0; foreach (Malha m in malhas) { m.iniT = nt; m.iniN = nn; nt += m.n; nn += m.nNo; }
            int ni = im.Count; T = new Tri[nt]; TS = new TriS[nt]; nos = new No[nn + ni + 2]; Cx[] b = new Cx[ni]; Inst[] l = new Inst[ni];
            foreach (Malha m in malhas)
            {
                Array.Copy(m.t, 0, T, m.iniT, m.n); Array.Copy(m.s, 0, TS, m.iniT, m.n);
                for (int i = 0; i < m.nNo; i++) { No q = m.no[i]; q.f0 = q.f0 >= 0 ? q.f0 + m.iniN : ~(~q.f0 + m.iniT * 4); q.f1 = q.f1 >= 0 ? q.f1 + m.iniN : ~(~q.f1 + m.iniT * 4); nos[m.iniN + i] = q; }
                m.raiz = m.raiz >= 0 ? m.raiz + m.iniN : ~(~m.raiz + m.iniT * 4); m.t = null; m.s = null; m.no = null;
            }
            for (int i = 0; i < ni; i++)
            {
                InstM q = im[i]; V3 r0 = V3.Cross(q.Y, q.Z), r1 = V3.Cross(q.Z, q.X), r2 = V3.Cross(q.X, q.Y); float d = 1 / V3.Dot(q.X, r0); r0 = r0 * d; r1 = r1 * d; r2 = r2 * d;
                Inst I = new Inst(); I.m0 = r0.x; I.m1 = r0.y; I.m2 = r0.z; I.m3 = -V3.Dot(r0, q.P); I.m4 = r1.x; I.m5 = r1.y; I.m6 = r1.z; I.m7 = -V3.Dot(r1, q.P); I.m8 = r2.x; I.m9 = r2.y; I.m10 = r2.z; I.m11 = -V3.Dot(r2, q.P); I.raiz = q.m.raiz; I.tom = q.tom; I.poca = q.poca ? 1 : 0; l[i] = I;
                V3 lo = new V3(1e30f, 1e30f, 1e30f), hi = -lo; for (int k = 0; k < 8; k++) { V3 p = q.P + q.X * ((k & 1) != 0 ? q.m.hi.x : q.m.lo.x) + q.Y * ((k & 2) != 0 ? q.m.hi.y : q.m.lo.y) + q.Z * ((k & 4) != 0 ? q.m.hi.z : q.m.lo.z); lo = Min(lo, p); hi = Max(hi, p); } b[i].lo = lo; b[i].hi = hi; b[i].c = (lo + hi) * 0.5f; b[i].id = i;
            }
            NoB[] nb = new NoB[2 * ni + 2]; Dividir(nb, 0, b, 0, ni, 1); inst = new Inst[ni]; for (int i = 0; i < ni; i++) inst[i] = l[b[i].id]; No[] tp = new No[ni + 1]; int nx = 0; topo = Juntar(nb, 0, tp, ref nx, 0, nn); Array.Copy(tp, 0, nos, nn, nx); im = null; malhas = null;
        }

        // ---------- raio ----------
        struct Hit { public float t, u, v; public int prim, ins; }
        // o que cada thread usa: ponteiros para a cena (fixos na memoria durante o render), pilhas e o sorteio dela
        internal struct Ctx { public Tri* t; public TriS* s; public No* n; public Inst* i; public float* ceu, jan; public int* p1, p2; public int* d1, d2; public float* w; public int topo; public long raios; public Pcg r; public uint* sob; public uint sem; public int am, mask; public V3 cor, nor; }

        static bool NaMalha(Ctx* c, int cur, float ox, float oy, float oz, float dx, float dy, float dz, float tmin, Hit* h, bool sombra)
        {
            float ix = 1f / (dx < 1e-9f && dx > -1e-9f ? 1e-9f : dx), iy = 1f / (dy < 1e-9f && dy > -1e-9f ? 1e-9f : dy), iz = 1f / (dz < 1e-9f && dz > -1e-9f ? 1e-9f : dz);
            long nx = ix >= 0 ? 0 : 3, fx = 3 - nx, ny = iy >= 0 ? 1 : 4, fy = 5 - ny, nz = iz >= 0 ? 2 : 5, fz = 7 - nz; int sp = 0; float* w = c->w; int* wi = (int*)w; int* st = c->p2; int* sd = c->d2; float tmf = h->t; long tm = *(int*)&h->t; bool achou = false; No* nos = c->n;
            for (;;)
            {
                if (cur >= 0)
                {
                    // as duas caixas de uma vez, sem desvios: um 'if' que o processador nao consegue prever custa mais que a conta inteira. Para numeros
                    // positivos, comparar os bits como inteiros da a mesma ordem; entrada negativa vira 0 e saida negativa = caixa atras do raio
                    float* b = (float*)(nos + cur); w[0] = (b[nx] - ox) * ix; w[1] = (b[ny] - oy) * iy; w[2] = (b[nz] - oz) * iz; w[3] = (b[fx] - ox) * ix; w[4] = (b[fy] - oy) * iy; w[5] = (b[fz] - oz) * iz;
                    w[6] = (b[nx + 6] - ox) * ix; w[7] = (b[ny + 6] - oy) * iy; w[8] = (b[nz + 6] - oz) * iz; w[9] = (b[fx + 6] - ox) * ix; w[10] = (b[fy + 6] - oy) * iy; w[11] = (b[fz + 6] - oz) * iz;
                    long a = wi[0], q = wi[1], e = wi[3], a2 = wi[6], e2 = wi[9], df = a - q; a -= df & (df >> 63); q = wi[2]; df = a - q; a -= df & (df >> 63); a &= ~(a >> 63); q = wi[4]; df = e - q; e = q + (df & (df >> 63)); q = wi[5]; df = e - q; e = q + (df & (df >> 63));
                    q = wi[7]; df = a2 - q; a2 -= df & (df >> 63); q = wi[8]; df = a2 - q; a2 -= df & (df >> 63); a2 &= ~(a2 >> 63); q = wi[10]; df = e2 - q; e2 = q + (df & (df >> 63)); q = wi[11]; df = e2 - q; e2 = q + (df & (df >> 63));
                    int* f = (int*)(b + 12); long bate = (((a - e - 1) & (a - tm)) >> 63 & 1) | (((a2 - e2 - 1) & (a2 - tm)) >> 63 & 2);
                    if (bate == 3) { long perto = (a2 - a) >> 63 & 1; st[sp] = f[1 - perto]; sd[sp++] = (int)(perto == 0 ? a2 : a); cur = f[perto]; continue; }
                    if (bate != 0) { cur = f[bate - 1]; continue; }
                }
                else
                {
                    int x = ~cur, i = x >> 2, fim = i + (x & 3);
                    for (; i < fim; i++)
                    {
                        Tri* t = c->t + i; int tipo = t->tipo; if (sombra && (tipo & 2) != 0) continue; float sx = ox - t->a.x, sy = oy - t->a.y, sz = oz - t->a.z;
                        if ((tipo & 1) != 0)
                        {
                            float r = t->e1.x, A = dx * dx + dy * dy + dz * dz, B = sx * dx + sy * dy + sz * dz, D = B * B - A * (sx * sx + sy * sy + sz * sz - r * r); if (D <= 0) continue; D = Sqrt(D); float q = (-B - D) / A; if (q < tmin) q = (-B + D) / A;
                            if (q > tmin && q < tmf) { tmf = q; h->t = q; tm = *(int*)&h->t; h->prim = i; h->u = 0; h->v = 0; achou = true; if (sombra) return true; } continue;
                        }
                        float ax = t->e1.x, ay = t->e1.y, az = t->e1.z, bx = t->e2.x, by = t->e2.y, bz = t->e2.z, px = dy * bz - dz * by, py = dz * bx - dx * bz, pz = dx * by - dy * bx, det = ax * px + ay * py + az * pz; if (det < 1e-14f && det > -1e-14f) continue;
                        float iv = 1f / det, u = (sx * px + sy * py + sz * pz) * iv; if (u < 0 || u > 1) continue; float qx = sy * az - sz * ay, qy = sz * ax - sx * az, qz = sx * ay - sy * ax, v = (dx * qx + dy * qy + dz * qz) * iv; if (v < 0 || u + v > 1) continue;
                        float tt = (bx * qx + by * qy + bz * qz) * iv; if (tt > tmin && tt < tmf) { tmf = tt; h->t = tt; tm = *(int*)&h->t; h->u = u; h->v = v; h->prim = i; achou = true; if (sombra) return true; }
                    }
                }
                do { if (sp == 0) return achou; cur = st[--sp]; } while (sd[sp] >= tm);
            }
        }
        static bool Raio(Ctx* c, V3 o, V3 d, float tmin, Hit* h, bool sombra)
        {
            c->raios++; float ox = o.x, oy = o.y, oz = o.z, dx = d.x, dy = d.y, dz = d.z, ix = 1f / (dx < 1e-9f && dx > -1e-9f ? 1e-9f : dx), iy = 1f / (dy < 1e-9f && dy > -1e-9f ? 1e-9f : dy), iz = 1f / (dz < 1e-9f && dz > -1e-9f ? 1e-9f : dz);
            long nx = ix >= 0 ? 0 : 3, fx = 3 - nx, ny = iy >= 0 ? 1 : 4, fy = 5 - ny, nz = iz >= 0 ? 2 : 5, fz = 7 - nz; int sp = 0, cur = c->topo; float* w = c->w; int* wi = (int*)w; int* st = c->p1; int* sd = c->d1; bool achou = false; No* nos = c->n;
            for (;;)
            {
                if (cur >= 0)
                {
                    long tm = *(int*)&h->t;
                    // as duas caixas de uma vez, sem desvios: um 'if' que o processador nao consegue prever custa mais que a conta inteira. Para numeros
                    // positivos, comparar os bits como inteiros da a mesma ordem; entrada negativa vira 0 e saida negativa = caixa atras do raio
                    float* b = (float*)(nos + cur); w[0] = (b[nx] - ox) * ix; w[1] = (b[ny] - oy) * iy; w[2] = (b[nz] - oz) * iz; w[3] = (b[fx] - ox) * ix; w[4] = (b[fy] - oy) * iy; w[5] = (b[fz] - oz) * iz;
                    w[6] = (b[nx + 6] - ox) * ix; w[7] = (b[ny + 6] - oy) * iy; w[8] = (b[nz + 6] - oz) * iz; w[9] = (b[fx + 6] - ox) * ix; w[10] = (b[fy + 6] - oy) * iy; w[11] = (b[fz + 6] - oz) * iz;
                    long a = wi[0], q = wi[1], e = wi[3], a2 = wi[6], e2 = wi[9], df = a - q; a -= df & (df >> 63); q = wi[2]; df = a - q; a -= df & (df >> 63); a &= ~(a >> 63); q = wi[4]; df = e - q; e = q + (df & (df >> 63)); q = wi[5]; df = e - q; e = q + (df & (df >> 63));
                    q = wi[7]; df = a2 - q; a2 -= df & (df >> 63); q = wi[8]; df = a2 - q; a2 -= df & (df >> 63); a2 &= ~(a2 >> 63); q = wi[10]; df = e2 - q; e2 = q + (df & (df >> 63)); q = wi[11]; df = e2 - q; e2 = q + (df & (df >> 63));
                    int* f = (int*)(b + 12); long bate = (((a - e - 1) & (a - tm)) >> 63 & 1) | (((a2 - e2 - 1) & (a2 - tm)) >> 63 & 2);
                    if (bate == 3) { long perto = (a2 - a) >> 63 & 1; st[sp] = f[1 - perto]; sd[sp++] = (int)(perto == 0 ? a2 : a); cur = f[perto]; continue; }
                    if (bate != 0) { cur = f[bate - 1]; continue; }
                }
                else
                {
                    int i = ~cur >> 2; Inst* I = c->i + i;
                    if (NaMalha(c, I->raiz, I->m0 * ox + I->m1 * oy + I->m2 * oz + I->m3, I->m4 * ox + I->m5 * oy + I->m6 * oz + I->m7, I->m8 * ox + I->m9 * oy + I->m10 * oz + I->m11, I->m0 * dx + I->m1 * dy + I->m2 * dz, I->m4 * dx + I->m5 * dy + I->m6 * dz, I->m8 * dx + I->m9 * dy + I->m10 * dz, tmin, h, sombra)) { h->ins = i; achou = true; if (sombra) return true; }
                }
                do { if (sp == 0) return achou; cur = st[--sp]; } while (sd[sp] >= *(int*)&h->t);
            }
        }
        static bool Sombra(Ctx* c, V3 o, V3 d) { Hit h; h.t = 1e29f; h.u = h.v = 0; h.prim = h.ins = 0; return Raio(c, o, d, 1e-3f, &h, true); }

        // ---------- amostras bem espalhadas ----------
        // Em vez de sorteio puro, os pares de numeros de cada ponto da imagem vem de uma sequencia (0,2) de Sobol embaralhada (Owen): cobrem o
        // espaco por igual, sem buracos nem montes, e o granulado cai bem mais depressa. A quantidade de amostras tem de ser potencia de 2
        public const int Amostras = 128;   // por ponto da imagem
        const int PAR = 24;
        static readonly uint[] sobol = Tabela();
        static uint Virar(uint x) { unchecked { x = (x >> 16) | (x << 16); x = ((x & 0xFF00FF00u) >> 8) | ((x & 0x00FF00FFu) << 8); x = ((x & 0xF0F0F0F0u) >> 4) | ((x & 0x0F0F0F0Fu) << 4); x = ((x & 0xCCCCCCCCu) >> 2) | ((x & 0x33333333u) << 2); return ((x & 0xAAAAAAAAu) >> 1) | ((x & 0x55555555u) << 1); } }
        static uint[] Tabela() { uint[] t = new uint[1024]; for (uint i = 0; i < 1024; i++) { uint r = 0, v = 1u << 31, k = i; for (; k != 0; k >>= 1, v ^= v >> 1) if ((k & 1) != 0) r ^= v; t[i] = Virar(r); } return t; }
        static uint Emb(uint h) { unchecked { h ^= h >> 16; h *= 0x7FEB352Du; h ^= h >> 15; h *= 0x846CA68Bu; h ^= h >> 16; return h; } }
        static uint Owen(uint x, uint sem) { unchecked { x += sem; x ^= x * 0x6C50B47Cu; x ^= x * 0xB82F1E52u; x ^= x * 0xC7AFE638u; x ^= x * 0x8D22F6E6u; return Virar(x); } }
        static void Par(Ctx* c, int d, out float a, out float b)
        {
            if (d >= PAR) { a = c->r.F(); b = c->r.F(); return; }
            unchecked { uint h = Emb(c->sem + (uint)d * 0x9E3779B9u), m = (uint)c->mask, i = (((uint)c->am ^ h) * ((h >> 10) | 1) ^ (h >> 20)) & m; i ^= i >> 3; i = i * 0x2D51u & m; a = (Owen(i, Emb(h ^ 0x51633E2Du)) >> 8) * (1f / 16777216f); b = (Owen(c->sob[i], Emb(h ^ 0x68BC21EBu)) >> 8) * (1f / 16777216f); }
        }

        // ---------- luz e materiais ----------
        static V3 Ambiente(Ctx* c, V3 d, bool sol)
        {
            float el = (float)Math.Asin(Clamp(d.y, 0.0015f, 1)), az = (float)Math.Atan2(d.x, d.z), jy = el / (PI / 2) * (JG / 4) - 0.5f, jx = az / (2 * PI) * JG - 0.5f + JL; float* m; int w, x, y, x1, y1; float u, v;
            if (jy < JH - 1.01f && jx >= 0 && jx < JL * 2 - 1.01f) { if (jy < 0) jy = 0; m = c->jan; w = JL * 2; x = (int)jx; y = (int)jy; u = jx - x; v = jy - y; x1 = x + 1; y1 = y + 1; }
            else { if (az < 0) az += 2 * PI; float fx = az / (2 * PI) * CW - 0.5f + CW, fy = el / (PI / 2) * CH - 0.5f; if (fy < 0) fy = 0; m = c->ceu; w = CW; x = (int)fx; y = (int)fy; u = fx - x; v = fy - y; x1 = (x + 1) % CW; x %= CW; y1 = y + 1 < CH ? y + 1 : y; }
            float* a = m + (y * w + x) * 3, b = m + (y * w + x1) * 3, e = m + (y1 * w + x) * 3, f = m + (y1 * w + x1) * 3; float k0 = (1 - u) * (1 - v), k1 = u * (1 - v), k2 = (1 - u) * v, k3 = u * v;
            V3 r = new V3(a[0] * k0 + b[0] * k1 + e[0] * k2 + f[0] * k3, a[1] * k0 + b[1] * k1 + e[1] * k2 + f[1] * k3, a[2] * k0 + b[2] * k1 + e[2] * k2 + f[2] * k3); if (d.y < 0) r = r * new V3(0.21f, 0.27f, 0.15f);
            if (sol && V3.Dot(d, SolD) > CosSol) r = r + SolE * (1 / (PI * SolR * SolR)); return r;
        }
        // cor refletida (R), luz que atravessa a folha (Tt), brilho (f0) e rugosidade (al)
        static void Material(int m, float t, int rnd, float tom, V3 P, out V3 R, out V3 Tt, out float f0, out float al)
        {
            float q = rnd / 255f; Tt = new V3(); f0 = 0; al = 0.4f;
            switch (m)
            {
                case Grama:
                    {
                        float w = Fbm(P.x * 0.30f + 40, 0, P.z * 0.30f + 12, 3); V3 b = Mix(new V3(0.080f, 0.185f, 0.022f), new V3(0.165f, 0.235f, 0.034f), Clamp(q * 0.75f + (w - 0.5f) * 1.5f + tom * 0.3f, 0, 1)), c = Mix(new V3(0.030f, 0.062f, 0.010f), b, (float)Math.Pow(t, 0.7f));
                        if (rnd >= 240) c = Mix(new V3(0.16f, 0.12f, 0.05f), new V3(0.42f, 0.33f, 0.15f), t); else if (t > 0.8f && (rnd & 7) == 3) c = Mix(c, new V3(0.36f, 0.27f, 0.11f), (t - 0.8f) * 4);
                        R = c; Tt = new V3(c.x * 0.95f, c.y * 0.90f, c.z * 0.45f); f0 = 0.06f; al = 0.15f; break;   // molhada: mais brilho
                    }
                case Folha: R = Mix(new V3(0.032f, 0.078f, 0.012f), new V3(0.085f, 0.140f, 0.022f), Clamp(q * 0.8f + tom * 0.5f + 0.1f, 0, 1)); Tt = new V3(R.x * 1.1f, R.y * 1.05f, R.z * 0.5f); f0 = 0.04f; al = 0.3f; break;
                case Casca: R = new V3(0.11f, 0.080f, 0.055f) * (0.45f + Fbm(P.x * 6, P.y * 1.5f, P.z * 6, 4)); break;
                case Terra: R = new V3(0.060f, 0.043f, 0.026f) * ((0.5f + Fbm(P.x * 9, 0, P.z * 9, 4)) * 0.6f); break;
                default: { float g = Fbm(P.x * 0.5f, 0, P.z * 0.5f, 5), w = Fbm(P.x * 0.08f + 40, 0, P.z * 0.08f + 12, 3); R = Mix(new V3(0.050f, 0.108f, 0.016f), new V3(0.095f, 0.135f, 0.022f), Clamp(w * 1.6f - 0.3f, 0, 1)) * (0.55f + 0.7f * g); break; }
            }
        }
        // ondulacao minima do ouro polido e manchas leves de brilho
        static V3 Polido(V3 n, out float al) { float g = Fbm(n.x * 5 + 3, n.y * 5, n.z * 5, 3), g2 = Fbm(n.x * 5, n.y * 5 + 9, n.z * 5, 3); al = Rug * (0.7f + 0.9f * Fbm(n.x * 9, n.y * 9, n.z * 9, 4)); return (n + new V3(g - 0.5f, g2 - 0.5f, g - g2) * 0.006f).Norm(); }
        static void Eixos(V3 n, out V3 u, out V3 w) { u = V3.Cross(n.y < 0.99f && n.y > -0.99f ? new V3(0, 1, 0) : new V3(1, 0, 0), n).Norm(); w = V3.Cross(n, u); }
        static V3 ParaMundo(V3 n, float x, float y, float z) { V3 u, w; Eixos(n, out u, out w); return u * x + n * y + w * z; }
        static V3 ParaLocal(V3 n, V3 d) { V3 u, w; Eixos(n, out u, out w); return new V3(V3.Dot(d, u), V3.Dot(d, n), V3.Dot(d, w)); }
        static float G1(float c, float a) { float a2 = a * a; return 2 * c / (c + Sqrt(a2 + (1 - a2) * c * c)); }
        static V3 Micro(V3 v, float a, float r0, float r1)   // normal das microfacetas visiveis (GGX)
        {
            V3 vh = new V3(a * v.x, v.y, a * v.z).Norm(); float l2 = vh.x * vh.x + vh.z * vh.z; V3 t1 = l2 > 1e-8f ? new V3(-vh.z, 0, vh.x) * (1 / Sqrt(l2)) : new V3(1, 0, 0), t2 = V3.Cross(t1, vh); float q = Sqrt(r0), p = 2 * PI * r1, x = q * (float)Math.Cos(p), y = q * (float)Math.Sin(p), s = 0.5f * (1 + vh.y);
            y = (1 - s) * Sqrt(Math.Max(0, 1 - x * x)) + s * y; V3 n = t1 * x + t2 * y + vh * Sqrt(Math.Max(0, 1 - x * x - y * y)); return new V3(a * n.x, Math.Max(1e-6f, n.y), a * n.z).Norm();
        }
        static readonly V3 SolU, SolW; static Cena() { Eixos(SolD, out SolU, out SolW); }
        static V3 PontoSol(float r0, float r1) { float a = 2 * PI * r0, q = Sqrt(r1) * SolR; return (SolD + (SolU * (q * (float)Math.Cos(a)) + SolW * (q * (float)Math.Sin(a)))).Norm(); }
        static V3 Fresnel(V3 f, float c) { float k = Pow5(1 - Clamp(c, 0, 1)); return f + (new V3(1, 1, 1) - f) * k; }
        static float NevOD(V3 o, V3 d, float t) { float a = Exp(-(o.y > 0 ? o.y : 0) / NevH), k = d.y / NevH, kt = k * t; return Nevoa * a * (kt < 1e-3f && kt > -1e-3f ? t : (1 - Exp(-kt)) / k); }

        // ---------- caminho da luz ----------
        static V3 Luz(Ctx* c, V3 o, V3 d)
        {
            V3 L = new V3(), Tp = new V3(1, 1, 1); V3 am = new V3(1, 1, 1); bool espelho = true, sol = true, direto = true, guia = false; float reg = 0; Hit h; c->cor = new V3(); c->nor = new V3();
            for (int dep = 0; dep < 9; dep++)
            {
                int dp = 2 + dep * 5; h.t = 1e29f; h.u = h.v = 0; h.prim = h.ins = 0; bool bate = Raio(c, o, d, 1e-3f, &h, false);
                if (espelho && direto)
                {
                    // nevoa: um ponto sorteado no caminho, iluminado pelo sol (faz os raios de luz entre as arvores) e pelo ceu
                    float tm = h.t < 160 ? h.t : 160, od = NevOD(o, d, tm), se = Math.Max(Nevoa * Exp(-(o.y > 0 ? o.y : 0) / NevH), 1e-5f) + 0.012f, mx = 1 - Exp(-se * tm), u, ts, pdf; Par(c, dp, out u, out ts); ts = -(float)Math.Log(1 - u * mx) / se; pdf = se * Exp(-se * ts) / mx; V3 p = o + d * ts;
                    float sg = Nevoa * Exp(-(p.y > 0 ? p.y : 0) / NevH), tr = Exp(-NevOD(o, d, ts)); float s0, s1; Par(c, dp + 1, out s0, out s1); V3 ls = PontoSol(s0, s1); float k = 1 + NevG * NevG - 2 * NevG * V3.Dot(d, ls), fase = (1 - NevG * NevG) / (4 * PI * k * Sqrt(k)); V3 luz = CeuAmb * 0.8f; if (!Sombra(c, p, ls)) luz = luz + SolE * fase; L = L + Tp * luz * NevCor * (sg * tr / pdf); Tp = Tp * Exp(-od);
                }
                if (!bate) { V3 a = Ambiente(c, d, sol); if (!espelho) { float m = a.Lum; if (m > 12) a = a * (12 / m); } L = L + Tp * a; if (!guia) c->cor = am * 0.08f; break; }
                Inst* I = c->i + h.ins; Tri* t = c->t + h.prim; TriS* s = c->s + h.prim; V3 P = o + d * h.t, n; float tt = 0;
                if ((t->tipo & 1) != 0) n = new V3(I->m0 * P.x + I->m1 * P.y + I->m2 * P.z + I->m3, I->m4 * P.x + I->m5 * P.y + I->m6 * P.z + I->m7, I->m8 * P.x + I->m9 * P.y + I->m10 * P.z + I->m11) - t->a; else { float w = 1 - h.u - h.v; n = s->n0 * w + s->n1 * h.u + s->n2 * h.v; tt = s->t0 * w + s->t1 * h.u + s->t2 * h.v; }
                n = new V3(I->m0 * n.x + I->m4 * n.y + I->m8 * n.z, I->m1 * n.x + I->m5 * n.y + I->m9 * n.z, I->m2 * n.x + I->m6 * n.y + I->m10 * n.z).Norm(); int mt = s->mat;
                if (mt == Agua)
                {
                    bool poca = I->poca != 0, dentro = V3.Dot(n, d) > 0; V3 nn = dentro ? -n : n; float eta = dentro ? 1.33f : 1 / 1.33f;
                    if (poca) { float x = P.x * 3.1f, z = P.z * 5.2f, a = Fbm(x, 0, z, 3), b = Fbm(x + 0.03f, 0, z, 3), e = Fbm(x, 0, z + 0.05f, 3); nn = new V3((a - b) * 0.16f, 1, (a - e) * 0.16f).Norm(); dentro = false; eta = 1 / 1.33f; }   // ondinhas
                    float co = -V3.Dot(nn, d), k = 1 - eta * eta * (1 - co * co), F = 1; if (k > 0) F = 0.02f + 0.98f * Pow5(1 - Clamp(dentro ? Sqrt(k) : co, 0, 1));
                    float qa, qb; Par(c, dp + 4, out qa, out qb); if (qa < F) { d = (d + nn * (2 * co)).Norm(); o = P + nn * 2e-3f; } else { d = (d * eta + nn * (eta * co - Sqrt(k))).Norm(); o = P - nn * 2e-3f; } sol = poca || reg == 0; direto = false; if (dep > 5) break; continue;
                }
                V3 ls2; float nl, r0, r1;
                if (mt == Ouro)
                {
                    float al; V3 g0 = n; n = Polido(n, out al); if (V3.Dot(n, d) > -0.02f) n = (n + g0 * 0.3f).Norm(); if (V3.Dot(n, d) > -0.01f) n = g0; if (al < reg) al = reg; am = am * F0; V3 vl = ParaLocal(n, -d); if (vl.y < 1e-3f) vl.y = 1e-3f;
                    Par(c, dp + 2, out r0, out r1); ls2 = PontoSol(r0, r1); nl = V3.Dot(n, ls2);
                    if (nl > 0) { V3 hv = (ls2 - d).Norm(); float nh = V3.Dot(n, hv), a2 = al * al, q = nh * nh * (a2 - 1) + 1, D = a2 / (PI * q * q); if (D > 1e-4f && !Sombra(c, P + g0 * 2e-3f, ls2)) { V3 b = Fresnel(F0, V3.Dot(hv, ls2)) * SolE * (D * G1(vl.y, al) * G1(nl, al) / (4 * vl.y)); float mm = b.Lum, lim = espelho ? 60 : 4; if (mm > lim) b = b * (lim / mm); L = L + Tp * b; } }
                    Par(c, dp + 3, out r0, out r1); V3 hl = Micro(vl, al, r0, r1); float ch = V3.Dot(vl, hl); V3 ll = hl * (2 * ch) - vl; if (ll.y <= 0) break; Tp = Tp * (Fresnel(F0, ch) * G1(ll.y, al)); d = ParaMundo(n, ll.x, ll.y, ll.z).Norm(); if (V3.Dot(d, g0) < 0.001f) break; o = P + g0 * 2e-3f; sol = false; continue;
                }
                V3 R, Tt; float f0, rug; Material(mt, tt, s->rnd, I->tom, P, out R, out Tt, out f0, out rug); if (V3.Dot(n, d) > 0) n = -n; if (!guia) { guia = true; c->cor = am * (R + Tt * 0.5f); c->nor = n; }
                // luz do sol neste ponto (pela frente ou atravessando a folha)
                float u0, u1; Par(c, dp + 2, out u0, out u1); ls2 = PontoSol(u0, u1); nl = V3.Dot(n, ls2);
                if (!Sombra(c, P + ls2 * 1e-3f, ls2))
                {
                    V3 b = (nl > 0 ? R : Tt) * ((nl > 0 ? nl : -nl) / PI); if (nl > 0 && f0 > 0) { V3 hv = (ls2 - d).Norm(); float a2 = rug * rug, nh = V3.Dot(n, hv), w = nh * nh * (a2 - 1) + 1, D = a2 / (PI * w * w), nv1 = Math.Max(-V3.Dot(n, d), 0.02f), F = f0 + (1 - f0) * Pow5(1 - Math.Max(V3.Dot(hv, ls2), 0)), v = D * F * G1(nv1, rug) * G1(nl, rug) / (4 * nv1); b = b + new V3(v, v, v); }
                    b = b * SolE; float q = b.Lum, lim = dep > 1 ? 6 : 40; if (q > lim) b = b * (lim / q); L = L + Tp * b;
                }
                // proximo raio: brilho, luz espalhada ou luz que atravessa
                float nv = Math.Max(-V3.Dot(n, d), 0.02f), Fr = f0 > 0 ? f0 + (1 - f0) * Pow5(1 - nv) * (1 - rug) : 0; espelho = false; direto = false; sol = false; float e0, e1; Par(c, dp + 4, out e0, out e1); Par(c, dp + 3, out r0, out r1);
                if (e0 < Fr) { V3 vl = ParaLocal(n, -d); if (vl.y < 1e-3f) vl.y = 1e-3f; V3 hl = Micro(vl, rug, r0, r1); float ch = V3.Dot(vl, hl); V3 ll = hl * (2 * ch) - vl; if (ll.y <= 0) break; Tp = Tp * G1(ll.y, rug); d = ParaMundo(n, ll.x, ll.y, ll.z).Norm(); }
                else
                {
                    float a = R.Max, b = Tt.Max, p = a / (a + b + 1e-9f); bool frente = e1 < p; Tp = frente ? Tp * (R * (1 / p)) : Tp * (Tt * (1 / (1 - p)));
                    float an = 2 * PI * r0, sr = Sqrt(r1); d = ParaMundo(frente ? n : -n, sr * (float)Math.Cos(an), Sqrt(1 - r1), sr * (float)Math.Sin(an)).Norm();
                }
                o = P + d * 1e-3f; reg = 0.35f; if (dep > 2) { float q = Clamp(Tp.Max * 1.6f, 0.05f, 0.95f); if (c->r.F() > q) break; Tp = Tp * (1 / q); }
            }
            if (!(L.x + L.y + L.z < 1e6f)) L = new V3(); return L;
        }

        // ---------- camera ----------
        V3 cF, cR, cU; float foco, tan;
        void Camera() { cF = (Alvo - Cam).Norm(); cR = V3.Cross(new V3(0, 1, 0), cF).Norm(); cU = V3.Cross(cF, cR); foco = (sph - Cam).Len - 0.75f; tan = (float)Math.Tan(Fov * PI / 360); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)] static float Fr1(float x) { return x - (int)x; }
        // media de 'n' amostras de um ponto da imagem (W x H), em duas metades (a diferenca entre elas mede o granulado), mais a cor e a
        // direcao do que se ve ali (direto, no reflexo do ouro ou atraves da agua): 12 numeros por ponto
        void Ponto(Ctx* c, int x, int y, int W, int H, int n, float* s)
        {
            c->r = new Pcg((ulong)(y * W + x), 1243); c->sem = Emb((uint)(y * W + x)); c->mask = n - 1; V3 ma = new V3(), mb = ma, co = ma, no = ma;
            for (int i = 0; i < n; i++)
            {
                float j0, j1, j2, j3; c->am = i; Par(c, 0, out j0, out j1); Par(c, 1, out j2, out j3); float u = ((x + j0) / W * 2 - 1) * tan, v = (1 - (y + j1) / H * 2) * tan; V3 d = cF + cR * u + cU * v, pf = Cam + d * foco; float q = Sqrt(j2) * Lente, p = 2 * PI * j3; V3 o = Cam + cR * (q * (float)Math.Cos(p)) + cU * (q * (float)Math.Sin(p)); V3 L = Luz(c, o, (pf - o).Norm()); float m = L.Lum * Expo; if (m > 30) L = L * (30 / m); if ((i & 1) == 0) ma = ma + L; else mb = mb + L; co = co + c->cor; no = no + c->nor;
            }
            float k = 1f / n; ma = ma * (2 * k * Expo); mb = mb * (2 * k * Expo); co = co * k; no = no * k; s[0] = ma.x; s[1] = ma.y; s[2] = ma.z; s[3] = mb.x; s[4] = mb.y; s[5] = mb.z; s[6] = co.x; s[7] = co.y; s[8] = co.z; s[9] = no.x; s[10] = no.y; s[11] = no.z;
        }
        // curva de tons (ACES, ajuste de S. Hill) e sRGB
        static float Tom(float v) { return (v * (v + 0.0245786f) - 0.000090537f) / (v * (0.983729f * v + 0.4329510f) + 0.238081f); }
        static int Byte(float v) { v = Clamp(v, 0, 1); v = v <= 0.0031308f ? 12.92f * v : 1.055f * (float)Math.Pow(v, 1 / 2.4) - 0.055f; return (int)(v * 255 + 0.5f); }
        public static int Cor(float r, float g, float b)
        {
            r *= 1.6f; g *= 1.6f; b *= 1.6f; float x = Tom(0.59719f * r + 0.35458f * g + 0.04823f * b), y = Tom(0.07600f * r + 0.90834f * g + 0.01566f * b), z = Tom(0.02840f * r + 0.13383f * g + 0.83777f * b);
            return unchecked((int)0xFF000000) | (Byte(1.60475f * x - 0.53108f * y - 0.07367f * z) << 16) | (Byte(-0.10208f * x + 1.10813f * y - 0.00605f * z) << 8) | Byte(-0.00327f * x - 0.07276f * y + 1.07602f * z);
        }

        // ---------- uso pelo teste ----------
        public const int NC = 12;   // numeros guardados por ponto da imagem (ver Ponto)
        // cada thread recebe um: renderiza pontos e confere as contas do processador
        public class Pincel
        {
            internal Ctx* c; internal Cena n;
            public long Raios { get { return c->raios; } }
            // renderiza um ponto (guarda os numeros em 'b') e devolve a cor dele
            public int Ponto(float[] b, int x, int y, int W, int H, int amostras) { fixed (float* s = &b[(y * W + x) * NC]) { n.Ponto(c, x, y, W, H, amostras, s); return Cor((s[0] + s[3]) * 0.5f, (s[1] + s[4]) * 0.5f, (s[2] + s[5]) * 0.5f); } }
            // 1024 caminhos FIXOS da cena inteira: o mesmo processador tem de chegar sempre aos mesmos bits
            public long Conferir()
            {
                long h = 17; c->r = new Pcg(20261222, 1); c->mask = 127;
                for (int i = 0; i < 1024; i++) { c->am = i & 127; c->sem = Emb((uint)i * 7919u); float u = ((i & 31) + 0.5f) / 16 - 1, v = 1 - ((i >> 5) + 0.5f) / 16; V3 L = Luz(c, Cam, (n.cF + n.cR * (u * n.tan) + n.cU * (v * n.tan)).Norm()); unchecked { h = h * 31 + *(int*)&L.x; h = h * 31 + *(int*)&L.y; h = h * 31 + *(int*)&L.z; } }
                return h;
            }
        }
        // chama 'f' com a cena presa na memoria: os ponteiros valem ate 'f' voltar
        public void Usar(Action<Pincel> f)
        {
            int* p = stackalloc int[256]; float* q = stackalloc float[16];
            fixed (Tri* a = T) fixed (TriS* b = TS) fixed (No* n = nos) fixed (Inst* i = inst) fixed (float* e = ceu) fixed (float* j = jan) fixed (uint* so = sobol)
            {
                Ctx c = new Ctx(); c.t = a; c.s = b; c.n = n; c.i = i; c.ceu = e; c.jan = j; c.p1 = p; c.p2 = p + 64; c.d1 = p + 128; c.d2 = p + 192; c.w = q; c.topo = topo; c.sob = so;
                Pincel k = new Pincel(); k.c = &c; k.n = this; f(k);
            }
        }

        // ---------- granulado ----------
        // Depois do render. Cada ponto e trocado pela media dos vizinhos que mostram a MESMA coisa: a comparacao desconta o granulado medido entre as
        // duas metades das amostras, e a cor e a direcao do que se ve ali impedem misturar uma folha com outra. Onde ha detalhe, nada muda.
        // Os pesos de uma metade sao aplicados na outra, para o granulado nao escolher os proprios vizinhos
        public static void Limpar(float[] buf, int W, int H, int x0, int y0, int w, int h, int[] pix)
        {
            const int R = 4, F = 2, M = R + F; const float K2 = 0.45f * 0.45f; int lw = w + 2 * M, lh = h + 2 * M, bw = w + 2 * F, bh = h + 2 * F;
            float[] av = new float[lw * lh * 3], a1 = new float[bw * bh], a2 = new float[bw * bh], tm = new float[bw * bh], so = new float[w * h * 8];
            fixed (float* D = buf) fixed (float* V = av) fixed (float* d1 = a1) fixed (float* d2 = a2) fixed (float* tp = tm) fixed (float* O = so)
            {
                // granulado de cada metade (diferenca ao quadrado), media de 5x5
                for (int y = 0; y < lh; y++) for (int x = 0; x < lw; x++)
                {
                    int gx = x0 - M + x, gy = y0 - M + y; if (gx < 0 || gy < 0 || gx >= W || gy >= H) continue; float s0 = 0, s1 = 0, s2 = 0; int n = 0;
                    for (int j = Math.Max(0, gy - 2); j <= gy + 2 && j < H; j++) for (int i = Math.Max(0, gx - 2); i <= gx + 2 && i < W; i++) { float* q = D + (j * W + i) * NC; float e = q[0] - q[3]; s0 += e * e; e = q[1] - q[4]; s1 += e * e; e = q[2] - q[5]; s2 += e * e; n++; }
                    float k = 0.5f / n; float* v = V + (y * lw + x) * 3; v[0] = s0 * k; v[1] = s1 * k; v[2] = s2 * k;
                }
                for (int dy = -R; dy <= R; dy++) for (int dx = -R; dx <= R; dx++)
                {
                    for (int y = 0; y < bh; y++) for (int x = 0; x < bw; x++)
                    {
                        int k = y * bw + x, gx = x0 - F + x, gy = y0 - F + y; if (gx < 0 || gy < 0 || gx >= W || gy >= H) { d1[k] = d2[k] = -1; continue; } if (gx + dx < 0 || gy + dy < 0 || gx + dx >= W || gy + dy >= H) { d1[k] = d2[k] = 1000; continue; }   // -1 = fora da imagem
                        float* p = D + (gy * W + gx) * NC, q = p + (dy * W + dx) * NC, vp = V + ((y + R) * lw + x + R) * 3, vq = vp + (dy * lw + dx) * 3; float sa = 0, sb = 0;
                        for (int c = 0; c < 3; c++) { float va = vp[c], vb = vq[c], z = va + (va < vb ? va : vb), g = 1 / (1e-8f + K2 * (va + vb)), e = p[c] - q[c], f = p[c + 3] - q[c + 3]; sa += (e * e - z) * g; sb += (f * f - z) * g; }
                        sa *= 1 / 3f; sb *= 1 / 3f; d1[k] = sa > 1000 ? 1000 : sa; d2[k] = sb > 1000 ? 1000 : sb;
                    }
                    Media(d1, tp, bw, bh, F, w, h); Media(d2, tp, bw, bh, F, w, h);
                    for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                    {
                        int gx = x0 + x, gy = y0 + y; if (gx + dx < 0 || gy + dy < 0 || gx + dx >= W || gy + dy >= H) continue; int k = (y + F) * bw + x + F; float* p = D + (gy * W + gx) * NC, q = p + (dy * W + dx) * NC; float e0 = p[6] - q[6], e1 = p[7] - q[7], e2 = p[8] - q[8], n0 = p[9] - q[9], n1 = p[10] - q[10], n2 = p[11] - q[11];
                        float g = 400 * (e0 * e0 + e1 * e1 + e2 * e2), gn = 20 * (n0 * n0 + n1 * n1 + n2 * n2); if (gn > g) g = gn; if (g > 8) continue; float* o = O + (y * w + x) * 8; float e = d2[k] > g ? d2[k] : g; if (e <= 8) { e = Exp(-e); o[0] += e * q[0]; o[1] += e * q[1]; o[2] += e * q[2]; o[3] += e; } e = d1[k] > g ? d1[k] : g; if (e <= 8) { e = Exp(-e); o[4] += e * q[3]; o[5] += e * q[4]; o[6] += e * q[5]; o[7] += e; }
                    }
                }
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { float* o = O + (y * w + x) * 8; float a = 0.5f / o[3], b = 0.5f / o[7]; pix[(y0 + y) * W + x0 + x] = Cor(o[0] * a + o[4] * b, o[1] * a + o[5] * b, o[2] * a + o[6] * b); }
            }
        }
        // media de 5x5 (F = 2) so com os pontos de dentro da imagem
        static void Media(float* d, float* t, int bw, int bh, int F, int w, int h)
        {
            for (int y = 0; y < bh; y++) for (int x = F; x < w + F; x++) { float s = 0; int n = 0; float* p = d + y * bw + x - F; for (int i = 0; i <= 2 * F; i++) if (p[i] != -1) { s += p[i]; n++; } t[y * bw + x] = n > 0 ? s / n : -1e9f; }
            for (int y = F; y < h + F; y++) for (int x = F; x < w + F; x++) { float s = 0; int n = 0; float* p = t + (y - F) * bw + x; for (int i = 0; i <= 2 * F; i++, p += bw) if (*p != -1e9f) { s += *p; n++; } d[y * bw + x] = s / n; }
        }
    }
}
