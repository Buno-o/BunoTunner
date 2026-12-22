// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Instalacao em C:\Program Files\BunoTunner (v1.60), pasta segura e conferencia de assinatura/SHA-256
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
    //  v1.60: o programa fica instalado em C:\Program Files\BunoTunner (so administradores alteram):
    //    BunoTunner.exe, Dados\ (BunoTunner.ini, .bak, logs, backups, scripts e XMLs das tarefas).
    //  Na primeira vez que roda de outro lugar (ex.: Downloads do GitHub), pergunta se pode se instalar;
    //  se sim, copia o .exe, traz as configuracoes, abre o instalado e o .exe baixado e apagado.
    //  As tarefas que rodam como administrador sem perguntar (iniciar com o Windows e atalhos de OC)
    //  so apontam para o .exe instalado. BIOS baixadas continuam em Downloads\BunoTunner\BIOS.
    //  (v1.59 tinha uma "copia protegida" no mesmo lugar, com as configuracoes na pasta do .exe portable)
    // ------------------------------------------------------------------
    static class Instalacao
    {
        const string Key = @"SOFTWARE\BunoTunner";   // v1.59 guardava aqui a pasta do .exe portable (DataDir)
        public static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "BunoTunner"); } }
        public static string Exe { get { return Path.Combine(Dir, "BunoTunner.exe"); } }
        static bool SamePath(string a, string b)
        {
            try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); } catch (Exception) { return false; }
        }
        public static bool IsInstalled { get { return SamePath(Application.ExecutablePath, Exe); } }

        // pasta das configuracoes, logs e backups: Program Files\BunoTunner\Dados no instalado; a pasta do .exe no portable
        static string dados;
        public static string Dados
        {
            get
            {
                if (dados != null) return dados;
                string d = AppDomain.CurrentDomain.BaseDirectory;
                if (IsInstalled) { d = Path.Combine(Dir, "Dados"); try { Directory.CreateDirectory(d); } catch (Exception) { } }
                dados = d;
                return d;
            }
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
        static string OldDataDir()
        {
            try { using (RegistryKey k = Registry.LocalMachine.OpenSubKey(Key)) { string d = k == null ? null : k.GetValue("DataDir") as string; return string.IsNullOrEmpty(d) ? null : d; } }
            catch (Exception) { return null; }
        }

        // ---------- configuracoes: traz o BunoTunner.ini mais novo das pastas antigas para Dados ----------
        // as outras copias vao para Dados\antigo (nada se perde) e somem de Downloads/da pasta antiga
        public static void MigrarDados(string portableDir)
        {
            if (!IsInstalled && portableDir == null) return;
            string dst = Path.Combine(Dir, "Dados");
            try { Directory.CreateDirectory(dst); } catch (Exception) { return; }
            List<string> fontes = new List<string>();
            foreach (string d in new string[] { portableDir, OldDataDir(), Dir })
                if (!string.IsNullOrEmpty(d) && !SamePath(d, dst) && Directory.Exists(d) && !fontes.Exists(delegate(string x) { return SamePath(x, d); })) fontes.Add(d);
            string alvo = Path.Combine(dst, "BunoTunner.ini");
            if (!File.Exists(alvo))
            {
                string melhor = null; DateTime t = DateTime.MinValue;
                foreach (string d in fontes)
                {
                    string f = Path.Combine(d, "BunoTunner.ini");
                    try { if (File.Exists(f) && new FileInfo(f).Length > 0 && File.GetLastWriteTimeUtc(f) > t) { t = File.GetLastWriteTimeUtc(f); melhor = f; } } catch (Exception) { }
                }
                if (melhor != null) try { File.Copy(melhor, alvo, false); } catch (Exception ex) { Diag.Note("Installation: did not copy " + melhor + ": " + DiagRun.FromWin(ex.Message)); return; }
            }
            // v1.61: configuracoes do overlay (.bto do BunoTunner) das pastas antigas tambem vao para Dados
            List<string> origens = new List<string>();
            foreach (string d in fontes) if (MoverBto(d, dst) > 0) origens.Add(d);
            bool oc = false;
            try { oc = OcShortcut.IsOcArgs(Environment.GetCommandLineArgs()); } catch (Exception) { }
            if (IsInstalled && !oc)   // o atalho de OC (processo rapido) nao mexe no .ini
            {
                // uma vez so: Downloads, Area de Trabalho e Documentos (so o 1o nivel) e as pastas de origem anotadas.
                // Depois disso, um .bto salvo de proposito nessas pastas fica onde foi salvo.
                if (Settings.Get("inst.bto", "0") != "1")
                {
                    List<string> us = PastasDoUsuario();
                    foreach (string o in Settings.Get("inst.origem", "").Split(';')) if (o.Trim().Length > 0) us.Add(o.Trim());
                    List<string> vistos = new List<string>(fontes);
                    foreach (string d in us)
                    {
                        if (string.IsNullOrEmpty(d) || SamePath(d, dst) || !Directory.Exists(d) || vistos.Exists(delegate(string x) { return SamePath(x, d); })) continue;
                        vistos.Add(d);
                        if (MoverBto(d, dst) > 0) origens.Add(d);
                    }
                    Settings.Set("inst.bto", "1");
                }
                AnotarOrigem(origens.ToArray());
            }
            if (!File.Exists(alvo)) return;
            // guarda o resto em Dados\antigo e limpa a pasta antiga
            string ant = Path.Combine(dst, "old");
            int n = 0;
            foreach (string d in fontes)
                foreach (string nome in new string[] { "BunoTunner.ini", "BunoTunner.ini.bak", "BunoTunner.ini.tmp", "BunoTunner_startup.log", "BunoTunner_drivers.log" })
                {
                    string f = Path.Combine(d, nome);
                    try
                    {
                        if (!File.Exists(f)) continue;
                        Directory.CreateDirectory(ant);
                        string g = Path.Combine(ant, nome + "." + (++n));
                        if (File.Exists(g)) File.Delete(g);
                        File.Move(f, g);
                    }
                    catch (Exception ex) { Diag.Note("Installation: did not move " + f + ": " + DiagRun.FromWin(ex.Message)); }
                }
            // pastas de ferramentas e backups que ficavam ao lado do .exe portable
            foreach (string d in fontes)
                foreach (string sub in new string[] { "Tools\\mVolt+", "BunoTunner_backup" })   // so as pastas do BunoTunner
                {
                    string s = Path.Combine(d, sub), t2 = Path.Combine(dst, sub);
                    try { if (Directory.Exists(s) && !Directory.Exists(t2)) { Directory.CreateDirectory(Path.GetDirectoryName(t2)); Directory.Move(s, t2); } } catch (Exception ex) { Diag.Note("Installation: did not move the folder " + s + ": " + DiagRun.FromWin(ex.Message)); }
                }
            try { using (RegistryKey k = Registry.LocalMachine.OpenSubKey(Key, true)) if (k != null) k.DeleteValue("DataDir", false); } catch (Exception) { }
        }

        // ---------- v1.61: configuracoes do overlay (.bto) ----------
        public const string BtoCabecalho = "# BunoTunner - overlay configuration";   // 1a linha do Overlay.Export
        public const string BtoCabecalhoPt = "# BunoTunner - configuração do overlay";   // a mesma linha ate a v1.68
        // e um .bto do BunoTunner? (so pelo conteudo: outros programas tambem usam .bto)
        public static bool EhBto(string f)
        {
            try
            {
                if (!f.EndsWith(".bto", StringComparison.OrdinalIgnoreCase)) return false;
                FileInfo fi = new FileInfo(f);
                if (!fi.Exists || fi.Length > 1024 * 1024) return false;
                using (StreamReader r = new StreamReader(f, new UTF8Encoding(false), true))
                {
                    string l = r.ReadLine();
                    if (l == null) return false;
                    l = l.TrimStart('\uFEFF').Trim();
                    return l == BtoCabecalho || l == BtoCabecalhoPt;
                }
            }
            catch (Exception) { return false; }
        }
        // caminho livre na pasta: "nome.bto", "nome (2).bto", "nome (3).bto"...
        public static string NomeLivre(string dir, string nome)
        {
            string b = Path.GetFileNameWithoutExtension(nome), e = Path.GetExtension(nome);
            string f = Path.Combine(dir, nome);
            for (int i = 2; File.Exists(f) && i < 10000; i++) f = Path.Combine(dir, b + " (" + i + ")" + e);
            return f;
        }
        static bool Iguais(string a, string b)
        {
            try { return new FileInfo(a).Length == new FileInfo(b).Length && Sha256(a) == Sha256(b); } catch (Exception) { return false; }
        }
        // move os .bto do BunoTunner de uma pasta (so o 1o nivel, sem subpastas) para Dados; nunca sobrescreve
        static int MoverBto(string de, string dst)
        {
            string[] fs;
            try { fs = Directory.GetFiles(de, "*.bto", SearchOption.TopDirectoryOnly); } catch (Exception) { return 0; }
            int n = 0;
            foreach (string f in fs)
            {
                if (!EhBto(f)) continue;
                try
                {
                    string g = Path.Combine(dst, Path.GetFileName(f));
                    if (File.Exists(g) && Iguais(f, g)) File.Delete(f);   // copia identica a que ja esta em Dados: nada se perde
                    else File.Move(f, NomeLivre(dst, Path.GetFileName(f)));
                    n++;
                }
                catch (Exception ex) { Diag.Note("Installation: did not move " + f + ": " + DiagRun.FromWin(ex.Message)); }
            }
            if (n > 0) Diag.Note("Installation: " + n + " overlay configuration(s) (.bto) moved from " + de + " to " + dst);
            return n;
        }
        // Downloads (inclusive se foi mudada de lugar), Area de Trabalho e Documentos
        static List<string> PastasDoUsuario()
        {
            List<string> r = new List<string>();
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders"))
                {
                    string v = k == null ? null : k.GetValue("{374DE290-123F-4565-9164-39C4925E467B}") as string;
                    if (!string.IsNullOrEmpty(v)) r.Add(Environment.ExpandEnvironmentVariables(v));
                }
            }
            catch (Exception) { }
            try { r.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")); } catch (Exception) { }
            try { r.Add(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)); } catch (Exception) { }
            try { r.Add(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)); } catch (Exception) { }
            return r;
        }
        // guarda no .ini as pastas de onde o programa e as configuracoes vieram (para as proximas versoes acharem)
        static void AnotarOrigem(params string[] pastas)
        {
            try
            {
                List<string> l = new List<string>();
                foreach (string o in Settings.Get("inst.origem", "").Split(';')) if (o.Trim().Length > 0) l.Add(o.Trim());
                bool mudou = false;
                foreach (string p in pastas)
                {
                    if (string.IsNullOrEmpty(p) || SamePath(p, Dir) || SamePath(p, Path.Combine(Dir, "Dados"))) continue;
                    if (l.Exists(delegate(string x) { return SamePath(x, p); })) continue;
                    l.Add(p.TrimEnd('\\')); mudou = true;
                }
                while (l.Count > 6) { l.RemoveAt(0); mudou = true; }
                if (mudou) Settings.Set("inst.origem", string.Join(";", l.ToArray()));
            }
            catch (Exception) { }
        }

        // ---------- instalar / atualizar o instalado com este .exe ----------
        static bool Copiar(out string err)
        {
            err = null;
            string cur = Application.ExecutablePath;
            try
            {
                Directory.CreateDirectory(Dir);
                string old = Exe + ".old";
                try { if (File.Exists(old)) File.Delete(old); } catch (Exception) { }
                if (File.Exists(Exe) && Sha256(Exe) == Sha256(cur)) return true;
                string tmp = Exe + ".new";
                File.Copy(cur, tmp, true);
                bool ren = false;
                if (File.Exists(Exe)) { File.Move(Exe, old); ren = true; }   // um .exe em uso pode ser renomeado
                try { File.Move(tmp, Exe); }
                catch (Exception)
                {
                    // v1.71: a troca falhou no meio: devolve o que estava instalado (antes ficava sem BunoTunner.exe na pasta)
                    if (ren) try { if (!File.Exists(Exe)) File.Move(old, Exe); } catch (Exception) { }
                    try { File.Delete(tmp); } catch (Exception) { }
                    throw;
                }
                try { File.Delete(old); } catch (Exception) { }
                return true;
            }
            catch (Exception ex) { err = ex.Message; return false; }
        }
        // instala, traz as configuracoes e abre o instalado (este processo deve fechar em seguida)
        static bool InstalarEAbrir(bool copiar)
        {
            string err = null;
            if (copiar && !Copiar(out err))
            {
                MessageBox.Show("Could not install in " + Dir + ":\n" + err + "\n\nBunoTunner will open from here (portable).", "BunoTunner", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            Settings.Flush();
            MigrarDados(AppDomain.CurrentDomain.BaseDirectory);
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(Exe, "--restart " + Process.GetCurrentProcess().Id + " --delete \"" + Application.ExecutablePath + "\"");
                psi.WorkingDirectory = Dir;
                Proc.Open(psi);
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Installed in " + Dir + ", but could not open it from there:\n" + ex.Message, "BunoTunner", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }

        // na abertura, rodando de fora de Program Files: pergunta (uma vez) se pode instalar. true = este processo deve fechar
        public static bool Oferecer()
        {
            if (IsInstalled) return false;
            try
            {
                string cur = Application.ExecutablePath;
                bool existe = File.Exists(Exe);
                if (Settings.Get("inst.recusado", "0") == "1") return false;
                string pergunta;
                bool copiar = true;
                if (existe)
                {
                    Version vi = Ver(Exe), va = Ver(cur);
                    if (va > vi) pergunta = "BunoTunner is already installed in " + Dir + " (version " + vi + ").\n\nUpdate the installed copy to version " + va + " (this file) and open it from there?";
                    else { pergunta = "BunoTunner is already installed in " + Dir + " (version " + vi + ").\n\nOpen the installed copy?"; copiar = va == vi; }
                }
                else
                    pergunta = "Install BunoTunner in " + Dir + "?\n\n" +
                        "• The program and the settings (Dados folder) stay there, where only administrators can change them.\n" +
                        "• The settings next to this file are taken along.\n" +
                        "• Downloaded BIOS files stay in Downloads\\BunoTunner\\BIOS and the reports on the Desktop.\n" +
                        "• This file is deleted after installing.\n\n" +
                        "No = keep using it from here (portable). This question will not appear again.";
                DialogResult r = MessageBox.Show(pergunta, "BunoTunner - installation", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (r != DialogResult.Yes) { Settings.Set("inst.recusado", "1"); Settings.Flush(); return false; }
                return InstalarEAbrir(copiar);
            }
            catch (Exception ex) { Diag.Note("Installation: " + DiagRun.FromWin(ex.Message)); return false; }
        }

        // aberto pelo instalador: apaga o .exe baixado (so se for igual ao instalado)
        public static void ApagarAntigo(string[] args)
        {
            for (int i = 1; i + 1 < args.Length; i++)
                if (args[i] == "--delete")
                {
                    string f = args[i + 1];
                    try { if (IsInstalled) AnotarOrigem(Path.GetDirectoryName(Path.GetFullPath(f))); } catch (Exception) { }   // v1.61
                    try
                    {
                        if (!IsInstalled || SamePath(f, Exe) || !f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(f)) return;
                        if (Sha256(f) != Sha256(Exe)) return;   // so apaga uma copia identica a instalada
                        for (int k = 0; k < 10 && File.Exists(f); k++) { try { File.Delete(f); } catch (Exception) { System.Threading.Thread.Sleep(300); } }
                    }
                    catch (Exception ex) { Diag.Note("Installation: did not delete " + f + ": " + DiagRun.FromWin(ex.Message)); }
                }
        }

        // ---------- tarefas agendadas do BunoTunner: { caminho, XML } ----------
        static object Call(object o, string m, params object[] a) { return o.GetType().InvokeMember(m, BindingFlags.InvokeMethod, null, o, a); }
        static object Prop(object o, string p, params object[] a) { return o.GetType().InvokeMember(p, BindingFlags.GetProperty, null, o, a); }
        public static List<string[]> Tarefas()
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
                // v1.61: procura pelo nome nas listas (GetTask/GetFolder de algo que nao existe dava excecao, e ela aparecia no relatorio)
                try
                {
                    object col = Call(root, "GetTasks", 1);   // 1 = inclui as ocultas
                    int n = Convert.ToInt32(Prop(col, "Count"));
                    for (int i = 1; i <= n; i++)
                    {
                        object tk = Prop(col, "Item", i);
                        if (string.Equals((string)Prop(tk, "Name"), "BunoTunner", StringComparison.OrdinalIgnoreCase)) { r.Add(new string[] { "BunoTunner", (string)Prop(tk, "Xml"), Ultima(tk) }); break; }
                    }
                }
                catch (Exception) { }
                try
                {
                    bool tem = false;
                    object fs = Call(root, "GetFolders", 0);
                    int m = Convert.ToInt32(Prop(fs, "Count"));
                    for (int i = 1; i <= m && !tem; i++) tem = string.Equals((string)Prop(Prop(fs, "Item", i), "Name"), "BunoTunner", StringComparison.OrdinalIgnoreCase);
                    if (tem)   // pasta dos atalhos de OC
                    {
                        object f = Call(svc, "GetFolder", "\\BunoTunner");
                        object col = Call(f, "GetTasks", 1);
                        int n = Convert.ToInt32(Prop(col, "Count"));
                        for (int i = 1; i <= n; i++)
                        {
                            object tk = Prop(col, "Item", i);
                            r.Add(new string[] { "BunoTunner\\" + (string)Prop(tk, "Name"), (string)Prop(tk, "Xml"), Ultima(tk) });
                        }
                    }
                }
                catch (Exception) { }
            }
            catch (Exception) { }
            finally { if (svc != null) try { Marshal.ReleaseComObject(svc); } catch (Exception) { } }
            return r;
        }
        // v1.64: ultima execucao da tarefa: "data|codigo" (codigo = LastTaskResult; data vazia = nunca rodou)
        static string Ultima(object tk)
        {
            try
            {
                DateTime t = Convert.ToDateTime(Prop(tk, "LastRunTime"));
                int c = Convert.ToInt32(Prop(tk, "LastTaskResult"));
                return (t.Year < 2000 ? "" : t.ToString("yyyy-MM-dd HH:mm")) + "|" + c;
            }
            catch (Exception) { return ""; }
        }
        // v1.64: o que o codigo da ultima execucao quer dizer (para o relatorio); ok = funcionou
        public static string Resultado(int c, out bool ok)
        {
            ok = true;
            switch (c)
            {
                case 0: return "ok";
                case 0x41301: return "running now (ok)";
                case 0x41303: return "has not run yet";
                case unchecked((int)0x8004131F): return "was already open (ok)";
                case unchecked((int)0xC000013A): return "closed by the user/Windows (ok)";
            }
            ok = false;
            if (c == 1) return "ended with code 1 (for an OC shortcut: the OC was not applied)";
            string h = "0x" + c.ToString("X8");
            switch (c)
            {
                case unchecked((int)0x80070002): return "error " + h + " (file not found)";
                case unchecked((int)0x8007010B): return "error " + h + " (invalid working folder)";
                case unchecked((int)0x80070005): return "error " + h + " (access denied)";
                case unchecked((int)0x800710E0): return "error " + h + " (Windows refused to start the task)";
                case unchecked((int)0x8004130F): return "error " + h + " (missing the account password/credential)";
            }
            return "error " + h;
        }
        public static string Comando(string xml)
        {
            Match m = Regex.Match(xml ?? "", "<Command>([^<]*)</Command>");
            return m.Success ? System.Net.WebUtility.HtmlDecode(m.Groups[1].Value).Trim().Trim('"') : "";
        }
        public static bool ApontaInstalado(string cmd) { return SamePath(cmd, Exe); }
        public static volatile bool Mantido;   // a manutencao das tarefas ja rodou nesta sessao
        public static string Corrigidas = "";   // v1.61: tarefas que a manutencao passou para o instalado nesta sessao (para o relatorio)
        public static event Action TarefasMudaram;   // v1.61: a tela principal atualiza o botao "Iniciar com o Windows"

        // na abertura (em segundo plano), so no instalado: tarefas antigas (que apontavam para outro BunoTunner.exe) passam para o instalado
        public static void Manter()
        {
            bool mudou = false;
            try
            {
                if (!IsInstalled) return;
                if (Settings.Get("prot.ver", "") == Xp.Version && Settings.Get("prot.on", "0") != "1") return;   // ja conferido nesta versao e sem tarefas
                List<string[]> nossas = new List<string[]>();
                foreach (string[] t in Tarefas()) if (Comando(t[1]).EndsWith("BunoTunner.exe", StringComparison.OrdinalIgnoreCase)) nossas.Add(t);
                Settings.Set("prot.ver", Xp.Version);
                Settings.Set("prot.on", nossas.Count > 0 ? "1" : "0");
                List<string> ok = new List<string>(), falhas = new List<string>();
                foreach (string[] t in nossas)
                {
                    if (ApontaInstalado(Comando(t[1]))) continue;
                    string x = Regex.Replace(t[1], "<Command>[^<]*</Command>", "<Command>" + SecurityElement.Escape(Exe) + "</Command>");
                    x = Regex.Replace(x, "<WorkingDirectory>[^<]*</WorkingDirectory>", "<WorkingDirectory>" + SecurityElement.Escape(Dir) + "</WorkingDirectory>");
                    string c; bool feito = Registrar(t[0], x, out c);
                    // v1.61: a de iniciar com o Windows, se o XML antigo for recusado, e recriada do zero (o mesmo XML do botao)
                    if (!feito && t[0] == "BunoTunner") { string c2; feito = Registrar(t[0], AutoStart.Xml(Exe), out c2); if (!feito) c += " / " + c2; }
                    if (feito) { ok.Add(t[0]); mudou = true; Diag.Note("Task " + t[0] + ": switched to the installed BunoTunner"); }
                    else { falhas.Add(t[0] + ": " + c); Diag.Note("Task " + t[0] + ": could not switch to the installed copy: " + c); }
                }
                Corrigidas = string.Join(", ", ok.ToArray());
                // v1.61: guarda a ultima falha (aparece no relatorio mesmo se ele for gerado antes desta conferencia)
                string e = Regex.Replace(string.Join(" | ", falhas.ToArray()), @"\s+", " ").Trim();
                if (e.Length > 400) e = e.Substring(0, 400) + "…";
                Settings.Set("prot.err", e);
            }
            finally
            {
                Mantido = true;
                if (mudou) { Action a = TarefasMudaram; if (a != null) try { a(); } catch (Exception) { } }
            }
        }
        // cria/atualiza uma tarefa a partir do XML (o XML fica na pasta segura, que so administradores alteram)
        public static bool Registrar(string task, string xml, out string err)
        {
            err = "";
            string e1;
            try
            {
                string f = PastaSegura.Arquivo("task.xml");
                File.WriteAllText(f, xml, Encoding.Unicode);
                int c; string o = Proc.Run("schtasks.exe", "/create /tn \"" + task + "\" /xml \"" + f + "\" /f", 30000, out c);
                try { File.Delete(f); } catch (Exception) { }
                if (c == 0) return true;
                e1 = (o ?? "").Trim();
                if (e1.Length == 0) e1 = "schtasks: code " + c;
            }
            catch (Exception ex) { e1 = ex.Message; }
            // v1.61: o schtasks recusou: tenta o mesmo XML direto pelo Agendador de Tarefas
            string e2 = RegistrarCom(task, xml);
            if (e2 == null) { Diag.Note("Task " + task + ": schtasks refused it (" + e1 + "); registered directly through the Task Scheduler"); return true; }
            err = e1 + " / Task Scheduler: " + e2;
            return false;
        }
        static string RegistrarCom(string task, string xml)
        {
            object svc = null;
            try
            {
                Type t = Type.GetTypeFromProgID("Schedule.Service");
                if (t == null) return "unavailable";
                svc = Activator.CreateInstance(t);
                Call(svc, "Connect");
                object root = Call(svc, "GetFolder", "\\");
                // 6 = cria ou atualiza; 3 = so com o usuario conectado (InteractiveToken), como as tarefas do BunoTunner
                Call(root, "RegisterTask", task, xml, 6, null, null, 3, null);
                return null;
            }
            catch (Exception ex) { return (ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex).Message; }
            finally { if (svc != null) try { Marshal.ReleaseComObject(svc); } catch (Exception) { } }
        }
        // caminho que uma tarefa nova deve usar; null = nao instalado (as tarefas so podem apontar para o .exe instalado)
        public static string ParaTarefa()
        {
            if (!IsInstalled) return null;
            Settings.Set("prot.on", "1");
            return Exe;
        }
        public const string PrecisaInstalar = "Start with Windows and the OC shortcuts only work with BunoTunner installed in C:\\Program Files\\BunoTunner.";
        // (tela principal) oferece instalar e reabrir de la
        public static void PedirInstalar(IWin32Window owner)
        {
            DialogResult r = MessageBox.Show(owner,
                "Starting with Windows and the OC shortcuts run as administrator without asking. For safety, this only works with BunoTunner installed in " + Dir + ".\n\n" +
                "Install now? The program closes and opens from there (with your settings); then just turn it on again.",
                "BunoTunner - installation", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r == DialogResult.Yes && InstalarEAbrir(true)) Application.Exit();
        }
    }

    // pasta para scripts, XMLs de tarefas e instaladores baixados: Program Files\BunoTunner\Dados, onde so administradores alteram
    static class PastaSegura
    {
        public static string Dir()
        {
            string d = Path.Combine(Instalacao.Dir, "Dados");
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

    // v1.66: DLLs do Windows/driver que o programa usa pelo nome. O Windows procura primeiro na pasta do .exe: rodando de Downloads, uma DLL
    // com esse nome largada la seria carregada como administrador. Agora vem sempre do System32 (caminho completo)
    static class SysDll
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryW(string f);
        public static string Caminho(string name) { return Path.Combine(Environment.SystemDirectory, name); }
        // carrega do System32 (IntPtr.Zero se nao existe la)
        public static IntPtr Load(string name)
        {
            try { string p = Caminho(name); return File.Exists(p) ? LoadLibraryW(p) : IntPtr.Zero; }
            catch (Exception) { return IntPtr.Zero; }
        }
        // carrega antes do 1o uso as que entram por [DllImport("nome.dll")] / LoadLibrary("nome.dll"): ja carregada, o Windows usa essa
        // e nao procura mais na pasta do .exe
        public static void Preload()
        {
            foreach (string n in new string[] { "nvapi64.dll", "dxgi.dll", "OpenCL.dll", "d3d12.dll", "d3dcompiler_47.dll", "vulkan-1.dll" }) Load(n);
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
