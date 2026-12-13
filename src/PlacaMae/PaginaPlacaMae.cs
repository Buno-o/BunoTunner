// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Pagina da placa-mae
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
    // pagina da placa-mae (mesmo estilo das paginas da CPU e da GPU)
    class MoboPage : Panel
    {
        readonly BrandHeader hdr = new BrandHeader();
        readonly ListView lv = new XpList();
        readonly LTip tip = new LTip();
        XpButton bCopy; Label lblMsg;
        MoboData data; bool loaded, busy;
        ListViewItem agesaItem;   // v1.54

        public MoboPage()
        {
            Size = new Size(676, 586); Dock = DockStyle.Fill;
            XpGroup g = new XpGroup(); g.Title = "Especificações da placa-mãe"; g.Dock = DockStyle.Fill; g.Padding = new Padding(10, 22, 10, 40);
            lv.Dock = DockStyle.Fill; lv.View = View.Details; lv.FullRowSelect = true; lv.GridLines = true;
            lv.BackColor = Xp.EditBg; lv.Font = Xp.Ui;
            lv.Columns.Add("Propriedade", 250); lv.Columns.Add("Valor", 380);
            lv.Items.Add(new ListViewItem(new string[] { "Lendo informações da placa-mãe...", "" }));
            g.Controls.Add(lv);
            hdr.Dock = DockStyle.Top; hdr.HasExtra = true; hdr.Extra.Text = "BIOS"; g.Controls.Add(hdr);
            bCopy = new XpButton(); bCopy.Text = "Copiar tudo"; bCopy.SetBounds(10, 0, 110, 24); bCopy.Anchor = AnchorStyles.Bottom | AnchorStyles.Left; g.Controls.Add(bCopy);
            lblMsg = new Label(); lblMsg.Tag = "nolang"; lblMsg.BackColor = Color.Transparent; lblMsg.Font = Xp.Ui; lblMsg.ForeColor = Xp.Dim;
            lblMsg.AutoSize = false; lblMsg.AutoEllipsis = true; lblMsg.TextAlign = ContentAlignment.MiddleLeft;
            lblMsg.SetBounds(128, 0, 520, 24); lblMsg.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right; g.Controls.Add(lblMsg);
            g.Resize += delegate { int y = g.Height - 32; bCopy.Top = y; lblMsg.Top = y; lblMsg.Width = Math.Max(60, g.Width - lblMsg.Left - 10); };
            Controls.Add(g);
            tip.SetToolTip(hdr.Look, "Abre a página oficial da placa-mãe no site do fabricante");
            tip.SetToolTip(hdr.Extra, "BIOS mais recente\nProcura no site do fabricante a BIOS mais nova desta placa (inclusive beta) e baixa para Downloads\\BunoTunner\\BIOS. Só baixa: a atualização é feita pela própria BIOS (EZ Flash, M-Flash, Q-Flash, Instant Flash...).");
            hdr.Look.Click += delegate { LookUp(); };
            hdr.Extra.Click += delegate { LatestBios(); };
            bCopy.Click += delegate
            {
                StringBuilder sb = new StringBuilder();
                foreach (ListViewItem it in lv.Items) sb.AppendLine(it.Text + ": " + it.SubItems[1].Text);
                try { Clipboard.SetText(sb.ToString()); } catch (Exception) { }
            };
        }

        void Msg(string t, bool err) { lblMsg.ForeColor = err ? Xp.Bad : Xp.Dim; lblMsg.Text = t; tip.SetToolTip(lblMsg, t); }
        void Ui(Action a) { try { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); } catch (Exception) { } }

        public void LoadOnce() { if (loaded) return; loaded = true; Collect(); }
        public void Reload() { if (loaded) Collect(); }
        void Collect()
        {
            Th.ThreadPool.QueueUserWorkItem(delegate
            {
                MoboData d;
                Stopwatch sw = Stopwatch.StartNew();
                try { d = MoboInfo.Collect(); }
                catch (Exception ex) { d = new MoboData(); d.Rows.Add(new string[] { "Erro ao ler a placa-mãe", ex.Message }); }
                Diag.Time("Placa-mãe — leitura (página)", sw.ElapsedMilliseconds);
                Ui(delegate { Fill(d); });
                // v1.54: AGESA que a BIOS nao informa: procura na descricao da BIOS instalada no site do fabricante (so le a lista, nao baixa nada)
                if (d.CpuVendor == "AMD" && d.Agesa.Length == 0 && MoboWeb.HasReader(d))
                {
                    string src = "", a = "";
                    try { a = FwScan.VendorCached(d, out src); } catch (Exception) { a = ""; }
                    if (a.Length > 0) Ui(delegate { SetAgesa(d, a, src); });
                }
                // logotipo pela internet depois, sem segurar a lista
                if (d.Brand.Length > 0 && Brands.Logo(d.Brand) == null)
                {
                    bool plate; Bitmap b = null;
                    try { b = MoboLogo.Get(d.Brand, out plate); } catch (Exception) { plate = false; }
                    if (b != null) Ui(delegate { hdr.LogoImg = b; hdr.LogoPlate = plate; hdr.Invalidate(); });
                }
            });
        }
        void Fill(MoboData d)
        {
            data = d;
            hdr.Set(d.Brand, d.Model, d.Head);
            lv.BeginUpdate();
            lv.Items.Clear();
            agesaItem = null;
            foreach (string[] r in d.Rows)
            {
                ListViewItem it = new ListViewItem(r);
                if (r[0] == "Versão do AGESA (AMD)") agesaItem = it;
                string v = r.Length > 1 ? r[1] : "";
                if (r[0].StartsWith("---")) it.ForeColor = Xp.GroupText;
                else if (v.StartsWith("Ligado")) it.ForeColor = Xp.Good;
                else if (v.StartsWith("Desligado")) it.ForeColor = Xp.Bad;
                else if (v.StartsWith("Indisponível")) it.ForeColor = Xp.Dim;
                lv.Items.Add(it);
            }
            lv.EndUpdate();
        }

        // v1.54: AGESA achado na descricao da BIOS no site do fabricante (mostra de onde veio)
        void SetAgesa(MoboData d, string a, string src)
        {
            if (d != data) return;
            d.Agesa = a; d.AgesaSrc = src;
            if (agesaItem != null && agesaItem.SubItems.Count > 1) agesaItem.SubItems[1].Text = a + (src.Length > 0 ? " — " + src : "");
            for (int i = 0; i < d.Head.Count; i++) if (d.Head[i][0] == "Data da BIOS") { d.Head[i] = new string[] { "AGESA", FwScan.Ver(a) }; break; }   // v1.64: so a versao no cabecalho
            hdr.Set(d.Brand, d.Model, d.Head);
        }

        // LookUp: ASUS e Gigabyte conferem o endereco pela internet (segundo plano)
        void LookUp()
        {
            if (data == null) return;
            MoboData d = data;
            hdr.Look.Enabled = false;
            Th.ThreadPool.QueueUserWorkItem(delegate
            {
                string u = null;
                try { u = MoboWeb.ProductPage(d); } catch (Exception) { }
                Ui(delegate { hdr.Look.Enabled = true; if (!string.IsNullOrEmpty(u)) MoboWeb.OpenUrl(this, u); });
            });
        }

        // marca/modelo sem leitor de BIOS: aviso; com site oficial conhecido, oferece uma busca SO dentro dele
        void OtherBrand(MoboData d)
        {
            string dm = MoboWeb.Domain(d.Brand);
            string who = (d.Brand.Length > 0 ? d.Brand + " " : "") + d.Model;
            if (dm.Length == 0)
            {
                Dlg.Show(this, Lang.Pick(
                    "O BunoTunner não consegue ler a lista de BIOS de " + who.Trim() + " e não conhece o site oficial desta marca.\n\nPor segurança, nada foi aberto: uma busca na internet pode levar a sites de terceiros com BIOS modificada ou falsa. Procure a BIOS só no site oficial do fabricante da placa.",
                    "BunoTunner can't read the BIOS list for " + who.Trim() + " and doesn't know this brand's official website.\n\nFor safety, nothing was opened: a web search may lead to third-party sites with modified or fake BIOS files. Look for the BIOS only on the board maker's official website."),
                    "BunoTunner", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (Dlg.Show(this, Lang.Pick(
                    "O BunoTunner não consegue ler a lista de BIOS de " + who.Trim() + " sozinho.\n\nPosso abrir uma busca no site oficial (" + dm + ") pelo modelo, mas a página que abrir pode NÃO ser a de download da BIOS. Confira o modelo exato e a versão antes de baixar qualquer arquivo.\n\nAbrir a busca no site oficial?",
                    "BunoTunner can't read the BIOS list for " + who.Trim() + " by itself.\n\nI can open a search on the official website (" + dm + ") for the model, but the page that opens may NOT be the BIOS download page. Check the exact model and version before downloading any file.\n\nOpen the search on the official website?"),
                    "BunoTunner", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                MoboWeb.OpenUrl(this, MoboWeb.SearchBios(d));
        }

        void LatestBios()
        {
            if (busy || data == null) return;
            MoboData d = data;
            if (!MoboWeb.HasReader(d)) { OtherBrand(d); return; }
            busy = true; hdr.Extra.Enabled = false;
            Msg(Lang.Pick("Procurando a BIOS mais recente no site da ", "Looking for the latest BIOS on the website of ") + d.Brand + "...", false);
            Th.ThreadPool.QueueUserWorkItem(delegate
            {
                BiosFind r = null;
                try { r = MoboWeb.Find(d); } catch (Exception) { }
                if (r == null) { r = new BiosFind(); r.Page = MoboWeb.SearchBios(d); r.Search = true; }
                Ui(delegate { Offer(d, r); });
            });
        }
        string RevNote(BiosFind r)
        {
            if (r.Rev.Length == 0) return "";
            return r.RevGuess
                ? Lang.Pick("Atenção: o Windows não informou a revisão da placa; usei a página da " + r.Rev + ". Confira na etiqueta da placa (Rev. x.x) se é a mesma: BIOS de outra revisão pode não servir.\n",
                            "Note: Windows didn't report the board revision; I used the " + r.Rev + " page. Check the board's label (Rev. x.x) to confirm it matches: a BIOS for another revision may not fit.\n")
                : Lang.Pick("Página da revisão: ", "Revision page: ") + r.Rev + "\n";
        }
        void Offer(MoboData d, BiosFind r)
        {
            List<BiosFile> l = r.Files;
            if (l.Count == 0)
            {
                Msg("", false);
                busy = false; hdr.Extra.Enabled = true;
                if (r.Page.Length == 0) { OtherBrand(d); return; }
                if (r.SemResposta && !r.Search)   // v1.62: o site nao respondeu nas 2 tentativas
                {
                    if (Dlg.Show(this, Lang.Pick("O site da " + d.Brand + " não respondeu (2 tentativas).\n", "The " + d.Brand + " website did not respond (2 attempts).\n") + RevNote(r)
                            + Lang.Pick("\nAbrir a página oficial de BIOS da placa para baixar manualmente?", "\nOpen the board's official BIOS page to download it manually?"),
                            "BunoTunner", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                        MoboWeb.OpenUrl(this, r.Page);
                    return;
                }
                string t = Lang.Pick("Não consegui ler a lista de BIOS do site da " + d.Brand + " automaticamente.\n", "I could not read the BIOS list from the " + d.Brand + " website automatically.\n")
                    + RevNote(r)
                    + (r.Search
                        ? Lang.Pick("\nPosso abrir uma busca no site oficial, mas a página pode NÃO ser a de download da BIOS: confira o modelo e a versão antes de baixar.\n\nAbrir?", "\nI can open a search on the official website, but the page may NOT be the BIOS download page: check the model and version before downloading.\n\nOpen it?")
                        : Lang.Pick("\nAbrir a página oficial de BIOS da placa para baixar por lá?", "\nOpen the board's official BIOS page to download it there?"));
                if (Dlg.Show(this, t, "BunoTunner", MessageBoxButtons.YesNo, r.Search ? MessageBoxIcon.Warning : MessageBoxIcon.Question) == DialogResult.Yes) MoboWeb.OpenUrl(this, r.Page);
                return;
            }
            BiosFile f = l[0], stable = null;
            foreach (BiosFile x in l) if (!x.Beta) { stable = x; break; }
            Func<BiosFile, string> desc = delegate(BiosFile x)
            {
                string v = x.Version.Length > 0 ? x.Version : x.Title;
                return v + (x.Beta ? " (BETA)" : "") + (x.Date != DateTime.MinValue ? " — " + x.Date.ToString(Lang.Cur == 1 ? "yyyy-MM-dd" : "dd/MM/yyyy") : (x.DateText.Length > 0 ? " — " + x.DateText : "")) + (x.Size.Length > 0 ? " — " + x.Size : "");
            };
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(Lang.Pick("BIOS mais recente de ", "Latest BIOS for ") + d.Model + ":");
            sb.AppendLine();
            sb.AppendLine("   " + desc(f));
            if (f.Beta && stable != null) sb.AppendLine(Lang.Pick("   Última estável: ", "   Latest stable: ") + desc(stable));
            sb.AppendLine(Lang.Pick("   Instalada agora: ", "   Installed now: ") + d.BiosVer + (d.BiosDate.Length > 0 ? " — " + d.BiosDate : ""));
            sb.AppendLine();
            string rn = RevNote(r);
            if (rn.Length > 0) sb.Append(rn);
            if (f.Beta) sb.AppendLine(Lang.Pick("Atenção: é uma BIOS beta (de teste).", "Note: this is a beta (test) BIOS."));
            sb.AppendLine(Lang.Pick("O BunoTunner só baixa o arquivo; a atualização é feita pela própria BIOS (EZ Flash, M-Flash, Q-Flash, Instant Flash...).",
                "BunoTunner only downloads the file; the update is done by the BIOS itself (EZ Flash, M-Flash, Q-Flash, Instant Flash...)."));
            sb.AppendLine();
            sb.Append(Lang.Pick("Sim = baixar para Downloads\\BunoTunner\\BIOS\nNão = abrir a página oficial de BIOS", "Yes = download to Downloads\\BunoTunner\\BIOS\nNo = open the official BIOS page"));
            DialogResult res = Dlg.Show(this, sb.ToString(), "BunoTunner", MessageBoxButtons.YesNoCancel, r.RevGuess ? MessageBoxIcon.Warning : MessageBoxIcon.Question);
            if (res == DialogResult.No) MoboWeb.OpenUrl(this, r.Page);
            if (res != DialogResult.Yes) { Msg("", false); busy = false; hdr.Extra.Enabled = true; return; }
            Msg(Lang.Pick("Baixando a BIOS ", "Downloading BIOS ") + (f.Version.Length > 0 ? f.Version : f.Title) + "...", false);
            Th.ThreadPool.QueueUserWorkItem(delegate
            {
                string file = null, err = null;
                try { file = MoboWeb.Download(f, d, delegate(string s) { Ui(delegate { Msg(Lang.Pick("Baixando a BIOS: ", "Downloading the BIOS: ") + s, false); }); }); }
                catch (Exception ex) { err = ex.Message; }
                Ui(delegate
                {
                    busy = false; hdr.Extra.Enabled = true;
                    if (file != null) { Msg(Lang.Pick("BIOS baixada: ", "BIOS downloaded: ") + file, false); MoboWeb.Reveal(file); }
                    else
                    {
                        Msg(Lang.Pick("Falha ao baixar a BIOS.", "BIOS download failed."), true);
                        if (Dlg.Show(this, Lang.Pick("Não foi possível baixar a BIOS: ", "Could not download the BIOS: ") + err + Lang.Pick("\n\nAbrir a página oficial de BIOS para baixar por lá?", "\n\nOpen the official BIOS page to download it there?"),
                                "BunoTunner", MessageBoxButtons.YesNo, MessageBoxIcon.Error) == DialogResult.Yes)
                            MoboWeb.OpenUrl(this, r.Page);
                    }
                });
            });
        }
    }
}
