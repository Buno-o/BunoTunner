// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Driver PawnIO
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
    //  PawnIO: driver assinado usado pelas versoes novas do LibreHardwareMonitor
    //  (temperatura da CPU, controle de ventoinhas da placa-mãe, leitura SMN/timings).
    // ------------------------------------------------------------------
    static class PawnIo
    {
        public static bool LibUsesPawn()
        {
            try
            {
                foreach (Type t in typeof(LHM.Computer).Assembly.GetTypes())
                    if (t.Name.Equals("PawnIo", StringComparison.OrdinalIgnoreCase) || (t.Namespace != null && t.Namespace.EndsWith("PawnIo", StringComparison.OrdinalIgnoreCase))) return true;
            }
            catch (Exception) { }
            return false;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr sa, uint disp, uint flags, IntPtr tpl);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        public static bool Installed()
        {
            string[] pf = { Environment.GetEnvironmentVariable("ProgramFiles"), Environment.GetEnvironmentVariable("ProgramW6432"), Environment.GetEnvironmentVariable("ProgramFiles(x86)") };
            foreach (string p in pf)
                if (!string.IsNullOrEmpty(p) && File.Exists(Path.Combine(Path.Combine(p, "PawnIO"), "PawnIOLib.dll"))) return true;
            try
            {
                IntPtr h = CreateFileW("\\\\.\\PawnIO", 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                if (h != IntPtr.Zero && h != (IntPtr)(-1)) { CloseHandle(h); return true; }
            }
            catch (Exception) { }
            return false;
        }

        // Baixa e executa o instalador oficial (pede permissao de administrador). Chamado pelo botao do menu Ventoinhas.
        public static void InstallNow(Control owner)
        {
            if (Installed()) { Dlg.Show(owner, "O PawnIO já está instalado.", "BunoTunner", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            if (Dlg.Show(owner, "Baixar e instalar o PawnIO agora?\n\nO instalador oficial (github.com/namazso/PawnIO.Setup) será baixado e pedirá permissão de administrador.", "BunoTunner - PawnIO", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            string exe = Path.Combine(Path.GetTempPath(), "PawnIO_setup.exe");
            owner.Enabled = false;
            Th.ThreadPool.QueueUserWorkItem(delegate
            {
                string err = null; bool done = false;
                try
                {
                    System.Net.ServicePointManager.SecurityProtocol = (System.Net.SecurityProtocolType)3072 | (System.Net.SecurityProtocolType)768;
                    using (System.Net.WebClient wc = new System.Net.WebClient())
                        wc.DownloadFile("https://github.com/namazso/PawnIO.Setup/releases/latest/download/PawnIO_setup.exe", exe);
                    ProcessStartInfo psi = new ProcessStartInfo(exe); psi.UseShellExecute = true; psi.Verb = "runas";
                    using (Process p = Process.Start(psi)) { if (p != null) { p.WaitForExit(); done = true; } }
                }
                catch (Exception ex) { err = ex.Message; }
                try
                {
                    owner.BeginInvoke(new Action(delegate
                    {
                        owner.Enabled = true;
                        if (err != null)
                        {
                            if (Dlg.Show(owner, "Não foi possível instalar automaticamente (" + err + ").\nAbrir o download no navegador?", "BunoTunner", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                                try { Process.Start("https://github.com/namazso/PawnIO.Setup/releases/latest/download/PawnIO_setup.exe"); } catch (Exception) { }
                        }
                        else if (done) Dlg.Show(owner, Installed() ? "PawnIO instalado! Feche e abra o BunoTunner para os sensores, ventoinhas e timings passarem a usar o driver." : "O instalador foi fechado, mas o PawnIO não foi detectado. Tente novamente.", "BunoTunner", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }));
                }
                catch (Exception) { }
            });
        }

        // Chamado em toda inicializacao: se o PawnIO nao estiver instalado, recomenda e leva ao download.
        public static void CheckAtStartup(IWin32Window owner)
        {
            if (Installed()) return;
            DialogResult r = Dlg.Show(owner,
                "Recomendamos a instalação do PawnIO.\n\n" +
                "Por que?\n" +
                "O PawnIO e um driver assinado e de código aberto que o LibreHardwareMonitor (usado pelo BunoTunner) precisa para acessar o hardware. " +
                "Sem ele ficam sem leitura: vários sensores de temperatura da CPU e da placa-mãe, o controle das ventoinhas ligadas a placa-mãe e os timings da memória RAM.\n\n" +
                "Deseja abrir o download oficial agora?\n(Sim = baixa o PawnIO_setup.exe; Não = continuar sem ele. Este aviso aparece a cada abertura enquanto ele não estiver instalado.)",
                "BunoTunner - PawnIO recomendado", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            if (r != DialogResult.Yes) return;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("https://github.com/namazso/PawnIO.Setup/releases/latest/download/PawnIO_setup.exe");
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception)
            {
                try { Process.Start("https://pawnio.eu"); } catch (Exception) { }
            }
            Dlg.Show(owner, "Depois do download, execute o PawnIO_setup.exe (como administrador), conclua a instalação e abra o BunoTunner novamente.", "BunoTunner", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }
}
