// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  v1.66: erros de hardware do Windows (WHEA) durante os testes do Benchmark e aviso de "o PC reiniciou durante o teste".
//  SO durante os testes (e, ao abrir o Benchmark, so se ficou o marcador de teste): nada roda fora disso e o relatorio nao le estes registros.
// =====================================================================
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Th = System.Threading;

namespace BunoTunner
{
    // leitura do log "System" do Windows (so leitura). EventLogReader e usado por reflexao: o compilador do Mono nao tem essas classes,
    // e onde elas nao existem a leitura so devolve null (= nao mostra nada)
    static class EvLog
    {
        static Type tQ, tR, tP; static bool tried;
        static bool Init()
        {
            if (tried) return tQ != null;
            tried = true;
            try
            {
                Assembly a = typeof(System.Linq.Enumerable).Assembly;   // System.Core
                tQ = a.GetType("System.Diagnostics.Eventing.Reader.EventLogQuery");
                tR = a.GetType("System.Diagnostics.Eventing.Reader.EventLogReader");
                tP = a.GetType("System.Diagnostics.Eventing.Reader.PathType");
            }
            catch (Exception) { }
            if (tR == null || tP == null) tQ = null;
            return tQ != null;
        }
        // eventos de um provedor depois de 'desdeUtc': { id, hora local }. null = nao foi possivel ler o log
        public static List<KeyValuePair<int, DateTime>> Read(string provider, DateTime desdeUtc, int max)
        {
            if (!Init()) return null;
            string xp = "*[System[Provider[@Name='" + provider + "'] and TimeCreated[@SystemTime>='" +
                desdeUtc.ToString("yyyy'-'MM'-'dd'T'HH':'mm':'ss'.'fff", CultureInfo.InvariantCulture) + "Z']]]";
            object rd = null;
            try
            {
                object q = Activator.CreateInstance(tQ, new object[] { "System", Enum.ToObject(tP, 1), xp });   // PathType.LogName
                rd = Activator.CreateInstance(tR, new object[] { q });
                MethodInfo next = tR.GetMethod("ReadEvent", Type.EmptyTypes);
                List<KeyValuePair<int, DateTime>> r = new List<KeyValuePair<int, DateTime>>();
                while (r.Count < max)
                {
                    object e = next.Invoke(rd, null);
                    if (e == null) break;
                    try
                    {
                        Type te = e.GetType();
                        int id = Convert.ToInt32(te.GetProperty("Id").GetValue(e, null));
                        object tc = te.GetProperty("TimeCreated").GetValue(e, null);
                        r.Add(new KeyValuePair<int, DateTime>(id, tc is DateTime ? (DateTime)tc : DateTime.Now));
                    }
                    finally { IDisposable d = e as IDisposable; if (d != null) d.Dispose(); }
                }
                return r;
            }
            catch (Exception) { return null; }
            finally { IDisposable d = rd as IDisposable; if (d != null) { try { d.Dispose(); } catch (Exception) { } } }
        }
    }

    // contador de erros de hardware do Windows (provedor Microsoft-Windows-WHEA-Logger) durante um teste: le a cada ~5 s
    static class Whea
    {
        const string Provider = "Microsoft-Windows-WHEA-Logger";
        static readonly object lk = new object();
        static List<KeyValuePair<int, DateTime>> evs = new List<KeyValuePair<int, DateTime>>();
        static bool ok; static DateTime desde; static Th.Timer tm; static int busy, gen;

