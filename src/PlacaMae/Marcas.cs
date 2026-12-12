// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Marcas: logos e cabecalho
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
    //  Marcas de CPU e GPU: identificacao (fabricante pelo ID do processador, ID PCI ou nome) e logotipos
    //  CPU: AMD, Intel, Hygon, Zhaoxin (e VIA/Centaur), Loongson.  GPU: NVIDIA, AMD, Intel, Moore Threads, Lisuan Tech, Zhaoxin, Loongson.
    // ------------------------------------------------------------------
    static class Brands
    {
        static readonly string[][] B64 = Res.Rows("Brands.B64");   // dados em src/Recursos/Brands.B64.txt (embutido no .exe)
        static readonly Dictionary<string, Bitmap> cache = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        public static Bitmap Logo(string brand)
        {
            if (string.IsNullOrEmpty(brand)) return null;
            lock (cache)
            {
                Bitmap b; if (cache.TryGetValue(brand, out b)) return b;
                b = null;
                foreach (string[] e in B64)
                    if (string.Equals(e[0], brand, StringComparison.OrdinalIgnoreCase))
                        try { using (MemoryStream ms = new MemoryStream(Convert.FromBase64String(e[1]))) using (Image im = Image.FromStream(ms)) b = new Bitmap(im); } catch (Exception) { b = null; }
                cache[brand] = b; return b;
            }
        }

        // qual logotipo usar: a mesma marca pode ter um logo de CPU e outro de GPU (Qualcomm: Snapdragon x Adreno)
        public static string LogoKey(string brand, string model, bool gpu)
        {
            string u = (model ?? "").ToUpperInvariant();
            switch (brand ?? "")
            {
                case "Qualcomm": return gpu ? "Adreno" : "Snapdragon";
                case "HiSilicon": return u.Contains("KUNPENG") ? "Kunpeng" : "HiSilicon";
                case "Imagination": return u.Contains("POWERVR") ? "PowerVR" : "Imagination";
            }
            return brand ?? "";
        }

        // fabricante da CPU pela VendorIdentifier do processador (AuthenticAMD, GenuineIntel, HygonGenuine, "  Shanghai  ", CentaurHauls...) e pelo nome
        public static string Cpu(string vendorId, string name)
        {
            string v = (vendorId ?? "").ToUpperInvariant(), n = (name ?? "").ToUpperInvariant();
            if (v.Contains("HYGON") || n.Contains("HYGON")) return "Hygon";
            if (v.Contains("AMD") || n.StartsWith("AMD ")) return "AMD";
            if (v.Contains("INTEL") || n.Contains("INTEL")) return "Intel";
            if (v.Contains("SHANGHAI") || n.Contains("ZHAOXIN") || n.Contains("KAIXIAN") || n.Contains("KAISHENG")) return "Zhaoxin";
            if (v.Contains("CENTAUR")) return n.Contains("VIA") ? "VIA" : "Zhaoxin";
            if (v.Contains("LOONGSON") || n.Contains("LOONGSON")) return "Loongson";
            // Windows em ARM: Snapdragon X / 8cx e os Microsoft SQ (feitos pela Qualcomm)
            if (v.Contains("QUALCOMM") || n.Contains("SNAPDRAGON") || n.Contains("QUALCOMM") || Regex.IsMatch(n, @"MICROSOFT SQ\d")) return "Qualcomm";
            if (n.Contains("PHYTIUM")) return "Phytium";
            if (n.Contains("KUNPENG") || n.Contains("HISILICON")) return "HiSilicon";
            return (vendorId ?? "").Trim();
        }

        // fabricante da GPU pelo ID PCI (PNPDeviceID "PCI\VEN_xxxx") e/ou pelo nome
        public static string Gpu(string name, string pnp)
        {
            string p = (pnp ?? "").ToUpperInvariant();
            int vi = p.IndexOf("VEN_");
            if (vi >= 0 && p.Length >= vi + 8)
            {
                switch (p.Substring(vi + 4, 4))
                {
                    case "10DE": return "NVIDIA";
                    case "1002": case "1022": return "AMD";
                    case "8086": return "Intel";
                    case "1ED5": return "Moore Threads";
                    case "1D17": return "Zhaoxin";
                    case "6766": return "Glenfly";
                    case "0731": return "Jingjia Micro";
                    case "1EC8": return "Innosilicon";
                    case "102B": return "Matrox";
                    case "5333": return "S3 Graphics";
                    case "1106": return "VIA";
                    case "1A03": return "ASPEED";
                    case "126F": return "Silicon Motion";
                    case "1010": return "Imagination";
                    case "17CB": case "5143": return "Qualcomm";
                    case "1013": return "Cirrus Logic";
                    case "15AD": return "VMware";
                    case "80EE": return "VirtualBox";
                    case "1414": return "Microsoft Hyper-V";
                    case "1AB8": return "Parallels";
                    case "1B36": case "1AF4": return "Red Hat (QEMU)";
                    case "0014": return "Loongson";
                }
            }
            string u = (name ?? "").ToUpperInvariant();
            if (u.Contains("NVIDIA") || u.Contains("GEFORCE") || u.Contains("QUADRO") || u.Contains("TESLA") || u.Contains("TITAN")) return "NVIDIA";
            if (u.Contains("RADEON") || u.Contains("AMD") || u.Contains("ATI ") || u.Contains("FIREPRO")) return "AMD";
            if (u.Contains("INTEL") || u.Contains(" ARC") || u.StartsWith("ARC") || u.Contains("IRIS") || u.Contains("UHD GRAPHICS")) return "Intel";
            if (u.Contains("MOORE") || u.Contains("MTT ") || u.StartsWith("MTT")) return "Moore Threads";
            if (u.Contains("LISUAN") || u.Contains("7G10")) return "Lisuan Tech";
            if (u.Contains("ZHAOXIN")) return "Zhaoxin";
            if (u.Contains("GLENFLY") || u.Contains("ARISE")) return "Glenfly";
            if (u.Contains("ADRENO") || u.Contains("QUALCOMM") || u.Contains("SNAPDRAGON")) return "Qualcomm";
            if (u.Contains("JINGJIA") || Regex.IsMatch(u, @"\bJM\d{4}")) return "Jingjia Micro";
            if (u.Contains("INNOSILICON") || u.Contains("FANTASY")) return "Innosilicon";
            if (u.Contains("XIANGDIXIAN")) return "Xiangdixian";
            if (u.Contains("MATROX")) return "Matrox";
            if (u.Contains("ASPEED")) return "ASPEED";
            if (u.Contains("S3 GRAPHICS") || u.Contains("CHROME 5") || u.Contains("CHROME 6")) return "S3 Graphics";
            if (u.Contains("POWERVR") || u.Contains("IMAGINATION")) return "Imagination";
            if (u.Contains("LOONGSON")) return "Loongson";
            if (u.Contains("HYGON")) return "Hygon";
            return "";
        }

        // nome curto como no exemplo ("Ryzen 7 5800X3D", "Core i7-9700K", "GeForce RTX 4070 SUPER")
        public static string Short(string name, string brand)
        {
            string n = (name ?? "").Trim();
            n = Regex.Replace(n, @"\((R|TM|C)\)", "", RegexOptions.IgnoreCase);
            n = Regex.Replace(n, @"\b(CPU|APU)?\s*@\s*[\d.]+\s*GHz", "", RegexOptions.IgnoreCase);
            n = Regex.Replace(n, @"\b\d+-Core Processor\b|\bProcessor\b|\bw/ Radeon.*$|\bwith Radeon.*$", "", RegexOptions.IgnoreCase);
            if (!string.IsNullOrEmpty(brand)) n = Regex.Replace(n, "^\\s*" + Regex.Escape(brand) + "\\s+", "", RegexOptions.IgnoreCase);
            n = Regex.Replace(n, @"^\s*(Corporation|Technologies)\s+", "", RegexOptions.IgnoreCase);
            n = Regex.Replace(n, @"\s{2,}", " ").Trim();
            return n.Length > 0 ? n : (name ?? "").Trim();
        }
    }

    // cabecalho das paginas CPU / GPU: fabricante, nome e as principais informacoes a esquerda; logotipo e LookUp a direita
    class BrandHeader : Control
    {
        public string Brand = "", Model = "";
        public bool IsGpu;
        public List<string[]> Info = new List<string[]>();
        public readonly XpButton Look = new XpButton(), Extra = new XpButton();   // Extra (v1.52): botao a esquerda do LookUp (placa-mae: BIOS mais recente)
        public Bitmap LogoImg;    // v1.52: logotipo baixado da internet (placa-mae)
        public bool LogoPlate;    // logo escuro e transparente: nos temas escuros ganha um fundo claro
        bool hasExtra;
        public bool HasExtra { get { return hasExtra; } set { hasExtra = value; Extra.Visible = value; PlaceBtns(); } }
        public BrandHeader()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Height = 214;
            Look.Text = "LookUp"; Look.Size = new Size(110, 24); Controls.Add(Look);
            Extra.Size = new Size(78, 24); Extra.Visible = false; Controls.Add(Extra);
        }
        // um botao: centralizado embaixo do logo. Dois (placa-mae): BIOS e LookUp lado a lado, na largura do logo
        void PlaceBtns()
        {
            if (hasExtra) { Extra.Size = new Size(78, 24); Look.Size = new Size(78, 24); Extra.Location = new Point(Width - 180, 180); Look.Location = new Point(Width - 98, 180); }
            else { Look.Size = new Size(110, 24); Look.Location = new Point(Width - 100 - Look.Width / 2, 180); }
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); PlaceBtns(); }
        public void Set(string brand, string model, List<string[]> info) { Brand = brand ?? ""; Model = model ?? ""; Info = info ?? new List<string[]>(); Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            Rectangle lr = new Rectangle(Width - 180, 8, 160, 160);
            Bitmap lg = LogoImg ?? Brands.Logo(Brands.LogoKey(Brand, Model, IsGpu)) ?? Brands.Logo(Brand);
            if (lg != null && lg == LogoImg)
            {
                // logotipo baixado (largo ou alto): cabe no quadro sem distorcer
                float sc = Math.Min((float)lr.Width / lg.Width, (float)lr.Height / lg.Height);
                int lw = Math.Max(1, (int)(lg.Width * sc)), lh = Math.Max(1, (int)(lg.Height * sc));
                Rectangle dr = new Rectangle(lr.X + (lr.Width - lw) / 2, lr.Y + (lr.Height - lh) / 2, lw, lh);
                if (LogoPlate && Xp.Face.GetBrightness() < 0.45f)
                    using (GraphicsPath gp = Xp.Round(Rectangle.Inflate(dr, 8, 8), 8))
                    using (SolidBrush pb = new SolidBrush(Color.FromArgb(235, 250, 250, 250))) g.FillPath(pb, gp);
                g.DrawImage(lg, dr);
            }
            else if (lg != null) g.DrawImage(lg, lr);
            else if (Brand.Length > 0)
            {
                using (GraphicsPath gp = Xp.Round(new Rectangle(lr.X + 10, lr.Y + 30, lr.Width - 20, lr.Height - 60), 12))
                {
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(70, 80, 95))) g.FillPath(b, gp);
                    using (Font f = new Font(Xp.Ui.FontFamily, 18f, FontStyle.Bold))
                        TextRenderer.DrawText(g, Brand, f, Rectangle.Round(gp.GetBounds()), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                }
            }
            int lx = 6, colW = Math.Max(200, Width - 200 - lx);
            TextFormatFlags tf = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
            using (Font fb = new Font(Xp.Ui.FontFamily, 15f), fs = new Font(Xp.Ui.FontFamily, 9f), fsb = new Font(Xp.Ui.FontFamily, 9f, FontStyle.Bold))
            {
                int kw = Math.Min(180, colW / 3);
                TextRenderer.DrawText(g, Lang.T("Fabricante:"), fb, new Rectangle(lx, 10, kw, 36), Xp.Text, tf);
                TextRenderer.DrawText(g, Brand.Length > 0 ? Brand : "-", fb, new Rectangle(lx + kw, 10, colW - kw, 36), Xp.Text, tf);
                TextRenderer.DrawText(g, Lang.T("Nome:"), fb, new Rectangle(lx, 52, kw, 36), Xp.Text, tf);
                TextRenderer.DrawText(g, Model.Length > 0 ? Model : "-", fb, new Rectangle(lx + kw, 52, colW - kw, 36), Xp.Text, tf);
                // principais informacoes: grade de 2 colunas x 3 linhas
                int half = colW / 2, y0 = 104;
                for (int i = 0; i < Info.Count && i < 6; i++)
                {
                    int x = lx + (i % 2) * half, y = y0 + (i / 2) * 26, lw = Math.Min(118, half / 2);
                    TextRenderer.DrawText(g, Lang.T(Info[i][0]) + ":", fs, new Rectangle(x, y, lw, 20), Xp.Dim, tf);
                    TextRenderer.DrawText(g, Info[i][1], fsb, new Rectangle(x + lw, y, half - lw - 8, 20), Xp.GroupText, tf);
                }
            }
        }

        // pega os primeiros valores existentes de uma lista de propriedades (Propriedade, Valor)
        public static List<string[]> Pick(List<string[]> rows, params string[] keyLabel)
        {
            List<string[]> o = new List<string[]>();
            for (int i = 0; i + 1 < keyLabel.Length; i += 2)
                foreach (string[] r in rows)
                    if (r.Length > 1 && string.Equals(r[0], keyLabel[i], StringComparison.OrdinalIgnoreCase))
                    {
                        string v = (r[1] ?? "").Trim();
                        if (v.Length > 0 && v != "-" && !v.StartsWith("Indisponível")) o.Add(new string[] { keyLabel[i + 1], v });
                        break;
                    }
            return o;
        }
        public static string Val(List<string[]> rows, string key)
        {
            foreach (string[] r in rows) if (r.Length > 1 && string.Equals(r[0], key, StringComparison.OrdinalIgnoreCase)) return (r[1] ?? "").Trim();
            return "";
        }
    }
}
