// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Controles visuais (botoes, abas, graficos, janelas base, dicas)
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
    //  Controles desenhados no estilo XP
    // ------------------------------------------------------------------
    // v1.71: Click de um controle desenhado por nos (Control + StandardClick) dispara com QUALQUER botao do mouse; aqui so vale o esquerdo.
    // Sem MouseEventArgs = veio do teclado ou do proprio programa
    static class Clique { public static bool Ok(EventArgs e) { MouseEventArgs m = e as MouseEventArgs; return m == null || m.Button == MouseButtons.Left; } }

    class XpButton : Control
    {
        bool hot, down, key;
        public bool Red;   // botao vermelho (acao agressiva)
        public XpButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            SetStyle(ControlStyles.StandardDoubleClick, false);   // v1.71: cliques rapidos contam todos (o 2o virava "duplo clique" e se perdia), como nos botoes do Windows
            Font = Xp.Ui; Size = new Size(90, 24); TabStop = true;
        }
        // v1.71: so o botao esquerdo; e, com o foco (Tab), Enter e Espaco acionam, com o contorno pontilhado do Windows mostrando onde ele esta
        protected override void OnClick(EventArgs e) { if (Clique.Ok(e)) base.OnClick(e); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled || e.Modifiers != Keys.None) return;
            if (e.KeyCode == Keys.Enter) { e.Handled = true; OnClick(EventArgs.Empty); }
            else if (e.KeyCode == Keys.Space) { e.Handled = true; key = true; if (!down) { down = true; Invalidate(); } }
        }
        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if (e.KeyCode == Keys.Space && key) { key = false; down = false; Invalidate(); e.Handled = true; OnClick(EventArgs.Empty); }
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { if (key) { key = false; down = false; } Invalidate(); base.OnLostFocus(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Desenha(e);
            if (Focused && Enabled && ShowFocusCues && !Xp.Bevel && Width > 12 && Height > 12) ControlPaint.DrawFocusRectangle(e.Graphics, new Rectangle(3, 3, Width - 6, Height - 6));
        }
        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = true; Focus(); Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        void Desenha(PaintEventArgs e)
        {
            if (Width < 1 || Height < 1) return;   // v1.66: o pincel de degrade da erro com tamanho 0
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Xp.ClearBack(this, g);
            Rectangle r = new Rectangle(0, 0, Width, Height);
            if (Red)
            {
                Color ra = !Enabled ? Color.FromArgb(200, 170, 170) : down ? Color.FromArgb(150, 12, 12) : hot ? Color.FromArgb(255, 96, 80) : Color.FromArgb(236, 56, 44);
                Color rb = !Enabled ? Color.FromArgb(170, 130, 130) : down ? Color.FromArgb(200, 40, 30) : hot ? Color.FromArgb(200, 24, 18) : Color.FromArgb(160, 10, 10);
                using (GraphicsPath rp = Xp.Round(new Rectangle(0, 0, Width - 1, Height - 1), 4))
                {
                    using (LinearGradientBrush rbr = new LinearGradientBrush(r, ra, rb, 90f)) g.FillPath(rbr, rp);
                    using (Pen rpen = new Pen(Color.FromArgb(90, 0, 0))) g.DrawPath(rpen, rp);
                }
                TextRenderer.DrawText(g, Text, Font, down ? new Rectangle(1, 1, Width, Height) : r, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                return;
            }
            if (Xp.Aero)
            {
                Color t1, t2, b1, b2, bd;
                if (!Enabled) { t1 = Color.FromArgb(244, 244, 244); t2 = Color.FromArgb(240, 240, 240); b1 = Color.FromArgb(235, 235, 235); b2 = Color.FromArgb(230, 230, 230); bd = Color.FromArgb(173, 178, 181); }
                else if (down) { t1 = Color.FromArgb(196, 229, 246); t2 = Color.FromArgb(172, 219, 243); b1 = Color.FromArgb(146, 206, 237); b2 = Color.FromArgb(104, 177, 225); bd = Color.FromArgb(44, 98, 139); }
                else if (hot) { t1 = Color.FromArgb(234, 246, 253); t2 = Color.FromArgb(217, 240, 252); b1 = Color.FromArgb(190, 230, 253); b2 = Color.FromArgb(167, 217, 245); bd = Color.FromArgb(60, 127, 177); }
                else { t1 = Color.FromArgb(242, 242, 242); t2 = Color.FromArgb(235, 235, 235); b1 = Color.FromArgb(221, 221, 221); b2 = Color.FromArgb(207, 207, 207); bd = Color.FromArgb(112, 112, 112); }
                Xp.Glass(g, r, 3, t1, t2, b1, b2, bd);
                TextRenderer.DrawText(g, Text, Font, r, Enabled ? Color.Black : Xp.Dis,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                return;
            }
            if (Xp.Bevel)
            {
                Xp.Bevel3D(g, r, down, down ? Xp.BtnDownA : Xp.BtnA);
                if (Focused && Enabled) using (Pen fp = new Pen(Color.Black) { DashStyle = DashStyle.Dot }) g.DrawRectangle(fp, 4, 4, Width - 9, Height - 9);
                Rectangle tr = down ? new Rectangle(1, 1, Width, Height) : r;
                TextRenderer.DrawText(g, Text, Font, tr, Enabled ? Xp.Text : Xp.Dis, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                return;
            }
            if (Xp.Theme == 4)
            {
                Fx.BrassPlate(g, r, down, hot && Enabled, Enabled, true);
                TextRenderer.DrawText(g, Text, Font, down ? new Rectangle(1, 1, Width, Height) : r, Enabled ? Xp.Text : Xp.Dis,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                return;
            }
            Color c1 = down ? Xp.BtnDownA : Xp.BtnA;
            Color c2 = down ? Xp.BtnDownB : Xp.BtnB;
            // desativado: fundo apagado (perto da cor da janela) e texto "Dim", para nao ficar texto escuro sobre o gradiente colorido (ex.: GTA VI)
            if (!Enabled) { c1 = MixC(c1, Xp.Face, 0.72); c2 = MixC(c2, Xp.Face, 0.72); }
            using (GraphicsPath p = Xp.Round(r, Xp.Rad))
            {
                using (LinearGradientBrush br = new LinearGradientBrush(r, c1, c2, 90f)) g.FillPath(br, p);
                using (Pen pen = new Pen(Enabled ? Xp.Border : Xp.Dis)) g.DrawPath(pen, p);
            }
            if (hot && Enabled && !down)
            {
                using (GraphicsPath ip = Xp.Round(Rectangle.Inflate(r, -2, -2), 2))
                using (Pen hp = new Pen(Xp.Hot, 2f))
                    g.DrawPath(hp, ip);
            }
            TextRenderer.DrawText(g, Text, Font, r, Enabled ? Xp.Text : Xp.Dim,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
        static Color MixC(Color a, Color b, double t) { return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t)); }
    }

    // Radio / CheckBox estilo XP
    class XpOption : Control
    {
        bool chk, hot, key;
        public bool Radio;
        public event EventHandler CheckedChanged;
        public XpOption()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            SetStyle(ControlStyles.StandardDoubleClick, false);   // v1.71: ver XpButton
            Font = Xp.Ui; Size = new Size(200, 18);
            MouseEnter += delegate { hot = true; Invalidate(); };
            MouseLeave += delegate { hot = false; Invalidate(); };
        }
        public bool Checked
        {
            get { return chk; }
            set
            {
                if (chk == value) return;
                chk = value;
                if (value && Radio && Parent != null)
                    foreach (Control c in Parent.Controls)
                    {
                        XpOption o = c as XpOption;
                        if (o != null && o != this && o.Radio) o.Checked = false;
                    }
                Invalidate();
                if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            }
        }
        protected override void OnClick(EventArgs e) { if (!Clique.Ok(e)) return; if (Radio) Checked = true; else Checked = !Checked; base.OnClick(e); }
        // v1.71: com o foco (Tab), Espaco marca/desmarca
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (!e.Handled && e.KeyData == Keys.Space) { e.Handled = true; key = true; } }
        protected override void OnKeyUp(KeyEventArgs e) { base.OnKeyUp(e); if (e.KeyCode == Keys.Space && key) { key = false; e.Handled = true; OnClick(EventArgs.Empty); } }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { key = false; Invalidate(); base.OnLostFocus(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Xp.ClearBack(this, g);
            int y = (Height - 13) / 2;
            int ox = 1;
            if (Xp.Theme == 4 && !string.IsNullOrEmpty(Text)) { Fx.BrassPlate(g, new Rectangle(0, 0, Width, Height), false, hot, Enabled, false); ox = 6; }
            Rectangle b = new Rectangle(ox, y, 12, 12);
            using (LinearGradientBrush br = new LinearGradientBrush(b, (Xp.Aero && hot) ? Color.FromArgb(190, 230, 253) : Xp.OptA, (Xp.Aero && hot) ? Color.FromArgb(234, 246, 253) : Xp.OptB, 45f))
            {
                if (Radio) g.FillEllipse(br, b); else g.FillRectangle(br, b);
            }
            using (Pen p = new Pen((Xp.Aero && hot) ? Color.FromArgb(60, 127, 177) : Xp.OptBorder))
            {
                if (Radio) g.DrawEllipse(p, b); else g.DrawRectangle(p, b);
            }
            if (chk)
            {
                Color green = Xp.OptMark;
                if (Radio)
                {
                    using (SolidBrush gb = new SolidBrush(green)) g.FillEllipse(gb, b.X + 3, b.Y + 3, 6, 6);
                }
                else
                {
                    using (Pen cp = new Pen(green, 2f))
                        g.DrawLines(cp, new Point[] { new Point(b.X + 2, b.Y + 6), new Point(b.X + 5, b.Y + 9), new Point(b.X + 10, b.Y + 3) });
                }
            }
            TextRenderer.DrawText(g, Text, Font, new Point(ox + 18, (Height - Font.Height) / 2), Enabled ? Xp.Text : Xp.Dis);
            if (Focused && Enabled && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, new Rectangle(0, 0, Width, Height));
        }
    }

    // Slider (trackbar) estilo XP
    class XpSlider : Control
    {
        const int PAD = 8;
        int min = 0, max = 100, val = 0;
        bool drag;
        public event EventHandler ValueChanged;
        public XpSlider()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.Selectable, true);
            Height = 34; Width = 300; TabStop = true;
        }
        public int Minimum { get { return min; } set { min = value; if (val < min) val = min; Invalidate(); } }
        public int Maximum { get { return max; } set { max = value; if (val > max) val = max; Invalidate(); } }
        public int Value
        {
            get { return val; }
            set
            {
                int v = Math.Max(min, Math.Min(max, value));
                if (v == val) return;
                val = v; Invalidate();
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }
        void FromX(int x)
        {
            double f = (x - PAD) / (double)Math.Max(1, Width - 2 * PAD);
            Value = min + (int)Math.Round(f * (max - min));
        }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left && Enabled) { drag = true; Focus(); FromX(e.X); } base.OnMouseDown(e); }
        protected override void OnMouseMove(MouseEventArgs e) { if (drag) FromX(e.X); base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e) { drag = false; Invalidate(); base.OnMouseUp(e); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Down) Value = val - 1;
            else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Up) Value = val + 1;
            else if (e.KeyCode == Keys.PageDown) Value = val - 10;
            else if (e.KeyCode == Keys.PageUp) Value = val + 10;
            base.OnKeyDown(e);
        }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Xp.ClearBack(this, g);
            int cy = Height / 2, x0 = PAD, x1 = Width - PAD;
            using (SolidBrush tb = new SolidBrush(Xp.TrackBg)) g.FillRectangle(tb, x0, cy - 2, x1 - x0, 4);
            using (Pen d = new Pen(Xp.Tick))
            {
                g.DrawRectangle(d, x0, cy - 2, x1 - x0, 4);
                for (int i = 0; i <= 10; i++)
                {
                    int x = x0 + (x1 - x0) * i / 10;
                    g.DrawLine(d, x, cy + 11, x, cy + 14);
                }
            }
            float px = x0 + (x1 - x0) * (float)(val - min) / Math.Max(1, max - min);
            PointF[] poly = {
                new PointF(px - 5, cy - 11), new PointF(px + 5, cy - 11), new PointF(px + 5, cy + 4),
                new PointF(px, cy + 10), new PointF(px - 5, cy + 4) };
            Color a = drag ? Color.FromArgb(200, 222, 255) : Xp.ThumbA;
            Color b = drag ? Color.FromArgb(140, 180, 240) : Xp.ThumbB;
            if (!Enabled) { a = Xp.BtnDownB; b = Xp.BtnDownA; }
            using (LinearGradientBrush br = new LinearGradientBrush(new RectangleF(px - 5, cy - 11, 10, 21), a, b, 90f))
                g.FillPolygon(br, poly);
            using (Pen p = new Pen(Enabled ? Xp.ThumbLine : Xp.Dis))
                g.DrawPolygon(p, poly);
        }
    }

    // Caixa de texto com borda azul-acinzentada do XP
    class XpText : Panel
    {
        public TextBox Box = new TextBox();
        public XpText()
        {
            BackColor = Xp.TextBorder;
            Padding = new Padding(1);
            Box.BorderStyle = BorderStyle.None;
            Box.Font = Xp.Ui;
            Box.BackColor = Xp.EditBg; Box.ForeColor = Xp.Text;
            Box.Dock = DockStyle.Fill;
            Controls.Add(Box);
            Box.KeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.Control && e.KeyCode == Keys.A) { Box.SelectAll(); e.SuppressKeyPress = true; e.Handled = true; }
            };
            Height = Box.PreferredHeight + 4;
            Width = 60;
        }
        public override string Text { get { return Box.Text; } set { Box.Text = value; } }
        public bool ReadOnly { get { return Box.ReadOnly; } set { Box.ReadOnly = value; } }
    }

    // divisoria em cano (so aparece no tema Steampunk)
    class PipeBar : Control
    {
        public bool Horiz;
        public PipeBar() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); TabStop = false; }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Xp.ClearBack(this, g);
            if (Xp.Theme != 4) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (Horiz) Fx.HPipe(g, 0, Width, Height / 2f, 5); else Fx.VPipe(g, Width / 2f, 0, Height, 5);
        }
    }

    // v1.73: divisoria fina em pe, na cor das molduras do tema em uso (cartoes do Benchmark)
    class SepV : Control
    {
        public SepV() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); TabStop = false; }
        protected override void OnPaint(PaintEventArgs e) { e.Graphics.Clear(Xp.GroupLine); }
    }

    // linha divisoria 3D (some no tema Steampunk)
    class RuleLine : Control
    {
        public RuleLine() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); TabStop = false; }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Xp.ClearBack(this, g);
            if (Xp.Theme == 4) return;
            using (Pen d = new Pen(SystemColors.ControlDark)) g.DrawLine(d, 0, 0, Width, 0);
            using (Pen l = new Pen(SystemColors.ControlLightLight)) g.DrawLine(l, 0, 1, Width, 1);
        }
    }

    // Caixa de grupo estilo XP
    class XpGroup : Panel
    {
        string title = "";
        public string Title { get { return title; } set { title = value; Invalidate(); } }
        public XpGroup() { DoubleBuffered = true; BackColor = Xp.Face; }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            Fx.Draw(this, g);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (Xp.Theme == 4)
            {
                if (string.IsNullOrEmpty(title)) return;
                Size ts = TextRenderer.MeasureText(title, Xp.UiBold);
                Rectangle plate = new Rectangle(2, 0, ts.Width + 18, 21);
                Fx.GroupBrass(g, Width, Height, plate);
                TextRenderer.DrawText(g, title, Xp.UiBold, new Point(plate.X + 9, 2), Xp.GroupText);
                return;
            }
            else if (Xp.Theme == 7)
            {
                // Realistic: sem retangulo de cor solida atras do titulo (o fundo acrilico continua visivel); a linha so contorna o titulo
                Size tz = TextRenderer.MeasureText(title, Xp.UiBold);
                Region oc = g.Clip;
                if (!string.IsNullOrEmpty(title)) g.SetClip(new Rectangle(7, 0, tz.Width + 6, 17), CombineMode.Exclude);
                using (GraphicsPath p = Xp.Round(new Rectangle(0, 8, Width, Height - 8), 4)) using (Pen pen = new Pen(Xp.GroupLine)) g.DrawPath(pen, p);
                g.Clip = oc; oc.Dispose();   // v1.59: a regiao copiada e liberada
                TextRenderer.DrawText(g, title, Xp.UiBold, new Point(9, 1), Xp.GroupText);
                return;
            }
            else using (GraphicsPath p = Xp.Round(new Rectangle(0, 8, Width, Height - 8), Xp.Aero ? 6 : 4))
            using (Pen pen = new Pen(Xp.GroupLine))
                g.DrawPath(pen, p);
            if (Xp.Aero)
                using (GraphicsPath p2 = Xp.Round(new Rectangle(1, 9, Width - 2, Height - 10), 5))
                using (Pen wp = new Pen(Color.FromArgb(210, 255, 255, 255)))
                    g.DrawPath(wp, p2);
            Size sz = TextRenderer.MeasureText(title, Xp.UiBold);
            if (string.IsNullOrEmpty(title)) return;   // v1.71: sem titulo nao abre o vao na linha de cima
            using (SolidBrush b = new SolidBrush(BackColor)) g.FillRectangle(b, 9, 0, sz.Width + 2, 16);
            TextRenderer.DrawText(g, title, Xp.UiBold, new Point(9, 1), Xp.GroupText);
        }
    }

    // Painel lateral (azul Luna ou vidro Aero) - so icones
    class TaskPane : Panel
    {
        static void Bubble(Graphics g, int x, int y, int d)
        {
            using (SolidBrush f = new SolidBrush(Color.FromArgb(38, 255, 255, 255))) g.FillEllipse(f, x, y, d, d);
            using (Pen p = new Pen(Color.FromArgb(150, 255, 255, 255), 1.2f)) g.DrawEllipse(p, x, y, d, d);
            using (SolidBrush h = new SolidBrush(Color.FromArgb(170, 255, 255, 255))) g.FillEllipse(h, x + d * 0.2f, y + d * 0.14f, d * 0.34f, d * 0.22f);
        }
        public int SepY = 310;   // v1.52: abaixo do botao Rede (o botao da placa-mae empurrou os de baixo)
        public TaskPane() { DoubleBuffered = true; BackColor = Xp.PaneMid; }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 1 || Height < 1) return;   // v1.66: o pincel de degrade da erro com tamanho 0
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (LinearGradientBrush br = new LinearGradientBrush(ClientRectangle, Xp.PaneTop, Xp.PaneBot, 90f))
                g.FillRectangle(br, ClientRectangle);
            Fx.Draw(this, g);
            if (Xp.Aero)
            {
                // fundo azul/aqua com reflexo de vidro e bolhas (Frutiger Aero)
                using (LinearGradientBrush ag = new LinearGradientBrush(ClientRectangle, Color.White, Color.White, 90f))
                {
                    ColorBlend cb = new ColorBlend(4);
                    cb.Positions = new float[] { 0f, 0.35f, 0.75f, 1f };
                    cb.Colors = new Color[] { Color.FromArgb(216, 238, 253), Color.FromArgb(152, 207, 241), Color.FromArgb(106, 192, 224), Color.FromArgb(122, 208, 192) };
                    ag.InterpolationColors = cb;
                    g.FillRectangle(ag, ClientRectangle);
                }
                using (GraphicsPath gl = new GraphicsPath())
                {
                    gl.AddEllipse(-Width, -Height / 2, Width * 3, Height);
                    using (LinearGradientBrush gb = new LinearGradientBrush(new Rectangle(0, 0, Width, Height / 2 + 2), Color.FromArgb(125, 255, 255, 255), Color.FromArgb(8, 255, 255, 255), 90f))
                        g.FillPath(gb, gl);
                }
                Bubble(g, -22, Height - 150, 112);
                Bubble(g, 30, Height - 70, 40);
                Bubble(g, 40, 430, 24);
                Bubble(g, 6, 190, 18);
                using (Pen edge = new Pen(Color.FromArgb(150, 110, 160, 210))) g.DrawLine(edge, Width - 1, 0, Width - 1, Height);
            }
            // separador entre os botoes de informacao (CPU, GPU, RAM, Saude, Rede) e os de controle: no vao de 2 px entre
            // Rede (y 212-259) e Ventoinhas (y 262). Antes ficava em y 338, atras do botao de OC, e sobravam dois risquinhos dos lados
            if (Xp.Theme == 4) Fx.VPipe(g, Width - 3, 0, Height, 5);
            else using (Pen dark = new Pen(Xp.SepDark))
            using (Pen light = new Pen(Xp.SepLight))
            {
                g.DrawLine(dark, 10, SepY, Width - 10, SepY);
                g.DrawLine(light, 10, SepY + 1, Width - 10, SepY + 1);
            }
            using (Font vf = new Font("Tahoma", 7f))
                TextRenderer.DrawText(g, Xp.Version, vf, new Rectangle(0, Height - 24, Width, 16), Xp.PaneText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    // dica dos icones do menu lateral: mostra o icone (resolucao nativa, do tema atual) acima da descricao
    class IconTip : ToolTip
    {
        readonly Dictionary<Control, string> kinds = new Dictionary<Control, string>(), texts = new Dictionary<Control, string>();
        const int MaxW = 340;
        Timer delay = new Timer(); Control pending, shown; string curText = "";
        public IconTip()
        {
            OwnerDraw = true; delay.Interval = 350;
            delay.Tick += delegate { delay.Stop(); if (pending != null) ShowFor(pending); };
            Popup += delegate(object s, PopupEventArgs e)
            {
                string head, body; Split(curText, out head, out body);
                e.ToolTipSize = Measure(head, body, BmpOf(e.AssociatedControl));
            };
            Draw += delegate(object s, DrawToolTipEventArgs e)
            {
                Graphics g = e.Graphics; Rectangle r = e.Bounds;
                using (SolidBrush bg = new SolidBrush(Xp.EditBg)) g.FillRectangle(bg, r);
                using (Pen bp = new Pen(Xp.Border)) g.DrawRectangle(bp, r.X, r.Y, r.Width - 1, r.Height - 1);
                Bitmap bm = BmpOf(e.AssociatedControl);
                int y = r.Y + 7;
                if (bm != null)
                {
                    GraphicsState st = g.Save();
                    g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(bm, r.X + (r.Width - bm.Width) / 2, y, bm.Width, bm.Height);
                    g.Restore(st);
                    y += bm.Height + 8;
                }
                string head, body; Split(e.ToolTipText, out head, out body);
                Size hs = TextRenderer.MeasureText(head, Xp.UiBold, new Size(MaxW, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, head, Xp.UiBold, new Rectangle(r.X + 8, y, r.Width - 16, hs.Height), Xp.Text, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                if (body.Length > 0)
                    TextRenderer.DrawText(g, body, Xp.Ui, new Rectangle(r.X + 8, y + hs.Height, r.Width - 16, r.Bottom - y - hs.Height - 4), Xp.Text, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            };
        }
        static Size Measure(string head, string body, Bitmap bm)
        {
            Size hs = TextRenderer.MeasureText(head, Xp.UiBold, new Size(MaxW, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            Size bs = body.Length > 0 ? TextRenderer.MeasureText(body, Xp.Ui, new Size(MaxW, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix) : Size.Empty;
            int w = Math.Max(Math.Max(hs.Width, bs.Width), bm != null ? bm.Width : 0) + 16;
            int h = hs.Height + bs.Height + (bm != null ? bm.Height + 8 : 0) + 14;
            return new Size(w, h);
        }
        static void Split(string t, out string head, out string body)
        {
            t = t ?? ""; int i = t.IndexOf('\n');
            if (i < 0) { head = t; body = ""; } else { head = t.Substring(0, i); body = t.Substring(i + 1); }
        }
        Bitmap BmpOf(Control c)
        {
            string k; return c != null && kinds.TryGetValue(c, out k) ? ArtIcons.Get(k) : null;
        }
        void ShowFor(Control c)
        {
            string t; if (!texts.TryGetValue(c, out t)) return;
            string head, body; Split(t, out head, out body);
            Size sz = Measure(head, body, BmpOf(c));
            Rectangle wa = Screen.FromControl(c).WorkingArea;
            Point org = c.PointToScreen(Point.Empty);
            int x = org.X + c.Width + 6, y = org.Y;
            if (x + sz.Width > wa.Right) x = org.X - sz.Width - 6;
            if (x < wa.Left) x = Math.Max(wa.Left, Math.Min(wa.Right - sz.Width, org.X));
            if (y + sz.Height > wa.Bottom) y = wa.Bottom - sz.Height;
            if (y < wa.Top) y = wa.Top;
            shown = c; curText = t;
            Show(t, c, c.PointToClient(new Point(x, y)), 30000);
        }
        public void SetIconTip(XpIconButton b, string text)
        {
            kinds[b] = b.Kind; texts[b] = text;
            b.MouseEnter += delegate { pending = b; delay.Stop(); delay.Start(); };
            b.MouseLeave += delegate { delay.Stop(); pending = null; if (shown == b) { Hide(b); shown = null; } };
            b.MouseDown += delegate { delay.Stop(); pending = null; if (shown == b) { Hide(b); shown = null; } };
            b.Disposed += delegate { kinds.Remove(b); texts.Remove(b); };
        }
    }

    class XpIconButton : Control
    {
        public string Kind;
        public bool Selected;
        public int Badge;   // 1 = play, 2 = parar (selo no canto)
        bool hot, down;
        public XpIconButton(string kind, int size)
        {
            Kind = kind;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.StandardClick, true);
            Size = new Size(size, size);
            Cursor = Cursors.Hand;
        }
        protected override void OnClick(EventArgs e) { if (Clique.Ok(e)) base.OnClick(e); }   // v1.71. O 2o clique rapido continua ignorado: num icone de iniciar/parar, o duplo clique abriria e fecharia o teste
        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Xp.ClearBack(this, g);
            Rectangle r = new Rectangle(0, 0, Width, Height);
            if (Xp.Aero)
            {
                Color t1 = Color.FromArgb(246, 249, 253), t2 = Color.FromArgb(234, 240, 248), b1 = Color.FromArgb(214, 224, 238), b2 = Color.FromArgb(192, 206, 226), bd = Color.FromArgb(128, 144, 172);
                if (Selected) { t1 = Color.FromArgb(206, 230, 252); t2 = Color.FromArgb(176, 212, 246); b1 = Color.FromArgb(132, 188, 238); b2 = Color.FromArgb(96, 164, 226); bd = Color.FromArgb(40, 92, 152); }
                else if (hot) { t1 = Color.FromArgb(238, 249, 255); t2 = Color.FromArgb(220, 242, 253); b1 = Color.FromArgb(190, 232, 253); b2 = Color.FromArgb(166, 218, 246); bd = Color.FromArgb(60, 127, 177); }
                if (down) { t1 = Color.FromArgb(196, 229, 246); t2 = Color.FromArgb(172, 219, 243); b1 = Color.FromArgb(146, 206, 237); b2 = Color.FromArgb(104, 177, 225); bd = Color.FromArgb(44, 98, 139); }
                Xp.Glass(g, r, 5, t1, t2, b1, b2, bd);
            }
            else
            {
                Color c1 = Xp.BtnA, c2 = Xp.BtnB;
                if (Selected) { c1 = Xp.SelA; c2 = Xp.SelB; }
                if (down) { c1 = Xp.BtnDownA; c2 = Xp.BtnDownB; }
                if (Xp.Bevel)
                {
                    Xp.Bevel3D(g, r, down || Selected, Selected && !down ? Color.FromArgb(224, 224, 224) : c1);
                }
                else
                {
                    using (GraphicsPath p = Xp.Round(r, Xp.Rad + 2))
                    {
                        using (LinearGradientBrush br = new LinearGradientBrush(r, c1, c2, 90f)) g.FillPath(br, p);
                        using (Pen pen = new Pen(Selected ? Xp.Sel : Xp.Border, Selected ? 2f : 1f)) g.DrawPath(pen, p);
                    }
                    if (hot && !down)
                        using (GraphicsPath ip = Xp.Round(Rectangle.Inflate(r, -2, -2), 4))
                        using (Pen hp = new Pen(Xp.Hot, 2f))
                            g.DrawPath(hp, ip);
                }
            }
            int pad = Math.Max(3, Width / 6);
            Draw(g, Kind, Rectangle.Inflate(r, -pad, -pad));
            if (Badge != 0)
            {
                float bs = Math.Max(16, Width * 0.42f);
                RectangleF br = new RectangleF(Width - bs - 1, Height - bs - 1, bs, bs);
                using (SolidBrush bb = new SolidBrush(Badge == 1 ? Color.FromArgb(34, 160, 60) : Color.FromArgb(200, 40, 40))) g.FillEllipse(bb, br);
                using (Pen bp = new Pen(Color.White, 1.6f)) g.DrawEllipse(bp, br);
                if (Badge == 1)
                    g.FillPolygon(Brushes.White, new PointF[] { new PointF(br.X + bs * 0.38f, br.Y + bs * 0.27f), new PointF(br.X + bs * 0.38f, br.Y + bs * 0.73f), new PointF(br.X + bs * 0.74f, br.Y + bs * 0.5f) });
                else
                    g.FillRectangle(Brushes.White, br.X + bs * 0.3f, br.Y + bs * 0.3f, bs * 0.4f, bs * 0.4f);
            }
        }

        // ponto da bandeira ondulada (u, v em 0..1)
        static PointF FlagPt(Rectangle ic, float u, float v)
        {
            float w = ic.Width, h = ic.Height;
            float wave = (float)Math.Sin(u * Math.PI * 1.7 + v * 0.6) * h * 0.07f;
            return new PointF(ic.X + w * (0.04f + 0.92f * u) + (v - 0.5f) * w * 0.06f, ic.Y + h * (0.10f + 0.78f * v) + wave);
        }
        // pontos de Bezier da chama (inner = 0 externa, 1 interna menor)
        static PointF[] FlamePts(Rectangle ic, float inner)
        {
            float[] c = { 0.50f, 0.98f,  0.12f, 0.98f,  0.06f, 0.62f,  0.28f, 0.40f,  0.30f, 0.55f,  0.38f, 0.58f,  0.42f, 0.50f,
                          0.40f, 0.30f,  0.50f, 0.12f,  0.58f, 0.00f,  0.62f, 0.22f,  0.82f, 0.30f,  0.88f, 0.58f,  0.94f, 0.84f,  0.78f, 0.98f };
            PointF[] r = new PointF[15];
            // ordem: P0, c1, c2, P1, c3, c4, P2, c5, c6, P3, c7, c8, P4, c9, c10 (o ultimo segmento fecha em P0)
            float k = inner > 0 ? 0.52f : 1f, ox = 0.5f, oy = 0.98f;
            for (int i = 0; i < 15; i++)
            {
                float x = c[i * 2], y = c[i * 2 + 1];
                if (inner > 0) { x = ox + (x - ox) * k; y = oy + (y - oy) * k - 0.02f; }
                r[i] = new PointF(ic.X + x * ic.Width, ic.Y + y * ic.Height);
            }
            return r;
        }

        static void Draw(Graphics g, string kind, Rectangle ic)
        {
            float w = ic.Width, h = ic.Height, cx = ic.X + w / 2f, cy = ic.Y + h / 2f, rad = Math.Min(w, h) / 2f;
            if (ArtIcons.Has(kind)) { ArtIcons.Draw(g, kind, ic); return; }
            switch (kind)
            {
                case "update":
                    {
                        // seta para baixo sobre uma bandeja: baixar/atualizar
                        using (Pen sh = new Pen(Color.FromArgb(0, 100, 200), Math.Max(2.4f, w * 0.18f))) { sh.StartCap = LineCap.Round; sh.EndCap = LineCap.Round; g.DrawLine(sh, cx, ic.Y + h * 0.06f, cx, ic.Y + h * 0.56f); }
                        using (SolidBrush hd = new SolidBrush(Color.FromArgb(30, 140, 235)))
                            g.FillPolygon(hd, new PointF[] { new PointF(ic.X + w * 0.12f, ic.Y + h * 0.46f), new PointF(ic.Right - w * 0.12f, ic.Y + h * 0.46f), new PointF(cx, ic.Y + h * 0.82f) });
                        using (Pen tr = new Pen(Color.FromArgb(0, 100, 200), Math.Max(2f, w * 0.14f))) { tr.StartCap = LineCap.Round; tr.EndCap = LineCap.Round; g.DrawLine(tr, ic.X + w * 0.04f, ic.Bottom - h * 0.04f, ic.Right - w * 0.04f, ic.Bottom - h * 0.04f); }
                        break;
                    }
                case "refresh":
                    {
                        // duas setas circulares: atualizar tudo
                        float pw = Math.Max(2.2f, w * 0.15f);
                        RectangleF rc = new RectangleF(ic.X + w * 0.14f, ic.Y + h * 0.14f, w * 0.72f, h * 0.72f);
                        Color rcol = Color.FromArgb(0, 140, 70);
                        for (int half = 0; half < 2; half++)
                        {
                            float start = half * 180f + 25f, sweep = 125f;
                            using (Pen pn = new Pen(rcol, pw)) { pn.StartCap = LineCap.Round; g.DrawArc(pn, rc, start, sweep); }
                            double a = (start + sweep) * Math.PI / 180.0;
                            float ex = cx + rc.Width / 2f * (float)Math.Cos(a), ey = cy + rc.Height / 2f * (float)Math.Sin(a);
                            float tx = -(float)Math.Sin(a), ty = (float)Math.Cos(a), nx = (float)Math.Cos(a), ny = (float)Math.Sin(a), hs = pw * 1.15f;
                            using (SolidBrush hb = new SolidBrush(rcol))
                                g.FillPolygon(hb, new PointF[] { new PointF(ex + tx * hs * 1.5f, ey + ty * hs * 1.5f), new PointF(ex + nx * hs * 1.35f, ey + ny * hs * 1.35f), new PointF(ex - nx * hs * 1.35f, ey - ny * hs * 1.35f) });
                        }
                        break;
                    }
                case "win10":
                case "win10on":
                    {
                        // logotipo do Windows 10: quatro paineis (azul = ligado, cinza = desligado)
                        bool on = kind == "win10on";
                        Color c1 = on ? Color.FromArgb(70, 170, 255) : Color.FromArgb(185, 190, 200), c2 = on ? Color.FromArgb(0, 105, 200) : Color.FromArgb(120, 126, 138);
                        PointF[][] panes = {
                            new PointF[] { new PointF(0f, 0.14f), new PointF(0.47f, 0.07f), new PointF(0.47f, 0.47f), new PointF(0f, 0.47f) },
                            new PointF[] { new PointF(0.53f, 0.06f), new PointF(1f, 0f), new PointF(1f, 0.47f), new PointF(0.53f, 0.47f) },
                            new PointF[] { new PointF(0f, 0.53f), new PointF(0.47f, 0.53f), new PointF(0.47f, 0.93f), new PointF(0f, 0.86f) },
                            new PointF[] { new PointF(0.53f, 0.53f), new PointF(1f, 0.53f), new PointF(1f, 1f), new PointF(0.53f, 0.94f) } };
                        RectangleF wb = new RectangleF(ic.X, ic.Y, w, h);
                        using (LinearGradientBrush wg = new LinearGradientBrush(wb, c1, c2, 90f))
                            foreach (PointF[] pn in panes)
                            {
                                PointF[] q = new PointF[4];
                                for (int i = 0; i < 4; i++) q[i] = new PointF(ic.X + pn[i].X * w, ic.Y + pn[i].Y * h);
                                g.FillPolygon(wg, q);
                            }
                        break;
                    }
                case "fan":
                    {
                        Rectangle fb = new Rectangle(ic.X - 1, ic.Y - 1, ic.Width + 2, ic.Height + 2);
                        using (GraphicsPath fp = Xp.Round(fb, 4))
                        {
                            using (LinearGradientBrush fg = new LinearGradientBrush(fb, Color.FromArgb(100, 112, 132), Color.FromArgb(34, 42, 56), 90f)) g.FillPath(fg, fp);
                            using (Pen fpn = new Pen(Color.FromArgb(16, 22, 32))) g.DrawPath(fpn, fp);
                        }
                        using (SolidBrush screw = new SolidBrush(Color.FromArgb(205, 214, 228)))
                        {
                            g.FillEllipse(screw, fb.X + 1.5f, fb.Y + 1.5f, 2.6f, 2.6f);
                            g.FillEllipse(screw, fb.Right - 4.2f, fb.Y + 1.5f, 2.6f, 2.6f);
                            g.FillEllipse(screw, fb.X + 1.5f, fb.Bottom - 4.2f, 2.6f, 2.6f);
                            g.FillEllipse(screw, fb.Right - 4.2f, fb.Bottom - 4.2f, 2.6f, 2.6f);
                        }
                        float r0 = rad * 0.9f;
                        using (SolidBrush hole = new SolidBrush(Color.FromArgb(12, 18, 30))) g.FillEllipse(hole, cx - r0, cy - r0, r0 * 2, r0 * 2);
                        using (Pen ring = new Pen(Color.FromArgb(150, 195, 240), 1.2f)) g.DrawEllipse(ring, cx - r0, cy - r0, r0 * 2, r0 * 2);
                        for (int i = 0; i < 7; i++)
                        {
                            GraphicsState st = g.Save();
                            g.TranslateTransform(cx, cy);
                            g.RotateTransform(i * 360f / 7f);
                            using (GraphicsPath bl = new GraphicsPath())
                            {
                                float hb = r0 * 0.16f, rr = r0 * 0.92f;
                                bl.AddBezier(0, -hb, rr * 0.55f, -rr * 0.2f, rr * 0.6f, -rr * 0.7f, rr * 0.14f, -rr);
                                bl.AddBezier(rr * 0.14f, -rr, -rr * 0.2f, -rr * 0.72f, -rr * 0.16f, -rr * 0.3f, 0, -hb);
                                bl.CloseFigure();
                                using (LinearGradientBrush bb = new LinearGradientBrush(new RectangleF(-rr * 0.3f, -rr, rr * 0.9f, rr), Color.FromArgb(160, 215, 255), Color.FromArgb(20, 90, 210), 60f)) g.FillPath(bb, bl);
                                using (Pen bp = new Pen(Color.FromArgb(10, 40, 110), 0.8f)) g.DrawPath(bp, bl);
                            }
                            g.Restore(st);
                        }
                        RectangleF hub = new RectangleF(cx - r0 * 0.24f, cy - r0 * 0.24f, r0 * 0.48f, r0 * 0.48f);
                        using (LinearGradientBrush hg = new LinearGradientBrush(hub, Color.FromArgb(255, 238, 160), Color.FromArgb(200, 130, 10), 90f)) g.FillEllipse(hg, hub);
                        g.FillEllipse(Xp.HiBr, cx - r0 * 0.1f, cy - r0 * 0.14f, r0 * 0.12f, r0 * 0.1f);
                        break;
                    }
                case "oc":
                    {
                        // display digital de clock: "2850 MHz +"
                        RectangleF scr = new RectangleF(ic.X - 1, ic.Y + h * 0.16f, w + 2, h * 0.68f);
                        using (GraphicsPath sp = Xp.Round(Rectangle.Round(scr), 3))
                        {
                            using (LinearGradientBrush sg = new LinearGradientBrush(scr, Color.FromArgb(74, 84, 104), Color.FromArgb(27, 33, 48), 90f)) g.FillPath(sg, sp);
                            using (Pen so = new Pen(Color.FromArgb(15, 20, 32), 1.4f)) g.DrawPath(so, sp);
                        }
                        RectangleF lcd = new RectangleF(scr.X + w * 0.09f, scr.Y + scr.Height * 0.14f, scr.Width - w * 0.18f, scr.Height * 0.72f);
                        using (SolidBrush lb = new SolidBrush(Color.FromArgb(7, 34, 15))) g.FillRectangle(lb, lcd);
                        using (Font df = new Font("Consolas", Math.Max(7f, lcd.Height * 0.52f), FontStyle.Bold, GraphicsUnit.Pixel))
                        using (Font uf = new Font("Consolas", Math.Max(5f, lcd.Height * 0.26f), FontStyle.Bold, GraphicsUnit.Pixel))
                        using (SolidBrush gb = new SolidBrush(Color.FromArgb(61, 255, 122)))
                        {
                            g.TextRenderingHint = TextRenderingHint.AntiAlias;
                            using (StringFormat cf = new StringFormat())   // v1.58: liberado apos o uso
                            {
                                cf.Alignment = StringAlignment.Center; cf.LineAlignment = StringAlignment.Center;
                                g.DrawString("2850", df, gb, new RectangleF(lcd.X, lcd.Y - lcd.Height * 0.06f, lcd.Width, lcd.Height * 0.66f), cf);
                                g.DrawString("MHz +", uf, gb, new RectangleF(lcd.X, lcd.Y + lcd.Height * 0.58f, lcd.Width, lcd.Height * 0.4f), cf);
                            }
                        }
                        g.FillPolygon(Brushes.OrangeRed, new PointF[] { new PointF(lcd.Right - w * 0.04f, lcd.Y + 1), new PointF(lcd.Right - w * 0.16f, lcd.Y + 1), new PointF(lcd.Right - w * 0.10f, lcd.Y - h * 0.1f) });
                        break;
                    }
                case "gpu":
                    {
                        float bx = ic.X + w * 0.13f, by = ic.Y + h * 0.06f, bw = w * 0.87f, bh = h * 0.66f;
                        RectangleF card = new RectangleF(bx, by, bw, bh);
                        using (GraphicsPath cp = Xp.Round(Rectangle.Round(card), 3))
                        {
                            using (LinearGradientBrush sh = new LinearGradientBrush(card, Color.FromArgb(82, 90, 108), Color.FromArgb(24, 28, 38), 90f)) g.FillPath(sh, cp);
                            using (Pen sp = new Pen(Color.FromArgb(190, 200, 215), 1f)) g.DrawPath(sp, cp);
                        }
                        using (Pen led = new Pen(Color.FromArgb(0, 214, 255), 1.6f)) g.DrawLine(led, bx + bw * 0.08f, by + 2.6f, bx + bw * 0.92f, by + 2.6f);
                        float fr2 = bh * 0.33f;
                        for (int k = 0; k < 2; k++)
                        {
                            float fx = bx + bw * (k == 0 ? 0.30f : 0.70f), fy = by + bh * 0.55f;
                            using (SolidBrush dark = new SolidBrush(Color.FromArgb(10, 14, 22))) g.FillEllipse(dark, fx - fr2, fy - fr2, fr2 * 2, fr2 * 2);
                            using (Pen rg = new Pen(Color.FromArgb(170, 185, 205), 1f)) g.DrawEllipse(rg, fx - fr2, fy - fr2, fr2 * 2, fr2 * 2);
                            using (SolidBrush bl = new SolidBrush(Color.FromArgb(215, 225, 240)))
                                for (int i = 0; i < 5; i++)
                                {
                                    GraphicsState st = g.Save();
                                    g.TranslateTransform(fx, fy);
                                    g.RotateTransform(i * 72 + k * 20);
                                    g.FillEllipse(bl, -fr2 * 0.16f, -fr2 * 0.92f, fr2 * 0.32f, fr2 * 0.72f);
                                    g.Restore(st);
                                }
                            g.FillEllipse(Brushes.Gold, fx - 1.5f, fy - 1.5f, 3, 3);
                        }
                        using (LinearGradientBrush br2 = new LinearGradientBrush(new RectangleF(ic.X, by - 1, w * 0.1f, bh + 2), Color.Gainsboro, Xp.Dim, 0f))
                            g.FillRectangle(br2, ic.X, by - 1, w * 0.1f, bh + 2);
                        g.FillRectangle(Brushes.Black, ic.X + w * 0.025f, by + bh * 0.2f, w * 0.05f, bh * 0.16f);
                        g.FillRectangle(Brushes.Black, ic.X + w * 0.025f, by + bh * 0.5f, w * 0.05f, bh * 0.16f);
                        using (SolidBrush gold = new SolidBrush(Color.FromArgb(235, 190, 60)))
                            for (int k = 0; k < 9; k++)
                                if (k != 5) g.FillRectangle(gold, bx + bw * 0.08f + k * (bw * 0.075f), by + bh, bw * 0.05f, h * 0.1f);
                        break;
                    }
                case "chip":
                    {
                        RectangleF body = new RectangleF(ic.X + w * 0.18f, ic.Y + h * 0.18f, w * 0.64f, h * 0.64f);
                        using (Pen pin = new Pen(Color.FromArgb(90, 90, 90), 1.5f))
                            for (int i = 0; i < 4; i++)
                            {
                                float fx = body.X + body.Width * (i + 0.5f) / 4f, fy = body.Y + body.Height * (i + 0.5f) / 4f;
                                g.DrawLine(pin, fx, ic.Y, fx, body.Y); g.DrawLine(pin, fx, body.Bottom, fx, ic.Bottom);
                                g.DrawLine(pin, ic.X, fy, body.X, fy); g.DrawLine(pin, body.Right, fy, ic.Right, fy);
                            }
                        using (LinearGradientBrush bb = new LinearGradientBrush(body, Color.FromArgb(90, 105, 135), Color.FromArgb(35, 45, 70), 90f)) g.FillRectangle(bb, body);
                        g.DrawRectangle(Pens.Silver, body.X, body.Y, body.Width, body.Height);
                        g.FillRectangle(Xp.HiBr, cx - w * 0.12f, cy - h * 0.12f, w * 0.24f, h * 0.24f);
                        break;
                    }
                case "chart":
                    {
                        RectangleF scr = new RectangleF(ic.X, ic.Y + h * 0.04f, w, h * 0.7f);
                        g.FillRectangle(Brushes.Black, scr);
                        g.DrawRectangle(Pens.Gray, scr.X, scr.Y, scr.Width, scr.Height);
                        PointF[] pts = { new PointF(scr.X + 2, scr.Bottom - 4), new PointF(scr.X + w * 0.25f, scr.Y + scr.Height * 0.55f), new PointF(scr.X + w * 0.45f, scr.Bottom - 6),
                                         new PointF(scr.X + w * 0.65f, scr.Y + scr.Height * 0.2f), new PointF(scr.X + w * 0.82f, scr.Y + scr.Height * 0.6f), new PointF(scr.Right - 2, scr.Y + 4) };
                        using (Pen ln = new Pen(Color.Lime, 1.6f)) g.DrawLines(ln, pts);
                        g.FillRectangle(Brushes.Gray, cx - w * 0.15f, scr.Bottom + 1, w * 0.3f, h * 0.1f);
                        g.FillRectangle(Brushes.Gray, cx - w * 0.28f, scr.Bottom + 1 + h * 0.1f, w * 0.56f, h * 0.06f);
                        break;
                    }
                case "thermo":
                    {
                        RectangleF tube = new RectangleF(cx - w * 0.11f, ic.Y, w * 0.22f, h * 0.72f);
                        g.FillRectangle(Xp.HiBr, tube);
                        g.DrawRectangle(Pens.DimGray, tube.X, tube.Y, tube.Width, tube.Height);
                        using (SolidBrush red = new SolidBrush(Color.FromArgb(220, 30, 30)))
                        {
                            g.FillRectangle(red, cx - w * 0.05f, ic.Y + h * 0.3f, w * 0.1f, h * 0.45f);
                            g.FillEllipse(red, cx - w * 0.22f, ic.Y + h * 0.62f, w * 0.44f, w * 0.44f);
                        }
                        g.DrawEllipse(Pens.DimGray, cx - w * 0.22f, ic.Y + h * 0.62f, w * 0.44f, w * 0.44f);
                        for (int i = 0; i < 4; i++) g.DrawLine(Pens.DimGray, tube.Right + 2, ic.Y + h * (0.1f + i * 0.14f), tube.Right + 2 + w * 0.15f, ic.Y + h * (0.1f + i * 0.14f));
                        break;
                    }
                case "bench":
                    {
                        // fogo: chama externa (vermelho/laranja) e chama interna (amarelo)
                        PointF[] fo = FlamePts(ic, 0f);
                        using (GraphicsPath fp = new GraphicsPath())
                        {
                            fp.AddBezier(fo[0], fo[1], fo[2], fo[3]); fp.AddBezier(fo[3], fo[4], fo[5], fo[6]); fp.AddBezier(fo[6], fo[7], fo[8], fo[9]);
                            fp.AddBezier(fo[9], fo[10], fo[11], fo[12]); fp.AddBezier(fo[12], fo[13], fo[14], fo[0]); fp.CloseFigure();
                            using (LinearGradientBrush fg = new LinearGradientBrush(new RectangleF(ic.X, ic.Y, w, h), Color.FromArgb(214, 40, 20), Color.FromArgb(255, 160, 0), 90f)) g.FillPath(fg, fp);
                            using (Pen fpn = new Pen(Color.FromArgb(150, 40, 10), 1f)) g.DrawPath(fpn, fp);
                        }
                        PointF[] fi = FlamePts(ic, 1f);
                        using (GraphicsPath fp2 = new GraphicsPath())
                        {
                            fp2.AddBezier(fi[0], fi[1], fi[2], fi[3]); fp2.AddBezier(fi[3], fi[4], fi[5], fi[6]); fp2.AddBezier(fi[6], fi[7], fi[8], fi[9]);
                            fp2.AddBezier(fi[9], fi[10], fi[11], fi[12]); fp2.AddBezier(fi[12], fi[13], fi[14], fi[0]); fp2.CloseFigure();
                            using (LinearGradientBrush fg2 = new LinearGradientBrush(new RectangleF(ic.X, ic.Y + h * 0.35f, w, h * 0.65f), Color.FromArgb(255, 214, 40), Color.FromArgb(255, 248, 190), 90f)) g.FillPath(fg2, fp2);
                        }
                        break;
                    }
                case "cpuoc":
                    {
                        RectangleF body = new RectangleF(ic.X + w * 0.16f, ic.Y + h * 0.16f, w * 0.68f, h * 0.68f);
                        using (Pen pin = new Pen(Color.FromArgb(90, 90, 90), 1.5f))
                            for (int i = 0; i < 4; i++)
                            {
                                float fx = body.X + body.Width * (i + 0.5f) / 4f, fy = body.Y + body.Height * (i + 0.5f) / 4f;
                                g.DrawLine(pin, fx, ic.Y, fx, body.Y); g.DrawLine(pin, fx, body.Bottom, fx, ic.Bottom);
                                g.DrawLine(pin, ic.X, fy, body.X, fy); g.DrawLine(pin, body.Right, fy, ic.Right, fy);
                            }
                        using (LinearGradientBrush bb = new LinearGradientBrush(body, Color.FromArgb(84, 100, 132), Color.FromArgb(30, 40, 66), 90f)) g.FillRectangle(bb, body);
                        g.DrawRectangle(Pens.Silver, body.X, body.Y, body.Width, body.Height);
                        PointF[] bolt = {
                            new PointF(cx + w * 0.12f, ic.Y + h * 0.1f), new PointF(cx - w * 0.16f, cy + h * 0.04f), new PointF(cx - w * 0.01f, cy + h * 0.04f),
                            new PointF(cx - w * 0.12f, ic.Y + h * 0.92f), new PointF(cx + w * 0.18f, cy - h * 0.06f), new PointF(cx + w * 0.03f, cy - h * 0.06f) };
                        using (LinearGradientBrush fb = new LinearGradientBrush(new RectangleF(ic.X, ic.Y, w, h), Color.FromArgb(255, 235, 90), Color.FromArgb(255, 120, 10), 90f)) g.FillPolygon(fb, bolt);
                        using (Pen op = new Pen(Color.FromArgb(120, 50, 0), 1f)) g.DrawPolygon(op, bolt);
                        break;
                    }
                case "ram":
                    {
                        RectangleF pcb = new RectangleF(ic.X, ic.Y + h * 0.2f, w, h * 0.48f);
                        using (LinearGradientBrush pg = new LinearGradientBrush(pcb, Color.FromArgb(40, 160, 84), Color.FromArgb(8, 84, 40), 90f)) g.FillRectangle(pg, pcb);
                        g.DrawRectangle(Pens.DarkGreen, pcb.X, pcb.Y, pcb.Width, pcb.Height);
                        for (int i = 0; i < 4; i++)
                        {
                            RectangleF chip = new RectangleF(ic.X + w * 0.07f + i * (w * 0.225f), pcb.Y + pcb.Height * 0.16f, w * 0.17f, pcb.Height * 0.68f);
                            g.FillRectangle(Brushes.Black, chip);
                            g.FillRectangle(Brushes.DimGray, chip.X + 1, chip.Y + 1, chip.Width - 2, 2);
                        }
                        float pw2 = (w - 4) / 12f;
                        using (SolidBrush gold = new SolidBrush(Color.FromArgb(235, 190, 60)))
                            for (int i = 0; i < 12; i++)
                                if (i != 5) g.FillRectangle(gold, ic.X + 2 + i * pw2, pcb.Bottom, pw2 * 0.62f, h * 0.13f);
                        g.FillRectangle(Brushes.Silver, ic.X - 2, pcb.Y - 3, 3, pcb.Height + 6);
                        g.FillRectangle(Brushes.Silver, ic.Right - 1, pcb.Y - 3, 3, pcb.Height + 6);
                        break;
                    }
                case "net":
                    {
                        RectangleF gb = new RectangleF(ic.X + 1, ic.Y + 1, w - 2, h - 2);
                        using (LinearGradientBrush gbr = new LinearGradientBrush(gb, Color.FromArgb(110, 190, 255), Color.FromArgb(20, 90, 200), 90f)) g.FillEllipse(gbr, gb);
                        using (Pen gp = new Pen(Color.FromArgb(220, 255, 255, 255), 1.3f))
                        {
                            g.DrawEllipse(gp, gb.X + gb.Width * 0.28f, gb.Y, gb.Width * 0.44f, gb.Height);
                            g.DrawLine(gp, gb.X, cy, gb.Right, cy);
                            g.DrawArc(gp, gb.X + gb.Width * 0.06f, gb.Y + gb.Height * 0.2f, gb.Width * 0.88f, gb.Height * 0.6f, 0, 180);
                            g.DrawArc(gp, gb.X + gb.Width * 0.06f, gb.Y + gb.Height * 0.2f, gb.Width * 0.88f, gb.Height * 0.6f, 180, 180);
                        }
                        g.DrawEllipse(Pens.Navy, gb);
                        break;
                    }
                case "ssd":
                case "health":
                    {
                        // HDD de cima com faixa "SMART" + check verde (saude ok)
                        Func<float, float> ux = delegate(float u) { return ic.X + u / 100f * w; };
                        Func<float, float> uy = delegate(float v) { return ic.Y + v / 100f * h; };
                        RectangleF body = new RectangleF(ux(6), uy(10), w * 0.88f, h * 0.8f);
                        using (GraphicsPath bp2 = Xp.Round(Rectangle.Round(body), 3))
                        {
                            using (LinearGradientBrush bg = new LinearGradientBrush(body, Color.FromArgb(207, 214, 226), Color.FromArgb(93, 103, 121), 90f)) g.FillPath(bg, bp2);
                            using (Pen bo = new Pen(Color.FromArgb(43, 51, 71), 1.4f)) g.DrawPath(bo, bp2);
                        }
                        float pcx = ux(44), pcy = uy(44), pr = w * 0.30f;
                        using (LinearGradientBrush pl = new LinearGradientBrush(new RectangleF(pcx - pr, pcy - pr, pr * 2, pr * 2), Color.FromArgb(246, 248, 252), Color.FromArgb(150, 160, 178), 45f)) g.FillEllipse(pl, pcx - pr, pcy - pr, pr * 2, pr * 2);
                        using (Pen pro = new Pen(Color.FromArgb(74, 84, 104), 1f)) { g.DrawEllipse(pro, pcx - pr, pcy - pr, pr * 2, pr * 2); g.DrawEllipse(pro, pcx - pr * 0.66f, pcy - pr * 0.66f, pr * 1.32f, pr * 1.32f); }
                        g.FillEllipse(Brushes.DimGray, pcx - pr * 0.16f, pcy - pr * 0.16f, pr * 0.32f, pr * 0.32f);
                        float ax = ux(86), ay = uy(70);
                        using (Pen arm = new Pen(Color.FromArgb(43, 51, 71), Math.Max(2f, w * 0.05f))) { arm.StartCap = LineCap.Round; arm.EndCap = LineCap.Round; g.DrawLine(arm, ax, ay, pcx + pr * 0.5f, pcy + pr * 0.25f); }
                        g.FillEllipse(Brushes.Goldenrod, ax - 2.2f, ay - 2.2f, 4.4f, 4.4f);
                        RectangleF band = new RectangleF(ux(10), uy(62), w * 0.80f, h * 0.26f);
                        using (GraphicsPath bnd = Xp.Round(Rectangle.Round(band), 2))
                        {
                            using (SolidBrush bb = new SolidBrush(Color.FromArgb(15, 26, 46))) g.FillPath(bb, bnd);
                            using (Pen bw = new Pen(Color.White, 1f)) g.DrawPath(bw, bnd);
                        }
                        using (Font sf = new Font("Arial", Math.Max(6f, band.Height * 0.52f), FontStyle.Bold, GraphicsUnit.Pixel))
                        using (SolidBrush gr = new SolidBrush(Color.FromArgb(61, 255, 122)))
                        {
                            g.TextRenderingHint = TextRenderingHint.AntiAlias;
                            StringFormat sfm = new StringFormat(); sfm.Alignment = StringAlignment.Center; sfm.LineAlignment = StringAlignment.Center;
                            g.DrawString("SMART", sf, gr, new RectangleF(band.X, band.Y, band.Width * 0.66f, band.Height), sfm);
                            sfm.Dispose();
                        }
                        using (Pen ck = new Pen(Color.FromArgb(61, 255, 122), Math.Max(1.6f, w * 0.045f))) { ck.StartCap = LineCap.Round; ck.EndCap = LineCap.Round; ck.LineJoin = LineJoin.Round; g.DrawLines(ck, new PointF[] { new PointF(band.X + band.Width * 0.72f, band.Y + band.Height * 0.55f), new PointF(band.X + band.Width * 0.82f, band.Y + band.Height * 0.76f), new PointF(band.X + band.Width * 0.96f, band.Y + band.Height * 0.24f) }); }
                        break;
                    }
                case "opt":
                    {
                        // simbolo do Windows XP: bandeira ondulada com quatro paineis (vermelho, verde, azul, amarelo)
                        Color[] fc = { Color.FromArgb(232, 66, 36), Color.FromArgb(118, 184, 0), Color.FromArgb(36, 122, 214), Color.FromArgb(255, 188, 0) };
                        for (int pi = 0; pi < 4; pi++)
                        {
                            float u0 = (pi % 2 == 0) ? 0f : 0.53f, u1 = (pi % 2 == 0) ? 0.47f : 1f, v0 = (pi < 2) ? 0f : 0.53f, v1 = (pi < 2) ? 0.47f : 1f;
                            List<PointF> poly = new List<PointF>();
                            int ns = 8;
                            for (int k = 0; k <= ns; k++) poly.Add(FlagPt(ic, u0 + (u1 - u0) * k / ns, v0));
                            for (int k = 0; k <= ns; k++) poly.Add(FlagPt(ic, u1, v0 + (v1 - v0) * k / ns));
                            for (int k = ns; k >= 0; k--) poly.Add(FlagPt(ic, u0 + (u1 - u0) * k / ns, v1));
                            for (int k = ns; k >= 0; k--) poly.Add(FlagPt(ic, u0, v0 + (v1 - v0) * k / ns));
                            PointF[] pa = poly.ToArray();
                            RectangleF pb = new RectangleF(ic.X, ic.Y, w, h);
                            using (LinearGradientBrush fb2 = new LinearGradientBrush(pb, ControlPaint.Light(fc[pi], 0.35f), ControlPaint.Dark(fc[pi], 0.12f), 70f)) g.FillPolygon(fb2, pa);
                            using (Pen fo = new Pen(Color.FromArgb(90, 20, 20, 20), 0.8f)) g.DrawPolygon(fo, pa);
                        }
                        break;
                    }
                case "fpu":
                    {
                        using (Font ff = new Font("Arial", h * 0.62f, FontStyle.Bold | FontStyle.Italic, GraphicsUnit.Pixel))
                        {
                            g.TextRenderingHint = TextRenderingHint.AntiAlias;
                            using (SolidBrush sb1 = new SolidBrush(Color.FromArgb(40, 90, 190))) g.DrawString("\u03C0", ff, sb1, ic.X - w * 0.02f, ic.Y - h * 0.08f);
                        }
                        using (Pen wp = new Pen(Color.FromArgb(230, 120, 30), 2f))
                        {
                            PointF[] wv = new PointF[16];
                            for (int i = 0; i < 16; i++) wv[i] = new PointF(ic.X + i * w / 15f, ic.Bottom - h * 0.18f - (float)Math.Sin(i * 0.9) * h * 0.14f);
                            g.DrawCurve(wp, wv);
                        }
                        g.DrawRectangle(Pens.SlateGray, ic.X, ic.Y, w, h);
                        break;
                    }
                case "trash":
                    {
                        RectangleF can = new RectangleF(ic.X + w * 0.16f, ic.Y + h * 0.26f, w * 0.68f, h * 0.7f);
                        using (LinearGradientBrush cb = new LinearGradientBrush(can, Color.FromArgb(214, 224, 238), Color.FromArgb(130, 146, 170), 0f)) g.FillRectangle(cb, can);
                        g.DrawRectangle(Pens.DimGray, can.X, can.Y, can.Width, can.Height);
                        using (Pen sl = new Pen(Color.FromArgb(110, 124, 146), 1.4f))
                            for (int i = 1; i < 4; i++) g.DrawLine(sl, can.X + can.Width * i / 4f, can.Y + can.Height * 0.14f, can.X + can.Width * i / 4f, can.Bottom - can.Height * 0.12f);
                        RectangleF lid = new RectangleF(ic.X + w * 0.08f, ic.Y + h * 0.16f, w * 0.84f, h * 0.1f);
                        g.FillRectangle(Brushes.DimGray, lid);
                        g.FillRectangle(Brushes.DimGray, ic.X + w * 0.38f, ic.Y + h * 0.06f, w * 0.24f, h * 0.1f);
                        using (Pen xp = new Pen(Color.FromArgb(210, 40, 40), 2.4f))
                        {
                            g.DrawLine(xp, ic.X + w * 0.66f, ic.Y + h * 0.5f, ic.X + w * 0.94f, ic.Y + h * 0.78f);
                            g.DrawLine(xp, ic.X + w * 0.94f, ic.Y + h * 0.5f, ic.X + w * 0.66f, ic.Y + h * 0.78f);
                        }
                        break;
                    }
                case "aff":
                    {
                        float cs = Math.Min(w, h) / 3.3f, gap = cs * 0.2f;
                        bool[] sel = { true, true, false, false, true, true, true, false, true };
                        for (int r = 0; r < 3; r++)
                            for (int c = 0; c < 3; c++)
                            {
                                RectangleF cell = new RectangleF(ic.X + c * (cs + gap), ic.Y + r * (cs + gap), cs, cs);
                                if (sel[r * 3 + c])
                                {
                                    using (LinearGradientBrush cb = new LinearGradientBrush(cell, Color.FromArgb(120, 180, 255), Color.FromArgb(20, 90, 210), 90f)) g.FillRectangle(cb, cell);
                                    g.DrawRectangle(Pens.Navy, cell.X, cell.Y, cell.Width, cell.Height);
                                    using (Pen ck = new Pen(Xp.Hi, 1.6f))
                                        g.DrawLines(ck, new PointF[] { new PointF(cell.X + cs * 0.22f, cell.Y + cs * 0.52f), new PointF(cell.X + cs * 0.42f, cell.Y + cs * 0.74f), new PointF(cell.X + cs * 0.8f, cell.Y + cs * 0.26f) });
                                }
                                else
                                {
                                    g.FillRectangle(Xp.HiBr, cell);
                                    g.DrawRectangle(Pens.Gray, cell.X, cell.Y, cell.Width, cell.Height);
                                }
                            }
                        break;
                    }
                case "paypal":
                    {
                        using (Font f = new Font("Arial", h * 1.05f, FontStyle.Bold | FontStyle.Italic, GraphicsUnit.Pixel))
                        {
                            g.TextRenderingHint = TextRenderingHint.AntiAlias;
                            using (SolidBrush b2 = new SolidBrush(Color.FromArgb(0, 156, 222))) g.DrawString("P", f, b2, ic.X + w * 0.12f, ic.Y - h * 0.14f);
                            using (SolidBrush b1 = new SolidBrush(Color.FromArgb(0, 48, 135))) g.DrawString("P", f, b1, ic.X - w * 0.02f, ic.Y - h * 0.22f);
                        }
                        break;
                    }
                case "livepix":
                    {
                        using (GraphicsPath hp = new GraphicsPath())
                        {
                            hp.AddBezier(cx, ic.Y + h, ic.X - w * 0.15f, ic.Y + h * 0.45f, ic.X + w * 0.1f, ic.Y - h * 0.1f, cx, ic.Y + h * 0.28f);
                            hp.AddBezier(cx, ic.Y + h * 0.28f, ic.X + w * 0.9f, ic.Y - h * 0.1f, ic.X + w * 1.15f, ic.Y + h * 0.45f, cx, ic.Y + h);
                            hp.CloseFigure();
                            using (LinearGradientBrush hb = new LinearGradientBrush(ic, Color.FromArgb(150, 110, 255), Color.FromArgb(90, 50, 200), 90f)) g.FillPath(hb, hp);
                            using (Pen hpn = new Pen(Color.FromArgb(60, 30, 140))) g.DrawPath(hpn, hp);
                        }
                        PointF[] tri = { new PointF(cx - w * 0.1f, cy - h * 0.12f), new PointF(cx - w * 0.1f, cy + h * 0.2f), new PointF(cx + w * 0.16f, cy + h * 0.04f) };
                        g.FillPolygon(Xp.HiBr, tri);
                        break;
                    }
            }
        }
    }

    // Barra de progresso (blocos verdes no XP, vidro verde no Aero)
    class XpProgress : Control
    {
        int val, tick;
        public bool Marquee;
        public XpProgress()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 18;
        }
        public int Value { get { return val; } set { int v = Math.Max(0, Math.Min(100, value)); if (v != val) { val = v; Invalidate(); } } }
        public void Step() { tick++; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Xp.ClearBack(this, g);
            Rectangle r = new Rectangle(0, 0, Width, Height);
            if (Xp.Aero)
            {
                using (GraphicsPath p = Xp.Round(r, 3))
                {
                    using (SolidBrush bg = new SolidBrush(Color.FromArgb(228, 232, 238))) g.FillPath(bg, p);
                    g.SetClip(p);
                    int fw = Marquee ? Width / 4 : (Width - 2) * val / 100;
                    int fx = Marquee ? (tick * 14) % (Width + Width / 4) - Width / 4 : 1;
                    if (fw > 0)
                    {
                        Rectangle fr = new Rectangle(fx, 1, fw, Height - 2);
                        using (LinearGradientBrush gb = new LinearGradientBrush(fr, Color.FromArgb(170, 240, 130), Color.FromArgb(40, 170, 30), 90f)) g.FillRectangle(gb, fr);
                        using (SolidBrush sh = new SolidBrush(Color.FromArgb(90, 255, 255, 255))) g.FillRectangle(sh, fr.X, fr.Y, fr.Width, fr.Height / 2);
                    }
                    g.ResetClip();
                    using (Pen bp = new Pen(Color.FromArgb(120, 130, 140))) g.DrawPath(bp, p);
                }
            }
            else
            {
                using (SolidBrush pb = new SolidBrush(Xp.ProgBg)) g.FillRectangle(pb, r);
                using (Pen bp = new Pen(Xp.ProgBorder)) g.DrawRectangle(bp, 0, 0, Width - 1, Height - 1);
                int bw = 8, gap = 2, blocks = Math.Max(1, (Width - 6) / (bw + gap));
                int shown = Marquee ? 4 : blocks * val / 100;
                for (int i = 0; i < shown; i++)
                {
                    int bi = Marquee ? (tick + i) % blocks : i;
                    Rectangle b = new Rectangle(3 + bi * (bw + gap), 3, bw, Height - 6);
                    using (LinearGradientBrush gb = new LinearGradientBrush(b, Xp.Prog1, Xp.Prog2, 90f)) g.FillRectangle(gb, b);
                }
            }
        }
    }

    // ------------------------------------------------------------------
    //  Janela base com barra de titulo Luna (azul) desenhada a mao
    // ------------------------------------------------------------------
    class XpForm : Form
    {
        protected const int TB = 30;
        protected virtual void OnMinimizeClick() { WindowState = FormWindowState.Minimized; }
        Bitmap logo = Xp.Logo(1);
        bool hotClose, hotMin;

        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, int w, int l);

        public XpForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Xp.Face; Font = Xp.Ui; DoubleBuffered = true;
            ApplyPadding();
            StartPosition = FormStartPosition.CenterScreen;
            Icon = Xp.AppIcon;
            Xp.Forms.Add(this);
            FormClosed += delegate { Xp.Forms.Remove(this); };
        }
        protected override CreateParams CreateParams
        {
            get { CreateParams cp = base.CreateParams; cp.Style |= 0x20000; return cp; } // WS_MINIMIZEBOX
        }
        Rectangle CloseR { get { return new Rectangle(Width - 27, 5, 21, 21); } }
        Rectangle MinR { get { return new Rectangle(Width - 51, 5, 21, 21); } }

        void ApplyPadding() { Padding = new Padding(4, TB, 4, 4); }
        protected override void OnLoad(EventArgs e) { base.OnLoad(e); Xp.Apply(this); ApplyGlass(); }
        public void RefreshFrame() { ApplyPadding(); UpdateRegion(); ApplyGlass(); Invalidate(); }
        // tema Frutiger Aero: janela translucida (ve-se a area de trabalho por tras) + desfoque do DWM quando o Windows suportar
        [StructLayout(LayoutKind.Sequential)] struct DwmBB { public int Flags, Enable; public IntPtr Rgn; public int Trans; }
        [DllImport("dwmapi.dll")] static extern int DwmEnableBlurBehindWindow(IntPtr h, ref DwmBB bb);
        void ApplyGlass()
        {
            try
            {
                bool on = Xp.Aero && Settings.Get("aero.glass", "1") == "1"; int pc; if (!int.TryParse(Settings.Get("aero.opacity", "95"), out pc)) pc = 95;
                double op = on ? Math.Max(50, Math.Min(100, pc)) / 100.0 : 1.0;
                if (Math.Abs(Opacity - op) > 0.001) Opacity = op;
                if (IsHandleCreated) { DwmBB b = new DwmBB(); b.Flags = 1; b.Enable = on && Settings.Get("aero.blur", "0") == "1" ? 1 : 0; DwmEnableBlurBehindWindow(Handle, ref b); }
            }
            catch (Exception) { }
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); ApplyGlass(); }
        void UpdateRegion()
        {
            if (Width < 20 || Height < 20) return;
            // v1.58: o contorno e a regiao anterior sao liberados (antes vazavam a cada redimensionamento)
            using (GraphicsPath p = new GraphicsPath())
            {
                if (Xp.Aero)
                {
                    p.AddArc(0, 0, 16, 16, 180, 90);
                    p.AddArc(Width - 16, 0, 16, 16, 270, 90);
                    p.AddArc(Width - 16, Height - 16, 16, 16, 0, 90);
                    p.AddArc(0, Height - 16, 16, 16, 90, 90);
                    p.CloseFigure();
                }
                else if (Xp.Square) p.AddRectangle(new Rectangle(0, 0, Width, Height));
                else
                {
                    p.AddArc(0, 0, 16, 16, 180, 90);
                    p.AddArc(Width - 16, 0, 16, 16, 270, 90);
                    p.AddLine(Width, 8, Width, Height);
                    p.AddLine(Width, Height, 0, Height);
                    p.CloseFigure();
                }
                Region old = Region;
                Region = new Region(p);
                if (old != null && !ReferenceEquals(old, Region)) old.Dispose();
            }
        }
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); UpdateRegion(); }

        // v1.67: janela que o usuario pode redimensionar. A XpForm nao tem borda do Windows (FormBorderStyle.None): so quem liga Resizable
        // ganha as bordas que respondem como borda de redimensionar (WM_NCHITTEST) e a alca desenhada no canto de baixo a direita.
        // As outras janelas continuam como estavam (tamanho fixo)
        bool resizable;
        public bool Resizable { get { return resizable; } set { resizable = value; ResizeRedraw = value; Invalidate(); } }
        public int HitEdge(Point p)
        {
            if (!resizable || WindowState != FormWindowState.Normal) return 0;
            int w = ClientSize.Width, h = ClientSize.Height;
            bool l = p.X < 6, r = p.X >= w - 6, t = p.Y < 4, b = p.Y >= h - 6;
            if ((p.X >= w - 16 && p.Y >= h - 16) || (r && b)) return 17;   // HTBOTTOMRIGHT (alca)
            if (l && b) return 16;   // HTBOTTOMLEFT
            if (r && t) return 14;   // HTTOPRIGHT
            if (l && t) return 13;   // HTTOPLEFT
            if (b) return 15;        // HTBOTTOM
            if (r) return 11;        // HTRIGHT
            if (l) return 10;        // HTLEFT
            if (t) return 12;        // HTTOP
            return 0;
        }
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x84 && resizable && m.Result == (IntPtr)1)   // WM_NCHITTEST que caiu na area da janela (HTCLIENT)
            {
                long lp = m.LParam.ToInt64();
                int ht = HitEdge(PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF))));
                if (ht != 0) m.Result = (IntPtr)ht;
            }
        }
        void PaintGrip(Graphics g)
        {
            if (!resizable || WindowState != FormWindowState.Normal) return;
            int w = ClientSize.Width, h = ClientSize.Height, m = Xp.Aero ? 10 : 6;
            SmoothingMode sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.None;
            using (SolidBrush lt = new SolidBrush(Color.FromArgb(200, 255, 255, 255)))
            using (SolidBrush dk = new SolidBrush(Color.FromArgb(150, 110, 110, 100)))
                for (int a = 0; a < 3; a++)
                    for (int b = 0; b < 3 - a; b++)
                    {
                        int x = w - m - 2 - a * 4, y = h - m - 2 - b * 4;
                        g.FillRectangle(lt, x + 1, y + 1, 2, 2);
                        g.FillRectangle(dk, x, y, 2, 2);
                    }
            g.SmoothingMode = sm;
        }
        // Realistic: o fundo acrilico acompanha a posicao da janela na tela
        protected override void OnMove(EventArgs e) { base.OnMove(e); if (Xp.Theme == 7 && IsHandleCreated) Invalidate(true); }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool c = CloseR.Contains(e.Location), m = MinR.Contains(e.Location);
            if (c != hotClose || m != hotMin) { hotClose = c; hotMin = m; Invalidate(new Rectangle(0, 0, Width, TB)); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && e.Y < TB)
            {
                if (CloseR.Contains(e.Location)) { Close(); return; }
                if (MinR.Contains(e.Location)) { OnMinimizeClick(); return; }
                ReleaseCapture();
                SendMessage(Handle, 0xA1, 2, 0); // WM_NCLBUTTONDOWN, HTCAPTION
            }
            base.OnMouseDown(e);
        }

        void CapLuna(Graphics g, Rectangle r, bool close, bool hot)
        {
            Color c1 = close ? Xp.CapClose1 : Xp.CapBtn1;
            Color c2 = close ? Xp.CapClose2 : Xp.CapBtn2;
            if (hot && !Xp.Bevel) { c1 = ControlPaint.Light(c1); c2 = ControlPaint.Light(c2); }
            if (Xp.Bevel) Xp.Bevel3D(g, r, false, c1);
            else
            using (GraphicsPath p = Xp.Round(r, 3))
            {
                using (LinearGradientBrush br = new LinearGradientBrush(r, c1, c2, 90f)) g.FillPath(br, p);
                using (Pen pen = new Pen(Xp.Theme == 0 ? Color.White : Xp.CapText, 1.5f)) g.DrawPath(pen, p);
            }
            using (Pen x = new Pen(Xp.CapX, 2f))
            {
                if (close)
                {
                    g.DrawLine(x, r.X + 6, r.Y + 6, r.Right - 7, r.Bottom - 7);
                    g.DrawLine(x, r.Right - 7, r.Y + 6, r.X + 6, r.Bottom - 7);
                }
                else g.DrawLine(x, r.X + 6, r.Bottom - 7, r.X + 12, r.Bottom - 7);
            }
        }

        void CapAero(Graphics g, Rectangle r, bool close, bool hot)
        {
            Color t1, t2, b1, b2;
            if (close)
            {
                t1 = hot ? Color.FromArgb(247, 160, 140) : Color.FromArgb(228, 160, 150);
                t2 = hot ? Color.FromArgb(234, 106, 86) : Color.FromArgb(208, 108, 98);
                b1 = hot ? Color.FromArgb(222, 54, 34) : Color.FromArgb(192, 64, 54);
                b2 = hot ? Color.FromArgb(242, 96, 66) : Color.FromArgb(214, 96, 86);
            }
            else
            {
                t1 = hot ? Color.FromArgb(234, 247, 255) : Color.FromArgb(216, 232, 249);
                t2 = hot ? Color.FromArgb(192, 228, 251) : Color.FromArgb(182, 210, 241);
                b1 = hot ? Color.FromArgb(122, 192, 241) : Color.FromArgb(122, 162, 216);
                b2 = hot ? Color.FromArgb(162, 217, 251) : Color.FromArgb(152, 187, 231);
            }
            Xp.Glass(g, new Rectangle(r.X, r.Y - 6, r.Width, r.Height + 6), 5, t1, t2, b1, b2, Color.FromArgb(50, 70, 100));
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            using (Pen dk = new Pen(Color.FromArgb(130, 10, 20, 50), 3.4f))
            using (Pen wh = new Pen(Xp.Hi, 2f))
            {
                if (close)
                {
                    g.DrawLine(dk, cx - 4, cy - 3, cx + 4, cy + 4); g.DrawLine(dk, cx + 4, cy - 3, cx - 4, cy + 4);
                    g.DrawLine(wh, cx - 4, cy - 3, cx + 4, cy + 4); g.DrawLine(wh, cx + 4, cy - 3, cx - 4, cy + 4);
                }
                else
                {
                    g.DrawLine(dk, cx - 4, cy + 3, cx + 4, cy + 3);
                    g.DrawLine(wh, cx - 4, cy + 3, cx + 4, cy + 3);
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (Xp.Aero) PaintAero(g); else PaintLuna(g);
            PaintGrip(g);
        }

        void PaintLuna(Graphics g)
        {
            using (SolidBrush fr = new SolidBrush(Xp.CapFrame)) g.FillRectangle(fr, ClientRectangle);
            Rectangle tb = new Rectangle(0, 0, Width, TB);
            if (Xp.Theme == 0)
            {
                using (LinearGradientBrush br = new LinearGradientBrush(tb, Color.FromArgb(9, 151, 255), Color.FromArgb(0, 80, 238), 90f))
                {
                    ColorBlend cb = new ColorBlend(5);
                    cb.Positions = new float[] { 0f, 0.1f, 0.5f, 0.9f, 1f };
                    cb.Colors = new Color[] { Color.FromArgb(9, 151, 255), Color.FromArgb(0, 83, 238), Color.FromArgb(0, 80, 238), Color.FromArgb(0, 96, 250), Color.FromArgb(0, 60, 210) };
                    br.InterpolationColors = cb;
                    g.FillRectangle(br, tb);
                }
            }
            else if (Xp.Bevel)
            {
                Rectangle tb2 = new Rectangle(4, 4, Width - 8, TB - 6);
                using (LinearGradientBrush br = new LinearGradientBrush(tb2, Xp.CapA, Xp.CapB, 0f)) g.FillRectangle(br, tb2);
            }
            else
            {
                using (LinearGradientBrush br = new LinearGradientBrush(tb, Xp.CapA, Xp.CapB, 90f)) g.FillRectangle(br, tb);
                using (Pen hl = new Pen(Color.FromArgb(70, 255, 255, 255))) g.DrawLine(hl, 8, 1, Width - 8, 1);
            }
            using (SolidBrush fb = new SolidBrush(Xp.Face)) g.FillRectangle(fb, 4, TB, Width - 8, Height - TB - 4);
            if (Xp.Theme == 7) { Region oc = g.Clip; g.SetClip(new Rectangle(4, TB, Width - 8, Height - TB - 4)); Fx.DrawAcrylic(this, g); g.Clip = oc; oc.Dispose(); }   // Realistic: fundo acrilico (v1.59: regiao liberada)
            g.DrawImageUnscaled(logo, 6, 5);
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            if (!Xp.Bevel) using (SolidBrush sh = new SolidBrush(Xp.CapShadow)) g.DrawString(Text, Xp.Caption, sh, 31, 8);
            using (SolidBrush tw = new SolidBrush(Xp.CapText)) g.DrawString(Text, Xp.Caption, tw, 30, 7);
            CapLuna(g, MinR, false, hotMin);
            CapLuna(g, CloseR, true, hotClose);
            if (Xp.Bevel) Xp.Bevel3D(g, new Rectangle(0, 0, Width, Height), false, null);
            else if (Xp.Theme == 3) using (Pen np = new Pen(Color.FromArgb(200, 255, 60, 220), 1.5f)) g.DrawRectangle(np, 2, TB - 1, Width - 5, Height - TB - 2);
        }

        static void Blob(Graphics g, Rectangle r, Color c)
        {
            using (GraphicsPath p = new GraphicsPath())
            {
                p.AddEllipse(r);
                using (PathGradientBrush b = new PathGradientBrush(p))
                {
                    b.CenterColor = c;
                    b.SurroundColors = new Color[] { Color.FromArgb(0, c.R, c.G, c.B) };
                    g.FillPath(b, p);
                }
            }
        }

        void PaintAero(Graphics g)
        {
            Rectangle all = ClientRectangle;
            // vidro: degrade azul-claro + "papel de parede" desfocado por tras
            using (LinearGradientBrush br = new LinearGradientBrush(all, Color.FromArgb(210, 229, 248), Color.FromArgb(160, 192, 232), 90f))
                g.FillRectangle(br, all);
            Blob(g, new Rectangle(-40, -50, 340, 150), Color.FromArgb(150, 90, 205, 235));
            Blob(g, new Rectangle(Width / 2 - 120, -60, 360, 140), Color.FromArgb(110, 120, 190, 255));
            Blob(g, new Rectangle(Width - 330, -40, 340, 140), Color.FromArgb(130, 130, 225, 175));
            Blob(g, new Rectangle(-60, Height - 120, 300, 200), Color.FromArgb(90, 120, 210, 225));
            Blob(g, new Rectangle(Width - 260, Height - 130, 320, 210), Color.FromArgb(90, 150, 225, 160));
            // reflexos diagonais do vidro
            using (GraphicsPath sheen = new GraphicsPath())
            {
                sheen.AddPolygon(new Point[] { new Point(0, 0), new Point(Width * 3 / 5, 0), new Point(Width / 6, Height), new Point(0, Height) });
                using (LinearGradientBrush sb = new LinearGradientBrush(all, Color.FromArgb(105, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 0f))
                    g.FillPath(sb, sheen);
            }
            using (GraphicsPath sheen2 = new GraphicsPath())
            {
                sheen2.AddPolygon(new Point[] { new Point(Width * 3 / 4, 0), new Point(Width, 0), new Point(Width, Height / 2), new Point(Width * 2 / 3, Height) });
                using (LinearGradientBrush sb2 = new LinearGradientBrush(all, Color.FromArgb(0, 255, 255, 255), Color.FromArgb(60, 255, 255, 255), 0f))
                    g.FillPath(sb2, sheen2);
            }
            // faixa de brilho na barra de titulo
            using (LinearGradientBrush tg = new LinearGradientBrush(new Rectangle(0, 0, Width, TB), Color.FromArgb(120, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                g.FillRectangle(tg, 0, 0, Width, TB);

            Rectangle body = new Rectangle(8, TB, Width - 16, Height - TB - 8);
            using (SolidBrush fb = new SolidBrush(Xp.Face)) g.FillRectangle(fb, body);
            using (Pen ip = new Pen(Color.FromArgb(150, 50, 80, 120))) g.DrawRectangle(ip, body.X - 1, body.Y - 1, body.Width + 1, body.Height + 1);
            using (Pen ip2 = new Pen(Color.FromArgb(190, 255, 255, 255))) g.DrawRectangle(ip2, body.X, body.Y, body.Width - 1, body.Height - 1);
            using (GraphicsPath bp = Xp.Round(new Rectangle(0, 0, Width, Height), 8))
            using (Pen op = new Pen(Color.FromArgb(50, 70, 100))) g.DrawPath(op, bp);
            using (GraphicsPath hp = Xp.Round(new Rectangle(1, 1, Width - 2, Height - 2), 7))
            using (Pen wp = new Pen(Color.FromArgb(170, 255, 255, 255))) g.DrawPath(wp, hp);

            g.DrawImageUnscaled(logo, 8, 5);
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            using (SolidBrush glow = new SolidBrush(Color.FromArgb(135, 255, 255, 255)))
                for (int dx = -2; dx <= 2; dx++)
                    for (int dy = -2; dy <= 2; dy++)
                        if ((dx != 0 || dy != 0) && Math.Abs(dx) + Math.Abs(dy) <= 3) g.DrawString(Text, Xp.Caption, glow, 32 + dx, 7 + dy);
            g.DrawString(Text, Xp.Caption, Brushes.Black, 32, 7);
            CapAero(g, MinR, false, hotMin);
            CapAero(g, CloseR, true, hotClose);
        }
    }

    // ------------------------------------------------------------------
    //  Grafico estilo monitor de tarefas (fundo preto, grade verde)
    // ------------------------------------------------------------------
    class Series
    {
        public Sn Sn; public Color Color; public List<float> V = new List<float>();
        public List<DateTime> T = new List<DateTime>();   // v1.71: hora de cada amostra (para o Export history)
        public void Add(float v, DateTime t)
        {
            V.Add(v); T.Add(t);
            if (V.Count > XpGraph.Store) { V.RemoveAt(0); T.RemoveAt(0); }
        }
        public void Clear() { V.Clear(); T.Clear(); }
    }

    class XpGraph : Control
    {
        public const int Store = 3600;               // historico guardado (1 amostra por segundo)
        public List<Series> Items = new List<Series>();
        public bool Normalize = true, Paused;
        public int PeriodMs = 1000;
        int window = 120, hoverX = -1;
        public int Window { get { return window; } set { window = Math.Max(10, value); Invalidate(); } }

        public XpGraph()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Font = new Font("Tahoma", 7.5f);
            Cursor = Cursors.Cross;
        }
        static bool IsPct(string t) { return t == "Load" || t == "Control" || t == "Level"; }
        static string Secs(double s) { return s >= 120 ? ((int)(s / 60)) + " min" : (s >= 10 ? ((int)s) + " s" : s.ToString("0.0") + " s"); }
        static string Num(float v) { return v.ToString("0.##"); }
        // v1.71: sem normalizar, o eixo usa a unidade escolhida no sensor (a mesma da caixa do mouse); antes o eixo ficava na unidade original
        float C(Series s, float v) { return Normalize ? v : s.Sn.Conv(v); }
        Rectangle Plot() { return new Rectangle(50, 8, Math.Max(10, Width - 60), Math.Max(10, Height - 30)); }

        protected override void OnMouseMove(MouseEventArgs e) { hoverX = e.X; Invalidate(); base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hoverX = -1; Invalidate(); base.OnMouseLeave(e); }

        void DrawBox(Graphics g, Rectangle area, int x, int y, List<string> rows, List<Color> cols)
        {
            int w = 0;
            foreach (string t in rows) w = Math.Max(w, TextRenderer.MeasureText(t, Font).Width);
            Rectangle b = new Rectangle(x, y, w + 24, rows.Count * 14 + 6);
            if (b.Right > area.Right) b.X = Math.Max(area.Left, area.Right - b.Width);
            if (b.Bottom > area.Bottom) b.Y = Math.Max(area.Top, area.Bottom - b.Height);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(215, 20, 20, 20))) g.FillRectangle(bg, b);
            g.DrawRectangle(Pens.Gray, b);
            for (int i = 0; i < rows.Count; i++)
            {
                using (SolidBrush sw = new SolidBrush(cols[i])) g.FillRectangle(sw, b.X + 5, b.Y + 6 + i * 14, 8, 8);
                TextRenderer.DrawText(g, rows[i], Font, new Point(b.X + 17, b.Y + 3 + i * 14), cols[i]);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Xp.GraphBg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle pl = Plot();

            float gmax = 0;
            foreach (Series s in Items)
            {
                int n = Math.Min(s.V.Count, window);
                for (int i = s.V.Count - n; i < s.V.Count; i++) gmax = Math.Max(gmax, C(s, s.V[i]));
            }
            if (gmax <= 0) gmax = 1;
            gmax *= 1.1f;

            using (Pen gp = new Pen(Xp.GraphGrid))
            {
                for (int i = 0; i <= 10; i++)
                {
                    int y = pl.Top + pl.Height * i / 10;
                    g.DrawLine(gp, pl.Left, y, pl.Right, y);
                    int x = pl.Left + pl.Width * i / 10;
                    g.DrawLine(gp, x, pl.Top, x, pl.Bottom);
                }
            }
            for (int i = 0; i <= 10; i += 2)
            {
                int y = pl.Top + pl.Height * i / 10;
                string lab = Normalize ? (100 - i * 10) + "%" : Num(gmax * (10 - i) / 10f);
                TextRenderer.DrawText(g, lab, Font, new Point(2, y - 6), Xp.GraphText);
            }
            for (int i = 0; i <= 4; i++)
            {
                int x = pl.Left + pl.Width * i / 4;
                string lab = i == 4 ? "now" : "-" + Secs(window * (4 - i) / 4.0 * PeriodMs / 1000.0);
                TextRenderer.DrawText(g, lab, Font, new Point(x - 14, pl.Bottom + 4), Xp.GraphText);
            }

            float step = pl.Width / (float)(window - 1);
            foreach (Series s in Items)
            {
                int n = Math.Min(s.V.Count, window);
                if (n < 2) continue;
                float scale;
                if (!Normalize) scale = gmax;
                else if (IsPct(s.Sn.Type)) scale = 100f;
                else
                {
                    float m = 0;
                    for (int i = s.V.Count - n; i < s.V.Count; i++) m = Math.Max(m, s.V[i]);
                    scale = m <= 0 ? 1 : m * 1.15f;
                }
                PointF[] pts = new PointF[n];
                for (int i = 0; i < n; i++)
                {
                    float v = C(s, s.V[s.V.Count - n + i]);
                    float x = pl.Right - (n - 1 - i) * step;
                    float y = pl.Bottom - Math.Max(0f, Math.Min(1f, v / scale)) * pl.Height;
                    pts[i] = new PointF(x, y);
                }
                using (Pen p = new Pen(s.Color, 1.6f)) g.DrawLines(p, pts);
            }

            // legenda com valor atual
            List<string> lt = new List<string>(); List<Color> lc = new List<Color>();
            foreach (Series s in Items)
            {
                if (lt.Count >= 14) break;
                lt.Add(s.Sn.Name + ": " + s.Sn.Fmt(s.Sn.Last)); lc.Add(s.Color);
            }
            if (lt.Count > 0) DrawBox(g, pl, pl.Left + 6, pl.Top + 4, lt, lc);

            // cursor: mostra o valor de cada linha no instante apontado
            if (hoverX >= pl.Left && hoverX <= pl.Right && Items.Count > 0)
            {
                int k = (int)Math.Round((pl.Right - hoverX) / step);
                if (k >= window) k = window - 1;
                float x = pl.Right - k * step;
                using (Pen hp = new Pen(Color.FromArgb(170, 210, 210, 210))) g.DrawLine(hp, x, pl.Top, x, pl.Bottom);
                List<string> rows = new List<string>(); List<Color> cols = new List<Color>();
                rows.Add(k == 0 ? "now" : "-" + Secs(k * PeriodMs / 1000.0)); cols.Add(Color.Yellow);
                foreach (Series s in Items)
                    if (k < s.V.Count) { rows.Add(s.Sn.Name + ": " + Num(s.Sn.Conv(s.V[s.V.Count - 1 - k])) + " " + s.Sn.UName); cols.Add(s.Color); }
                DrawBox(g, pl, (int)x + 10, pl.Bottom - rows.Count * 14 - 12, rows, cols);
            }
            if (Paused) TextRenderer.DrawText(g, "PAUSED", Xp.UiBold, new Point(pl.Right - 70, pl.Top + 4), Color.Yellow);
            if (Items.Count == 0)
                TextRenderer.DrawText(g, "Check sensors in the list (or use 'Essentials') to see the graph", Font, new Point(pl.Left + 20, pl.Top + pl.Height / 2), Xp.GraphText);
        }
    }

    // ------------------------------------------------------------------
    //  Caixa de dialogo simples (pede um texto/valor)
    // ------------------------------------------------------------------
    class ChoiceForm : XpForm
    {
        int pick = -1;
        public ChoiceForm(string title, string msg, string[] opts)
        {
            Text = title; Size = new Size(400, 140); StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false;
            Label l = new Label(); l.BackColor = Color.Transparent; l.Font = Xp.Ui; l.SetBounds(14, 40, 372, 20); l.Text = msg; Controls.Add(l);
            int w = (372 - 6 * (opts.Length - 1)) / opts.Length;
            for (int i = 0; i < opts.Length; i++) { int ix = i; UI.Btn(this, opts[i], 14 + i * (w + 6), 68, w, delegate { pick = ix; DialogResult = DialogResult.OK; Close(); }); }
            KeyPreview = true; KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };
        }
        public static int Ask(IWin32Window owner, string title, string msg, string[] opts)
        {
            using (ChoiceForm f = new ChoiceForm(title, msg, opts)) return f.ShowDialog(owner) == DialogResult.OK ? f.pick : -1;
        }
    }

    class PromptForm : XpForm
    {
        XpText tx = new XpText();
        public string Result;
        public PromptForm(string title, string msg, string def)
        {
            Text = title; Size = new Size(400, 170); StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false;
            Label l = new Label(); l.BackColor = Color.Transparent; l.Font = Xp.Ui; l.SetBounds(14, 40, 372, 40); l.Text = msg;
            Controls.Add(l);
            tx.SetBounds(14, 86, 372, tx.Height); tx.Text = def; Controls.Add(tx);
            UI.Btn(this, "OK", 220, 118, 80, delegate { Commit(); });
            UI.Btn(this, "Cancel", 306, 118, 80, delegate { Close(); });
            tx.Box.KeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Commit(); }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; Close(); }
            };
            Shown += delegate { tx.Box.Focus(); tx.Box.SelectAll(); };
        }
        void Commit() { Result = tx.Text.Trim(); DialogResult = DialogResult.OK; Close(); }
        public static string Ask(IWin32Window owner, string title, string msg, string def)
        {
            using (PromptForm f = new PromptForm(title, msg, def))
                return f.ShowDialog(owner) == DialogResult.OK ? f.Result : null;
        }
    }

    // abas no estilo do tema (usadas na janela de configurar processo)
    class XpTabStrip : Control
    {
        public string[] Tabs = new string[0]; int sel; public event EventHandler Changed;
        public int Sel { get { return sel; } set { if (sel != value) { sel = value; Invalidate(); EventHandler h = Changed; if (h != null) h(this, EventArgs.Empty); } } }
        public XpTabStrip() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true); BackColor = Color.Transparent; Height = 24; }
        List<Rectangle> rs = new List<Rectangle>();
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; rs.Clear(); int x = 0;
            for (int i = 0; i < Tabs.Length; i++)
            {
                string t = Tabs[i]; Font f = i == sel ? Xp.UiBold : Xp.Ui;
                int w = TextRenderer.MeasureText(t, Xp.UiBold).Width + 22;
                Rectangle r = new Rectangle(x, i == sel ? 0 : 3, w, Height - (i == sel ? 0 : 3));
                rs.Add(r);
                using (GraphicsPath gp = new GraphicsPath())
                {
                    gp.AddLine(r.Left, r.Bottom, r.Left, r.Top + 3); gp.AddArc(r.Left, r.Top, 6, 6, 180, 90); gp.AddArc(r.Right - 7, r.Top, 6, 6, 270, 90); gp.AddLine(r.Right - 1, r.Top + 3, r.Right - 1, r.Bottom);
                    if (i == sel) using (SolidBrush b = new SolidBrush(Xp.EditBg)) g.FillPath(b, gp);
                    else using (LinearGradientBrush lb = new LinearGradientBrush(r, Xp.BtnA, Xp.BtnB, 90f)) g.FillPath(lb, gp);
                    using (Pen p = new Pen(Xp.TextBorder)) g.DrawPath(p, gp);
                }
                if (i == sel) using (Pen hp = new Pen(Xp.Hot, 2f)) g.DrawLine(hp, r.Left + 3, r.Top + 1, r.Right - 4, r.Top + 1);
                TextRenderer.DrawText(g, t, f, r, Xp.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                x += w + 1;
            }
            using (Pen p = new Pen(Xp.TextBorder)) g.DrawLine(p, x, Height - 1, Width, Height - 1);
        }
        protected override void OnMouseDown(MouseEventArgs e) { for (int i = 0; i < rs.Count; i++) if (rs[i].Contains(e.Location)) Sel = i; base.OnMouseDown(e); }
    }

    // painel com o degrade do tema (lateral do instalador)
    class GradPane : Panel
    {
        public GradPane() { DoubleBuffered = true; BackColor = Xp.PaneMid; }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 2 || Height < 2) return;
            using (LinearGradientBrush br = new LinearGradientBrush(ClientRectangle, Xp.PaneTop, Xp.PaneBot, 90f)) e.Graphics.FillRectangle(br, ClientRectangle);
        }
    }

    class LatGraph : Control
    {
        public List<double> Kb = new List<double>(), Ns = new List<double>();
        public LatGraph() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Xp.GraphBg);
            Rectangle r = new Rectangle(34, 6, Width - 42, Height - 22);
            using (Pen gp = new Pen(Xp.GraphGrid)) { for (int i = 0; i <= 4; i++) g.DrawLine(gp, r.X, r.Y + r.Height * i / 4, r.Right, r.Y + r.Height * i / 4); }
            double mx = 10; foreach (double v in Ns) if (v > mx) mx = v;
            mx = Math.Ceiling(mx / 10) * 10;
            using (Font f = new Font(Xp.Ui.FontFamily, 7f))
            {
                for (int i = 0; i <= 4; i++) TextRenderer.DrawText(g, (mx * (4 - i) / 4).ToString("0"), f, new Point(2, r.Y + r.Height * i / 4 - 6), Xp.GraphText);
                string[] lab = { "4K", "32K", "256K", "2M", "16M", "128M" }; int[] idx = { 0, 3, 6, 9, 12, 15 };
                for (int i = 0; i < lab.Length; i++) TextRenderer.DrawText(g, lab[i], f, new Point(r.X + r.Width * idx[i] / 16 - 8, r.Bottom + 1), Xp.GraphText);
                if (Ns.Count == 0) TextRenderer.DrawText(g, "ns x block size", f, new Point(r.X + 8, r.Y + 4), Xp.GraphText);
            }
            if (Ns.Count > 1)
            {
                PointF[] pts = new PointF[Ns.Count];
                for (int i = 0; i < Ns.Count; i++) pts[i] = new PointF(r.X + r.Width * i / 16f, r.Bottom - (float)(Ns[i] / mx) * r.Height);
                using (Pen lp = new Pen(Color.FromArgb(40, 190, 90), 2f)) g.DrawLines(lp, pts);
                foreach (PointF p in pts) g.FillEllipse(Brushes.Orange, p.X - 2.5f, p.Y - 2.5f, 5, 5);
            }
            using (Pen bp = new Pen(Xp.GraphGrid)) g.DrawRectangle(bp, r);
        }
    }

    // lista padrao do programa: botao direito / Ctrl+C copia so as linhas selecionadas; opcionalmente (AutoFit) a altura acompanha o numero de linhas
    class XpList : ListView
    {
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RCT r);
        [StructLayout(LayoutKind.Sequential)] struct RCT { public int L, T, R, B; }
        public bool AutoFit, SelfLayout;   // SelfLayout: quem usa a lista reposiciona o resto (evento Fitted)
        public event EventHandler Fitted;
        int maxH = -1; bool fitting, pending;
        ContextMenuStrip own;

        public XpList()
        {
            own = new ContextMenuStrip(); own.RenderMode = ToolStripRenderMode.System;
            AddCopyItem(own);
            ContextMenuStrip = own;
            ContextMenuStripChanged += delegate { if (ContextMenuStrip != null && ContextMenuStrip != own) AddCopyItem(ContextMenuStrip); };
        }

        void AddCopyItem(ContextMenuStrip m)
        {
            foreach (ToolStripItem x in m.Items) if (x.Tag is string && (string)x.Tag == "xpcopy") return;
            if (m.Items.Count > 0) { ToolStripSeparator sp = new ToolStripSeparator(); sp.Tag = "xpcopy"; m.Items.Add(sp); }
            ToolStripItem it = m.Items.Add("Copy selected row", null, delegate { CopySelected(); });
            it.Tag = "xpcopy";
            m.Opening += delegate { it.Enabled = SelectedItems.Count > 0; };
        }

        public void CopySelected()
        {
            if (SelectedItems.Count == 0) return;
            StringBuilder sb = new StringBuilder();
            foreach (ListViewItem it in SelectedItems)
            {
                if (sb.Length > 0) sb.Append("\r\n");
                for (int i = 0; i < it.SubItems.Count; i++) { if (i > 0) sb.Append('\t'); sb.Append(it.SubItems[i].Text); }
            }
            try { Clipboard.SetText(sb.ToString()); } catch (Exception) { }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Right)
            {
                ListViewHitTestInfo h = HitTest(e.Location);
                if (h.Item != null && !h.Item.Selected) { SelectedItems.Clear(); h.Item.Selected = true; h.Item.Focused = true; }
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Control && e.KeyCode == Keys.C && !e.Alt) { CopySelected(); e.Handled = true; e.SuppressKeyPress = true; }
        }

        // ---- altura = numero de linhas ----
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); QueueFit(); }
        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); if (Visible) QueueFit(); }
        protected override void OnResize(EventArgs e) { base.OnResize(e); if (!fitting && AutoFit && IsHandleCreated) { if (Height > maxH) maxH = Height; QueueFit(); } }
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            // LVM_INSERTITEMA/W, LVM_DELETEITEM, LVM_DELETEALLITEMS
            if (AutoFit && (m.Msg == 0x1007 || m.Msg == 0x104D || m.Msg == 0x1008 || m.Msg == 0x1009)) QueueFit();
        }
        void QueueFit()
        {
            if (!AutoFit || pending || !IsHandleCreated) return;
            pending = true;
            try { BeginInvoke(new Action(delegate { pending = false; FitRows(); })); } catch (Exception) { pending = false; }
        }

        int HeaderH()
        {
            if (HeaderStyle == ColumnHeaderStyle.None) return 0;
            try { IntPtr hh = SendMessage(Handle, 0x101F, IntPtr.Zero, IntPtr.Zero); RCT r; if (hh != IntPtr.Zero && GetWindowRect(hh, out r) && r.B > r.T) return r.B - r.T; } catch (Exception) { }
            return Font.Height + 8;
        }

        public void FitRows()
        {
            if (!AutoFit || Dock != DockStyle.None || !IsHandleCreated || Parent == null || View != View.Details || Groups.Count > 0) return;
            if (Height > maxH) maxH = Height;   // o limite so cresce: nunca fica preso num tamanho pequeno
            if (Items.Count == 0) return;       // lista vazia (ex.: sendo recarregada): mantem a altura atual
            int rowH = Items.Count > 0 ? Items[0].GetBounds(ItemBoundsPortion.Entire).Height : Font.Height + 4;
            if (rowH < 10) rowH = Font.Height + 4;
            int colW = 0; foreach (ColumnHeader c in Columns) colW += c.Width;
            int extra = colW > ClientSize.Width ? SystemInformation.HorizontalScrollBarHeight : 0;
            int chrome = Height - ClientSize.Height;
            int need = HeaderH() + Math.Max(1, Items.Count) * rowH + chrome + extra + 2;
            int minH = HeaderH() + rowH + chrome + 2;
            int nh = Math.Max(minH, Math.Min(maxH, need));
            if (nh == Height) return;
            int delta = nh - Height, oldBottom = Bottom;
            fitting = true;
            try { Height = nh; if (SelfLayout) { if (Fitted != null) Fitted(this, EventArgs.Empty); } else Reflow(this, oldBottom, delta); }
            finally { fitting = false; }
        }

        // sobe/desce o que esta abaixo (e cresce/encolhe o grupo que contem a lista) para nao sobrar espaco vazio
        static void Reflow(Control c, int oldBottom, int delta)
        {
            Control p = c.Parent; if (p == null) return;
            p.SuspendLayout();
            List<KeyValuePair<Control, AnchorStyles>> saved = new List<KeyValuePair<Control, AnchorStyles>>();
            foreach (Control k in p.Controls)
                if (k.Dock == DockStyle.None) { saved.Add(new KeyValuePair<Control, AnchorStyles>(k, k.Anchor)); k.Anchor = AnchorStyles.Top | AnchorStyles.Left; }
            foreach (Control k in p.Controls)
                if (k != c && k.Dock == DockStyle.None && k.Top >= oldBottom - 1 && k.Left < c.Right && k.Right > c.Left) k.Top += delta;
            XpGroup g = p as XpGroup; int pOldBottom = p.Bottom;
            if (g != null) g.Height += delta;
            foreach (KeyValuePair<Control, AnchorStyles> kv in saved) kv.Key.Anchor = kv.Value;
            p.ResumeLayout(true);
            if (g != null) Reflow(p, pOldBottom, delta);
        }
    }

    static class UI
    {
        public static Label Lbl(Control p, string t, int x, int y, Font f = null, Color? c = null)
        {
            Label l = new Label();
            l.AutoSize = true; l.BackColor = Color.Transparent; l.Text = t;
            l.Font = f ?? Xp.Ui; l.ForeColor = c ?? Xp.Text; l.Location = new Point(x, y);
            p.Controls.Add(l);
            return l;
        }
        public static XpButton Btn(Control p, string t, int x, int y, int w, EventHandler h)
        {
            XpButton b = new XpButton(); b.Text = t; b.SetBounds(x, y, w, 24);
            if (h != null) b.Click += h;
            p.Controls.Add(b);
            return b;
        }
        public static XpText Txt(Control p, int x, int y, int w, string t)
        {
            XpText b = new XpText(); b.Location = new Point(x, y); b.Width = w; b.Text = t;
            p.Controls.Add(b);
            return b;
        }
        public static XpOption Opt(Control p, string t, int x, int y, int w, bool radio)
        {
            XpOption o = new XpOption(); o.Text = t; o.Radio = radio; o.SetBounds(x, y, w, 18);
            p.Controls.Add(o);
            return o;
        }
        public static void Bind(XpSlider s, XpText t)
        {
            s.ValueChanged += delegate { string v = s.Value.ToString(); if (t.Text != v) t.Text = v; };
            EventHandler commit = delegate { int v; if (int.TryParse(t.Text.Trim(), out v)) s.Value = v; t.Text = s.Value.ToString(); };
            t.Box.Leave += commit;
            t.Box.KeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; commit(o, EventArgs.Empty); }
            };
        }
        public static int Int(XpText t, int def) { int v; return int.TryParse(t.Text.Trim(), out v) ? v : def; }
        public static void DoubleBuffer(Control c)
        {
            try { typeof(Control).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(c, true, null); } catch (Exception) { }
        }
    }
}
