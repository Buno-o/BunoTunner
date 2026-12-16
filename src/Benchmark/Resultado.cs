// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  v1.66: janela "Resultado do teste" (abre ao terminar qualquer teste do Benchmark), no estilo dos moldes aprovados
// =====================================================================
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text;
using System.Windows.Forms;

namespace BunoTunner
{
    // dados de um teste que terminou (os textos ja vem no idioma da tela)
    class BenchResult
    {
        public int Kind;                         // 0 GPU, 1 CPU, 2 FPU, 3 RAM, 4 SSD
        public string Name = "", Config = "";
        public int State;                        // 0 completo, 1 interrompido, 2 parado pela temperatura, 3 falhou
        public string Why = "";                  // motivo da falha
        public int ElapsedSec, TargetSec;        // TargetSec 0 = sem tempo fixo
        public bool SemFim;
        public int Passes, PassesDone;           // RAM
        public string RateCap = "", RateVal = "";
        public string Variation; public bool VarWarn;
        public string TempCap = ""; public double TempMax; public bool TempRead, SafeOn, TempHit; public int TempLimit;
        public long CalcErrors; public int FirstErrSec = -1; public bool VerifyErrors;   // RAM/SSD: "erros de verificacao"
        public bool WheaOk; public int WheaCount; public string WheaSummary = "", WheaKinds = ""; public DateTime WheaFirst;
        public List<string[]> Extra = new List<string[]>();   // linhas a mais { rotulo, valor }
        public string SsdDrive; public int SsdMb;

        public bool Red { get { return CalcErrors > 0 || (WheaOk && WheaCount > 0); } }
        // 0 verde, 1 vermelho, 2 cinza (incompleto), 3 laranja (temperatura)
        public int Look { get { if (Red) return 1; if (State == 2) return 3; if (State == 1 || State == 3) return 2; return 0; } }
    }

