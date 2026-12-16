// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  v1.68: perfil XMP / EXPO gravado no SPD do pente (decodificador SOMENTE LEITURA; testado com dumps reais na pesquisa)
// =====================================================================
// Nao depende de nenhuma DLL: recebe um delegate que le 1 byte do SPD (no app: accessor.At(endereco); nos testes: um array).
//
// Tipos de memoria (byte 2 do SPD): 0x0B = DDR3, 0x0C = DDR4, 0x0E = DDR4E, 0x12 = DDR5.
//
// Layout (ver pesquisa_xmp.md para as fontes):
//   DDR3 XMP 1.x : 176..177 = 0C 4A ; 178 = bits de perfil ; 179 = revisao ; 180/181 MTB perfil 1 ;
//                  182/183 MTB perfil 2 ; perfil 1 em 185.. ; perfil 2 em 220.. (= +35)
//   DDR4 XMP 2.0 : 384..385 = 0C 4A ; 386 = bits de perfil ; 387 = 0x20 ; perfil 1 em 393.. ;
//                  perfil 2 em 440.. (= +47)
//   DDR5 XMP 3.0 : 640..641 = 0C 4A ; 642 = 0x30 ; 643 = bits de perfil ; perfis de 64 bytes em
//                  704 (P1), 768 (P2), 832 (P3), 896 e 960 (usuario) ; CRC-16 nos 2 ultimos bytes
//   DDR5 EXPO    : 832..835 = "EXPO" ; 836 = revisao ; 837 = bits (bit0 = perfil 1, bit4 = perfil 2) ;
//                  perfil 1 em 842, perfil 2 em 882 (40 bytes cada) ; CRC-16 do bloco 832..957 em 958..959
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace BunoTunner
{
    delegate byte LerByteSpd(int endereco);

    sealed class PerfilMemoria
    {
        public string Tipo;     // "XMP" ou "EXPO"
        public int Numero;      // 1, 2, ...
        public double Vdd;      // volts (NaN se nao existir)
        public double Vddq;     // so DDR5
        public double Vpp;      // so DDR5
        public int MTs;         // MT/s arredondado "de caixa" (3600, 6000...)
        public int CL, Trcd, Trp, Tras;
        public bool CrcOk;      // DDR5: CRC do perfil bateu. DDR3/DDR4: sempre true (nao tem CRC)

        public string Resumo(CultureInfo cult)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(Tipo).Append(' ').Append(Numero).Append(": ").Append(MTs).Append(" MT/s ");
            sb.Append(CL).Append('-').Append(Trcd).Append('-').Append(Trp).Append('-').Append(Tras).Append(' ');
            sb.Append(Vdd.ToString("0.00", cult)).Append(" V");
            return sb.ToString();
        }
    }

    static class SpdPerfil
    {
        // ---------- ponto de entrada ----------
        // Devolve todos os perfis validos encontrados (pode ser lista vazia). Nunca lanca excecao por
        // dado ruim: qualquer leitura estranha vira "sem perfil".
        public static List<PerfilMemoria> Decodificar(int tipoMemoria, LerByteSpd rd)
        {
            List<PerfilMemoria> r = new List<PerfilMemoria>();
            try
            {
                if (tipoMemoria == 0x0B) Ddr3(rd, r);
                else if (tipoMemoria == 0x0C || tipoMemoria == 0x0E) Ddr4(rd, r);
                else if (tipoMemoria == 0x12) Ddr5(rd, r);
            }
            catch (Exception) { }
            return r;
        }

        // Escolhe o "perfil principal". cpuAmd = true -> em DDR5 prefere EXPO; false -> prefere XMP.
        public static PerfilMemoria Principal(List<PerfilMemoria> lista, bool cpuAmd)
        {
            PerfilMemoria xmp = null, expo = null;
            foreach (PerfilMemoria p in lista)
            {
                if (p.Tipo == "XMP" && p.Numero <= 3 && xmp == null) xmp = p;   // 4 e 5 (DDR5) sao de usuario
                if (p.Tipo == "EXPO" && expo == null) expo = p;
            }
            if (cpuAmd) return expo != null ? expo : xmp;
            return xmp != null ? xmp : expo;
        }

        // ---------- DDR3 XMP 1.x (Intel XMP spec rev 1.1; bytes 176-255) ----------
        static void Ddr3(LerByteSpd rd, List<PerfilMemoria> r)
        {
            if (rd(176) != 0x0C || rd(177) != 0x4A) return;
            int en = rd(178);
            int rev = rd(179);
            if ((rev >> 4) != 1) return;                       // so XMP 1.x
            for (int p = 0; p < 2; p++)
            {
                if (((en >> p) & 1) == 0) continue;
                int o = p * 35;                                // perfil 2 = perfil 1 + 35 (186 -> 221)
                double mtbNs = (double)rd(180 + 2 * p) / Math.Max(1, (int)rd(181 + 2 * p));
                double vdd = Tensao3(rd(185 + o));
                double tck = rd(186 + o) * mtbNs * 1000.0;     // ps
                double taa = rd(187 + o) * mtbNs * 1000.0;
                double trp = rd(191 + o) * mtbNs * 1000.0;
                double trcd = rd(192 + o) * mtbNs * 1000.0;
                double tras = ((((int)rd(194 + o) & 0x0F) << 8) | rd(195 + o)) * mtbNs * 1000.0;
                if (!(vdd >= 1.0 && vdd <= 2.2) || !(tck >= 750 && tck <= 2000)) continue;
                PerfilMemoria x = new PerfilMemoria();
                x.Tipo = "XMP"; x.Numero = p + 1; x.Vdd = vdd; x.Vddq = double.NaN; x.Vpp = double.NaN;
                x.MTs = Snap(2000000.0 / tck, 3);
                x.CL = Ciclos(taa, tck); x.Trcd = Ciclos(trcd, tck); x.Trp = Ciclos(trp, tck); x.Tras = Ciclos(tras, tck);
                x.CrcOk = true;
                r.Add(x);
            }
        }

        // bits 6:5 = volts inteiros ; bits 4:0 = passos de 0,05 V (spec Intel XMP 1.1, byte 185)
        static double Tensao3(int b) { return ((b >> 5) & 3) + (b & 0x1F) * 0.05; }

        // ---------- DDR4 XMP 2.0 (bytes 384-511) ----------
        static void Ddr4(LerByteSpd rd, List<PerfilMemoria> r)
        {
            if (rd(384) != 0x0C || rd(385) != 0x4A) return;
            int en = rd(386);
            int rev = rd(387);
            if ((rev >> 4) != 2) return;                       // so XMP 2.x
            for (int p = 0; p < 2; p++)
            {
                if (((en >> p) & 1) == 0) continue;
                int o = p * 47;                                // perfil 2 = perfil 1 + 47 (393 -> 440)
                int vb = rd(393 + o);
                double vdd = ((vb >> 7) & 1) + (vb & 0x7F) / 100.0;   // bit 7 = 1 V ; bits 6:0 = centesimos
                double tck = rd(396 + o) * 125.0 + (sbyte)rd(431 + o);          // ps (MTB 125 ps + FTB)
                double taa = rd(401 + o) * 125.0 + (sbyte)rd(430 + o);
                double trcd = rd(402 + o) * 125.0 + (sbyte)rd(429 + o);
                double trp = rd(403 + o) * 125.0 + (sbyte)rd(428 + o);
                double tras = ((((int)rd(404 + o) & 0x0F) << 8) | rd(405 + o)) * 125.0;
                if (!(vdd >= 0.9 && vdd <= 2.0) || !(tck >= 330 && tck <= 1100)) continue;
                PerfilMemoria x = new PerfilMemoria();
                x.Tipo = "XMP"; x.Numero = p + 1; x.Vdd = vdd; x.Vddq = double.NaN; x.Vpp = double.NaN;
                x.MTs = Snap(2000000.0 / tck, 4);
                x.CL = Ciclos(taa, tck); x.Trcd = Ciclos(trcd, tck); x.Trp = Ciclos(trp, tck); x.Tras = Ciclos(tras, tck);
                x.CrcOk = true;
                r.Add(x);
            }
        }

        // ---------- DDR5 XMP 3.0 + EXPO ----------
        static readonly int[] XmpBase5 = { 704, 768, 832, 896, 960 };
        static readonly int[] ExpoBase5 = { 842, 882 };

        static void Ddr5(LerByteSpd rd, List<PerfilMemoria> r)
        {
            bool expo = rd(832) == 0x45 && rd(833) == 0x58 && rd(834) == 0x50 && rd(835) == 0x4F;   // "EXPO"
            if (rd(640) == 0x0C && rd(641) == 0x4A && (rd(642) >> 4) == 3)
            {
                int en = rd(643);
                for (int p = 0; p < 5; p++)
                {
                    if (expo && p >= 2) break;                  // EXPO ocupa a area dos perfis XMP 3..5
                    if (p < 3 && ((en >> p) & 1) == 0) continue;
                    byte[] b = Ler(rd, XmpBase5[p], 64);
                    bool crc = Crc16(b, 62) == (b[62] | (b[63] << 8));
                    if (!crc) continue;
                    double tck = b[5] | (b[6] << 8);
                    PerfilMemoria x = Monta5("XMP", p + 1, Volt5(b[1]), Volt5(b[2]), Volt5(b[0]), tck,
                        b[13] | (b[14] << 8), b[15] | (b[16] << 8), b[17] | (b[18] << 8), b[19] | (b[20] << 8));
                    if (x != null) { x.CrcOk = true; r.Add(x); }
                }
            }
            if (expo)
            {
                byte[] blk = Ler(rd, 832, 128);
                bool crc = Crc16(blk, 126) == (blk[126] | (blk[127] << 8));
                int en = blk[5];
                for (int p = 0; p < 2; p++)
                {
                    if (((en >> (p * 4)) & 1) == 0) continue;   // bit 0 = perfil 1 ; bit 4 = perfil 2
                    int o = ExpoBase5[p] - 832;
                    double tck = blk[o + 4] | (blk[o + 5] << 8);
                    PerfilMemoria x = Monta5("EXPO", p + 1, Volt5(blk[o]), Volt5(blk[o + 1]), Volt5(blk[o + 2]), tck,
                        blk[o + 6] | (blk[o + 7] << 8), blk[o + 8] | (blk[o + 9] << 8),
                        blk[o + 10] | (blk[o + 11] << 8), blk[o + 12] | (blk[o + 13] << 8));
                    if (x != null) { x.CrcOk = crc; if (crc) r.Add(x); }
                }
            }
        }

        // bits 7:5 = volts inteiros ; bits 4:0 = passos de 0,05 V
        static double Volt5(int b) { return ((b >> 5) & 7) + (b & 0x1F) * 0.05; }

        static PerfilMemoria Monta5(string tipo, int num, double vdd, double vddq, double vpp, double tck,
                                    int taa, int trcd, int trp, int tras)
        {
            if (!(vdd >= 0.9 && vdd <= 2.0) || !(tck >= 150 && tck <= 600)) return null;   // 3333..13000 MT/s
            PerfilMemoria x = new PerfilMemoria();
            x.Tipo = tipo; x.Numero = num; x.Vdd = vdd; x.Vddq = vddq; x.Vpp = vpp;
            x.MTs = (int)(Math.Round(2000000.0 / tck / 100.0) * 100.0);
            // JESD400-5: tira 0,3 % do tempo antes de dividir pelo tCK e arredonda para cima
            x.CL = Ciclos5(taa, tck); x.Trcd = Ciclos5(trcd, tck); x.Trp = Ciclos5(trp, tck); x.Tras = Ciclos5(tras, tck);
            return x;
        }

        // ---------- utilidades ----------
        static byte[] Ler(LerByteSpd rd, int ini, int n)
        {
            byte[] b = new byte[n];
            for (int i = 0; i < n; i++) b[i] = rd(ini + i);
            return b;
        }

        static int Ciclos(double tempoPs, double tckPs)
        {
            return (int)Math.Ceiling(tempoPs / tckPs - 0.025);
        }

        static int Ciclos5(double tempoPs, double tckPs)
        {
            return (int)Math.Ceiling(tempoPs * 0.997 / tckPs - 1e-9);
        }

        // CRC-16/XMODEM (poly 0x1021, init 0) - o mesmo do JEDEC SPD
        public static int Crc16(byte[] d, int n)
        {
            int crc = 0;
            for (int i = 0; i < n; i++)
            {
                crc ^= d[i] << 8;
                for (int k = 0; k < 8; k++)
                    crc = (crc & 0x8000) != 0 ? ((crc << 1) ^ 0x1021) & 0xFFFF : (crc << 1) & 0xFFFF;
            }
            return crc;
        }

        static readonly int[] Veloc3 = { 800, 1066, 1333, 1600, 1866, 2000, 2133, 2400, 2666, 2800, 2933, 3000 };
        static readonly int[] Veloc4 = { 2133, 2400, 2666, 2800, 2933, 3000, 3200, 3333, 3466, 3600, 3733, 3866, 4000,
                                         4133, 4266, 4400, 4533, 4600, 4700, 4800, 5000, 5100 };

        // Aproxima 3597 -> 3600, 1866,7 -> 1866 etc. (tolerancia 0,6 %). Fora da lista: arredonda para 10.
        static int Snap(double mts, int geracao)
        {
            int[] lista = geracao == 3 ? Veloc3 : Veloc4;
            foreach (int v in lista)
                if (Math.Abs(mts - v) <= v * 0.006) return v;
            return (int)(Math.Round(mts / 10.0) * 10.0);
        }
    }
}
