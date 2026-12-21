// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  v1.68: nomes e fatores certos do Nuvoton NCT6687D em placas MSI que o LibreHardwareMonitor 0.9.6 nao reconhece
// =====================================================================
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using LHM = LibreHardwareMonitor.Hardware;

namespace BunoTunner
{
    // O LHM 0.9.6 so reconhece "B550-A PRO (MS-7C56)" e "PRO B550-VC (MS-7C56)" como placas do mapa B550A_PRO. A "MPG B550 GAMING PLUS
    // (MS-7C56)" (e quem mais o LHM master puser nesse mapa) cai no mapa PADRAO de MSI + NCT6687D, que e o das placas Intel: la o canal 4
    // ("DIMM", com o x2 fixo do chip) e o Vcore x2, o canal 3 ("Voltage #1") e o DIMM sem o x2, o canal 2 ("Vcore") e o SoC etc.
    // Aqui os sensores dessas placas ganham o nome e o fator do mapa B550A_PRO do LHM master (PR #2566), so quando: placa MSI, chip
    // NCT6687D, o LHM caiu no mapa padrao (canal 3 = "Voltage #1" e canal 4 = "DIMM") e a placa esta na lista. Um LHM que ja reconheca
    // a placa entrega "DIMM" no canal 3 e nada e mexido. So muda nome e escala da leitura: nada e escrito na placa.
    static class BoardFix
    {
        // placas que o LHM master poe no mapa B550A_PRO (Identification.cs); a 0.9.6 reconhece as 2 primeiras (para elas nada muda)
        static readonly string[] Boards = { "B550-A PRO (MS-7C56)", "PRO B550-VC (MS-7C56)", "MPG B550 GAMING PLUS (MS-7C56)" };

        sealed class Ren
        {
            public string Type, Old, New; public int Index; public float Mul;
            public Ren(string t, int i, string o, string n, float m) { Type = t; Index = i; Old = o; New = n; Mul = m; }
        }
        // canal e nome do mapa padrao do LHM 0.9.6 -> nome do mapa B550A_PRO e o fator sobre o valor que o LHM 0.9.6 entrega
        static readonly Ren[] Map =
        {
            new Ren("Voltage", 2, "Vcore", "CPU Northbridge/SoC", 1f),
            new Ren("Voltage", 3, "Voltage #1", "DIMM", 2f),       // DIMM real = canal 3 x2 (o LHM 0.9.6 mostra a metade)
            new Ren("Voltage", 4, "DIMM", "Vcore", 0.5f),          // o chip ja multiplica o canal 4 por 2: o Vcore e o valor / 2
            new Ren("Voltage", 5, "CPU I/O", "Chipset", 1f),
            new Ren("Voltage", 8, "AVCC3", "+3.3V", 1f),
            new Ren("Voltage", 9, "CPU Termination", "+1.8V", 1f),
            new Ren("Voltage", 10, "VRef", "CPU VDDP", 1f),
            new Ren("Voltage", 11, "VSB", "+3V Standby", 1f),
            new Ren("Temperature", 0, "CPU", "CPU Core", 1f),
            new Ren("Temperature", 3, "PCH", "Chipset", 1f)
        };

        // por Super I/O: 1 = corrigir (placa da lista), 2 = MSI + NCT6687D no mapa padrao mas fora da lista, 0 = nada a fazer
        static readonly Dictionary<LHM.IHardware, int> state = new Dictionary<LHM.IHardware, int>();
        public static string Board = "";           // placa corrigida (aviso no relatorio)
        public static bool MsiDefaultMap;          // alguma placa MSI com NCT6687D caiu no mapa padrao do LHM (usado na tensao da RAM)
        public static int Renamed;                 // sensores renomeados nesta sessao
        // chave antiga (grupo~:~nome do mapa padrao) -> chave nova e o fator (as configuracoes salvas passam para a chave nova)
        public static readonly Dictionary<string, KeyValuePair<string, float>> Moves = new Dictionary<string, KeyValuePair<string, float>>();
        static string movesFor;

        static object P(object o, string n)
        {
            try { PropertyInfo pi = o == null ? null : o.GetType().GetProperty(n); return pi == null ? null : pi.GetValue(o, null); }
            catch (Exception) { return null; }
        }

