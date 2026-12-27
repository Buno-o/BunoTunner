// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  BIOS no site do fabricante e logos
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
    class BiosFile
    {
        public string Version = "", Title = "", Desc = "", Url = "", Size = "", DateText = "";
        public DateTime Date = DateTime.MinValue;
        public bool Beta;
    }

    // resultado da procura de BIOS no site do fabricante
    class BiosFind
    {
        public List<BiosFile> Files = new List<BiosFile>();
        public string Page = "";    // pagina oficial de BIOS da placa (ou uma busca no site oficial)
        public bool Search;         // Page e uma busca: pode nao ser a pagina de download da BIOS
        public string Rev = "";     // Gigabyte: revisao da pagina usada (ex.: "Rev. 1.0/1.1")
        public bool RevGuess;       // Gigabyte: a pagina nao e a da revisao que o Windows informou (ou ele nao informou)
        public string RevWin = "";  // v1.75: a revisao informada pelo Windows ("" = nenhuma)
        public bool SemResposta;    // v1.62: o site nao respondeu (tempo esgotado / sem conexao) nas 2 tentativas
    }

    // internet: pagina oficial da placa, lista de BIOS no site do fabricante e download
    // (v1.53: enderecos conferidos nos sites da ASUS, MSI, Gigabyte e ASRock)
    static class MoboWeb
    {
        public const string UA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/156.0.0.0 Safari/537.36";   // v1.55: versao atual do Chrome
        public const string WikiUA = "BunoTunner/1.75 (https://github.com/Buno-o/BunoTunner)";
        static HttpWebRequest Req(string url, int ms, string ua, string method)
        {
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch (Exception) { }
            HttpWebRequest rq = (HttpWebRequest)WebRequest.Create(url);
            rq.Method = method; rq.UserAgent = ua ?? UA; rq.Timeout = ms; rq.ReadWriteTimeout = ms; rq.AllowAutoRedirect = true;
            rq.Accept = "text/html,application/json,*/*";
            rq.Headers["Accept-Language"] = "en-US,en;q=0.8";
            rq.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            return rq;
        }
        public static string TryGet(string url, int ms) { return TryGet(url, ms, null); }
        public static string TryGet(string url, int ms, string ua)
        {
            for (int tent = 1; tent <= 2; tent++)   // v1.62: o site nao respondeu -> tenta mais uma vez
            {
                try
                {
                    using (HttpWebResponse rs = (HttpWebResponse)Req(url, ms, ua, "GET").GetResponse())
                    using (StreamReader sr = new StreamReader(rs.GetResponseStream(), Encoding.UTF8))
                    {
                        string t = sr.ReadToEnd();
                        Diag.Net(Host(url), "ok" + (tent > 1 ? " (2nd attempt)" : ""));
                        return t;
                    }
                }
                catch (Exception ex)
                {
                    Diag.Net(Host(url), Why(ex) + (tent > 1 ? " (2nd attempt)" : ""));
                    if (!SemConexao(ex)) return null;
                    if (tent == 2) SemResposta = true;
                }
            }
            return null;
        }
        // v1.62: o site nao respondeu (tempo esgotado, conexao recusada/caiu, nome nao encontrado) - diferente de o site responder com erro (404, 403...)
        [ThreadStatic] public static bool SemResposta;
        static bool SemConexao(Exception ex)
        {
            WebException we = ex as WebException;
            if (we != null) return we.Response == null && we.Status != WebExceptionStatus.ProtocolError && we.Status != WebExceptionStatus.TrustFailure;
            return ex is IOException || ex is System.Net.Sockets.SocketException;
        }
        public static byte[] TryBytes(string url, int ms, string ua)
        {
            try
            {
                using (HttpWebResponse rs = (HttpWebResponse)Req(url, ms, ua, "GET").GetResponse())
                using (Stream st = rs.GetResponseStream())
                using (MemoryStream ms2 = new MemoryStream())
                {
                    st.CopyTo(ms2);
                    Diag.Net(Host(url), "ok");
                    return ms2.Length > 0 ? ms2.ToArray() : null;
                }
            }
            catch (Exception ex) { Diag.Net(Host(url), Why(ex)); return null; }
        }

        // v1.55: para o relatorio de diagnostico: so o nome do site e o resultado (sem o resto do endereco)
        static string Host(string url) { try { return new Uri(url).Host; } catch (Exception) { return "?"; } }
        static int Code(Exception ex)
        {
            WebException we = ex as WebException;
            HttpWebResponse r = we != null ? we.Response as HttpWebResponse : null;
            try { return r != null ? (int)r.StatusCode : 0; } catch (Exception) { return 0; }
        }
        static string Why(Exception ex)
        {
            int c = Code(ex);
            if (c > 0) return "HTTP " + c;
            WebException we = ex as WebException;
            return we != null ? we.Status.ToString() : ex.GetType().Name;
        }
        // v1.55: alguns sites (MSI, protegida pela Akamai) recusam (403) pedidos que nao parecem vir do navegador.
        // Tenta 1) como o navegador pede (cabecalhos completos e Referer), 2) com a identificacao do BunoTunner, 3) do jeito antigo.
        // So passa para o proximo jeito quando o site RECUSOU o pedido (401/403/406/429); o relatorio mostra qual funcionou.
        static readonly string[] Modes = { "as a browser", "as BunoTunner", "default" };
        static void Browserish(HttpWebRequest rq, bool api, string referer)
        {
            rq.Headers["Accept-Language"] = "en-US,en;q=0.9";
            rq.Headers["sec-ch-ua"] = "\"Chromium\";v=\"156\", \"Google Chrome\";v=\"156\", \"Not:A-Brand\";v=\"8\"";
            rq.Headers["sec-ch-ua-mobile"] = "?0";
            rq.Headers["sec-ch-ua-platform"] = "\"Windows\"";
            if (api)
            {
                rq.Accept = "application/json, text/plain, */*";
                rq.Headers["Sec-Fetch-Dest"] = "empty"; rq.Headers["Sec-Fetch-Mode"] = "cors"; rq.Headers["Sec-Fetch-Site"] = "same-origin";
            }
            else
            {
                rq.Accept = "text/html,application/xhtml+xml,application/xml;q=0.9,image/avif,image/webp,*/*;q=0.8";
                rq.Headers["Sec-Fetch-Dest"] = "document"; rq.Headers["Sec-Fetch-Mode"] = "navigate"; rq.Headers["Sec-Fetch-Site"] = "same-site"; rq.Headers["Sec-Fetch-User"] = "?1";
                rq.Headers["Upgrade-Insecure-Requests"] = "1";
            }
            if (!string.IsNullOrEmpty(referer)) rq.Referer = referer;
        }
        public static HttpWebResponse Open(string url, int ms, bool api, string referer)
        {
            Exception last = null;
            bool repetiu = false;
            for (int mode = 0; mode < Modes.Length; mode++)
            {
                try
                {
                    HttpWebRequest rq = Req(url, ms, mode == 1 ? WikiUA : null, "GET");
                    if (mode == 0) Browserish(rq, api, referer);
                    else if (mode == 1) rq.Accept = api ? "application/json" : "*/*";
                    HttpWebResponse rs = (HttpWebResponse)rq.GetResponse();
                    Diag.Net(Host(url), "ok (" + Modes[mode] + ")");
                    return rs;
                }
                catch (WebException ex)
                {
                    last = ex;
                    int c = Code(ex);
                    Diag.Net(Host(url), Modes[mode] + ": " + Why(ex) + (repetiu ? " (2nd attempt)" : ""));
                    try { if (ex.Response != null) ex.Response.Close(); } catch (Exception) { }
                    // v1.62: o site nao respondeu -> tenta mais uma vez do mesmo jeito; na 2a falha, desiste
                    if (SemConexao(ex)) { if (!repetiu) { repetiu = true; mode--; continue; } SemResposta = true; break; }
                    if (c != 401 && c != 403 && c != 406 && c != 429) break;
                }
            }
            throw last ?? new WebException("no response");
        }
        public static string GetApi(string url, string referer, int ms)
        {
            try
            {
                using (HttpWebResponse rs = Open(url, ms, true, referer))
                using (StreamReader sr = new StreamReader(rs.GetResponseStream(), Encoding.UTF8))
                    return sr.ReadToEnd();
            }
            catch (Exception) { return null; }
        }
        static string RefererFor(string url)
        {
            string h = Host(url).ToLowerInvariant();
            if (h == "msi.com" || h.EndsWith(".msi.com")) return "https://www.msi.com/";
            return null;
        }
        // a pagina existe? devolve o endereco final (depois dos redirecionamentos) ou null (404, erro...)
        public static string Resolve(string url, int ms)
        {
            foreach (string method in new string[] { "HEAD", "GET" })
            {
                try
                {
                    using (HttpWebResponse rs = (HttpWebResponse)Req(url, ms, null, method).GetResponse())
                        return rs.StatusCode == HttpStatusCode.OK ? rs.ResponseUri.AbsoluteUri : null;
                }
                catch (WebException ex)
                {
                    HttpWebResponse er = ex.Response as HttpWebResponse;
                    int sc = er != null ? (int)er.StatusCode : 0;
                    if (er != null) er.Close();
                    if (sc != 405 && sc != 501 && sc != 403) return null;   // HEAD recusado: tenta com GET
                }
                catch (Exception) { return null; }
            }
            return null;
        }
        public static void OpenUrl(IWin32Window owner, string url)
        {
            try { ProcessStartInfo psi = new ProcessStartInfo(url); psi.UseShellExecute = true; Proc.Open(psi); }
            catch (Exception ex) { MessageBox.Show(owner, "Could not open the browser: " + ex.Message, "BunoTunner"); }
        }
        public static void Reveal(string file) { try { Proc.Open("explorer.exe", "/select,\"" + file + "\""); } catch (Exception) { } }
        public static string Safe(string s)
        {
            string r = Regex.Replace(s ?? "", @"[\\/:*?""<>|]+", "_").Trim().Trim('.');
            return r.Length > 0 ? r : "motherboard";
        }
        static string Esc(string s) { return Uri.EscapeDataString(s ?? ""); }
        public static string Domain(string brand)
        {
            switch (brand ?? "")
            {
                case "ASUS": return "asus.com"; case "MSI": return "msi.com"; case "Gigabyte": return "gigabyte.com"; case "ASRock": return "asrock.com";
                case "Biostar": return "biostar.com.tw"; case "EVGA": return "evga.com"; case "Dell": return "dell.com"; case "Alienware": return "dell.com";
                case "HP": return "hp.com"; case "Lenovo": return "lenovo.com"; case "Acer": return "acer.com"; case "Supermicro": return "supermicro.com";
                case "Intel": return "intel.com"; case "Samsung": return "samsung.com"; case "Apple": return "apple.com"; case "Microsoft": return "microsoft.com";
                case "Toshiba": return "dynabook.com"; case "Fujitsu": return "fujitsu.com"; case "VAIO": return "vaio.com"; case "Sony": return "sony.com";
                case "ECS": return "ecs.com.tw"; case "Foxconn": return "foxconn.com"; case "Zotac": return "zotac.com"; case "NZXT": return "nzxt.com";
                case "Colorful": return "colorful.cn"; case "Positivo": return "positivotecnologia.com.br"; case "PCWare": return "pcware.com.br";
                case "AFOX": return "afox-corp.com"; case "Huananzhi": return "huananzhi.com"; case "MAXSUN": return "maxsun.com"; case "Razer": return "razer.com";
                case "Huawei": return "huawei.com"; case "Xiaomi": return "mi.com"; case "LG": return "lg.com"; case "Medion": return "medion.com";
                case "Avell": return "avell.com.br"; case "Multilaser": return "multilaser.com.br"; case "Framework": return "frame.work"; case "AMD": return "amd.com";
                case "Clevo": return "clevo.com.tw"; case "GPD": return "gpd.hk"; case "Minisforum": return "minisforum.com"; case "Beelink": return "bee-link.com";
                case "Chuwi": return "chuwi.com"; case "Onda": return "onda.cn";
            }
            return "";
        }
        // "\" no comeco da busca do DuckDuckGo abre direto o primeiro resultado
        static string Ducky(string q) { return "https://duckduckgo.com/?q=" + Uri.EscapeDataString("\\" + q); }
        public static bool MsiCodeOnly(string model) { return Regex.IsMatch((model ?? "").Trim(), @"^MS-\w+$", RegexOptions.IgnoreCase); }
        public static string MsiSlug(string model)
        {
            string m = Regex.Replace(model ?? "", @"\(MS-\w+\)", "", RegexOptions.IgnoreCase);
            return Regex.Replace(m, @"[^A-Za-z0-9]+", "-").Trim('-');
        }
        // marcas/modelos em que o BunoTunner le a lista de BIOS do site (nas outras, so uma busca no site oficial, com aviso)
        public static bool HasReader(MoboData d)
        {
            string b = d.Board ?? "";
            if (b.Length == 0) return false;
            if (d.Brand == "ASUS") return true;
            if (d.Brand == "MSI") return !MsiCodeOnly(b);
            if (d.Brand == "Gigabyte" || d.Brand == "ASRock") return !d.Laptop;
            return false;
        }
        // busca da BIOS so dentro do site oficial; marca sem site conhecido = "" (nao abre busca na internet inteira)
        public static string SearchBios(MoboData d)
        {
            string dm = Domain(d.Brand);
            return dm.Length > 0 ? Ducky("site:" + dm + " " + d.Model + " BIOS download") : "";
        }

        // ---- ASRock: /mb/AMD|Intel/<modelo>/ ; a lista de BIOS fica em BIOS.html (placas novas) ou BIOS1.html/BIOS2.html (antigas) ----
        static string AsrBase(MoboData d) { return "https://www.asrock.com/mb/" + (d.CpuVendor == "AMD" ? "AMD" : "Intel") + "/" + Esc((d.Board ?? "").Replace("/", "")) + "/"; }   // v1.75: "B550M-ITX/ac" fica em .../B550M-ITXac/
        static string AsrHash(MoboData d)
        {
            string h = TryGet(AsrBase(d) + "index.asp", 20000);
            if (h == null) return "BIOS";
            string first = null;
            foreach (Match m in Regex.Matches(h, @"value\s*=\s*[""']([^""']+)[""'][^>]*?onclick\s*=\s*[""']\s*window\.location\.hash\s*=\s*'(BIOS\w*)'", RegexOptions.IgnoreCase))
            {
                string label = m.Groups[1].Value.Trim(), hash = m.Groups[2].Value;
                if (first == null) first = hash;
                if (string.Equals(label, "BIOS", StringComparison.OrdinalIgnoreCase)) return hash;   // "BIOS (Pink Edition)" fica de fora
            }
            return first ?? "BIOS";
        }

        // ---- Gigabyte: /Motherboard/<modelo>-rev-XY redireciona para a pagina certa (ex.: rev-10-11); a lista fica em <pagina>/support ----
        static string GigaSlug(MoboData d) { return Regex.Replace(d.Board ?? "", @"[^A-Za-z0-9]+", "-").Trim('-'); }
        static string GigaProduct(MoboData d, out bool guessed)
        {
            guessed = true;
            List<string> revs = new List<string>();
            int known = 0;
            Match m = Regex.Match(d.RevRaw ?? "", @"(\d)\.(\w)");
            if (m.Success)
            {
                string a = m.Groups[1].Value, b = m.Groups[2].Value.ToLowerInvariant();
                revs.Add("-rev-" + a + b); if (b != "x") revs.Add("-rev-" + a + "x");
                known = revs.Count;
            }
            foreach (string r in new string[] { "", "-rev-10", "-rev-1x", "-rev-11", "-rev-12", "-rev-13", "-rev-20", "-rev-2x" }) if (!revs.Contains(r)) revs.Add(r);
            string slug = GigaSlug(d);
            if (slug.Length == 0) return null;
            for (int i = 0; i < revs.Count; i++)
            {
                string f = Resolve("https://www.gigabyte.com/Motherboard/" + slug + revs[i], 15000);
                if (f == null) continue;
                guessed = i >= known;
                f = f.Split('#', '?')[0].TrimEnd('/');
                if (f.EndsWith("/support", StringComparison.OrdinalIgnoreCase)) f = f.Substring(0, f.Length - 8);
                return f;
            }
            return null;
        }
        static string GigaRevLabel(string url)
        {
            Match m = Regex.Match(url ?? "", @"-rev-([0-9x\-]+)$", RegexOptions.IgnoreCase);
            if (!m.Success) return "";
            List<string> l = new List<string>();
            foreach (string p in m.Groups[1].Value.Split('-')) if (p.Length == 2) l.Add(p.Substring(0, 1) + "." + p.Substring(1));
            return l.Count > 0 ? "Rev. " + string.Join("/", l.ToArray()) : "";
        }

        // LookUp: pagina oficial da placa (roda em segundo plano: ASUS e Gigabyte precisam conferir o endereco)
        public static string ProductPage(MoboData d)
        {
            string b = d.Board ?? "";
            if (b.Length > 0)
            {
                if (d.Brand == "MSI" && !d.Laptop && !MsiCodeOnly(b)) return "https://www.msi.com/Motherboard/" + MsiSlug(b);
                if (d.Brand == "ASRock" && !d.Laptop) return AsrBase(d) + "index.asp";
                if (d.Brand == "Gigabyte" && !d.Laptop) { bool g; string p = GigaProduct(d, out g); if (p != null) return p; }
                if (d.Brand == "ASUS")
                {
                    string u = "https://www.asus.com/supportonly/" + Esc(b) + "/helpdesk_knowledge/";
                    if (Resolve(u, 15000) != null) return u;
                }
            }
            string dm = Domain(d.Brand);
            return Ducky((dm.Length > 0 ? "site:" + dm + " " : d.Brand + " ") + d.Model);
        }

        static IEnumerable<string> AsusNames(string b)
        {
            List<string> l = new List<string>();
            foreach (string s in new string[] { b, Regex.Replace(b, @"\s*\([^)]*\)", "").Trim(), b.Replace("(WI-FI)", "WIFI").Replace("(WIFI)", "WIFI") })
                if (s.Length > 0 && !l.Contains(s)) l.Add(s);
            return l;
        }

        static string Field(Dictionary<string, object> d, params string[] keys)
        {
            foreach (string k in keys)
            {
                object v;
                if (d.TryGetValue(k, out v) && v != null && !(v is Dictionary<string, object>) && !(v is List<object>))
                {
                    string s = Convert.ToString(v, CultureInfo.InvariantCulture).Trim();
                    if (s.Length > 0) return s;
                }
            }
            return "";
        }
        static string Mb(long bytes) { return (bytes / 1048576.0).ToString("0.##", CultureInfo.InvariantCulture) + " MB"; }
        // a MSI manda o tamanho em bytes (18311669); a ASUS ja manda "16.59 MB"
        static string FmtSize(string s)
        {
            long n;
            if (long.TryParse((s ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n > 100000) return Mb(n);
            return s ?? "";
        }
        static bool IsFileUrl(string s)
        {
            return s != null && s.StartsWith("http", StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(s, @"\.(zip|rar|7z|exe|cap|rom|bin)(\?|#|$)", RegexOptions.IgnoreCase);
        }
        // URL do arquivo no proprio objeto (MSI) ou num filho {"Global": "..."} (ASUS)
        static string UrlIn(Dictionary<string, object> d)
        {
            foreach (KeyValuePair<string, object> kv in d) { string s = kv.Value as string; if (IsFileUrl(s)) return s; }
            foreach (KeyValuePair<string, object> kv in d)
            {
                Dictionary<string, object> c = kv.Value as Dictionary<string, object>;
                if (c == null) continue;
                object g;
                if (c.TryGetValue("Global", out g) && IsFileUrl(g as string)) return (string)g;
                foreach (object v in c.Values) if (IsFileUrl(v as string)) return (string)v;
            }
            return null;
        }
        static readonly string[] Months = { "jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec" };
        const string DateRx = @"\d{4}[-/.]\d{1,2}[-/.]\d{1,2}|\d{1,2}[-/.]\d{1,2}[-/.]\d{4}|(?:Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec)[a-z]*\.?\s+\d{1,2},?\s+\d{4}|\d{1,2}\s+(?:Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec)[a-z]*\.?,?\s+\d{4}";
        public static DateTime ParseDate(string s)
        {
            s = s ?? "";
            int y, mo, da;
            Match m = Regex.Match(s, @"(\d{4})[-/.](\d{1,2})[-/.](\d{1,2})");
            if (m.Success && int.TryParse(m.Groups[1].Value, out y) && int.TryParse(m.Groups[2].Value, out mo) && int.TryParse(m.Groups[3].Value, out da))
                try { return new DateTime(y, mo, da); } catch (Exception) { }
            m = Regex.Match(s, @"(\d{1,2})[-/.](\d{1,2})[-/.](\d{4})");
            if (m.Success && int.TryParse(m.Groups[3].Value, out y) && int.TryParse(m.Groups[1].Value, out mo) && int.TryParse(m.Groups[2].Value, out da))
            {
                if (mo > 12) { int t = mo; mo = da; da = t; }
                try { return new DateTime(y, mo, da); } catch (Exception) { }
            }
            // datas em ingles: "Nov 17, 2026" (Gigabyte) ou "17 Nov 2026"
            m = Regex.Match(s, @"([A-Za-z]{3})[a-z]*\.?\s+(\d{1,2}),?\s+(\d{4})");
            if (!m.Success) { Match m2 = Regex.Match(s, @"(\d{1,2})\s+([A-Za-z]{3})[a-z]*\.?,?\s+(\d{4})"); if (m2.Success) m = Regex.Match(m2.Groups[2].Value + " " + m2.Groups[1].Value + " " + m2.Groups[3].Value, @"([A-Za-z]{3})\s+(\d{1,2})\s+(\d{4})"); }
            if (m.Success)
            {
                mo = Array.IndexOf(Months, m.Groups[1].Value.ToLowerInvariant()) + 1;
                if (mo > 0 && int.TryParse(m.Groups[2].Value, out da) && int.TryParse(m.Groups[3].Value, out y))
                    try { return new DateTime(y, mo, da); } catch (Exception) { }
            }
            return DateTime.MinValue;
        }
        static string NoTags(string s) { return Regex.Replace(Regex.Replace(s ?? "", "<[^>]+>", " "), @"\s+", " ").Trim(); }

        static void Walk(object o, List<BiosFile> outl, string ctx) { Walk(o, outl, ctx, 0); }
        // v1.66: limite de profundidade (o MiniJson ja corta em 64; aqui tambem, por seguranca)
        static void Walk(object o, List<BiosFile> outl, string ctx, int depth)
        {
            if (depth > 64) return;
            Dictionary<string, object> d = o as Dictionary<string, object>;
            if (d != null)
            {
                string url = UrlIn(d);
                string nm = Field(d, "Name", "type_title");
                if (nm.Length > 0 && url == null) ctx = nm;
                // v1.75: em notebooks ASUS o titulo da propria BIOS e "BIOS for ASUS EZ Flash Utility": o filtro das ferramentas jogava ela fora
                string title = Field(d, "Title", "download_title", "title", "FileName", "name");
                bool utility = Regex.IsMatch(ctx + " " + Regex.Replace(title, @"\bfor (ASUS )?EZ ?Flash\s*\d?( Utility)?", " ", RegexOptions.IgnoreCase), @"Utilit|Renamer|EZ ?Flash|Flashback|Tool|Driver|Manual", RegexOptions.IgnoreCase);
                if (url != null && !utility)
                {
                    BiosFile f = new BiosFile();
                    f.Url = url; f.Title = NoTags(title);
                    f.Version = NoTags(Field(d, "Version", "download_version", "version", "FileVersion", "biosVersion"));
                    f.Desc = NoTags(Field(d, "Description", "download_description", "description", "desc"));
                    f.DateText = Field(d, "ReleaseDate", "download_release", "release_date", "releaseDate", "date", "Date", "PublishDate");
                    f.Size = FmtSize(Field(d, "FileSize", "download_size", "size", "fileSize"));
                    f.Date = ParseDate(f.DateText);
                    f.Beta = Regex.IsMatch(f.Version + " " + f.Title + " " + f.Desc + " " + url, @"beta", RegexOptions.IgnoreCase);
                    bool dup = false;
                    foreach (BiosFile x in outl) if (string.Equals(x.Url, f.Url, StringComparison.OrdinalIgnoreCase)) { dup = true; if (x.Version.Length == 0) { x.Version = f.Version; x.Title = f.Title; x.Date = f.Date; x.DateText = f.DateText; x.Beta |= f.Beta; } }
                    if (!dup) outl.Add(f);
                }
                foreach (object v in d.Values) Walk(v, outl, ctx, depth + 1);
                return;
            }
            List<object> l = o as List<object>;
            if (l != null) foreach (object v in l) Walk(v, outl, ctx, depth + 1);
        }
        static void FromJson(string j, List<BiosFile> l) { object o = MiniJson.Parse(j); if (o != null) Walk(o, l, ""); }

        // ASRock e Gigabyte: links "/BIOS/" no HTML da pagina; versao, data, tamanho e "[Beta]" ficam no texto da linha, antes do link
        static void FromHtml(string h, List<BiosFile> l)
        {
            string s = h.Replace("\\u002F", "/").Replace("\\/", "/");
            int prevEnd = 0;
            // URLs entre aspas (href do HTML ou texto do JSON embutido); o nome pode ter espacos (ASRock)
            foreach (Match m in Regex.Matches(s, @"[""'](https?://[^""'<>]+?\.(?:zip|rar|7z|exe|cap|rom|bin)(?:\?[^""'<>]*)?)[""']", RegexOptions.IgnoreCase))
            {
                string u = m.Groups[1].Value.Replace("&amp;", "&").Replace(" ", "%20");
                if (u.IndexOf("/BIOS/", StringComparison.OrdinalIgnoreCase) < 0) continue;
                string file = u.Substring(u.LastIndexOf('/') + 1);
                int qm = file.IndexOf('?'); if (qm >= 0) file = file.Substring(0, qm);
                try { file = Uri.UnescapeDataString(file); } catch (Exception) { }
                if (Regex.IsMatch(file, @"Utilit|Tool|Renamer|Driver", RegexOptions.IgnoreCase)) continue;
                int a = Math.Max(prevEnd, m.Index - 900);
                if (m.Index - a < 60) a = Math.Max(0, m.Index - 400);
                string ctx = NoTags(s.Substring(a, m.Index - a));
                prevEnd = m.Index + m.Length;
                BiosFile f = new BiosFile(); f.Url = u; f.Title = file;
                Match v = Regex.Match(file, @"\(([^)]+)\)");                                   // ASRock: "B550M Steel Legend(4.00)ROM.zip"
                if (v.Success) f.Version = v.Groups[1].Value;
                else
                {
                    v = Regex.Match(file, @"_(f\d+[a-z]*)\.\w+$", RegexOptions.IgnoreCase);    // Gigabyte: "..._f20d.zip"
                    if (v.Success) f.Version = "F" + v.Groups[1].Value.Substring(1).ToLowerInvariant();
                }
                MatchCollection ds = Regex.Matches(ctx, DateRx);
                if (ds.Count > 0) { f.DateText = ds[ds.Count - 1].Value; f.Date = ParseDate(f.DateText); }
                MatchCollection ss = Regex.Matches(ctx, @"(\d+(?:[.,]\d+)?)\s?MB\b", RegexOptions.IgnoreCase);
                if (ss.Count > 0) f.Size = ss[ss.Count - 1].Groups[1].Value.Replace(',', '.') + " MB";
                string tail = ctx.Length > 400 ? ctx.Substring(ctx.Length - 400) : ctx;
                f.Desc = tail;   // v1.54: texto da linha (versao, data e descricao), usado para achar o AGESA
                f.Beta = Regex.IsMatch(file + " " + tail, @"beta", RegexOptions.IgnoreCase);
                string key = f.Version.Length > 0 ? f.Version : file;
                BiosFile old = null;
                foreach (BiosFile x in l) if (string.Equals(x.Version.Length > 0 ? x.Version : x.Title, key, StringComparison.OrdinalIgnoreCase)) old = x;
                if (old == null) l.Add(f);
                else if (file.IndexOf("ROM", StringComparison.OrdinalIgnoreCase) >= 0 && old.Title.IndexOf("ROM", StringComparison.OrdinalIgnoreCase) < 0) { old.Url = f.Url; old.Title = f.Title; }
            }
        }
        static List<BiosFile> Sorted(List<BiosFile> l)
        {
            // mais nova primeiro (sem data: mantem a ordem do site, que ja lista a mais nova no topo)
            List<BiosFile> o = new List<BiosFile>(l);
            for (int i = 1; i < o.Count; i++)
            {
                BiosFile k = o[i]; int j = i - 1;
                while (j >= 0 && o[j].Date < k.Date && k.Date != DateTime.MinValue) { o[j + 1] = o[j]; j--; }
                o[j + 1] = k;
            }
            return o;
        }
        // lista de BIOS no site do fabricante (so para HasReader = true)
        public static BiosFind Find(MoboData d)
        {
            BiosFind r = new BiosFind();
            string b = d.Board ?? "";
            SemResposta = false;
            try
            {
                if (d.Brand == "ASUS" && b.Length > 0)
                {
                    r.Page = "https://www.asus.com/supportonly/" + Esc(b) + "/helpdesk_bios/";
                    foreach (string m in AsusNames(b))
                    {
                        string j = TryGet("https://www.asus.com/support/api/product.asmx/GetPDBIOS?website=global&pdhashedid=&cpu=&model=" + Esc(m), 20000);
                        if (j != null) FromJson(j, r.Files);
                        if (r.Files.Count > 0) { r.Page = "https://www.asus.com/supportonly/" + Esc(m) + "/helpdesk_bios/"; break; }
                    }
                }
                else if (d.Brand == "MSI" && b.Length > 0 && !MsiCodeOnly(b))
                {
                    r.Page = "https://www.msi.com/Motherboard/" + MsiSlug(b) + "/support#bios";
                    string j = GetApi("https://www.msi.com/api/v1/product/support/panel?product=" + Esc(MsiSlug(b)) + "&type=bios", r.Page.Replace("#bios", ""), 20000);   // v1.55: a MSI recusava o pedido (403)
                    if (j != null) FromJson(j, r.Files);
                }
                else if (d.Brand == "Gigabyte" && !d.Laptop && b.Length > 0)
                {
                    bool guessed;
                    string prod = GigaProduct(d, out guessed);
                    if (prod != null)
                    {
                        r.Page = prod + "/support#support-dl-bios";
                        r.Rev = GigaRevLabel(prod); r.RevGuess = guessed; Match rw = Regex.Match(d.RevRaw ?? "", @"\d\.\w"); r.RevWin = rw.Success ? rw.Value : "";
                        string h = TryGet(prod + "/support", 30000);
                        if (h != null) FromHtml(h, r.Files);
                    }
                }
                else if (d.Brand == "ASRock" && !d.Laptop && b.Length > 0)
                {
                    string hash = AsrHash(d);
                    r.Page = AsrBase(d) + "index.asp#" + hash;
                    string h = TryGet(AsrBase(d) + hash + ".html", 25000);
                    if (h != null) FromHtml(h, r.Files);
                    if (r.Files.Count == 0 && hash != "BIOS1")
                    {
                        h = TryGet(AsrBase(d) + "BIOS1.html", 25000);
                        if (h != null) { FromHtml(h, r.Files); if (r.Files.Count > 0) r.Page = AsrBase(d) + "index.asp#BIOS1"; }
                    }
                }
            }
            catch (Exception) { }
            if (r.Page.Length == 0) { r.Page = SearchBios(d); r.Search = true; }
            r.SemResposta = r.Files.Count == 0 && SemResposta;   // v1.62
            r.Files = Sorted(r.Files);
            return r;
        }
        public static string BiosDir(MoboData d)
        {
            string dir = Path.Combine(Path.Combine(Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"), "BunoTunner"), "BIOS"), Safe(d.Model));
            try { Directory.CreateDirectory(dir); } catch (Exception) { }
            return dir;
        }
        // download com a identificacao de navegador (alguns servidores dos fabricantes recusam programas)
        public static string Download(BiosFile f, MoboData d, Action<string> log)
        {
            string name = "";
            try { string p = new Uri(f.Url).AbsolutePath; name = Uri.UnescapeDataString(p.Substring(p.LastIndexOf('/') + 1)); } catch (Exception) { }
            name = Safe(name);
            if (name == "motherboard" || name.IndexOf('.') < 0) name = Safe(d.Model + "_BIOS_" + f.Version) + ".zip";
            string dst = Path.Combine(BiosDir(d), name), part = dst + ".part";
            try
            {
                using (HttpWebResponse rs = Open(f.Url, 30000, false, RefererFor(f.Url)))   // v1.55: mesmo cuidado do 403 no download
                using (Stream st = rs.GetResponseStream())
                using (FileStream fs = new FileStream(part, FileMode.Create, FileAccess.Write))
                {
                    long total = rs.ContentLength, have = 0; byte[] buf = new byte[81920]; int n; DateTime last = DateTime.MinValue;
                    while ((n = st.Read(buf, 0, buf.Length)) > 0)
                    {
                        fs.Write(buf, 0, n); have += n;
                        if (log != null && (DateTime.UtcNow - last).TotalMilliseconds > 400)
                        {
                            last = DateTime.UtcNow;
                            log(total > 0 ? (have * 100 / total) + "%  (" + Mb(have) + " / " + Mb(total) + ")" : Mb(have));
                        }
                    }
                    if (total > 0 && have < total) throw new IOException("the download stopped midway");
                }
            }
            catch (Exception) { try { File.Delete(part); } catch (Exception) { } throw; }   // v1.71: nao deixa o ".part" na pasta
            if (File.Exists(dst)) File.Delete(dst);
            File.Move(part, dst);
            return dst;
        }
    }

    // logotipo da marca da placa-mae: Wikidata (logo oficial), Wikipedia e por ultimo o icone do site. Fica guardado em %LOCALAPPDATA%\BunoTunner\logos
    static class MoboLogo
    {
        static string Dir() { return Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BunoTunner"), "logos"); }
        static string WikiTitle(string b)
        {
            switch (b)
            {
                case "ASUS": return "Asus"; case "MSI": return "Micro-Star International"; case "Gigabyte": return "Gigabyte Technology"; case "ASRock": return "ASRock";
                case "Biostar": return "Biostar"; case "EVGA": return "EVGA Corporation"; case "HP": return "HP Inc."; case "Acer": return "Acer Inc."; case "Apple": return "Apple Inc.";
                case "ECS": return "Elitegroup Computer Systems"; case "Colorful": return "Colorful Group"; case "Positivo": return "Positivo Tecnologia"; case "Razer": return "Razer Inc.";
                case "LG": return "LG Electronics"; case "Samsung": return "Samsung Electronics"; case "Toshiba": return "Dynabook Inc."; case "Zotac": return "Zotac";
                case "Framework": return "Framework Computer"; case "AMD": return "AMD";
            }
            return b;
        }
        public static Bitmap Get(string brand, out bool plate)
        {
            plate = false;
            if (string.IsNullOrEmpty(brand)) return null;
            string f = Path.Combine(Dir(), MoboWeb.Safe(brand).ToLowerInvariant() + ".png");
            Bitmap b = null;
            try { if (File.Exists(f) && new FileInfo(f).Length > 0) b = Load(File.ReadAllBytes(f), false); } catch (Exception) { b = null; }
            if (b == null)
            {
                b = Load(Wikidata(brand), true) ?? Load(Wiki(brand), true) ?? Load(Favicon(brand), true);
                if (b != null) try { Directory.CreateDirectory(Dir()); b.Save(f, ImageFormat.Png); } catch (Exception) { }
            }
            if (b != null) plate = Dark(b);
            return b;
        }
        static Bitmap Load(byte[] data, bool trim)
        {
            if (data == null || data.Length < 64) return null;
            try
            {
                using (MemoryStream ms = new MemoryStream(data))
                using (Image im = Image.FromStream(ms))
                {
                    if (im.Width < 48 && im.Height < 48) return null;   // icone generico pequeno (site sem icone grande)
                    Bitmap b = new Bitmap(im);
                    return trim ? Trim(b) : b;
                }
            }
            catch (Exception) { return null; }
        }
        // corta a margem transparente para o logo ocupar o quadro
        static Bitmap Trim(Bitmap b)
        {
            int x0 = b.Width, y0 = b.Height, x1 = -1, y1 = -1;
            for (int y = 0; y < b.Height; y++)
                for (int x = 0; x < b.Width; x++)
                    if (b.GetPixel(x, y).A > 16) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
            if (x1 < 0 || (x0 == 0 && y0 == 0 && x1 == b.Width - 1 && y1 == b.Height - 1)) return b;
            Bitmap c = b.Clone(new Rectangle(x0, y0, x1 - x0 + 1, y1 - y0 + 1), PixelFormat.Format32bppArgb);
            b.Dispose();
            return c;
        }
        // logo escuro e transparente: nos temas escuros ganha um fundo claro para aparecer
        static bool Dark(Bitmap b)
        {
            long n = 0, lum = 0, all = 0;
            int step = Math.Max(1, Math.Max(b.Width, b.Height) / 120);
            for (int y = 0; y < b.Height; y += step)
                for (int x = 0; x < b.Width; x += step)
                {
                    Color c = b.GetPixel(x, y); all++;
                    if (c.A > 128) { n++; lum += (c.R * 299 + c.G * 587 + c.B * 114) / 1000; }
                }
            if (n == 0 || all == 0) return false;
            if (n * 10 > all * 9) return false;   // imagem com fundo proprio
            return lum / n < 110;
        }
        static string FirstString(object o, params string[] path)
        {
            foreach (string k in path)
            {
                Dictionary<string, object> d = o as Dictionary<string, object>;
                List<object> l = o as List<object>;
                if (d != null) { object v; if (!d.TryGetValue(k, out v)) return null; o = v; }
                else if (l != null) { int i; if (!int.TryParse(k, out i) || i >= l.Count) return null; o = l[i]; }
                else return null;
            }
            return o as string;
        }
        static byte[] Wikidata(string brand)
        {
            string j = MoboWeb.TryGet("https://www.wikidata.org/w/api.php?action=wbgetentities&format=json&props=claims&sites=enwiki&normalize=1&titles=" + Uri.EscapeDataString(WikiTitle(brand)), 15000, MoboWeb.WikiUA);
            Dictionary<string, object> root = MiniJson.Parse(j) as Dictionary<string, object>;
            if (root == null) return null;
            object ents;
            if (!root.TryGetValue("entities", out ents) || !(ents is Dictionary<string, object>)) return null;
            foreach (object e in ((Dictionary<string, object>)ents).Values)
            {
                string file = FirstString(e, "claims", "P154", "0", "mainsnak", "datavalue", "value");
                if (string.IsNullOrEmpty(file)) continue;
                return MoboWeb.TryBytes("https://commons.wikimedia.org/wiki/Special:FilePath/" + Uri.EscapeDataString(file) + "?width=400", 20000, MoboWeb.WikiUA);
            }
            return null;
        }
        static byte[] Wiki(string brand)
        {
            string j = MoboWeb.TryGet("https://en.wikipedia.org/w/api.php?action=query&format=json&prop=pageimages&piprop=thumbnail%7Cname&pithumbsize=400&pilicense=any&redirects=1&titles=" + Uri.EscapeDataString(WikiTitle(brand)), 15000, MoboWeb.WikiUA);
            Dictionary<string, object> root = MiniJson.Parse(j) as Dictionary<string, object>;
            if (root == null) return null;
            object q, pages;
            if (!root.TryGetValue("query", out q) || !(q is Dictionary<string, object>) || !((Dictionary<string, object>)q).TryGetValue("pages", out pages) || !(pages is Dictionary<string, object>)) return null;
            foreach (object p in ((Dictionary<string, object>)pages).Values)
            {
                string name = FirstString(p, "pageimage") ?? "", src = FirstString(p, "thumbnail", "source");
                if (string.IsNullOrEmpty(src)) continue;
                if (name.IndexOf("logo", StringComparison.OrdinalIgnoreCase) < 0 && !name.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)) continue;   // foto do predio etc.
                return MoboWeb.TryBytes(src, 20000, MoboWeb.WikiUA);
            }
            return null;
        }
        static byte[] Favicon(string brand)
        {
            string dm = MoboWeb.Domain(brand);
            if (dm.Length == 0) dm = Regex.Replace(brand.ToLowerInvariant(), @"[^a-z0-9]", "") + ".com";
            return MoboWeb.TryBytes("https://www.google.com/s2/favicons?domain=" + Uri.EscapeDataString(dm) + "&sz=256", 15000, null);
        }
    }
}
