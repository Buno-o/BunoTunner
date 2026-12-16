// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Funcoes pequenas usadas por mais de uma parte do programa
// =====================================================================
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace BunoTunner
{
    // v1.58: antes cada uma destas existia copiada em duas classes (Desinstalador/Discos, Sensores/Ventoinhas, GPU/Sensores, Benchmark/Render)
    static class Util
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);

        // so letras minusculas e numeros (para comparar nomes de programas/pastas/discos)
        public static string Norm(string s) { return Regex.Replace((s ?? "").ToLower(), "[^a-z0-9]", ""); }

        // copia para a area de transferencia (ignora texto vazio e erro de area ocupada)
        public static void Clip(string t) { if (string.IsNullOrEmpty(t)) return; try { Clipboard.SetText(t); } catch (Exception) { } }

        // texto de dica cinza dentro da caixa de texto (EM_SETCUEBANNER)
        public static void Cue(TextBox b, string t)
        {
            EventHandler set = delegate { try { SendMessage(b.Handle, 0x1501, (IntPtr)1, t); } catch (Exception) { } };
            if (b.IsHandleCreated) set(b, EventArgs.Empty); else b.HandleCreated += set;
        }

        // troca o texto de uma coluna da lista so se mudou (evita piscar)
        public static void SetSub(ListViewItem it, int i, string t) { t = Lang.T(t); if (it.SubItems[i].Text != t) it.SubItems[i].Text = t; }

        // v1.66: texto livre que vai para o .ini dentro de listas ("~|~" separa itens e "~=~" separa campos): tira o "~" e as quebras de linha
        // (a mesma limpeza do nome do sensor no overlay); sem isso o texto era cortado ao reabrir
        public static string SemSep(string t) { return (t ?? "").Replace("~", "").Replace("\r", " ").Replace("\n", " "); }

        // um nome contem o outro (sem diferenciar maiusculas)
        public static bool SameName(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            return a.IndexOf(b, StringComparison.OrdinalIgnoreCase) >= 0 || b.IndexOf(a, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // mistura duas cores (t de 0 a 1)
        public static Color Mix(Color a, Color b, double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }
    }
}
