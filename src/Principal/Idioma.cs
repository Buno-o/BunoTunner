// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Traducao portugues -> ingles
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
    static class Lang
    {
        public static int Cur;   // 0 = portugues, 1 = ingles
        public static int Count { get { return en.Count; } }   // v1.59: textos na tabela (relatorio de diagnostico)
        [ThreadStatic] public static bool ForcePt;   // v1.55: linha do relatorio de diagnostico: textos sempre em portugues (para o desenvolvedor)
        public static List<LTip> Tips = new List<LTip>();
        public static event Action Changed;
        static Dictionary<string, string> en = new Dictionary<string, string>();
        static Dictionary<char, string[]> byFirst = new Dictionary<char, string[]>();
        static Dictionary<string, string> cache = new Dictionary<string, string>();
        static List<WeakReference> menus = new List<WeakReference>();
        sealed class Holder { public string Src, Shown; public bool Hooked; }
        static ConditionalWeakTable<object, Holder> hold = new ConditionalWeakTable<object, Holder>();
        static bool busy;
        static Timer sweeper;

        // le a tabela: uma traducao por linha (portugues TAB ingles), \\n = quebra de linha, # = comentario; a ultima repetida vale
        static void Load(string text)
        {
            foreach (string line in text.Split('\n'))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                int t = line.IndexOf('\t');
                if (t <= 0) continue;
                en[Unesc(line.Substring(0, t))] = Unesc(line.Substring(t + 1));
            }
        }
        static string Unesc(string s)
        {
            if (s.IndexOf('\\') < 0) return s;
            StringBuilder sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\\' && i + 1 < s.Length)
                {
                    char n = s[++i];
                    sb.Append(n == 'n' ? '\n' : n == 't' ? '\t' : n == 'r' ? '\r' : n);   // \\ e \# viram o proprio caractere
                    continue;
                }
                sb.Append(c);
            }
            return sb.ToString();
        }
        static Lang()
        {
            Load(Res.Text("Traducao.txt"));   // v1.59: tabela em src/Recursos/Traducao.txt (antes ~2.000 linhas aqui no codigo)
            Dictionary<char, List<string>> tmp = new Dictionary<char, List<string>>();
            foreach (string k in en.Keys)
            {
                if (k.Length == 0 || k == en[k]) continue;
                List<string> l;
                if (!tmp.TryGetValue(k[0], out l)) { l = new List<string>(); tmp[k[0]] = l; }
                l.Add(k);
            }
            foreach (KeyValuePair<char, List<string>> kv in tmp)
            {
                kv.Value.Sort(delegate(string a, string b) { return b.Length != a.Length ? b.Length.CompareTo(a.Length) : string.CompareOrdinal(a, b); });
                byFirst[kv.Key] = kv.Value.ToArray();
            }
        }

        public static void Init()
        {
            string v = Settings.Get("lang", "auto");
            if (v == "pt") Cur = 0;
            else if (v == "en") Cur = 1;
            else Cur = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLower() == "pt" ? 0 : 1;
            lock (cache) cache.Clear();
        }

        static bool IsW(char c) { return char.IsLetterOrDigit(c); }

        // traduz um texto qualquer (inteiro ou so trechos conhecidos dele); em portugues devolve o proprio texto
        public static string Pick(string pt, string en_) { return Cur == 1 && !ForcePt ? en_ : pt; }

        public static string T(string pt)
        {
            if (Cur == 0 || ForcePt || string.IsNullOrEmpty(pt)) return pt;
            string r;
            if (en.TryGetValue(pt, out r)) return r;
            lock (cache) { if (cache.TryGetValue(pt, out r)) return r; }
            r = Frag(pt);
            lock (cache) { if (cache.Count > 6000) cache.Clear(); cache[pt] = r; }
            return r;
        }

        static string Frag(string s)
        {
            StringBuilder sb = null;
            int last = 0, i = 0, n = s.Length;
            while (i < n)
            {
                string[] ks;
                if (byFirst.TryGetValue(s[i], out ks) && !(i > 0 && IsW(s[i - 1]) && IsW(s[i])))
                {
                    string hit = null;
                    for (int j = 0; j < ks.Length; j++)
                    {
                        string k = ks[j];
                        if (i + k.Length > n) continue;
                        if (string.CompareOrdinal(s, i, k, 0, k.Length) != 0) continue;
                        int e = i + k.Length;
                        if (IsW(k[k.Length - 1]) && e < n && IsW(s[e])) continue;
                        hit = k; break;
                    }
                    if (hit != null)
                    {
                        if (sb == null) sb = new StringBuilder(n + 24);
                        sb.Append(s, last, i - last).Append(en[hit]);
                        i += hit.Length; last = i;
                        continue;
                    }
                }
                i++;
            }
            if (sb == null) return s;
            sb.Append(s, last, n - last);
            return sb.ToString();
        }

        static Holder H(object k) { return hold.GetValue(k, delegate(object o) { return new Holder(); }); }

        // guarda o texto original (portugues) e mostra a versao no idioma atual
        static void Tx(object key, string cur, Action<string> set)
        {
            if (string.IsNullOrEmpty(cur)) return;
            Holder h;
            if (!hold.TryGetValue(key, out h))
            {
                string t0 = T(cur);
                if (t0 == cur) return;
                h = H(key); h.Src = cur; h.Shown = t0;
                Put(set, t0);
                return;
            }
            // o texto na tela pode ser a traducao que NOS mesmos colocamos no idioma anterior (h.Shown): nao e texto novo
            if (h.Src == null || (cur != h.Src && cur != h.Shown && cur != T(h.Src))) h.Src = cur;
            string t = T(h.Src);
            h.Shown = t;
            if (t != cur) Put(set, t);
        }

        static void Put(Action<string> set, string t)
        {
            bool was = busy;
            busy = true;
            try { set(t); } finally { busy = was; }
        }

        // acompanha mudancas de texto feitas pelo programa depois (mensagens de status, resultados...)
        static void Hook(Control c)
        {
            Holder h = H(c);
            if (h.Hooked) return;
            h.Hooked = true;
            c.TextChanged += delegate
            {
                if (busy) return;
                string cur = c.Text;
                if (string.IsNullOrEmpty(cur)) return;
                Holder hc = H(c); hc.Src = cur; hc.Shown = cur;
                if (Cur == 0) return;
                string t = T(cur);
                if (t != cur) { hc.Shown = t; Put(delegate(string x) { c.Text = x; }, t); if (c is Form) c.Invalidate(); }
            };
        }

        static void ApplyOne(Control c)
        {
            Control cc = c;
            // Tag "nolang" (v1.52): o texto ja vem pronto no idioma atual (ex.: particoes "C: Disco Local" na saude dos discos)
            if ((c is Label || c is XpButton || c is XpOption || c is Form) && !(c.Tag is string && (string)c.Tag == "nolang"))
            {
                if (!string.IsNullOrEmpty(c.Text)) Tx(c, c.Text, delegate(string t) { cc.Text = t; if (cc is Form) cc.Invalidate(); });
                Hook(c);
            }
            XpGroup g = c as XpGroup;
            if (g != null && !string.IsNullOrEmpty(g.Title)) Tx(g, g.Title, delegate(string t) { g.Title = t; });
            TextBox tb = c as TextBox;
            if (tb != null && tb.ReadOnly) { if (!string.IsNullOrEmpty(tb.Text)) Tx(tb, tb.Text, delegate(string t) { tb.Text = t; }); Hook(tb); }
            ListView lv = c as ListView;
            if (lv != null) foreach (ColumnHeader h in lv.Columns) { ColumnHeader hh = h; if (!string.IsNullOrEmpty(h.Text)) Tx(h, h.Text, delegate(string t) { hh.Text = t; }); }
            ComboBox cb = c as ComboBox;
            if (cb != null && cb.DropDownStyle == ComboBoxStyle.DropDownList && !(cb.Tag is string && (string)cb.Tag == "nolang") && cb.DrawMode == DrawMode.Normal)
            {
                cb.DrawMode = DrawMode.OwnerDrawFixed;
                cb.ItemHeight = cb.Font.Height + 2;
                cb.DrawItem += DrawCombo;
            }
            if (c.ContextMenuStrip != null) Menu(c.ContextMenuStrip);
        }

        static void DrawCombo(object sender, DrawItemEventArgs e)
        {
            ComboBox cb = (ComboBox)sender;
            e.DrawBackground();
            if (e.Index >= 0 && e.Index < cb.Items.Count)
            {
                object it = cb.Items[e.Index];
                string s = it == null ? "" : T(it.ToString());
                Color fc = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0 ? SystemColors.HighlightText : cb.ForeColor;
                TextRenderer.DrawText(e.Graphics, s, e.Font, new Rectangle(e.Bounds.X + 1, e.Bounds.Y, e.Bounds.Width - 1, e.Bounds.Height), fc,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            e.DrawFocusRectangle();
        }

        // menus de contexto (itens traduzidos; fica registrado para trocar de idioma ao vivo)
        public static void Menu(ToolStrip m)
        {
            if (m == null) return;
            Holder h = H(m);
            if (!h.Hooked) { h.Hooked = true; menus.Add(new WeakReference(m)); }
            MenuItems(m.Items);
        }

        static void MenuItems(ToolStripItemCollection items)
        {
            foreach (ToolStripItem it in items)
            {
                ToolStripItem ii = it;
                if (!string.IsNullOrEmpty(it.Text)) Tx(it, it.Text, delegate(string t) { ii.Text = t; });
                ToolStripMenuItem mi = it as ToolStripMenuItem;
                if (mi != null && mi.HasDropDownItems) MenuItems(mi.DropDownItems);
            }
        }

        // traduz a janela inteira (e as que forem adicionadas depois)
        public static void Apply(Control c, ToolTip tip)
        {
            if (c == null) return;
            ApplyOne(c);
            if (hookedAdd.Add(c))
            {
                Control cc = c;
                c.Disposed += delegate { hookedAdd.Remove(cc); };
                c.ControlAdded += delegate(object sd, ControlEventArgs e) { Apply(e.Control, null); };
            }
            foreach (Control k in c.Controls) Apply(k, null);
        }
        static HashSet<Control> hookedAdd = new HashSet<Control>();

        // listas (ListView): troca o texto das celulas; roda de tempos em tempos e ao trocar de idioma
        static void SweepLv(ListView lv)
        {
            foreach (ColumnHeader h in lv.Columns) { ColumnHeader hh = h; if (!string.IsNullOrEmpty(h.Text)) Tx(h, h.Text, delegate(string t) { hh.Text = t; }); }
            foreach (ListViewItem it in lv.Items)
                foreach (ListViewItem.ListViewSubItem sub in it.SubItems)
                {
                    ListViewItem.ListViewSubItem ss = sub;
                    if (!string.IsNullOrEmpty(sub.Text)) Tx(sub, sub.Text, delegate(string t) { ss.Text = t; });
                }
        }

        static void Sweep(Control c, bool all)
        {
            ListView lv = c as ListView;
            if (lv != null && (all || lv.Visible)) SweepLv(lv);
            ComboBox cb = c as ComboBox;
            if (cb != null && all) cb.Invalidate();
            foreach (Control k in c.Controls) Sweep(k, all);
        }

        // troca de idioma ao vivo
        public static void Reapply()
        {
            lock (cache) cache.Clear();
            List<Form> fs = new List<Form>();
            foreach (Form f0 in Application.OpenForms) fs.Add(f0);
            foreach (Form f in fs) { Apply(f, null); Sweep(f, true); }
            foreach (LTip t in Tips) t.Retranslate();
            for (int i = menus.Count - 1; i >= 0; i--)
            {
                ToolStrip m = menus[i].Target as ToolStrip;
                if (m == null) menus.RemoveAt(i); else MenuItems(m.Items);
            }
            if (Changed != null) Changed();
        }

        // a cada 0,5 s procura textos novos em listas (so quando esta em ingles)
        public static void StartSweeper()
        {
            if (sweeper != null) return;
            sweeper = new Timer();
            sweeper.Interval = 250;
            sweeper.Tick += delegate
            {
                if (Cur == 0) return;
                List<Form> fs = new List<Form>();
                foreach (Form f0 in Application.OpenForms) fs.Add(f0);
                foreach (Form f in fs)
                {
                    if (!hookedAdd.Contains(f)) Apply(f, null);   // janela simples criada sem passar pela traducao
                    Sweep(f, false);
                }
            };
            sweeper.Start();
        }
    }
}
