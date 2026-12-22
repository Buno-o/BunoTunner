// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Benchmark (CPU, memoria, OpenCL)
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
    //  OpenCL (via OpenCL.dll que ja vem com o driver da GPU) - estresse de GPU
    // ------------------------------------------------------------------
    static class Cl
    {
        const string DLL = "OpenCL.dll";
        [DllImport(DLL)] public static extern int clGetPlatformIDs(uint n, IntPtr[] plats, out uint cnt);
        [DllImport(DLL)] public static extern int clGetDeviceIDs(IntPtr plat, ulong type, uint n, IntPtr[] devs, out uint cnt);
        [DllImport(DLL, EntryPoint = "clGetDeviceInfo")] public static extern int GetDevStr(IntPtr dev, uint param, IntPtr size, StringBuilder val, out IntPtr ret);
        [DllImport(DLL, EntryPoint = "clGetDeviceInfo")] public static extern int GetDevU64(IntPtr dev, uint param, IntPtr size, out ulong val, out IntPtr ret);
        [DllImport(DLL)] public static extern IntPtr clCreateContext(IntPtr props, uint n, IntPtr[] devs, IntPtr notify, IntPtr user, out int err);
        [DllImport(DLL)] public static extern IntPtr clCreateCommandQueue(IntPtr ctx, IntPtr dev, ulong props, out int err);
        [DllImport(DLL)] public static extern IntPtr clCreateProgramWithSource(IntPtr ctx, uint count, string[] src, IntPtr[] lens, out int err);
        [DllImport(DLL)] public static extern int clBuildProgram(IntPtr prog, uint n, IntPtr[] devs, string opts, IntPtr notify, IntPtr user);
        [DllImport(DLL)] public static extern int clGetProgramBuildInfo(IntPtr prog, IntPtr dev, uint param, IntPtr size, StringBuilder log, out IntPtr ret);
        [DllImport(DLL)] public static extern IntPtr clCreateKernel(IntPtr prog, string name, out int err);
        [DllImport(DLL)] public static extern IntPtr clCreateBuffer(IntPtr ctx, ulong flags, IntPtr size, IntPtr host, out int err);
        [DllImport(DLL, EntryPoint = "clSetKernelArg")] public static extern int ArgMem(IntPtr k, uint i, IntPtr size, ref IntPtr v);
        [DllImport(DLL, EntryPoint = "clSetKernelArg")] public static extern int ArgInt(IntPtr k, uint i, IntPtr size, ref int v);
        [DllImport(DLL)] public static extern int clEnqueueNDRangeKernel(IntPtr q, IntPtr k, uint dim, IntPtr[] off, IntPtr[] gsz, IntPtr[] lsz, uint nev, IntPtr evs, IntPtr ev);
        [DllImport(DLL)] public static extern int clFinish(IntPtr q);
        [DllImport(DLL)] public static extern int clReleaseMemObject(IntPtr m);
        [DllImport(DLL)] public static extern int clReleaseKernel(IntPtr k);
        [DllImport(DLL)] public static extern int clReleaseProgram(IntPtr p);
        [DllImport(DLL)] public static extern int clReleaseCommandQueue(IntPtr q);
        [DllImport(DLL)] public static extern int clReleaseContext(IntPtr c);
    }

    // ------------------------------------------------------------------
    //  FPU pesada: kernels nativos em codigo de maquina (x64) com FMA em varios acumuladores independentes (como Prime95/OCCT AVX).
    //  AVX-512 (zmm, 8 doubles) se a CPU tiver, senao AVX2+FMA (ymm, 4 doubles), senao um laco escalar com 8 cadeias independentes.
    //  Cada chamada roda 1.000.000 de iteracoes e o resultado e comparado bit a bit com o da primeira chamada (diferenca = erro de hardware).
    // ------------------------------------------------------------------
    static class FpuNative
    {
        [DllImport("kernel32.dll")] static extern IntPtr VirtualAlloc(IntPtr a, UIntPtr size, uint type, uint prot);
        [DllImport("kernel32.dll")] static extern bool VirtualProtect(IntPtr a, UIntPtr size, uint prot, out uint old);
        [DllImport("kernel32.dll")] static extern bool IsProcessorFeaturePresent(uint f);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] delegate void Kern(long n, IntPtr data);
        static Kern kern; static int lanes; static string mode = "FPU: scalar loop (no AVX)"; static bool inited;
        static readonly object lk = new object();
        const long Iter = 1000000;
        const string Avx2Hex =
            "4881eca8000000c5f811b42400000000c5f811bc2410000000c57811842420000000c578118c2430000000c57811942440000000c578119c24500000" +
            "00c57811a42460000000c57811ac2470000000c57811b42480000000c57811bc2490000000c5fd108200000000c5fd108a20000000c5fd1092400000" +
            "00c5fd109a60000000c5fd10a280000000c5fd10aaa0000000c5fd10b2c0000000c5fd10bae0000000c57d108200010000c57d108a20010000c57d10" +
            "9240010000c57d109a60010000c57d10a280010000c57d10aaa0010000c57d10b2c0010000c57d10bae0010000c4c29db8c5c4c295b8cec4c28db8d7" +
            "c4c285b8dcc4c29db8e5c4c295b8eec4c28db8f7c4c285b8fcc4429db8c5c44295b8cec4428db8d7c44285b8dc48ffc975bfc5fd118200000000c5fd" +
            "118a20000000c5fd119240000000c5fd119a60000000c5fd11a280000000c5fd11aaa0000000c5fd11b2c0000000c5fd11bae0000000c57d11820001" +
            "0000c57d118a20010000c57d119240010000c57d119a60010000c5f877c5f810b42400000000c5f810bc2410000000c57810842420000000c578108c" +
            "2430000000c57810942440000000c578109c2450000000c57810a42460000000c57810ac2470000000c57810b42480000000c57810bc249000000048" +
            "81c4a8000000c3";
        const string Avx512Hex =
            "62e1fd4810820000000062e1fd48108a4000000062e1fd4810928000000062e1fd48109ac000000062e1fd4810a20001000062e1fd4810aa40010000" +
            "62e1fd4810b28001000062e1fd4810bac00100006261fd481082000200006261fd48108a400200006261fd481092800200006261fd48109ac0020000" +
            "6261fd4810a2000300006261fd4810aa400300006261fd4810b2800300006261fd4810bac003000062829d40b8c562829540b8ce62828d40b8d76282" +
            "8540b8dc62829d40b8e562829540b8ee62828d40b8f762828540b8fc62029d40b8c562029540b8ce62028d40b8d762028540b8dc48ffc975b362e1fd" +
            "4811820000000062e1fd48118a4000000062e1fd4811928000000062e1fd48119ac000000062e1fd4811a20001000062e1fd4811aa4001000062e1fd" +
            "4811b28001000062e1fd4811bac00100006261fd481182000200006261fd48118a400200006261fd481192800200006261fd48119ac0020000c5f877" +
            "c3";
        public static string Mode { get { Init(); return mode; } }
        static byte[] Hex(string h) { byte[] b = new byte[h.Length / 2]; for (int i = 0; i < b.Length; i++) b[i] = Convert.ToByte(h.Substring(i * 2, 2), 16); return b; }
        static void Init()
        {
            lock (lk)
            {
                if (inited) return; inited = true;
                try
                {
                    if (IntPtr.Size != 8) return;
                    bool a512 = IsProcessorFeaturePresent(41), a2 = IsProcessorFeaturePresent(40);
                    if (!a512 && !a2) return;
                    byte[] code = Hex(a512 ? Avx512Hex : Avx2Hex);
                    IntPtr m = VirtualAlloc(IntPtr.Zero, (UIntPtr)4096, 0x3000, 0x04);
                    if (m == IntPtr.Zero) return;
                    Marshal.Copy(code, 0, m, code.Length);
                    uint old; VirtualProtect(m, (UIntPtr)4096, 0x20, out old);
                    kern = (Kern)Marshal.GetDelegateForFunctionPointer(m, typeof(Kern));
                    lanes = a512 ? 8 : 4; mode = a512 ? "Heavy FPU: AVX-512 FMA (512 bits)" : "Heavy FPU: AVX2 FMA (256 bits)";
                }
                catch (Exception) { kern = null; }
            }
        }
        static bool Same(double[] a, double[] b, int n) { for (int i = 0; i < n; i++) if (BitConverter.DoubleToInt64Bits(a[i]) != BitConverter.DoubleToInt64Bits(b[i])) return false; return true; }

        // roda ate quit() devolver true; soma os FLOPs em Bench.Counter e os erros em Bench.Errors
        public static void Run(Func<bool> quit)
        {
            Init();
            if (kern == null) { RunScalar(quit); return; }
            int n = 16 * lanes, nres = 12 * lanes; long flops = 12L * lanes * 2 * Iter;
            double[] seed = new double[n], res = new double[nres], refv = new double[nres];
            Random r = new Random(Th.Thread.CurrentThread.ManagedThreadId * 31 + 7);
            for (int i = 0; i < n; i++) seed[i] = 1.0 + r.NextDouble() * 0.5;
            IntPtr work = Marshal.AllocHGlobal(n * 8 + 64);
            try
            {
                Marshal.Copy(seed, 0, work, n); kern(Iter, work); Marshal.Copy(work, refv, 0, nres);
                while (!quit())
                {
                    Marshal.Copy(seed, 0, work, n); kern(Iter, work); Marshal.Copy(work, res, 0, nres);
                    if (!Same(res, refv, nres)) Th.Interlocked.Increment(ref Bench.Errors);
                    Th.Interlocked.Add(ref Bench.Counter, flops);
                }
            }
            finally { Marshal.FreeHGlobal(work); }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static double Scalar(int n)
        {
            double x = 1.0000001, y = 0.9999999, z = 1.0000003, a0 = 1.1, a1 = 1.2, a2 = 1.3, a3 = 1.4, a4 = 1.5, a5 = 1.6, a6 = 1.7, a7 = 1.8;
            for (int i = 0; i < n; i++) { a0 += x * y; a1 += y * z; a2 += z * x; a3 += x * z; a4 += y * x; a5 += z * y; a6 += x * x; a7 += y * y; }
            return a0 + a1 + a2 + a3 + a4 + a5 + a6 + a7;
        }
        static void RunScalar(Func<bool> quit)
        {
            const int N = 4000000; double refv = Scalar(N);
            while (!quit())
            {
                if (Scalar(N) != refv) Th.Interlocked.Increment(ref Bench.Errors);
                Th.Interlocked.Add(ref Bench.Counter, 16L * N);
            }
        }
    }

    class BenchCanvas : Control
    {
        public bool HudOnly; public int Kind; public double Rate, Temp = double.NaN, Elapsed, Total; public string Unit = "", Extra = ""; public long Errors;
        public int WErr = -1;   // v1.71: erros de hardware do Windows (WHEA) durante o teste; -1 = sem leitura
        // no teste de GPU ninguem confere a conta: mostra os erros do Windows em vez de um "Errors: 0" que nada verifica
        public string ErrText { get { return Kind == 0 ? "Windows errors: " + (WErr < 0 ? "-" : WErr.ToString()) : "Errors: " + Errors; } }
        static readonly string[] Names = { "GPU - 3D filament render (OpenGL)", "CPU - block-based 3D render (ray tracing)", "FPU - floating-point wave mesh", "RAM - memory map", "SSD - disk block map" };
        Timer tm = new Timer();
        DateTime t0 = DateTime.UtcNow, fpsT = DateTime.UtcNow; int frames; double fps;
        // pelos
        const int HN = 1400;
        double[] hu = new double[HN], hv = new double[HN], hs = new double[HN];
        Pen[] furPens = new Pen[8];
        // render por blocos (ray tracing)
        const int W = 1024, H = 1024, B = 32, NBX = W / B, NBY = H / B, NB = NBX * NBY;
        int[] pix = new int[W * H]; int[] bstate = new int[NB];
        double lastPass, bestPass; DateTime passStart = DateTime.UtcNow;
        int nextB, doneB, pass; DateTime finishedAt = DateTime.MinValue; volatile bool quit; object lk = new object();
        Bitmap bmp = new Bitmap(W, H, PixelFormat.Format32bppRgb);

        public double LastPassSec { get { return lastPass; } }   // segundos do primeiro render completo (0 = ainda nao terminou)
        public int Progress { get { return doneB >= NB ? 100 : 100 * doneB / NB; } }

        public BenchCanvas(int kind, int threads)
        {
            Kind = kind;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Black;
            Random r = new Random(11);
            for (int i = 0; i < HN; i++) { hu[i] = r.NextDouble() * Math.PI * 2; hv[i] = r.NextDouble() * Math.PI * 2; hs[i] = r.NextDouble(); }
            for (int i = 0; i < 8; i++) furPens[i] = new Pen(Color.FromArgb(255, 90 + i * 22, 10 + i * 10, 0), 1f);
            for (int i = 0; i < pix.Length; i++) pix[i] = unchecked((int)0xFF303030);
            tm.Interval = 50; tm.Tick += delegate { Invalidate(); }; tm.Start();
            if (kind == 2)
            {
                fpuN = Math.Max(1, threads);
                for (int i = 0; i < fpuN; i++)
                {
                    Th.Thread ft = new Th.Thread(FpuLoop); ft.IsBackground = true; ft.Start(i);
                }
                // carga pesada de verdade (FMA vetorial nativo) em paralelo com o calculo da animacao
                Bench.Extra = FpuNative.Mode + " - " + fpuN + " extreme thread(s)";
                for (int i = 0; i < fpuN; i++)
                {
                    int hi = i; Th.Thread ht = new Th.Thread(delegate() { Bench.PinGroup(hi); FpuNative.Run(delegate { return quit || Bench.Stop; }); }); ht.IsBackground = true; ht.Start();
                }
            }
            if (kind == 1)
                for (int i = 0; i < Math.Max(1, threads); i++)
                {
                    Th.Thread t = new Th.Thread(CpuLoop); t.IsBackground = true; t.Priority = Th.ThreadPriority.Normal; t.Start();
                }
        }

        public void SavePng()
        {
            using (SaveFileDialog sd = new SaveFileDialog())
            {
                sd.Filter = "PNG|*.png"; sd.FileName = "render_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".png";
                if (sd.ShowDialog() != DialogResult.OK) return;
                try
                {
                    using (Bitmap c = new Bitmap(W, H, PixelFormat.Format32bppRgb))
                    {
                        BitmapData d = c.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
                        Marshal.Copy(pix, 0, d.Scan0, pix.Length); c.UnlockBits(d); c.Save(sd.FileName, ImageFormat.Png);
                    }
                }
                catch (Exception) { }
            }
        }

        protected override void Dispose(bool d)
        {
            quit = true; tm.Stop();
            if (d) { bmp.Dispose(); foreach (Pen p in furPens) p.Dispose(); if (fpuBg != null) fpuBg.Dispose(); if (meshPen != null) { foreach (Pen p in meshPen) p.Dispose(); foreach (Pen p in meshGlow) p.Dispose(); } }
            base.Dispose(d);
        }

        // ---------- FPU: campo de ondas calculado em ponto flutuante pelas threads; a malha desenhada vem deste campo ----------
        const int FN = 320; float[] field = new float[FN * FN]; volatile int fpuN = 1; double ph;
        void FpuLoop(object o)
        {
            if (o is int) Bench.PinGroup((int)o);
            int w = (int)o;
            while (!quit && !Bench.Stop)
            {
                int n = fpuN; double p = ph;
                for (int i = w; i < FN; i += n)
                {
                    double x = (i - FN / 2.0) / (FN / 2.0);
                    for (int j = 0; j < FN; j++)
                    {
                        double z = (j - FN / 2.0) / (FN / 2.0), r = Math.Sqrt(x * x + z * z);
                        double h = 0.35 * Math.Sin(6 * r - p * 2) * Math.Exp(-r * 1.2) + 0.2 * Math.Sin(3 * x + p) * Math.Cos(3 * z + p * 0.7);
                        for (int k = 1; k < 8; k++) h += 0.01 * Math.Sin(h * k + x) * Math.Cos(z * k + p);
                        field[i * FN + j] = (float)h;
                    }
                }
                Th.Interlocked.Add(ref Bench.Counter, (long)(FN / n + 1) * FN * 200);
                if (w == 0) ph += 0.08;
            }
        }

        // ---------- CPU: ray tracing 3D por blocos (como o Cinebench / Blender), todas as threads renderizando ----------
        // Cena: esfera de ouro espelhada sobre grama, floresta ao fundo (tudo procedural; os reflexos sao calculados por ray tracing na CPU)
        double camE0, camE1, camE2, camF0, camF1, camF2, camR0, camR2, camU0, camU1, camU2; int[] order; const int SPP = 384;
        const double LX = 0.92844, LY = 0.18968, LZ = 0.31946;   // direcao do sol (normalizada): baixo, do lado direito, um pouco ao fundo

        void SetupPass()
        {
            // camera baixa e ligeiramente inclinada para baixo (horizonte a ~25% da altura), esfera ao centro
            double pitch = 14.0 * Math.PI / 180.0, sp = Math.Sin(pitch), cp = Math.Cos(pitch);
            camE0 = 0; camE1 = 1.78; camE2 = -5.8;
            camF0 = 0; camF1 = -sp; camF2 = cp;
            camR0 = 1; camR2 = 0;
            camU0 = 0; camU1 = cp; camU2 = sp;
        }

        static double H2(int x, int y)
        {
            unchecked
            {
                int n = x * 374761393 + y * 668265263;
                n = (n ^ (n >> 13)) * 1274126177; n ^= n >> 16;
                return (n & 0xFFFFFF) / 16777216.0;
            }
        }
        static double Noise(double x, double y)
        {
            double fx = Math.Floor(x), fy = Math.Floor(y); int xi = (int)fx, yi = (int)fy;
            double u = x - fx, v = y - fy; u = u * u * (3 - 2 * u); v = v * v * (3 - 2 * v);
            double a = H2(xi, yi), b = H2(xi + 1, yi), c = H2(xi, yi + 1), d = H2(xi + 1, yi + 1);
            return a + (b - a) * u + (c - a) * v + (a - b - c + d) * u * v;
        }
        static double Fbm(double x, double y, int oct)
        {
            double sum = 0, amp = 0.5, tot = 0;
            for (int i = 0; i < oct; i++) { sum += amp * Noise(x, y); tot += amp; x = x * 2.03 + 17.1; y = y * 2.03 + 5.3; amp *= 0.5; }
            return sum / tot;
        }
        static double Sm(double a, double b, double x) { double t = (x - a) / (b - a); if (t < 0) t = 0; else if (t > 1) t = 1; return t * t * (3 - 2 * t); }

        static readonly double[] Gard = { 0.9, 1.9, -0.5, -2.3 };
        // ambiente: ceu quente + floresta densa (copas e troncos) ao redor, sol baixo a direita e luzes de jardim no horizonte
        static void Env(double dx, double dy, double dz, out double R, out double G, out double Bl)
        {
            double e = Math.Abs(dy);
            double sd = dx * LX + dy * LY + dz * LZ; if (sd < 0) sd = 0;
            double phi = Math.Atan2(dz, dx);
            double kk = Sm(0, 0.9, e);
            double sr = 0.95 - 0.30 * kk, sg = 0.90 - 0.12 * kk, sb = 0.76 + 0.22 * kk;
            double glow = Math.Pow(sd, 8) * 0.8; sr += glow; sg += glow * 0.8; sb += glow * 0.45;
            double bigs = sd > 0.9987 ? 1.0 : 0.0;
            double top = 0.2 + 0.3 * Fbm(phi * 3 + 2, 0.5, 3) + 0.6 * Sm(-0.1, 0.5, dz);
            double ft = Fbm(phi * 16, e * 12, 5);
            double sky = Sm(top, top + 0.10, e + 0.42 * (ft - 0.5));
            double n1 = Fbm(phi * 40 + 3, e * 34, 4), n2 = Fbm(phi * 9 + 9, e * 7, 3);
            double lit = Sm(0.50, 0.88, n1 * 0.7 + 0.3 * n2 + 0.55 * sd * sd + 0.05 + 0.1 * e);
            double dk = 0.35 + 0.65 * Sm(0, 0.25, e);
            double fr = (0.004 + 0.13 * lit) * dk, fg = (0.016 + 0.20 * lit) * dk, fb = (0.003 + 0.02 * lit) * dk;
            double tr = 0, tg = 0, tb = 0, tw = 0;
            for (int ly = 0; ly < 3; ly++)
            {
                double cell = ly == 0 ? 0.5 : ly == 1 ? 0.16 : 0.08, k2 = phi / cell, ci = Math.Floor(k2); int cii = (int)ci;
                double hh = H2(cii, 7 + ly * 31), ctr = ci + 0.2 + 0.6 * H2(cii, 9 + ly * 31);
                double wd = ly == 0 ? 0.035 + 0.04 * H2(cii, 11) : ly == 1 ? 0.025 + 0.03 * H2(cii, 11) : 0.035 + 0.035 * H2(cii, 11);
                double dd = Math.Abs(k2 - ctr);
                if (hh > (ly == 0 ? 0.62 : ly == 1 ? 0.4 : 0.5) && e < top + 0.05 && dd < wd)
                {
                    double w = (1 - Sm(wd * 0.8, wd, dd)) * (1 - Sm(top - 0.1, top + 0.05, e));
                    double bark = Fbm(phi * 220 + ly * 7, e * 9, 3), rel = (k2 - ctr) / wd;
                    double side = Sm(-1, 1, rel * 0.9 + 0.6 * sd + 0.1), dark = ly == 0 ? 1.0 : ly == 1 ? 0.7 : 0.5;
                    if (tw < 0.5 || ly == 0)
                    {
                        tr = (0.012 + 0.10 * side) * (0.5 + 0.8 * bark) * dark; tg = (0.008 + 0.06 * side) * (0.5 + 0.8 * bark) * dark; tb = (0.004 + 0.025 * side) * (0.5 + 0.8 * bark) * dark; tw = w;
                    }
                }
            }
            double r = sr * sky + fr * (1 - sky), g = sg * sky + fg * (1 - sky), b = sb * sky + fb * (1 - sky);
            r = r * (1 - tw) + tr * tw; g = g * (1 - tw) + tg * tw; b = b * (1 - tw) + tb * tw;
            r += 9 * bigs; g += 7.5 * bigs; b += 4.5 * bigs;
            if (e < 0.08)
                for (int q = 0; q < Gard.Length; q++)
                {
                    double pu = (phi - Gard[q]) / 0.006, pv = (e - 0.03) / 0.008, spot = Math.Exp(-(pu * pu + pv * pv));
                    r += 3.0 * spot; g += 1.5 * spot; b += 0.3 * spot;
                }
            R = r; G = g; Bl = b;
        }

        static bool HitSphere(double ox, double oy, double oz, double dx, double dy, double dz, out double t)
        {
            double lx = ox, ly = oy - 1.0, lz = oz;
            double b = lx * dx + ly * dy + lz * dz, c = lx * lx + ly * ly + lz * lz - 1.0, disc = b * b - c;
            t = 0;
            if (disc <= 0) return false;
            t = -b - Math.Sqrt(disc);
            return t > 1e-4;
        }

        static void Trace(double ox, double oy, double oz, double dx, double dy, double dz, Random rnd, ref long rays, out double R, out double G, out double Bl)
        {
            double ar = 0, ag = 0, ab = 0, tr = 1, tg = 1, tb = 1;
            for (int depth = 0; depth < 5; depth++)
            {
                rays++;
                double ts, tgd = 1e30; bool hs = HitSphere(ox, oy, oz, dx, dy, dz, out ts);
                if (dy < -1e-6) tgd = -oy / dy;
                if (!hs) ts = 1e30;
                if (ts >= 1e29 && (tgd > 70 || tgd < 1e-4))
                {
                    double er, eg, eb; Env(dx, dy, dz, out er, out eg, out eb);
                    ar += tr * er; ag += tg * eg; ab += tb * eb; break;
                }
                if (hs && ts < tgd)
                {
                    double px = ox + dx * ts, py = oy + dy * ts, pz = oz + dz * ts, nx = px, ny = py - 1.0, nz = pz;
                    double dn = dx * nx + dy * ny + dz * nz;
                    double cs = -dn; if (cs < 0) cs = 0; double fw = Math.Pow(1 - cs, 5) * 0.4;
                    tr *= 0.96; tg *= (0.70 + 0.30 * fw) * 0.96; tb *= (0.20 + 0.80 * fw) * 0.96;
                    double rx = dx - 2 * dn * nx + (rnd.NextDouble() - 0.5) * 0.004, ry = dy - 2 * dn * ny + (rnd.NextDouble() - 0.5) * 0.004, rz = dz - 2 * dn * nz + (rnd.NextDouble() - 0.5) * 0.004;
                    double rl = Math.Sqrt(rx * rx + ry * ry + rz * rz);
                    ox = px + nx * 1e-3; oy = py + ny * 1e-3; oz = pz + nz * 1e-3; dx = rx / rl; dy = ry / rl; dz = rz / rl;
                    continue;
                }
                {
                    double px = ox + dx * tgd, pz = oz + dz * tgd;
                    // grama procedural (varias oitavas de ruido = lamina fina + manchas grandes)
                    double big = Fbm(px * 0.9, pz * 0.9, 3), bl = Fbm(px * 110, pz * 70, 4), bl2 = Fbm(px * 160 + 3, pz * 100, 3);
                    double gl = 0.25 + 0.45 * bl + 0.3 * big + 0.12 * bl2; if (gl > 1) gl = 1; else if (gl < 0) gl = 0;
                    double cr = 0.085 + 0.09 * gl, cg = 0.22 + 0.17 * gl, cb = 0.03 + 0.035 * gl;
                    double ex = Fbm(px * 110 + 0.7, pz * 70, 3) - bl, ez = Fbm(px * 110, pz * 70 + 0.7, 3) - bl;
                    double nx = -ex * 3.2, nz = -ez * 3.2, ny = 1, nl = Math.Sqrt(nx * nx + ny * ny + nz * nz); nx /= nl; ny /= nl; nz /= nl;
                    double diff = nx * LX + ny * LY + nz * LZ; if (diff < 0) diff = 0;
                    // sombra da esfera (sol com tamanho: raio de sombra sorteado) e sombras das arvores (faixas longas no sentido da luz)
                    double vis = 1, st;
                    rays++;
                    double jx = LX + (rnd.NextDouble() - 0.5) * 0.06, jy = LY + (rnd.NextDouble() - 0.5) * 0.06, jz = LZ + (rnd.NextDouble() - 0.5) * 0.06, jl = Math.Sqrt(jx * jx + jy * jy + jz * jz);
                    if (HitSphere(px, 1e-3, pz, jx / jl, jy / jl, jz / jl, out st)) vis = 0.04;
                    double aa = -px * 0.945 - pz * 0.325, bb = px * 0.325 - pz * 0.945;
                    double mask = 0.14 + 0.86 * Sm(0.40, 0.60, Fbm(aa * 0.10 + 4, bb * 0.38, 4));
                    mask *= 0.25 + 0.75 * Sm(-4.2, -0.6, px + 0.25 * pz + 1.0);
                    mask *= 1 - 0.65 * Sm(9, 18, pz);
                    // oclusao ambiente por 4 raios + luz dourada refletida pela esfera
                    double occ = 0;
                    for (int q = 0; q < 4; q++)
                    {
                        rays++;
                        double u1 = rnd.NextDouble(), u2 = rnd.NextDouble(), rr = Math.Sqrt(u1), ang = 6.2831853 * u2;
                        double hx = rr * Math.Cos(ang), hz = rr * Math.Sin(ang), hy = Math.Sqrt(1 - u1);
                        double qt;
                        if (HitSphere(px, 1e-3, pz, hx, hy, hz, out qt)) occ += 1;
                    }
                    double ao = 1 - 0.6 * occ / 4.0, gb = occ / 4.0, bao = 0.55 + 0.45 * gl, sh = diff * vis * mask;
                    double wr = (sh * 6.2 + ao * 0.07 + gb * 0.6) * bao, wg = (sh * 5.0 + ao * 0.18 + gb * 0.4) * bao, wb = (sh * 2.6 + ao * 0.24 + gb * 0.1) * bao;
                    ar += tr * cr * wr; ag += tg * cg * wg; ab += tb * cb * wb;
                    break;
                }
            }
            R = ar; G = ag; Bl = ab;
        }

        int Take()
        {
            lock (lk)
            {
                if (order == null)
                {
                    // espiral no sentido horario, do centro para fora
                    List<int> l = new List<int>();
                    int[] sdx = { 1, 0, -1, 0 }, sdy = { 0, 1, 0, -1 };
                    int sx = NBX / 2, sy = NBY / 2, sdir = 0, slen = 1, guard = 0;
                    l.Add(sy * NBX + sx);
                    while (l.Count < NB && guard++ < 10000)
                    {
                        for (int k = 0; k < 2; k++)
                        {
                            for (int st = 0; st < slen; st++)
                            {
                                sx += sdx[sdir]; sy += sdy[sdir];
                                if (sx >= 0 && sx < NBX && sy >= 0 && sy < NBY) l.Add(sy * NBX + sx);
                            }
                            sdir = (sdir + 1) & 3;
                        }
                        slen++;
                    }
                    order = l.ToArray(); SetupPass();
                }
                if (nextB < NB) { int b = order[nextB++]; bstate[b] = 1; return b; }
                if (doneB >= NB && (DateTime.UtcNow - finishedAt).TotalSeconds > 0.8)
                {
                    pass++; SetupPass();
                    nextB = 0; doneB = 0; passStart = DateTime.UtcNow;
                    for (int i = 0; i < NB; i++) bstate[i] = 0;
                    for (int i = 0; i < pix.Length; i++) pix[i] = unchecked((int)0xFF202020);
                }
                return -1;
            }
        }
        // v1.71: o render usa sorteios diferentes a cada vez, entao nada conferia a conta (o "0 errors" era sempre 0). Depois de cada bloco cada
        // thread refaz uma amostra FIXA da mesma cena (2048 raios, ~0,5% do bloco) e compara bit a bit com a referencia; a diferenca e erro do
        // processador. Os raios entram na contagem, entao a pontuacao continua comparavel
        static readonly object chkLk = new object(); static bool chkHas; static long chkRef;
        static long Sample(ref long rays)
        {
            Random rn = new Random(20261222); long h = 17;
            double pitch = 14.0 * Math.PI / 180.0, sp = Math.Sin(pitch), cp = Math.Cos(pitch);
            for (int i = 0; i < 2048; i++)
            {
                double u = (rn.NextDouble() * 2 - 1) * 0.5, v = (1 - rn.NextDouble() * 2) * 0.5, dx = u, dy = -sp + cp * v, dz = cp + sp * v, dl = Math.Sqrt(dx * dx + dy * dy + dz * dz), cr, cg, cb;
                Trace(0, 1.78, -5.8, dx / dl, dy / dl, dz / dl, rn, ref rays, out cr, out cg, out cb);
                unchecked { h = h * 31 + BitConverter.DoubleToInt64Bits(cr); h = h * 31 + BitConverter.DoubleToInt64Bits(cg); h = h * 31 + BitConverter.DoubleToInt64Bits(cb); }
            }
            return h;
        }
        static bool SampleOk(ref long rays)
        {
            if (!chkHas)
                lock (chkLk)
                    if (!chkHas)
                    {
                        long z = 0, a = Sample(ref z); for (int i = 0; i < 8; i++) { long c = Sample(ref z); if (c == a) break; a = c; }   // a referencia precisa sair igual duas vezes
                        chkRef = a; chkHas = true;
                    }
            return Sample(ref rays) == chkRef;
        }
        void CpuLoop()
        {
            Bench.PinNext();
            Random rnd = new Random(Th.Thread.CurrentThread.ManagedThreadId * 7919 + Environment.TickCount);
            while (!quit && !Bench.Stop)
            {
                int b = Take();
                if (b < 0) { Th.Thread.Sleep(30); continue; }
                int x0 = (b % NBX) * B, y0 = (b / NBX) * B; long rays = 0;
                double ex = camE0, ey = camE1, ez = camE2, fx = camF0, fy = camF1, fz = camF2, rx = camR0, rz = camR2, ux = camU0, uy = camU1, uz = camU2;
                double th = 0.5, asp = W / (double)H;
                for (int y = y0; y < y0 + B && !quit && !Bench.Stop; y++)
                    for (int x = x0; x < x0 + B; x++)
                    {
                        double sr = 0, sg = 0, sb = 0;
                        for (int s = 0; s < SPP; s++)
                        {
                            double u = ((x + rnd.NextDouble()) / W * 2 - 1) * asp * th, v = (1 - (y + rnd.NextDouble()) / H * 2) * th;
                            double dx = fx + rx * u + ux * v, dy = fy + uy * v, dz = fz + rz * u + uz * v, dl = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                            double cr, cg, cb;
                            Trace(ex, ey, ez, dx / dl, dy / dl, dz / dl, rnd, ref rays, out cr, out cg, out cb);
                            sr += cr; sg += cg; sb += cb;
                        }
                        int ir = (int)(255 * Math.Sqrt(Math.Min(1, 0.85 * sr / SPP))), ig = (int)(255 * Math.Sqrt(Math.Min(1, 0.85 * sg / SPP))), ib = (int)(255 * Math.Sqrt(Math.Min(1, 0.85 * sb / SPP)));
                        pix[y * W + x] = unchecked((int)0xFF000000) | (ir << 16) | (ig << 8) | ib;
                    }
                if (!quit && !Bench.Stop && !SampleOk(ref rays)) Th.Interlocked.Increment(ref Bench.Errors);
                Th.Interlocked.Add(ref Bench.Counter, rays);
                lock (lk) { bstate[b] = 2; doneB++; if (doneB >= NB) { finishedAt = DateTime.UtcNow; lastPass = (finishedAt - passStart).TotalSeconds; if (bestPass <= 0 || lastPass < bestPass) bestPass = lastPass; } }
            }
        }

        // ---------- desenho ----------
        static PointF Proj(double x, double y, double z, double ox, double oy, double sc, out double depth)
        {
            depth = z;
            double k = sc / (z + 4.2);
            return new PointF((float)(ox + x * k), (float)(oy - y * k));
        }

        void DrawFur(Graphics g, Rectangle r, double t)
        {
            double ay = t * 0.9, ax = 0.55 + 0.3 * Math.Sin(t * 0.5);
            double cay = Math.Cos(ay), say = Math.Sin(ay), cax = Math.Cos(ax), sax = Math.Sin(ax);
            double ox = r.X + r.Width / 2.0, oy = r.Y + r.Height / 2.0, sc = Math.Min(r.Width, r.Height) * 0.62;
            using (GraphicsPath gl = new GraphicsPath())
            {
                gl.AddEllipse((float)(ox - sc * 0.55), (float)(oy - sc * 0.55), (float)(sc * 1.1), (float)(sc * 1.1));
                using (PathGradientBrush pb = new PathGradientBrush(gl))
                {
                    pb.CenterColor = Color.FromArgb(70, 120, 30, 0); pb.SurroundColors = new Color[] { Color.FromArgb(0, 0, 0, 0) };
                    g.FillPath(pb, gl);
                }
            }
            for (int i = 0; i < HN; i++)
            {
                double u = hu[i], v = hv[i];
                double R = 1.0, rr = 0.42;
                double nx = Math.Cos(v) * Math.Cos(u), ny = Math.Sin(v), nz = Math.Cos(v) * Math.Sin(u);
                double px = (R + rr * Math.Cos(v)) * Math.Cos(u), py = rr * Math.Sin(v), pz = (R + rr * Math.Cos(v)) * Math.Sin(u);
                double len = 0.24 + 0.08 * Math.Sin(t * 4 + hs[i] * 6.28);
                double ex = px + nx * len + 0.03 * Math.Sin(t * 3 + i), ey = py + ny * len, ez = pz + nz * len;
                // gira em Y e depois em X
                double x1 = px * cay + pz * say, z1 = -px * say + pz * cay, y1 = py * cax - z1 * sax, z2 = py * sax + z1 * cax;
                double x2 = ex * cay + ez * say, z3 = -ex * say + ez * cay, y2 = ey * cax - z3 * sax, z4 = ey * sax + z3 * cax;
                double d1, d2;
                PointF a = Proj(x1, y1, z2, ox, oy, sc, out d1), b = Proj(x2, y2, z4, ox, oy, sc, out d2);
                int idx = (int)((1 - (d2 + 1.6) / 3.2) * 7); if (idx < 0) idx = 0; if (idx > 7) idx = 7;
                g.DrawLine(furPens[idx], a, b);
            }
        }

        // FPU: malha dourada deformada pelo campo de ondas calculado (em ponto flutuante) pelas threads, sobre um fundo cosmico dourado
        Bitmap fpuBg; Size fpuBgSz; Pen[] meshPen, meshGlow;

        Bitmap BuildFpuBg(int w, int h)
        {
            Bitmap bm = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            Random rd = new Random(5);
            using (Graphics g = Graphics.FromImage(bm))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                using (GraphicsPath gp = new GraphicsPath())
                {
                    gp.AddEllipse(-w * 0.2f, -h * 0.2f, w * 1.4f, h * 1.4f);
                    using (PathGradientBrush pb = new PathGradientBrush(gp))
                    {
                        pb.CenterColor = Color.FromArgb(40, 26, 12); pb.SurroundColors = new Color[] { Color.FromArgb(6, 4, 2) };
                        g.FillRectangle(pb, 0, 0, w, h);
                    }
                }
                // aneis fracos em volta do centro
                using (Pen rp = new Pen(Color.FromArgb(26, 255, 190, 90), 2f))
                    for (int i = 0; i < 5; i++) { float rr = Math.Min(w, h) * (0.3f + i * 0.09f); g.DrawEllipse(rp, w * 0.5f - rr * 1.15f, h * 0.52f - rr, rr * 2.3f, rr * 2); }
                // galaxias / brilhos
                double[][] gx = { new double[] { 0.23, 0.35, 70, 0.9 }, new double[] { 0.72, 0.32, 90, 1.0 }, new double[] { 0.485, 0.52, 110, 1.0 }, new double[] { 0.27, 0.71, 95, 1.0 }, new double[] { 0.9, 0.9, 30, 0.6 }, new double[] { 0.1, 0.62, 40, 0.5 } };
                foreach (double[] q in gx)
                {
                    float cx = (float)(q[0] * w), cy = (float)(q[1] * h), rr = (float)(q[2] * Math.Min(w, h) / 900.0 * 2);
                    using (GraphicsPath gp = new GraphicsPath())
                    {
                        gp.AddEllipse(cx - rr, cy - rr * 0.6f, rr * 2, rr * 1.2f);
                        using (PathGradientBrush pb = new PathGradientBrush(gp))
                        {
                            pb.CenterColor = Color.FromArgb((int)(210 * q[3]), 255, 190, 90); pb.SurroundColors = new Color[] { Color.FromArgb(0, 255, 150, 40) };
                            pb.CenterPoint = new PointF(cx, cy);
                            g.FillPath(pb, gp);
                        }
                    }
                    using (SolidBrush cb = new SolidBrush(Color.FromArgb((int)(255 * q[3]), 255, 235, 180))) g.FillEllipse(cb, cx - 3, cy - 3, 6, 6);
                }
                // estrelas
                for (int i = 0; i < w * h / 900; i++)
                {
                    int x = rd.Next(w), y = rd.Next(h), al = 40 + rd.Next(180);
                    Color c = rd.Next(5) == 0 ? Color.FromArgb(al, 255, 200, 110) : Color.FromArgb(al, 255, 245, 225);
                    using (SolidBrush sb = new SolidBrush(c)) g.FillRectangle(sb, x, y, rd.Next(14) == 0 ? 2 : 1, rd.Next(14) == 0 ? 2 : 1);
                }
                // tensores da relatividade geral (decoracao)
                using (Font fi = new Font("Times New Roman", Math.Max(16f, h / 28f), FontStyle.Italic), fs = new Font("Times New Roman", Math.Max(9f, h / 55f), FontStyle.Italic))
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(150, 205, 170, 105)))
                {
                    string[] sym = { "g", "g", "g", "R" }; double[][] pos = { new double[] { 0.08, 0.07 }, new double[] { 0.87, 0.14 }, new double[] { 0.15, 0.8 }, new double[] { 0.75, 0.8 } };
                    for (int i = 0; i < 4; i++)
                    {
                        float px = (float)(pos[i][0] * w), py = (float)(pos[i][1] * h);
                        g.DrawString(sym[i], fi, tb, px, py);
                        SizeF sz = g.MeasureString(sym[i], fi);
                        g.DrawString("μν", fs, tb, px + sz.Width * 0.55f, py + sz.Height * 0.55f);
                    }
                }
                using (Pen cp = new Pen(Color.FromArgb(110, 230, 190, 120)))
                {
                    float cx = w * 0.85f, cy = h * 0.65f; g.DrawLine(cp, cx - 9, cy, cx + 9, cy); g.DrawLine(cp, cx, cy - 9, cx, cy + 9);
                }
            }
            return bm;
        }

        double FieldAt(double u, double v)
        {
            if (u < 0) u = 0; else if (u > 1) u = 1; if (v < 0) v = 0; else if (v > 1) v = 1;
            return field[(int)(u * (FN - 1)) * FN + (int)(v * (FN - 1))];
        }

        void DrawWave(Graphics g, Rectangle r, double t)
        {
            if (meshPen == null)
            {
                meshPen = new Pen[8]; meshGlow = new Pen[8];
                for (int i = 0; i < 8; i++)
                {
                    double k = i / 7.0;
                    meshPen[i] = new Pen(Color.FromArgb((int)(150 + 105 * k), (int)(95 + 135 * k), (int)(25 + 105 * k)), 1.6f);
                    meshGlow[i] = new Pen(Color.FromArgb(34, 255, 175, 60), 5f);
                }
            }
            if (fpuBg == null || fpuBgSz.Width != Width || fpuBgSz.Height != Height)
            {
                if (fpuBg != null) fpuBg.Dispose();
                fpuBgSz = new Size(Math.Max(1, Width), Math.Max(1, Height)); fpuBg = BuildFpuBg(fpuBgSz.Width, fpuBgSz.Height);
            }
            g.DrawImageUnscaled(fpuBg, 0, 0);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int nc = 44, nr = 26;
            double cx = r.X + r.Width / 2.0, cy = r.Y + r.Height / 2.0 + 6, Wm = r.Width * 0.88, Hm = r.Height * 0.72;
            PointF[,] pt = new PointF[nc + 1, nr + 1]; double[,] hv = new double[nc + 1, nr + 1];
            for (int a = 0; a <= nc; a++)
                for (int b = 0; b <= nr; b++)
                {
                    double u = a / (double)nc, v = b / (double)nr;
                    double h = FieldAt(u, v), hx = FieldAt(v * 0.9 + 0.05, u * 0.9 + 0.05);
                    double X = cx + (u - 0.5) * Wm * (1 + 0.1 * h) + hx * Wm * 0.07;
                    double Y = cy + (v - 0.5) * Hm + h * Hm * 0.55;
                    pt[a, b] = new PointF((float)X, (float)Y); hv[a, b] = h;
                }
            for (int pass = 0; pass < 2; pass++)
                for (int a = 0; a <= nc; a++)
                    for (int b = 0; b <= nr; b++)
                    {
                        int ci = (int)Math.Max(0, Math.Min(7, (hv[a, b] + 0.45) / 0.9 * 7));
                        Pen pn = pass == 0 ? meshGlow[ci] : meshPen[ci];
                        if (a < nc) g.DrawLine(pn, pt[a, b], pt[a + 1, b]);
                        if (b < nr) g.DrawLine(pn, pt[a, b], pt[a, b + 1]);
                    }
        }

        void DrawCpu(Graphics g, Rectangle r)
        {
            System.Drawing.Imaging.BitmapData d = bmp.LockBits(new Rectangle(0, 0, W, H), System.Drawing.Imaging.ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            Marshal.Copy(pix, 0, d.Scan0, pix.Length);
            bmp.UnlockBits(d);
            float s = Math.Min(r.Width / (float)W, r.Height / (float)H);
            float w = W * s, h = H * s, x0 = r.X + (r.Width - w) / 2, y0 = r.Y + (r.Height - h) / 2;
            g.InterpolationMode = s < 1f ? InterpolationMode.HighQualityBilinear : InterpolationMode.NearestNeighbor;
            g.DrawImage(bmp, x0, y0, w, h);
            using (Pen p = new Pen(Color.White, 2f))
                for (int b = 0; b < NB; b++)
                    if (bstate[b] == 1) g.DrawRectangle(p, x0 + (b % NBX) * B * s, y0 + (b / NBX) * B * s, B * s, B * s);
            using (Pen fr = new Pen(Color.FromArgb(120, 120, 120))) g.DrawRectangle(fr, x0, y0, w, h);
            string st = "Render #" + (pass + 1) + "   " + SPP + " samples/pixel   blocks: " + doneB + "/" + NB + "   time: " + (doneB >= NB ? lastPass : (DateTime.UtcNow - passStart).TotalSeconds).ToString("0.0") + " s";
            if (lastPass > 0) st += "   last: " + lastPass.ToString("0.0") + " s   best: " + bestPass.ToString("0.0") + " s";
            TextRenderer.DrawText(g, st, SystemFonts.DefaultFont, new Point((int)x0 + 4, (int)y0 + 4), Color.White, Color.FromArgb(150, 0, 0, 0));
        }


        RamFx fx;
        static void DrawScroll(Graphics g, int x, int y, Color tint)
        {
            using (SolidBrush b = new SolidBrush(tint))
            using (Pen p = new Pen(Color.FromArgb(120, 70, 40)))
            using (Pen ln = new Pen(Color.FromArgb(150, 110, 80, 50)))
            {
                g.FillRectangle(b, x + 2, y + 2, 10, 11); g.DrawRectangle(p, x + 2, y + 2, 10, 11);
                g.FillEllipse(b, x, y, 14, 4); g.DrawEllipse(p, x, y, 14, 4);
                g.FillEllipse(b, x, y + 11, 14, 4); g.DrawEllipse(p, x, y + 11, 14, 4);
                g.DrawLine(ln, x + 4, y + 6, x + 10, y + 6); g.DrawLine(ln, x + 4, y + 9, x + 10, y + 9);
            }
        }

        // RAM: animacao de energia correndo pela placa-mãe e pelos pentes (esferas nos canos + raios) e, embaixo, os dados REAIS do teste:
        // padrao, passagem, blocos de 64 MB (a faixa fina no pe da arte mostra o estado real de cada bloco) e as palavras lidas da memoria agora
        void DrawRam(Graphics g, Rectangle r, double t)
        {
            if (fx == null) fx = new RamFx();
            fx.Step(t, Rate);
            byte[] st = Bench.RamState; int[] pr = Bench.RamProg; bool[] rbad = Bench.RamBad; int nb = st.Length;
            Color cWrite = Color.FromArgb(225, 215, 190), cVer = Color.FromArgb(245, 205, 90), cOk = Color.FromArgb(90, 200, 100), cBad = Color.FromArgb(235, 70, 60);
            int rw = r.Width - 20, ah = (int)(RamFx.AH * rw / (double)RamFx.AW), maxAh = Math.Max(80, r.Height * 62 / 100);
            if (ah > maxAh) { ah = maxAh; rw = (int)(RamFx.AW * ah / (double)RamFx.AH); }
            Rectangle map = new Rectangle(r.X + 10 + (r.Width - 20 - rw) / 2, r.Y + 6, rw, ah);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(18, 11, 6))) g.FillRectangle(bg, map);
            Bitmap art = RamFx.Art;
            if (art != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(art, map);
                g.PixelOffsetMode = PixelOffsetMode.Default;
                Region oc = g.Clip; g.SetClip(map);
                fx.Draw(g, new RectangleF(map.X, map.Y, map.Width, map.Height), Errors > 0);
                Bitmap ovl = RamFx.Over; if (ovl != null) g.DrawImage(ovl, map);   // brilho do vidro e luvas dos canos por cima das esferas
                g.Clip = oc; oc.Dispose();
            }
            // faixa real dos blocos de 64 MB
            Rectangle strip = new Rectangle(map.X, map.Bottom - 8, map.Width, 8);
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(200, 8, 8, 8))) g.FillRectangle(sb, strip);
            if (nb > 0)
            {
                float cw = strip.Width / (float)nb;
                using (SolidBrush br = new SolidBrush(cWrite))
                    for (int i = 0; i < nb; i++)
                    {
                        byte s0 = st[i]; int pg = i < pr.Length ? pr[i] : 0; float x = strip.X + i * cw;
                        bool rb = i < rbad.Length && rbad[i];   // v1.64: bloco que ja deu erro fica vermelho ate parar o teste
                        if (s0 == 3 || s0 == 4) { br.Color = s0 == 4 || rb ? cBad : cOk; g.FillRectangle(br, x + 1, strip.Y + 1, Math.Max(1f, cw - 2), strip.Height - 2); }
                        else if (s0 == 1 || s0 == 2)
                        {
                            if (rb) { br.Color = cBad; g.FillRectangle(br, x + 1, strip.Y + 1, Math.Max(1f, cw - 2), strip.Height - 2); }
                            br.Color = s0 == 1 ? cWrite : cVer; float w = Math.Max(1f, (cw - 2) * pg / 1000f); g.FillRectangle(br, x + 1, strip.Y + 1, w, strip.Height - 2);
                        }
                    }
            }
            using (Pen fp = new Pen(Color.FromArgb(125, 90, 55), 2f)) g.DrawRectangle(fp, map.X, map.Y, map.Width - 1, map.Height - 1);
            // painel de baixo: tema verde (terminal) com grade
            Rectangle low = new Rectangle(map.X, map.Bottom + 3, map.Width, Math.Max(40, r.Bottom - map.Bottom - 3));
            using (SolidBrush lb = new SolidBrush(Color.FromArgb(10, 26, 14))) g.FillRectangle(lb, low);
            using (Pen gp = new Pen(Color.FromArgb(22, 46, 28)))
            {
                for (int x = low.X + 14; x < low.Right; x += 28) g.DrawLine(gp, x, low.Y, x, low.Bottom);
                for (int y = low.Y + 14; y < low.Bottom; y += 28) g.DrawLine(gp, low.X, y, low.Right, y);
            }
            using (Pen fp = new Pen(Color.FromArgb(125, 90, 55), 2f)) g.DrawRectangle(fp, low.X, low.Y, low.Width - 1, low.Height - 1);
            using (Font lf = new Font("Consolas", 9.5f), inf = new Font("Consolas", 10.5f, FontStyle.Bold), hf = new Font("Consolas", 10f))
            {
                // legenda com os pergaminhos
                int lx = low.X + 10, ly = low.Y + 8;
                string[] lt = { "writing", "verifying", "verified, no error", "error" }; Color[] lc = { cWrite, cVer, cOk, cBad };
                for (int i = 0; i < 4; i++)
                {
                    DrawScroll(g, lx, ly, lc[i]);
                    string tx = lt[i]; TextRenderer.DrawText(g, tx, lf, new Point(lx + 20, ly), Color.FromArgb(235, 200, 140));
                    lx += 20 + TextRenderer.MeasureText(tx, lf).Width + 16;
                }
                string info = "Pattern: 0x" + Bench.RamPattern.ToString("X16") + "     Pass " + Bench.RamRound + "     Blocks: " + nb + " x 64 MB";
                TextRenderer.DrawText(g, info, inf, new Point(low.X + 10, ly + 26), Color.FromArgb(225, 150, 85));
                if (nb == 0) TextRenderer.DrawText(g, "Reserving the test memory...", hf, new Point(low.X + 10, ly + 54), Color.FromArgb(120, 170, 130));
                // palavras reais da memoria que esta sendo gravada/conferida agora
                long[] view = Bench.RamView; int vp = Bench.RamViewPos;
                if (view != null)
                {
                    int top = ly + 54, rowsHex = Math.Max(0, (low.Bottom - top - 4) / 17);
                    for (int row = 0; row < rowsHex; row++)
                    {
                        int idx = vp + row * 2;
                        if (idx + 1 >= view.Length) break;
                        string ln = "+0x" + ((long)idx * 8).ToString("X8") + "   0x" + view[idx].ToString("X16") + "   0x" + view[idx + 1].ToString("X16");
                        double f = Math.Max(0.55, 1 - row * 0.045);
                        TextRenderer.DrawText(g, ln, hf, new Point(low.X + 10, top + row * 17), Color.FromArgb((int)(100 * f), (int)(235 * f), (int)(120 * f)));
                    }
                }
                // painel da direita: informacoes do teste em tempo real
                if (nb > 0)
                {
                    int px = low.X + 478, pw = low.Right - px - 8, top2 = ly + 54, rowsI = Math.Max(0, (low.Bottom - top2 - 4) / 17);
                    if (pw > 120 && rowsI > 0)
                    {
                        int tn = Bench.RamTestNames.Length, ti = Math.Max(0, Math.Min(tn - 1, Bench.RamTest));
                        long tot = Errors, te = ti < Bench.RamTestErr.Length ? Bench.RamTestErr[ti] : 0, bm = Bench.RamBitMask;
                        double gb = Th.Interlocked.Read(ref Bench.RamChecked) / 1073741824.0;
                        Color cInf = Color.FromArgb(120, 225, 140), cBadT = Color.FromArgb(245, 90, 80), cHd = Color.FromArgb(245, 205, 90);
                        List<string[]> ln2 = new List<string[]>();   // {texto, cor: 0 normal, 1 destaque, 2 erro}
                        ln2.Add(new string[] { "Test " + (ti + 1) + "/" + tn + ": " + Bench.RamTestNames[ti], "1" });
                        ln2.Add(new string[] { "Cycle " + (Bench.RamCycle + 1) + "   " + (Bench.RamWait ? "Waiting (retention)..." : ""), "0" });
                        ln2.Add(new string[] { "Verified: " + gb.ToString("0.0") + " GB", "0" });
                        ln2.Add(new string[] { "Errors in this test: " + te + "   Total errors: " + tot, tot > 0 ? "2" : "0" });
                        ln2.Add(new string[] { "Failing bits: " + (bm == 0 ? "none" : "0x" + bm.ToString("X16")), bm != 0 ? "2" : "0" });
                        string[] lg = Bench.RamLogGet();
                        if (lg.Length > 0 && rowsI > 5)
                        {
                            ln2.Add(new string[] { "Last error:", "2" });
                            string e1 = lg[lg.Length - 1]; int k1 = e1.IndexOf(Bench.RamLogExp);
                            ln2.Add(new string[] { k1 > 0 ? e1.Substring(0, k1) : e1, "2" });
                            if (k1 > 0) ln2.Add(new string[] { e1.Substring(k1), "2" });
                        }
                        for (int row = 0; row < rowsI && row < ln2.Count; row++)
                            TextRenderer.DrawText(g, ln2[row][0], hf, new Rectangle(px, top2 + row * 17, pw, 17), ln2[row][1] == "2" ? cBadT : (ln2[row][1] == "1" ? cHd : cInf), TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                    }
                }
            }
        }

        List<double> ssdHist = new List<double>(); DateTime ssdHistT = DateTime.MinValue;
        double ssdAng, ssdArm, ssdLastT = -1;
        // SSD: grafico de velocidade em barras (esquerda), barra de progresso da fase (em cima) e um HD girando com a agulha balancando (direita)
        void DrawSsd(Graphics g, Rectangle r, double t)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if ((DateTime.UtcNow - ssdHistT).TotalMilliseconds >= 700) { ssdHistT = DateTime.UtcNow; ssdHist.Add(Rate); if (ssdHist.Count > 400) ssdHist.RemoveAt(0); }
            double dt = ssdLastT < 0 ? 0 : Math.Max(0, Math.Min(0.2, t - ssdLastT)); ssdLastT = t;
            int ph = Math.Max(0, Math.Min(4, Bench.SsdPhase)), smb = Math.Max(1, Bench.SsdMb);
            Color cW = Color.FromArgb(70, 150, 255), cR = Color.FromArgb(60, 200, 110), cK = Color.FromArgb(240, 200, 40);
            bool rn = ph == 2 || ph == 3;   // v1.71: a escrita 4K aparecia como "Sequential write (1 MB)", com a barra parada em 0
            Color acc = ph == 2 ? cK : (ph == 1 || ph == 4 ? cR : cW);
            string[] pn = { "Sequential write (1 MB)", "Sequential read (1 MB)", "Random 4K read", "Random 4K write", "Checking the data written (not measured)" };
            using (Font lf = new Font("Tahoma", 9f))
                TextRenderer.DrawText(g, pn[ph], lf, new Point(r.X + 14, r.Y + 2), acc);
            // barra de progresso brilhante
            Rectangle bar = new Rectangle(r.X + 10, r.Y + 24, r.Width - 20, 22);
            double pf = !rn ? Math.Min(1.0, (Bench.SsdPos + 1) / (double)smb) : (t * 0.35) % 1.0;
            using (GraphicsPath bp = Xp.Round(bar, 5))
            {
                using (LinearGradientBrush tb = new LinearGradientBrush(bar, Color.FromArgb(8, 12, 34), Color.FromArgb(26, 34, 78), 90f)) g.FillPath(tb, bp);
                int fw = (int)((bar.Width - 4) * pf);
                if (fw > 2)
                {
                    Rectangle fr = new Rectangle(bar.X + 2, bar.Y + 2, fw, bar.Height - 4);
                    using (LinearGradientBrush fb = new LinearGradientBrush(new Rectangle(bar.X + 2, bar.Y + 2, bar.Width - 4, bar.Height - 4), Color.FromArgb(10, 110, 50), Color.FromArgb(40, 100, 235), 0f))
                    {
                        ColorBlend cb = new ColorBlend(); cb.Positions = new float[] { 0f, 0.45f, 1f };
                        cb.Colors = new Color[] { Color.FromArgb(10, 110, 50), Color.FromArgb(30, 160, 140), Color.FromArgb(40, 100, 235) }; fb.InterpolationColors = cb;
                        Region oc = g.Clip; g.SetClip(fr); g.FillRectangle(fb, bar.X + 2, bar.Y + 2, bar.Width - 4, bar.Height - 4);
                        using (HatchBrush hb = new HatchBrush(HatchStyle.LightUpwardDiagonal, Color.FromArgb(34, 255, 255, 255), Color.Transparent)) g.FillRectangle(hb, fr);
                        using (LinearGradientBrush gl = new LinearGradientBrush(fr, Color.FromArgb(90, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f)) g.FillRectangle(gl, fr.X, fr.Y, fr.Width, fr.Height / 2);
                        using (SolidBrush dk = new SolidBrush(Color.FromArgb(40, 0, 0, 0))) g.FillRectangle(dk, fr.X, fr.Y + fr.Height * 3 / 4, fr.Width, fr.Height / 4 + 1);
                        g.Clip = oc; oc.Dispose();
                        using (SolidBrush cap = new SolidBrush(Color.FromArgb(150, 190, 255, 255))) g.FillRectangle(cap, fr.Right - 2, fr.Y, 2, fr.Height);
                    }
                }
                using (Pen bo = new Pen(Color.FromArgb(70, 82, 120))) g.DrawPath(bo, bp);
            }
            // HD (direita) e grafico (esquerda)
            int top = bar.Bottom + 10, gh = Math.Max(60, r.Bottom - top - 2);
            int hw = Math.Min((int)(gh * SsdFx.PW / (double)SsdFx.PH), (r.Width - 20) * 45 / 100);
            int hh = (int)(hw * SsdFx.PH / (double)SsdFx.PW);
            Rectangle hd = new Rectangle(r.Right - 10 - hw, top + (gh - hh) / 2, hw, hh);
            Rectangle gr = new Rectangle(r.X + 10, top, hd.X - r.X - 20, gh);
            using (LinearGradientBrush gb = new LinearGradientBrush(gr, Color.FromArgb(30, 30, 33), Color.FromArgb(17, 17, 19), 90f)) g.FillRectangle(gb, gr);
            using (Pen gp = new Pen(Color.FromArgb(58, 58, 62))) for (int i = 1; i < 4; i++) g.DrawLine(gp, gr.X, gr.Y + gr.Height * i / 4, gr.Right, gr.Y + gr.Height * i / 4);
            int cap2 = Math.Max(4, (gr.Width - 6) / 17), n0 = Math.Max(0, ssdHist.Count - cap2);
            if (ssdHist.Count - n0 > 0)
            {
                double mx = 1; for (int i = n0; i < ssdHist.Count; i++) if (ssdHist[i] > mx) mx = ssdHist[i];
                mx *= 1.03;
                using (LinearGradientBrush bb = new LinearGradientBrush(new PointF(0, gr.Y), new PointF(0, gr.Bottom), Color.FromArgb(140, 30, 60), Color.FromArgb(25, 120, 60)))
                {
                    ColorBlend cb = new ColorBlend(); cb.Positions = new float[] { 0f, 0.12f, 0.28f, 0.45f, 0.62f, 0.8f, 1f };
                    cb.Colors = new Color[] { Color.FromArgb(140, 30, 60), Color.FromArgb(215, 40, 45), Color.FromArgb(240, 120, 30), Color.FromArgb(250, 215, 30), Color.FromArgb(150, 205, 50), Color.FromArgb(45, 170, 75), Color.FromArgb(25, 120, 60) };
                    bb.InterpolationColors = cb;
                    using (SolidBrush hl = new SolidBrush(Color.FromArgb(40, 255, 255, 255)))
                        for (int i = n0; i < ssdHist.Count; i++)
                        {
                            int bh = Math.Max(1, (int)(ssdHist[i] / mx * (gr.Height - 4)));
                            int bx = gr.X + 3 + (i - n0) * 17;
                            g.FillRectangle(bb, bx, gr.Bottom - 1 - bh, 14, bh);
                            g.FillRectangle(hl, bx, gr.Bottom - 1 - bh, 2, bh);
                        }
                }
            }
            using (Pen fp = new Pen(Color.FromArgb(60, 60, 70))) g.DrawRectangle(fp, gr);
            // disco girando e agulha balancando
            ssdAng = (ssdAng + dt * (200 + Math.Min(Math.Max(Rate, 0), 600) * 0.5)) % 360;
            double sw = rn ? 2.6 * Math.Sin(t * 7.3) * Math.Sin(t * 1.9 + 1) + 0.9 * Math.Sin(t * 13.1) : 1.1 * Math.Sin(t * 2.3) + 0.45 * Math.Sin(t * 5.7);
            ssdArm = sw;
            SsdFx.Draw(g, hd, ssdAng, ssdArm);
            using (Pen fp = new Pen(Color.FromArgb(60, 60, 70))) g.DrawRectangle(fp, hd);
        }


        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Color.FromArgb(10, 10, 12));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            double t = (DateTime.UtcNow - t0).TotalSeconds;
            frames++;
            if ((DateTime.UtcNow - fpsT).TotalSeconds >= 1) { fps = frames / (DateTime.UtcNow - fpsT).TotalSeconds; frames = 0; fpsT = DateTime.UtcNow; }
            Rectangle area = new Rectangle(10, 34, Width - 20, Height - 34 - 74);
            if (!HudOnly) switch (Kind)
            {
                case 0: DrawFur(g, area, t); break;
                case 1: DrawCpu(g, area); break;
                case 2: DrawWave(g, area, t); break;
                case 3: DrawRam(g, area, t); break;
                default: DrawSsd(g, area, t); break;
            }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Font f = new Font("Tahoma", 10f, FontStyle.Bold), fb = new Font("Tahoma", 16f, FontStyle.Bold), fs = new Font("Tahoma", 8.25f))
            {
                TextRenderer.DrawText(g, Names[Kind < 5 ? Kind : 0], f, new Point(12, 8), Color.FromArgb(255, 200, 60));
                string rt = Rate.ToString("0.0") + " " + Unit;
                TextRenderer.DrawText(g, rt, fb, new Point(12, Height - 70), Kind == 2 ? Color.FromArgb(255, 226, 150) : Color.White);
                string tt = double.IsNaN(Temp) ? "-" : Temp.ToString("0") + " °C";
                int es = (int)Elapsed, tot = (int)Total;
                string tm2 = (es / 60).ToString("00") + ":" + (es % 60).ToString("00") + (tot > 0 ? " / " + (tot / 60).ToString("00") + ":" + (tot % 60).ToString("00") : "");
                string info = "Temperature: " + tt + "     Time: " + tm2 + "     " + ErrText + (Kind == 0 || Kind == 2 ? "     Render FPS: " + fps.ToString("0") : "") + (Kind == 1 ? "     Score: " + (Rate * 100).ToString("0") + " pts" : "");
                TextRenderer.DrawText(g, info, fs, new Point(12, Height - 36), Kind == 2 ? Color.FromArgb(225, 190, 110) : Color.FromArgb(200, 200, 200));
                if (!string.IsNullOrEmpty(Extra)) TextRenderer.DrawText(g, Extra, fs, new Point(12, Height - 20), Color.FromArgb(150, 150, 150));
            }
        }
    }

    class RenderForm : XpForm
    {
        public BenchCanvas Cv; public RenderHost Gl;
        public RenderForm(int kind, int threads)
        {
            Text = "BunoTunner - Test render (Esc closes and stops)";
            Size = kind == 1 ? new Size(720, 760) : (kind == 2 ? new Size(900, 740) : ((kind == 3 || kind == 4) ? new Size(880, 700) : new Size(700, 560)));
            Cv = new BenchCanvas(kind, threads);
            if (kind == 0)
            {
                Cv.HudOnly = true; Cv.Dock = DockStyle.Bottom; Cv.Height = 10; Cv.Visible = false;
                if (Bench.GpuApi == 1 || Bench.GpuApi == 2)
                {
                    // Vulkan / DirectX 12: render em outro processo, encaixado aqui; o HUD fica numa faixa embaixo
                    ApiHost ah = new ApiHost(Bench.GpuApi); ah.Dock = DockStyle.Fill; ah.Hud = Cv; Gl = ah;
                    Text = "BunoTunner - Test render on " + ah.ApiName + " (Esc closes and stops)";
                    ApiHud hud = new ApiHud(ah, Cv); hud.Dock = DockStyle.Bottom;
                    Controls.Add(ah); Controls.Add(hud); Controls.Add(Cv);
                }
                else
                {
                    Gl = new GlCanvas(); Gl.Dock = DockStyle.Fill; Gl.Hud = Cv;
                    Controls.Add(Gl); Controls.Add(Cv);
                }
            }
            else { Cv.Dock = DockStyle.Fill; Controls.Add(Cv); }
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };
            if (kind == 1)
            {
                ContextMenuStrip cm = new ContextMenuStrip();
                cm.Items.Add("Save render image (PNG)", null, delegate { Cv.SavePng(); });
                Cv.ContextMenuStrip = cm;
            }
        }
    }

    static class Tpu
    {
        public static string Query(string name, bool gpu)
        {
            string n = name ?? "";
            n = Regex.Replace(n, @"\((R|TM)\)", "", RegexOptions.IgnoreCase);
            n = Regex.Replace(n, @"@.*$", "");
            n = Regex.Replace(n, @"\bwith\b.*$", "", RegexOptions.IgnoreCase);
            n = Regex.Replace(n, @"\b\d+(st|nd|rd|th) Gen\b", "", RegexOptions.IgnoreCase);
            n = Regex.Replace(n, @"\b\d+-Core\b", "", RegexOptions.IgnoreCase);
            n = Regex.Replace(n, @"\b(NVIDIA|GeForce|AMD|Intel|Corporation|Graphics|Processor|CPU|Series)\b", "", RegexOptions.IgnoreCase);
            n = Regex.Replace(n, @"\s+", " ").Trim();
            return n;
        }
        public static void Open(string name, bool gpu, IWin32Window owner)
        {
            string q = Query(name, gpu);
            if (q.Length == 0) { MessageBox.Show(owner, "Hardware name not identified.", "BunoTunner"); return; }
            string url = "https://www.techpowerup.com/" + (gpu ? "gpu-specs/" : "cpu-specs/") + "?q=" + Uri.EscapeDataString(q);
            try { ProcessStartInfo psi = new ProcessStartInfo(url); psi.UseShellExecute = true; Proc.Open(psi); }
            catch (Exception ex) { MessageBox.Show(owner, "Could not open the browser: " + ex.Message, "BunoTunner"); }
        }
    }

    // ------------------------------------------------------------------
    //  Motor dos testes de estresse (GPU, CPU, FPU, RAM, SSD)
    // ------------------------------------------------------------------
    static class Bench
    {
        public static volatile bool Stop;
        public static int FurCount = 250000;
        public static int GpuApi;            // 0 OpenGL, 1 Vulkan, 2 DirectX 12
        public static string GpuName = "";   // placa escolhida (o render em Vulkan/DX12 abre nela)
        static readonly string[] VendorWords = { "nvidia", "amd", "intel", "corporation", "graphics", "series", "generation", "laptop", "gpu", "pcie", "sse2", "microsoft" };
        static readonly string[] ModelSuffix = { "ti", "super", "xt", "xtx", "gre" };
        static List<string> NameTokens(string s)
        {
            List<string> l = new List<string>();
            if (string.IsNullOrEmpty(s)) return l;
            int sl = s.IndexOf('/'); if (sl > 0) s = s.Substring(0, sl);
            foreach (string w in Regex.Split(s.ToLower(), "[^a-z0-9]+"))
                if (w.Length >= 2 && Array.IndexOf(VendorWords, w) < 0 && w != "r" && w != "tm") l.Add(w);
            return l;
        }
        // compara o nome da GPU (WMI/NVML) com o do OpenGL/OpenCL, tolerando diferencas de formato
        public static bool GpuNameMatch(string a, string b)
        {
            List<string> ta = NameTokens(a), tb = NameTokens(b);
            if (ta.Count == 0 || tb.Count == 0) return false;
            // v1.66: o sufixo do modelo tem de bater dos dois lados ("RTX 4070" nao e a "RTX 4070 Ti", "RX 6600" nao e a "RX 6600 XT")
            foreach (string sf in ModelSuffix) if (ta.Contains(sf) != tb.Contains(sf)) return false;
            List<string> small = ta.Count <= tb.Count ? ta : tb, big = ta.Count <= tb.Count ? tb : ta;
            int hit = 0;
            foreach (string w in small) if (big.Contains(w)) hit++;
            return hit == small.Count || (hit >= 2 && hit * 10 >= small.Count * 8);
        }
        public static long Counter, Errors;
        public static volatile string Extra = "", Fail, Note;   // Note (v1.71): aviso do motor para o usuario, mostrado uma vez
        public static volatile bool DriverLost;                 // v1.71: o driver de video parou de responder no meio do teste
        // o erro do render e de driver que caiu? (dispositivo removido/reiniciado no DirectX, VK_ERROR_DEVICE_LOST, contexto perdido, processo do render encerrado)
        public static bool IsLost(string e)
        {
            e = e ?? "";
            foreach (string k in new string[] { "device removed", "0x887A0005", "0x887A0006", "0x887A0007", "0x887A0020", "VkResult -4)", "context lost", "render process ended" })
                if (e.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }
        // estado REAL dos testes de RAM e SSD (o desenho do render le estes campos)
        public const int RamChunk = 8 * 1024 * 1024;                    // palavras de 8 bytes por bloco (64 MB)
        public static volatile byte[] RamState = new byte[0];            // por bloco: 0 parado, 1 gravando, 2 conferindo, 3 conferido sem erro, 4 com erro
        public static volatile bool[] RamBad = new bool[0];              // v1.64: bloco que ja deu erro (fica vermelho ate parar o teste)
        // v1.64: fim da conferencia do bloco: erro marca o bloco para sempre; parado no meio nao vira "conferido sem erro"
        static void RamMark(int idx, long bad)
        {
            bool[] rb = RamBad;
            if (bad > 0 && idx < rb.Length) rb[idx] = true;
            if (idx < rb.Length && rb[idx]) RamState[idx] = 4;
            else if (!Stop) RamState[idx] = 3;
        }
        public static volatile int[] RamProg = new int[0];               // 0..1000 dentro da fase atual do bloco
        public static volatile int RamRound, RamViewPos; public static long RamPattern;
        public static volatile long[] RamView;                           // bloco que a primeira thread esta gravando/conferindo agora
        public static readonly string[] RamTestNames = { "Address XOR pattern", "Walking ones", "Walking zeros", "Pseudo-random", "Moving inversions", "AB-BA mirror", "Block move", "Modulo 20", "Retention (refresh)" };
        public static volatile int RamTest, RamCycle; public static volatile bool RamWait;   // teste atual (da 1a thread), ciclos completos, aguardando na retencao
        public static long RamChecked, RamBitMask; public static long[] RamTestErr = new long[9];
        static readonly List<string> ramLog = new List<string>(); static readonly object ramLk = new object();
        public static string[] RamLogGet() { lock (ramLk) { return ramLog.ToArray(); } }
        public const string RamLogExp = "  expected";   // separa "bloco e posicao" de "esperado e lido" na linha do erro
        static void RamLogErr(int test, int blk, long off, long exp, long got)
        {
            lock (ramLk)
            {
                RamBitMask |= exp ^ got;
                ramLog.Add("block " + blk + " +0x" + off.ToString("X8") + RamLogExp + " 0x" + exp.ToString("X16") + "  read 0x" + got.ToString("X16"));
                if (ramLog.Count > 6) ramLog.RemoveAt(0);
            }
        }
        public static volatile byte[] SsdMap = new byte[128];            // mapa do arquivo de teste: 0 intocado, 1 gravado, 2 lido e conferido, 3 erro
        public static int[] SsdHit = new int[512];                       // ultimo acesso 4K aleatorio por regiao do arquivo (TickCount)
        public static volatile int SsdPhase, SsdMb, SsdPos;              // fase: 0 escrita seq, 1 leitura seq, 2 leitura 4K aleatoria, 3 escrita 4K aleatoria, 4 conferencia
        static int alive;
        public static bool Alive { get { return Th.Interlocked.CompareExchange(ref alive, 0, 0) > 0; } }

        [StructLayout(LayoutKind.Sequential)]
        struct MemStatus
        {
            public uint dwLength, dwMemoryLoad;
            public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
        }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MemStatus m);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool ReadFile(IntPtr h, IntPtr buf, uint n, out uint read, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool WriteFile(IntPtr h, IntPtr buf, uint n, out uint written, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetFilePointerEx(IntPtr h, long dist, out long newPos, uint method);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        public static long AvailPhys()
        {
            MemStatus m = new MemStatus();
            m.dwLength = (uint)Marshal.SizeOf(typeof(MemStatus));
            return GlobalMemoryStatusEx(ref m) ? (long)m.ullAvailPhys : 0;
        }

        [DllImport("psapi.dll")] static extern bool EmptyWorkingSet(IntPtr h);
        // ao terminar o teste de RAM: solta as referencias, forca o coletor (compactando a area de objetos grandes) e devolve a memoria ao Windows
        // ---- mais de 64 processadores logicos (Threadripper / Xeon): o .NET Framework so enxerga o 1o grupo de 64 ----
        [DllImport("kernel32.dll")] static extern ushort GetActiveProcessorGroupCount();
        [DllImport("kernel32.dll")] static extern uint GetActiveProcessorCount(ushort group);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
        [StructLayout(LayoutKind.Sequential)] struct GROUP_AFFINITY { public UIntPtr Mask; public ushort Group; public ushort R0, R1, R2; }
        [DllImport("kernel32.dll")] static extern bool SetThreadGroupAffinity(IntPtr thread, ref GROUP_AFFINITY ga, IntPtr prev);
        // total de processadores logicos de TODOS os grupos
        public static int LogicalAll
        {
            get
            {
                try { uint n = GetActiveProcessorCount(0xFFFF); if (n > 0) return (int)n; } catch (Exception) { }
                return Environment.ProcessorCount;
            }
        }
        // poe a thread numero i no grupo de processadores certo (so faz algo quando ha mais de 1 grupo)
        public static void PinGroup(int i)
        {
            try
            {
                int groups = GetActiveProcessorGroupCount();
                if (groups <= 1 || i < 0) return;
                int g = 0, k = i % Math.Max(1, LogicalAll);
                for (; g < groups; g++) { int n = (int)GetActiveProcessorCount((ushort)g); if (k < n) break; k -= n; }
                if (g >= groups) return;
                int cnt = (int)GetActiveProcessorCount((ushort)g);
                ulong mask = cnt >= 64 ? ulong.MaxValue : ((1UL << cnt) - 1UL);
                GROUP_AFFINITY ga = new GROUP_AFFINITY(); ga.Group = (ushort)g; ga.Mask = new UIntPtr(mask);
                SetThreadGroupAffinity(GetCurrentThread(), ref ga, IntPtr.Zero);
            }
            catch (Exception) { }
        }
        static int pinSeq = -1;
        public static void PinNext() { PinGroup(Th.Interlocked.Increment(ref pinSeq)); }
        public static void ResetPin() { pinSeq = -1; }

        // so devolve a memoria livre ao Windows (sem mexer nos dados do teste de RAM)
        public static void GcRelease()
        {
            try
            {
                System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(2, GCCollectionMode.Forced, true); GC.WaitForPendingFinalizers(); GC.Collect(2, GCCollectionMode.Forced, true);
                EmptyWorkingSet(System.Diagnostics.Process.GetCurrentProcess().Handle);
            }
            catch (Exception) { }
        }
        static void RamRelease()
        {
            RamView = null; RamState = new byte[0]; RamProg = new int[0]; RamBad = new bool[0];
            try
            {
                System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(2, GCCollectionMode.Forced, true); GC.WaitForPendingFinalizers(); GC.Collect(2, GCCollectionMode.Forced, true);
                EmptyWorkingSet(System.Diagnostics.Process.GetCurrentProcess().Handle);
            }
            catch (Exception) { }
        }
        static void Spawn(Th.ParameterizedThreadStart fn, object arg, string name)
        {
            Th.Interlocked.Increment(ref alive);
            Th.Thread t = new Th.Thread(delegate(object o)
            {
                try { fn(o); }
                catch (Exception ex) { Fail = name + ": " + ex.Message; }
                finally { if (Th.Interlocked.Decrement(ref alive) == 0 && name == "bench-ram") RamRelease(); }
            });
            t.IsBackground = true; t.Priority = Th.ThreadPriority.BelowNormal; t.Name = name;
            t.Start(arg);
        }

        // v1.66: tamanho do teste de RAM (o maximo possivel, deixando uma reserva para o Windows), em blocos de 64 MB por thread; 0 = pouca memoria livre
        public static long RamPlan(out int th, out int nPer)
        {
            long avail = AvailPhys();
            long total = avail - Math.Max(640L * 1048576L, avail / 10);
            th = Math.Max(1, Math.Min(8, Environment.ProcessorCount / 2));
            long per = total / th;
            nPer = (int)Math.Max(1, per / (RamChunk * 8L));
            if (total < 128L * 1048576L) return 0;
            return (long)th * nPer * RamChunk * 8L;
        }
        // v1.66: passadas do teste de RAM (passada = a bateria inteira de 9 testes); 0 = sem fim
        public static volatile int RamPassTarget;
        public static long RamTotal;                                    // bytes testados (todas as threads)
        public static volatile int[] RamThreadPasses = new int[0];       // passadas completas de cada thread
        public static int RamPassesDone
        {
            get { int[] a = RamThreadPasses; if (a == null || a.Length == 0) return 0; int m = int.MaxValue; foreach (int v in a) m = Math.Min(m, v); return m; }
        }

        // kind: 0 GPU, 1 CPU, 2 FPU, 3 RAM, 4 SSD
        public static void Start(int kind, int threads, int ramPct, string drive, int ssdMb, string gpuName)
        {
            Stop = false; Counter = 0; Errors = 0; Extra = ""; Fail = null; Note = null; DriverLost = false;
            switch (kind)
            {
                case 0:
                    Spawn(delegate(object o) { GpuRun((string)o); }, gpuName, "bench-gpu");
                    break;
                case 1:
                    for (int i = 0; i < threads; i++) Spawn(CpuWorker, i, "bench-cpu");
                    break;
                case 2:
                    for (int i = 0; i < threads; i++) Spawn(FpuWorker, i, "bench-fpu");
                    break;
                case 3:
                    {
                        int th, nPer;
                        long total = RamPlan(out th, out nPer);
                        if (total <= 0) { Fail = "Not enough free memory for the test."; break; }
                        long per = total / th;
                        RamState = new byte[th * nPer]; RamProg = new int[th * nPer]; RamBad = new bool[th * nPer]; RamRound = 0; RamView = null; RamViewPos = 0;
                        RamTest = 0; RamCycle = 0; RamWait = false; RamChecked = 0; RamBitMask = 0; RamTestErr = new long[9]; lock (ramLk) { ramLog.Clear(); }
                        RamThreadPasses = new int[th]; RamTotal = total;
                        for (int i = 0; i < th; i++) { int bi = i * nPer; Spawn(delegate(object o) { RamWorker(per, bi, nPer); }, i, "bench-ram"); }
                        Extra = "Using " + (total >> 20) + " MB in " + th + " thread(s)";
                        break;
                    }
                case 4:
                    Spawn(delegate(object o) { SsdRun(drive, ssdMb); }, null, "bench-ssd");
                    break;
            }
        }

        // ---------- CPU (inteiros) ----------
        [MethodImpl(MethodImplOptions.NoInlining)]
        static ulong IntKernel(ulong x, int n)
        {
            ulong acc = 0;
            for (int i = 0; i < n; i++)
            {
                x ^= x << 13; x ^= x >> 7; x ^= x << 17;
                acc += x * 0x9E3779B97F4A7C15UL;
                acc = (acc << 5) | (acc >> 59);
            }
            return acc ^ x;
        }
        static void CpuWorker(object o)
        {
            if (o is int) PinGroup((int)o);
            const int N = 1500000;
            ulong seed = 0x123456789ABCDEFUL;
            ulong refv = IntKernel(seed, N);
            while (!Stop)
            {
                if (IntKernel(seed, N) != refv) Th.Interlocked.Increment(ref Errors);
                Th.Interlocked.Add(ref Counter, (long)N * 10);
            }
        }

        // ---------- FPU (matrizes de double) ----------
        [MethodImpl(MethodImplOptions.NoInlining)]
        static double Mat(double[] a, double[] b, double[] c, int n)
        {
            Array.Clear(c, 0, c.Length);
            for (int i = 0; i < n; i++)
                for (int k = 0; k < n; k++)
                {
                    double aik = a[i * n + k];
                    int bi = k * n, ci = i * n;
                    for (int j = 0; j < n; j++) c[ci + j] += aik * b[bi + j];
                }
            double s = 0;
            for (int i = 0; i < c.Length; i++) s += c[i];
            return s;
        }
        static void FpuWorker(object o)
        {
            if (o is int) PinGroup((int)o);
            const int M = 96;
            double[] a = new double[M * M], b = new double[M * M], c = new double[M * M];
            for (int i = 0; i < a.Length; i++) { a[i] = ((i * 37) % 101) / 101.0 + 0.5; b[i] = ((i * 53) % 89) / 89.0 + 0.25; }
            double refv = Mat(a, b, c, M);
            while (!Stop)
            {
                if (Mat(a, b, c, M) != refv) Th.Interlocked.Increment(ref Errors);
                Th.Interlocked.Add(ref Counter, 2L * M * M * M);
            }
        }

        // ---------- RAM ----------
        // ---------- RAM: bateria de testes (varios padroes, espelho, movimento de bloco, retencao) ----------
        // modos de preenchimento: 0 endereco XOR padrao, 1 bit caminhando 1, 2 bit caminhando 0, 3 pseudoaleatorio, 4 constante p, 5 constante ~p, 6 modulo 20
        static void RamFill(long[] b, int s0, int e0, int mode, long p, ref ulong rs, int sh)
        {
            switch (mode)
            {
                case 0: for (int i = s0; i < e0; i++) b[i] = p ^ i; break;
                case 1: for (int i = s0; i < e0; i++) b[i] = 1L << (i & 63); break;
                case 2: for (int i = s0; i < e0; i++) b[i] = ~(1L << (i & 63)); break;
                case 3: { ulong x = rs; for (int i = s0; i < e0; i++) { x ^= x << 13; x ^= x >> 7; x ^= x << 17; b[i] = (long)x; } rs = x; break; }
                case 4: for (int i = s0; i < e0; i++) b[i] = p; break;
                case 5: for (int i = s0; i < e0; i++) b[i] = ~p; break;
                default: { int m = (s0 + sh) % 20; for (int i = s0; i < e0; i++) { b[i] = m == 0 ? p : ~p; if (++m == 20) m = 0; } break; }
            }
        }
        static long RamCheck(long[] b, int s0, int e0, int mode, long p, ref ulong rs, int sh, int test, int blk)
        {
            long bad = 0, e, v;
            switch (mode)
            {
                case 0: for (int i = s0; i < e0; i++) { e = p ^ i; v = b[i]; if (v != e) { if (++bad <= 3) RamLogErr(test, blk, (long)i * 8, e, v); } } break;
                case 1: for (int i = s0; i < e0; i++) { e = 1L << (i & 63); v = b[i]; if (v != e) { if (++bad <= 3) RamLogErr(test, blk, (long)i * 8, e, v); } } break;
                case 2: for (int i = s0; i < e0; i++) { e = ~(1L << (i & 63)); v = b[i]; if (v != e) { if (++bad <= 3) RamLogErr(test, blk, (long)i * 8, e, v); } } break;
                case 3: { ulong x = rs; for (int i = s0; i < e0; i++) { x ^= x << 13; x ^= x >> 7; x ^= x << 17; e = (long)x; v = b[i]; if (v != e) { if (++bad <= 3) RamLogErr(test, blk, (long)i * 8, e, v); } } rs = x; break; }
                case 4: for (int i = s0; i < e0; i++) { v = b[i]; if (v != p) { if (++bad <= 3) RamLogErr(test, blk, (long)i * 8, p, v); } } break;
                case 5: { long q = ~p; for (int i = s0; i < e0; i++) { v = b[i]; if (v != q) { if (++bad <= 3) RamLogErr(test, blk, (long)i * 8, q, v); } } break; }
                default: { int m = (s0 + sh) % 20; for (int i = s0; i < e0; i++) { e = m == 0 ? p : ~p; v = b[i]; if (v != e) { if (++bad <= 3) RamLogErr(test, blk, (long)i * 8, e, v); } if (++m == 20) m = 0; } break; }
            }
            return bad;
        }
        static void RamStep(int idx, int e0, int len, int s0, bool lead) { RamProg[idx] = (int)(e0 * 1000L / len); if (lead) RamViewPos = s0; }

        // escreve o bloco inteiro com "mode" (fase 1) e depois confere (fase 2); devolve os erros
        static long RamWriteCheck(long[] b, int idx, int mode, long p, int sh, int test, bool lead, ulong seed)
        {
            const int SL = 1 << 16; int N = b.Length; long bad = 0; ulong rs = seed;
            RamState[idx] = 1;
            for (int s0 = 0; s0 < N && !Stop; s0 += SL) { int e0 = Math.Min(N, s0 + SL); RamFill(b, s0, e0, mode, p, ref rs, sh); RamStep(idx, e0, N, s0, lead); }
            Th.Interlocked.Add(ref Counter, (long)N * 8);
            RamState[idx] = 2; RamProg[idx] = 0; rs = seed; long chk = 0;
            for (int s0 = 0; s0 < N && !Stop; s0 += SL) { int e0 = Math.Min(N, s0 + SL); bad += RamCheck(b, s0, e0, mode, p, ref rs, sh, test, idx); chk += e0 - s0; RamStep(idx, e0, N, s0, lead); }
            Th.Interlocked.Add(ref Counter, (long)N * 8); Th.Interlocked.Add(ref RamChecked, chk * 8);   // v1.66: "Verificado" so soma o que foi conferido (parado no meio = menos)
            return bad;
        }

        // inversao movel: p ascendente; confere p e grava ~p ascendente; confere ~p e grava p descendente; confere p
        static long RamMoveInv(long[] b, int idx, long p, int test, bool lead)
        {
            const int SL = 1 << 16; int N = b.Length; long bad = 0, q = ~p, v; ulong rs = 0;
            RamState[idx] = 1;
            for (int s0 = 0; s0 < N && !Stop; s0 += SL) { int e0 = Math.Min(N, s0 + SL); RamFill(b, s0, e0, 4, p, ref rs, 0); RamStep(idx, e0, N, s0, lead); }
            RamState[idx] = 2; RamProg[idx] = 0; long chk = 0;
            for (int s0 = 0; s0 < N && !Stop; s0 += SL)
            {
                int e0 = Math.Min(N, s0 + SL);
                for (int i = s0; i < e0; i++) { v = b[i]; if (v != p) { if (++bad <= 3) RamLogErr(test, idx, (long)i * 8, p, v); } b[i] = q; }
                chk += e0 - s0;
                RamStep(idx, e0, N, s0, lead);
            }
            RamProg[idx] = 0;
            for (int e0 = N; e0 > 0 && !Stop; e0 -= SL)
            {
                int s0 = Math.Max(0, e0 - SL);
                for (int i = e0 - 1; i >= s0; i--) { v = b[i]; if (v != q) { if (++bad <= 3) RamLogErr(test, idx, (long)i * 8, q, v); } b[i] = p; }
                chk += e0 - s0;
                RamStep(idx, e0, N, s0, lead);
            }
            RamProg[idx] = 0; ulong r2 = 0;
            for (int s0 = 0; s0 < N && !Stop; s0 += SL) { int e0 = Math.Min(N, s0 + SL); bad += RamCheck(b, s0, e0, 4, p, ref r2, 0, test, idx); chk += e0 - s0; RamStep(idx, e0, N, s0, lead); }
            Th.Interlocked.Add(ref Counter, (long)N * 8 * 6); Th.Interlocked.Add(ref RamChecked, chk * 8);   // v1.66: so o que foi conferido
            return bad;
        }

        // espelho AB-BA: a metade A troca de lugar com a metade B (invertida) varias vezes; no fim (numero par de trocas) tudo tem de estar igual ao original
        static long RamMirror(long[] b, int idx, long p, int test, bool lead)
        {
            const int SL = 1 << 16; int N = b.Length, H = N / 2; long bad = 0; ulong rs = 0;
            RamState[idx] = 1;
            for (int s0 = 0; s0 < N && !Stop; s0 += SL) { int e0 = Math.Min(N, s0 + SL); RamFill(b, s0, e0, 0, p, ref rs, 0); RamStep(idx, e0, N, s0, lead); }
            RamState[idx] = 2;
            for (int k = 0; k < 4 && !Stop; k++)
                for (int s0 = 0; s0 < H && !Stop; s0 += SL)
                {
                    int e0 = Math.Min(H, s0 + SL);
                    for (int i = s0; i < e0; i++) { int j = N - 1 - i; long t = b[i]; b[i] = b[j]; b[j] = t; }
                    RamProg[idx] = (int)(((long)k * H + e0) * 1000L / ((long)4 * H)); if (lead) RamViewPos = s0;
                }
            RamProg[idx] = 0; long chk = 0;
            for (int s0 = 0; s0 < N && !Stop; s0 += SL) { int e0 = Math.Min(N, s0 + SL); bad += RamCheck(b, s0, e0, 0, p, ref rs, 0, test, idx); chk += e0 - s0; RamStep(idx, e0, N, s0, lead); }
            Th.Interlocked.Add(ref Counter, (long)N * 8 * 10); Th.Interlocked.Add(ref RamChecked, chk * 8);   // v1.66: so o que foi conferido
            return bad;
        }

        // movimento de bloco (estilo MemTest86): copia a 1a metade para a 2a com Array.Copy e confere as duas contra o padrao
        static long RamBlockMove(long[] b, int idx, long p, int test, bool lead)
        {
            const int SL = 1 << 16; int N = b.Length, H = N / 2; long bad = 0, v; ulong rs = 0;
            RamState[idx] = 1;
            for (int s0 = 0; s0 < H && !Stop; s0 += SL) { int e0 = Math.Min(H, s0 + SL); RamFill(b, s0, e0, 0, p, ref rs, 0); RamStep(idx, e0, H, s0, lead); }
            for (int s0 = 0; s0 < H && !Stop; s0 += SL) { int e0 = Math.Min(H, s0 + SL); Array.Copy(b, s0, b, H + s0, e0 - s0); }
            RamState[idx] = 2; RamProg[idx] = 0; long chk = 0;
            for (int s0 = 0; s0 < H && !Stop; s0 += SL)
            {
                int e0 = Math.Min(H, s0 + SL);
                bad += RamCheck(b, s0, e0, 0, p, ref rs, 0, test, idx);
                for (int i = s0; i < e0; i++) { long e = p ^ i; v = b[H + i]; if (v != e) { if (++bad <= 3) RamLogErr(test, idx, (long)(H + i) * 8, e, v); } }
                chk += 2L * (e0 - s0);
                RamStep(idx, e0, H, s0, lead);
            }
            Th.Interlocked.Add(ref Counter, (long)N * 8 * 2); Th.Interlocked.Add(ref RamChecked, chk * 8);   // v1.66: so o que foi conferido
            return bad;
        }

        static void RamWorker(long bytes, int baseIdx, int n)
        {
            int chunk = RamChunk; bool lead = baseIdx == 0;
            List<long[]> bufs = new List<long[]>();
            for (int i = 0; i < n && !Stop; i++) bufs.Add(new long[chunk]);
            ulong[] pats = { 0xAAAAAAAAAAAAAAAAUL, 0x5555555555555555UL, 0xFFFFFFFF00000000UL, 0x00000000FFFFFFFFUL };
            int round = 0, nt = RamTestNames.Length;
            while (!Stop)
            {
                int test = round % nt; long p = (long)pats[(round / nt + round) & 3]; round++;
                ulong seed = 0x9E3779B97F4A7C15UL * (ulong)(round + baseIdx * 977) | 1UL; int sh = round % 20;
                if (lead) { RamPattern = p; RamRound = round; RamTest = test; RamCycle = (round - 1) / nt; RamWait = false; }
                if (test == 8)
                {
                    // retencao (Refresh/Stable): grava tudo, espera sem tocar na memoria e so depois confere
                    ulong rs = seed;
                    for (int bi = 0; bi < bufs.Count && !Stop; bi++)
                    {
                        long[] b = bufs[bi]; int idx = baseIdx + bi; if (lead) RamView = b; RamState[idx] = 1; rs = seed ^ (ulong)bi;
                        for (int s0 = 0; s0 < b.Length && !Stop; s0 += 1 << 16) { int e0 = Math.Min(b.Length, s0 + (1 << 16)); RamFill(b, s0, e0, 3, p, ref rs, 0); RamStep(idx, e0, b.Length, s0, lead); }
                        Th.Interlocked.Add(ref Counter, (long)b.Length * 8); RamState[idx] = 1; RamProg[idx] = 1000;
                    }
                    if (lead) RamWait = true;
                    for (int w = 0; w < 50 && !Stop; w++) System.Threading.Thread.Sleep(100);
                    if (lead) RamWait = false;
                    for (int bi = 0; bi < bufs.Count && !Stop; bi++)
                    {
                        long[] b = bufs[bi]; int idx = baseIdx + bi; if (lead) RamView = b; RamState[idx] = 2; RamProg[idx] = 0; rs = seed ^ (ulong)bi; long bad = 0, chk = 0;
                        for (int s0 = 0; s0 < b.Length && !Stop; s0 += 1 << 16) { int e0 = Math.Min(b.Length, s0 + (1 << 16)); bad += RamCheck(b, s0, e0, 3, p, ref rs, 0, test, idx); chk += e0 - s0; RamStep(idx, e0, b.Length, s0, lead); }
                        Th.Interlocked.Add(ref Counter, (long)b.Length * 8); Th.Interlocked.Add(ref RamChecked, chk * 8);   // v1.66: so o que foi conferido
                        if (bad > 0) { Th.Interlocked.Add(ref Errors, bad); Th.Interlocked.Add(ref RamTestErr[test], bad); }
                        RamMark(idx, bad); RamProg[idx] = 0;
                    }
                    // v1.66: fim de uma passada (a bateria inteira); com o numero de passadas escolhido, esta thread para ao completar
                    if (!Stop)
                    {
                        int ti = n > 0 ? baseIdx / n : 0; int[] tp = RamThreadPasses;
                        if (tp != null && ti >= 0 && ti < tp.Length) { tp[ti]++; if (RamPassTarget > 0 && tp[ti] >= RamPassTarget) break; }
                    }
                    continue;
                }
                for (int bi = 0; bi < bufs.Count && !Stop; bi++)
                {
                    long[] b = bufs[bi]; int idx = baseIdx + bi;
                    if (lead) RamView = b;
                    long bad;
                    switch (test)
                    {
                        case 0: bad = RamWriteCheck(b, idx, 0, p, 0, test, lead, 0); break;
                        case 1: bad = RamWriteCheck(b, idx, 1, p, 0, test, lead, 0); break;
                        case 2: bad = RamWriteCheck(b, idx, 2, p, 0, test, lead, 0); break;
                        case 3: bad = RamWriteCheck(b, idx, 3, p, 0, test, lead, seed ^ (ulong)bi); break;
                        case 4: bad = RamMoveInv(b, idx, p, test, lead); break;
                        case 5: bad = RamMirror(b, idx, p, test, lead); break;
                        case 6: bad = RamBlockMove(b, idx, p, test, lead); break;
                        default: bad = RamWriteCheck(b, idx, 6, p, sh, test, lead, 0); break;
                    }
                    if (bad > 0) { Th.Interlocked.Add(ref Errors, bad); Th.Interlocked.Add(ref RamTestErr[test], bad); }
                    RamMark(idx, bad); RamProg[idx] = 0;
                }
            }
        }

        // ---------- SSD estilo CrystalDiskMark (E/S sem cache do Windows, fila de pedidos sobreposta) ----------
        public static double[] SsdMbs = new double[8], SsdIops = new double[8];   // [teste*2 + 0 leitura / 1 escrita]
        public static readonly string[] SsdNames = { "SEQ1M Q8T1", "SEQ1M Q1T1", "RND4K Q32T1", "RND4K Q1T1" };
        public static volatile bool SsdDone; public static volatile int SsdProg;   // SsdProg: 0..100
        public static volatile string SsdInfo = ""; public static int SsdPasses = 3; const int SsdMagic = 0x4F4E5542;
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateEvent(IntPtr sec, bool manual, bool initial, IntPtr name);
        [DllImport("kernel32.dll", SetLastError = true)] static extern uint WaitForMultipleObjects(uint n, IntPtr[] h, bool all, uint ms);

        // uma fase: le ou escreve com q pedidos ao mesmo tempo. Sequencial: percorre o arquivo e repete ate somar "minSec" segundos de medicao;
        // aleatorio: roda "sec" segundos. O relogio so liga depois que os buffers estao prontos.
        static bool SsdPass(IntPtr h, bool write, bool rnd, int blk, int q, int mb, double sec, double minSec, int phaseShow, out double mbps, out double iops)
        {
            mbps = 0; iops = 0;
            long blocks = (long)mb * 1048576L / blk; int ovSize = IntPtr.Size * 3 + 8, ovOff = IntPtr.Size * 2;
            IntPtr[] raw = new IntPtr[q], buf = new IntPtr[q], ov = new IntPtr[q], ev = new IntPtr[q]; long[] idx = new long[q]; bool[] act = new bool[q];
            Random rand = new Random(); long next = 0, done = 0; int active = 0; bool ok = true;
            Stopwatch sw = new Stopwatch();
            try
            {
                // um unico buffer para todos os pedidos (1 MB cabe no cache do processador; 8 buffers diferentes diminuiriam a velocidade em discos muito rapidos)
                raw[0] = Marshal.AllocHGlobal(blk + 4096); IntPtr b0 = new IntPtr((raw[0].ToInt64() + 4095) & ~4095L);
                byte[] rb = new byte[blk]; new Random(777).NextBytes(rb); Marshal.Copy(rb, 0, b0, blk);
                Marshal.WriteInt32(b0, 0, SsdMagic); Marshal.WriteInt32(b0, 4, ~SsdMagic);
                for (int i = 0; i < q; i++)
                {
                    buf[i] = b0;
                    ov[i] = Marshal.AllocHGlobal(ovSize); ev[i] = CreateEvent(IntPtr.Zero, false, false, IntPtr.Zero);
                }
                SsdPhase = phaseShow; SsdPos = 0;
                if (!rnd && write) Array.Clear(SsdMap, 0, SsdMap.Length);
                sw.Start();
                while (!Stop && ok)
                {
                    // abastece as vagas livres
                    for (int i = 0; i < q && !Stop; i++)
                    {
                        if (act[i]) continue;
                        if (rnd) { if (sw.Elapsed.TotalSeconds >= sec) break; idx[i] = (long)(rand.NextDouble() * blocks); }
                        else
                        {
                            if (next >= blocks) { if (sw.Elapsed.TotalSeconds >= minSec) break; next = 0; }
                            idx[i] = next++;
                        }
                        long off = idx[i] * blk;
                        Marshal.WriteIntPtr(ov[i], 0, IntPtr.Zero); Marshal.WriteIntPtr(ov[i], IntPtr.Size, IntPtr.Zero);
                        Marshal.WriteInt32(ov[i], ovOff, (int)(off & 0xFFFFFFFF)); Marshal.WriteInt32(ov[i], ovOff + 4, (int)(off >> 32)); Marshal.WriteIntPtr(ov[i], ovOff + 8, ev[i]);
                        uint dummy; bool r = write ? WriteFile(h, buf[i], (uint)blk, out dummy, ov[i]) : ReadFile(h, buf[i], (uint)blk, out dummy, ov[i]);
                        if (!r && Marshal.GetLastWin32Error() != 997) { Fail = (write ? "Write error (" : "Read error (") + Marshal.GetLastWin32Error() + ")"; ok = false; break; }
                        act[i] = true; active++;
                    }
                    if (active == 0) break;
                    // recolhe tudo o que ja terminou olhando o estado do proprio pedido (sem chamar o sistema); so espera se nada terminou
                    bool any = false;
                    for (int s = 0; s < q && ok; s++)
                    {
                        if (!act[s] || Marshal.ReadInt32(ov[s], 0) == 0x103) continue;
                        any = true; act[s] = false; active--; done++;
                        if (Marshal.ReadInt32(ov[s], 0) != 0 || Marshal.ReadIntPtr(ov[s], IntPtr.Size).ToInt64() != blk) { Fail = (write ? "Write error (" : "Read error (") + "status " + Marshal.ReadInt32(ov[s], 0).ToString("X") + ")"; ok = false; break; }
                        Th.Interlocked.Add(ref Counter, blk);
                        if (!rnd)
                        {
                            int mc = (int)Math.Min(127L, idx[s] * 128 / blocks);
                            SsdPos = (int)Math.Min((long)mb - 1, idx[s] * blk / 1048576L);
                            if (write) SsdMap[mc] = 1;
                            else
                            {
                                bool bad = Marshal.ReadInt32(buf[s], 0) != SsdMagic || Marshal.ReadInt32(buf[s], 4) != ~SsdMagic;
                                if (bad) { Th.Interlocked.Increment(ref Errors); SsdMap[mc] = 3; } else if (SsdMap[mc] != 3) SsdMap[mc] = 2;
                            }
                        }
                        else if (!write && (done & 15) == 0) SsdHit[(int)Math.Min(511L, idx[s] * 512 / blocks)] = Environment.TickCount | 1;
                    }
                    if (!any && ok)
                    {
                        uint w = WaitForMultipleObjects((uint)q, ev, false, 60000);
                        if (w == 0x102 || w == 0xFFFFFFFFu) { Fail = "Timed out waiting for the disk."; ok = false; }
                    }
                }
                sw.Stop();
                // espera o que ainda esta em andamento antes de liberar os buffers
                DateTime lim = DateTime.Now.AddSeconds(15);
                while (active > 0 && DateTime.Now < lim)
                {
                    for (int s = 0; s < q; s++) if (act[s] && Marshal.ReadInt32(ov[s], 0) != 0x103) { act[s] = false; active--; }
                    if (active > 0) System.Threading.Thread.Sleep(5);
                }
            }
            finally
            {
                bool pending = false; for (int i = 0; i < q; i++) if (act[i]) pending = true;
                if (!pending && raw[0] != IntPtr.Zero) Marshal.FreeHGlobal(raw[0]);
                for (int i = 0; i < q; i++)
                {
                    if (act[i]) continue;   // pedido ainda pendente: nao libera a memoria (o disco ainda pode escrever nela)
                    if (ov[i] != IntPtr.Zero) Marshal.FreeHGlobal(ov[i]);
                    if (ev[i] != IntPtr.Zero) CloseHandle(ev[i]);
                }
            }
            double secs = Math.Max(0.001, sw.Elapsed.TotalSeconds);
            mbps = done * (double)blk / 1048576.0 / secs; iops = done / secs;
            return ok && !Stop;
        }

        static void SsdRun(string drive, int mb)
        {
            SsdDone = false; SsdProg = 0; SsdVerMb = 0; SsdInfo = ""; Array.Clear(SsdMbs, 0, SsdMbs.Length); Array.Clear(SsdIops, 0, SsdIops.Length);
            string path = Path.Combine(drive, "BunoTunner_bench.tmp");
            try
            {
                DriveInfo di = new DriveInfo(drive.Substring(0, 1));
                long freeMb = di.AvailableFreeSpace / 1048576L;
                if (freeMb < mb + 64)
                {
                    int nm = (int)Math.Min(freeMb - 64, mb);
                    if (nm < 64) { Fail = "Little free space on drive " + drive + " (" + freeMb + " MB)"; return; }
                    SsdInfo = "Less free space than requested: the test used " + nm + " MB instead of " + mb + " MB.";
                    mb = nm;
                }
            }
            catch (Exception) { }
            const uint RW = 0xC0000000u;
            uint fl = 0x20000000u | 0x80000000u | 0x04000000u | 0x40000000u;   // NO_BUFFERING | WRITE_THROUGH | DELETE_ON_CLOSE | OVERLAPPED
            IntPtr h = CreateFile(path, RW, 0, IntPtr.Zero, 2, fl, IntPtr.Zero);
            if (h == new IntPtr(-1))
            {
                // alguns drives virtuais recusam E/S sem cache: tenta de novo com cache do Windows
                h = CreateFile(path, RW, 0, IntPtr.Zero, 2, 0x04000000u | 0x40000000u, IntPtr.Zero);
                if (h != new IntPtr(-1)) SsdInfo += (SsdInfo.Length > 0 ? " " : "") + "This drive did not accept uncached I/O: the result may be inflated by the Windows cache.";
            }
            if (h == new IntPtr(-1)) { Fail = "Could not create the test file in " + drive + " (error " + Marshal.GetLastWin32Error() + ")"; return; }
            try
            {
                SsdMap = new byte[128]; Array.Clear(SsdHit, 0, SsdHit.Length); SsdMb = mb; SsdPos = 0; SsdPhase = 0;
                int[] blkS = { 1 << 20, 1 << 20, 4096, 4096 }, qS = { 8, 1, 32, 1 }; bool[] rndS = { false, false, true, true };
                int passes = Math.Max(1, SsdPasses);
                for (int pass = 0; pass < passes && !Stop; pass++)
                    for (int t = 0; t < 4 && !Stop; t++)
                    {
                        for (int rw = 1; rw >= 0 && !Stop; rw--)   // escrita primeiro (cria o conteudo), depois leitura
                        {
                            bool write = rw == 1; double mbps, iops;
                            if (!SsdPass(h, write, rndS[t], blkS[t], qS[t], mb, 5.0, 5.0, write ? (rndS[t] ? 3 : 0) : (rndS[t] ? 2 : 1), out mbps, out iops)) { if (Fail != null) return; break; }
                            if (mbps > SsdMbs[t * 2 + rw]) { SsdMbs[t * 2 + rw] = mbps; SsdIops[t * 2 + rw] = iops; }   // vale o melhor valor entre as passadas
                            SsdProg = (pass * 8 + t * 2 + (write ? 1 : 2)) * 100 / (passes * 8);
                            StringBuilder sb = new StringBuilder("Pass " + (pass + 1) + "/" + passes + ":  ");
                            for (int k = 0; k <= t; k++) { if (k > 0) sb.Append(" | "); sb.Append(SsdNames[k]).Append(": ").Append(SsdMbs[k * 2].ToString("0")).Append(" / ").Append(SsdMbs[k * 2 + 1].ToString("0")).Append(" MB/s"); }
                            Extra = sb.ToString() + "  (read / write)";
                        }
                    }
                if (!Stop && Fail == null) { SsdProg = 99; SsdVerify(h, mb); }
                if (!Stop && Fail == null) { SsdProg = 100; SsdDone = true; }
            }
            finally { CloseHandle(h); }
        }

        // v1.71: a leitura comparava so 8 bytes por bloco de 1 MB, num buffer que ja comecava com o valor certo. Agora, depois das medicoes (nao entra
        // na velocidade), le o arquivo do comeco ao fim num buffer "sujo" e compara cada pagina de 4 KB com o que foi escrito. Ate 20 s (HDD com
        // arquivo grande: confere uma parte, e o resultado diz quanto)
        public static volatile int SsdVerMb;
        [DllImport("msvcrt.dll", CallingConvention = CallingConvention.Cdecl)] static extern int memcmp(IntPtr a, IntPtr b, UIntPtr n);
        static IntPtr Off(IntPtr p, long o) { return new IntPtr(p.ToInt64() + o); }
        // b = 1 MB lido, r = 1 MB esperado. A escrita 4K aleatoria grava a 1a pagina do padrao em qualquer lugar: tambem vale
        static bool SsdBlockOk(IntPtr b, IntPtr r)
        {
            if (memcmp(b, r, (UIntPtr)(1u << 20)) == 0) return true;
            for (int p = 0; p < 256; p++) if (memcmp(Off(b, p * 4096L), Off(r, p * 4096L), (UIntPtr)4096u) != 0 && memcmp(Off(b, p * 4096L), r, (UIntPtr)4096u) != 0) return false;
            return true;
        }
        static void SsdRef(IntPtr r)
        {
            byte[] rb = new byte[1 << 20]; new Random(777).NextBytes(rb); Marshal.Copy(rb, 0, r, rb.Length);   // o mesmo padrao do SsdPass
            Marshal.WriteInt32(r, 0, SsdMagic); Marshal.WriteInt32(r, 4, ~SsdMagic);
        }
        static void SsdVerify(IntPtr h, int mb)
        {
            const int BLK = 1 << 20; int ovOff = IntPtr.Size * 2; bool pend = false;
            IntPtr raw = Marshal.AllocHGlobal(BLK + 4096), rf = Marshal.AllocHGlobal(BLK), ov = Marshal.AllocHGlobal(IntPtr.Size * 3 + 8), ev = CreateEvent(IntPtr.Zero, false, false, IntPtr.Zero);
            try
            {
                IntPtr b = new IntPtr((raw.ToInt64() + 4095) & ~4095L); SsdRef(rf);
                Array.Clear(SsdMap, 0, SsdMap.Length); SsdPos = 0; SsdPhase = 4; Extra = "Checking the data written (not measured)...";
                Stopwatch sw = Stopwatch.StartNew();
                for (int k = 0; k < mb && !Stop && sw.Elapsed.TotalSeconds < 20; k++)
                {
                    for (int p = 0; p < 256; p++) Marshal.WriteInt64(b, p * 4096, ~(long)k);   // suja cada pagina: leitura que nao aconteceu nao passa
                    long off = (long)k * BLK; uint dummy;
                    Marshal.WriteIntPtr(ov, 0, IntPtr.Zero); Marshal.WriteIntPtr(ov, IntPtr.Size, IntPtr.Zero);
                    Marshal.WriteInt32(ov, ovOff, (int)(off & 0xFFFFFFFF)); Marshal.WriteInt32(ov, ovOff + 4, (int)(off >> 32)); Marshal.WriteIntPtr(ov, ovOff + 8, ev);
                    if (!ReadFile(h, b, BLK, out dummy, ov) && Marshal.GetLastWin32Error() != 997) { Fail = "Read error (" + Marshal.GetLastWin32Error() + ")"; return; }
                    pend = true;
                    DateTime lim = DateTime.UtcNow.AddSeconds(60);
                    while (Marshal.ReadInt32(ov, 0) == 0x103) { WaitForMultipleObjects(1, new IntPtr[] { ev }, false, 1000); if (DateTime.UtcNow > lim) { Fail = "Timed out waiting for the disk."; return; } }
                    pend = false;
                    if (Marshal.ReadInt32(ov, 0) != 0 || Marshal.ReadIntPtr(ov, IntPtr.Size).ToInt64() != BLK) { Fail = "Read error (status " + Marshal.ReadInt32(ov, 0).ToString("X") + ")"; return; }
                    int mc = (int)Math.Min(127L, (long)k * 128 / mb); bool ok = SsdBlockOk(b, rf);
                    if (!ok) { Th.Interlocked.Increment(ref Errors); SsdMap[mc] = 3; } else if (SsdMap[mc] != 3) SsdMap[mc] = 2;
                    Th.Interlocked.Add(ref Counter, BLK); SsdPos = k; SsdVerMb = k + 1;
                }
            }
            finally
            {
                if (!pend) { Marshal.FreeHGlobal(raw); Marshal.FreeHGlobal(ov); if (ev != IntPtr.Zero) CloseHandle(ev); }   // pedido ainda pendente: o disco pode escrever nessa memoria
                Marshal.FreeHGlobal(rf);
            }
        }

        // ---------- GPU (OpenCL) ----------
        const string ClSrc =
            "__kernel void burn(__global float* o, const int iters)\n" +
            "{\n" +
            "  int g = get_global_id(0);\n" +
            "  float a = 1.0f + g * 1e-7f, b = 0.9999f, c = 1.0001f, d = 0.5f, e = 0.25f, f = 0.125f, h = 0.75f, k = 1.5f;\n" +
            "  for (int i = 0; i < iters; i++)\n" +
            "  {\n" +
            "    a = mad(a, b, c); d = mad(d, b, c); e = mad(e, b, c); f = mad(f, b, c);\n" +
            "    h = mad(h, b, c); k = mad(k, b, c); b = mad(b, 0.99999f, 1e-5f); c = mad(c, 0.99999f, 1e-5f);\n" +
            "  }\n" +
            "  o[g] = a + d + e + f + h + k + b + c;\n" +
            "}\n" +
            "__kernel void membw(__global const float* a, __global float* b, const int n)\n" +
            "{\n" +
            "  int g = get_global_id(0);\n" +
            "  int stride = get_global_size(0);\n" +
            "  for (int i = g; i < n; i += stride) b[i] = a[i] * 2.0f + 1.0f;\n" +
            "}\n";

        static void ClFail(int err)
        {
            DriverLost = Th.Interlocked.Read(ref Counter) > 0;
            Fail = DriverLost ? "the graphics driver stopped responding during the test (OpenCL error " + err + ")" : "OpenCL: error " + err + " at the start of the calculation.";
        }
        static void GpuRun(string gpuName)
        {
            uint np;
            if (Cl.clGetPlatformIDs(0, null, out np) != 0 || np == 0) { Fail = "OpenCL not found (install the graphics driver)."; return; }
            IntPtr[] plats = new IntPtr[np];
            Cl.clGetPlatformIDs(np, plats, out np);
            IntPtr dev = IntPtr.Zero, first = IntPtr.Zero; string devName = null, firstName = null;
            foreach (IntPtr pl in plats)
            {
                uint nd;
                if (Cl.clGetDeviceIDs(pl, 4, 0, null, out nd) != 0 || nd == 0) continue;
                IntPtr[] ds = new IntPtr[nd];
                Cl.clGetDeviceIDs(pl, 4, nd, ds, out nd);
                foreach (IntPtr d in ds)
                {
                    StringBuilder sb = new StringBuilder(256); IntPtr rs;
                    Cl.GetDevStr(d, 0x102B, (IntPtr)256, sb, out rs);
                    string n = sb.ToString().Trim();
                    if (first == IntPtr.Zero) { first = d; firstName = n; }
                    // v1.71: na AMD o nome do OpenCL e o codigo do chip ("gfx1032"); o nome da placa vem em CL_DEVICE_BOARD_NAME_AMD
                    if (dev == IntPtr.Zero && gpuName != null)
                    {
                        StringBuilder bn = new StringBuilder(256); string bs = "";
                        try { if (Cl.GetDevStr(d, 0x4038, (IntPtr)256, bn, out rs) == 0) bs = bn.ToString().Trim(); } catch (Exception) { }
                        if (bs.Length > 0 && (string.Equals(bs, gpuName, StringComparison.OrdinalIgnoreCase) || GpuNameMatch(bs, gpuName))) { dev = d; devName = bs; }
                    }
                    if (dev == IntPtr.Zero && gpuName != null && n.Length > 0 &&
                        (gpuName.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf(gpuName, StringComparison.OrdinalIgnoreCase) >= 0 || GpuNameMatch(n, gpuName))) { dev = d; devName = n; }
                }
            }
            if (dev == IntPtr.Zero)
            {
                dev = first; devName = firstName;
                if (dev != IntPtr.Zero && !string.IsNullOrEmpty(gpuName)) Note = "OpenCL did not find '" + gpuName + "': the test is running on '" + devName + "'.";   // v1.71: antes trocava de placa sem avisar
            }
            if (dev == IntPtr.Zero) { Fail = "No GPU found by OpenCL."; return; }

            ulong gmem = 0, maxAlloc = 0; IntPtr rr;
            Cl.GetDevU64(dev, 0x101F, (IntPtr)8, out gmem, out rr);
            Cl.GetDevU64(dev, 0x1010, (IntPtr)8, out maxAlloc, out rr);

            int err;
            IntPtr ctx = Cl.clCreateContext(IntPtr.Zero, 1, new IntPtr[] { dev }, IntPtr.Zero, IntPtr.Zero, out err);
            if (err != 0 || ctx == IntPtr.Zero) { Fail = "OpenCL: failed to create context (" + err + ")"; return; }
            IntPtr q = IntPtr.Zero, prog = IntPtr.Zero, kBurn = IntPtr.Zero, kMem = IntPtr.Zero, bufO = IntPtr.Zero, bufA = IntPtr.Zero, bufB = IntPtr.Zero;
            try
            {
                q = Cl.clCreateCommandQueue(ctx, dev, 0, out err);
                if (err != 0) { Fail = "OpenCL: command queue failure (" + err + ")"; return; }
                prog = Cl.clCreateProgramWithSource(ctx, 1, new string[] { ClSrc }, null, out err);
                if (err != 0) { Fail = "OpenCL: failed to load the program (" + err + ")"; return; }
                err = Cl.clBuildProgram(prog, 1, new IntPtr[] { dev }, "", IntPtr.Zero, IntPtr.Zero);
                if (err != 0)
                {
                    StringBuilder log = new StringBuilder(4096); IntPtr ls;
                    Cl.clGetProgramBuildInfo(prog, dev, 0x1183, (IntPtr)4096, log, out ls);
                    Fail = "OpenCL: compile error (" + err + ") " + log.ToString().Trim();
                    return;
                }
                kBurn = Cl.clCreateKernel(prog, "burn", out err);
                kMem = Cl.clCreateKernel(prog, "membw", out err);
                const int items = 1 << 20;
                bufO = Cl.clCreateBuffer(ctx, 1, (IntPtr)(items * 4L), IntPtr.Zero, out err);
                long nel = 32L * 1024 * 1024;
                long cap = (long)Math.Min(maxAlloc, gmem / 6) / 4;
                if (cap > 1024 * 1024 && cap < nel) nel = cap;
                bufA = Cl.clCreateBuffer(ctx, 1, (IntPtr)(nel * 4), IntPtr.Zero, out err);
                bufB = Cl.clCreateBuffer(ctx, 1, (IntPtr)(nel * 4), IntPtr.Zero, out err);
                if (bufO == IntPtr.Zero || bufA == IntPtr.Zero || bufB == IntPtr.Zero) { Fail = "OpenCL: not enough video memory for the test."; return; }

                Cl.ArgMem(kBurn, 0, (IntPtr)IntPtr.Size, ref bufO);
                Cl.ArgMem(kMem, 0, (IntPtr)IntPtr.Size, ref bufA);
                Cl.ArgMem(kMem, 1, (IntPtr)IntPtr.Size, ref bufB);
                int nint = (int)nel;
                Cl.ArgInt(kMem, 2, (IntPtr)4, ref nint);

                IntPtr[] gsz = new IntPtr[] { (IntPtr)items };
                int iters = 128, round = 0;
                Stopwatch sw = new Stopwatch();
                Extra = devName;
                while (!Stop)
                {
                    Cl.ArgInt(kBurn, 1, (IntPtr)4, ref iters);
                    sw.Restart();
                    err = Cl.clEnqueueNDRangeKernel(q, kBurn, 1, null, gsz, null, 0, IntPtr.Zero, IntPtr.Zero);
                    if (err == 0) err = Cl.clFinish(q);
                    sw.Stop();
                    if (err != 0) { ClFail(err); break; }
                    double ms = sw.Elapsed.TotalMilliseconds;
                    Th.Interlocked.Add(ref Counter, (long)items * iters * 16);
                    // mantem cada disparo curto (~40-150 ms) para nao acionar o TDR do Windows
                    if (ms < 40 && iters < 65536) iters *= 2; else if (ms > 150 && iters > 16) iters /= 2;
                    if ((++round & 3) == 0)
                    {
                        sw.Restart();
                        for (int i = 0; i < 6 && err == 0; i++)
                        {
                            err = Cl.clEnqueueNDRangeKernel(q, kMem, 1, null, gsz, null, 0, IntPtr.Zero, IntPtr.Zero);
                        }
                        if (err == 0) err = Cl.clFinish(q);
                        sw.Stop();
                        if (err != 0) { ClFail(err); break; }
                        {
                            double gbs = 6.0 * nel * 8 / 1e9 / Math.Max(0.0001, sw.Elapsed.TotalSeconds);
                            Extra = devName + "  |  VRAM " + gbs.ToString("0") + " GB/s";
                        }
                    }
                }
            }
            finally
            {
                if (bufO != IntPtr.Zero) Cl.clReleaseMemObject(bufO);
                if (bufA != IntPtr.Zero) Cl.clReleaseMemObject(bufA);
                if (bufB != IntPtr.Zero) Cl.clReleaseMemObject(bufB);
                if (kBurn != IntPtr.Zero) Cl.clReleaseKernel(kBurn);
                if (kMem != IntPtr.Zero) Cl.clReleaseKernel(kMem);
                if (prog != IntPtr.Zero) Cl.clReleaseProgram(prog);
                if (q != IntPtr.Zero) Cl.clReleaseCommandQueue(q);
                Cl.clReleaseContext(ctx);
            }
        }
    }
}
