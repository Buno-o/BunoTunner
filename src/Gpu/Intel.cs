// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Intel: IGCL (ControlLib.dll) e overclock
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
    // ---------- Intel Arc / Graphics: biblioteca IGCL (ControlLib.dll, instalada com o driver Intel) ----------
    static class Igcl
    {
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibrary(string f);
        [DllImport("kernel32", CharSet = CharSet.Ansi, ExactSpelling = true)] static extern IntPtr GetProcAddress(IntPtr h, string n);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate uint DInit(IntPtr args, out IntPtr api);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate uint DEnum(IntPtr api, ref uint count, IntPtr devs);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate uint DProps(IntPtr dev, IntPtr props);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate uint DDev(IntPtr dev);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate uint DSetD(IntPtr dev, double v);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate uint DGetD(IntPtr dev, out double v);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate uint DFans(IntPtr dev, ref uint count, IntPtr fans);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate uint DFanSet(IntPtr fan, IntPtr speed);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate uint DFanDef(IntPtr fan);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate uint DFanGet(IntPtr fan, int units, out int speed);

        static bool tried, ok; static IntPtr api;
        public static string Error = "";
        public static DProps GetProps; public static DDev Waiver, ResetDef;
        public static DSetD SetGpuF, SetVramF, SetPow, SetTemp; public static DGetD GetGpuF, GetVramF, GetPow, GetTemp;
        public static DFans EnumFans; public static DFanSet FanFixed; public static DFanDef FanDefault; public static DFanGet FanGet;
        // funcoes V2 (drivers novos / Arc B-series): unidades vem de ctl_oc_properties_t
        public static DSetD SetGpuF2, SetVramSpd2, SetPow2, SetTemp2; public static DGetD GetGpuF2, GetVramSpd2, GetPow2, GetTemp2;
        public static DSetD SetVolt, SetVolt2; public static DGetD GetVolt, GetVolt2;   // offset de tensao do nucleo
        static List<IntPtr> devs = new List<IntPtr>();
        static HashSet<IntPtr> usedDev = new HashSet<IntPtr>();

        static T Fn<T>(IntPtr lib, string name) where T : class
        {
            IntPtr p = GetProcAddress(lib, name);
            return p == IntPtr.Zero ? null : (Marshal.GetDelegateForFunctionPointer(p, typeof(T)) as T);
        }

        public static bool LibFound;
        static IntPtr FindLib()
        {
            IntPtr h = LoadLibrary(SysDll.Caminho("ControlLib.dll"));   // v1.66: caminho completo do System32 (antes so o nome)
            if (h != IntPtr.Zero) return h;
            try
            {
                string repo = Path.Combine(Environment.GetEnvironmentVariable("WINDIR") ?? @"C:\Windows", @"System32\DriverStore\FileRepository");
                if (Directory.Exists(repo))
                    foreach (string f in Directory.GetFiles(repo, "ControlLib.dll", SearchOption.AllDirectories))
                    {
                        h = LoadLibrary(f);
                        if (h != IntPtr.Zero) return h;
                    }
            }
            catch (Exception) { }
            return IntPtr.Zero;
        }

        static bool Init()
        {
            if (tried) return ok;
            tried = true;
            try
            {
                IntPtr lib = FindLib();
                LibFound = lib != IntPtr.Zero;   // v1.56: a DLL pode estar so no DriverStore (o relatorio olhava so o System32)
                if (lib == IntPtr.Zero) { Error = "ControlLib.dll not found (install the latest Intel Arc / Graphics driver)"; return false; }
                DInit init = Fn<DInit>(lib, "ctlInit");
                DEnum en = Fn<DEnum>(lib, "ctlEnumerateDevices");
                GetProps = Fn<DProps>(lib, "ctlOverclockGetProperties");
                Waiver = Fn<DDev>(lib, "ctlOverclockWaiverSet");
                ResetDef = Fn<DDev>(lib, "ctlOverclockResetToDefault");
                SetGpuF = Fn<DSetD>(lib, "ctlOverclockGpuFrequencyOffsetSet"); GetGpuF = Fn<DGetD>(lib, "ctlOverclockGpuFrequencyOffsetGet");
                SetVramF = Fn<DSetD>(lib, "ctlOverclockVramFrequencyOffsetSet"); GetVramF = Fn<DGetD>(lib, "ctlOverclockVramFrequencyOffsetGet");
                SetPow = Fn<DSetD>(lib, "ctlOverclockPowerLimitSet"); GetPow = Fn<DGetD>(lib, "ctlOverclockPowerLimitGet");
                SetTemp = Fn<DSetD>(lib, "ctlOverclockTemperatureLimitSet"); GetTemp = Fn<DGetD>(lib, "ctlOverclockTemperatureLimitGet");
                EnumFans = Fn<DFans>(lib, "ctlEnumFans"); FanFixed = Fn<DFanSet>(lib, "ctlFanSetFixedSpeedMode");
                FanDefault = Fn<DFanDef>(lib, "ctlFanSetDefaultMode"); FanGet = Fn<DFanGet>(lib, "ctlFanGetState");
                SetGpuF2 = Fn<DSetD>(lib, "ctlOverclockGpuFrequencyOffsetSetV2"); GetGpuF2 = Fn<DGetD>(lib, "ctlOverclockGpuFrequencyOffsetGetV2");
                SetVramSpd2 = Fn<DSetD>(lib, "ctlOverclockVramMemSpeedLimitSetV2"); GetVramSpd2 = Fn<DGetD>(lib, "ctlOverclockVramMemSpeedLimitGetV2");
                SetPow2 = Fn<DSetD>(lib, "ctlOverclockPowerLimitSetV2"); GetPow2 = Fn<DGetD>(lib, "ctlOverclockPowerLimitGetV2");
                SetTemp2 = Fn<DSetD>(lib, "ctlOverclockTemperatureLimitSetV2"); GetTemp2 = Fn<DGetD>(lib, "ctlOverclockTemperatureLimitGetV2");
                SetVolt = Fn<DSetD>(lib, "ctlOverclockGpuVoltageOffsetSet"); GetVolt = Fn<DGetD>(lib, "ctlOverclockGpuVoltageOffsetGet");
                SetVolt2 = Fn<DSetD>(lib, "ctlOverclockGpuMaxVoltageOffsetSetV2"); GetVolt2 = Fn<DGetD>(lib, "ctlOverclockGpuMaxVoltageOffsetGetV2");
                if (init == null || en == null) { Error = "IGCL incomplete"; return false; }

                IntPtr args = Marshal.AllocHGlobal(64);
                for (int i = 0; i < 64; i += 8) Marshal.WriteInt64(args, i, 0);
                Marshal.WriteInt32(args, 0, 36);          // Size
                Marshal.WriteByte(args, 4, 0);            // Version
                Marshal.WriteInt32(args, 8, 0x00010000);  // AppVersion 1.0
                uint r = init(args, out api);
                Marshal.FreeHGlobal(args);
                if (r != 0 || api == IntPtr.Zero) { Error = "ctlInit error 0x" + r.ToString("X"); return false; }
                uint n = 0;
                r = en(api, ref n, IntPtr.Zero);
                if (r != 0 || n == 0 || n > 16) { Error = "no Intel device (ctlEnumerateDevices 0x" + r.ToString("X") + ")"; return false; }
                IntPtr arr = Marshal.AllocHGlobal((int)n * IntPtr.Size);
                try
                {
                    for (int i = 0; i < (int)n * IntPtr.Size; i++) Marshal.WriteByte(arr, i, 0);
                    r = en(api, ref n, arr);
                    if (r != 0) { Error = "ctlEnumerateDevices 0x" + r.ToString("X"); return false; }
                    for (int i = 0; i < (int)n; i++) { IntPtr d = Marshal.ReadIntPtr(arr, i * IntPtr.Size); if (d != IntPtr.Zero) devs.Add(d); }
                }
                finally { Marshal.FreeHGlobal(arr); }
                ok = devs.Count > 0;
            }
            catch (Exception ex) { Error = "IGCL: " + ex.Message; ok = false; }
            return ok;
        }

        // le o bloco ctl_oc_control_info_t (48 bytes) em offset 'o'
        public static bool Info(IntPtr p, int o, out double mn, out double mx, out double df, out int units)
        {
            mn = mx = df = 0; units = 0;
            if (Marshal.ReadByte(p, o) == 0) return false;
            units = Marshal.ReadInt32(p, o + 4);
            mn = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(p, o + 8));
            mx = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(p, o + 16));
            df = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(p, o + 32));
            return !double.IsNaN(mn) && !double.IsNaN(mx) && mx >= mn && Math.Abs(mn) < 1e7 && Math.Abs(mx) < 1e7;
        }

        public static GpuOc Attach(Gpu g, out string why)
        {
            why = "";
            if (!Init()) { why = Error; return null; }
            if (GetProps == null) { why = "IGCL without Overclock"; return null; }
            foreach (IntPtr d in devs)
            {
                if (usedDev.Contains(d)) continue;
                IntPtr buf = Marshal.AllocHGlobal(2048);
                try
                {
                    // ctl_oc_properties_t: versao 1 = 440 bytes (com vramMemSpeedLimit); versao 0 = 296 bytes
                    int[][] tries = { new int[] { 440, 1 }, new int[] { 296, 0 }, new int[] { 248, 0 }, new int[] { 344, 0 }, new int[] { 200, 0 } };
                    foreach (int[] t in tries)
                    {
                        int sz = t[0];
                        for (int i = 0; i < 2048; i += 8) Marshal.WriteInt64(buf, i, 0);
                        Marshal.WriteInt32(buf, 0, sz); Marshal.WriteByte(buf, 4, (byte)t[1]);
                        if (GetProps(d, buf) == 0 && Marshal.ReadByte(buf, 5) != 0)
                        {
                            usedDev.Add(d);
                            IntelOc oc = new IntelOc(d, sz, t[1]);
                            oc.Refresh();
                            return oc;
                        }
                    }
                }
                catch (Exception ex) { why = "IGCL: " + ex.Message; }
                finally { Marshal.FreeHGlobal(buf); }
            }
            if (why.Length == 0) why = "the Intel driver did not enable overclocking for this GPU (dedicated Arc only; integrated graphics do not have it)";
            return null;
        }
    }

    class IntelOc : GpuOc
    {
        IntPtr dev; int propSize, propVer; bool waived; IntPtr fan; bool fanTried;
        double pScale = 1.0, mScale = 1.0;
        bool memSpeed;   // memoria pela funcao V2 de velocidade absoluta (a de offset foi descontinuada pela Intel)
        public IntelOc(IntPtr d, int size, int ver) { dev = d; propSize = size; propVer = ver; Backend = "Intel (IGCL)"; }
        static string UnitName(int u) { switch (u) { case 0: return "MHz"; case 1: return "GT/s"; case 2: return "MT/s"; case 4: case 10: return "W"; case 5: return "\u00B0C"; case 11: return "%"; case 12: return "Mbps"; case 13: return "mV"; default: return ""; } }

        OcCap FromInfo(IntPtr p, int o, string unit, bool isPower)
        {
            OcCap c = new OcCap(); c.Unit = unit;
            double mn, mx, df; int u;
            if (!Igcl.Info(p, o, out mn, out mx, out df, out u)) return c;
            double sc = 1.0;
            if (isPower && u == 10) sc = 1000.0;   // milliwatts -> W
            if (u == 12 || u == 1) sc = 0.001;     // GBps / GT/s -> mostrados x1000 (inteiros sem perder precisao)
            if (isPower) pScale = sc;
            string un = UnitName(u); if (un.Length > 0) unit = un; c.Unit = unit;
            c.Ok = true; c.Min = (int)Math.Round(mn / sc); c.Max = (int)Math.Round(mx / sc); c.Def = (int)Math.Round(df / sc); c.Cur = c.Def;
            return c;
        }

        public override void Refresh()
        {
            IntPtr buf = Marshal.AllocHGlobal(2048);
            try
            {
                for (int i = 0; i < 2048; i += 8) Marshal.WriteInt64(buf, i, 0);
                Marshal.WriteInt32(buf, 0, propSize); Marshal.WriteByte(buf, 4, (byte)propVer);   // v1.75: a mesma versao que o driver aceitou (com 0 a velocidade da memoria nao vinha)
                uint r = Igcl.GetProps(dev, buf);
                if (r == 0)
                {
                    Core = FromInfo(buf, 8, "MHz", false);
                    Power = FromInfo(buf, 8 + 192, "W", true);
                    Temp = FromInfo(buf, 8 + 240, "\u00B0C", false);
                    memSpeed = false;
                    if (propVer >= 1 && propSize >= 344 && Igcl.SetVramSpd2 != null)
                    {
                        Mem = FromInfo(buf, 296, "Mbps", false);   // vramMemSpeedLimit (absoluto)
                        if (Mem.Ok) { memSpeed = true; mScale = Mem.Unit == "Mbps" || Mem.Unit == "GT/s" ? 0.001 : 1.0; if (Mem.Unit == "GT/s") Mem.Unit = "MT/s"; }
                    }
                    if (!memSpeed) Mem = FromInfo(buf, 8 + 96, "MHz", false);   // vramFrequencyOffset (drivers antigos)
                }
            }
            catch (Exception) { }
            finally { Marshal.FreeHGlobal(buf); }
            double v;
            try
            {
                Igcl.DGetD gC = Igcl.GetGpuF2 ?? Igcl.GetGpuF, gP = Igcl.GetPow2 ?? Igcl.GetPow, gT = Igcl.GetTemp2 ?? Igcl.GetTemp;
                Igcl.DGetD gM = memSpeed ? Igcl.GetVramSpd2 : Igcl.GetVramF;
                if (Core.Ok && gC != null && gC(dev, out v) == 0) Core.Cur = (int)Math.Round(v);
                if (Mem.Ok && gM != null && gM(dev, out v) == 0) Mem.Cur = (int)Math.Round(v / (memSpeed ? mScale : 1.0));
                if (Power.Ok && gP != null && gP(dev, out v) == 0) Power.Cur = (int)Math.Round(v / pScale);
                if (Temp.Ok && gT != null && gT(dev, out v) == 0) Temp.Cur = (int)Math.Round(v);
            }
            catch (Exception) { }
            string why = "this setting is not exposed by this GPU's Intel driver";
            if (!Core.Ok) Core.Why = why; if (!Mem.Ok) Mem.Why = why; if (!Power.Ok) Power.Why = why; if (!Temp.Ok) Temp.Why = why;
            Note = "Intel IGCL (experimental): the Intel driver validates the limits; out-of-range values are rejected.";
            TryFan();
        }

        void TryFan()
        {
            if (fanTried) return;
            fanTried = true;
            try
            {
                if (Igcl.EnumFans == null || Igcl.FanFixed == null) return;
                uint n = 0;
                if (Igcl.EnumFans(dev, ref n, IntPtr.Zero) != 0 || n == 0 || n > 8) return;
                IntPtr arr = Marshal.AllocHGlobal((int)n * IntPtr.Size);
                try
                {
                    for (int i = 0; i < (int)n * IntPtr.Size; i++) Marshal.WriteByte(arr, i, 0);
                    if (Igcl.EnumFans(dev, ref n, arr) == 0) { fan = Marshal.ReadIntPtr(arr, 0); CanFan = fan != IntPtr.Zero; }
                }
                finally { Marshal.FreeHGlobal(arr); }
            }
            catch (Exception) { }
        }

        string Waiver()
        {
            if (waived) return null;
            try { if (Igcl.Waiver != null) { uint r = Igcl.Waiver(dev); if (r != 0) return "ctlOverclockWaiverSet 0x" + r.ToString("X"); } }
            catch (Exception ex) { return ex.Message; }
            waived = true; return null;
        }
        string Do(Igcl.DSetD f, double v, string nome)
        {
            string w = Waiver();
            if (w != null) return "Failed: " + w;
            if (f == null) return "Failed: function missing";
            try { uint r = f(dev, v); return r == 0 ? "OK (IGCL)" : "Failed: " + nome + " error 0x" + r.ToString("X"); }
            catch (Exception ex) { return "Failed: " + ex.Message; }
        }
        // usa a funcao V2 quando o driver tem (Arc B-series e drivers novos); se ela falhar, tenta a antiga
        string Do2(Igcl.DSetD f2, Igcl.DSetD f1, double v, string nome)
        {
            if (f2 != null) { string r = Do(f2, v, nome + "V2"); if (GpuOc.IsOk(r) || f1 == null) return r; }
            return Do(f1, v, nome);
        }
        public override string SetCore(int v) { return Core.Ok ? Do2(Igcl.SetGpuF2, Igcl.SetGpuF, v, "GpuFrequencyOffset") : GpuOc.NotSup; }
        public override string SetMem(int v)
        {
            if (!Mem.Ok) return GpuOc.NotSup;
            if (memSpeed) { string r = Do(Igcl.SetVramSpd2, v * mScale, "VramMemSpeedLimitV2"); return GpuOc.IsOk(r) ? r + " (takes effect after restarting the PC)" : r; }
            return Do(Igcl.SetVramF, v, "VramFrequencyOffset");
        }
        public override string SetPower(int v) { return Power.Ok ? Do2(Igcl.SetPow2, Igcl.SetPow, v * pScale, "PowerLimit") : GpuOc.NotSup; }
        public override string SetTemp(int v) { return Temp.Ok ? Do2(Igcl.SetTemp2, Igcl.SetTemp, v, "TemperatureLimit") : GpuOc.NotSup; }
        // offset de tensao do nucleo (ctl_oc_properties_t.gpuVoltageOffset, logo depois do gpuFrequencyOffset)
        public override List<VoltCtl> Volts()
        {
            List<VoltCtl> l = new List<VoltCtl>();
            if (Igcl.SetVolt2 == null && Igcl.SetVolt == null) return l;
            IntPtr buf = Marshal.AllocHGlobal(2048);
            try
            {
                for (int i = 0; i < 2048; i += 8) Marshal.WriteInt64(buf, i, 0);
                Marshal.WriteInt32(buf, 0, propSize); Marshal.WriteByte(buf, 4, (byte)propVer);   // v1.75: a mesma versao que o driver aceitou (com 0 a velocidade da memoria nao vinha)
                if (Igcl.GetProps(dev, buf) != 0) return l;
                double mn, mx, df; int u;
                if (!Igcl.Info(buf, 56, out mn, out mx, out df, out u) || mx <= mn) return l;
                VoltCtl c = new VoltCtl(); c.Key = "v"; c.Name = "Voltage offset"; c.Unit = u == 11 ? "%" : "mV"; c.Ok = true;
                c.Min = (int)Math.Round(mn); c.Max = (int)Math.Round(mx); c.Def = (int)Math.Round(df); c.Cur = c.Def;
                double v; Igcl.DGetD gv = Igcl.GetVolt2 ?? Igcl.GetVolt;
                try { if (gv != null && gv(dev, out v) == 0) c.Cur = Math.Max(c.Min, Math.Min(c.Max, (int)Math.Round(v))); } catch (Exception) { }
                c.Tip = "Same \"Voltage Offset\" control as Intel Graphics Software / Arc Control. Units and range come from the driver.";
                l.Add(c);
            }
            catch (Exception) { }
            finally { Marshal.FreeHGlobal(buf); }
            return l;
        }
        public override string SetVolts(List<KeyValuePair<string, int>> v)
        {
            foreach (KeyValuePair<string, int> k in v) if (k.Key == "v") return Do2(Igcl.SetVolt2, Igcl.SetVolt, k.Value, "GpuVoltageOffset");
            return GpuOc.NotSup;
        }
        public override string ResetVolts()
        {
            List<VoltCtl> l = Volts(); if (l.Count == 0) return "OK";
            List<KeyValuePair<string, int>> v = new List<KeyValuePair<string, int>>(); v.Add(new KeyValuePair<string, int>("v", l[0].Def));
            return SetVolts(v);
        }
        public override string VoltNote() { return "The Intel driver didn't expose the voltage offset for this card (update the driver; dedicated Arc only)."; }
        public override string ResetAll()
        {
            try { if (Igcl.ResetDef != null && Igcl.ResetDef(dev) == 0) { if (Mem.Ok) { string rm = SetMem(memSpeed ? Mem.Def : 0); if (!GpuOc.IsOk(rm)) return "Memory: " + rm; } return "OK"; } }   // v1.75: o reset da Intel nao inclui a memoria
            catch (Exception) { }
            string a = SetCore(0), b = memSpeed ? (Mem.Ok ? SetMem(Mem.Def) : "") : SetMem(0);
            if (Power.Ok) SetPower(Power.Def); if (Temp.Ok) SetTemp(Temp.Def);
            return GpuOc.IsOk(a) || GpuOc.IsOk(b) ? "OK" : "Failed";
        }
        public override string SetFan(int pct)
        {
            TryFan();
            if (fan == IntPtr.Zero) return "The Intel card does not expose fan control.";
            IntPtr p = Marshal.AllocHGlobal(32);
            try
            {
                for (int i = 0; i < 32; i += 8) Marshal.WriteInt64(p, i, 0);
                Marshal.WriteInt32(p, 0, 16); Marshal.WriteInt32(p, 8, pct); Marshal.WriteInt32(p, 12, 1); // 1 = percentual
                uint r = Igcl.FanFixed(fan, p);
                return r == 0 ? "OK (IGCL): fan at " + pct + "%" : "Failed: ctlFanSetFixedSpeedMode error 0x" + r.ToString("X");
            }
            catch (Exception ex) { return "Failed: " + ex.Message; }
            finally { Marshal.FreeHGlobal(p); }
        }
        public override string FanAuto()
        {
            if (fan == IntPtr.Zero || Igcl.FanDefault == null) return "Failed";
            try { return Igcl.FanDefault(fan) == 0 ? "OK" : "Failed"; } catch (Exception) { return "Failed"; }
        }
        public override int? FanPct()
        {
            if (fan == IntPtr.Zero || Igcl.FanGet == null) return null;
            try { int s; if (Igcl.FanGet(fan, 1, out s) == 0 && s >= 0) return s; } catch (Exception) { }
            return null;
        }
        public override int? FanRpm()
        {
            if (fan == IntPtr.Zero || Igcl.FanGet == null) return null;
            try { int s; if (Igcl.FanGet(fan, 0, out s) == 0 && s >= 0) return s; } catch (Exception) { }
            return null;
        }
    }
}
