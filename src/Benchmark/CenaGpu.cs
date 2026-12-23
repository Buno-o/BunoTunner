using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace BunoTunner
{
    // ------------------------------------------------------------------
    //  Cena do teste de GPU (v1.74): imagem 6 "Fibra de vidro", escolhida pelo usuario. NAO simplificar.
    //  Parte comum as 3 APIs: filamentos, constantes de cada quadro, tamanhos e o texto dos shaders (src/Recursos/Gpu/fibra.txt).
    //  Quadro: 1) sombra profunda das 2 luzes (1024x1024, 8 fatias)  2) fundo + bola de ouro + filamentos em 16 bits por cor,
    //  no tamanho da janela x4 (16 amostras por ponto)  3) reducoes pela metade  4) brilho (3 niveis)  5) curva de filme na tela + laco pesado de contas.
    // ------------------------------------------------------------------
    static class Fibra
    {
        public const int XSTR = 2000000;           // filamentos por bloco no modo EXTREMO (64 MB)
        public const int SH = 1024, NSOM = 125000, VERT = 22, NK = 28, LOTE = 100000;   // lado do mapa de sombra, fios desenhados nele (amostra), vertices por fio, floats de constantes, fios por desenho
        const int GUIAS = 14000;

        // 8 floats por filamento: direcao da raiz (xyz) + sorteio, direcao do fio-guia da mecha (xyz) + sorteio
        public static float[] Fios(int n)
        {
            float[] a = new float[(long)n * 8]; Random r = new Random(3);
            // guias: espiral de Fibonacci na esfera, guardadas numa grade para achar a mais proxima depressa
            float[] g = new float[GUIAS * 3]; const int Q = 48; int[] cab = new int[Q * Q * Q], prox = new int[GUIAS]; for (int i = 0; i < cab.Length; i++) cab[i] = -1;
            for (int i = 0; i < GUIAS; i++)
            {
                double z = 1 - 2 * (i + 0.5) / GUIAS, p = Math.PI * (1 + Math.Sqrt(5)) * (i + 0.5), q = Math.Sqrt(1 - z * z);
                g[i * 3] = (float)(q * Math.Cos(p)); g[i * 3 + 1] = (float)(q * Math.Sin(p)); g[i * 3 + 2] = (float)z;
                int c = Cel(g[i * 3], Q) + Q * (Cel(g[i * 3 + 1], Q) + Q * Cel(g[i * 3 + 2], Q)); prox[i] = cab[c]; cab[c] = i;
            }
            double z1 = Math.Cos(35 * Math.PI / 180), jit = 0.35 / Math.Sqrt(GUIAS);   // clareira de 35 graus em volta do eixo: por onde a bola aparece
            for (int i = 0; i < n; i++)
            {
                double z = r.NextDouble() * (z1 + 1) - 1; if (z > z1 - 0.18) z -= Math.Abs(Normal(r)) * 0.06; if (z < -1) z = -1;
                double p = r.NextDouble() * Math.PI * 2, q = Math.Sqrt(1 - z * z), x = q * Math.Cos(p), y = q * Math.Sin(p);
                double bx = x + Normal(r) * jit, by = y + Normal(r) * jit, bz = z + Normal(r) * jit, md = 1e9; int me = 0;
                int cx = Cel(bx, Q), cy = Cel(by, Q), cz = Cel(bz, Q);
                for (int ra = 1; ra < 5 && md > 1e8; ra++)
                    for (int kz = Math.Max(0, cz - ra); kz <= Math.Min(Q - 1, cz + ra); kz++) for (int ky = Math.Max(0, cy - ra); ky <= Math.Min(Q - 1, cy + ra); ky++) for (int kx = Math.Max(0, cx - ra); kx <= Math.Min(Q - 1, cx + ra); kx++)
                        for (int k = cab[kx + Q * (ky + Q * kz)]; k >= 0; k = prox[k]) { double dx = g[k * 3] - bx, dy = g[k * 3 + 1] - by, dz = g[k * 3 + 2] - bz, d = dx * dx + dy * dy + dz * dz; if (d < md) { md = d; me = k; } }
                long o = (long)i * 8;
                a[o] = (float)x; a[o + 1] = (float)y; a[o + 2] = (float)z; a[o + 3] = (float)r.NextDouble(); a[o + 4] = g[me * 3]; a[o + 5] = g[me * 3 + 1]; a[o + 6] = g[me * 3 + 2]; a[o + 7] = (float)r.NextDouble();
            }
            return a;
        }
        static int Cel(double v, int q) { int i = (int)((v * 0.5 + 0.5) * q); return i < 0 ? 0 : (i >= q ? q - 1 : i); }
        static double Normal(Random r) { return Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble()); }

        // so para testes (variaveis de ambiente): escala e instante fixos, limite de memoria do modo EXTREMO
        static int Env(string n) { int v; string s = Environment.GetEnvironmentVariable(n); return s != null && int.TryParse(s, out v) ? v : -1; }
        public static readonly int EscFixa = Env("BUNO_GPU_ESC"), TFixo = Env("BUNO_GPU_T"), MaxMb = Env("BUNO_GPU_MAXMB");
        public static long Vram(long alvo) { return MaxMb > 0 ? (long)MaxMb << 20 : alvo; }
        public static float Tempo(DateTime t0) { return TFixo >= 0 ? TFixo / 1000f : (float)(DateTime.UtcNow - t0).TotalSeconds; }

        // quantas vezes maior que a janela a cena e desenhada (4 = 16 amostras por ponto; menos em janelas grandes, por causa da memoria de video)
        public static int Escala(int w, int h) { long p = (long)w * h; return p * 16 <= 12000000 ? 4 : (p * 4 <= 20000000 ? 2 : 1); }
        // placa lenta: comeca pequeno e so aumenta se o quadro seguinte couber com folga no limite de tempo do Windows (2 s). Devolve a nova escala
        public static int Rampa(int esc, int alvo, double ms) { if (EscFixa > 0) return EscFixa; if (ms > 900 && esc > 1) return esc / 2; if (esc < alvo && ms * 4.5 < 800) return esc * 2; return esc; }
        // o borrao do brilho tem tamanho fixo em pontos: em janelas grandes desce mais niveis antes de borrar
        public static int Extra(int h) { int k = 0; while (h / 2 >= 468 && k < 3) { h /= 2; k++; } return k; }

        // meia largura do fio: com menos filamentos eles ficam mais grossos (ate 2,5x) para a bola nao ficar careca
        public static int Som(int n) { return Math.Min(n, NSOM); }
        // a 1a reducao mistura quase por igual (como juntar amostras); as outras seguram mais os pontos estourados. Medido contra a imagem escolhida
        public static float Peso(int passo, int esc) { return passo == 0 && esc > 1 ? 0.25f : 1f; }
        static double Larg(double n) { return 0.001 * Math.Min(2.5, Math.Sqrt(1e6 / n)); }

        // as 28 constantes de cada desenho (iguais nas 3 APIs). total = filamentos da bola; passe: 0 camera, 1 e 2 sombra de cada luz
        // it = voltas do laco pesado; px, py = passo da textura (reducao e borrao); peso = quanto a reducao segura os pontos estourados
        public static void Consts(float[] k, float t, int w, int h, double total, int passe, float it, float px, float py, float peso = 1)
        {
            double naSombra = Math.Min(total, NSOM);
            // o objeto gira 35 graus/s em volta do proprio eixo (como antes) e o eixo balanca devagar
            double a = (-12 + 10 * Math.Sin(t * 0.40)) * Math.PI / 180, b = -(14 + 7 * Math.Sin(t * 0.31 + 1)) * Math.PI / 180, c = (35.0 * t % 360) * Math.PI / 180;
            double ca = Math.Cos(a), sa = Math.Sin(a), cb = Math.Cos(b), sb = Math.Sin(b), cc = Math.Cos(c), sc = Math.Sin(c);
            // M = Ry(a) * Rx(b) * Rz(c)
            k[0] = (float)(ca * cc + sa * sb * sc); k[1] = (float)(-ca * sc + sa * sb * cc); k[2] = (float)(sa * cb); k[3] = t;
            k[4] = (float)(cb * sc); k[5] = (float)(cb * cc); k[6] = (float)-sb; k[7] = w;
            k[8] = (float)(-sa * cc + ca * sb * sc); k[9] = (float)(sa * sc + ca * sb * cc); k[10] = (float)(ca * cb); k[11] = h;
            double wd = Larg(total), fa = Math.Min(1, 12000 / total), fp = Math.Min(1, 50000 / total);
            k[12] = (float)(passe == 0 ? wd : Larg(naSombra)); k[13] = (float)(1000 / (total * wd)); k[14] = (float)fa; k[15] = (float)fp;
            k[16] = passe; k[17] = (float)(12000 / (fa * total) * (0.001 / wd)); k[18] = (float)(50000 / (fp * total) * (0.001 / wd)); k[19] = (float)(0.05 * 1000 / (naSombra * Larg(naSombra)));
            k[20] = px; k[21] = py; k[22] = it; k[23] = peso;
            k[24] = k[25] = k[26] = 0; k[27] = (float)(0.00015 * 1872 / h);
        }

        static string fonte;
        public static string Fonte { get { if (fonte == null) { byte[] b = Res.Bytes("Gpu.fibra.txt"); if (b == null) throw new Exception("GPU scene missing"); fonte = Encoding.UTF8.GetString(b).TrimStart('\uFEFF').Replace("\r", "") + "\n"; } return fonte; } }

        // ---- OpenGL 3.3 ----
        const string GL0 = @"#version 330
#define V2 vec2
#define V3 vec3
#define V4 vec4
#define OUT out
#define CTE const
#define LACO
#define TEX(t,uv) textureLod(t,uv,0.0)
#define UVT(n) ((n)*0.5+0.5)
#define PROJ(z) (60.0/59.9*((z)-0.1))
#define PROF(z) (PROJ(z)/(z))
#define POSP(xy,z) vec4(xy,2.0*PROJ(z)-(z),z)
#define POSN(xy,z) vec4(xy,2.0*(z)-1.0,1.0)
uniform vec4 K[7]; uniform sampler2D T0; uniform sampler2D T1; uniform sampler2D T2; uniform sampler2D T3;
#define K0 K[0]
#define K1 K[1]
#define K2 K[2]
#define K3 K[3]
#define K4 K[4]
#define K5 K[5]
#define K6 K[6]
";
        const string GLO = "out vec4 vA; out vec4 vB; out vec4 vC; flat out vec4 vD; out vec2 vS;\n", GLI = "in vec4 vA; in vec4 vB; in vec4 vC; flat in vec4 vD; in vec2 vS;\n";
        public static string GlSrc(string qual)
        {
            switch (qual)
            {
                case "fv0": case "fv1": return GL0 + (qual == "fv1" ? "#define USA_SOMBRA\n" : "") + "#define FIO_V\n" + Fonte + "layout(location=0) in vec4 iR; layout(location=1) in vec4 iG;\n" + GLO + "void main(){ fioV(iR,iG,gl_VertexID,gl_Position,vA,vB,vC,vD,vS); }\n";
                case "ff": return GL0 + "#define FIO_F\n" + Fonte + GLI + "layout(location=0) out vec4 o; void main(){ o=fioF(vA,vB,vC,vD,vS); }\n";
                case "sf": return GL0 + "#define SOM_F\n" + Fonte + GLI + "layout(location=0) out vec4 o; layout(location=1) out vec4 o1; void main(){ somF(vA,vC,o,o1); }\n";
                case "tv": return GL0 + "out vec2 vN; void main(){ vN=vec2(float((gl_VertexID<<1)&2),float(gl_VertexID&2))*2.0-1.0; gl_Position=POSN(vN,0.0); }\n";
                case "cf": return GL0 + "#define USA_SOMBRA\n#define CENA_F\n" + Fonte + "in vec2 vN; layout(location=0) out vec4 o; void main(){ float p; cenaF(vN,o,p); gl_FragDepth=p; }\n";
                case "rf": return GL0 + "#define REDUZ_F\n" + Fonte + "in vec2 vN; layout(location=0) out vec4 o; void main(){ o=reduzF(vN); }\n";
                case "bf": return GL0 + "#define BORRA_F\n" + Fonte + "in vec2 vN; layout(location=0) out vec4 o; void main(){ o=borraF(vN); }\n";
                default: return GL0 + "#define FINAL_F\n" + Fonte + "in vec2 vN; layout(location=0) out vec4 o; void main(){ o=finalF(vN,gl_FragCoord.xy); }\n";
            }
        }

        // ---- DirectX 12 (HLSL, modelo 5.0) ----
        const string DX0 = @"#define vec2 float2
#define vec3 float3
#define vec4 float4
#define V2 float2
#define V3 float3
#define V4 float4
#define OUT out
#define CTE static const
#define LACO [loop]
#define fract frac
#define mix lerp
#define TEX(t,uv) t.SampleLevel(AM,uv,0.0)
#define UVT(n) float2((n).x*0.5+0.5,0.5-(n).y*0.5)
#define PROJ(z) (60.0/59.9*((z)-0.1))
#define PROF(z) (PROJ(z)/(z))
#define POSP(xy,z) float4(xy,PROJ(z),z)
#define POSN(xy,z) float4(xy,z,1.0)
cbuffer C : register(b0) { float4 K0; float4 K1; float4 K2; float4 K3; float4 K4; float4 K5; float4 K6; };
Texture2D<float4> T0 : register(t0); Texture2D<float4> T1 : register(t1); Texture2D<float4> T2 : register(t2); Texture2D<float4> T3 : register(t3); SamplerState AM : register(s0);
struct FO { float4 pos : SV_Position; float4 a : A; float4 b : B; float4 c : C; nointerpolation float4 d : D; float2 s : S; };
struct TO { float4 pos : SV_Position; float2 n : N; };
";
        public static string DxSrc(string qual)
        {
            switch (qual)
            {
                case "fv0": case "fv1": return DX0 + (qual == "fv1" ? "#define USA_SOMBRA\n" : "") + "#define FIO_V\n" + Fonte + "FO main(float4 r : RAIZ, float4 g : GUIA, uint id : SV_VertexID) { FO o; fioV(r, g, (int)id, o.pos, o.a, o.b, o.c, o.d, o.s); return o; }\n";
                case "ff": return DX0 + "#define FIO_F\n" + Fonte + "float4 main(FO i) : SV_Target { return fioF(i.a, i.b, i.c, i.d, i.s); }\n";
                case "sf": return DX0 + "#define SOM_F\n" + Fonte + "void main(FO i, out float4 o0 : SV_Target0, out float4 o1 : SV_Target1) { somF(i.a, i.c, o0, o1); }\n";
                case "tv": return DX0 + "TO main(uint id : SV_VertexID) { TO o; o.n = float2((float)((id << 1) & 2), (float)(id & 2)) * 2.0 - 1.0; o.pos = float4(o.n, 0.0, 1.0); return o; }\n";
                case "cf": return DX0 + "#define USA_SOMBRA\n#define CENA_F\n" + Fonte + "void main(TO i, out float4 o : SV_Target, out float d : SV_Depth) { cenaF(i.n, o, d); }\n";
                case "rf": return DX0 + "#define REDUZ_F\n" + Fonte + "float4 main(TO i) : SV_Target { return reduzF(i.n); }\n";
                case "bf": return DX0 + "#define BORRA_F\n" + Fonte + "float4 main(TO i) : SV_Target { return borraF(i.n); }\n";
                default: return DX0 + "#define FINAL_F\n" + Fonte + "float4 main(TO i) : SV_Target { return finalF(i.n, i.pos.xy); }\n";
            }
        }
    }

    // ---- desenho da cena em OpenGL 3.3 ou mais novo (o GlCanvas cuida da janela, dos textos e do tempo) ----
    sealed class GlFibra
    {
        const string GL = "opengl32.dll";
        [DllImport(GL)] static extern IntPtr wglGetProcAddress(string n);
        [DllImport(GL)] static extern IntPtr glGetString(uint n);
        [DllImport(GL)] static extern uint glGetError();
        [DllImport(GL)] static extern void glClearColor(float r, float g, float b, float a);
        [DllImport(GL)] static extern void glClear(uint m);
        [DllImport(GL)] static extern void glViewport(int x, int y, int w, int h);
        [DllImport(GL)] static extern void glEnable(uint c);
        [DllImport(GL)] static extern void glDisable(uint c);
        [DllImport(GL)] static extern void glBlendFunc(uint s, uint d);
        [DllImport(GL)] static extern void glDepthMask(byte f);
        [DllImport(GL)] static extern void glDepthFunc(uint f);
        [DllImport(GL)] static extern void glScissor(int x, int y, int w, int h);
        [DllImport(GL)] static extern void glDrawArrays(uint mode, int first, int count);
        [DllImport(GL)] static extern void glGenTextures(int n, out uint t);
        [DllImport(GL)] static extern void glDeleteTextures(int n, ref uint t);
        [DllImport(GL)] static extern void glBindTexture(uint target, uint t);
        [DllImport(GL)] static extern void glTexParameteri(uint target, uint pn, int v);
        [DllImport(GL)] static extern void glTexImage2D(uint target, int level, int ifmt, int w, int h, int border, uint fmt, uint type, IntPtr px);
        [DllImport(GL)] static extern void glFlush();
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DGen(int n, out uint id);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DDel(int n, ref uint id);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DBind(uint target, uint id);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DFbTex(uint target, uint att, uint tt, uint tex, int level);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DFbRb(uint target, uint att, uint rt, uint rb);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DRbMs(uint target, int s, uint fmt, int w, int h);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate uint DFbCheck(uint target);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DDrawBufs(int n, uint[] b);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DU(uint v);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DAttr(uint i, int size, uint type, byte norm, int stride, IntPtr p);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DDiv(uint i, uint d);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DInst(uint mode, int first, int count, int n);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DU4(int loc, int n, float[] v);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DU1i(int loc, int v);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate uint DCreateSh(uint type);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate uint DCreatePr();
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DSource(uint s, int count, [MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.LPStr)] string[] src, IntPtr len);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DGetiv(uint s, uint pname, out int p);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DLog(uint s, int max, out int len, [Out] byte[] b);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DAttach(uint p, uint s);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int DLoc(uint p, [MarshalAs(UnmanagedType.LPStr)] string name);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DData(uint target, IntPtr size, IntPtr data, uint usage);

        static T Fn<T>(string n) where T : class
        {
            long p = wglGetProcAddress(n).ToInt64();
            if (p >= -1 && p <= 3) throw new Exception("OpenGL without " + n);
            return Marshal.GetDelegateForFunctionPointer(new IntPtr(p), typeof(T)) as T;
        }
        DGen genFb, genRb, genBuf; DDel delFb, delRb, delBuf; DBind bindFb, bindRb, bindBuf; DFbTex fbTex; DFbRb fbRb; DRbMs rbMs; DFbCheck fbCheck; DDrawBufs drawBufs; DU active, attrOn, attrOff, use, compile, link; DAttr attr; DDiv divisor; DInst drawInst;
        DU4 u4; DU1i u1i; DCreateSh newSh; DCreatePr newPr; DSource source; DGetiv shIv, prIv; DLog shLog; DAttach attach; DLoc loc; DData data;
        struct Prog { public uint Id; public int K; }
        struct Tx { public uint Id, Fb; public int W, H; }
        Prog pSom, pFio, pCena, pReduz, pBorra, pFinal;
        readonly Tx[] som = new Tx[4]; uint fbSom0, fbSom1;
        Tx cena; Tx[] reduz = new Tx[0], br = new Tx[0]; uint profR; int alvoW, alvoH; public int Esc;
        readonly float[] k = new float[Fibra.NK];

        uint Sh(uint tipo, string qual)
        {
            uint s = newSh(tipo); source(s, 1, new string[] { Fibra.GlSrc(qual) }, IntPtr.Zero); compile(s); int ok; shIv(s, 0x8B81, out ok);
            if (ok == 0) { byte[] b = new byte[1024]; int n; shLog(s, b.Length, out n, b); throw new Exception("shader " + qual + ": " + Encoding.ASCII.GetString(b, 0, Math.Max(0, Math.Min(n, b.Length))).Trim()); }
            return s;
        }
        Prog Pr(string v, string f)
        {
            Prog p = new Prog(); p.Id = newPr(); attach(p.Id, Sh(0x8B31, v)); attach(p.Id, Sh(0x8B30, f)); link(p.Id); int ok; prIv(p.Id, 0x8B82, out ok);
            if (ok == 0) throw new Exception("shader link " + v + "/" + f);
            use(p.Id); p.K = loc(p.Id, "K"); for (int i = 0; i < 4; i++) { int l = loc(p.Id, "T" + i); if (l >= 0) u1i(l, i); }
            use(0); return p;
        }
        // so funciona com OpenGL 3.3 ou mais novo; se der erro aqui, o GlCanvas usa a cena antiga
        public GlFibra()
        {
            string ver = Marshal.PtrToStringAnsi(glGetString(0x1F02)) ?? ""; int ma, mi; string[] vp = ver.Split('.', ' ');
            if (vp.Length < 2 || !int.TryParse(vp[0], out ma) || !int.TryParse(vp[1], out mi) || ma * 10 + mi < 33) throw new Exception("OpenGL " + ver);
            genFb = Fn<DGen>("glGenFramebuffers"); genRb = Fn<DGen>("glGenRenderbuffers"); genBuf = Fn<DGen>("glGenBuffers"); delFb = Fn<DDel>("glDeleteFramebuffers"); delRb = Fn<DDel>("glDeleteRenderbuffers"); delBuf = Fn<DDel>("glDeleteBuffers");
            bindFb = Fn<DBind>("glBindFramebuffer"); bindRb = Fn<DBind>("glBindRenderbuffer"); bindBuf = Fn<DBind>("glBindBuffer"); fbTex = Fn<DFbTex>("glFramebufferTexture2D"); fbRb = Fn<DFbRb>("glFramebufferRenderbuffer"); rbMs = Fn<DRbMs>("glRenderbufferStorageMultisample");
            fbCheck = Fn<DFbCheck>("glCheckFramebufferStatus"); drawBufs = Fn<DDrawBufs>("glDrawBuffers"); active = Fn<DU>("glActiveTexture"); attrOn = Fn<DU>("glEnableVertexAttribArray"); attrOff = Fn<DU>("glDisableVertexAttribArray");
            use = Fn<DU>("glUseProgram"); compile = Fn<DU>("glCompileShader"); link = Fn<DU>("glLinkProgram"); attr = Fn<DAttr>("glVertexAttribPointer"); divisor = Fn<DDiv>("glVertexAttribDivisor"); drawInst = Fn<DInst>("glDrawArraysInstanced");
            u4 = Fn<DU4>("glUniform4fv"); u1i = Fn<DU1i>("glUniform1i"); newSh = Fn<DCreateSh>("glCreateShader"); newPr = Fn<DCreatePr>("glCreateProgram"); source = Fn<DSource>("glShaderSource"); shIv = Fn<DGetiv>("glGetShaderiv"); prIv = Fn<DGetiv>("glGetProgramiv"); shLog = Fn<DLog>("glGetShaderInfoLog");
            attach = Fn<DAttach>("glAttachShader"); loc = Fn<DLoc>("glGetUniformLocation"); data = Fn<DData>("glBufferData");
            pSom = Pr("fv0", "sf"); pFio = Pr("fv1", "ff"); pCena = Pr("tv", "cf"); pReduz = Pr("tv", "rf"); pBorra = Pr("tv", "bf"); pFinal = Pr("tv", "zf");
            for (int i = 0; i < 4; i++) som[i] = Tex(Fibra.SH, Fibra.SH, false);
            fbSom0 = Mrt(som[0].Id, som[1].Id); fbSom1 = Mrt(som[2].Id, som[3].Id);
            bindFb(0x8D40, 0); Ck("shadow maps");
        }
        void Ck(string q) { uint e = glGetError(); if (e != 0) { for (int i = 0; i < 8 && glGetError() != 0; i++) { } throw new Exception("OpenGL error 0x" + e.ToString("X") + " (" + q + ")"); } }
        Tx Tex(int w, int h, bool fb)
        {
            Tx t = new Tx(); t.W = Math.Max(1, w); t.H = Math.Max(1, h); glGenTextures(1, out t.Id); glBindTexture(0xDE1, t.Id);
            glTexImage2D(0xDE1, 0, 0x881A, t.W, t.H, 0, 0x1908, 0x140B, IntPtr.Zero);   // RGBA16F
            glTexParameteri(0xDE1, 0x2801, 0x2601); glTexParameteri(0xDE1, 0x2800, 0x2601); glTexParameteri(0xDE1, 0x2802, 0x812F); glTexParameteri(0xDE1, 0x2803, 0x812F);
            if (fb) { genFb(1, out t.Fb); bindFb(0x8D40, t.Fb); fbTex(0x8D40, 0x8CE0, 0xDE1, t.Id, 0); Ok(); }
            return t;
        }
        uint Mrt(uint a, uint b) { uint f; genFb(1, out f); bindFb(0x8D40, f); fbTex(0x8D40, 0x8CE0, 0xDE1, a, 0); fbTex(0x8D40, 0x8CE1, 0xDE1, b, 0); drawBufs(2, new uint[] { 0x8CE0, 0x8CE1 }); Ok(); return f; }
        void Ok() { uint s = fbCheck(0x8D40); if (s != 0x8CD5) throw new Exception("OpenGL framebuffer 0x" + s.ToString("X")); }
        void Solta(ref Tx t) { if (t.Fb != 0) delFb(1, ref t.Fb); if (t.Id != 0) glDeleteTextures(1, ref t.Id); t = new Tx(); }
        void SoltaAlvos()
        {
            Solta(ref cena); for (int i = 0; i < reduz.Length; i++) Solta(ref reduz[i]); for (int i = 0; i < br.Length; i++) Solta(ref br[i]);
            if (profR != 0) delRb(1, ref profR); profR = 0; reduz = new Tx[0]; br = new Tx[0];
        }
        void Alvos(int w, int h)
        {
            SoltaAlvos(); int W = w * Esc, H = h * Esc;
            cena = Tex(W, H, true); genRb(1, out profR); bindRb(0x8D41, profR); rbMs(0x8D41, 0, 0x8CAC, W, H); fbRb(0x8D40, 0x8D00, 0x8D41, profR); Ok();   // RGBA16F + profundidade 32F
            List<Tx> r = new List<Tx>(); for (int e = Esc; e > 1; e /= 2) { W /= 2; H /= 2; r.Add(Tex(W, H, true)); }
            int ex = Fibra.Extra(h); for (int i = 0; i < ex; i++) { W /= 2; H /= 2; r.Add(Tex(W, H, true)); }
            reduz = r.ToArray(); r.Clear(); for (int i = 0; i < 3; i++) { W /= 2; H /= 2; r.Add(Tex(W, H, true)); r.Add(Tex(W, H, true)); } br = r.ToArray();
            alvoW = w; alvoH = h; bindFb(0x8D40, 0); Ck("render targets " + w + "x" + h + " x" + Esc);
        }
        // copia os filamentos para a memoria de video. Devolve 0 se nao couber
        public uint Bloco(IntPtr p, long bytes)
        {
            while (glGetError() != 0) { }
            uint id; genBuf(1, out id); bindBuf(0x8892, id); data(0x8892, (IntPtr)bytes, p, 0x88E4); uint e = glGetError(); bindBuf(0x8892, 0);
            if (e != 0) { delBuf(1, ref id); return 0; }
            return id;
        }
        void Usa(Prog p) { use(p.Id); if (p.K >= 0) u4(p.K, 7, k); }
        void Liga(int un, uint tex) { active(0x84C0u + (uint)un); glBindTexture(0xDE1, tex); }
        void Fita(uint buf, int n, bool xt)
        {
            bindBuf(0x8892, buf); attrOn(0); attrOn(1); divisor(0, 1); divisor(1, 1);
            for (int i = 0; i < n; i += Fibra.LOTE)   // em lotes: comandos curtos, o driver nao estoura o limite de tempo
            {
                attr(0, 4, 0x1406, 0, 32, (IntPtr)((long)i * 32)); attr(1, 4, 0x1406, 0, 32, (IntPtr)((long)i * 32 + 16));
                drawInst(5, 0, Fibra.VERT, Math.Min(Fibra.LOTE, n - i));
            }
            divisor(0, 0); divisor(1, 0); attrOff(0); attrOff(1); bindBuf(0x8892, 0); if (xt) glFlush();
        }
        // desenha um quadro na janela. blocos = buffers deste quadro (n filamentos cada). No modo EXTREMO sao varios: a bola inteira e
        // desenhada de novo com cada um, por cima da anterior (a imagem fica igual a dos outros modos; somar todos estouraria os 16 bits por cor)
        public void Quadro(int w, int h, float t, uint[] blocos, int n, float it, bool xt)
        {
            if (Esc < 1) Esc = 1;
            if (w != alvoW || h != alvoH || cena.W != w * Esc) Alvos(w, h);
            int W = w * Esc, H = h * Esc, ns = Fibra.Som(n);
            // 1) sombra profunda das duas luzes
            glDisable(0xB71); glEnable(0xBE2); glBlendFunc(1, 1); glDepthMask(0); glClearColor(0, 0, 0, 0); glViewport(0, 0, Fibra.SH, Fibra.SH);
            for (int l = 1; l <= 2; l++)
            {
                bindFb(0x8D40, l == 1 ? fbSom0 : fbSom1); glClear(0x4000);
                Fibra.Consts(k, t, W, H, n, l, 0, 0, 0); Usa(pSom); Fita(blocos[0], ns, xt);
            }
            // 2) fundo, bola e filamentos
            bindFb(0x8D40, cena.Fb); glViewport(0, 0, W, H); glEnable(0xB71); glDepthMask(1); glDisable(0xBE2); glClear(0x4000 | 0x100);
            for (int i = 0; i < 4; i++) Liga(i, som[i].Id);
            Fibra.Consts(k, t, W, H, n, 0, 0, 0, 0);
            foreach (uint b in blocos)
            {
                glDepthFunc(0x207); glDepthMask(1); glDisable(0xBE2); Usa(pCena); glDrawArrays(4, 0, 3);   // cobre a tela toda (cor e profundidade)
                glDepthFunc(0x203); glDepthMask(0); glEnable(0xBE2); glBlendFunc(1, 1); Usa(pFio); Fita(b, n, xt);
            }
            glDepthFunc(0x201); glDepthMask(1); glDisable(0xB71); glDisable(0xBE2);
            // 3) reducoes; a de tamanho igual ao da janela e a imagem final sem o brilho
            Tx s = cena, bas = cena;
            for (int i = 0; i < reduz.Length; i++) { Passe(pReduz, reduz[i], s, 1f / s.W, 1f / s.H, t, Fibra.Peso(i, Esc)); s = reduz[i]; if (s.W == w && s.H == h) bas = s; }
            // 4) brilho: 3 niveis, cada um reduzido e borrado na horizontal e na vertical
            for (int i = 0; i < 6; i += 2) { Passe(pReduz, br[i], s, 1f / s.W, 1f / s.H, t); Passe(pBorra, br[i + 1], br[i], 1.3f / br[i].W, 0, t); Passe(pBorra, br[i], br[i + 1], 0, 1.3f / br[i].H, t); s = br[i]; }
            // 5) tela: curva de filme + laco pesado
            bindFb(0x8D40, 0); glViewport(0, 0, w, h); Liga(0, bas.Id); Liga(1, br[0].Id); Liga(2, br[2].Id); Liga(3, br[4].Id);
            Fibra.Consts(k, t, w, h, n, 0, it, 0, 0); Usa(pFinal);
            if (xt)
            {
                glEnable(0xC11);   // em ladrilhos, com comandos curtos
                for (int y = 0; y < 4; y++) for (int x = 0; x < 4; x++) { glScissor(w * x / 4, h * y / 4, w * (x + 1) / 4 - w * x / 4, h * (y + 1) / 4 - h * y / 4); glDrawArrays(4, 0, 3); glFlush(); }
                glDisable(0xC11);
            }
            else glDrawArrays(4, 0, 3);
            use(0); for (int i = 3; i >= 0; i--) Liga(i, 0);
        }
        void Passe(Prog p, Tx dst, Tx src, float px, float py, float t, float peso = 1) { bindFb(0x8D40, dst.Fb); glViewport(0, 0, dst.W, dst.H); Liga(0, src.Id); Fibra.Consts(k, t, dst.W, dst.H, 1e6, 0, 0, px, py, peso); Usa(p); glDrawArrays(4, 0, 3); }
    }
}
