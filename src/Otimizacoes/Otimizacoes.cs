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

        public OptPage()
        {
            Dock = DockStyle.Fill;
            box.Dock = DockStyle.Fill; box.AutoScroll = true; Controls.Add(box);
            AddDrivers();
            AddAll();
            Section("Limpeza e manutenção", "Libera espaço no disco.", false);
            Add("Limpar arquivos temporários", "Apaga C:\\Windows\\Temp, Prefetch e a pasta %temp% do usuário (itens em uso são ignorados) e, se você quiser, esvazia a lixeira. Nenhum documento pessoal é tocado.",
                "Limpar", delegate
                {
                    bool bin = false;
                    try { Invoke(new Action(delegate { bin = Dlg.Show(FindForm(), "Limpar a lixeira?", "Limpar arquivos temporários", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes; })); } catch (Exception) { }
                    return Clean(bin);
                }, null, null, null, null);
            Add("Hibernação", "Liga ou desliga a hibernação (powercfg /hibernate). Desligada, apaga o hiberfil.dat (libera vários GB no disco) e também desativa a Inicialização Rápida.",
                "Desativar", delegate { return Pc("off", "Hibernação DESATIVADA (hiberfil.sys removido)."); },
                "Ativar", delegate { return Pc("on", "Hibernação ATIVADA."); },
                delegate { object v = Get(true, @"SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled"); return v != null && Convert.ToInt32(v) == 0 ? "Estado: DESATIVADA" : "Estado: ativada"; }, null);
            Section("Desempenho em jogos", "Ajustes que podem melhorar FPS, tremidas e resposta do mouse.", false);
            Add("Plano de energia Desempenho Máximo", "Cria o plano \"Desempenho Máximo\" (powercfg -duplicatescheme) e já o ativa (powercfg -setactive). Mantém CPU/GPU sem economia de energia; em notebook gasta mais bateria. Desfazer volta ao plano Equilibrado e remove o criado.",
                "Criar e ativar", delegate { return UltPlan(true); },
                "Desfazer", delegate { return UltPlan(false); },
                delegate { int c; string o = Proc.Run("powercfg.exe", "/getactivescheme", 20000, out c); return IsUlt(o) ? "Estado: Desempenho Máximo ATIVO" : "Estado: outro plano ativo"; }, null);
            Add("Aceleração do mouse (Aprimorar precisão do ponteiro)", "Desligada, o ponteiro anda sempre a mesma distância para o mesmo movimento da mão (recomendado para jogos). Aplica na hora, sem reiniciar.",
                "Desativar", delegate { return Mouse(false); },
                "Ativar", delegate { return Mouse(true); },
                delegate { using (RegistryKey k = Root(false).OpenSubKey(@"Control Panel\Mouse")) { object v = k == null ? null : k.GetValue("MouseSpeed"); return v != null && v.ToString() != "0" ? "Estado: ATIVADA" : "Estado: desativada"; } }, null);
            Add("Desativar MPO (Multiplane Overlay)", "Define OverlayTestMode=5 no DWM. Ajuda a resolver tremidas, telas piscando e telas pretas em alguns monitores/placas NVIDIA e AMD. Reinicie o PC para valer.",
                "Desativar MPO", delegate { Sub(true, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode", 5); return "MPO desativado. Reinicie o PC."; },
                "Reativar", delegate { Del(true, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode"); return "MPO restaurado ao padrão. Reinicie o PC."; },
                delegate { object v = Get(true, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode"); return v != null && Convert.ToInt32(v) == 5 ? "Estado: MPO DESATIVADO" : "Estado: MPO padrão (ativo)"; }, null);
            Add("Desativar compressão de memória", "Executa Disable-MMAgent -mc: o Windows deixa de comprimir a RAM (usa um pouco menos de CPU, um pouco mais de RAM). Vale após reiniciar o PC.",
                "Desativar", delegate { return Ps("Disable-MMAgent -mc", "Compressão de memória desativada. Reinicie o Windows para valer."); },
                "Reativar", delegate { return Ps("Enable-MMAgent -mc", "Compressão de memória reativada. Reinicie o Windows para valer."); },
                delegate { int c; string o = Proc.Run("powershell.exe", "-NoProfile -NonInteractive -Command \"(Get-MMAgent).MemoryCompression\"", 20000, out c); return o.Trim() == "True" ? "Estado: compressão ATIVADA" : o.Trim() == "False" ? "Estado: compressão DESATIVADA" : ""; }, null);
            Add("Overlay DLSS (indicador na tela)", "Mostra no canto do jogo um indicador quando o DLSS está em uso (só placas NVIDIA RTX). Aplica na próxima vez que abrir o jogo.",
                "Ativar", delegate { Sub(true, @"SOFTWARE\NVIDIA Corporation\Global\NGXCore", "ShowDlssIndicator", 0x400); return "Overlay do DLSS ativado."; },
                "Desativar", delegate { Sub(true, @"SOFTWARE\NVIDIA Corporation\Global\NGXCore", "ShowDlssIndicator", 0); return "Overlay do DLSS desativado."; },
                delegate { object v = Get(true, @"SOFTWARE\NVIDIA Corporation\Global\NGXCore", "ShowDlssIndicator"); return v != null && Convert.ToInt32(v) == 0x400 ? "Estado: overlay ATIVO" : "Estado: overlay desligado"; }, null);
            const string HvKey = @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity";
            Add("Isolamento de núcleo (Integridade de memória)", "Recurso de segurança do Windows (HVCI) que isola o núcleo do sistema usando virtualização. Desativar pode dar mais FPS em jogos e liberar drivers antigos, mas reduz a proteção. Reinicie o PC.",
                "Desativar", delegate { Sub(true, HvKey, "Enabled", 0); return "Isolamento de núcleo DESATIVADO. Reinicie o PC."; },
                "Ativar", delegate { Sub(true, HvKey, "Enabled", 1); return "Isolamento de núcleo ATIVADO. Reinicie o PC."; },
                delegate { object v = Get(true, HvKey, "Enabled"); return v != null && Convert.ToInt32(v) == 1 ? "Estado: ATIVADO" : "Estado: desativado"; },
                "Desativar o Isolamento de núcleo reduz a proteção contra malware que ataca o núcleo do Windows. Desativar mesmo assim?");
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
                        foreach (ManagementObject mo in q.Get()) using (mo) { object ps = mo["ProtectionStatus"]; if (ps != null && Convert.ToInt32(ps) == 1) on = true; }
                    if (!on) return "";
                    string mbde = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.Is64BitProcess || !Environment.Is64BitOperatingSystem ? "System32" : "Sysnative", "manage-bde.exe");
                    int c; Proc.Run(mbde, "-protectors -disable " + sys + " -RebootCount 1", 30000, out c);
                    return c == 0 ? " O BitLocker foi suspenso só até a próxima reinicialização (volta sozinho) para o Windows não pedir a chave de recuperação."
                                  : " ATENÇÃO: o BitLocker está ligado e não consegui suspendê-lo; tenha a chave de recuperação em mãos antes de reiniciar.";
                }
                catch (Exception) { return ""; }
            };
            Add("Desativar VBS e o hypervisor do Windows (Device Guard / LSA)", "Desliga o hypervisor do Windows (bcdedit hypervisorlaunchtype off) e zera VBS, Integridade de memória (HVCI), pilhas de sombra do kernel, Credential Guard e a proteção do LSA (RunAsPPL). Pode dar mais FPS e menos latência. Para de funcionar: WSL 2, Hyper-V, Docker, Sandbox do Windows e emuladores que usam o hypervisor. Reinicie o PC.",
                "Desativar", delegate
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
                    return (e == null ? "VBS, hypervisor e proteções do LSA DESATIVADOS. Reinicie o PC." : "Concluído com avisos: registro gravado, mas o bcdedit falhou (" + e + "). Reinicie o PC.") + bl;
                },
                "Desfazer", delegate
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
                    string m = have ? "VBS, hypervisor e LSA voltaram aos valores que estavam antes de desativar. Reinicie o PC." : "Não havia cópia dos valores de antes: hypervisor em automático e valores do VBS/LSA removidos (padrão do Windows). Reinicie o PC.";
                    return (e == null ? m : "Concluído com avisos: registro restaurado, mas o bcdedit falhou (" + e + "). Reinicie o PC.") + bl;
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
                    string hvs = hv.Length == 0 ? "hypervisor: padrão" : "hypervisor: " + hv;
                    return z == vbsVals.Length && hv.Equals("Off", StringComparison.OrdinalIgnoreCase) ? "Estado: DESATIVADO (" + hvs + ")" : "Estado: " + (z == 0 ? "padrão do Windows" : "parcial (" + z + "/" + vbsVals.Length + " valores em 0)") + " - " + hvs;
                },
                "Desativar o VBS e o hypervisor reduz a segurança do Windows (Credential Guard, Integridade de memória e proteção do LSA ficam desligados) e faz parar WSL 2, Hyper-V, Docker e a Sandbox do Windows.\n\nDesativar mesmo assim?");
            const string MmKey = @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management";
            Add("Mitigações do Windows (Spectre / Meltdown)", "Desativa as mitigações de execução especulativa (FeatureSettingsOverride=3) para ganhar desempenho. REDUZ A SEGURANÇA do PC; use só em máquina de jogos sem dados sensíveis. Reinicie o PC.",
                "Desativar", delegate { Sub(true, MmKey, "FeatureSettingsOverride", 3); Sub(true, MmKey, "FeatureSettingsOverrideMask", 3); return "Mitigações DESATIVADAS. Reinicie o PC."; },
                "Padrão do Windows", delegate { Del(true, MmKey, "FeatureSettingsOverride"); Del(true, MmKey, "FeatureSettingsOverrideMask"); Del(true, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Virtualization", "MinVmVersionForCpuBasedMitigations"); return "Mitigações restauradas ao padrão do Windows. Reinicie o PC."; },
                delegate { object v = Get(true, MmKey, "FeatureSettingsOverride"); return v != null ? "Estado: personalizado (FeatureSettingsOverride=" + v + ")" : "Estado: padrão do Windows (mitigações ativas)"; },
                "ATENÇÃO: desativar as mitigações de Spectre/Meltdown deixa o PC mais vulnerável a ataques que leem memória (por exemplo, por código malicioso no navegador). O ganho de desempenho costuma ser pequeno em CPUs recentes.\n\nDesativar mesmo assim?");
            Section("Interface do Windows", "Aparência e comportamento do sistema.", false);
            const string ClickKey = @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}";
            Add("Menu de clique direito do Windows 10", "No Windows 11, traz de volta o menu de clique direito completo e clássico do Windows 10 (sem o \"Mostrar mais opções\"). Vale ao reiniciar o Explorer ou fazer logoff.",
                "Ativar", delegate { using (RegistryKey k = Root(false).CreateSubKey(ClickKey + "\\InprocServer32")) { k.SetValue("", ""); } return "Menu clássico ativado. Reinicie o Explorer ou faça logoff."; },
                "Desfazer", delegate { Root(false).DeleteSubKeyTree(ClickKey, false); return "Menu padrão do Windows 11 restaurado. Reinicie o Explorer ou faça logoff."; },
                delegate { using (RegistryKey k = Root(false).OpenSubKey(ClickKey + "\\InprocServer32")) return k != null ? "Estado: menu clássico ATIVO" : "Estado: menu padrão do Windows 11"; }, null);
            const string FmKey = @"SYSTEM\CurrentControlSet\Policies\Microsoft\FeatureManagement\Overrides";
            string[] fmIds = { "735209102", "1853569164", "156965516" };
            Add("Recursos ocultos do Windows 11 (FeatureManagement)", "Grava 3 valores (735209102, 1853569164 e 156965516 = 1) em HKLM\\SYSTEM\\CurrentControlSet\\Policies\\Microsoft\\FeatureManagement\\Overrides, liberando recursos escondidos do Windows 11. Pode ser preciso reiniciar o PC.",
                "Ativar", delegate { foreach (string id in fmIds) Sub(true, FmKey, id, 1); return "Chaves gravadas. Reinicie o PC para valer."; },
                "Desfazer", delegate { foreach (string id in fmIds) Del(true, FmKey, id); return "Chaves removidas. Reinicie o PC para valer."; },
                delegate { int n = 0; foreach (string id in fmIds) { object v = Get(true, FmKey, id); if (v != null && v.ToString() == "1") n++; } return n == fmIds.Length ? "Estado: ATIVADO" : (n == 0 ? "Estado: desativado" : "Estado: parcial (" + n + "/3)"); }, null);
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
            int on = 0;
            foreach (R r in t.Regs)
            {
                object cur = Get(r.M, r.Path, r.Name);
                if (r.Val == null ? cur == null : (cur != null && cur.ToString() == r.Val.ToString())) on++;
            }
            return on == t.Regs.Length ? "Estado: APLICADO" : on == 0 ? "Estado: padrão do Windows" : "Estado: parcialmente aplicado";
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
                    if (c != 0 && c != 1060) bad.Add("serviço " + sv[0] + " (código " + c + ")");
                    if (apply) { int c2; Proc.Run("sc.exe", "stop " + sv[0], 20000, out c2); }
                }
                catch (Exception ex) { bad.Add(sv[0] + ": " + ex.Message); }
            }
            if (t.Extra != null) { try { string e = t.Extra(apply); if (!string.IsNullOrEmpty(e)) bad.Add(e); } catch (Exception ex) { bad.Add(ex.Message); } }
            string ok = apply ? "Aplicado." : "Revertido ao padrão do Windows.";
            string st = ""; try { st = TwState(t); } catch (Exception) { }
            return bad.Count == 0 ? ok + (st.Length > 0 ? "  [" + st + "]" : "") : "Concluído com avisos (execute como administrador): " + string.Join("; ", bad.ToArray());
        }

        static void RestartExplorer()
        {
            int c; Proc.Run("taskkill.exe", "/f /im explorer.exe", 15000, out c);
            System.Threading.Thread.Sleep(2500);   // o Windows reinicia o Explorer sozinho
            Process[] exs = Process.GetProcessesByName("explorer"); int nEx = exs.Length;
            foreach (Process x in exs) x.Dispose();   // v1.58: a lista de processos e liberada
            if (nEx == 0) { try { Process.Start("explorer.exe"); } catch (Exception) { } }
        }

        void AddTw(Tw t)
        {
            tws.Add(t);
            t.St = Add(t.Title, t.Desc, "Aplicar", delegate { return RunTw(t, true); }, "Desfazer", delegate { return RunTw(t, false); },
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
            Section("Privacidade e telemetria", "Corta recomendações, rastreamento, anúncios e coleta de dados da Microsoft.", false);
            AddTw(new Tw { Title = "Desativar recomendações da Microsoft", Desc = "Impede o Windows de instalar apps sugeridos sozinho e de mostrar recomendações e dicas (DisableWindowsConsumerFeatures e SilentInstalledAppsEnabled).",
                Regs = new R[] {
                    new R(true, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsConsumerFeatures", 1, null),
                    new R(false, @"SOFTWARE\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SilentInstalledAppsEnabled", 0, 1) } });
            AddTw(new Tw { Title = "Desativar telemetria", Desc = "Desliga os serviços DiagTrack e WerSvc, a coleta de diagnóstico, ID de publicidade, histórico de atividades, envio automático de amostras do Defender e a telemetria do PowerShell 7.",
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
            AddTw(new Tw { Title = "Desativar o Recall (IA que salva prints)", Desc = "Políticas DisableAIDataAnalysis=1 (WindowsAI) e AllowRecallEnablement=0 (Recall): impedem a IA do Windows de capturar e analisar o que aparece na tela.",
                Regs = new R[] {
                    new R(true, @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", 1, null),
                    new R(true, @"SOFTWARE\Policies\Microsoft\Windows\Recall", "AllowRecallEnablement", 0, null) } });
            AddTw(new Tw { Title = "Desativar apps em segundo plano", Desc = "Impede que os apps da Microsoft Store rodem em segundo plano (BackgroundAccessApplications\\GlobalUserDisabled). Alguns apps deixam de notificar com o programa fechado.",
                Regs = new R[] { new R(false, @"SOFTWARE\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", 1, 0) } });
            AddTw(new Tw { Title = "Desativar rastreamento de localização", Desc = "Nega o acesso a localização, desliga o serviço lfsvc, o sensor de localização e a atualização automática de mapas.",
                Regs = new R[] {
                    new R(true, @"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location", "Value", "Deny", "Allow"),
                    new R(true, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Sensor\Overrides\{BFA794E4-F964-4FDB-90F6-51056BFE4B44}", "SensorPermissionState", 0, 1),
                    new R(true, @"SYSTEM\Maps", "AutoUpdateEnabled", 0, 1) },
                Svcs = new string[][] { new string[] { "lfsvc", "disabled", "demand" } } });
            AddTw(new Tw { Title = "Desativar pesquisa com Bing e sugestões no Iniciar", Desc = "Pesquisar no menu Iniciar passa a buscar só no PC (sem Bing, sem sugestões da web e sem Cortana). O Explorer e reiniciado para valer: a barra de tarefas pisca por um instante.",
                Regs = new R[] {
                    new R(false, @"SOFTWARE\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1, null),
                    new R(false, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Search", "BingSearchEnabled", 0, 1),
                    new R(false, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Search", "CortanaConsent", 0, null) },
                Extra = delegate(bool on) { RestartExplorer(); return null; } });
            AddTw(new Tw { Title = "Desativar recomendações da Microsoft Store na pesquisa", Desc = "Bloqueia o arquivo store.db da Microsoft Store (icacls /deny) para o Iniciar parar de sugerir apps da loja ao pesquisar. Se o arquivo ainda não existir, abra a Store uma vez.",
                Extra = delegate(bool on)
                {
                    string f = Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? "", @"Packages\Microsoft.WindowsStore_8wekyb3d8bbwe\LocalState\store.db");
                    if (!File.Exists(f)) return "store.db não encontrado (abra a Microsoft Store uma vez e tente de novo)";
                    int c; string o = Proc.Run("icacls.exe", "\"" + f + "\" " + (on ? "/deny" : "/grant") + " *S-1-1-0:F", 20000, out c);
                    return c == 0 ? null : "icacls falhou: " + o.Trim();
                } });
            AddTw(new Tw { Title = "Brave - remover recursos extras", Desc = "Políticas do Brave: desliga Rewards, Carteira, VPN, Leo (IA), News, Talk, Tor, estatísticas, P3A e relatórios de métricas. Vale ao reabrir o Brave.",
                Regs = Brave() });
        }

        // logo abaixo dos drivers: executa TODOS os ajustes da pagina (inclusive os de seguranca) com 1 clique
        void AddAll()
        {
            top += 12;   // afasta do bloco de Drivers: sao funcoes separadas
            top += 6;
            SecBar vb = new SecBar("Aplicativos", "Instale vários programas de uma vez.", false); vb.Alt2 = true; vb.SetBounds(0, top, 650, 30);
            box.Controls.Add(vb); top += 38;
            XpGroup g = new XpGroup(); g.Title = "Instalar aplicativos"; g.SetBounds(12, top, 638, 70); top += 80;
            Label d = UI.Lbl(g, "Escolha navegadores, ferramentas, jogos e outros programas numa lista; o BunoTunner baixa e instala todos os selecionados sozinho.", 12, 24, Xp.Ui, Xp.Dim);
            d.AutoSize = false; d.SetBounds(12, 24, 490, 36);
            XpButton bApps = UI.Btn(g, "Instalar aplicativos...", 508, 24, 128, delegate { new AppInstallForm().ShowDialog(FindForm()); }); bApps.Height = 28;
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
                    TextRenderer.DrawText(g, Lang.T(t), Xp.UiBold, new Rectangle(10, 0, 230, Height), Color.White, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                    TextRenderer.DrawText(g, Lang.T(sub), Xp.Ui, new Rectangle(240, 0, Width - 250, Height), Color.FromArgb(222, 234, 255), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                    return;
                }
                Color a = warn ? Xp.Bad : (Alt2 ? Color.FromArgb(140, 84, 190) : Alt ? Color.FromArgb(70, 150, 80) : Xp.PaneTop), bcol = warn ? Color.FromArgb(Math.Max(0, Xp.Bad.R - 60), Math.Max(0, Xp.Bad.G - 30), Math.Max(0, Xp.Bad.B - 30)) : (Alt2 ? Color.FromArgb(88, 44, 136) : Alt ? Color.FromArgb(34, 100, 48) : Xp.PaneBot);
                using (LinearGradientBrush br = new LinearGradientBrush(r, a, bcol, 0f)) g.FillRectangle(br, r);
                using (Pen p = new Pen(Xp.Border)) g.DrawRectangle(p, r);
                Color tc = (warn || Alt || Alt2) ? Color.White : Xp.PaneText;
                TextRenderer.DrawText(g, Lang.T(t), Xp.UiBold, new Rectangle(10, 0, 230, Height), tc, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, Lang.T(sub), Xp.Ui, new Rectangle(240, 0, Width - 250, Height), tc, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
        }

        // primeiro item da lista: atualiza os drivers (Windows Update + site da NVIDIA/AMD)
        void AddDrivers()
        {
            Section("Drivers", "Mantenha a GPU, o chipset e os demais dispositivos atualizados.", false, true);
            XpGroup g = new XpGroup(); g.Title = "Atualizar drivers (todos os dispositivos, GPU e Chipset)"; g.SetBounds(12, top, 638, 148);
            Label d = UI.Lbl(g, "Analisa todos os dispositivos e procura drivers mais novos no Windows Update e no Catálogo da Microsoft e, para a placa de vídeo (NVIDIA / AMD / Intel) e o chipset AMD, direto no site da fabricante. Antes de instalar, cria um ponto de restauração e confere a assinatura digital (e o hash SHA-256 no Windows Update); se algo estiver alterado, nada é instalado. Os instaladores da fabricante são baixados e abertos para você concluir; para Intel, abre o Assistente de Drivers da Intel.", 12, 22, Xp.Ui, Xp.Dim);
            d.AutoSize = false; d.SetBounds(12, 22, 624, 58);
            XpButton bGo = UI.Btn(g, "Atualizar drivers", 12, 86, 150, null);
            XpButton bScan = UI.Btn(g, "Só verificar", 170, 86, 120, null);
            bGo.Height = 24; bScan.Height = 24;
            XpProgress pb = new XpProgress(); pb.SetBounds(300, 91, 336, 14); g.Controls.Add(pb);
            XpOption chkWu = UI.Opt(g, "Windows Update (todos os dispositivos)", 12, 116, 300, false); chkWu.Checked = true;
            XpOption chkVend = UI.Opt(g, "Site da fabricante (GPU e chipset)", 316, 116, 300, false); chkVend.Checked = true;
            // o andamento aparece num popup (aberto ao clicar em "So verificar" ou "Atualizar drivers")
            TextBox log = null;   // um novo TextBox a cada popup (fechar o popup descarta o anterior)
            XpForm pop = null; bool busy = false;
            Action showPop = delegate
            {
                if (pop == null || pop.IsDisposed)
                {
                    log = new TextBox(); log.Multiline = true; log.ReadOnly = true; log.ScrollBars = ScrollBars.Vertical; log.WordWrap = true;
                    log.Font = Xp.Ui; log.BackColor = Xp.EditBg; log.ForeColor = Xp.Text; log.Dock = DockStyle.Fill;
                    pop = new XpForm(); pop.Text = Lang.T("Atualizar drivers - andamento"); pop.TopMost = true; pop.ShowInTaskbar = false;
                    pop.FormClosing += delegate(object so, FormClosingEventArgs fe)
                    {
                        if (busy && fe.CloseReason == CloseReason.UserClosing &&
                            Dlg.Show(pop, "ATENÇÃO: o processo ainda não terminou.\n\nFechar esta janela NÃO interrompe a operação: ela continua em segundo plano. Não desligue nem reinicie o PC e não feche o BunoTunner até o fim: interromper a instalação de um driver pode deixar o Windows ou a placa de vídeo instáveis.\n\nFechar a janela mesmo assim?", "BunoTunner - Aviso de segurança", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                            fe.Cancel = true;
                    }; pop.Size = new Size(660, 440); pop.StartPosition = FormStartPosition.CenterParent;
                    Panel bot = new Panel(); bot.Dock = DockStyle.Bottom; bot.Height = 36; bot.BackColor = Color.Transparent;
                    XpButton bClose = UI.Btn(bot, "Fechar", 0, 6, 100, delegate { pop.Close(); }); bClose.Anchor = AnchorStyles.Top | AnchorStyles.Right; bClose.Left = 640 - 8 - 100 - 8;
                    pop.Controls.Add(log); pop.Controls.Add(bot); log.BringToFront();
                }
                if (!pop.Visible) pop.Show(FindForm());
                pop.TopMost = true; pop.BringToFront(); pop.Activate();
            };
            Timer anim = new Timer(); anim.Interval = 60; anim.Tick += delegate { pb.Step(); };
            Action<bool> start = delegate(bool install)
            {
                bool wu = chkWu.Checked, vend = chkVend.Checked;
                if (!wu && !vend) { showPop(); log.Text = Lang.T("Marque pelo menos uma das origens (Windows Update ou site da fabricante)."); return; }
                busy = true; bGo.Enabled = false; bScan.Enabled = false; pb.Marquee = true; anim.Start(); showPop(); log.Text = "";
                Action<string> add = delegate(string s) { try { BeginInvoke(new Action(delegate { if (log != null && !log.IsDisposed) log.AppendText(Lang.T(s) + "\r\n"); })); } catch (Exception) { } };
                Action finish = delegate
                {
                    try { BeginInvoke(new Action(delegate { busy = false; anim.Stop(); pb.Marquee = false; pb.Value = 0; pb.Invalidate(); bGo.Enabled = true; bScan.Enabled = true; })); } catch (Exception) { }
                };
                Func<string, bool> askVendor = delegate(string msg)
                {
                    bool yes = false;
                    try { Invoke(new Action(delegate { yes = Dlg.Show(pop != null && !pop.IsDisposed ? (IWin32Window)pop : this, msg, "BunoTunner - Drivers", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes; })); }
                    catch (Exception) { }
                    return yes;
                };
                Action runVendor = delegate
                {
                    if (wu) add("---- Site da fabricante ----");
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
                                    yes = Dlg.Show(pop != null && !pop.IsDisposed ? (IWin32Window)pop : this, "Estes drivers serão baixados, verificados (assinatura e hash SHA-256) e instalados:\n\n" + lst +
                                        "\nSerá criado um ponto de restauração antes. A tela pode piscar (driver de video) e pode ser preciso reiniciar o Windows.\n\nContinuar?",
                                        "BunoTunner - Otimizações", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) == DialogResult.OK;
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
            box.Controls.Add(g);
            top += 158;
        }

        static RegistryKey Root(bool machine) { return RegistryKey.OpenBaseKey(machine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64); }
        static void Sub(bool machine, string path, string name, int val) { using (RegistryKey k = Root(machine).CreateSubKey(path)) k.SetValue(name, val, RegistryValueKind.DWord); }
        static void Del(bool machine, string path, string name) { using (RegistryKey k = Root(machine).OpenSubKey(path, true)) if (k != null) k.DeleteValue(name, false); }
        static object Get(bool machine, string path, string name) { using (RegistryKey k = Root(machine).OpenSubKey(path)) return k == null ? null : k.GetValue(name); }

        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint param, int[] vparam, uint winIni);

        static string Pc(string onOff, string ok)
        {
            int c; string o = Proc.Run("powercfg.exe", "/hibernate " + onOff, 30000, out c);
            return c == 0 ? ok : "Falhou (execute como administrador): " + o;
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
            return on ? "Aceleração do mouse ATIVADA." : "Aceleração do mouse DESATIVADA.";
        }

        static string Ps(string cmd, string ok)
        {
            int c;
            string o = Proc.Run("powershell.exe", "-NoProfile -NonInteractive -Command \"" + cmd + "\"", 60000, out c);
            return c == 0 ? ok : "Falhou (execute como administrador): " + o;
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
                                    if (Directory.Exists(e)) { foreach (string f in Directory.GetFiles(e, "*", SearchOption.AllDirectories)) try { size += new FileInfo(f).Length; } catch (Exception) { } }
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
                    foreach (string f in Directory.GetFiles(d, "*", SearchOption.AllDirectories))
                        try { long sz = new FileInfo(f).Length; File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); freed += sz; files++; } catch (Exception) { }
                    string[] subs = Directory.GetDirectories(d, "*", SearchOption.AllDirectories);
                    Array.Sort(subs, delegate(string x, string y) { return y.Length.CompareTo(x.Length); });
                    foreach (string sd in subs) try { Directory.Delete(sd); } catch (Exception) { }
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
                    if (hr == 0 || hr == unchecked((int)0x8000FFFF) || bit == 0) { freed += bsz; files += (int)bit; binMsg = "  Lixeira esvaziada: " + bit + " item(ns), " + FmtBytes(bsz) + " (já somados acima)."; }
                    else binMsg = "  Não foi possível esvaziar a lixeira.";
                }
                catch (Exception) { binMsg = "  Não foi possível esvaziar a lixeira."; }
            }
            return "Concluído: " + files + " arquivo(s) apagado(s), " + FmtBytes(freed) + " liberados." + binMsg;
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
        static string UltFind()
        {
            int c; string o = Proc.Run("powercfg.exe", "/list", 20000, out c);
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
                    if (c != 0) return "Falhou: " + o.Trim();
                    guid = FirstGuid(o) ?? UltFind();
                    if (guid == null) return "Falhou: o plano foi criado mas não foi encontrado na lista.";
                }
                string o2 = Proc.Run("powercfg.exe", "-setactive " + guid, 20000, out c);
                return c == 0 ? "Plano Desempenho Máximo criado e ATIVADO." : "Falhou: " + o2.Trim();
            }
            string g2 = UltFind();
            string o3 = Proc.Run("powercfg.exe", "-setactive " + BalGuid, 20000, out c);
            if (c != 0) return "Falhou: " + o3.Trim();
            if (g2 != null) Proc.Run("powercfg.exe", "-delete " + g2, 20000, out c);
            return "Plano Equilibrado ativado e o plano Desempenho Máximo removido.";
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
            XpGroup g = new XpGroup(); g.Title = title; g.SetBounds(12, top, 638, 78); top += 88;
            Label d = UI.Lbl(g, desc, 12, 22, Xp.Ui, Xp.Dim);
            d.AutoSize = false; d.SetBounds(12, 22, 500, 32);
            Label st = UI.Lbl(g, "", 12, 56, Xp.Ui, Xp.GroupText);
            st.AutoSize = false; st.SetBounds(12, 56, 500, 18);
            if (state != null) System.Threading.ThreadPool.QueueUserWorkItem(delegate { string t; try { t = state(); } catch (Exception) { t = ""; } Post(delegate { if (st.Text.Length == 0) st.Text = t; }); });
            XpButton b1 = UI.Btn(g, runText, 524, 22, 112, null);
            XpButton b2 = undoText != null ? UI.Btn(g, undoText, 524, 50, 112, null) : null;
            b1.Height = 24;
            Action<Func<string>> go = delegate(Func<string> f)
            {
                b1.Enabled = false; if (b2 != null) b2.Enabled = false; st.Text = "Executando...";
                Func<string> fin = f;
                if (state != null) f = delegate { string r0 = fin(); string t = ""; try { t = state(); } catch (Exception) { } return t.Length > 0 ? r0 + "  [" + t + "]" : r0; };
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    string r;
                    try { r = f(); } catch (Exception ex) { r = "Erro: " + ex.Message; }
                    try { BeginInvoke(new Action(delegate { st.Text = r; b1.Enabled = true; if (b2 != null) b2.Enabled = true; })); } catch (Exception) { }
                });
            };
            b1.Click += delegate { if (confirm != null && Dlg.Show(confirm, "BunoTunner - Otimizações", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return; go(run); };
            if (b2 != null) b2.Click += delegate { go(undo); };
            box.Controls.Add(g);
            itms.Add(new Itm { Title = title, Run = run, Undo = undo, St = st });
            return st;
        }
    }
}
