using System;
using System.Collections.Generic;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using Microsoft.Win32;
using USBDeploy.Models;

namespace USBDeploy.Services
{
    public static class FontInstaller
    {
        public static void InstallFonts(
            AppItem item,
            string workDir,
            Action<string, string, string> setRowUi,
            Action<string, string, string, string, string> setResult)
        {
            string dispName = item.GetDisplayName(L.IsEn);
            string fontSrc = Path.Combine(workDir, item.sourceDir);
            if (!Directory.Exists(fontSrc))
            {
                setResult(item.id, dispName, "ERROR", L.T("fnt.no_dir"), fontSrc);
                return;
            }

            var fontExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".ttf", ".otf", ".ttc", ".fon" };
            var files = Directory.EnumerateFiles(fontSrc, "*.*", SearchOption.AllDirectories)
                .Where(f => fontExts.Contains(Path.GetExtension(f))).ToList();

            if (files.Count == 0)
            {
                setResult(item.id, dispName, "ERROR", L.T("fnt.no_files"), fontSrc);
                return;
            }

            int installed = 0, existed = 0, failed = 0, idx = 0;
            using (var regKey = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts", true))
            {
                foreach (string srcFile in files)
                {
                    idx++;
                    if (idx % 250 == 0)
                    {
                        setRowUi(item.id, "INSTALLING", L.F("fnt.progress", idx, files.Count));
                    }

                    string fn = Path.GetFileName(srcFile);
                    string ext = Path.GetExtension(fn).ToLowerInvariant();
                    string dstFile = Path.Combine(@"C:\Windows\Fonts", fn);

                    if (File.Exists(dstFile)) { existed++; continue; }

                    try
                    {
                        File.Copy(srcFile, dstFile, true);
                        string disp = Path.GetFileNameWithoutExtension(fn);
                        if (ext == ".ttf" || ext == ".otf" || ext == ".ttc")
                        {
                            using (var pfc = new PrivateFontCollection())
                            {
                                try
                                {
                                    pfc.AddFontFile(dstFile);
                                    if (pfc.Families.Length > 0 && !string.IsNullOrWhiteSpace(pfc.Families[0].Name))
                                        disp = pfc.Families[0].Name;
                                }
                                catch { }
                            }
                        }

                        string suffix = ext == ".otf" ? " (OpenType)" : (ext == ".fon" ? "" : " (TrueType)");
                        string regName = disp + suffix;
                        object cur = regKey.GetValue(regName);
                        if (cur != null && !string.Equals(cur.ToString(), fn, StringComparison.OrdinalIgnoreCase))
                            regName = Path.GetFileNameWithoutExtension(fn) + suffix;

                        regKey.SetValue(regName, fn, RegistryValueKind.String);
                        NativeMethods.AddFontResourceW(dstFile);
                        installed++;
                    }
                    catch { failed++; }
                }
            }

            UIntPtr dummy;
            NativeMethods.SendMessageTimeoutW(new IntPtr(0xffff), 0x001D, UIntPtr.Zero, null, 2, 1000, out dummy);

            if (failed > 0)
                setResult(item.id, dispName, "FAILED", L.F("fnt.fail", installed, existed, failed), fontSrc);
            else if (installed == 0 && existed == files.Count)
                setResult(item.id, dispName, "SKIPPED", L.F("fnt.existed", files.Count), "");
            else
                setResult(item.id, dispName, "SUCCESS", L.F("fnt.ok", installed, existed), "");
        }
    }
}
