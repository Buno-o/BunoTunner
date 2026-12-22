// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  v1.68: le o perfil XMP / EXPO de cada pente pelo SMBus (SO LEITURA), uma vez, em segundo plano (v1.70: na fila, depois do LHM)
// =====================================================================
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using System.Threading;

namespace BunoTunner
{
    sealed class PerfilDoPente
    {
        public int Slot;            // 0..7 (endereco do SPD - 0x50)
        public int TipoSpd;         // byte 2 do SPD: 0x0B DDR3, 0x0C DDR4, 0x12 DDR5
        public string Peca = "";    // part number gravado no SPD (para casar com a lista do Windows)
        public List<PerfilMemoria> Perfis = new List<PerfilMemoria>();
    }

    // Usa a biblioteca do SPD que o LibreHardwareMonitor ja carregou (RAMSPDToolkit) e os barramentos SMBus que ele ja achou, por
    // reflexao (sem mudar o build; se a biblioteca nao estiver la, so nao mostra). Nada e escrito na EEPROM do pente: a unica escrita
    // e a selecao de pagina do SPD (DDR4: 0x36/0x37; DDR5: MR11 do hub), a mesma que o LHM faz ao ler o nome do pente, e no fim volta
    // para a pagina 0. Cada pente e lido segurando o mutex "Global\Access_SMBUS.HTP.Method" (o mesmo do LHM e dos programas de RGB),
    // com tempo limite: se outro programa estiver usando o SMBus, o pente e pulado.
    static class SpdLeitor
    {
        static readonly List<object> mantidos = new List<object>();   // o finalizador do accessor volta a pagina 0: so ao fechar o programa

        // v1.70 (H1): quem le e SO a thread da memoria (SensorHub.MemoryPhase), depois que o LHM terminou de procurar os pentes; as telas e o
        // relatorio so consultam o que ja foi lido (Obter / Nota / Versao). Na v1.69 este leitor abria thread propria junto com a abertura e
        // cruzava com o LHM: a biblioteca pega a trava do barramento dela e depois a do Windows; o leitor ja estava com a do Windows e pedia a
        // do barramento -> as duas threads esperavam para sempre (pentes sem sensores e sem perfil)
        static readonly object trava = new object();
        static List<PerfilDoPente> cache = new List<PerfilDoPente>();   // sempre trocada inteira (nunca alterada depois de publicada)
        static string nota = ""; static bool terminou; static int versao;
        static readonly AutoResetEvent pedido = new AutoResetEvent(false);
        public static volatile bool Ocupado;   // a fase da memoria esta esperando outro programa soltar o SMBus
        public static bool Faltou;             // a ultima leitura pulou algum endereco (SMBus ocupado); so a thread da memoria usa

        public static bool Terminou { get { lock (trava) return terminou; } }
        public static int Versao { get { lock (trava) return versao; } }   // muda a cada leitura terminada (a aba RAM confere a cada segundo)
        // por que nao ha perfil (vazio = tudo lido)
        public static string Nota
        {
            get
            {
                lock (trava)
                {
                    if (terminou) return nota;
                    return Ocupado ? "the SMBus is in use by another program, trying again" : "the memory stick reading has not finished";
                }
            }
        }
        // so consulta: devolve na hora o que ja foi lido (vazio = nada ainda; o motivo fica em Nota). Nunca comeca uma leitura
        public static List<PerfilDoPente> Obter() { lock (trava) return cache; }

        // botao "Read again": pede outra leitura, na fila da mesma thread. Antes da primeira terminar nao faz nada (ela ja vem)
        public static void Pedir() { if (Terminou) pedido.Set(); }
        // so a thread da memoria: espera um pedido (true) ou o tempo (false)
        public static bool Espera(int ms) { return pedido.WaitOne(ms); }

        static void Publicar(List<PerfilDoPente> r, string n)
        {
            lock (trava)
            {
                // releitura pior que a anterior (menos pentes, ou os mesmos com o SMBus ocupado no meio) nao apaga o que ja se sabia
                if (!terminou || r.Count > cache.Count || (r.Count == cache.Count && (n.Length == 0 || nota.Length > 0))) { cache = r; nota = n; }
                terminou = true; versao++;
            }
        }
        // a fase da memoria acabou sem chegar no perfil
        public static void Desistir(string motivo) { Publicar(new List<PerfilDoPente>(), motivo); }

