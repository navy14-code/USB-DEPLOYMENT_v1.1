using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;
using USBDeploy.Models;

namespace USBDeploy.Services
{
    public static class ConfigService
    {
        public const string ConfigPath = @"C:\SetupConfig.json";
        public const string BackupConfigPath = @"C:\Windows\Setup\SetupConfig.json";
        public const string TempDir = @"C:\SetupTemp";
        public const string ReportPath = @"C:\SetupReport.txt";
        public const string LogPath = @"C:\SetupInstall.log";

        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        public static string ReadEmbeddedText(string fileName)
        {
            var asm = Assembly.GetExecutingAssembly();
            string resName = asm.GetManifestResourceNames()
                .FirstOrDefault(r => r.EndsWith(fileName, StringComparison.OrdinalIgnoreCase));
            if (resName == null) return null;
            using (var s = asm.GetManifestResourceStream(resName))
            using (var sr = new StreamReader(s, Encoding.UTF8))
            {
                return sr.ReadToEnd();
            }
        }

        public static Manifest LoadEmbeddedManifest()
        {
            string raw = ReadEmbeddedText("apps.json");
            if (string.IsNullOrEmpty(raw)) return null;
            return Json.Deserialize<Manifest>(raw);
        }

        public static SetupConfig TryReadValidConfig(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                string raw = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(raw)) return null;
                var cfg = Json.Deserialize<SetupConfig>(raw);
                if (cfg != null && ((cfg.selected != null && cfg.selected.Count > 0) || cfg.runPrinterAfter)) return cfg;
            }
            catch { }
            return null;
        }

        public static SetupConfig LoadOrRestoreConfig(string cfgPath, string bkpPath)
        {
            SetupConfig cfg = TryReadValidConfig(cfgPath);
            if (cfg != null) return cfg;

            cfg = TryReadValidConfig(bkpPath);
            if (cfg != null)
            {
                try { File.Copy(bkpPath, cfgPath, true); } catch { }
                return cfg;
            }
            return null;
        }

        public static void SaveConfig(SetupConfig cfg, string path)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, Json.Serialize(cfg), new UTF8Encoding(false));
        }

        public static List<AppItem> MergeAllItems(Manifest manifest, SetupConfig cfg)
        {
            var list = new List<AppItem>();
            list.AddRange(manifest.items);
            if (cfg.customItems != null) list.AddRange(cfg.customItems);
            return list;
        }

        public static string FindFileInDir(string root, string patternOrRel)
        {
            if (string.IsNullOrWhiteSpace(patternOrRel)) return null;
            string direct = Path.Combine(root, patternOrRel);
            if (File.Exists(direct)) return direct;

            string leaf = Path.GetFileName(patternOrRel);
            try
            {
                return Directory.EnumerateFiles(root, leaf, SearchOption.AllDirectories).FirstOrDefault();
            }
            catch { return null; }
        }

        public static void VerifyItemFiles(AppItem item, SetupConfig cfg, string rootDir)
        {
            var checks = new List<string>();
            if (item.type == "exe" || item.type == "msi" || item.type == "auto_exe")
            {
                string inst = item.installer;
                if (cfg.variants != null && cfg.variants.ContainsKey(item.id) && !string.IsNullOrEmpty(cfg.variants[item.id]))
                {
                    inst = cfg.variants[item.id];
                }
                if (!string.IsNullOrEmpty(inst)) checks.Add(inst);
                if (item.postCopy != null)
                {
                    foreach (var pc in item.postCopy)
                        if (!string.IsNullOrEmpty(pc.source)) checks.Add(pc.source);
                }
            }
            else if (item.type == "chrome")
            {
                if (FindFileInDir(rootDir, item.offlineInstaller) == null &&
                    FindFileInDir(rootDir, item.onlineInstaller) == null)
                    throw new Exception(L.F("ver.missing_chrome", rootDir));
                return;
            }
            else if (item.type == "office")
            {
                if (!string.IsNullOrEmpty(item.installer)) checks.Add(item.installer);
                if (!string.IsNullOrEmpty(item.msp)) checks.Add(item.msp);
            }
            else if (item.type == "unikey")
            {
                if (!string.IsNullOrEmpty(item.installer)) checks.Add(item.installer);
            }
            else if (item.type == "fonts")
            {
                string fDir = Path.Combine(rootDir, item.sourceDir);
                if (!Directory.Exists(fDir)) throw new Exception(L.F("ver.missing_fonts_dir", fDir));
                var fontExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".ttf", ".otf", ".ttc", ".fon" };
                bool hasAny = Directory.EnumerateFiles(fDir, "*.*", SearchOption.AllDirectories)
                    .Any(f => fontExts.Contains(Path.GetExtension(f)));
                if (!hasAny) throw new Exception(L.F("ver.no_fonts", fDir));
                return;
            }

            foreach (string c in checks)
            {
                if (FindFileInDir(rootDir, c) == null)
                    throw new Exception(L.F("ver.missing_file", c, item.GetDisplayName(L.IsEn), rootDir));
            }
        }

        public static int RunCommandCapture(string fileName, string arguments, bool wait = true)
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using (var p = Process.Start(psi))
            {
                if (!wait) return 0;
                p.WaitForExit();
                return p.ExitCode;
            }
        }
    }
}
