// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Le os dados embutidos no .exe (imagens/binarios em base64 que antes ficavam no codigo)
// =====================================================================
using System;
using System.IO;
using System.Text;

namespace BunoTunner
{
    // Os arquivos de src/Recursos/*.txt sao embutidos no .exe pelo build.bat como "bt.<nome>".
    // Antes ficavam como texto dentro do codigo e ocupavam quase toda a tabela de textos do .NET (limite de 16 MB).
    static class Res
    {
        static string Read(string name)
        {
            try
            {
                using (Stream s = typeof(Res).Assembly.GetManifestResourceStream("bt." + name))
                {
                    if (s == null) return "";
                    using (StreamReader r = new StreamReader(s, new UTF8Encoding(false))) return r.ReadToEnd().Replace("\r", "");   // se o Git trocar o fim de linha para CRLF
                }
            }
            catch (Exception) { return ""; }
        }
        // texto inteiro
        public static string Text(string name) { return Read(name); }
        // um item por linha
        public static string[] Lines(string name)
        {
            string t = Read(name);
            return t.Length == 0 ? new string[0] : t.Split('\n');
        }
        // uma linha por item, campos separados por tabulacao
        public static string[][] Rows(string name)
        {
            string[] l = Lines(name);
            string[][] r = new string[l.Length][];
            for (int i = 0; i < l.Length; i++) r[i] = l[i].Split('\t');
            return r;
        }
    }
}
