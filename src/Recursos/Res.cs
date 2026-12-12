// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Le os arquivos embutidos no .exe (imagens, icones, shaders, traducao) da pasta src/Recursos
// =====================================================================
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text;

namespace BunoTunner
{
    // Cada arquivo de src/Recursos (e subpastas) vira um recurso "bt.<caminho com pontos>" dentro do .exe.
    // Ex.: src/Recursos/Icones/Steampunk/fan.png  ->  Res.Image("Icones.Steampunk.fan.png")
    // v1.59: os arquivos agora sao as imagens/binarios de verdade (antes eram texto base64, 33% maior e sempre carregado na memoria)
    static class Res
    {
        static readonly Assembly A = typeof(Res).Assembly;
        static string[] names;

        public static Stream Open(string name)
        {
            try { return A.GetManifestResourceStream("bt." + name); } catch (Exception) { return null; }
        }
        public static bool Has(string name)
        {
            using (Stream s = Open(name)) return s != null;
        }
        // bytes do arquivo (null se nao existir)
        public static byte[] Bytes(string name)
        {
            try
            {
                using (Stream s = Open(name))
                {
                    if (s == null) return null;
                    using (MemoryStream ms = new MemoryStream()) { s.CopyTo(ms); return ms.ToArray(); }
                }
            }
            catch (Exception) { return null; }
        }
        // texto inteiro (UTF-8, sem \r)
        public static string Text(string name)
        {
            try
            {
                using (Stream s = Open(name))
                {
                    if (s == null) return "";
                    using (StreamReader r = new StreamReader(s, new UTF8Encoding(false))) return r.ReadToEnd().Replace("\r", "");   // se o Git trocar o fim de linha para CRLF
                }
            }
            catch (Exception) { return ""; }
        }
        // imagem (PNG/ICO/...) copiada para um Bitmap proprio: o arquivo embutido nao fica preso na memoria
        public static Bitmap Image(string name)
        {
            try
            {
                using (Stream s = Open(name))
                {
                    if (s == null) return null;
                    using (System.Drawing.Image im = System.Drawing.Image.FromStream(s)) return new Bitmap(im);
                }
            }
            catch (Exception) { return null; }
        }
        // nomes dos arquivos embutidos que comecam com o prefixo (sem o "bt.")
        public static List<string> Names(string prefix)
        {
            if (names == null)
            {
                List<string> l = new List<string>();
                try { foreach (string n in A.GetManifestResourceNames()) if (n.StartsWith("bt.", StringComparison.Ordinal)) l.Add(n.Substring(3)); } catch (Exception) { }
                names = l.ToArray();
            }
            List<string> r = new List<string>();
            foreach (string n in names) if (n.StartsWith(prefix ?? "", StringComparison.OrdinalIgnoreCase)) r.Add(n);
            return r;
        }
        public static int Count { get { return Names("").Count; } }
    }
}
