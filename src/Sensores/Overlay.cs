// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Overlay em jogo (FPS, RTSS)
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
    //  Overlay em jogos: janela transparente por cima do jogo (tema do app) + FPS/API via ETW (como o PresentMon)
    // ------------------------------------------------------------------
    // ---- RivaTuner Statistics Server (RTSS): le o frametime de cada quadro que ele mede dentro do jogo e, em tela cheia
    // exclusiva, manda o overlay do BunoTunner para o RTSS desenhar. Memoria compartilhada "RTSSSharedMemoryV2" (SDK do RTSS).
    // Nada e configurado no RTSS: basta ele estar aberto. Fechado = o BunoTunner volta a usar o ETW sozinho.
    static class Rtss
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr OpenFileMappingW(uint acc, bool inh, string name);
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr MapViewOfFile(IntPtr h, uint acc, uint hi, uint lo, UIntPtr n);
        [DllImport("kernel32.dll")] static extern bool UnmapViewOfFile(IntPtr p);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);

        const uint MapAll = 0xF001F;
        const int Sig = 0x52545353;                    // 'RTSS'
        // cabecalho
        const int HVer = 4, HAppSz = 8, HAppOff = 12, HAppN = 16, HOsdSz = 20, HOsdOff = 24, HOsdN = 28, HOsdFrame = 32, HBusy = 36;
        // RTSS_SHARED_MEMORY_APP_ENTRY
        const int APid = 0, AFlags = 264, ATime0 = 268, ATime1 = 272, AFrames = 276, ABuf = 924, ABufPos = 5020, Ring = 1024;
        // RTSS_SHARED_MEMORY_OSD_ENTRY
        const int OText = 0, OOwner = 256, OTextEx = 512, OBuf = 4608, OTextEx2 = 266752, OBufLen = 262144;
        const string Owner = "BunoTunner";

        static readonly object lk = new object();
        static IntPtr map, view; static DateTime nextTry = DateTime.MinValue;
        public static bool OsdOwned;

        class St { public int Pos = -1; public long At; public long LastNew; public List<float> Ft = new List<float>(); }
        static readonly Dictionary<uint, St> sts = new Dictionary<uint, St>();

        static int R(IntPtr p, int off) { return Marshal.ReadInt32(p, off); }
        static IntPtr P(IntPtr p, long off) { return (IntPtr)((long)p + off); }

        static void Close() { if (view != IntPtr.Zero) UnmapViewOfFile(view); if (map != IntPtr.Zero) CloseHandle(map); view = map = IntPtr.Zero; OsdOwned = false; }

        // RTSS aberto e com a memoria valida (ao fechar ele marca 0xDEAD). Tenta abrir de novo no maximo a cada 3 s
        public static bool Open()
        {
            lock (lk)
            {
                if (view != IntPtr.Zero)
                {
                    if (R(view, 0) == Sig && (uint)R(view, HVer) >= 0x20000) return true;
                    Close(); sts.Clear();
                }
                if (DateTime.UtcNow < nextTry) return false;
                nextTry = DateTime.UtcNow.AddSeconds(3);
                try
                {
                    map = OpenFileMappingW(MapAll, false, "RTSSSharedMemoryV2");
                    if (map == IntPtr.Zero) return false;
                    view = MapViewOfFile(map, MapAll, 0, 0, UIntPtr.Zero);
                    if (view == IntPtr.Zero || R(view, 0) != Sig || (uint)R(view, HVer) < 0x20000) { Close(); return false; }
                    return true;
                }
                catch (Exception) { Close(); return false; }
            }
        }

        // v1.64: versao da memoria compartilhada do RTSS (para o relatorio); null = RTSS fechado
        public static string Versao()
        {
            if (!Open()) return null;
            lock (lk) { if (view == IntPtr.Zero) return null; uint v = (uint)R(view, HVer); return (v >> 16) + "." + (v & 0xFFFF); }
        }
        static IntPtr Entry(uint pid)
        {
            int sz = R(view, HAppSz), off = R(view, HAppOff), n = R(view, HAppN);
            if (sz < ABufPos + 4 || n <= 0 || n > 4096) return IntPtr.Zero;
            for (int i = 0; i < n; i++) { IntPtr e = P(view, off + (long)i * sz); if ((uint)R(e, APid) == pid) return e; }
            return IntPtr.Zero;
        }

        // le os quadros novos do anel de 1024 que o RTSS mantem para o processo (tempo em microssegundos)
        static St Poll(uint pid)
        {
            if (pid == 0 || !Open()) return null;
            lock (lk)
            {
                if (view == IntPtr.Zero) return null;
                IntPtr e = Entry(pid);
                St st; sts.TryGetValue(pid, out st);
                if (e == IntPtr.Zero) { if (st != null) sts.Remove(pid); return null; }
                if (st == null) { st = new St(); sts[pid] = st; if (sts.Count > 32) { List<uint> k = new List<uint>(sts.Keys); foreach (uint x in k) if (x != pid) sts.Remove(x); } }
                int pos = (int)((uint)R(e, ABufPos) % Ring); long now = Stopwatch.GetTimestamp(), hz = Stopwatch.Frequency;
                int n;
                if (st.Pos < 0) n = Ring;                     // primeira leitura: o anel inteiro (historico pronto)
                else
                {
                    n = (pos - st.Pos + Ring) % Ring;
                    uint t0 = (uint)R(e, ATime0), t1 = (uint)R(e, ATime1), fr = (uint)R(e, AFrames);
                    double fps = t1 > t0 && fr > 0 ? 1000.0 * fr / (t1 - t0) : 0;
                    if (fps * (now - st.At) / hz > Ring * 0.9) { n = Ring; st.Ft.Clear(); }   // o anel deu a volta: recomeca
                }
                for (int k = 0; k < n; k++)
                {
                    uint us = (uint)R(e, ABuf + 4 * ((pos - n + k + Ring * 2) % Ring));
                    if (us > 0 && us < 5000000) st.Ft.Add(us / 1000f);
                }
                if (n > 0 && st.Pos >= 0) st.LastNew = now; else if (st.Pos < 0) st.LastNew = 0;
                st.Pos = pos; st.At = now;
                // guarda ~40 s (o grafico precisa de 300 quadros mesmo com o jogo a menos de 10 FPS)
                double sum = 0; int cut = 0;
                for (int i = st.Ft.Count - 1; i >= 0; i--) { sum += st.Ft[i]; if (sum > 40000) { cut = i; break; } }
                if (cut > 0) st.Ft.RemoveRange(0, cut);
                return st;
            }
        }

        // o RTSS esta medindo este processo agora (chegaram quadros novos ha pouco)
        public static bool Live(uint pid)
        {
            St st = Poll(pid); if (st == null) return false;
            return st.LastNew != 0 && Stopwatch.GetTimestamp() - st.LastNew <= Stopwatch.Frequency * 3 / 2 && st.Ft.Count > 2;
        }

        public static string Api(uint pid)
        {
            if (!Open()) return null;
            lock (lk)
            {
                if (view == IntPtr.Zero) return null;
                IntPtr e = Entry(pid); if (e == IntPtr.Zero) return null;
                switch (R(e, AFlags) & 0xFFFF)
                {
                    case 1: return "OpenGL"; case 2: return "DDraw"; case 3: return "DX8"; case 4: case 5: return "DX9";
                    case 6: return "DX10"; case 7: return "DX11"; case 8: case 9: return "DX12"; case 10: return "Vulkan";
                }
                return null;
            }
        }

        // FPS e frametime (atual, medio, 1% / 0,1% low) com os quadros dos ultimos ~10 s, igual ao FpsMon.GetFt
        public static bool GetFt(uint pid, out int fps, out double cur, out double avg, out double low1, out double low01)
        {
            fps = 0; cur = avg = low1 = low01 = 0; float[] d;
            lock (lk)
            {
                St st; if (!sts.TryGetValue(pid, out st) || st.Ft.Count < 12) return false;
                List<float> l = new List<float>(); double sum = 0;
                for (int i = st.Ft.Count - 1; i >= 0 && sum < 10000; i--) { l.Add(st.Ft[i]); sum += st.Ft[i]; }
                d = l.ToArray();
            }
            if (d.Length < 12) return false;
            cur = d[0]; double s1 = 0; int c1 = 0;
            foreach (float v in d) { if (s1 < 1000) { s1 += v; c1++; } }
            fps = c1; double tot = 0; foreach (float v in d) tot += v; avg = tot / d.Length;
            Array.Sort(d); Array.Reverse(d);
            int n = d.Length, k1 = Math.Max(1, (int)Math.Ceiling(n * 0.01)), k2 = Math.Max(1, (int)Math.Ceiling(n * 0.001)); double a1 = 0, a2 = 0;
            for (int i = 0; i < k1; i++) a1 += d[i]; for (int i = 0; i < k2; i++) a2 += d[i];
            low1 = 1000.0 / (a1 / k1); low01 = 1000.0 / (a2 / k2);
            return true;
        }

        public static float[] GetFrames(uint pid, int max)
        {
            St st = Poll(pid); if (st == null) return null;
            lock (lk)
            {
                int n = Math.Min(max, st.Ft.Count); if (n < 2) return null;
                return st.Ft.GetRange(st.Ft.Count - n, n).ToArray();
            }
        }

        // jogo em tela cheia exclusiva (Direct3D): a janela do overlay nao aparece por cima, entao quem desenha e o RTSS
        public static bool ExclusiveFs()
        {
            try { int s; return SHQueryUserNotificationState(out s) == 0 && s == 3; } catch (Exception) { return false; }
        }

        public class Graph { public int Flags; public float Min, Max; public float[] Data; public int W, H; }
        public const int GFilled = 1, GFramerate = 2, GFrametime = 4;

        // acha (ou ocupa) o espaco de OSD do BunoTunner. O 1o e reservado ao Afterburner/Precision
        static IntPtr Slot(bool take)
        {
            int sz = R(view, HOsdSz), off = R(view, HOsdOff), n = R(view, HOsdN);
            if (sz < OTextEx || n <= 1 || n > 64) return IntPtr.Zero;
            for (int pass = 0; pass < 2; pass++)
                for (int i = 1; i < n; i++)
                {
                    IntPtr e = P(view, off + (long)i * sz);
                    string ow = Marshal.PtrToStringAnsi(P(e, OOwner)) ?? "";
                    if (pass == 1 && take && ow.Length == 0) { byte[] o = Encoding.ASCII.GetBytes(Owner + "\0"); Marshal.Copy(o, 0, P(e, OOwner), o.Length); ow = Owner; }
                    if (ow == Owner) return e;
                }
            return IntPtr.Zero;
        }

        // escreve o texto (com as tags do RTSS) e os graficos embutidos; os graficos viram <OBJ=offset> no texto, na ordem dada
        public static bool WriteOsd(Func<string[], string> buildText, List<Graph> graphs)
        {
            if (!Open()) return false;
            lock (lk)
            {
                if (view == IntPtr.Zero) return false;
                uint ver = (uint)R(view, HVer); int esz = R(view, HOsdSz);
                IntPtr e = Slot(true); if (e == IntPtr.Zero) return false;
                bool objOk = ver >= 0x2000c && esz >= OBuf + OBufLen;
                // graficos no buffer do slot
                string[] tags = new string[graphs.Count]; int boff = 0; List<KeyValuePair<int, byte[]>> objs = new List<KeyValuePair<int, byte[]>>();
                for (int i = 0; i < graphs.Count; i++)
                {
                    Graph gph = graphs[i]; int cnt = gph.Data != null ? gph.Data.Length : 0, size = 36 + cnt * 4;
                    if (!objOk || boff + size > OBufLen) { tags[i] = ""; continue; }
                    byte[] b = new byte[size];
                    Buffer.BlockCopy(BitConverter.GetBytes(0x47523030), 0, b, 0, 4);   // 'GR00'
                    Buffer.BlockCopy(BitConverter.GetBytes(size), 0, b, 4, 4);
                    Buffer.BlockCopy(BitConverter.GetBytes(gph.W), 0, b, 8, 4);
                    Buffer.BlockCopy(BitConverter.GetBytes(gph.H), 0, b, 12, 4);
                    Buffer.BlockCopy(BitConverter.GetBytes(1), 0, b, 16, 4);           // margem
                    Buffer.BlockCopy(BitConverter.GetBytes(gph.Flags), 0, b, 20, 4);
                    Buffer.BlockCopy(BitConverter.GetBytes(gph.Min), 0, b, 24, 4);
                    Buffer.BlockCopy(BitConverter.GetBytes(gph.Max), 0, b, 28, 4);
                    Buffer.BlockCopy(BitConverter.GetBytes(cnt), 0, b, 32, 4);
                    for (int k = 0; k < cnt; k++) Buffer.BlockCopy(BitConverter.GetBytes(gph.Data[k]), 0, b, 36 + k * 4, 4);
                    objs.Add(new KeyValuePair<int, byte[]>(boff, b));
                    tags[i] = "<OBJ=" + boff.ToString("X8") + ">"; boff += size;
                }
                string text = buildText(tags);
                if (ver < 0x2000b) text = Regex.Replace(text, "<[^>]*>", "");    // RTSS muito antigo: sem tags
                int cap, toff;
                if (ver >= 0x20014 && esz >= OTextEx2 + 32768) { cap = 32768; toff = OTextEx2; }
                else if (ver >= 0x20007 && esz >= OTextEx + 4096) { cap = 4096; toff = OTextEx; }
                else { cap = 256; toff = OText; }
                byte[] tb = Encoding.Default.GetBytes(text);
                int len = Math.Min(tb.Length, cap - 1);
                if (len < tb.Length) while (len > 0 && tb[len - 1] != 10) len--;   // v1.75: grande demais: para no fim de uma linha (cortava no meio de uma tag)
                // trava do RTSS (bit 0 de dwBusy): se o desenho do jogo esta lendo agora, tenta na proxima
                bool lockOk = ver < 0x2000e;
                if (!lockOk) { if ((R(view, HBusy) & 1) != 0) return true; Marshal.WriteInt32(view, HBusy, R(view, HBusy) | 1); }
                try
                {
                    foreach (KeyValuePair<int, byte[]> o in objs) Marshal.Copy(o.Value, 0, P(e, OBuf + o.Key), o.Value.Length);
                    Marshal.Copy(tb, 0, P(e, toff), len); Marshal.WriteByte(e, toff + len, 0);
                }
                finally { if (!lockOk) Marshal.WriteInt32(view, HBusy, 0); }
                Marshal.WriteInt32(view, HOsdFrame, R(view, HOsdFrame) + 1);
                OsdOwned = true;
                return true;
            }
        }

        // libera o espaco de OSD (o overlay some de dentro do jogo)
        public static void ReleaseOsd()
        {
            if (!OsdOwned) return;
            lock (lk)
            {
                OsdOwned = false;
                if (view == IntPtr.Zero || R(view, 0) != Sig) return;
                try
                {
                    IntPtr e = Slot(false); if (e == IntPtr.Zero) return;
                    int esz = R(view, HOsdSz);
                    byte[] z = new byte[Math.Min(esz, 300000)]; Marshal.Copy(z, 0, e, z.Length);
                    Marshal.WriteInt32(view, HOsdFrame, R(view, HOsdFrame) + 1);
                }
                catch (Exception) { }
            }
        }
    }

    static class FpsMon
    {
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] static extern int StartTraceW(out ulong h, string name, IntPtr props);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] static extern int ControlTraceW(ulong h, string name, IntPtr props, uint code);
        [DllImport("advapi32.dll", ExactSpelling = true)] static extern int EnableTraceEx2(ulong h, ref Guid provider, uint control, byte level, ulong any, ulong all, uint timeout, IntPtr parms);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] static extern ulong OpenTraceW(IntPtr logfile);
        [DllImport("advapi32.dll", ExactSpelling = true)] static extern int ProcessTrace(ulong[] handles, uint count, IntPtr start, IntPtr end);
        [DllImport("advapi32.dll", ExactSpelling = true)] static extern int CloseTrace(ulong h);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint acc, bool inh, uint pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("psapi.dll", ExactSpelling = true)] static extern bool EnumProcessModulesEx(IntPtr h, IntPtr[] mods, int cb, out int need, uint filter);
        [DllImport("psapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] static extern int GetModuleBaseNameW(IntPtr h, IntPtr mod, StringBuilder sb, int n);

        delegate void EtCb(IntPtr rec);
        static EtCb cb = OnEvent;
        const string SessName = "BunoTunnerFps";
        static ulong sess, trace;
        static volatile bool running;
        static readonly object lk = new object();
        class Kq { public List<long> Q = new List<long>(); public long Last, Newest; }
        class PidInfo { public List<long> Q = new List<long>(); public long Last, Newest, ApiAt; public bool D9; public string Api, ApiMode; public Dictionary<int, Kq> K = new Dictionary<int, Kq>(); }
        static readonly int[] KIds = { 0xB8, 0xA8, 0xA6 };   // DxgKrnl: Present_Info, Flip_Info, Blit_Info (apps que nao usam DXGI: Vulkan/OpenGL)
        static readonly Dictionary<uint, PidInfo> pids = new Dictionary<uint, PidInfo>();
        public static string Error = "";
        public static bool Running { get { return running; } }

        static IntPtr MakeProps()
        {
            int sz = IntPtr.Size == 8 ? 120 : 116, total = 1024;
            IntPtr p = Marshal.AllocHGlobal(total);
            for (int i = 0; i < total; i += 8) Marshal.WriteInt64(p, i, 0);
            Marshal.WriteInt32(p, 0, total);          // Wnode.BufferSize
            Marshal.WriteInt32(p, 40, 1);             // Wnode.ClientContext = 1 (relogio QPC)
            Marshal.WriteInt32(p, 44, 0x20000);       // WNODE_FLAG_TRACED_GUID
            Marshal.WriteInt32(p, 48, 64);            // BufferSize (KB): com a entrega por tempo, buffer maior so evita perder eventos
            Marshal.WriteInt32(p, 64, 0x110);         // LogFileMode = REAL_TIME | USE_MS_FLUSH_TIMER (FlushTimer em milissegundos)
            Marshal.WriteInt32(p, 68, 10);            // FlushTimer: entrega os eventos a cada 10 ms (antes 1 s: chegavam em lotes)
            Marshal.WriteInt32(p, IntPtr.Size == 8 ? 116 : 112, sz);   // LoggerNameOffset
            byte[] nm = Encoding.Unicode.GetBytes(SessName + "\0");
            Marshal.Copy(nm, 0, (IntPtr)((long)p + sz), nm.Length);
            return p;
        }

        public static bool Start()
        {
            if (running) return true;
            try
            {
                if (IntPtr.Size != 8) { Error = "FPS only works in the 64-bit version."; return false; }
                IntPtr p0 = MakeProps(); ControlTraceW(0, SessName, p0, 1); Marshal.FreeHGlobal(p0);   // sessao velha (se o programa fechou sem parar)
                IntPtr p = MakeProps(); int r = StartTraceW(out sess, SessName, p); Marshal.FreeHGlobal(p);
                if (r != 0) { Error = "ETW error " + r + (r == 5 ? " (access denied: run as administrator)" : ""); return false; }
                Guid g1 = new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");   // Microsoft-Windows-DXGI (D3D10/11/12)
                Guid g2 = new Guid("783ACA0A-790E-4D7F-8451-AA850511C6B9");   // Microsoft-Windows-D3D9
                EnableTraceEx2(sess, ref g1, 1, 5, ulong.MaxValue, 0, 0, IntPtr.Zero);
                EnableTraceEx2(sess, ref g2, 1, 5, ulong.MaxValue, 0, 0, IntPtr.Zero);
                // DxgKrnl (Vulkan/OpenGL nao passam pelo DXGI): so alguns eventos, filtrados por ID no proprio kernel
                try
                {
                    Guid g3 = new Guid("802EC45A-1E99-4B83-9920-87C98277BA9D");
                    int fsz = 4 + KIds.Length * 2;
                    IntPtr fp = Marshal.AllocHGlobal(fsz);
                    Marshal.WriteByte(fp, 0, 1); Marshal.WriteByte(fp, 1, 0); Marshal.WriteInt16(fp, 2, (short)KIds.Length);
                    for (int i = 0; i < KIds.Length; i++) Marshal.WriteInt16(fp, 4 + i * 2, (short)KIds[i]);
                    IntPtr fd = Marshal.AllocHGlobal(16);
                    Marshal.WriteInt64(fd, 0, (long)fp); Marshal.WriteInt32(fd, 8, fsz); Marshal.WriteInt32(fd, 12, unchecked((int)0x80000200));   // EVENT_FILTER_TYPE_EVENT_ID
                    IntPtr ep = Marshal.AllocHGlobal(48);
                    for (int i = 0; i < 48; i += 8) Marshal.WriteInt64(ep, i, 0);
                    Marshal.WriteInt32(ep, 0, 2); Marshal.WriteIntPtr(ep, 32, fd); Marshal.WriteInt32(ep, 40, 1);
                    EnableTraceEx2(sess, ref g3, 1, 4, ulong.MaxValue, 0, 0, ep);
                }
                catch (Exception) { }
                IntPtr lf = Marshal.AllocHGlobal(448);
                for (int i = 0; i < 448; i += 8) Marshal.WriteInt64(lf, i, 0);
                Marshal.WriteIntPtr(lf, 8, Marshal.StringToHGlobalUni(SessName));      // LoggerName
                Marshal.WriteInt32(lf, 28, 0x10000100);                                // REAL_TIME | EVENT_RECORD
                Marshal.WriteIntPtr(lf, 424, Marshal.GetFunctionPointerForDelegate(cb)); // EventRecordCallback
                trace = OpenTraceW(lf);
                if (trace == ulong.MaxValue) { Error = "OpenTrace failed"; Stop(); return false; }
                running = true;
                Th.Thread t = new Th.Thread(delegate() { try { ProcessTrace(new ulong[] { trace }, 1, IntPtr.Zero, IntPtr.Zero); } catch (Exception) { } running = false; });
                t.IsBackground = true; t.Name = "BunoFps"; t.Start();
                Error = "";
                return true;
            }
            catch (Exception ex) { Error = ex.Message; return false; }
        }

        public static void Stop()
        {
            try
            {
                IntPtr p = MakeProps(); ControlTraceW(0, SessName, p, 1); Marshal.FreeHGlobal(p);
                if (trace != 0 && trace != ulong.MaxValue) CloseTrace(trace);
            }
            catch (Exception) { }
            trace = 0; running = false;
        }

        // o ETW entrega os buffers de cada nucleo da CPU separados: eventos chegam fora de ordem. Guardar na ordem do horario
        // (antes ia na ordem de chegada: apareciam "quadros" de centenas de ms, 1% low de 1 FPS e picos falsos no grafico)
        static void Ins(List<long> l, long ts)
        {
            int i = l.Count;
            while (i > 0 && l[i - 1] > ts) i--;
            if (i > 0 && l[i - 1] == ts) return;   // mesmo evento repetido
            l.Insert(i, ts);
        }
        static void Trim(List<long> l, long cut)
        {
            int n = 0; while (n < l.Count && l[n] < cut) n++;
            if (n > 0) l.RemoveRange(0, n);
        }

        // v1.71: o horario dos eventos (EVENT_HEADER.TimeStamp) vem do Windows em unidades fixas de 100 ns (a sessao nao pede PROCESS_TRACE_MODE_RAW_TIMESTAMP),
        // e nao na frequencia do contador do PC. Com o HPET ligado (useplatformclock) ou no Windows 10 antigo as duas sao diferentes e o FPS saia errado.
        // Kq.Last / PidInfo.Last (hora em que o evento CHEGOU) continuam no Stopwatch
        const long TsHz = 10000000;
        static void OnEvent(IntPtr rec)
        {
            try
            {
                int id = Marshal.ReadInt16(rec, 40) & 0xFFFF;
                int g0 = Marshal.ReadInt32(rec, 24);
                bool dxgi = id == 42 && g0 == unchecked((int)0xCA11C036);
                bool d9 = id == 1 && g0 == 0x783ACA0A;
                bool dk = g0 == unchecked((int)0x802EC45A) && Array.IndexOf(KIds, id) >= 0;
                if (!dxgi && !d9 && !dk) return;
                uint pid = (uint)Marshal.ReadInt32(rec, 12);
                long ts = Marshal.ReadInt64(rec, 16), arrive = Stopwatch.GetTimestamp();
                if (dk)
                {
                    lock (lk)
                    {
                        PidInfo pk; if (!pids.TryGetValue(pid, out pk)) { pk = new PidInfo(); pids[pid] = pk; }
                        Kq kq; if (!pk.K.TryGetValue(id, out kq)) { kq = new Kq(); pk.K[id] = kq; }
                        Ins(kq.Q, ts); if (ts > kq.Newest) kq.Newest = ts; kq.Last = arrive;
                        Trim(kq.Q, kq.Newest - TsHz * 40);
                    }
                    return;
                }
                lock (lk)
                {
                    PidInfo pi; if (!pids.TryGetValue(pid, out pi)) { pi = new PidInfo(); pids[pid] = pi; }
                    Ins(pi.Q, ts); if (ts > pi.Newest) pi.Newest = ts; pi.Last = arrive; if (d9) pi.D9 = true;
                    Trim(pi.Q, pi.Newest - TsHz * 40);   // ~40 s: o grafico pega os ultimos 300 quadros mesmo com FPS baixo
                }
            }
            catch (Exception) { }
        }

        // quadros por segundo do processo (se ele esta apresentando quadros agora) e a API grafica
        public static bool Get(uint pid, out int fps, out string api)
        {
            fps = 0; api = null; PidInfo pi; bool dk = false; long now = Stopwatch.GetTimestamp(), hz = Stopwatch.Frequency;
            lock (lk)
            {
                if (pids.Count > 64) { List<uint> old = new List<uint>(); foreach (KeyValuePair<uint, PidInfo> k in pids) if (now - k.Value.Last > hz * 30) old.Add(k.Key); foreach (uint o in old) pids.Remove(o); }
                if (!pids.TryGetValue(pid, out pi)) return false;
                List<long> q; long newest;
                if (pi.Last != 0 && now - pi.Last <= hz * 3) { q = pi.Q; newest = pi.Newest; }          // DXGI / D3D9
                else
                {
                    q = null; newest = 0; dk = true;
                    foreach (int id in KIds)
                    {
                        Kq kq; if (pi.K.TryGetValue(id, out kq) && now - kq.Last <= hz * 3) { q = kq.Q; newest = kq.Newest; break; }
                    }
                    if (q == null) return false;
                }
                long cut = newest - TsHz; int n = 0;
                foreach (long t in q) if (t > cut) n++;
                fps = n;
            }
            string mode = dk ? "k" : "d";
            if (pi.Api == null || pi.ApiMode != mode || now - pi.ApiAt > hz * 10) { pi.Api = DetectApi(pid, pi.D9, dk); pi.ApiMode = mode; pi.ApiAt = now; }
            api = pi.Api;
            return fps > 0;
        }

        // frametime (ms) do processo, calculado pelos intervalos entre os eventos de Present do ETW (ultimos ~10 s):
        // atual, medio e 1% / 0,1% low (media dos piores 1% / 0,1% dos quadros, convertida em FPS)
        public static bool GetFt(uint pid, out double cur, out double avg, out double low1, out double low01)
        {
            cur = avg = low1 = low01 = 0; long now = Stopwatch.GetTimestamp(), hz = Stopwatch.Frequency; long[] ts;
            lock (lk)
            {
                PidInfo pi; if (!pids.TryGetValue(pid, out pi)) return false;
                List<long> q = null; long newest = 0;
                if (pi.Last != 0 && now - pi.Last <= hz * 3) { q = pi.Q; newest = pi.Newest; }
                else foreach (int id in KIds) { Kq kq; if (pi.K.TryGetValue(id, out kq) && now - kq.Last <= hz * 3) { q = kq.Q; newest = kq.Newest; break; } }
                if (q == null) return false;
                long cut = newest - TsHz * 10; List<long> l = new List<long>();
                foreach (long t in q) if (t > cut) l.Add(t);
                ts = l.ToArray();
            }
            if (ts.Length < 12) return false;
            int n = ts.Length - 1; double[] d = new double[n];
            for (int i = 0; i < n; i++) d[i] = (ts[i + 1] - ts[i]) * 1000.0 / TsHz;
            cur = d[n - 1]; avg = (ts[n] - ts[0]) * 1000.0 / TsHz / n;
            Array.Sort(d); Array.Reverse(d);   // do pior para o melhor
            int k1 = Math.Max(1, (int)Math.Ceiling(n * 0.01)), k2 = Math.Max(1, (int)Math.Ceiling(n * 0.001)); double a1 = 0, a2 = 0;
            for (int i = 0; i < k1; i++) a1 += d[i]; for (int i = 0; i < k2; i++) a2 += d[i];
            low1 = 1000.0 / (a1 / k1); low01 = 1000.0 / (a2 / k2);
            return true;
        }

        // frametime de CADA quadro (ms), do mais antigo ao mais novo, nos ultimos 'secs' segundos (no maximo 'max' quadros):
        // e o que o grafico de frametime desenha, um ponto por quadro, como no RivaTuner
        public static float[] GetFrames(uint pid, double secs, int max)
        {
            long now = Stopwatch.GetTimestamp(), hz = Stopwatch.Frequency; List<long> l = new List<long>();
            lock (lk)
            {
                PidInfo pi; if (!pids.TryGetValue(pid, out pi)) return null;
                List<long> q = null; long newest = 0;
                if (pi.Last != 0 && now - pi.Last <= hz * 3) { q = pi.Q; newest = pi.Newest; }
                else foreach (int id in KIds) { Kq kq; if (pi.K.TryGetValue(id, out kq) && now - kq.Last <= hz * 3) { q = kq.Q; newest = kq.Newest; break; } }
                if (q == null) return null;
                long cut = newest - (long)(TsHz * secs);
                foreach (long t in q) if (t > cut) l.Add(t);
            }
            if (l.Count < 3) return null;
            int st = Math.Max(0, l.Count - 1 - max);
            float[] d = new float[l.Count - 1 - st];
            for (int i = st; i < l.Count - 1; i++) d[i - st] = (float)((l[i + 1] - l[i]) * 1000.0 / TsHz);
            return d;
        }

        static string DetectApi(uint pid, bool d9prov, bool dkOnly)
        {
            string r = d9prov ? "DX9" : "DX11";
            IntPtr h = OpenProcess(0x0410, false, pid);
            if (h == IntPtr.Zero) return r;
            try
            {
                IntPtr[] m = new IntPtr[2048]; int need;
                if (!EnumProcessModulesEx(h, m, m.Length * IntPtr.Size, out need, 3)) return r;
                int n = Math.Min(m.Length, need / IntPtr.Size);
                bool d12 = false, d11 = false, d10 = false, d9 = false, vk = false, gl = false;
                StringBuilder sb = new StringBuilder(260);
                for (int i = 0; i < n; i++)
                {
                    sb.Length = 0;
                    if (GetModuleBaseNameW(h, m[i], sb, 260) <= 0) continue;
                    string s = sb.ToString().ToLowerInvariant();
                    if (s == "d3d12.dll" || s == "d3d12core.dll") d12 = true;
                    else if (s == "d3d11.dll") d11 = true;
                    else if (s == "d3d10.dll" || s == "d3d10_1.dll" || s == "d3d10core.dll") d10 = true;
                    else if (s == "d3d9.dll") d9 = true;
                    else if (s == "vulkan-1.dll") vk = true;
                    else if (s == "opengl32.dll") gl = true;
                }
                if (dkOnly) { if (vk) return "Vulkan"; if (gl) return "OpenGL"; }   // sem eventos do DXGI: nao e DirectX
                if (d9prov) return "DX9";
                if (d12) return "DX12";
                if (d11) return "DX11";
                if (d10) return "DX10";
                if (vk) return "Vulkan";
                if (d9) return "DX9";
                if (gl) return "OpenGL";
            }
            catch (Exception) { }
            finally { CloseHandle(h); }
            return r;
        }
    }

    // v1.75: comandos digitados no nome de um item ou numa linha de texto, como no RivaTuner/Afterburner:
    //   /n  \n               linha nova (no comeco ou no fim = linha em branco antes ou depois)
    //   /s  /s=80  <S=80>    letra menor (60%) ou no tamanho pedido, ate o fim da linha do sensor (o valor junto)
    //   /c=FF0000  <C=FF0000> cor daqui em diante (so o nome)
    //   /r  <S>  <C>         volta ao normal        //n //s //c //r = escreve o texto "/n" de verdade
    // A barra so vale solta (entre espacos, no comeco ou no fim): "MB/s", "R/W" e "CPU/SSD" continuam texto
    class OvTexto
    {
        public class Run { public string T = ""; public int Sz = 100; public Color C = Color.Empty; }
        public class Linha { public List<Run> R = new List<Run>(); public int Sz = 100; public bool Vazia { get { return R.Count == 0; } } public string Puro { get { StringBuilder b = new StringBuilder(); foreach (Run r in R) b.Append(r.T); return b.ToString(); } } }
        public List<Linha> L = new List<Linha>(); public int Val; public int ValSz = 100;   // Val = linha onde fica o valor
        public const int Menor = 60, Min = 30, Max = 200;
        static readonly Regex Rx = new Regex(@"//(?=[nscr](?![0-9a-z]))|\\\\n|\\n|<(?<t>[SCsc])(=(?<v>[^<>]*))?>|/(?<b>[nscr])(=(?<w>[0-9A-Za-z]+))?");
        public string Puro { get { List<string> l = new List<string>(); foreach (Linha x in L) if (!x.Vazia) l.Add(x.Puro.Trim()); return string.Join(" ", l.ToArray()); } }

        class Tk { public char K; public string T; public int N; public Color C; }
        static List<Tk> Quebra(string s)
        {
            return Quebra(s, null);
        }
        static List<Tk> Quebra(string s, List<int> pos)   // pos: onde comecam os comandos com barra (para o Escapa)
        {
            List<Tk> r = new List<Tk>(); int p = 0; bool cmdAntes = true;   // cmdAntes: comeco do texto ou logo depois de um comando
            for (Match m = Rx.Match(s); m.Success; m = m.NextMatch())
            {
                Tk k = null; int fim = m.Index + m.Length; bool ini = cmdAntes && s.Substring(p, m.Index - p).Trim().Length == 0;
                if (m.Value == "//" || m.Value.Length == 3 && m.Value[1] == '\\') { k = new Tk(); k.K = 'T'; k.T = m.Value.Substring(1); }
                else if (m.Value[0] == '\\') { k = new Tk(); k.K = 'n'; }
                else if (m.Groups["t"].Success) k = Cmd(m.Groups["t"].Value, m.Groups["v"].Success ? m.Groups["v"].Value : null, true);
                else
                {
                    bool antes = ini || m.Index == 0 || char.IsWhiteSpace(s[m.Index - 1]);
                    bool dep = fim >= s.Length || char.IsWhiteSpace(s[fim]) || s[fim] == '/' || s[fim] == '\\' || s[fim] == '<' || (ini && !m.Groups["w"].Success && !char.IsLower(s[fim]));
                    if (m.Groups["b"].Value == "n" && !antes && !char.IsLower(s[m.Index - 1]) && s[m.Index - 1] != '/' && (fim >= s.Length || !char.IsLower(s[fim]))) { antes = dep = true; }
                    if (antes && dep && !(m.Groups["b"].Value == "s" && !m.Groups["w"].Success && !ini && s.Substring(fim).Trim().Length == 0))   // "Disk MB /s" no fim: e texto
                        k = Cmd(m.Groups["b"].Value, m.Groups["w"].Success ? m.Groups["w"].Value : null, false);
                }
                if (k == null) continue;
                if (m.Index > p) { Tk t = new Tk(); t.K = 'T'; t.T = s.Substring(p, m.Index - p); r.Add(t); }
                if (k.K == 'T') { p = m.Index + m.Length - k.T.Length; cmdAntes = false; k = null; r.Add(new Tk { K = 'T', T = s.Substring(p, 1) }); p++; if (p < s.Length) { r[r.Count - 1].T += s[p]; p++; } continue; }
                r.Add(k); cmdAntes = true; p = fim; if (pos != null && m.Value[0] != '<') pos.Add(m.Index);
                if (m.Value[0] == '/' && p < s.Length && s[p] == ' ') p++;   // o espaco que separa o comando do texto nao aparece
            }
            if (p < s.Length) { Tk t = new Tk(); t.K = 'T'; t.T = s.Substring(p); r.Add(t); }
            return r;
        }
        static Tk Cmd(string c, string v, bool tag)
        {
            Tk k = new Tk(); int n;
            switch (c.ToLowerInvariant())
            {
                case "n": if (v != null) return null; k.K = 'n'; return k;
                case "r": if (v != null) return null; k.K = 'r'; return k;
                case "s":
                    k.K = 's'; if (v == null) { k.N = tag ? 100 : Menor; return k; }
                    if (!int.TryParse(v, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n)) return null;
                    k.N = Math.Max(Min, Math.Min(Max, Math.Abs(n))); return k;   // no Riva o negativo e a letra menor embaixo da linha: aqui so o tamanho
                case "c":
                    k.K = 'c'; if (v == null) { if (!tag) return null; k.C = Color.Empty; return k; }
                    if (v.Length == 8) v = v.Substring(2);
                    if (v.Length != 6 || !int.TryParse(v, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out n)) return null;
                    k.C = Color.FromArgb(255, (n >> 16) & 255, (n >> 8) & 255, n & 255); return k;
            }
            return null;
        }
        public static bool Tem(string s) { return !string.IsNullOrEmpty(s) && (s.IndexOf('/') >= 0 || s.IndexOf('\\') >= 0 || s.IndexOf('<') >= 0) && Rx.IsMatch(s); }
        // nomes salvos antes da v1.75 continuam aparecendo iguais: o que hoje seria comando ganha a barra dupla
        public static string Escapa(string s)
        {
            if (!Tem(s)) return s;
            List<int> pos = new List<int>(); Quebra(s, pos);
            StringBuilder b = new StringBuilder(s); for (int i = pos.Count - 1; i >= 0; i--) b.Insert(pos[i], s[pos[i]]);
            return b.ToString();
        }
        public static OvTexto Ler(string s, int baseSz)
        {
            OvTexto o = new OvTexto(); Linha l = new Linha(); int sz = baseSz; Color c = Color.Empty; l.Sz = sz; List<Linha> all = o.L; int mx = 0;
            Action fecha = delegate
            {
                if (l.R.Count > 0)
                {   // espacos nas pontas da linha nao contam
                    l.R[0].T = l.R[0].T.TrimStart(); l.R[l.R.Count - 1].T = l.R[l.R.Count - 1].T.TrimEnd();
                    l.R.RemoveAll(delegate(Run x) { return x.T.Length == 0; });
                }
                l.Sz = l.R.Count == 0 ? sz : 0; foreach (Run x in l.R) l.Sz = Math.Max(l.Sz, x.Sz);
                all.Add(l); l = new Linha();
            };
            foreach (Tk k in Quebra(s ?? ""))
            {
                if (k.K == 'n') { fecha(); if (++mx >= 40) break; }
                else if (k.K == 's') sz = Math.Max(Min, Math.Min(Max, k.N * baseSz / 100));
                else if (k.K == 'c') c = k.C;
                else if (k.K == 'r') { sz = baseSz; c = Color.Empty; }
                else
                {
                    Run u = l.R.Count > 0 ? l.R[l.R.Count - 1] : null;
                    if (u != null && u.Sz == sz && u.C == c) u.T += k.T; else { u = new Run(); u.T = k.T; u.Sz = sz; u.C = c; l.R.Add(u); }
                }
            }
            fecha();
            o.ValSz = sz; o.Val = -1; for (int i = 0; i < all.Count; i++) if (!all[i].Vazia) o.Val = i;
            return o;
        }
    }

    static class Overlay
    {
        public static Dictionary<string, int> Sizes = new Dictionary<string, int>();   // v1.75: tamanho da letra por item, em % (ausente = 100)
        public static bool Vazia(string key) { return key.StartsWith("@GAP"); }          // v1.75: linha em branco entre os grupos (repete a vontade)
        public static bool Texto(string key) { return key.StartsWith("@TXT"); }
        public static string NovaChave(string pre) { int n = 1; string k; do { k = pre + n++; } while (Items.Contains(k)); Colors.Remove(k); NameColors.Remove(k); Names.Remove(k); Sizes.Remove(k); Graphs.Remove(k); return k; }   // o numero pode ser de um item ja removido: nao herda a cor nem o texto dele
        public class Row { public OvTexto Tx; public string Key, Label, Value; public bool Hot, HasCol, HasNCol; public Color Col, NCol; public float[] Hist; public float GMax; public int GSlots; public string Tag; }
        public static readonly string[][] Specials = {
            new string[] { "@FPS", "FPS (API + frames/s)" }, new string[] { "@FT", "Current frametime (ms)" }, new string[] { "@FTA", "Average frametime (ms)" },
            new string[] { "@L1", "1% low (FPS)" }, new string[] { "@L01", "0.1% low (FPS)" } };
        public static string FontName = "Segoe UI"; public static bool BoldVal = true, Outline = true, ValBox; public static Color LabCol = Color.Empty, ValCol = Color.Empty;
        static double ftCur, ftAvg, ftL1, ftL01; static bool ftOk;
        static string Hx(Color c) { return c.IsEmpty ? "" : (c.R << 16 | c.G << 8 | c.B).ToString("X6"); }
        static Color Cx(string t) { int v; return t.Length == 6 && int.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v) ? Color.FromArgb(255, (v >> 16) & 255, (v >> 8) & 255, v & 255) : Color.Empty; }
        public static Dictionary<string, Color> Colors = new Dictionary<string, Color>(), NameColors = new Dictionary<string, Color>();
        public static Dictionary<string, string> Hdrs = new Dictionary<string, string>();   // titulo do topo por layout (vazio = padrao)
        public static HashSet<string> Graphs = new HashSet<string>(); static Dictionary<string, List<float>> hist = new Dictionary<string, List<float>>();
        public static Dictionary<string, string> Names = new Dictionary<string, string>();
        public static bool Compact, ColName; public static int HotTemp = 80;
        static readonly string[] Sep = { "~|~" };

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);

        public static bool On, Editing, Hidden;
        public static int KeyMods, KeyVk;      // atalho para mostrar/ocultar (mods: 1=Ctrl 2=Shift 4=Alt)
        public static int Scale = 100, Mode, Opac = 85, Layout;   // Layout: 0 padrao, 1 sem fundo nem contorno, 2 so contorno, 3 barra lateral, 4 neon, 5 terminal
        public static double Fx, Fy;
        public static List<string> Items = new List<string>();
        public static event Action StateChanged;
        static OverlayForm win; static Timer tm; static Screen editScreen;
        static DateTime lastTry = DateTime.MinValue, fpsAt = DateTime.MinValue;
        static uint fpsPid, ftPid; static int fpsVal; static string fpsApi; static bool fpsGame;
        static volatile bool ftRtss;   // frametime/FPS vindo do RivaTuner (aberto) em vez do ETW
        static List<Sn> cacheSrc; static int cacheCount = -1; static Dictionary<string, Sn> cache = new Dictionary<string, Sn>();
        static readonly uint myPid = (uint)Process.GetCurrentProcess().Id;

        static int I(string k, int d) { int v; return int.TryParse(Settings.Get(k, d.ToString()), out v) ? v : d; }
        static double Dd(string k, double d) { double v; return double.TryParse(Settings.Get(k, d.ToString(CultureInfo.InvariantCulture)), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : d; }
        public static void Load()
        {
            On = Settings.Get("ov.on", "0") == "1";
            Scale = Math.Max(50, Math.Min(200, (int)Math.Round(I("ov.size", 100) / 5.0) * 5)); Mode = Math.Max(0, Math.Min(2, I("ov.mode", 0))); Opac = Math.Max(50, Math.Min(100, (int)Math.Round(I("ov.op", 85) / 5.0) * 5)); Layout = Math.Max(0, Math.Min(OverlayForm.Layouts.Length - 1, I("ov.lay", 0)));   // v1.67: o limite era 24 (da epoca de 25 layouts): todo layout acima disso voltava como o 24 ao reabrir e ao importar .bto
            Fx = Math.Max(0, Math.Min(1, Dd("ov.fx", 0))); Fy = Math.Max(0, Math.Min(1, Dd("ov.fy", 0)));
            Items = new List<string>(Settings.Get("ov.items", "@FPS").Split(new string[] { "~|~" }, StringSplitOptions.RemoveEmptyEntries));
            Items.RemoveAll(delegate(string it) { return it.StartsWith("@") && !Texto(it) && !Vazia(it) && Array.FindIndex(Specials, delegate(string[] sp) { return sp[0] == it; }) < 0; });
            KeyMods = I("ov.keymods", 3); KeyVk = I("ov.keyvk", (int)Keys.O);   // padrao: Ctrl+Shift+O
            FontName = Settings.Get("ov.font", "Segoe UI"); if (FontName.Length == 0) FontName = "Segoe UI";
            BoldVal = Settings.Get("ov.bold", "1") == "1"; Outline = Settings.Get("ov.outline", "1") == "1"; ValBox = Settings.Get("ov.valbox", "0") == "1"; LabCol = Cx(Settings.Get("ov.clab", "")); ValCol = Cx(Settings.Get("ov.cval", ""));
            Compact = Settings.Get("ov.compact", "0") == "1"; ColName = Settings.Get("ov.colname", "0") == "1"; HotTemp = I("ov.hot", 80);
            Colors.Clear(); NameColors.Clear(); Names.Clear(); Graphs.Clear(); Hdrs.Clear();
            foreach (string e in Settings.Get("ov.hdrs", "").Split(Sep, StringSplitOptions.RemoveEmptyEntries)) { int i = e.IndexOf("~=~"); if (i > 0 && e.Length > i + 3) Hdrs[e.Substring(0, i)] = e.Substring(i + 3); }
            foreach (string e in Settings.Get("ov.ncols", "").Split(Sep, StringSplitOptions.RemoveEmptyEntries))
            {
                int i = e.IndexOf("~=~"); int rgb;
                if (i > 0 && int.TryParse(e.Substring(i + 3), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rgb)) NameColors[e.Substring(0, i)] = Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);
            }
            foreach (string e in Settings.Get("ov.graphs", "").Split(Sep, StringSplitOptions.RemoveEmptyEntries)) Graphs.Add(e);
            foreach (string e in Settings.Get("ov.cols", "").Split(Sep, StringSplitOptions.RemoveEmptyEntries))
            {
                int i = e.IndexOf("~=~"); int rgb;
                if (i > 0 && int.TryParse(e.Substring(i + 3), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rgb)) Colors[e.Substring(0, i)] = Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);
            }
            foreach (string e in Settings.Get("ov.names", "").Split(Sep, StringSplitOptions.RemoveEmptyEntries))
            {
                int i = e.IndexOf("~=~"); if (i > 0 && e.Length > i + 3) Names[e.Substring(0, i)] = Settings.Get("ov.cmd", "") == "1" ? e.Substring(i + 3) : OvTexto.Escapa(e.Substring(i + 3));
            }
            if (Settings.Get("ov.cmd", "") != "1")   // v1.75: daqui em diante "/n", "/s"... nos nomes sao comandos (os nomes antigos ja foram protegidos acima)
            {
                List<string> on = new List<string>(); foreach (KeyValuePair<string, string> kv in Names) on.Add(kv.Key + "~=~" + Util.SemSep(kv.Value));
                Settings.Set("ov.names", string.Join("~|~", on.ToArray())); Settings.Set("ov.cmd", "1");
            }
            Sizes.Clear();
            foreach (string e in Settings.Get("ov.sizes", "").Split(Sep, StringSplitOptions.RemoveEmptyEntries))
            {
                int i = e.IndexOf("~=~"), v; if (i > 0 && int.TryParse(e.Substring(i + 3), out v) && v != 100) Sizes[e.Substring(0, i)] = Math.Max(OvTexto.Min, Math.Min(OvTexto.Max, v));
            }
        }
        public static void SetHdr(string layout, string t, string def)
        {
            t = (t ?? "").Replace("~", "").Replace("\r", " ").Replace("\n", " ").Trim(); if (t.Length > 24) t = t.Substring(0, 24);
            if (t.Length == 0 || t == def) Hdrs.Remove(layout); else Hdrs[layout] = t;
            Commit();
        }
        public static void SetName(string key, string n) { if (string.IsNullOrEmpty(n)) Names.Remove(key); else Names[key] = n.Replace("~", "").Replace("\r", " ").Replace("\n", " "); Commit(); }
        // todas as chaves da configuracao (usadas para salvar, desfazer/refazer e exportar/importar)
        static readonly string[] CfgKeys = { "ov.size", "ov.mode", "ov.op", "ov.lay", "ov.fx", "ov.fy", "ov.items", "ov.compact", "ov.colname", "ov.hot", "ov.cols", "ov.names", "ov.keymods", "ov.keyvk", "ov.ncols", "ov.graphs", "ov.hdrs", "ov.valbox", "ov.font", "ov.bold", "ov.outline", "ov.clab", "ov.cval", "ov.sizes", "ov.cmd" };
        static List<KeyValuePair<string, string>> Dump()
        {
            List<KeyValuePair<string, string>> d = new List<KeyValuePair<string, string>>();
            List<string> cl = new List<string>(); foreach (KeyValuePair<string, Color> kv in Colors) cl.Add(kv.Key + "~=~" + (kv.Value.R << 16 | kv.Value.G << 8 | kv.Value.B).ToString("X6"));
            List<string> nl = new List<string>(); foreach (KeyValuePair<string, string> kv in Names) nl.Add(kv.Key + "~=~" + Util.SemSep(kv.Value));   // v1.66: sem "~" (separador)
            d.Add(new KeyValuePair<string, string>("ov.size", Scale.ToString())); d.Add(new KeyValuePair<string, string>("ov.mode", Mode.ToString()));
            d.Add(new KeyValuePair<string, string>("ov.op", Opac.ToString())); d.Add(new KeyValuePair<string, string>("ov.lay", Layout.ToString()));
            d.Add(new KeyValuePair<string, string>("ov.fx", Fx.ToString("0.####", CultureInfo.InvariantCulture))); d.Add(new KeyValuePair<string, string>("ov.fy", Fy.ToString("0.####", CultureInfo.InvariantCulture)));
            d.Add(new KeyValuePair<string, string>("ov.items", string.Join("~|~", Items.ToArray())));
            d.Add(new KeyValuePair<string, string>("ov.compact", Compact ? "1" : "0")); d.Add(new KeyValuePair<string, string>("ov.colname", ColName ? "1" : "0"));
            d.Add(new KeyValuePair<string, string>("ov.hot", HotTemp.ToString()));
            d.Add(new KeyValuePair<string, string>("ov.cols", string.Join("~|~", cl.ToArray()))); d.Add(new KeyValuePair<string, string>("ov.names", string.Join("~|~", nl.ToArray())));
            List<string> ncl = new List<string>(); foreach (KeyValuePair<string, Color> kv in NameColors) ncl.Add(kv.Key + "~=~" + (kv.Value.R << 16 | kv.Value.G << 8 | kv.Value.B).ToString("X6"));
            d.Add(new KeyValuePair<string, string>("ov.ncols", string.Join("~|~", ncl.ToArray()))); d.Add(new KeyValuePair<string, string>("ov.graphs", string.Join("~|~", new List<string>(Graphs).ToArray())));
            List<string> hl2 = new List<string>(); foreach (KeyValuePair<string, string> kv in Hdrs) hl2.Add(kv.Key + "~=~" + kv.Value);
            d.Add(new KeyValuePair<string, string>("ov.hdrs", string.Join("~|~", hl2.ToArray())));
            List<string> sl = new List<string>(); foreach (KeyValuePair<string, int> kv in Sizes) sl.Add(kv.Key + "~=~" + kv.Value);
            d.Add(new KeyValuePair<string, string>("ov.sizes", string.Join("~|~", sl.ToArray()))); d.Add(new KeyValuePair<string, string>("ov.cmd", "1"));
            d.Add(new KeyValuePair<string, string>("ov.valbox", ValBox ? "1" : "0"));
            d.Add(new KeyValuePair<string, string>("ov.font", FontName)); d.Add(new KeyValuePair<string, string>("ov.bold", BoldVal ? "1" : "0")); d.Add(new KeyValuePair<string, string>("ov.outline", Outline ? "1" : "0"));
            d.Add(new KeyValuePair<string, string>("ov.clab", Hx(LabCol))); d.Add(new KeyValuePair<string, string>("ov.cval", Hx(ValCol)));
            d.Add(new KeyValuePair<string, string>("ov.keymods", KeyMods.ToString())); d.Add(new KeyValuePair<string, string>("ov.keyvk", KeyVk.ToString()));
            return d;
        }
        public static void Save()
        {
            Settings.Set("ov.on", On ? "1" : "0");
            foreach (KeyValuePair<string, string> kv in Dump()) Settings.Set(kv.Key, kv.Value);
        }
        static string Snap() { StringBuilder sb = new StringBuilder(); foreach (KeyValuePair<string, string> kv in Dump()) sb.Append(kv.Key).Append('=').Append(kv.Value).Append('\n'); return sb.ToString(); }
        static void ApplyText(string text)
        {
            foreach (string line in text.Replace("\r", "").Split('\n'))
            {
                int i = line.IndexOf('='); if (i <= 0) continue;
                string k = line.Substring(0, i).Trim();
                if (Array.IndexOf(CfgKeys, k) >= 0) Settings.Set(k, line.Substring(i + 1));
            }
            bool on = On; Load(); On = on;
        }
        // desfazer / refazer: cada alteracao confirmada (Commit) guarda o estado anterior
        static string lastSnap; static readonly Stack<string> undo = new Stack<string>(), redo = new Stack<string>();
        public static bool CanUndo { get { return undo.Count > 0; } }
        public static bool CanRedo { get { return redo.Count > 0; } }
        static void Record()
        {
            string n = Snap();
            if (lastSnap == null) { lastSnap = n; return; }
            if (n == lastSnap) return;
            undo.Push(lastSnap); if (undo.Count > 100) { Stack<string> t = new Stack<string>(); foreach (string x in undo) t.Push(x); undo.Clear(); string[] arr = t.ToArray(); for (int i = 1; i < arr.Length; i++) undo.Push(arr[i]); }
            redo.Clear(); lastSnap = n;
        }
        public static void Undo()
        {
            if (undo.Count == 0) return;
            redo.Push(lastSnap ?? Snap()); lastSnap = undo.Pop();
            ApplyText(lastSnap); Ver++; Save(); Notify(); Tick();
        }
        public static void Redo()
        {
            if (redo.Count == 0) return;
            undo.Push(lastSnap ?? Snap()); lastSnap = redo.Pop();
            ApplyText(lastSnap); Ver++; Save(); Notify(); Tick();
        }
        // v1.68 (F5): a 2a linha marca que os nomes dos sensores ja sao os da v1.68 (um .bto antigo e migrado ao importar)
        public static string Export() { StringBuilder sb = new StringBuilder(Instalacao.BtoCabecalho + "\n" + BoardFix.BtoMarca + "\n"); sb.Append(Snap()); return sb.ToString(); }
        public static int Import(string text)
        {
            text = BoardFix.MigrateBto(MigraIngles.Bto(text));          // v1.68 (F5): .bto salvo antes da correcao dos nomes do NCT6687D (placas MSI)
            Record();                                  // garante que o estado atual possa ser desfeito
            int n = 0; foreach (string line in text.Replace("\r", "").Split('\n')) { int i = line.IndexOf('='); if (i > 0 && Array.IndexOf(CfgKeys, line.Substring(0, i).Trim()) >= 0) n++; }
            if (n == 0) return 0;
            if (("\n" + text).IndexOf("\nov.cmd=") < 0) { Settings.Set("ov.cmd", ""); Settings.Set("ov.sizes", ""); }   // v1.75: .bto de versao anterior: os nomes sao so texto
            ApplyText(text); Commit(); return n;
        }
        public static void ResetAll()
        {
            Scale = 100; Opac = 85; Layout = 0; Mode = 0; Fx = 0; Fy = 0; Items = new List<string>(new string[] { "@FPS" }); Colors.Clear(); NameColors.Clear(); Graphs.Clear(); Hdrs.Clear(); Names.Clear(); Sizes.Clear();
            Compact = false; ColName = false; HotTemp = 80; FontName = "Segoe UI"; BoldVal = true; Outline = true; ValBox = false; LabCol = Color.Empty; ValCol = Color.Empty; Commit();
        }
        public static string KeyName()
        {
            if (KeyVk == 0) return "(none)";
            return ((KeyMods & 1) != 0 ? "Ctrl+" : "") + ((KeyMods & 2) != 0 ? "Shift+" : "") + ((KeyMods & 4) != 0 ? "Alt+" : "") + TeclaNome(KeyVk);
        }
        // v1.65: o nome que aparece na tecla (pelo teclado configurado no Windows) em vez do nome interno ("OemOpenBrackets" -> "[")
        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);
        public static string TeclaNome(int vk)
        {
            string n = ((Keys)vk).ToString();
            if (vk >= 0x30 && vk <= 0x39) return ((char)vk).ToString();   // D0..D9 -> 0..9
            if (n.StartsWith("Oem"))
                try
                {
                    uint ch = MapVirtualKey((uint)vk, 2) & 0x7FFFFFFF;   // MAPVK_VK_TO_CHAR (o bit alto marca tecla de acento)
                    if (ch > 32 && ch < 0xFFFF) return ((char)ch).ToString().ToUpperInvariant();
                }
                catch (Exception) { }
            return n;
        }
        // Atalho global registrado no Windows (RegisterHotKey): a combinacao fica reservada para o BunoTunner e NAO chega aos outros programas.
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        class HotWnd : NativeWindow
        {
            public HotWnd() { CreateParams cp = new CreateParams(); cp.Parent = (IntPtr)(-3); CreateHandle(cp); }   // janela so de mensagens (HWND_MESSAGE)
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x312 && m.WParam.ToInt32() == 0x4254) { try { ToggleVisible(); } catch (Exception) { } return; }
                base.WndProc(ref m);
            }
        }
        static HotWnd hw; static int regMods = -1, regVk = -1; public static bool KeyOk = true; static bool keyPaused;
        // registra (ou re-registra) o atalho conforme a configuracao atual; chamado a cada mudanca
        public static void ApplyKey()
        {
            try
            {
                int vk = keyPaused ? 0 : KeyVk, mods = keyPaused ? 0 : KeyMods;
                if (hw == null) hw = new HotWnd();
                if (vk == regVk && mods == regMods) return;
                if (regVk > 0) UnregisterHotKey(hw.Handle, 0x4254);
                regVk = vk; regMods = mods; KeyOk = true;
                if (vk == 0) return;
                uint m = 0x4000 | ((mods & 1) != 0 ? 2u : 0u) | ((mods & 2) != 0 ? 4u : 0u) | ((mods & 4) != 0 ? 1u : 0u);   // NOREPEAT | CTRL | SHIFT | ALT
                KeyOk = RegisterHotKey(hw.Handle, 0x4254, m, (uint)vk);
            }
            catch (Exception) { KeyOk = false; }
        }
        // durante a captura de um novo atalho, o antigo e liberado para que a combinacao chegue ate a janela de configuracao
        public static void PauseKey(bool p) { keyPaused = p; ApplyKey(); }
        public static void ToggleVisible()
        {
            if (!On) { On = true; Hidden = false; } else Hidden = !Hidden;
            Save(); Notify(); Tick();
        }
        // ---- linha do frametime continua (como no RivaTuner) ----
        // o numero do frametime muda no intervalo escolhido; a LINHA anda o tempo todo: ~60x por segundo pega os quadros novos
        // do ETW e redesenha so o overlay, um ponto por quadro, rolando da direita para a esquerda, com escala estavel
        const int FtSlots = 300;          // quantos quadros cabem na largura do grafico
        static float ftScale; static int ftBusy;
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        static void FtFill(Row r)
        {
            float[] fr = ftRtss ? Rtss.GetFrames(ftPid, FtSlots) : FpsMon.GetFrames(ftPid, 40.0, FtSlots);   // ate 300 quadros (antes so 6 s: a 25 FPS enchia metade do grafico)
            if (fr == null || fr.Length < 2) return;
            float mx = 0, sum = 0; foreach (float v in fr) { if (v > mx) mx = v; sum += v; }
            float avg = sum / fr.Length, target = Math.Max(mx * 1.15f, avg * 2f);
            target = Math.Max(target, 4f);
            // sobe na hora (um engasgo cabe no grafico) e desce devagar (a escala nao fica pulando)
            ftScale = ftScale <= 0 || target > ftScale ? target : ftScale + (target - ftScale) * 0.02f;
            r.Hist = fr; r.GMax = ftScale; r.GSlots = FtSlots;
        }
        static string Hex(Color c) { return c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }
        static string Clean(string t) { return (t ?? "").Replace("<", "(").Replace(">", ")").Replace("\n", " "); }
        // overlay do BunoTunner no formato do RTSS: rotulo a esquerda, valor alinhado a direita, cores e graficos
        static bool RtssOsd(List<Row> rows)
        {
            int lw = 4, vw = 4;
            foreach (Row r in rows) { if (r.Tx == null) lw = Math.Max(lw, Clean(r.Label).Length); else foreach (OvTexto.Linha l in r.Tx.L) lw = Math.Max(lw, Clean(l.Puro).Length); vw = Math.Max(vw, Clean(r.Value).Length); }
            List<Rtss.Graph> gs = new List<Rtss.Graph>(); List<int> gRow = new List<int>();
            int gwid = -(lw + vw + 2);   // largura do grafico em caracteres (negativo = em simbolos), igual a do texto
            for (int i = 0; i < rows.Count; i++)
            {
                Row r = rows[i]; if (r.Hist == null) continue;
                Rtss.Graph g = new Rtss.Graph(); g.W = gwid; g.H = -2;
                if (r.Key == "@FT") { g.Flags = Rtss.GFrametime; g.Min = 0; g.Max = Math.Max(20f, ftScale) * 1000f; }       // o RTSS preenche com o frametime dele (us)
                else if (r.Key == "@FPS") { g.Flags = Rtss.GFramerate; g.Min = 0; g.Max = Math.Max(60f, fpsVal * 1.5f); }
                else
                {
                    float mn = float.MaxValue, mx = float.MinValue; foreach (float v in r.Hist) { if (v < mn) mn = v; if (v > mx) mx = v; }
                    if (mx - mn < 1e-3f) { mn -= 1; mx += 1; }
                    g.Flags = Rtss.GFilled; g.Min = mn; g.Max = mx; g.Data = r.Hist;
                }
                gs.Add(g); gRow.Add(i);
            }
            return Rtss.WriteOsd(delegate(string[] tags)
            {
                StringBuilder sb = new StringBuilder();
                sb.Append("<A0=-" + vw + "><A1=" + (lw + 1) + "><S1=60>");
                for (int i = 0; i < rows.Count; i++)
                {
                    Row r = rows[i];
                    Color vc = r.Hot ? Color.FromArgb(255, 70, 70) : (r.HasCol ? r.Col : (!ValCol.IsEmpty ? ValCol : Color.White));
                    Color lc = r.HasNCol ? r.NCol : (ColName && r.HasCol && !r.Hot) ? r.Col : (!LabCol.IsEmpty ? LabCol : Color.FromArgb(200, 200, 200));
                    string lab = Clean(r.Label), val = Clean(r.Value);
                    if (r.Tx != null) { RivaTx(sb, r, lc, vc); int gt = gRow.IndexOf(i); if (gt >= 0 && tags[gt].Length > 0) sb.Append("<C=" + Hex(vc) + ">" + tags[gt] + "<C>\n"); continue; }
                    if (r.Key.StartsWith("@TXT")) { sb.Append("<C=" + Hex(lc) + ">" + (lab.Length > 0 ? lab : val) + "<C>\n"); continue; }
                    if (Compact) sb.Append("<C=" + Hex(vc) + ">" + val + "<C>");
                    else sb.Append("<A1><C=" + Hex(lc) + ">" + lab + "<C><A>" + (r.Tag != null ? "<S1><C=808080>" + r.Tag + "<C><S>" : "") + "<A0><C=" + Hex(vc) + ">" + val + "<C><A>");
                    sb.Append("\n");
                    int gi = gRow.IndexOf(i);
                    if (gi >= 0 && tags[gi].Length > 0) sb.Append("<C=" + Hex(vc) + ">" + tags[gi] + "<C>\n");
                }
                return sb.ToString();
            }, gs);
        }

        // v1.75: linha em branco, linha nova e tamanhos nas tags do RivaTuner (o espaco segura a altura da linha vazia)
        static string Tam(int z) { return "<S=" + (z < 100 ? "-" : "") + z + ">"; }   // negativo = letra menor apoiada na base da linha
        static void RivaTx(StringBuilder sb, Row r, Color lc, Color vc)
        {
            bool tt = Texto(r.Key);
            for (int k = 0; k < r.Tx.L.Count; k++)
            {
                OvTexto.Linha l = r.Tx.L[k];
                if (l.Vazia && k != r.Tx.Val) { sb.Append(l.Sz == 100 ? " \n" : Tam(l.Sz) + " <S>\n"); continue; }
                bool mostra = !Compact || tt;
                if (!mostra && k != r.Tx.Val) continue;
                if (mostra)
                {
                    if (!Compact && !tt) sb.Append("<A1>");
                    foreach (OvTexto.Run u in l.R)
                        sb.Append(u.Sz != 100 ? Tam(u.Sz) : "").Append("<C=" + Hex(u.C.IsEmpty ? (Compact ? vc : lc) : u.C) + ">").Append(Clean(u.T)).Append("<C>").Append(u.Sz != 100 ? "<S>" : "");
                    if (!Compact && !tt) sb.Append("<A>");
                }
                if (k == r.Tx.Val && !tt)
                {
                    if (!Compact) sb.Append(r.Tag != null ? "<S1><C=808080>" + r.Tag + "<C><S>" : "").Append("<A0>");
                    sb.Append(r.Tx.ValSz != 100 ? Tam(r.Tx.ValSz) : "").Append("<C=" + Hex(vc) + ">").Append(Clean(r.Value)).Append("<C>").Append(r.Tx.ValSz != 100 ? "<S>" : "");
                    if (!Compact) sb.Append("<A>");
                }
                sb.Append("\n");
            }
        }

        static void FtLine()
        {
            if (Editing || Hidden || !On || !fpsGame || !ftOk || !Graphs.Contains("@FT") || win == null || win.IsDisposed || !win.Visible) return;
            Row r = win.RowOf("@FT"); if (r == null) return;
            FtFill(r);
            win.Repaint();
        }

        public static void Init()
        {
            if (tm != null) return;
            Load(); lastSnap = Snap();
            tm = new Timer(); tm.Interval = 500; tm.Tick += delegate { try { Tick(); } catch (Exception) { } };
            tm.Start();
            // linha do frametime: redesenha a cada atualizacao do monitor (DwmFlush espera o proximo quadro da tela: 60/144/240 Hz)
            Th.Thread lt = new Th.Thread(delegate()
            {
                while (true)
                {
                    try
                    {
                        OverlayForm w = win;
                        bool need = On && !Hidden && !Editing && fpsGame && ftOk && Graphs.Contains("@FT") && w != null && !w.IsDisposed && w.IsHandleCreated;
                        if (!need) { Th.Thread.Sleep(100); continue; }
                        if (DwmFlush() != 0) Th.Thread.Sleep(8);
                        if (Th.Interlocked.CompareExchange(ref ftBusy, 1, 0) != 0) continue;   // o anterior ainda nao terminou: pula este
                        try { w.BeginInvoke(new Action(delegate { try { FtLine(); } catch (Exception) { } finally { ftBusy = 0; } })); }
                        catch (Exception) { ftBusy = 0; Th.Thread.Sleep(50); }
                    }
                    catch (Exception) { Th.Thread.Sleep(100); }
                }
            });
            lt.IsBackground = true; lt.Name = "BunoFtLine"; lt.Start();
            ApplyKey();
            Application.ApplicationExit += delegate { Rtss.ReleaseOsd(); FpsMon.Stop(); };
        }
        public static int Ver;   // v1.75: muda a cada alteracao no menu: o overlay redesenha na hora (cores, fonte e layout demoravam ate 2 s)
        public static void Commit() { Ver++; Record(); Save(); Notify(); Tick(); }
        public static void Notify() { ApplyKey(); if (StateChanged != null) StateChanged(); }
        public static bool Preview;   // v1.75: "Show it on the screen now": o overlay normal aparece mesmo sem jogo, so com o menu aberto
        public static Rectangle Area() { return win != null && !win.IsDisposed && win.Visible ? win.Bounds : Rectangle.Empty; }
        public static void SetPreview(bool v, Screen sc) { Preview = v; if (sc != null) editScreen = sc; Tick(); }
        public static void SetEditing(bool v, Screen sc)
        {
            Editing = v; if (sc != null) editScreen = sc;
            if (!v) Save();
            Notify(); Tick();
        }
        public static void Corner(double fx, double fy) { Fx = fx; Fy = fy; Commit(); }
        public static void MoveItem(int from, int to)
        {
            if (from < 0 || from >= Items.Count) return;
            string it = Items[from]; Items.RemoveAt(from);
            if (to > from) to--;
            to = Math.Max(0, Math.Min(Items.Count, to));
            Items.Insert(to, it); Commit();
        }
        public static void RemoveAt(int i) { if (i >= 0 && i < Items.Count) { Items.RemoveAt(i); Commit(); } }

        // ---- sensores ----
        public static string OvKey(Sn s) { return s.Type + "~;~" + s.Key; }
        public static Sn Find(string key)
        {
            List<Sn> src = SensorHub.AllSensors;
            if (src != cacheSrc || src.Count != cacheCount)
            {
                cache.Clear(); cacheSrc = src; cacheCount = src.Count;
                foreach (Sn s in src.ToArray()) cache[OvKey(s)] = s;
            }
            Sn r; return cache.TryGetValue(key, out r) ? r : null;
        }
        static string Short(string t)
        {
            switch (t)
            {
                case "Temperature": return "Temp"; case "Load": return "Usage"; case "Clock": return "Clock"; case "Power": return "Power";
                case "Fan": return "Fan"; case "Voltage": return "Voltage"; case "Control": return "Ctrl"; default: return "";
            }
        }
        public static string LabelOf(Sn s)
        {
            string n = s.Name, a = s.Area;
            // v1.69: "RAM Usage" / "Virtual Memory Usage" (antes as duas apareciam com o mesmo nome na lista)
            if (s.Group == WinMem.Total || s.Group == WinMem.Virtual) return (s.Group == WinMem.Total ? "RAM " : "Virtual Memory ") + (n == "Memory" ? "Usage" : n.Replace("Memory ", ""));
            if (a != "Others" && a != "Coolers" && n.ToUpperInvariant().IndexOf(a.ToUpperInvariant()) < 0) n = a + " " + n;
            string sh = Short(s.Type);
            if (sh.Length > 0 && n.IndexOf(sh, StringComparison.OrdinalIgnoreCase) < 0 && !(sh == "Usage" && n.IndexOf("Load", StringComparison.OrdinalIgnoreCase) >= 0)) n += " " + sh;
            return n.Length > 30 ? n.Substring(0, 29) + "…" : n;
        }
        public static string LabelOf(string key)
        {
            if (key.StartsWith("@TXT")) return "Text";
            if (Vazia(key)) return "Blank line";
            foreach (string[] sp in Specials) if (sp[0] == key) return sp[1];
            Sn s = Find(key);
            if (s != null) return LabelOf(s);
            int i = key.LastIndexOf("~:~");
            return (i >= 0 ? key.Substring(i + 3) : key) + " (unavailable)";
        }
        public static string ValueOf(Sn s)
        {
            float? v = s.Last; if (!v.HasValue) return "-";
            string f = "0";
            if (s.Type == "Voltage" || s.Type == "Current") f = "0.00"; else if (s.Type == "Power" || s.Type == "Data" || s.Type == "SmallData") f = "0.#";
            if (s.UnitIdx != 0 && s.Type != "Temperature") f = "0.##";
            return s.Conv(v.Value).ToString(f, CultureInfo.InvariantCulture) + " " + s.UName;
        }

        static bool Covers(IntPtr fg)
        {
            RECT r; if (!GetWindowRect(fg, out r)) return false;
            Rectangle b = Screen.FromHandle(fg).Bounds;
            return r.L <= b.Left + 2 && r.T <= b.Top + 2 && r.R >= b.Right - 2 && r.B >= b.Bottom - 2;
        }

        // v1.75: uma linha so, com o texto que esta sendo digitado, para a previa da janela de texto (nao mexe na lista nem nos graficos)
        public static List<Row> Previa(string key, string nome)
        {
            List<string> it = Items; HashSet<string> gr = Graphs; string old; bool tem = Names.TryGetValue(key, out old);
            try
            {
                Items = new List<string>(new string[] { key }); Graphs = new HashSet<string>();
                if (nome.Trim().Length == 0) Names.Remove(key); else Names[key] = nome;
                List<Row> l = Linhas(fpsGame, fpsVal, fpsApi); if (nome.Trim().Length == 0 && Texto(key)) l.Clear(); return l;
            }
            finally { Items = it; Graphs = gr; if (tem) Names[key] = old; else Names.Remove(key); }
        }
        // as linhas prontas para desenhar, na ordem da lista
        static List<Row> Linhas(bool game, int fps, string api)
        {
            List<Row> rows = new List<Row>();
            foreach (string k in Items)
            {
                Row r = new Row(); r.Key = k;
                if (k == "@FPS") { r.Label = api ?? "FPS"; r.Value = game ? fps + " FPS" : "-- FPS"; }
                else if (k == "@FT") { r.Label = "Frametime"; r.Value = ftOk ? ftCur.ToString("0.0", CultureInfo.InvariantCulture) + " ms" : "-- ms"; if (ftRtss && ftOk) r.Tag = "RTSS"; }
                else if (k == "@FTA") { r.Label = "Average frametime"; r.Value = ftOk ? ftAvg.ToString("0.0", CultureInfo.InvariantCulture) + " ms" : "-- ms"; }
                else if (k == "@L1") { r.Label = "1% low"; r.Value = ftOk ? Math.Round(ftL1) + " FPS" : "-- FPS"; }
                else if (k == "@L01") { r.Label = "0.1% low"; r.Value = ftOk ? Math.Round(ftL01) + " FPS" : "-- FPS"; }
                else if (Vazia(k)) { r.Label = r.Value = ""; r.Tx = new OvTexto(); OvTexto.Linha gl = new OvTexto.Linha(); int gz; gl.Sz = Sizes.TryGetValue(k, out gz) ? gz : 100; r.Tx.L.Add(gl); r.Tx.Val = -1; rows.Add(r); continue; }
                else
                {
                    Sn s = Find(k); r.Label = LabelOf(k); r.Value = s != null ? ValueOf(s) : "-";
                    r.Hot = HotTemp > 0 && s != null && s.Type == "Temperature" && s.Last.HasValue && s.Last.Value >= HotTemp;
                }
                string nm; bool temN = Names.TryGetValue(k, out nm); string orig = r.Label; if (temN) r.Label = nm;
                int isz; if (!Sizes.TryGetValue(k, out isz)) isz = 100;
                if (isz != 100 || (temN && OvTexto.Tem(nm)))
                {
                    if (temN) { r.Tx = OvTexto.Ler(nm, isz); if (r.Tx.Val < 0 && !Texto(k)) r.Tx = OvTexto.Ler(nm + " " + orig, isz); }
                    else { r.Tx = new OvTexto(); OvTexto.Linha ul = new OvTexto.Linha(); ul.Sz = r.Tx.ValSz = isz; OvTexto.Run ur = new OvTexto.Run(); ur.T = r.Label; ur.Sz = isz; ul.R.Add(ur); r.Tx.L.Add(ul); }
                    r.Label = r.Tx.Puro;
                    if (r.Tx.Val < 0)   // so comandos: na linha de texto e tudo em branco; no sensor o valor fica na ultima linha
                    {
                        if (Texto(k)) { if (r.Tx.L.Count > 1) r.Tx.L.RemoveAt(r.Tx.L.Count - 1); r.Value = ""; rows.Add(r); continue; }
                        r.Tx.Val = r.Tx.L.Count - 1;
                    }
                    r.Tx.L[r.Tx.Val].Sz = Math.Max(r.Tx.L[r.Tx.Val].Vazia ? 0 : r.Tx.L[r.Tx.Val].Sz, Texto(k) ? 0 : r.Tx.ValSz);
                }
                if (k.StartsWith("@TXT")) { string tx = r.Label; if (Compact) { r.Label = ""; r.Value = tx; } else r.Value = ""; }
                Color cc; if (Colors.TryGetValue(k, out cc)) { r.HasCol = true; r.Col = cc; }
                if (NameColors.TryGetValue(k, out cc)) { r.HasNCol = true; r.NCol = cc; }
                if (Graphs.Contains(k) && !k.StartsWith("@TXT"))
                {
                    float? nv = null;
                    if (k == "@FPS") { if (game) nv = fps; } else if (k == "@FT") { if (ftOk) nv = (float)ftCur; } else if (k == "@FTA") { if (ftOk) nv = (float)ftAvg; }
                    else if (k == "@L1") { if (ftOk) nv = (float)ftL1; } else if (k == "@L01") { if (ftOk) nv = (float)ftL01; }
                    else { Sn gs = Find(k); if (gs != null && gs.Last.HasValue) nv = gs.Conv(gs.Last.Value); }
                    List<float> hl; if (!hist.TryGetValue(k, out hl)) { hl = new List<float>(); hist[k] = hl; }
                    if (nv.HasValue && !Editing) { hl.Add(nv.Value); if (hl.Count > 90) hl.RemoveAt(0); }
                    r.Hist = hl.Count > 1 ? hl.ToArray() : new float[2];
                    // frametime: um ponto por quadro vindo direto do ETW (ultimos ~3 s, ate 360 quadros), nao uma amostra por atualizacao
                    if (k == "@FT" && ftOk && !Editing) FtFill(r);
                }
                rows.Add(r);
            }
            return rows;
        }

        static void Tick()
        {
            if (!On && !Editing && !Preview) { if (win != null && win.Visible) win.Hide(); Rtss.ReleaseOsd(); if (FpsMon.Running) FpsMon.Stop(); return; }
            if (!FpsMon.Running && (DateTime.UtcNow - lastTry).TotalSeconds > 10) { lastTry = DateTime.UtcNow; FpsMon.Start(); }
            // numeros e sensores no intervalo do menu Sensores; a linha do frametime tem o timer proprio (FtLine), continuo
            if (tm != null) tm.Interval = Math.Max(100, Math.Min(500, SensorHub.IntervalMs));
            IntPtr fg = GetForegroundWindow(); uint pid = 0; GetWindowThreadProcessId(fg, out pid);
            if (pid != fpsPid || (DateTime.UtcNow - fpsAt).TotalMilliseconds >= 480)
            {
                fpsPid = pid; fpsAt = DateTime.UtcNow; fpsApi = null; fpsVal = 0;
                bool ownRender = pid == myPid && Control.FromHandle(fg) is RenderForm;   // janela de render do Benchmark tambem e medida
                RenderHost rh = ownRender ? ((RenderForm)Control.FromHandle(fg)).Gl : null;
                uint mpid = pid; ApiHost ahh = rh as ApiHost; if (ahh != null && ahh.ChildPid > 0) mpid = (uint)ahh.ChildPid;   // Vulkan/DX12: quem apresenta os quadros e o processo de render
                bool cand = (pid != myPid || ownRender) && pid != 0;
                ftPid = mpid;
                // RivaTuner aberto e medindo este jogo: FPS, frametime e lows vem dele (quadro a quadro, de dentro do jogo).
                // Fechado (ou nao mede este processo): o proprio app, pelos eventos do Windows (ETW)
                bool rl = cand && Rtss.Live(mpid);
                if (rl)
                {
                    int rf; ftOk = Rtss.GetFt(mpid, out rf, out ftCur, out ftAvg, out ftL1, out ftL01);
                    int ef; string ea; FpsMon.Get(mpid, out ef, out ea);
                    fpsVal = rf; fpsApi = Rtss.Api(mpid) ?? ea; fpsGame = ftOk && rf > 0;
                    rl = fpsGame;
                }
                ftRtss = rl;
                if (!rl)
                {
                    fpsGame = cand && FpsMon.Get(mpid, out fpsVal, out fpsApi);
                    ftOk = fpsGame && FpsMon.GetFt(mpid, out ftCur, out ftAvg, out ftL1, out ftL01);
                }
                if (ownRender && fpsGame && rh != null) fpsApi = rh.ApiName;   // o proprio render sabe qual API usa (o processo tambem carrega D3D11 por causa da interface)
            }
            int fps = fpsVal; string api = fpsApi; bool game = fpsGame;
            if (Hidden && !Editing && !Preview) { if (win != null && win.Visible) win.Hide(); Rtss.ReleaseOsd(); return; }
            bool show = Editing || Preview || Mode == 2 || (game && (Mode == 1 || Covers(fg)));
            if (!show) { if (win != null && win.Visible) win.Hide(); Rtss.ReleaseOsd(); return; }
            Screen sc = Editing || (Preview && !game) ? (editScreen ?? Screen.PrimaryScreen) : (game ? Screen.FromHandle(fg) : Screen.PrimaryScreen);
            List<Row> rows = Linhas(game, fps, api);
            // tela cheia exclusiva: a janela do overlay nao aparece por cima do jogo. Com o RivaTuner aberto, o mesmo overlay
            // (mesma ordem, sensores, nomes e cores) vai para o RTSS desenhar dentro do jogo; o atalho liga/desliga igual
            if (game && !Editing && Rtss.ExclusiveFs() && RtssOsd(rows))
            {
                if (win != null && win.Visible) win.Hide();
                return;
            }
            Rtss.ReleaseOsd();
            if (win == null || win.IsDisposed) win = new OverlayForm();
            win.SetState(rows, Scale, Opac, sc.Bounds, Editing);
            if (!win.Visible) win.Show();
            win.KeepOnTop();
        }
    }

    class OverlayForm : Form
    {
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        const int GWL_EXSTYLE = -20, WS_EX_TRANSPARENT = 0x20;
        [StructLayout(LayoutKind.Sequential)] struct PT { public int x, y; }
        [StructLayout(LayoutKind.Sequential)] struct SZ { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential)] struct BLEND { public byte Op, Flags, Alpha, Fmt; }
        [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr hdcDst, ref PT pDst, ref SZ size, IntPtr hdcSrc, ref PT pSrc, int key, ref BLEND bl, int flags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        int bgAlpha = 217;
        static Bitmap measBmp = new Bitmap(1, 1); static Graphics measG;
        static float TW(string t, Font f)
        {
            if (measG == null) { measG = Graphics.FromImage(measBmp); measG.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; }
            using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic)) { sf.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces; return measG.MeasureString(t ?? "", f, 4000, sf).Width + 2; }
        }
        static int shdOff = 1; static bool outOn = true;
        static void DT(Graphics g, string t, Font f, Rectangle r, Color c, StringAlignment al, bool outline = true, bool thick = false)
        {
            using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
            using (SolidBrush b = new SolidBrush(c))
            {
                sf.Alignment = al; sf.LineAlignment = StringAlignment.Center; sf.FormatFlags |= StringFormatFlags.NoWrap; sf.Trimming = StringTrimming.None;
                if (thick)
                {
                    // "contorno do valor": contorno escuro grosso e arredondado rente as letras
                    try
                    {
                        using (GraphicsPath tp = new GraphicsPath())
                        {
                            tp.AddString(t ?? "", f.FontFamily, (int)f.Style, f.SizeInPoints * g.DpiY / 72f, r, sf);
                            using (Pen pn = new Pen(Color.Black, Math.Max(2.5f, 3f * f.SizeInPoints / 9.5f))) { pn.LineJoin = LineJoin.Round; g.DrawPath(pn, tp); }
                            g.FillPath(b, tp);
                        }
                        return;
                    }
                    catch (Exception) { }
                }
                // contorno preto em volta de todos os textos do overlay (legivel sobre qualquer fundo)
                if (outOn && outline) using (SolidBrush sb = new SolidBrush(Color.Black))
                    for (int dx = -shdOff; dx <= shdOff; dx++) for (int dy = -shdOff; dy <= shdOff; dy++)
                        if ((dx != 0 || dy != 0) && (Math.Abs(dx) == shdOff || Math.Abs(dy) == shdOff)) g.DrawString(t ?? "", f, sb, new Rectangle(r.X + dx, r.Y + dy, r.Width, r.Height), sf);
                g.DrawString(t ?? "", f, b, r, sf);
            }
        }
        // o fundo e translucido (por pixel); os textos ficam sempre 100% opacos
        // o overlay inteiro fica guardado (cache) sem a linha do frametime; a linha, que anda a cada quadro da tela,
        // e desenhada por cima dessa copia: nao precisa redesenhar todo o texto 60/144 vezes por segundo
        Bitmap cache; bool skipFt; Rectangle ftGR; Overlay.Row ftRow; Color ftCol; float ftSc;
        void Render() { Render1(false); }
        // superficie fixa do overlay: um DIB de 32 bits (alfa pre-multiplicado, o formato que a janela em camadas usa) criado
        // uma vez por tamanho. Desenha direto nele e entrega para a janela, sem criar bitmap nem copiar (GetHbitmap) a cada quadro
        [StructLayout(LayoutKind.Sequential)] struct BIH { public int Size, W, H; public short Planes, Bits; public int Comp, SizeImg, XPel, YPel, ClrUsed, ClrImp; }
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BIH bi, uint usage, out IntPtr bits, IntPtr sec, uint off);
        [DllImport("gdi32.dll")] static extern bool GdiFlush();
        IntPtr dibDc, dib, dibOld; Bitmap dibBmp; int dibW, dibH;
        void FreeDib()
        {
            if (dibBmp != null) { dibBmp.Dispose(); dibBmp = null; }
            if (dibDc != IntPtr.Zero && dibOld != IntPtr.Zero) SelectObject(dibDc, dibOld);
            if (dib != IntPtr.Zero) DeleteObject(dib);
            if (dibDc != IntPtr.Zero) DeleteDC(dibDc);
            dibDc = dib = dibOld = IntPtr.Zero; dibW = dibH = 0;
        }
        bool EnsureDib()
        {
            if (dibBmp != null && dibW == Width && dibH == Height) return true;
            FreeDib();
            BIH bi = new BIH(); bi.Size = 40; bi.W = Width; bi.H = -Height; bi.Planes = 1; bi.Bits = 32;   // de cima para baixo
            IntPtr scr = GetDC(IntPtr.Zero);
            try { dibDc = CreateCompatibleDC(scr); } finally { ReleaseDC(IntPtr.Zero, scr); }
            IntPtr bits; dib = CreateDIBSection(dibDc, ref bi, 0, out bits, IntPtr.Zero, 0);
            if (dib == IntPtr.Zero || bits == IntPtr.Zero) { FreeDib(); return false; }
            dibOld = SelectObject(dibDc, dib);
            dibBmp = new Bitmap(Width, Height, Width * 4, System.Drawing.Imaging.PixelFormat.Format32bppPArgb, bits);
            dibW = Width; dibH = Height;
            return true;
        }
        protected override void OnHandleDestroyed(EventArgs e) { FreeDib(); if (cache != null) { cache.Dispose(); cache = null; } base.OnHandleDestroyed(e); }

        void Render1(bool fast)
        {
            if (!IsHandleCreated || !Visible || Width < 2 || Height < 2) return;
            IntPtr scr0 = IntPtr.Zero;
            try
            {
                if (!fast || cache == null || cache.Width != Width || cache.Height != Height)
                {
                    // o overlay pronto (sem a linha do frametime) e guardado; mesmo tamanho = reaproveita o bitmap
                    if (cache == null || cache.Width != Width || cache.Height != Height) { if (cache != null) cache.Dispose(); cache = new Bitmap(Width, Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb); }
                    ftRow = null; skipFt = true;
                    try { using (Graphics g = Graphics.FromImage(cache)) Draw(g); } finally { skipFt = false; }
                }
                if (!EnsureDib()) return;
                using (Graphics g = Graphics.FromImage(dibBmp))
                {
                    g.CompositingMode = CompositingMode.SourceCopy; g.DrawImageUnscaled(cache, 0, 0); g.CompositingMode = CompositingMode.SourceOver;
                    Overlay.Row fr = ftRow;
                    if (fr != null && fr.Hist != null) DrawLine(g, ftGR, fr.Hist, fr.GMax, fr.GSlots, ftCol, ftSc);
                }
                GdiFlush();
                scr0 = GetDC(IntPtr.Zero);
                PT dst = new PT(); dst.x = Left; dst.y = Top; PT src = new PT(); SZ sz = new SZ(); sz.cx = Width; sz.cy = Height;
                BLEND bl = new BLEND(); bl.Op = 0; bl.Flags = 0; bl.Alpha = 255; bl.Fmt = 1;   // AC_SRC_OVER, AC_SRC_ALPHA
                UpdateLayeredWindow(Handle, scr0, ref dst, ref sz, dibDc, ref src, 0, ref bl, 2);
            }
            catch (Exception) { }
            finally { if (scr0 != IntPtr.Zero) ReleaseDC(IntPtr.Zero, scr0); }
        }
        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); if (Visible) { ApplyClickThru(); Render(); } }

        List<Overlay.Row> rows = new List<Overlay.Row>(); List<Rectangle> rowR = new List<Rectangle>();
        Rectangle hdrR, btnR, scr; bool edit, clickThru = true;
        Font fl, fv; string fkey = "";
        int scale = 100, margin = 8;
        // arrastar
        bool winDrag; Point dragCur, dragLoc; int rowDrag = -1, dropIdx = -1; Point downPt;

        public OverlayForm()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = cBg; Size = new Size(120, 40);
        }
        // o overlay e sempre escuro, independente do tema do app
        static readonly Color cBg = Color.FromArgb(18, 18, 22), cBorder = Color.FromArgb(70, 74, 84), cLabel = Color.FromArgb(165, 171, 184), cValue = Color.FromArgb(240, 242, 246),
            cHot = Color.FromArgb(255, 90, 80), cAccent = Color.FromArgb(40, 95, 185), cGood = Color.FromArgb(35, 160, 70), cGrip = Color.FromArgb(120, 126, 138), cDrop = Color.FromArgb(255, 200, 60);
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { CreateParams cp = base.CreateParams; cp.ExStyle |= 0x80 | 0x08000000 | 0x80000; return cp; }   // TOOLWINDOW | NOACTIVATE | LAYERED
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); ApplyClickThru(); }
        void ApplyClickThru()
        {
            if (!IsHandleCreated) return;
            int ex = GetWindowLong(Handle, GWL_EXSTYLE);
            int want = clickThru ? (ex | WS_EX_TRANSPARENT | 0x80000) : (ex & ~WS_EX_TRANSPARENT);
            if (want == ex) return;
            SetWindowLong(Handle, GWL_EXSTYLE, want);
            SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 0x37);   // NOMOVE | NOSIZE | NOZORDER | NOACTIVATE | FRAMECHANGED: o Windows relê o estilo
        }
        public void KeepOnTop() { if (IsHandleCreated) { SetWindowPos(Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x13); ApplyClickThru(); } }
        // fora do modo de edicao a janela nunca deve capturar o mouse (vale tambem para janelas do proprio programa)
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x84 && !edit) { m.Result = (IntPtr)(-1); return; }   // WM_NCHITTEST -> HTTRANSPARENT
            if (m.Msg == 0x21 && !edit) { m.Result = (IntPtr)3; return; }       // WM_MOUSEACTIVATE -> MA_NOACTIVATE: um clique nunca rouba o foco do jogo
            base.WndProc(ref m);
            // se algo (o Windows, o jogo) mexer no estilo da janela, o clique-atraves e reafirmado na hora
            if ((m.Msg == 0x7D || m.Msg == 0x47 || m.Msg == 0x18) && !edit && IsHandleCreated) ApplyClickThru();   // WM_STYLECHANGED, WM_WINDOWPOSCHANGED, WM_SHOWWINDOW
        }

        string pedida;
        void Fonts()
        {
            string fam = Overlay.FontName; bool okf = false;
            // v1.75: nada mudou: nao percorre todas as letras instaladas a cada atualizacao (2 a 10 vezes por segundo, no meio do jogo)
            string pd = fam + "|" + scale + "|" + (Overlay.BoldVal ? 1 : 0); if (pd == pedida && fl != null) return;
            pedida = pd;
            try { foreach (FontFamily ff in FontFamily.Families) if (ff.Name == fam) { okf = true; break; } } catch (Exception) { }
            if (!okf) fam = "Segoe UI";
            string k = fam + "|" + scale + "|" + (Overlay.BoldVal ? 1 : 0);
            if (k == fkey && fl != null) return;
            fkey = k; if (fl != null) { fl.Dispose(); fv.Dispose(); }
            foreach (Font[] fx in porTam.Values) { fx[0].Dispose(); fx[1].Dispose(); } porTam.Clear();
            float sz = 9.5f * scale / 100f;
            try { fl = new Font(fam, sz, FontStyle.Regular); fv = new Font(fam, sz, Overlay.BoldVal ? FontStyle.Bold : FontStyle.Regular); }
            catch (Exception) { fl = new Font("Segoe UI", sz, FontStyle.Regular); fv = new Font("Segoe UI", sz, FontStyle.Bold); }
        }

        // v1.75: letras de outros tamanhos (guardadas; trocadas junto com a fonte ou o tamanho geral). [0] = nome, [1] = valor
        Dictionary<int, Font[]> porTam = new Dictionary<int, Font[]>();
        Font Fn(int pct, bool val)
        {
            if (pct == 100) return val ? fv : fl;
            Font[] f; if (!porTam.TryGetValue(pct, out f)) { float z = Math.Max(4f, fl.Size * pct / 100f); f = new Font[] { new Font(fl.FontFamily, z, fl.Style), new Font(fv.FontFamily, z, fv.Style) }; porTam[pct] = f; }
            return f[val ? 1 : 0];
        }
        int AltL(OvTexto.Linha l, float s)
        {
            int h = l.Sz == 100 ? fl.Height + (int)(5 * s) : Fn(l.Sz, false).Height + Math.Max(1, (int)(5 * s * Math.Min(l.Sz, 100) / 100f));
            return edit && l.Vazia ? Math.Max(h, (int)(12 * s)) : h;   // no "Edit on screen" da para pegar a linha em branco
        }
        // no modo Compact o nome do sensor nao aparece: sobram as linhas em branco e a do valor
        int AltK(Overlay.Row x, int k, float s) { OvTexto.Linha l = x.Tx.L[k]; return Overlay.Compact && k != x.Tx.Val && !l.Vazia && !Overlay.Texto(x.Key) ? 0 : AltL(l, s); }
        int AltTx(Overlay.Row x, float s) { int h = 0; for (int k = 0; k < x.Tx.L.Count; k++) h += AltK(x, k, s); return h; }
        void Branco(Overlay.Row x, float s, out int cima, out int baixo)
        {
            cima = baixo = 0; if (x.Tx == null) return; int n = x.Tx.L.Count, a = 0, b = n - 1;
            while (a < n && x.Tx.L[a].Vazia && a != x.Tx.Val) cima += AltK(x, a++, s);
            while (b > a && x.Tx.L[b].Vazia && b != x.Tx.Val) baixo += AltK(x, b--, s);
            if (x.Hist != null) baixo = 0;   // o grafico vem depois
        }
        float LargL(OvTexto.Linha l) { float w = 0; foreach (OvTexto.Run r in l.R) w += TW(r.T, Fn(r.Sz, false)); return w; }
        // altura do topo da letra ate a linha de base (tamanhos diferentes na mesma linha ficam apoiados na mesma base)
        static float Sobe(Font f) { FontFamily m = f.FontFamily; return f.GetHeight(96f) * m.GetCellAscent(f.Style) / Math.Max(1, m.GetLineSpacing(f.Style)) * (measDpi / 96f); }
        static float measDpi { get { if (measG == null) TW("", SystemFonts.DefaultFont); return measG.DpiY; } }
        static Rectangle NaBase(Rectangle lin, Font maior, Font f)
        {
            float hm = maior.GetHeight(measDpi), h = f.GetHeight(measDpi), b = lin.Top + (lin.Height - hm) / 2f + Sobe(maior);
            return new Rectangle(lin.Left, (int)Math.Round(b - Sobe(f) + h / 2f) - (int)h, lin.Width, 2 * (int)h);   // com folga: no retangulo justo o Windows pode pular a linha inteira
        }
        void Trechos(Graphics g, OvTexto.Linha l, Rectangle r, Color c, bool val, bool thick)
        {
            float x = r.Left; Font mf = Fn(l.Sz, false);
            foreach (OvTexto.Run u in l.R)
            {
                Font f = Fn(u.Sz, val); Rectangle b = NaBase(new Rectangle((int)Math.Round(x), r.Top, Math.Max(10, r.Right - (int)x), r.Height), mf, f);
                DT(g, u.T, f, b, u.C.IsEmpty ? c : u.C, StringAlignment.Near, true, thick); x += TW(u.T, f);
            }
        }

        // v1.75: o overlay desenhado num bitmap (previa), sem criar a janela
        public Bitmap Foto(List<Overlay.Row> r, int sc, int op)
        {
            SetState(r, sc, op, new Rectangle(0, 0, 4000, 4000), false);
            Bitmap b = new Bitmap(Math.Max(2, Width), Math.Max(2, Height), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(b)) Draw(g);
            return b;
        }
        protected override void Dispose(bool d) { if (d) { if (fl != null) { fl.Dispose(); fv.Dispose(); fl = fv = null; } foreach (Font[] f in porTam.Values) { f[0].Dispose(); f[1].Dispose(); } porTam.Clear(); } base.Dispose(d); }

        public Overlay.Row RowOf(string key) { List<Overlay.Row> l = rows; if (l != null) foreach (Overlay.Row x in l) if (x.Key == key) return x; return null; }
        public void Repaint() { Render1(true); }
        public void SetState(List<Overlay.Row> r, int sc, int op, Rectangle screen, bool ed)
        {
            rows = r; scale = sc; scr = screen; edit = ed;
            Fonts();
            LD d = CurLay(ed);
            float s = sc / 100f; int pad = (int)(9 * s), gap = Overlay.Compact ? 0 : (int)(16 * s), rh = fl.Height + (int)(5 * s);
            int lw = 0, vw = 0;
            foreach (Overlay.Row x in r)
            {
                if (x.Tx != null)
                {
                    bool tt = Overlay.Texto(x.Key);
                    if (!Overlay.Compact || tt) foreach (OvTexto.Linha l in x.Tx.L) { int q = (int)Math.Ceiling(LargL(l)); if (Overlay.Compact) vw = Math.Max(vw, q); else lw = Math.Max(lw, q); }
                    if (!tt) vw = Math.Max(vw, (int)Math.Ceiling(TW(x.Value, Fn(x.Tx.ValSz, true))));
                    continue;
                }
                if (!Overlay.Compact) lw = Math.Max(lw, (int)Math.Ceiling(TW(x.Label, fl)));
                vw = Math.Max(vw, (int)Math.Ceiling(TW(x.Value, fv)));
            }
            if (!Overlay.Compact && !d.Dot.IsEmpty) lw += (int)(9 * s);
            if (!d.Pill.IsEmpty && !Overlay.ValBox) vw += (int)(10 * s);
            int grip = ed ? (int)(14 * s) : 0;
            int w = Math.Max((int)(110 * s), pad * 2 + grip + lw + gap + vw);
            if (ed) w = Math.Max(w, (int)(250 * s));
            else if (d.Hdr != null) w = Math.Max(w, (int)Math.Ceiling(TW(HdrOf(d), fv)) + pad * 2 + 4 + (d.Ctl != 0 ? 2 * (fv.Height + (int)(4 * s)) : 0));
            int y = pad - (int)(2 * s);
            hdrR = Rectangle.Empty; btnR = Rectangle.Empty;
            hdrH = 0;
            if (ed) { hdrR = new Rectangle(0, 0, w, (int)(22 * s)); y = hdrR.Height + (int)(4 * s); }
            else if (d.Hdr != null) { hdrH = fv.Height + (int)(4 * s); y += hdrH + (int)(3 * s); }
            rowR.Clear();
            for (int i = 0; i < r.Count; i++) { int rhh = (r[i].Tx != null ? AltTx(r[i], s) : rh) + (r[i].Hist != null ? (int)(34 * s) : 0); rowR.Add(new Rectangle(pad, y, w - pad * 2, rhh)); y += rhh; }
            if (r.Count == 0) y += rh;
            if (ed)
            {
                y += (int)(4 * s);
                btnR = new Rectangle(pad, y, w - pad * 2, (int)(24 * s)); y += btnR.Height + (int)(4 * s);
            }
            else y += pad - (int)(2 * s);
            bgAlpha = Math.Max(50, Math.Min(100, op)) * 255 / 100;
            clickThru = !ed; ApplyClickThru();   // reafirmado a cada atualizacao: o estado nunca fica desencontrado
            if (!winDrag)
            {
                int rx = Math.Max(0, scr.Width - w - 2 * margin), ry = Math.Max(0, scr.Height - y - 2 * margin);
                int nx = scr.Left + margin + (int)Math.Round(Overlay.Fx * rx), ny = scr.Top + margin + (int)Math.Round(Overlay.Fy * ry);
                if (Left != nx || Top != ny || Width != w || Height != y) SetBounds(nx, ny, w, y);
            }
            // nada mudou desde o ultimo desenho (mesmos textos, cores, graficos, posicao e tamanho): nao redesenha.
            // Redesenha pelo menos a cada 2 s (garante que mudanca de tema/estilo aparece)
            if (!ed)
            {
                StringBuilder sg = new StringBuilder(256);
                sg.Append(Overlay.Ver).Append(';').Append(Left).Append(',').Append(Top).Append(',').Append(Width).Append(',').Append(Height).Append(',').Append(sc).Append(',').Append(op).Append('|');
                foreach (Overlay.Row x in r)
                {
                    sg.Append(x.Key).Append('\x1F').Append(x.Label).Append('\x1F').Append(x.Value).Append('\x1F').Append(x.Hot ? 1 : 0).Append(x.HasCol ? x.Col.ToArgb() : 0).Append(',').Append(x.HasNCol ? x.NCol.ToArgb() : 0).Append(x.Tag);
                    if (x.Tx != null) foreach (OvTexto.Linha l in x.Tx.L) { sg.Append('\x1D').Append(l.Sz); foreach (OvTexto.Run u in l.R) sg.Append('\x1F').Append(u.Sz).Append(',').Append(u.C.ToArgb()).Append(u.T); }
                    if (x.Hist != null && x.GSlots <= 1) { sg.Append('#').Append(x.Hist.Length); foreach (float v in x.Hist) sg.Append(',').Append(v.ToString("R", CultureInfo.InvariantCulture)); }
                    sg.Append('\x1E');
                }
                string sig = sg.ToString();
                if (sig == lastSig && (DateTime.UtcNow - lastFull).TotalSeconds < 2 && cache != null) { if (ftRowKeep(r)) Render1(true); return; }
                lastSig = sig; lastFull = DateTime.UtcNow;
            }
            else lastSig = null;
            Render();
        }
        string lastSig; DateTime lastFull = DateTime.MinValue;
        // a linha do frametime continua sendo da linha nova (a Row foi recriada nesta atualizacao)
        bool ftRowKeep(List<Overlay.Row> r)
        {
            if (ftRow == null) return false;
            foreach (Overlay.Row x in r) if (x.Key == ftRow.Key && x.GSlots > 1) { ftRow = x; return true; }
            return false;
        }

        // grafico de linha com o historico recente do sensor (escala automatica entre minimo e maximo)
        // linha do frametime: um ponto por quadro com espacamento fixo, o mais novo encostado na direita (rola como no RivaTuner);
        // escala de 0 ate 'top' (estavel, calculada fora) e linha-guia no meio
        static void DrawLine(Graphics g, Rectangle r, float[] h, float top, int slots, Color c, float s)
        {
            if (r.Width < 8 || r.Height < 6 || h.Length < 2) return;
            if (top <= 0) top = 1;
            using (SolidBrush bb = new SolidBrush(Color.FromArgb(90, 0, 0, 0))) g.FillRectangle(bb, r);
            using (Pen bp = new Pen(Color.FromArgb(70, 120, 126, 138))) g.DrawRectangle(bp, r.X, r.Y, r.Width - 1, r.Height - 1);
            using (Pen mp = new Pen(Color.FromArgb(45, 160, 166, 178))) { mp.DashStyle = System.Drawing.Drawing2D.DashStyle.Dot; float my = r.Top + 2 + (r.Height - 4) / 2f; g.DrawLine(mp, r.Left + 1, my, r.Right - 2, my); }
            int n = Math.Min(h.Length, slots), st = h.Length - n;
            float step = (r.Width - 3) / (float)(slots - 1), x0 = r.Right - 2;
            PointF[] pts = new PointF[n];
            for (int i = 0; i < n; i++)
            {
                float v = Math.Min(h[st + i], top);
                pts[i] = new PointF(x0 - (n - 1 - i) * step, r.Bottom - 2 - (r.Height - 4) * v / top);
            }
            System.Drawing.Drawing2D.SmoothingMode sm = g.SmoothingMode; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (Pen lp = new Pen(c, Math.Max(1f, 1.3f * s))) g.DrawLines(lp, pts);
            g.SmoothingMode = sm;
        }

        static void DrawGraph(Graphics g, Rectangle r, float[] h, Color c, float s)
        {
            if (r.Width < 8 || r.Height < 6 || h.Length < 2) return;
            float mn = float.MaxValue, mx = float.MinValue; foreach (float v in h) { if (v < mn) mn = v; if (v > mx) mx = v; }
            if (mx - mn < 1e-3f) { mn -= 1; mx += 1; }
            float pd = (mx - mn) * 0.1f; mn -= pd; mx += pd;
            using (SolidBrush bb = new SolidBrush(Color.FromArgb(90, 0, 0, 0))) g.FillRectangle(bb, r);
            using (Pen bp = new Pen(Color.FromArgb(70, 120, 126, 138))) g.DrawRectangle(bp, r.X, r.Y, r.Width - 1, r.Height - 1);
            PointF[] pts = new PointF[h.Length];
            for (int i = 0; i < h.Length; i++) pts[i] = new PointF(r.Left + 1 + (r.Width - 3) * (float)i / (h.Length - 1), r.Bottom - 2 - (r.Height - 4) * (h[i] - mn) / (mx - mn));
            PointF[] poly = new PointF[h.Length + 2]; Array.Copy(pts, poly, h.Length); poly[h.Length] = new PointF(pts[h.Length - 1].X, r.Bottom - 2); poly[h.Length + 1] = new PointF(pts[0].X, r.Bottom - 2);
            using (SolidBrush fb = new SolidBrush(Color.FromArgb(55, c))) g.FillPolygon(fb, poly);
            using (Pen lp = new Pen(c, Math.Max(1f, 1.5f * s))) g.DrawLines(lp, pts);
        }

        // botoes decorativos (minimizar e fechar) bem pequenos no canto da barra: estilo Windows XP (1) ou Windows 95 (2)
        static void CapBtns(Graphics g, Rectangle hr, int style, float s)
        {
            int bs = Math.Max(9, (int)(hr.Height * 0.66)), gp = Math.Max(1, (int)(2 * s)), mg = Math.Max(2, (int)(3 * s));
            Rectangle cr = new Rectangle(hr.Right - bs - mg, hr.Top + (hr.Height - bs) / 2, bs, bs), mr = new Rectangle(cr.Left - bs - gp - (style == 2 ? 0 : 0), cr.Top, bs, bs);
            for (int k = 0; k < 2; k++)
            {
                Rectangle b = k == 0 ? mr : cr; bool close = k == 1;
                if (style == 1 || style == 3)
                {
                    bool w7 = style == 3;
                    Color c1 = close ? (w7 ? K(240, 150, 130) : K(227, 120, 92)) : (w7 ? K(226, 238, 252) : K(88, 150, 255)), c2 = close ? (w7 ? K(198, 48, 28) : K(196, 58, 30)) : (w7 ? K(128, 168, 224) : K(30, 90, 226));
                    using (GraphicsPath bp = Round(b, Math.Max(2, bs / 4)))
                    {
                        using (LinearGradientBrush lb = new LinearGradientBrush(b, c1, c2, 45f)) g.FillPath(lb, bp);
                        using (Pen wp = new Pen(w7 ? K(48, 70, 110) : Color.White, Math.Max(1f, 1.2f * s))) g.DrawPath(wp, bp);
                    }
                    using (Pen xp = new Pen(Color.White, Math.Max(1.2f, 1.6f * s)))
                    {
                        float m = bs * 0.28f;
                        if (close) { g.DrawLine(xp, b.Left + m, b.Top + m, b.Right - m - 1, b.Bottom - m - 1); g.DrawLine(xp, b.Right - m - 1, b.Top + m, b.Left + m, b.Bottom - m - 1); }
                        else g.DrawLine(xp, b.Left + m, b.Bottom - m - 1, b.Left + m + bs * 0.34f, b.Bottom - m - 1);
                    }
                }
                else
                {
                    using (SolidBrush fb = new SolidBrush(K(192, 192, 192))) g.FillRectangle(fb, b);
                    g.DrawLine(Pens.White, b.Left, b.Top, b.Right - 1, b.Top); g.DrawLine(Pens.White, b.Left, b.Top, b.Left, b.Bottom - 1);
                    using (Pen dk = new Pen(K(128, 128, 128))) { g.DrawLine(dk, b.Left + 1, b.Bottom - 2, b.Right - 2, b.Bottom - 2); g.DrawLine(dk, b.Right - 2, b.Top + 1, b.Right - 2, b.Bottom - 2); }
                    g.DrawLine(Pens.Black, b.Left, b.Bottom - 1, b.Right - 1, b.Bottom - 1); g.DrawLine(Pens.Black, b.Right - 1, b.Top, b.Right - 1, b.Bottom - 1);
                    using (Pen xp = new Pen(Color.Black, Math.Max(1f, 1.2f * s)))
                    {
                        float m = bs * 0.3f;
                        if (close) { g.DrawLine(xp, b.Left + m, b.Top + m, b.Right - m - 2, b.Bottom - m - 2); g.DrawLine(xp, b.Right - m - 2, b.Top + m, b.Left + m, b.Bottom - m - 2); }
                        else g.DrawLine(xp, b.Left + m, b.Bottom - m - 2, b.Left + m + bs * 0.34f, b.Bottom - m - 2);
                    }
                }
            }
        }

        static GraphicsPath Round(Rectangle r, int d)
        {
            GraphicsPath p = new GraphicsPath();
            if (d < 1) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }

        // ---- layouts do overlay (independentes do tema do programa; os 7 "Tema:" usam a paleta de cada tema) ----
        public class LD
        {
            public string Name, Hdr; public int Rad = -1, BarPos, CornerStyle, Ctl;   // Ctl: botoes decorativos na barra (1 = XP, 2 = Win95)
            public bool HdrGlow, HdrXp; /* HdrXp: mesmo degrade de 5 cores da barra de titulo do tema Luna */ public float BW = 1f;
            public Color Top, Bot, Bd, Bar, Bar2, Lab, Val, Glow, HdrA, HdrB, HdrTx, Line, Zebra, Inner, Corner, Pill, PillBd, Dot;
            public bool Bevel, Soft, Gloss, Scan, Steam;
            // v1.65: mais fundos: angulo do degrade (90 = de cima para baixo), cor do meio (degrade de 3 cores),
            // desenho por cima do fundo (Pat: 1 grade, 2 pontos, 3 listras diagonais, 4 fibra de carbono, 5 brilho no canto, 6 estrelas, 7 ondas)
            // e Rgb (borda e barra com as cores do arco-iris)
            public float Ang = 90f; public Color Mid, PatC; public int Pat; public bool Rgb;
        }
        public static string HdrOf(LD d) { string t; return d.Hdr != null && Overlay.Hdrs.TryGetValue(d.Name, out t) && t.Length > 0 ? t : d.Hdr; }
        static LD CurLay(bool ed) { return Layouts[ed ? 0 : Math.Max(0, Math.Min(Layouts.Length - 1, Overlay.Layout))]; }
        static Color Sc(Color c, int bg) { return Color.FromArgb(Math.Max(0, Math.Min(255, c.A * bg / 255)), c); }
        int hdrH;
        static Color K(int r, int g, int b) { return Color.FromArgb(r, g, b); }
        static Color KA(int a, int r, int g, int b) { return Color.FromArgb(a, r, g, b); }
        static LD N(List<LD> l, string n) { LD d = new LD(); d.Name = n; l.Add(d); return d; }
        // engrenagem simples (tema Steampunk)
        static void Gear(Graphics g, float cx, float cy, float r, Color c)
        {
            int n = 8; PointF[] pts = new PointF[n * 4]; double ri = r * 0.74, w = Math.PI / n * 0.5;
            for (int i = 0; i < n; i++)
            {
                double a0 = i * 2 * Math.PI / n;
                double[] an = { a0 - w, a0 - w * 0.55, a0 + w * 0.55, a0 + w }; double[] rr = { ri, r, r, ri };
                for (int k = 0; k < 4; k++) pts[i * 4 + k] = new PointF(cx + (float)(Math.Cos(an[k]) * rr[k]), cy + (float)(Math.Sin(an[k]) * rr[k]));
            }
            using (SolidBrush b = new SolidBrush(c)) g.FillPolygon(b, pts);
            using (Pen p = new Pen(Color.FromArgb(120, 40, 20, 4), 1f)) g.DrawPolygon(p, pts);
            float h = r * 0.34f;
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(40, 20, 8))) g.FillEllipse(hb, cx - h, cy - h, h * 2, h * 2);
        }
        // v1.65: degrade arco-iris (temas RGB)
        static LinearGradientBrush Rainbow(Rectangle r, float ang)
        {
            if (r.Width < 1) r.Width = 1; if (r.Height < 1) r.Height = 1;
            LinearGradientBrush b = new LinearGradientBrush(r, Color.Red, Color.Blue, ang);
            ColorBlend cb = new ColorBlend(7); cb.Positions = new float[] { 0f, 1 / 6f, 2 / 6f, 3 / 6f, 4 / 6f, 5 / 6f, 1f };
            cb.Colors = new Color[] { K(255, 40, 40), K(255, 160, 0), K(240, 240, 0), K(40, 220, 80), K(0, 200, 255), K(80, 80, 255), K(220, 60, 255) };
            b.InterpolationColors = cb; return b;
        }
        // v1.65: desenho por cima do fundo (ja recortado no formato da caixa)
        void Pattern(Graphics g, LD d, float s)
        {
            Color c = Sc(d.PatC, bgAlpha); if (c.A == 0) return;
            int W = Width, H = Height; float st = Math.Max(6f, 12f * s);
            using (Pen p = new Pen(c, 1f)) using (SolidBrush b = new SolidBrush(c))
                switch (d.Pat)
                {
                    case 1:   // grade
                        for (float x = st; x < W; x += st) g.DrawLine(p, x, 0, x, H);
                        for (float y = st; y < H; y += st) g.DrawLine(p, 0, y, W, y);
                        break;
                    case 2:   // pontos
                        { float rr = Math.Max(0.8f, 1.1f * s); for (float y = st / 2; y < H; y += st) for (float x = st / 2; x < W; x += st) g.FillEllipse(b, x - rr, y - rr, rr * 2, rr * 2); }
                        break;
                    case 3:   // listras diagonais
                        p.Width = Math.Max(2f, 3f * s);
                        for (float x = -H; x < W; x += st * 1.4f) g.DrawLine(p, x, H, x + H, 0);
                        break;
                    case 4:   // fibra de carbono (trama)
                        {
                            float q = Math.Max(3f, 4f * s);
                            for (float y = 0; y < H; y += q) for (float x = 0; x < W; x += q)
                                    if ((((int)(x / q) + (int)(y / q)) & 1) == 0) g.FillRectangle(b, x, y, q, q / 2f); else g.FillRectangle(b, x, y + q / 2f, q, q / 2f);
                        }
                        break;
                    case 5:   // brilho no canto de cima
                        using (GraphicsPath ep = new GraphicsPath())
                        {
                            ep.AddEllipse(-W * 0.6f, -H * 0.9f, W * 1.6f, H * 1.6f);
                            using (PathGradientBrush pg = new PathGradientBrush(ep)) { pg.CenterPoint = new PointF(W * 0.2f, 0); pg.CenterColor = c; pg.SurroundColors = new Color[] { Color.FromArgb(0, c) }; g.FillPath(pg, ep); }
                        }
                        break;
                    case 6:   // estrelas (sempre nas mesmas posicoes, para nao piscar)
                        {
                            Random rnd = new Random(1234); int n = Math.Min(400, W * H / 700);
                            using (SolidBrush fb = new SolidBrush(Color.FromArgb(c.A / 2, c)))
                                for (int i = 0; i < n; i++)
                                {
                                    float x = (float)rnd.NextDouble() * W, y = (float)rnd.NextDouble() * H, rr = (float)(rnd.NextDouble() * 0.9 + 0.4) * Math.Max(1f, s);
                                    g.FillEllipse(rnd.Next(6) == 0 ? b : fb, x - rr, y - rr, rr * 2, rr * 2);
                                }
                        }
                        break;
                    case 7:   // ondas
                        p.Width = Math.Max(1f, 1.4f * s);
                        for (float y0 = st; y0 < H + st; y0 += st * 1.4f)
                        {
                            int np = Math.Max(2, W / 4 + 2); PointF[] pts = new PointF[np];
                            for (int i = 0; i < np; i++) { float x = i * 4; pts[i] = new PointF(x, y0 + (float)Math.Sin(x / (st * 1.1)) * st * 0.3f); }
                            g.DrawLines(p, pts);
                        }
                        break;
                }
        }
        static void BevelBox(Graphics g, Rectangle r)
        {
            SmoothingMode sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.None;
            using (Pen w = new Pen(Color.White)) using (Pen k = new Pen(Color.Black)) using (Pen gr = new Pen(Color.FromArgb(128, 128, 128)))
            {
                g.DrawLine(w, 0, 0, r.Right, 0); g.DrawLine(w, 0, 0, 0, r.Bottom);
                g.DrawLine(k, 0, r.Bottom, r.Right, r.Bottom); g.DrawLine(k, r.Right, 0, r.Right, r.Bottom);
                g.DrawLine(w, 1, 1, r.Right - 1, 1); g.DrawLine(w, 1, 1, 1, r.Bottom - 1);
                g.DrawLine(gr, 1, r.Bottom - 1, r.Right - 1, r.Bottom - 1); g.DrawLine(gr, r.Right - 1, 1, r.Right - 1, r.Bottom - 1);
            }
            g.SmoothingMode = sm;
        }
        public static readonly LD[] Layouts = BuildLayouts();
        static LD[] BuildLayouts()
        {
            List<LD> l = new List<LD>(); LD d; Pal p;
            d = N(l, "Default (background + border)"); d.Top = d.Bot = cBg; d.Bd = cBorder; d.Soft = true; d.Line = KA(30, 255, 255, 255); d.Gloss = true;
            d = N(l, "No background or border"); d.Dot = K(0, 229, 255);
            d = N(l, "Border only (no background)"); d.Bd = K(235, 238, 245); d.BW = 2f; d.Inner = KA(110, 255, 255, 255); d.Corner = K(255, 255, 255); d.CornerStyle = 1;
            d = N(l, "Side bar"); d.Top = d.Bot = cBg; d.Rad = 0; d.Bar = K(0, 190, 255); d.Bar2 = K(0, 90, 220); d.BarPos = 1; d.Zebra = KA(18, 255, 255, 255); d.Line = KA(36, 255, 255, 255); d.Dot = K(0, 190, 255);
            d = N(l, "Neon"); d.Top = K(10, 6, 24); d.Bot = K(24, 6, 46); d.Bd = K(0, 229, 255); d.Glow = K(0, 229, 255); d.Hdr = "NEON"; d.HdrA = K(0, 120, 150); d.HdrB = K(10, 6, 24); d.HdrTx = K(0, 245, 255); d.Inner = KA(90, 255, 0, 200); d.Dot = K(255, 0, 200); d.Rad = 8; d.Val = K(230, 250, 255); d.Lab = K(130, 170, 200);
            d = N(l, "Terminal (green)"); d.Top = d.Bot = K(0, 6, 0); d.Rad = 0; d.Bd = K(0, 200, 70); d.Hdr = "C:\\> monitor_"; d.HdrA = K(0, 90, 30); d.HdrB = K(0, 50, 16); d.HdrTx = K(110, 255, 140); d.Scan = true; d.Line = KA(70, 0, 200, 70); d.Corner = K(0, 255, 90); d.CornerStyle = 1; d.Lab = K(50, 170, 80); d.Val = K(110, 255, 140);
            // temas do programa (cores vindas da paleta de cada tema, nao do tema ativo)
            p = Pal.Make(0); d = N(l, "Theme: Luna (XP)"); d.Top = d.Bot = p.Face; d.Bd = K(0, 60, 220); d.BW = 2f; d.Hdr = "BunoTunner"; d.HdrA = K(9, 151, 255); d.HdrB = K(0, 60, 210); d.HdrXp = true; d.HdrTx = Color.White; d.Ctl = 1; d.Line = p.GroupLine; d.Lab = K(70, 70, 70); d.Val = p.Text; d.Dot = p.OptMark; d.Rad = 6;
            p = Pal.Make(1); d = N(l, "Theme: Frutiger Aero (Win 7)"); d.Top = KA(215, 226, 240, 253); d.Bot = KA(190, 150, 190, 236); d.Bd = KA(230, 60, 85, 125); d.Rad = 16; d.Hdr = "Sensors"; d.HdrA = KA(150, 255, 255, 255); d.HdrB = KA(70, 190, 220, 250); d.HdrTx = K(8, 24, 52); d.HdrGlow = true; d.Ctl = 3; d.Gloss = true; d.Inner = KA(170, 255, 255, 255); d.Pill = KA(170, 255, 255, 255); d.PillBd = KA(110, 110, 140, 180); d.Lab = K(60, 80, 110); d.Val = p.GroupText;
            p = Pal.Make(2); d = N(l, "Theme: Dark / AMOLED"); d.Top = d.Bot = p.Face; d.Bd = p.Border; d.Rad = 10; d.Hdr = "SENSORS"; d.HdrA = p.CapA; d.HdrB = p.CapB; d.HdrTx = p.CapText; d.Bar = p.GroupText; d.BarPos = 1; d.Dot = p.GroupText; d.Line = KA(40, 255, 255, 255); d.Pill = K(30, 30, 38); d.Lab = p.Dim; d.Val = p.Text;
            p = Pal.Make(3); d = N(l, "Theme: Neon / Cyberpunk"); d.Top = d.Bot = p.Face; d.Bd = p.Border; d.Glow = p.GroupText; d.Rad = 3; d.Hdr = "CYBER//SYS"; d.HdrA = p.CapA; d.HdrB = p.CapB; d.HdrTx = Color.White; d.Corner = p.Border; d.CornerStyle = 1; d.Scan = true; d.Dot = p.GroupText; d.Zebra = KA(46, 180, 0, 200); d.Bar = p.CapA; d.Bar2 = p.Border; d.BarPos = 3; d.Lab = p.Dim; d.Val = p.Text;
            p = Pal.Make(4); d = N(l, "Theme: Steampunk"); d.Steam = true; d.Top = K(78, 46, 22); d.Bot = K(34, 18, 8); d.Bd = K(214, 160, 70); d.BW = 2.5f; d.Rad = 10; d.Hdr = "STEAM"; d.HdrA = K(122, 68, 28); d.HdrB = K(58, 30, 10); d.HdrTx = K(255, 228, 150); d.Inner = KA(170, 150, 100, 40); d.Corner = K(236, 190, 110); d.CornerStyle = 2; d.Pill = KA(235, 18, 10, 4); d.PillBd = K(176, 120, 50); d.Line = KA(70, 214, 160, 70); d.Zebra = KA(16, 255, 200, 120); d.Lab = K(240, 212, 166); d.Val = K(255, 216, 120); d.Dot = K(214, 160, 70);
            p = Pal.Make(5); d = N(l, "Theme: Vintage (Win 95)"); d.Top = d.Bot = p.Face; d.Rad = 0; d.Bevel = true; d.Hdr = "BunoTunner"; d.HdrA = K(0, 0, 128); d.HdrB = K(0, 0, 128); d.HdrTx = Color.White; d.Ctl = 2; d.Pill = Color.White; d.PillBd = K(128, 128, 128); d.Lab = K(64, 64, 64); d.Val = Color.Black;
            p = Pal.Make(6); d = N(l, "Theme: GTA VI (Vice City)"); d.Top = K(120, 30, 110); d.Bot = K(210, 70, 100); d.Bd = p.Border; d.BW = 2f; d.Hdr = "VICE CITY"; d.HdrA = K(255, 150, 60); d.HdrB = K(210, 40, 130); d.HdrTx = K(255, 246, 230); d.Bar = p.Hot; d.Bar2 = K(255, 110, 150); d.BarPos = 3; d.Inner = KA(110, 255, 200, 120); d.Dot = p.Hot; d.Pill = KA(110, 0, 0, 0); d.Gloss = true; d.Line = KA(50, 255, 220, 200); d.Lab = p.Dim; d.Val = p.Text;
            // outros estilos
            d = N(l, "Glass (translucent)"); d.Top = d.Bot = KA(110, 255, 255, 255); d.Bd = KA(170, 255, 255, 255); d.Rad = 14; d.Gloss = true; d.Inner = KA(90, 255, 255, 255); d.Pill = KA(60, 255, 255, 255); d.Lab = K(230, 235, 245); d.Val = Color.White;
            d = N(l, "Pill"); d.Top = d.Bot = cBg; d.Rad = 60; d.Bd = K(120, 126, 140); d.Dot = K(120, 200, 255); d.Pill = K(38, 42, 56); d.Gloss = true;
            d = N(l, "Light minimal"); d.Top = K(250, 251, 253); d.Bot = K(232, 235, 242); d.Bd = K(190, 194, 204); d.Hdr = "Sensors"; d.HdrA = K(238, 240, 246); d.HdrB = K(214, 218, 228); d.HdrTx = K(14, 18, 30); d.HdrGlow = true; d.Zebra = KA(14, 0, 0, 0); d.Line = KA(40, 0, 0, 0); d.Pill = KA(22, 0, 0, 0); d.Lab = K(100, 106, 120); d.Val = K(25, 28, 36);
            d = N(l, "Top bar"); d.Top = d.Bot = cBg; d.Rad = 8; d.Bar = K(255, 140, 0); d.Bar2 = K(255, 210, 60); d.BarPos = 2; d.Zebra = KA(20, 255, 255, 255); d.Dot = K(255, 170, 30); d.Line = KA(28, 255, 255, 255);
            d = N(l, "Bottom bar"); d.Top = d.Bot = cBg; d.Rad = 8; d.Bar = K(60, 200, 110); d.Bar2 = K(40, 150, 220); d.BarPos = 3; d.Pill = K(28, 58, 42); d.Dot = K(60, 200, 110); d.Line = KA(28, 255, 255, 255);
            d = N(l, "Amber (old monitor)"); d.Top = d.Bot = K(10, 6, 0); d.Rad = 0; d.Bd = K(255, 176, 0); d.Hdr = "READY_"; d.HdrA = K(96, 58, 0); d.HdrB = K(52, 30, 0); d.HdrTx = K(255, 200, 70); d.Scan = true; d.Corner = K(255, 176, 0); d.CornerStyle = 1; d.Line = KA(70, 255, 176, 0); d.Lab = K(190, 120, 0); d.Val = K(255, 190, 40);
            d = N(l, "Cyan HUD"); d.Top = d.Bot = K(2, 22, 32); d.Rad = 0; d.Bd = K(0, 150, 180); d.Corner = K(0, 229, 255); d.CornerStyle = 1; d.Bar = K(0, 229, 255); d.BarPos = 1; d.Hdr = "SYS//HUD"; d.HdrA = K(0, 80, 100); d.HdrB = K(0, 30, 44); d.HdrTx = K(0, 229, 255); d.Scan = true; d.Zebra = KA(30, 0, 229, 255); d.Lab = K(90, 170, 190); d.Val = K(200, 250, 255);
            d = N(l, "Ocean"); d.Top = K(0, 70, 120); d.Bot = K(0, 20, 50); d.Bd = K(0, 170, 230); d.Rad = 24; d.Gloss = true; d.Inner = KA(80, 150, 220, 255); d.Hdr = "SENSORS"; d.HdrA = K(0, 130, 190); d.HdrB = K(0, 60, 110); d.HdrTx = Color.White; d.Dot = K(80, 220, 255); d.Pill = KA(50, 255, 255, 255); d.Lab = K(160, 205, 230); d.Val = Color.White;
            d = N(l, "Forest"); d.Top = K(26, 70, 36); d.Bot = K(8, 26, 14); d.Bd = K(100, 190, 110); d.Rad = 8; d.Hdr = "SENSORS"; d.HdrA = K(64, 136, 76); d.HdrB = K(26, 70, 36); d.HdrTx = K(235, 250, 235); d.Inner = KA(80, 160, 230, 170); d.Zebra = KA(24, 255, 255, 255); d.Line = KA(50, 150, 220, 160); d.Dot = K(140, 230, 150); d.Lab = K(160, 205, 165); d.Val = K(235, 250, 235);
            d = N(l, "Pink"); d.Top = K(100, 24, 70); d.Bot = K(36, 8, 28); d.Bd = K(255, 120, 180); d.Glow = K(255, 120, 180); d.Hdr = "SENSORS"; d.HdrA = K(240, 90, 160); d.HdrB = K(150, 30, 100); d.HdrTx = Color.White; d.Gloss = true; d.Dot = K(255, 150, 200); d.Pill = K(70, 20, 50); d.Lab = K(235, 175, 205); d.Val = Color.White;
            d = N(l, "Paper"); d.Top = d.Bot = K(250, 244, 225); d.Bd = K(150, 125, 85); d.Rad = 4; d.Line = K(190, 205, 230); d.Bar = K(225, 95, 95); d.BarPos = 1; d.Lab = K(120, 100, 70); d.Val = K(50, 34, 16);
            d = N(l, "Dark strip (no border)"); d.Top = d.Bot = K(0, 0, 0); d.Rad = 0; d.Bar = K(0, 229, 255); d.Bar2 = K(255, 0, 200); d.BarPos = 2; d.Line = KA(40, 255, 255, 255); d.Dot = Color.White;
            p = Pal.Make(7); d = N(l, "Theme: Realistic (Win 10)"); d.Top = d.Bot = p.Face; d.Bd = p.CapFrame; d.BW = 1.5f; d.Rad = 0; d.Hdr = "BunoTunner"; d.HdrA = Color.White; d.HdrB = K(243, 243, 243); d.HdrTx = K(20, 20, 20); d.HdrGlow = true; d.Line = KA(40, 0, 0, 0); d.Lab = K(70, 70, 70); d.Val = Color.Black;
            // v1.65: mais cores e fundos (sempre no FIM da lista: o .ini e os .bto guardam a posicao do layout)
            d = N(l, "Sunset"); d.Top = K(255, 150, 60); d.Mid = K(220, 60, 110); d.Bot = K(60, 20, 90); d.Rad = 12; d.Bd = K(255, 190, 120); d.Hdr = "x"; d.HdrA = K(255, 200, 90); d.HdrB = K(240, 110, 70); d.HdrTx = K(60, 16, 40); d.HdrGlow = true; d.Pat = 5; d.PatC = KA(90, 255, 230, 150); d.Gloss = true; d.Dot = K(255, 220, 120); d.Pill = KA(70, 0, 0, 0); d.Lab = K(255, 225, 210); d.Val = Color.White;
            d = N(l, "Northern lights"); d.Top = K(4, 20, 40); d.Mid = K(10, 90, 80); d.Bot = K(60, 20, 90); d.Ang = 60f; d.Rad = 14; d.Bd = K(80, 240, 190); d.Glow = K(80, 240, 190); d.Pat = 6; d.PatC = KA(200, 255, 255, 255); d.Line = KA(30, 255, 255, 255); d.Dot = K(120, 255, 200); d.Lab = K(170, 230, 220); d.Val = Color.White;
            d = N(l, "Galaxy"); d.Top = K(8, 6, 30); d.Mid = K(44, 16, 84); d.Bot = K(6, 4, 20); d.Ang = 135f; d.Rad = 10; d.Bd = K(160, 120, 255); d.Glow = K(140, 90, 255); d.Hdr = "x"; d.HdrA = K(90, 50, 170); d.HdrB = K(30, 14, 70); d.HdrTx = K(235, 225, 255); d.Pat = 6; d.PatC = KA(230, 255, 255, 255); d.Dot = K(190, 160, 255); d.Pill = KA(60, 0, 0, 0); d.Lab = K(200, 185, 240); d.Val = Color.White;
            d = N(l, "Carbon fiber"); d.Top = K(36, 36, 40); d.Bot = K(14, 14, 16); d.Rad = 6; d.Bd = K(70, 70, 76); d.Pat = 4; d.PatC = KA(22, 255, 255, 255); d.Bar = K(230, 30, 40); d.Bar2 = K(150, 10, 20); d.BarPos = 2; d.Dot = K(230, 30, 40); d.Line = KA(26, 255, 255, 255); d.Lab = K(170, 170, 178); d.Val = Color.White;
            d = N(l, "Synthwave (grid)"); d.Top = K(20, 4, 40); d.Bot = K(70, 10, 90); d.Rad = 4; d.Bd = K(255, 60, 200); d.Glow = K(255, 60, 200); d.Hdr = "x"; d.HdrA = K(255, 120, 60); d.HdrB = K(200, 30, 140); d.HdrTx = Color.White; d.Pat = 1; d.PatC = KA(70, 255, 60, 200); d.Dot = K(0, 229, 255); d.Lab = K(220, 170, 240); d.Val = K(255, 240, 255);
            d = N(l, "Lava"); d.Top = K(70, 10, 0); d.Bot = K(10, 0, 0); d.Rad = 10; d.Bd = K(255, 110, 20); d.Glow = K(255, 80, 0); d.Pat = 5; d.PatC = KA(150, 255, 90, 0); d.Bar = K(255, 200, 40); d.Bar2 = K(220, 40, 0); d.BarPos = 3; d.Dot = K(255, 140, 0); d.Pill = KA(70, 0, 0, 0); d.Lab = K(255, 190, 150); d.Val = K(255, 240, 220);
            d = N(l, "Ice (light)"); d.Top = K(235, 248, 255); d.Bot = K(180, 220, 245); d.Rad = 14; d.Bd = K(120, 180, 220); d.Gloss = true; d.Hdr = "x"; d.HdrA = Color.White; d.HdrB = K(200, 230, 250); d.HdrTx = K(20, 60, 100); d.HdrGlow = true; d.Pat = 2; d.PatC = KA(110, 255, 255, 255); d.Pill = KA(120, 255, 255, 255); d.Dot = K(60, 150, 220); d.Lab = K(50, 90, 130); d.Val = K(10, 40, 80);
            d = N(l, "Gold and black"); d.Top = K(22, 20, 14); d.Bot = K(0, 0, 0); d.Rad = 2; d.Bd = K(212, 175, 55); d.BW = 2f; d.Inner = KA(120, 212, 175, 55); d.Hdr = "x"; d.HdrA = K(240, 210, 110); d.HdrB = K(150, 110, 30); d.HdrTx = K(30, 20, 0); d.HdrGlow = true; d.Pat = 3; d.PatC = KA(14, 212, 175, 55); d.Corner = K(240, 210, 110); d.CornerStyle = 1; d.Dot = K(212, 175, 55); d.Lab = K(210, 190, 140); d.Val = K(255, 225, 120);
            d = N(l, "Camouflage"); d.Top = K(74, 84, 48); d.Bot = K(40, 46, 26); d.Rad = 4; d.Bd = K(150, 160, 110); d.Hdr = "x"; d.HdrA = K(96, 108, 60); d.HdrB = K(54, 62, 34); d.HdrTx = K(235, 240, 210); d.Pat = 3; d.PatC = KA(40, 20, 24, 10); d.Line = KA(40, 0, 0, 0); d.Dot = K(200, 210, 120); d.Lab = K(210, 215, 180); d.Val = K(245, 248, 225);
            d = N(l, "Matrix"); d.Top = d.Bot = K(0, 8, 2); d.Rad = 0; d.Bd = K(0, 180, 60); d.Hdr = "x"; d.HdrA = K(0, 60, 20); d.HdrB = K(0, 25, 8); d.HdrTx = K(120, 255, 150); d.Scan = true; d.Pat = 2; d.PatC = KA(60, 0, 255, 90); d.Dot = K(0, 255, 100); d.Lab = K(60, 200, 100); d.Val = K(170, 255, 190);
            d = N(l, "Sea waves"); d.Top = K(0, 120, 170); d.Bot = K(0, 40, 90); d.Rad = 18; d.Bd = K(120, 220, 255); d.Gloss = true; d.Pat = 7; d.PatC = KA(50, 255, 255, 255); d.Dot = K(160, 240, 255); d.Pill = KA(50, 0, 0, 0); d.Lab = K(190, 230, 245); d.Val = Color.White;
            d = N(l, "Coffee"); d.Top = K(92, 60, 40); d.Bot = K(52, 32, 20); d.Rad = 10; d.Bd = K(196, 150, 100); d.Hdr = "x"; d.HdrA = K(140, 96, 62); d.HdrB = K(92, 60, 40); d.HdrTx = K(255, 240, 220); d.Pat = 5; d.PatC = KA(40, 255, 220, 180); d.Zebra = KA(20, 255, 230, 200); d.Dot = K(210, 160, 110); d.Pill = KA(60, 0, 0, 0); d.Lab = K(225, 200, 170); d.Val = K(255, 245, 230);
            d = N(l, "Lavender (light)"); d.Top = K(245, 238, 255); d.Bot = K(222, 208, 248); d.Rad = 12; d.Bd = K(170, 140, 220); d.Hdr = "x"; d.HdrA = K(200, 175, 245); d.HdrB = K(160, 125, 225); d.HdrTx = Color.White; d.Zebra = KA(18, 90, 40, 160); d.Dot = K(150, 110, 220); d.Pill = KA(30, 90, 40, 160); d.Lab = K(100, 80, 140); d.Val = K(50, 30, 90);
            d = N(l, "Mint (light)"); d.Top = K(236, 255, 247); d.Bot = K(198, 240, 222); d.Rad = 12; d.Bd = K(90, 190, 150); d.Hdr = "x"; d.HdrA = K(120, 220, 180); d.HdrB = K(60, 170, 130); d.HdrTx = Color.White; d.Pat = 2; d.PatC = KA(40, 40, 160, 110); d.Dot = K(40, 170, 120); d.Pill = KA(30, 0, 120, 80); d.Lab = K(40, 110, 80); d.Val = K(10, 60, 40);
            d = N(l, "Daytime sky (light)"); d.Top = K(120, 190, 250); d.Mid = K(170, 215, 252); d.Bot = K(230, 245, 255); d.Rad = 16; d.Bd = K(90, 150, 210); d.Gloss = true; d.Hdr = "x"; d.HdrA = Color.White; d.HdrB = K(200, 228, 252); d.HdrTx = K(20, 60, 110); d.HdrGlow = true; d.Dot = K(255, 190, 40); d.Pill = KA(110, 255, 255, 255); d.Lab = K(20, 60, 110); d.Val = K(5, 30, 70);
            d = N(l, "Wine"); d.Top = K(90, 10, 30); d.Bot = K(40, 0, 12); d.Rad = 8; d.Bd = K(200, 70, 100); d.Hdr = "x"; d.HdrA = K(160, 30, 60); d.HdrB = K(90, 10, 30); d.HdrTx = K(255, 225, 230); d.Pat = 3; d.PatC = KA(16, 255, 255, 255); d.Dot = K(255, 110, 140); d.Pill = KA(60, 0, 0, 0); d.Lab = K(240, 180, 195); d.Val = Color.White;
            d = N(l, "Lime green (neon)"); d.Top = d.Bot = K(6, 10, 4); d.Rad = 6; d.Bd = K(170, 255, 0); d.Glow = K(170, 255, 0); d.Pat = 1; d.PatC = KA(22, 170, 255, 0); d.Corner = K(170, 255, 0); d.CornerStyle = 1; d.Dot = K(170, 255, 0); d.Lab = K(170, 210, 130); d.Val = K(230, 255, 200);
            d = N(l, "RGB gamer"); d.Top = d.Bot = K(8, 8, 10); d.Rad = 8; d.Rgb = true; d.Bd = Color.White; d.BW = 2f; d.Bar = Color.White; d.BarPos = 2; d.Pat = 4; d.PatC = KA(14, 255, 255, 255); d.Dot = K(0, 229, 255); d.Lab = K(190, 190, 200); d.Val = Color.White;
            foreach (LD x in l) if (x.Hdr != null) x.Hdr = "GitHub.com/Buno-o";   // titulo padrao do topo (o usuario pode trocar)
            return l.ToArray();
        }

        void Draw(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            Fonts(); float s = scale / 100f;
            g.Clear(Color.Transparent);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            LD d = CurLay(edit);   // na edicao sempre mostra a caixa padrao para dar para arrastar
            shdOff = Math.Max(1, (int)Math.Round(s)); outOn = Overlay.Outline;
            int rad = d.Rad < 0 ? (Xp.Rad + 2) * 2 : Math.Min(d.Rad, Math.Min(Width, Height) - 1);
            using (GraphicsPath gp = Round(r, rad))
            {
                if (!d.Top.IsEmpty)
                {
                    using (LinearGradientBrush lb = new LinearGradientBrush(new Rectangle(0, 0, Width, Height), Sc(d.Top, bgAlpha), Sc(d.Bot, bgAlpha), d.Ang))
                    {
                        if (!d.Mid.IsEmpty)   // v1.65: degrade de 3 cores
                        {
                            ColorBlend mb = new ColorBlend(3); mb.Positions = new float[] { 0f, 0.5f, 1f };
                            mb.Colors = new Color[] { Sc(d.Top, bgAlpha), Sc(d.Mid, bgAlpha), Sc(d.Bot, bgAlpha) };
                            lb.InterpolationColors = mb;
                        }
                        g.FillPath(lb, gp);
                    }
                }
                if (!edit && d.Pat > 0 && !d.PatC.IsEmpty) { g.SetClip(gp); try { Pattern(g, d, s); } catch (Exception) { } g.ResetClip(); }   // v1.65
                if (!edit)
                {
                    if (!d.Glow.IsEmpty) using (Pen gl = new Pen(Color.FromArgb(70, d.Glow), 5f)) g.DrawPath(gl, gp);
                    g.SetClip(gp);
                    int zi = -1;
                    for (int i = 0; i < rowR.Count && i < rows.Count; i++)
                    {
                        int ac, ab; Branco(rows[i], s, out ac, out ab);   // v1.75: o que esta em branco fica limpo (sem faixa nem risco)
                        if (rows[i].Tx != null && rows[i].Tx.Val < 0) { zi = -1; continue; }
                        if (ac > 0) zi = -1;
                        zi++;
                        Rectangle rr = new Rectangle(rowR[i].Left, rowR[i].Top + ac, rowR[i].Width, rowR[i].Height - ac - ab);
                        if (!d.Zebra.IsEmpty && (zi & 1) == 1) using (SolidBrush zb = new SolidBrush(Sc(d.Zebra, bgAlpha))) g.FillRectangle(zb, 1, rr.Top, Width - 2, rr.Height);
                        int pc = 0, pb; if (i < rows.Count - 1) Branco(rows[i + 1], s, out pc, out pb);
                        if (ab > 0) zi = -1;
                        if (!d.Line.IsEmpty && i < rows.Count - 1 && ab == 0 && pc == 0) using (Pen lp = new Pen(Sc(d.Line, bgAlpha))) g.DrawLine(lp, rr.Left, rr.Bottom, rr.Right, rr.Bottom);
                    }
                    if (hdrH > 0 && d.Hdr != null)
                    {
                        Rectangle hr = d.Bevel ? new Rectangle(3, 3, Width - 7, hdrH - 3) : d.Steam ? new Rectangle(5, 5, Width - 11, hdrH - 1) : new Rectangle(0, 0, Width, hdrH);
                        using (LinearGradientBrush hb = new LinearGradientBrush(hr, Sc(d.HdrA, bgAlpha), Sc(d.HdrB, bgAlpha), 90f))
                        {
                            if (d.HdrXp)
                            {
                                ColorBlend xb = new ColorBlend(5); xb.Positions = new float[] { 0f, 0.1f, 0.5f, 0.9f, 1f };
                                xb.Colors = new Color[] { Sc(K(9, 151, 255), bgAlpha), Sc(K(0, 83, 238), bgAlpha), Sc(K(0, 80, 238), bgAlpha), Sc(K(0, 96, 250), bgAlpha), Sc(K(0, 60, 210), bgAlpha) };
                                hb.InterpolationColors = xb;
                            }
                            g.FillRectangle(hb, hr);
                        }
                        if (!d.Bd.IsEmpty && !d.Bevel) using (Pen hp = new Pen(Color.FromArgb(120, d.Bd))) g.DrawLine(hp, 0, hdrH - 1, Width, hdrH - 1);
                        if (d.Steam)
                        {
                            using (GraphicsPath hpp = Round(hr, 6)) using (Pen hbp = new Pen(d.Bd, 1.5f)) g.DrawPath(hbp, hpp);
                            float gr = hr.Height * 0.36f;
                            Gear(g, hr.Left + gr + 5, hr.Top + hr.Height / 2f, gr, Sc(K(226, 170, 80), bgAlpha));
                            Gear(g, hr.Right - gr - 5, hr.Top + hr.Height / 2f, gr, Sc(K(226, 170, 80), bgAlpha));
                        }
                        if (d.HdrGlow)
                        {
                            using (SolidBrush gl = new SolidBrush(Color.FromArgb(Math.Min(255, 190 * bgAlpha / 255 + 40), 255, 255, 255)))
                            using (StringFormat gsf = new StringFormat(StringFormat.GenericTypographic))
                            {
                                gsf.Alignment = StringAlignment.Center; gsf.LineAlignment = StringAlignment.Center; gsf.FormatFlags |= StringFormatFlags.NoWrap;
                                foreach (Point o in new Point[] { new Point(-1, 0), new Point(1, 0), new Point(0, -1), new Point(0, 1), new Point(1, 1), new Point(-1, -1) })
                                    g.DrawString(HdrOf(d), fv, gl, new Rectangle(hr.X + o.X, hr.Y + o.Y, hr.Width, hr.Height), gsf);
                            }
                            DT(g, HdrOf(d), fv, hr, d.HdrTx, StringAlignment.Center, false);
                        }
                        else DT(g, HdrOf(d), fv, hr, d.HdrTx, StringAlignment.Center);
                        if (d.Ctl != 0) CapBtns(g, hr, d.Ctl, s);
                    }
                    if (d.Gloss) using (LinearGradientBrush gb2 = new LinearGradientBrush(new Rectangle(0, 0, Width, Math.Max(2, Height / 2)), Sc(KA(70, 255, 255, 255), bgAlpha), Color.FromArgb(0, 255, 255, 255), 90f)) g.FillRectangle(gb2, 0, 0, Width, Math.Max(2, Height / 2));
                    if (d.Scan) using (Pen sp2 = new Pen(Sc(KA(60, 0, 0, 0), bgAlpha))) for (int yy = 1; yy < Height; yy += 3) g.DrawLine(sp2, 0, yy, Width, yy);
                    if (d.BarPos > 0)
                    {
                        int t = Math.Max(3, (int)(4 * s));
                        Rectangle br = d.BarPos == 1 ? new Rectangle(0, 0, t, Height) : d.BarPos == 2 ? new Rectangle(0, 0, Width, t) : new Rectangle(0, Height - t - 1, Width, t + 1);
                        if (d.Rgb) using (LinearGradientBrush ab = Rainbow(br, d.BarPos == 1 ? 90f : 0f)) g.FillRectangle(ab, br);   // v1.65
                        else if (d.Bar2.IsEmpty) using (SolidBrush ab = new SolidBrush(d.Bar)) g.FillRectangle(ab, br);
                        else using (LinearGradientBrush ab = new LinearGradientBrush(br, d.Bar, d.Bar2, d.BarPos == 1 ? 90f : 0f)) g.FillRectangle(ab, br);
                    }
                    g.ResetClip();
                    if (d.Bevel) BevelBox(g, r);
                    if (!d.Inner.IsEmpty)
                    {
                        Rectangle ir = new Rectangle(3, hdrH + 3, Math.Max(2, Width - 7), Math.Max(2, Height - hdrH - 7));
                        using (GraphicsPath ip = Round(ir, Math.Max(0, rad - 6))) using (Pen inp = new Pen(d.Inner)) g.DrawPath(inp, ip);
                    }
                    if (!d.Corner.IsEmpty)
                    {
                        int ln = Math.Max(5, (int)(8 * s)), x0 = 3, y0 = hdrH + 3, x1 = Width - 4, y1 = Height - 4;
                        using (Pen cp = new Pen(d.Corner, 2f))
                        {
                            if (d.CornerStyle == 2)
                            {
                                int rv = Math.Max(2, (int)(2.5 * s));
                                using (SolidBrush rb = new SolidBrush(d.Corner))
                                    foreach (Point q in new Point[] { new Point(x0 + 4, y0 + 4), new Point(x1 - 4, y0 + 4), new Point(x0 + 4, y1 - 4), new Point(x1 - 4, y1 - 4) })
                                    { g.FillEllipse(rb, q.X - rv, q.Y - rv, rv * 2, rv * 2); g.DrawEllipse(Pens.Black, q.X - rv, q.Y - rv, rv * 2, rv * 2); }
                            }
                            else
                            {
                                g.DrawLine(cp, x0, y0, x0 + ln, y0); g.DrawLine(cp, x0, y0, x0, y0 + ln); g.DrawLine(cp, x1, y0, x1 - ln, y0); g.DrawLine(cp, x1, y0, x1, y0 + ln);
                                g.DrawLine(cp, x0, y1, x0 + ln, y1); g.DrawLine(cp, x0, y1, x0, y1 - ln); g.DrawLine(cp, x1, y1, x1 - ln, y1); g.DrawLine(cp, x1, y1, x1, y1 - ln);
                            }
                        }
                    }
                }
                if (edit) using (Pen ep = new Pen(cAccent, 2f)) { ep.DashStyle = DashStyle.Dash; g.DrawPath(ep, gp); }
                else if (d.Rgb) using (LinearGradientBrush rb2 = Rainbow(new Rectangle(0, 0, Width, Height), 0f)) using (Pen bp = new Pen(rb2, d.BW)) g.DrawPath(bp, gp);   // v1.65: borda arco-iris
                else if (!d.Bd.IsEmpty && !d.Bevel) using (Pen bp = new Pen(Color.FromArgb(d.Soft ? bgAlpha : 255, d.Bd), d.BW)) g.DrawPath(bp, gp);
            }
            int grip = edit ? (int)(14 * s) : 0;
            if (edit)
            {
                using (SolidBrush b = new SolidBrush(cAccent)) g.FillRectangle(b, 1, 1, Width - 2, hdrR.Height);
                DT(g, "Drag here to move", fl, hdrR, Color.White, StringAlignment.Center);
            }
            for (int i = 0; i < rows.Count && i < rowR.Count; i++)
            {
                Rectangle rr = rowR[i], full = rowR[i]; Overlay.Row x = rows[i];
                if (x.Hist != null) rr = new Rectangle(rr.X, rr.Y, rr.Width, x.Tx != null ? AltTx(x, s) : fl.Height + (int)(5 * s));
                if (edit)
                {
                    using (Pen sp = new Pen(Color.FromArgb(60, 70, 80))) g.DrawLine(sp, rr.Left, rr.Bottom, rr.Right, rr.Bottom);
                    using (SolidBrush gb = new SolidBrush(cGrip))
                        for (int k = 0; k < 3; k++) g.FillRectangle(gb, rr.Left + 1, rr.Top + rr.Height / 2 - (int)(4 * s) + k * (int)(4 * s), (int)(8 * s), Math.Max(1, (int)(2 * s)));
                }
                Rectangle bloco = rr; Font fval = fv; OvTexto.Linha lval = null;
                if (x.Tx != null)
                {
                    // v1.75: linha em branco / nome com comandos: a bolinha, a caixa e o valor ficam na linha do valor; as outras linhas so tem texto
                    if (x.Tx.Val < 0)
                    {
                        if (edit) { Rectangle vz = new Rectangle(rr.Left + grip, rr.Top, rr.Width - grip, rr.Height); DT(g, "blank line", Fn(70, false), vz, Color.FromArgb(150, cLabel), StringAlignment.Center); }
                        continue;
                    }
                    int yv = rr.Top; for (int k = 0; k < x.Tx.Val; k++) yv += AltK(x, k, s);
                    lval = x.Tx.L[x.Tx.Val]; rr = new Rectangle(rr.Left, yv, rr.Width, AltL(lval, s)); fval = Fn(x.Tx.ValSz, true);
                }
                int dotW = (!Overlay.Compact && !d.Dot.IsEmpty) ? (int)(9 * s) : 0;
                Rectangle lr = new Rectangle(rr.Left + grip + dotW, rr.Top, rr.Width - grip - dotW, rr.Height);
                if (dotW > 0)
                {
                    int ds = Math.Max(4, (int)(5 * s));
                    using (SolidBrush db = new SolidBrush(x.Hot ? cHot : d.Dot)) g.FillEllipse(db, rr.Left + grip + 1, rr.Top + (rr.Height - ds) / 2, ds, ds);
                    g.DrawEllipse(Pens.Black, rr.Left + grip + 1, rr.Top + (rr.Height - ds) / 2, ds, ds);
                }
                bool vbx = Overlay.ValBox; int pp = (d.Pill.IsEmpty || vbx || string.IsNullOrEmpty(x.Value)) ? 0 : (int)(5 * s);   // "contorno do valor" ligado: sem a caixa clara atras do valor
                Rectangle vr = new Rectangle(lr.Left + (Overlay.Compact ? pp : 0), lr.Top, lr.Width - pp - (Overlay.Compact ? pp : 0), lr.Height);
                if (pp > 0)
                {
                    int tw = (int)Math.Ceiling(TW(x.Value, fval));
                    Rectangle pr = new Rectangle(Overlay.Compact ? lr.Left : lr.Right - pp * 2 - tw, rr.Top + 1, tw + pp * 2, Math.Max(4, rr.Height - 2));
                    using (GraphicsPath pg = Round(pr, Math.Min(pr.Height, 12)))
                    {
                        using (SolidBrush pb = new SolidBrush(Sc(d.Pill, bgAlpha))) g.FillPath(pb, pg);
                        if (!d.PillBd.IsEmpty) using (Pen pbp = new Pen(d.PillBd)) g.DrawPath(pbp, pg);
                    }
                }
                Color vc = x.Hot ? cHot : (x.HasCol ? x.Col : (!Overlay.ValCol.IsEmpty ? Overlay.ValCol : (d.Val.IsEmpty ? cValue : d.Val)));
                Color lc = x.HasNCol ? x.NCol : (Overlay.ColName && x.HasCol && !x.Hot) ? x.Col : (!Overlay.LabCol.IsEmpty ? Overlay.LabCol : (d.Lab.IsEmpty ? cLabel : d.Lab));
                if (x.Tx != null)
                {
                    bool tt = Overlay.Texto(x.Key);
                    if (!Overlay.Compact || tt)
                    {
                        int yl = bloco.Top; Rectangle vtx = Overlay.Compact ? vr : lr;
                        foreach (OvTexto.Linha l in x.Tx.L) { int hl = AltL(l, s); Trechos(g, l, new Rectangle(vtx.Left, yl, vtx.Width, hl), Overlay.Compact ? vc : lc, Overlay.Compact, Overlay.Compact && vbx); yl += hl; }
                    }
                    if (!tt) DT(g, x.Value, fval, NaBase(vr, Fn(lval.Sz, false), fval), vc, Overlay.Compact ? StringAlignment.Near : StringAlignment.Far, true, vbx);
                }
                else if (!Overlay.Compact) DT(g, x.Label, fl, lr, lc, StringAlignment.Near);
                if (!Overlay.Compact && !string.IsNullOrEmpty(x.Tag))
                {
                    // marca pequena da fonte do dado (ex.: "RTSS"), logo depois do rotulo
                    using (Font tf = new Font(fl.FontFamily, Math.Max(5f, fl.Size * 0.55f), FontStyle.Bold, fl.Unit))
                    {
                        int tx = lr.Left + (int)(x.Tx != null ? LargL(lval) : TW(x.Label, fl)) + Math.Max(2, (int)(3 * s));
                        DT(g, x.Tag, tf, new Rectangle(tx, lr.Top, Math.Max(10, lr.Right - tx), lr.Height), Color.FromArgb(170, lc), StringAlignment.Near);
                    }
                }
                if (x.Tx == null) DT(g, x.Value, fv, vr, vc, Overlay.Compact ? StringAlignment.Near : StringAlignment.Far, true, vbx);
                if (x.Hist != null)
                {
                    Rectangle gr = new Rectangle(full.Left + grip, bloco.Bottom + 1, full.Width - grip, full.Bottom - bloco.Bottom - (int)(4 * s));
                    if (x.GSlots > 1) { if (skipFt) { ftGR = gr; ftRow = x; ftCol = vc; ftSc = s; } else DrawLine(g, gr, x.Hist, x.GMax, x.GSlots, vc, s); }
                    else DrawGraph(g, gr, x.Hist, vc, s);
                }
            }
            if (edit)
            {
                if (rows.Count == 0) DT(g, "(empty - add sensors in the menu)", fl, new Rectangle(8, hdrR.Height + 4, Width - 16, (int)(20 * s)), cLabel, StringAlignment.Near);
                if (dropIdx >= 0 && rowDrag >= 0 && rowR.Count > 0)
                {
                    int yy = dropIdx < rowR.Count ? rowR[dropIdx].Top : rowR[rowR.Count - 1].Bottom;
                    using (Pen dp = new Pen(cDrop, 2f)) g.DrawLine(dp, 6, yy, Width - 6, yy);
                }
                using (GraphicsPath bp = Round(btnR, 6))
                {
                    using (SolidBrush bb = new SolidBrush(cGood)) g.FillPath(bb, bp);
                }
                DT(g, "Done", fv, btnR, Color.White, StringAlignment.Center);
            }
        }

        int RowAt(Point p) { for (int i = 0; i < rowR.Count; i++) if (p.Y >= rowR[i].Top && p.Y < rowR[i].Bottom) return i; return -1; }
        int DropAt(Point p)
        {
            for (int i = 0; i < rowR.Count; i++) if (p.Y < rowR[i].Top + rowR[i].Height / 2) return i;
            return rowR.Count;
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!edit) return;
            if (e.Button == MouseButtons.Right) { int i = RowAt(e.Location); if (i >= 0) Overlay.RemoveAt(i); return; }
            if (e.Button != MouseButtons.Left) return;
            if (btnR.Contains(e.Location)) { Overlay.SetEditing(false, null); return; }
            downPt = e.Location;
            int ri = RowAt(e.Location);
            if (ri >= 0) { rowDrag = ri; dropIdx = ri; }
            else { winDrag = true; dragCur = Cursor.Position; dragLoc = Location; }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!edit) return;
            if (winDrag)
            {
                Point c = Cursor.Position;
                int nx = Math.Max(scr.Left + margin, Math.Min(scr.Right - Width - margin, dragLoc.X + c.X - dragCur.X));
                int ny = Math.Max(scr.Top + margin, Math.Min(scr.Bottom - Height - margin, dragLoc.Y + c.Y - dragCur.Y));
                Location = new Point(nx, ny);
                int rx = scr.Width - Width - 2 * margin, ry = scr.Height - Height - 2 * margin;
                Overlay.Fx = rx > 0 ? Math.Max(0, Math.Min(1, (double)(nx - scr.Left - margin) / rx)) : 0;
                Overlay.Fy = ry > 0 ? Math.Max(0, Math.Min(1, (double)(ny - scr.Top - margin) / ry)) : 0;
            }
            else if (rowDrag >= 0) { dropIdx = DropAt(e.Location); Cursor = Cursors.Hand; Render(); }
            else Cursor = (RowAt(e.Location) < 0 && !btnR.Contains(e.Location)) ? Cursors.SizeAll : Cursors.Hand;
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (winDrag) { winDrag = false; Overlay.Commit(); }
            if (rowDrag >= 0)
            {
                int from = rowDrag, to = dropIdx; rowDrag = -1; dropIdx = -1;
                if (Math.Abs(e.Y - downPt.Y) > 3 && to >= 0 && to != from && to != from + 1) Overlay.MoveItem(from, to);
                else Render();
            }
        }
    }

    // v1.75: janela para escrever o nome ou a linha de texto, com os comandos a um clique e a previa no estilo escolhido
    class OvTextoForm : XpForm
    {
        XpText tx = new XpText(); string Result, chave; Panel pv = new Panel(); OverlayForm of = new OverlayForm();
        OvTextoForm(string title, string msg, string def, string key)
        {
            chave = key; Text = title; Size = new Size(560, 392); StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; KeyPreview = true;
            Panel p = new Panel(); p.Dock = DockStyle.Fill; Controls.Add(p);
            UI.Lbl(p, msg, 12, 10);
            tx.SetBounds(12, 30, 532, tx.Height); tx.Text = def; p.Controls.Add(tx);
            UI.Btn(p, "New line  /n", 12, 60, 104, delegate { Poe("/n"); });
            UI.Btn(p, "Small  /s", 120, 60, 84, delegate { Poe("/s"); });
            UI.Btn(p, "Size  /s=80", 208, 60, 100, delegate { Poe("/s=80"); });
            UI.Btn(p, "Color  /c=...", 312, 60, 108, delegate { using (ColorDialog cd = new ColorDialog()) { cd.FullOpen = true; cd.AnyColor = true; if (cd.ShowDialog(this) == DialogResult.OK) Poe("/c=" + (cd.Color.ToArgb() & 0xFFFFFF).ToString("X6")); } });
            UI.Btn(p, "Normal  /r", 424, 60, 120, delegate { Poe("/r"); });
            UI.Lbl(p, "/n at the start or at the end leaves a blank line before or after.", 12, 94, null, Xp.Dim);
            UI.Lbl(p, "/s, /s= and /c= apply from that point on, until /r. Leave a space around each command.", 12, 111, null, Xp.Dim);
            UI.Lbl(p, "RivaTuner tags also work: \\n  <S=80>  <C=FF0000>.  To write /n as normal text, type //n.", 12, 128, null, Xp.Dim);
            pv.SetBounds(12, 152, 532, 164); pv.BackColor = Color.FromArgb(62, 74, 66); UI.DoubleBuffer(pv); p.Controls.Add(pv);
            pv.Paint += delegate(object o, PaintEventArgs e)
            {
                try
                {
                    List<Overlay.Row> r = Overlay.Previa(chave, Util.SemSep(tx.Text)); if (r.Count == 0) return;
                    using (Bitmap b = of.Foto(r, Overlay.Scale, Overlay.Opac)) e.Graphics.DrawImageUnscaled(b, Math.Max(4, (pv.Width - b.Width) / 2), Math.Max(4, (pv.Height - b.Height) / 2));
                }
                catch (Exception) { }
            };
            UI.Btn(p, "OK", 374, 326, 82, delegate { Fim(); }); UI.Btn(p, "Cancel", 462, 326, 82, delegate { Close(); });
            tx.Box.TextChanged += delegate { pv.Invalidate(); };
            tx.Box.KeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; if (e.Shift) Poe("/n"); else Fim(); }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; Close(); }
            };
            Shown += delegate { tx.Box.Focus(); if (OvTexto.Tem(def)) tx.Box.SelectionStart = tx.Text.Length; else tx.Box.SelectAll(); };
            FormClosed += delegate { of.Dispose(); };
        }
        // poe o comando onde esta o cursor, com os espacos em volta; com um trecho marcado, tamanho e cor valem so para ele
        void Poe(string c)
        {
            string t = tx.Text; int a = tx.Box.SelectionStart, n = tx.Box.SelectionLength; if (n == t.Length) { a = n == 0 ? 0 : (c == "/n" ? t.Length : 0); if (c != "/n") n = 0; else n = 0; }
            string mid = t.Substring(a, n), antes = t.Substring(0, a), dep = t.Substring(a + n);
            string x = (antes.Length > 0 && !char.IsWhiteSpace(antes[antes.Length - 1]) ? " " : "") + c + " ";
            if (mid.Length > 0) x += mid.Trim() + (c == "/n" || c == "/r" || dep.Trim().Length == 0 ? "" : " /r") + (dep.Length > 0 && !char.IsWhiteSpace(dep[0]) ? " " : "");
            else dep = dep.TrimStart();
            tx.Text = antes + x + dep; tx.Box.Focus(); tx.Box.SelectionStart = (antes + x).Length; tx.Box.SelectionLength = 0;
        }
        void Fim() { Result = tx.Text.Trim(); DialogResult = DialogResult.OK; Close(); }
        public static string Ask(IWin32Window owner, string title, string msg, string def, string key)
        {
            using (OvTextoForm f = new OvTextoForm(title, msg, def, key)) return f.ShowDialog(owner) == DialogResult.OK ? f.Result : null;
        }
    }

    class OrdList : ListBox
    {
        // varios itens marcados: clicar num deles nao desmarca os outros (permite arrastar todos); solta sem arrastar = fica so o clicado
        public int Pend = -1;
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x201 && SelectedIndices.Count > 1 && Control.ModifierKeys == Keys.None)
            {
                Point p = new Point((short)((long)m.LParam & 0xFFFF), (short)(((long)m.LParam >> 16) & 0xFFFF)); int i = IndexFromPoint(p);
                if (i >= 0 && i < Items.Count && GetSelected(i)) { Focus(); Pend = i; OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, p.X, p.Y, 0)); return; }
            }
            if (m.Msg == 0x202 && Pend >= 0) { int i = Pend; Pend = -1; if (i < Items.Count) { ClearSelected(); SelectedIndex = i; } }
            base.WndProc(ref m);
        }
    }

    class OverlayConfigForm : XpForm
    {
        static OverlayConfigForm inst;
        public static void Open(Form owner)
        {
            if (inst != null && !inst.IsDisposed) { if (inst.WindowState == FormWindowState.Minimized) inst.WindowState = FormWindowState.Normal; inst.BringToFront(); return; }
            inst = new OverlayConfigForm(); inst.Show(owner);
        }

        XpText txHdr; XpOption chkValBox, chkOn, chkCompact, chkColName, chkBold, chkOut; ComboBox cbFont; ComboBox cbMode, cbSize, cbOp, cbLay, cbHot, cbGrp; XpText txSearch; ListView lvAv; OrdList lbSel; XpButton btnEdit, btnKey, btnUndo, btnRedo, tCol, tRen, tUp, tDn, tMore; XpOption tGr, chkPrev; ComboBox tSz; ToolTip tip = new ToolTip(); ContextMenuStrip cmSel; Timer tm = new Timer(); bool capturing;
        int dropIdx = -1, downIdx = -1; Point downPt; bool building;
        static int[] Seq(int a, int b) { List<int> l = new List<int>(); for (int v = a; v <= b; v += 5) l.Add(v); return l.ToArray(); }
        static readonly int[] Sizes = Seq(50, 200), Ops = Seq(50, 100);

        public OverlayConfigForm()
        {
            Text = "In-game overlay";
            // v1.75: um pouco maior; tudo continua no mesmo lugar, com as ferramentas do item em cima da lista da direita
            Size = new Size(900, 690); KeyPreview = true;
            Panel body = new Panel(); body.Dock = DockStyle.Fill; Controls.Add(body);

            chkOn = UI.Opt(body, "Enable overlay", 8, 8, 116, false);
            cbMode = Combo(body, 128, 5, 240); cbMode.DropDownWidth = 340;
            UI.Lbl(body, "Size:", 384, 9); cbSize = Combo(body, 416, 5, 64);
            foreach (int v in Sizes) cbSize.Items.Add(v + "%");
            UI.Lbl(body, "Opacity:", 494, 9); cbOp = Combo(body, 544, 5, 64);
            foreach (int v in Ops) cbOp.Items.Add(v + "%");
            UI.Lbl(body, "Layout:", 624, 9); cbLay = Combo(body, 670, 5, 214); cbLay.DropDownWidth = 230;
            foreach (OverlayForm.LD x in OverlayForm.Layouts) cbLay.Items.Add(x.Name);
            cbLay.MaxDropDownItems = 30;
            cbMode.Items.Add("Only in games (fullscreen or borderless)");
            cbMode.Items.Add("In any program that renders with DirectX");
            cbMode.Items.Add("Always (for testing)");
            UI.Lbl(body, "Hotkey:", 8, 41);
            btnKey = UI.Btn(body, "", 128, 36, 240, delegate { capturing = true; keyNote = null; Overlay.PauseKey(true); KeyLabel(); });
            // v1.71: desistiu clicando em outro lugar (antes a proxima tecla digitada virava o atalho)
            btnKey.LostFocus += delegate { if (capturing) { capturing = false; Overlay.PauseKey(false); KeyLabel(); } };
            KeyLabel();
            UI.Lbl(body, "Header title:", 384, 41); txHdr = UI.Txt(body, 460, 38, 148, "");
            chkValBox = UI.Opt(body, "Value outline", 670, 39, 130, false);
            txHdr.Box.MaxLength = 24;

            UI.Lbl(body, "Available sensors  (double-click or drag to the right)", 8, 70, Xp.UiBold);
            UI.Lbl(body, "Search:", 8, 95);
            txSearch = UI.Txt(body, 56, 92, 172, "");
            cbGrp = Combo(body, 234, 90, 154);
            lvAv = new XpList(); lvAv.SetBounds(8, 120, 380, 400); lvAv.View = View.Details; lvAv.FullRowSelect = true; lvAv.HideSelection = false; lvAv.GridLines = true;
            lvAv.Columns.Add("Sensor", 196); lvAv.Columns.Add("Group", 88); lvAv.Columns.Add("Value", 74);
            lvAv.BackColor = Xp.EditBg; lvAv.Font = Xp.Ui; lvAv.AllowDrop = true; UI.DoubleBuffer(lvAv);
            body.Controls.Add(lvAv);

            tip.SetToolTip(UI.Btn(body, "+", 396, 236, 48, delegate { AddSel(); }), "Add the selected sensors to the overlay");
            tip.SetToolTip(UI.Btn(body, "-", 396, 266, 48, delegate { RemSel(); }), "Remove the selected items from the overlay (Del)");
            tip.SetToolTip(UI.Btn(body, "+T", 396, 306, 48, delegate { AddText(); }), "Add a text line below the selected item");
            tip.SetToolTip(UI.Btn(body, "+Blank", 396, 336, 48, delegate { AddBlank(); }), "Add a blank line below the selected item");

            UI.Lbl(body, "Order in the overlay  (drag or Ctrl+Up/Down)", 452, 70, Xp.UiBold);
            // ferramentas do item selecionado
            tCol = UI.Btn(body, "Color...", 452, 90, 58, delegate { PickColor(); });
            tRen = UI.Btn(body, "Rename...", 514, 90, 70, delegate { RenameSel(); });
            tGr = UI.Opt(body, "Graph", 590, 93, 64, false);
            UI.Lbl(body, "Line:", 660, 95); tSz = Combo(body, 690, 91, 58); foreach (int v in LineSz) tSz.Items.Add(v + "%");
            tUp = UI.Btn(body, "Up", 754, 90, 34, delegate { MoveSel(-1); });
            tDn = UI.Btn(body, "Down", 792, 90, 42, delegate { MoveSel(1); });
            tMore = UI.Btn(body, "More", 838, 90, 46, delegate { cmSel.Show(tMore, new Point(0, tMore.Height)); });
            tip.SetToolTip(tSz, "Size of the selected lines only (blank line: its height). The Size box at the top changes the whole overlay.");
            tip.SetToolTip(tMore, "Unit of measure, same color for all, reset... (same menu as right-click)");
            lbSel = new OrdList(); lbSel.SetBounds(452, 120, 432, 400); lbSel.DrawMode = DrawMode.OwnerDrawFixed; lbSel.ItemHeight = 24; lbSel.IntegralHeight = false; lbSel.SelectionMode = SelectionMode.MultiExtended;
            lbSel.BackColor = Xp.EditBg; lbSel.Font = Xp.Ui; lbSel.AllowDrop = true; UI.DoubleBuffer(lbSel);
            body.Controls.Add(lbSel);

            UI.Lbl(body, "Double-click adds or removes. Green = already in the overlay.", 8, 523, null, Xp.Dim);
            UI.Lbl(body, "Ctrl/Shift+click: select several.  Del: remove.  F2: rename.  Double-click: color.", 452, 523, null, Xp.Dim);
            UI.Lbl(body, "Drag an item back to this list to remove it.", 8, 540, null, Xp.Dim);
            UI.Lbl(body, "In a name or text:  /n = new line   /s = smaller   /c=FF0000 = color", 452, 540, null, Xp.Dim);

            btnUndo = UI.Btn(body, "Undo", 8, 558, 62, delegate { Overlay.Undo(); }); btnRedo = UI.Btn(body, "Redo", 74, 558, 62, delegate { Overlay.Redo(); });
            tip.SetToolTip(btnUndo, "Ctrl+Z"); tip.SetToolTip(btnRedo, "Ctrl+Y");
            UI.Btn(body, "Restore defaults", 266, 558, 122, delegate
            {
                if (MessageBox.Show(this, "Restore all overlay options (items, colors, names, size, opacity...) to the defaults?\nYou can undo with Ctrl+Z.", "In-game overlay", MessageBoxButtons.YesNo) == DialogResult.Yes) Overlay.ResetAll();
            });
            btnEdit = UI.Btn(body, "Edit on screen", 8, 588, 128, delegate { Overlay.SetEditing(!Overlay.Editing, Screen.FromControl(this)); });
            UI.Btn(body, "Export...", 140, 588, 122, delegate { DoExport(); });
            UI.Btn(body, "Import...", 266, 588, 122, delegate { DoImport(); });
            chkPrev = UI.Opt(body, "Show it on the screen now (preview)", 8, 620, 254, false);
            tip.SetToolTip(chkPrev, "Only while this window is open, without a game. It doesn't change \"Enable overlay\".");
            chkPrev.CheckedChanged += delegate { Overlay.SetPreview(chkPrev.Checked, Screen.FromControl(this)); if (chkPrev.Checked) SaiDaFrente(); };

            UI.Lbl(body, "Red temperature from:", 452, 563);
            cbHot = Combo(body, 584, 559, 80);
            cbHot.Items.Add("Off"); for (int t = 70; t <= 95; t += 5) cbHot.Items.Add(t + " °C");

            UI.Lbl(body, "Font:", 452, 593); cbFont = Combo(body, 488, 589, 176); cbFont.DropDownWidth = 260; cbFont.MaxDropDownItems = 20;
            { List<string> fn = new List<string>(); foreach (FontFamily ff in FontFamily.Families) fn.Add(ff.Name); fn.Sort(StringComparer.CurrentCultureIgnoreCase); foreach (string f in fn) cbFont.Items.Add(f); }
            chkBold = UI.Opt(body, "Bold values", 690, 562, 130, false); chkOut = UI.Opt(body, "Black outline", 690, 591, 130, false);
            chkCompact = UI.Opt(body, "Compact", 690, 620, 130, false);
            chkColName = UI.Opt(body, "Also apply the color to the name", 8, 535, 230, false); chkColName.Visible = false;   // substituido pela cor do nome por item (clique direito > Cor)

            building = true;
            chkOn.Checked = Overlay.On;
            cbSize.SelectedIndex = Math.Max(0, Array.IndexOf(Sizes, Overlay.Scale));
            cbOp.SelectedIndex = Math.Max(0, Array.IndexOf(Ops, Overlay.Opac));
            cbMode.SelectedIndex = Overlay.Mode; cbLay.SelectedIndex = Overlay.Layout;
            chkCompact.Checked = Overlay.Compact; chkColName.Checked = Overlay.ColName; SyncLook();
            cbGrp.Items.Add("All groups"); cbGrp.SelectedIndex = 0;
            cbHot.SelectedIndex = Overlay.HotTemp <= 0 ? 0 : Math.Max(1, Math.Min(cbHot.Items.Count - 1, (Overlay.HotTemp - 70) / 5 + 1));
            building = false;
            FillAvail(); FillSel();

            chkOn.CheckedChanged += delegate { if (building) return; Overlay.On = chkOn.Checked; Overlay.Commit(); };
            cbSize.SelectedIndexChanged += delegate { if (building || cbSize.SelectedIndex < 0) return; Overlay.Scale = Sizes[cbSize.SelectedIndex]; Overlay.Commit(); };
            cbOp.SelectedIndexChanged += delegate { if (building || cbOp.SelectedIndex < 0) return; Overlay.Opac = Ops[cbOp.SelectedIndex]; Overlay.Commit(); };
            cbLay.SelectedIndexChanged += delegate { if (building || cbLay.SelectedIndex < 0) return; Overlay.Layout = cbLay.SelectedIndex; Overlay.Commit(); };
            cbMode.SelectedIndexChanged += delegate { if (building || cbMode.SelectedIndex < 0) return; Overlay.Mode = cbMode.SelectedIndex; Overlay.Commit(); };
            cbGrp.SelectedIndexChanged += delegate { if (!building) FillAvail(); };
            ContextMenuStrip cma = new ContextMenuStrip();
            cma.Items.Add("Add to overlay", null, delegate { AddSel(); });
            cma.Items.Add("Add text line...", null, delegate { AddText(); });
            cma.Items.Add("Add blank line", null, delegate { AddBlank(); });
            cma.Items.Add("Add all search results", null, delegate { foreach (ListViewItem it in lvAv.Items) { string k = (string)it.Tag; if (!Overlay.Items.Contains(k)) Overlay.Items.Add(k); } Overlay.Commit(); });
            ToolStripMenuItem miUa = new ToolStripMenuItem("Unit of measure"), miUaAll = new ToolStripMenuItem("Unit of measure (all of this type)");
            cma.Items.Add(new ToolStripSeparator()); cma.Items.Add(miUa); cma.Items.Add(miUaAll);
            cma.Opening += delegate
            {
                List<Sn> us = new List<Sn>();
                foreach (ListViewItem it in lvAv.SelectedItems) { Sn x = Overlay.Find((string)it.Tag); if (x != null) us.Add(x); }
                Sn.FillUnitMenu(miUa, us, false, delegate { Overlay.Commit(); }); Sn.FillUnitMenu(miUaAll, us, true, delegate { Overlay.Commit(); });
            };
            lvAv.ContextMenuStrip = cma;
            lvAv.KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.A && e.Control) { foreach (ListViewItem it in lvAv.Items) it.Selected = true; e.Handled = true; } };
            chkCompact.CheckedChanged += delegate { if (building) return; Overlay.Compact = chkCompact.Checked; Overlay.Commit(); };
            cbFont.SelectedIndexChanged += delegate { if (building || cbFont.SelectedIndex < 0) return; Overlay.FontName = (string)cbFont.SelectedItem; Overlay.Commit(); };
            chkBold.CheckedChanged += delegate { if (building) return; Overlay.BoldVal = chkBold.Checked; Overlay.Commit(); };
            chkValBox.CheckedChanged += delegate { if (building) return; Overlay.ValBox = chkValBox.Checked; Overlay.Commit(); };
            chkOut.CheckedChanged += delegate { if (building) return; Overlay.Outline = chkOut.Checked; Overlay.Commit(); };
            chkColName.CheckedChanged += delegate { if (building) return; Overlay.ColName = chkColName.Checked; Overlay.Commit(); };
            cbHot.SelectedIndexChanged += delegate { if (building || cbHot.SelectedIndex < 0) return; Overlay.HotTemp = cbHot.SelectedIndex == 0 ? 0 : 70 + (cbHot.SelectedIndex - 1) * 5; Overlay.Commit(); };
            txSearch.Box.TextChanged += delegate { FillAvail(); };
            EventHandler hdrCommit = delegate
            {
                if (building) return; OverlayForm.LD hl = OverlayForm.Layouts[Math.Max(0, Math.Min(OverlayForm.Layouts.Length - 1, Overlay.Layout))];
                if (hl.Hdr == null) return; string cur; Overlay.Hdrs.TryGetValue(hl.Name, out cur);
                if ((cur ?? hl.Hdr) == txHdr.Box.Text.Trim()) return;
                Overlay.SetHdr(hl.Name, txHdr.Box.Text, hl.Hdr);
            };
            txHdr.Box.Leave += hdrCommit;
            txHdr.Box.KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; hdrCommit(o, EventArgs.Empty); } };
            lvAv.ItemActivate += delegate { ToggleSel(); };
            lvAv.ItemDrag += delegate
            {
                List<string> ks = new List<string>(); foreach (ListViewItem it in lvAv.SelectedItems) ks.Add((string)it.Tag);
                if (ks.Count > 0) lvAv.DoDragDrop(new DataObject("buno.ovkey", string.Join("\n", ks.ToArray())), DragDropEffects.Copy);
            };
            lvAv.DragEnter += delegate(object o, DragEventArgs e) { e.Effect = e.Data.GetDataPresent("buno.ovkey") ? DragDropEffects.Move : DragDropEffects.None; };
            lvAv.DragDrop += delegate(object o, DragEventArgs e)
            {
                if (!e.Data.GetDataPresent("buno.ovkey")) return;
                foreach (string k in ((string)e.Data.GetData("buno.ovkey")).Split('\n')) Overlay.Items.Remove(k);   // soltar de volta na lista = remover
                Overlay.Commit();
            };
            lbSel.DrawItem += DrawSel;
            ContextMenuStrip cm = new ContextMenuStrip(); cmSel = cm; lbSel.SelectedIndexChanged += delegate { if (!building) SyncTools(); };
            ToolStripItem miCo = cm.Items.Add("Color...", null, delegate { PickColor(); });
            ToolStripItem miRe = cm.Items.Add("Rename...", null, delegate { RenameSel(); });
            ToolStripItem miAl = cm.Items.Add("Apply this color to all items", null, delegate
            {
                int i = SelIdx(); Color c; if (i < 0 || !(Overlay.Texto(Overlay.Items[i]) ? Overlay.NameColors : Overlay.Colors).TryGetValue(Overlay.Items[i], out c)) { MessageBox.Show(this, "First set a color for the selected item.", "In-game overlay"); return; }
                foreach (string k in Overlay.Items) if (!Overlay.Vazia(k)) Overlay.Colors[k] = c; Overlay.Commit();
            });
            cm.Items.Add("Reset color, name and size", null, delegate { ResetSel(); });
            ToolStripMenuItem miGr = new ToolStripMenuItem("Graph");
            miGr.Click += delegate { ToggleGraph(); };
            cm.Items.Add(miGr);
            cm.Items.Add("Add text line below...", null, delegate { AddText(); });
            cm.Items.Add("Add blank line below", null, delegate { AddBlank(); });
            cm.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem miUs = new ToolStripMenuItem("Unit of measure"), miUsAll = new ToolStripMenuItem("Unit of measure (all of this type)");
            cm.Items.Add(miUs); cm.Items.Add(miUsAll);
            cm.Opening += delegate
            {
                SyncTools(); miCo.Enabled = tCol.Enabled; miRe.Enabled = tRen.Enabled; miGr.Enabled = tGr.Enabled; miGr.Checked = tGr.Checked;   // iguais aos botoes de cima da lista
                miAl.Enabled = tRen.Enabled;
                List<Sn> us = new List<Sn>(); foreach (string uk in SelKeys()) { Sn x = Overlay.Find(uk); if (x != null) us.Add(x); }   // todos os marcados
                Sn.FillUnitMenu(miUs, us, false, delegate { Overlay.Commit(); }); Sn.FillUnitMenu(miUsAll, us, true, delegate { Overlay.Commit(); });
            };
            cm.Items.Add(new ToolStripSeparator());
            cm.Items.Add("Remove from overlay", null, delegate { RemSel(); });
            lbSel.MouseDown += delegate(object o, MouseEventArgs e)
            {
                downIdx = lbSel.IndexFromPoint(e.Location); downPt = e.Location;
                if (e.Button == MouseButtons.Right && downIdx >= 0) { if (!lbSel.GetSelected(downIdx)) { lbSel.ClearSelected(); lbSel.SelectedIndex = downIdx; } cm.Show(lbSel, e.Location); downIdx = -1; }
            };
            lbSel.MouseMove += delegate(object o, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left || downIdx < 0 || downIdx >= Overlay.Items.Count) return;
                if (Math.Abs(e.X - downPt.X) + Math.Abs(e.Y - downPt.Y) < 6) return;
                int d = downIdx; downIdx = -1; lbSel.Pend = -1;
                if (!lbSel.GetSelected(d)) { lbSel.ClearSelected(); lbSel.SelectedIndex = d; }
                lbSel.DoDragDrop(new DataObject("buno.ovkey", string.Join("\n", SelKeys().ToArray())), DragDropEffects.Move | DragDropEffects.Copy);
                dropIdx = -1; lbSel.Invalidate();
            };
            lbSel.DragEnter += delegate(object o, DragEventArgs e) { e.Effect = e.Data.GetDataPresent("buno.ovkey") ? DragDropEffects.Move : DragDropEffects.None; };
            lbSel.DragOver += delegate(object o, DragEventArgs e)
            {
                if (!e.Data.GetDataPresent("buno.ovkey")) return;
                e.Effect = (e.AllowedEffect & DragDropEffects.Move) != 0 ? DragDropEffects.Move : DragDropEffects.Copy;
                Point dp = lbSel.PointToClient(new Point(e.X, e.Y));
                if ((DateTime.UtcNow - lastScr).TotalMilliseconds > 70) { lastScr = DateTime.UtcNow; if (dp.Y < 18 && lbSel.TopIndex > 0) lbSel.TopIndex--; else if (dp.Y > lbSel.ClientSize.Height - 18) lbSel.TopIndex++; }
                dropIdx = DropIndex(dp); lbSel.Invalidate();
            };
            lbSel.DragLeave += delegate { dropIdx = -1; lbSel.Invalidate(); };
            lbSel.DragDrop += delegate(object o, DragEventArgs e)
            {
                if (!e.Data.GetDataPresent("buno.ovkey")) return;
                int to = DropIndex(lbSel.PointToClient(new Point(e.X, e.Y))); dropIdx = -1;
                foreach (string k in ((string)e.Data.GetData("buno.ovkey")).Split('\n'))
                {
                    if (k.Length == 0) continue;
                    int old = Overlay.Items.IndexOf(k);
                    if (old >= 0) { Overlay.Items.RemoveAt(old); if (old < to) to--; }
                    to = Math.Max(0, Math.Min(Overlay.Items.Count, to));
                    Overlay.Items.Insert(to, k); to++;
                }
                Overlay.Commit();
            };
            lbSel.KeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Delete) { RemSel(); e.Handled = true; }
                else if (e.KeyCode == Keys.F2) { RenameSel(); e.Handled = true; }
                else if (e.Control && e.KeyCode == Keys.A) { for (int i = 0; i < lbSel.Items.Count; i++) lbSel.SetSelected(i, true); e.Handled = true; e.SuppressKeyPress = true; }
                else if (e.Control && (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down)) { MoveSel(e.KeyCode == Keys.Up ? -1 : 1); e.Handled = true; e.SuppressKeyPress = true; }   // v1.59: Ctrl+Cima/Baixo muda a ordem
            };
            lbSel.DoubleClick += delegate { PickColor(); };

            tGr.CheckedChanged += delegate { if (!building) ToggleGraph(); };
            tSz.SelectedIndexChanged += delegate { if (!building && tSz.SelectedIndex >= 0) SetLineSize(LineSz[tSz.SelectedIndex]); };
            Overlay.StateChanged += OnState;
            FormClosed += delegate { Overlay.StateChanged -= OnState; if (Overlay.Preview) Overlay.SetPreview(false, null); tm.Stop(); Overlay.PauseKey(false); if (Overlay.Editing) Overlay.SetEditing(false, null); };
            tm.Interval = 1000; tm.Tick += delegate { RefreshValues(); }; tm.Start();
            OnState();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (capturing)
            {
                Keys code = keyData & Keys.KeyCode;
                if (code == Keys.ControlKey || code == Keys.ShiftKey || code == Keys.Menu) return true;   // so modificadores: espera a tecla
                capturing = false; Overlay.PauseKey(false);
                if (code == Keys.Escape) { }
                else if (code == Keys.Delete || code == Keys.Back) { Overlay.KeyVk = 0; Overlay.KeyMods = 0; }
                else
                {
                    // v1.71: uma letra sozinha deixaria de funcionar em todo o Windows (o atalho e global): mesma regra do atalho de limpar a memoria
                    if ((keyData & (Keys.Control | Keys.Shift | Keys.Alt)) == 0 && !(code >= Keys.F1 && code <= Keys.F24)) { KeyMsg("Use Ctrl, Shift or Alt + key"); return true; }
                    Overlay.KeyVk = (int)code;
                    Overlay.KeyMods = ((keyData & Keys.Control) != 0 ? 1 : 0) | ((keyData & Keys.Shift) != 0 ? 2 : 0) | ((keyData & Keys.Alt) != 0 ? 4 : 0);
                }
                Overlay.Commit();
                return true;
            }
            if (keyData == (Keys.Control | Keys.Z) || keyData == (Keys.Control | Keys.Y) || keyData == (Keys.Control | Keys.Shift | Keys.Z))
            {
                if (!(ActiveControl is TextBoxBase) && !(ActiveControl is XpText))   // em caixas de texto, Ctrl+Z continua desfazendo o texto
                {
                    if (keyData == (Keys.Control | Keys.Z)) Overlay.Undo(); else Overlay.Redo();
                    return true;
                }
            }
            if (keyData == Keys.Escape)
            {
                ComboBox open = ActiveControl as ComboBox;
                if (txSearch.Box.Focused && txSearch.Text.Length > 0) { txSearch.Text = ""; return true; }   // v1.75: na busca, o 1o Esc limpa
                if (open == null || !open.DroppedDown) { Close(); return true; }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        string keyNote;   // aviso no lugar do atalho, por alguns segundos
        void KeyLabel() { if (btnKey != null) btnKey.Text = capturing ? "Press the shortcut..." : keyNote ?? "Show/hide: " + Overlay.KeyName() + (Overlay.KeyOk ? "" : " (in use!)"); }
        void KeyMsg(string t)
        {
            keyNote = t; KeyLabel();
            Timer tk = new Timer(); tk.Interval = 2500;
            tk.Tick += delegate { tk.Stop(); tk.Dispose(); if (!IsDisposed && keyNote == t) { keyNote = null; KeyLabel(); } };
            tk.Start();
        }

        void DoExport()
        {
            using (SaveFileDialog sd = new SaveFileDialog())
            {
                sd.Filter = "Overlay settings (*.bto)|*.bto|All files|*.*"; try { sd.InitialDirectory = Instalacao.Dados; } catch (Exception) { } sd.FileName = "BunoTunner-overlay.bto"; sd.Title = "Export overlay settings";   // v1.60: abre na pasta Dados
                if (sd.ShowDialog(this) != DialogResult.OK) return;
                try { File.WriteAllText(sd.FileName, Overlay.Export(), new UTF8Encoding(false)); MessageBox.Show(this, "Settings exported.", "In-game overlay"); }
                catch (Exception ex) { MessageBox.Show(this, "Could not save: " + ex.Message, "In-game overlay"); }
            }
        }
        void DoImport()
        {
            using (OpenFileDialog od = new OpenFileDialog())
            {
                od.Filter = "Overlay settings (*.bto)|*.bto|All files|*.*"; try { od.InitialDirectory = Instalacao.Dados; } catch (Exception) { } od.Title = "Import overlay settings";   // v1.60: abre na pasta Dados
                if (od.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    FileInfo fi = new FileInfo(od.FileName);
                    if (fi.Length > 1024 * 1024) { MessageBox.Show(this, "File too large to be an overlay configuration.", "In-game overlay"); return; }
                    int n = Overlay.Import(File.ReadAllText(od.FileName));
                    if (n == 0) MessageBox.Show(this, "This file does not contain a valid overlay configuration.", "In-game overlay");
                    else
                    {
                        building = true;
                        cbSize.SelectedIndex = Math.Max(0, Array.IndexOf(Sizes, Overlay.Scale)); cbOp.SelectedIndex = Math.Max(0, Array.IndexOf(Ops, Overlay.Opac)); cbMode.SelectedIndex = Overlay.Mode; cbLay.SelectedIndex = Overlay.Layout;
                        chkCompact.Checked = Overlay.Compact; chkColName.Checked = Overlay.ColName; SyncLook();
                        cbHot.SelectedIndex = Overlay.HotTemp <= 0 ? 0 : Math.Max(1, Math.Min(cbHot.Items.Count - 1, (Overlay.HotTemp - 70) / 5 + 1));
                        building = false;
                        KeyLabel();
                        MessageBox.Show(this, "Settings imported. Press Ctrl+Z to go back to the previous ones.", "In-game overlay");
                    }
                }
                catch (Exception ex) { MessageBox.Show(this, "Could not read the file: " + ex.Message, "In-game overlay"); }
            }
        }

        // ---- ferramentas do item selecionado ----
        int SelIdx() { int i = lbSel.SelectedIndex; return i >= 0 && i < Overlay.Items.Count ? i : -1; }
        bool NeedSel() { if (SelIdx() >= 0) return true; MessageBox.Show(this, "First select an item in the right-hand list (Order in overlay).", "In-game overlay"); return false; }
        void SyncLook()
        {
            int i = cbFont.Items.IndexOf(Overlay.FontName); cbFont.SelectedIndex = i >= 0 ? i : cbFont.Items.IndexOf("Segoe UI");
            chkBold.Checked = Overlay.BoldVal; chkOut.Checked = Overlay.Outline; chkValBox.Checked = Overlay.ValBox;
            OverlayForm.LD hd = OverlayForm.Layouts[Math.Max(0, Math.Min(OverlayForm.Layouts.Length - 1, Overlay.Layout))];
            txHdr.Enabled = hd.Hdr != null;
            if (!txHdr.Box.Focused) txHdr.Box.Text = OverlayForm.HdrOf(hd) ?? "";
        }
        void PickColor()
        {
            if (!NeedSel()) return;
            bool soTx = true, soVz = true; foreach (string x in SelKeys()) { if (!Overlay.Vazia(x)) { soVz = false; if (!Overlay.Texto(x)) soTx = false; } }
            if (soVz) return;
            int ch = soTx ? 2 : ChoiceForm.Ask(this, "Color", "Which color do you want to change?", new string[] { "Name color", "Value color", "All" });
            if (ch < 0) return;
            string k = Overlay.Items[SelIdx()]; Color cur; bool hasCur = ch == 0 || soTx ? Overlay.NameColors.TryGetValue(k, out cur) : Overlay.Colors.TryGetValue(k, out cur);
            if (!hasCur) cur = ch == 0 ? Color.FromArgb(165, 171, 184) : Color.FromArgb(240, 242, 246);
            using (ColorDialog cd = new ColorDialog())
            {
                cd.FullOpen = true; cd.AnyColor = true; cd.Color = cur;
                if (cd.ShowDialog(this) != DialogResult.OK) return;
                foreach (int i in lbSel.SelectedIndices) if (i < Overlay.Items.Count)
                {
                    string ik = Overlay.Items[i];
                    if (ch == 0 || ch == 2) Overlay.NameColors[ik] = cd.Color;
                    if (ch == 1 || ch == 2) Overlay.Colors[ik] = cd.Color;
                }
                Overlay.Commit();
            }
        }
        static bool PodeGraf(string k) { return !Overlay.Texto(k) && !Overlay.Vazia(k); }
        // a previa fica por cima de tudo: se cobrir este menu, ele vai para o lado (quando cabe na tela)
        void SaiDaFrente()
        {
            Rectangle o = Overlay.Area(); if (o.IsEmpty || !o.IntersectsWith(Bounds)) return;
            Rectangle w = Screen.FromControl(this).WorkingArea;
            if (o.Right + 8 + Width <= w.Right) Left = o.Right + 8;
            else if (o.Left - 8 - Width >= w.Left) Left = o.Left - 8 - Width;
        }
        void ToggleGraph()
        {
            if (!NeedSel()) return;
            string k0 = SelKeys().Find(PodeGraf); if (k0 == null) return; bool on = !Overlay.Graphs.Contains(k0);
            foreach (int i in lbSel.SelectedIndices) if (i < Overlay.Items.Count) { string ik = Overlay.Items[i]; if (on) { if (!Overlay.Texto(ik) && !Overlay.Vazia(ik)) Overlay.Graphs.Add(ik); } else Overlay.Graphs.Remove(ik); }
            Overlay.Commit();
        }
        void RenameSel()
        {
            if (!NeedSel()) return;
            if (SelKeys().Count > 1) return;   // um nome por vez (o botao tambem fica apagado)
            string k = Overlay.Items[SelIdx()]; if (Overlay.Vazia(k)) return; string cur; if (!Overlay.Names.TryGetValue(k, out cur)) cur = Overlay.LabelOf(k);
            string n = OvTextoForm.Ask(this, "Rename", Overlay.Texto(k) ? "Text shown in the overlay:" : "Name shown in the overlay (leave empty to restore the original):", cur, k);
            if (n == null || n == cur) return;
            if (n.Length == 0 && Overlay.Texto(k)) return;   // linha de texto sem texto: fica como estava (virava "Text")
            Overlay.SetName(k, n == Overlay.LabelOf(k) ? "" : n);
        }
        void ResetSel()
        {
            if (!NeedSel()) return;
            foreach (int i in lbSel.SelectedIndices) if (i < Overlay.Items.Count) { Overlay.Colors.Remove(Overlay.Items[i]); Overlay.NameColors.Remove(Overlay.Items[i]); Overlay.Sizes.Remove(Overlay.Items[i]); if (!Overlay.Texto(Overlay.Items[i])) Overlay.Names.Remove(Overlay.Items[i]); }
            Overlay.Commit();
        }
        void MoveSel(int d)
        {
            List<int> ix = new List<int>(); foreach (int i in lbSel.SelectedIndices) ix.Add(i); if (ix.Count == 0) { NeedSel(); return; }
            if (d < 0 ? ix[0] == 0 : ix[ix.Count - 1] >= Overlay.Items.Count - 1) return;
            selNew = SelKeys(); if (d > 0) ix.Reverse();
            foreach (int i in ix) { string k = Overlay.Items[i]; Overlay.Items.RemoveAt(i); Overlay.Items.Insert(i + d, k); }
            Overlay.Commit();
        }

        static ComboBox Combo(Control p, int x, int y, int w)
        {
            ComboBox c = new ComboBox(); c.DropDownStyle = ComboBoxStyle.DropDownList; c.SetBounds(x, y, w, 24); c.Font = Xp.Ui; p.Controls.Add(c); return c;
        }
        int DropIndex(Point p)
        {
            int i = lbSel.IndexFromPoint(p);
            if (i < 0) return Overlay.Items.Count;
            Rectangle r = lbSel.GetItemRectangle(i);
            return p.Y > r.Top + r.Height / 2 ? i + 1 : i;
        }
        void OnState()
        {
            if (IsDisposed) return;
            btnEdit.Text = Overlay.Editing ? "Finish editing" : "Edit on screen";
            KeyLabel();
            building = true;
            int si = Array.IndexOf(Sizes, Overlay.Scale), oi = Array.IndexOf(Ops, Overlay.Opac);
            if (si >= 0) cbSize.SelectedIndex = si; if (oi >= 0) cbOp.SelectedIndex = oi;
            cbMode.SelectedIndex = Overlay.Mode; cbLay.SelectedIndex = Overlay.Layout; chkCompact.Checked = Overlay.Compact; chkColName.Checked = Overlay.ColName; SyncLook();
            cbHot.SelectedIndex = Overlay.HotTemp <= 0 ? 0 : Math.Max(1, Math.Min(cbHot.Items.Count - 1, (Overlay.HotTemp - 70) / 5 + 1));
            building = false;
            FillSel(); FillAvailMarks(); SyncTools();
        }
        void FillSel()
        {
            int top = lbSel.TopIndex, selI = lbSel.SelectedIndex; HashSet<string> ks = new HashSet<string>(); bool nova = selNew != null;
            if (nova) foreach (string k in selNew) ks.Add(k); else foreach (object x in lbSel.SelectedItems) ks.Add((string)x);
            selNew = null; bool ob = building; building = true; int f = -1;
            lbSel.BeginUpdate(); lbSel.Items.Clear();
            foreach (string k in Overlay.Items) lbSel.Items.Add(k);
            for (int i = 0; i < lbSel.Items.Count; i++) if (ks.Contains((string)lbSel.Items[i])) { lbSel.SetSelected(i, true); f = i; }
            if (f < 0 && selI >= 0 && lbSel.Items.Count > 0) lbSel.SelectedIndex = Math.Min(selI, lbSel.Items.Count - 1);
            if (top >= 0 && top < lbSel.Items.Count) lbSel.TopIndex = top;
            int vis = Math.Max(1, lbSel.ClientSize.Height / lbSel.ItemHeight); if (nova && f >= 0 && (f < lbSel.TopIndex || f >= lbSel.TopIndex + vis)) lbSel.TopIndex = Math.Max(0, f - vis + 2);
            lbSel.EndUpdate(); building = ob;
        }
        List<string> selNew; DateTime lastScr = DateTime.MinValue;
        static readonly int[] LineSz = { 40, 50, 60, 70, 80, 90, 100, 110, 125, 150, 175, 200 };
        List<string> SelKeys() { List<string> l = new List<string>(); foreach (int i in lbSel.SelectedIndices) if (i < Overlay.Items.Count) l.Add(Overlay.Items[i]); return l; }
        void SyncTools()
        {
            if (tSz == null) return; List<string> k = SelKeys(); bool any = k.Count > 0, val = false, nome = false; foreach (string x in k) { if (!x.StartsWith("@GAP")) nome = true; if (!x.StartsWith("@")|| x.StartsWith("@F") || x.StartsWith("@L")) val = true; }
            bool ob = building; building = true;
            tCol.Enabled = nome; tRen.Enabled = nome && k.Count == 1; tGr.Enabled = val; tSz.Enabled = any; tMore.Enabled = any;
            tUp.Enabled = any && lbSel.SelectedIndices[0] > 0; tDn.Enabled = any && lbSel.SelectedIndices[k.Count - 1] < Overlay.Items.Count - 1;
            string kg = k.Find(PodeGraf); tGr.Checked = kg != null && Overlay.Graphs.Contains(kg);
            int z; if (!any || !Overlay.Sizes.TryGetValue(k[0], out z)) z = 100; tSz.SelectedIndex = Array.IndexOf(LineSz, z);
            btnUndo.Enabled = Overlay.CanUndo; btnRedo.Enabled = Overlay.CanRedo;
            building = ob;
        }
        void InsertNew(string key) { int i = lbSel.SelectedIndices.Count > 0 ? lbSel.SelectedIndices[lbSel.SelectedIndices.Count - 1] + 1 : Overlay.Items.Count; Overlay.Items.Insert(Math.Min(i, Overlay.Items.Count), key); selNew = new List<string>(); selNew.Add(key); }
        void AddBlank() { InsertNew(Overlay.NovaChave("@GAP")); Overlay.Commit(); lbSel.Focus(); }
        void SetLineSize(int z) { foreach (string k in SelKeys()) if (z == 100) Overlay.Sizes.Remove(k); else Overlay.Sizes[k] = z; Overlay.Commit(); }
        void DrawSel(object o, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= lbSel.Items.Count) return;
            Graphics g = e.Graphics; bool sel = (e.State & DrawItemState.Selected) != 0;
            using (SolidBrush b = new SolidBrush(sel ? Xp.Sel : Xp.EditBg)) g.FillRectangle(b, e.Bounds);
            Color fg = sel ? Xp.Hi : Xp.Text;
            using (SolidBrush gb = new SolidBrush(sel ? Xp.Hi : Xp.Dim))
                for (int k = 0; k < 3; k++) g.FillRectangle(gb, e.Bounds.Left + 6, e.Bounds.Top + 7 + k * 4, 10, 2);
            string key = (string)lbSel.Items[e.Index];
            bool special = key.StartsWith("@"), sp0 = key.StartsWith("@GAP"), txt = key.StartsWith("@TXT"); int lz; bool hz = Overlay.Sizes.TryGetValue(key, out lz);
            if (sp0)
            {
                TextRenderer.DrawText(g, "Blank line", Xp.Ui, new Rectangle(e.Bounds.Left + 40, e.Bounds.Top, 90, e.Bounds.Height), sel ? Xp.Hi : Xp.Dim, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                using (Pen dp = new Pen(sel ? Xp.Hi : Xp.Dim)) { dp.DashStyle = DashStyle.Dash; g.DrawLine(dp, e.Bounds.Left + 126, e.Bounds.Top + 12, e.Bounds.Right - 50, e.Bounds.Top + 12); }
            }
            Sn s = special ? null : Overlay.Find(key);
            string val = special ? "" : (s != null ? Overlay.ValueOf(s) : "-");
            Color sw; bool has = (txt ? Overlay.NameColors : Overlay.Colors).TryGetValue(key, out sw); if (!has) sw = Color.FromArgb(240, 242, 246);
            Rectangle swr = new Rectangle(e.Bounds.Left + 22, e.Bounds.Top + 6, 12, 12);
            if (!sp0) { using (SolidBrush sb = new SolidBrush(sw)) g.FillRectangle(sb, swr);
            using (Pen sp = new Pen(has ? fg : Xp.Dim)) g.DrawRectangle(sp, swr); }
            string nm; string shown = Overlay.LabelOf(key); if (Overlay.Names.TryGetValue(key, out nm)) shown = nm + "  (" + shown + ")";
            Rectangle tr = new Rectangle(e.Bounds.Left + 40, e.Bounds.Top, e.Bounds.Width - 190, e.Bounds.Height);
            if (hz) TextRenderer.DrawText(g, lz + "%", Xp.Ui, new Rectangle(e.Bounds.Right - 46, e.Bounds.Top, 40, e.Bounds.Height), sel ? Xp.Hi : Xp.Dim, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            if (Overlay.Graphs.Contains(key)) using (Pen gp = new Pen(sel ? Xp.Hi : Xp.Good, 1.5f)) { int gx = e.Bounds.Right - 146, gy = e.Bounds.Top; g.DrawLines(gp, new Point[] { new Point(gx, gy + 16), new Point(gx + 5, gy + 9), new Point(gx + 9, gy + 13), new Point(gx + 15, gy + 6) }); }
            if (!sp0) TextRenderer.DrawText(g, shown, Xp.Ui, tr, fg, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, val, Xp.UiBold, new Rectangle(e.Bounds.Right - 126, e.Bounds.Top, 80, e.Bounds.Height), sel ? Xp.Hi : Xp.Dim, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            if (dropIdx >= 0 && (dropIdx == e.Index || (dropIdx == lbSel.Items.Count && e.Index == lbSel.Items.Count - 1)))
                using (Pen p = new Pen(Xp.Bad, 2f)) { int yy = dropIdx == e.Index ? e.Bounds.Top + 1 : e.Bounds.Bottom - 2; g.DrawLine(p, e.Bounds.Left, yy, e.Bounds.Right, yy); }
        }

        void FillAvail()
        {
            string q = txSearch.Text.Trim().ToLowerInvariant();
            string grp = cbGrp.SelectedIndex > 0 ? (string)cbGrp.SelectedItem : null;
            lvAv.BeginUpdate(); lvAv.Items.Clear();
            foreach (string[] sp in Overlay.Specials)
            {
                string sl = sp[1];
                if (grp != null && grp != "Game") continue;
                if (q.Length > 0 && (sl + " fps api frames").ToLowerInvariant().IndexOf(q) < 0) continue;
                ListViewItem f = new ListViewItem(sl); f.SubItems.Add("Game"); f.SubItems.Add(""); f.Tag = sp[0];
                lvAv.Items.Add(f);
            }
            foreach (Sn s in SensorHub.AllSensors.ToArray())
            {
                if (s.Type == "Temperature" && !s.IsRealTemp) continue;
                if (!s.Seen && !s.Last.HasValue) continue;
                if (grp != null && s.Area != grp) continue;
                string lab = Overlay.LabelOf(s);
                if (q.Length > 0 && (lab + " " + s.Group + " " + s.Type).ToLowerInvariant().IndexOf(q) < 0) continue;
                ListViewItem it = new ListViewItem(lab); it.SubItems.Add(s.Area); it.SubItems.Add(Overlay.ValueOf(s)); it.Tag = Overlay.OvKey(s);
                lvAv.Items.Add(it);
            }
            lvAv.EndUpdate();
            FillAvailMarks();
            if (cbGrp.Items.Count <= 1 || cbGrp.Tag == null || (int)cbGrp.Tag != SensorHub.AllSensors.Count)
            {
                List<string> areas = new List<string>(); areas.Add("Game");
                foreach (Sn s in SensorHub.AllSensors.ToArray()) if (s.Area != null && !areas.Contains(s.Area)) areas.Add(s.Area);
                string cur = cbGrp.SelectedIndex > 0 ? (string)cbGrp.SelectedItem : null;
                building = true; cbGrp.Items.Clear(); cbGrp.Items.Add("All groups");
                foreach (string a in areas) cbGrp.Items.Add(a);
                cbGrp.SelectedIndex = cur != null && cbGrp.Items.Contains(cur) ? cbGrp.Items.IndexOf(cur) : 0;
                cbGrp.Tag = SensorHub.AllSensors.Count; building = false;
            }
        }
        void FillAvailMarks()
        {
            foreach (ListViewItem it in lvAv.Items)
            {
                bool inUse = Overlay.Items.Contains((string)it.Tag);
                it.ForeColor = inUse ? Xp.Good : Xp.Text; it.Font = inUse ? Xp.UiBold : Xp.Ui;
            }
        }
        int avN = -1;
        void RefreshValues()
        {
            lbSel.Invalidate();
            // v1.75: discos, pentes etc. aparecem uns segundos depois da abertura: entram na lista sozinhos (a selecao continua)
            int nv = 0; foreach (Sn x in SensorHub.AllSensors.ToArray()) if (x.Seen || x.Last.HasValue) nv++;
            if (nv != avN)
            {
                bool prim = avN < 0; avN = nv;
                if (!prim)
                {
                    HashSet<string> ks = new HashSet<string>(); foreach (ListViewItem it in lvAv.SelectedItems) ks.Add((string)it.Tag);
                    int top = 0; try { if (lvAv.TopItem != null) top = lvAv.TopItem.Index; } catch (Exception) { }
                    FillAvail();
                    foreach (ListViewItem it in lvAv.Items) if (ks.Contains((string)it.Tag)) it.Selected = true;
                    try { if (top > 0 && top < lvAv.Items.Count) lvAv.TopItem = lvAv.Items[top]; } catch (Exception) { }
                }
            }
            foreach (ListViewItem it in lvAv.Items)
            {
                string k = (string)it.Tag; if (k.StartsWith("@")) continue;
                Sn s = Overlay.Find(k); if (s != null && it.SubItems.Count > 2) it.SubItems[2].Text = Overlay.ValueOf(s);
            }
        }
        void AddText()
        {
            string t = OvTextoForm.Ask(this, "Text line", "Text shown in the overlay:", "", "@TXT0");
            t = Util.SemSep(t).Trim();   // v1.66: mesma limpeza do nome do sensor ("~|~" no texto cortava a linha ao reabrir)
            if (t.Length == 0) return;
            string key = Overlay.NovaChave("@TXT"); InsertNew(key); Overlay.Names[key] = t; Overlay.Commit(); lbSel.Focus();
        }
        void AddSel()
        {
            List<string> nv = new List<string>();
            foreach (ListViewItem it in lvAv.SelectedItems) { string k = (string)it.Tag; if (!Overlay.Items.Contains(k)) { Overlay.Items.Add(k); nv.Add(k); } }
            if (nv.Count > 0) selNew = nv;   // v1.75: o que entrou fica marcado e a vista
            Overlay.Commit();
        }
        void ToggleSel()
        {
            foreach (ListViewItem it in lvAv.SelectedItems)
            {
                string k = (string)it.Tag;
                if (Overlay.Items.Contains(k)) Overlay.Items.Remove(k); else Overlay.Items.Add(k);
            }
            Overlay.Commit();
        }
        void RemSel()
        {
            List<string> rm = new List<string>();
            foreach (int i in lbSel.SelectedIndices) if (i < Overlay.Items.Count) rm.Add(Overlay.Items[i]);
            foreach (string k in rm) Overlay.Items.Remove(k);
            Overlay.Commit();
        }
    }
}