        // a trava interna do LHM na busca dos pentes: quando nao acha nenhum de primeira, ele repete a busca noutra thread por ~10 s
        static object TravaLhm()
        {
            try
            {
                Type t = typeof(LibreHardwareMonitor.Hardware.Computer).Assembly.GetType("LibreHardwareMonitor.Hardware.Memory.MemoryGroup");
                FieldInfo f = t == null ? null : t.GetField("_lock", BindingFlags.NonPublic | BindingFlags.Static);
                return f == null ? null : f.GetValue(null);
            }
            catch (Exception) { return null; }
        }

        // le o perfil dos pentes. So a thread da memoria chama, depois da busca do LHM
        public static void LerAgora(Func<bool> seguir, bool reler)
        {
            object lhm = TravaLhm(); bool minha = false, avisou = false;
            try
            {
                while (lhm != null && !(minha = Monitor.TryEnter(lhm, 2000)))
                {
                    if (!seguir()) return;
                    if (!avisou) { avisou = true; Startup.Mark("XMP: waiting, LibreHardwareMonitor is still looking for the memory sticks"); Startup.Doing("XMP: waiting for LibreHardwareMonitor to finish looking for the memory sticks"); }
                    Thread.Sleep(3000);
                }
                if (!seguir()) return;
                Startup.Mark(reler ? "XMP: start (read again)" : "XMP: start");
                List<PerfilDoPente> r = new List<PerfilDoPente>(); string n;
                try { n = LerTudo(r, seguir, !reler); } catch (Exception ex) { n = "failed to read (" + ex.GetType().Name + ")"; }
                Publicar(r, n);
                Startup.Mark("XMP: end (" + r.Count + " memory stick" + (r.Count == 1 ? "" : "s") + (n.Length > 0 ? "; " + n : "") + ")");
            }
            finally
            {
                Startup.Doing((string)null);
                if (minha) Monitor.Exit(lhm);
            }
        }

        // quantos barramentos SMBus a biblioteca ja registrou (so le um contador: serve para mostrar onde a busca do LHM esta)
        public static int Barramentos()
        {
            try
            {
                Assembly asm = Rst(); Type t = asm == null ? null : asm.GetType("RAMSPDToolkit.I2CSMBus.SMBusManager");
                PropertyInfo p = t == null ? null : t.GetProperty("RegisteredSMBuses", BindingFlags.Public | BindingFlags.Static);
                ICollection c = p == null ? null : p.GetValue(null, null) as ICollection;
                return c == null ? 0 : c.Count;
            }
            catch (Exception) { return 0; }
        }

        public static bool CpuAmd() { return (Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? "").IndexOf("AuthenticAMD", StringComparison.OrdinalIgnoreCase) >= 0; }

