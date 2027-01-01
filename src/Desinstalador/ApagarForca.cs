// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Apagar a forca (Forced removal): pastas que o Windows Explorer e o .NET nao conseguem apagar
// =====================================================================
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace BunoTunner
{
    // v1.77: apaga pelo proprio Windows (\\?\), sem passar pelas limitacoes do .NET:
    //   - sem permissao, dono TrustedInstaller/SYSTEM ou "negar" na lista: privilegio de restauracao (o programa ja e administrador), sem mudar permissao de nada
    //   - caminho com mais de 260 letras, nome terminado em ponto ou espaco, nomes reservados (con, nul, aux...), somente leitura
    //   - .exe/.dll em uso: sai da pasta na hora (renomeado para uma pasta escondida no mesmo disco) e some no proximo reinicio
    //   - arquivo ou pasta presos por outro programa: acha quem esta usando, pergunta, fecha e tenta de novo
    //   - o que ainda sobrar fica agendado para o reinicio
    // Atalho de pasta (junction, symlink, disco montado): apaga so o atalho, nunca o que esta do outro lado
    static class Forca
    {
        public class Resultado
        {
            public int Apagados, NoReinicio; public List<string> Falhas = new List<string>(), Fechados = new List<string>();
            public bool Sumiu;      // o caminho nao existe mais (ou vai sumir no reinicio, se NoReinicio > 0)
        }
        class Item { public string P; public bool Dir; public int Err; }

        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct TokPriv { public int Count; public long Luid; public int Attr; }
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr h, uint acc, out IntPtr tok);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool LookupPrivilegeValue(string sys, string name, out long luid);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool AdjustTokenPrivileges(IntPtr tok, bool dis, ref TokPriv tp, int len, IntPtr prev, IntPtr ret);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr CreateFileW(string f, uint acc, uint share, IntPtr sec, uint disp, uint flags, IntPtr t);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetFileInformationByHandle(IntPtr h, int cls, IntPtr buf, int len);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetFileInformationByHandleEx(IntPtr h, int cls, IntPtr buf, int len);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern uint GetFileAttributesW(string f);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool SetFileAttributesW(string f, uint a);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool CreateDirectoryW(string f, IntPtr sec);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool MoveFileExW(string a, string b, int flags);
        [DllImport("ntdll.dll")] static extern int NtQueryInformationFile(IntPtr h, IntPtr[] iosb, IntPtr buf, int len, int cls);
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint acc, bool inh, int pid);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool IsProcessCritical(IntPtr h, out bool critical);

        static readonly IntPtr Ruim = new IntPtr(-1);
        const uint SoAtributos = 0x80, Apaga = 0x00010000 | 0x80 | 0x00100000, Lista = 0x1 | 0x80 | 0x00100000;   // DELETE / LIST_DIRECTORY + READ_ATTRIBUTES + SYNCHRONIZE

        static void Privilegios()
        {
            foreach (string n in new string[] { "SeBackupPrivilege", "SeRestorePrivilege", "SeTakeOwnershipPrivilege", "SeDebugPrivilege" })
                try
                {
                    IntPtr tok; if (!OpenProcessToken(GetCurrentProcess(), 0x28, out tok)) return;
                    try { TokPriv tp = new TokPriv(); tp.Count = 1; tp.Attr = 2; if (LookupPrivilegeValue(null, n, out tp.Luid)) AdjustTokenPrivileges(tok, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero); }
                    finally { CloseHandle(tok); }
                }
                catch (Exception) { }
        }
        // caminho sem nenhuma "arrumacao" do Windows: aceita longo, ponto/espaco no fim e nomes reservados
        public static string Nt(string p) { return p.StartsWith(@"\\?\") ? p : p.StartsWith(@"\\") ? @"\\?\UNC\" + p.Substring(2) : @"\\?\" + p; }
        // "sem acesso" tambem e existir; so nao existe quando o Windows diz que nao achou
        public static bool Existe(string p)
        {
            if (string.IsNullOrEmpty(p)) return false;
            if (GetFileAttributesW(Nt(p)) != 0xFFFFFFFF) return true;
            int e = Marshal.GetLastWin32Error(); return e != 2 && e != 3 && e != 123 && e != 15 && e != 21 && e != 67;
        }
        static IntPtr Abre(string p, uint acc) { return CreateFileW(Nt(p), acc, 7, IntPtr.Zero, 3, 0x02000000 | 0x00200000, IntPtr.Zero); }   // BACKUP_SEMANTICS + OPEN_REPARSE_POINT

        // atributos e etiqueta (link) do proprio caminho
        static bool Info(string p, out uint at, out uint tag)
        {
            at = tag = 0; IntPtr h = Abre(p, SoAtributos); if (h == Ruim) { at = GetFileAttributesW(Nt(p)); if (at == 0xFFFFFFFF) return false; if ((at & 0x400) != 0) tag = 0x20000000; return true; }
            IntPtr b = Marshal.AllocHGlobal(8);
            try { if (!GetFileInformationByHandleEx(h, 9, b, 8)) { at = GetFileAttributesW(Nt(p)); if ((at & 0x400) != 0) tag = 0x20000000; return at != 0xFFFFFFFF; } at = (uint)Marshal.ReadInt32(b, 0); tag = (uint)Marshal.ReadInt32(b, 4); return true; }
            finally { Marshal.FreeHGlobal(b); CloseHandle(h); }
        }
        // link de verdade (aponta para outro lugar). Pasta do OneDrive tambem tem etiqueta, mas guarda os arquivos nela mesma
        static bool Link(uint at, uint tag) { return (at & 0x400) != 0 && (tag == 0 || (tag & 0x20000000) != 0); }

        class Ent { public string N; public uint At, Tag; }
        static List<Ent> Dentro(string dir, out int err)
        {
            err = 0; List<Ent> l = new List<Ent>(); IntPtr h = Abre(dir, Lista); if (h == Ruim) { err = Marshal.GetLastWin32Error(); return null; }
            const int sz = 65536; IntPtr b = Marshal.AllocHGlobal(sz);
            try
            {
                int cls = 11;   // FileIdBothDirectoryRestartInfo; depois 10 = continua
                while (true)
                {
                    if (!GetFileInformationByHandleEx(h, cls, b, sz)) { int e = Marshal.GetLastWin32Error(); if (e != 18 && e != 2) err = e; break; }   // 18 = acabou
                    cls = 10; int o = 0;
                    while (true)
                    {
                        int prox = Marshal.ReadInt32(b, o), n = Marshal.ReadInt32(b, o + 60) / 2; Ent x = new Ent();
                        x.At = (uint)Marshal.ReadInt32(b, o + 56); x.Tag = (uint)Marshal.ReadInt32(b, o + 64); x.N = Marshal.PtrToStringUni(new IntPtr(b.ToInt64() + o + 104), n);
                        if (x.N != "." && x.N != "..") l.Add(x);
                        if (prox == 0) break; o += prox;
                    }
                }
            }
            finally { Marshal.FreeHGlobal(b); CloseHandle(h); }
            return l;
        }

        // apaga um arquivo, uma pasta vazia ou um link. 0 = sumiu
        static int Um(string p)
        {
            IntPtr h = Abre(p, Apaga); int e = 0;
            if (h == Ruim) { e = Marshal.GetLastWin32Error(); return e == 2 || e == 3 ? 0 : e; }
            IntPtr b = Marshal.AllocHGlobal(8); bool ok;
            try
            {
                Marshal.WriteInt32(b, 0, 1 | 2 | 0x10);   // apagar + POSIX (some na hora, mesmo com alguem ainda lendo) + ignora somente leitura: Windows 10 1809+
                ok = SetFileInformationByHandle(h, 21, b, 4); if (!ok) e = Marshal.GetLastWin32Error();
                if (!ok && e != 145)
                {
                    SetFileAttributesW(Nt(p), 0x80); Marshal.WriteInt32(b, 0, 1);
                    ok = SetFileInformationByHandle(h, 4, b, 1); if (!ok) e = Marshal.GetLastWin32Error();
                }
            }
            finally { Marshal.FreeHGlobal(b); CloseHandle(h); }
            return !ok ? (e == 0 ? 5 : e) : Existe(p) ? 32 : 0;   // aceito, mas ainda aberto por alguem: so some quando fechar
        }

        static void Arvore(string p, bool dir, bool link, int nivel, List<Item> falta, Resultado r)
        {
            if (dir && !link && nivel < 2000)
            {
                int e; List<Ent> l = Dentro(p, out e);
                if (l != null) foreach (Ent x in l) Arvore(p.TrimEnd('\\') + "\\" + x.N, (x.At & 0x10) != 0, Link(x.At, x.Tag), nivel + 1, falta, r);
            }
            int er = Um(p); if (er == 0) { r.Apagados++; return; }
            Item it = new Item(); it.P = p; it.Dir = dir; it.Err = er; falta.Add(it);
        }
        static List<Item> Passa(string p, Resultado r)
        {
            List<Item> f = new List<Item>(); uint at, tag; if (!Existe(p)) return f;
            if (!Info(p, out at, out tag)) { at = Directory.Exists(p) ? 0x10u : 0x80u; }
            // em outra thread com pilha grande: pastas muito fundas
            Exception erro = null; System.Threading.Thread t = new System.Threading.Thread(delegate() { try { Arvore(p, (at & 0x10) != 0, Link(at, tag), 0, f, r); } catch (Exception ex) { erro = ex; } }, 64 * 1024 * 1024);
            t.IsBackground = true; t.Start(); t.Join(); if (erro != null) throw erro;
            return f;
        }

        // tira da pasta um arquivo em uso (programa ou .dll carregados podem mudar de nome): vai para uma pasta escondida do mesmo disco e some no reinicio
        static bool Tira(string p, string lixo)
        {
            string novo = lixo + "\\" + Guid.NewGuid().ToString("N"); IntPtr h = Abre(p, Apaga); if (h == Ruim) return false;
            string alvo = Nt(novo); int o = IntPtr.Size == 8 ? 20 : 12, tam = o + alvo.Length * 2 + 2; IntPtr b = Marshal.AllocHGlobal(tam + 8); bool ok;
            try
            {
                for (int i = 0; i < tam + 8; i++) Marshal.WriteByte(b, i, 0);
                Marshal.WriteInt32(b, o - 4, alvo.Length * 2); Marshal.Copy(alvo.ToCharArray(), 0, new IntPtr(b.ToInt64() + o), alvo.Length);
                ok = SetFileInformationByHandle(h, 3, b, tam);
            }
            finally { Marshal.FreeHGlobal(b); CloseHandle(h); }
            if (!ok) return false;
            MoveFileExW(alvo, null, 4); return true;
        }

        // programas com este arquivo ou pasta aberto
        static void Quem(string p, HashSet<int> l)
        {
            IntPtr h = Abre(p, SoAtributos); if (h == Ruim) return;
            const int sz = 16384; IntPtr b = Marshal.AllocHGlobal(sz);
            try
            {
                if (NtQueryInformationFile(h, new IntPtr[2], b, sz, 47) != 0) return;   // FileProcessIdsUsingFileInformation
                int n = Math.Min(Marshal.ReadInt32(b, 0), (sz - IntPtr.Size) / IntPtr.Size);
                for (int i = 0; i < n; i++) l.Add((int)Marshal.ReadIntPtr(b, IntPtr.Size * (i + 1)).ToInt64());
            }
            catch (Exception) { }
            finally { Marshal.FreeHGlobal(b); CloseHandle(h); }
        }
        // a mesma pergunta pelo Gerenciador de Reinicio do Windows (o dos instaladores): acha tambem servicos e .dll carregadas. So arquivos
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
        struct RmProc { public int Pid; public long Inicio; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string App; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Serv; public int Tipo; public uint Estado, Sessao; public int Volta; }
        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)] static extern int RmStartSession(out uint s, int fl, System.Text.StringBuilder chave);
        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)] static extern int RmRegisterResources(uint s, uint n, string[] arq, uint n2, IntPtr a, uint n3, IntPtr b);
        [DllImport("rstrtmgr.dll")] static extern int RmGetList(uint s, out uint precisa, ref uint n, [In, Out] RmProc[] l, ref uint motivo);
        [DllImport("rstrtmgr.dll")] static extern int RmEndSession(uint s);
        static void QuemRm(List<string> arq, HashSet<int> l)
        {
            try
            {
                uint s; if (arq.Count == 0 || RmStartSession(out s, 0, new System.Text.StringBuilder(64)) != 0) return;
                try
                {
                    if (RmRegisterResources(s, (uint)arq.Count, arq.ToArray(), 0, IntPtr.Zero, 0, IntPtr.Zero) != 0) return;
                    uint prec, n = 64, mot = 0; RmProc[] v = new RmProc[n]; int e = RmGetList(s, out prec, ref n, v, ref mot);
                    if (e == 234 && prec < 2000) { n = prec + 8; v = new RmProc[n]; e = RmGetList(s, out prec, ref n, v, ref mot); }
                    if (e == 0) for (int i = 0; i < n && i < v.Length; i++) l.Add(v[i].Pid);
                }
                finally { RmEndSession(s); }
            }
            catch (Exception) { }
        }
        static readonly string[] Nunca = { "system", "idle", "registry", "smss", "csrss", "wininit", "winlogon", "services", "lsass", "lsaiso", "svchost", "dwm", "fontdrvhost", "msmpeng", "memory compression", "audiodg", "sihost" };
        static bool Intocavel(Process p)
        {
            if (p.Id <= 4 || p.Id == Process.GetCurrentProcess().Id || Array.IndexOf(Nunca, p.ProcessName.ToLowerInvariant()) >= 0) return true;
            IntPtr h = OpenProcess(0x1000, false, p.Id); if (h == IntPtr.Zero) return false;
            try { bool c; return IsProcessCritical(h, out c) && c; } catch (Exception) { return false; } finally { CloseHandle(h); }   // fechar um processo critico derruba o Windows
        }

        // perguntar(nomes) devolve true para fechar os programas que estao segurando (null = nao fecha nenhum)
        public static Resultado Apagar(string caminho, Func<List<string>, bool> perguntar)
        {
            Resultado r = new Resultado(); string p = caminho.Length > 3 ? caminho.TrimEnd('\\') : caminho;
            try { Environment.CurrentDirectory = Environment.SystemDirectory; } catch (Exception) { }   // a janela "abrir arquivo" deixa o proprio BunoTunner dentro da pasta escolhida
            Privilegios();
            List<Item> f = Passa(p, r);
            if (f.Count > 0) { System.Threading.Thread.Sleep(400); f = Passa(p, r); }   // antivirus e indexador soltam logo
            if (f.Count > 0) f = Move(p, f, r);
            if (f.Count > 0 && perguntar != null)
            {
                HashSet<int> ids = new HashSet<int>(); int k = 0; List<string> arq = new List<string>();
                foreach (Item i in f) { if (i.Err == 145) continue; if (++k > 3000) break; Quem(i.P, ids); if (!i.Dir && arq.Count < 300 && i.P.Length < 255) arq.Add(i.P); }   // 145 = pasta que so nao esta vazia
                QuemRm(arq, ids);
                if (Fecha(ids, perguntar, r)) { f = Passa(p, r); if (f.Count > 0) f = Move(p, f, r); }
            }
            // o que sobrou: no reinicio (a lista ja vem com os arquivos antes das pastas deles)
            foreach (Item i in f)
            {
                if (!Existe(i.P)) continue;
                if (MoveFileExW(Nt(i.P), null, 4)) r.NoReinicio++;
                else r.Falhas.Add(i.P + ": " + Texto(i.Err == 145 ? Marshal.GetLastWin32Error() : i.Err));
            }
            r.Sumiu = !Existe(p); return r;
        }
        // pergunta e fecha quem esta segurando: primeiro pede para fechar (4 s para salvar), depois encerra. O Explorer o Windows reabre sozinho
        static bool Fecha(HashSet<int> ids, Func<List<string>, bool> perguntar, Resultado r)
        {
            List<Process> ps = new List<Process>(); List<string> nomes = new List<string>(); bool sim = false;
            foreach (int id in ids) try { Process x = Process.GetProcessById(id); if (Intocavel(x)) { x.Dispose(); continue; } ps.Add(x); if (!nomes.Contains(x.ProcessName)) nomes.Add(x.ProcessName); } catch (Exception) { }
            if (ps.Count > 0 && perguntar(nomes))
            {
                sim = true; DateTime t0 = DateTime.UtcNow;
                foreach (Process x in ps) try { if (x.ProcessName.ToLowerInvariant() != "explorer") x.CloseMainWindow(); } catch (Exception) { }
                foreach (Process x in ps)
                    try
                    {
                        string n = x.ProcessName; int ms = (int)Math.Max(0, 4000 - (DateTime.UtcNow - t0).TotalMilliseconds);
                        if (n.ToLowerInvariant() == "explorer" || !x.WaitForExit(ms)) { x.Kill(); x.WaitForExit(3000); }
                        if (!r.Fechados.Contains(n)) r.Fechados.Add(n);
                    }
                    catch (Exception) { }
                System.Threading.Thread.Sleep(300);
            }
            foreach (Process x in ps) x.Dispose();
            return sim;
        }
        static List<Item> Move(string raiz, List<Item> f, Resultado r)
        {
            string disco = null; try { disco = Path.GetPathRoot(raiz); } catch (Exception) { }
            if (string.IsNullOrEmpty(disco) || disco.StartsWith(@"\\")) return f;
            string lixo = disco.TrimEnd('\\') + "\\BunoTunner.del"; bool criei = false; int n = 0;
            foreach (Item i in f)
            {
                if (i.Dir || i.Err == 2) continue;
                if (!criei) { CreateDirectoryW(lixo, IntPtr.Zero); SetFileAttributesW(lixo, 2 | 4); criei = true; uint at, tag; if (!Info(lixo, out at, out tag) || Link(at, tag) || (at & 0x10) == 0) return f; }   // nunca por um link
                if (Tira(i.P, lixo)) { n++; r.NoReinicio++; }
            }
            if (criei) { if (n > 0) MoveFileExW(Nt(lixo), null, 4); else Um(lixo); }
            return n > 0 ? Passa(raiz, r) : f;
        }
        static string Texto(int e) { try { return new Win32Exception(e).Message + " (" + e + ")"; } catch (Exception) { return "Windows error " + e; } }

        // ---- Lixeira sem nenhuma janela de erro (quem chama decide o que fazer se falhar)
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct ShOp { public IntPtr h; public uint f; public IntPtr de, para; public ushort fl; public int aborted; public IntPtr map; public IntPtr titulo; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)] struct ShOp32 { public IntPtr h; public uint f; public IntPtr de, para; public ushort fl; public int aborted; public IntPtr map; public IntPtr titulo; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")] static extern int ShFile(ref ShOp o);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")] static extern int ShFile32(ref ShOp32 o);
        public static bool Lixeira(string p)
        {
            try { Environment.CurrentDirectory = Environment.SystemDirectory; } catch (Exception) { }
            IntPtr de = Marshal.StringToHGlobalUni(p + "\0"); const ushort fl = 0x40 | 0x10 | 0x4 | 0x400 | 0x4000;   // ALLOWUNDO, sem confirmar, sem janela, sem erro na tela; avisa se nao couber na Lixeira
            try
            {
                if (IntPtr.Size == 8) { ShOp o = new ShOp(); o.f = 3; o.de = de; o.fl = fl; ShFile(ref o); }
                else { ShOp32 o = new ShOp32(); o.f = 3; o.de = de; o.fl = fl; ShFile32(ref o); }
            }
            catch (Exception) { }
            finally { Marshal.FreeHGlobal(de); }
            return !Existe(p);
        }
    }
}
