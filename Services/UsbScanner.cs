using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using USBDeploy.Models;

namespace USBDeploy.Services
{
    public static class UsbScanner
    {
        private static string GetSafeId(string prefix, string rawName)
        {
            var sb = new StringBuilder();
            bool prevUnderscore = false;
            foreach (char ch in rawName.ToUpperInvariant())
            {
                if ((ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9'))
                {
                    sb.Append(ch);
                    prevUnderscore = false;
                }
                else if (!prevUnderscore && sb.Length > 0)
                {
                    sb.Append('_');
                    prevUnderscore = true;
                }
            }
            string clean = sb.ToString().Trim('_');
            if (string.IsNullOrEmpty(clean)) clean = "ITEM";
            return prefix + "_" + clean;
        }

        private static void DetectExeInfo(string exePath, out string displayName, out string silentArgs, out string kindKey)
        {
            displayName = Path.GetFileNameWithoutExtension(exePath);
            silentArgs = "";
            kindKey = "scan.manual";

            try
            {
                var ver = FileVersionInfo.GetVersionInfo(exePath);
                if (!string.IsNullOrWhiteSpace(ver.ProductName)) displayName = ver.ProductName.Trim();
                string meta = (ver.Comments ?? "") + " " + (ver.FileDescription ?? "") + " " + (ver.CompanyName ?? "");
                if (meta.IndexOf("Inno Setup", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    silentArgs = "/VERYSILENT /NORESTART";
                    kindKey = "scan.inno";
                    return;
                }
                if (meta.IndexOf("Nullsoft", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    meta.IndexOf("NSIS", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    silentArgs = "/S";
                    kindKey = "scan.nsis";
                    return;
                }
            }
            catch { }

            try
            {
                using (var fs = File.OpenRead(exePath))
                {
                    int headLen = (int)Math.Min(fs.Length, 1048576);
                    byte[] buf = new byte[headLen];
                    fs.Read(buf, 0, headLen);
                    string scan = Encoding.ASCII.GetString(buf);

                    if (fs.Length > headLen)
                    {
                        int tailLen = (int)Math.Min(fs.Length - headLen, 524288);
                        fs.Seek(-tailLen, SeekOrigin.End);
                        byte[] tbuf = new byte[tailLen];
                        fs.Read(tbuf, 0, tailLen);
                        scan += "\n" + Encoding.ASCII.GetString(tbuf);
                    }

                    if (scan.IndexOf("Inno Setup", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        scan.IndexOf("jrsoftware.org", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        silentArgs = "/VERYSILENT /NORESTART";
                        kindKey = "scan.inno";
                    }
                    else if (scan.IndexOf("Nullsoft.NSIS", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             scan.IndexOf("Nullsoft Install System", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        silentArgs = "/S";
                        kindKey = "scan.nsis";
                    }
                }
            }
            catch { }
        }

        private static bool WildcardMatch(string text, string pattern)
        {
            string regexPat = "^" + Regex.Escape(pattern).Replace(@"\*", ".*").Replace(@"\?", ".") + "$";
            return Regex.IsMatch(text, regexPat, RegexOptions.IgnoreCase);
        }

        public static List<AppItem> DiscoverUsbItems(string setupDir, Manifest manifest)
        {
            var knownNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "apps.json", "SelectApps.ps1", "DeployApps.ps1", "RunSetup.bat",
                "unattend.xml", "unattendNo.xml", "SetupConfig.json"
            };
            var knownPatterns = new List<string>();

            foreach (var it in manifest.items)
            {
                var paths = new List<string>();
                if (it.copy != null) paths.AddRange(it.copy);
                if (it.variants != null) paths.AddRange(it.variants.Select(v => v.file));
                if (!string.IsNullOrEmpty(it.installer)) paths.Add(it.installer);
                if (!string.IsNullOrEmpty(it.offlineInstaller)) paths.Add(it.offlineInstaller);
                if (!string.IsNullOrEmpty(it.onlineInstaller)) paths.Add(it.onlineInstaller);

                foreach (string p in paths)
                {
                    if (string.IsNullOrWhiteSpace(p)) continue;
                    string top = p.Split(new[] { '\\', '/' })[0];
                    if (top.Contains("*") || top.Contains("?")) knownPatterns.Add(top);
                    else knownNames.Add(top);
                }
            }

            Func<string, bool> isKnown = name =>
                knownNames.Contains(name) || knownPatterns.Any(pat => WildcardMatch(name, pat));

            var usedIds = new HashSet<string>(manifest.items.Select(i => i.id), StringComparer.OrdinalIgnoreCase);
            var discovered = new List<AppItem>();
            var fontExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".ttf", ".otf", ".ttc", ".fon" };

            foreach (string dirPath in Directory.GetDirectories(setupDir).OrderBy(d => d))
            {
                string dirName = Path.GetFileName(dirPath);
                if (isKnown(dirName)) continue;

                int fontCount = 0;
                try
                {
                    foreach (string f in Directory.EnumerateFiles(dirPath, "*.*", SearchOption.AllDirectories))
                    {
                        if (fontExts.Contains(Path.GetExtension(f))) fontCount++;
                    }
                }
                catch { }

                if (fontCount > 0)
                {
                    string id = GetSafeId("AUTO_FONT", dirName);
                    while (usedIds.Contains(id)) id += "_1";
                    usedIds.Add(id);

                    discovered.Add(new AppItem
                    {
                        id = id,
                        name = dirName,
                        group = "app",
                        phase = "main",
                        defaultChecked = false,
                        copy = new List<string> { dirName },
                        type = "fonts",
                        sourceDir = dirName,
                        isDynamic = true
                    });
                    continue;
                }

                var subMsis = Directory.GetFiles(dirPath, "*.msi", SearchOption.TopDirectoryOnly).OrderBy(x => x).ToList();
                if (subMsis.Count > 0)
                {
                    string id = GetSafeId("AUTO_MSI", dirName);
                    while (usedIds.Contains(id)) id += "_1";
                    usedIds.Add(id);

                    if (subMsis.Count == 1)
                    {
                        string fn = Path.GetFileName(subMsis[0]);
                        discovered.Add(new AppItem
                        {
                            id = id,
                            name = Path.GetFileNameWithoutExtension(fn),
                            group = "app",
                            phase = "main",
                            defaultChecked = false,
                            copy = new List<string> { dirName },
                            type = "msi",
                            installer = Path.Combine(dirName, fn),
                            args = "/qn /norestart",
                            isDynamic = true
                        });
                    }
                    else
                    {
                        discovered.Add(new AppItem
                        {
                            id = id,
                            name = dirName,
                            group = "app",
                            phase = "main",
                            defaultChecked = false,
                            copy = new List<string> { dirName },
                            variants = subMsis.Select(m => new VariantDef
                            {
                                label = Path.GetFileNameWithoutExtension(m),
                                file = Path.Combine(dirName, Path.GetFileName(m))
                            }).ToList(),
                            type = "msi",
                            args = "/qn /norestart",
                            isDynamic = true
                        });
                    }
                    continue;
                }

                var subExes = Directory.GetFiles(dirPath, "*.exe", SearchOption.TopDirectoryOnly).OrderBy(x => x).ToList();
                if (subExes.Count > 0)
                {
                    string id = GetSafeId("AUTO_EXE", dirName);
                    while (usedIds.Contains(id)) id += "_1";
                    usedIds.Add(id);

                    if (subExes.Count == 1)
                    {
                        string fn = Path.GetFileName(subExes[0]);
                        string dName, sArgs, kindKey;
                        DetectExeInfo(subExes[0], out dName, out sArgs, out kindKey);
                        discovered.Add(new AppItem
                        {
                            id = id,
                            name = dName,
                            group = "app",
                            phase = "main",
                            defaultChecked = false,
                            copy = new List<string> { dirName },
                            type = "auto_exe",
                            installer = Path.Combine(dirName, fn),
                            args = sArgs,
                            isDynamic = true
                        });
                    }
                    else
                    {
                        var vList = new List<VariantDef>();
                        foreach (string exe in subExes)
                        {
                            string dName, sArgs, kindKey;
                            DetectExeInfo(exe, out dName, out sArgs, out kindKey);
                            vList.Add(new VariantDef
                            {
                                label = Path.GetFileNameWithoutExtension(exe),
                                file = Path.Combine(dirName, Path.GetFileName(exe)),
                                args = sArgs
                            });
                        }
                        discovered.Add(new AppItem
                        {
                            id = id,
                            name = dirName,
                            group = "app",
                            phase = "main",
                            defaultChecked = false,
                            copy = new List<string> { dirName },
                            variants = vList,
                            type = "auto_exe",
                            isDynamic = true
                        });
                    }
                }
            }

            foreach (string filePath in Directory.GetFiles(setupDir).OrderBy(f => f))
            {
                string fn = Path.GetFileName(filePath);
                if (isKnown(fn)) continue;
                string ext = Path.GetExtension(fn).ToLowerInvariant();

                if (ext == ".msi")
                {
                    string id = GetSafeId("AUTO_MSI", Path.GetFileNameWithoutExtension(fn));
                    while (usedIds.Contains(id)) id += "_1";
                    usedIds.Add(id);

                    discovered.Add(new AppItem
                    {
                        id = id,
                        name = Path.GetFileNameWithoutExtension(fn),
                        group = "app",
                        phase = "main",
                        defaultChecked = false,
                        copy = new List<string> { fn },
                        type = "msi",
                        installer = fn,
                        args = "/qn /norestart",
                        isDynamic = true
                    });
                }
                else if (ext == ".exe")
                {
                    string dName, sArgs, kindKey;
                    DetectExeInfo(filePath, out dName, out sArgs, out kindKey);
                    string id = GetSafeId("AUTO_EXE", Path.GetFileNameWithoutExtension(fn));
                    while (usedIds.Contains(id)) id += "_1";
                    usedIds.Add(id);

                    discovered.Add(new AppItem
                    {
                        id = id,
                        name = dName,
                        group = "app",
                        phase = "main",
                        defaultChecked = false,
                        copy = new List<string> { fn },
                        type = "auto_exe",
                        installer = fn,
                        args = sArgs,
                        isDynamic = true
                    });
                }
            }

            return discovered;
        }

        private static AppItem CloneWithAvailableFiles(AppItem item, string setupDir)
        {
            if (item.group != "app") return item;

            if (item.variants != null && item.variants.Count > 0)
            {
                var availVars = item.variants
                    .Where(v => !string.IsNullOrEmpty(v.file) && File.Exists(Path.Combine(setupDir, v.file)))
                    .ToList();
                if (availVars.Count == 0) return null;

                return new AppItem
                {
                    id = item.id, name = item.name, name_en = item.name_en, desc = item.desc, desc_en = item.desc_en,
                    group = item.group, phase = item.phase,
                    defaultChecked = item.defaultChecked, copy = item.copy, variants = availVars,
                    type = item.type, installer = item.installer, offlineInstaller = item.offlineInstaller,
                    onlineInstaller = item.onlineInstaller, msp = item.msp, args = item.args,
                    targetDir = item.targetDir, sourceDir = item.sourceDir, postCopy = item.postCopy,
                    checkPaths = item.checkPaths, isDynamic = item.isDynamic
                };
            }

            if (item.type == "chrome")
            {
                bool hasChrome = ConfigService.FindFileInDir(setupDir, item.offlineInstaller) != null ||
                                 ConfigService.FindFileInDir(setupDir, item.onlineInstaller) != null;
                return hasChrome ? item : null;
            }

            if (item.type == "fonts")
            {
                return Directory.Exists(Path.Combine(setupDir, item.sourceDir ?? "")) ? item : null;
            }

            if (!string.IsNullOrEmpty(item.installer))
            {
                return ConfigService.FindFileInDir(setupDir, item.installer) != null ? item : null;
            }

            return item;
        }

        public static List<AppItem> BuildDisplayItems(Manifest manifest, string setupDir, bool allowSysprep)
        {
            var list = new List<AppItem>();
            foreach (var mItem in manifest.items)
            {
                var avail = CloneWithAvailableFiles(mItem, setupDir);
                if (avail != null) list.Add(avail);
            }
            list.AddRange(DiscoverUsbItems(setupDir, manifest));
            if (allowSysprep)
            {
                list.Insert(0, new AppItem
                {
                    id = "RUN_SYSPREP",
                    name = "Bypass Windows (OOBE)",
                    name_en = "Bypass Windows (OOBE)",
                    group = "system",
                    defaultChecked = false
                });
            }
            list.Add(new AppItem
            {
                id = "RUN_PRINTER",
                name = L.T("prt.opt_name", false),
                name_en = L.T("prt.opt_name", true),
                group = "system",
                defaultChecked = false
            });
            return list;
        }
    }
}