        static Assembly Rst()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                try { if (a.GetName().Name == "RAMSPDToolkit-NDD") return a; } catch (Exception) { }
            }
            return null;
        }

        static string NomeBus(object bus, Type tBus)
        {
            try { PropertyInfo p = tBus.GetProperty("DeviceName"); string n = p == null ? null : p.GetValue(bus, null) as string; return string.IsNullOrEmpty(n) ? bus.GetType().Name : n.Trim(); }
            catch (Exception) { return "?"; }
        }

        // poe os pentes lidos em res; devolve o motivo do que faltou (vazio = leu tudo)
        static string LerTudo(List<PerfilDoPente> res, Func<bool> seguir, bool marcar)
        {
            Faltou = false;
            Assembly asm = Rst();
            if (asm == null) return "SPD library not loaded by LibreHardwareMonitor";
            Type tMgr = asm.GetType("RAMSPDToolkit.I2CSMBus.SMBusManager"), tDet = asm.GetType("RAMSPDToolkit.SPD.SPDDetector");
            Type tBus = asm.GetType("RAMSPDToolkit.I2CSMBus.SMBusInterface"), tMt = asm.GetType("RAMSPDToolkit.SPD.Interop.Shared.SPDMemoryType");
            if (tMgr == null || tDet == null || tBus == null || tMt == null) return "different version of the SPD library";
            PropertyInfo pBuses = tMgr.GetProperty("RegisteredSMBuses", BindingFlags.Public | BindingFlags.Static);
            ConstructorInfo ctor = tDet.GetConstructor(new Type[] { tBus, typeof(byte), tMt });
            PropertyInfo pAcc = tDet.GetProperty("Accessor");
            MethodInfo rdByte = tBus.GetMethod("i2c_smbus_read_byte_data", new Type[] { typeof(byte), typeof(byte) });
            if (pBuses == null || ctor == null || pAcc == null || rdByte == null) return "different version of the SPD library";
            IEnumerable buses = pBuses.GetValue(null, null) as IEnumerable;
            object auto = Enum.ToObject(tMt, 0);   // SPD_RESERVED = o detector descobre o tipo
            List<object> lb = new List<object>();
            if (buses != null) foreach (object b in buses) lb.Add(b);
            if (lb.Count == 0) return PawnIo.Installed() ? "no SMBus registered (laptop or SPD blocked)" : "PawnIO is not installed";
            int ocupado = 0, nb = 0;
            foreach (object bus in lb)
            {
                nb++;
                string nome = "bus " + nb + "/" + lb.Count + " (" + NomeBus(bus, tBus) + ")"; int antes = res.Count;
                for (int end = 0x50; end <= 0x57; end++)
                {
                    if (ocupado >= 2 || !seguir()) break;   // outro programa nao solta o SMBus: desiste e tenta em outra hora
                    Startup.Doing("XMP: " + nome + ", address 0x" + end.ToString("X2"));
                    PerfilDoPente p = null;
                    using (Smbus sb = Smbus.Take(1500))
                    {
                        if (sb == null) ocupado++;   // SMBus ocupado por outro programa: pula este pente
                        else { try { p = LerUm(bus, (byte)end, ctor, pAcc, rdByte, auto); } catch (Exception) { } }
                    }
                    if (p != null) res.Add(p);
                    Thread.Sleep(30);   // deixa os outros programas (RGB, monitores) usarem o SMBus entre um pente e outro
                }
                if (marcar) Startup.Mark("XMP: " + nome + " read (+" + (res.Count - antes) + ")");
            }
            Faltou = ocupado > 0;
            return ocupado > 0 ? "the SMBus was in use by another program" : res.Count == 0 ? "no memory stick responded on the SMBus" : "";
        }

        static string Texto(LerByteSpd rd, int ini, int n)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < n; i++) { byte c = rd(ini + i); if (c >= 32 && c < 127) sb.Append((char)c); }
            return sb.ToString().Trim();
        }

        static PerfilDoPente LerUm(object bus, byte end, ConstructorInfo ctor, PropertyInfo pAcc, MethodInfo rdByte, object auto)
        {
            PerfilDoPente p = new PerfilDoPente(); p.Slot = end - 0x50;
            // DDR4 / DDR5: accessor da biblioteca (a troca de pagina ja vem pronta no At)
            object det = ctor.Invoke(new object[] { bus, end, auto });
            object acc = pAcc.GetValue(det, null);
            if (acc != null)
            {
                lock (mantidos) mantidos.Add(acc);
                MethodInfo at = acc.GetType().GetMethod("At", new Type[] { typeof(ushort) });
                MethodInfo mt = acc.GetType().GetMethod("MemoryType", Type.EmptyTypes);
                if (at == null || mt == null) return null;
                int tipo = Convert.ToInt32(mt.Invoke(acc, null));
                p.TipoSpd = tipo;
                object a = acc;
                LerByteSpd rd = delegate(int e) { return (byte)at.Invoke(a, new object[] { (ushort)e }); };
                p.Perfis = SpdPerfil.Decodificar(tipo, rd);
                try { p.Peca = tipo == 0x12 ? Texto(rd, 521, 30) : Texto(rd, 329, 20); } catch (Exception) { }
                try { at.Invoke(acc, new object[] { (ushort)0 }); } catch (Exception) { }   // volta para a pagina 0
                return p;
            }
            // DDR3 (a biblioteca 1.4.2 nao tem accessor de DDR3): SPD plano de 256 bytes em 0x50+slot, sem troca de pagina
            int t = Convert.ToInt32(rdByte.Invoke(bus, new object[] { end, (byte)2 }));
            if (t != 0x0B) return null;   // slot vazio ou tipo nao coberto
            p.TipoSpd = t;
            object bb = bus; byte ad = end;
            LerByteSpd r3 = delegate(int e)
            {
                int v = e < 256 ? Convert.ToInt32(rdByte.Invoke(bb, new object[] { ad, (byte)e })) : -1;
                return v < 0 ? (byte)0 : (byte)v;
            };
            p.Perfis = SpdPerfil.Decodificar(t, r3);
            try { p.Peca = Texto(r3, 128, 18); } catch (Exception) { }
            return p;
        }
    }
}
