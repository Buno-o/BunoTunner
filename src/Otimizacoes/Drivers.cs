// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Atualizacao de drivers
// =====================================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Management;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Net;
using Microsoft.Win32;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using LHM = LibreHardwareMonitor.Hardware;
using Th = System.Threading;

namespace BunoTunner
{
    // ------------------------------------------------------------------
    //  Atualizacao de drivers: inventario (WMI) + Windows Update Agent (COM) com verificacao de assinatura e hash SHA-256
    // ------------------------------------------------------------------
    // ------------------------------------------------------------------
    //  Catalogo do Microsoft Update (catalog.update.microsoft.com): drivers de TODOS os dispositivos do PC
    //  (rede, USB, webcam, audio, chipset, GPUs e CPUs chinesas...) procurados pelo ID de hardware de cada um.
    //  So instala se: hash SHA-1 do arquivo = o informado pelo catalogo, assinatura digital da Microsoft valida,
    //  o .inf do pacote cita o ID do dispositivo, a versao e mais nova e (se o dispositivo ja tem driver) o fabricante e o mesmo.
    // ------------------------------------------------------------------
    static class MuCatalog
    {
        public class Dev
        {
            public string Name = "", Id = "", Query = "", Cls = "", CurVer = "", CurProv = ""; public int Err, Same = 1; public DateTime CurDate = DateTime.MinValue;
            // driver generico que vem com o Windows (ex.: placa de rede com driver de 2015): pode trocar pelo do fabricante
            public bool Inbox { get { return CurProv.Length == 0 || CurProv.IndexOf("Microsoft", StringComparison.OrdinalIgnoreCase) >= 0; } }
        }
        public class Cand { public Dev D; public string Guid = "", Title = "", Products = "", Version = "", Date = "", Url = "", Digest = ""; public long Size; public DateTime When = DateTime.MinValue; }

        const string Base = "https://www.catalog.update.microsoft.com/";
        static string Get(string url, string post, int ms)
        {
            try { return Get1(url, post, ms); }
            catch (WebException ex)
            {
                Net.Close(ex);   // v1.59
                if (NetDown(ex)) WaitNet(120); else Th.Thread.Sleep(800);
                return Get1(url, post, ms);   // 1 nova tentativa
            }
        }

        // erro de rede "caiu" (DNS/conexao): acontece logo depois de instalar driver de rede, chipset ou PCIe, que reinicia o adaptador
        static bool NetDown(WebException ex)
        {
            return ex.Status == WebExceptionStatus.NameResolutionFailure || ex.Status == WebExceptionStatus.ConnectFailure ||
                   ex.Status == WebExceptionStatus.ConnectionClosed || ex.Status == WebExceptionStatus.ReceiveFailure || ex.Status == WebExceptionStatus.KeepAliveFailure || ex.Status == WebExceptionStatus.Timeout;
        }
        // espera a internet voltar (ate 'sec' segundos). true = voltou
        public static bool WaitNet(int sec)
        {
            DateTime end = DateTime.UtcNow.AddSeconds(sec);
            while (true)
            {
                try { if (Dns.GetHostAddresses("www.catalog.update.microsoft.com").Length > 0) return true; } catch (Exception) { }
                if (DateTime.UtcNow > end) return false;
                Th.Thread.Sleep(3000);
            }
        }

