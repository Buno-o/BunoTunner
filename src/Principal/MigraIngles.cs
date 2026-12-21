// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  v1.69: o programa ficou so em ingles; o que a v1.68 e as anteriores salvavam com nomes em portugues passa para os nomes novos
// =====================================================================
using System;
using System.Collections.Generic;
using System.Text;

namespace BunoTunner
{
    // Os nomes em portugues abaixo NAO aparecem na tela: sao as chaves que as versoes ate a v1.68 gravaram no BunoTunner.ini e nos .bto.
    // Chave de sensor = grupo~:~nome (sem acentos): alertas, unidades, icones da bandeja, graficos, overlay e curvas das ventoinhas.
    static class MigraIngles
    {
        public const string Flag = "names.en169";
        static readonly string[,] Groups =
        {
            { "Processador - Zona termica (Windows/ACPI)", "Processor - Thermal zone (Windows/ACPI)" }, { "Processador - ", "Processor - " },
            { "Placa-mae (Super I/O) - ", "Motherboard (Super I/O) - " }, { "Placa-mae - ", "Motherboard - " }, { "Memoria RAM - ", "RAM - " },
            { "Armazenamento (HD/SSD) - ", "Storage (HDD/SSD) - " }, { "Rede - ", "Network - " }, { "Controladora - ", "Controller - " },
            { "Bateria - ", "Battery - " }, { "Fonte - ", "Power supply - " }, { "Controlador embarcado - ", "Embedded controller - " }
        };
        // sensores criados pelo proprio programa (NVML e leitura generica do Windows)
        static readonly string[,] GpuNames =
        {
            { "Uso da GPU", "GPU usage" }, { "Uso 3D", "3D usage" }, { "Uso de copia", "Copy usage" }, { "Decodificacao de video", "Video decode" },
            { "Codificacao de video", "Video encode" }, { "Uso de compute", "Compute usage" }, { "VRAM usada", "VRAM used" },
            { "Memoria compartilhada usada", "Shared memory used" }, { "VRAM em uso (%)", "VRAM in use (%)" }, { "Temperatura", "Temperature" },
            { "Ventoinha (RPM)", "Fan (RPM)" }, { "Potencia (% do limite)", "Power (% of limit)" }, { "Clock do nucleo", "Core clock" },
            { "Clock da memoria", "Memory clock" }, { "Temperatura do nucleo", "Core temperature" }, { "Uso do nucleo", "Core usage" },
            { "Uso do controlador de memoria", "Memory controller usage" }, { "Consumo (watts)", "Power (watts)" },
            { "Limite de potencia (TDP)", "Power limit (TDP)" }, { "Ventoinha (%)", "Fan (%)" }, { "Clock de video", "Video clock" },
            { "PCIe - geracao", "PCIe - generation" }, { "PCIe - largura (x)", "PCIe - width (x)" }
        };
        // modelos do overlay (o titulo escolhido pelo usuario e salvo pelo nome do modelo)
        static readonly string[,] Layouts =
        {
            { "Padrão (fundo + contorno)", "Default (background + border)" }, { "Sem fundo nem contorno", "No background or border" },
            { "So contorno (sem fundo)", "Border only (no background)" }, { "Barra lateral", "Side bar" },
            { "Terminal (verde)", "Terminal (green)" }, { "Tema: Luna (XP)", "Theme: Luna (XP)" },
            { "Tema: Frutiger Aero (Win 7)", "Theme: Frutiger Aero (Win 7)" }, { "Tema: Dark / AMOLED", "Theme: Dark / AMOLED" },
            { "Tema: Neon / Cyberpunk", "Theme: Neon / Cyberpunk" }, { "Tema: Steampunk", "Theme: Steampunk" },
            { "Tema: Vintage (Win 95)", "Theme: Vintage (Win 95)" }, { "Tema: GTA VI (Vice City)", "Theme: GTA VI (Vice City)" },
            { "Vidro (translúcido)", "Glass (translucent)" }, { "Pílula", "Pill" }, { "Claro minimalista", "Light minimal" },
            { "Barra superior", "Top bar" }, { "Barra inferior", "Bottom bar" }, { "Âmbar (monitor antigo)", "Amber (old monitor)" },
            { "HUD ciano", "Cyan HUD" }, { "Oceano", "Ocean" }, { "Floresta", "Forest" }, { "Rosa", "Pink" }, { "Papel", "Paper" },
            { "Faixa escura (sem borda)", "Dark strip (no border)" }, { "Tema: Realistic (Win 10)", "Theme: Realistic (Win 10)" },
            { "Pôr do sol", "Sunset" }, { "Aurora boreal", "Northern lights" }, { "Galáxia", "Galaxy" }, { "Fibra de carbono", "Carbon fiber" },
            { "Synthwave (grade)", "Synthwave (grid)" }, { "Gelo (claro)", "Ice (light)" }, { "Ouro e preto", "Gold and black" },
            { "Camuflagem", "Camouflage" }, { "Ondas do mar", "Sea waves" }, { "Café", "Coffee" }, { "Lavanda (claro)", "Lavender (light)" },
            { "Menta (claro)", "Mint (light)" }, { "Céu de dia (claro)", "Daytime sky (light)" }, { "Vinho", "Wine" },
            { "Verde-limão (neon)", "Lime green (neon)" }
        };
        static readonly string[,] Presets =
        {
            { "Núcleos físicos", "Physical cores" }, { "Threads (físicos + threads)", "Threads (physical + threads)" },
            { "V-Cache (físicos)", "V-Cache (physical)" }, { "V-Cache (físicos + threads)", "V-Cache (physical + threads)" }
        };
        static readonly string[] Item = { "~|~" }, Campo = { "~=~" };

