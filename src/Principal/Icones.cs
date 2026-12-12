// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Icones dos temas (as imagens ficam em src/Recursos)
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
    // Botao quadrado so com icone (desenhado por codigo)
    // icones em arte pixelada, embutidos em PNG (par: nome do icone, imagem em base64). Cada tema pode ter o seu conjunto.
    static class ArtIcons
    {
        static readonly string[] Data = Res.Lines("ArtIcons.Data");   // dados em src/Recursos/ArtIcons.Data.txt (embutido no .exe)
        // versao do tema Steampunk
        static readonly string[] SteamData = Res.Lines("ArtIcons.SteamData");   // dados em src/Recursos/ArtIcons.SteamData.txt (embutido no .exe)
        // versao dos temas Neon / Cyberpunk e Dark / AMOLED
        static readonly string[] NeonData = Res.Lines("ArtIcons.NeonData");   // dados em src/Recursos/ArtIcons.NeonData.txt (embutido no .exe)
        // versao do tema GTA VI (Vice City)
        static readonly string[] GtaData = Res.Lines("ArtIcons.GtaData");   // dados em src/Recursos/ArtIcons.GtaData.txt (embutido no .exe)
        // versao do tema Realistic (Win 10)
        static readonly string[] RealData = Res.Lines("ArtIcons.RealData");   // dados em src/Recursos/ArtIcons.RealData.txt (embutido no .exe)
        static Dictionary<string, Bitmap> cache = new Dictionary<string, Bitmap>();
        // versao do tema Matrix
        static readonly string[] MatrixData = Res.Lines("ArtIcons.MatrixData");   // dados em src/Recursos/ArtIcons.MatrixData.txt (embutido no .exe)
        static Bitmap Load(string[] src, string kind)
        {
            for (int i = 0; i + 1 < src.Length; i += 2)
                if (src[i] == kind)
                {
                    try { using (MemoryStream ms = new MemoryStream(Convert.FromBase64String(src[i + 1]))) using (Image im = Image.FromStream(ms)) return new Bitmap(im); }
                    catch (Exception) { return null; }
                }
            return null;
        }
        // imagem do icone no tema atual (resolucao nativa)
        public static Bitmap Get(string kind)
        {
            int set = Xp.Theme == 4 ? 1 : (Xp.Theme == 2 || Xp.Theme == 3) ? 2 : Xp.Theme == 6 ? 3 : Xp.Theme == 7 ? 4 : Xp.Theme == 8 ? 5 : 0;
            string key = set + ":" + kind;
            Bitmap b;
            if (cache.TryGetValue(key, out b)) return b;
            b = set == 1 ? Load(SteamData, kind) : set == 2 ? Load(NeonData, kind) : set == 3 ? Load(GtaData, kind) : set == 4 ? Load(RealData, kind) : set == 5 ? Load(MatrixData, kind) : null;
            if (b == null) b = Load(Data, kind);
            cache[key] = b; return b;
        }
        public static bool Has(string kind) { return Get(kind) != null; }
        public static void Draw(Graphics g, string kind, Rectangle ic)
        {
            Bitmap b = Get(kind);
            if (b == null) return;
            InterpolationMode oi = g.InterpolationMode; PixelOffsetMode op = g.PixelOffsetMode;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(b, Rectangle.Inflate(ic, 4, 4));
            g.InterpolationMode = oi; g.PixelOffsetMode = op;
        }
    }
}
