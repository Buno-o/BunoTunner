// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  v1.70: atalho no menu Iniciar dos aplicativos que o winget so descompacta (sem instalador)
// =====================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;

namespace BunoTunner
{
    // Prime95, scrcpy, TestDisk e Godot vem em .zip: o winget descompacta em WinGet\Packages\<Id>_Microsoft.Winget.Source_... e nao cria atalho.
    // Aqui o atalho e criado depois da instalacao, refeito quando uma atualizacao muda a pasta ou o nome do .exe, e apagado quando o pacote sai.
    // So mexe nos atalhos que o proprio BunoTunner criou (anotados no .ini, chave "applinks") e que continuam apontando para onde ele deixou.
    static class AppLinks
    {
        const string Key = "applinks", Sep = "~|~", Fld = "~=~";
        public class Rec { public string Id, Name, Lnk, Exe; }

        // trocados nos testes (fora do Windows nao existe IShellLink)
        public static Action<string, string> Write = delegate(string lnk, string exe)
        {
            OcShortcut.MakeLnk(lnk, exe, "", Path.GetDirectoryName(exe), exe, "Installed by BunoTunner with winget", null, false);   // atalho comum: sem "executar como administrador"
        };
        public static Func<string, string> Target = delegate(string lnk) { return OcShortcut.LnkTarget(lnk); };
        // winget: "para todas as contas" primeiro (e o que o BunoTunner pede), depois a pasta da conta
        public static Func<string[]> Roots = delegate
        {
            return new string[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"WinGet\Packages"),
                                  Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WinGet\Packages") };
        };
        // menu Iniciar da conta; se o UAC foi aprovado com a senha de outra conta, o comum (senao o atalho ficaria no menu dela)
        public static Func<string> Menu = delegate
        {
            return Environment.GetFolderPath(AutoStart.ContaDiferente() != null ? Environment.SpecialFolder.CommonPrograms : Environment.SpecialFolder.Programs);
        };