        public static void Start()
        {
            Stop();
            lock (lk) { evs = new List<KeyValuePair<int, DateTime>>(); ok = false; desde = DateTime.UtcNow; gen++; }
            int g = gen;
            tm = new Th.Timer(delegate { Poll(g); }, null, 1500, 5000);
        }
        public static void Stop() { Th.Timer t = tm; tm = null; if (t != null) { try { t.Dispose(); } catch (Exception) { } } }
        static void Poll(int g)
        {
            if (Th.Interlocked.Exchange(ref busy, 1) == 1) return;
            try
            {
                DateTime d; lock (lk) d = desde;
                List<KeyValuePair<int, DateTime>> r = EvLog.Read(Provider, d, 1000);
                lock (lk) { if (g != gen) return; if (r != null) { evs = r; ok = true; } }
            }
            catch (Exception) { }
            finally { Th.Interlocked.Exchange(ref busy, 0); }
        }
        public static int Gen { get { lock (lk) return gen; } }
        // resultado final de um teste (le o log mais uma vez, na hora); roda fora da tela. Se outro teste ja comecou, devolve "sem leitura"
        public class Snap { public bool Ok; public int Count; public string Summary = "", Kinds = ""; public DateTime First = DateTime.MaxValue; }
        public static Snap Final(int g)
        {
            Th.SpinWait.SpinUntil(delegate { return Th.Interlocked.CompareExchange(ref busy, 0, 0) == 0; }, 3000);
            Poll(g);
            Snap r = new Snap();
            lock (lk) { if (g != gen) return r; }
            r.Ok = Ok; r.Count = Count; r.Summary = Summary(); r.Kinds = Kinds(); r.First = First;
            lock (lk) { if (g != gen) return new Snap(); }
            return r;
        }
        public static bool Ok { get { lock (lk) return ok; } }   // false = o log nao foi lido (nao mostra contador)
        public static int Count { get { lock (lk) return evs.Count; } }
        public static int CountFatal { get { lock (lk) { int n = 0; foreach (KeyValuePair<int, DateTime> e in evs) if (e.Key == 18) n++; return n; } } }
        public static DateTime First { get { lock (lk) { DateTime f = DateTime.MaxValue; foreach (KeyValuePair<int, DateTime> e in evs) if (e.Value < f) f = e.Value; return f; } } }
        public static string Kind(int id)
        {
            switch (id)
            {
                case 19: return "CPU/cache";
                case 17: return Lang.Pick("PCIe (placa de vídeo/riser)", "PCIe (graphics card/riser)");
                case 47: return Lang.Pick("memória ECC", "ECC memory");
                case 18: return "fatal";
                default: return Lang.Pick("outro", "other");
            }
        }
        // "3 erros corrigidos de CPU/cache (WHEA ID 19)" / "1 de CPU/cache (ID 19), 2 de PCIe (ID 17)"
        public static string Summary()
        {
            Dictionary<int, int> by = new Dictionary<int, int>(); List<int> order = new List<int>();
            lock (lk) foreach (KeyValuePair<int, DateTime> e in evs) { int n; if (!by.TryGetValue(e.Key, out n)) order.Add(e.Key); by[e.Key] = n + 1; }
            if (order.Count == 0) return "";
            if (order.Count == 1)
            {
                int id = order[0], n = by[id];
                if (id == 18) return Lang.Pick(n + " erro(s) fatal(is) de hardware (WHEA ID 18)", n + " fatal hardware error(s) (WHEA ID 18)");
                return Lang.Pick(n + " erro(s) corrigido(s) de " + Kind(id) + " (WHEA ID " + id + ")", n + " corrected " + Kind(id) + " error(s) (WHEA ID " + id + ")");
            }
            List<string> l = new List<string>();
            foreach (int id in order) l.Add(Lang.Pick(by[id] + " de " + Kind(id) + " (ID " + id + ")", by[id] + " " + Kind(id) + " (ID " + id + ")"));
            return string.Join(", ", l.ToArray());
        }
        public static string Kinds()
        {
            List<string> l = new List<string>();
            lock (lk) foreach (KeyValuePair<int, DateTime> e in evs) { string k = Kind(e.Key); if (!l.Contains(k)) l.Add(k); }
            return string.Join(", ", l.ToArray());
        }
    }

    // marcador de teste em andamento no .ini (bench.run = nome|inicio UTC|ultima confirmacao UTC, em ticks):
    // se o PC reiniciar/desligar no meio do teste, ao abrir o Benchmark de novo o programa procura o motivo no log do Windows
    static class BenchMarker
    {
        const string K = "bench.run";
        public static void Set(string name)
        {
            long t = DateTime.UtcNow.Ticks;
            Settings.Set(K, Util.SemSep(name).Replace("|", "/") + "|" + t + "|" + t);
            Settings.Flush();   // grava na hora: o PC pode travar logo em seguida
        }
        public static void Beat()
        {
            string[] p = Settings.Get(K, "").Split('|');
            if (p.Length < 3) return;
            Settings.Set(K, p[0] + "|" + p[1] + "|" + DateTime.UtcNow.Ticks);
        }
        public static void Clear() { if (Settings.Get(K, "").Length == 0) return; Settings.Set(K, ""); Settings.Flush(); }
        public static bool Exists { get { return Settings.Get(K, "").Length > 0; } }
        // procura Kernel-Power 41 / EventLog 6008 depois do inicio do teste. Devolve a mensagem para o usuario ou null (sem aviso)
        // e apaga o marcador nos dois casos. Roda fora da tela (le o log do Windows)
        public static string Check()
        {
            string v = Settings.Get(K, "");
            if (v.Length == 0) return null;
            string[] p = v.Split('|'); long t0, t1;
            string name = p.Length > 0 ? p[0] : "?";
            if (p.Length < 3 || !long.TryParse(p[1], out t0) || !long.TryParse(p[2], out t1) || t0 <= 0) { if (Settings.Get(K, "") == v) Clear(); return null; }
            DateTime ini = new DateTime(t0, DateTimeKind.Utc), last = new DateTime(Math.Max(t0, t1), DateTimeKind.Utc);
            bool achou = false;
            List<KeyValuePair<int, DateTime>> a = EvLog.Read("Microsoft-Windows-Kernel-Power", ini, 200);
            if (a != null) foreach (KeyValuePair<int, DateTime> e in a) if (e.Key == 41) achou = true;
            if (!achou)
            {
                List<KeyValuePair<int, DateTime>> b = EvLog.Read("EventLog", ini, 400);
                if (b != null) foreach (KeyValuePair<int, DateTime> e in b) if (e.Key == 6008) achou = true;
            }
            if (Settings.Get(K, "") == v) Clear();   // (se um teste novo comecou enquanto procurava, o marcador dele fica)
            if (!achou) return null;   // programa fechado a forca (ou log ilegivel): so apaga o marcador
            DateTime lt = last.ToLocalTime();
            return Lang.Pick("O último teste (" + name + ") não terminou: o PC reiniciou/desligou sozinho às " + lt.ToString("HH:mm") + " de " + lt.ToString("dd/MM") + ". Isso costuma ser instabilidade (overclock/undervolt), fonte ou temperatura.",
                "The last test (" + name + ") did not finish: the PC restarted/shut down on its own at " + lt.ToString("HH:mm") + " on " + lt.ToString("dd/MM") + ". This is usually instability (overclock/undervolt), the power supply or temperature.");
        }
    }
}