        // download grande com progresso, continuacao de onde parou (Range) e espera a rede voltar se cair. Erro = excecao
        public static void Download(string url, string file, Action<string> log)
        {
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch (Exception) { }
            long total = -1; int tries = 0; DateTime lastLog = DateTime.UtcNow; int lastPct = -1;
            DateTime t0 = DateTime.UtcNow; long startBytes = File.Exists(file) ? new FileInfo(file).Length : 0;
            while (true)
            {
                long have = File.Exists(file) ? new FileInfo(file).Length : 0;
                try
                {
                    HttpWebRequest rq = (HttpWebRequest)WebRequest.Create(url);
                    rq.UserAgent = "BunoTunner"; rq.Timeout = 30000; rq.ReadWriteTimeout = 60000;   // 60 s sem receber nada = conexao travada
                    if (have > 0) rq.AddRange(have);
                    using (HttpWebResponse rs = (HttpWebResponse)rq.GetResponse())
                    {
                        bool partial = rs.StatusCode == HttpStatusCode.PartialContent;
                        if (have > 0 && !partial) have = 0;   // servidor nao continua: recomeca
                        if (rs.ContentLength >= 0) total = have + rs.ContentLength;
                        using (Stream src = rs.GetResponseStream())
                        using (FileStream dst = new FileStream(file, have > 0 ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 20))
                        {
                            byte[] buf = new byte[1 << 20]; int n;
                            while ((n = src.Read(buf, 0, buf.Length)) > 0)
                            {
                                dst.Write(buf, 0, n); have += n;
                                if (log == null || total <= 0) continue;
                                int pct = (int)(have * 100 / total);
                                if ((pct / 10 != lastPct / 10 && pct < 100) || (DateTime.UtcNow - lastLog).TotalSeconds >= 30)
                                {
                                    double sec = Math.Max(1, (DateTime.UtcNow - t0).TotalSeconds), bps = (have - startBytes) / sec;
                                    string eta = bps > 0 ? ", about " + Math.Max(1, (int)Math.Ceiling((total - have) / bps / 60)) + " min left" : "";
                                    log("      " + pct + "%  (" + (have / 1048576) + " of " + (total / 1048576) + " MB, " + (bps * 8 / 1e6).ToString("0.0") + " Mbps" + eta + ")");
                                    lastPct = pct; lastLog = DateTime.UtcNow;
                                }
                            }
                        }
                    }
                    if (total > 0 && have < total) throw new WebException("incomplete download", WebExceptionStatus.ReceiveFailure);
                    return;
                }
                catch (WebException ex)
                {
                    HttpWebResponse er = ex.Response as HttpWebResponse;
                    if (er != null && (int)er.StatusCode == 416) { try { File.Delete(file); } catch (Exception) { } }   // pedaco invalido: recomeca
                    Net.Close(ex);   // v1.59: fecha a resposta de erro antes de tentar de novo (prendia a conexao)
                    if (++tries > 5) throw;
                    if (log != null) log("      connection dropped (" + ex.Message + "); trying to continue from where it stopped...");
                    if (!WaitNet(180)) throw;
                }
                catch (IOException)
                {
                    if (++tries > 5) throw;
                    if (log != null) log("      connection interrupted; trying to continue from where it stopped...");
                    if (!WaitNet(180)) throw;
                }
            }
        }
        static string Get1(string url, string post, int ms)
        {
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; if (ServicePointManager.DefaultConnectionLimit < 8) ServicePointManager.DefaultConnectionLimit = 8; } catch (Exception) { }
            HttpWebRequest rq = (HttpWebRequest)WebRequest.Create(url);
            rq.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) BunoTunner"; rq.Timeout = ms; rq.ReadWriteTimeout = ms; rq.KeepAlive = true;
            rq.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            if (post != null)
            {
                rq.Method = "POST"; rq.ContentType = "application/x-www-form-urlencoded";
                byte[] b = Encoding.UTF8.GetBytes(post); rq.ContentLength = b.Length;
                using (Stream st = rq.GetRequestStream()) st.Write(b, 0, b.Length);
            }
            using (HttpWebResponse rs = (HttpWebResponse)rq.GetResponse())
            using (StreamReader sr = new StreamReader(rs.GetResponseStream(), Encoding.UTF8)) return sr.ReadToEnd();
        }
        static string Txt(string html) { return WebUtility.HtmlDecode(Regex.Replace(html ?? "", "<[^>]+>", " ")).Replace(" ", " ").Trim().Replace("\r", "").Replace("\n", " ").Trim(); }

        public static Version Ver(string v)
        {
            Match m = Regex.Match(v ?? "", @"\d+(\.\d+){0,3}");
            if (!m.Success) return new Version(0, 0);
            string[] p = m.Value.Split('.'); int[] n = new int[4];
            for (int i = 0; i < 4; i++) { long x = 0; if (i < p.Length) long.TryParse(p[i], out x); n[i] = (int)Math.Min(int.MaxValue, x); }
            return new Version(n[0], n[1], n[2], n[3]);
        }

        // ID usado na busca: o mais generico que ainda identifica o chip (sem SUBSYS/REV)
        static string QueryId(string[] hw)
        {
            if (hw == null || hw.Length == 0) return "";
            string best = "";
            foreach (string h0 in hw)
            {
                string h = (h0 ?? "").Trim(); if (h.Length == 0) continue;
                string u = h.ToUpperInvariant();
                if (u.StartsWith("PCI\\")) { Match m = Regex.Match(u, @"^PCI\\VEN_[0-9A-F]{4}&DEV_[0-9A-F]{4}"); if (m.Success) return m.Value; }
                if (u.StartsWith("USB\\") || u.StartsWith("HID\\") || u.StartsWith("BTHENUM\\") || u.StartsWith("BTHLE\\"))
                { Match m = Regex.Match(u, @"VID_[0-9A-F]{4}&PID_[0-9A-F]{4}"); if (m.Success) return u.Substring(0, u.IndexOf('\\') + 1) + m.Value; }
                if (u.StartsWith("HDAUDIO\\")) { Match m = Regex.Match(u, @"^HDAUDIO\\FUNC_[0-9A-F]{2}&VEN_[0-9A-F]{4}&DEV_[0-9A-F]{4}"); if (m.Success) return m.Value; }
                if (u.StartsWith("ACPI\\") && u.IndexOf('&') < 0 && u.Length > 7) return u;
                if (best.Length == 0) best = u;
            }
            return best;
        }

        static readonly string[] SkipEnum = { "ROOT\\", "SWD\\", "SW\\", "STORAGE\\", "UMB\\", "DISPLAY\\", "MONITOR\\", "HTREE\\", "SCSI\\", "USBSTOR\\", "WPDBUSENUM\\", "TS_USB" };

        // todos os dispositivos fisicos do PC (os com problema primeiro)
        public static List<Dev> Devices(Action<string> log)
        {
            Dictionary<string, string[]> drv = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (ManagementObjectSearcher q = new ManagementObjectSearcher("SELECT DeviceID, DriverVersion, DriverProviderName, DriverDate FROM Win32_PnPSignedDriver"))
                    foreach (ManagementObject o in Wmi.Each(q)) using (o) { string id = Convert.ToString(o["DeviceID"]); if (!string.IsNullOrEmpty(id)) drv[id] = new string[] { Convert.ToString(o["DriverVersion"]) ?? "", Convert.ToString(o["DriverProviderName"]) ?? "", Convert.ToString(o["DriverDate"]) ?? "" }; }
            }
            catch (Exception ex) { log("  (list of installed drivers failed: " + ex.Message + ")"); }
            List<Dev> l = new List<Dev>(); Dictionary<string, Dev> byChip = new Dictionary<string, Dev>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (ManagementObjectSearcher q = new ManagementObjectSearcher("SELECT Name, DeviceID, HardwareID, ConfigManagerErrorCode, PNPClass FROM Win32_PnPEntity"))
                    foreach (ManagementObject o in Wmi.Each(q))
                        using (o)
                        {
                            string id = Convert.ToString(o["DeviceID"]) ?? ""; string uid = id.ToUpperInvariant();
                            bool skip = false; foreach (string sk in SkipEnum) if (uid.StartsWith(sk)) skip = true;
                            if (skip) continue;
                            Dev d = new Dev(); d.Id = id; d.Name = Convert.ToString(o["Name"]) ?? id; d.Cls = Convert.ToString(o["PNPClass"]) ?? "";
                            try { d.Err = Convert.ToInt32(o["ConfigManagerErrorCode"]); } catch (Exception) { }
                            d.Query = QueryId(o["HardwareID"] as string[]);
                            if (d.Query.Length < 6) continue;
                            // GPU NVIDIA / AMD / Intel: ficam com o site da fabricante e o Windows Update (pacotes de varios GB)
                            if (d.Cls == "Display" && Regex.IsMatch(d.Query, @"VEN_(10DE|1002|8086)")) continue;
                            string[] dv;
                            if (drv.TryGetValue(id, out dv))
                            {
                                d.CurVer = dv[0]; d.CurProv = dv[1];
                                if (dv[2].Length >= 8) { DateTime dt; if (DateTime.TryParseExact(dv[2].Substring(0, 8), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt)) d.CurDate = dt; }
                            }
                            // um chip = uma consulta (varias portas USB do mesmo controlador, por exemplo); fica o mais desatualizado
                            Dev o2;
                            if (byChip.TryGetValue(d.Query, out o2))
                            {
                                o2.Same++;
                                if (d.Err != 0 && o2.Err == 0 || Ver(d.CurVer) < Ver(o2.CurVer)) { d.Same = o2.Same; l[l.IndexOf(o2)] = d; byChip[d.Query] = d; }
                                continue;
                            }
                            byChip[d.Query] = d; l.Add(d);
                        }
            }
            catch (Exception ex) { log("  (device list failed: " + ex.Message + ")"); }
            l.Sort(delegate(Dev a, Dev b) { int pa = a.Err != 0 ? 0 : 1, pb = b.Err != 0 ? 0 : 1; return pa != pb ? pa.CompareTo(pb) : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
            return l;
        }

        static bool OsOk(string title, string products)
        {
            string t = (title + " " + products).ToUpperInvariant();
            bool arm = string.Equals(Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE"), "ARM64", StringComparison.OrdinalIgnoreCase) || string.Equals(Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432"), "ARM64", StringComparison.OrdinalIgnoreCase);
            if (!arm && t.Contains("ARM64") && !t.Contains("X64") && !t.Contains("AMD64")) return false;
            if (arm && !t.Contains("ARM64")) return false;
            if (!Environment.Is64BitOperatingSystem && t.Contains("X64") && !t.Contains("X86")) return false;
            bool modern = t.Contains("WINDOWS 10") || t.Contains("WINDOWS 11");
            return modern;
        }

        // ---- cache de 24 h das buscas (linhas ja lidas da tabela: guid, titulo, produtos, classe, data, versao, tamanho) ----
        static Dictionary<string, KeyValuePair<DateTime, List<string[]>>> cache;
        static readonly object ck = new object();
        static string CachePath { get { string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BunoTunner"); Directory.CreateDirectory(d); return Path.Combine(d, "catalog_cache.txt"); } }
        static void LoadCache()
        {
            if (cache != null) return;
            cache = new Dictionary<string, KeyValuePair<DateTime, List<string[]>>>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(CachePath)) return;
                foreach (string ln in File.ReadAllLines(CachePath, Encoding.UTF8))
                {
                    string[] a = ln.Split('\t'); if (a.Length < 2) continue;
                    long tk; if (!long.TryParse(a[1], out tk)) continue;
                    DateTime when = new DateTime(tk, DateTimeKind.Utc); if ((DateTime.UtcNow - when).TotalHours > 24) continue;
                    List<string[]> rows = new List<string[]>();
                    if (a.Length > 2 && a[2].Length > 0) foreach (string r in a[2].Split('\u001E')) { string[] f = r.Split('\u001F'); if (f.Length >= 7) rows.Add(f); }
                    cache[a[0]] = new KeyValuePair<DateTime, List<string[]>>(when, rows);
                }
            }
            catch (Exception) { }
        }
        public static void SaveCache()
        {
            lock (ck)
            {
                if (cache == null) return;
                try
                {
                    List<string> l = new List<string>();
                    foreach (KeyValuePair<string, KeyValuePair<DateTime, List<string[]>>> e in cache)
                    {
                        if ((DateTime.UtcNow - e.Value.Key).TotalHours > 24) continue;
                        List<string> rs = new List<string>(); foreach (string[] r in e.Value.Value) rs.Add(string.Join("\u001F", r));
                        l.Add(e.Key + "\t" + e.Value.Key.Ticks + "\t" + string.Join("\u001E", rs.ToArray()));
                    }
                    File.WriteAllLines(CachePath, l.ToArray(), Encoding.UTF8);
                }
                catch (Exception) { }
            }
        }
        public static bool Cached(string q) { lock (ck) { LoadCache(); return cache.ContainsKey(q); } }

        static List<string[]> Rows(string q, out string err)
        {
            err = null;
            lock (ck) { LoadCache(); KeyValuePair<DateTime, List<string[]>> hit; if (cache.TryGetValue(q, out hit)) return hit.Value; }
            string html;
            try { html = Get(Base + "Search.aspx?q=" + Uri.EscapeDataString(q), null, 15000); }
            catch (Exception ex) { err = ex.Message; return null; }
            List<string[]> rows = new List<string[]>();
            int ti = html.IndexOf("ctl00_catalogBody_updateMatches", StringComparison.Ordinal);
            if (ti >= 0)
            {
                int te = html.IndexOf("</table>", ti, StringComparison.Ordinal); if (te < 0) te = html.Length;
                string table = html.Substring(ti, te - ti);
                foreach (Match row in Regex.Matches(table, "<tr[^>]*>(.*?)</tr>", RegexOptions.Singleline))
                {
                    MatchCollection cells = Regex.Matches(row.Groups[1].Value, "<td[^>]*>(.*?)</td>", RegexOptions.Singleline);
                    if (cells.Count < 8) continue;
                    Match gid = Regex.Match(cells[7].Groups[1].Value, "id=\"([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})\"");
                    if (!gid.Success) continue;
                    MatchCollection sp = Regex.Matches(cells[6].Groups[1].Value, "<span[^>]*>(.*?)</span>", RegexOptions.Singleline);
                    string size = sp.Count >= 2 ? Txt(sp[1].Groups[1].Value) : "0";
                    rows.Add(new string[] { gid.Groups[1].Value, Txt(cells[1].Groups[1].Value), Txt(cells[2].Groups[1].Value), Txt(cells[3].Groups[1].Value), Txt(cells[4].Groups[1].Value), Txt(cells[5].Groups[1].Value), size });
                }
            }
            else if (html.IndexOf("ctl00_catalogBody_noResultText", StringComparison.Ordinal) < 0) { err = "unexpected response from the catalog"; return null; }
            lock (ck) cache[q] = new KeyValuePair<DateTime, List<string[]>>(DateTime.UtcNow, rows);
            return rows;
        }

        // procura no catalogo e devolve o pacote mais novo que serve (ou null)
        public static Cand Find(Dev d, out string err)
        {
            List<string[]> rows = Rows(d.Query, out err);
            if (rows == null) return null;
            Cand best = null; Version bv = null; Version cur = Ver(d.CurVer);
            foreach (string[] r in rows)
            {
                Cand c = new Cand(); c.D = d; c.Guid = r[0];
                c.Title = r[1]; c.Products = r[2];
                string cls = r[3]; c.Date = r[4]; c.Version = r[5];
                long.TryParse(r[6], out c.Size);
                DateTime w; if (DateTime.TryParse(c.Date, CultureInfo.GetCultureInfo("en-US"), DateTimeStyles.None, out w)) c.When = w;
                if (cls.IndexOf("Driver", StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (!OsOk(c.Title, c.Products)) continue;
                if (c.Size > 1536L * 1048576L) continue;
                Version v = Ver(c.Version);
                if (v.Major == 0 && v.Minor == 0) { MatchCollection tv = Regex.Matches(c.Title, @"\d+\.\d+(\.\d+){0,2}"); if (tv.Count > 0) { v = Ver(tv[tv.Count - 1].Value); c.Version = tv[tv.Count - 1].Value; } }
                if (d.Inbox && d.Err == 0)
                {
                    // driver generico do Windows: as versoes nao se comparam com as do fabricante; vale a data (mais novo que o instalado)
                    if (d.CurDate != DateTime.MinValue && c.When != DateTime.MinValue && c.When <= d.CurDate) continue;
                    if (best == null || c.When > best.When || (c.When == best.When && v > bv)) { best = c; bv = v; }
                    continue;
                }
                if (d.CurVer.Length > 0 && v <= cur) continue;          // so mais novo que o instalado
                if (bv == null || v > bv) { best = c; bv = v; }
            }
            return best;
        }

        // pega a URL e o hash (SHA-1 em base64) do arquivo pelo dialogo de download do catalogo
        public static bool Links(Cand c, out string err)
        {
            err = null;
            if (!string.IsNullOrEmpty(c.Url)) return true;   // ja resolvido antes
            try
            {
                string json = "[{\"size\":0,\"languages\":\"\",\"uidInfo\":\"" + c.Guid + "\",\"updateID\":\"" + c.Guid + "\"}]";
                string r = Get(Base + "DownloadDialog.aspx", "updateIDs=" + Uri.EscapeDataString(json), 30000).Replace("www.download.windowsupdate", "download.windowsupdate");
                Match u = Regex.Match(r, @"downloadInformation\[0\]\.files\[0\]\.url\s*=\s*'([^']*)'");
                Match g = Regex.Match(r, @"downloadInformation\[0\]\.files\[0\]\.digest\s*=\s*'([^']*)'");
                if (!u.Success) { err = NoLink; return false; }
                c.Url = u.Groups[1].Value; c.Digest = g.Success ? g.Groups[1].Value : "";
                if (!c.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && !c.Url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) { err = "invalid link"; return false; }
                Uri h = new Uri(c.Url);
                if (!(h.Host.EndsWith(".windowsupdate.com", StringComparison.OrdinalIgnoreCase) || h.Host.EndsWith(".microsoft.com", StringComparison.OrdinalIgnoreCase))) { err = "link outside Microsoft's servers"; return false; }
                if (c.Url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) c.Url = "https://" + c.Url.Substring(7);
                return true;
            }
            catch (Exception ex) { err = ex.Message; return false; }
        }

        static string Sys(string exe) { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.Is64BitProcess || !Environment.Is64BitOperatingSystem ? "System32" : "Sysnative", exe); }

        static string Ini(string[] lines, string section, string key)
        {
            bool inS = false;
            foreach (string l0 in lines)
            {
                string l = l0.Trim(); int sc = l.IndexOf(';'); if (sc >= 0) l = l.Substring(0, sc).Trim();
                if (l.StartsWith("[")) { inS = l.Equals("[" + section + "]", StringComparison.OrdinalIgnoreCase); continue; }
                if (!inS) continue;
                int eq = l.IndexOf('='); if (eq < 0) continue;
                if (l.Substring(0, eq).Trim().Equals(key, StringComparison.OrdinalIgnoreCase)) return l.Substring(eq + 1).Trim().Trim('"');
            }
            return "";
        }

        // pacotes do catalogo que ja foram baixados e recusados por um motivo que nao muda (nao cita o ID, outro fabricante,
        // nao e mais novo, o Windows prefere o atual, sem link): nao aparecem de novo para o mesmo dispositivo
        static string RefKey(Cand c) { return (c.D.Query + "|" + c.Guid).Replace(";", ""); }
        public static bool Refused(Cand c)
        {
            string v = Settings.Get("drv.recusados", "");
            return v.Length > 0 && (";" + v + ";").IndexOf(";" + RefKey(c) + ";", StringComparison.OrdinalIgnoreCase) >= 0;
        }
        static void Refuse(Cand c)
        {
            if (Refused(c)) return;
            List<string> l = new List<string>(Settings.Get("drv.recusados", "").Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries));
            l.Add(RefKey(c));
            while (l.Count > 300) l.RemoveAt(0);
            Settings.Set("drv.recusados", string.Join(";", l.ToArray()));
        }

        // comeco do resultado: motivos que nao mudam (o pacote nao aparece de novo para o dispositivo) e os que contam como falha
        const string SkId = "skipped (the package does not mention the ID ", SkProv = "skipped (driver from a different manufacturer: installed \"", SkDate = "skipped (the package driver, dated ",
                     SkVer = "skipped (the package version ", NoLink = "the catalog did not give the link", SkLink = "skipped (" + NoLink, SkKept = "added, but Windows kept the current driver (considered better)";
        public const string RFail = "FAILED", RBlock = "BLOCKED";
        // baixa, confere e instala. Devolve a linha do resultado.
        public static string Install(Cand c, Action<string> log, out bool ok, out bool reboot)
        {
            string r = Install1(c, log, out ok, out reboot);
            foreach (string m in new string[] { SkId, SkProv, SkDate, SkVer, SkLink, SkKept }) if (r.StartsWith(m)) { Refuse(c); break; }
            return r;
        }
        static string Install1(Cand c, Action<string> log, out bool ok, out bool reboot)
        {
            ok = false; reboot = false;
            string err;
            if (!Links(c, out err)) return "skipped (" + err + ")";
            string dir = Path.Combine(Path.GetTempPath(), "BunoTunner_cat_" + c.Guid.Substring(0, 8));
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (Exception) { }
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, Path.GetFileName(new Uri(c.Url).AbsolutePath));
            try
            {
                try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch (Exception) { }
                Download(c.Url, file, null);

                // 1) hash SHA-1: tem que bater com o do catalogo (e com o que vem no nome do arquivo)
                string sha1; byte[] hb;
                using (System.Security.Cryptography.SHA1 sh = System.Security.Cryptography.SHA1.Create()) using (FileStream fs = File.OpenRead(file)) hb = sh.ComputeHash(fs);
                sha1 = BitConverter.ToString(hb).Replace("-", "").ToLowerInvariant();
                string b64 = Convert.ToBase64String(hb);
                Match nm = Regex.Match(Path.GetFileName(file), "_([0-9a-fA-F]{40})\\.", RegexOptions.IgnoreCase);
                bool digestOk = c.Digest.Length > 0 && c.Digest == b64, nameOk = nm.Success && nm.Groups[1].Value.ToLowerInvariant() == sha1;
                if (!digestOk && !nameOk) return RBlock + ": SHA-1 hash differs from the one given by the catalog";
                if ((c.Digest.Length > 0 && !digestOk) || (nm.Success && !nameOk)) return RBlock + ": SHA-1 hash does not match";

                // 2) assinatura digital do pacote (tem que ser valida e da Microsoft)
                int pc;
                string sig = Proc.Run("powershell.exe", "-NoProfile -NonInteractive -Command \"$s=Get-AuthenticodeSignature -LiteralPath '" + file.Replace("'", "''") + "'; $s.Status.ToString()+'|'+$s.SignerCertificate.Subject\"", 120000, out pc).Trim();
                if (!sig.StartsWith("Valid|") || sig.IndexOf("Microsoft", StringComparison.OrdinalIgnoreCase) < 0) return RBlock + ": invalid package signature (" + (sig.Length > 80 ? sig.Substring(0, 80) : sig) + ")";

                // 3) extrai e procura o .inf que cita o ID deste dispositivo
                string ex = Path.Combine(dir, "x"); Directory.CreateDirectory(ex);
                Proc.Run(Sys("expand.exe"), "-F:* \"" + file + "\" \"" + ex + "\"", 300000, out pc);
                string inf = null, infVer = "", infProv = ""; DateTime infDate = DateTime.MinValue;
                foreach (string f in Directory.GetFiles(ex, "*.inf", SearchOption.AllDirectories))
                {
                    string txt; using (StreamReader sr = new StreamReader(f, Encoding.Default, true)) txt = sr.ReadToEnd();
                    if (txt.IndexOf(c.D.Query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    string[] lines = txt.Split('\n');
                    string dv = Ini(lines, "Version", "DriverVer"); int cm = dv.IndexOf(','); infVer = cm >= 0 ? dv.Substring(cm + 1).Trim() : dv;
                    DateTime idt; if (DateTime.TryParseExact((cm >= 0 ? dv.Substring(0, cm) : dv).Trim(), new string[] { "MM/dd/yyyy", "M/d/yyyy" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out idt)) infDate = idt;
                    infProv = Ini(lines, "Version", "Provider");
                    if (infProv.StartsWith("%") && infProv.EndsWith("%")) infProv = Ini(lines, "Strings", infProv.Trim('%'));
                    inf = f; break;
                }
                if (inf == null) return SkId + c.D.Query + ")";
                if (c.D.Err == 0 && c.D.Inbox && c.D.CurProv.Length > 0)
                {
                    // generico do Windows -> driver do fabricante: so se o pacote for mais novo (pela data do driver)
                    if (c.D.CurDate != DateTime.MinValue && infDate != DateTime.MinValue && infDate <= c.D.CurDate)
                        return SkDate + infDate.ToString("yyyy-MM-dd") + ", is not newer than the current one, dated " + c.D.CurDate.ToString("yyyy-MM-dd") + ")";
                }
                else if (c.D.Err == 0)
                {
                    if (c.D.CurVer.Length > 0 && Ver(infVer) <= Ver(c.D.CurVer)) return SkVer + infVer + " is not newer than " + c.D.CurVer + ")";
                    if (c.D.CurProv.Length > 0 && infProv.Length > 0 && !infProv.Equals(c.D.CurProv, StringComparison.OrdinalIgnoreCase))
                        return SkProv + c.D.CurProv + "\", package \"" + infProv + "\")";
                }

                // 4) instala pelo pnputil (o Windows confere de novo o catalogo assinado do driver)
                string o = Proc.Run(Sys("pnputil.exe"), "/add-driver \"" + inf + "\" /install", 600000, out pc);
                if (pc == 0 || pc == 3010) { ok = true; reboot = pc == 3010; return "installed " + infVer + (reboot ? " (restart needed)" : ""); }
                if (pc == 259) return SkKept;
                string last = ""; foreach (string ln in o.Split('\n')) if (ln.Trim().Length > 0) last = ln.Trim();
                return RFail + " (pnputil " + pc + "): " + last;
            }
            catch (Exception exn) { return RFail + ": " + exn.Message; }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
        }
    }

    static class DriverUpdater
    {
        static object Gp(object o, string n) { return o.GetType().InvokeMember(n, BindingFlags.GetProperty, null, o, null); }
        static void Sp(object o, string n, object v) { o.GetType().InvokeMember(n, BindingFlags.SetProperty, null, o, new object[] { v }); }
        static object Cm(object o, string n, params object[] a) { return o.GetType().InvokeMember(n, BindingFlags.InvokeMethod | BindingFlags.GetProperty, null, o, a); }   // "Item" e propriedade indexada no COM
        static object New(string progId) { return Activator.CreateInstance(Type.GetTypeFromProgID(progId, true)); }
        static string S(object o) { return o == null ? "" : o.ToString().Trim(); }

        // desembrulha a excecao do COM e traduz os codigos mais comuns do Windows Update
        static string Why(Exception ex)
        {
            while (ex is TargetInvocationException && ex.InnerException != null) ex = ex.InnerException;
            int hr = Marshal.GetHRForException(ex);
            string hex = "0x" + hr.ToString("X8"), hint = "";
            switch ((uint)hr)
            {
                case 0x80070422: hint = "The Windows Update service is disabled."; break;
                case 0x8024402C: case 0x80072EE7: case 0x80072EFD: case 0x80072EE2: case 0x8024401C: hint = "No access to the Windows Update server (internet, DNS, proxy or firewall)."; break;
                case 0x80240438: case 0x8024001E: hint = "The Windows Update service is not ready; restart Windows and try again."; break;
                case 0x80070005: hint = "Access denied; run the program as administrator."; break;
                case 0x80240024: hint = "Windows Update has no drivers to offer."; break;
                case 0x8024A105: case 0x80244022: case 0x80244010: hint = "The Windows Update server is busy; try again in a few minutes."; break;
            }
            return ex.Message.Trim() + " (" + hex + ")" + (hint.Length > 0 ? " - " + hint : "");
        }

        // garante que o servico do Windows Update esteja ligado (v1.71: se estava desativado, volta a ficar no fim: ver Run)
        static bool wuWasOff;
        static void RestoreWuService(Action<string> log)
        {
            if (!wuWasOff) return;
            wuWasOff = false; int c;
            Proc.Run("sc.exe", "stop wuauserv", 20000, out c);
            Proc.Run("sc.exe", "config wuauserv start= disabled", 15000, out c);
            log(c == 0 ? "The Windows Update service was disabled again, as it was before." : "Could not disable the Windows Update service again (code " + c + "): it was left on manual start.");
        }
        static void EnsureWuService(Action<string> log)
        {
            int c;
            if (WuStartType() == 4)   // v1.66: pelo numero (4 = desativado), que nao depende do idioma do Windows
            {
                log("  The Windows Update service is disabled; enabling it for this operation...");
                Proc.Run("sc.exe", "config wuauserv start= demand", 15000, out c);
                if (c == 0) wuWasOff = true;
            }
            Proc.Run("sc.exe", "start wuauserv", 15000, out c);
            Proc.Run("sc.exe", "start bits", 15000, out c);
        }

        // v1.66: tipo de inicio do servico do Windows Update (2 automatico, 3 manual, 4 desativado; -1 = nao deu para ler).
        // Antes o desativado era reconhecido so pelo texto "DISABLED"/"DESATIVADO" do sc qc (Windows em outro idioma escrevia outra palavra)
        static int WuStartType()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\wuauserv"))
                {
                    object v = k == null ? null : k.GetValue("Start");
                    if (v is int) return (int)v;
                }
            }
            catch (Exception) { }
            int c;
            string q = Proc.Run("sc.exe", "qc wuauserv", 15000, out c);
            Match m = Regex.Match(q, @"START_TYPE\s*:\s*(\d+)");
            if (m.Success) return int.Parse(m.Groups[1].Value);
            // o nome do campo tambem pode vir traduzido: o tipo de inicio e o 2o campo numerico da lista ("TYPE", "START_TYPE", ...)
            MatchCollection ms = Regex.Matches(q, @":\s*(\d+)\s+[A-Z_]+", RegexOptions.Multiline);
            if (ms.Count >= 2) return int.Parse(ms[1].Groups[1].Value);
            return q.IndexOf("DISABLED", StringComparison.OrdinalIgnoreCase) >= 0 || q.IndexOf("DESATIVADO", StringComparison.OrdinalIgnoreCase) >= 0 ? 4 : -1;
        }

        static string LogPath { get { return Path.Combine(Instalacao.Dados, "BunoTunner_drivers.log"); } }
        static void ToFile(string s) { try { File.AppendAllText(LogPath, s + "\r\n", new UTF8Encoding(true)); } catch (Exception) { } }

        static string Ps(string script, int ms)
        {
            int c;
            return Proc.Run("powershell.exe", "-NoProfile -NonInteractive -Command \"" + script.Replace("\"", "\\\"") + "\"", ms, out c);
        }

        // inventario: todos os dispositivos com driver e os que estao com problema
        static void Inventory(Action<string> log)
        {
            int total = 0, unsigned = 0, bad = 0;
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT DeviceName, IsSigned FROM Win32_PnPSignedDriver WHERE DeviceName IS NOT NULL"))
                    foreach (ManagementBaseObject o in Wmi.Each(s))
                    {
                        total++;
                        object sg = o["IsSigned"];
                        if (sg is bool && !(bool)sg) { unsigned++; log("  Unsigned: " + S(o["DeviceName"])); }
                    }
            }
            catch (Exception ex) { log("  (WMI inventory failed: " + ex.Message + ")"); }
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0"))
                    foreach (ManagementBaseObject o in Wmi.Each(s))
                    {
                        bad++;
                        log("  Problem (code " + S(o["ConfigManagerErrorCode"]) + "): " + S(o["Name"]));
                    }
            }
            catch (Exception) { }
            log("Devices with a driver: " + total + "   unsigned: " + unsigned + "   with problems: " + bad);
        }

        public class Found { public object Upd; public string Title, Maker, Cls, Date; }

        // Windows Update + Catalogo do Microsoft Update (todos os dispositivos). confirm(lista) decide se instala.
        public static void Run(bool install, Action<string> log, Func<string, bool> confirm, Action<string> done)
        {
            // o 'done' so depois de devolver o servico: ele libera os botoes e comeca a parte do fabricante
            string res = ""; wuWasOff = false;
            try { Run0(install, log, confirm, delegate(string r) { res = r; }); }
            finally { try { RestoreWuService(delegate(string s) { ToFile(s); log(s); }); } catch (Exception) { } }
            done(res);
        }
        static void Run0(bool install, Action<string> log, Func<string, bool> confirm, Action<string> done)
        {
            string result = "";
            try
            {
                DateTime started = DateTime.Now;
                ToFile("=== " + started.ToString("yyyy-MM-dd HH:mm:ss") + " ===");
                Action<string> L = delegate(string s) { ToFile(s); log(s); };
                L("1/7  Analyzing the system devices...");
                Inventory(L);

                // ---- Windows Update ----
                L("2/7  Looking for newer drivers on Windows Update (may take a few minutes)...");
                List<Found> list = new List<Found>();
                object session = null;
                try
                {
                    EnsureWuService(L);
                    session = New("Microsoft.Update.Session");
                    object sr = null; string lastErr = "";
                    foreach (int sv in new int[] { 2, 0 })   // primeiro direto no Windows Update (Microsoft), depois o padrao do PC
                    {
                        try
                        {
                            object searcher = Cm(session, "CreateUpdateSearcher");
                            try { Sp(searcher, "ServerSelection", sv); } catch (Exception) { }
                            sr = Cm(searcher, "Search", "IsInstalled=0 and Type='Driver' and IsHidden=0");
                            break;
                        }
                        catch (Exception ex) { lastErr = Why(ex); L("  Search failed (" + (sv == 2 ? "Windows Update" : "default server") + "): " + lastErr); sr = null; }
                    }
                    if (sr != null)
                    {
                        object ups = Gp(sr, "Updates");
                        int n = Convert.ToInt32(Gp(ups, "Count"));
                        for (int i = 0; i < n; i++)
                        {
                            object u = Cm(ups, "Item", i);
                            Found f = new Found(); f.Upd = u; f.Title = S(Gp(u, "Title")); f.Maker = S(Gp(u, "DriverManufacturer")); f.Cls = S(Gp(u, "DriverClass"));
                            try { f.Date = Convert.ToDateTime(Gp(u, "DriverVerDate")).ToString("yyyy-MM-dd"); } catch (Exception) { f.Date = ""; }
                            list.Add(f);
                            L("  " + f.Title + (f.Date.Length > 0 ? "  [" + f.Date + "]" : ""));
                        }
                    }
                    else L("  Windows Update unavailable now: " + lastErr + ". Continuing with the catalog.");
                }
                catch (Exception ex) { L("  Windows Update unavailable: " + Why(ex) + ". Continuing with the catalog."); }
                L("  Windows Update: " + list.Count + " driver(s).");

                // ---- Catalogo do Microsoft Update, dispositivo por dispositivo ----
                L("3/7  Searching the Microsoft Update Catalog by the hardware ID of each device...");
                List<MuCatalog.Dev> devs = MuCatalog.Devices(L);
                List<MuCatalog.Cand> cat = new List<MuCatalog.Cand>();
                HashSet<string> wuTitles = new HashSet<string>(StringComparer.OrdinalIgnoreCase); foreach (Found f in list) wuTitles.Add(f.Title);
                // 6 consultas ao mesmo tempo (mais que isso o site da Microsoft comeca a recusar); buscas das ultimas 24 h vem do cache
                int asked = 0, fails = 0, fromCache = 0, refusedN = 0, next = -1; bool giveUp = false; object lk = new object();
                int nDev = devs.Count;
                foreach (MuCatalog.Dev d in devs) if (MuCatalog.Cached(d.Query)) fromCache++;
                L("  " + nDev + " chip(s) to look up" + (fromCache > 0 ? " (" + fromCache + " already in the 24 h cache)" : "") + ".");
                Th.Thread[] ws = new Th.Thread[Math.Min(6, Math.Max(1, nDev))];
                for (int w = 0; w < ws.Length; w++)
                {
                    ws[w] = new Th.Thread(delegate()
                    {
                        while (true)
                        {
                            int i = Th.Interlocked.Increment(ref next);
                            if (i >= nDev || giveUp) return;
                            MuCatalog.Dev d = devs[i];
                            string e; MuCatalog.Cand c = null;
                            try { c = MuCatalog.Find(d, out e); } catch (Exception ex) { e = ex.Message; }
                            lock (lk)
                            {
                                asked++;
                                if (asked % 20 == 0) L("  ... " + asked + " of " + nDev + " checked");
                                if (e != null) { fails++; if (fails >= 8 && cat.Count == 0 && fails * 2 > asked) { giveUp = true; L("  Catalog unreachable (" + e + "). Skipping this step."); } continue; }
                                if (c == null || wuTitles.Contains(c.Title)) continue;
                                if (MuCatalog.Refused(c)) { refusedN++; continue; }   // ja foi recusado antes (nao serve para este PC)
                                cat.Add(c);
                                L("  " + d.Name + (d.Same > 1 ? " (+" + (d.Same - 1) + " identical)" : "") + (d.Err != 0 ? " [with problem " + d.Err + "]" : "") + ": " + (d.CurVer.Length > 0 ? d.CurVer + (d.Inbox ? " (Windows generic)" : "") : "no driver") + " -> " + c.Version + "  (" + c.Title + ")");
                            }
                        }
                    });
                    ws[w].IsBackground = true; ws[w].Start();
                }
                foreach (Th.Thread t in ws) t.Join();
                MuCatalog.SaveCache();
                cat.Sort(delegate(MuCatalog.Cand x, MuCatalog.Cand y) { return string.Compare(x.D.Name, y.D.Name, StringComparison.OrdinalIgnoreCase); });
                L("  Catalog: " + cat.Count + " newer driver(s) in " + asked + " device(s) checked." + (refusedN > 0 ? " " + refusedN + " already refused before (not suitable for this PC) were left out." : ""));

                int total = list.Count + cat.Count;
                if (total == 0) { result = "All drivers are already on the newest version available on Windows Update and in the Microsoft Catalog."; L(result); done(result); return; }
                if (!install) { result = "Check finished: " + total + " driver(s) can be updated (" + list.Count + " from Windows Update, " + cat.Count + " from the Catalog)."; done(result); return; }

                StringBuilder sb = new StringBuilder();
                foreach (Found f in list) sb.AppendLine("- " + f.Title + (f.Date.Length > 0 ? " (" + f.Date + ")" : ""));
                foreach (MuCatalog.Cand c in cat) sb.AppendLine("- " + c.D.Name + ": " + c.Version + " (" + (c.Size > 0 ? (c.Size / 1048576.0).ToString("0.0") + " MB" : "?") + ")");
                if (!confirm(sb.ToString())) { result = "Cancelled by the user. Nothing was installed."; L(result); done(result); return; }

                L("4/7  Creating a system restore point...");
                string rp = Ps("try { $w=$null; Checkpoint-Computer -Description 'BunoTunner - before updating drivers' -RestorePointType MODIFY_SETTINGS -ErrorAction Stop -WarningAction SilentlyContinue -WarningVariable w; if ($w) { 'EXISTS' } else { 'OK' } } catch { 'FAIL' }", 180000).Trim();
                L(rp.EndsWith("OK") ? "  Restore point created." : rp.EndsWith("EXISTS") ? "  There is already a restore point from the last 24 h (Windows only creates one per day); it works as the point to go back to." : "  Could not create the restore point (System Protection may be off). Continuing.");

                int good = 0, fail = 0; bool reboot = false;
                // v1.75: uma falha do Windows Update aqui terminava tudo, sem instalar os drivers do catalogo que o usuario ja tinha confirmado
                if (list.Count > 0) try
                {
                    L("5/7  Downloading the Windows Update drivers...");
                    object coll = New("Microsoft.Update.UpdateColl");
                    foreach (Found f in list)
                    {
                        try { if (!Convert.ToBoolean(Gp(f.Upd, "EulaAccepted"))) Cm(f.Upd, "AcceptEula"); } catch (Exception) { }
                        Cm(coll, "Add", f.Upd);
                    }
                    object dl = Cm(session, "CreateUpdateDownloader");
                    Sp(dl, "Updates", coll);
                    object dr = Cm(dl, "Download");
                    int drc = Convert.ToInt32(Gp(dr, "ResultCode"));
                    if (drc != 2 && drc != 3) { L("  Windows Update download failed (code " + drc + "). These drivers were not installed."); fail += list.Count; }
                    else
                    {
                        L("  Checking the digital signature and SHA-256 hash of the downloaded files...");
                        string cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"SoftwareDistribution\Download");
                        string script = "$ErrorActionPreference='SilentlyContinue'; $t=[datetime]'" + started.AddSeconds(-5).ToString("yyyy-MM-dd HH:mm:ss") + "'; " +
                            "Get-ChildItem -LiteralPath '" + cache + "' -Recurse -File | Where-Object { $_.LastWriteTime -ge $t } | ForEach-Object { " +
                            "$s=(Get-AuthenticodeSignature -LiteralPath $_.FullName).Status.ToString(); $h=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash; $s+'|'+$h+'|'+$_.Name }";
                        string vout = Ps(script, 600000);
                        int ok = 0, tampered = 0, other = 0;
                        foreach (string ln in vout.Split('\n'))
                        {
                            string[] p = ln.Trim().Split('|');
                            if (p.Length < 3) continue;
                            ToFile("  SHA256 " + p[1] + "  " + p[2] + "  signature: " + p[0]);
                            if (p[0] == "Valid") ok++;
                            else if (p[0] == "HashMismatch" || p[0] == "NotTrusted") { tampered++; L("  WARNING: " + p[2] + " -> " + p[0]); }
                            else other++;
                        }
                        L("  Valid signatures: " + ok + "   without their own signature (verified by Windows Update): " + other + "   altered/untrusted: " + tampered);
                        if (tampered > 0) { L("  BLOCKED: " + tampered + " Windows Update file(s) with an invalid hash/signature. These drivers were not installed."); fail += list.Count; }
                        else
                        {
                            L("6/7  Installing the Windows Update drivers...");
                            object inst = Cm(session, "CreateUpdateInstaller");
                            Sp(inst, "Updates", coll);
                            try { Sp(inst, "AllowSourcePrompts", false); } catch (Exception) { }
                            try { Sp(inst, "ForceQuiet", true); } catch (Exception) { }
                            object ir = Cm(inst, "Install");
                            for (int i = 0; i < list.Count; i++)
                            {
                                object ur = Cm(ir, "GetUpdateResult", i);
                                int rc = Convert.ToInt32(Gp(ur, "ResultCode"));
                                if (rc == 2 || rc == 3) { good++; L("  Installed: " + list[i].Title); }
                                else { fail++; L("  FAILED (code " + rc + ", 0x" + Convert.ToInt32(Gp(ur, "HResult")).ToString("X8") + "): " + list[i].Title); }
                            }
                            try { reboot = Convert.ToBoolean(Gp(ir, "RebootRequired")); } catch (Exception) { }
                        }
                    }
                }
                catch (Exception ex) { fail += Math.Max(0, list.Count - good - fail); L("  Windows Update failed: " + Why(ex) + (cat.Count > 0 ? ". Continuing with the catalog." : ".")); }
                if (cat.Count > 0)
                {
                    L("7/7  Catalog: downloading, checking the SHA-1 hash + Microsoft signature + device ID, and installing...");
                    // links de todos antes de instalar o primeiro: instalar driver de rede, chipset ou PCIe derruba a internet por alguns segundos
                    foreach (MuCatalog.Cand c in cat) { string le; MuCatalog.Links(c, out le); }
                    foreach (MuCatalog.Cand c in cat)
                    {
                        bool ok, rb;
                        string r = MuCatalog.Install(c, L, out ok, out rb);
                        if (ok) good++; else if (r.StartsWith(MuCatalog.RFail) || r.StartsWith(MuCatalog.RBlock)) fail++;
                        if (rb) reboot = true;
                        L("  " + c.D.Name + ": " + r);
                    }
                }
                result = "Done: " + good + " installed, " + fail + " failed." + (reboot ? " RESTART Windows to finish." : "");
                L(result);
                done(result);
            }
            catch (Exception ex)
            {
                result = "Error: " + Why(ex);
                log(result); ToFile(result);
                done(result);
            }
        }
    }

    // ------------------------------------------------------------------
    //  Otimizacoes do Windows: limpeza de temporarios (CacheCleaner)
    // ------------------------------------------------------------------
    // ------------------------------------------------------------------
    //  Drivers direto da fabricante: GPU (NVIDIA / AMD / Intel / Intel) e chipset (AMD / Intel).
    //  Consulta o site da fabricante, compara com a versao instalada, baixa, confere a assinatura e abre o instalador normal.
    // ------------------------------------------------------------------
    class VItem { public string Title, Inst, Latest, Url, Referer, Pub, Page; }

    class VGpu { public string Name, Drv, Ven; }

    static class VendorDrivers
    {
        const string UA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Safari/537.36";
        const string IntelPage = "https://www.intel.com/content/www/us/en/support/detect.html";
        const string NvApi = "https://www.nvidia.com/Download/API/lookupValueSearch.aspx";

        static HttpWebRequest Req(string url, string referer)
        {
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)768;
            HttpWebRequest rq = (HttpWebRequest)WebRequest.Create(url);
            rq.UserAgent = UA; rq.Timeout = 30000; rq.ReadWriteTimeout = 60000; rq.AllowAutoRedirect = true;
            rq.Accept = "text/html,application/xml,application/json,*/*";
            rq.Headers["Accept-Language"] = "en-US,en;q=0.9";
            rq.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            if (referer != null) rq.Referer = referer;
            return rq;
        }

        static string Http(string url, string referer)
        {
            using (WebResponse rs = Req(url, referer).GetResponse())
            using (StreamReader sr = new StreamReader(rs.GetResponseStream(), Encoding.UTF8)) return sr.ReadToEnd();
        }

        static int[] Ver(string s)
        {
            List<int> l = new List<int>();
            foreach (Match m in Regex.Matches(s ?? "", "\\d+")) { int v; if (int.TryParse(m.Value, out v)) l.Add(v); }
            return l.ToArray();
        }

        static int Cmp(string a, string b)
        {
            int[] x = Ver(a), y = Ver(b);
            for (int i = 0; i < Math.Max(x.Length, y.Length); i++)
            {
                int p = i < x.Length ? x[i] : 0, q = i < y.Length ? y[i] : 0;
                if (p != q) return p < q ? -1 : 1;
            }
            return 0;
        }

        static string Norm(string s)
        {
            s = (s ?? "").ToLowerInvariant().Replace("(tm)", "").Replace("(r)", "").Replace("nvidia ", "");
            return Regex.Replace(s, "\\s+", " ").Trim();
        }

        static bool Win11()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    int b; if (k != null && int.TryParse(Convert.ToString(k.GetValue("CurrentBuild")), out b)) return b >= 22000;
                }
            }
            catch (Exception) { }
            return false;
        }

        // versao de um programa instalado (lista de desinstalacao do Windows)
        static string InstalledVer(string nameContains)
        {
            string[] paths = { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" };
            foreach (string p in paths)
            {
                try
                {
                    using (RegistryKey k = Registry.LocalMachine.OpenSubKey(p))
                    {
                        if (k == null) continue;
                        foreach (string sn in k.GetSubKeyNames())
                            using (RegistryKey s = k.OpenSubKey(sn))
                            {
                                if (s == null) continue;
                                string dn = s.GetValue("DisplayName") as string;
                                if (dn != null && dn.IndexOf(nameContains, StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    string v = s.GetValue("DisplayVersion") as string;
                                    if (!string.IsNullOrEmpty(v)) return v;
                                }
                            }
                    }
                }
                catch (Exception) { }
            }
            return null;
        }

        static List<VGpu> Gpus()
        {
            List<VGpu> l = new List<VGpu>();
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, DriverVersion, PNPDeviceID FROM Win32_VideoController"))
                    foreach (ManagementObject m in Wmi.Each(s))
                    {
                        string pnp = Convert.ToString(m["PNPDeviceID"]);
                        Match v = Regex.Match(pnp ?? "", "VEN_([0-9A-Fa-f]{4})");
                        if (!v.Success) continue;
                        VGpu g = new VGpu(); g.Name = Convert.ToString(m["Name"]); g.Drv = Convert.ToString(m["DriverVersion"]); g.Ven = v.Groups[1].Value.ToUpperInvariant();
                        l.Add(g);
                    }
            }
            catch (Exception) { }
            return l;
        }

        static string CpuVendor()
        {
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Manufacturer FROM Win32_Processor"))
                    foreach (ManagementObject m in Wmi.Each(s)) return Convert.ToString(m["Manufacturer"]) ?? "";
            }
            catch (Exception) { }
            return "";
        }

        static bool HasBattery()
        {
            try { using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT * FROM Win32_Battery")) foreach (ManagementObject m in Wmi.Each(s)) return true; }
            catch (Exception) { }
            return false;
        }

        // v1.71: notebook pelo tipo do gabinete; a bateria sozinha nao serve (um nobreak USB aparece como bateria num desktop)
        static bool IsNotebook()
        {
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT ChassisTypes FROM Win32_SystemEnclosure"))
                    foreach (ManagementObject m in Wmi.Each(s))
                    {
                        ushort[] t = m["ChassisTypes"] as ushort[]; if (t == null) continue;
                        foreach (ushort x in t)
                        {
                            if (x == 8 || x == 9 || x == 10 || x == 14 || x == 30 || x == 31 || x == 32) return true;
                            if (x >= 3 && x <= 7 || x == 13 || x == 15 || x == 16 || x == 35 || x == 36) return false;
                        }
                    }
            }
            catch (Exception) { }
            return HasBattery();
        }

        // ---------------- NVIDIA ----------------
        static string NvVer(string drv)
        {
            string d = (drv ?? "").Replace(".", "");
            if (d.Length < 5) return null;
            d = d.Substring(d.Length - 5);
            return d.Substring(0, 3) + "." + d.Substring(3);
        }

        static List<string[]> NvList(int type, string parent)
        {
            List<string[]> l = new List<string[]>();
            string x = Http(NvApi + "?TypeID=" + type + "&ParentID=" + parent, null);
            foreach (Match m in Regex.Matches(x, "<Name>(.*?)</Name>\\s*<Value>(\\d+)</Value>", RegexOptions.Singleline))
                l.Add(new string[] { WebUtility.HtmlDecode(m.Groups[1].Value), m.Groups[2].Value });
            return l;
        }

        static List<string[]> NvOrder(List<string[]> series, bool notebook)
        {
            List<string[]> a = new List<string[]>(), b = new List<string[]>();
            foreach (string[] s in series) if ((s[0].IndexOf("Notebook", StringComparison.OrdinalIgnoreCase) >= 0) == notebook) a.Add(s); else b.Add(s);
            a.AddRange(b); return a;
        }

        static bool NvIds(string gpu, out string ps, out string pf)
        {
            ps = pf = null;
            string want = Norm(gpu);
            // v1.71: "GeForce GTX 1050" existe na serie de desktop e na "(Notebooks)", que tem outro instalador: procura primeiro na do tipo deste PC
            foreach (string[] ser in NvOrder(NvList(2, "1"), IsNotebook()))
                foreach (string[] prod in NvList(3, ser[1]))
                    if (Norm(prod[0]) == want) { ps = ser[1]; pf = prod[1]; return true; }
            return false;
        }

        static VItem Nvidia(VGpu g, Action<string> log)
        {
            VItem it = new VItem(); it.Title = "NVIDIA graphics driver (" + g.Name + ")"; it.Pub = "NVIDIA"; it.Page = "https://www.nvidia.com/Download/index.aspx";
            it.Inst = NvVer(g.Drv);
            string ps, pf;
            if (!NvIds(g.Name, out ps, out pf)) { log("NVIDIA: could not find '" + g.Name + "' in the product list on the NVIDIA website."); return it; }
            string j = Http("https://gfwsl.geforce.com/services_toolkit/services/com/nvidia/services/AjaxDriverService.php?func=DriverManualLookup&psid=" + ps + "&pfid=" + pf +
                "&osID=" + (Win11() ? "135" : "57") + "&languageCode=1033&beta=0&isWHQL=0&dltype=-1&dch=1&upCRD=0&qnf=0&sort1=0&numberOfResults=1", null);
            Match v = Regex.Match(j, "\"Version\"\\s*:\\s*\"([0-9.]+)\"");
            Match u = Regex.Match(j, "\"DownloadURL\"\\s*:\\s*\"([^\"]+)\"");
            if (!v.Success || !u.Success) { log("NVIDIA: the site returned no driver for this card."); return it; }
            it.Latest = v.Groups[1].Value;
            it.Url = u.Groups[1].Value.Replace("\\/", "/");
            if (it.Url.StartsWith("http:", StringComparison.OrdinalIgnoreCase)) it.Url = "https:" + it.Url.Substring(5);
            return it;
        }

        // ---------------- AMD ----------------
        // pega o maior numero de versao entre os links de instalador encontrados na pagina
        static void AmdPick(string html, string pattern, VItem it, string preferWin)
        {
            string bestV = null, bestU = null;
            foreach (Match m in Regex.Matches(html, pattern, RegexOptions.IgnoreCase))
            {
                string v = m.Groups[1].Value, u = m.Value;
                int c = bestV == null ? 1 : Cmp(v, bestV);
                if (c > 0 || (c == 0 && preferWin != null && u.IndexOf(preferWin, StringComparison.OrdinalIgnoreCase) >= 0 && bestU.IndexOf(preferWin, StringComparison.OrdinalIgnoreCase) < 0))
                { bestV = v; bestU = u; }
            }
            if (bestV != null) { it.Latest = bestV; it.Url = bestU; }
        }

        static VItem AmdGpu(VGpu g, Action<string> log)
        {
            VItem it = new VItem(); it.Title = "AMD Radeon graphics driver (" + g.Name + ")"; it.Pub = "Advanced Micro Devices"; it.Referer = "https://www.amd.com/";
            it.Page = "https://www.amd.com/en/support/download/drivers.html";
            string v = InstalledVer("AMD Software");
            if (v != null && !Regex.IsMatch(v, "^\\d+\\.\\d+\\.\\d+$")) v = null;
            it.Inst = v;
            Match m = Regex.Match(g.Name ?? "", "RX\\s*(\\d{3,4})\\s*(XTX|XT|GRE)?", RegexOptions.IgnoreCase);
            if (!m.Success) { log("AMD: did not recognize the model '" + g.Name + "' (integrated GPU?). Use the AMD website."); return it; }
            string num = m.Groups[1].Value, suf = m.Groups[2].Value.ToLowerInvariant();
            string slug = "amd-radeon-rx-" + num + (suf.Length > 0 ? "-" + suf : "");
            string ser = num.Substring(0, 1) + (num.Length == 4 ? "000" : "00");
            string grp = num.Substring(0, num.Length - 2) + "00";
            string[] pages = {
                "https://www.amd.com/en/support/downloads/drivers.html/graphics/radeon-rx/radeon-rx-" + ser + "-series/" + slug + ".html",
                "https://www.amd.com/en/support/graphics/amd-radeon-rx-" + ser + "-series/amd-radeon-rx-" + grp + "-series/" + slug };
            foreach (string p in pages)
            {
                try
                {
                    string h = Http(p, "https://www.amd.com/");
                    AmdPick(h, "https://drivers\\.amd\\.com/drivers/[A-Za-z0-9.\\-]*?adrenalin-edition-(\\d+\\.\\d+\\.\\d+)[A-Za-z0-9.\\-]*\\.exe", it, Win11() ? "win11" : "win10");
                    if (it.Latest != null) { it.Page = p; break; }
                }
                catch (Exception) { }
            }
            if (it.Latest == null) log("AMD: could not read the driver page for model '" + g.Name + "'.");
            return it;
        }

        static VItem AmdChipset(Action<string> log)
        {
            VItem it = new VItem(); it.Title = "AMD chipset driver"; it.Pub = "Advanced Micro Devices"; it.Referer = "https://www.amd.com/";
            it.Page = "https://www.amd.com/en/support/download/drivers.html";
            it.Inst = InstalledVer("AMD Chipset Software");
            string[] mob = { "https://www.amd.com/en/support/chipsets/socket-fp5-mobile/amd-ryzen-and-athlon-mobile-chipset" };
            string[] desk = {
                "https://www.amd.com/en/support/chipsets/amd-socket-am5/x670", "https://www.amd.com/en/support/downloads/drivers.html/chipsets/am5/x670.html",
                "https://www.amd.com/en/support/chipsets/amd-socket-am4/x570", "https://www.amd.com/en/support/downloads/drivers.html/chipsets/am4/x570.html" };
            List<string> pages = new List<string>();
            if (IsNotebook()) { pages.AddRange(mob); pages.AddRange(desk); } else { pages.AddRange(desk); pages.AddRange(mob); }
            foreach (string p in pages)
            {
                try
                {
                    string h = Http(p, "https://www.amd.com/");
                    AmdPick(h, "https://drivers\\.amd\\.com/drivers/amd_chipset_software_([0-9.]+?)\\.exe", it, null);
                    if (it.Latest != null) { it.Page = p; break; }
                }
                catch (Exception) { }
            }
            if (it.Latest == null) log("AMD: could not read the chipset driver page.");
            return it;
        }

        // ---------------- Intel (le a pagina oficial de downloads) ----------------
        // o site da Intel recusa (403) pedidos que nao parecem de navegador: tenta com cabecalhos completos e, se falhar, com o curl.exe do Windows e com o PowerShell
        static string IntelHttp(string url, Action<string> log)
        {
            string err = "";
            foreach (string u in new string[] { url, url.Replace("://www.intel.com", "://intel.com") })
            {
                try
                {
                    HttpWebRequest rq = Req(u, null);
                    rq.CookieContainer = new CookieContainer();
                    rq.Accept = "text/html,application/xhtml+xml,application/xml;q=0.9,image/avif,image/webp,*/*;q=0.8";
                    rq.Headers["Upgrade-Insecure-Requests"] = "1"; rq.Headers["Sec-Fetch-Dest"] = "document"; rq.Headers["Sec-Fetch-Mode"] = "navigate";
                    rq.Headers["Sec-Fetch-Site"] = "none"; rq.Headers["Sec-Fetch-User"] = "?1"; rq.Headers["Cache-Control"] = "max-age=0";
                    using (WebResponse rs = rq.GetResponse()) using (StreamReader sr = new StreamReader(rs.GetResponseStream(), Encoding.UTF8)) { string t = sr.ReadToEnd(); if (IntelVer(t) != null) return t; }   // pagina de verificacao anti-robo nao conta
                }
                catch (Exception ex) { err = ex.Message; }
            }
            try
            {
                int c;
                string o = Proc.Run("curl.exe", "-sL --compressed --max-time 40 -A \"" + UA + "\" -H \"Accept-Language: en-US,en;q=0.9\" -H \"Upgrade-Insecure-Requests: 1\" \"" + url + "\"", 60000, out c);
                if (o != null && IntelVer(o) != null) return o;
            }
            catch (Exception) { }
            try
            {
                int c;
                string o = Proc.Run("powershell.exe", "-NoProfile -NonInteractive -Command \"[Net.ServicePointManager]::SecurityProtocol='Tls12,Tls13'; (Invoke-WebRequest -UseBasicParsing -UserAgent '" + UA + "' -Uri '" + url + "' -TimeoutSec 40).Content\"", 60000, out c);
                if (o != null && IntelVer(o) != null) return o;
            }
            catch (Exception) { }
            log("Intel: the website refused the automatic query (" + err + "). Open the official page to download.");
            return null;
        }

        // versao mais nova na pagina de download da Intel. A pagina mudou de formato varias vezes:
        // "DownloadVersion", "x.y.z (Latest)", "Latest Version x.y.z <data>", "installs ... Driver x.y.z", "utility version x.y.z"
        static string IntelVer(string h)
        {
            if (string.IsNullOrEmpty(h) || h.Length < 1500) return null;
            const string V = "([0-9]+(?:\\.[0-9]+){2,3})";
            Match v = Regex.Match(h, "DownloadVersion[^0-9]{0,40}" + V, RegexOptions.IgnoreCase);
            if (v.Success) return v.Groups[1].Value;
            // texto sem as tags, como aparece na tela
            string t = WebUtility.HtmlDecode(Regex.Replace(Regex.Replace(h, "<(script|style)[^>]*>.*?</\\1>", " ", RegexOptions.Singleline | RegexOptions.IgnoreCase), "<[^>]+>", " "));
            t = Regex.Replace(t, "\\s+", " ");
            string[] pats = {
                V + " \\(Latest\\)",
                "Latest Version " + V,
                "Version " + V + " (?:January|February|March|April|May|June|July|August|September|October|November|December) [0-9]{1,2}, [0-9]{4}",
                "installs Intel® [A-Za-z ®]*?Driver(?: version)? " + V,
                "utility version " + V,
                "\"version\"\\s*:\\s*\"" + V + "\""
            };
            foreach (string pt in pats) { v = Regex.Match(t, pt, RegexOptions.IgnoreCase); if (v.Success) return v.Groups[1].Value; }
            v = Regex.Match(h, "\"(?:version|softwareVersion)\"\\s*:\\s*\"" + V + "\"", RegexOptions.IgnoreCase);
            return v.Success ? v.Groups[1].Value : null;
        }

        static void IntelRead(string id, VItem it, Action<string> log)
        {
            string url = "https://www.intel.com/content/www/us/en/download/" + id;
            it.Page = url; it.Referer = "https://www.intel.com/"; it.Pub = "Intel";
            string h = IntelHttp(url, log);
            if (h == null) { it.Page = url; return; }
            it.Latest = IntelVer(h);
            h = h.Replace("\\/", "/").Replace("\\u002F", "/");   // links dentro de JSON vem com a barra escapada
            foreach (Match m in Regex.Matches(h, "https?://downloadmirror\\.intel\\.com/[0-9]+(?:/[^\"'\\s<>]*)?\\.exe", RegexOptions.IgnoreCase))
            {
                it.Url = m.Value.Replace("&amp;", "&");
                if (it.Url.StartsWith("http:", StringComparison.OrdinalIgnoreCase)) it.Url = "https:" + it.Url.Substring(5);
                break;
            }
            if (it.Latest == null) { log("Intel: the page did not include the version (the Intel website may have changed)."); it.Page = url; }
        }

        // pagina de downloads de video da Intel conforme o modelo: Arc / Iris Xe, UHD 7xx (11a-14a geracao) ou HD/UHD 6xx e anteriores
        static string IntelId(string name)
        {
            string n = name ?? "";
            if (Regex.IsMatch(n, "Arc|Iris.*Xe|Xe", RegexOptions.IgnoreCase)) return "785597";
            if (Regex.IsMatch(n, "UHD Graphics\\s*7\\d\\d", RegexOptions.IgnoreCase)) return "864990";
            if (Regex.IsMatch(n, "Core Ultra|Intel\\(R\\) Graphics\\s*$", RegexOptions.IgnoreCase)) return "785597";
            return "776137";
        }

        static VItem IntelGpu(VGpu g, string id, Action<string> log)
        {
            VItem it = new VItem(); it.Title = "Intel graphics driver (" + g.Name + ")";
            it.Inst = g.Drv;
            IntelRead(id, it, log);
            return it;
        }

        // maior versao encontrada: programa "Chipset Device Software" (nome pode ser "SetupChipset"), em todos os usuarios ou so no usuario atual, e drivers INF
        static string IntelChipsetVer()
        {
            string best = null;
            string[] names = { "Chipset Device Software", "SetupChipset", "Intel(R) Chipset", "Intel Chipset" };
            string[] paths = { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" };
            foreach (RegistryKey root in new RegistryKey[] { Registry.LocalMachine, Registry.CurrentUser })
                foreach (string p in paths)
                {
                    try
                    {
                        using (RegistryKey k = root.OpenSubKey(p))
                        {
                            if (k == null) continue;
                            foreach (string sn in k.GetSubKeyNames())
                                using (RegistryKey r = k.OpenSubKey(sn))
                                {
                                    if (r == null) continue;
                                    string dn = r.GetValue("DisplayName") as string, v = r.GetValue("DisplayVersion") as string, pub = r.GetValue("Publisher") as string;
                                    if (dn == null || string.IsNullOrEmpty(v) || !Regex.IsMatch(v, "^\\d+(\\.\\d+){2,3}$")) continue;
                                    bool hit = false;
                                    foreach (string n in names) if (dn.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0) hit = true;
                                    if (!hit || (pub != null && pub.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) < 0)) continue;
                                    if (best == null || Cmp(v, best) > 0) best = v;
                                }
                        }
                    }
                    catch (Exception) { }
                }
            string inf = IntelChipsetInf();
            if (inf != null && (best == null || Cmp(inf, best) > 0)) best = inf;
            return best;
        }

        // sem entrada em "Programas": le a versao dos drivers INF de chipset da Intel (classe Sistema, formato 10.x.x.x)
        static string IntelChipsetInf()
        {
            string best = null;
            try
            {
                using (ManagementObjectSearcher q = new ManagementObjectSearcher("SELECT DriverVersion, Manufacturer, DeviceClass FROM Win32_PnPSignedDriver WHERE Manufacturer LIKE '%Intel%' AND DeviceClass='SYSTEM'"))
                    foreach (ManagementObject m in Wmi.Each(q))
                    {
                        string v = Convert.ToString(m["DriverVersion"]);
                        if (v == null || !Regex.IsMatch(v, "^10\\.\\d+\\.\\d+\\.\\d+$")) continue;
                        if (best == null || Cmp(v, best) > 0) best = v;
                    }
            }
            catch (Exception) { }
            return best;
        }

        static VItem IntelChipset(Action<string> log)
        {
            VItem it = new VItem(); it.Title = "Intel chipset driver (Chipset Device Software)";
            it.Inst = IntelChipsetVer();
            IntelRead("19347", it, log);
            return it;
        }

        // ---------------- download, assinatura e instalacao ----------------
        static string Download(VItem it, Action<string> log)
        {
            // v1.75: na pasta que so administradores alteram (como os outros instaladores desde a v1.59): no %TEMP% dava para trocar o arquivo depois da
            // conferencia da assinatura. Limpa o que as versoes antigas deixaram la
            try { string ant = Path.Combine(Path.GetTempPath(), "BunoTunner_Drivers"); if (Directory.Exists(ant) && !Arvore.Link(ant)) foreach (string of in Directory.GetFiles(ant)) try { File.Delete(of); } catch (Exception) { } } catch (Exception) { }
            string dst = PastaSegura.Arquivo(Path.GetFileName(new Uri(it.Url).AbsolutePath));
            HttpWebRequest rq = Req(it.Url, it.Referer);
            rq.AutomaticDecompression = DecompressionMethods.None; rq.Timeout = 60000;
            long total, got = 0; int lastPct = -10;
            using (WebResponse rs = rq.GetResponse())
            {
                total = rs.ContentLength;
                log("Downloading " + Path.GetFileName(dst) + (total > 0 ? " (" + (total / 1048576) + " MB)..." : "..."));
                using (Stream src = rs.GetResponseStream())
                using (FileStream fs = new FileStream(dst, FileMode.Create, FileAccess.Write))
                {
                    byte[] buf = new byte[262144]; int n;
                    while ((n = src.Read(buf, 0, buf.Length)) > 0)
                    {
                        fs.Write(buf, 0, n); got += n;
                        if (total > 0)
                        {
                            int pct = (int)(got * 100 / total);
                            if (pct >= lastPct + 10) { lastPct = pct; log("  " + pct + "%"); }
                        }
                    }
                }
            }
            if (got < 1048576 || (total > 0 && got != total)) { try { File.Delete(dst); } catch (Exception) { } throw new Exception("incomplete or invalid download");
            }
            return dst;
        }

        // assinatura digital do instalador (Get-AuthenticodeSignature confere tambem o hash do arquivo)
        static bool Signed(string file, string publisher, Action<string> log)
        {
            int c;
            string o = Proc.Run("powershell.exe", "-NoProfile -NonInteractive -Command \"$s = Get-AuthenticodeSignature -LiteralPath '" + file.Replace("'", "''") +
                "'; $s.Status.ToString() + '|' + $s.SignerCertificate.Subject\"", 600000, out c).Trim();
            string[] p = o.Split(new char[] { '|' }, 2);
            bool ok = p.Length == 2 && p[0] == "Valid" && p[1].IndexOf(publisher, StringComparison.OrdinalIgnoreCase) >= 0;
            log(ok ? "Valid digital signature: " + publisher + "." : "The digital signature does NOT match (" + o + ").");
            return ok;
        }

        static void OpenPage(string url)
        {
            try { ProcessStartInfo psi = new ProcessStartInfo(url); psi.UseShellExecute = true; Proc.Open(psi); } catch (Exception) { }
        }

        static void Offer(VItem it, bool install, Action<string> log, Func<string, bool> confirm)
        {
            if (it.Latest == null)
            {
                log(it.Title + ": could not check the version automatically.");
                if (install && it.Page != null && confirm("Could not check the latest version of:\n" + it.Title + "\n\nOpen the official download page in the browser?")) OpenPage(it.Page);
                return;
            }
            bool known = it.Inst != null;
            if (known && Cmp(it.Inst, it.Latest) >= 0) { log(it.Title + ": already up to date (" + it.Inst + ")."); return; }
            log(it.Title + ": installed " + (known ? it.Inst : "(not identified)") + " -> latest " + it.Latest + ".");
            if (!install) return;
            if (it.Url == null)
            {
                if (it.Page != null && confirm(it.Title + "\n\nInstalled version: " + (known ? it.Inst : "not identified") + "\nLatest version on the manufacturer's website: " + it.Latest +
                    "\n\nCould not find the direct link to the installer. Open the official download page in the browser?")) OpenPage(it.Page);
                return;
            }
            if (!confirm(it.Title + "\n\nInstalled version: " + (known ? it.Inst : "not identified") + "\nLatest version on the manufacturer's website: " + it.Latest +
                "\n\nDownload the official installer and open the normal installation for you to finish?")) { log("Skipped."); return; }
            string file = Download(it, log);
            if (!Signed(file, it.Pub, log)) { try { File.Delete(file); } catch (Exception) { } log("Installer deleted for safety. Nothing was run."); return; }
            log("Opening the installer. Finish the installation in the manufacturer's window...");
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(file); psi.UseShellExecute = true; psi.Verb = "runas";
                using (Process p = Process.Start(psi)) { if (p != null) p.WaitForExit(); }
                log("Installer closed.");
            }
            catch (Exception ex) { log("Could not open the installer: " + ex.Message); }
            try { File.Delete(file); } catch (Exception) { }   // v1.75: em uso (o instalador abriu outro processo): fica, e e trocado no proximo download
        }

        public static void Run(bool install, Action<string> log, Func<string, bool> confirm, Action done)
        {
            try
            {
                log("Checking the manufacturers' websites...");
                List<VItem> items = new List<VItem>();
                bool nv = false, amdGpu = false; HashSet<string> intelIds = new HashSet<string>();
                foreach (VGpu g in Gpus())
                {
                    try
                    {
                        if (g.Ven == "10DE" && !nv) { nv = true; items.Add(Nvidia(g, log)); }
                        else if (g.Ven == "1002" && !amdGpu && Regex.IsMatch(g.Name ?? "", "RX", RegexOptions.IgnoreCase)) { amdGpu = true; items.Add(AmdGpu(g, log)); }
                        else if (g.Ven == "8086") { string iid = IntelId(g.Name); if (intelIds.Add(iid)) items.Add(IntelGpu(g, iid, log)); }
                    }
                    catch (Exception ex) { log("Failed to check " + g.Name + ": " + ex.Message); }
                }
                string cpu = CpuVendor();
                if (cpu.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0 || cpu.IndexOf("Advanced Micro", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    try { items.Add(AmdChipset(log)); } catch (Exception ex) { log("Failed to check the AMD chipset: " + ex.Message); }
                }
                else if (cpu.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    try { items.Add(IntelChipset(log)); } catch (Exception ex) { log("Failed to check the Intel chipset: " + ex.Message); }
                }
                if (items.Count == 0) log("No NVIDIA/AMD/Intel graphics card or AMD/Intel chipset identified.");
                foreach (VItem it in items)
                {
                    try { Offer(it, install, log, confirm); }
                    catch (Exception ex) { log(it.Title + ": failed (" + ex.Message + ")."); }
                }
                log("Done.");
            }
            catch (Exception ex) { log("Error: " + ex.Message); }
            finally { done(); }
        }
    }
}
