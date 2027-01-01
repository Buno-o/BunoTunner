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
        Try("report: names hidden, memory sticks", Relatorio);
        Try("fixes of v1.71", V171);
        Try("RAM timings (real PCs)", V172);
        Try("CPU test scene", V173);
        Try("GPU, RAM and SSD test scenes", V174);
        Try("v1.75 review", V175);
        Try("overlay commands", V175Ov);
        Try("benchmark temperatures", V175Temp);
        Try("overclock shortcut", V176Oc);
        Try("forced removal", V177Forca);
        Try("Install applications", Aplicativos);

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
        foreach (string s in new string[] { "base", "plat", "eixo", "brilho", "arm" }) { Bitmap b = (Bitmap)Call("Res", "Image", "SsdFx." + s + ".png"); Chk("SSD test image (" + s + ")", b != null, null); if (b != null) b.Dispose(); }
    }

    static void Binarios()
    {
        IDictionary f = (IDictionary)Call("XFastRam", "Unpack");
        Chk("XFastRam: embedded drivers", f != null && f.Contains("imdisk.sys") && f.Contains("awealloc.sys") && f.Contains("imdisk.exe"), f == null ? "null" : f.Count + " files");
        foreach (string s in new string[] { "fv0", "fv1", "ff", "sf", "tv", "cf", "rf", "bf", "zf" })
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

    // v1.70: the report hides the account and PC names, but never changes its own sentences
    static void Relatorio()
    {
        const string fixo = "Read only: nothing was changed on the PC. No serial numbers, user name or PC name. administrator: yes, admin, Memory, Windows";
        string bad = "", leak = "";
        foreach (string u in new string[] { "User", "Admin", "PC", "Memory", "Bruno" })
        {
            string prof = @"C:\Users\" + u, pc = u == "PC" ? "PC" : "DESKTOP-A1B2";
            string r = (string)Call("DiagRun", "Privacy", fixo, false, prof, u, pc, pc);
            if (r != fixo) bad += u + ": " + r + " ";
            r = (string)Call("DiagRun", "Privacy", @"x C:\Users\" + u + @"\a.txt y D:\Users\" + u + @"\b " + pc + "\\" + u + @" \\" + pc + @"\c", false, prof, u, pc, pc);
            if (r != @"x %USERPROFILE%\a.txt y D:\Users\<user>\b <pc>\<user> \\<pc>\c") leak += r + " ";
            r = (string)Call("DiagRun", "Privacy", "Access denied for '" + u + "'", true, prof, u, pc, pc);
            if (r != "Access denied for '<user>'") leak += r + " ";
        }
        Chk("report sentences unchanged with common account names", bad.Length == 0, bad);
        Chk("account and PC names hidden in folders and Windows messages", leak.Length == 0, leak);
        string v = (string)Call("DiagRun", "Privacy", "profile of Bruno in BunoTunner", false, @"C:\Users\bruno", "Bruno", "X-1", "X-1");
        Chk("a real name is hidden everywhere", v == "profile of <user> in BunoTunner", v);
        Chk("memory sticks without an answer = warning", ((string)Call("DiagRun", "RamStatus", "2 module(s), 16 GB", "DDR4", 0, "the memory stick reading has not finished", false)).StartsWith("WARNING|")
            && (string)Call("DiagRun", "RamStatus", "2 module(s), 16 GB", "DDR4", 2, "", true) == "OK|2 module(s), 16 GB", null);
        Chk("reading not finished: the query answers at once", ((IList)Call("SpdLeitor", "Obter")).Count == 0 && (string)Ty("SpdLeitor").GetProperty("Nota").GetValue(null, null) == "the memory stick reading has not finished", null);
        MethodInfo vn = null, vt = null;
        foreach (Type t in A.GetTypes()) { MethodInfo m = t.GetMethod("VoltName", BindingFlags.Static | BindingFlags.Public); if (m != null) { vn = m; vt = t.GetMethod("VoltTip", BindingFlags.Static | BindingFlags.Public); } }
        Func<int, int, string> nm = delegate(int id, int min) { return (string)vn.Invoke(null, new object[] { id, min }); }, tp = delegate(int id, int min) { return (string)vt.Invoke(null, new object[] { id, min }); };
        Chk("AMD voltage: absolute range (773 to 1150 mV) = Maximum voltage", nm(37, 773) == "Maximum voltage" && tp(37, 773).Contains("lowering it is an undervolt"), nm(37, 773));
        Chk("AMD voltage: range that is relative or negative = Voltage offset", nm(37, -200) == "Voltage offset" && nm(37, 0) == "Voltage offset" && nm(37, -450) == "Voltage offset" && tp(37, -200).Contains("negative = undervolt"), nm(37, -200));
        Chk("AMD voltage: the other controls keep their names", nm(46, 800) == "Maximum voltage" && nm(3, 750) == "Voltage point V1" && nm(7, 900) == "Voltage point V3" && nm(39, -50) == "Zone offset 1", nm(39, -50));
    }

    // v1.72: timings of 4 real PCs (values from their diagnostic reports): a change in the reading that alters any value is caught here
    class FakeSmn { public static Dictionary<uint, uint> R = new Dictionary<uint, uint>(); public uint ReadSmn(uint a) { uint v; return R.TryGetValue(a, out v) ? v : 0u; } }
    static int FakeMch(IntPtr h, string name, long[] i, UIntPtr n, long[] o, UIntPtr m, out UIntPtr ret) { uint v; ret = (UIntPtr)1u; o[0] = FakeSmn.R.TryGetValue((uint)i[0], out v) ? v : 0u; return 0; }
    static readonly string[][] Pcs = {
        new string[] { "Ryzen 7 5800X3D (DDR4)", "AMD", "25", "33",
            "50100=200 50200=1936 50204=15152A10 50208=150041 5020C=C000805 50210=1B 50214=C0510 50218=16 50220=45010405 50224=45010607 50228=803 5022C=DC20080 50230=36CD 50234=1B121B08 50238=4000288 50244=7FFE0000 50250=D20000 50254=804000B 50258=21A0B0B 5025C=2A2A 5028C=2980 50000=1 50260=3E8E1226 50264=3E8E1226 50268=3E8E1226 5026C=3E8E1226 50050=87654321 50058=87654321 500D0=50",
            "ECC Disabled|BurstLength BL8|AggrPD Disabled|PowerDown Disabled|Preamble2t Enabled|GDM Enabled|CR 1T|BankGroupEn Enabled|tRCDWR 21|tRCD 21|tRAS 42|tCAS 16|tRC 65|tRP 21|tRTP 12|tRRD_L 8|tRRD_S 5|tFAW 27|tWTR_L 12|tWTR_S 5|tCWL 16|tWR 22|TRCPAGE 0|RDRDBan 1|tRDRDSCL 5|tRDRDSC 1|tRDRDSD 4|tRDRDDD 5|WRWRBan 1|tWRWRSCL 5|tWRWRSC 1|tWRWRSD 6|tWRWRDD 7|tRDWR 8|tWRRD 3|ZqcsInterval 220|tZQOPER 512|tZQCS 128|tREFI 14029|tMODPDA 27|tMRDPDA 18|tMOD 27|tMRD 8|tDLLK 1024|tXS 648|AggrPwrDownDly 63|PwrDownDly 255|tPD 0|tSTAG 210|tCKE 8|tCPDED 4|tXP 11|tPHYWRD 2|tPHYRDL 26|tPHYWRL 11|RDDATAEN 11|LpExitDly 42|LpDly 42|CmdStgCnt 5|RcvrWait 384|tWRPRE 1|tRDPRE 1|tRFC 550|tRFC2 450|tRFC4 250|MTs 3600|BGS Disabled|BGSAlt Enabled" },
        new string[] { "Ryzen 5 3600 (DDR4)", "AMD", "23", "113",
            "50100=200 50200=192D 50204=12122410 50208=120045 5020C=C000805 50210=20 50214=C0410 50218=18 50220=45010404 50224=45010606 50228=704 5022C=B720080 50230=2DAF 50234=18101808 50238=400021C 50244=7FFE0008 50250=AF0000 50254=8040009 50258=2180B0B 5025C=2A2A 5028C=2980 50000=1 50260=3C4C3A0E 50264=3C4C3A0E 50268=3C4C3A0E 5026C=3C4C3A0E 50050=87654321 50058=87654321 500D0=50",
            "ECC Disabled|BurstLength BL8|AggrPD Disabled|PowerDown Disabled|Preamble2t Enabled|GDM Enabled|CR 1T|BankGroupEn Enabled|tRCDWR 18|tRCD 18|tRAS 36|tCAS 16|tRC 69|tRP 18|tRTP 12|tRRD_L 8|tRRD_S 5|tFAW 32|tWTR_L 12|tWTR_S 4|tCWL 16|tWR 24|TRCPAGE 0|RDRDBan 1|tRDRDSCL 5|tRDRDSC 1|tRDRDSD 4|tRDRDDD 4|WRWRBan 1|tWRWRSCL 5|tWRWRSC 1|tWRWRSD 6|tWRWRDD 6|tRDWR 7|tWRRD 4|ZqcsInterval 183|tZQOPER 512|tZQCS 128|tREFI 11695|tMODPDA 24|tMRDPDA 16|tMOD 24|tMRD 8|tDLLK 1024|tXS 540|AggrPwrDownDly 63|PwrDownDly 255|tPD 8|tSTAG 175|tCKE 8|tCPDED 4|tXP 9|tPHYWRD 2|tPHYRDL 24|tPHYWRL 11|RDDATAEN 11|LpExitDly 42|LpDly 42|CmdStgCnt 5|RcvrWait 384|tWRPRE 1|tRDPRE 1|tRFC 526|tRFC2 391|tRFC4 241|MTs 3000|BGS Disabled|BGSAlt Enabled" },
        new string[] { "Ryzen 9 7950X3D (DDR5)", "AMD", "25", "97",
            "50100=300 50200=50BB8 50204=27276620 50208=270090 5020C=17000F08 50210=20 50214=1E081E 50218=5A 5021C=2 50220=8010808 50224=17010F0F 50228=1408 5022C=31765A 50230=2D9D 50234=20202A2A 50238=70004EA 50240=32A0F00 50244=FC00FF17 50248=28EF 50250=70000 50254=F0017 50258=6221214 5025C=2A2A 5028C=2980 502A4=303 502A8=14A 50000=1 50260=29304CC 502C0=239",
            "ECC Disabled|BurstLength BL16|AggrPD Disabled|PowerDown Disabled|GDM Enabled|CR 1T|BankGroupEn Enabled|tRCDWR 39|tRCD 39|tRAS 102|tCAS 32|tRC 144|tRP 39|tRPpb 0|tRCpb 0|tRTP 23|tRRD_L 15|tRRD_S 8|tFAW 32|tWTR_L 30|tWTR_S 8|tCWL 30|tWR 90|TRCPAGE 0|tPPD 2|RDRDBan 0|tRDRDSCL 8|tRDRDSC 1|tRDRDSD 8|tRDRDDD 8|WRWRBan 0|tWRWRSCL 23|tWRWRSC 1|tWRWRSD 15|tWRWRDD 15|tMW 0|tRDWR 20|tWRRD 8|ZqcsInterval 3|tZQOPER 374|tZQCS 90|tREFI 11677|tMODPDA 32|tMRDPDA 32|tMOD 42|tMRD 42|tDLLK 1792|tXS 1258|tMRRI 3|tMRR 42|tMRW 15|AggrPwrDownDly 63|PwrDownDly 255|tPD 23|tSRX2SRX 10|tSTAB 239|tSTAG 7|tSTAGsb 0|tCKE 0|tCPDED 15|tXP 23|tPHYWRD 6|tPHYRDL 34|tPHYWRL 18|RDDATAEN 20|LpExitDly 42|LpDly 42|CmdStgCnt 5|RcvrWait 384|tWRPRE 4|tRDPRE 3|tECSc 330|tRFC 1228|tRFC2 659|tRFCsb 569|MTs 6000|BGS Enabled|BGSAlt Disabled" },
        new string[] { "Core i7-7700HQ (DDR4)", "Intel", "6", "158",
            "4070=29AF0000 4000=2208240F 4004=4617 4008=22149A76 423C=116207C 4238=90000040 4240=62003300 4248=20080 4020=410032 4420=410031 4024=E150406 4424=405 400C=7060406 4010=B0A0909 4014=606161B 4018=7070406 401C=4 5004=10 5008=10",
            "tCAS 15|tCWL 13|WEODT 0|tAONPD 10|tRCD 15|tRP 15|tRAS 36|tRTP 8|tWRPRE 34|tWR 17|tRC 51|tFAW 23|tRRD_L 6|tRRD_S 4|tCKE 6|tXP 7|tXPDLL 26|tPRPDEN 2|tRDPDEN 20|tWRPDEN 34|tRDRD_sg 6|tRDRD_dg 4|tRDRD_dr 6|tRDRD_dd 7|tRDWR_sg 9|tRDWR_dg 9|tRDWR_dr 10|tRDWR_dd 11|tWRRD_sg 27|tWRRD_dg 22|tWRRD_dr 6|tWRRD_dd 6|tWTR_L 8|tWTR_S 3|tWRWR_sg 6|tWRWR_dg 4|tWRWR_dr 7|tWRWR_dd 7|CR 2T|tREFI 8316|tRFC 278|OREF_RI 64|tREFIx9 72|tXSDLL 768|tXS_Offset 3|tZQOPER 512|tMOD 24|ZQCS_period 128|tZQCS 128|RTL_A0 50|RTL_A1 65|IOL_A0 6|IOL_A1 4|IOL_off 21|RFR_delay 14|RTL_B0 49|RTL_B1 65|IOL_B0 5|IOL_B1 4" },
    };
    static void V172()
    {
        Type mr = Ty("MemRead"), ci = Ty("CpuId"); BindingFlags bf = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        foreach (string[] pc in Pcs)
        {
            bool intel = pc[1] == "Intel"; FakeSmn.R.Clear();
            foreach (string r in pc[4].Split(' ')) FakeSmn.R[Convert.ToUInt32(r.Split('=')[0], 16)] = Convert.ToUInt32(r.Split('=')[1], 16);
            ci.GetField("Vendor", bf).SetValue(null, pc[1]); ci.GetField("Family", bf).SetValue(null, int.Parse(pc[2])); ci.GetField("Model", bf).SetValue(null, int.Parse(pc[3])); FieldInfo am = ci.GetField("Amd", bf); if (am != null) am.SetValue(null, !intel);
            mr.GetField("pawnTried", bf).SetValue(null, true); mr.GetField("dpTried", bf).SetValue(null, true); mr.GetField("mchTried", bf).SetValue(null, true);
            mr.GetField("pawnObj", bf).SetValue(null, new FakeSmn()); mr.GetField("pawnRd", bf).SetValue(null, typeof(FakeSmn).GetMethod("ReadSmn"));
            Type pm = mr.GetNestedType("PawnMod", bf), dg = mr.GetNestedType("DPExec", bf); object mod = Activator.CreateInstance(pm, true);
            pm.GetField("Ex").SetValue(mod, Delegate.CreateDelegate(dg, typeof(Testes).GetMethod("FakeMch", bf))); mr.GetField("mch", bf).SetValue(null, mod);
            object a = Call("MemRead", "Read"), b = Call("MemRead", "Read"); IDictionary v = (IDictionary)a.GetType().GetField("V").GetValue(a);
            List<string> l = new List<string>(); foreach (DictionaryEntry e in v) l.Add(e.Key + " " + e.Value);
            Chk("RAM timings of a real PC: " + pc[0], string.Join("|", l.ToArray()) == pc[5], v.Count + " values");
            bool same = (bool)Call("MemRead", "Iguais", a, b); object k = null; foreach (object q in v.Keys) { k = q; break; } if (k != null) v[k] = "x";
            Chk("startup reading: equal readings accepted, a different one refused", same && !(bool)Call("MemRead", "Iguais", a, b), null);
        }
    }

    // v1.73: the scene of the CPU test must stay exactly as the user chose it (picture 9): same pieces and same colors. If a change makes the
    // scene simpler or changes the light, it is caught here. The reference is the chosen picture reduced to 32x32 points
    const string Cena9 =
        "tbq7trq7trq7trq7t7u7t7u7uLy8ub28vL6+vsC/wMK/w8TCxsfEzMvH0dDL1dPO2NbQ2tfR2NbR1tXR2djT2NbS1dTQ1dTP2NXQ2tfS3NnT4NzV49/Y5+Pb6+fg8O3mub29ub29uLy8uLy8uLy8uLy8uby8ur29vL++s7arvb6ZwcO4x8a6xsa70dDK1dPO2dbQ2tfR" +
        "2dfR2NfS2dfT2NfS19XR19XQ19XQ2dfR29nT3tvV4t/Y5+Pc7eni8/Dpv8LAwcPBwcPBwMLAv8K/vsG/vcC/vsG/vsC7o6OLeXdLlZRqmZ1UtraMzs3C09HG29jS4N3X4t/Z3dvV29nT2NbR19XQ2NbQ2dfQ2dfQ29jQ4N3W5eHa6ubf7+vk8+/pu723pqiOvL2rkpd5" +
        "qq2Nr7CXubutyMnDw8S9goBdZ2A+Z2I1g4M9fXtApaRvyMaf6ufe7Onj6+jh5OHa393W3NrU2tjS1NLH0tC+zcq4z8uu19TA4+DY5+Tc7Onh8e7na2xAYWI3Y2Q3W1wxZGU5bG1AY2U2nZ6QZ2JCY147WU8vYFYxZ2A2Zl00f3tCt7R8ysej7erj7+zm7Onj2tbG0c6+" +
        "19PBqqB+kYFQm4xWrqNqxr+H4NzR5ODZ5+Pb6+ffT0orUU4sUE0sT0orUU0tUk0sUkwsVlEwUkgsU0gsVk0uWE0uXVEwZFo0enU7ko5Rr6140tLD2dnTyMa3in9WmpFml4tji3lNj3xNmYhUoI1Zt6tx19Ky5eHX6OTc6ubdS0cqT0stTEgqTUgqT0srTkkqT0crUkot" +
        "VEoxVEouWE4wV0wuW1AwaV85Y1g0Z1o1eHA9q6xoubmI1NPJrqiIh3pPhXVHinhLkH1Om4pXnopYrJtjx8CF7urf8u7n8O3lRz8pSkMpSEAoTEQrUk4vTUcqUk4uUEgsYlpDV08wVkwvVkkuWUwvXlMyYVU0YlM0aFo3h4BGn51aubiWpaBwgHBFhnRJi3dMkXxPmoVV" +
        "q5tftqhr0MeZ9vTt9/Xw+PbyRz0pSkIrS0UrSkMqTEYqS0MpTEQqT0YsUkotUkgtVEkuVUguWEswYFU0m4VauaN4oZJvmIpkf3VIhXlLgXNGhHNHiHVKmYtUqp9dsJ9nuq9tv7J00MeT9vTu9vPu9fLsSUErST8qSkErSkMqTUctTUYsTkcsT0UsU0wvUUYtVUovV0ow" +
        "mYNb0LuL0buJmoxgr51rybaGyLiTrpt0gnBHh3RJk4RRqaBdrqNiqZlgt6psw7l2yr2L8u7k9PHq8+/nSkEsS0EsTEMsTEQrS0MrTEMrTkYsTUIrT0QsVEovVksxnIlf1L2G17185M2O3MOC2MCA3caI6dWe7Nyx5dKniXhLkH1PmYhVpJJcsaRmtKVqx7t+186c8e3h" +
        "9PDm9fHoTEIuTEIuTUMtTUQtTEQsTEIsUkovUUYuU0gvWVAzfW1Jx7F56tWa48uK2b980bd0zrVzyLBvz7d35M6S9+3Q6tiukHxQl4NVqJlguKxss55swbJ4z8OM8+7g9/Pp+PTqcWhIT0QwUEUwUEgvUEcuT0QuU0kwVEoxVksyWk80ppBazrZ31Lp4w6ppvqZluqJj" +
        "vKRlvqZnwalpxq1t6tWc//zzlX9TqJtdtqpotqVsuKJy1sab6N6/9/Lm+fTq+fXrdXFCVkw0V040W1Q1WVAzWE4zV0syVUkyZVw5Y1g1jno/wKpru6VltqFjspxftJ5guKFizbNxybFxwKdl482Q//337NiptqpvtaJvxraC0cWQ2M+b5Nyz5t+55t+46eLAW1c1X1w4" +
        "X1w4X1s4Xlo4XFc2Xlg3YVw5ZV87Ylk0fGUt2MN/pY86oY47ppFFmYU/iXU0oohFh20zalIj4sqF9uWz7Nqoyb6CzcOL2M+Y3tel4tyu39ml492x4tyw4tuvZ207bXQ+dXxBgIVIjZJOjJBKj5FNl5hTmppXk5RImIkpp5YxlIMkiHUgk4EjjHojZlcaXEwbXEsbaVcf" +
        "mn0v0LNV186G0s6N0s+M08+Sz8mPzseOxsCEu7R3vrV7t6xzqbJZtLpht7tkur5nur5mvL9lu71muLtlvb9rvb5nj4YlfXMcRkATRDgVYEgaYkoaVkEZV0EcVkcbf3Eimokru6dEzcqBysqD2tWk08+T1dGY086Q2tWg3tir3tin4tuvtrtksLVXt7titrtntrpku75u" +
        "vsBvxMR2vL1uyMZ6jow2SUUTMy4QLyUQNSYRMCMRMCMSOi8UVEkYc2UdlYIotqpKy8t9zst+ysp60c+MzMqE2tae19SWzsyF19OV1dGQqrFZprFUrLNiqLNbqLJdoatUp7JXp7FTrrZcurxfnKRDPTkSMCwPMCkQKyEPKyAQLiMRPTUTWVAXfnIelYEpubZasLdXw8N6" +
        "wcN4vMBvy8qGvcFuy8mCwcNzw8Z6x8l9mapLlKVJlaZKoK9UkKNEl6hKmKlKmKZMmqRMpqpdmKNDX2sjKycPLCcPLCYPMSoRODASUUYWYFYYdGgdwbhhzcl7wcBvxMR3vr9qu79ptbxhycl/vMBwtbtks7dixMZ6jaNBf5M+j5tJeYo8aHwxXG8wU2MrT10pRVEmPUgh" +
        "PkchNz4eLS4VKCYQKCQQKSMPKiQQOTATVUwckpg1wb1xvbtjurlguLdmtrhjvLpnxsV/ub5pxcR4wsNyubtpw8V5Q1IjQE8kO0ciNkMdNkQeNUEcMz8cPEcjNT4dNT4aOEIeNTwbNj4dNjocMTUYMjQXODwaTlMhbnIzaHAwd4UxgI04ipc5nJ9Qgok5kphEpKRJr7Fk" +
        "vbd1qLFarrNluLtuOUcgNUAePUojPkskPEkjO0ghNT0eLjMYMDUZKSsUKi0VKSgTKysUKioUKiYTKiYTKycTMi8XPUAfREshVWEmWGMnYWsrcnwyY2cvXmYsZW4rcXc4l5ZGqq5fpa5Sj5dEOUEeMTwaOEEeND8cMjwcLjYYKi0WJiYUIiEQHx0NIyMPKykRIh4OIh4O" +
        "IRwNIhwNJSAOKygQMCsTMi4VNTMZNzQYOzcaPjwcPDcbQj8fPzgdTlIlaWozd3U+cn82e387JigSISIQKSoUJiQRICAOHh0OGxoLGxkMHRsOHhsLLCkOOzMRHhgKHRcKHhcLHxkLIRoMKSANLiYOOjEQSD8UYFUrQD0fPTsaNzEWPTkYQTsZQjwdOS8YOzIZQ0AdR0Ih" +
        "QERAOz81Oz4wKiwhKioXMC0cNzMjSkc6SUU9MiwcMyoOLicMHRcJHBYJGxQJGxQKHhcKIxwLKiMMOC8OSDoSj3RDaGVXPDgmODMiNC8YRkIjaGVAa2VOWlQ7TkcscWVIR0tLTE1LT09KUU1HUEo8UUg7VE1DWFJIXFRMTEMwOysRSDkSMCMOLyEPMCEPMCEPMiIQMCIP" +
        "MCUOOC0PRjgR8NmfnodqWllNY2FZW1dGZGFRcWxeeXNng3xukId2o5mGX1ZNWVJKVk9IVk9HVk9HVk5GV09GVk5GVU5GVk1AQzIXX0kdSDcTOyoRQC4SPisSOykROygSPCsSOywRWkMb9eOztJduWFdSWlhTXVtTY19XaGRbbWhecWtgd3BkhHxtVk5GUEpDUElCTkdA" +
        "T0hATUY/T0c/UkpBUElAVks/UD0eX0kiSDQTRDESRjQSQzESPSsROykRPSkSOScRaU8kqoVJfWtWYlpQY1tQZl1SZl5TaWFVaWFVamNYcGhcfHJjUklATUY+TEQ8SkI6SUE5SkI6TkU8TkU8Ukg9VUo+Tz0kVkAeTjoaSzcYSzcYSTUXRTIVUDoaUTsaSjUYXEQgmHZC" +
        "bV9PZ1xPZ1xPZ1xPaF1Qa2BSa2BSb2RWcmZXeGxbVEk/T0Y8SUE5SD83SUA3SUA3SkE4TkM4U0c7UUU6Tz8saUwjVT0cTjkaSzYZTTcaUDobVT0cUjsbTjkbX0YhemNEaF1OaFxObGBRb2JSbmJSbmJTcGRUb2JTc2VVdWhXX08+XlM6d31AeoA9amw+g4dLYmk3ZmA7" +
        "Zl0+WEo6VEY4YEcmYkUfVTwaSDMXSDMXSTQXSDQYSTUYVj4dZ08vdWdVeGpXfW1ad2lXbmFTaV9ReGpXh3VeinhflohjhHVf";
    static double cenaErro; static long cenaRaios; static bool cenaIgual;
    static void UsaCena(object k)
    {
        Type t = k.GetType(); MethodInfo conf = t.GetMethod("Conferir"), ponto = t.GetMethod("Ponto"); PropertyInfo raios = t.GetProperty("Raios"); byte[] r = Convert.FromBase64String(Cena9); float[] b = new float[32 * 32 * 12];
        long h1 = (long)conf.Invoke(k, null), n1 = (long)raios.GetValue(k, null), h2 = (long)conf.Invoke(k, null), n2 = (long)raios.GetValue(k, null); cenaIgual = h1 == h2 && n2 == 2 * n1; cenaRaios = n1; double s = 0;
        for (int i = 0; i < 1024; i++) { int c = (int)ponto.Invoke(k, new object[] { b, i % 32, i / 32, 32, 32, 256 }); for (int j = 0; j < 3; j++) { double d = ((c >> (16 - 8 * j)) & 255) - r[i * 3 + j]; s += d * d; } }
        cenaErro = Math.Sqrt(s / 3072);
    }
    static void V173()
    {
        Type ct = Ty("Cena"); BindingFlags bf = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic; object cena = Activator.CreateInstance(ct, true); ct.GetMethod("Preparar").Invoke(cena, null);
        int tri = ((Array)ct.GetField("T", bf).GetValue(cena)).Length, ins = ((Array)ct.GetField("inst", bf).GetValue(cena)).Length;
        Chk("CPU scene: every blade of grass, leaf and drop", tri == 937605 && ins == 3956, tri + " pieces, " + ins + " copies");
        MethodInfo usar = ct.GetMethod("Usar"); usar.Invoke(cena, new object[] { Delegate.CreateDelegate(usar.GetParameters()[0].ParameterType, typeof(Testes).GetMethod("UsaCena", BindingFlags.Static | BindingFlags.NonPublic)) });
        Chk("CPU test: the fixed sample gives the same result", cenaIgual && cenaRaios > 2048, cenaRaios + " rays");
        Chk("CPU scene: same picture the user chose", cenaErro < 6, "average difference " + cenaErro.ToString("0.0") + " of 255");
        Chk("CPU scene: samples per point", (int)ct.GetField("Amostras").GetValue(null) >= 128, null);
    }

    // v1.74: the scenes of the GPU (picture 6), RAM (picture 4) and SSD (picture 9) tests must stay exactly as the user chose them. The references
    // are the chosen pictures reduced to a few colored squares; the GPU scene needs a graphics card, so here only its files and numbers are checked
    const string Ram4 =
        "HRwrGRkmGBckFxYjGBclHx0sFhUiFxcjIB4rGhknHSkrJD41HjEuHzgxQFI9IB4sEhIeExMeExMeFRQhHh4pGhokFRUfFRUdFRUeGRkhEREZFhUfCw0VExMaGkotGkUqHjAoGEYqVUInEREZFxYeCgsSCgsSDA0VFhYhEhMcExMcExQdDA0WEhIbFhYfEREZFxceDQ4V" +
        "F0QpECIaIi0fFU0pVj0iCwsSDg4VCgsSCgsSDA0VFBQdEBEaDxEaGRkjDA0WExQdDA0VExIaExMbGBcgHD8qDBQTQjIdFEwmRDYnJSEjExIbDA0UCgsSDA0VHx4pDxAYDQ4XGhkiEBEaDA0VDQ4WFBQcEhIaDg4VHCghHR8UTDUeHUYnJiQkPjk4EhEZDA0UCgsSDA0V" +
        "Kyg2GxokDhAYDxAYDg8WDg8XDA0VCwsRFhUdERAZICAmPSwZSDUkMzUjIhwYJCIoFhUeCgsSCgsSDA0VFRYhFxchDQ8XEhIZCAgNBgUKBAQHBQUJGRYeDQ4WHiAtUDgfLiYpKR8WPCgWGholFRMbCwwTCgsSDA0VGRslHx8pGhokDg8XBAQHBgYKBwYLCgkPFRMbDw8Y" +
        "GhwpXkgyPDc0GRQOWj8fExQeEA8XDg4WCgsSDA0VGhsmHBwmFxkjDA0UCgoQGRojKCk1KCg2CgsSDA0VDxAZXlRINzMuIh8cZlE4DQ0VDg4WExIaCgsSDA0VGhsmIyQuFRcgHR0lJCUxIiEuERAaHBonCgsTFRQdExQeR0JAEA8PGRcZWFBGBwcLGRgiFRMbCwwTDA0V" +
        "LCw5Li86FRYfEA4VHBwnNzlKSk5hQUNVFBQbEREZFhchHx8qBAQGEhIZLysrBQUHGBgkDAwTEREaDAwVODhFMzVAFxkiDA0TZWl/Wl1ySElcQkZWCwsTFhYeERIcFhgkBgYKERIaDg4TDAsPFRQfDQ0UERAYDAwULzJAPkNSGhwmBwgMXmR4R0xgPEBQRUlZFRQfGBYe" +
        "GBghGBomCgoQEREaBgUJCgkOCgkPCgoQCgoREREZPkNTYmp8Gx0nCAgMYWh7RUpbRUlaUFNmSkFkDg4YDAwUFBYgEg8YCwoQAwIEAwMFBwcLCwoRCQkQFBMdUllrjpSiGx0nBwgMY2l9R0tdR0tfUlVph3WpIB4sCwwUDhAaCAcMBQUIAwMFDAwRDg4WGRYdFRMbIR8p" +
        "cHiKr7S9GhwmCgoObXOHcG6GhH6aVlhtf2+cIR8vDg4WDhAZDQwTDw4XBwcMDQsUDQsSGhgfDg4VHhwnj5ent7zFGRslBwgMd36SeHmScXOJZGJ4QDdVPTZQDQ0WHBwmHxspDgwVEg8cGhckFRMdKSUtCwsTGxokuL/LoKaxGBkjDg0Sd3qPUlJjHx4nDg0WLis/R0Bc" +
        "HxwmFhUhGBMkHBgmIR0uJCEyLSg8ERAZEhEYEREbztPcgYeUDg0WCAcMCgoPEBAYGx0oIyQwLis/ODNLMCpCJyM6KyQ/KSQ5HBkpMixCV0xyFxYgERAYGBgixcvWa3KDBwYMERIZJSg0NjlJMzJDJyQzNzJJXFJ2e2uabF+KinewUkhrODNKQzxWS0FiExMdHh0lEREa" +
        "pa28UFhoCwoRLy49Liw7KSQ2FhQfExMcSUFddmeXRT5eUUdrl4K8X1N3HhsqDw4ZExIdIR4nFhYfFRQdfISWPEJRGBghFxUiFRQdFxghGx0mEhMcWU5viXmpPDdRNTBIOzFSGRYoEREaExIaFhUeFxYeFhUeDw8ZU3JmNklEIjEtKEQzJCUsKEQzHiokHy0nSF9ZOzRL" +
        "LEc5JDQvHispJkIxFRQcKkUzIzEsHiwnKkY0Gh0j";
    const string Ssd9 =
        "V15lUllgPkNKNDg+LzM4Y1s9mIVDrJNDpI1Ee24/S0xJRUpRR0xTW2JpV11kWV9mKSwyICIqZmRU1sJs8slE8MI08MI08MI08MI05Lk0jXg5RklOLjI3U1lgRElQTlJbdHBU+e6b/e2T9NJa7cA17sAz7sAz7sEz6rou26ggm3cdIiMmKy80Q0dPZF9O9d9+/vGc/fGd" +
        "+OJ98MU88cM08cI07r8z364mzZgTwYoIg2cjLDA1QUVMp4Ij5bg09ddm++yV+++Y9NBV2bEz6bwz5bUpzpoWwYoIwIgGvYcJNjEmQkA3wYoLw4wKzZkU570/69qDlZaIZm53Z2trp4UtwYkHwIgGv4cGv4cGbVQaYlUzwIgHwIgHwIgGwYkHkH5Nb3Z+gIePZGx1Y2Zn" +
        "uoQHwIgGv4gGv4cGkW0Za1wzwIgGwYoKwIgGwIgGdmxQZGt1foaPd36IZGx2r30KwIgGv4gGwIgGmXMYW1E3v4cGwIkIwIgGwIgHk3YuX2ZwYWlya3J6hoZ206MhxY4LwIgGwIgHjm4hP0FCuIQMwIgGv4gGxI0N0JwXrJNFg3xcnY9b69qD++qO58RO26olyZMPc2Q6" +
        "PkJJgmUjwIgGxI0K0JwW5bUr8MEz8MI08MI08s5SuLWM8eSV+uF52LVESUxNPUFHVFVXr4IW0ZwW3q0k7L0x7sEz7sAz57s1oJRnm5Nn/vCZ5daHZF9DO0BGOT1DODxEPTkwvZUn6Lgt7b8y78E04LlArZtebWxf27pI8tx6lYFGkHM2UkUuQUZLTVJYNjpANjc7hnEx" +
        "2LA00bRWoqenfHdeup0/u5g3cVoqRDwxmXQoSj4nRUpPVFphVVxiT1RbQkNDfHx5lZ2lcnqDTkIrTz4gRjooNjY8ODtFTEIwMjU9OT1CSlBWWWBnWF9mdXuCkZmibnR8SERENiUYQTAkKy42NDdANDdANjhCMDM7Oj5ESU5UVl1kWF9mRUtRUFZeRkxVJyIhOT1HMTI5" +
        "KysxLzI6Ky01KSszKSsyOj5ESE1TWF9mWF9mV15lUFZcTFJYQkdMJikwKCoxMzY9MTQ+MzVAMDM7MDM5MjY7UFZcVVxjVl1kUFZdTVNZUllfU1lfKi41KCsyNDdAOT1GMjU/LzE6Ky00PEBFTlRaSE1UMzc8Ki0yJyovPkNIP0RKOD1DOT1DPUFIPEBHPEBHPEBHPkNJ";
    static double[] Quadros(Bitmap b, int cx, int cy)
    {
        int nx = b.Width / cx, ny = b.Height / cy; double[] r = new double[nx * ny * 3];
        for (int y = 0; y < ny * cy; y++) for (int x = 0; x < nx * cx; x++) { Color c = b.GetPixel(x, y); int o = (y / cy * nx + x / cx) * 3; r[o] += c.R; r[o + 1] += c.G; r[o + 2] += c.B; }
        for (int i = 0; i < r.Length; i++) r[i] /= cx * cy; return r;
    }
    static double Dif(double[] a, byte[] b, int fora) { if (a.Length != b.Length) return 999; double s = 0; for (int i = fora; i < a.Length - fora; i++) s += Math.Abs(a[i] - b[i]); return s / (a.Length - 2 * fora); }   // fora = squares left out at the top and at the bottom
    static Bitmap Ssd(double ang, double agulha) { Bitmap b = new Bitmap(366, 498); using (Graphics g = Graphics.FromImage(b)) Call("SsdFx", "Draw", g, new Rectangle(0, 0, 366, 498), ang, agulha); return b; }
    static object Cria(string tipo, params object[] kv)
    {
        object o = Activator.CreateInstance(Ty(tipo), true); BindingFlags bf = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        for (int i = 0; i < kv.Length; i += 2) o.GetType().GetField((string)kv[i], bf).SetValue(o, kv[i + 1]); return o;
    }
    static System.Collections.IList Lista(string tipo, params object[] v) { System.Collections.IList l = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(Ty(tipo))); foreach (object o in v) l.Add(o); return l; }
    // "linhas" do texto do overlay: tamanho:texto|cor separados por / ; "-" = linha em branco; > = linha do valor
    static string Ovt(string s, int sz)
    {
        object o = Call("OvTexto", "Ler", s, sz); Type tp = o.GetType(); int v = (int)tp.GetField("Val").GetValue(o), k = 0; string r = "";
        foreach (object l in (System.Collections.IEnumerable)tp.GetField("L").GetValue(o))
        {
            r += (k > 0 ? " # " : "") + (k == v ? ">" : ""); k++; int n = 0;
            foreach (object u in (System.Collections.IEnumerable)l.GetType().GetField("R").GetValue(l)) { System.Drawing.Color c = (System.Drawing.Color)u.GetType().GetField("C").GetValue(u); r += (n++ > 0 ? " + " : "") + u.GetType().GetField("Sz").GetValue(u) + ":" + u.GetType().GetField("T").GetValue(u) + (c.IsEmpty ? "" : "|" + (c.ToArgb() & 0xFFFFFF).ToString("X6")); }
            if (n == 0) r += "-" + l.GetType().GetField("Sz").GetValue(l);
        }
        return r + " =" + tp.GetField("ValSz").GetValue(o);
    }
    class Falso : System.Runtime.Remoting.Proxies.RealProxy
    {
        Func<string, object> f; public Falso(Type t, Func<string, object> g) : base(t) { f = g; }
        public override System.Runtime.Remoting.Messaging.IMessage Invoke(System.Runtime.Remoting.Messaging.IMessage m) { System.Runtime.Remoting.Messaging.IMethodCallMessage c = (System.Runtime.Remoting.Messaging.IMethodCallMessage)m; return new System.Runtime.Remoting.Messaging.ReturnMessage(f(c.MethodName), null, 0, c.LogicalCallContext, c); }
    }
    static object STemp(string grupo, string nome, float v, int disco)
    {
        object o = Cria("Sn", "Group", grupo, "Name", nome, "Type", "Temperature", "Get", (Func<float?>)delegate { return v; }); 
        if (disco >= 0)
        {
            Assembly L = Assembly.Load("LibreHardwareMonitorLib"); object id = Activator.CreateInstance(L.GetType("LibreHardwareMonitor.Hardware.Identifier"), new object[] { new string[] { "nvme", disco.ToString() } });
            object hw = new Falso(L.GetType("LibreHardwareMonitor.Hardware.IHardware"), delegate(string m) { return m == "get_Identifier" ? id : null; }).GetTransparentProxy();
            o.GetType().GetField("Ls").SetValue(o, new Falso(L.GetType("LibreHardwareMonitor.Hardware.ISensor"), delegate(string m) { return m == "get_Hardware" ? hw : null; }).GetTransparentProxy());
        }
        o.GetType().GetMethod("Poll", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Invoke(o, null); return o;
    }
    static string Quente(object lista) { object q = Call("BenchTemps", "Quente", lista); int n = ((System.Collections.ICollection)lista).Count; return q == null ? "-/0" : (string)Call("BenchTemps", "Nome", q) + "/" + n; }
    static object Placa(string nome, string marca, string id)
    {
        object g = Cria("Gpu", "Name", nome, "Vendor", marca, "ocId", id); g.GetType().GetField("Oc").SetValue(g, System.Runtime.Serialization.FormatterServices.GetUninitializedObject(Ty("NvOc"))); return g;
    }
    static void V177Forca()
    {
        MethodInfo lk = Ty("Forca").GetMethod("Link", BindingFlags.Static | BindingFlags.NonPublic); Func<uint, uint, bool> l = delegate(uint a, uint g) { return (bool)lk.Invoke(null, new object[] { a, g }); };
        Chk("forced removal: junction, symlink and unknown tag are never opened", l(0x410, 0xA0000003) && l(0x410, 0xA000000C) && l(0x410, 0) && !l(0x10, 0), null);
        Chk("forced removal: OneDrive folder is a normal folder", !l(0x410, 0x9000001A), null);
        Chk("forced removal: path without the Windows name limits", (string)Call("Forca", "Nt", "C:\\a\\b. ") == "\\\\?\\C:\\a\\b. " && (string)Call("Forca", "Nt", "\\\\pc\\x") == "\\\\?\\UNC\\pc\\x" && (string)Call("Forca", "Nt", "\\\\?\\C:\\a") == "\\\\?\\C:\\a", null);
        int sz = System.Runtime.InteropServices.Marshal.SizeOf(Ty("Forca").GetNestedType("RmProc", BindingFlags.NonPublic)); Chk("forced removal: list of blocking programs has the Windows layout", sz == 668, sz.ToString());
    }
    static void V176Oc()
    {
        BindingFlags b = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic; Type pt = Ty("OcShortcut").GetNestedType("Profile", BindingFlags.Public | BindingFlags.NonPublic); FieldInfo cf = pt.GetField("Cards");
        Func<string[], object> parse = delegate(string[] s) { return pt.GetMethod("Parse", b).Invoke(null, new object[] { s }); };
        object p1 = parse(new string[] { "x.exe", "--oc", "OC RTX 4070", "--oc-gpu", "NVIDIA GeForce RTX 4070 SUPER", "--oc-core", "150", "--oc-mem", "-20", "--oc-pow", "220" });
        Chk("OC shortcut: old shortcuts (one card) are read the same", ((IList)cf.GetValue(p1)).Count == 1 && (string)pt.GetMethod("Args").Invoke(p1, null) == "--oc \"OC RTX 4070\" --oc-gpu \"NVIDIA GeForce RTX 4070 SUPER\" --oc-core 150 --oc-mem -20 --oc-pow 220", (string)pt.GetMethod("Args").Invoke(p1, null));
        object p3 = parse(new string[] { "x.exe", "--oc", "OC 3 cards", "--oc-gpu", "NVIDIA GeForce RTX 3080", "--oc-id", "GPU-b", "--oc-core", "200", "--oc-gpu", "NVIDIA GeForce RTX 3080", "--oc-id", "GPU-a", "--oc-core", "100", "--oc-gpu", "AMD Radeon RX 6600", "--oc-id", "PCI-3", "--oc-mem", "50" });
        IList cs = (IList)cf.GetValue(p3); string sm = (string)pt.GetMethod("Summary").Invoke(p3, null);
        Chk("OC shortcut: values of 3 cards do not mix", cs.Count == 3 && sm == "GeForce RTX 3080: Core +200 MHz; GeForce RTX 3080: Core +100 MHz; Radeon RX 6600: Mem +50 MHz", sm);
        object ig = Placa("Intel(R) UHD Graphics 770", "Intel", ""), ia = Placa("AMD Radeon(TM) Graphics", "AMD", "PCI-9"), a = Placa("NVIDIA GeForce RTX 3080", "NVIDIA", "GPU-a"), bb = Placa("NVIDIA GeForce RTX 3080", "NVIDIA", "GPU-b"), c = Placa("AMD Radeon RX 6600", "AMD", "PCI-3"), ti = Placa("NVIDIA GeForce RTX 3080 Ti", "NVIDIA", "GPU-c");
        Func<object, object[], object[]> esc = delegate(object p, object[] gs) { return (object[])Ty("OcShortcut").GetMethod("Escolhe", b).Invoke(null, new object[] { Lista("Gpu", gs), cf.GetValue(p) }); };
        object[] r = esc(p3, new object[] { ig, ia, c, a, bb }); Chk("OC shortcut: each card gets its own values, whatever the order", r[0] == bb && r[1] == a && r[2] == c, null);
        r = esc(p3, new object[] { ig, a, c }); Chk("OC shortcut: one of two equal cards left the PC", r[0] == null && r[1] == a && r[2] == c, null);
        object v = parse(new string[] { "x", "--oc", "n", "--oc-gpu", "NVIDIA GeForce RTX 3080", "--oc-core", "10" });
        Chk("OC shortcut: integrated graphics and other models never get it", esc(v, new object[] { ig, ia, ti })[0] == null && esc(v, new object[] { ig, ti, a })[0] == a, null);
        object s0 = parse(new string[] { "x", "--oc", "n", "--oc-core", "10" }); Chk("OC shortcut: without a card name, a dedicated one", esc(s0, new object[] { ig, ia, c })[0] == c, null);
    }
    static void V175Temp()
    {
        string cpu = "Processor - AMD Ryzen 7", nv = "Storage (HDD/SSD) - KINGSTON";
        System.Collections.IList l = Lista("Sn", STemp(cpu, "Core (Tctl/Tdie)", 70, -1), STemp(cpu, "CCD1 (Tdie)", 78, -1), STemp(cpu, "CPU Core #1 Distance to TjMax", 99, -1), STemp("Processor - Thermal zone (Windows/ACPI)", "Zone X", 99, -1), STemp("RAM - Kingston", "DIMM #0", 45, -1), STemp("RAM - Kingston", "Thermal Sensor Critical Limit", 95, -1), STemp("RAM - Kingston", "Temperature Sensor Resolution", 0.25f, -1),
            STemp(nv, "Composite Temperature", 60, 2), STemp(nv, "Temperature #2", 71, 2), STemp(nv, "Critical Temperature", 90, 2), STemp("Storage (HDD/SSD) - OTHER", "Temperature", 88, 0), STemp("Motherboard - MSI", "CPU", 97, -1));
        Chk("benchmark limit: every CPU sensor, the hottest one counts", Quente(Call("BenchTemps", "Cpu", l)) == "CCD1 (Tdie)/2", Quente(Call("BenchTemps", "Cpu", l)));
        Chk("benchmark limit: only the RAM stick temperature", Quente(Call("BenchTemps", "Ram", l)) == "Kingston, DIMM #0/1", Quente(Call("BenchTemps", "Ram", l)));
        Chk("benchmark limit: only the drive being tested", Quente(Call("BenchTemps", "Disco", l, new List<int>(new int[] { 2 }))) == "KINGSTON, Temperature #2/2" && Quente(Call("BenchTemps", "Disco", l, new List<int>())) == "-/0", Quente(Call("BenchTemps", "Disco", l, new List<int>(new int[] { 2 }))));
        System.Collections.IList z = Lista("Sn", STemp("Processor - Thermal zone (Windows/ACPI)", "Zone X", 55, -1), STemp(cpu, "Core (Tctl)", 0, -1));
        Chk("benchmark limit: Windows zone only when nothing else reads the CPU", Quente(Call("BenchTemps", "Cpu", z)) == "Zone X/1", null);
        System.Collections.IList tr = Lista("Sn", STemp(cpu, "Core (Tctl)", 95, -1), STemp(cpu, "Core (Tdie)", 68, -1));
        Chk("benchmark limit: shifted Tctl does not count", Quente(Call("BenchTemps", "Cpu", tr)) == "Core (Tdie)/1", null);
    }
    static void V175Ov()
    {
        string[][] c = {
            new string[] { "GPU Core Temp", ">100:GPU Core Temp =100" }, new string[] { "/n GPU", "-100 # >100:GPU =100" }, new string[] { "\\nGPU", "-100 # >100:GPU =100" }, new string[] { "/nGPU", "-100 # >100:GPU =100" },
            new string[] { "GPU /n", ">100:GPU # -100 =100" }, new string[] { "GPU/n", ">100:GPU # -100 =100" }, new string[] { "/n/n GPU", "-100 # -100 # >100:GPU =100" }, new string[] { "GPU /n Temp", "100:GPU # >100:Temp =100" },
            new string[] { "/s GPU", ">60:GPU =60" }, new string[] { "GPU /s temp", ">100:GPU  + 60:temp =60" }, new string[] { "GPU /s=80 temp /r x", ">100:GPU  + 80:temp  + 100:x =100" }, new string[] { "<S=50>a<S>b", ">50:a + 100:b =100" },
            new string[] { "/c=FF0000 GPU /r x", ">100:GPU |FF0000 + 100:x =100" }, new string[] { "<C=80FF0000>a<C>b", ">100:a|FF0000 + 100:b =100" }, new string[] { "/s=999 x", ">200:x =200" }, new string[] { "/s=40 /n /r GPU", "-40 # >100:GPU =100" },
            new string[] { "MB/s", ">100:MB/s =100" }, new string[] { "km/h R/W CPU/SSD CPU/north s/n", ">100:km/h R/W CPU/SSD CPU/north s/n =100" }, new string[] { "Disk MB /s", ">100:Disk MB /s =100" }, new string[] { "http://nvidia.com", ">100:http://nvidia.com =100" },
            new string[] { "//n //s", ">100:/n /s =100" }, new string[] { "/c=azul /s=x <b> <10 ms", ">100:/c=azul /s=x <b> <10 ms =100" }, new string[] { "/network", ">100:/network =100" } };
        foreach (string[] x in c) { string r = Ovt(x[0], 100); Chk("overlay text \"" + x[0] + "\"", r == x[1], r); }
        Chk("overlay text: size of the item multiplies", Ovt("GPU /s x", 50) == ">50:GPU  + 30:x =30", Ovt("GPU /s x", 50));
        bool ig = true; string bad = ""; foreach (string s in new string[] { "MB /s total", "/n x", "GPU/n", "a /c=FF0000 b", "CPU/nGPU", "C:\\new", "MB/s", "x" }) { string p = (string)Call("OvTexto", "Escapa", s); if (Ovt(p, 100) != ">100:" + s + " =100") { ig = false; bad += s + " -> " + Ovt(p, 100) + "; "; } }
        Chk("overlay: names saved by older versions stay as they are", ig, bad);
        // settings: blank lines, sizes and texts survive saving; .bto from an older version stays plain text
        Type ov = Ty("Overlay"), st = Ty("Settings"); BindingFlags bs = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        Func<string, string> gt = delegate(string k) { return (string)st.GetMethod("Get", bs).Invoke(null, new object[] { k, "" }); };
        List<string> it = (List<string>)ov.GetField("Items", bs).GetValue(null); it.Clear(); it.AddRange(new string[] { "@FPS", "@GAP1", "@TXT1", "@GAP2" });
        Dictionary<string, string> nm = (Dictionary<string, string>)ov.GetField("Names", bs).GetValue(null); nm["@TXT1"] = "/n GPU /s small"; ((Dictionary<string, int>)ov.GetField("Sizes", bs).GetValue(null))["@GAP2"] = 50;
        ov.GetMethod("Save", bs).Invoke(null, null); string novo = (string)ov.GetMethod("Export", bs).Invoke(null, null); ov.GetMethod("Load", bs).Invoke(null, null); it = (List<string>)ov.GetField("Items", bs).GetValue(null);
        Chk("overlay: blank lines and sizes are saved", string.Join(",", it.ToArray()) == "@FPS,@GAP1,@TXT1,@GAP2" && nm["@TXT1"] == "/n GPU /s small" && gt("ov.sizes") == "@GAP2~=~50", gt("ov.sizes") + " " + string.Join(",", it.ToArray()));
        System.Collections.IList rows = (System.Collections.IList)ov.GetMethod("Linhas", bs).Invoke(null, new object[] { true, 144, "DX12" });
        System.Text.StringBuilder sb = new System.Text.StringBuilder(); foreach (object r in rows) if (r.GetType().GetField("Tx").GetValue(r) != null) ov.GetMethod("RivaTx", bs).Invoke(null, new object[] { sb, r, System.Drawing.Color.White, System.Drawing.Color.Red });
        Chk("overlay: RivaTuner text", sb.ToString() == " \n \n<C=FFFFFF>GPU <C><S=-60><C=FFFFFF>small<C><S>\n<S=-50> <S>\n", sb.ToString().Replace("\n", "|"));
        // o menu de verdade grava o numero de comandos; um arquivo antigo nao tem "ov.cmd" nem "ov.sizes"
        string velho = ""; foreach (string l in novo.Split('\n')) if (!l.StartsWith("ov.cmd") && !l.StartsWith("ov.sizes") && !l.StartsWith("ov.items")) velho += l + "\n"; velho = velho.Replace("/n GPU /s small", "Net MB /s total") + "ov.items=@FPS~|~@TXT1\n";
        ov.GetMethod("Import", bs).Invoke(null, new object[] { velho }); string antigo = nm["@TXT1"]; int nsz = ((Dictionary<string, int>)ov.GetField("Sizes", bs).GetValue(null)).Count;
        Chk("overlay: .bto of an older version stays plain text", Ovt(antigo, 100) == ">100:Net MB /s total =100" && nsz == 0, antigo + " sizes=" + nsz);
        ov.GetMethod("Undo", bs).Invoke(null, null); Chk("overlay: undo brings the lines back", nm["@TXT1"] == "/n GPU /s small" && gt("ov.sizes") == "@GAP2~=~50", nm["@TXT1"]);
    }
    static void V175()
    {
        BindingFlags bf = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        // uninstaller: what another installed program still uses never comes checked
        object p = Cria("UProg", "Name", "Python 3.12.4 (64-bit)", "KeyFull", "HKCU\\K1"), p13 = Cria("UProg", "Name", "Python 3.13.1 (64-bit)", "KeyFull", "HKCU\\K2"), foo = Cria("UProg", "Name", "Foo Tool", "Loc", "C:\\Program Files\\Acme\\Foo");
        string pasta = (string)Ty("ULeft").GetField("Pasta", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null), reg = (string)Ty("ULeft").GetField("Registro", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null);
        FieldInfo sf = Ty("ULeft").GetField("Strong", bf);
        object l1 = Cria("ULeft", "Kind", pasta, "Target", "C:\\Users\\x\\AppData\\Local\\Programs\\Python", "Strong", true), l2 = Cria("ULeft", "Kind", reg, "Target", "HKCU\\SOFTWARE\\Python", "Strong", true), l3 = Cria("ULeft", "Kind", reg, "Target", "HKCU\\K1", "Strong", true);
        Call("UninstallPage", "Compartilhado", p, Lista("ULeft", l1, l2, l3), Lista("UProg", p13, foo));
        Chk("uninstaller: folder and key shared with another version are not checked", !(bool)sf.GetValue(l1) && !(bool)sf.GetValue(l2) && (bool)sf.GetValue(l3), null);
        object a1 = Cria("ULeft", "Kind", pasta, "Target", "C:\\Program Files\\Acme", "Strong", true), a2 = Cria("ULeft", "Kind", pasta, "Target", "C:\\Program Files\\Acme Bar", "Strong", true);
        Call("UninstallPage", "Compartilhado", Cria("UProg", "Name", "Acme", "Loc", "C:\\Program Files\\Acme", "KeyFull", "K3"), Lista("ULeft", a1, a2), Lista("UProg", foo));
        Chk("uninstaller: folder with another program inside is not checked", !(bool)sf.GetValue(a1) && (bool)sf.GetValue(a2), null);
        string d = Path.Combine(Path.GetTempPath(), "bt 175 " + System.Diagnostics.Process.GetCurrentProcess().Id); Directory.CreateDirectory(d); string ex = Path.Combine(d, "un inst.exe"); File.WriteAllText(ex, "x");
        Chk("uninstaller: command without quotes", (string)Call("UninstallPage", "Aspas", ex + " /S") == "\"" + ex + "\" /S" && (string)Call("UninstallPage", "Aspas", "\"" + ex + "\" /S") == "\"" + ex + "\" /S" && (string)Call("UninstallPage", "Aspas", "MsiExec.exe /X{1}") == "MsiExec.exe /X{1}", null);
        Directory.Delete(d, true);
        // BIOS: ASUS laptops
        Chk("BIOS: ASUS laptop version", Ver("220", "GA401IV.220") && !Ver("220", "GA401IV.320") && !Ver("F20", "F2") && Ver("7C56vAA", "A.A0"), null);
        // RAM: two controllers with the same channel letter
        object[] ar = { Lista("RamMod", Cria("RamMod", "Slot", "Controller0-ChannelA-DIMM0", "Type", "DDR4"), Cria("RamMod", "Slot", "Controller1-ChannelA-DIMM0", "Type", "DDR4")), false };
        object[] a3 = { Lista("RamMod", Cria("RamMod", "Slot", "Controller0-ChannelA-DIMM0", "Type", "LPDDR5"), Cria("RamMod", "Slot", "Controller1-ChannelA-DIMM0", "Type", "LPDDR5")), false };
        MethodInfo ch = Ty("RamInfo").GetMethod("Channels", BindingFlags.Static | BindingFlags.Public);
        Chk("RAM: Controller0/Controller1 = dual channel (LPDDR as before)", (int)ch.Invoke(null, ar) == 2 && (int)ch.Invoke(null, a3) == 1, null);
        // fan curve without a temperature that was never read keeps the board in control; the settings lines of the curve survive
        object cv = Call("FanCurve", "Load", "sn:Storage (HDD/SSD) - X~:~Temperature|3|2|6|30:20,85:100"); Chk("fan curve: saved sensor is kept", cv != null && ((string)cv.GetType().GetField("Src", bf).GetValue(cv)).StartsWith("sn:Storage"), null);
        Chk("GPU test: EXTREME stops climbing when the next step does not fit", (int)Call("Fibra", "Rampa", 1, 4, 240.0) == 1, null);
    }
    static bool Ver(string site, string inst) { return (bool)Call("FwScan", "SameVer", Cria("BiosFile", "Version", site), inst); }
    static void V174()
    {
        // RAM: the picture with the state of the chosen image, the red channel when there is an error, and each zone showing its real blocks
        BindingFlags bf = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic; Type rt = Ty("RamFx"); object ram = Activator.CreateInstance(rt, true); MethodInfo qd = rt.GetMethod("Quadro", bf);
        double[] q = Quadros((Bitmap)qd.Invoke(ram, new object[] { new string[] { "vvvyyw..", "vvyy.w..", "vvvvyyw.", "vyyw...." } }), 41, 15); double d = Dif(q, Convert.FromBase64String(Ram4), 60);   // the first and last rows of the chosen image have the frame and the strip of blocks
        Chk("RAM scene: same picture the user chose", d < 1, "average difference " + d.ToString("0.00") + " of 255");
        double[] e = Quadros((Bitmap)qd.Invoke(ram, new object[] { new string[] { "vvvyyw..", "vvyy.w..", "vveevyyw", "vyyw...." } }), 41, 15); double dr = 0, dg = 0; for (int i = 0; i < q.Length; i += 3) { dr += e[i] - q[i]; dg += e[i + 1] - q[i + 1]; }
        Chk("RAM scene: an error turns the module red", dr > 0 && dg < 0, "red " + (dr * 3 / q.Length).ToString("0.0") + ", green " + (dg * 3 / q.Length).ToString("0.0"));
        byte[] st = new byte[128]; bool[] bad = new bool[128]; for (int i = 0; i < 128; i++) st[i] = (byte)(i % 16 < 8 ? 3 : (i % 16 < 10 ? 2 : (i % 16 < 12 ? 1 : 0))); bad[2 * 16 + 1] = true; string z = "";
        for (int c = 0; c < 4; c++) { for (int k = 0; k < 8; k++) { double[] r = new double[4]; Call("RamFx", "Zona", st, bad, 16, c, k, r); z += r[3] > 0 ? "e" : r[2] > 0 ? "v" : r[1] > 0.5 ? "y" : r[0] > 0.5 ? "w" : "."; } z += " "; }
        Chk("RAM scene: each zone shows its real 64 MB blocks", z == "vvvvyw.. vvvvyw.. evvvyw.. vvvvyw.. ", z);
        // SSD: same picture, and the shadow and the light stay parked while the disc turns
        using (Bitmap b0 = Ssd(0, 0)) using (Bitmap b1 = Ssd(35, 0)) using (Bitmap b2 = Ssd(70, 0))
        {
            d = Dif(Quadros(b0, 24, 24), Convert.FromBase64String(Ssd9), 0); Chk("SSD scene: same picture the user chose", d < 2, "average difference " + d.ToString("0.00") + " of 255"); int tot = 0, mud = 0;
            for (int y = 0; y < 351; y++) for (int x = 0; x < 366; x++)
            {
                double r = Math.Sqrt((x - 184.5) * (x - 184.5) + (y - 175.5) * (y - 175.5)); if (r < 25 || r > 150) continue; tot++;
                Color a = b0.GetPixel(x, y), b = b1.GetPixel(x, y), c = b2.GetPixel(x, y); int[] v = { a.R + a.G + a.B, b.R + b.G + b.B, c.R + c.G + c.B }; Array.Sort(v); if (v[1] - v[0] > 24 && v[2] - v[1] > 24 || v[2] - v[0] > 60) mud++;
            }
            Chk("SSD scene: only the marks and the holes turn", mud > 0 && mud * 100.0 / tot < 12, (mud * 100.0 / tot).ToString("0.0") + "% of the disc");
        }
        // GPU: the Vulkan binaries were made from the current scene text; filaments and constants
        byte[] txt = (byte[])Call("Res", "Bytes", "Gpu.fibra.txt"), sha = (byte[])Call("Res", "Bytes", "Vulkan.fibra.sha"); string h; using (System.Security.Cryptography.SHA256 s = System.Security.Cryptography.SHA256.Create()) h = BitConverter.ToString(s.ComputeHash(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(txt).Replace("\r", "")))).Replace("-", "").ToLowerInvariant();
        Chk("GPU scene: Vulkan shaders match the scene text", sha != null && Encoding.ASCII.GetString(sha).Trim() == h, h.Substring(0, 12));
        float[] f = (float[])Call("Fibra", "Fios", 20000); bool un = f.Length == 160000; double top = -1; for (int i = 0; i < f.Length; i += 8) { double n = f[i] * f[i] + f[i + 1] * f[i + 1] + f[i + 2] * f[i + 2]; if (Math.Abs(n - 1) > 1e-4 || !(f[i + 3] >= 0 && f[i + 3] < 1 && f[i + 7] >= 0 && f[i + 7] < 1)) un = false; top = Math.Max(top, f[i + 2]); }
        Chk("GPU scene: filaments start on the sphere, outside the opening", un && top < 0.8192, "highest " + top.ToString("0.000"));
        float[] k1 = new float[28]; MethodInfo cs = null; foreach (MethodInfo mi in Ty("Fibra").GetMethods(BindingFlags.Static | BindingFlags.Public)) if (mi.Name == "Consts") cs = mi;
        cs.Invoke(null, new object[] { k1, 5f, 692, 468, 1e6, 0, 0f, 0f, 0f, 1f });
        Chk("GPU scene: numbers of the chosen picture (1 million)", Math.Abs(k1[12] - 0.001) < 1e-6 && Math.Abs(k1[13] - 1) < 1e-4 && Math.Abs(k1[17] - 1) < 1e-4 && Math.Abs(k1[18] - 1) < 1e-4, k1[12] + " " + k1[13] + " " + k1[17] + " " + k1[18]);
        Chk("GPU scene: quality by window size", (int)Call("Fibra", "Escala", 692, 468) == 4 && (int)Call("Fibra", "Escala", 1920, 1080) == 2 && (int)Call("Fibra", "Escala", 3840, 2160) == 1, null);
        Chk("GPU scene: a slow card starts small and goes back", (int)Call("Fibra", "Rampa", 1, 4, 100.0) == 2 && (int)Call("Fibra", "Rampa", 1, 4, 300.0) == 1 && (int)Call("Fibra", "Rampa", 4, 4, 1000.0) == 2, null);
    }

    // v1.71: folder walk that never leaves the folder, and other corrected calculations
    static void V171()
    {
        string dir = Path.Combine(Path.GetTempPath(), "bt-test-" + Guid.NewGuid().ToString("N")), inside = Path.Combine(dir, "in"), outside = Path.Combine(dir, "out"), lnk = Path.Combine(Path.Combine(inside, "a"), "link");
        try
        {
            Directory.CreateDirectory(Path.Combine(Path.Combine(inside, "a"), "b")); Directory.CreateDirectory(outside);
            File.WriteAllText(Path.Combine(outside, "keep.txt"), "x"); File.WriteAllText(Path.Combine(Path.Combine(Path.Combine(inside, "a"), "b"), "f.txt"), "x"); File.WriteAllText(Path.Combine(inside, "g.txt"), "x");
            bool win = Path.DirectorySeparatorChar == '\\';
            System.Diagnostics.ProcessStartInfo psi = win ? new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c mklink /J \"" + lnk + "\" \"" + outside + "\"") : new System.Diagnostics.ProcessStartInfo("ln", "-s \"" + outside + "\" \"" + lnk + "\"");
            psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.RedirectStandardOutput = true; using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(psi)) { p.StandardOutput.ReadToEnd(); p.WaitForExit(); }
            object w = Call("Arvore", "Ler", inside, null); Type wt = w.GetType();
            IList fs = (IList)wt.GetField("Files").GetValue(w), ds = (IList)wt.GetField("Dirs").GetValue(w), ls = (IList)wt.GetField("Links").GetValue(w); IList deep = (IList)wt.GetMethod("Fundo").Invoke(w, null);
            Chk("folder walk: does not enter a folder shortcut", Directory.Exists(lnk) && fs.Count == 2 && ds.Count == 2 && ls.Count == 1 && (string)ls[0] == lnk, fs.Count + " files, " + ds.Count + " folders, " + ls.Count + " shortcut");
            Chk("folder walk: deepest folders first", deep.Count == 3 && (string)deep[2] == Path.Combine(inside, "a"), null);
            Directory.Delete(lnk);
            Chk("deleting the shortcut keeps the files on the other side", !Directory.Exists(lnk) && File.Exists(Path.Combine(outside, "keep.txt")), null);
        }
        finally { try { Directory.Delete(dir, true); } catch (Exception) { } }

        IntPtr a0 = System.Runtime.InteropServices.Marshal.AllocHGlobal(1 << 20), b0 = System.Runtime.InteropServices.Marshal.AllocHGlobal(1 << 20);
        try
        {
            Call("Bench", "SsdRef", a0); Call("Bench", "SsdRef", b0); Func<bool> same = delegate { return (bool)Call("Bench", "SsdBlockOk", b0, a0); };
            bool eq = same(); byte old = System.Runtime.InteropServices.Marshal.ReadByte(b0, 777777); System.Runtime.InteropServices.Marshal.WriteByte(b0, 777777, (byte)(old ^ 1)); bool one = same(); System.Runtime.InteropServices.Marshal.WriteByte(b0, 777777, old);
            byte[] pg = new byte[4096]; System.Runtime.InteropServices.Marshal.Copy(a0, pg, 0, 4096); System.Runtime.InteropServices.Marshal.Copy(pg, 0, new IntPtr(b0.ToInt64() + 40 * 4096), 4096);
            Chk("SSD test: one wrong bit in 1 MB is found, a random 4K write is accepted", eq && !one && same(), null);
        }
        finally { System.Runtime.InteropServices.Marshal.FreeHGlobal(a0); System.Runtime.InteropServices.Marshal.FreeHGlobal(b0); }
        Chk("GPU test: driver crash recognized", (bool)Call("Bench", "IsLost", "Present failed (0x887A0005, device removed 0x887A0006)") && (bool)Call("Bench", "IsLost", "vkQueueSubmit failed (VkResult -4)") && !(bool)Call("Bench", "IsLost", "vkCreateInstance failed (VkResult -9)"), null);

        System.Globalization.CultureInfo ci = System.Threading.Thread.CurrentThread.CurrentCulture; string us, br;
        try { System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("en-US"); us = (string)Call("TimerRes", "Ms", (uint)5000); System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("pt-BR"); br = (string)Call("TimerRes", "Ms", (uint)156250); }
        finally { System.Threading.Thread.CurrentThread.CurrentCulture = ci; }
        Chk("timer names in the Windows number format", us == "0.5 ms" && br == "15,625 ms", us + " / " + br);
        List<string[]> ser = new List<string[]> { new string[] { "GeForce 10 Series", "101" }, new string[] { "GeForce 10 Series (Notebooks)", "102" } };
        foreach (Type t in A.GetTypes())
        {
            MethodInfo m = t.GetMethod("NvOrder", BindingFlags.Static | BindingFlags.NonPublic); if (m == null) continue;
            List<string[]> nb = (List<string[]>)m.Invoke(null, new object[] { ser, true }), dk = (List<string[]>)m.Invoke(null, new object[] { ser, false });
            Chk("NVIDIA driver: laptop series first on a laptop", nb[0][1] == "102" && dk[0][1] == "101" && nb.Count == 2 && dk.Count == 2, nb[0][0]);
        }
        object d = Activator.CreateInstance(Ty("DiskInfo"), true); Type at = Ty("DiskInfo").GetNestedType("Attr"); object x = Activator.CreateInstance(at);
        at.GetField("Id").SetValue(x, 187); at.GetField("Val").SetValue(x, 99); at.GetField("Raw").SetValue(x, 3L); IList smart = (IList)Ty("DiskInfo").GetField("Smart").GetValue(d); smart.Add(x);
        object[] jd = { false, false }; Ty("DiskInfo").GetMethod("Judge").Invoke(d, jd); bool w187 = (bool)jd[1]; at.GetField("Id").SetValue(x, 199); Ty("DiskInfo").GetMethod("Judge").Invoke(d, jd);
        Chk("disk health: uncorrectable errors count, cable errors only warn on their line", w187 && !(bool)jd[1] && (int)Ty("DiskInfo").GetMethod("RowWarns").Invoke(d, null) == 1, null);
        object pr = Activator.CreateInstance(Ty("AffPreset")); Ty("AffPreset").GetField("Boost").SetValue(pr, 0);
        Chk("affinity: a rule with only priority boost has a summary", (string)Call("AffStore", "Summary", pr) == "Priority boost off", (string)Call("AffStore", "Summary", pr));
        Chk("shortcut of a card that left the PC: message", ((string)Call("OcShortcut", "NotFound", "RTX 9")).Contains("RTX 9"), null);
    }

    // v1.70: list of applications and where the .exe of the ones without an installer is
    static void Aplicativos()
    {
        Array apps = (Array)Field("AppInstaller", "Apps"); string[] cats = (string[])Field("AppInstaller", "Cats");
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); string bad = ""; int links = 0;
        foreach (object a in apps)
        {
            Type t = a.GetType(); string n = (string)t.GetField("Name").GetValue(a), id = (string)t.GetField("Id").GetValue(a), rx = (string)t.GetField("Match").GetValue(a);
            if (!seen.Add("n:" + n)) bad += "repeated name " + n + "; ";
            if (!seen.Add("i:" + id)) bad += "repeated id " + id + "; ";
            if (Array.IndexOf(cats, (string)t.GetField("Cat").GetValue(a)) < 0) bad += "category of " + n + "; ";
            try { new System.Text.RegularExpressions.Regex(rx); } catch (Exception) { bad += "regex of " + n + "; "; }
            string[] l = (string[])t.GetField("Links").GetValue(a); if (l != null) foreach (string e in l) { links++; if (e.IndexOf(".exe|") < 1) bad += "shortcut of " + n + "; "; }
        }
        Chk("applications: names, ids, categories and detection", apps.Length >= 207 && cats.Length == 11 && links == 11 && bad.Length == 0, apps.Length + " applications " + bad);

        // v1.72: MultiSocial: address and SHA-256 of the installer in the answer from GitHub (the portable one and other repositories are ignored)
        string h1 = new string('a', 64), h2 = new string('b', 64), rel = "https://github.com/Buno-o/MultiSocial/releases/download/v1.13.0/";
        Func<string, string, string> asset = delegate(string u, string h) { return "{\"name\":\"x\",\"uploader\":{\"login\":\"y\"},\"size\":1," + (h == null ? "\"digest\":null," : "\"digest\":\"sha256:" + h + "\",") + "\"download_count\":0,\"browser_download_url\":\"" + u + "\"}"; };
        Func<string, string[]> ms = delegate(string j) { object[] ar = new object[] { j, null }; string u = (string)M("AppInstaller", "MsAsset", 2).Invoke(null, ar); return new string[] { u, (string)ar[1] }; };
        string[] g1 = ms("{\"assets\":[" + asset(rel + "MultiSocial-Portable.exe", h1) + "," + asset(rel + "MultiSocial-Setup.exe", h2) + "]}");
        Chk("MultiSocial: right installer and its SHA-256", g1[0] == rel + "MultiSocial-Setup.exe" && g1[1] == h2, g1[0]);
        Chk("MultiSocial: without SHA-256 or from another address, nothing", ms("{\"assets\":[" + asset(rel + "MultiSocial-Portable.exe", h1) + "," + asset(rel + "MultiSocial-Setup.exe", null) + "]}")[0] == null && ms("{\"assets\":[" + asset("https://github.com/other/MultiSocial/releases/download/v9/MultiSocial-Setup.exe", h1) + "]}")[0] == null, null);

        string dir = Path.Combine(Path.GetTempPath(), "bt-test-" + Guid.NewGuid().ToString("N")), sfx = "_Microsoft.Winget.Source_8wekyb3d8bbwe";
        FieldInfo roots = Ty("AppLinks").GetField("Roots"); object old = roots.GetValue(null);
        try
        {
            roots.SetValue(null, (Func<string[]>)delegate { return new string[] { Path.Combine(dir, "pf"), Path.Combine(dir, "user") }; });
            Func<string, string> mk = delegate(string f) { f = Path.Combine(dir, f.Replace('/', Path.DirectorySeparatorChar)); Directory.CreateDirectory(Path.GetDirectoryName(f)); File.WriteAllText(f, "x"); return f; };
            string p95 = mk("pf/mersenne.prime95" + sfx + "/prime95.exe");
            mk("user/Genymobile.scrcpy" + sfx + "/scrcpy-win64-v3.3.4/scrcpy.exe"); string sc = mk("user/Genymobile.scrcpy" + sfx + "/scrcpy-win64-v3.10/scrcpy.exe");
            mk("pf/CGSecurity.TestDisk" + sfx + "/testdisk-7.3-WIP/photorec_win.exe"); string pr = mk("pf/CGSecurity.TestDisk" + sfx + "/testdisk-7.3-WIP/qphotorec_win.exe");
            string gd = mk("pf/GodotEngine.GodotEngine" + sfx + "/Godot_v4.8-stable_win64.exe"); mk("pf/GodotEngine.GodotEngine" + sfx + "/Godot_v4.8-stable_win64_console.exe"); mk("pf/GodotEngine.GodotEngine.Mono" + sfx + "/Godot_v9.0-stable_mono_win64.exe");
            Func<string, string, string> find = delegate(string id, string pat) { return (string)Call("AppLinks", "Find", id, pat); };
            Chk("program found in the 4 kinds of folder", find("mersenne.prime95", "prime95.exe") == p95 && find("CGSecurity.TestDisk", "qphotorec_win.exe") == pr && find("GodotEngine.GodotEngine", "Godot_v*.exe") == gd, find("GodotEngine.GodotEngine", "Godot_v*.exe"));
            Chk("two versions: the newest one", find("Genymobile.scrcpy", "scrcpy.exe") == sc, find("Genymobile.scrcpy", "scrcpy.exe"));
            Chk("package not installed: nothing", find("Rufus.Rufus", "rufus*.exe") == null, null);
            // v1.71: the six older applications that winget only unpacks (file names from the official manifests)
            string[][] six = { new string[] { "OCBase.OCCT.Personal", "OCCT.exe", "" }, new string[] { "Maxon.CinebenchR23", "Cinebench.exe", "" }, new string[] { "Rufus.Rufus", "rufus.exe", "" },
                new string[] { "Ventoy.Ventoy", "ventoy-1.1.18/Ventoy2Disk.exe", "ventoy-1.1.18/altexe/Ventoy2Disk_X64.exe" }, new string[] { "Microsoft.Sysinternals.ProcessExplorer", "procexp64.exe", "procexp64a.exe" },
                new string[] { "Microsoft.Sysinternals.Autoruns", "Autoruns64.exe", "autorunsc64.exe" } };
            string miss = "";
            foreach (string[] s in six)
            {
                string want = mk((s[0].StartsWith("Rufus") ? "user/" : "pf/") + s[0] + sfx + "/" + s[1]); if (s[2].Length > 0) mk("pf/" + s[0] + sfx + "/" + s[2]);   // Rufus: installed before, in the account folder
                string pat = null; foreach (object a in apps) if ((string)a.GetType().GetField("Id").GetValue(a) == s[0]) { string[] l = (string[])a.GetType().GetField("Links").GetValue(a); if (l != null) pat = l[0].Substring(0, l[0].IndexOf('|')); }
                if (pat == null || find(s[0], pat) != want) miss += s[0] + " ";
            }
            Chk("OCCT, Cinebench R23, Rufus, Ventoy, Process Explorer, Autoruns: right program", miss.Length == 0, miss);
        }
        finally { roots.SetValue(null, old); try { Directory.Delete(dir, true); } catch (Exception) { } }
    }
}