    // selo redondo: 0 = certo (verde), 1 = X (vermelho), 2 = "!" (cinza/laranja)
    class ResultSeal : Control
    {
        public int Mode; public Color Cor = Color.FromArgb(60, 170, 50);
        public ResultSeal() { SetStyle(ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); BackColor = Color.Transparent; Size = new Size(15, 15); }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 4 || Height < 4) return;
            Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(1, 1, Width - 3, Height - 3);
            using (LinearGradientBrush b = new LinearGradientBrush(r, ControlPaint.Light(Cor), ControlPaint.Dark(Cor, 0.05f), 90f)) g.FillEllipse(b, r);
            using (Pen p = new Pen(Color.White, Width / 10f)) g.DrawEllipse(p, r);
            using (Pen p = new Pen(Color.White, Width / 7f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                float w = Width, h = Height;
                if (Mode == 0) g.DrawLines(p, new PointF[] { new PointF(w * .27f, h * .52f), new PointF(w * .44f, h * .68f), new PointF(w * .74f, h * .33f) });
                else if (Mode == 1) { g.DrawLine(p, w * .32f, h * .32f, w * .68f, h * .68f); g.DrawLine(p, w * .68f, h * .32f, w * .32f, h * .68f); }
                else { g.DrawLine(p, w * .5f, h * .26f, w * .5f, h * .56f); using (SolidBrush wb = new SolidBrush(Color.White)) g.FillEllipse(wb, w * .5f - w / 14f, h * .7f - w / 14f, w / 7f, w / 7f); }
            }
        }
    }

    // faixa colorida do topo (degrade + borda arredondada)
    class ResultBand : Panel
    {
        public Color A, B, Borda;
        public ResultBand() { DoubleBuffered = true; }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 4 || Height < 4) return;
            Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath p = Xp.Round(r, 5))
            {
                using (LinearGradientBrush br = new LinearGradientBrush(r, A, B, 90f)) g.FillPath(br, p);
                using (Pen pen = new Pen(Borda)) g.DrawPath(pen, p);
            }
        }
    }

    class BenchResultForm : XpForm
    {
        static BenchResultForm last;
        public static void ShowIt(IWin32Window owner, BenchResult r)
        {
            try { if (last != null && !last.IsDisposed) last.Close(); } catch (Exception) { }
            last = new BenchResultForm(r);
            last.Show(owner);
        }

        static string P(string pt, string en) { return Lang.Pick(pt, en); }
        public static string Mmss(int s)
        {
            if (s < 0) s = 0;
            if (s >= 3600) return (s / 3600) + ":" + (s / 60 % 60).ToString("00") + ":" + (s % 60).ToString("00");
            return (s / 60).ToString("00") + ":" + (s % 60).ToString("00");
        }
        static readonly Color Green = Color.FromArgb(60, 170, 50), RedC = Color.FromArgb(214, 60, 40), Grey = Color.FromArgb(140, 140, 140), Orange = Color.FromArgb(230, 130, 20);

        string copy;
        StringBuilder cp = new StringBuilder();
        BenchResultForm(BenchResult r)
        {
            Text = Lang.T("Resultado do teste"); Tag = "nolang";
            StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false;
            int look = r.Look;
            Color a1, a2, bd, tc, sc; int sm; string title;
            if (look == 1) { a1 = Color.FromArgb(255, 228, 222); a2 = Color.FromArgb(246, 178, 166); bd = Color.FromArgb(190, 50, 36); tc = Color.FromArgb(140, 20, 10); sc = Color.FromArgb(214, 50, 34); sm = 1; title = Lang.T("Instável: erros encontrados"); }
            else if (look == 2) { a1 = Color.FromArgb(240, 240, 240); a2 = Color.FromArgb(208, 208, 208); bd = Color.FromArgb(128, 128, 128); tc = Color.FromArgb(70, 70, 70); sc = Color.FromArgb(130, 130, 130); sm = 2; title = Lang.T("Teste incompleto"); }
            else if (look == 3) { a1 = Color.FromArgb(255, 238, 214); a2 = Color.FromArgb(250, 200, 140); bd = Color.FromArgb(210, 120, 20); tc = Color.FromArgb(150, 70, 0); sc = Color.FromArgb(230, 120, 20); sm = 2; title = Lang.T("Parado por temperatura"); }
            else { a1 = Color.FromArgb(226, 245, 214); a2 = Color.FromArgb(188, 228, 160); bd = Color.FromArgb(70, 150, 40); tc = Color.FromArgb(24, 96, 16); sc = Color.FromArgb(52, 160, 40); sm = 0; title = Lang.T("Estável: nenhum erro encontrado"); }

            // ---- faixa do topo: selo, titulo e "teste - configuracao - situacao"
            ResultBand fx = new ResultBand(); fx.SetBounds(12, 40, 556, 58); fx.A = a1; fx.B = a2; fx.Borda = bd;
            ResultSeal big = new ResultSeal(); big.Mode = sm; big.Cor = sc; big.Size = new Size(38, 38); big.Location = new Point(12, 10); fx.Controls.Add(big);
            Lbl(fx, title, 60, 8, new Font(Xp.Big.FontFamily, 12.5f, FontStyle.Bold), tc);
            string sit;
            if (r.State == 1) sit = P("interrompido", "stopped early") + (r.TargetSec > 0 ? " (" + Mmss(r.ElapsedSec) + P(" de ", " of ") + Mmss(r.TargetSec) + ")" : "");
            else if (r.State == 2) sit = P("parado pela temperatura", "stopped by temperature");
            else if (r.State == 3) sit = P("falhou", "failed");
            else sit = P("teste completo", "test complete") + (r.TargetSec > 0 && look == 1 ? " (" + Mmss(r.ElapsedSec) + P(" de ", " of ") + Mmss(r.TargetSec) + ")" : "");
            string sub = r.Name + (r.Config.Length > 0 ? "  -  " + r.Config : "") + "  -  " + sit;
            Label ls = Lbl(fx, sub, 60, 34, Xp.Ui, Color.FromArgb(60, 60, 60)); ls.AutoSize = false; ls.SetBounds(60, 34, 488, 16); ls.AutoEllipsis = true;
            Controls.Add(fx);
            cp.AppendLine("BunoTunner " + Xp.Version + " - " + Text);
            cp.AppendLine(title); cp.AppendLine(sub); cp.AppendLine();

            // ---- resumo
            XpGroup g = new XpGroup(); g.Title = Lang.T("Resumo"); g.Tag = "nolang";
            int y = 28; const int xv = 236;
            // duracao
            string dur; int dm = 0;
            if (r.Kind == 3 && r.Passes > 0) dur = Mmss(r.ElapsedSec) + "  (" + r.PassesDone + P(" de ", " of ") + r.Passes + P(" passadas", " passes") + (r.State == 0 ? "" : ", " + P("interrompido", "stopped early")) + ")";
            else if (r.TargetSec > 0) dur = Mmss(r.ElapsedSec) + P(" de ", " of ") + Mmss(r.TargetSec) + "  (" + (r.State == 0 ? P("completo", "complete") : P("interrompido", "stopped early")) + ")";
            else if (r.SemFim) dur = Mmss(r.ElapsedSec) + "  (" + P("sem fim: parado por você", "endless: stopped by you") + ")";
            else dur = Mmss(r.ElapsedSec) + "  (" + (r.State == 0 ? P("completo", "complete") : P("interrompido", "stopped early")) + ")";
            if (r.State != 0) dm = 2;
            y = Linha(g, y, Lang.T("Duração:"), dur, dm, r.State == 2 ? Orange : Grey, xv);
            foreach (string[] ex in r.Extra) y = Linha(g, y, ex[0], ex[1], 0, Green, xv);
            if (r.RateVal.Length > 0) y = Linha(g, y, r.RateCap, r.RateVal, 0, Green, xv);
            if (r.Variation != null) y = Linha(g, y, Lang.T("Variação (estabilidade):"), r.Variation, r.VarWarn ? 2 : 0, Orange, xv);
            // temperatura e o limite de seguranca
            string tv;
            if (!r.TempRead) tv = P("sem leitura", "no reading");
            else if (!r.SafeOn) tv = r.TempMax.ToString("0") + " °C  (" + P("limite de segurança desligado", "safety limit off") + ")";
            else if (r.TempHit) tv = r.TempMax.ToString("0") + " °C  (" + P("limite de segurança de ", "safety limit of ") + r.TempLimit + " °C " + P("atingido: teste parado", "reached: test stopped") + ")";
            else tv = r.TempMax.ToString("0") + " °C  (" + P("limite de segurança de ", "safety limit of ") + r.TempLimit + " °C " + P("não atingido", "not reached") + ")";
            y = Linha(g, y, r.TempCap, tv, !r.TempRead ? 2 : (r.TempHit ? 2 : 0), !r.TempRead ? Grey : Orange, xv);
            // erros
            string ev = r.CalcErrors.ToString() + (r.CalcErrors > 0 && r.FirstErrSec >= 0 ? "  (" + P("o primeiro aos ", "the first at ") + Mmss(r.FirstErrSec) + ")" : "");
            y = Linha(g, y, Lang.T(r.VerifyErrors ? "Erros de verificação:" : "Erros de cálculo:"), ev, r.CalcErrors > 0 ? 1 : 0, RedC, xv);
            if (r.WheaOk)
            {
                string wv = r.WheaCount == 0 ? "0  (" + P("nenhum registrado", "none logged") + ")" : r.WheaSummary + "\n" + P("o primeiro às ", "the first at ") + r.WheaFirst.ToString("HH:mm");
                y = Linha(g, y, Lang.T("Erros de hardware (WHEA):"), wv, r.WheaCount > 0 ? 1 : 0, RedC, xv);
            }
            g.SetBounds(12, 108, 556, y + 6);
            Controls.Add(g);
            int by = 108 + g.Height + 8;

            // ---- explicacao
            string expl = Explain(r);
            if (look == 1)
            {
                XpGroup c = new XpGroup(); c.Title = Lang.T("O que isso significa"); c.Tag = "nolang";
                Label l = Lbl(c, expl, 14, 24, Xp.Ui, Xp.Text); l.AutoSize = false;
                int h = Alto(expl, 528); l.SetBounds(14, 24, 528, h);
                c.SetBounds(12, by, 556, 24 + h + 10);
                Controls.Add(c); by += c.Height + 8;
            }
            else
            {
                Label l = Lbl(this, expl, 14, by + 4, Xp.Ui, Xp.Dim); l.AutoSize = false;
                int h = Alto(expl, 552); l.SetBounds(14, by + 4, 552, h); by += h + 8;
            }
            cp.AppendLine(); cp.AppendLine(expl);
            copy = cp.ToString();

            int nb = 474;
            XpButton bo = UI.Btn(this, Lang.T("OK"), nb, by + 6, 90, delegate { Close(); }); bo.Height = 26; bo.Tag = "nolang";
            XpButton bc = UI.Btn(this, Lang.T("Copiar"), nb - 98, by + 6, 90, delegate { try { Clipboard.SetText(copy); } catch (Exception) { } }); bc.Height = 26; bc.Tag = "nolang";
            if (r.Kind == 4 && r.SsdDrive != null)
            {
                // a tabela no estilo CrystalDiskMark continua disponivel
                string drv = r.SsdDrive; int mb = r.SsdMb; long errs = r.CalcErrors;
                XpButton bt = UI.Btn(this, Lang.T("Tabela do SSD..."), nb - 98 - 128, by + 6, 120, delegate { SsdResultForm.ShowIt(this, drv, mb, errs); }); bt.Height = 26; bt.Tag = "nolang";
            }
            Size = new Size(580, by + 6 + 26 + 14);
            AcceptButton = null;
            KeyPreview = true; KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Enter) Close(); };
        }

        static Label Lbl(Control p, string t, int x, int y, Font f, Color c)
        {
            Label l = UI.Lbl(p, t, x, y, f, c); l.Tag = "nolang"; l.UseMnemonic = false; return l;
        }
        static int Alto(string t, int w) { return Math.Max(16, TextRenderer.MeasureText(t, Xp.Ui, new Size(w, 2000), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 2); }
        // uma linha do resumo: selo + rotulo + valor (o valor pode ocupar mais de uma linha)
        int Linha(Control g, int y, string cap, string val, int mode, Color warn, int xv)
        {
            Lbl(g, cap, 34, y, Xp.UiBold, Xp.Text);
            int h = Alto(val, 556 - xv - 8);
            Label v = Lbl(g, val, xv, y, Xp.Ui, Xp.Text); v.AutoSize = false; v.SetBounds(xv, y, 556 - xv - 8, h);
            ResultSeal s = new ResultSeal(); s.Mode = mode; s.Cor = mode == 0 ? Green : mode == 1 ? RedC : warn; s.Size = new Size(15, 15); s.Location = new Point(12, y - 1); g.Controls.Add(s);
            cp.AppendLine(cap + " " + val.Replace("\n", " "));
            return y + Math.Max(22, h + 6);
        }

        static string Explain(BenchResult r)
        {
            int look = r.Look;
            if (look == 1)
            {
                bool calc = r.CalcErrors > 0, hw = r.WheaOk && r.WheaCount > 0;
                string what, todo;
                if (r.Kind == 3)
                {
                    what = calc ? Lang.T("A memória devolveu valores diferentes dos que foram gravados. Isso indica instabilidade da RAM: frequência ou timings apertados demais (XMP/EXPO), voltagem da memória ou do controlador insuficiente, temperatura alta ou um pente com defeito.")
                                : P("O teste da memória passou, mas o Windows registrou erros de hardware corrigidos durante o teste (" + r.WheaKinds + "). Mesmo corrigidos, eles mostram que o sistema está no limite.", "The memory test passed, but Windows logged corrected hardware errors during the test (" + r.WheaKinds + "). Even when corrected, they show the system is at its limit.");
                    todo = Lang.T("O que fazer: volte o último ajuste da memória (frequência, timings ou voltagem) e rode o teste de novo. Se continuar com erro com tudo no padrão, teste um pente por vez.");
                }
                else if (r.Kind == 4)
                {
                    what = calc ? Lang.T("Dados lidos do disco vieram diferentes dos que foram gravados. Pode ser o cabo ou a porta SATA, a controladora, o disco com defeito ou instabilidade do sistema (overclock do processador ou da memória).")
                                : P("A leitura conferiu, mas o Windows registrou erros de hardware durante o teste (" + r.WheaKinds + ").", "The read-back matched, but Windows logged hardware errors during the test (" + r.WheaKinds + ").");
                    todo = Lang.T("O que fazer: faça backup dos seus arquivos, confira o cabo e a porta e rode o teste de novo. Se o erro continuar sem overclock, o disco pode estar com defeito.");
                }
                else if (r.Kind == 0)
                {
                    what = calc ? Lang.T("A placa de vídeo errou contas que deveriam sempre dar o mesmo resultado. Isso indica instabilidade: overclock do núcleo ou da memória de vídeo alto demais, undervolt agressivo ou temperatura alta.")
                                : P("O Windows registrou erros de hardware durante o teste da placa de vídeo (" + r.WheaKinds + "). Isso costuma ser overclock/undervolt da GPU ou da memória de vídeo no limite, riser/cabo PCIe ou temperatura alta.", "Windows logged hardware errors during the graphics card test (" + r.WheaKinds + "). This is usually a GPU or video memory overclock/undervolt at its limit, a PCIe riser/cable or high temperature.");
                    todo = Lang.T("O que fazer: volte o último ajuste da placa de vídeo (clock do núcleo/memória ou tensão) e rode o teste de novo. Só considere estável quando passar o tempo todo sem nenhum erro.");
                }
                else
                {
                    if (calc && hw) what = Lang.T("O processador errou contas que deveriam sempre dar o mesmo resultado, e o Windows registrou erros de hardware no mesmo período. Isso indica instabilidade: overclock alto demais, undervolt agressivo, voltagem insuficiente ou temperatura alta.");
                    else if (calc) what = Lang.T("O processador errou contas que deveriam sempre dar o mesmo resultado. Isso indica instabilidade: overclock alto demais, undervolt agressivo, voltagem insuficiente ou temperatura alta.");
                    else what = P("O cálculo passou, mas o Windows registrou erros de hardware corrigidos durante o teste (" + r.WheaKinds + "). Mesmo corrigidos, eles mostram instabilidade: overclock alto demais, undervolt agressivo ou voltagem insuficiente.", "The calculation passed, but Windows logged corrected hardware errors during the test (" + r.WheaKinds + "). Even when corrected, they show instability: overclock too high, aggressive undervolt or not enough voltage.");
                    todo = Lang.T("O que fazer: volte o último ajuste que você fez (frequência ou voltagem) e rode o teste de novo. Só considere o sistema estável quando passar o tempo todo sem nenhum erro.");
                }
                return what + "\n\n" + todo;
            }
            if (look == 3)
                return P("O teste parou porque a temperatura chegou a " + r.TempMax.ToString("0") + " °C (limite de " + r.TempLimit + " °C). Melhore a refrigeração (ventoinhas, pasta térmica, fluxo de ar do gabinete) ou reduza o overclock/tensão antes de testar de novo.",
                    "The test stopped because the temperature reached " + r.TempMax.ToString("0") + " °C (limit of " + r.TempLimit + " °C). Improve cooling (fans, thermal paste, case airflow) or lower the overclock/voltage before testing again.");
            if (look == 2)
                return Lang.T("O teste foi parado antes do fim, então não dá para dizer se o sistema está estável. Rode de novo até o fim.") + (r.Why.Length > 0 ? "\n" + P("Motivo: ", "Reason: ") + r.Why : "");
            if (r.Kind == 3) return Lang.T("Teste concluído sem erros: a memória ficou estável nesta configuração. Para ter mais confiança, repita com mais passadas (4 ou Sem fim).");
            if (r.Kind == 1) return Lang.T("Render concluído sem erros. Para testar a estabilidade por mais tempo, use o teste de FPU com 30 min ou 1 hora.");
            if (r.Kind == 4) return Lang.T("Teste concluído sem erros: tudo o que foi gravado no disco foi lido de volta igual.");
            return Lang.T("Teste concluído sem erros: o sistema ficou estável nesta configuração. Para ter mais confiança, repita com duração maior (30 min ou 1 hora).");
        }
    }
}