        static int State(LHM.IHardware hw)
        {
            lock (state)
            {
                int st;
                if (state.TryGetValue(hw, out st)) return st;
                st = 0;
                try
                {
                    if (hw.HardwareType.ToString() != "SuperIO" || !(hw.Name ?? "").Trim().EndsWith("NCT6687D", StringComparison.OrdinalIgnoreCase)) { state[hw] = 0; return 0; }
                    LHM.IHardware mb = hw.Parent;
                    object man = P(mb, "Manufacturer"), model = P(mb, "Model");
                    if (mb == null || man == null || man.ToString() != "MSI" || (model != null && model.ToString() == "B550A_PRO")) { state[hw] = 0; return 0; }
                    int volts = 0; bool v1 = false, d4 = false;
                    foreach (LHM.ISensor s in hw.Sensors)
                    {
                        if (s.SensorType.ToString() != "Voltage") continue;
                        volts++;
                        if (s.Index == 3 && s.Name == "Voltage #1") v1 = true;
                        if (s.Index == 4 && s.Name == "DIMM") d4 = true;
                    }
                    if (volts == 0) return 0;   // tensoes ainda nao ativadas pelo LHM: decide depois (nao guarda)
                    if (v1 && d4)
                    {
                        MsiDefaultMap = true; st = 2;
                        string prod = Convert.ToString(P(P(P(mb, "SMBios"), "Board"), "ProductName"));
                        if (string.IsNullOrEmpty(prod)) { prod = mb.Name ?? ""; if (prod.StartsWith("MSI ")) prod = prod.Substring(4); }
                        prod = prod.Trim();
                        foreach (string b in Boards) if (string.Equals(prod, b, StringComparison.OrdinalIgnoreCase)) { st = 1; Board = prod; }
                    }
                }
                catch (Exception) { st = 0; }
                state[hw] = st;
                return st;
            }
        }

        // chamado para cada sensor novo do LHM (SensorHub.Collect / Missing)
        public static void Apply(Sn n, LHM.ISensor s)
        {
            try
            {
                LHM.IHardware hw = s.Hardware;
                if (hw == null || State(hw) != 1) return;
                BuildMoves(n.Group);
                string t = s.SensorType.ToString();
                foreach (Ren r in Map)
                {
                    if (r.Type != t || r.Index != s.Index || s.Name != r.Old) continue;
                    n.Name = r.New; n.FixFrom = r.Old; n.FixMul = r.Mul;
                    if (r.Mul != 1f)
                    {
                        LHM.ISensor sc = s; float m = r.Mul;
                        n.Get = delegate { float? v = sc.Value; return v.HasValue ? (float?)(v.Value * m) : null; };
                    }
                    lock (state) Renamed++;
                    return;
                }
            }
            catch (Exception) { }
        }
        static void BuildMoves(string group)
        {
            lock (Moves)
            {
                if (movesFor == group) return;
                movesFor = group;
                foreach (Ren r in Map)
                {
                    Sn a = new Sn(); a.Group = group; a.Name = r.Old;
                    Sn b = new Sn(); b.Group = group; b.Name = r.New;
                    Moves[a.Key] = new KeyValuePair<string, float>(b.Key, r.Mul);
                }
            }
        }

