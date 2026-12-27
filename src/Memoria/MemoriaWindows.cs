// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  v1.69: uso de RAM lido direto do Windows e trava do SMBus com tempo limite
// =====================================================================
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Threading;

namespace BunoTunner
{
    // Uso de RAM e de memoria virtual pelo Windows (GlobalMemoryStatusEx, a mesma conta do LibreHardwareMonitor). Antes so vinha do LHM,
    // na mesma etapa que le o SPD dos pentes: se o SMBus travasse, o uso de RAM sumia do overlay e das listas. Os grupos e nomes sao os
    // mesmos, entao o que ja estava salvo (overlay, alertas, bandeja, graficos) continua valendo.
    static class WinMem
    {
        [StructLayout(LayoutKind.Sequential)]
        struct St { public uint Len, Load; public ulong TotPhys, AvPhys, TotPage, AvPage, TotVirt, AvVirt, AvExt; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref St m);

        public const string Total = "RAM - Total Memory", Virtual = "RAM - Virtual Memory";
        static readonly object lk = new object();
        static St last; static bool ok; static int at; static bool have;

        static bool Read(out St s)
        {
            lock (lk)
            {
                int now = Environment.TickCount;
                if (!have || unchecked(now - at) >= 50 || unchecked(now - at) < 0)   // uma leitura por passada para os 6 sensores
                {
                    have = true; at = now; ok = false;
                    try { St m = new St(); m.Len = (uint)Marshal.SizeOf(typeof(St)); if (GlobalMemoryStatusEx(ref m) && m.TotPhys > 0) { last = m; ok = true; } }
                    catch (Exception) { }
                }
                s = last; return ok;
            }
        }
        // k: 0 = em uso (GB), 1 = livre (GB), 2 = uso (%)
        public static float? Calc(ulong total, ulong free, int k)
        {
            if (total == 0) return null;
            if (free > total) free = total;
            const double GB = 1073741824.0;
            return k == 0 ? (float)((total - free) / GB) : k == 1 ? (float)(free / GB) : (float)(100.0 - 100.0 * free / total);
        }
        static float? Get(bool virt, int k)
        {
            St s; if (!Read(out s)) return null;
            return virt ? Calc(s.TotPage, s.AvPage, k) : Calc(s.TotPhys, s.AvPhys, k);
        }
        public static List<Sn> Sensors()
        {
            List<Sn> l = new List<Sn>();
            foreach (bool v in new bool[] { false, true })
                for (int k = 0; k < 3; k++)
                {
                    bool vv = v; int kk = k;
                    Sn s = new Sn();
                    s.Group = v ? Virtual : Total; s.Name = k == 0 ? "Memory Used" : k == 1 ? "Memory Available" : "Memory"; s.Type = k == 2 ? "Load" : "Data";
                    s.Get = delegate { return Get(vv, kk); };
                    l.Add(s);
                }
            return l;
        }
        // os dois "aparelhos" do LHM que estes sensores substituem (os pentes continuam vindo do LHM)
        public static bool Replaces(string hwType, string hwName) { return hwType == "Memory" && (hwName == "Total Memory" || hwName == "Virtual Memory"); }
    }

    // Trava do SMBus dividida entre os programas de sensores e de RGB. A biblioteca do SPD que vem com o LibreHardwareMonitor 0.9.6
    // (BlackSharp.Core 1.0.7) espera por ela SEM limite de tempo: se outro programa nao soltar, quem chamou fica preso para sempre. Aqui a
    // trava e pega antes, com limite; a biblioteca, chamada na mesma thread, passa direto (a trava do Windows e recursiva).
    sealed class Smbus : IDisposable
    {
        const string Name = "Global\\Access_SMBUS.HTP.Method";
        static Mutex mx; static readonly object lk = new object();
        bool held;
        Smbus(bool h) { held = h; }

        static Mutex Open()
        {
            lock (lk)
            {
                if (mx != null) return mx;
                // so ABRE (nao cria): o da biblioteca e criado com acesso para todos; um criado aqui teria acesso restrito.
                // v1.70 (H7): TryOpenExisting: a trava que ainda nao existe e normal e nao vira mais uma excecao no relatorio
                Mutex m;
                try { if (Mutex.TryOpenExisting(Name, MutexRights.Synchronize | MutexRights.Modify, out m)) mx = m; else return null; } catch (Exception) { }
                if (mx == null) { try { if (Mutex.TryOpenExisting(Name, MutexRights.Synchronize, out m)) mx = m; } catch (Exception) { } }
                return mx;
            }
        }
        // null = ocupado. Usar e soltar (Dispose) na MESMA thread
        public static Smbus Take(int ms) { return Take(Open(), ms); }
        public static Smbus Take(Mutex m, int ms)
        {
            if (m == null) return new Smbus(false);   // ninguem criou a trava ainda: ninguem esta usando
            try { return m.WaitOne(ms) ? new Smbus(true) { own = m } : null; }
            catch (AbandonedMutexException) { return new Smbus(true) { own = m }; }   // o outro programa fechou sem soltar: agora e nossa
            catch (Exception) { return null; }
        }
        // v1.75: a trava do chip da placa-mae (ventoinhas). A biblioteca espera so 10 ms por ela e, se nao consegue, ignora o comando SEM avisar:
        // quem manda na ventoinha pega antes, na mesma thread (a trava aceita ser pega de novo por quem ja a tem)
        static Mutex isa;
        public static Smbus Isa(int ms)
        {
            lock (lk) if (isa == null) { Mutex m; try { if (Mutex.TryOpenExisting("Global\\Access_ISABUS.HTP.Method", MutexRights.Synchronize | MutexRights.Modify, out m)) isa = m; } catch (Exception) { } }
            return Take(isa, ms);
        }
        Mutex own;
        public void Dispose() { if (!held) return; held = false; try { own.ReleaseMutex(); } catch (Exception) { } }
    }
}
