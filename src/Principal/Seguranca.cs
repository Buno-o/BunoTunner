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
                if (melhor != null) try { File.Copy(melhor, alvo, false); } catch (Exception ex) { Diag.Note("Instalação: não copiei " + melhor + ": " + ex.Message); return; }
            }
            if (!File.Exists(alvo)) return;
            // guarda o resto em Dados\antigo e limpa a pasta antiga
            string ant = Path.Combine(dst, "antigo");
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
                    catch (Exception ex) { Diag.Note("Instalação: não movi " + f + ": " + ex.Message); }
                }
            // pastas de ferramentas e backups que ficavam ao lado do .exe portable
            foreach (string d in fontes)
                foreach (string sub in new string[] { "Tools\\mVolt+", "BunoTunner_backup" })   // so as pastas do BunoTunner
                {
                    string s = Path.Combine(d, sub), t2 = Path.Combine(dst, sub);
                    try { if (Directory.Exists(s) && !Directory.Exists(t2)) { Directory.CreateDirectory(Path.GetDirectoryName(t2)); Directory.Move(s, t2); } } catch (Exception ex) { Diag.Note("Instalação: não movi a pasta " + s + ": " + ex.Message); }
                }
            try { using (RegistryKey k = Registry.LocalMachine.OpenSubKey(Key, true)) if (k != null) k.DeleteValue("DataDir", false); } catch (Exception) { }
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
                if (File.Exists(Exe)) File.Move(Exe, old);   // um .exe em uso pode ser renomeado
                File.Move(tmp, Exe);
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
                Dlg.Show("Não foi possível instalar em " + Dir + ":\n" + err + "\n\nO BunoTunner vai abrir daqui mesmo (portable).", "BunoTunner", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            Settings.Flush();
            MigrarDados(AppDomain.CurrentDomain.BaseDirectory);
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(Exe, "--restart " + Process.GetCurrentProcess().Id + " --apagar \"" + Application.ExecutablePath + "\"");
                psi.WorkingDirectory = Dir;
                Proc.Open(psi);
                return true;
            }
            catch (Exception ex)
            {
                Dlg.Show("Instalado em " + Dir + ", mas não consegui abrir de lá:\n" + ex.Message, "BunoTunner", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
                    if (va > vi) pergunta = "O BunoTunner já está instalado em " + Dir + " (versão " + vi + ").\n\nAtualizar o instalado para a versão " + va + " (este arquivo) e abrir de lá?";
                    else { pergunta = "O BunoTunner já está instalado em " + Dir + " (versão " + vi + ").\n\nAbrir o instalado?"; copiar = va == vi; }
                }
                else
                    pergunta = "Instalar o BunoTunner em " + Dir + "?\n\n" +
                        "• O programa e as configurações (pasta Dados) ficam lá, onde só administradores alteram.\n" +
                        "• As configurações que estiverem ao lado deste arquivo são levadas junto.\n" +
                        "• BIOS baixadas continuam em Downloads\\BunoTunner\\BIOS e os relatórios na Área de Trabalho.\n" +
                        "• Este arquivo é apagado depois de instalar.\n\n" +
                        "Não = continuar usando daqui (portable). Esta pergunta não aparece de novo.";
                DialogResult r = Dlg.Show(pergunta, "BunoTunner - instalação", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (r != DialogResult.Yes) { Settings.Set("inst.recusado", "1"); Settings.Flush(); return false; }
                return InstalarEAbrir(copiar);
            }
            catch (Exception ex) { Diag.Note("Instalação: " + ex.Message); return false; }
        }

        // aberto pelo instalador: apaga o .exe baixado (so se for igual ao instalado)
        public static void ApagarAntigo(string[] args)
        {
            for (int i = 1; i + 1 < args.Length; i++)
                if (args[i] == "--apagar")
                {
                    string f = args[i + 1];
                    try
                    {
                        if (!IsInstalled || SamePath(f, Exe) || !f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(f)) return;
                        if (Sha256(f) != Sha256(Exe)) return;   // so apaga uma copia identica a instalada
                        for (int k = 0; k < 10 && File.Exists(f); k++) { try { File.Delete(f); } catch (Exception) { System.Threading.Thread.Sleep(300); } }
                    }
                    catch (Exception ex) { Diag.Note("Instalação: não apaguei " + f + ": " + ex.Message); }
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
        public static string Comando(string xml)
        {
            Match m = Regex.Match(xml ?? "", "<Command>([^<]*)</Command>");
            return m.Success ? System.Net.WebUtility.HtmlDecode(m.Groups[1].Value).Trim().Trim('"') : "";
        }
        public static bool ApontaInstalado(string cmd) { return SamePath(cmd, Exe); }
        public static volatile bool Mantido;   // a manutencao das tarefas ja rodou nesta sessao

        // na abertura (em segundo plano), so no instalado: tarefas antigas (que apontavam para outro BunoTunner.exe) passam para o instalado
        public static void Manter()
        {
            try
            {
                if (!IsInstalled) return;
                if (Settings.Get("prot.ver", "") == Xp.Version && Settings.Get("prot.on", "0") != "1") return;   // ja conferido nesta versao e sem tarefas
                List<string[]> nossas = new List<string[]>();
                foreach (string[] t in Tarefas()) if (Comando(t[1]).EndsWith("BunoTunner.exe", StringComparison.OrdinalIgnoreCase)) nossas.Add(t);
                Settings.Set("prot.ver", Xp.Version);
                Settings.Set("prot.on", nossas.Count > 0 ? "1" : "0");
                foreach (string[] t in nossas)
                {
                    if (ApontaInstalado(Comando(t[1]))) continue;
                    string x = Regex.Replace(t[1], "<Command>[^<]*</Command>", "<Command>" + SecurityElement.Escape(Exe) + "</Command>");
                    x = Regex.Replace(x, "<WorkingDirectory>[^<]*</WorkingDirectory>", "<WorkingDirectory>" + SecurityElement.Escape(Dir) + "</WorkingDirectory>");
                    string c; Registrar(t[0], x, out c);
                    if (c.Length > 0) Diag.Note("Tarefa " + t[0] + ": " + c);
                }
            }
            finally { Mantido = true; }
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
        // caminho que uma tarefa nova deve usar; null = nao instalado (as tarefas so podem apontar para o .exe instalado)
        public static string ParaTarefa()
        {
            if (!IsInstalled) return null;
            Settings.Set("prot.on", "1");
            return Exe;
        }
        public const string PrecisaInstalar = "Iniciar com o Windows e os atalhos de OC só funcionam com o BunoTunner instalado em C:\\Program Files\\BunoTunner.";
        // (tela principal) oferece instalar e reabrir de la
        public static void PedirInstalar(IWin32Window owner)
        {
            DialogResult r = Dlg.Show(owner,
                "Iniciar com o Windows e os atalhos de OC rodam como administrador sem perguntar. Por segurança, isso só funciona com o BunoTunner instalado em " + Dir + ".\n\n" +
                "Instalar agora? O programa fecha e abre de lá (com as suas configurações); depois é só ativar de novo.",
                "BunoTunner - instalação", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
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
