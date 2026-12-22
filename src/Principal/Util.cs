// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Funcoes pequenas usadas por mais de uma parte do programa
// =====================================================================
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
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
        public static void SetSub(ListViewItem it, int i, string t) { if (it.SubItems[i].Text != t) it.SubItems[i].Text = t; }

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

    // v1.71: tudo o que ha dentro de uma pasta, SEM SAIR DELA: um atalho de pasta (junction/symlink) entra na lista Links e nunca e aberto. O
    // SearchOption.AllDirectories do .NET Framework atravessa esses atalhos (apagaria arquivos de outro lugar) e para tudo na primeira subpasta
    // sem acesso; aqui a subpasta sem acesso vai para Denied e o resto continua
    class Arvore
    {
        public List<string> Files = new List<string>(), Dirs = new List<string>(), Links = new List<string>(), Denied = new List<string>();
        public bool Longo;   // algum caminho com mais de 260 caracteres
        public static bool Link(string dir) { try { return (File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0; } catch (Exception) { return false; } }
        // 'open' (opcional) tenta liberar uma pasta sem acesso; devolve true para listar de novo
        public static Arvore Ler(string root, Func<string, bool> open) { Arvore a = new Arvore(); a.Add(root, 0, open); return a; }
        void Add(string dir, int level, Func<string, bool> open)
        {
            if (level > 128) return;
            string[] fs = null, ds = null;
            for (int k = 0; k < 2 && ds == null; k++)
            {
                try { fs = Directory.GetFiles(dir); ds = Directory.GetDirectories(dir); }
                catch (PathTooLongException) { Longo = true; return; }
                catch (UnauthorizedAccessException) { if (k == 1 || open == null || !open(dir)) { Denied.Add(dir); return; } }
                catch (Exception) { return; }   // sumiu no meio do caminho
            }
            Files.AddRange(fs);
            foreach (string d in ds)
            {
                FileAttributes at;
                try { at = File.GetAttributes(d); }
                catch (PathTooLongException) { Longo = true; continue; }
                catch (Exception) { Denied.Add(d); continue; }   // sem saber se e um atalho, nao entra
                if ((at & FileAttributes.ReparsePoint) != 0) { Links.Add(d); continue; }
                Dirs.Add(d); Add(d, level + 1, open);
            }
        }
        // pastas (e atalhos de pasta) da mais funda para a mais rasa, na ordem de apagar
        public List<string> Fundo()
        {
            List<string> l = new List<string>(Links); l.AddRange(Dirs);
            l.Sort(delegate(string a, string b) { return b.Length.CompareTo(a.Length); });
            return l;
        }
    }
}
