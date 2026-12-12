// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Seguranca (v1.59): copia protegida do programa para as tarefas que rodam como administrador,
//  pasta segura para scripts/arquivos temporarios e conferencia de assinatura/SHA-256 de instaladores
// =====================================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

namespace BunoTunner
{
    // ------------------------------------------------------------------
    //  Copia protegida: as tarefas agendadas (iniciar com o Windows e atalhos de OC) rodam como administrador sem perguntar.
    //  Se elas apontassem para o .exe portable (Downloads, Area de Trabalho...), qualquer programa sem admin poderia trocar
    //  o arquivo e ganhar admin no proximo login. Por isso elas apontam para uma copia em Arquivos de Programas, que so
    //  administradores alteram. A copia usa as configuracoes da pasta do .exe portable (guardada no registro, em HKLM).
    // ------------------------------------------------------------------
    static class CopiaProtegida
    {
        const string Key = @"SOFTWARE\BunoTunner";
        public static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "BunoTunner"); } }
        public static string Exe { get { return Path.Combine(Dir, "BunoTunner.exe"); } }
        static bool SamePath(string a, string b)
        {
            try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); } catch (Exception) { return false; }
        }
        public static bool IsSelf { get { return SamePath(Application.ExecutablePath, Exe); } }

        // pasta das configuracoes (BunoTunner.ini), logs e ferramentas: a do .exe; na copia protegida, a do .exe portable
        static string dados;
        public static string Dados
        {
            get
            {
                if (dados != null) return dados;
                string b = AppDomain.CurrentDomain.BaseDirectory;
                if (IsSelf)
                    try
                    {
                        using (RegistryKey k = Registry.LocalMachine.OpenSubKey(Key))
                        {
                            string d = k == null ? null : k.GetValue("DataDir") as string;
                            if (!string.IsNullOrEmpty(d) && Directory.Exists(d)) b = d;
                        }
                    }
                    catch (Exception) { }
                dados = b;
                return b;
            }
        }
        // grava qual pasta a copia deve usar (so quando as tarefas sao criadas, ou na primeira migracao)
        public static void SetDados(string dir, bool soSeFaltar)
        {
            try
            {
                if (string.IsNullOrEmpty(dir) || SamePath(dir, Dir)) return;
                using (RegistryKey k = Registry.LocalMachine.CreateSubKey(Key))
                {
                    if (soSeFaltar && !string.IsNullOrEmpty(k.GetValue("DataDir") as string)) return;
                    k.SetValue("DataDir", dir.TrimEnd('\\'));
                }
            }
            catch (Exception) { }
        }

        static Version Ver(string f)
        {
            try { FileVersionInfo v = FileVersionInfo.GetVersionInfo(f); return new Version(v.FileMajorPart, v.FileMinorPart, v.FileBuildPart, v.FilePrivatePart); }
            catch (Exception) { return new Version(0, 0); }
        }
        public static string Sha256(string f)
        {
            using (SHA256 h = SHA256.Create()) using (FileStream s = File.OpenRead(f)) return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
        }

        // deixa a copia igual ao .exe em uso (nunca volta para uma versao mais velha) e devolve o caminho que as tarefas devem usar
        public static string Sync(out string err)
        {
            err = null;
            string cur = Application.ExecutablePath;
            if (IsSelf) return cur;
            try
            {
                Directory.CreateDirectory(Dir);
                string old = Exe + ".old";
                try { if (File.Exists(old)) File.Delete(old); } catch (Exception) { }
                if (File.Exists(Exe))
                {
                    if (Ver(Exe) > Ver(cur)) return Exe;               // a copia ja e mais nova (ela mesma se atualizou)
                    if (Sha256(Exe) == Sha256(cur)) return Exe;         // ja igual
                }
                string tmp = Exe + ".new";
                File.Copy(cur, tmp, true);
                if (File.Exists(Exe)) File.Move(Exe, old);             // um .exe em uso (na bandeja) pode ser renomeado
                File.Move(tmp, Exe);
                try { File.Delete(old); } catch (Exception) { }         // se ainda estiver em uso, sai na proxima vez
                return Exe;
            }
            catch (Exception ex) { err = ex.Message; return cur; }
        }

        // tarefas do BunoTunner no Agendador: { caminho, XML }
        static object Call(object o, string m, params object[] a) { return o.GetType().InvokeMember(m, BindingFlags.InvokeMethod, null, o, a); }
        static object Prop(object o, string p, params object[] a) { return o.GetType().InvokeMember(p, BindingFlags.GetProperty, null, o, a); }
        static List<string[]> Tarefas()
        {
            List<string[]> r = new List<string[]>();
            object svc = null;
            try
            {
                Type t = Type.GetTypeFromProgID("Schedule.Service");
                if (t == null) return r;
                svc = Activator.CreateInstance(t);
                Call(svc, "Connect");
                object root = Call(svc, "GetFolder", "\\");
                try { object tk = Call(root, "GetTask", "BunoTunner"); r.Add(new string[] { "BunoTunner", (string)Prop(tk, "Xml") }); } catch (Exception) { }
                try
                {
                    object f = Call(svc, "GetFolder", "\\BunoTunner");
                    object col = Call(f, "GetTasks", 1);   // 1 = inclui as ocultas
                    int n = Convert.ToInt32(Prop(col, "Count"));
                    for (int i = 1; i <= n; i++)
                    {
                        object tk = Prop(col, "Item", i);
                        r.Add(new string[] { "BunoTunner\\" + (string)Prop(tk, "Name"), (string)Prop(tk, "Xml") });
                    }
                }
                catch (Exception) { }
            }
            catch (Exception) { }
            finally { if (svc != null) try { Marshal.ReleaseComObject(svc); } catch (Exception) { } }
            return r;
        }
        static string Comando(string xml)
        {
            Match m = Regex.Match(xml ?? "", "<Command>([^<]*)</Command>");
            return m.Success ? System.Net.WebUtility.HtmlDecode(m.Groups[1].Value).Trim().Trim('"') : "";
        }

        // na abertura (em segundo plano): mantem a copia atualizada e passa as tarefas antigas (que apontavam para o .exe portable) para ela
        public static void Manter()
        {
            if (Settings.Get("prot.ver", "") == Xp.Version && Settings.Get("prot.on", "0") != "1") return;   // ja conferido nesta versao e sem tarefas
            List<string[]> ts = Tarefas();
            List<string[]> nossas = new List<string[]>();
            foreach (string[] t in ts) if (Comando(t[1]).EndsWith("BunoTunner.exe", StringComparison.OrdinalIgnoreCase)) nossas.Add(t);
            Settings.Set("prot.ver", Xp.Version);
            Settings.Set("prot.on", nossas.Count > 0 ? "1" : "0");
            if (nossas.Count == 0) return;
            string err; string exe = Sync(out err);
            if (err != null) { Diag.Note("Cópia protegida: " + err); return; }
            if (!SamePath(exe, Exe)) return;
            foreach (string[] t in nossas)
            {
                string cmd = Comando(t[1]);
                if (SamePath(cmd, Exe)) continue;
                SetDados(Path.GetDirectoryName(cmd), true);   // a pasta do .exe antigo guarda as configuracoes
                string x = Regex.Replace(t[1], "<Command>[^<]*</Command>", "<Command>" + SecurityElement.Escape(Exe) + "</Command>");
                x = Regex.Replace(x, "<WorkingDirectory>[^<]*</WorkingDirectory>", "<WorkingDirectory>" + SecurityElement.Escape(Dir) + "</WorkingDirectory>");
                string c; Registrar(t[0], x, out c);
                if (c.Length > 0) Diag.Note("Cópia protegida: tarefa " + t[0] + ": " + c);
            }
        }
        // cria/atualiza uma tarefa a partir do XML (o XML fica na pasta segura, que so administradores alteram)
        public static bool Registrar(string task, string xml, out string err)
        {
            err = "";
            try
            {
                string f = PastaSegura.Arquivo("tarefa.xml");
                File.WriteAllText(f, xml, Encoding.Unicode);
                int c; string o = Proc.Run("schtasks.exe", "/create /tn \"" + task + "\" /xml \"" + f + "\" /f", 30000, out c);
                try { File.Delete(f); } catch (Exception) { }
                if (c != 0) err = (o ?? "").Trim();
                return c == 0;
            }
            catch (Exception ex) { err = ex.Message; return false; }
        }
        // caminho que uma tarefa nova deve usar (atualiza a copia e grava a pasta das configuracoes)
        public static string ParaTarefa()
        {
            string err; string exe = Sync(out err);
            if (SamePath(exe, Exe)) { if (!IsSelf) SetDados(AppDomain.CurrentDomain.BaseDirectory, false); Settings.Set("prot.on", "1"); }
            else if (err != null) Diag.Note("Cópia protegida: " + err);
            return exe;
        }
    }

    // pasta para scripts, XMLs de tarefas e instaladores baixados: dentro de Arquivos de Programas, onde so administradores alteram
    // (antes: %TEMP% e %ProgramData%, onde um programa sem admin conseguiria trocar o arquivo entre a gravacao e o uso)
    static class PastaSegura
    {
        public static string Dir()
        {
            string d = Path.Combine(CopiaProtegida.Dir, "dados");
            Directory.CreateDirectory(d);
            return d;
        }
        // caminho de um arquivo novo (apaga o que existir com o mesmo nome)
        public static string Arquivo(string name)
        {
            string f = Path.Combine(Dir(), name);
            if (File.Exists(f)) File.Delete(f);
            return f;
        }
    }

    static class Assinatura
    {
        // status da assinatura digital (Valid, NotSigned, HashMismatch...) e quem assinou; o Windows tambem confere o hash do arquivo
        public static string Status(string file, out string signer)
        {
            signer = "";
            int c;
            string o = Proc.Run("powershell.exe", "-NoProfile -NonInteractive -Command \"$s = Get-AuthenticodeSignature -LiteralPath '" + file.Replace("'", "''") +
                "'; $s.Status.ToString() + '|' + $s.SignerCertificate.Subject\"", 120000, out c).Trim();
            string[] p = o.Split(new char[] { '|' }, 2);
            if (p.Length == 2) signer = p[1].Trim();
            return p[0].Trim();
        }
    }
}
