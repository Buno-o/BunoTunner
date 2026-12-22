// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  NVIDIA: NVML, NvAPI e overclock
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
    //  NVML (biblioteca oficial da NVIDIA, ja vem com o driver)
    // ------------------------------------------------------------------
    static class Nvml
    {
        const string DLL = "nvml.dll";
        const CallingConvention CC = CallingConvention.Cdecl;
        public static bool Available;

        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibrary(string f);

        [StructLayout(LayoutKind.Sequential)] struct FanRpmInfo { public uint version; public uint fan; public uint speed; }
        [StructLayout(LayoutKind.Sequential)] struct MemInfo { public ulong total; public ulong free; public ulong used; }
        [StructLayout(LayoutKind.Sequential)] struct UtilInfo { public uint gpu; public uint memory; }
        [StructLayout(LayoutKind.Sequential)] struct Bar1Info { public ulong total; public ulong free; public ulong used; }
        [StructLayout(LayoutKind.Sequential)] struct ClkOff { public uint version; public int type; public int pstate; public int offset; public int min; public int max; }

        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlInit_v2();
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlShutdown();
        [DllImport(DLL, CallingConvention = CC)] static extern IntPtr nvmlErrorString(int r);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlSystemGetDriverVersion(StringBuilder s, uint len);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetCount_v2(out uint c);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetHandleByIndex_v2(uint i, out IntPtr h);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetName(IntPtr h, StringBuilder s, uint len);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetUUID(IntPtr h, StringBuilder s, uint len);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetPciInfo_v3(IntPtr h, IntPtr pci);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetPciInfo_v2(IntPtr h, IntPtr pci);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetVbiosVersion(IntPtr h, StringBuilder s, uint len);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetTemperature(IntPtr h, int sensor, out uint t);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetTemperatureThreshold(IntPtr h, int type, out uint t);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceSetTemperatureThreshold(IntPtr h, int type, ref int t);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetFanSpeed_v2(IntPtr h, uint fan, out uint s);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetNumFans(IntPtr h, out uint n);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetMinMaxFanSpeed(IntPtr h, out uint min, out uint max);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceSetFanSpeed_v2(IntPtr h, uint fan, uint speed);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceSetDefaultFanSpeed_v2(IntPtr h, uint fan);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceSetFanControlPolicy(IntPtr h, uint fan, uint policy);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetFanSpeedRPM(IntPtr h, ref FanRpmInfo i);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetClockInfo(IntPtr h, int type, out uint mhz);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetMaxClockInfo(IntPtr h, int type, out uint mhz);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetPowerUsage(IntPtr h, out uint mw);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetPowerManagementLimit(IntPtr h, out uint mw);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetPowerManagementDefaultLimit(IntPtr h, out uint mw);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetPowerManagementLimitConstraints(IntPtr h, out uint min, out uint max);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceSetPowerManagementLimit(IntPtr h, uint mw);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetMemoryInfo(IntPtr h, ref MemInfo m);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetUtilizationRates(IntPtr h, ref UtilInfo u);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetMemoryBusWidth(IntPtr h, out uint w);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetNumGpuCores(IntPtr h, out uint n);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetArchitecture(IntPtr h, out uint a);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetCudaComputeCapability(IntPtr h, out int major, out int minor);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetPerformanceState(IntPtr h, out int p);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetCurrPcieLinkGeneration(IntPtr h, out uint v);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetCurrPcieLinkWidth(IntPtr h, out uint v);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetMaxPcieLinkGeneration(IntPtr h, out uint v);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetMaxPcieLinkWidth(IntPtr h, out uint v);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetGpcClkVfOffset(IntPtr h, out int o);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceSetGpcClkVfOffset(IntPtr h, int o);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetMemClkVfOffset(IntPtr h, out int o);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceSetMemClkVfOffset(IntPtr h, int o);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetGpcClkMinMaxVfOffset(IntPtr h, out int min, out int max);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetMemClkMinMaxVfOffset(IntPtr h, out int min, out int max);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceSetGpuLockedClocks(IntPtr h, uint min, uint max);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceResetGpuLockedClocks(IntPtr h);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceSetMemoryLockedClocks(IntPtr h, uint min, uint max);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceResetMemoryLockedClocks(IntPtr h);

        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetClockOffsets(IntPtr h, ref ClkOff i);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceSetClockOffsets(IntPtr h, ref ClkOff i);

        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetBAR1MemoryInfo(IntPtr h, ref Bar1Info b);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetDisplayActive(IntPtr h, out int a);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetEccMode(IntPtr h, out int cur, out int pend);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetComputeMode(IntPtr h, out int m);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetGspFirmwareMode(IntPtr h, out uint en, out uint def);
        [DllImport(DLL, CallingConvention = CC)] static extern int nvmlDeviceGetCurrentClocksThrottleReasons(IntPtr h, out ulong r);

        delegate int GetU(IntPtr h, out uint v);
        delegate int GetI(IntPtr h, out int v);
        delegate int GetS(IntPtr h, StringBuilder sb, uint len);

        static uint? U(GetU f, IntPtr h) { try { uint v; if (f(h, out v) == 0) return v; } catch (Exception) { } return null; }
        static int? I(GetI f, IntPtr h) { try { int v; if (f(h, out v) == 0) return v; } catch (Exception) { } return null; }
        static string S(GetS f, IntPtr h) { try { StringBuilder sb = new StringBuilder(128); if (f(h, sb, 128) == 0) return sb.ToString(); } catch (Exception) { } return null; }
        static int Run(Func<int> f)
        {
            try { return f(); }
            catch (EntryPointNotFoundException) { return -999; }
            catch (DllNotFoundException) { return -998; }
        }

        public static string Err(int code)
        {
            if (code == -999) return "feature not present in this driver";
            if (code == -998) return "nvml.dll not found";
            try { return Marshal.PtrToStringAnsi(nvmlErrorString(code)) + " (" + code + ")"; } catch (Exception) { return "error " + code; }
        }

        public static bool Init()
        {
            try
            {
                string[] paths = { Path.Combine(Environment.SystemDirectory, "nvml.dll"), @"C:\Program Files\NVIDIA Corporation\NVSMI\nvml.dll" };
                foreach (string p in paths) if (File.Exists(p) && LoadLibrary(p) != IntPtr.Zero) break;
                Available = nvmlInit_v2() == 0;
            }
            catch (Exception) { Available = false; }
            return Available;
        }
        public static void Shutdown() { if (Available) { try { nvmlShutdown(); } catch (Exception) { } } }

        public static string Driver() { try { StringBuilder sb = new StringBuilder(80); if (nvmlSystemGetDriverVersion(sb, 80) == 0) return sb.ToString(); } catch (Exception) { } return null; }
        public static List<IntPtr> Devices()
        {
            List<IntPtr> l = new List<IntPtr>();
            if (!Available) return l;
            try
            {
                uint n;
                if (nvmlDeviceGetCount_v2(out n) != 0) return l;
                for (uint i = 0; i < n; i++) { IntPtr h; if (nvmlDeviceGetHandleByIndex_v2(i, out h) == 0) l.Add(h); }
            }
            catch (Exception) { }
            return l;
        }
        public static string Name(IntPtr h) { return S(nvmlDeviceGetName, h); }
        // v1.66: barramento PCI da placa (nvmlPciInfo_t: busIdLegacy[16], domain, bus, device, pciDeviceId, pciSubSystemId, busId[32])
        public static uint? PciBus(IntPtr h)
        {
            IntPtr b = Marshal.AllocHGlobal(128);
            try
            {
                for (int i = 0; i < 128; i += 4) Marshal.WriteInt32(b, i, 0);
                int r;
                try { r = nvmlDeviceGetPciInfo_v3(h, b); } catch (EntryPointNotFoundException) { r = -1; }
                if (r != 0) { try { r = nvmlDeviceGetPciInfo_v2(h, b); } catch (EntryPointNotFoundException) { r = -1; } }
                return r == 0 ? (uint?)(uint)Marshal.ReadInt32(b, 20) : null;
            }
            catch (Exception) { return null; }
            finally { Marshal.FreeHGlobal(b); }
        }
        public static string Uuid(IntPtr h) { return S(nvmlDeviceGetUUID, h); }
        public static string Vbios(IntPtr h) { return S(nvmlDeviceGetVbiosVersion, h); }

        public static uint? Temp(IntPtr h) { return U(delegate(IntPtr x, out uint o) { return nvmlDeviceGetTemperature(x, 0, out o); }, h); }
        public static uint? TempThr(IntPtr h, int type) { return U(delegate(IntPtr x, out uint o) { return nvmlDeviceGetTemperatureThreshold(x, type, out o); }, h); }
        public static int SetTempThr(IntPtr h, int type, int t) { int v = t; return Run(delegate { return nvmlDeviceSetTemperatureThreshold(h, type, ref v); }); }

        public static uint? Fan(IntPtr h, uint fan) { return U(delegate(IntPtr x, out uint o) { return nvmlDeviceGetFanSpeed_v2(x, fan, out o); }, h); }
        public static uint? NumFans(IntPtr h) { return U(nvmlDeviceGetNumFans, h); }
        public static bool MinMaxFan(IntPtr h, out uint mn, out uint mx)
        {
            mn = 0; mx = 100;
            try { uint a, b; if (nvmlDeviceGetMinMaxFanSpeed(h, out a, out b) == 0) { mn = a; mx = b; return true; } } catch (Exception) { }
            return false;
        }
        public static uint? FanRpm(IntPtr h, uint fan)
        {
            try
            {
                FanRpmInfo i = new FanRpmInfo();
                i.version = (uint)Marshal.SizeOf(typeof(FanRpmInfo)) | (1u << 24);
                i.fan = fan;
                if (nvmlDeviceGetFanSpeedRPM(h, ref i) == 0) return i.speed;
            }
            catch (Exception) { }
            return null;
        }
        public static int SetFan(IntPtr h, uint fan, uint pct) { return Run(delegate { return nvmlDeviceSetFanSpeed_v2(h, fan, pct); }); }
        public static int SetFanDefault(IntPtr h, uint fan) { return Run(delegate { return nvmlDeviceSetDefaultFanSpeed_v2(h, fan); }); }
        public static int SetFanPolicy(IntPtr h, uint fan, uint policy) { return Run(delegate { return nvmlDeviceSetFanControlPolicy(h, fan, policy); }); }

        // tipos: 0 = grafico, 1 = SM, 2 = memoria, 3 = video
        public static uint? Clock(IntPtr h, int type) { return U(delegate(IntPtr x, out uint o) { return nvmlDeviceGetClockInfo(x, type, out o); }, h); }
        public static uint? MaxClock(IntPtr h, int type) { return U(delegate(IntPtr x, out uint o) { return nvmlDeviceGetMaxClockInfo(x, type, out o); }, h); }

        public static uint? Power(IntPtr h) { return U(nvmlDeviceGetPowerUsage, h); }
        public static uint? PowerLimit(IntPtr h) { return U(nvmlDeviceGetPowerManagementLimit, h); }
        public static uint? PowerDefault(IntPtr h) { return U(nvmlDeviceGetPowerManagementDefaultLimit, h); }
        // v1.56: notebooks podem devolver limites falsos (ex.: 0 a 5001 W): so vale de 1 W a 1500 W
        public static bool PowerSane(uint mw) { return mw >= 1000 && mw <= 1500000; }
        public static bool PowerRange(IntPtr h, out uint mn, out uint mx)
        {
            mn = 0; mx = 0;
            try { uint a, b; if (nvmlDeviceGetPowerManagementLimitConstraints(h, out a, out b) == 0) { mn = a; mx = b; return true; } } catch (Exception) { }
            return false;
        }
        public static int SetPower(IntPtr h, uint mw) { return Run(delegate { return nvmlDeviceSetPowerManagementLimit(h, mw); }); }

        public static bool Mem(IntPtr h, out ulong total, out ulong used)
        {
            total = 0; used = 0;
            try { MemInfo m = new MemInfo(); if (nvmlDeviceGetMemoryInfo(h, ref m) == 0) { total = m.total; used = m.used; return true; } } catch (Exception) { }
            return false;
        }
        public static bool GetUtil(IntPtr h, out uint gpu, out uint mem)
        {
            gpu = 0; mem = 0;
            try { UtilInfo u = new UtilInfo(); if (nvmlDeviceGetUtilizationRates(h, ref u) == 0) { gpu = u.gpu; mem = u.memory; return true; } } catch (Exception) { }
            return false;
        }
        public static uint? MemBus(IntPtr h) { return U(nvmlDeviceGetMemoryBusWidth, h); }
        public static uint? Cores(IntPtr h) { return U(nvmlDeviceGetNumGpuCores, h); }
        public static int? Pstate(IntPtr h) { return I(nvmlDeviceGetPerformanceState, h); }
        public static string Arch(IntPtr h)
        {
            uint? a = U(nvmlDeviceGetArchitecture, h);
            if (!a.HasValue) return null;
            switch (a.Value)
            {
                case 2: return "Kepler"; case 3: return "Maxwell"; case 4: return "Pascal"; case 5: return "Volta";
                case 6: return "Turing"; case 7: return "Ampere"; case 8: return "Ada Lovelace"; case 9: return "Hopper";
                case 10: return "Blackwell"; default: return "Code " + a.Value;
            }
        }
        public static string Compute(IntPtr h)
        {
            try { int a, b; if (nvmlDeviceGetCudaComputeCapability(h, out a, out b) == 0) return a + "." + b; } catch (Exception) { }
            return null;
        }
        public static uint? Pcie(IntPtr h, bool width, bool max)
        {
            if (!width && !max) return U(nvmlDeviceGetCurrPcieLinkGeneration, h);
            if (width && !max) return U(nvmlDeviceGetCurrPcieLinkWidth, h);
            if (!width) return U(nvmlDeviceGetMaxPcieLinkGeneration, h);
            return U(nvmlDeviceGetMaxPcieLinkWidth, h);
        }
        public static bool Bar1(IntPtr h, out ulong total, out ulong used)
        {
            total = 0; used = 0;
            try { Bar1Info b = new Bar1Info(); if (nvmlDeviceGetBAR1MemoryInfo(h, ref b) == 0) { total = b.total; used = b.used; return true; } } catch (Exception) { }
            return false;
        }
        public static int? DisplayActive(IntPtr h) { return I(nvmlDeviceGetDisplayActive, h); }
        public static int? ComputeMode(IntPtr h) { return I(nvmlDeviceGetComputeMode, h); }
        public static int? EccCurrent(IntPtr h)
        {
            try { int c, p; if (nvmlDeviceGetEccMode(h, out c, out p) == 0) return c; } catch (Exception) { }
            return null;
        }
        public static int? Gsp(IntPtr h)
        {
            try { uint e, d; if (nvmlDeviceGetGspFirmwareMode(h, out e, out d) == 0) return (int)e; } catch (Exception) { }
            return null;
        }
        public static string Throttle(IntPtr h)
        {
            try
            {
                ulong r;
                if (nvmlDeviceGetCurrentClocksThrottleReasons(h, out r) != 0) return "Unavailable";
                if (r == 0) return "None";
                List<string> l = new List<string>();
                if ((r & 0x1) != 0) l.Add("idle (normal)");
                if ((r & 0x2) != 0) l.Add("application clock");
                if ((r & 0x4) != 0) l.Add("power limit (SW)");
                if ((r & 0x8) != 0) l.Add("hardware slowdown");
                if ((r & 0x20) != 0) l.Add("thermal limit (SW)");
                if ((r & 0x40) != 0) l.Add("thermal limit (HW)");
                if ((r & 0x80) != 0) l.Add("power brake (HW)");
                return l.Count == 0 ? "Code " + r : string.Join(", ", l.ToArray());
            }
            catch (Exception) { return "Unavailable"; }
        }

        // API nova (R535+): offsets por tipo de clock (0 = nucleo, 2 = memoria) no estado P0
        public static bool OffNew(IntPtr h, int type, out int cur, out int mn, out int mx)
        {
            cur = 0; mn = 0; mx = 0;
            try
            {
                ClkOff c = new ClkOff();
                c.version = (uint)Marshal.SizeOf(typeof(ClkOff)) | (1u << 24);
                c.type = type; c.pstate = 0;
                if (nvmlDeviceGetClockOffsets(h, ref c) == 0) { cur = c.offset; mn = c.min; mx = c.max; return true; }
            }
            catch (Exception) { }
            return false;
        }
        public static int SetOffsetNew(IntPtr h, int type, int mhz)
        {
            return Run(delegate
            {
                ClkOff c = new ClkOff();
                c.version = (uint)Marshal.SizeOf(typeof(ClkOff)) | (1u << 24);
                c.type = type; c.pstate = 0; c.offset = mhz;
                return nvmlDeviceSetClockOffsets(h, ref c);
            });
        }
        public static int? GpcOffset(IntPtr h)
        {
            int? v = I(nvmlDeviceGetGpcClkVfOffset, h);
            if (v.HasValue) return v;
            int c, a, b;
            return OffNew(h, 0, out c, out a, out b) ? (int?)c : null;
        }
        public static int? MemOffset(IntPtr h)
        {
            int? v = I(nvmlDeviceGetMemClkVfOffset, h);
            if (v.HasValue) return v;
            int c, a, b;
            return OffNew(h, 2, out c, out a, out b) ? (int?)c : null;
        }
        public static bool GpcRange(IntPtr h, out int mn, out int mx)
        {
            mn = -500; mx = 500;
            try { int a, b; if (nvmlDeviceGetGpcClkMinMaxVfOffset(h, out a, out b) == 0 && b > a) { mn = a; mx = b; return true; } } catch (Exception) { }
            int c, x, y;
            if (OffNew(h, 0, out c, out x, out y) && y > x) { mn = x; mx = y; return true; }
            return false;
        }
        public static bool MemRange(IntPtr h, out int mn, out int mx)
        {
            mn = -1000; mx = 1500;
            try { int a, b; if (nvmlDeviceGetMemClkMinMaxVfOffset(h, out a, out b) == 0 && b > a) { mn = a; mx = b; return true; } } catch (Exception) { }
            int c, x, y;
            if (OffNew(h, 2, out c, out x, out y) && y > x) { mn = x; mx = y; return true; }
            return false;
        }
        public static int SetGpcOffset(IntPtr h, int o) { return Run(delegate { return nvmlDeviceSetGpcClkVfOffset(h, o); }); }
        public static int SetMemOffset(IntPtr h, int o) { return Run(delegate { return nvmlDeviceSetMemClkVfOffset(h, o); }); }
        public static int LockGpu(IntPtr h, uint a, uint b) { return Run(delegate { return nvmlDeviceSetGpuLockedClocks(h, a, b); }); }
        public static int UnlockGpu(IntPtr h) { return Run(delegate { return nvmlDeviceResetGpuLockedClocks(h); }); }
        public static int LockMem(IntPtr h, uint a, uint b) { return Run(delegate { return nvmlDeviceSetMemoryLockedClocks(h, a, b); }); }
        public static int UnlockMem(IntPtr h) { return Run(delegate { return nvmlDeviceResetMemoryLockedClocks(h); }); }
    }

    // ------------------------------------------------------------------
    //  NvAPI (Pstates20) - alternativa quando o NVML recusa o offset de clock
    // ------------------------------------------------------------------
    static class NvApi
    {
        [DllImport("nvapi64.dll", EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)]
        static extern IntPtr QueryInterface(uint id);
        delegate int D0();
        delegate int DEnum(IntPtr handles, ref uint count);
        delegate int DSet(IntPtr gpu, IntPtr info);
        static bool ready;
        static DEnum enumGpu;
        static DSet setP20;
        const int INFO_SIZE = 7416;   // NV_GPU_PERF_PSTATES20_INFO_V2

        static bool Init(out string err)
        {
            err = null;
            if (ready) return true;
            try
            {
                IntPtr pi = QueryInterface(0x0150E828);
                if (pi == IntPtr.Zero) { err = "NvAPI unavailable"; return false; }
                D0 init = (D0)Marshal.GetDelegateForFunctionPointer(pi, typeof(D0));
                int r = init();
                if (r != 0) { err = "NvAPI_Initialize error " + r; return false; }
                IntPtr pe = QueryInterface(0xE5AC921F), ps = QueryInterface(0x0F4DAE6B);
                if (pe == IntPtr.Zero || ps == IntPtr.Zero) { err = "NvAPI without SetPstates20"; return false; }
                enumGpu = (DEnum)Marshal.GetDelegateForFunctionPointer(pe, typeof(DEnum));
                setP20 = (DSet)Marshal.GetDelegateForFunctionPointer(ps, typeof(DSet));
                ready = true;
                return true;
            }
            catch (Exception ex) { err = "NvAPI: " + ex.Message; return false; }
        }

        static string Name(int r)
        {
            switch (r)
            {
                case -1: return "generic error"; case -3: return "not implemented"; case -5: return "invalid argument";
                case -9: return "incompatible structure version"; case -104: return "not supported on this GPU/laptop";
                case -6: return "no NVIDIA driver"; case -8: return "GPU not found"; case -110: return "access denied (run as administrator)";
                default: return "code " + r;
            }
        }

        // ---- Voltage Boost (NvAPI_GPU_ClientVoltRails*: o "Core Voltage %" do Afterburner) e tensao atual do nucleo ----
        static DSet vStatus, vGet, vSet; static bool vTried;
        static bool InitVolt(out string err)
        {
            if (!Init(out err)) return false;
            if (!vTried)
            {
                vTried = true;
                try
                {
                    IntPtr a = QueryInterface(0x465F9BCF), b = QueryInterface(0x9DF23CA1), c = QueryInterface(0xB9306D9B);
                    if (a != IntPtr.Zero) vStatus = (DSet)Marshal.GetDelegateForFunctionPointer(a, typeof(DSet));
                    if (b != IntPtr.Zero) vGet = (DSet)Marshal.GetDelegateForFunctionPointer(b, typeof(DSet));
                    if (c != IntPtr.Zero) vSet = (DSet)Marshal.GetDelegateForFunctionPointer(c, typeof(DSet));
                }
                catch (Exception) { }
            }
            return true;
        }
        // v1.66: o NVML e o NvAPI podem listar as placas em ordem diferente: acha no NvAPI a placa com o mesmo barramento PCI (-1 = nao achou)
        delegate int DBus(IntPtr gpu, out uint bus);
        static DBus busOf; static bool busTried;
        public static int IndexOfBus(uint bus)
        {
            string err;
            if (!Init(out err)) return -1;
            if (!busTried)
            {
                busTried = true;
                try { IntPtr p = QueryInterface(0x1BE0B8E5); if (p != IntPtr.Zero) busOf = (DBus)Marshal.GetDelegateForFunctionPointer(p, typeof(DBus)); } catch (Exception) { }   // NvAPI_GPU_GetBusId
            }
            if (busOf == null) return -1;
            IntPtr handles = Marshal.AllocHGlobal(64 * IntPtr.Size);
            try
            {
                for (int i = 0; i < 64 * IntPtr.Size; i++) Marshal.WriteByte(handles, i, 0);
                uint cnt = 0;
                if (enumGpu(handles, ref cnt) != 0) return -1;
                for (int i = 0; i < (int)cnt && i < 64; i++)
                {
                    uint b; IntPtr g = Marshal.ReadIntPtr(handles, i * IntPtr.Size);
                    if (g != IntPtr.Zero && busOf(g, out b) == 0 && b == bus) return i;
                }
                return -1;
            }
            catch (Exception) { return -1; }
            finally { Marshal.FreeHGlobal(handles); }
        }
        static IntPtr Phys(int gpuIndex, out string err)
        {
            err = null;
            IntPtr handles = Marshal.AllocHGlobal(64 * IntPtr.Size);
            try
            {
                for (int i = 0; i < 64 * IntPtr.Size; i++) Marshal.WriteByte(handles, i, 0);
                uint cnt = 0; int r = enumGpu(handles, ref cnt);
                if (r != 0 || gpuIndex < 0 || gpuIndex >= (int)cnt) { err = "NvAPI EnumGPUs error " + r; return IntPtr.Zero; }
                return Marshal.ReadIntPtr(handles, gpuIndex * IntPtr.Size);
            }
            finally { Marshal.FreeHGlobal(handles); }
        }
        // NV_GPU_CLIENT_VOLT_RAILS_CONTROL_V1 = { version, percent, unknown[8] } (40 bytes)
        public static int? GetBoost(int gpuIndex, out string err)
        {
            if (!InitVolt(out err)) return null;
            if (vGet == null) { err = "the driver has no Voltage Boost control"; return null; }
            IntPtr gpu = Phys(gpuIndex, out err); if (gpu == IntPtr.Zero) return null;
            IntPtr b = Marshal.AllocHGlobal(40);
            try
            {
                for (int i = 0; i < 40; i += 4) Marshal.WriteInt32(b, i, 0);
                Marshal.WriteInt32(b, 0, 40 | (1 << 16));
                int r = vGet(gpu, b);
                if (r != 0) { err = "NvAPI error " + r + " (" + Name(r) + ")"; return null; }
                return Marshal.ReadInt32(b, 4);
            }
            catch (Exception ex) { err = ex.Message; return null; }
            finally { Marshal.FreeHGlobal(b); }
        }
        public static string SetBoost(int gpuIndex, int pct)
        {
            string err;
            if (!InitVolt(out err)) return err;
            if (vSet == null) return "the driver has no Voltage Boost control";
            IntPtr gpu = Phys(gpuIndex, out err); if (gpu == IntPtr.Zero) return err;
            IntPtr b = Marshal.AllocHGlobal(40);
            try
            {
                for (int i = 0; i < 40; i += 4) Marshal.WriteInt32(b, i, 0);
                Marshal.WriteInt32(b, 0, 40 | (1 << 16)); Marshal.WriteInt32(b, 4, Math.Max(0, Math.Min(100, pct)));
                int r = vSet(gpu, b);
                return r == 0 ? null : "NvAPI error " + r + " (" + Name(r) + ")";
            }
            catch (Exception ex) { return ex.Message; }
            finally { Marshal.FreeHGlobal(b); }
        }
        // NV_GPU_CLIENT_VOLT_RAILS_STATUS_V1 = { version, flags, zero[8], value_uV, unknown[8] } (76 bytes). Volts
        public static double? CoreVolt(int gpuIndex)
        {
            string err;
            if (!InitVolt(out err) || vStatus == null) return null;
            IntPtr gpu = Phys(gpuIndex, out err); if (gpu == IntPtr.Zero) return null;
            IntPtr b = Marshal.AllocHGlobal(76);
            try
            {
                for (int i = 0; i < 76; i += 4) Marshal.WriteInt32(b, i, 0);
                Marshal.WriteInt32(b, 0, 76 | (1 << 16));
                if (vStatus(gpu, b) != 0) return null;
                int uv = Marshal.ReadInt32(b, 40);
                return uv > 200000 && uv < 2000000 ? uv / 1e6 : (double?)null;
            }
            catch (Exception) { return null; }
            finally { Marshal.FreeHGlobal(b); }
        }

        // domainId: 0 = nucleo, 4 = memoria. Retorna null se deu certo, ou o erro.
        public static string SetOffset(int gpuIndex, int domainId, int deltaKHz)
        {
            string err;
            if (!Init(out err)) return err;
            IntPtr handles = Marshal.AllocHGlobal(64 * IntPtr.Size);
            IntPtr info = Marshal.AllocHGlobal(INFO_SIZE);
            try
            {
                for (int i = 0; i < 64 * IntPtr.Size; i++) Marshal.WriteByte(handles, i, 0);
                for (int i = 0; i < INFO_SIZE; i += 8) Marshal.WriteInt64(info, i, 0);
                uint cnt = 0;
                int r = enumGpu(handles, ref cnt);
                if (r != 0 || gpuIndex >= (int)cnt) return "NvAPI EnumGPUs error " + r;
                IntPtr gpu = Marshal.ReadIntPtr(handles, gpuIndex * IntPtr.Size);
                Marshal.WriteInt32(info, 0, INFO_SIZE | (2 << 16)); // versao 2
                Marshal.WriteInt32(info, 8, 1);                      // numPstates
                Marshal.WriteInt32(info, 12, 1);                     // numClocks
                Marshal.WriteInt32(info, 16, 0);                     // numBaseVoltages
                int pst = 20;                                        // pstates[0] = P0
                Marshal.WriteInt32(info, pst, 0);
                int ck = pst + 8;                                    // clocks[0]
                Marshal.WriteInt32(info, ck, domainId);
                Marshal.WriteInt32(info, ck + 4, 0);                 // tipo "single"
                Marshal.WriteInt32(info, ck + 12, deltaKHz);         // freqDelta_kHz.value
                r = setP20(gpu, info);
                if (r == -9 || r == -5)
                {
                    // driver mais antigo: tenta a estrutura versao 1
                    Marshal.WriteInt32(info, 0, 7316 | (1 << 16));
                    r = setP20(gpu, info);
                }
                return r == 0 ? null : "NvAPI SetPstates20 error " + r + " (" + Name(r) + ")";
            }
            catch (Exception ex) { return "NvAPI: " + ex.Message; }
            finally { Marshal.FreeHGlobal(handles); Marshal.FreeHGlobal(info); }
        }
    }

    // ---------- NVIDIA (desktop e notebook) ----------
    class NvOc : GpuOc
    {
        Gpu g; uint defPowerMw; int defTemp;
        public NvOc(Gpu gpu)
        {
            g = gpu; Backend = "NVIDIA (NVML + NvAPI)"; CanLock = true;
            uint? nfan = Nvml.NumFans(gpu.H); CanFan = !(nfan.HasValue && nfan.Value == 0);   // v1.56: GPU de notebook com 0 ventoinhas (quem controla e o notebook)
        }
        public override void Refresh()
        {
            int mn, mx;
            bool known = Nvml.GpcRange(g.H, out mn, out mx);
            Core = new OcCap(); Core.Ok = true; Core.Unit = "MHz"; Core.Min = mn; Core.Max = mx; Core.Cur = Nvml.GpcOffset(g.H) ?? 0;
            if (!known) Core.Why = "the driver does not report the range (common on laptops); values above the limit will be rejected";
            known = Nvml.MemRange(g.H, out mn, out mx);
            Mem = new OcCap(); Mem.Ok = true; Mem.Unit = "MHz"; Mem.Min = mn / Gpu.MemFactor; Mem.Max = mx / Gpu.MemFactor; Mem.Cur = (Nvml.MemOffset(g.H) ?? 0) / Gpu.MemFactor;
            if (!known) Mem.Why = "the driver does not report the range (common on laptops); values above the limit will be rejected";
            Power = new OcCap(); Power.Unit = "W";
            uint pmn, pmx;
            defPowerMw = Nvml.PowerDefault(g.H) ?? 0;
            if (!Nvml.PowerSane(defPowerMw)) defPowerMw = 0;   // v1.56: o "restaurar padrao" nao manda valor falso ao driver
            bool pr = Nvml.PowerRange(g.H, out pmn, out pmx);
            bool prSane = pr && Nvml.PowerSane(pmn) && Nvml.PowerSane(pmx);
            if (prSane && pmx > pmn)
            {
                Power.Ok = true; Power.Min = (int)(pmn / 1000); Power.Max = (int)(pmx / 1000); Power.Def = (int)(defPowerMw / 1000);
                uint? pl = Nvml.PowerLimit(g.H);
                Power.Cur = pl.HasValue ? (int)(pl.Value / 1000) : Power.Max;
            }
            else Power.Why = pr && !prSane ? "power limit not reported by the driver (common on laptops: the maker controls the TDP)"
                                           : "fixed power limit on this card (normal on laptops: the manufacturer locks the TDP)";
            Temp = new OcCap(); Temp.Unit = "\u00B0C";
            uint? tmin = Nvml.TempThr(g.H, 4), tmax = Nvml.TempThr(g.H, 6), tcur = Nvml.TempThr(g.H, 5);
            if (tcur.HasValue)
            {
                Temp.Ok = true; Temp.Min = tmin.HasValue ? (int)tmin.Value : 60; Temp.Max = tmax.HasValue ? (int)tmax.Value : 95;
                if ((int)tcur.Value > Temp.Max) Temp.Max = (int)tcur.Value;
                if ((int)tcur.Value < Temp.Min) Temp.Min = (int)tcur.Value;
                // v1.71: o NVML nao informa o limite de fabrica: vale o que estava na placa antes de o BunoTunner mudar (guardado em SetTemp). Antes o
                // "original" era o valor atual a cada leitura, e o "Reset all" podia manter o limite mudado
                Temp.Cur = (int)tcur.Value; int t0; defTemp = int.TryParse(Settings.Get(TKey, ""), out t0) && t0 >= 40 && t0 <= 120 ? t0 : Temp.Cur; Temp.Def = defTemp;
            }
            else Temp.Why = "temperature limit not adjustable on this card";
        }
        static string Hint(string r)
        {
            if (r.StartsWith("FAILED"))
                return r + "  |  Tip: on laptops the manufacturer (BIOS/vBIOS) may block overclocking; update the NVIDIA driver and try smaller values. The \"Lock clock\" section usually works anyway.";
            return r;
        }
        public override string SetCore(int v)
        {
            string r = Hint(g.SetClockOffset(true, v));
            int? rc = Nvml.GpcOffset(g.H);
            return r.StartsWith("OK") && rc.HasValue ? r + "  [driver reads " + rc.Value + "]" : r;
        }
        public override string SetMem(int v)
        {
            string r = Hint(g.SetClockOffset(false, v));
            int? rm = Nvml.MemOffset(g.H);
            return r.StartsWith("OK") && rm.HasValue ? r + "  [driver reads " + (rm.Value / Gpu.MemFactor) + "]" : r;
        }
        public override string SetPower(int v)
        {
            if (!Power.Ok) return "not supported on this card";
            int r = Nvml.SetPower(g.H, (uint)(v * 1000));
            return r == 0 ? "OK" : Nvml.Err(r);
        }
        public override string SetTemp(int v)
        {
            if (!Temp.Ok) return "not supported on this card";
            uint? now = Nvml.TempThr(g.H, 5);
            if (now.HasValue && (int)now.Value != v && Settings.Get(TKey, "").Length == 0) Settings.Set(TKey, now.Value.ToString());   // o valor de antes da 1a mudanca
            int r = Nvml.SetTempThr(g.H, 5, v);
            return r == 0 ? "OK" : Nvml.Err(r);
        }
        public override string ResetAll()
        {
            string a = g.SetClockOffset(true, 0), b = g.SetClockOffset(false, 0); int p = 0, t = 0;
            if (defPowerMw > 0) p = Nvml.SetPower(g.H, defPowerMw);
            if (defTemp > 0) t = Nvml.SetTempThr(g.H, 5, defTemp);
            int u1 = Nvml.UnlockGpu(g.H), u2 = Nvml.UnlockMem(g.H);
            // v1.71: confere lendo a placa (antes dizia "Original values restored" mesmo com erro). O que a placa nem deixa mudar nao conta
            List<string> l = new List<string>();
            int? c = Nvml.GpcOffset(g.H), m = Nvml.MemOffset(g.H); uint? pl = Nvml.PowerLimit(g.H), tl = Nvml.TempThr(g.H, 5);
            if (c.HasValue && c.Value != 0) l.Add("core clock still at " + (c.Value > 0 ? "+" : "") + c.Value + " MHz (" + a + ")");
            if (m.HasValue && m.Value != 0) l.Add("memory clock still at " + (m.Value > 0 ? "+" : "") + m.Value / Gpu.MemFactor + " MHz (" + b + ")");
            if (Power.Ok && defPowerMw > 0 && pl.HasValue && Math.Abs((long)pl.Value - defPowerMw) > 1000) l.Add("power limit still at " + pl.Value / 1000 + " W (" + Nvml.Err(p) + ")");
            if (Temp.Ok && defTemp > 0 && tl.HasValue && (int)tl.Value != defTemp) l.Add("temperature limit still at " + tl.Value + " \u00B0C (" + Nvml.Err(t) + ")");
            else Settings.Set(TKey, "");
            if (u1 != 0 && u1 != NvNotSup && u1 != -999) l.Add("core clock lock: " + Nvml.Err(u1));
            if (u2 != 0 && u2 != NvNotSup && u2 != -999) l.Add("memory clock lock: " + Nvml.Err(u2));
            return l.Count == 0 ? "OK" : string.Join("; ", l.ToArray());
        }
        public const int NvNotSup = 3;   // NVML_ERROR_NOT_SUPPORTED
        string TKey { get { return "nv.temp0." + g.Name + "#" + g.NvIndex; } }
        public override List<VoltCtl> Volts()
        {
            List<VoltCtl> l = new List<VoltCtl>();
            VoltCtl c = new VoltCtl(); c.Key = "boost"; c.Name = "Voltage Boost"; c.Unit = "%"; c.Min = 0; c.Max = 100; c.Def = 0;
            c.Tip = "Lets the card use the highest steps of the voltage curve (the same \"Core Voltage %\" as Afterburner). It doesn't lock a voltage.";
            string e; int? b = NvApi.GetBoost(g.NvApiIndex, out e);
            if (b.HasValue) { c.Ok = true; c.Cur = Math.Max(0, Math.Min(100, b.Value)); } else c.Why = e ?? GpuOc.NotSup;
            l.Add(c);
            return l;
        }
        public override string SetVolts(List<KeyValuePair<string, int>> v)
        {
            foreach (KeyValuePair<string, int> k in v)
                if (k.Key == "boost") { string e = NvApi.SetBoost(g.NvApiIndex, k.Value); return e == null ? "OK (NvAPI)" : "Failed: " + e; }
            return GpuOc.NotSup;
        }
        public override string ResetVolts() { string e = NvApi.SetBoost(g.NvApiIndex, 0); return e == null ? "OK" : "Failed: " + e; }
        public override double? CoreVolt() { return NvApi.CoreVolt(g.NvApiIndex); }
    }
}
