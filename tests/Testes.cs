// =====================================================================
//  BunoTunner - quick tests (run testes.cmd in the project folder, after build.bat)
//  Opens BunoTunner.exe without showing the window and checks the parts that do not depend on the hardware:
//  embedded files, images, shaders, saved names, JSON/date/BIOS readers and helper functions.
//  Changes nothing on the PC. Compiles with the csc of the .NET Framework 4.x (C# 5).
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
        throw new Exception("method not found: " + t + "." + m);
    }
    static object Call(string t, string m, params object[] a) { return M(t, m, a.Length).Invoke(null, a); }
    static object Field(string t, string f) { return Ty(t).GetField(f, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null); }
    static void Chk(string nome, bool cond, string det)
    {
        if (cond) ok++; else { falhas++; erros.Add(nome + (string.IsNullOrEmpty(det) ? "" : "  [" + det + "]")); }
        Console.WriteLine((cond ? "OK     " : "FAILED ") + nome + (string.IsNullOrEmpty(det) ? "" : "  [" + det + "]"));
    }
    static void Try(string nome, Action a)
    {
        try { a(); }
        catch (Exception ex) { Exception e = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex; Chk(nome, false, e.GetType().Name + ": " + e.Message); }
    }
    static string Kind(byte[] b)
    {
        if (b == null) return "null";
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
        Console.WriteLine("Testing " + exe);
        if (!File.Exists(exe)) { Console.WriteLine("BunoTunner.exe not found: run build.bat first."); return 2; }
        A = Assembly.LoadFrom(exe);
        // the LibreHardwareMonitor DLLs are inside the .exe (compressed)
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object s, ResolveEventArgs e)
        {
            string n = new AssemblyName(e.Name).Name + ".dll";
            Stream st = A.GetManifestResourceStream(n + ".gz"); bool gz = st != null;
            if (!gz) st = A.GetManifestResourceStream(n);
            if (st == null) return null;
            using (st) using (Stream src = gz ? (Stream)new GZipStream(st, CompressionMode.Decompress) : st) using (MemoryStream ms = new MemoryStream()) { src.CopyTo(ms); return Assembly.Load(ms.ToArray()); }
        };

        Try("embedded files", Embutidos);
        Try("theme icons", IconesTemas);
        Try("logos and icons", Logos);
        Try("XFastRam and shaders", Binarios);
        Try("helper functions", Auxiliares);
        Try("readers (JSON, AGESA, dates, BIOS)", Leitores);
        Try("English only", English);
        Try("installation (.bto and tasks)", InstalacaoBto);

        Console.WriteLine();
        Console.WriteLine("RESULT: " + ok + " OK, " + falhas + " failure(s)");
        foreach (string e in erros) Console.WriteLine("  - " + e);
        return falhas;
    }

    // v1.61: recognize BunoTunner .bto files (v1.69: also with the old Portuguese header), free name without overwriting and XML of the start-with-Windows task
    static void InstalacaoBto()
    {
        string dir = Path.Combine(Path.GetTempPath(), "bt-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string cab = (string)Field("Instalacao", "BtoCabecalho");
            string a = Path.Combine(dir, "a.bto"), b = Path.Combine(dir, "b.bto"), c = Path.Combine(dir, "c.bto"), t = Path.Combine(dir, "d.txt");
            File.WriteAllText(a, (string)Field("Instalacao", "BtoCabecalhoPt") + "\nscale=100\n", new UTF8Encoding(false));
            File.WriteAllText(b, cab + "\n", new UTF8Encoding(true));
            File.WriteAllText(c, "another program\n", new UTF8Encoding(false));
            File.WriteAllText(t, cab + "\n", new UTF8Encoding(false));
            Chk("BunoTunner .bto recognized (new header with BOM, old header without BOM)", (bool)Call("Instalacao", "EhBto", a) && (bool)Call("Instalacao", "EhBto", b), null);
            Chk(".bto of another program and .txt ignored", !(bool)Call("Instalacao", "EhBto", c) && !(bool)Call("Instalacao", "EhBto", t), null);
            string n2 = Path.GetFileName((string)Call("Instalacao", "NomeLivre", dir, "a.bto"));
            File.WriteAllText(Path.Combine(dir, "a (2).bto"), "x");
            string n3 = Path.GetFileName((string)Call("Instalacao", "NomeLivre", dir, "a.bto"));
            string n1 = Path.GetFileName((string)Call("Instalacao", "NomeLivre", dir, "new.bto"));
            Chk("repeated name becomes (2), (3)...", n2 == "a (2).bto" && n3 == "a (3).bto" && n1 == "new.bto", n2 + " / " + n3 + " / " + n1);
        }
        finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
        string exe = @"C:\Program Files\BunoTunner\BunoTunner.exe";
        string xml = (string)Call("AutoStart", "Xml", exe);
        Chk("start-with-Windows XML points to the installed copy", (string)Call("Instalacao", "Comando", xml) == exe && xml.Contains("<Arguments>--tray</Arguments>"), null);
        Chk("task command with quotes and &amp;", (string)Call("Instalacao", "Comando", "<Exec><Command>\"C:\\A &amp; B\\BunoTunner.exe\"</Command></Exec>") == @"C:\A & B\BunoTunner.exe", null);
    }

    static void Embutidos()
    {
        int n = (int)Ty("Res").GetProperty("Count").GetValue(null, null);
        Chk("files of src/Recursos embedded", n >= 180, n + " files");
        Chk("missing file returns empty without error", ((string)Call("Res", "Text", "does.not.exist")).Length == 0, null);
        int dll = 0, gzOk = 0; string bad = "";
        foreach (string r in A.GetManifestResourceNames())
            if (r.EndsWith(".dll.gz", StringComparison.OrdinalIgnoreCase))
            {
                dll++;
                using (Stream st = A.GetManifestResourceStream(r)) using (GZipStream z = new GZipStream(st, CompressionMode.Decompress)) using (MemoryStream ms = new MemoryStream())
                { z.CopyTo(ms); if (Kind(ms.ToArray()) == "EXE") gzOk++; else bad += r + " "; }
            }
        Chk("compressed DLLs open (" + gzOk + " of " + dll + ")", dll > 0 && gzOk == dll, bad);
    }

    static void IconesTemas()
    {
        IList pad = (IList)Call("Res", "Names", "Icones.Padrao.");
        Chk("icons of the default theme", pad.Count >= 14, pad.Count + " icons");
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
            Chk("icons " + set + ": " + abre + " open (largest " + maior + " px)", bad.Length == 0 && abre == l.Count && abre > 0, bad);
        }
    }

    static void Logos()
    {
        foreach (string pre in new string[] { "Marcas.", "Apps." })
        {
            IList l = (IList)Call("Res", "Names", pre); int abre = 0; string bad = "";
            foreach (string nm in l) { Bitmap b = (Bitmap)Call("Res", "Image", nm); if (b != null) { abre++; b.Dispose(); } else bad += nm + " "; }
            Chk(pre.TrimEnd('.') + ": " + abre + " images open", bad.Length == 0 && abre > 0, bad);
        }
        Chk("brand logo, case-insensitive (nvidia)", Call("Brands", "Logo", "nvidia") != null, null);
        Chk("app logo (Steam)", Call("AppIcons", "Embedded", "Steam") != null, null);
        Chk("OC shortcut icon file is .ico", Kind((byte[])Call("Res", "Bytes", "OcShortcut.ico")) == "ICO", null);
        Icon ic = (Icon)Call("OcShortcut", "Ico", 32);
        Chk("OC shortcut icon opens at 32x32 (tray)", ic != null && ic.Width == 32, ic == null ? "null" : ic.Width + "x" + ic.Height);
        foreach (string s in new string[] { "base", "plat", "arm" }) { Bitmap b = (Bitmap)Call("Res", "Image", "SsdFx." + s + ".png"); Chk("SSD test image (" + s + ")", b != null, null); if (b != null) b.Dispose(); }
    }

    static void Binarios()
    {
        IDictionary f = (IDictionary)Call("XFastRam", "Unpack");
        Chk("XFastRam: embedded drivers", f != null && f.Contains("imdisk.sys") && f.Contains("awealloc.sys") && f.Contains("imdisk.exe"), f == null ? "null" : f.Count + " files");
        foreach (string s in new string[] { "sbv", "sbf", "sfv", "sff" })
        {
            byte[] b = (byte[])Call("Res", "Bytes", "Vulkan." + s + ".spv");
            Chk("Vulkan shader " + s, Kind(b) == "SPIR-V" && b.Length % 4 == 0, b == null ? "missing" : b.Length + " bytes");
        }
    }

    static void Auxiliares()
    {
        Chk("Util.Norm", (string)Call("Util", "Norm", "Nvidia GeForce (R) 4070!") == "nvidiageforcer4070", null);
        Chk("Util.SameName", (bool)Call("Util", "SameName", "Samsung SSD 970", "ssd 970") && !(bool)Call("Util", "SameName", "", "x"), null);
        Color c = (Color)Call("Util", "Mix", Color.FromArgb(0, 0, 0), Color.FromArgb(200, 100, 50), 0.5);
        Chk("Util.Mix", c.R == 100 && c.G == 50 && c.B == 25, c.ToString());
        c = (Color)Call("Util", "Mix", Color.Black, Color.White, 7.0);
        Chk("Util.Mix limits t", c.R == 255, null);
    }

    static void Leitores()
    {
        IDictionary o = (IDictionary)Call("MiniJson", "Parse", "{\"a\": [1, 2.5e3, -3], \"b\": {\"c\": \"x\\u00e7\\n\\\"q\\\"\"}, \"d\": true, \"e\": null, \"f\": []}");
        Chk("JSON: object, list and number with exponent", o != null && ((IList)o["a"]).Count == 3 && (double)((IList)o["a"])[1] == 2500, null);
        Chk("JSON: text with \\u and quotes", o != null && (string)((IDictionary)o["b"])["c"] == "xç\n\"q\"", null);
        Chk("JSON: true, null and empty list", o != null && (bool)o["d"] && o["e"] == null && ((IList)o["f"]).Count == 0, null);
        Chk("JSON: empty = null", Call("MiniJson", "Parse", "") == null, null);
        string[][] ag = {
            new string[] { "AGESA ComboAM4v2PI 1.2.0.Ca", "ComboAM4v2PI 1.2.0.Ca" },
            new string[] { "xx AGESA ComboAM5 PI 1.2.0.3 Patch A yy", "ComboAM5PI 1.2.0.3 Patch A" },
            new string[] { "AGESA V2 PI 1.2.0.B", "V2PI 1.2.0.B" },
            new string[] { "nothing here", "" },
            new string[] { "AGESA!V9 1.0.0.7 and then AGESA ComboAM4PI 1.0.0.6", "ComboAM4PI 1.0.0.6" } };
        foreach (string[] t in ag) { string r = (string)Call("FwScan", "Parse", t[0]); Chk("AGESA from \"" + t[0] + "\"", r == t[1], "got \"" + r + "\""); }
        object[][] dt = {
            new object[] { "2024-05-06", new DateTime(2024, 5, 6) }, new object[] { "2024/5/6", new DateTime(2024, 5, 6) },
            new object[] { "Nov 17, 2025", new DateTime(2025, 11, 17) }, new object[] { "17 Nov 2025", new DateTime(2025, 11, 17) },
            new object[] { "25/12/2023", new DateTime(2023, 12, 25) }, new object[] { "12/25/2023", new DateTime(2023, 12, 25) },
            new object[] { "2024.13.40", DateTime.MinValue } };
        foreach (object[] t in dt) { DateTime r = (DateTime)Call("MoboWeb", "ParseDate", t[0]); Chk("date \"" + t[0] + "\"", r == (DateTime)t[1], r.ToString("yyyy-MM-dd")); }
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
        Chk("BIOS 1.70 differs from 1.07", !same("1.70", "1.07"), null);
        Chk("BIOS Gigabyte F2 differs from F20", !same("F2", "F20"), null);
    }

    // v1.69: the program is English only; what older versions saved with Portuguese names moves to the English names
    static void English()
    {
        Chk("no translation table and no language system", !((IList)Call("Res", "Names", "")).Contains("Traducao.txt") && A.GetType("BunoTunner.Lang") == null, null);
        const string pt = "Placa-mae - MSI X > Nuvoton NCT6687D~:~CPU~=~80~|~Armazenamento (HD/SSD) - Disk~:~Temperature~=~60", en = "Motherboard - MSI X > Nuvoton NCT6687D~:~CPU~=~80~|~Storage (HDD/SSD) - Disk~:~Temperature~=~60";
        string r = (string)Call("MigraIngles", "Keys", pt);
        Chk("saved sensor keys: groups", r == en, r);
        r = (string)Call("MigraIngles", "Keys", "NVML - RTX~:~Temperatura do nucleo~|~Processador - Zona termica (Windows/ACPI)~:~Zona TZ00");
        Chk("saved sensor keys: sensors created by the program", r == "NVML - RTX~:~Core temperature~|~Processor - Thermal zone (Windows/ACPI)~:~Zone TZ00", r);
        r = (string)Call("MigraIngles", "Keys", "sn:Placa-mae - X~:~System|3|2|4|30:20,80:100");
        Chk("saved fan curve: sensor that drives it", r == "sn:Motherboard - X~:~System|3|2|4|30:20,80:100", r);
        Chk("names that are already in English do not change", (string)Call("MigraIngles", "Keys", en) == en, null);
        r = (string)Call("MigraIngles", "Bto", "ov.items=@FPS~|~Load~;~Processador - AMD~:~CPU Total\nov.hdrs=P\u00edlula~=~MY PC\n");
        Chk("old .bto: items and header titles", r == "ov.items=@FPS~|~Load~;~Processor - AMD~:~CPU Total\nov.hdrs=Pill~=~MY PC\n", r);
        r = (string)Call("MigraIngles", "Preset", "Auto: N\u00facleos f\u00edsicos");
        Chk("affinity presets (\"Auto: \")", r == "Auto: Physical cores", r);
        string bad = "";
        foreach (string t in new string[] { "Cpu", "Motherboard", "SuperIO", "Memory", "Storage", "Cooler", "Network", "Controller", "Battery", "Psu", "EmbeddedController" })
        { string k = (string)Call("SensorHub", "Kind", t), m = (string)Call("MigraIngles", "Keys", k + " - X~:~Y"); if (m != k + " - X~:~Y") bad += k + " "; }
        Chk("sensor groups in English", bad.Length == 0, bad);
    }
}
