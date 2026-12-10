using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using Microsoft.Win32;
using USBDeploy.Models;

namespace USBDeploy.Services
{
    public static class SysprepService
    {
        public static void PrepareAndReboot(string setupDir, Manifest manifest, SetupConfig cfg, Action<string> onStep)
        {
            var allItems = ConfigService.MergeAllItems(manifest, cfg);
            foreach (var item in allItems)
            {
                if (cfg.selected.Contains(item.id) && item.group == "app")
                    ConfigService.VerifyItemFiles(item, cfg, setupDir);
            }
            ConfigService.SaveConfig(cfg, ConfigService.BackupConfigPath);

            onStep(L.T("sys.step_oobe"));
            string unattendXml = ConfigService.ReadEmbeddedText("unattend.xml");
            if (string.IsNullOrEmpty(unattendXml))
                throw new Exception(L.T("sys.no_unattend"));

            string sysprepUnattend = @"C:\Windows\System32\Sysprep\unattend.xml";
            File.WriteAllText(sysprepUnattend, unattendXml, new UTF8Encoding(false));
            if (!File.Exists(sysprepUnattend))
                throw new Exception(L.T("sys.write_fail"));

            using (var k1 = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\OOBE"))
            {
                if (k1 != null) k1.SetValue("BypassNRO", 1, RegistryValueKind.DWord);
            }
            using (var k2 = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Policies\Microsoft\Windows\OOBE"))
            {
                if (k2 != null) k2.SetValue("DisablePrivacyExperience", 1, RegistryValueKind.DWord);
            }

            onStep(L.T("sys.step_reboot"));
            ConfigService.RunCommandCapture("powershell.exe",
                "-NoProfile -ExecutionPolicy Bypass -Command \"Get-NetAdapter | Disable-NetAdapter -Confirm:$false\"");

            Process.Start(@"C:\Windows\System32\Sysprep\sysprep.exe",
                "/oobe /reboot /unattend:\"C:\\Windows\\System32\\Sysprep\\unattend.xml\"");
        }
    }
}
