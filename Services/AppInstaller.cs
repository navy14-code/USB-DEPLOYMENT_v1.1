using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using USBDeploy.Models;

namespace USBDeploy.Services
{
    public static class AppInstaller
    {
        public static void WriteLog(string msg, string level)
        {
            string line = string.Format("[{0}] [{1}] {2}", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), level, msg);
            try { File.AppendAllText(ConfigService.LogPath, line + Environment.NewLine, new UTF8Encoding(true)); } catch { }
        }

        public static bool AnyPathExists(List<string> paths)
        {
            if (paths == null) return false;
            foreach (string p in paths)
            {
                string exp = Environment.ExpandEnvironmentVariables(p);
                if (File.Exists(exp) || Directory.Exists(exp)) return true;
            }
            return false;
        }

        public static bool HasInternet()
        {
            try
            {
                using (var ping = new Ping())
                {
                    var reply = ping.Send("8.8.8.8", 2000);
                    if (reply != null && reply.Status == IPStatus.Success) return true;
                }
            }
            catch { }

            foreach (var host in new[] { "dl.google.com", "1.1.1.1" })
            {
                try
                {
                    using (var tcp = new TcpClient())
                    {
                        var iar = tcp.BeginConnect(host, 443, null, null);
                        if (iar.AsyncWaitHandle.WaitOne(2000, false) && tcp.Connected)
                        {
                            tcp.EndConnect(iar);
                            return true;
                        }
                    }
                }
                catch { }
            }
            return false;
        }

        private static string FindFirstExistingPath(params string[] candidates)
        {
            foreach (string c in candidates)
            {
                if (string.IsNullOrEmpty(c)) continue;
                string exp = Environment.ExpandEnvironmentVariables(c).Trim('"');
                if (File.Exists(exp)) return exp;
            }
            return null;
        }

        private static string FindAppExecutable(string appPathsExe, params string[] fallbackPaths)
        {
            if (!string.IsNullOrEmpty(appPathsExe))
            {
                foreach (string regBase in new[]
                {
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + appPathsExe,
                    @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\App Paths\" + appPathsExe
                })
                {
                    try
                    {
                        using (var rk = Registry.LocalMachine.OpenSubKey(regBase))
                        {
                            if (rk != null)
                            {
                                string val = (rk.GetValue(null) as string ?? "").Trim().Trim('"');
                                if (!string.IsNullOrEmpty(val) && File.Exists(val)) return val;
                            }
                        }
                    }
                    catch { }
                }
            }
            return FindFirstExistingPath(fallbackPaths);
        }

        private static bool CreateDesktopShortcut(string linkFileName, string targetExe, string workDirOverride = null)
        {
            if (string.IsNullOrEmpty(targetExe) || !File.Exists(targetExe)) return false;
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string lnkPath = Path.Combine(desktop, linkFileName);
            string workDir = string.IsNullOrEmpty(workDirOverride) ? Path.GetDirectoryName(targetExe) : workDirOverride;
            string psCmd = string.Format(
                "$s=(New-Object -ComObject WScript.Shell).CreateShortcut('{0}');$s.TargetPath='{1}';$s.WorkingDirectory='{2}';$s.IconLocation='{1},0';$s.Save()",
                lnkPath.Replace("'", "''"), targetExe.Replace("'", "''"), (workDir ?? "").Replace("'", "''"));
            ConfigService.RunCommandCapture("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"" + psCmd + "\"");
            return File.Exists(lnkPath);
        }

