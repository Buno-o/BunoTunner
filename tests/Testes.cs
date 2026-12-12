// =====================================================================
//  BunoTunner - testes rapidos (rode testes.cmd na pasta do projeto, depois do build.bat)
//  Abre o BunoTunner.exe sem mostrar a janela e confere as partes que nao dependem do hardware:
//  arquivos embutidos, imagens, shaders, traducao, leitores de JSON/datas/BIOS e funcoes auxiliares.
//  Nao altera nada no PC. Compila com o csc do .NET Framework 4.x (C# 5).
// =====================================================================
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;

class Testes
{
    static Assembly A;
    static int ok, falhas;
    static readonly List<string> erros = new List<string>();

    static Type Ty(string n) { return A.GetType("BunoTunner." + n, true); }
    static MethodInfo M(string t, string m, int args)
    {
        foreach (MethodInfo mi in Ty(t).GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            if (mi.Name == m && mi.GetParameters().Length == args) return mi;
        throw new Exception("metodo nao encontrado: " + t + "." + m);
    }
    static object Call(string t, string m, params object[] a) { return M(t, m, a.Length).Invoke(null, a); }
    static object Field(string t, string f) { return Ty(t).GetField(f, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null); }
    static void Chk(string nome, bool cond, string det)
    {
        if (cond) ok++; else { falhas++; erros.Add(nome + (string.IsNullOrEmpty(det) ? "" : "  [" + det + "]")); }
        Console.WriteLine((cond ? "OK     " : "FALHOU ") + nome + (string.IsNullOrEmpty(det) ? "" : "  [" + det + "]"));
    }
    static void Try(string nome, Action a)
    {
        try { a(); }
        catch (Exception ex) { Exception e = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex; Chk(nome, false, e.GetType().Name + ": " + e.Message); }
    }
    static string Kind(byte[] b)
    {
        if (b == null) return "nulo";
        if (b.Length > 8 && b[0] == 0x89 && b[1] == 'P' && b[2] == 'N' && b[3] == 'G') return "PNG";
        if (b.Length > 4 && b[0] == 0 && b[1] == 0 && b[2] == 1 && b[3] == 0) return "ICO";
        if (b.Length > 2 && b[0] == 'M' && b[1] == 'Z') return "EXE";
        if (b.Length > 4 && BitConverter.ToUInt32(b, 0) == 0x07230203) return "SPIR-V";
        return "?";
    }

    static int Main(string[] args)
    {
        string exe = args.Length > 0 ? args[0] : Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(typeof(Testes).Assembly.Location))), "BunoTunner.exe");
        Console.OutputEncoding = Encoding.UTF8;
        Console.WriteLine("Testando " + exe);
        if (!File.Exists(exe)) { Console.WriteLine("BunoTunner.exe nao encontrado: rode o build.bat antes."); return 2; }
        A = Assembly.LoadFrom(exe);
        // as DLLs do LibreHardwareMonitor estao dentro do .exe (comprimidas)
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object s, ResolveEventArgs e)
        {
            string n = new AssemblyName(e.Name).Name + ".dll";
            Stream st = A.GetManifestResourceStream(n + ".gz"); bool gz = st != null;
            if (!gz) st = A.GetManifestResourceStream(n);
            if (st == null) return null;
            using (st) using (Stream src = gz ? (Stream)new GZipStream(st, CompressionMode.Decompress) : st) using (MemoryStream ms = new MemoryStream()) { src.CopyTo(ms); return Assembly.Load(ms.ToArray()); }
        };

        Try("arquivos embutidos", Embutidos);
        Try("icones dos temas", IconesTemas);
        Try("logos e icones", Logos);
        Try("XFastRam e shaders", Binarios);
        Try("funcoes auxiliares", Auxiliares);
        Try("leitores (JSON, AGESA, datas, BIOS)", Leitores);
        Try("traducao", Traducao);
        Try("instalacao (.bto e tarefas)", InstalacaoBto);

        Console.WriteLine();
        Console.WriteLine("RESULTADO: " + ok + " OK, " + falhas + " falha(s)");
        foreach (string e in erros) Console.WriteLine("  - " + e);
        return falhas;
    }

    // v1.61: reconhecer .bto do BunoTunner, nome livre sem sobrescrever e XML da tarefa de iniciar com o Windows
    static void InstalacaoBto()
    {
        string dir = Path.Combine(Path.GetTempPath(), "bt-teste-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string cab = (string)Field("Instalacao", "BtoCabecalho");
            string a = Path.Combine(dir, "a.bto"), b = Path.Combine(dir, "b.bto"), c = Path.Combine(dir, "c.bto"), t = Path.Combine(dir, "d.txt");
            File.WriteAllText(a, cab + "\nscale=100\n", new UTF8Encoding(false));
            File.WriteAllText(b, cab + "\n", new UTF8Encoding(true));
            File.WriteAllText(c, "outro programa\n", new UTF8Encoding(false));
            File.WriteAllText(t, cab + "\n", new UTF8Encoding(false));
            Chk(".bto do BunoTunner reconhecido (com e sem BOM)", (bool)Call("Instalacao", "EhBto", a) && (bool)Call("Instalacao", "EhBto", b), null);
            Chk(".bto de outro programa e .txt ignorados", !(bool)Call("Instalacao", "EhBto", c) && !(bool)Call("Instalacao", "EhBto", t), null);
            string n2 = Path.GetFileName((string)Call("Instalacao", "NomeLivre", dir, "a.bto"));
            File.WriteAllText(Path.Combine(dir, "a (2).bto"), "x");
            string n3 = Path.GetFileName((string)Call("Instalacao", "NomeLivre", dir, "a.bto"));
            string n1 = Path.GetFileName((string)Call("Instalacao", "NomeLivre", dir, "novo.bto"));
            Chk("nome repetido vira (2), (3)...", n2 == "a (2).bto" && n3 == "a (3).bto" && n1 == "novo.bto", n2 + " / " + n3 + " / " + n1);
        }
        finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
        string exe = @"C:\Program Files\BunoTunner\BunoTunner.exe";
        string xml = (string)Call("AutoStart", "Xml", exe);
        Chk("XML de iniciar com o Windows aponta para o instalado", (string)Call("Instalacao", "Comando", xml) == exe && xml.Contains("<Arguments>--tray</Arguments>"), null);
        Chk("comando da tarefa com aspas e &amp;", (string)Call("Instalacao", "Comando", "<Exec><Command>\"C:\\A &amp; B\\BunoTunner.exe\"</Command></Exec>") == @"C:\A & B\BunoTunner.exe", null);
    }

    static void Embutidos()
    {
        int n = (int)Ty("Res").GetProperty("Count").GetValue(null, null);
        Chk("arquivos de src/Recursos embutidos", n >= 180, n + " arquivos");
        Chk("arquivo inexistente devolve vazio sem erro", ((string)Call("Res", "Text", "nao.existe")).Length == 0, null);
        int dll = 0, gzOk = 0; string bad = "";
        foreach (string r in A.GetManifestResourceNames())
            if (r.EndsWith(".dll.gz", StringComparison.OrdinalIgnoreCase))
            {
                dll++;
                using (Stream st = A.GetManifestResourceStream(r)) using (GZipStream z = new GZipStream(st, CompressionMode.Decompress)) using (MemoryStream ms = new MemoryStream())
                { z.CopyTo(ms); if (Kind(ms.ToArray()) == "EXE") gzOk++; else bad += r + " "; }
            }
        Chk("DLLs comprimidas abrem (" + gzOk + " de " + dll + ")", dll > 0 && gzOk == dll, bad);
    }

    static void IconesTemas()
    {
        IList pad = (IList)Call("Res", "Names", "Icones.Padrao.");
        Chk("icones do tema padrao", pad.Count >= 14, pad.Count + " icones");
        foreach (string set in new string[] { "Padrao", "Steampunk", "Neon", "GTA", "Realistic", "Matrix" })
        {
            IList l = (IList)Call("Res", "Names", "Icones." + set + ".");
            int abre = 0, maior = 0; string bad = "";
            foreach (string nm in l)
            {
                Bitmap b = (Bitmap)Call("Res", "Image", nm);
                if (b == null) { bad += nm + " "; continue; }
                abre++; maior = Math.Max(maior, Math.Max(b.Width, b.Height)); b.Dispose();
            }
            Chk("icones " + set + ": " + abre + " abrem (maior " + maior + " px)", bad.Length == 0 && abre == l.Count && abre > 0, bad);
        }
    }

    static void Logos()
    {
        foreach (string pre in new string[] { "Marcas.", "Apps." })
        {
            IList l = (IList)Call("Res", "Names", pre); int abre = 0; string bad = "";
            foreach (string nm in l) { Bitmap b = (Bitmap)Call("Res", "Image", nm); if (b != null) { abre++; b.Dispose(); } else bad += nm + " "; }
            Chk(pre.TrimEnd('.') + ": " + abre + " imagens abrem", bad.Length == 0 && abre > 0, bad);
        }
        Chk("logo da marca sem diferenciar maiuscula (nvidia)", Call("Brands", "Logo", "nvidia") != null, null);
        Chk("logo de app (Steam)", Call("AppIcons", "Embedded", "Steam") != null, null);
        Chk("arquivo do icone do atalho de OC e .ico", Kind((byte[])Call("Res", "Bytes", "OcShortcut.ico")) == "ICO", null);
        Icon ic = (Icon)Call("OcShortcut", "Ico", 32);
        Chk("icone do atalho de OC abre em 32x32 (bandeja)", ic != null && ic.Width == 32, ic == null ? "nulo" : ic.Width + "x" + ic.Height);
        foreach (string s in new string[] { "base", "plat", "arm" }) { Bitmap b = (Bitmap)Call("Res", "Image", "SsdFx." + s + ".png"); Chk("imagem do teste de SSD (" + s + ")", b != null, null); if (b != null) b.Dispose(); }
    }

    static void Binarios()
    {
        IDictionary f = (IDictionary)Call("XFastRam", "Unpack");
        Chk("XFastRam: drivers embutidos", f != null && f.Contains("imdisk.sys") && f.Contains("awealloc.sys") && f.Contains("imdisk.exe"), f == null ? "nulo" : f.Count + " arquivos");
        foreach (string s in new string[] { "sbv", "sbf", "sfv", "sff" })
        {
            byte[] b = (byte[])Call("Res", "Bytes", "Vulkan." + s + ".spv");
            Chk("shader Vulkan " + s, Kind(b) == "SPIR-V" && b.Length % 4 == 0, b == null ? "ausente" : b.Length + " bytes");
        }
    }

    static void Auxiliares()
    {
        Chk("Util.Norm", (string)Call("Util", "Norm", "Nvidia GeForce (R) 4070!") == "nvidiageforcer4070", null);
        Chk("Util.SameName", (bool)Call("Util", "SameName", "Samsung SSD 970", "ssd 970") && !(bool)Call("Util", "SameName", "", "x"), null);
        Color c = (Color)Call("Util", "Mix", Color.FromArgb(0, 0, 0), Color.FromArgb(200, 100, 50), 0.5);
        Chk("Util.Mix", c.R == 100 && c.G == 50 && c.B == 25, c.ToString());
        c = (Color)Call("Util", "Mix", Color.Black, Color.White, 7.0);
        Chk("Util.Mix limita o t", c.R == 255, null);
    }

    static void Leitores()
    {
        IDictionary o = (IDictionary)Call("MiniJson", "Parse", "{\"a\": [1, 2.5e3, -3], \"b\": {\"c\": \"x\\u00e7\\n\\\"q\\\"\"}, \"d\": true, \"e\": null, \"f\": []}");
        Chk("JSON: objeto, lista e numero com expoente", o != null && ((IList)o["a"]).Count == 3 && (double)((IList)o["a"])[1] == 2500, null);
        Chk("JSON: texto com \\u e aspas", o != null && (string)((IDictionary)o["b"])["c"] == "xç\n\"q\"", null);
        Chk("JSON: true, null e lista vazia", o != null && (bool)o["d"] && o["e"] == null && ((IList)o["f"]).Count == 0, null);
        Chk("JSON: vazio = nulo", Call("MiniJson", "Parse", "") == null, null);
        string[][] ag = {
            new string[] { "AGESA ComboAM4v2PI 1.2.0.Ca", "ComboAM4v2PI 1.2.0.Ca" },
            new string[] { "xx AGESA ComboAM5 PI 1.2.0.3 Patch A yy", "ComboAM5PI 1.2.0.3 Patch A" },
            new string[] { "AGESA V2 PI 1.2.0.B", "V2PI 1.2.0.B" },
            new string[] { "nada aqui", "" },
            new string[] { "AGESA!V9 1.0.0.7 e depois AGESA ComboAM4PI 1.0.0.6", "ComboAM4PI 1.0.0.6" } };
        foreach (string[] t in ag) { string r = (string)Call("FwScan", "Parse", t[0]); Chk("AGESA de \"" + t[0] + "\"", r == t[1], "deu \"" + r + "\""); }
        object[][] dt = {
            new object[] { "2024-05-06", new DateTime(2024, 5, 6) }, new object[] { "2024/5/6", new DateTime(2024, 5, 6) },
            new object[] { "Nov 17, 2025", new DateTime(2025, 11, 17) }, new object[] { "17 Nov 2025", new DateTime(2025, 11, 17) },
            new object[] { "25/12/2023", new DateTime(2023, 12, 25) }, new object[] { "12/25/2023", new DateTime(2023, 12, 25) },
            new object[] { "2024.13.40", DateTime.MinValue } };
        foreach (object[] t in dt) { DateTime r = (DateTime)Call("MoboWeb", "ParseDate", t[0]); Chk("data \"" + t[0] + "\"", r == (DateTime)t[1], r.ToString("yyyy-MM-dd")); }
        Type bf = Ty("BiosFile");
        Func<string, string, bool> same = delegate(string v, string inst)
        {
            object f = Activator.CreateInstance(bf, true); bf.GetField("Version").SetValue(f, v);
            return (bool)Call("FwScan", "SameVer", f, inst);
        };
        Chk("BIOS MSI 7C56vAA = A.A0", same("7C56vAA", "A.A0"), null);
        Chk("BIOS ASRock 4.00 = P4.00", same("4.00", "P4.00"), null);
        Chk("BIOS 1.7 = 1.70", same("1.7", "1.70"), null);
        Chk("BIOS Gigabyte F20d = F20d", same("F20d", "F20d"), null);
        Chk("BIOS 1.70 diferente de 1.07", !same("1.70", "1.07"), null);
        Chk("BIOS Gigabyte F2 diferente de F20", !same("F2", "F20"), null);
    }

    static void Traducao()
    {
        string txt = (string)Call("Res", "Text", "Traducao.txt");
        Chk("tabela de traducao embutida", txt.Length > 1000, txt.Length + " caracteres");
        FieldInfo cur = Ty("Lang").GetField("Cur");
        IDictionary en = (IDictionary)Field("Lang", "en");
        Chk("textos na tabela", en.Count > 1500, en.Count + " textos");
        int acento = 0; string ex = "";
        foreach (DictionaryEntry e in en)
            if (((string)e.Value).IndexOfAny("ãõçáéíóúâêô".ToCharArray()) >= 0) { acento++; if (ex.Length < 120) ex += (string)e.Key + " | "; }
        Chk("ingles sem acento portugues", acento == 0, acento + " " + ex);
        cur.SetValue(null, 1);
        try
        {
            Chk("traducao de texto inteiro", (string)Call("Lang", "T", "Tema:") == "Theme:", null);
            Chk("\"Padrão\" em ingles = Default", (string)Call("Lang", "T", "Padrão") == "Default", null);
            Chk("\"Restaurar padrão\" em ingles", (string)Call("Lang", "T", "Restaurar padrão") == "Restore defaults", (string)Call("Lang", "T", "Restaurar padrão"));
            string d = (string)Call("Lang", "T", "3/7  Procurando no Catálogo do Microsoft Update, pelo ID de hardware de cada dispositivo...");
            Chk("log do atualizador de drivers em ingles", d.IndexOf("Catálogo", StringComparison.Ordinal) < 0, d);
        }
        finally { cur.SetValue(null, 0); }
        Chk("em portugues devolve o mesmo texto", (string)Call("Lang", "T", "Tema:") == "Tema:", null);
    }
}
