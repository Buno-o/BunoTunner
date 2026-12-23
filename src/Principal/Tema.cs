// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Temas (paletas e cores do visual)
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
    // Paleta completa de um tema (os campos tem os mesmos nomes dos campos estaticos de Xp)
    class Pal
    {
        public Color Face = Color.FromArgb(236, 233, 216), Border = Color.FromArgb(0, 60, 116), GroupLine = Color.FromArgb(208, 208, 191), GroupText = Color.FromArgb(0, 70, 213);
        public Color Sel = Color.FromArgb(49, 106, 197), TextBorder = Color.FromArgb(127, 157, 185);
        public Color PaneTop = Color.FromArgb(123, 162, 231), PaneBot = Color.FromArgb(99, 117, 214), PaneMid = Color.FromArgb(110, 140, 222), PaneText = Color.White;
        public Color GraphBg = Color.Black, GraphGrid = Color.FromArgb(0, 90, 0), GraphText = Color.Lime;
        public Color OptBorder = Color.FromArgb(29, 82, 129), OptMark = Color.FromArgb(33, 161, 33);
        public Color Text = Color.Black, Dim = Color.Gray, Good = Color.FromArgb(0, 100, 0), Bad = Color.Firebrick, Dis = Color.FromArgb(172, 168, 153);
        public Color EditBg = Color.White, HitBg = Color.FromArgb(255, 205, 205);
        public Color BtnA = Color.White, BtnB = Color.FromArgb(214, 208, 197), BtnDownA = Color.FromArgb(205, 201, 190), BtnDownB = Color.FromArgb(226, 223, 214), Hot = Color.FromArgb(255, 196, 60);
        public Color SelA = Color.FromArgb(228, 240, 255), SelB = Color.FromArgb(150, 186, 246);
        public Color OptA = Color.FromArgb(215, 215, 208), OptB = Color.White;
        public Color TrackBg = Color.White, Tick = Color.FromArgb(172, 168, 153), ThumbA = Color.White, ThumbB = Color.FromArgb(214, 208, 197), ThumbLine = Color.FromArgb(106, 141, 185);
        public Color CapA = Color.FromArgb(9, 151, 255), CapB = Color.FromArgb(0, 80, 238), CapFrame = Color.FromArgb(0, 60, 220), CapText = Color.White, CapShadow = Color.FromArgb(10, 24, 131);
        public Color CapBtn1 = Color.FromArgb(100, 160, 255), CapBtn2 = Color.FromArgb(35, 90, 225), CapClose1 = Color.FromArgb(226, 130, 105), CapClose2 = Color.FromArgb(195, 60, 30), CapX = Color.White;
        public Color ProgBg = Color.White, ProgBorder = Color.FromArgb(104, 104, 104), Prog1 = Color.FromArgb(150, 240, 150), Prog2 = Color.FromArgb(36, 180, 48);
        public Color SepDark = Color.FromArgb(70, 90, 190), SepLight = Color.FromArgb(170, 195, 245);
        public Color Hi = Color.White;
        public int Rad = 3;
        public bool Bevel, Square, Dark;
        public Font Ui = new Font("Tahoma", 8.25f), UiBold = new Font("Tahoma", 8.25f, FontStyle.Bold);
        public Font Caption = new Font("Trebuchet MS", 11f, FontStyle.Bold), Big = new Font("Tahoma", 15f, FontStyle.Bold);
        public Font Title = new Font("Trebuchet MS", 14f, FontStyle.Bold | FontStyle.Italic);

        static Color C(int r, int g, int b) { return Color.FromArgb(r, g, b); }

        public static Pal Make(int t)
        {
            Pal p = new Pal();
            switch (t)
            {
                case 1: // Frutiger Aero (Windows 7)
                    p.Face = C(246, 249, 252); p.Border = C(112, 112, 112); p.GroupLine = C(200, 216, 232); p.GroupText = C(30, 57, 91);
                    p.Sel = C(51, 153, 255); p.TextBorder = C(171, 173, 179);
                    p.PaneTop = C(200, 228, 250); p.PaneBot = C(112, 178, 224); p.PaneMid = C(150, 200, 238); p.PaneText = C(24, 56, 100);
                    p.GraphBg = C(8, 22, 40); p.GraphGrid = C(28, 70, 110); p.GraphText = C(140, 220, 255);
                    p.OptBorder = C(142, 143, 143); p.OptMark = C(30, 57, 91);
                    p.Dis = C(109, 109, 109); p.Tick = C(172, 168, 153); p.ThumbB = C(206, 216, 232); p.ThumbLine = C(104, 122, 152);
                    p.OptA = C(214, 222, 232); p.SepDark = C(110, 140, 195); p.SepLight = C(220, 240, 255);
                    break;
                case 2: // Dark Mode / AMOLED
                    p.Face = C(14, 14, 16); p.Border = C(90, 90, 100); p.GroupLine = C(60, 60, 66); p.GroupText = C(90, 170, 255);
                    p.Sel = C(38, 110, 200); p.TextBorder = C(70, 70, 78);
                    p.PaneTop = C(24, 24, 30); p.PaneBot = C(6, 6, 10); p.PaneMid = C(15, 15, 20); p.PaneText = C(150, 150, 160);
                    p.GraphBg = C(0, 0, 0); p.GraphGrid = C(40, 40, 46); p.GraphText = C(90, 220, 140);
                    p.OptBorder = C(120, 120, 130); p.OptMark = C(90, 170, 255);
                    p.Text = C(225, 225, 230); p.Dim = C(140, 140, 150); p.Good = C(80, 200, 120); p.Bad = C(255, 95, 95); p.Dis = C(100, 100, 108);
                    p.EditBg = C(24, 24, 28); p.HitBg = C(90, 30, 30);
                    p.BtnA = C(50, 50, 56); p.BtnB = C(28, 28, 32); p.BtnDownA = C(20, 20, 24); p.BtnDownB = C(36, 36, 42); p.Hot = C(90, 170, 255);
                    p.SelA = C(30, 70, 120); p.SelB = C(20, 50, 95); p.OptA = C(50, 50, 56); p.OptB = C(30, 30, 34);
                    p.TrackBg = C(30, 30, 34); p.Tick = C(100, 100, 110); p.ThumbA = C(100, 100, 110); p.ThumbB = C(60, 60, 68); p.ThumbLine = C(150, 150, 165);
                    p.CapA = C(34, 34, 40); p.CapB = C(0, 0, 0); p.CapFrame = C(0, 0, 0); p.CapText = C(235, 235, 240); p.CapShadow = C(0, 0, 0);
                    p.CapBtn1 = C(80, 80, 90); p.CapBtn2 = C(44, 44, 50); p.CapClose1 = C(210, 80, 70); p.CapClose2 = C(150, 30, 30);
                    p.ProgBg = C(30, 30, 34); p.ProgBorder = C(90, 90, 100); p.Prog1 = C(110, 200, 255); p.Prog2 = C(30, 120, 220);
                    p.SepDark = C(0, 0, 0); p.SepLight = C(60, 60, 70);
                    p.Hi = C(190, 196, 210); p.CapX = C(214, 218, 228); p.PaneText = C(170, 176, 190);
                    p.Rad = 4; p.Dark = true;
                    break;
                case 3: // Neon / Cyberpunk
                    p.Face = C(13, 8, 28); p.Border = C(0, 240, 255); p.GroupLine = C(130, 30, 170); p.GroupText = C(255, 60, 220);
                    p.Sel = C(180, 0, 200); p.TextBorder = C(0, 200, 220);
                    p.PaneTop = C(48, 0, 84); p.PaneBot = C(6, 0, 26); p.PaneMid = C(24, 0, 50); p.PaneText = C(0, 240, 255);
                    p.GraphBg = C(4, 0, 12); p.GraphGrid = C(60, 0, 90); p.GraphText = C(0, 255, 200);
                    p.OptBorder = C(0, 240, 255); p.OptMark = C(255, 60, 220);
                    p.Text = C(200, 250, 255); p.Dim = C(150, 130, 200); p.Good = C(60, 255, 150); p.Bad = C(255, 70, 100); p.Dis = C(90, 80, 120);
                    p.EditBg = C(22, 12, 44); p.HitBg = C(100, 0, 60);
                    p.BtnA = C(56, 22, 100); p.BtnB = C(24, 8, 50); p.BtnDownA = C(20, 6, 40); p.BtnDownB = C(64, 22, 108); p.Hot = C(255, 230, 0);
                    p.SelA = C(120, 20, 160); p.SelB = C(70, 0, 110); p.OptA = C(56, 22, 100); p.OptB = C(24, 8, 50);
                    p.TrackBg = C(24, 10, 50); p.Tick = C(150, 60, 200); p.ThumbA = C(255, 90, 230); p.ThumbB = C(140, 20, 170); p.ThumbLine = C(0, 240, 255);
                    p.CapA = C(255, 0, 170); p.CapB = C(60, 0, 140); p.CapFrame = C(0, 230, 255); p.CapText = Color.White; p.CapShadow = C(120, 0, 100);
                    p.CapBtn1 = C(0, 220, 255); p.CapBtn2 = C(0, 110, 200); p.CapClose1 = C(255, 80, 130); p.CapClose2 = C(200, 0, 70);
                    p.ProgBg = C(20, 8, 40); p.ProgBorder = C(0, 240, 255); p.Prog1 = C(0, 255, 220); p.Prog2 = C(255, 0, 200);
                    p.SepDark = C(0, 240, 255); p.SepLight = C(255, 60, 220);
                    p.Hi = C(170, 235, 255); p.CapX = C(200, 250, 255);
                    p.Rad = 2; p.Dark = true;
                    break;
                case 4: // Steampunk
                    p.Face = C(222, 203, 163); p.Border = C(74, 44, 16); p.GroupLine = C(150, 108, 56); p.GroupText = C(110, 52, 8);
                    p.Sel = C(160, 96, 32); p.TextBorder = C(110, 76, 36);
                    p.PaneTop = C(150, 100, 48); p.PaneBot = C(74, 46, 20); p.PaneMid = C(110, 72, 32); p.PaneText = C(255, 226, 160);
                    p.GraphBg = C(28, 20, 10); p.GraphGrid = C(80, 60, 24); p.GraphText = C(240, 190, 80);
                    p.OptBorder = C(74, 44, 16); p.OptMark = C(120, 60, 10);
                    p.Text = C(44, 26, 10); p.Dim = C(110, 88, 58); p.Good = C(30, 95, 35); p.Bad = C(150, 25, 15); p.Dis = C(150, 130, 100);
                    p.EditBg = C(248, 238, 212); p.HitBg = C(235, 170, 140);
                    p.BtnA = C(238, 208, 140); p.BtnB = C(170, 122, 60); p.BtnDownA = C(140, 98, 48); p.BtnDownB = C(190, 150, 90); p.Hot = C(255, 214, 90);
                    p.SelA = C(250, 224, 150); p.SelB = C(200, 150, 70); p.OptA = C(230, 205, 150); p.OptB = C(250, 240, 215);
                    p.TrackBg = C(248, 238, 212); p.Tick = C(110, 76, 36); p.ThumbA = C(240, 210, 140); p.ThumbB = C(160, 112, 52); p.ThumbLine = C(74, 44, 16);
                    p.CapA = C(176, 112, 52); p.CapB = C(82, 46, 16); p.CapFrame = C(58, 34, 12); p.CapText = C(255, 236, 190); p.CapShadow = C(40, 20, 4);
                    p.CapBtn1 = C(230, 190, 110); p.CapBtn2 = C(150, 100, 40); p.CapClose1 = C(200, 90, 50); p.CapClose2 = C(120, 36, 14); p.CapX = C(40, 20, 4);
                    p.ProgBg = C(248, 238, 212); p.ProgBorder = C(74, 44, 16); p.Prog1 = C(230, 180, 70); p.Prog2 = C(150, 90, 20);
                    p.SepDark = C(74, 44, 16); p.SepLight = C(230, 200, 140);
                    // mais cobre / bronze
                    p.Face = C(206, 160, 112); p.GroupLine = C(130, 74, 30); p.GroupText = C(92, 36, 4); p.EditBg = C(238, 214, 174); p.TrackBg = C(238, 214, 174); p.ProgBg = C(238, 214, 174);
                    p.PaneTop = C(205, 118, 58); p.PaneMid = C(150, 82, 36); p.PaneBot = C(86, 40, 16); p.PaneText = C(255, 230, 170);
                    p.BtnA = C(232, 160, 98); p.BtnB = C(166, 90, 40); p.BtnDownA = C(140, 78, 34); p.BtnDownB = C(190, 118, 64); p.Hot = C(255, 190, 110);
                    p.CapA = C(214, 122, 56); p.CapB = C(100, 46, 16); p.CapFrame = C(70, 32, 10); p.CapText = C(255, 232, 190);
                    p.CapBtn1 = C(236, 170, 100); p.CapBtn2 = C(160, 86, 34);
                    p.SelA = C(246, 190, 130); p.SelB = C(196, 118, 56); p.OptA = C(228, 176, 120); p.OptB = C(246, 222, 184);
                    p.ThumbA = C(236, 170, 100); p.ThumbB = C(150, 80, 32); p.Prog1 = C(240, 170, 80); p.Prog2 = C(170, 80, 20);
                    p.Hi = C(255, 232, 186); p.Dim = C(104, 66, 34);
                    // mais contraste nos textos
                    p.Text = C(18, 8, 0); p.Dim = C(66, 34, 10); p.GroupText = C(62, 20, 0); p.Good = C(8, 66, 16); p.Bad = C(120, 8, 4);
                    // visual latao (copia do mock)
                    p.BtnA = C(228, 204, 146); p.BtnB = C(172, 140, 80); p.BtnDownA = C(168, 136, 78); p.BtnDownB = C(214, 188, 130); p.Hot = C(255, 232, 150);
                    p.CapA = C(216, 190, 128); p.CapB = C(160, 130, 72); p.CapFrame = C(128, 98, 48); p.CapText = C(52, 30, 8); p.CapShadow = C(246, 232, 192);
                    p.CapBtn1 = C(238, 216, 152); p.CapBtn2 = C(172, 136, 72);
                    p.PaneTop = C(208, 180, 120); p.PaneMid = C(180, 150, 92); p.PaneBot = C(150, 120, 66); p.PaneText = C(44, 24, 4);
                    p.Face = C(196, 170, 120); p.GroupText = C(40, 22, 4); p.EditBg = C(236, 222, 186);
                    p.Rad = 3;
                    break;
                case 5: // Retro / Vintage (Windows 95/98)
                    p.Face = C(192, 192, 192); p.Border = C(0, 0, 0); p.GroupLine = C(128, 128, 128); p.GroupText = C(0, 0, 128);
                    p.Sel = C(0, 0, 128); p.TextBorder = C(128, 128, 128);
                    p.PaneTop = C(0, 128, 128); p.PaneBot = C(0, 128, 128); p.PaneMid = C(0, 128, 128); p.PaneText = Color.White;
                    p.GraphBg = Color.Black; p.GraphGrid = C(0, 100, 0); p.GraphText = Color.Lime;
                    p.OptBorder = Color.Black; p.OptMark = Color.Black;
                    p.Text = Color.Black; p.Dim = C(96, 96, 96); p.Good = C(0, 110, 0); p.Bad = C(190, 0, 0); p.Dis = C(128, 128, 128);
                    p.EditBg = Color.White; p.HitBg = C(255, 190, 190);
                    p.BtnA = C(192, 192, 192); p.BtnB = C(192, 192, 192); p.BtnDownA = C(176, 176, 176); p.BtnDownB = C(176, 176, 176); p.Hot = C(0, 0, 128);
                    p.SelA = C(224, 224, 224); p.SelB = C(208, 208, 208); p.OptA = Color.White; p.OptB = Color.White;
                    p.TrackBg = Color.White; p.Tick = Color.Black; p.ThumbA = C(192, 192, 192); p.ThumbB = C(192, 192, 192); p.ThumbLine = Color.Black;
                    p.CapA = C(0, 0, 128); p.CapB = C(16, 132, 208); p.CapFrame = C(192, 192, 192); p.CapText = Color.White; p.CapShadow = C(0, 0, 128);
                    p.CapBtn1 = C(192, 192, 192); p.CapBtn2 = C(192, 192, 192); p.CapClose1 = C(192, 192, 192); p.CapClose2 = C(192, 192, 192); p.CapX = Color.Black;
                    p.ProgBg = Color.White; p.ProgBorder = C(128, 128, 128); p.Prog1 = C(0, 0, 128); p.Prog2 = C(0, 0, 128);
                    p.SepDark = C(128, 128, 128); p.SepLight = Color.White;
                    p.Rad = 1; p.Bevel = true; p.Square = true;
                    break;
                case 7: // Realistic (Windows 10): plano e claro, destaque azul 0,120,215; fundo acrilico quente (ver Fx)
                    p.Face = C(246, 236, 224); p.Border = C(105, 105, 105); p.GroupLine = C(150, 150, 150); p.GroupText = C(0, 40, 120);
                    p.Sel = C(0, 120, 215); p.TextBorder = C(80, 80, 80);
                    p.PaneTop = C(214, 219, 227); p.PaneBot = C(190, 196, 206); p.PaneMid = C(202, 208, 217); p.PaneText = C(10, 10, 10);
                    p.GraphBg = C(0, 0, 0); p.GraphGrid = C(0, 90, 0); p.GraphText = Color.Lime;
                    p.OptBorder = C(20, 20, 20); p.OptMark = C(0, 100, 190);
                    p.Text = Color.Black; p.Dim = C(70, 70, 70); p.Good = C(0, 105, 30); p.Bad = C(190, 30, 20); p.Dis = C(130, 130, 130);
                    p.EditBg = Color.White; p.HitBg = C(255, 205, 205);
                    p.BtnA = C(242, 242, 242); p.BtnB = C(204, 204, 204); p.BtnDownA = C(160, 205, 240); p.BtnDownB = C(190, 220, 245); p.Hot = C(0, 120, 215);
                    p.SelA = C(204, 232, 255); p.SelB = C(153, 201, 255); p.OptA = Color.White; p.OptB = Color.White;
                    p.TrackBg = C(185, 185, 185); p.Tick = C(80, 80, 80); p.ThumbA = C(0, 120, 215); p.ThumbB = C(0, 100, 190); p.ThumbLine = C(0, 84, 153);
                    p.CapA = C(250, 250, 250); p.CapB = C(222, 222, 222); p.CapFrame = C(0, 90, 170); p.CapText = Color.Black; p.CapShadow = Color.White;
                    p.CapBtn1 = C(240, 240, 240); p.CapBtn2 = C(225, 225, 225); p.CapClose1 = C(232, 17, 35); p.CapClose2 = C(196, 43, 28); p.CapX = Color.Black;
                    p.ProgBg = C(210, 210, 210); p.ProgBorder = C(100, 100, 100); p.Prog1 = C(60, 200, 80); p.Prog2 = C(6, 176, 37);
                    p.SepDark = C(150, 150, 150); p.SepLight = Color.White;
                    p.Hi = Color.White;
                    p.Rad = 1; p.Square = true;
                    p.Ui = new Font("Segoe UI", 8.25f); p.UiBold = new Font("Segoe UI", 8.25f, FontStyle.Bold);
                    p.Caption = new Font("Segoe UI", 10f); p.Big = new Font("Segoe UI", 15f, FontStyle.Bold); p.Title = new Font("Segoe UI", 14f, FontStyle.Bold);
                    break;
                case 8: // Matrix: preto com verde fosforescente. Contraste conferido: texto ~16:1, descricoes (Dim) ~9:1 sobre o fundo
                    p.Face = C(4, 12, 6); p.Border = C(0, 200, 80); p.GroupLine = C(0, 120, 50); p.GroupText = C(90, 255, 140);
                    p.Sel = C(0, 140, 56); p.TextBorder = C(0, 140, 60);
                    p.PaneTop = C(0, 42, 18); p.PaneBot = C(0, 10, 4); p.PaneMid = C(0, 24, 10); p.PaneText = C(150, 255, 175);
                    p.GraphBg = C(0, 0, 0); p.GraphGrid = C(0, 70, 26); p.GraphText = C(110, 255, 150);
                    p.OptBorder = C(0, 200, 80); p.OptMark = C(90, 255, 140);
                    p.Text = C(200, 255, 210); p.Dim = C(120, 210, 140); p.Good = C(70, 255, 130); p.Bad = C(255, 110, 100); p.Dis = C(80, 120, 90);
                    p.EditBg = C(0, 18, 8); p.HitBg = C(90, 24, 20);
                    p.BtnA = C(12, 64, 28); p.BtnB = C(2, 30, 12); p.BtnDownA = C(0, 20, 8); p.BtnDownB = C(12, 74, 32); p.Hot = C(90, 255, 140);
                    p.SelA = C(0, 96, 38); p.SelB = C(0, 64, 26); p.OptA = C(10, 52, 22); p.OptB = C(2, 22, 10);
                    p.TrackBg = C(0, 22, 9); p.Tick = C(0, 170, 70); p.ThumbA = C(90, 255, 140); p.ThumbB = C(0, 150, 60); p.ThumbLine = C(170, 255, 190);
                    p.CapA = C(0, 64, 24); p.CapB = C(0, 16, 6); p.CapFrame = C(0, 200, 80); p.CapText = C(170, 255, 190); p.CapShadow = C(0, 0, 0);
                    p.CapBtn1 = C(0, 120, 50); p.CapBtn2 = C(0, 60, 24); p.CapClose1 = C(210, 70, 60); p.CapClose2 = C(130, 24, 20); p.CapX = C(225, 255, 230);
                    p.ProgBg = C(0, 18, 8); p.ProgBorder = C(0, 200, 80); p.Prog1 = C(120, 255, 150); p.Prog2 = C(0, 170, 60);
                    p.SepDark = C(0, 0, 0); p.SepLight = C(0, 120, 50);
                    p.Hi = C(230, 255, 235);
                    p.Caption = new Font("Consolas", 11f, FontStyle.Bold); p.Title = new Font("Consolas", 14f, FontStyle.Bold);
                    p.Rad = 2; p.Dark = true;
                    break;
                case 6: // GTA VI (Vice City): por do sol rosa/laranja
                    p.Face = C(58, 20, 84); p.Border = C(255, 110, 150); p.GroupLine = C(255, 120, 160); p.GroupText = C(255, 214, 96);
                    p.Sel = C(220, 60, 130); p.TextBorder = C(160, 74, 128);
                    p.PaneTop = C(255, 110, 60); p.PaneBot = C(90, 20, 110); p.PaneMid = C(180, 60, 110); p.PaneText = C(255, 244, 220);
                    p.GraphBg = C(20, 6, 36); p.GraphGrid = C(84, 32, 96); p.GraphText = C(255, 190, 70);
                    p.OptBorder = C(255, 140, 90); p.OptMark = C(255, 200, 70);
                    p.Text = C(255, 250, 240); p.Dim = C(226, 190, 214); p.Good = C(90, 230, 170); p.Bad = C(255, 96, 116); p.Dis = C(124, 92, 124);
                    p.EditBg = C(34, 10, 54); p.HitBg = C(120, 24, 70);
                    p.BtnA = C(255, 124, 90); p.BtnB = C(190, 40, 120); p.BtnDownA = C(150, 30, 100); p.BtnDownB = C(220, 80, 110); p.Hot = C(255, 214, 90);
                    p.SelA = C(255, 134, 100); p.SelB = C(190, 50, 130); p.OptA = C(90, 38, 112); p.OptB = C(54, 24, 80);
                    p.TrackBg = C(34, 10, 54); p.Tick = C(224, 124, 152); p.ThumbA = C(255, 194, 90); p.ThumbB = C(220, 60, 120); p.ThumbLine = C(255, 244, 220);
                    p.CapA = C(255, 140, 60); p.CapB = C(200, 40, 130); p.CapFrame = C(30, 10, 50); p.CapText = C(255, 246, 230); p.CapShadow = C(90, 10, 60);
                    p.CapBtn1 = C(255, 200, 100); p.CapBtn2 = C(230, 80, 110); p.CapClose1 = C(255, 110, 110); p.CapClose2 = C(190, 30, 60); p.CapX = C(40, 10, 40);
                    p.ProgBg = C(40, 16, 64); p.ProgBorder = C(255, 140, 90); p.Prog1 = C(255, 200, 80); p.Prog2 = C(240, 60, 130);
                    p.SepDark = C(20, 6, 36); p.SepLight = C(150, 70, 130);
                    p.Hi = C(255, 226, 200);
                    p.Rad = 3; p.Dark = true;
                    break;
            }
            return p;
        }
    }

    // ------------------------------------------------------------------
    //  Temas: 0 Luna (XP), 1 Frutiger Aero (Win7), 2 Dark/AMOLED, 3 Neon, 4 Steampunk, 5 Vintage, 6 GTA VI
    // ------------------------------------------------------------------
