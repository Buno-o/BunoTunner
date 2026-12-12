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
    // icones em arte pixelada (PNG em src/Recursos/Icones/<conjunto>/<icone>.png). Cada tema pode ter o seu conjunto.
    // v1.59: lidos do arquivo embutido so quando o tema pede (antes os 6 conjuntos ficavam na memoria como texto o tempo todo)
    static class ArtIcons
    {
        // conjunto de cada tema: padrao, Steampunk, Neon/Cyberpunk e Dark/AMOLED, GTA VI (Vice City), Realistic (Win 10), Matrix
        static readonly string[] Sets = { "Padrao", "Steampunk", "Neon", "GTA", "Realistic", "Matrix" };
        static Dictionary<string, Bitmap> cache = new Dictionary<string, Bitmap>();
        static Bitmap Load(int set, string kind) { return Res.Image("Icones." + Sets[set] + "." + kind + ".png"); }
        // imagem do icone no tema atual (resolucao nativa)
        public static Bitmap Get(string kind)
        {
            int set = Xp.Theme == 4 ? 1 : (Xp.Theme == 2 || Xp.Theme == 3) ? 2 : Xp.Theme == 6 ? 3 : Xp.Theme == 7 ? 4 : Xp.Theme == 8 ? 5 : 0;
            string key = set + ":" + kind;
            Bitmap b;
            if (cache.TryGetValue(key, out b)) return b;
            b = set > 0 ? Load(set, kind) : null;
            if (b == null) b = Load(0, kind);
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
