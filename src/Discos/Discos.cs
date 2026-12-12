// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Discos: S.M.A.R.T., NVMe, RAID e pagina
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
    //  Saude de armazenamento: vida util restante, temperatura e S.M.A.R.T. (NVMe e SATA)
    // ------------------------------------------------------------------
    class DiskInfo
    {
        public string Id = "", Name = "", Media = "", Bus = "", Health = "", Fw = "", Serial = "";
        public long Size;
        public double Temp = double.NaN, TempMax = double.NaN, Wear = double.NaN, Hours = double.NaN, ReadErr = double.NaN, WriteErr = double.NaN, Cycles = double.NaN;
        // v1.52: erros corrigidos x nao corrigidos (so os nao corrigidos pesam na saude), partidas/paradas do motor (HD) e atributo usado para a vida do SSD SATA
        public double ReadErrC = double.NaN, ReadErrU = double.NaN, WriteErrC = double.NaN, WriteErrU = double.NaN, StartStop = double.NaN;
        public int LifeAttr;
        public bool LifeRaw;   // v1.56: vida tirada do valor bruto (Phison)
        // Phison (Kingston A400, Patriot, Silicon Power...): tem os atributos 168 (A8), 170 (AA) e 173 (AD)
        bool Phison() { return Find(168) != null && Find(170) != null && Find(173) != null; }
        public bool IsSsd { get { return Media == "SSD" || Bus == "NVMe"; } }
        public class Attr { public int Id; public int Val, Worst, Thr; public long Raw; }
        public List<Attr> Smart = new List<Attr>();
        public bool Predict;                 // o proprio disco previu falha (FailurePredictStatus)
        public string Reason = "";           // motivo do estado Ruim/Atencao, vindo dos atributos S.M.A.R.T.
        // log de saude NVMe (lido direto do disco); -1 = nao lido
        public int NvCrit = -1, NvSpare = -1, NvSpareThr = -1, NvUsed = -1; public long NvMediaErr = -1, NvUnsafe = -1, NvWritten = -1, NvRead = -1, NvErrLog = -1; public double[] NvTemps = new double[0];
        // v1.52: tempo em temperatura de alerta/critica (min), throttling termico TMT1/TMT2 (vezes e segundos), comandos do host e tempo ocupado (min)
        public long NvWarnMin = -1, NvCritMin = -1, NvTmt1 = -1, NvTmt2 = -1, NvTmt1s = -1, NvTmt2s = -1, NvHostRd = -1, NvHostWr = -1, NvBusy = -1;
        public class Part { public string Letter = "", Label = "", Fs = "", Type = "", Raid = ""; public long Size, Free = -1; }
        public List<Part> Parts = new List<Part>();
        static readonly Dictionary<int, string> AttrNames = new Dictionary<int, string> {
            {1,"Taxa de erros de leitura"},{2,"Desempenho (throughput)"},{3,"Tempo de spin-up"},{4,"Partidas/paradas"},{5,"Setores realocados"},{7,"Taxa de erros de busca"},{9,"Horas ligado"},
            {10,"Tentativas de spin-up"},{11,"Tentativas de recalibração"},{12,"Ciclos liga/desliga"},{183,"Blocos ruins em execução"},{184,"Erros fim-a-fim"},{187,"Erros incorrigíveis reportados"},
            {188,"Timeouts de comando"},{189,"Gravações com cabeça alta"},{190,"Temperatura do fluxo de ar"},{191,"Choques (G-sense)"},{192,"Retrações por desligamento"},{193,"Ciclos de carga/descarga"},
            {194,"Temperatura"},{195,"Erros de ECC corrigidos"},{196,"Eventos de realocação"},{197,"Setores pendentes"},{198,"Setores incorrigíveis offline"},{199,"Erros de CRC (cabo)"},{200,"Erros multi-zona"},
            {240,"Horas de cabeça"},{241,"Total gravado (LBAs)"},{242,"Total lido (LBAs)"} };
        public static string AttrName(int id) { string s; return AttrNames.TryGetValue(id, out s) ? s : "Atributo"; }
        // v1.52: saude geral como o CrystalDiskInfo: atributo abaixo do limite = Ruim; setores realocados (05), pendentes (C5) e
        // incorrigiveis (C6) acima de 0 = Atencao; NVMe: aviso critico / reserva abaixo do limite = Ruim, erros de midia = Atencao.
        // Os demais atributos (CRC, timeouts, ECC...) aparecem marcados so na propria linha, sem mudar a saude geral.
        public void Judge(out bool bad, out bool warn)
        {
            bad = Predict; warn = false; List<string> why = new List<string>();
            if (Predict) why.Add("o disco previu falha (S.M.A.R.T.)");
            foreach (Attr a in Smart)
            {
                if (a.Thr > 0 && a.Val > 0 && a.Val <= a.Thr && a.Id != 190 && a.Id != 194) { bad = true; why.Add(AttrName(a.Id) + " abaixo do limite"); }
                long r = RawFor(a);
                if ((a.Id == 5 || a.Id == 197 || a.Id == 198) && r > 0) { warn = true; why.Add(r.ToString("N0") + " " + AttrName(a.Id).ToLower()); }
            }
            if (NvCrit > 0) { bad = true; why.Add("aviso crítico do controlador NVMe (0x" + NvCrit.ToString("X2") + ")"); }
            if (NvSpare >= 0 && NvSpareThr > 0 && NvSpare < NvSpareThr) { bad = true; why.Add("reserva disponível abaixo do limite"); }
            if (NvMediaErr > 0) { warn = true; why.Add(NvMediaErr + " erro(s) de mídia"); }
            if (ReadErrU > 0) { warn = true; why.Add(ReadErrU.ToString("N0") + " erro(s) de leitura não corrigido(s)"); }
            if (WriteErrU > 0) { warn = true; why.Add(WriteErrU.ToString("N0") + " erro(s) de escrita não corrigido(s)"); }
            if (!double.IsNaN(Life) && Life < 10) { warn = true; why.Add("pouca vida útil restante"); }
            Reason = string.Join("; ", why.ToArray());
        }
        // valor bruto usado nas regras: 188 (timeouts) junta 3 contadores de 16 bits -> so os 16 bits de baixo; temperatura -> 1o byte; resto -> 32 bits de baixo
        public static long RawFor(Attr a)
        {
            if (a.Id == 188) return a.Raw & 0xFFFFL;
            if (a.Id == 190 || a.Id == 194) return a.Raw & 0xFFL;
            return a.Raw & 0xFFFFFFFFL;
        }
        public Attr Find(int id) { foreach (Attr a in Smart) if (a.Id == id) return a; return null; }
        // depois de ler Windows + log NVMe + S.M.A.R.T.: vida do SSD SATA pelo atributo do fabricante, horas/temperatura de reserva,
        // ciclos liga/desliga pelo atributo 12 (o StartStopCycleCount do Windows e partida/parada do motor do HD)
        public void Finish()
        {
            Name = Regex.Replace((Name ?? "").Trim(), @"\s{2,}", " ");   // v1.57: "WDC  WDS200T2B0A" -> "WDC WDS200T2B0A"
            // v1.57: o Windows as vezes informa a midia como "Unspecified" (HD antigo): deduz pelos atributos do S.M.A.R.T.
            if (Media != "SSD" && Media != "HDD" && Media != "RAM" && Bus != "NVMe" && Smart.Count > 0)
            {
                if (Find(10) != null || Find(191) != null || Find(193) != null) Media = "HDD";                 // motor: tentativas de partida, choque, ciclos da cabeca
                else if (Find(231) != null || Find(233) != null || Find(169) != null || Find(177) != null || Find(173) != null || Find(202) != null) Media = "SSD";
                else if (Find(3) != null && Find(4) != null) Media = "HDD";                                     // tempo de partida + partidas/paradas
            }
            if (Media == "HDD" && Bus != "NVMe") Wear = double.NaN;   // HD nao tem desgaste de gravacao: "nao se aplica"
            if (IsSsd && Bus != "NVMe")
                foreach (int id in new int[] { 231, 233, 202, 177, 169, 173, 248 })
                {
                    Attr a = Find(id);
                    if (a == null) continue;
                    // v1.56: controladora Phison (ex.: Kingston A400): a vida restante do 231 fica no valor BRUTO (novo = 100), nao no normalizado
                    if (id == 231 && Phison())
                    {
                        long rv = a.Raw & 0xFFFFFFFFL;
                        if (rv <= 100 && !(rv == 0 && a.Val > 10)) { Wear = 100 - rv; LifeAttr = id; LifeRaw = true; break; }
                    }
                    if (a.Val >= 1 && a.Val <= 100) { Wear = 100 - a.Val; LifeAttr = id; break; }
                }
            Attr h = Find(9);
            if (double.IsNaN(Hours) && h != null && RawFor(h) > 0) Hours = RawFor(h);
            Attr t = Find(194) ?? Find(190);
            if (double.IsNaN(Temp) && t != null) { long tv = RawFor(t); if (tv > 0 && tv < 120) Temp = tv; }
            Attr c = Find(12);
            if (c != null && Bus != "NVMe") Cycles = RawFor(c);
            if (double.IsNaN(Cycles) && Bus == "NVMe" && !double.IsNaN(StartStop) && StartStop > 0) Cycles = StartStop;
        }
        // limites de temperatura por tipo de disco (alerta, critico)
        public void TempLimits(out double warnT, out double badT)
        {
            if (Bus == "NVMe") { warnT = 70; badT = 80; }
            else if (Media == "HDD") { warnT = 50; badT = 55; }
            else { warnT = 60; badT = 70; }
        }
        public double Life { get { return double.IsNaN(Wear) ? double.NaN : Math.Max(0, 100 - Wear); } }
        public string Kind { get { return (Bus.Length > 0 ? Bus + " " : "") + (Media == "SSD" ? "SSD" : Media == "HDD" ? "HDD" : Media); } }
        // capacidade como o fabricante anuncia (1 TB, 480 GB)
        public static string Cap(long b) { return b >= 1000000000000L ? (b / 1e12).ToString("0.##") + " TB" : b >= 1000000000L ? (b / 1e9).ToString("0") + " GB" : (b / 1e6).ToString("0") + " MB"; }
        // espaco como o Windows mostra (base 1024)
        public static string Bin(long b) { return b >= 1099511627776L ? (b / 1099511627776.0).ToString("0.0#") + " TB" : b >= 1073741824L ? (b / 1073741824.0).ToString(b >= 107374182400L ? "0" : "0.#") + " GB" : b >= 1048576L ? (b / 1048576.0).ToString("0") + " MB" : Math.Max(0, b / 1024) + " KB"; }
        public string Letters { get { List<string> l = new List<string>(); foreach (Part p in Parts) if (p.Letter.Length > 0) l.Add(p.Letter + ":"); return string.Join(" ", l.ToArray()); } }

        // ----- log de saude NVMe (IOCTL_STORAGE_QUERY_PROPERTY, protocolo NVMe, pagina 02h), sem driver extra -----
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr sa, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(IntPtr h, uint code, IntPtr inBuf, int inSize, IntPtr outBuf, int outSize, out int ret, IntPtr ov);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        public void ReadNvme()
        {
            int num; if (!int.TryParse(Id, out num)) return;
            IntPtr h = CreateFile(@"\\.\PhysicalDrive" + num, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (h == IntPtr.Zero || h == new IntPtr(-1)) return;
            const int size = 8 + 40 + 512;
            IntPtr b = Marshal.AllocHGlobal(size);
            try
            {
                for (int i = 0; i < size; i++) Marshal.WriteByte(b, i, 0);
                Marshal.WriteInt32(b, 0, 50);       // StorageDeviceProtocolSpecificProperty
                Marshal.WriteInt32(b, 4, 0);        // PropertyStandardQuery
                Marshal.WriteInt32(b, 8, 3);        // ProtocolTypeNvme
                Marshal.WriteInt32(b, 12, 2);       // NVMeDataTypeLogPage
                Marshal.WriteInt32(b, 16, 2);       // log 02h: SMART / Health Information
                Marshal.WriteInt32(b, 20, 0);
                Marshal.WriteInt32(b, 24, 40);      // dados logo depois do STORAGE_PROTOCOL_SPECIFIC_DATA
                Marshal.WriteInt32(b, 28, 512);
                int ret;
                if (!DeviceIoControl(h, 0x002D1400, b, size, b, size, out ret, IntPtr.Zero) || ret < 48 + 216) return;
                int off = 8 + Marshal.ReadInt32(b, 8 + 16);
                if (off < 8 || off + 232 > size) return;
                NvCrit = Marshal.ReadByte(b, off);
                int k = Marshal.ReadByte(b, off + 1) | (Marshal.ReadByte(b, off + 2) << 8);
                NvSpare = Marshal.ReadByte(b, off + 3); NvSpareThr = Marshal.ReadByte(b, off + 4); NvUsed = Marshal.ReadByte(b, off + 5);
                NvRead = Marshal.ReadInt64(b, off + 32); NvWritten = Marshal.ReadInt64(b, off + 48);
                long cyc = Marshal.ReadInt64(b, off + 112), poh = Marshal.ReadInt64(b, off + 128);
                NvUnsafe = Marshal.ReadInt64(b, off + 144); NvMediaErr = Marshal.ReadInt64(b, off + 160); NvErrLog = Marshal.ReadInt64(b, off + 176);
                NvHostRd = Marshal.ReadInt64(b, off + 64); NvHostWr = Marshal.ReadInt64(b, off + 80); NvBusy = Marshal.ReadInt64(b, off + 96);
                if (ret >= off + 232)
                {
                    NvWarnMin = (uint)Marshal.ReadInt32(b, off + 192); NvCritMin = (uint)Marshal.ReadInt32(b, off + 196);
                    NvTmt1 = (uint)Marshal.ReadInt32(b, off + 216); NvTmt2 = (uint)Marshal.ReadInt32(b, off + 220);
                    NvTmt1s = (uint)Marshal.ReadInt32(b, off + 224); NvTmt2s = (uint)Marshal.ReadInt32(b, off + 228);
                }
                List<double> ts = new List<double>();
                for (int i = 0; i < 8; i++) { int t = Marshal.ReadByte(b, off + 200 + i * 2) | (Marshal.ReadByte(b, off + 201 + i * 2) << 8); if (t > 200 && t < 400) ts.Add(t - 273.15); }
                NvTemps = ts.ToArray();
                if (k > 200 && k < 400 && double.IsNaN(Temp)) Temp = k - 273.15;
                // v1.52: o "% usado" do proprio SSD vale mais que o Wear do Windows (que costuma ficar em 0): mesma vida do CrystalDiskInfo
                if (NvUsed >= 0) Wear = Math.Min(100, NvUsed);
                if (double.IsNaN(Hours) && poh > 0) Hours = poh;
                if (cyc > 0) Cycles = cyc;
            }
            catch (Exception) { }
            finally { Marshal.FreeHGlobal(b); CloseHandle(h); }
        }
    }

    // ----- pecas visuais da pagina de saude dos discos -----
    class DPill : Control
    {
        public Color Fill = Color.Gray;
        public DPill() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true); BackColor = Color.Transparent; }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath gp = Xp.Round(r, Height / 2)) using (SolidBrush b = new SolidBrush(Fill)) g.FillPath(b, gp);
            TextRenderer.DrawText(g, Lang.T(Text), Font, r, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    class DStat : Control
    {
        public string Caption = "", Value = "-", Sub = ""; public Color Accent = Color.SteelBlue; public int Bar = -1;
        public DStat() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
        public void Set(string v, string sub, int bar, Color ac) { Value = v; Sub = sub ?? ""; Bar = bar; Accent = ac; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            Xp.ClearBack(this, g);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath gp = Xp.Round(r, 4))
            {
                using (LinearGradientBrush b = new LinearGradientBrush(r, Xp.EditBg, Xp.Face, 90f)) g.FillPath(b, gp);
                g.SetClip(gp); using (SolidBrush a = new SolidBrush(Accent)) g.FillRectangle(a, 0, 0, 5, Height); g.ResetClip();
                using (Pen p = new Pen(Xp.TextBorder)) g.DrawPath(p, gp);
            }
            TextRenderer.DrawText(g, Lang.T(Caption), Xp.UiBold, new Rectangle(11, 4, Width - 14, 15), Xp.GroupText, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            using (Font f = new Font(Xp.UiBold.FontFamily, 13f, FontStyle.Bold))
                TextRenderer.DrawText(g, Value, f, new Rectangle(10, 19, Width - 12, 22), Xp.Text, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (Bar >= 0)
            {
                Rectangle br = new Rectangle(11, Height - 13, Width - 20, 7);
                using (SolidBrush w = new SolidBrush(Xp.EditBg)) g.FillRectangle(w, br);
                int fw = (int)Math.Round(br.Width * Math.Min(100, Bar) / 100.0);
                if (fw > 0) using (LinearGradientBrush lb = new LinearGradientBrush(new Rectangle(br.X, br.Y, Math.Max(1, fw), br.Height), ControlPaint.Light(Accent), Accent, 90f)) g.FillRectangle(lb, br.X, br.Y, fw, br.Height);
                using (Pen p = new Pen(Xp.Dim)) g.DrawRectangle(p, br);
            }
            else if (Sub.Length > 0) TextRenderer.DrawText(g, Lang.T(Sub), Xp.Ui, new Rectangle(11, Height - 17, Width - 14, 15), Xp.Dim, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    class DBar : Control
    {
        public int Value; public Color Fill = Color.FromArgb(49, 106, 197);
        public DBar() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; Xp.ClearBack(this, g);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (SolidBrush w = new SolidBrush(Xp.EditBg)) g.FillRectangle(w, r);
            int fw = (int)Math.Round((Width - 2) * Math.Max(0, Math.Min(100, Value)) / 100.0);
            if (fw > 0) using (LinearGradientBrush lb = new LinearGradientBrush(new Rectangle(1, 1, fw, Math.Max(1, Height - 2)), ControlPaint.Light(Fill), Fill, 90f)) g.FillRectangle(lb, 1, 1, fw, Height - 2);
            using (Pen p = new Pen(Xp.Dim)) g.DrawRectangle(p, r);
        }
    }

    class DNote : Control
    {
        public int Kind;   // 0 boa, 1 atencao, 2 ruim, 3 neutro
        public DNote() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; Xp.ClearBack(this, g);
            Color bd = Kind == 0 ? Color.FromArgb(150, 205, 150) : Kind == 1 ? Color.FromArgb(225, 180, 80) : Kind == 2 ? Color.FromArgb(220, 120, 110) : Xp.GroupLine;
            Color bg = Kind == 0 ? Color.FromArgb(236, 248, 236) : Kind == 1 ? Color.FromArgb(255, 246, 220) : Kind == 2 ? Color.FromArgb(255, 234, 230) : Xp.EditBg;
            Color fg = Kind == 0 ? Color.FromArgb(0, 100, 0) : Kind == 1 ? Color.FromArgb(140, 80, 0) : Kind == 2 ? Color.FromArgb(170, 30, 20) : Xp.Dim;
            if (Xp.EditBg.GetBrightness() < 0.4f) { bg = Xp.EditBg; fg = Kind == 0 ? Xp.Good : Kind == 3 ? Xp.Dim : Xp.Bad; }
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath gp = Xp.Round(r, 4)) { using (SolidBrush b = new SolidBrush(bg)) g.FillPath(b, gp); using (Pen p = new Pen(bd)) g.DrawPath(p, gp); }
            TextRenderer.DrawText(g, Text, Xp.Ui, new Rectangle(8, 3, Width - 14, Height - 5), fg, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
    }

    // cartao de um disco na coluna da esquerda
    class DiskCard : Control
    {
        public DiskInfo Disk; public bool Sel; public string Health = "", Life = "", Temp = ""; public Color HCol = Color.Gray; public int LifeV = -1; public string Note = "";
        public Color TempCol = Color.Empty;   // v1.52: laranja/vermelho acima do limite do tipo de disco
        bool hot;
        public DiskCard() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); Cursor = Cursors.Hand; }
        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Right) OnClick(EventArgs.Empty); }
        public static void KindBox(DiskInfo d, out string t, out Color c)
        {
            if (d.Media == "RAM") { t = "RAM"; c = Color.FromArgb(122, 63, 160); }
            else if (d.Bus.Equals("USB", StringComparison.OrdinalIgnoreCase)) { t = "USB"; c = Color.FromArgb(176, 122, 0); }
            else if (d.Bus == "NVMe") { t = "NVMe"; c = Color.FromArgb(47, 111, 214); }
            else if (d.IsSsd) { t = "SSD"; c = Color.FromArgb(46, 154, 72); }
            else if (d.Media == "HDD") { t = "HDD"; c = Color.FromArgb(106, 106, 106); }
            else { t = "DISK"; c = Color.FromArgb(120, 120, 130); }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; Xp.ClearBack(this, g);
            if (Disk == null) return;
            Rectangle r = new Rectangle(Sel ? 1 : 0, Sel ? 1 : 0, Width - (Sel ? 3 : 1), Height - (Sel ? 3 : 1));
            using (GraphicsPath gp = Xp.Round(r, 5))
            {
                Color a = Sel ? Color.FromArgb(238, 244, 255) : Xp.EditBg, b = Sel ? Color.FromArgb(214, 228, 251) : (hot ? Color.FromArgb(246, 246, 240) : Xp.Face);
                if (Xp.EditBg.GetBrightness() < 0.4f) { a = Xp.EditBg; b = Sel ? ControlPaint.Light(Xp.Face) : Xp.Face; }
                using (LinearGradientBrush br = new LinearGradientBrush(r, a, b, 90f)) g.FillPath(br, gp);
                using (Pen p = new Pen(Sel ? Xp.Sel : (hot ? Xp.Hot : Xp.GroupLine), Sel ? 2f : 1f)) g.DrawPath(p, gp);
            }
            string kt; Color kc; KindBox(Disk, out kt, out kc);
            Rectangle ib = new Rectangle(8, 9, 32, 32);
            using (GraphicsPath gp = Xp.Round(ib, 5)) using (SolidBrush b = new SolidBrush(kc)) g.FillPath(b, gp);
            using (Font f = new Font(Xp.UiBold.FontFamily, kt.Length > 3 ? 6.8f : 7.5f, FontStyle.Bold))
                TextRenderer.DrawText(g, kt, f, ib, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            int x = 46, w = Width - x - 6;
            TextRenderer.DrawText(g, Disk.Name, Xp.UiBold, new Rectangle(x, 6, w, 15), Xp.Text, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            string sub = Disk.Media == "RAM" ? Lang.T("Virtual") : (Disk.Bus.Length > 0 ? Disk.Bus + " " : "") + (Disk.Bus == "NVMe" ? "SSD" : Disk.Media == "SSD" || Disk.Media == "HDD" ? Disk.Media : "").Trim();
            sub = sub.Trim() + " · " + DiskInfo.Cap(Disk.Size) + (Disk.Letters.Length > 0 ? " · " + Disk.Letters : "");
            TextRenderer.DrawText(g, sub, Xp.Ui, new Rectangle(x, 21, w, 15), Xp.Dim, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            // linha 3: saude, vida e temperatura
            string ht = Lang.T(Health);
            Size hs = TextRenderer.MeasureText(ht, Xp.UiBold);
            Rectangle pr = new Rectangle(x, 39, hs.Width + 8, 15);
            using (GraphicsPath gp = Xp.Round(pr, 7)) using (SolidBrush b = new SolidBrush(HCol)) g.FillPath(b, gp);
            TextRenderer.DrawText(g, ht, Xp.UiBold, pr, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            int cx = pr.Right + 6;
            TextFormatFlags nf = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            Size ts = TextRenderer.MeasureText(Temp, Xp.Ui, Size.Empty, nf);
            int tx = Width - 8 - ts.Width;
            if (Temp.Length > 0) TextRenderer.DrawText(g, Temp, Xp.Ui, new Point(tx, 40), TempCol.IsEmpty ? Xp.Text : TempCol, nf);
            if (LifeV >= 0)
            {
                // v1.52: a barra encolhe para o "100%" nao encostar na temperatura ("100%32 °C"); sem espaco, fica so o numero
                string lt = LifeV + "%";
                int pw = TextRenderer.MeasureText(lt, Xp.Ui, Size.Empty, nf).Width;
                int avail = (Temp.Length > 0 ? tx - 8 : Width - 8) - cx;
                int bw = Math.Min(44, avail - pw - 4);
                Color lc = LifeV < 10 ? Xp.Bad : LifeV < 30 ? Color.FromArgb(214, 140, 0) : Color.FromArgb(46, 170, 60);
                if (bw >= 14)
                {
                    Rectangle br = new Rectangle(cx, 43, bw, 7);
                    using (SolidBrush wb = new SolidBrush(Xp.EditBg)) g.FillRectangle(wb, br);
                    int fw = (int)Math.Round(br.Width * Math.Min(100, LifeV) / 100.0);
                    if (fw > 0) using (SolidBrush lb = new SolidBrush(lc)) g.FillRectangle(lb, br.X, br.Y, fw, br.Height);
                    using (Pen p = new Pen(Xp.Dim)) g.DrawRectangle(p, br);
                    TextRenderer.DrawText(g, lt, Xp.Ui, new Point(br.Right + 4, 40), Xp.Text, nf);
                }
                else if (avail >= pw) TextRenderer.DrawText(g, lt, Xp.Ui, new Point(cx, 40), lc, nf);
            }
            else if (Note.Length > 0)
                TextRenderer.DrawText(g, Lang.T(Note), Xp.Ui, new Rectangle(cx, 40, Math.Max(10, tx - cx - 4), 15), Xp.Dim, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    class StoragePage : Panel
    {
        Panel diskBox = new Panel(); List<DiskCard> cards = new List<DiskCard>(); ContextMenuStrip mDisk;
        Label lblDisks, lblUpd, lblMsg, lblModel, lblSub, lblAttr; DPill pill; DStat stLife, stTemp, stHours, stWritten; DNote note;
        XpGroup gPart; Panel partBox = new Panel(); ListView lvA = new XpList(); XpText txFilter; bool onlyAlerts;
        List<string[]> allRows = new List<string[]>();
        List<DiskInfo> disks = new List<DiskInfo>();
        DiskInfo cur; bool loading, loadedOnce; DateTime loadedAt = DateTime.MinValue;
        Timer tm = new Timer();
        ToolStripMenuItem miProps, miOpt, miChk, miSerial;

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool SHObjectProperties(IntPtr hwnd, uint type, string name, string page);

        public StoragePage()
        {
            Size = new Size(676, 586); Dock = DockStyle.Fill;   // tamanho inicial = o da area da pagina, para os ancoramentos funcionarem
            // ---- esquerda: cartoes dos discos ----
            lblDisks = UI.Lbl(this, "Seus discos", 0, 0, Xp.UiBold, Xp.GroupText);
            diskBox.SetBounds(0, 20, 216, 500); diskBox.AutoScroll = true; diskBox.BackColor = Xp.Face; diskBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Bottom;
            Controls.Add(diskBox);
            lblUpd = UI.Lbl(this, "", 0, 526, Xp.Ui, Xp.Dim); lblUpd.AutoSize = false; lblUpd.SetBounds(0, 526, 216, 16); lblUpd.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
            lblMsg = UI.Lbl(this, "Botão direito num disco = relatório e ferramentas.", 0, 544, Xp.Ui, Xp.Dim); lblMsg.AutoSize = false; lblMsg.SetBounds(0, 544, 216, 40); lblMsg.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
            BuildDiskMenu();

            // ---- direita: resumo do disco escolhido ----
            int X = 226, W = 450;
            pill = new DPill(); pill.Font = new Font(Xp.UiBold.FontFamily, 11f, FontStyle.Bold); pill.SetBounds(X, 2, 84, 26); Controls.Add(pill);
            lblModel = UI.Lbl(this, "-", X + 92, 1, new Font(Xp.UiBold.FontFamily, Xp.UiBold.Size + 2f, FontStyle.Bold));
            lblSub = UI.Lbl(this, "", X + 92, 19, Xp.Ui, Xp.Dim); lblSub.AutoSize = false; lblSub.AutoEllipsis = true; lblSub.SetBounds(X + 92, 19, W - 92, 15);
            int sw = (W - 18) / 4;
            stLife = Stat("Vida útil", X, sw); stTemp = Stat("Temperatura", X + (sw + 6), sw); stHours = Stat("Tempo ligado", X + (sw + 6) * 2, sw); stWritten = Stat("Gravado", X + (sw + 6) * 3, sw);
            note = new DNote(); note.SetBounds(X, 102, W, 34); Controls.Add(note);
            gPart = new XpGroup(); gPart.Title = "Partições deste disco"; gPart.SetBounds(X, 142, W, 60); Controls.Add(gPart);
            partBox.SetBounds(8, 20, W - 16, 36); partBox.BackColor = Xp.Face; gPart.Controls.Add(partBox);
            lblAttr = UI.Lbl(this, "Atributos e sensores", X, 212, Xp.UiBold, Xp.GroupText);
            txFilter = UI.Txt(this, X + W - 160, 208, 160, "");
            Util.Cue(txFilter.Box, Lang.T("Filtrar..."));
            txFilter.Box.TextChanged += delegate { FillAttrs(); };
            lvA.SetBounds(X, 232, W, 354); lvA.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom; lvA.View = View.Details; lvA.FullRowSelect = true; lvA.GridLines = true; lvA.HideSelection = false; lvA.MultiSelect = true;
            lvA.BackColor = Xp.EditBg; lvA.Font = Xp.Ui;
            lvA.Columns.Add("Atributo / sensor", 196); lvA.Columns.Add("Valor", 160); lvA.Columns.Add("Situação", 72);
            UI.DoubleBuffer(lvA);
            Controls.Add(lvA);
            BuildAttrMenu();

            VisibleChanged += delegate { if (Visible && !loadedOnce) { loadedOnce = true; Load(); } tm.Enabled = Visible; };
            tm.Interval = 3000; tm.Tick += delegate { LiveTemp(); };
            ShowDetail();
        }
        DStat Stat(string cap, int x, int w) { DStat s = new DStat(); s.Caption = cap; s.SetBounds(x, 40, w, 56); Controls.Add(s); return s; }
        readonly ToolTip tipP = new ToolTip();
        // rotulo que a traducao automatica nao mexe (o texto ja vem pronto no idioma atual)
        static Label RawLbl(Control p, string t, int x, int y, int w, Font f, Color c)
        {
            Label l = new Label(); l.Tag = "nolang";
            l.AutoSize = false; l.AutoEllipsis = true; l.BackColor = Color.Transparent; l.Text = t; l.Font = f; l.ForeColor = c; l.SetBounds(x, y, w, 16);
            p.Controls.Add(l);
            return l;
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.F5 && Visible) { Load(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // ---------- menus do botao direito ----------
        void BuildDiskMenu()
        {
            mDisk = new ContextMenuStrip();
            ToolStripMenuItem miUp = new ToolStripMenuItem("Atualizar", null, delegate { Load(); }); miUp.Font = new Font(mDisk.Font, FontStyle.Bold); miUp.ShortcutKeyDisplayString = "F5";
            miProps = new ToolStripMenuItem("Propriedades da unidade");
            miOpt = new ToolStripMenuItem("Otimizar unidade (TRIM / desfragmentar)...");
            miChk = new ToolStripMenuItem("Verificar erros (chkdsk, só leitura)...");
            ToolStripMenuItem miCopy = new ToolStripMenuItem("Copiar");
            miCopy.DropDownItems.Add(new ToolStripMenuItem("Modelo", null, delegate { if (cur != null) Util.Clip(cur.Name); }));
            miSerial = new ToolStripMenuItem("Número de série", null, delegate { if (cur != null) Util.Clip(cur.Serial); });
            miCopy.DropDownItems.Add(miSerial);
            miCopy.DropDownItems.Add(new ToolStripMenuItem("Firmware", null, delegate { if (cur != null) Util.Clip(cur.Fw); }));
            mDisk.Items.Add(miUp);
            mDisk.Items.Add(new ToolStripMenuItem("Copiar relatório", null, delegate { CopyReport(); }));
            mDisk.Items.Add(new ToolStripMenuItem("Salvar relatório (.txt)...", null, delegate { SaveReport(); }));
            mDisk.Items.Add(new ToolStripSeparator());
            mDisk.Items.Add(new ToolStripMenuItem("Abrir no Gerenciamento de Disco", null, delegate { try { Proc.Open("diskmgmt.msc"); } catch (Exception) { } }));
            mDisk.Items.Add(miProps); mDisk.Items.Add(miOpt); mDisk.Items.Add(miChk);
            mDisk.Items.Add(new ToolStripSeparator());
            mDisk.Items.Add(miCopy);
            mDisk.Opening += delegate(object o, System.ComponentModel.CancelEventArgs e)
            {
                if (cur == null) { e.Cancel = true; return; }
                List<string> lt = new List<string>(); foreach (DiskInfo.Part p in cur.Parts) if (p.Letter.Length > 0) lt.Add(p.Letter);
                bool ram = cur.Media == "RAM";
                Lang.Menu(mDisk);
                Fill(miProps, Lang.T("Propriedades da unidade"), lt, delegate(string l) { try { SHObjectProperties(Handle, 2, l + ":\\", null); } catch (Exception) { } });
                Fill(miOpt, Lang.T("Otimizar unidade (TRIM / desfragmentar)..."), ram ? new List<string>() : lt, delegate(string l) { RunTool(l, true); });
                Fill(miChk, Lang.T("Verificar erros (chkdsk, só leitura)..."), ram ? new List<string>() : lt, delegate(string l) { RunTool(l, false); });
                miSerial.Enabled = cur.Serial.Length > 0;
            };
        }
        // um item por letra (uma letra: item direto; varias: submenu)
        static void Fill(ToolStripMenuItem it, string title, List<string> letters, Action<string> act)
        {
            it.DropDownItems.Clear();
            EventHandler old = it.Tag as EventHandler; if (old != null) { it.Click -= old; it.Tag = null; }
            it.Text = title; it.Enabled = letters.Count > 0;
            if (letters.Count == 1)
            {
                string l = letters[0]; bool dots = title.EndsWith("...");
                it.Text = (dots ? title.Substring(0, title.Length - 3) : title) + " " + l + ":" + (dots ? "..." : "");
                EventHandler h = delegate { act(l); }; it.Click += h; it.Tag = h;
            }
            else if (letters.Count > 1)
                foreach (string l in letters) { string k = l; it.DropDownItems.Add(new ToolStripMenuItem(k + ":", null, delegate { act(k); })); }
        }
        void RunTool(string letter, bool optimize)
        {
            string q = optimize
                ? Lang.T("Otimizar a unidade") + " " + letter + ":?\n\n" + Lang.T("O Windows escolhe sozinho: TRIM em SSD e desfragmentação em HD (o mesmo que \"Desfragmentar e Otimizar Unidades\"). Pode demorar e deixar o disco mais lento enquanto roda; a janela mostra o andamento.")
                : Lang.T("Verificar erros na unidade") + " " + letter + ":?\n\n" + Lang.T("Roda o chkdsk em modo SÓ LEITURA (não corrige nada, não pede reinício). A janela mostra o resultado.");
            if (Dlg.Show(FindForm(), q, "BunoTunner", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            try { Proc.Open("cmd.exe", "/k " + (optimize ? "defrag " + letter + ": /O /U /V" : "chkdsk " + letter + ":")); } catch (Exception ex) { lblMsg.Text = ex.Message; }
        }
        void BuildAttrMenu()
        {
            ContextMenuStrip m = new ContextMenuStrip();
            ToolStripMenuItem miWhat = new ToolStripMenuItem("O que significa?", null, delegate
            {
                if (lvA.SelectedItems.Count == 0) return;
                string n = lvA.SelectedItems[0].Text;
                Dlg.Show(FindForm(), n + "\n\n" + Explain(lvA.SelectedItems[0].Tag as string), "BunoTunner", MessageBoxButtons.OK, MessageBoxIcon.Information);
            });
            miWhat.Font = new Font(m.Font, FontStyle.Bold);
            ToolStripMenuItem miLine = new ToolStripMenuItem("Copiar linha", null, delegate { ((XpList)lvA).CopySelected(); }); miLine.Tag = "xpcopy";
            ToolStripMenuItem miVal = new ToolStripMenuItem("Copiar valor", null, delegate { List<string> v = new List<string>(); foreach (ListViewItem it in lvA.SelectedItems) v.Add(it.SubItems[1].Text); Util.Clip(string.Join("\r\n", v.ToArray())); });
            ToolStripMenuItem miAll = new ToolStripMenuItem("Copiar tudo", null, delegate { Util.Clip(Report()); });
            ToolStripMenuItem miAlerts = new ToolStripMenuItem("Mostrar só alertas", null, delegate { onlyAlerts = !onlyAlerts; FillAttrs(); });
            m.Items.Add(miWhat); m.Items.Add(new ToolStripSeparator()); m.Items.Add(miLine); m.Items.Add(miVal); m.Items.Add(miAll); m.Items.Add(new ToolStripSeparator()); m.Items.Add(miAlerts);
            m.Opening += delegate(object o, System.ComponentModel.CancelEventArgs e)
            {
                if (cur == null) { e.Cancel = true; return; }
                bool s = lvA.SelectedItems.Count > 0;
                miWhat.Enabled = lvA.SelectedItems.Count == 1; miLine.Enabled = miVal.Enabled = s; miAlerts.Checked = onlyAlerts;
                Lang.Menu(m);
            };
            lvA.ContextMenuStrip = m;
        }
        // explicacao curta de cada linha (chave = Tag da linha)
        static string Explain(string key)
        {
            switch (key ?? "")
            {
                case "win": return Lang.T("O que o próprio Windows diz do disco (Healthy = sem problemas conhecidos). Ele quase nunca acusa um HD ruim, por isso o BunoTunner também lê os atributos S.M.A.R.T.");
                case "wear": return Lang.T("Quanto da vida útil prevista o SSD já usou (gravações). 0% = novo; perto de 100% = fim da garantia de gravação. Em NVMe vem do próprio SSD (% usado); em SSD SATA, do atributo de vida do fabricante.");
                case "hours": return Lang.T("Total de horas que o disco ficou ligado desde que saiu de fábrica.");
                case "cycles": return Lang.T("Quantas vezes o disco foi ligado e desligado.");
                case "tmax": return Lang.T("Temperatura máxima de operação que o fabricante especifica para o disco (não é a maior temperatura que ele já atingiu).");
                case "rerr": case "werr": return Lang.T("Erros de leitura/gravação que o disco NÃO conseguiu corrigir (contados pelo Windows). Acima de 0 merece atenção: faça backup e acompanhe.");
                case "rerrc": case "werrc": return Lang.T("Erros que o próprio disco corrigiu sozinho (ECC). É normal ter alguns, principalmente em HDs; não indicam defeito.");
                case "rerrt": case "werrt": return Lang.T("Total de erros de leitura/gravação contados pelo Windows (corrigidos + não corrigidos). Os corrigidos são normais.");
                case "startstop": return Lang.T("Quantas vezes o motor do HD girou e parou (inclui a economia de energia). Não é o mesmo que ligar e desligar o PC.");
                case "nvwtt": return Lang.T("Minutos que o SSD NVMe passou acima da temperatura de alerta definida pelo fabricante.");
                case "nvctt": return Lang.T("Minutos que o SSD NVMe passou acima da temperatura crítica. Acima de 0 = o SSD já esquentou demais; melhore a ventilação ou use dissipador.");
                case "tmt": return Lang.T("Quantas vezes (e por quanto tempo) o SSD NVMe reduziu a velocidade para esfriar. Nível 1 = leve; nível 2 = forte.");
                case "hcmd": return Lang.T("Total de comandos de leitura/gravação que o computador enviou ao SSD desde novo.");
                case "busy": return Lang.T("Tempo total em que o controlador do SSD ficou ocupado atendendo comandos.");
                case "spare": return Lang.T("Blocos de reserva que o SSD NVMe ainda tem para trocar células gastas. Abaixo do limite = o SSD está no fim da vida.");
                case "media": return Lang.T("Erros de dados que o SSD NVMe não conseguiu corrigir. O normal é 0; acima disso, faça backup.");
                case "unsafe": return Lang.T("Vezes em que o PC desligou sem avisar o SSD (queda de energia, desligar no botão). Não é defeito, mas muitas podem corromper dados.");
                case "crit": return Lang.T("Aviso crítico do próprio controlador NVMe (temperatura, reserva, somente leitura...). 0 = nenhum aviso.");
                case "written": return Lang.T("Total de dados gravados no SSD desde novo. A garantia costuma limitar isso (TBW).");
                case "read": return Lang.T("Total de dados lidos do disco desde novo.");
                case "errlog": return Lang.T("Quantos registros de erro o controlador NVMe guardou. Pode subir sem problema real; vale olhar junto com os erros de mídia.");
                case "temp": return Lang.T("Temperatura de um sensor interno do disco.");
                case "model": case "kind": case "cap": case "fw": return Lang.T("Informação de identificação do disco.");
                case "5": return Lang.T("Setores ruins que o disco já trocou por reservas. Subindo = o disco está se degradando; faça backup.");
                case "9": return Lang.T("Total de horas ligado.");
                case "12": return Lang.T("Quantas vezes o disco foi ligado e desligado.");
                case "187": return Lang.T("Erros que o disco não conseguiu corrigir. Acima de 0 merece atenção.");
                case "188": return Lang.T("Comandos que demoraram demais (pode ser cabo, fonte ou o disco). Alguns discos guardam 3 contadores no valor bruto; a situação usa o primeiro.");
                case "194": case "190": return Lang.T("Temperatura do disco.");
                case "196": return Lang.T("Quantas vezes o disco remapeou setores ruins.");
                case "197": return Lang.T("Setores instáveis esperando ser remapeados. Acima de 0 = risco de perder dados.");
                case "198": return Lang.T("Setores que não puderam ser lidos nem corrigidos. Acima de 0 = faça backup.");
                case "199": return Lang.T("Erros de comunicação no cabo SATA. Troque o cabo ou a porta se estiver subindo.");
                case "241": case "242": return Lang.T("Total gravado/lido, em blocos (LBAs) do fabricante.");
            }
            return Lang.T("Atributo S.M.A.R.T. do fabricante. 'Atual' e 'pior' são notas de 0 a 255 (maior = melhor); abaixo do 'limite' o disco é considerado com falha.");
        }

        static double D(string s) { double v; return double.TryParse((s ?? "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; }

        public void Reload() { Load(); }
        void Load()
        {
            if (loading) return;
            loading = true; lblUpd.Text = Lang.T("Lendo os discos..."); lblMsg.Text = Lang.T("Windows Storage + S.M.A.R.T.");
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                Stopwatch swl = Stopwatch.StartNew();
                string err; List<DiskInfo> l = ReadAll(out err);
                Diag.Time("Discos — leitura (página)", swl.ElapsedMilliseconds);
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        loading = false; disks = l; loadedAt = DateTime.Now; FillList();
                        lblUpd.Text = Lang.T("Atualizado às") + " " + loadedAt.ToString("HH:mm") + ".";
                        lblMsg.Text = err != null ? Lang.T("Não foi possível ler:") + " " + err : Lang.T("Botão direito num disco = relatório e ferramentas. Discos USB/RAID podem não informar S.M.A.R.T.");
                    }));
                }
                catch (Exception) { }
            });
        }

        // v1.54: leitura dos discos (Windows + log NVMe + S.M.A.R.T. + RAID) separada da tela: a pagina e o relatorio de diagnostico usam a mesma
        public static List<DiskInfo> ReadAll(out string errOut)
        {
            List<DiskInfo> l = new List<DiskInfo>(); string err = null;
            string smartOut = null; Th.Thread smartTh = null;
            try
            {
                int c;
                // v1.59: os atributos S.M.A.R.T. (2o PowerShell) sao lidos em paralelo com a lista de discos; antes era um depois do outro
                string smartPs = "$d=@{};$t=@{};$f=@{};"
                  + "Get-CimInstance -Namespace root\\wmi -ClassName MSStorageDriver_ATAPISmartData -ErrorAction SilentlyContinue | ForEach-Object { $d[$_.InstanceName.ToUpper()]=$_.VendorSpecific };"
                  + "Get-CimInstance -Namespace root\\wmi -ClassName MSStorageDriver_FailurePredictThresholds -ErrorAction SilentlyContinue | ForEach-Object { $t[$_.InstanceName.ToUpper()]=$_.VendorSpecific };"
                  + "Get-CimInstance -Namespace root\\wmi -ClassName MSStorageDriver_FailurePredictStatus -ErrorAction SilentlyContinue | ForEach-Object { $f[$_.InstanceName.ToUpper()]=$_.PredictFailure };"
                  + "Get-CimInstance Win32_DiskDrive | ForEach-Object { $p=$_.PNPDeviceID.ToUpper(); $k=$d.Keys | Where-Object { $_.StartsWith($p) } | Select-Object -First 1; $out=@(); $v=$null; if($k){$v=$d[$k]}; "
                  + "if($v){ for($i=2;$i+11 -lt $v.Length;$i+=12){ $id=$v[$i]; if($id -eq 0){continue}; $raw=[int64]0; for($j=5;$j -ge 0;$j--){ $raw=$raw*256+$v[$i+5+$j] }; $th=0; if($t[$k]){$th=$t[$k][$i+1]}; $out+=('{0}:{1}:{2}:{3}:{4}' -f $id,$v[$i+3],$v[$i+4],$th,$raw) } }; "
                  + "('SMART',$_.Index,$f[$k],($out -join ';')) -join '|' }";
                try
                {
                    smartTh = new Th.Thread(delegate()
                    {
                        Stopwatch sws = Stopwatch.StartNew();
                        try { int sc; smartOut = Proc.Run("powershell.exe", "-NoProfile -NonInteractive -Command \"" + smartPs + "\"", 45000, out sc); } catch (Exception) { smartOut = ""; }
                        Diag.Time("Discos — S.M.A.R.T. (PowerShell, em paralelo)", sws.ElapsedMilliseconds);
                    });
                    smartTh.IsBackground = true; smartTh.Name = "BunoSmart"; smartTh.Start();
                }
                catch (Exception) { smartTh = null; }
                Stopwatch swd = Stopwatch.StartNew();
                string cmd = "-NoProfile -NonInteractive -Command \"Get-PhysicalDisk | ForEach-Object { $r = $_ | Get-StorageReliabilityCounter -ErrorAction SilentlyContinue; ('DISK',$_.DeviceId,$_.FriendlyName,$_.MediaType,$_.BusType,$_.HealthStatus,$_.Size,$_.FirmwareVersion,$r.Temperature,$r.TemperatureMax,$r.Wear,$r.PowerOnHours,$r.ReadErrorsTotal,$r.WriteErrorsTotal,$r.StartStopCycleCount,$_.SerialNumber,$r.ReadErrorsCorrected,$r.ReadErrorsUncorrected,$r.WriteErrorsCorrected,$r.WriteErrorsUncorrected) -join '|' }; "
                           + "Get-Partition -ErrorAction SilentlyContinue | ForEach-Object { ('PART',$_.DiskNumber,$_.DriveLetter,$_.Size,$_.Type) -join '|' }; "
                           // v1.52: Espacos de Armazenamento: numero do disco virtual -> discos fisicos que o formam
                           + "Get-VirtualDisk -ErrorAction SilentlyContinue | ForEach-Object { $n=($_ | Get-Disk -ErrorAction SilentlyContinue).Number; $m=(($_ | Get-PhysicalDisk -ErrorAction SilentlyContinue) | ForEach-Object { $_.DeviceId }) -join ','; ('VDISK',$n,$_.FriendlyName,$_.ResiliencySettingName,$m) -join '|' }\"";
                string o = Proc.Run("powershell.exe", cmd, 45000, out c);
                Diag.Time("Discos — lista, contadores e partições (PowerShell)", swd.ElapsedMilliseconds);
                List<string[]> parts = new List<string[]>(), vdisks = new List<string[]>();
                foreach (string line in o.Replace("\r", "").Split('\n'))
                {
                    if (line.StartsWith("PART|")) { string[] q = line.Split('|'); if (q.Length >= 5) parts.Add(q); continue; }
                    if (line.StartsWith("VDISK|")) { string[] q = line.Split('|'); if (q.Length >= 5 && q[1].Trim().Length > 0) vdisks.Add(q); continue; }
                    if (!line.StartsWith("DISK|")) continue;
                    string[] p = line.Split('|');
                    if (p.Length < 15) continue;
                    DiskInfo d = new DiskInfo();
                    d.Id = p[1]; d.Name = Regex.Replace(p[2].Trim(), @"\s{2,}", " "); d.Media = p[3].Trim(); d.Bus = p[4].Trim(); d.Health = p[5].Trim(); d.Fw = p[7].Trim();
                    if (p.Length > 15) d.Serial = p[15].Trim().Trim('.');
                    long sz; long.TryParse(p[6], out sz); d.Size = sz;
                    d.Temp = D(p[8]); d.TempMax = D(p[9]); d.Wear = D(p[10]); d.Hours = D(p[11]); d.ReadErr = D(p[12]); d.WriteErr = D(p[13]); d.StartStop = D(p[14]);
                    if (p.Length > 19) { d.ReadErrC = D(p[16]); d.ReadErrU = D(p[17]); d.WriteErrC = D(p[18]); d.WriteErrU = D(p[19]); }
                    if (d.Temp <= 0) d.Temp = double.NaN;
                    if (d.TempMax <= 0) d.TempMax = double.NaN;
                    l.Add(d);
                }
                if (l.Count == 0) err = o.Length > 0 && !o.StartsWith("DISK") ? o : "o Windows não informou discos";
                // particoes: letra, rotulo, sistema de arquivos e espaco livre
                foreach (string[] q in parts)
                {
                    DiskInfo d = null; foreach (DiskInfo x in l) if (x.Id == q[1].Trim()) d = x;
                    string[] vd = null;
                    if (d == null) foreach (string[] v in vdisks) if (v[1].Trim() == q[1].Trim()) vd = v;
                    if (d == null && vd == null) continue;
                    DiskInfo.Part pt = new DiskInfo.Part(); pt.Letter = q[2].Trim().Trim('\0'); if (pt.Letter.Length > 1 || (pt.Letter.Length == 1 && !char.IsLetter(pt.Letter[0]))) pt.Letter = "";
                    long ps; long.TryParse(q[3], out ps); pt.Size = ps; pt.Type = q[4].Trim();
                    if (pt.Letter.Length == 0 && !pt.Type.Equals("Recovery", StringComparison.OrdinalIgnoreCase) && !pt.Type.Equals("System", StringComparison.OrdinalIgnoreCase)) continue;
                    if (vd != null && pt.Letter.Length == 0) continue;
                    if (pt.Letter.Length > 0) try { DriveInfo di = new DriveInfo(pt.Letter); if (di.IsReady) { pt.Label = di.VolumeLabel; pt.Fs = di.DriveFormat; pt.Free = di.AvailableFreeSpace; pt.Size = di.TotalSize; } } catch (Exception) { }
                    if (d != null) { d.Parts.Add(pt); continue; }
                    // particao de um Espaco de Armazenamento: aparece em cada disco fisico do conjunto
                    pt.Raid = Lang.Pick("Espaço de Armazenamento", "Storage Space") + " \"" + vd[2].Trim() + "\"" + (vd[3].Trim().Length > 0 ? " (" + vd[3].Trim() + ")" : "") + " — " + Lang.Pick("discos", "disks") + " " + vd[4].Trim().Replace(",", ", ");
                    foreach (string id in vd[4].Split(',')) foreach (DiskInfo x in l) if (x.Id == id.Trim()) x.Parts.Add(Copy(pt));
                }
                // v1.52: RAID do Windows em discos dinamicos (espelhado, distribuido, RAID-5...): o Get-Partition nao mostra a letra.
                // Cada letra que ficou sem disco e procurada pelos discos que formam o volume (IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS)
                try
                {
                    List<string> got = new List<string>();
                    foreach (DiskInfo x in l) foreach (DiskInfo.Part pp in x.Parts) if (pp.Letter.Length > 0) got.Add(pp.Letter.ToUpperInvariant());
                    foreach (DriveInfo di in DriveInfo.GetDrives())
                    {
                        if (di.DriveType != DriveType.Fixed) continue;
                        string L = di.Name.Substring(0, 1).ToUpperInvariant();
                        if (got.Contains(L)) continue;
                        List<int> nums = VolumeDisks(L);
                        if (nums.Count == 0) continue;
                        List<string> ids = new List<string>(); string vdName = "";
                        foreach (int n in nums)
                        {
                            string ns = n.ToString(); bool phys = false;
                            foreach (DiskInfo x in l) if (x.Id == ns) phys = true;
                            if (phys) { if (!ids.Contains(ns)) ids.Add(ns); continue; }
                            foreach (string[] v in vdisks) if (v[1].Trim() == ns) { vdName = v[2].Trim(); foreach (string m in v[4].Split(',')) if (m.Trim().Length > 0 && !ids.Contains(m.Trim())) ids.Add(m.Trim()); }
                        }
                        if (ids.Count == 0) continue;
                        DiskInfo.Part pt = new DiskInfo.Part(); pt.Letter = L; pt.Type = "RAID";
                        try { if (di.IsReady) { pt.Label = di.VolumeLabel; pt.Fs = di.DriveFormat; pt.Free = di.AvailableFreeSpace; pt.Size = di.TotalSize; } } catch (Exception) { }
                        pt.Raid = (vdName.Length > 0 ? Lang.Pick("Espaço de Armazenamento", "Storage Space") + " \"" + vdName + "\"" : Lang.Pick("RAID do Windows", "Windows RAID")) + " — " + Lang.Pick("discos", "disks") + " " + string.Join(", ", ids.ToArray());
                        foreach (string id in ids) foreach (DiskInfo x in l) if (x.Id == id) x.Parts.Add(Copy(pt));
                        got.Add(L);
                    }
                }
                catch (Exception) { }
                foreach (DiskInfo d in l) d.Parts.Sort(delegate(DiskInfo.Part a, DiskInfo.Part b) { return string.Compare(a.Letter.Length == 0 ? "~" : a.Letter, b.Letter.Length == 0 ? "~" : b.Letter, StringComparison.Ordinal); });
                // log de saude NVMe direto do disco (erros de midia, desligamentos inseguros, reserva, dados gravados)
                Stopwatch swn = Stopwatch.StartNew();
                foreach (DiskInfo d in l) if (d.Bus == "NVMe") try { d.ReadNvme(); } catch (Exception) { }
                Diag.Time("Discos — log NVMe", swn.ElapsedMilliseconds);
                // atributos S.M.A.R.T. reais (WMI root\wmi): o 'Healthy' do Windows quase nunca acusa um HDD ruim
                try
                {
                    if (smartTh != null) smartTh.Join(50000);   // v1.59: a leitura do S.M.A.R.T. rodou ao mesmo tempo que a lista de discos
                    string so = smartOut ?? "";
                    foreach (string line in so.Replace("\r", "").Split('\n'))
                    {
                        if (!line.StartsWith("SMART|")) continue;
                        string[] p = line.Split('|'); if (p.Length < 4) continue;
                        DiskInfo d = null; foreach (DiskInfo x in l) if (x.Id == p[1]) d = x;
                        if (d == null) continue;
                        d.Predict = p[2].Equals("True", StringComparison.OrdinalIgnoreCase);
                        foreach (string e in p[3].Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            string[] q = e.Split(':'); if (q.Length < 5) continue;
                            DiskInfo.Attr a = new DiskInfo.Attr(); int iv; long lv;
                            int.TryParse(q[0], out iv); a.Id = iv; int.TryParse(q[1], out iv); a.Val = iv; int.TryParse(q[2], out iv); a.Worst = iv; int.TryParse(q[3], out iv); a.Thr = iv; long.TryParse(q[4], out lv); a.Raw = lv;
                            d.Smart.Add(a);
                        }
                    }
                }
                catch (Exception) { }
                foreach (DiskInfo d in l) d.Finish();
                // RAM Disks (ImDisk / XFast RAM): nao aparecem no Get-PhysicalDisk, entram na lista como discos virtuais
                try
                {
                    foreach (string[] rd in XFastRam.RamDisks())
                    {
                        DiskInfo d = new DiskInfo(); long rsz; long.TryParse(rd[1], out rsz);
                        d.Id = "RAM:" + rd[0] + rd[2]; d.Name = "RAM Disk (ImDisk)"; d.Media = "RAM"; d.Bus = "Virtual"; d.Health = "Healthy"; d.Size = rsz; d.Fw = "-";
                        if (rd[0].Length == 1) { DiskInfo.Part pt = new DiskInfo.Part(); pt.Letter = rd[0]; pt.Size = rsz; try { DriveInfo di = new DriveInfo(rd[0]); if (di.IsReady) { pt.Label = di.VolumeLabel; pt.Fs = di.DriveFormat; pt.Free = di.AvailableFreeSpace; } } catch (Exception) { } d.Parts.Add(pt); }
                        l.Add(d); err = null;
                    }
                }
                catch (Exception) { }
            }
            catch (Exception ex) { err = ex.Message; }
            errOut = err;
            return l;
        }
        public static string Health(DiskInfo d) { return HealthText(d); }

        static DiskInfo.Part Copy(DiskInfo.Part a)
        {
            DiskInfo.Part b = new DiskInfo.Part();
            b.Letter = a.Letter; b.Label = a.Label; b.Fs = a.Fs; b.Type = a.Type; b.Raid = a.Raid; b.Size = a.Size; b.Free = a.Free;
            return b;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr sa, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(IntPtr h, uint code, IntPtr inBuf, int inSize, IntPtr outBuf, int outSize, out int ret, IntPtr ov);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        // discos fisicos (numeros) que formam o volume da letra (IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS)
        static List<int> VolumeDisks(string letter)
        {
            List<int> r = new List<int>();
            IntPtr h = CreateFile(@"\\.\" + letter + ":", 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (h == IntPtr.Zero || h == new IntPtr(-1)) return r;
            int size = 8 + 24 * 32;
            IntPtr b = Marshal.AllocHGlobal(size);
            try
            {
                int ret;
                if (!DeviceIoControl(h, 0x00560000, IntPtr.Zero, 0, b, size, out ret, IntPtr.Zero) || ret < 8) return r;
                int n = Math.Min(Marshal.ReadInt32(b, 0), 32);
                for (int i = 0; i < n; i++) { int dn = Marshal.ReadInt32(b, 8 + i * 24); if (!r.Contains(dn)) r.Add(dn); }
            }
            catch (Exception) { }
            finally { Marshal.FreeHGlobal(b); CloseHandle(h); }
            return r;
        }

        static string HealthText(DiskInfo d)
        {
            if (d.Media == "RAM") return "RAM";
            bool sb, sw; d.Judge(out sb, out sw);
            if (sb || d.Health.Equals("Unhealthy", StringComparison.OrdinalIgnoreCase)) return "Ruim";
            if (sw || d.Health.Equals("Warning", StringComparison.OrdinalIgnoreCase)) return "Atenção";
            if ((d.Health.Length == 0 || d.Health.Equals("Unknown", StringComparison.OrdinalIgnoreCase)) && d.Smart.Count == 0 && d.NvCrit < 0) return "Sem dados";
            return "Boa";
        }
        static Color HealthColor(string h) { return h == "Boa" ? Color.FromArgb(46, 154, 72) : h == "Atenção" ? Color.FromArgb(216, 140, 0) : h == "Ruim" ? Color.FromArgb(192, 57, 43) : h == "RAM" ? Color.FromArgb(47, 111, 214) : Color.FromArgb(138, 138, 138); }
        static string Deg(double t) { return t.ToString("0") + " °C"; }
        // v1.52: alerta de temperatura conforme o tipo (NVMe 70/80 °C, SSD SATA 60/70 °C, HD 50/55 °C)
        static Color TempColor(DiskInfo d, double t, bool tile)
        {
            if (double.IsNaN(t)) return tile ? Color.FromArgb(138, 138, 138) : Color.Empty;
            double w, b; d.TempLimits(out w, out b);
            if (t >= b) return Color.FromArgb(192, 57, 43);
            if (t >= w) return Color.FromArgb(216, 140, 0);
            return tile ? Color.FromArgb(47, 111, 214) : Color.Empty;
        }

        void FillList()
        {
            string keep = cur != null ? cur.Id : null;
            diskBox.SuspendLayout();
            foreach (DiskCard c in cards) { diskBox.Controls.Remove(c); c.Dispose(); }
            cards.Clear();
            int y = 0; int w = diskBox.ClientSize.Width - (disks.Count * 68 > diskBox.Height ? SystemInformation.VerticalScrollBarWidth + 2 : 2);
            cur = null;
            foreach (DiskInfo d in disks)
            {
                DiskCard c = new DiskCard(); c.Disk = d; c.SetBounds(0, y, w, 62); y += 68;
                CardData(c);
                c.Click += delegate { SelectDisk(c.Disk); };
                c.ContextMenuStrip = mDisk;
                diskBox.Controls.Add(c); cards.Add(c);
                if (keep != null && d.Id == keep) cur = d;
            }
            diskBox.ResumeLayout();
            lblDisks.Text = Lang.T("Seus discos") + " (" + disks.Count + ")";
            if (cur == null && disks.Count > 0) cur = disks[0];
            SelectDisk(cur);
        }
        void CardData(DiskCard c)
        {
            DiskInfo d = c.Disk; string h = HealthText(d);
            c.Health = h; c.HCol = HealthColor(h);
            double t = TempOf(d); c.Temp = double.IsNaN(t) ? "" : Deg(t); c.TempCol = TempColor(d, t, false);
            c.LifeV = double.IsNaN(d.Life) || d.Media == "RAM" ? -1 : (int)Math.Round(d.Life);
            c.Note = d.Media == "RAM" ? "some ao reiniciar" : h == "Sem dados" ? "sem S.M.A.R.T." : h != "Boa" && d.Reason.Length > 0 ? d.Reason : "";
            c.Invalidate();
        }
        void SelectDisk(DiskInfo d)
        {
            cur = d;
            foreach (DiskCard c in cards) { bool s = c.Disk == d; if (c.Sel != s) { c.Sel = s; c.Invalidate(); } }
            ShowDetail();
        }

        // sensores do LibreHardwareMonitor para o disco (temperatura ao vivo, vida, dados gravados...)
        List<Sn> Sensors(DiskInfo d)
        {
            List<Sn> r = new List<Sn>(); string n = Util.Norm(d.Name);
            if (n.Length == 0) return r;
            // varios discos do MESMO modelo: o 1o disco fica com o 1o grupo de sensores, o 2o com o 2o... (antes todos pegavam os do primeiro)
            int k = 0; foreach (DiskInfo x in disks) { if (x == d) break; if (Util.Norm(x.Name) == n) k++; }
            List<string> groups = new List<string>();
            foreach (Sn s in SensorHub.PcSensors)
                if (s.Group.StartsWith("Armazenamento") && (Util.Norm(s.Group).Contains(n) || n.Contains(Util.Norm(s.Group.Substring(Math.Min(s.Group.Length, 24))))) && !groups.Contains(s.Group)) groups.Add(s.Group);
            if (groups.Count == 0) return r;
            if (k >= groups.Count) return r;
            string g = groups[k];
            foreach (Sn s in SensorHub.PcSensors) if (s.Group == g) r.Add(s);
            return r;
        }
        double TempOf(DiskInfo d)
        {
            foreach (Sn s in Sensors(d)) if (s.Type == "Temperature" && s.IsRealTemp && s.Last.HasValue) return s.Last.Value;
            return d.Temp;
        }
        long WrittenOf(DiskInfo d, out long read)
        {
            read = -1;
            if (d.NvWritten >= 0) { read = d.NvRead * 512000L; return d.NvWritten * 512000L; }
            long w = -1;
            foreach (Sn s in Sensors(d))
            {
                if (s.Type != "Data" || !s.Last.HasValue) continue;
                string n = s.Name.ToLower();
                if (n.Contains("written")) w = (long)(s.Last.Value * 1073741824.0);
                else if (n.Contains("read")) read = (long)(s.Last.Value * 1073741824.0);
            }
            return w;
        }

        void ShowDetail()
        {
            lvA.Items.Clear(); allRows.Clear();
            foreach (Control c in partBox.Controls) c.Dispose();
            partBox.Controls.Clear();
            if (cur == null)
            {
                pill.Text = "-"; pill.Fill = HealthColor("Sem dados"); lblModel.Text = Lang.T("Nenhum disco"); lblSub.Text = "";
                stLife.Set("-", "", -1, Color.Gray); stTemp.Set("-", "", -1, Color.Gray); stHours.Set("-", "", -1, Color.Gray); stWritten.Set("-", "", -1, Color.Gray);
                note.Kind = 3; note.Text = Lang.T("Selecione um disco na lista."); gPart.Height = 44; Relayout(); return;
            }
            DiskInfo d = cur; string h = HealthText(d);
            pill.Text = h; pill.Fill = HealthColor(h); pill.Width = TextRenderer.MeasureText(Lang.T(h), pill.Font).Width + 22; pill.Invalidate();
            lblModel.Left = pill.Right + 8; lblSub.Left = lblModel.Left; lblSub.Width = 676 - lblSub.Left;
            lblModel.Text = d.Name;
            lblSub.Text = d.Kind.Trim() + (d.Fw.Length > 0 && d.Fw != "-" ? " · " + Lang.Pick("firmware", "firmware") + " " + d.Fw : "") + " · " + DiskInfo.Cap(d.Size) + (d.Size >= 1000000000L ? " (" + (d.Size / 1073741824L) + " GiB)" : "");
            // quadros
            if (d.Media == "RAM") stLife.Set(Lang.T("n/a"), Lang.T("disco na memória RAM"), -1, Color.FromArgb(47, 111, 214));
            else if (double.IsNaN(d.Life)) stLife.Set("—", Lang.T(d.Media == "HDD" ? "não se aplica a HD" : "indisponível"), -1, Color.FromArgb(138, 138, 138));
            else { int lv = (int)Math.Round(d.Life); stLife.Set(lv + "%", "", lv, lv < 10 ? Color.FromArgb(192, 57, 43) : lv < 30 ? Color.FromArgb(216, 140, 0) : Color.FromArgb(46, 154, 72)); }
            LiveTemp();
            if (double.IsNaN(d.Hours)) stHours.Set("—", double.IsNaN(d.Cycles) ? "" : d.Cycles.ToString("N0") + " " + Lang.Pick("ciclos", "cycles"), -1, Color.FromArgb(138, 138, 138));
            else stHours.Set(d.Hours.ToString("N0") + " h", "~" + (d.Hours / 24).ToString("N0") + " " + Lang.Pick("dias", "days"), -1, Color.FromArgb(138, 138, 138));
            long rd, wr = WrittenOf(d, out rd);
            if (wr >= 0) stWritten.Set(DiskInfo.Bin(wr), rd >= 0 ? Lang.Pick("lidos:", "read:") + " " + DiskInfo.Bin(rd) : "", -1, Color.FromArgb(176, 122, 0));
            else stWritten.Set("—", Lang.T("não informado"), -1, Color.FromArgb(176, 122, 0));
            // aviso
            string adv; int nk;
            if (h == "Ruim") { adv = "ATENÇÃO: o disco indica falha iminente ou pouca vida útil" + (d.Reason.Length > 0 ? " (" + d.Reason + ")" : "") + ". Faça backup AGORA e planeje a troca."; nk = 2; }
            else if (h == "Atenção") { adv = "Há sinais de desgaste ou erros" + (d.Reason.Length > 0 ? " (" + d.Reason + ")" : "") + ". Mantenha backup em dia e acompanhe."; nk = 1; }
            else if (h == "Boa") { adv = d.IsSsd ? "✓ Tudo certo. SSDs perdem vida conforme a quantidade gravada; abaixo de 10% pede atenção." : "✓ Tudo certo. Em HDs, observe erros e temperatura (ideal abaixo de 50 °C)."; nk = 0; }
            else if (h == "RAM") { adv = "Disco virtual na memória RAM: muito rápido, mas o conteúdo some ao reiniciar."; nk = 3; }
            else { adv = "O Windows não informou S.M.A.R.T. deste disco (comum em discos USB e controladoras RAID)."; nk = 3; }
            note.Kind = nk; note.Text = Lang.T(adv);
            // particoes
            int py = 0;
            foreach (DiskInfo.Part p in d.Parts)
            {
                // v1.52: o texto ja vai traduzido e o rotulo e marcado "nolang" (antes "Disco Local" virava "Local Disk" e depois "Location Disk")
                string nm = p.Letter.Length > 0 ? p.Letter + ": " + (p.Label.Length > 0 ? p.Label : Lang.T("Disco Local")) + (p.Raid.Length > 0 ? " (RAID)" : (p.Fs.Length > 0 ? "  " + p.Fs : ""))
                                                  : Lang.T(p.Type.Equals("Recovery", StringComparison.OrdinalIgnoreCase) ? "Recuperação" : "Sistema (EFI)");
                Label ln = RawLbl(partBox, nm, 0, py + 1, 140, p.Letter.Length > 0 ? Xp.UiBold : Xp.Ui, p.Letter.Length > 0 ? Xp.Text : Xp.Dim);
                DBar b = new DBar(); b.SetBounds(146, py + 3, 130, 12); partBox.Controls.Add(b);
                if (p.Free >= 0 && p.Size > 0) { b.Value = (int)Math.Round(100.0 * (p.Size - p.Free) / p.Size); b.Fill = b.Value >= 90 ? Color.FromArgb(200, 60, 40) : Color.FromArgb(49, 106, 197); }
                else { b.Value = 100; b.Fill = Color.FromArgb(150, 170, 200); }
                string ft = p.Free >= 0 && p.Size > 0 ? DiskInfo.Bin(p.Free) + " " + Lang.T("livres de") + " " + DiskInfo.Bin(p.Size) : DiskInfo.Bin(p.Size) + (p.Letter.Length == 0 ? " " + Lang.T("(sem letra)") : "");
                if (p.Raid.Length > 0) ft += " · " + p.Raid;
                Label lf = RawLbl(partBox, ft, 284, py + 1, partBox.Width - 286, Xp.Ui, p.Letter.Length > 0 ? Xp.Text : Xp.Dim);
                if (p.Raid.Length > 0) { tipP.SetToolTip(ln, p.Raid); tipP.SetToolTip(lf, p.Raid); }
                py += 20;
            }
            if (d.Parts.Count == 0) RawLbl(partBox, d.Media == "RAM" ? "-" : Lang.T("Nenhuma partição com letra."), 0, 1, 300, Xp.Ui, Xp.Dim);
            int rows = Math.Max(1, Math.Min(4, d.Parts.Count));
            partBox.Height = rows * 20; partBox.AutoScroll = d.Parts.Count > 4;
            gPart.Height = 26 + rows * 20 + 4;
            Relayout();
            // atributos
            List<string[]> rows2 = new List<string[]>();
            rows2.Add(new string[] { "Modelo", d.Name, "model" }); rows2.Add(new string[] { "Tipo / interface", d.Kind, "kind" });
            rows2.Add(new string[] { "Capacidade", DiskInfo.Cap(d.Size) + " (" + (d.Size / 1073741824L) + " GiB)", "cap" });
            rows2.Add(new string[] { "Firmware", d.Fw, "fw" }); rows2.Add(new string[] { "Estado informado pelo Windows", d.Health, "win" });
            if (d.Smart.Count == 0 && d.NvCrit < 0) rows2.Add(new string[] { "S.M.A.R.T. detalhado", d.Media == "RAM" ? "não se aplica (disco virtual na memória RAM; some ao reiniciar)" : "não disponível (disco USB/RAID ou NVMe sem acesso ao log)", "" });
            if (!double.IsNaN(d.Wear)) rows2.Add(new string[] { "Desgaste (uso da vida útil)", d.Wear.ToString("0") + "%" + (d.LifeAttr > 0 ? " (" + Lang.Pick("atributo", "attribute") + " " + d.LifeAttr + " / " + d.LifeAttr.ToString("X2") + "h" + (d.LifeRaw ? Lang.Pick(", valor bruto", ", raw value") : "") + ")" : d.NvUsed >= 0 ? " (" + Lang.Pick("% usado do NVMe", "NVMe percentage used") + ")" : ""), "wear" });
            if (d.NvCrit >= 0)
            {
                rows2.Add(new string[] { "Aviso crítico do controlador", d.NvCrit == 0 ? Lang.T("nenhum") : "0x" + d.NvCrit.ToString("X2"), "crit" });
                if (d.NvSpare >= 0) rows2.Add(new string[] { "Reserva disponível (spare)", d.NvSpare + "% (" + Lang.Pick("limite", "threshold") + " " + d.NvSpareThr + "%)", "spare" });
                if (d.NvMediaErr >= 0) rows2.Add(new string[] { "Erros de mídia", d.NvMediaErr.ToString("N0"), "media" });
                if (d.NvErrLog >= 0) rows2.Add(new string[] { "Registros de erro do controlador", d.NvErrLog.ToString("N0"), "errlog" });
                if (d.NvUnsafe >= 0) rows2.Add(new string[] { "Desligamentos inseguros", d.NvUnsafe.ToString("N0"), "unsafe" });
                if (d.NvWritten >= 0) rows2.Add(new string[] { "Dados gravados", DiskInfo.Bin(d.NvWritten * 512000L), "written" });
                if (d.NvRead >= 0) rows2.Add(new string[] { "Dados lidos", DiskInfo.Bin(d.NvRead * 512000L), "read" });
                for (int i = 0; i < d.NvTemps.Length; i++) rows2.Add(new string[] { Lang.T("Temperatura do sensor") + " " + (i + 1), Deg(d.NvTemps[i]), "temp" });
                // v1.52: tempo em temperatura alta, throttling termico, comandos e tempo ocupado
                if (d.NvWarnMin >= 0) rows2.Add(new string[] { "Tempo em temperatura de alerta", d.NvWarnMin.ToString("N0") + " min", "nvwtt" });
                if (d.NvCritMin >= 0) rows2.Add(new string[] { "Tempo em temperatura crítica", d.NvCritMin.ToString("N0") + " min", "nvctt" });
                if (d.NvTmt1 >= 0) rows2.Add(new string[] { "Throttling térmico nível 1 (TMT1)", d.NvTmt1.ToString("N0") + " " + Lang.Pick("vezes", "times") + ", " + d.NvTmt1s.ToString("N0") + " s", "tmt" });
                if (d.NvTmt2 >= 0) rows2.Add(new string[] { "Throttling térmico nível 2 (TMT2)", d.NvTmt2.ToString("N0") + " " + Lang.Pick("vezes", "times") + ", " + d.NvTmt2s.ToString("N0") + " s", "tmt" });
                if (d.NvHostRd >= 0) rows2.Add(new string[] { "Comandos de leitura do host", d.NvHostRd.ToString("N0"), "hcmd" });
                if (d.NvHostWr >= 0) rows2.Add(new string[] { "Comandos de escrita do host", d.NvHostWr.ToString("N0"), "hcmd" });
                if (d.NvBusy >= 0) rows2.Add(new string[] { "Tempo ocupado do controlador", d.NvBusy.ToString("N0") + " min (~" + (d.NvBusy / 60.0).ToString("N0") + " h)", "busy" });
            }
            if (!double.IsNaN(d.Hours)) rows2.Add(new string[] { "Horas ligado", d.Hours.ToString("N0") + " h (~" + (d.Hours / 24).ToString("N0") + " " + Lang.Pick("dias", "days") + ")", "hours" });
            if (!double.IsNaN(d.Cycles)) rows2.Add(new string[] { "Ciclos liga/desliga", d.Cycles.ToString("N0"), "cycles" });
            if (!double.IsNaN(d.StartStop) && d.Media == "HDD" && d.Bus != "NVMe") rows2.Add(new string[] { "Partidas/paradas do motor (start/stop)", d.StartStop.ToString("N0"), "startstop" });
            if (!double.IsNaN(d.TempMax) && d.TempMax > 0) rows2.Add(new string[] { "Temperatura máxima suportada (especificação)", Deg(d.TempMax), "tmax" });
            Func<double, string> nz = delegate(double v) { return double.IsNaN(v) ? "-" : v.ToString("N0"); };
            if (!double.IsNaN(d.ReadErrU) || !double.IsNaN(d.WriteErrU))
            {
                rows2.Add(new string[] { "Erros de leitura não corrigidos", nz(d.ReadErrU), "rerr" }); rows2.Add(new string[] { "Erros de escrita não corrigidos", nz(d.WriteErrU), "werr" });
                if (!double.IsNaN(d.ReadErrC)) rows2.Add(new string[] { "Erros de leitura corrigidos (ECC)", nz(d.ReadErrC), "rerrc" });
                if (!double.IsNaN(d.WriteErrC)) rows2.Add(new string[] { "Erros de escrita corrigidos (ECC)", nz(d.WriteErrC), "werrc" });
            }
            else if (!double.IsNaN(d.ReadErr) || !double.IsNaN(d.WriteErr))
            {
                rows2.Add(new string[] { "Erros de leitura (total)", nz(d.ReadErr), "rerrt" }); rows2.Add(new string[] { "Erros de escrita (total)", nz(d.WriteErr), "werrt" });
            }
            foreach (DiskInfo.Attr a in d.Smart)
            {
                if (a.Id == 194 || a.Id == 190 || a.Id == 9) continue;
                // v1.52: valor bruto completo (48 bits) em decimal e hexadecimal, como o CrystalDiskInfo
                long raw48 = a.Raw & 0xFFFFFFFFFFFFL;
                rows2.Add(new string[] { "S.M.A.R.T. " + a.Id + " (" + a.Id.ToString("X2") + ") - " + DiskInfo.AttrName(a.Id), Lang.Pick("bruto", "raw") + " " + raw48.ToString("N0") + " [" + raw48.ToString("X12") + "]  (" + Lang.Pick("atual", "current") + " " + a.Val + " / " + Lang.Pick("pior", "worst") + " " + a.Worst + (a.Thr > 0 ? " / " + Lang.Pick("limite", "threshold") + " " + a.Thr : "") + ")", a.Id.ToString() });
            }
            foreach (Sn s in Sensors(d))
            {
                float? v = s.Last; if (!v.HasValue) continue;
                string unit = s.Type == "Temperature" ? " °C" : s.Type == "Load" || s.Type == "Level" ? " %" : s.Type == "Data" ? " GB" : s.Type == "Throughput" ? " B/s" : "";
                rows2.Add(new string[] { "Sensor - " + s.Name, v.Value.ToString("0.##") + unit, s.Type == "Temperature" ? "temp" : "" });
            }
            foreach (string[] r in rows2)
            {
                string st = "";
                int id; if (int.TryParse(r[2], out id))
                {
                    DiskInfo.Attr at = null; foreach (DiskInfo.Attr x in d.Smart) if (x.Id == id) at = x;
                    st = "OK";
                    if (at != null)
                    {
                        if (at.Thr > 0 && at.Val > 0 && at.Val <= at.Thr) st = "Ruim";
                        else if ((id == 5 || id == 10 || id == 183 || id == 184 || id == 187 || id == 188 || id == 196 || id == 197 || id == 198 || id == 199) && DiskInfo.RawFor(at) > 0) st = "Atenção";
                    }
                }
                else if (r[2] == "rerr" || r[2] == "werr") st = r[1] == "-" ? "" : r[1] != "0" ? "Atenção" : "OK";
                else if (r[2] == "nvctt") st = d.NvCritMin > 0 ? "Atenção" : "OK";
                else if (r[2] == "crit") st = d.NvCrit > 0 ? "Ruim" : "OK";
                else if (r[2] == "spare") st = d.NvSpareThr > 0 && d.NvSpare < d.NvSpareThr ? "Ruim" : "OK";
                else if (r[2] == "media") st = d.NvMediaErr > 0 ? "Atenção" : "OK";
                else if (r[2] == "win") st = d.Health.Equals("Healthy", StringComparison.OrdinalIgnoreCase) ? "OK" : d.Health.Equals("Unhealthy", StringComparison.OrdinalIgnoreCase) ? "Ruim" : d.Health.Equals("Warning", StringComparison.OrdinalIgnoreCase) ? "Atenção" : "";
                else if (r[2] == "wear") st = d.Wear >= 90 ? "Atenção" : "OK";
                else if (r[2] == "temp") { double tv = D(r[1].Replace("°C", "")), tw, tb; d.TempLimits(out tw, out tb); st = double.IsNaN(tv) ? "" : tv >= tb ? "Ruim" : tv >= tw ? "Atenção" : "OK"; }
                allRows.Add(new string[] { r[0], r[1], st, r[2] });
            }
            FillAttrs();
        }
        // posiciona particoes, titulo dos atributos e a lista conforme a altura das particoes
        void Relayout()
        {
            int y = gPart.Bottom + 8;
            lblAttr.Top = y + 4; txFilter.Top = y;
            lvA.SetBounds(lvA.Left, y + 24, lvA.Width, Math.Max(80, Height - (y + 24)));
        }

        void FillAttrs()
        {
            string f = (txFilter == null ? "" : txFilter.Text).Trim();
            lvA.BeginUpdate(); lvA.Items.Clear();
            int n = 0;
            foreach (string[] r in allRows)
            {
                if (onlyAlerts && r[2] != "Ruim" && r[2] != "Atenção") continue;
                if (f.Length > 0 && Lang.T(r[0]).IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0 && r[1].IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0) continue;
                ListViewItem it = new ListViewItem(new string[] { Lang.T(r[0]), Lang.T(r[1]), r[2].Length > 0 ? "● " + Lang.T(r[2]) : "" });
                it.UseItemStyleForSubItems = false; it.Tag = r[3];
                if (r[2] == "Ruim") { it.ForeColor = Xp.Bad; it.SubItems[2].ForeColor = Xp.Bad; }
                else if (r[2] == "Atenção") { it.ForeColor = Color.FromArgb(214, 140, 0); it.SubItems[2].ForeColor = Color.FromArgb(214, 140, 0); }
                else if (r[2] == "OK") it.SubItems[2].ForeColor = Color.FromArgb(46, 154, 72);
                lvA.Items.Add(it); n++;
            }
            lvA.EndUpdate();
            // v1.52: com filtro ou "so alertas", mostra quantas linhas aparecem de quantas existem ("1 de 22")
            bool filtered = onlyAlerts || f.Length > 0;
            lblAttr.Text = Lang.T(onlyAlerts ? "Alertas" : "Atributos e sensores") + " (" + (filtered ? n + " " + Lang.Pick("de", "of") + " " + allRows.Count : n.ToString()) + ")";
        }

        string Report()
        {
            if (cur == null) return "";
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("BunoTunner - relatório de saúde do disco  (" + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ")");
            sb.AppendLine("Disco: " + cur.Name + "   Saúde geral: " + Lang.T(HealthText(cur)));
            double t = TempOf(cur);
            sb.AppendLine("Vida útil: " + (double.IsNaN(cur.Life) ? "-" : cur.Life.ToString("0") + "%") + "   Temperatura: " + (double.IsNaN(t) ? "-" : Deg(t)));
            if (cur.Parts.Count > 0) { List<string> pl = new List<string>(); foreach (DiskInfo.Part p in cur.Parts) if (p.Letter.Length > 0) pl.Add(p.Letter + ": " + (p.Free >= 0 ? DiskInfo.Bin(p.Free) + " livres de " + DiskInfo.Bin(p.Size) : DiskInfo.Bin(p.Size))); if (pl.Count > 0) sb.AppendLine("Partições: " + string.Join(" · ", pl.ToArray())); }
            sb.AppendLine(note.Text); sb.AppendLine();
            foreach (string[] r in allRows) sb.AppendLine(Lang.T(r[0]) + ": " + Lang.T(r[1]) + (r[2].Length > 0 && r[2] != "OK" ? "   [" + Lang.T(r[2]) + "]" : ""));
            return sb.ToString();
        }
        void CopyReport()
        {
            if (cur == null) { lblMsg.Text = Lang.T("Selecione um disco primeiro."); return; }
            try { Clipboard.SetText(Report()); lblMsg.Text = Lang.T("Relatório copiado para a área de transferência."); } catch (Exception ex) { lblMsg.Text = Lang.T("Não foi possível copiar:") + " " + ex.Message; }
        }
        void SaveReport()
        {
            if (cur == null) { lblMsg.Text = Lang.T("Selecione um disco primeiro."); return; }
            using (SaveFileDialog sd = new SaveFileDialog())
            {
                sd.Filter = Lang.T("Texto (*.txt)|*.txt"); sd.FileName = "saude-disco-" + Regex.Replace(cur.Name, "[^A-Za-z0-9]+", "_") + ".txt";
                if (sd.ShowDialog(FindForm()) != DialogResult.OK) return;
                try { File.WriteAllText(sd.FileName, Report(), Encoding.UTF8); lblMsg.Text = Lang.T("Relatório salvo."); } catch (Exception ex) { lblMsg.Text = Lang.T("Não foi possível salvar:") + " " + ex.Message; }
            }
        }

        void LiveTemp()
        {
            foreach (DiskCard c in cards) { double ct = TempOf(c.Disk); string s = double.IsNaN(ct) ? "" : Deg(ct); Color cc = TempColor(c.Disk, ct, false); if (s != c.Temp || cc != c.TempCol) { c.Temp = s; c.TempCol = cc; c.Invalidate(); } }
            if (cur == null) return;
            double t = TempOf(cur);
            if (double.IsNaN(t)) { stTemp.Set("—", cur.Media == "RAM" ? "" : Lang.T("indisponível"), -1, Color.FromArgb(138, 138, 138)); return; }
            // TemperatureMax do Windows e a temperatura maxima de OPERACAO (especificacao), nao a maior ja registrada
            double tw, tb; cur.TempLimits(out tw, out tb);
            string sub = !double.IsNaN(cur.TempMax) && cur.TempMax > 0 ? Lang.Pick("suporta até", "rated up to") + " " + Deg(cur.TempMax) : Lang.Pick("ideal abaixo de", "ideal below") + " " + Deg(tw);
            stTemp.Set(Deg(t), sub, -1, TempColor(cur, t, true));
        }
    }
}
