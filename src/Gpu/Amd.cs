// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  AMD: ADL (Overdrive 6/8/N) e overclock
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
    // ---------- AMD: biblioteca ADL (atiadlxx.dll, instalada junto do driver Radeon) ----------
    static class Adl
    {
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibrary(string f);
        [DllImport("kernel32", CharSet = CharSet.Ansi, ExactSpelling = true)] static extern IntPtr GetProcAddress(IntPtr h, string n);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate IntPtr DAlloc(int size);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DCreate(DAlloc cb, int enumConnected, out IntPtr ctx);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DNum(IntPtr ctx, out int n);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DInfo(IntPtr ctx, IntPtr buf, int size);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DCaps(IntPtr ctx, int ad, out int supported, out int enabled, out int version);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DPtr(IntPtr ctx, int ad, IntPtr p);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DPtr2(IntPtr ctx, int ad, IntPtr p, IntPtr q);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DNone(IntPtr ctx, int ad);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DInitX2(IntPtr ctx, int ad, out int caps, out int n, out IntPtr list);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DCurX2(IntPtr ctx, int ad, out int n, out IntPtr list);

        static DAlloc alloc = delegate(int size) { return Marshal.AllocCoTaskMem(size); };
        static bool tried, ok;
        static IntPtr ctx;
        static DNum fNum; static DInfo fInfo; static DCaps fCaps;
        static DPtr fInitGet, fCurGet; static DPtr2 fSet;
        static DPtr fFanGet6, fFanSet6; static DNone fFanReset6;
        static DInitX2 fInitX2; static DCurX2 fCurX2;
        static DPtr fOdnCaps, fOdnSysGet, fOdnSysSet, fOdnMemGet, fOdnMemSet, fOdnPowGet, fOdnPowSet;
        public static string Error = "";
        const int INFO_SIZE_DEFAULT = 1572;

        public class Ad { public int Index, Bus, Vendor, Od; public string Name = ""; }
        public static List<Ad> Adapters = new List<Ad>();
        static HashSet<int> usedAd = new HashSet<int>();

        static T Fn<T>(IntPtr lib, string name) where T : class
        {
            IntPtr p = GetProcAddress(lib, name);
            return p == IntPtr.Zero ? null : (Marshal.GetDelegateForFunctionPointer(p, typeof(T)) as T);
        }

        static bool Init()
        {
            if (tried) return ok;
            tried = true;
            try
            {
                // v1.66: pelo caminho completo do System32 (so o nome deixava o Windows procurar primeiro na pasta do .exe)
                IntPtr lib = LoadLibrary(SysDll.Caminho("atiadlxx.dll"));
                if (lib == IntPtr.Zero) lib = LoadLibrary(SysDll.Caminho("atiadlxy.dll"));
                if (lib == IntPtr.Zero) { Error = "atiadlxx.dll not found (install the Radeon/Adrenalin driver)"; return false; }
                DCreate create = Fn<DCreate>(lib, "ADL2_Main_Control_Create");
                fNum = Fn<DNum>(lib, "ADL2_Adapter_NumberOfAdapters_Get");
                fInfo = Fn<DInfo>(lib, "ADL2_Adapter_AdapterInfo_Get");
                fCaps = Fn<DCaps>(lib, "ADL2_Overdrive_Caps");
                fInitGet = Fn<DPtr>(lib, "ADL2_Overdrive8_Init_Setting_Get");
                fCurGet = Fn<DPtr>(lib, "ADL2_Overdrive8_Current_Setting_Get");
                fSet = Fn<DPtr2>(lib, "ADL2_Overdrive8_Setting_Set");
                fFanGet6 = Fn<DPtr>(lib, "ADL2_Overdrive6_FanSpeed_Get");
                fFanSet6 = Fn<DPtr>(lib, "ADL2_Overdrive6_FanSpeed_Set");
                fFanReset6 = Fn<DNone>(lib, "ADL2_Overdrive6_FanSpeed_Reset");
                // Overdrive8 "X2" (drivers novos, RX 6000/7000/9000: lista de tamanho variavel alocada pelo proprio ADL)
                fInitX2 = Fn<DInitX2>(lib, "ADL2_Overdrive8_Init_SettingX2_Get");
                fCurX2 = Fn<DCurX2>(lib, "ADL2_Overdrive8_Current_SettingX2_Get");
                // OverdriveN (Polaris RX 400/500 e Vega)
                fOdnCaps = Fn<DPtr>(lib, "ADL2_OverdriveN_Capabilities_Get");
                fOdnSysGet = Fn<DPtr>(lib, "ADL2_OverdriveN_SystemClocks_Get"); fOdnSysSet = Fn<DPtr>(lib, "ADL2_OverdriveN_SystemClocks_Set");
                fOdnMemGet = Fn<DPtr>(lib, "ADL2_OverdriveN_MemoryClocks_Get"); fOdnMemSet = Fn<DPtr>(lib, "ADL2_OverdriveN_MemoryClocks_Set");
                fOdnPowGet = Fn<DPtr>(lib, "ADL2_OverdriveN_PowerLimit_Get"); fOdnPowSet = Fn<DPtr>(lib, "ADL2_OverdriveN_PowerLimit_Set");
                if (create == null || fNum == null || fInfo == null) { Error = "ADL incomplete"; return false; }
                int r = create(alloc, 0, out ctx);   // 0 = tambem adaptadores sem monitor ligado
                if (r != 0 || ctx == IntPtr.Zero) { ctx = IntPtr.Zero; r = create(alloc, 1, out ctx); }
                if (r != 0 || ctx == IntPtr.Zero) { Error = "ADL2_Main_Control_Create error " + r; return false; }
                int n;
                if (fNum(ctx, out n) != 0 || n <= 0) { Error = "no ADL adapter"; return false; }
                int stride = INFO_SIZE_DEFAULT;
                StringBuilder seen = new StringBuilder();
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    int total = n * stride + 8192;
                    IntPtr buf = Marshal.AllocHGlobal(total);
                    try
                    {
                        for (int i = 0; i + 8 <= total; i += 8) Marshal.WriteInt64(buf, i, 0);
                        int ir = fInfo(ctx, buf, n * stride);
                        if (ir != 0) { Error = "AdapterInfo_Get failed (" + ir + ")"; return false; }
                        int sz = Marshal.ReadInt32(buf, 0);   // iSize da propria estrutura
                        if (attempt == 0 && sz >= 1000 && sz <= 4000 && sz != stride) { stride = sz; continue; }
                        HashSet<int> seenBus = new HashSet<int>();
                        for (int i = 0; i < n; i++)
                        {
                            int bo = i * stride;
                            Ad a = new Ad();
                            a.Index = Marshal.ReadInt32(buf, bo + 4);
                            a.Bus = Marshal.ReadInt32(buf, bo + 8 + 256);
                            a.Vendor = Marshal.ReadInt32(buf, bo + 8 + 256 + 12);
                            a.Name = Marshal.PtrToStringAnsi(new IntPtr(buf.ToInt64() + bo + 8 + 256 + 16));
                            if (a.Name == null) a.Name = "";
                            if (seen.Length < 300) seen.Append(" [" + a.Vendor.ToString("X") + " " + a.Name + "]");
                            bool amd = a.Vendor == 0x1002 || a.Name.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0 || a.Name.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0;
                            if (!amd) continue;
                            if (!seenBus.Add(a.Bus * 1000 + a.Index / 1000)) continue;
                            int sup, en, ver;
                            if (fCaps != null && fCaps(ctx, a.Index, out sup, out en, out ver) == 0) a.Od = sup != 0 ? ver : 0;
                            Adapters.Add(a);
                        }
                        break;
                    }
                    finally { Marshal.FreeHGlobal(buf); }
                }
                if (Adapters.Count == 0) Error = "no AMD adapter in ADL (" + n + " adapter(s):" + seen + ")";
                ok = Adapters.Count > 0;
            }
            catch (Exception ex) { Error = "ADL: " + ex.Message; ok = false; }
            return ok;
        }

        static string Norm(string s) { return Regex.Replace((s ?? "").ToLower().Replace("amd", "").Replace("radeon", "").Replace("(tm)", "").Replace("graphics", ""), "[^a-z0-9]", ""); }

        public static GpuOc Attach(Gpu g, out string why)
        {
            why = "";
            if (!Init()) { why = Error; return null; }
            Ad pick = null;
            string n = Norm(g.Name);
            foreach (Ad a in Adapters) if (!usedAd.Contains(a.Index) && Norm(a.Name) == n) { pick = a; break; }   // v1.76: o nome igual primeiro (a RX 6600 pegava a RX 6600 XT)
            if (pick == null) foreach (Ad a in Adapters)
            {
                // v1.75: "Radeon(TM) Graphics" (integrada) fica sem nome depois do Norm, e "contem vazio" e sempre verdade: a RX pegava a integrada
                string an = Norm(a.Name); if (usedAd.Contains(a.Index)) continue;
                if (n.Length == 0 ? an.Length == 0 : an.Length > 0 && (an.Contains(n) || n.Contains(an))) { pick = a; break; }
            }
            // nome nenhum bate: so uma do mesmo tipo (a integrada nao fica com o controle da dedicada, nem o contrario)
            if (pick == null) foreach (Ad a in Adapters) if (!usedAd.Contains(a.Index) && (Adapters.Count == 1 || (Norm(a.Name).Length == 0 || Gpu.AmdIntegrated(a.Name)) == g.Integrated)) { pick = a; break; }
            if (pick == null) { why = "AMD adapter not found in ADL"; return null; }
            usedAd.Add(pick.Index);
            AmdOc oc = new AmdOc(pick);
            oc.Refresh();
            return oc;
        }

        // ----- Overdrive8 (RDNA 1/2/3/4) -----
        public const int ID_GFX_MAX = 0, ID_UCLK_MAX = 8, ID_POWER = 9, ID_FAN_MIN = 10, ID_TEMP_MAX = 13, ID_FAN_ZERO = 15;
        const int BUF = 4096;

        public class Od8
        {
            public int Count, RawCount;
            public int[] Min = new int[64], Max = new int[64], Def = new int[64], Cur = new int[64];
        }

        public static string ReadOd8(Ad a, out Od8 o)
        {
            o = new Od8();
            if (fInitX2 != null && fCurX2 != null)
            {
                try
                {
                    int caps, n; IntPtr list;
                    if (fInitX2(ctx, a.Index, out caps, out n, out list) == 0 && list != IntPtr.Zero && n > 0)
                    {
                        // lista de ADLOD8SingleInitSetting { featureID, min, max, default } (16 bytes cada)
                        o.Count = Math.Min(n, 60);
                        for (int i = 0; i < o.Count; i++) { int b = i * 16; o.Min[i] = Marshal.ReadInt32(list, b + 4); o.Max[i] = Marshal.ReadInt32(list, b + 8); o.Def[i] = Marshal.ReadInt32(list, b + 12); o.Cur[i] = o.Def[i]; }
                        Marshal.FreeCoTaskMem(list);
                        int nc; IntPtr cl;
                        if (fCurX2(ctx, a.Index, out nc, out cl) == 0 && cl != IntPtr.Zero)
                        {
                            for (int i = 0; i < Math.Min(nc, o.Count); i++) o.Cur[i] = Marshal.ReadInt32(cl, i * 4);
                            Marshal.FreeCoTaskMem(cl);
                        }
                        o.RawCount = n;
                        return null;
                    }
                }
                catch (Exception) { }
                o = new Od8();
            }
            if (fInitGet == null || fCurGet == null) return "ADL without Overdrive8";
            IntPtr init = Marshal.AllocHGlobal(BUF), cur = Marshal.AllocHGlobal(BUF);
            try
            {
                int[] tryCounts = { 0, 40, 37, 36, 33, 48, 64 };
                int rc = -1, cnt = 0;
                foreach (int tc in tryCounts)
                {
                    for (int i = 0; i < BUF; i += 8) Marshal.WriteInt64(init, i, 0);
                    Marshal.WriteInt32(init, 0, tc);
                    rc = fInitGet(ctx, a.Index, init);
                    cnt = Marshal.ReadInt32(init, 0);
                    if (rc == 0 && cnt >= 10 && cnt <= 100) break;
                    rc = rc == 0 ? -2 : rc;
                }
                if (rc != 0) return "Overdrive8_Init_Setting_Get error " + rc;
                o.Count = Math.Min(cnt, 60); o.RawCount = cnt;
                for (int i = 0; i < BUF; i += 8) Marshal.WriteInt64(cur, i, 0);
                Marshal.WriteInt32(cur, 0, cnt);
                int rc2 = fCurGet(ctx, a.Index, cur);
                for (int i = 0; i < o.Count; i++)
                {
                    int b = 8 + i * 16;
                    o.Min[i] = Marshal.ReadInt32(init, b + 4); o.Max[i] = Marshal.ReadInt32(init, b + 8); o.Def[i] = Marshal.ReadInt32(init, b + 12);
                    o.Cur[i] = rc2 == 0 ? Marshal.ReadInt32(cur, 4 + i * 4) : o.Def[i];
                }
                return null;
            }
            catch (Exception ex) { return "ADL: " + ex.Message; }
            finally { Marshal.FreeHGlobal(init); Marshal.FreeHGlobal(cur); }
        }

        // altera varios ajustes de uma vez; sets = pares (id, valor)
        // ADLOD8SetSetting = { int count; ADLOD8SingleSetSetting { int value; int requested; int reset; } [count] }
        // todos os itens levam o valor atual; so os pedidos vao com requested = 1
        public static string SetOd8(Ad a, Od8 od, int[] ids, int[] vals)
        {
            if (fSet == null) return "ADL without Overdrive8_Setting_Set";
            IntPtr set = Marshal.AllocHGlobal(BUF), cur = Marshal.AllocHGlobal(BUF);
            try
            {
                int count = Math.Max(od.RawCount, od.Count);
                if (4 + count * 12 > BUF) count = (BUF - 4) / 12;
                for (int i = 0; i < BUF; i += 8) { Marshal.WriteInt64(set, i, 0); Marshal.WriteInt64(cur, i, 0); }
                Marshal.WriteInt32(set, 0, count);
                Marshal.WriteInt32(cur, 0, count);
                for (int i = 0; i < Math.Min(count, od.Count); i++) Marshal.WriteInt32(set, 4 + i * 12, od.Cur[i]);
                for (int i = 0; i < ids.Length; i++)
                {
                    if (ids[i] < 0 || ids[i] >= count) continue;
                    Marshal.WriteInt32(set, 4 + ids[i] * 12, vals[i]);
                    Marshal.WriteInt32(set, 4 + ids[i] * 12 + 4, 1);
                }
                int rc = fSet(ctx, a.Index, set, cur);
                return rc == 0 ? null : "Overdrive8_Setting_Set error " + rc;
            }
            catch (Exception ex) { return "ADL: " + ex.Message; }
            finally { Marshal.FreeHGlobal(set); Marshal.FreeHGlobal(cur); }
        }

        // ----- OverdriveN (Polaris / Vega): niveis de clock em unidades de 10 kHz -----
        // ADLODNCapabilities = { int maxLevels; ADLODNParameterRange engine, memory, vddc, power, powerTuneTemp, fanTemp, fanSpeed, minPerfClock } (range = mode,min,max,step,default)
        public class Odn { public int Levels; public int[] Eng = new int[5], MemR = new int[5], Pow = new int[5], Temp = new int[5]; }
        public static bool HasOdn { get { return fOdnCaps != null && fOdnSysGet != null && fOdnSysSet != null; } }
        public static string OdnCaps(Ad a, out Odn c)
        {
            c = new Odn();
            if (fOdnCaps == null) return "ADL without OverdriveN";
            IntPtr p = Marshal.AllocHGlobal(256);
            try
            {
                for (int i = 0; i < 256; i += 8) Marshal.WriteInt64(p, i, 0);
                int r = fOdnCaps(ctx, a.Index, p);
                if (r != 0) return "OverdriveN_Capabilities_Get error " + r;
                c.Levels = Marshal.ReadInt32(p, 0);
                for (int k = 0; k < 5; k++)
                {
                    c.Eng[k] = Marshal.ReadInt32(p, 4 + k * 4);
                    c.MemR[k] = Marshal.ReadInt32(p, 24 + k * 4);
                    c.Pow[k] = Marshal.ReadInt32(p, 64 + k * 4);
                    c.Temp[k] = Marshal.ReadInt32(p, 84 + k * 4);
                }
                return c.Levels > 0 && c.Levels <= 16 ? null : "OverdriveN without levels";
            }
            catch (Exception ex) { return "ADL: " + ex.Message; }
            finally { Marshal.FreeHGlobal(p); }
        }
        // ADLODNPerformanceLevels = { int iSize; int iMode; int iNumberOfPerformanceLevels; { int iClock; int iVddc; int iEnabled; } [n] }
        // mode: 0 atual, 1 padrao, 3 manual
        public static int[] OdnLevels(Ad a, bool mem, int levels, int mode, out string err)
        {
            err = null; DPtr f = mem ? fOdnMemGet : fOdnSysGet;
            if (f == null) { err = "ADL without OverdriveN"; return null; }
            int size = 12 + levels * 12; IntPtr p = Marshal.AllocHGlobal(size);
            try
            {
                for (int i = 0; i < size; i += 4) Marshal.WriteInt32(p, i, 0);
                Marshal.WriteInt32(p, 0, size); Marshal.WriteInt32(p, 4, mode); Marshal.WriteInt32(p, 8, levels);
                int r = f(ctx, a.Index, p);
                if (r != 0) { err = (mem ? "MemoryClocks_Get" : "SystemClocks_Get") + " error " + r; return null; }
                int n = Math.Min(levels, Marshal.ReadInt32(p, 8));
                int[] v = new int[n * 3];
                for (int i = 0; i < n * 3; i++) v[i] = Marshal.ReadInt32(p, 12 + i * 4);
                return v;
            }
            catch (Exception ex) { err = "ADL: " + ex.Message; return null; }
            finally { Marshal.FreeHGlobal(p); }
        }
        public static string OdnSetLevels(Ad a, bool mem, int[] v)
        {
            DPtr f = mem ? fOdnMemSet : fOdnSysSet;
            if (f == null) return "ADL without OverdriveN";
            int n = v.Length / 3, size = 12 + n * 12; IntPtr p = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.WriteInt32(p, 0, size); Marshal.WriteInt32(p, 4, 3); Marshal.WriteInt32(p, 8, n);
                for (int i = 0; i < v.Length; i++) Marshal.WriteInt32(p, 12 + i * 4, v[i]);
                int r = f(ctx, a.Index, p);
                return r == 0 ? null : (mem ? "MemoryClocks_Set" : "SystemClocks_Set") + " error " + r;
            }
            catch (Exception ex) { return "ADL: " + ex.Message; }
            finally { Marshal.FreeHGlobal(p); }
        }
        // ADLODNPowerLimitSetting = { int iMode; int iTDPLimit; int iMaxOperatingTemperature; }
        public static string OdnPower(Ad a, bool set, ref int tdp, ref int temp)
        {
            DPtr f = set ? fOdnPowSet : fOdnPowGet;
            if (f == null) return "ADL without OverdriveN";
            IntPtr p = Marshal.AllocHGlobal(12);
            try
            {
                Marshal.WriteInt32(p, 0, set ? 3 : 0); Marshal.WriteInt32(p, 4, tdp); Marshal.WriteInt32(p, 8, temp);
                int r = f(ctx, a.Index, p);
                if (r != 0) return "PowerLimit error " + r;
                if (!set) { tdp = Marshal.ReadInt32(p, 4); temp = Marshal.ReadInt32(p, 8); }
                return null;
            }
            catch (Exception ex) { return "ADL: " + ex.Message; }
            finally { Marshal.FreeHGlobal(p); }
        }

        // ----- Overdrive6 (ventoinha de placas GCN / Polaris) -----
        public static bool HasFan6 { get { return fFanSet6 != null; } }
        public static string FanSet6(Ad a, int pct)
        {
            IntPtr p = Marshal.AllocHGlobal(16);
            try
            {
                Marshal.WriteInt32(p, 0, 1); Marshal.WriteInt32(p, 4, pct); Marshal.WriteInt32(p, 8, 0); Marshal.WriteInt32(p, 12, 0);
                int rc = fFanSet6(ctx, a.Index, p);
                return rc == 0 ? null : "Overdrive6_FanSpeed_Set error " + rc;
            }
            catch (Exception ex) { return "ADL: " + ex.Message; }
            finally { Marshal.FreeHGlobal(p); }
        }
        public static string FanReset6(Ad a)
        {
            try { if (fFanReset6 == null) return "no reset"; int rc = fFanReset6(ctx, a.Index); return rc == 0 ? null : "Overdrive6_FanSpeed_Reset error " + rc; }
            catch (Exception ex) { return "ADL: " + ex.Message; }
        }
        public static int? FanGet6(Ad a)
        {
            if (fFanGet6 == null) return null;
            IntPtr p = Marshal.AllocHGlobal(16);
            try
            {
                Marshal.WriteInt32(p, 0, 1); Marshal.WriteInt32(p, 4, 0); Marshal.WriteInt32(p, 8, 0); Marshal.WriteInt32(p, 12, 0);
                if (fFanGet6(ctx, a.Index, p) == 0) return Marshal.ReadInt32(p, 4);
            }
            catch (Exception) { }
            finally { Marshal.FreeHGlobal(p); }
            return null;
        }
    }

    class AmdOc : GpuOc
    {
        Adl.Ad ad; Adl.Od8 od = new Adl.Od8(); bool od8, odn;
        Adl.Odn caps; int[] defSys, defMem; int defTdp, defTmp;
        public AmdOc(Adl.Ad a) { ad = a; Backend = "AMD (ADL Overdrive" + (a.Od > 0 ? " " + a.Od : "") + ")"; }
        public int Bus { get { return ad.Bus; } }   // v1.66: barramento PCI (para casar com o adaptador do Windows)

        static OcCap Range(Adl.Od8 o, int id, bool offset, string unit)
        {
            OcCap c = new OcCap(); c.Unit = unit;
            if (id >= o.Count) return c;
            int mn = o.Min[id], mx = o.Max[id], df = o.Def[id], cu = o.Cur[id];
            if (mx <= mn) return c;
            c.Ok = true;
            if (offset) { c.Min = mn - df; c.Max = mx - df; c.Cur = cu - df; c.Def = 0; }
            else { c.Min = mn; c.Max = mx; c.Cur = cu; c.Def = df; }
            return c;
        }

        public override void Refresh()
        {
            string e = null;
            od8 = false;
            if (ad.Od == 8) { e = Adl.ReadOd8(ad, out od); od8 = e == null; }
            odn = false;
            if (!od8 && ad.Od == 7 && Adl.HasOdn) odn = OdnLoad(out e);
            string why = ad.Od == 8 ? "the driver did not enable this setting (" + (e ?? "feature turned off in Adrenalin") + ")"
                : ad.Od == 7 ? "the driver did not allow OverdriveN (" + (e ?? "enable \"Manual tuning\" in AMD Adrenalin") + ")"
                : ad.Od == 0 ? "Overdrive unavailable on this card/driver (enable \"Manual tuning\" in AMD Adrenalin)"
                : "this card uses Overdrive " + ad.Od + " (old GCN): clock adjustment only in AMD Adrenalin; the fan works if the driver allows it";
            if (odn)
            {
                Backend = "AMD (ADL OverdriveN)";
                CanFan = Adl.HasFan6;
                Note = "OverdriveN (Polaris/Vega): core and memory = offset on the highest level; power in % relative to the default.";
            }
            else if (od8)
            {
                Core = Range(od, Adl.ID_GFX_MAX, true, "MHz");
                Mem = Range(od, Adl.ID_UCLK_MAX, true, "MHz");
                Power = Range(od, Adl.ID_POWER, false, "%");
                Temp = Range(od, Adl.ID_TEMP_MAX, false, "\u00B0C");
                OcCap fan = Range(od, Adl.ID_FAN_MIN, false, "%");
                CanFan = fan.Ok || HasCurve();   // v1.57: RX 6000+ = curva de 5 pontos
                FanInfo = HasCurve()
                    ? "5-point curve enabled by the driver (speed " + od.Min[FC_S1] + "–" + od.Max[FC_S1] + "%, temperature " + od.Min[FC_T1] + "–" + od.Max[FC_T1 + 8] + " °C)"
                    : fan.Ok ? "minimum speed enabled by the driver"
                    : "fan curve not enabled by the driver (turn on \"Manual tuning\" in AMD Adrenalin)";
                if (HasZero()) FanInfo += " · stop at idle (Zero RPM): " + (od.Cur[Adl.ID_FAN_ZERO] != 0 ? "on" : "off");
                Note = "Overdrive8: core = max clock; memory = max clock (real MHz); power in % relative to default.";
            }
            else
            {
                Core = new OcCap(); Mem = new OcCap(); Power = new OcCap(); Temp = new OcCap();
                CanFan = ad.Od == 6 && Adl.HasFan6;
                FanInfo = "";
                Note = why;
            }
            if (!Core.Ok) Core.Why = why;
            if (!Mem.Ok) Mem.Why = why;
            if (!Power.Ok) Power.Why = why;
            if (!Temp.Ok) Temp.Why = why;
        }

        // ---------- tensao (Overdrive8): so os IDs que o driver liberar com faixa ----------
        // 37 = offset de tensao (RDNA), 46 = limite de tensao, 3/5/7 = pontos V1-V3 (Vega/RX 5000), 39-44 = offsets por zona
        // v1.70 (H8): no controle 37 o driver manda deslocamento (faixa que passa por 0 ou negativa) ou a tensao em si (RX 6600: 773 a 1150 mV)
        public static bool AbsVolt(int min) { return min >= 300; }
        public static string VoltName(int id, int min)
        {
            return id == 37 ? (AbsVolt(min) ? "Maximum voltage" : "Voltage offset") : id == 46 ? "Maximum voltage" : id >= 3 && id <= 7 ? "Voltage point V" + ((id - 1) / 2) : "Zone offset " + (id - 38);
        }
        public static string VoltTip(int id, int min)
        {
            if (id == 37 && AbsVolt(min)) return "Highest core voltage the card may use; lowering it is an undervolt. Same as \"Voltage\" in AMD Adrenalin.";
            return id == 37 ? "Offset over the driver's voltage curve (negative = undervolt). Same as \"Voltage Offset\" in AMD Adrenalin." : id == 46 ? "Core voltage ceiling. Same as \"Max Voltage\" in AMD Adrenalin." : "";
        }
        static readonly int[] VIds = { 37, 46, 3, 5, 7, 39, 40, 41, 42, 43, 44 };
        public override List<VoltCtl> Volts()
        {
            List<VoltCtl> l = new List<VoltCtl>();
            if (ad.Od != 8) return l;
            Adl.Od8 o; if (Adl.ReadOd8(ad, out o) != null) return l;
            foreach (int id in VIds)
            {
                if (id >= o.Count) continue;
                int mn = o.Min[id], mx = o.Max[id];
                if (mx <= mn || Math.Abs(mn) > 5000 || Math.Abs(mx) > 5000) continue;
                VoltCtl c = new VoltCtl(); c.Key = id.ToString(); c.Unit = "mV"; c.Ok = true;
                c.Min = mn; c.Max = mx; c.Def = Math.Max(mn, Math.Min(mx, o.Def[id])); c.Cur = Math.Max(mn, Math.Min(mx, o.Cur[id]));
                c.Name = VoltName(id, mn); c.Tip = VoltTip(id, mn);
                l.Add(c);
            }
            return l;
        }
        public override string SetVolts(List<KeyValuePair<string, int>> v)
        {
            if (ad.Od != 8) return GpuOc.NotSup;
            Adl.Od8 o; string e = Adl.ReadOd8(ad, out o); if (e != null) return "Failed: " + e;
            int[] ids = new int[v.Count], vals = new int[v.Count];
            for (int i = 0; i < v.Count; i++) { int id; if (!int.TryParse(v[i].Key, out id)) return GpuOc.NotSup; ids[i] = id; vals[i] = v[i].Value; }
            string r = Adl.SetOd8(ad, o, ids, vals);
            return r == null ? "OK (ADL)" : "Failed: " + r;
        }
        public override string ResetVolts()
        {
            List<KeyValuePair<string, int>> v = new List<KeyValuePair<string, int>>();
            foreach (VoltCtl c in Volts()) v.Add(new KeyValuePair<string, int>(c.Key, c.Def));
            return v.Count == 0 ? "OK" : SetVolts(v);
        }
        public override string VoltNote()
        {
            return ad.Od == 8 ? "The AMD driver did not allow voltage control for this graphics card (enable \"Manual tuning\" in AMD Adrenalin)." : "On this graphics card (Overdrive " + ad.Od + ") the voltage can only be adjusted in AMD Adrenalin.";
        }

        // ---------- OverdriveN (RX 400/500, Vega) ----------
        static int TopClk(int[] lv) { return lv == null || lv.Length < 3 ? 0 : lv[lv.Length - 3]; }
        bool OdnLoad(out string e)
        {
            e = Adl.OdnCaps(ad, out caps);
            if (e != null) return false;
            defSys = Adl.OdnLevels(ad, false, caps.Levels, 1, out e); if (defSys == null) return false;
            defMem = Adl.OdnLevels(ad, true, caps.Levels, 1, out e);
            string e2; int[] curS = Adl.OdnLevels(ad, false, caps.Levels, 0, out e2), curM = defMem != null ? Adl.OdnLevels(ad, true, caps.Levels, 0, out e2) : null;
            int ds = TopClk(defSys) / 100, cs = TopClk(curS ?? defSys) / 100;
            Core = new OcCap(); Core.Unit = "MHz";
            if (caps.Eng[2] > caps.Eng[1] && ds > 0) { Core.Ok = true; Core.Min = caps.Eng[1] / 100 - ds; Core.Max = caps.Eng[2] / 100 - ds; Core.Cur = cs - ds; Core.Def = 0; }
            Mem = new OcCap(); Mem.Unit = "MHz";
            if (defMem != null && caps.MemR[2] > caps.MemR[1])
            {
                int dm = TopClk(defMem) / 100, cm = TopClk(curM ?? defMem) / 100;
                if (dm > 0) { Mem.Ok = true; Mem.Min = caps.MemR[1] / 100 - dm; Mem.Max = caps.MemR[2] / 100 - dm; Mem.Cur = cm - dm; Mem.Def = 0; }
            }
            int tdp = 0, tmp = 0; string pe = Adl.OdnPower(ad, false, ref tdp, ref tmp);
            Power = new OcCap(); Power.Unit = "%"; Temp = new OcCap(); Temp.Unit = "\u00B0C";
            if (pe == null && caps.Pow[2] > caps.Pow[1]) { Power.Ok = true; Power.Min = caps.Pow[1]; Power.Max = caps.Pow[2]; Power.Def = caps.Pow[4]; Power.Cur = tdp; }
            if (pe == null && caps.Temp[2] > caps.Temp[1]) { Temp.Ok = true; Temp.Min = caps.Temp[1]; Temp.Max = caps.Temp[2]; Temp.Def = caps.Temp[4]; Temp.Cur = tmp; }
            defTdp = caps.Pow[4]; defTmp = caps.Temp[4];
            return Core.Ok || Mem.Ok || Power.Ok;
        }
        string OdnClock(bool mem, int offMhz)
        {
            int[] def = mem ? defMem : defSys; if (def == null) return GpuOc.NotSup;
            string e; int[] cur = Adl.OdnLevels(ad, mem, caps.Levels, 0, out e);
            if (cur == null) cur = (int[])def.Clone();
            int[] lim = mem ? caps.MemR : caps.Eng;
            int v = Math.Max(lim[1], Math.Min(lim[2], TopClk(def) + offMhz * 100));
            cur[cur.Length - 3] = v;
            e = Adl.OdnSetLevels(ad, mem, cur);
            return e == null ? "OK (ADL OverdriveN)" : "Failed: " + e + " (check that manual tuning is enabled in AMD Adrenalin)";
        }
        string OdnPow(int? tdp, int? tmp)
        {
            int t = 0, m = 0; string e = Adl.OdnPower(ad, false, ref t, ref m);
            if (e != null) return "Failed: " + e;
            if (tdp.HasValue) t = tdp.Value; if (tmp.HasValue) m = tmp.Value;
            e = Adl.OdnPower(ad, true, ref t, ref m);
            return e == null ? "OK (ADL OverdriveN)" : "Failed: " + e;
        }

        string One(int id, int value)
        {
            if (!od8) return "Failed: Overdrive8 unavailable";
            string e = Adl.SetOd8(ad, od, new int[] { id }, new int[] { value });
            if (e == null && id < od.Count) od.Cur[id] = value;
            return e == null ? "OK (ADL)" : "Failed: " + e + " (check that manual tuning is enabled in AMD Adrenalin)";
        }
        public override string SetCore(int v) { if (!Core.Ok) return GpuOc.NotSup; if (odn) return OdnClock(false, v); return One(Adl.ID_GFX_MAX, od.Def[Adl.ID_GFX_MAX] + v); }
        public override string SetMem(int v) { if (!Mem.Ok) return GpuOc.NotSup; if (odn) return OdnClock(true, v); return One(Adl.ID_UCLK_MAX, od.Def[Adl.ID_UCLK_MAX] + v); }
        public override string SetPower(int v) { if (!Power.Ok) return GpuOc.NotSup; if (odn) return OdnPow(v, null); return One(Adl.ID_POWER, v); }
        public override string SetTemp(int v) { if (!Temp.Ok) return GpuOc.NotSup; if (odn) return OdnPow(null, v); return One(Adl.ID_TEMP_MAX, v); }

        public override string ResetAll()
        {
            if (odn)
            {
                string e1 = defSys != null ? Adl.OdnSetLevels(ad, false, defSys) : null, e2 = defMem != null ? Adl.OdnSetLevels(ad, true, defMem) : null;
                int t = defTdp, m = defTmp; string e3 = Power.Ok || Temp.Ok ? Adl.OdnPower(ad, true, ref t, ref m) : null;
                string en = e1 ?? e2 ?? e3;
                return en == null ? "OK" : "Failed: " + en;
            }
            if (!od8) return "Failed";
            List<int> ids = new List<int>(), vals = new List<int>();
            int[] all = { Adl.ID_GFX_MAX, Adl.ID_UCLK_MAX, Adl.ID_POWER, Adl.ID_TEMP_MAX, Adl.ID_FAN_MIN };
            foreach (int id in all) if (id < od.Count && od.Max[id] > od.Min[id]) { ids.Add(id); vals.Add(od.Def[id]); }
            if (HasCurve())   // v1.57: curva da ventoinha e "parar em repouso" tambem voltam ao padrao
            {
                for (int k = 0; k < 10; k++) { ids.Add(FC_T1 + k); vals.Add(od.Def[FC_T1 + k]); }
                if (HasZero()) { ids.Add(Adl.ID_FAN_ZERO); vals.Add(od.Def[Adl.ID_FAN_ZERO]); }
                lastFan = -1;
            }
            string e = Adl.SetOd8(ad, od, ids.ToArray(), vals.ToArray());
            return e == null ? "OK" : "Failed: " + e;
        }

        public override bool FanFirst { get { return od8 && (od.Max[Adl.ID_FAN_MIN] > od.Min[Adl.ID_FAN_MIN] || HasCurve()); } }
        public override string SetFan(int pct)
        {
            if (od8 && od.Max[Adl.ID_FAN_MIN] > od.Min[Adl.ID_FAN_MIN])
            {
                int v = Math.Max(od.Min[Adl.ID_FAN_MIN], Math.Min(od.Max[Adl.ID_FAN_MIN], pct));
                string e = Adl.SetOd8(ad, od, new int[] { Adl.ID_FAN_MIN }, new int[] { v });
                return e == null ? "OK (ADL Overdrive8): minimum fan speed at " + v + "% (the card may go higher if it heats up)" : "Failed: " + e;
            }
            if (HasCurve()) return CurveFixed(pct);   // v1.57: RX 6000+
            if (ad.Od == 6 && Adl.HasFan6)
            {
                string e = Adl.FanSet6(ad, pct);
                return e == null ? "OK (ADL Overdrive6): fan at " + pct + "%" : "Failed: " + e;
            }
            return "This AMD card did not accept fan control through ADL.";
        }

        // ---------- v1.57: Overdrive 8 das RX 6000+ (RDNA2/3): curva de 5 pontos (temperatura x velocidade) + "parar em repouso" ----------
        // ids do ADL: temperatura N = 19 + 2*(N-1), velocidade N = 20 + 2*(N-1)
        const int FC_T1 = 19, FC_S1 = 20;
        bool HasCurve()
        {
            if (!od8 || od.Count <= FC_S1 + 8) return false;
            for (int k = 0; k < 5; k++) if (od.Max[FC_S1 + 2 * k] <= od.Min[FC_S1 + 2 * k]) return false;
            return true;
        }
        bool HasZero() { return od8 && od.Count > Adl.ID_FAN_ZERO && od.Max[Adl.ID_FAN_ZERO] > od.Min[Adl.ID_FAN_ZERO]; }
        int lastFan = -1; DateTime lastFanAt = DateTime.MinValue;
        // velocidade fixa = os 5 pontos da curva com o mesmo valor (e sem parar em repouso)
        string CurveFixed(int pct)
        {
            if (lastFan >= 0 && Math.Abs(pct - lastFan) < 2 && (DateTime.Now - lastFanAt).TotalSeconds < 15)
                return "OK (ADL Overdrive8): fan curve on " + lastFan + "%";   // nao regrava o driver a cada segundo
            List<int> ids = new List<int>(), vals = new List<int>();
            for (int k = 0; k < 5; k++) { int sid = FC_S1 + 2 * k; ids.Add(sid); vals.Add(Math.Max(od.Min[sid], Math.Min(od.Max[sid], pct))); }
            if (HasZero() && pct > 0) { ids.Add(Adl.ID_FAN_ZERO); vals.Add(od.Min[Adl.ID_FAN_ZERO]); }
            string e = Adl.SetOd8(ad, od, ids.ToArray(), vals.ToArray());
            if (e != null) return "Failed: " + e + " (check that manual tuning is enabled in AMD Adrenalin)";
            for (int i = 0; i < ids.Count; i++) if (ids[i] < od.Count) od.Cur[ids[i]] = vals[i];
            lastFan = pct; lastFanAt = DateTime.Now;
            return "OK (ADL Overdrive8): fan curve on " + pct + "% on all 5 points";
        }
        // volta a curva e o "parar em repouso" do driver
        string CurveDefault()
        {
            List<int> ids = new List<int>(), vals = new List<int>();
            for (int k = 0; k < 5; k++) { ids.Add(FC_T1 + 2 * k); vals.Add(od.Def[FC_T1 + 2 * k]); ids.Add(FC_S1 + 2 * k); vals.Add(od.Def[FC_S1 + 2 * k]); }
            if (HasZero()) { ids.Add(Adl.ID_FAN_ZERO); vals.Add(od.Def[Adl.ID_FAN_ZERO]); }
            string e = Adl.SetOd8(ad, od, ids.ToArray(), vals.ToArray());
            if (e != null) return "Failed: " + e;
            for (int i = 0; i < ids.Count; i++) if (ids[i] < od.Count) od.Cur[ids[i]] = vals[i];
            lastFan = -1;
            return "OK";
        }
        public override string FanAuto()
        {
            if (od8 && od.Max[Adl.ID_FAN_MIN] > od.Min[Adl.ID_FAN_MIN])
            {
                string e = Adl.SetOd8(ad, od, new int[] { Adl.ID_FAN_MIN }, new int[] { od.Def[Adl.ID_FAN_MIN] });
                return e == null ? "OK" : "Failed: " + e;
            }
            if (HasCurve()) return CurveDefault();   // v1.57
            if (ad.Od == 6) { string e = Adl.FanReset6(ad); return e == null ? "OK" : "Failed: " + e; }
            return "Failed";
        }
        public override int? FanPct()
        {
            if (ad.Od == 6) return Adl.FanGet6(ad);
            return null;
        }
    }
}
