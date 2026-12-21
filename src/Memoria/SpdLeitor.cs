// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  v1.68: le o perfil XMP / EXPO de cada pente pelo SMBus (SO LEITURA), uma vez, em segundo plano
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
        static List<PerfilDoPente> cache;
        static int tentativas;
        static readonly object trava = new object();
        public static string Nota = "";   // por que nao leu (relatorio)
        public static bool Pronto { get { return cache != null; } }

        // le uma vez e guarda; enquanto o LHM ainda nao achou os pentes (fase 2 ~3-4 s depois de abrir; ele tenta 5x a cada 2,5 s)
        // devolve vazio SEM guardar, ate 3 tentativas
        // v1.69: a leitura roda numa thread propria e quem pede espera no maximo 8 s, sem segurar trava nenhuma (o relatorio ficava preso aqui)
        public const int LimiteMs = 8000;
        static Thread leitura; static bool ocupadoUlt;
        public static List<PerfilDoPente> Obter()
        {
            Thread t;
            lock (trava)
            {
                if (cache != null) return cache;
                if (leitura == null || !leitura.IsAlive)
                {
                    leitura = new Thread(Ler); leitura.IsBackground = true; leitura.Name = "BunoSPD"; leitura.Start();
                }
                t = leitura;
            }
            bool fim = t.Join(LimiteMs);
            lock (trava)
            {
                if (!fim) { Nota = "the SMBus did not respond within " + LimiteMs / 1000 + " s (in use by another program)"; return new List<PerfilDoPente>(); }
                return cache ?? new List<PerfilDoPente>();
            }
        }
        static void Ler()
        {
            List<PerfilDoPente> r = null; ocupadoUlt = false;
            try { r = LerTudo(); } catch (Exception ex) { Nota = "failed to read (" + ex.GetType().Name + ")"; }
            if (r == null) r = new List<PerfilDoPente>();
            lock (trava) if (r.Count > 0 || (!ocupadoUlt && ++tentativas >= 3)) cache = r;   // SMBus ocupado nao conta como tentativa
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

        static List<PerfilDoPente> LerTudo()
        {
            List<PerfilDoPente> res = new List<PerfilDoPente>();
            Assembly asm = Rst();
            if (asm == null) { Nota = "SPD library not loaded by LibreHardwareMonitor yet"; return res; }
            Type tMgr = asm.GetType("RAMSPDToolkit.I2CSMBus.SMBusManager"), tDet = asm.GetType("RAMSPDToolkit.SPD.SPDDetector");
            Type tBus = asm.GetType("RAMSPDToolkit.I2CSMBus.SMBusInterface"), tMt = asm.GetType("RAMSPDToolkit.SPD.Interop.Shared.SPDMemoryType");
            if (tMgr == null || tDet == null || tBus == null || tMt == null) { Nota = "different version of the SPD library"; return res; }
            PropertyInfo pBuses = tMgr.GetProperty("RegisteredSMBuses", BindingFlags.Public | BindingFlags.Static);
            ConstructorInfo ctor = tDet.GetConstructor(new Type[] { tBus, typeof(byte), tMt });
            PropertyInfo pAcc = tDet.GetProperty("Accessor");
            MethodInfo rdByte = tBus.GetMethod("i2c_smbus_read_byte_data", new Type[] { typeof(byte), typeof(byte) });
            if (pBuses == null || ctor == null || pAcc == null || rdByte == null) { Nota = "different version of the SPD library"; return res; }
            IEnumerable buses = pBuses.GetValue(null, null) as IEnumerable;
            object auto = Enum.ToObject(tMt, 0);   // SPD_RESERVED = o detector descobre o tipo
            List<object> lb = new List<object>();
            if (buses != null) foreach (object b in buses) lb.Add(b);
            if (lb.Count == 0) { Nota = "no SMBus registered (laptop, SPD blocked, or the memory has not been read yet)"; return res; }
            int ocupado = 0;
            foreach (object bus in lb)
                for (int end = 0x50; end <= 0x57; end++)
                {
                    if (ocupado >= 2) break;   // outro programa nao solta o SMBus: desiste e tenta em outra hora
                    PerfilDoPente p = null;
                    using (Smbus sb = Smbus.Take(1500))
                    {
                        if (sb == null) ocupado++;   // SMBus ocupado por outro programa: pula este pente
                        else { try { p = LerUm(bus, (byte)end, ctor, pAcc, rdByte, auto); } catch (Exception) { } }
                    }
                    if (p != null) res.Add(p);
                    Thread.Sleep(30);   // deixa os outros programas (RGB, monitores) usarem o SMBus entre um pente e outro
                }
            ocupadoUlt = ocupado > 0;
            if (res.Count == 0) Nota = ocupado > 0 ? "SMBus busy with another program" : "no memory stick responded on the SMBus";
            else Nota = "";
            return res;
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