        static string Map(string[,] t, string s) { for (int i = 0; i < t.GetLength(0); i++) if (t[i, 0] == s) return t[i, 1]; return s; }

        // comeco de uma chave de sensor dentro do texto salvo ("sn:" = sensor que comanda a curva da ventoinha)
        public static bool KeyStart(string v, int i)
        {
            if (i == 0) return true;
            char c = v[i - 1];
            return c == '|' || c == '~' || c == ';' || c == '=' || c == '\n' || (c == ':' && i >= 3 && string.CompareOrdinal(v, i - 3, "sn:", 0, 3) == 0);
        }
        // troca grupo e nome de todas as chaves de sensor do texto
        public static string Keys(string v)
        {
            if (string.IsNullOrEmpty(v)) return v;
            StringBuilder sb = new StringBuilder(v.Length + 32); int last = 0, i = 0;
            while (i < v.Length)
            {
                int j = v.IndexOf("~:~", i, StringComparison.Ordinal);
                if (j < 0) break;
                if (!KeyStart(v, i) || v.IndexOfAny(new char[] { '~', '|', '\n', '\r' }, i, j - i) >= 0) { i++; continue; }
                int e = v.IndexOfAny(new char[] { '~', '|', '\n', '\r' }, j + 3); if (e < 0) e = v.Length;
                string g = v.Substring(i, j - i), n = v.Substring(j + 3, e - j - 3), g2 = g, n2 = n;
                for (int k = 0; k < Groups.GetLength(0); k++)
                    if (g.StartsWith(Groups[k, 0], StringComparison.Ordinal)) { g2 = Groups[k, 1] + g.Substring(Groups[k, 0].Length); break; }
                if (g.StartsWith("NVML - ", StringComparison.Ordinal) || g.StartsWith("Windows - ", StringComparison.Ordinal)) n2 = Map(GpuNames, n);
                else if (g.StartsWith(Groups[0, 0], StringComparison.Ordinal) && n.StartsWith("Zona ", StringComparison.Ordinal)) n2 = "Zone " + n.Substring(5);
                if (g2 == g && n2 == n) { i++; continue; }
                sb.Append(v, last, i - last).Append(g2).Append("~:~").Append(n2); i = e; last = e;
            }
            if (last == 0) return v;
            return sb.Append(v, last, v.Length - last).ToString();
        }
        // campo f de cada item da lista salva
        static string Campos(string v, int f, Func<string, string> m)
        {
            string[] l = v.Split(Item, StringSplitOptions.None);
            for (int i = 0; i < l.Length; i++)
            {
                string[] p = l[i].Split(Campo, StringSplitOptions.None);
                if (p.Length <= f) continue;
                p[f] = m(p[f]); l[i] = string.Join("~=~", p);
            }
            return string.Join("~|~", l);
        }
        static string Titulos(string v) { return Campos(v, 0, delegate(string s) { return Map(Layouts, s); }); }
        static string Preset(string s)
        {
            string a = "", c = "";
            if (s.StartsWith("Auto: ", StringComparison.Ordinal)) { a = "Auto: "; s = s.Substring(6); }
            while (s.EndsWith(" (cópia)", StringComparison.Ordinal)) { c += " (copy)"; s = s.Substring(0, s.Length - 8); }
            return a + Map(Presets, s) + c;
        }

        // uma vez so (marca propria), na abertura, antes de alguem ler as configuracoes. Devolve quantas mudaram
        public static int Rodar()
        {
            if (Settings.Get(Flag, "") == "1") return 0;
            int n = 0;
            foreach (string[] kv in Settings.Keys(""))
            {
                string k = kv[0], v = kv[1] ?? "", nk = k, nv = Keys(v);
                // ventoinhas: fan.<opcao>.<chave do sensor de controle>
                int p = k.StartsWith("fan.", StringComparison.Ordinal) ? k.IndexOf('.', 4) : -1;
                if (p > 0) nk = k.Substring(0, p + 1) + Keys(k.Substring(p + 1));
                if (k == "ov.hdrs") nv = Titulos(nv);
                else if (k == "aff.presets") nv = Campos(nv, 0, Preset);
                else if (k == "aff.rules") nv = Campos(nv, 1, Preset);
                if (nk == k && nv == v) continue;
                Settings.Set(nk, nv); n++;
                if (nk != k) Settings.Remove(k);
            }
            Settings.Set(Flag, "1");
            return n;
        }
        // .bto exportado por qualquer versao (o que ja esta em ingles nao muda)
        public static string Bto(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            string[] l = Keys(text).Split('\n');
            for (int i = 0; i < l.Length; i++)
                if (l[i].StartsWith("ov.hdrs=", StringComparison.Ordinal)) l[i] = "ov.hdrs=" + Titulos(l[i].Substring(8));
            return string.Join("\n", l);
        }
    }
}