#pragma warning disable 0649
    static class Xp
    {
        public static readonly string[] ThemeIds = { "luna", "aero", "dark", "neon", "steam", "retro", "gta6", "real10", "matrix" };
        public static readonly string[] ThemeNames = {
            "Luna (Win XP)", "Frutiger Aero (Win 7)", "Dark",
            "CyberPunk", "SteamPunk", "Vintage (Win 95)", "GTA VI", "Realistic (Win 10)", "Matrix" };
        // ordem em que os temas aparecem no menu (indices internos de ThemeIds/ThemeNames; os ids salvos nao mudam)
        public static readonly int[] MenuOrder = { 5, 0, 1, 7, 2, 4, 3, 6, 8 };
        public static int Theme;
        public static bool Aero, Bevel, Square, Dark;
        public static int Rad = 3;
        public static Color Face, Border, GroupLine, GroupText, Sel, TextBorder, PaneTop, PaneBot, PaneMid, PaneText;
        public static Color GraphBg, GraphGrid, GraphText, OptBorder, OptMark;
        public static Color Text, Dim, Good, Bad, Dis, EditBg, HitBg, Hi;
        public static Brush HiBr = Brushes.White;
        public static Color BtnA, BtnB, BtnDownA, BtnDownB, Hot, SelA, SelB, OptA, OptB;
        public static Color TrackBg, Tick, ThumbA, ThumbB, ThumbLine;
        public static Color CapA, CapB, CapFrame, CapText, CapShadow, CapBtn1, CapBtn2, CapClose1, CapClose2, CapX;
        public static Color ProgBg, ProgBorder, Prog1, Prog2, SepDark, SepLight;
        public static Font Ui, UiBold, Caption, Big, Title;
        static Font pUi, pBold, pBig, pCap;
        static Color pFace;
        static Pal[] pals;
        public static List<Form> Forms = new List<Form>();

        static Xp() { SetTheme(0); }

        public static int IdOf(string id)
        {
            for (int i = 0; i < ThemeIds.Length; i++) if (ThemeIds[i] == id) return i;
            return 0;
        }

        public static void SetTheme(int t)
        {
            if (t < 0 || t >= ThemeIds.Length) t = 0;
            pUi = Ui; pBold = UiBold; pBig = Big; pCap = Caption; pFace = Face;
            if (pals == null)
            {
                pals = new Pal[ThemeIds.Length];
                for (int i = 0; i < pals.Length; i++) pals[i] = Pal.Make(i);
            }
            Theme = t; Aero = t == 1;
            Pal p = pals[t];
            foreach (FieldInfo f in typeof(Pal).GetFields())
            {
                FieldInfo d = typeof(Xp).GetField(f.Name, BindingFlags.Public | BindingFlags.Static);
                if (d != null) d.SetValue(null, f.GetValue(p));
            }
            HiBr = new SolidBrush(Hi);
        }

        // Cores "de papel" (texto, destaque, verde, vermelho, cinza) trocam junto com o tema
        static Color Remap(Color c)
        {
            if (c.A == 0 || pals == null) return c;
            int a = c.ToArgb();
            foreach (Pal p in pals)
            {
                if (p.Text.ToArgb() == a) return Text;
                if (p.GroupText.ToArgb() == a) return GroupText;
                if (p.Good.ToArgb() == a) return Good;
                if (p.Bad.ToArgb() == a) return Bad;
                if (p.Dim.ToArgb() == a) return Dim;
            }
            return c;
        }

        // Aplica fontes/cores do tema atual a uma janela e a todos os controles dela
        public static void Apply(Control c)
        {
            if (c.Font == pUi) c.Font = Ui;
            else if (c.Font == pBold) c.Font = UiBold;
            else if (c.Font == pBig) c.Font = Big;
            else if (c.Font == pCap) c.Font = Caption;
            if (c is Form) c.BackColor = Face;
            else if (c is TaskPane) c.BackColor = PaneMid;
            else if (c is XpText) c.BackColor = TextBorder;
            else if (c is ListView || c is ListBox || c is ComboBox || c is TextBoxBase)
            {
                c.BackColor = EditBg; c.ForeColor = Text;
                ComboBox cb = c as ComboBox;
                if (cb != null) cb.FlatStyle = (Dark || Bevel) ? FlatStyle.Flat : FlatStyle.Standard;
                ListView lv = c as ListView;
                if (lv != null)
                    foreach (ListViewItem it in lv.Items)
                    {
                        Color n = Remap(it.ForeColor);
                        if (n != it.ForeColor) it.ForeColor = n;
                    }
            }
            else if (c is Label && (c.Tag as string) == "warn") { c.BackColor = EditBg; c.ForeColor = Text; }
            else if (c.BackColor.A != 0 && c.BackColor.ToArgb() == pFace.ToArgb()) c.BackColor = Face;
            if (!(c is ListView || c is ListBox || c is ComboBox || c is TextBoxBase) && c.ForeColor.A != 0)
            {
                Color n = Remap(c.ForeColor);
                if (n != c.ForeColor) c.ForeColor = n;
            }
            if (c is XpGroup || c is TaskPane || c.GetType() == typeof(Panel)) Fx.Hook(c);
            if (c is ScrollableControl) Fx.HookScroll(c);
            foreach (Control k in c.Controls) Apply(k);
            XpText xt = c as XpText;
            if (xt != null) xt.Height = xt.Box.PreferredHeight + 4;
            c.Invalidate();
        }

        // fundo de um controle desenhado pelo programa: a cor do pai ou, no Realistic, o mesmo pedaco do fundo acrilico do pai
        public static void ClearBack(Control c, Graphics g)
        {
            Control p = c.Parent;
            Control q = p; while (q != null && q.BackColor.A < 255) q = q.Parent;   // painel transparente: a cor de quem esta atras dele (limpar com Transparent sai preto)
            g.Clear(q != null ? q.BackColor : Face);
            if (Theme == 7 && q != null && Fx.Acrylic(q)) Fx.DrawAcrylic(c, g);
        }

        public static void ApplyAll()
        {
            foreach (Form f in new List<Form>(Forms))
            {
                Apply(f);
                XpForm xf = f as XpForm;
                if (xf != null) xf.RefreshFrame();
            }
        }

        // Relevo estilo Windows 95 (retro)
        public static void Bevel3D(Graphics g, Rectangle r, bool down, Color? fill)
        {
            if (fill.HasValue) using (SolidBrush b = new SolidBrush(fill.Value)) g.FillRectangle(b, r);
            Color hi = Color.White, lo = Color.FromArgb(64, 64, 64), mid = Color.FromArgb(128, 128, 128), lite = Color.FromArgb(223, 223, 223);
            if (down) { Color t = hi; hi = lo; lo = t; t = lite; lite = mid; mid = t; }
            int x0 = r.X, y0 = r.Y, x1 = r.Right - 1, y1 = r.Bottom - 1;
            using (Pen p1 = new Pen(hi)) { g.DrawLine(p1, x0, y0, x1 - 1, y0); g.DrawLine(p1, x0, y0, x0, y1 - 1); }
            using (Pen p2 = new Pen(lo)) { g.DrawLine(p2, x0, y1, x1, y1); g.DrawLine(p2, x1, y0, x1, y1); }
            using (Pen p3 = new Pen(lite)) { g.DrawLine(p3, x0 + 1, y0 + 1, x1 - 2, y0 + 1); g.DrawLine(p3, x0 + 1, y0 + 1, x0 + 1, y1 - 2); }
            using (Pen p4 = new Pen(mid)) { g.DrawLine(p4, x0 + 1, y1 - 1, x1 - 1, y1 - 1); g.DrawLine(p4, x1 - 1, y0 + 1, x1 - 1, y1 - 1); }
        }
        // Botao "vidro" do Windows 7: duas metades com degrade + brilho interno
        public static void Glass(Graphics g, Rectangle r, int rad, Color t1, Color t2, Color b1, Color b2, Color border)
        {
            int h2 = Math.Max(2, r.Height / 2);
            using (GraphicsPath p = Round(r, rad))
            {
                g.SetClip(p);
                using (LinearGradientBrush u = new LinearGradientBrush(new Rectangle(r.X, r.Y, r.Width, h2), t1, t2, 90f))
                    g.FillRectangle(u, r.X, r.Y, r.Width, h2);
                using (LinearGradientBrush l = new LinearGradientBrush(new Rectangle(r.X, r.Y + h2, r.Width, Math.Max(2, r.Height - h2)), b1, b2, 90f))
                    g.FillRectangle(l, r.X, r.Y + h2, r.Width, r.Height - h2);
                g.ResetClip();
                using (Pen bp = new Pen(border)) g.DrawPath(bp, p);
            }
            using (GraphicsPath ip = Round(Rectangle.Inflate(r, -1, -1), Math.Max(1, rad - 1)))
            using (Pen wp = new Pen(Color.FromArgb(140, 255, 255, 255)))
                g.DrawPath(wp, ip);
        }

        public static GraphicsPath Round(Rectangle r, int rad)
        {
            int d = rad * 2, x = r.X, y = r.Y, w = r.Width - 1, h = r.Height - 1;
            GraphicsPath p = new GraphicsPath();
            if (rad <= 0 || r.Width < d + 1 || r.Height < d + 1) { p.AddRectangle(new Rectangle(x, y, Math.Max(1, w), Math.Max(1, h))); return p; }
            p.AddArc(x, y, d, d, 180, 90);
            p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // Logo: esfera dourada 3D em pixel art (grade 20x20, ampliada sem suavizar)
        public const string Version = "v1.74";
        public const int LogoGrid = 20;
        // v1.58: icone das janelas criado uma vez so (antes cada janela criava um icone novo que nunca era liberado)
        static Icon appIcon;
        public static Icon AppIcon
        {
            get
            {
                if (appIcon == null) { using (Bitmap b = Logo(2)) appIcon = Icon.FromHandle(b.GetHicon()); }
                return appIcon;
            }
        }
        public static Bitmap Logo(int scale)
        {
            int N = LogoGrid;
            Bitmap px = new Bitmap(N, N, PixelFormat.Format32bppArgb);
            double c = (N - 1) / 2.0, R = N / 2.0 - 0.3;
            double lx = -0.5, ly = -0.6, lz = 0.62, ln = Math.Sqrt(lx * lx + ly * ly + lz * lz);
            lx /= ln; ly /= ln; lz /= ln;
            int[,] bayer = { { 0, 2 }, { 3, 1 } };
            Color outline = Color.FromArgb(92, 52, 0);
            Color[] tone = {
                Color.FromArgb(140, 84, 0), Color.FromArgb(184, 116, 4), Color.FromArgb(222, 152, 12),
                Color.FromArgb(248, 190, 36), Color.FromArgb(255, 220, 84), Color.FromArgb(255, 247, 186) };
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    if (!InSphere(x, y, c, R)) continue;
                    bool edge = !InSphere(x - 1, y, c, R) || !InSphere(x + 1, y, c, R) || !InSphere(x, y - 1, c, R) || !InSphere(x, y + 1, c, R);
                    if (edge) { px.SetPixel(x, y, outline); continue; }
                    double dx = (x - c) / R, dy = (y - c) / R;
                    double dz = Math.Sqrt(Math.Max(0, 1 - dx * dx - dy * dy));
                    double lam = dx * lx + dy * ly + dz * lz;
                    // luz refletida suave embaixo/direita para dar volume
                    lam += 0.10 * Math.Max(0, dx * 0.6 + dy * 0.7) * (1 - dz);
                    lam += (bayer[y % 2, x % 2] - 1.5) * 0.035;
                    int t = lam < 0.12 ? 0 : lam < 0.34 ? 1 : lam < 0.56 ? 2 : lam < 0.76 ? 3 : lam < 0.90 ? 4 : 5;
                    px.SetPixel(x, y, tone[t]);
                }
            // brilho especular em pixels
            Color hi = Color.FromArgb(255, 255, 235);
            px.SetPixel(5, 5, hi); px.SetPixel(6, 5, hi); px.SetPixel(5, 6, hi);
            px.SetPixel(7, 4, tone[5]); px.SetPixel(4, 7, tone[5]);

            Bitmap b = new Bitmap(N * scale, N * scale);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(px, new Rectangle(0, 0, N * scale, N * scale), 0, 0, N, N, GraphicsUnit.Pixel);
            }
            px.Dispose();
            return b;
        }
        static bool InSphere(int x, int y, double c, double R)
        {
            double dx = x - c, dy = y - c;
            return dx * dx + dy * dy <= R * R;
        }
    }
#pragma warning restore 0649
}
