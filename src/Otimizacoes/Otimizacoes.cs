// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Pagina de otimizacoes do Windows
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
    class OptPage : Panel
    {
        // cada otimizacao e uma linha padrao: titulo, descricao, botao principal (e opcional de desfazer) e o resultado
        int top;
        Panel box = new Panel();
        // v1.71: altura de um texto quebrado em varias linhas (a descricao tinha 2 linhas fixas e o resultado 1: o resto era cortado, inclusive o
        // aviso do BitLocker "have the recovery key at hand")
        readonly ToolTip tipO = new ToolTip();
        static int Alt(string t, int w, int min) { return Math.Max(min, TextRenderer.MeasureText(string.IsNullOrEmpty(t) ? "X" : t, Xp.Ui, new Size(w, 4000), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 2); }
        // o texto do resultado mudou: o bloco cresce/encolhe e os de baixo acompanham
        void StFit(XpGroup g, Label st)
        {
            tipO.SetToolTip(st, st.Text);
            int d = Alt(st.Text, st.Width, 18) - st.Height;
            if (d == 0 || g.Parent == null) return;
            box.SuspendLayout();
            foreach (Control c in box.Controls) if (c != g && c.Top > g.Top) c.Top += d;
            st.Height += d; g.Height += d;
            box.ResumeLayout(true);
        }

        public OptPage()
        {
            Dock = DockStyle.Fill;
            box.Dock = DockStyle.Fill; box.AutoScroll = true; Controls.Add(box);
            AddDrivers();
            AddAll();
            Section("Cleanup and maintenance", "Frees disk space.", false);
            Add("Clean temporary files", "Deletes C:\\Windows\\Temp, Prefetch and the user %temp% folder (files in use are skipped) and, if you want, empties the Recycle Bin. No personal documents are touched.",
                "Clean", delegate
                {
                    bool bin = false;
                    try { Invoke(new Action(delegate { bin = MessageBox.Show(FindForm(), "Empty the recycle bin?", "Clean temporary files", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes; })); } catch (Exception) { }
                    return Clean(bin);
                }, null, null, null, null);
            Add("Hibernation", "Turns hibernation on or off (powercfg /hibernate). When off, deletes hiberfil.sys (frees several GB) and also disables Fast Startup.",
                "Disable", delegate { return Pc("off", "Hibernation DISABLED (hiberfil.sys removed)."); },
                "Enable", delegate { return Pc("on", "Hibernation ENABLED."); },
                delegate { object v = Get(true, @"SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled"); return v != null && Convert.ToInt32(v) == 0 ? "Status: DISABLED" : "Status: enabled"; }, null);
            Section("Gaming performance", "Tweaks that can improve FPS, stutter and mouse response.", false);
            Add("Ultimate Performance power plan", "Creates the \"Ultimate Performance\" plan (powercfg -duplicatescheme) and activates it right away (powercfg -setactive). Keeps the CPU/GPU without power saving; on a laptop it uses more battery. Undo goes back to the Balanced plan and removes the created one.",
                "Create and activate", delegate { return UltPlan(true); },
                "Undo", delegate { return UltPlan(false); },
                delegate { int c; string o = Proc.Run("powercfg.exe", "/getactivescheme", 20000, out c); string own = Settings.Get("ult.guid", ""); return IsUlt(o) || (own.Length > 0 && o.IndexOf(own, StringComparison.OrdinalIgnoreCase) >= 0) ? "Status: Ultimate Performance ACTIVE" : "Status: another plan active"; }, null);
            Add("Mouse acceleration (Enhance pointer precision)", "When off, the pointer always moves the same distance for the same hand movement (recommended for games). Applies instantly, no reboot.",
                "Disable", delegate { return Mouse(false); },
                "Enable", delegate { return Mouse(true); },
                delegate { using (RegistryKey k = Root(false).OpenSubKey(@"Control Panel\Mouse")) { object v = k == null ? null : k.GetValue("MouseSpeed"); return v != null && v.ToString() != "0" ? "Status: ENABLED" : "Status: disabled"; } }, null);
            Add("Disable MPO (Multiplane Overlay)", "Sets OverlayTestMode=5 in DWM. Helps with stutter, flickering and black screens on some monitors/NVIDIA and AMD cards. Reboot to apply.",
                "Disable MPO", delegate { Sub(true, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode", 5); return "MPO disabled. Restart the PC."; },
                "Re-enable", delegate { Del(true, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode"); return "MPO restored to default. Restart the PC."; },
                delegate { object v = Get(true, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode"); return v != null && Convert.ToInt32(v) == 5 ? "Status: MPO DISABLED" : "Status: MPO default (active)"; }, null);
            Add("Disable memory compression", "Runs Disable-MMAgent -mc: Windows stops compressing RAM (slightly less CPU, slightly more RAM used). Takes effect after a reboot.",
                "Disable", delegate { return Ps("Disable-MMAgent -mc", "Memory compression disabled. Restart Windows for it to take effect."); },
                "Re-enable", delegate { return Ps("Enable-MMAgent -mc", "Memory compression re-enabled. Restart Windows for it to take effect."); },
                delegate { int c; string o = Proc.Run("powershell.exe", "-NoProfile -NonInteractive -Command \"(Get-MMAgent).MemoryCompression\"", 20000, out c); return o.Trim() == "True" ? "Status: compression ENABLED" : o.Trim() == "False" ? "Status: compression DISABLED" : ""; }, null);
            Add("DLSS overlay (on-screen indicator)", "Shows an indicator in the game corner when DLSS is in use (NVIDIA RTX only). Applies next time the game starts.",
                "Enable", delegate { Sub(true, @"SOFTWARE\NVIDIA Corporation\Global\NGXCore", "ShowDlssIndicator", 0x400); return "DLSS overlay enabled."; },
                "Disable", delegate { Sub(true, @"SOFTWARE\NVIDIA Corporation\Global\NGXCore", "ShowDlssIndicator", 0); return "DLSS overlay disabled."; },
                delegate { object v = Get(true, @"SOFTWARE\NVIDIA Corporation\Global\NGXCore", "ShowDlssIndicator"); return v != null && Convert.ToInt32(v) == 0x400 ? "Status: overlay ACTIVE" : "Status: overlay off"; }, null);
            const string HvKey = @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity";
            Add("Core isolation (Memory integrity)", "Windows security feature (HVCI) that isolates the system core using virtualization. Disabling may give more FPS in games and allow old drivers, but lowers protection. Reboot required.",
                "Disable", delegate { Sub(true, HvKey, "Enabled", 0); return "Core isolation DISABLED. Restart the PC."; },
                "Enable", delegate { Sub(true, HvKey, "Enabled", 1); return "Core isolation ENABLED. Restart the PC."; },
                delegate { object v = Get(true, HvKey, "Enabled"); return v != null && Convert.ToInt32(v) == 1 ? "Status: ENABLED" : "Status: disabled"; },
                "Disabling Core isolation reduces protection against malware that attacks the Windows kernel. Disable anyway?");
            // VBS completo: hypervisor do Windows + Device Guard (VBS, HVCI, pilhas de sombra do kernel, Credential Guard) + protecoes do LSA
            const string DgKey = @"SYSTEM\CurrentControlSet\Control\DeviceGuard", LsaKey = @"SYSTEM\CurrentControlSet\Control\Lsa";
            string[][] vbsVals = {
                new string[] { DgKey, "EnableVirtualizationBasedSecurity" }, new string[] { DgKey, "RequirePlatformSecurityFeatures" },
                new string[] { DgKey + @"\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled" }, new string[] { DgKey + @"\Scenarios\KernelShadowStacks", "Enabled" },
                new string[] { DgKey + @"\Scenarios\CredentialGuard", "Enabled" },
                new string[] { LsaKey, "LsaCfgFlags" }, new string[] { LsaKey, "RunAsPPL" }, new string[] { LsaKey, "RunAsPPLBoot" } };
            Func<string, string> bcd = delegate(string args)
            {
                string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.Is64BitProcess || !Environment.Is64BitOperatingSystem ? "System32" : "Sysnative", "bcdedit.exe");
                int c; string o = Proc.Run(exe, args, 20000, out c); return c == 0 ? null : o.Trim();
            };
            // hypervisorlaunchtype atual ("" = nao definido)
            Func<string> hvNow = delegate
            {
                string hv = "";
                try
                {
                    int c; string o = Proc.Run(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.Is64BitProcess || !Environment.Is64BitOperatingSystem ? "System32" : "Sysnative", "bcdedit.exe"), "/enum {current}", 20000, out c);
                    foreach (string ln in o.Split('\n')) if (ln.TrimStart().StartsWith("hypervisorlaunchtype", StringComparison.OrdinalIgnoreCase)) hv = ln.Trim().Substring(20).Trim();
                }
                catch (Exception) { }
                return hv;
            };
            // BitLocker ligado no disco do Windows: mudar o BCD pode pedir a chave de recuperacao no proximo boot.
            // Suspende a protecao por 1 reinicializacao (ela volta sozinha depois). Devolve o aviso para a mensagem final.
            Func<string> bitlockerPause = delegate
            {
                try
                {
                    string sys = Path.GetPathRoot(Environment.SystemDirectory).TrimEnd('\\');
                    bool on = false;
                    using (ManagementObjectSearcher q = new ManagementObjectSearcher(@"root\CIMV2\Security\MicrosoftVolumeEncryption", "SELECT ProtectionStatus FROM Win32_EncryptableVolume WHERE DriveLetter='" + sys + "'"))
                        foreach (ManagementObject mo in Wmi.Each(q)) using (mo) { object ps = mo["ProtectionStatus"]; if (ps != null && Convert.ToInt32(ps) == 1) on = true; }
                    if (!on) return "";
                    string mbde = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.Is64BitProcess || !Environment.Is64BitOperatingSystem ? "System32" : "Sysnative", "manage-bde.exe");
                    int c; Proc.Run(mbde, "-protectors -disable " + sys + " -RebootCount 1", 30000, out c);
                    return c == 0 ? " BitLocker was suspended only until the next restart (it comes back by itself) so Windows does not ask for the recovery key."
                                  : " WARNING: BitLocker is on and could not be suspended; have the recovery key at hand before restarting.";
                }
                catch (Exception) { return ""; }
            };
            Add("Disable VBS and the Windows hypervisor (Device Guard / LSA)", "Turns off the Windows hypervisor (bcdedit hypervisorlaunchtype off) and sets VBS, Memory integrity (HVCI), kernel shadow stacks, Credential Guard and LSA protection (RunAsPPL) to zero. It may give more FPS and less latency. These stop working: WSL 2, Hyper-V, Docker, Windows Sandbox and emulators that use the hypervisor. Restart the PC.",
                "Disable", delegate
                {
                    // guarda os valores de ANTES (uma vez) para o botao de desfazer voltar exatamente a eles
                    if (Settings.Get("vbs.backup", "").Length == 0)
                    {
                        List<string> bk = new List<string>();
                        foreach (string[] v in vbsVals) { object o = null; try { o = Get(true, v[0], v[1]); } catch (Exception) { } bk.Add(o == null ? "-" : Convert.ToInt32(o).ToString()); }
                        bk.Add("hv=" + hvNow());
                        Settings.Set("vbs.backup", string.Join(";", bk.ToArray()));
                    }
                    string bl = bitlockerPause();
                    string e = bcd("/set hypervisorlaunchtype off");
                    foreach (string[] v in vbsVals) Sub(true, v[0], v[1], 0);
                    return (e == null ? "VBS, hypervisor and LSA protections DISABLED. Restart the PC." : "Finished with warnings: registry written, but bcdedit failed (" + e + "). Restart the PC.") + bl;
                },
                "Undo", delegate
                {
                    string[] bk = Settings.Get("vbs.backup", "").Split(';');
                    bool have = bk.Length == vbsVals.Length + 1;
                    string hvOld = have && bk[vbsVals.Length].StartsWith("hv=") ? bk[vbsVals.Length].Substring(3) : "";
                    string bl = bitlockerPause();
                    string e = hvOld.Length > 0 ? bcd("/set hypervisorlaunchtype " + hvOld) : have ? bcd("/deletevalue hypervisorlaunchtype") : bcd("/set hypervisorlaunchtype auto");
                    for (int i = 0; i < vbsVals.Length; i++)
                    {
                        int val;
                        if (have && int.TryParse(bk[i], out val)) Sub(true, vbsVals[i][0], vbsVals[i][1], val);
                        else Del(true, vbsVals[i][0], vbsVals[i][1]);
                    }
                    Settings.Set("vbs.backup", "");
                    string m = have ? "VBS, hypervisor and LSA are back to the values they had before disabling. Restart the PC." : "There was no copy of the previous values: hypervisor set to automatic and VBS/LSA values removed (Windows default). Restart the PC.";
                    return (e == null ? m : "Finished with warnings: registry restored, but bcdedit failed (" + e + "). Restart the PC.") + bl;
                },
                delegate
                {
                    int z = 0; foreach (string[] v in vbsVals) { object o = Get(true, v[0], v[1]); if (o != null && Convert.ToInt32(o) == 0) z++; }
                    string hv = "";
                    try
                    {
                        int c; string o = Proc.Run(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.Is64BitProcess || !Environment.Is64BitOperatingSystem ? "System32" : "Sysnative", "bcdedit.exe"), "/enum {current}", 20000, out c);
                        foreach (string ln in o.Split('\n')) if (ln.TrimStart().StartsWith("hypervisorlaunchtype", StringComparison.OrdinalIgnoreCase)) hv = ln.Trim().Substring(20).Trim();
                    }
                    catch (Exception) { }
                    string hvs = hv.Length == 0 ? "hypervisor: default" : "hypervisor: " + hv;
                    return z == vbsVals.Length && hv.Equals("Off", StringComparison.OrdinalIgnoreCase) ? "Status: DISABLED (" + hvs + ")" : "Status: " + (z == 0 ? "Windows default" : "partial (" + z + "/" + vbsVals.Length + " values at 0)") + " - " + hvs;
                },
                "Disabling VBS and the hypervisor reduces the security of Windows (Credential Guard, Memory integrity and LSA protection are turned off) and stops WSL 2, Hyper-V, Docker and Windows Sandbox from working.\n\nDisable anyway?");
            const string MmKey = @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management";
            Add("Windows mitigations (Spectre / Meltdown)", "Disables speculative-execution mitigations (FeatureSettingsOverride=3) for performance. LOWERS PC SECURITY; use only on a gaming machine without sensitive data. Reboot required.",
                "Disable", delegate { Sub(true, MmKey, "FeatureSettingsOverride", 3); Sub(true, MmKey, "FeatureSettingsOverrideMask", 3); return "Mitigations DISABLED. Restart the PC."; },
                "Windows default", delegate { Del(true, MmKey, "FeatureSettingsOverride"); Del(true, MmKey, "FeatureSettingsOverrideMask"); Del(true, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Virtualization", "MinVmVersionForCpuBasedMitigations"); return "Mitigations restored to the Windows default. Restart the PC."; },
                delegate { object v = Get(true, MmKey, "FeatureSettingsOverride"); return v != null ? "Status: custom (FeatureSettingsOverride=" + v + ")" : "Status: Windows default (mitigations active)"; },
                "WARNING: disabling Spectre/Meltdown mitigations makes the PC more vulnerable to attacks that read memory (for example, malicious code in the browser). The performance gain is usually small on recent CPUs.\n\nDisable anyway?");
            Section("Windows interface", "System look and behavior.", false);
            const string ClickKey = @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}";
            Add("Windows 10 right-click menu", "On Windows 11, brings back the full classic Windows 10 right-click menu (no \"Show more options\"). Takes effect after restarting Explorer or signing out.",
                "Enable", delegate { using (RegistryKey k = Root(false).CreateSubKey(ClickKey + "\\InprocServer32")) { k.SetValue("", ""); } return "Classic menu enabled. Restart Explorer or sign out."; },
                "Undo", delegate { Root(false).DeleteSubKeyTree(ClickKey, false); return "Windows 11 default menu restored. Restart Explorer or sign out."; },
                delegate { using (RegistryKey k = Root(false).OpenSubKey(ClickKey + "\\InprocServer32")) return k != null ? "Status: classic menu ACTIVE" : "Status: Windows 11 default menu"; }, null);
            const string FmKey = @"SYSTEM\CurrentControlSet\Policies\Microsoft\FeatureManagement\Overrides";
            string[] fmIds = { "735209102", "1853569164", "156965516" };
            Add("Hidden Windows 11 features (FeatureManagement)", "Writes 3 values (735209102, 1853569164 and 156965516 = 1) to HKLM\\SYSTEM\\CurrentControlSet\\Policies\\Microsoft\\FeatureManagement\\Overrides, enabling hidden features of Windows 11. You may need to restart the PC.",
                "Enable", delegate { foreach (string id in fmIds) Sub(true, FmKey, id, 1); return "Keys written. Restart the PC to apply."; },
                "Undo", delegate { foreach (string id in fmIds) Del(true, FmKey, id); return "Keys removed. Restart the PC to apply."; },
                delegate { int n = 0; foreach (string id in fmIds) { object v = Get(true, FmKey, id); if (v != null && v.ToString() == "1") n++; } return n == fmIds.Length ? "Status: ENABLED" : (n == 0 ? "Status: disabled" : "Status: partial (" + n + "/3)"); }, null);
            AddPrivacy();
        }


        // ---------- Privacidade e telemetria: ajustes declarativos (registro + servicos + comandos) ----------
        class R
        {
            public bool M; public string Path, Name; public object Val, Orig;   // Val/Orig null = remover o valor
            public R(bool m, string p, string n, object v, object o) { M = m; Path = p; Name = n; Val = v; Orig = o; }
        }
        class Tw
        {
            public string Title, Desc; public R[] Regs = new R[0]; public string[][] Svcs = new string[0][];   // servico: {nome, iniciar ao aplicar, iniciar ao desfazer}
            public Func<bool, string> Extra; public Label St;
        }
        readonly List<Tw> tws = new List<Tw>();
        class Itm { public string Title; public Func<string> Run, Undo; public Label St; }
        readonly List<Itm> itms = new List<Itm>();

        static void SetR(R r, bool apply)
        {
            object v = apply ? r.Val : r.Orig;
            if (v == null) { Del(r.M, r.Path, r.Name); return; }
            using (RegistryKey k = Root(r.M).CreateSubKey(r.Path)) k.SetValue(r.Name, v, v is int ? RegistryValueKind.DWord : RegistryValueKind.String);
        }

        static string TwState(Tw t)
        {
            if (t.Regs.Length == 0) return "";
            // v1.71: um valor que o ajuste REMOVE ja falta num Windows sem mexer: sozinho nao conta (dizia "partially applied" no padrao e depois do Undo)
            int on = 0, set = 0;
            foreach (R r in t.Regs)
            {
                object cur = Get(r.M, r.Path, r.Name);
                if (r.Val == null) { if (cur == null) on++; }
                else if (cur != null && cur.ToString() == r.Val.ToString()) { on++; set++; }
            }
            if (set == 0) on = 0;
            return on == t.Regs.Length ? "Status: APPLIED" : on == 0 ? "Status: Windows default" : "Status: partially applied";
        }

        static string RunTw(Tw t, bool apply)
        {
            List<string> bad = new List<string>();
            foreach (R r in t.Regs) { try { SetR(r, apply); } catch (Exception ex) { bad.Add(r.Name + ": " + ex.Message); } }
            foreach (string[] sv in t.Svcs)
            {
                try
                {
                    int c; Proc.Run("sc.exe", "config " + sv[0] + " start= " + (apply ? sv[1] : sv[2]), 20000, out c);
                    if (c != 0 && c != 1060) bad.Add("service " + sv[0] + " (code " + c + ")");
                    if (apply) { int c2; Proc.Run("sc.exe", "stop " + sv[0], 20000, out c2); }
                }
                catch (Exception ex) { bad.Add(sv[0] + ": " + ex.Message); }
            }
            if (t.Extra != null) { try { string e = t.Extra(apply); if (!string.IsNullOrEmpty(e)) bad.Add(e); } catch (Exception ex) { bad.Add(ex.Message); } }
            string ok = apply ? "Applied." : "Reverted to the Windows default.";
            string st = ""; try { st = TwState(t); } catch (Exception) { }
            return bad.Count == 0 ? ok + (st.Length > 0 ? "  [" + st + "]" : "") : "Finished with warnings (run as administrator): " + string.Join("; ", bad.ToArray());
        }

        static void RestartExplorer()
        {
            int c; Proc.Run("taskkill.exe", "/f /im explorer.exe", 15000, out c);
            System.Threading.Thread.Sleep(2500);   // o Windows reinicia o Explorer sozinho
            Process[] exs = Process.GetProcessesByName("explorer"); int nEx = exs.Length;
            foreach (Process x in exs) x.Dispose();   // v1.58: a lista de processos e liberada
            if (nEx == 0) { try { Proc.Open("explorer.exe"); } catch (Exception) { } }
        }

        void AddTw(Tw t)
        {
            tws.Add(t);
            t.St = Add(t.Title, t.Desc, "Apply", delegate { return RunTw(t, true); }, "Undo", delegate { return RunTw(t, false); },
                t.Regs.Length > 0 ? new Func<string>(delegate { return TwState(t); }) : null, null);
        }

        static R[] Brave()
        {
            const string P = @"SOFTWARE\Policies\BraveSoftware\Brave";
            string[] on = { "BraveRewardsDisabled", "BraveWalletDisabled", "BraveVPNDisabled", "BraveNewsDisabled", "BraveTalkDisabled", "TorDisabled" };
            string[] off = { "BraveAIChatEnabled", "BraveStatsPingEnabled", "BraveP3AEnabled", "UrlKeyedAnonymizedDataCollectionEnabled", "SafeBrowsingExtendedReportingEnabled", "MetricsReportingEnabled" };
            List<R> l = new List<R>();
            foreach (string n in on) l.Add(new R(true, P, n, 1, null));
            foreach (string n in off) l.Add(new R(true, P, n, 0, null));
            return l.ToArray();
        }

        void AddPrivacy()
        {
            Section("Privacy and telemetry", "Cuts Microsoft recommendations, tracking, ads and data collection.", false);
            AddTw(new Tw { Title = "Disable Microsoft recommendations", Desc = "Stops Windows from installing suggested apps on its own and from showing recommendations and tips (DisableWindowsConsumerFeatures and SilentInstalledAppsEnabled).",
                Regs = new R[] {
                    new R(true, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsConsumerFeatures", 1, null),
                    new R(false, @"SOFTWARE\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SilentInstalledAppsEnabled", 0, 1) } });
            AddTw(new Tw { Title = "Disable telemetry", Desc = "Turns off the DiagTrack and WerSvc services, diagnostic data collection, the advertising ID, activity history, automatic sending of Defender samples and PowerShell 7 telemetry.",
                Regs = new R[] {
                    new R(false, @"SOFTWARE\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", 0, null),
                    new R(false, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 0, null),
                    new R(false, @"SOFTWARE\Microsoft\Speech_OneCore\Settings\OnlineSpeechPrivacy", "HasAccepted", 0, null),
                    new R(false, @"SOFTWARE\Microsoft\Input\TIPC", "Enabled", 0, null),
                    new R(false, @"SOFTWARE\Microsoft\InputPersonalization", "RestrictImplicitInkCollection", 1, null),
                    new R(false, @"SOFTWARE\Microsoft\InputPersonalization", "RestrictImplicitTextCollection", 1, null),
                    new R(false, @"SOFTWARE\Microsoft\InputPersonalization\TrainedDataStore", "HarvestContacts", 0, null),
                    new R(false, @"SOFTWARE\Microsoft\Personalization\Settings", "AcceptedPrivacyPolicy", 0, null),
                    new R(true, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection", "AllowTelemetry", 0, null),
                    new R(false, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_TrackProgs", 0, null),
                    new R(true, @"SOFTWARE\Policies\Microsoft\Windows\System", "PublishUserActivities", 0, null),
                    new R(false, @"SOFTWARE\Microsoft\Siuf\Rules", "NumberOfSIUFInPeriod", 0, null),
                    new R(false, @"SOFTWARE\Microsoft\Siuf\Rules", "PeriodInNanoSeconds", null, null) },
                Svcs = new string[][] { new string[] { "diagtrack", "disabled", "auto" }, new string[] { "WerSvc", "disabled", "demand" } },
                Extra = delegate(bool on)
                {
                    // politica do Defender (funciona mesmo com Protecao contra Adulteracao ou outro antivirus; Set-MpPreference falha nesses casos)
                    bool okPol = false;
                    try
                    {
                        using (RegistryKey k = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Policies\Microsoft\Windows Defender\Spynet"))
                        {
                            if (on) { k.SetValue("SubmitSamplesConsent", 2, RegistryValueKind.DWord); k.SetValue("SpynetReporting", 0, RegistryValueKind.DWord); }
                            else { k.DeleteValue("SubmitSamplesConsent", false); k.DeleteValue("SpynetReporting", false); }
                            okPol = true;
                        }
                    }
                    catch (Exception) { }
                    string r = Ps("Set-MpPreference -SubmitSamplesConsent " + (on ? "2" : "1") + " -ErrorAction SilentlyContinue", "");
                    try { Environment.SetEnvironmentVariable("POWERSHELL_TELEMETRY_OPTOUT", on ? "1" : null, EnvironmentVariableTarget.Machine); } catch (Exception) { }
                    return (r.Length > 0 && !okPol) ? "Defender: " + r : null;
                } });
            AddTw(new Tw { Title = "Disable Recall (AI that saves screenshots)", Desc = "DisableAIDataAnalysis=1 (WindowsAI) and AllowRecallEnablement=0 (Recall) policies: they stop the Windows AI from capturing and analyzing what appears on the screen.",
                Regs = new R[] {
                    new R(true, @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", 1, null),
                    new R(true, @"SOFTWARE\Policies\Microsoft\Windows\Recall", "AllowRecallEnablement", 0, null) } });
            AddTw(new Tw { Title = "Disable background apps", Desc = "Stops Microsoft Store apps from running in the background (BackgroundAccessApplications\\GlobalUserDisabled). Some apps stop sending notifications while closed.",
                Regs = new R[] { new R(false, @"SOFTWARE\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", 1, 0) } });
            AddTw(new Tw { Title = "Disable location tracking", Desc = "Denies access to location, turns off the lfsvc service, the location sensor and automatic map updates.",
                Regs = new R[] {
                    new R(true, @"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location", "Value", "Deny", "Allow"),
                    new R(true, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Sensor\Overrides\{BFA794E4-F964-4FDB-90F6-51056BFE4B44}", "SensorPermissionState", 0, 1),
                    new R(true, @"SYSTEM\Maps", "AutoUpdateEnabled", 0, 1) },
                Svcs = new string[][] { new string[] { "lfsvc", "disabled", "demand" } } });
            AddTw(new Tw { Title = "Disable Bing search and suggestions in Start", Desc = "Searching in the Start menu only looks on the PC (no Bing, no web suggestions and no Cortana). Explorer is restarted for this to take effect: the taskbar blinks for a moment.",
                Regs = new R[] {
                    new R(false, @"SOFTWARE\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1, null),
                    new R(false, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Search", "BingSearchEnabled", 0, 1),
                    new R(false, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Search", "CortanaConsent", 0, null) },
                Extra = delegate(bool on) { RestartExplorer(); return null; } });
            AddTw(new Tw { Title = "Disable Microsoft Store recommendations in search", Desc = "Blocks the Microsoft Store's store.db file (icacls /deny) so Start stops suggesting store apps when searching. If the file does not exist yet, open the Store once.",
                Extra = delegate(bool on)
                {
                    string f = Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? "", @"Packages\Microsoft.WindowsStore_8wekyb3d8bbwe\LocalState\store.db");
                    if (!File.Exists(f)) return "store.db not found (open the Microsoft Store once and try again)";
                    // v1.71: desfazer = tirar a regra "Todos" (o /grant antigo deixava controle total para qualquer conta; /remove limpa isso tambem)
                    int c; string o = Proc.Run("icacls.exe", "\"" + f + "\" " + (on ? "/deny *S-1-1-0:F" : "/remove *S-1-1-0"), 20000, out c);
                    return c == 0 ? null : "icacls failed: " + o.Trim();
                } });
            AddTw(new Tw { Title = "Brave - remove extra features", Desc = "Brave policies: turns off Rewards, Wallet, VPN, Leo (AI), News, Talk, Tor, statistics, P3A and metrics reports. Takes effect when Brave is reopened.",
                Regs = Brave() });
        }

        // logo abaixo dos drivers: executa TODOS os ajustes da pagina (inclusive os de seguranca) com 1 clique
        void AddAll()
        {
            top += 12;   // afasta do bloco de Drivers: sao funcoes separadas
            top += 6;
            SecBar vb = new SecBar("Applications", "Install several programs at once.", false); vb.Alt2 = true; vb.SetBounds(0, top, 650, 30);
            box.Controls.Add(vb); top += 38;
            XpGroup g = new XpGroup(); g.Title = "Install applications"; g.SetBounds(12, top, 638, 70); top += 80;
            Label d = UI.Lbl(g, "Pick browsers, tools, games and other programs from a list; BunoTunner downloads and installs all the selected ones by itself.", 12, 24, Xp.Ui, Xp.Dim);
            d.AutoSize = false; d.SetBounds(12, 24, 490, 36);
            XpButton bApps = UI.Btn(g, "Install applications...", 508, 24, 128, delegate { using (AppInstallForm f = new AppInstallForm()) f.ShowDialog(FindForm()); }); bApps.Height = 28;
            box.Controls.Add(g);
        }

        // faixa de categoria: separa os grupos de ajustes (a de seguranca usa a cor de alerta)
        void Section(string title, string sub, bool warn) { Section(title, sub, warn, false); }
        void Section(string title, string sub, bool warn, bool alt)
        {
            top += 6;
            SecBar b = new SecBar(title, sub, warn); b.Alt = alt; b.SetBounds(0, top, 650, 30);
            box.Controls.Add(b); top += 38;
        }

        class SecBar : Control
        {
            string t, sub; bool warn; public bool Alt, Alt2;
            public SecBar(string title, string subtitle, bool w) { t = title; sub = subtitle; warn = w; SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics; Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
                if (Xp.Theme == 0)
                {
                    // Luna: barra no estilo da barra de titulo do XP (azul vivo, brilho no topo, texto branco)
                    using (LinearGradientBrush br = new LinearGradientBrush(r, Alt2 ? Color.FromArgb(176, 112, 226) : Alt ? Color.FromArgb(104, 188, 72) : Color.FromArgb(78, 130, 236), Alt2 ? Color.FromArgb(104, 48, 170) : Alt ? Color.FromArgb(44, 132, 30) : Color.FromArgb(30, 82, 206), 90f)) g.FillRectangle(br, r);
                    using (Pen hl = new Pen(Alt2 ? Color.FromArgb(216, 178, 248) : Alt ? Color.FromArgb(170, 226, 140) : Color.FromArgb(140, 178, 248))) g.DrawLine(hl, 1, 1, Width - 3, 1);
                    using (Pen p = new Pen(Alt2 ? Color.FromArgb(70, 24, 124) : Alt ? Color.FromArgb(18, 92, 12) : Color.FromArgb(0, 48, 152))) g.DrawRectangle(p, r);
                    TextRenderer.DrawText(g, t, Xp.UiBold, new Rectangle(10, 0, 230, Height), Color.White, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                    TextRenderer.DrawText(g, sub, Xp.Ui, new Rectangle(240, 0, Width - 250, Height), Color.FromArgb(222, 234, 255), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                    return;
                }
                Color a = warn ? Xp.Bad : (Alt2 ? Color.FromArgb(140, 84, 190) : Alt ? Color.FromArgb(70, 150, 80) : Xp.PaneTop), bcol = warn ? Color.FromArgb(Math.Max(0, Xp.Bad.R - 60), Math.Max(0, Xp.Bad.G - 30), Math.Max(0, Xp.Bad.B - 30)) : (Alt2 ? Color.FromArgb(88, 44, 136) : Alt ? Color.FromArgb(34, 100, 48) : Xp.PaneBot);
                using (LinearGradientBrush br = new LinearGradientBrush(r, a, bcol, 0f)) g.FillRectangle(br, r);
                using (Pen p = new Pen(Xp.Border)) g.DrawRectangle(p, r);
                Color tc = (warn || Alt || Alt2) ? Color.White : Xp.PaneText;
                TextRenderer.DrawText(g, t, Xp.UiBold, new Rectangle(10, 0, 230, Height), tc, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, sub, Xp.Ui, new Rectangle(240, 0, Width - 250, Height), tc, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
        }

        // primeiro item da lista: atualiza os drivers (Windows Update + site da NVIDIA/AMD)
        void AddDrivers()
        {
            Section("Drivers", "Keep the GPU, chipset and other devices up to date.", false, true);
            XpGroup g = new XpGroup(); g.Title = "Update drivers (all devices, GPU and Chipset)"; g.SetBounds(12, top, 638, 148);
            Label d = UI.Lbl(g, "Scans every device and looks for newer drivers on Windows Update and the Microsoft Catalog and, for the graphics card (NVIDIA / AMD / Intel) and the AMD chipset, directly on the manufacturer's website. Before installing, it creates a restore point and checks the digital signature (and the SHA-256 hash on Windows Update); if anything was altered, nothing is installed. The manufacturer installers are downloaded and opened for you to finish; for Intel, it opens the Intel Driver & Support Assistant.", 12, 22, Xp.Ui, Xp.Dim);
            int dh = Alt(d.Text, 618, 58), dy = dh - 58; d.UseMnemonic = false;   // v1.71: altura pela medida do texto
            d.AutoSize = false; d.SetBounds(12, 22, 624, dh); g.Height += dy;
            XpButton bGo = UI.Btn(g, "Update drivers", 12, 86, 150, null);
            XpButton bScan = UI.Btn(g, "Check only", 170, 86, 120, null);
            bGo.Height = 24; bScan.Height = 24;
            XpProgress pb = new XpProgress(); pb.SetBounds(300, 91, 336, 14); g.Controls.Add(pb);
            XpOption chkWu = UI.Opt(g, "Windows Update (all devices)", 12, 116, 300, false); chkWu.Checked = true;
            XpOption chkVend = UI.Opt(g, "Manufacturer website (GPU and chipset)", 316, 116, 300, false); chkVend.Checked = true;
            // o andamento aparece num popup (aberto ao clicar em "So verificar" ou "Atualizar drivers")
            TextBox log = null;   // um novo TextBox a cada popup (fechar o popup descarta o anterior)
            XpForm pop = null; bool busy = false;
            Action showPop = delegate
            {
                if (pop == null || pop.IsDisposed)
                {
                    log = new TextBox(); log.Multiline = true; log.ReadOnly = true; log.ScrollBars = ScrollBars.Vertical; log.WordWrap = true;
                    log.Font = Xp.Ui; log.BackColor = Xp.EditBg; log.ForeColor = Xp.Text; log.Dock = DockStyle.Fill;
                    pop = new XpForm(); pop.Text = "Update drivers - progress"; pop.TopMost = true; pop.ShowInTaskbar = false;
                    pop.FormClosing += delegate(object so, FormClosingEventArgs fe)
                    {
                        if (busy && fe.CloseReason == CloseReason.UserClosing &&
                            MessageBox.Show(pop, "WARNING: the process has not finished yet.\n\nClosing this window does NOT stop the operation: it continues in the background. Do not turn off or restart the PC and do not close BunoTunner until the end: interrupting a driver installation can leave Windows or the graphics card unstable.\n\nClose the window anyway?", "BunoTunner - Security warning", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                            fe.Cancel = true;
                    }; pop.Size = new Size(660, 440); pop.StartPosition = FormStartPosition.CenterParent;
                    Panel bot = new Panel(); bot.Dock = DockStyle.Bottom; bot.Height = 36; bot.BackColor = Color.Transparent;
                    XpButton bClose = UI.Btn(bot, "Close", 0, 6, 100, delegate { pop.Close(); }); bClose.Anchor = AnchorStyles.Top | AnchorStyles.Right; bClose.Left = 640 - 8 - 100 - 8;
                    pop.Controls.Add(log); pop.Controls.Add(bot); log.BringToFront();
                }
                if (!pop.Visible) pop.Show(FindForm());
                pop.TopMost = true; pop.BringToFront(); pop.Activate();
            };
            Timer anim = new Timer(); anim.Interval = 60; anim.Tick += delegate { pb.Step(); };
            Action<bool> start = delegate(bool install)
            {
                bool wu = chkWu.Checked, vend = chkVend.Checked;
                if (!wu && !vend) { showPop(); log.Text = "Tick at least one source (Windows Update or manufacturer website)."; return; }
                busy = true; bGo.Enabled = false; bScan.Enabled = false; pb.Marquee = true; anim.Start(); showPop(); log.Text = "";
                Action<string> add = delegate(string s) { try { BeginInvoke(new Action(delegate { if (log != null && !log.IsDisposed) log.AppendText(s + "\r\n"); })); } catch (Exception) { } };
                Action finish = delegate
                {
                    try { BeginInvoke(new Action(delegate { busy = false; anim.Stop(); pb.Marquee = false; pb.Value = 0; pb.Invalidate(); bGo.Enabled = true; bScan.Enabled = true; })); } catch (Exception) { }
                };
                Func<string, bool> askVendor = delegate(string msg)
                {
                    bool yes = false;
                    try { Invoke(new Action(delegate { yes = MessageBox.Show(pop != null && !pop.IsDisposed ? (IWin32Window)pop : this, msg, "BunoTunner - Drivers", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes; })); }
                    catch (Exception) { }
                    return yes;
                };
                Action runVendor = delegate
                {
                    if (wu) add("---- Manufacturer website ----");
                    VendorDrivers.Run(install, add, askVendor, finish);
                };
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    if (!wu) { runVendor(); return; }
                    add("---- Windows Update ----");
                    DriverUpdater.Run(install, add,
                        delegate(string lst)
                        {
                            bool yes = false;
                            try
                            {
                                Invoke(new Action(delegate
                                {
                                    yes = MessageBox.Show(pop != null && !pop.IsDisposed ? (IWin32Window)pop : this, "These drivers will be downloaded, verified (signature and SHA-256 hash) and installed:\n\n" + lst +
                                        "\nA restore point will be created first. The screen may blink (graphics driver) and Windows may need a restart.\n\nContinue?",
                                        "BunoTunner - Optimizations", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) == DialogResult.OK;
                                }));
                            }
                            catch (Exception) { }
                            return yes;
                        },
                        delegate(string r)
                        {
                            if (vend) runVendor(); else finish();
                        });
                });
            };
            bGo.Click += delegate { start(true); };
            bScan.Click += delegate { start(false); };
            foreach (Control c in g.Controls) if (c != d) c.Top += dy;
            box.Controls.Add(g);
            top += 158 + dy;
        }

        static RegistryKey Root(bool machine) { return RegistryKey.OpenBaseKey(machine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64); }
        static void Sub(bool machine, string path, string name, int val) { using (RegistryKey k = Root(machine).CreateSubKey(path)) k.SetValue(name, val, RegistryValueKind.DWord); }
        static void Del(bool machine, string path, string name) { using (RegistryKey k = Root(machine).OpenSubKey(path, true)) if (k != null) k.DeleteValue(name, false); }
        static object Get(bool machine, string path, string name) { using (RegistryKey k = Root(machine).OpenSubKey(path)) return k == null ? null : k.GetValue(name); }

        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint param, int[] vparam, uint winIni);

        static string Pc(string onOff, string ok)
        {
            int c; string o = Proc.Run("powercfg.exe", "/hibernate " + onOff, 30000, out c);
            return c == 0 ? ok : "Failed (run as administrator): " + o;
        }

        // MouseSpeed/Threshold = aceleracao do Windows; SPI_SETMOUSE aplica na hora
        static string Mouse(bool on)
        {
            string sp = on ? "1" : "0", t1 = on ? "6" : "0", t2 = on ? "10" : "0";
            using (RegistryKey k = Root(false).CreateSubKey(@"Control Panel\Mouse"))
            {
                k.SetValue("MouseSpeed", sp, RegistryValueKind.String);
                k.SetValue("MouseThreshold1", t1, RegistryValueKind.String);
                k.SetValue("MouseThreshold2", t2, RegistryValueKind.String);
            }
            SystemParametersInfo(0x0004, 0, new int[] { int.Parse(t1), int.Parse(t2), int.Parse(sp) }, 3);
            return on ? "Mouse acceleration ENABLED." : "Mouse acceleration DISABLED.";
        }

        static string Ps(string cmd, string ok)
        {
            int c;
            string o = Proc.Run("powershell.exe", "-NoProfile -NonInteractive -Command \"" + cmd + "\"", 60000, out c);
            return c == 0 ? ok : "Failed (run as administrator): " + o;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct RbInfo { public int cbSize; public long Size; public long Items; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBin(string root, ref RbInfo info);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBin(IntPtr hwnd, string root, uint flags);
        // soma o tamanho e conta os itens da lixeira de todos os drives fixos (cada item apagado tem um arquivo $I... de metadados)
        static void BinCount(out long size, out long items)
        {
            size = 0; items = 0;
            string me = ""; try { me = WindowsIdentity.GetCurrent().User.Value; } catch (Exception) { }
            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                try
                {
                    if (d.DriveType != DriveType.Fixed || !d.IsReady) continue;
                    string root = Path.Combine(d.Name, "$Recycle.Bin");
                    if (!Directory.Exists(root)) continue;
                    foreach (string sid in Directory.GetDirectories(root))
                    {
                        // so a lixeira deste usuario: e a unica que o SHEmptyRecycleBin esvazia (as de outras contas ficam)
                        if (me.Length > 0 && !Path.GetFileName(sid).Equals(me, StringComparison.OrdinalIgnoreCase)) continue;
                        try
                        {
                            foreach (string e in Directory.GetFileSystemEntries(sid))
                            {
                                string n = Path.GetFileName(e);
                                if (n.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                                if (n.StartsWith("$I", StringComparison.OrdinalIgnoreCase)) { items++; continue; }
                                try
                                {
                                    if (Directory.Exists(e)) { foreach (string f in Arvore.Ler(e, null).Files) try { size += new FileInfo(f).Length; } catch (Exception) { } }
                                    else size += new FileInfo(e).Length;
                                }
                                catch (Exception) { }
                            }
                        }
                        catch (Exception) { }
                    }
                }
                catch (Exception) { }
            }
        }
        static string Clean(bool bin)
        {
            string tmp = Environment.GetEnvironmentVariable("TEMP") ?? "";
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string[] dirs = { Path.Combine(win, "Temp"), Path.Combine(win, "Prefetch"), tmp };
            long freed = 0; int files = 0;
            foreach (string d in dirs)
            {
                if (d.Length < 8 || !Directory.Exists(d)) continue;
                try
                {
                    Arvore t = Arvore.Ler(d, null);   // v1.71: nao atravessa atalhos de pasta; uma subpasta sem acesso nao pula as outras
                    foreach (string f in t.Files)
                        try { long sz = new FileInfo(f).Length; File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); freed += sz; files++; } catch (Exception) { }
                    foreach (string sd in t.Fundo()) try { Directory.Delete(sd); } catch (Exception) { }   // so vazias; num atalho sai o atalho, nao o destino
                }
                catch (Exception) { }
            }
            string binMsg = "";
            if (bin)
            {
                try
                {
                    // conta antes e depois de esvaziar: o liberado e a diferenca (o que realmente saiu da lixeira deste usuario)
                    long bsz, bit; BinCount(out bsz, out bit);
                    if (bsz == 0 && bit == 0) { RbInfo ri = new RbInfo(); ri.cbSize = Marshal.SizeOf(typeof(RbInfo)); if (SHQueryRecycleBin(null, ref ri) == 0) { bsz = ri.Size; bit = ri.Items; } }   // pasta inacessivel: usa a API
                    int hr = SHEmptyRecycleBin(IntPtr.Zero, null, 7);   // sem confirmacao, sem barra de progresso, sem som
                    long asz, ait; BinCount(out asz, out ait);
                    if (asz <= bsz && ait <= bit && (asz > 0 || ait > 0)) { bsz -= asz; bit -= ait; }
                    if (hr == 0 || hr == unchecked((int)0x8000FFFF) || bit == 0) { freed += bsz; files += (int)bit; binMsg = "  Recycle Bin emptied: " + bit + " item(s), " + FmtBytes(bsz) + " (already included above)."; }
                    else binMsg = "  Could not empty the Recycle Bin.";
                }
                catch (Exception) { binMsg = "  Could not empty the Recycle Bin."; }
            }
            return "Done: " + files + " file(s) deleted, " + FmtBytes(freed) + " freed." + binMsg;
        }
        // tamanho na unidade certa: B, KB, MB, GB, TB
        static string FmtBytes(long b)
        {
            string[] u = { "B", "KB", "MB", "GB", "TB" }; double v = b; int i = 0;
            while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
            return (i == 0 ? v.ToString("0") : v.ToString(v >= 100 ? "0" : "0.0")) + " " + u[i];
        }

        // plano de energia "Desempenho Maximo": cria (powercfg -duplicatescheme) e ja ATIVA (powercfg -setactive)
        const string UltSrc = "e9a42b02-d5df-448d-aa00-03f14749eb61", BalGuid = "381b4222-f694-41f0-9685-ff5bb260df2e";
        static bool IsUlt(string line)
        {
            return line.IndexOf("Ultimate", StringComparison.OrdinalIgnoreCase) >= 0 || (line.IndexOf("Desempenho", StringComparison.OrdinalIgnoreCase) >= 0 && line.IndexOf("ximo", StringComparison.OrdinalIgnoreCase) >= 0);
        }
        static string FirstGuid(string t)
        {
            System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(t, "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
            return m.Success ? m.Value : null;
        }
        // v1.71: o plano criado aqui e reconhecido pelo GUID guardado; o nome so vale em ingles/portugues (em outro idioma cada clique criava mais um plano)
        static string UltFind()
        {
            int c; string o = Proc.Run("powercfg.exe", "/list", 20000, out c);
            string own = Settings.Get("ult.guid", "");
            if (own.Length > 0 && o.IndexOf(own, StringComparison.OrdinalIgnoreCase) >= 0) return own;
            foreach (string ln in o.Split('\n')) if (IsUlt(ln)) { string g = FirstGuid(ln); if (g != null) return g; }
            return null;
        }
        static string UltPlan(bool apply)
        {
            int c;
            if (apply)
            {
                string guid = UltFind();
                if (guid == null)
                {
                    string o = Proc.Run("powercfg.exe", "-duplicatescheme " + UltSrc, 20000, out c);
                    if (c != 0) return "Failed: " + o.Trim();
                    guid = FirstGuid(o) ?? UltFind();
                    if (guid == null) return "Failed: the plan was created but was not found in the list.";
                    Settings.Set("ult.guid", guid);
                }
                string o2 = Proc.Run("powercfg.exe", "-setactive " + guid, 20000, out c);
                return c == 0 ? "Ultimate Performance plan created and ACTIVATED." : "Failed: " + o2.Trim();
            }
            // v1.75: so apaga o plano que o BunoTunner criou (o que ja existia no PC so deixa de ser o ativo)
            string g2 = Settings.Get("ult.guid", ""); if (g2.Length > 0 && !string.Equals(UltFind(), g2, StringComparison.OrdinalIgnoreCase)) g2 = "";
            string o3 = Proc.Run("powercfg.exe", "-setactive " + BalGuid, 20000, out c);
            if (c != 0) return "Failed: " + o3.Trim();
            if (g2.Length > 0) Proc.Run("powercfg.exe", "-delete " + g2, 20000, out c);
            Settings.Set("ult.guid", "");
            return g2.Length > 0 ? "Balanced plan activated and the Ultimate Performance plan removed." : "Balanced plan activated. The Ultimate Performance plan was not created by BunoTunner, so it was kept in the list.";
        }

        // v1.55: o status de cada otimizacao era lido antes da pagina existir na tela (BeginInvoke falhava e o status se perdia):
        // agora fica guardado e entra quando a pagina for criada
        readonly List<Action> pend = new List<Action>();
        void Post(Action a)
        {
            lock (pend) { if (!IsHandleCreated) { pend.Add(a); return; } }
            try { BeginInvoke(a); } catch (Exception) { }
        }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            List<Action> l;
            lock (pend) { l = new List<Action>(pend); pend.Clear(); }
            foreach (Action a in l) try { BeginInvoke(a); } catch (Exception) { }
        }

        Label Add(string title, string desc, string runText, Func<string> run, string undoText, Func<string> undo, Func<string> state, string confirm)
        {
            int dh = Alt(desc, 494, 32);
            XpGroup g = new XpGroup(); g.Title = title; g.SetBounds(12, top, 638, 46 + dh); top += 56 + dh;
            Label d = UI.Lbl(g, desc, 12, 22, Xp.Ui, Xp.Dim);
            d.AutoSize = false; d.UseMnemonic = false; d.SetBounds(12, 22, 500, dh);
            Label st = UI.Lbl(g, "", 12, 24 + dh, Xp.Ui, Xp.GroupText);
            st.AutoSize = false; st.UseMnemonic = false; st.SetBounds(12, 24 + dh, 500, 18);
            st.TextChanged += delegate { StFit(g, st); };
            if (state != null) System.Threading.ThreadPool.QueueUserWorkItem(delegate { string t; try { t = state(); } catch (Exception) { t = ""; } Post(delegate { if (st.Text.Length == 0) st.Text = t; }); });
            XpButton b1 = UI.Btn(g, runText, 524, 22, 112, null);
            XpButton b2 = undoText != null ? UI.Btn(g, undoText, 524, 50, 112, null) : null;
            b1.Height = 24;
            Action<Func<string>> go = delegate(Func<string> f)
            {
                b1.Enabled = false; if (b2 != null) b2.Enabled = false; st.Text = "Running...";
                Func<string> fin = f;
                if (state != null) f = delegate { string r0 = fin(); string t = ""; try { t = state(); } catch (Exception) { } return t.Length > 0 ? r0 + "  [" + t + "]" : r0; };
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    string r;
                    try { r = f(); } catch (Exception ex) { r = "Error: " + ex.Message; }
                    try { BeginInvoke(new Action(delegate { st.Text = r; b1.Enabled = true; if (b2 != null) b2.Enabled = true; })); } catch (Exception) { }
                });
            };
            b1.Click += delegate { if (confirm != null && MessageBox.Show(confirm, "BunoTunner - Optimizations", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return; go(run); };
            if (b2 != null) b2.Click += delegate { go(undo); };
            box.Controls.Add(g);
            itms.Add(new Itm { Title = title, Run = run, Undo = undo, St = st });
            return st;
        }
    }
}