        // ---------- configuracoes salvas com os nomes antigos ----------
        static bool KeyStart(string v, int i) { return MigraIngles.KeyStart(v, i); }   // v1.69: aceita tambem "sn:chave" (fonte da curva da ventoinha)
        static bool KeyEnd(string v, int e) { if (e >= v.Length) return true; char c = v[e]; return c == '~' || c == '|' || c == '\r' || c == '\n'; }
        // troca todas as chaves antigas de uma vez (o "Vcore" antigo vira "CPU Northbridge/SoC" e o "DIMM" antigo vira "Vcore" sem misturar)
        public static string MigrateText(string v, out bool changed)
        {
            changed = false;
            if (string.IsNullOrEmpty(v) || v.IndexOf("~:~", StringComparison.Ordinal) < 0) return v;
            List<KeyValuePair<string, string>> mv = new List<KeyValuePair<string, string>>();
            lock (Moves) foreach (KeyValuePair<string, KeyValuePair<string, float>> kv in Moves) mv.Add(new KeyValuePair<string, string>(kv.Key, kv.Value.Key));
            if (mv.Count == 0) return v;
            mv.Sort(delegate(KeyValuePair<string, string> a, KeyValuePair<string, string> b) { return b.Key.Length.CompareTo(a.Key.Length); });
            StringBuilder sb = null; int last = 0, i = 0;
            while (i < v.Length)
            {
                string to = null; int len = 0;
                if (KeyStart(v, i))
                    foreach (KeyValuePair<string, string> kv in mv)
                        if (i + kv.Key.Length <= v.Length && string.CompareOrdinal(v, i, kv.Key, 0, kv.Key.Length) == 0 && KeyEnd(v, i + kv.Key.Length)) { to = kv.Value; len = kv.Key.Length; break; }
                if (to != null)
                {
                    if (sb == null) sb = new StringBuilder(v.Length + 32);
                    sb.Append(v, last, i - last).Append(to); i += len; last = i; changed = true;
                    continue;
                }
                i++;
            }
            if (sb == null) return v;
            sb.Append(v, last, v.Length - last);
            return sb.ToString();
        }
        // alertas: a chave muda e o limite acompanha o fator (alerta do "DIMM" antigo, que era o Vcore x2, vira alerta do Vcore com a metade)
        static string MigrateAlerts(string v)
        {
            List<string> o = new List<string>();
            foreach (string e in v.Split(new string[] { "~|~" }, StringSplitOptions.RemoveEmptyEntries))
            {
                int i = e.IndexOf("~=~"); KeyValuePair<string, float> mv = new KeyValuePair<string, float>(); bool ok = false;
                if (i > 0) lock (Moves) ok = Moves.TryGetValue(e.Substring(0, i), out mv);
                if (!ok) { o.Add(e); continue; }
                string val = e.Substring(i + 3); float f;
                if (mv.Value != 1f && float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out f)) val = (f * mv.Value).ToString("0.####", CultureInfo.InvariantCulture);
                o.Add(mv.Key + "~=~" + val);
            }
            return string.Join("~|~", o.ToArray());
        }
        // uma vez so (marca "sensfix.b550a"): itens do overlay, alertas, icones da bandeja, graficos da janela Sensores, unidades e a
        // fonte das curvas das ventoinhas. Devolve quantas configuracoes mudaram
        public const string Flag = "sensfix.b550a", FlagCurva = "sensfix.b550a.curve";
        public static int MigrateSettings()
        {
            // v1.69: a v1.68 nao trocava o nome do sensor que comanda a curva ("sn:chave"): quem ja migrou passa so por essa parte
            bool tudo = Settings.Get(Flag, "") != "1", curvas = Settings.Get(FlagCurva, "") != "1";
            if (Moves.Count == 0 || (!tudo && !curvas)) return 0;
            int n = 0;
            foreach (string[] kv in Settings.Keys(""))
            {
                string k = kv[0], v = kv[1] ?? "";
                if (k == Flag || (!tudo && !k.StartsWith("fan.curve.", StringComparison.Ordinal))) continue;
                string nv;
                if (k == "alerts") nv = MigrateAlerts(v);
                else { bool ch; nv = MigrateText(v, out ch); }
                bool kch; string nk = MigrateText(k, out kch);   // nome da configuracao com a chave do sensor (ex.: ventoinha controlada pelo sensor)
                if (kch) { Settings.Set(nk, nv); n++; }
                else if (nv != v) { Settings.Set(k, nv); n++; }
            }
            Settings.Set(Flag, "1"); Settings.Set(FlagCurva, "1");
            return n;
        }
        // .bto do overlay: o exportado pela v1.68 em diante tem a marca abaixo (ja com os nomes novos); o antigo e migrado ao importar
        public const string BtoMarca = "# sensors: names of v1.68 or newer", BtoMarca168 = "# sensores: nomes da v1.68";   // a 2a e a escrita pela v1.68
        public static string MigrateBto(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf(BtoMarca, StringComparison.Ordinal) >= 0 || text.IndexOf(BtoMarca168, StringComparison.Ordinal) >= 0) return text;
            bool ch; return MigrateText(text, out ch);
        }
    }
}