        // ---------- achar o .exe ----------
        static void Walk(string dir, string pattern, int level, List<string> into)
        {
            try { into.AddRange(Directory.GetFiles(dir, pattern)); } catch (Exception) { }
            if (level >= 4) return;
            string[] sub; try { sub = Directory.GetDirectories(dir); } catch (Exception) { return; }
            foreach (string s in sub)
                try { if ((File.GetAttributes(s) & FileAttributes.ReparsePoint) == 0) Walk(s, pattern, level + 1, into); } catch (Exception) { }   // nao sai da pasta do pacote
        }
        // numeros do caminho ("scrcpy-win64-v5.0.1\scrcpy.exe" = 64 5 0 1), para comparar versoes: 4.10 e mais nova que 4.8
        static int CmpVer(string a, string b)
        {
            MatchCollection x = Regex.Matches(a, @"\d+(?:\.\d+)*"), y = Regex.Matches(b, @"\d+(?:\.\d+)*");
            for (int i = 0; i < Math.Max(x.Count, y.Count); i++)
            {
                string[] p = i < x.Count ? x[i].Value.Split('.') : new string[0], q = i < y.Count ? y[i].Value.Split('.') : new string[0];
                for (int k = 0; k < Math.Max(p.Length, q.Length); k++)
                {
                    long m = -1, n = -1; if (k < p.Length && !long.TryParse(p[k], out m)) m = long.MaxValue; if (k < q.Length && !long.TryParse(q[k], out n)) n = long.MaxValue;
                    if (m != n) return m.CompareTo(n);
                }
            }
            return 0;
        }
        // pastas do pacote que existem ("<Id>_Microsoft.Winget.Source_8wekyb3d8bbwe")
        static List<string> Folders(string id, string root)
        {
            List<string> r = new List<string>();
            try { if (Directory.Exists(root)) r.AddRange(Directory.GetDirectories(root, id + "_Microsoft.Winget.Source_*")); } catch (Exception) { }
            return r;
        }
        public static string Folder(string id) { foreach (string root in Roots()) foreach (string d in Folders(id, root)) return d; return null; }
        public static string Find(string id, string pattern)
        {
            string best = null, bver = "";
            foreach (string root in Roots())
                foreach (string d in Folders(id, root))
                {
                    List<string> l = new List<string>(); Walk(d, pattern, 0, l);
                    foreach (string f in l)
                    {
                        if (!f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;   // "*.exe" no Windows tambem acha ".exe_antigo"
                        if (Path.GetFileNameWithoutExtension(f).EndsWith("_console", StringComparison.OrdinalIgnoreCase)) continue;   // Godot: a versao que abre um console junto
                        string v = f.Substring(d.Length);
                        if (best == null || CmpVer(v, bver) > 0) { best = f; bver = v; }
                    }
                }
            return best;
        }

        // ---------- anotados no .ini ----------
        public static List<Rec> Load()
        {
            List<Rec> l = new List<Rec>();
            foreach (string e in Settings.Get(Key, "").Split(new string[] { Sep }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] p = e.Split(new string[] { Fld }, StringSplitOptions.None);
                if (p.Length == 4) { Rec r = new Rec(); r.Id = p[0]; r.Name = p[1]; r.Lnk = p[2]; r.Exe = p[3]; l.Add(r); }
            }
            return l;
        }
        static void Save(List<Rec> l)
        {
            List<string> s = new List<string>();
            foreach (Rec r in l) s.Add(r.Id + Fld + r.Name + Fld + r.Lnk + Fld + r.Exe);
            Settings.Set(Key, string.Join(Sep, s.ToArray()));
        }
        // o atalho no disco ainda e o que o BunoTunner criou? (o usuario pode ter posto outro com o mesmo nome)
        static bool Ours(Rec r)
        {
            try { return File.Exists(r.Lnk) && string.Equals(Target(r.Lnk), r.Exe, StringComparison.OrdinalIgnoreCase); } catch (Exception) { return false; }
        }
        // o IShellLink pede uma thread STA; as chamadas vem de threads do pool
        static void Sta(Action a)
        {
            Exception err = null;
            Thread t = new Thread(delegate() { try { a(); } catch (Exception ex) { err = ex; } });
            t.IsBackground = true; try { t.SetApartmentState(ApartmentState.STA); } catch (Exception) { }
            t.Start(); t.Join();
            if (err != null) throw err;
        }

        // ---------- criar (depois da instalacao); devolve as linhas para o log ----------
        static readonly object lk = new object();
        public static List<string> Create(AppInstaller.App a)
        {
            List<string> log = new List<string>();
            try { lock (lk) Sta(delegate { Create0(a, log); }); }
            catch (Exception ex) { log.Add("Could not create the Start menu shortcut: " + ex.Message); }
            return log;
        }
        static void Create0(AppInstaller.App a, List<string> log)
        {
            List<Rec> all = Load(); string menu = Menu();
            if (string.IsNullOrEmpty(menu)) { log.Add("Could not create the Start menu shortcut: Windows did not return the Start menu folder"); return; }
            foreach (string e in a.Links)
            {
                int i = e.IndexOf('|'); string name = e.Substring(i + 1), exe = Find(a.Id, e.Substring(0, i));
                if (exe == null)
                {
                    string d = Folder(a.Id);
                    log.Add(name + ": installed, but the program file was not found to create the shortcut. " + (d != null ? "Folder: " + d : "Look in: " + string.Join(" or ", Roots())));
                    continue;
                }
                string lnk = Path.Combine(menu, name + ".lnk");
                Rec old = all.Find(delegate(Rec r) { return string.Equals(r.Lnk, lnk, StringComparison.OrdinalIgnoreCase); });
                if (File.Exists(lnk) && (old == null || !Ours(old))) { log.Add(name + ": the Start menu already has a shortcut with this name, it was not changed. Program: " + exe); continue; }
                try { Directory.CreateDirectory(menu); Write(lnk, exe); }
                catch (Exception ex) { log.Add(name + ": could not create the shortcut (" + ex.Message + "). Program: " + exe); continue; }
                if (old != null) all.Remove(old);
                Rec n = new Rec(); n.Id = a.Id; n.Name = name; n.Lnk = lnk; n.Exe = exe; all.Add(n); Save(all);
                log.Add("Shortcut created in the Start menu: " + name);
            }
        }

        // ---------- ao abrir "Install applications": refaz o que uma atualizacao quebrou e apaga o de pacote removido ----------
        public static void Refresh() { lock (lk) { if (Load().Count > 0) Sta(Refresh0); } }
        static void Refresh0()
        {
            List<Rec> all = Load(); bool mudou = false;
            foreach (Rec r in all.ToArray())
            {
                if (File.Exists(r.Exe) && File.Exists(r.Lnk)) continue;
                if (!Ours(r)) { all.Remove(r); mudou = true; continue; }   // o usuario apagou ou trocou o atalho: nao e mais nosso
                string pat = null;
                foreach (AppInstaller.App a in AppInstaller.Apps) if (a.Links != null && string.Equals(a.Id, r.Id, StringComparison.OrdinalIgnoreCase)) foreach (string e in a.Links) if (e.EndsWith("|" + r.Name)) pat = e.Substring(0, e.IndexOf('|'));
                string exe = pat == null ? null : Find(r.Id, pat);
                try
                {
                    if (exe != null) { Write(r.Lnk, exe); r.Exe = exe; }
                    else { File.Delete(r.Lnk); all.Remove(r); }
                    mudou = true;
                }
                catch (Exception) { }   // tenta de novo na proxima vez
            }
            if (mudou) Save(all);
        }
    }
}
