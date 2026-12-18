using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using USBDeploy.Models;

namespace USBDeploy.Services
{
    public static class CopyService
    {
        public static void CopyRelative(string srcRoot, string dstRoot, string relPath)
        {
            if (string.IsNullOrWhiteSpace(relPath)) return;
            string fullSrc = Path.Combine(srcRoot, relPath);
            if (Directory.Exists(fullSrc))
            {
                string dstSub = Path.Combine(dstRoot, relPath);
                Directory.CreateDirectory(dstSub);
                int rc = ConfigService.RunCommandCapture("robocopy.exe",
                    string.Format("\"{0}\" \"{1}\" /E /R:2 /W:1 /NJH /NJS /NDL /NFL", fullSrc, dstSub));
                if (rc >= 8) throw new Exception(L.F("copy.robocopy_err", rc, fullSrc));
                return;
            }

            string parentRel = Path.GetDirectoryName(relPath);
            string leafPattern = Path.GetFileName(relPath);
            string searchDir = string.IsNullOrEmpty(parentRel) ? srcRoot : Path.Combine(srcRoot, parentRel);
            string targetDir = string.IsNullOrEmpty(parentRel) ? dstRoot : Path.Combine(dstRoot, parentRel);

            if (Directory.Exists(searchDir))
            {
                var matches = Directory.GetFiles(searchDir, leafPattern, SearchOption.TopDirectoryOnly);
                if (matches.Length > 0)
                {
                    Directory.CreateDirectory(targetDir);
                    foreach (string m in matches)
                    {
                        File.Copy(m, Path.Combine(targetDir, Path.GetFileName(m)), true);
                    }
                }
            }
        }

        public static void CopySelectedToTemp(string setupDir, Manifest manifest, SetupConfig cfg, Action<string, double> onProgress)
        {
            if (Directory.Exists(ConfigService.TempDir))
            {
                try { Directory.Delete(ConfigService.TempDir, true); } catch { }
            }
            Directory.CreateDirectory(ConfigService.TempDir);
            try
            {
                string selfExe = Process.GetCurrentProcess().MainModule.FileName;
                string dstExe = Path.Combine(ConfigService.TempDir, "usb.exe");
                File.Copy(selfExe, dstExe, true);
                LicenseService.StampStage2Session(cfg);
                ConfigService.SaveConfig(cfg, Path.Combine(ConfigService.TempDir, "SetupConfig.json"));

                var allItems = ConfigService.MergeAllItems(manifest, cfg);
                var chosenItems = allItems.Where(i => cfg.selected.Contains(i.id)).ToList();
                int total = Math.Max(1, chosenItems.Count);
                int done = 0;

                foreach (var item in chosenItems)
                {
                    onProgress(L.F("copy.step_item", item.GetDisplayName(L.IsEn)), 0.08 + (0.78 * done / total));
                    if (item.copy != null)
                    {
                        foreach (string c in item.copy) CopyRelative(setupDir, ConfigService.TempDir, c);
                    }
                    if (cfg.variants != null && cfg.variants.ContainsKey(item.id) && !string.IsNullOrEmpty(cfg.variants[item.id]))
                    {
                        CopyRelative(setupDir, ConfigService.TempDir, cfg.variants[item.id]);
                    }
                    done++;
                }

                onProgress(L.T("copy.step_verify"), 0.92);

                if (!File.Exists(dstExe) || !File.Exists(Path.Combine(ConfigService.TempDir, "SetupConfig.json")))
                    throw new Exception(L.T("copy.missing_temp"));

                foreach (var item in chosenItems)
                {
                    if (item.group == "app")
                        ConfigService.VerifyItemFiles(item, cfg, ConfigService.TempDir);
                }

                Process.Start(new ProcessStartInfo
                {
                    FileName = dstExe,
                    Arguments = "--localrun",
                    WorkingDirectory = @"C:\",
                    UseShellExecute = true,
                    WindowStyle = ProcessWindowStyle.Normal
                });
            }
            catch
            {
                try { if (Directory.Exists(ConfigService.TempDir)) Directory.Delete(ConfigService.TempDir, true); } catch { }
                try { if (File.Exists(ConfigService.ConfigPath)) File.Delete(ConfigService.ConfigPath); } catch { }
                throw;
            }
        }
    }
}