        private static int RunProcessWait(string exe, string args)
        {
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                Arguments = args ?? "",
                UseShellExecute = false
            };
            using (var p = Process.Start(psi))
            {
                p.WaitForExit();
                return p.ExitCode;
            }
        }

        public static void ExecuteItem(
            AppItem item,
            string workDir,
            SetupConfig cfg,
            Action<string, string, string> setRowUi,
            Action<string, string, string, string, string> setResult)
        {
            string dispName = item.GetDisplayName(L.IsEn);
            WriteLog(L.F("inst.log_proc", dispName), "INFO");
            setRowUi(item.id, "INSTALLING", L.T("inst.running"));

            if (item.group == "app" && AnyPathExists(item.checkPaths))
            {
                setResult(item.id, dispName, "SKIPPED", L.T("inst.skipped"), "");
                return;
            }

            try
            {
                switch (item.type)
                {
                    case "exe":
                    {
                        string rel = (cfg.variants != null && cfg.variants.ContainsKey(item.id) && !string.IsNullOrEmpty(cfg.variants[item.id]))
                            ? cfg.variants[item.id] : item.installer;
                        string exe = ConfigService.FindFileInDir(workDir, rel);
                        if (exe == null) { setResult(item.id, dispName, "ERROR", L.T("inst.no_exe"), Path.Combine(workDir, rel)); return; }

                        int code = RunProcessWait(exe, item.args);
                        bool postOk = true;
                        if (item.postCopy != null)
                        {
                            foreach (var pc in item.postCopy)
                            {
                                string src = ConfigService.FindFileInDir(workDir, pc.source);
                                if (src == null) { postOk = false; continue; }
                                bool copied = false;
                                foreach (string d in pc.destDirs)
                                {
                                    if (Directory.Exists(d))
                                    {
                                        File.Copy(src, Path.Combine(d, Path.GetFileName(src)), true);
                                        copied = true;
                                    }
                                }
                                if (!copied) postOk = false;
                            }
                        }
                        bool okExit = (code == 0 || code == 3010 || code == 1641);
                        bool pathOk = item.checkPaths == null || AnyPathExists(item.checkPaths);
                        if (!okExit) setResult(item.id, dispName, "FAILED", L.F("inst.fail_code", code), exe);
                        else if (!pathOk) setResult(item.id, dispName, "FAILED", L.T("inst.not_found_after"), exe);
                        else if (!postOk) setResult(item.id, dispName, "FAILED", L.T("inst.postcopy_fail"), exe);
                        else setResult(item.id, dispName, "SUCCESS", L.T("inst.ok"), "");
                        break;
                    }

                    case "chrome":
                    {
                        string off = ConfigService.FindFileInDir(workDir, item.offlineInstaller);
                        string on = ConfigService.FindFileInDir(workDir, item.onlineInstaller);
                        string exe = off;
                        if (exe == null)
                        {
                            if (on == null) { setResult(item.id, dispName, "ERROR", L.T("inst.chr_no_exe"), ""); return; }
                            WriteLog(L.T("inst.chr_net_log"), "INFO");
                            setRowUi(item.id, "INSTALLING", L.T("inst.chr_net_ui"));
                            bool netOk = false;
                            for (int i = 0; i < 10; i++)
                            {
                                if (HasInternet()) { netOk = true; break; }
                                Thread.Sleep(3000);
                            }
                            if (!netOk) { setResult(item.id, dispName, "ERROR", L.T("inst.chr_no_net"), on); return; }
                            exe = on;
                        }

                        int code = -1;
                        bool pathOk = false;
                        for (int attempt = 1; attempt <= 2; attempt++)
                        {
                            setRowUi(item.id, "INSTALLING", attempt == 1 ? L.T("inst.chr_dl_1") : L.T("inst.chr_dl_2"));
                            code = RunProcessWait(exe, item.args);
                            pathOk = AnyPathExists(item.checkPaths);
                            if (!pathOk)
                            {
                                for (int w = 0; w < 30; w++)
                                {
                                    Thread.Sleep(2000);
                                    if (AnyPathExists(item.checkPaths)) { pathOk = true; break; }
                                }
                            }
                            if ((code == 0 || code == 3010 || code == 1641) && pathOk) break;
                            if (attempt == 1 && off == null)
                            {
                                WriteLog(L.T("inst.chr_retry_log"), "WARN");
                                Thread.Sleep(3000);
                            }
                        }
                        if (code != 0 && code != 3010 && code != 1641)
                            setResult(item.id, dispName, "FAILED", L.F("inst.chr_fail_code", code), exe);
                        else if (!pathOk)
                            setResult(item.id, dispName, "FAILED", L.T("inst.chr_not_found"), exe);
                        else
                            setResult(item.id, dispName, "SUCCESS", L.T("inst.ok"), "");
                        break;
                    }

                    case "unikey":
                    {
                        string uni = ConfigService.FindFileInDir(workDir, item.installer);
                        if (uni == null) { setResult(item.id, dispName, "ERROR", L.T("inst.uni_no_exe"), ""); return; }
                        string srcDir = Path.GetDirectoryName(uni);
                        string dstDir = string.IsNullOrEmpty(item.targetDir) ? @"C:\Unikey" : item.targetDir;
                        Directory.CreateDirectory(dstDir);
                        foreach (string f in Directory.GetFiles(srcDir))
                        {
                            string fn = Path.GetFileName(f);
                            if (fn.IndexOf("Setup", StringComparison.OrdinalIgnoreCase) >= 0 && fn.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                            File.Copy(f, Path.Combine(dstDir, fn), true);
                        }
                        string dstExe = Path.Combine(dstDir, "UniKeyNT.exe");
                        if (!File.Exists(dstExe)) { setResult(item.id, dispName, "FAILED", L.F("inst.uni_copy_fail", dstDir), uni); return; }

                        try
                        {
                            Registry.CurrentUser.DeleteSubKeyTree(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Desktop\NameSpace\{88888888-4444-4444-4444-121212121212}", false);
                            Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\CLSID\{88888888-4444-4444-4444-121212121212}", false);
                        }
                        catch { }

                        bool okLnk = CreateDesktopShortcut("UniKey.lnk", dstExe, dstDir);

                        using (var rk = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                        {
                            if (rk != null) rk.SetValue("UniKey", "\"" + dstExe + "\"");
                        }

                        if (!Process.GetProcessesByName("UniKeyNT").Any())
                            Process.Start(new ProcessStartInfo { FileName = dstExe, WorkingDirectory = dstDir });

                        if (okLnk)
                            setResult(item.id, dispName, "SUCCESS", L.T("inst.uni_ok"), "");
                        else
                            setResult(item.id, dispName, "FAILED", L.T("inst.uni_lnk_fail"), dstExe);
                        break;
                    }

                    case "system_tweaks":
                    {
                        int p1 = ConfigService.RunCommandCapture("powercfg.exe", "/change standby-timeout-ac 0");
                        int p2 = ConfigService.RunCommandCapture("powercfg.exe", "/change monitor-timeout-ac 0");
                        const string subKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel";
                        const string guid = "{20D04FE0-3AEA-1069-A2D8-08002B30309D}";
                        bool changed = false;
                        using (var rk = Registry.CurrentUser.CreateSubKey(subKey))
                        {
                            object cur = rk.GetValue(guid);
                            if (cur == null || Convert.ToInt32(cur) != 0)
                            {
                                rk.SetValue(guid, 0, RegistryValueKind.DWord);
                                changed = true;
                            }
                        }
                        if (changed)
                        {
                            ConfigService.RunCommandCapture("taskkill.exe", "/f /im explorer.exe");
                            Process.Start("explorer.exe");
                        }
                        if (p1 == 0 && p2 == 0)
                            setResult(item.id, dispName, "SUCCESS", L.T("inst.twk_ok"), "");
                        else
                            setResult(item.id, dispName, "FAILED", L.T("inst.twk_fail"), "");
                        break;
                    }

                    case "tweak_locale_vn":
                    {
                        int tzCode = ConfigService.RunCommandCapture("tzutil.exe", "/s \"SE Asia Standard Time\"");
                        using (var rk = Registry.CurrentUser.CreateSubKey(@"Control Panel\International"))
                        {
                            if (rk != null)
                            {
                                rk.SetValue("sShortDate", "dd/MM/yyyy", RegistryValueKind.String);
                                rk.SetValue("sLongDate", "dddd, dd MMMM, yyyy", RegistryValueKind.String);
                                rk.SetValue("sShortTime", "HH:mm", RegistryValueKind.String);
                                rk.SetValue("sTimeFormat", "HH:mm:ss", RegistryValueKind.String);
                            }
                        }
                        UIntPtr dummy;
                        NativeMethods.SendMessageTimeoutW((IntPtr)0xFFFF, 0x001A, UIntPtr.Zero, "Intl", 0x0002, 1000, out dummy);
                        if (tzCode == 0)
                            setResult(item.id, dispName, "SUCCESS", L.T("inst.twk_loc_ok"), "");
                        else
                            setResult(item.id, dispName, "FAILED", L.F("inst.twk_loc_fail", tzCode), "");
                        break;
                    }

                    case "tweak_win_update":
                    {
                        string mode = (cfg.variants != null && cfg.variants.ContainsKey(item.id) && !string.IsNullOrEmpty(cfg.variants[item.id]))
                            ? cfg.variants[item.id] : "pause";
                        try
                        {
                            using (var rk = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings"))
                            {
                                if (mode == "enable")
                                {
                                    foreach (string valName in new[] {
                                        "PauseFeatureUpdatesStartTime", "PauseFeatureUpdatesEndTime",
                                        "PauseQualityUpdatesStartTime", "PauseQualityUpdatesEndTime",
                                        "PauseUpdatesExpiryTime" })
                                    {
                                        try { rk.DeleteValue(valName, false); } catch { }
                                    }
                                    ConfigService.RunCommandCapture("sc.exe", "config wuauserv start= demand");
                                    setResult(item.id, dispName, "SUCCESS", L.T("inst.twk_wu_enabled"), "");
                                }
                                else
                                {
                                    string startIso = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
                                    string endIso = DateTime.UtcNow.AddDays(35).ToString("yyyy-MM-ddTHH:mm:ssZ");
                                    rk.SetValue("PauseFeatureUpdatesStartTime", startIso, RegistryValueKind.String);
                                    rk.SetValue("PauseQualityUpdatesStartTime", startIso, RegistryValueKind.String);
                                    rk.SetValue("PauseFeatureUpdatesEndTime", endIso, RegistryValueKind.String);
                                    rk.SetValue("PauseQualityUpdatesEndTime", endIso, RegistryValueKind.String);
                                    rk.SetValue("PauseUpdatesExpiryTime", endIso, RegistryValueKind.String);
                                    setResult(item.id, dispName, "SUCCESS", L.T("inst.twk_wu_paused"), "");
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            setResult(item.id, dispName, "FAILED", L.F("inst.twk_wu_fail", ex.Message), "");
                        }
                        break;
                    }

                    case "tweak_shortcuts":
                    {
                        var apps = new[]
                        {
                            new { Name = "Google Chrome", Exe = "chrome.exe", Link = "Google Chrome.lnk", Paths = new[] { @"C:\Program Files\Google\Chrome\Application\chrome.exe", @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe" } },
                            new { Name = "Word", Exe = "WINWORD.EXE", Link = "Word.lnk", Paths = new[] { @"C:\Program Files\Microsoft Office\Office16\WINWORD.EXE", @"C:\Program Files (x86)\Microsoft Office\Office16\WINWORD.EXE", @"C:\Program Files\Microsoft Office\Root\Office16\WINWORD.EXE", @"C:\Program Files (x86)\Microsoft Office\Root\Office16\WINWORD.EXE", @"C:\Program Files\Microsoft Office\Office15\WINWORD.EXE", @"C:\Program Files (x86)\Microsoft Office\Office15\WINWORD.EXE" } },
                            new { Name = "Excel", Exe = "EXCEL.EXE", Link = "Excel.lnk", Paths = new[] { @"C:\Program Files\Microsoft Office\Office16\EXCEL.EXE", @"C:\Program Files (x86)\Microsoft Office\Office16\EXCEL.EXE", @"C:\Program Files\Microsoft Office\Root\Office16\EXCEL.EXE", @"C:\Program Files (x86)\Microsoft Office\Root\Office16\EXCEL.EXE", @"C:\Program Files\Microsoft Office\Office15\EXCEL.EXE", @"C:\Program Files (x86)\Microsoft Office\Office15\EXCEL.EXE" } },
                            new { Name = "PowerPoint", Exe = "POWERPNT.EXE", Link = "PowerPoint.lnk", Paths = new[] { @"C:\Program Files\Microsoft Office\Office16\POWERPNT.EXE", @"C:\Program Files (x86)\Microsoft Office\Office16\POWERPNT.EXE", @"C:\Program Files\Microsoft Office\Root\Office16\POWERPNT.EXE", @"C:\Program Files (x86)\Microsoft Office\Root\Office16\POWERPNT.EXE", @"C:\Program Files\Microsoft Office\Office15\POWERPNT.EXE", @"C:\Program Files (x86)\Microsoft Office\Office15\POWERPNT.EXE" } },
                            new { Name = "Foxit Reader", Exe = "FoxitReader.exe", Link = "Foxit Reader.lnk", Paths = new[] { @"C:\Program Files (x86)\Foxit Software\Foxit Reader\FoxitReader.exe", @"C:\Program Files (x86)\Foxit Software\Foxit PDF Reader\FoxitPDFReader.exe", @"C:\Program Files\Foxit Software\Foxit PDF Reader\FoxitPDFReader.exe" } }
                        };

                        var created = new List<string>();
                        foreach (var a in apps)
                        {
                            string exe = FindAppExecutable(a.Exe, a.Paths);
                            if (exe == null && a.Name == "Foxit Reader")
                                exe = FindAppExecutable("FoxitPDFReader.exe", a.Paths);
                            if (exe != null && CreateDesktopShortcut(a.Link, exe))
                                created.Add(a.Name);
                        }

                        if (created.Count > 0)
                            setResult(item.id, dispName, "SUCCESS", L.F("inst.twk_sc_ok", created.Count, string.Join(", ", created)), "");
                        else
                            setResult(item.id, dispName, "SKIPPED", L.T("inst.twk_sc_none"), "");
                        break;
                    }

                    case "tweak_default_apps":
                    {
                        bool hasChrome = FindFirstExistingPath(
                            @"C:\Program Files\Google\Chrome\Application\chrome.exe",
                            @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe") != null;

                        string foxitProgId = null;
                        foreach (string cand in new[] { "FoxitReader.Document", "FoxitPDFReader.Document", "FoxitPhantomPDF.Document" })
                        {
                            try
                            {
                                using (var rk = Registry.ClassesRoot.OpenSubKey(cand))
                                {
                                    if (rk != null) { foxitProgId = cand; break; }
                                }
                            }
                            catch { }
                        }

                        if (!hasChrome && foxitProgId == null)
                        {
                            setResult(item.id, dispName, "SKIPPED", L.T("inst.twk_def_none"), "");
                            break;
                        }

                        var sb = new StringBuilder();
                        sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
                        sb.AppendLine("<DefaultAssociations>");
                        var applied = new List<string>();
                        if (hasChrome)
                        {
                            sb.AppendLine("  <Association Identifier=\".htm\" ProgId=\"ChromeHTML\" ApplicationName=\"Google Chrome\" />");
                            sb.AppendLine("  <Association Identifier=\".html\" ProgId=\"ChromeHTML\" ApplicationName=\"Google Chrome\" />");
                            sb.AppendLine("  <Association Identifier=\"http\" ProgId=\"ChromeHTML\" ApplicationName=\"Google Chrome\" />");
                            sb.AppendLine("  <Association Identifier=\"https\" ProgId=\"ChromeHTML\" ApplicationName=\"Google Chrome\" />");
                            applied.Add("Chrome");
                        }
                        if (foxitProgId != null)
                        {
                            sb.AppendLine(string.Format("  <Association Identifier=\".pdf\" ProgId=\"{0}\" ApplicationName=\"Foxit Reader\" />", foxitProgId));
                            applied.Add("Foxit");
                        }
                        sb.AppendLine("</DefaultAssociations>");

                        string xmlPath = Path.Combine(Path.GetTempPath(), "usbdeploy_default_apps.xml");
                        File.WriteAllText(xmlPath, sb.ToString(), new UTF8Encoding(false));
                        int dismCode = ConfigService.RunCommandCapture("dism.exe", "/Online /Import-DefaultAppAssociations:\"" + xmlPath + "\"");
                        try { File.Delete(xmlPath); } catch { }

                        if (dismCode == 0)
                            setResult(item.id, dispName, "SUCCESS", L.F("inst.twk_def_ok", string.Join(" & ", applied)), "");
                        else
                            setResult(item.id, dispName, "FAILED", L.F("inst.twk_def_fail", dismCode), "");
                        break;
                    }

                    case "purge_office_oem":
                    {
                        WriteLog(L.T("inst.oem_ing"), "INFO");
                        setRowUi(item.id, "INSTALLING", L.T("inst.oem_ing"));
                        ConfigService.RunCommandCapture("net.exe", "stop ClickToRunSvc /y");
                        ConfigService.RunCommandCapture("sc.exe", "config ClickToRunSvc start= disabled");
                        foreach (var pn in new[] { "WINWORD.EXE", "EXCEL.EXE", "POWERPNT.EXE", "OUTLOOK.EXE", "ONENOTE.EXE", "MSPUB.EXE", "MSACCESS.EXE", "OfficeClickToRun.exe", "OfficeC2RClient.exe", "AppVShNotify.exe" })
                            ConfigService.RunCommandCapture("taskkill.exe", "/f /im " + pn);
                        Thread.Sleep(2000);

                        ConfigService.RunCommandCapture("powershell.exe",
                            "-NoProfile -ExecutionPolicy Bypass -Command \"Get-AppxPackage -AllUsers *MicrosoftOfficeHub*,*Microsoft.Office.Desktop* | Remove-AppxPackage -AllUsers -ErrorAction SilentlyContinue; Get-AppxProvisionedPackage -Online | Where-Object { $_.DisplayName -match 'MicrosoftOfficeHub|Microsoft.Office.Desktop' } | Remove-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue\"");

                        var c2rDirs = new[] {
                            @"C:\Program Files\Common Files\microsoft shared\ClickToRun",
                            @"C:\Program Files (x86)\Common Files\microsoft shared\ClickToRun",
                            @"C:\Program Files\Microsoft Office\root",
                            @"C:\Program Files (x86)\Microsoft Office\root",
                            @"C:\ProgramData\Microsoft\ClickToRun"
                        };
                        var locked = new List<string>();
                        foreach (string d in c2rDirs)
                        {
                            if (Directory.Exists(d))
                            {
                                try { Directory.Delete(d, true); } catch { }
                                if (Directory.Exists(d)) locked.Add(d);
                            }
                        }
                        try { Registry.LocalMachine.DeleteSubKeyTree(@"SOFTWARE\Microsoft\Office\ClickToRun", false); } catch { }
                        try { Registry.LocalMachine.DeleteSubKeyTree(@"SOFTWARE\WOW6432Node\Microsoft\Office\ClickToRun", false); } catch { }

                        ConfigService.RunCommandCapture("powershell.exe",
                            "-NoProfile -ExecutionPolicy Bypass -Command \"Get-ItemProperty 'HKLM:\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\*','HKLM:\\SOFTWARE\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\*' -ErrorAction SilentlyContinue | Where-Object { $_.DisplayName -match 'Microsoft 365|Office 365|OneNote' -and $_.UninstallString -match 'OfficeClickToRun' } | ForEach-Object { Remove-Item $_.PSPath -Recurse -Force -ErrorAction SilentlyContinue }\"");

                        foreach (string lnk in new[] { "Word.lnk", "Excel.lnk", "PowerPoint.lnk", "Outlook.lnk", "OneNote.lnk" })
                        {
                            string lp = Path.Combine(@"C:\ProgramData\Microsoft\Windows\Start Menu\Programs", lnk);
                            try { if (File.Exists(lp)) File.Delete(lp); } catch { }
                        }

                        if (locked.Count > 0)
                            setResult(item.id, dispName, "FAILED", L.F("inst.oem_left", string.Join("; ", locked)), "");
                        else
                            setResult(item.id, dispName, "SUCCESS", L.T("inst.oem_ok"), "");
                        break;
                    }

                    case "office":
                    {
                        string setupExe = ConfigService.FindFileInDir(workDir, item.installer);
                        if (setupExe == null) { setResult(item.id, dispName, "ERROR", L.T("inst.off_no_exe"), Path.Combine(workDir, item.installer)); return; }
                        string msp = string.IsNullOrEmpty(item.msp) ? null : ConfigService.FindFileInDir(workDir, item.msp);
                        string args = msp != null ? "/adminfile \"" + msp + "\"" : "";
                        string manual = msp != null ? "\"" + setupExe + "\" " + args : "\"" + setupExe + "\"";

                        WriteLog(L.T("inst.off_log"), "INFO");
                        setRowUi(item.id, "INSTALLING", L.T("inst.off_ui"));
                        int code = RunProcessWait(setupExe, args);
                        bool okExit = (code == 0 || code == 3010 || code == 1641);
                        bool pathOk = item.checkPaths == null || AnyPathExists(item.checkPaths);
                        if (!okExit) setResult(item.id, dispName, "FAILED", L.F("inst.off_fail_code", code), manual);
                        else if (!pathOk) setResult(item.id, dispName, "FAILED", L.T("inst.off_no_word"), manual);
                        else setResult(item.id, dispName, "SUCCESS", L.T("inst.off_ok"), "");
                        break;
                    }

                    case "msi":
                    {
                        string rel = (cfg.variants != null && cfg.variants.ContainsKey(item.id) && !string.IsNullOrEmpty(cfg.variants[item.id]))
                            ? cfg.variants[item.id] : item.installer;
                        string msi = ConfigService.FindFileInDir(workDir, rel);
                        if (msi == null) { setResult(item.id, dispName, "ERROR", L.T("inst.msi_no_exe"), Path.Combine(workDir, rel)); return; }
                        string args = "/i \"" + msi + "\" " + (string.IsNullOrEmpty(item.args) ? "/qn /norestart" : item.args);
                        int code = RunProcessWait("msiexec.exe", args);
                        if (code == 0 || code == 3010 || code == 1641)
                            setResult(item.id, dispName, "SUCCESS", L.T("inst.msi_ok"), "");
                        else
                            setResult(item.id, dispName, "FAILED", L.F("inst.msi_fail_code", code), msi);
                        break;
                    }

                    case "auto_exe":
                    {
                        string rel = (cfg.variants != null && cfg.variants.ContainsKey(item.id) && !string.IsNullOrEmpty(cfg.variants[item.id]))
                            ? cfg.variants[item.id] : item.installer;
                        string exeArgs = item.args;
                        if (cfg.variants != null && cfg.variants.ContainsKey(item.id) && item.variants != null)
                        {
                            var mv = item.variants.FirstOrDefault(v => v.file == rel);
                            if (mv != null && mv.args != null) exeArgs = mv.args;
                        }
                        string exe = ConfigService.FindFileInDir(workDir, rel);
                        if (exe == null) { setResult(item.id, dispName, "ERROR", L.T("inst.no_exe"), Path.Combine(workDir, rel)); return; }
                        int code = RunProcessWait(exe, exeArgs);
                        if (code == 0 || code == 3010 || code == 1641)
                            setResult(item.id, dispName, "SUCCESS", L.T("inst.ok"), "");
                        else
                            setResult(item.id, dispName, "FAILED", L.F("inst.fail_code", code), exe);
                        break;
                    }

                    case "fonts":
                        FontInstaller.InstallFonts(item, workDir, setRowUi, setResult);
                        break;
                }
            }
            catch (Exception ex)
            {
                setResult(item.id, dispName, "ERROR", L.F("inst.exception", ex.Message), "");
            }
        }

        public static void WriteReport(List<ItemResult> allRes, int succ, int skip, int fail, int err)
        {
            var report = new List<string>
            {
                "============================================================",
                L.F("rpt.title", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")),
                "============================================================"
            };
            foreach (var r in allRes)
            {
                report.Add(string.Format("[{0,-7}] {1} - {2}", r.Status, r.Name, r.Detail));
                if ((r.Status == "FAILED" || r.Status == "ERROR") && !string.IsNullOrEmpty(r.ManualInstaller))
                    report.Add(L.F("rpt.manual", r.ManualInstaller));
            }
            report.Add("------------------------------------------------------------");
            report.Add(L.F("rpt.summary", succ, skip, fail, err));
            report.Add(L.F("rpt.log", ConfigService.LogPath));
            report.Add("============================================================");
            File.WriteAllLines(ConfigService.ReportPath, report, new UTF8Encoding(true));
        }
    }
}
