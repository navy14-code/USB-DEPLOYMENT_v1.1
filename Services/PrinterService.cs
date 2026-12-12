using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace USBDeploy.Services
{
    public class DetectedPrinterInfo
    {
        public string ModelName { get; set; }
        public string RawDeviceName { get; set; }
        public string HardwareId { get; set; }
        public string PortName { get; set; }
        public string InstalledPrinterName { get; set; }
        public string DriverName { get; set; }
        public bool HasInstalledPrinter { get; set; }
        public bool IsGenericDriver { get; set; }
        public bool IsGenericHardwareOnly { get; set; }
        public string OsLabel { get; set; }
        public bool IsLan { get; set; }
        public string IpAddress { get; set; }
        public string Ipv6Address { get; set; }
        public string DeviceUuid { get; set; }
        public bool IsPort9100Open { get; set; }
    }

    public static class PrinterService
    {
        private static readonly Guid DownloadsFolderGuid = new Guid("374DE290-123F-4565-9164-39C4925E467B");

        private static readonly HashSet<string> SupportedExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".cab", ".exe", ".msi", ".zip", ".rar", ".7z", ".inf"
        };

        private static readonly HashSet<string> TempExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".crdownload", ".part", ".tmp", ".opdownload", ".partial", ".download"
        };

        private static readonly string[] GenericHwTerms =
        {
            "usb printing support",
            "unknown device",
            "ieee-1284",
            "no printer attached",
            "usb composite device"
        };

        private static readonly string[] VirtualPrinterTerms =
        {
            "microsoft print to pdf",
            "microsoft xps document writer",
            "onenote",
            "fax",
            "send to onenote",
            "anydesk printer",
            "foxit",
            "adobe pdf"
        };

        public static string GetOsLabel()
        {
            string arch = Environment.Is64BitOperatingSystem ? "64-bit" : "32-bit";
            try
            {
                using (var rk = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", false))
                {
                    if (rk != null)
                    {
                        string prod = rk.GetValue("ProductName") as string;
                        string curBuildStr = rk.GetValue("CurrentBuildNumber") as string;
                        int build;
                        if (!string.IsNullOrEmpty(prod) && int.TryParse(curBuildStr, out build) && build >= 22000)
                            prod = prod.Replace("Windows 10", "Windows 11");
                        if (!string.IsNullOrEmpty(prod)) return prod + " " + arch;
                    }
                }
            }
            catch { }
            return "Windows " + arch;
        }

        public static string GetDownloadsFolder()
        {
            IntPtr pPath = IntPtr.Zero;
            try
            {
                Guid g = DownloadsFolderGuid;
                if (NativeMethods.SHGetKnownFolderPath(g, 0, IntPtr.Zero, out pPath) == 0 && pPath != IntPtr.Zero)
                {
                    string path = Marshal.PtrToStringUni(pPath);
                    if (!string.IsNullOrEmpty(path) && Directory.Exists(path)) return path;
                }
            }
            catch { }
            finally
            {
                if (pPath != IntPtr.Zero) Marshal.FreeCoTaskMem(pPath);
            }

            string fallback = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            return Directory.Exists(fallback) ? fallback : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        }

        private static string CleanPnpName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string s = raw.Trim();
            int semi = s.LastIndexOf(';');
            if (s.StartsWith("@", StringComparison.Ordinal) && semi >= 0 && semi + 1 < s.Length)
                s = s.Substring(semi + 1).Trim();
            return s;
        }

        private static bool IsGenericHardwareName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return true;
            string low = name.ToLowerInvariant();
            return GenericHwTerms.Any(t => low.Contains(t));
        }

        private static bool IsGenericPrinterDriver(string driverName)
        {
            if (string.IsNullOrWhiteSpace(driverName)) return false;
            string low = driverName.ToLowerInvariant();
            return low.Contains("ipp") || low.Contains("class driver") || low.Contains("generic");
        }

        private static bool IsVirtualPrinter(string printerName, string portName)
        {
            string lowName = (printerName ?? "").ToLowerInvariant();
            string lowPort = (portName ?? "").ToLowerInvariant();
            if (lowPort.StartsWith("portprompt") || lowPort.StartsWith("file:") || lowPort.StartsWith("shrfax") || lowPort.StartsWith("nul"))
                return true;
            return VirtualPrinterTerms.Any(v => lowName.Contains(v));
        }

        public static List<DetectedPrinterInfo> ScanUsbPrinters()
        {
            string osLabel = GetOsLabel();
            var installedList = new List<DetectedPrinterInfo>();

            try
            {
                using (var searcher = new ManagementObjectSearcher("SELECT Name, PortName, DriverName, WorkOffline, Local FROM Win32_Printer"))
                {
                    foreach (ManagementObject mo in searcher.Get())
                    {
                        string name = mo["Name"] as string ?? "";
                        string port = mo["PortName"] as string ?? "";
                        string drv = mo["DriverName"] as string ?? "";
                        bool isUsbPort = port.StartsWith("USB", StringComparison.OrdinalIgnoreCase);

                        if (!isUsbPort) continue;
                        if (IsVirtualPrinter(name, port)) continue;

                        installedList.Add(new DetectedPrinterInfo
                        {
                            ModelName = name,
                            RawDeviceName = name,
                            HardwareId = "Port:" + port,
                            PortName = port,
                            InstalledPrinterName = name,
                            DriverName = drv,
                            HasInstalledPrinter = true,
                            IsGenericDriver = IsGenericPrinterDriver(drv),
                            IsGenericHardwareOnly = false,
                            OsLabel = osLabel
                        });
                    }
                }
            }
            catch { }

            var pnpRaw = new List<DetectedPrinterInfo>();
            try
            {
                using (var searcher = new ManagementObjectSearcher(
                    "SELECT Name, DeviceID, PNPClass, Service, HardwareID FROM Win32_PnPEntity WHERE DeviceID LIKE 'USBPRINT%' OR PNPClass='Printer' OR Service='usbprint'"))
                {
                    foreach (ManagementObject mo in searcher.Get())
                    {
                        string devId = mo["DeviceID"] as string ?? "";
                        // Only physical USB printer nodes; skip software print queues (SWD\PRINTENUM, WSD, ROOT...)
                        if (!devId.StartsWith("USBPRINT\\", StringComparison.OrdinalIgnoreCase) &&
                            !devId.StartsWith("USB\\", StringComparison.OrdinalIgnoreCase))
                            continue;
                        string rawName = CleanPnpName(mo["Name"] as string ?? "");
                        var hwIds = mo["HardwareID"] as string[];
                        string hw = (hwIds != null && hwIds.Length > 0) ? hwIds[0] : devId;
                        bool genericHw = IsGenericHardwareName(rawName);

                        pnpRaw.Add(new DetectedPrinterInfo
                        {
                            ModelName = genericHw ? "" : rawName,
                            RawDeviceName = string.IsNullOrEmpty(rawName) ? "USB Printing Support" : rawName,
                            HardwareId = hw,
                            PortName = "USB",
                            HasInstalledPrinter = false,
                            IsGenericHardwareOnly = genericHw,
                            OsLabel = osLabel
                        });
                    }
                }
            }
            catch { }

            // Merge PnP entries with already installed USB printers
            var results = new List<DetectedPrinterInfo>();
            results.AddRange(installedList);

            foreach (var p in pnpRaw)
            {
                // Ignore pure "USB Printing Support" parent node if a specific named USB printer/USBPRINT device already exists
                if (p.IsGenericHardwareOnly && (installedList.Count > 0 || pnpRaw.Any(x => !x.IsGenericHardwareOnly)))
                    continue;

                bool alreadyInInstalled = installedList.Any(ins =>
                    !string.IsNullOrEmpty(p.ModelName) &&
                    (ins.InstalledPrinterName.IndexOf(p.ModelName, StringComparison.OrdinalIgnoreCase) >= 0 ||
                     p.ModelName.IndexOf(ins.InstalledPrinterName, StringComparison.OrdinalIgnoreCase) >= 0));

                if (!alreadyInInstalled)
                    results.Add(p);
            }

            return results;
        }

        public static string BuildDriverSearchUrl(string modelQuery)
        {
            string clean = (modelQuery ?? "").Trim();
            string low = clean.ToLowerInvariant();
            string enc = Uri.EscapeDataString(clean);
            string archTerm = Environment.Is64BitOperatingSystem ? "Windows 11 64-bit" : "Windows 10 32-bit";

            if (low.Contains("brother"))
                return "https://support.brother.com/g/b/productsearch.aspx?c=vn&lang=vi&q=" + enc;
            if (low.Contains("hp") || low.Contains("hewlett") || low.Contains("laserjet") || low.Contains("deskjet") || low.Contains("neverstop"))
                return "https://www.google.com/search?q=" + Uri.EscapeDataString(clean + " offline basic driver " + archTerm);
            if (low.Contains("canon") || low.Contains("lbp") || low.Contains("pixma"))
                return "https://www.google.com/search?q=" + Uri.EscapeDataString(clean + " offline driver " + archTerm) + "+site:canon.com.vn+OR+site:canon-asia.com";
            if (low.Contains("epson"))
                return "https://www.google.com/search?q=" + Uri.EscapeDataString(clean + " offline driver download") + "+site:epson.com+OR+site:epson.com.vn";

            return "https://www.google.com/search?q=" + Uri.EscapeDataString(clean + " printer offline basic driver " + archTerm);
        }

        public static string BuildMsCatalogSearchUrl(string modelQuery)
        {
            string clean = (modelQuery ?? "").Trim();
            return "https://www.catalog.update.microsoft.com/Search.aspx?q=" + Uri.EscapeDataString(clean);
        }

        public static bool IsSupportedPackageFile(string path)
        {
            string ext = Path.GetExtension(path ?? "");
            return SupportedExts.Contains(ext);
        }

        public static bool IsTempDownloadFile(string path)
        {
            string ext = Path.GetExtension(path ?? "");
            return string.IsNullOrEmpty(ext) || TempExts.Contains(ext);
        }

        public static bool WaitForFileReady(string filePath, int timeoutMs = 25000)
        {
            DateTime deadline = DateTime.Now.AddMilliseconds(timeoutMs);
            long lastLen = -1;
            int stableCount = 0;

            while (DateTime.Now < deadline)
            {
                try
                {
                    if (File.Exists(filePath))
                    {
                        var fi = new FileInfo(filePath);
                        if (fi.Length > 0 && fi.Length == lastLen)
                        {
                            stableCount++;
                            if (stableCount >= 2)
                            {
                                using (File.Open(filePath, FileMode.Open, FileAccess.Read, FileShare.None))
                                {
                                    return true;
                                }
                            }
                        }
                        else
                        {
                            stableCount = 0;
                            lastLen = fi.Length;
                        }
                    }
                }
                catch { }
                Thread.Sleep(450);
            }
            return File.Exists(filePath);
        }

        private static string FindArchiveExtractor()
        {
            var candidates = new[]
            {
                @"C:\Program Files\WinRAR\WinRAR.exe",
                @"C:\Program Files (x86)\WinRAR\WinRAR.exe",
                @"C:\Program Files\WinRAR\UnRAR.exe",
                @"C:\Program Files\7-Zip\7z.exe",
                @"C:\Program Files (x86)\7-Zip\7z.exe"
            };
            return candidates.FirstOrDefault(File.Exists);
        }

        public static bool InstallDownloadedPackage(string filePath, Action<string> onProgress, out string errorMsg)
        {
            List<string> dummy;
            return InstallDownloadedPackageInternal(filePath, "", onProgress, false, out dummy, out errorMsg);
        }

        private static bool InstallDownloadedPackageInternal(
            string filePath,
            string modelHint,
            Action<string> onProgress,
            bool registerInfModelsForLan,
            out List<string> registeredDriverNames,
            out string errorMsg)
        {
            errorMsg = "";
            registeredDriverNames = new List<string>();
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                errorMsg = L.T("inst.no_exe");
                return false;
            }

            string ext = Path.GetExtension(filePath).ToLowerInvariant();
            string fileName = Path.GetFileName(filePath);

            try
            {
                if (ext == ".inf")
                {
                    if (onProgress != null) onProgress(L.T("prt.step_running_inf"));
                    int rc = ConfigService.RunCommandCapture("pnputil.exe", string.Format("/add-driver \"{0}\" /install", filePath));
                    if (rc != 0 && rc != 3010 && rc != 259)
                    {
                        errorMsg = L.T("prt.err_inf_failed");
                        return false;
                    }
                    if (registerInfModelsForLan)
                        RegisterInfDriversFromFiles(new[] { filePath }, modelHint, registeredDriverNames);
                    return true;
                }

                if (ext == ".msi")
                {
                    if (onProgress != null) onProgress(L.F("prt.step_running_exe", fileName));
                    int rc = RunVisibleWait("msiexec.exe", string.Format("/i \"{0}\"", filePath));
                    if (rc != 0 && rc != 3010 && rc != 1641)
                    {
                        errorMsg = L.F("prt.err_install_code", rc);
                        return false;
                    }
                    return true;
                }

                if (ext == ".exe")
                {
                    if (onProgress != null) onProgress(L.F("prt.step_running_exe", fileName));
                    int rc = RunVisibleWait(filePath, "");
                    if (rc != 0 && rc != 3010 && rc != 1641)
                    {
                        errorMsg = L.F("prt.err_install_code", rc);
                        return false;
                    }
                    return true;
                }

                if (ext == ".cab" || ext == ".zip" || ext == ".rar" || ext == ".7z")
                {
                    if (onProgress != null) onProgress(L.F("prt.step_extracting", fileName));
                    string extractDir = Path.Combine(Path.GetTempPath(), "USBDeploy_Printer_" + DateTime.Now.ToString("yyyyMMddHHmmss"));
                    Directory.CreateDirectory(extractDir);
                    try
                    {
                        if (ext == ".cab")
                        {
                            ConfigService.RunCommandCapture("expand.exe", string.Format("-F:* \"{0}\" \"{1}\"", filePath, extractDir));
                        }
                        else if (ext == ".zip")
                        {
                            ZipFile.ExtractToDirectory(filePath, extractDir);
                        }
                        else
                        {
                            string tool = FindArchiveExtractor();
                            if (tool == null)
                            {
                                errorMsg = L.F("prt.err_no_extract_tool", fileName);
                                return false;
                            }
                            string args = tool.EndsWith("7z.exe", StringComparison.OrdinalIgnoreCase)
                                ? string.Format("x -y -o\"{0}\" \"{1}\"", extractDir, filePath)
                                : string.Format("x -y \"{0}\" \"{1}\\\\\"", filePath, extractDir);
                            ConfigService.RunCommandCapture(tool, args);
                        }

                        return InstallFromExtractedFolder(extractDir, modelHint, onProgress, registerInfModelsForLan, registeredDriverNames, out errorMsg);
                    }
                    finally
                    {
                        try { if (Directory.Exists(extractDir)) Directory.Delete(extractDir, true); } catch { }
                    }
                }
            }
            catch (Exception ex)
            {
                errorMsg = ex.Message;
                return false;
            }

            errorMsg = L.T("prt.err_no_setup_or_inf");
            return false;
        }

        private static bool InstallFromExtractedFolder(
            string dir,
            string modelHint,
            Action<string> onProgress,
            bool registerInfModelsForLan,
            List<string> registeredDriverNames,
            out string errorMsg)
        {
            errorMsg = "";
            var allExes = Directory.EnumerateFiles(dir, "*.exe", SearchOption.AllDirectories)
                .Where(f => Path.GetFileName(f).IndexOf("uninst", StringComparison.OrdinalIgnoreCase) < 0)
                .ToList();

            string setupExe = allExes.FirstOrDefault(f => string.Equals(Path.GetFileName(f), "Setup64.exe", StringComparison.OrdinalIgnoreCase))
                           ?? allExes.FirstOrDefault(f => string.Equals(Path.GetFileName(f), "Setup.exe", StringComparison.OrdinalIgnoreCase))
                           ?? allExes.FirstOrDefault(f => string.Equals(Path.GetFileName(f), "Install.exe", StringComparison.OrdinalIgnoreCase))
                           ?? allExes.FirstOrDefault(f => Path.GetFileName(f).StartsWith("dpinst", StringComparison.OrdinalIgnoreCase))
                           ?? (allExes.Count == 1 ? allExes[0] : null);

            if (setupExe != null)
            {
                if (onProgress != null) onProgress(L.F("prt.step_running_exe", Path.GetFileName(setupExe)));
                int rc = RunVisibleWait(setupExe, "");
                if (rc != 0 && rc != 3010 && rc != 1641)
                {
                    errorMsg = L.F("prt.err_install_code", rc);
                    return false;
                }
                return true;
            }

            var msis = Directory.EnumerateFiles(dir, "*.msi", SearchOption.AllDirectories).ToList();
            if (msis.Count > 0)
            {
                if (onProgress != null) onProgress(L.F("prt.step_running_exe", Path.GetFileName(msis[0])));
                int rc = RunVisibleWait("msiexec.exe", string.Format("/i \"{0}\"", msis[0]));
                if (rc != 0 && rc != 3010 && rc != 1641)
                {
                    errorMsg = L.F("prt.err_install_code", rc);
                    return false;
                }
                return true;
            }

            var infs = Directory.EnumerateFiles(dir, "*.inf", SearchOption.AllDirectories).ToList();
            if (infs.Count > 0)
            {
                if (onProgress != null) onProgress(L.T("prt.step_running_inf"));
                bool anyOk = false;
                foreach (string inf in infs)
                {
                    int rc = ConfigService.RunCommandCapture("pnputil.exe", string.Format("/add-driver \"{0}\" /install", inf));
                    if (rc == 0 || rc == 3010 || rc == 259) anyOk = true;
                }
                if (!anyOk)
                {
                    errorMsg = L.T("prt.err_inf_failed");
                    return false;
                }
                if (registerInfModelsForLan)
                    RegisterInfDriversFromFiles(infs, modelHint, registeredDriverNames);
                return true;
            }

            errorMsg = L.T("prt.err_no_setup_or_inf");
            return false;
        }

        private static int RunVisibleWait(string exe, string args)
        {
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                Arguments = args ?? "",
                UseShellExecute = true
            };
            using (var p = Process.Start(psi))
            {
                p.WaitForExit();
                return p.ExitCode;
            }
        }

        public static DetectedPrinterInfo WaitForInstalledUsbPrinter(string nameHint, int waitSeconds = 18)
        {
            for (int i = 0; i < waitSeconds; i++)
            {
                var found = ScanUsbPrinters().Where(p => p.HasInstalledPrinter).ToList();
                if (found.Count > 0)
                {
                    if (!string.IsNullOrWhiteSpace(nameHint))
                    {
                        var tokens = nameHint.Split(new[] { ' ', '-', '_' }, StringSplitOptions.RemoveEmptyEntries);
                        var best = found.FirstOrDefault(f => tokens.Any(tk =>
                            tk.Length >= 3 && f.InstalledPrinterName.IndexOf(tk, StringComparison.OrdinalIgnoreCase) >= 0));
                        if (best != null) return best;
                    }
                    return found[0];
                }
                Thread.Sleep(1000);
            }
            return null;
        }

        public static bool SetDefaultAndPrintTestPage(string printerName, out string errorMsg)
        {
            errorMsg = "";
            try
            {
                using (var rk = Registry.CurrentUser.CreateSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Windows"))
                {
                    if (rk != null) rk.SetValue("LegacyDefaultPrinterMode", 1, RegistryValueKind.DWord);
                }
            }
            catch { }

            int rcDef = ConfigService.RunCommandCapture("rundll32.exe",
                string.Format("printui.dll,PrintUIEntry /y /n \"{0}\"", printerName));
            if (rcDef != 0)
            {
                errorMsg = L.F("prt.err_print_cmd", rcDef);
                return false;
            }

            int rcTest = ConfigService.RunCommandCapture("rundll32.exe",
                string.Format("printui.dll,PrintUIEntry /k /n \"{0}\"", printerName));
            if (rcTest != 0)
            {
                errorMsg = L.F("prt.err_print_cmd", rcTest);
                return false;
            }

            return true;
        }

        // ===================== LAN (IP) PRINTER SUPPORT =====================

        public static string GetLocalSubnetPrefix()
        {
            string fallback = null;
            try
            {
                var skipTerms = new[] { "vmware", "virtualbox", "hyper-v", "wsl", "vethernet", "tap-", "tailscale", "zerotier", "loopback" };
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;

                    string meta = ((ni.Name ?? "") + " " + (ni.Description ?? "")).ToLowerInvariant();
                    if (skipTerms.Any(t => meta.Contains(t))) continue;

                    var props = ni.GetIPProperties();
                    if (props == null) continue;
                    bool hasGateway = props.GatewayAddresses != null && props.GatewayAddresses.Count > 0;

                    foreach (var ua in props.UnicastAddresses)
                    {
                        if (ua.Address == null || ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        string ip = ua.Address.ToString();
                        if (ip.StartsWith("127.") || ip.StartsWith("169.254.")) continue;
                        int lastDot = ip.LastIndexOf('.');
                        if (lastDot <= 0) continue;
                        string prefix = ip.Substring(0, lastDot);
                        if (hasGateway) return prefix;
                        if (fallback == null) fallback = prefix;
                    }
                }
            }
            catch { }
            return fallback;
        }

        private static void GetActiveNetworkEndpoints(
            out List<IPAddress> ipv4Locals,
            out List<Tuple<IPAddress, int>> ipv6Locals,
            out int defaultScopeId,
            out HashSet<string> localIpStrings)
        {
            ipv4Locals = new List<IPAddress>();
            ipv6Locals = new List<Tuple<IPAddress, int>>();
            defaultScopeId = 0;
            localIpStrings = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var ipv4NoGw = new List<IPAddress>();

            try
            {
                var skipTerms = new[] { "vmware", "virtualbox", "hyper-v", "wsl", "vethernet", "tap-", "tailscale", "zerotier", "loopback" };
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;

                    string meta = ((ni.Name ?? "") + " " + (ni.Description ?? "")).ToLowerInvariant();
                    if (skipTerms.Any(t => meta.Contains(t))) continue;

                    var props = ni.GetIPProperties();
                    if (props == null) continue;
                    bool hasGateway = props.GatewayAddresses != null && props.GatewayAddresses.Count > 0;

                    int v6Scope = 0;
                    try
                    {
                        var v6Props = props.GetIPv6Properties();
                        if (v6Props != null) v6Scope = v6Props.Index;
                    }
                    catch { }

                    foreach (var ua in props.UnicastAddresses)
                    {
                        if (ua.Address == null) continue;
                        if (ua.Address.AddressFamily == AddressFamily.InterNetwork)
                        {
                            string ip = ua.Address.ToString();
                            if (ip.StartsWith("127.") || ip.StartsWith("169.254.")) continue;
                            localIpStrings.Add(ip);
                            if (hasGateway) ipv4Locals.Add(ua.Address);
                            else ipv4NoGw.Add(ua.Address);
                        }
                        else if (ua.Address.AddressFamily == AddressFamily.InterNetworkV6)
                        {
                            string cleanV6;
                            AddressFamily fam;
                            if (TryParseIpForDisplay(ua.Address.ToString(), out cleanV6, out fam))
                                localIpStrings.Add(cleanV6);

                            if (ua.Address.IsIPv6LinkLocal)
                            {
                                int sc = v6Scope > 0 ? v6Scope : (int)ua.Address.ScopeId;
                                if (defaultScopeId == 0 && sc > 0) defaultScopeId = sc;
                                ipv6Locals.Add(Tuple.Create(ua.Address, sc));
                            }
                        }
                    }
                }
            }
            catch { }

            if (ipv4Locals.Count == 0 && ipv4NoGw.Count > 0)
                ipv4Locals.AddRange(ipv4NoGw);
        }

        private static int GetDefaultIpv6ScopeId()
        {
            List<IPAddress> v4;
            List<Tuple<IPAddress, int>> v6;
            int sc;
            HashSet<string> locals;
            GetActiveNetworkEndpoints(out v4, out v6, out sc, out locals);
            return sc;
        }

        private static bool TryParseIpForDisplay(string raw, out string cleanIp, out AddressFamily family)
        {
            cleanIp = "";
            family = AddressFamily.Unknown;
            if (string.IsNullOrWhiteSpace(raw)) return false;

            string s = raw.Trim();
            if (s.StartsWith("[") && s.EndsWith("]") && s.Length > 2)
                s = s.Substring(1, s.Length - 2).Trim();

            int pct = s.IndexOf('%');
            if (pct > 0) s = s.Substring(0, pct).Trim();

            IPAddress parsed;
            if (!IPAddress.TryParse(s, out parsed)) return false;
            if (parsed.AddressFamily != AddressFamily.InterNetwork && parsed.AddressFamily != AddressFamily.InterNetworkV6)
                return false;

            family = parsed.AddressFamily;
            cleanIp = parsed.ToString();
            int outPct = cleanIp.IndexOf('%');
            if (outPct > 0) cleanIp = cleanIp.Substring(0, outPct);
            return true;
        }

        public static bool TryNormalizeLanIpInput(string raw, out string cleanIp)
        {
            AddressFamily fam;
            return TryParseIpForDisplay(raw, out cleanIp, out fam);
        }

        private static bool TryParseIpForSocket(string raw, int scopeHint, out IPAddress addr)
        {
            addr = null;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string s = raw.Trim();
            if (s.StartsWith("[") && s.EndsWith("]") && s.Length > 2)
                s = s.Substring(1, s.Length - 2).Trim();

            if (!IPAddress.TryParse(s, out addr)) return false;
            if (addr.AddressFamily != AddressFamily.InterNetwork && addr.AddressFamily != AddressFamily.InterNetworkV6)
                return false;

            if (addr.AddressFamily == AddressFamily.InterNetworkV6 && addr.IsIPv6LinkLocal && addr.ScopeId == 0)
            {
                int sc = scopeHint > 0 ? scopeHint : GetDefaultIpv6ScopeId();
                if (sc > 0) addr.ScopeId = sc;
            }
            return true;
        }

        public static bool TestTcpPort(string ip, int port, int timeoutMs)
        {
            return TestTcpPortWithScope(ip, port, timeoutMs, 0);
        }

        private static bool TestTcpPortWithScope(string ip, int port, int timeoutMs, int scopeHint)
        {
            IPAddress addr;
            if (!TryParseIpForSocket(ip, scopeHint, out addr)) return false;
            try
            {
                using (var tcp = new TcpClient(addr.AddressFamily))
                {
                    var iar = tcp.BeginConnect(addr, port, null, null);
                    if (iar.AsyncWaitHandle.WaitOne(timeoutMs, false) && tcp.Connected)
                    {
                        tcp.EndConnect(iar);
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private static byte[] WrapBerTlv(byte tag, byte[] payload)
        {
            int len = payload.Length;
            byte[] lenBytes = len < 128 ? new[] { (byte)len } : new[] { (byte)0x81, (byte)len };
            var res = new byte[1 + lenBytes.Length + len];
            res[0] = tag;
            Buffer.BlockCopy(lenBytes, 0, res, 1, lenBytes.Length);
            Buffer.BlockCopy(payload, 0, res, 1 + lenBytes.Length, len);
            return res;
        }

        private static byte[] ConcatBytes(params byte[][] parts)
        {
            int total = 0;
            foreach (var p in parts) total += p.Length;
            var res = new byte[total];
            int pos = 0;
            foreach (var p in parts)
            {
                Buffer.BlockCopy(p, 0, res, pos, p.Length);
                pos += p.Length;
            }
            return res;
        }

        private static int ReadBerLength(byte[] buf, ref int pos)
        {
            if (pos >= buf.Length) return -1;
            int b = buf[pos++];
            if ((b & 0x80) == 0) return b;
            int count = b & 0x7F;
            if (count == 0 || count > 4 || pos + count > buf.Length) return -1;
            int len = 0;
            for (int i = 0; i < count; i++) len = (len << 8) | buf[pos++];
            return len;
        }

        private static bool SkipBerTlv(byte[] buf, ref int pos)
        {
            if (pos >= buf.Length) return false;
            pos++;
            int len = ReadBerLength(buf, ref pos);
            if (len < 0 || pos + len > buf.Length) return false;
            pos += len;
            return true;
        }

        private static string SendSnmpV1Get(string ip, byte[] oidBytes, int timeoutMs, int scopeHint)
        {
            IPAddress addr;
            if (!TryParseIpForSocket(ip, scopeHint, out addr)) return "";
            try
            {
                byte[] varBind = WrapBerTlv(0x30, ConcatBytes(WrapBerTlv(0x06, oidBytes), new byte[] { 0x05, 0x00 }));
                byte[] varBindList = WrapBerTlv(0x30, varBind);
                byte[] pduPayload = ConcatBytes(
                    new byte[] { 0x02, 0x04, 0x10, 0x20, 0x30, 0x41 },
                    new byte[] { 0x02, 0x01, 0x00 },
                    new byte[] { 0x02, 0x01, 0x00 },
                    varBindList);
                byte[] pkt = WrapBerTlv(0x30, ConcatBytes(
                    new byte[] { 0x02, 0x01, 0x00 },
                    WrapBerTlv(0x04, Encoding.ASCII.GetBytes("public")),
                    WrapBerTlv(0xA0, pduPayload)));

                using (var udp = new UdpClient(addr.AddressFamily))
                {
                    udp.Client.SendTimeout = timeoutMs;
                    udp.Client.ReceiveTimeout = timeoutMs;
                    udp.Send(pkt, pkt.Length, new IPEndPoint(addr, 161));
                    var remote = new IPEndPoint(addr.AddressFamily == AddressFamily.InterNetworkV6 ? IPAddress.IPv6Any : IPAddress.Any, 0);
                    byte[] resp = udp.Receive(ref remote);
                    if (resp == null || resp.Length < 10) return "";

                    int pos = 0;
                    if (resp[pos++] != 0x30 || ReadBerLength(resp, ref pos) < 0) return "";
                    if (!SkipBerTlv(resp, ref pos)) return ""; // version
                    if (!SkipBerTlv(resp, ref pos)) return ""; // community
                    if (pos >= resp.Length || resp[pos++] != 0xA2 || ReadBerLength(resp, ref pos) < 0) return "";
                    if (!SkipBerTlv(resp, ref pos)) return ""; // request-id
                    if (pos + 2 < resp.Length && resp[pos] == 0x02 && resp[pos + 1] == 0x01 && resp[pos + 2] != 0)
                        return ""; // error-status != 0
                    if (!SkipBerTlv(resp, ref pos)) return ""; // error-status
                    if (!SkipBerTlv(resp, ref pos)) return ""; // error-index
                    if (pos >= resp.Length || resp[pos++] != 0x30 || ReadBerLength(resp, ref pos) < 0) return "";
                    if (pos >= resp.Length || resp[pos++] != 0x30 || ReadBerLength(resp, ref pos) < 0) return "";
                    if (!SkipBerTlv(resp, ref pos)) return ""; // OID
                    if (pos >= resp.Length || resp[pos++] != 0x04) return "";
                    int valLen = ReadBerLength(resp, ref pos);
                    if (valLen <= 0 || pos + valLen > resp.Length) return "";

                    string raw = Encoding.UTF8.GetString(resp, pos, valLen).Replace("\0", "").Trim();
                    int nl = raw.IndexOfAny(new[] { '\r', '\n' });
                    if (nl > 0) raw = raw.Substring(0, nl).Trim();
                    if (raw.Length > 64)
                    {
                        int cut = raw.IndexOfAny(new[] { ';', ',' });
                        if (cut >= 5 && cut <= 64) raw = raw.Substring(0, cut).Trim();
                    }
                    return raw;
                }
            }
            catch
            {
                return "";
            }
        }

        private static bool IsGenericSnmpName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return true;
            if (name.Equals("Unknown", StringComparison.OrdinalIgnoreCase)) return true;
            if (name.IndexOf("Print Server", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (name.IndexOf("ETHERNET MULTI-ENVIRONMENT", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        public static string QuerySnmpPrinterName(string ip, int timeoutMs = 450)
        {
            return QuerySnmpPrinterNameWithScope(ip, timeoutMs, 0);
        }

        private static string QuerySnmpPrinterNameWithScope(string ip, int timeoutMs, int scopeHint)
        {
            if (string.IsNullOrWhiteSpace(ip)) return "";
            // 1.3.6.1.2.1.25.3.2.1.3.1 (hrDeviceDescr.1)
            byte[] hrDeviceDescr = { 0x2B, 0x06, 0x01, 0x02, 0x01, 0x19, 0x03, 0x02, 0x01, 0x03, 0x01 };
            string name = SendSnmpV1Get(ip.Trim(), hrDeviceDescr, timeoutMs, scopeHint);
            if (!IsGenericSnmpName(name))
                return name;

            // 1.3.6.1.2.1.1.1.0 (sysDescr.0)
            byte[] sysDescr = { 0x2B, 0x06, 0x01, 0x02, 0x01, 0x01, 0x01, 0x00 };
            string sys = SendSnmpV1Get(ip.Trim(), sysDescr, timeoutMs, scopeHint);
            if (!IsGenericSnmpName(sys))
                return sys;

            return "";
        }

        private class LanCandidate
        {
            public string Uuid = "";
            public string IpV4 = "";
            public string IpV6 = "";
            public int Ipv6ScopeId = 0;
            public string ModelName = "";
            public bool Port9100Open = false;
            public bool Port631Open = false;
        }

        private static string ExtractUuidFromText(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            var m = Regex.Match(text, @"([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})");
            return m.Success ? m.Groups[1].Value.ToLowerInvariant() : "";
        }

        private static string DecodeXmlEntities(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("&amp;", "&")
                    .Replace("&lt;", "<")
                    .Replace("&gt;", ">")
                    .Replace("&quot;", "\"")
                    .Replace("&apos;", "'")
                    .Trim();
        }

        private static string ExtractXmlTagText(string xml, string localTag)
        {
            if (string.IsNullOrEmpty(xml)) return "";
            string pat = @"<(?:\w+:)?" + localTag + @"\b[^>]*>(.*?)</(?:\w+:)?" + localTag + @">";
            var m = Regex.Match(xml, pat, RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (!m.Success) return "";
            string inner = Regex.Replace(m.Groups[1].Value, @"<[^>]+>", " ");
            return Regex.Replace(DecodeXmlEntities(inner), @"\s+", " ").Trim();
        }

        private static void AddOrMergeCandidate(List<LanCandidate> list, LanCandidate item)
        {
            if (item == null) return;
            if (string.IsNullOrEmpty(item.IpV4) && string.IsNullOrEmpty(item.IpV6)) return;

            LanCandidate existing = list.FirstOrDefault(c =>
                (!string.IsNullOrEmpty(item.Uuid) && string.Equals(c.Uuid, item.Uuid, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrEmpty(item.IpV4) && string.Equals(c.IpV4, item.IpV4, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrEmpty(item.IpV6) && string.Equals(c.IpV6, item.IpV6, StringComparison.OrdinalIgnoreCase)));

            if (existing == null)
            {
                list.Add(item);
                return;
            }

            if (string.IsNullOrEmpty(existing.Uuid) && !string.IsNullOrEmpty(item.Uuid)) existing.Uuid = item.Uuid;
            if (string.IsNullOrEmpty(existing.IpV4) && !string.IsNullOrEmpty(item.IpV4)) existing.IpV4 = item.IpV4;
            if (string.IsNullOrEmpty(existing.IpV6) && !string.IsNullOrEmpty(item.IpV6)) existing.IpV6 = item.IpV6;
            if (existing.Ipv6ScopeId == 0 && item.Ipv6ScopeId > 0) existing.Ipv6ScopeId = item.Ipv6ScopeId;
            if (item.Port9100Open) existing.Port9100Open = true;
            if (item.Port631Open) existing.Port631Open = true;

            if (!string.IsNullOrWhiteSpace(item.ModelName))
            {
                if (string.IsNullOrWhiteSpace(existing.ModelName) || item.ModelName.Length > existing.ModelName.Length)
                    existing.ModelName = item.ModelName;
            }
        }

        private static List<LanCandidate> QueryWsDiscoveryPrinters(
            List<IPAddress> ipv4Locals,
            List<Tuple<IPAddress, int>> ipv6Locals,
            HashSet<string> localIpStrings,
            int listenMs)
        {
            var results = new List<LanCandidate>();
            var sockets = new List<UdpClient>();
            var sockScopes = new Dictionary<Socket, int>();

            try
            {
                string msgId = "urn:uuid:" + Guid.NewGuid().ToString();
                string probeXml =
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
                    "<soap:Envelope xmlns:soap=\"http://www.w3.org/2003/05/soap-envelope\" xmlns:wsa=\"http://schemas.xmlsoap.org/ws/2004/08/addressing\" xmlns:wsd=\"http://schemas.xmlsoap.org/ws/2005/04/discovery\" xmlns:wsdp=\"http://schemas.xmlsoap.org/ws/2006/02/devprof\">" +
                    "<soap:Header><wsa:To>urn:schemas-xmlsoap-org:ws:2005:04:discovery</wsa:To>" +
                    "<wsa:Action>http://schemas.xmlsoap.org/ws/2005/04/discovery/Probe</wsa:Action>" +
                    "<wsa:MessageID>" + msgId + "</wsa:MessageID></soap:Header>" +
                    "<soap:Body><wsd:Probe><wsd:Types>wsdp:Device</wsd:Types></wsd:Probe></soap:Body></soap:Envelope>";
                byte[] probeBytes = Encoding.UTF8.GetBytes(probeXml);

                var v4Mcast = new IPEndPoint(IPAddress.Parse("239.255.255.250"), 3702);
                var v6Mcast = new IPEndPoint(IPAddress.Parse("ff02::c"), 3702);

                if (ipv4Locals.Count > 0)
                {
                    foreach (var v4 in ipv4Locals)
                    {
                        try
                        {
                            var u4 = new UdpClient(new IPEndPoint(v4, 0));
                            u4.Client.EnableBroadcast = true;
                            u4.Send(probeBytes, probeBytes.Length, v4Mcast);
                            sockets.Add(u4);
                            sockScopes[u4.Client] = 0;
                        }
                        catch { }
                    }
                }
                else
                {
                    try
                    {
                        var u4 = new UdpClient(new IPEndPoint(IPAddress.Any, 0));
                        u4.Send(probeBytes, probeBytes.Length, v4Mcast);
                        sockets.Add(u4);
                        sockScopes[u4.Client] = 0;
                    }
                    catch { }
                }

                foreach (var pair in ipv6Locals)
                {
                    try
                    {
                        var u6 = new UdpClient(new IPEndPoint(pair.Item1, 0));
                        u6.Send(probeBytes, probeBytes.Length, v6Mcast);
                        sockets.Add(u6);
                        sockScopes[u6.Client] = pair.Item2;
                    }
                    catch { }
                }

                if (sockets.Count == 0) return results;

                var rawPackets = new List<Tuple<IPEndPoint, int, string>>();
                var sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < listenMs)
                {
                    var readList = new List<Socket>(sockets.Count);
                    foreach (var u in sockets) readList.Add(u.Client);
                    try
                    {
                        Socket.Select(readList, null, null, 60000);
                    }
                    catch { break; }

                    foreach (Socket s in readList)
                    {
                        try
                        {
                            EndPoint rep = new IPEndPoint(s.AddressFamily == AddressFamily.InterNetworkV6 ? IPAddress.IPv6Any : IPAddress.Any, 0);
                            byte[] buf = new byte[16384];
                            int got = s.ReceiveFrom(buf, ref rep);
                            if (got > 0)
                            {
                                string txt = Encoding.UTF8.GetString(buf, 0, got);
                                int scHint = sockScopes.ContainsKey(s) ? sockScopes[s] : 0;
                                rawPackets.Add(Tuple.Create((IPEndPoint)rep, scHint, txt));
                            }
                        }
                        catch { }
                    }
                }

                foreach (var pkt in rawPackets)
                {
                    IPEndPoint remote = pkt.Item1;
                    int scHint = pkt.Item2;
                    string xml = pkt.Item3;

                    string types = ExtractXmlTagText(xml, "Types");
                    string deviceId = ExtractXmlTagText(xml, "DeviceId");
                    bool looksLikePrinter =
                        types.IndexOf("PrintDeviceType", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        types.IndexOf("PrintService", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        types.IndexOf("wprt:", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        types.IndexOf("nprt:", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        types.IndexOf("cn:MFP", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        (!string.IsNullOrEmpty(deviceId) && deviceId.IndexOf("MDL:", StringComparison.OrdinalIgnoreCase) >= 0);

                    if (!looksLikePrinter) continue;

                    var cand = new LanCandidate();
                    string eprAddr = ExtractXmlTagText(xml, "Address");
                    string ddUuid = ExtractXmlTagText(xml, "UUID");
                    cand.Uuid = ExtractUuidFromText(!string.IsNullOrEmpty(ddUuid) ? ddUuid : eprAddr);

                    string xaddrs = ExtractXmlTagText(xml, "XAddrs");
                    string xmlV4 = ExtractXmlTagText(xml, "IPv4Address");
                    string xmlV6 = ExtractXmlTagText(xml, "IPv6Address");

                    string cleanIp;
                    AddressFamily fam;
                    if (TryParseIpForDisplay(xmlV4, out cleanIp, out fam) && fam == AddressFamily.InterNetwork && !localIpStrings.Contains(cleanIp))
                        cand.IpV4 = cleanIp;

                    if (string.IsNullOrEmpty(cand.IpV4) && !string.IsNullOrEmpty(xaddrs))
                    {
                        var mv4 = Regex.Match(xaddrs, @"https?://(\d{1,3}(?:\.\d{1,3}){3})(?::\d+)?");
                        if (mv4.Success && TryParseIpForDisplay(mv4.Groups[1].Value, out cleanIp, out fam) &&
                            fam == AddressFamily.InterNetwork && !localIpStrings.Contains(cleanIp))
                            cand.IpV4 = cleanIp;
                    }

                    if (TryParseIpForDisplay(xmlV6, out cleanIp, out fam) && fam == AddressFamily.InterNetworkV6 && !localIpStrings.Contains(cleanIp))
                        cand.IpV6 = cleanIp;

                    if (string.IsNullOrEmpty(cand.IpV6) && !string.IsNullOrEmpty(xaddrs))
                    {
                        var mv6 = Regex.Match(xaddrs, @"https?://\[([0-9a-fA-F:]+)\]");
                        if (mv6.Success && TryParseIpForDisplay(mv6.Groups[1].Value, out cleanIp, out fam) &&
                            fam == AddressFamily.InterNetworkV6 && !localIpStrings.Contains(cleanIp))
                            cand.IpV6 = cleanIp;
                    }

                    if (remote != null && remote.Address != null)
                    {
                        if (remote.AddressFamily == AddressFamily.InterNetwork)
                        {
                            if (string.IsNullOrEmpty(cand.IpV4) && TryParseIpForDisplay(remote.Address.ToString(), out cleanIp, out fam) && !localIpStrings.Contains(cleanIp))
                                cand.IpV4 = cleanIp;
                        }
                        else if (remote.AddressFamily == AddressFamily.InterNetworkV6)
                        {
                            if (string.IsNullOrEmpty(cand.IpV6) && TryParseIpForDisplay(remote.Address.ToString(), out cleanIp, out fam) && !localIpStrings.Contains(cleanIp))
                                cand.IpV6 = cleanIp;
                            if (remote.Address.ScopeId > 0)
                                cand.Ipv6ScopeId = (int)remote.Address.ScopeId;
                        }
                    }
                    if (cand.Ipv6ScopeId == 0 && scHint > 0) cand.Ipv6ScopeId = scHint;

                    string model = ExtractXmlTagText(xml, "MakeAndModel");
                    if (string.IsNullOrWhiteSpace(model)) model = ExtractXmlTagText(xml, "MakeAndModelBase");
                    if (string.IsNullOrWhiteSpace(model) && !string.IsNullOrEmpty(deviceId))
                    {
                        var mMdl = Regex.Match(deviceId, @"MDL:([^;]+)", RegexOptions.IgnoreCase);
                        if (mMdl.Success) model = mMdl.Groups[1].Value.Trim();
                    }
                    if (string.IsNullOrWhiteSpace(model)) model = ExtractXmlTagText(xml, "FriendlyName");
                    if (string.IsNullOrWhiteSpace(model)) model = ExtractXmlTagText(xml, "ModelName");
                    cand.ModelName = model ?? "";

                    AddOrMergeCandidate(results, cand);
                }
            }
            catch { }
            finally
            {
                foreach (var u in sockets)
                {
                    try { u.Close(); } catch { }
                }
            }

            return results;
        }

        private static byte[] BuildMdnsPtrQuery(string serviceName)
        {
            using (var ms = new MemoryStream())
            {
                byte[] hdr = { 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0 };
                ms.Write(hdr, 0, hdr.Length);
                foreach (string lbl in serviceName.Split('.'))
                {
                    byte[] lb = Encoding.ASCII.GetBytes(lbl);
                    ms.WriteByte((byte)lb.Length);
                    ms.Write(lb, 0, lb.Length);
                }
                ms.WriteByte(0);
                byte[] tail = { 0, 12, 0, 1 }; // QTYPE=PTR, QCLASS=IN
                ms.Write(tail, 0, tail.Length);
                return ms.ToArray();
            }
        }

        private static string ReadDnsName(byte[] buf, ref int pos)
        {
            var parts = new List<string>();
            int cur = pos;
            bool jumped = false;
            int hops = 0;

            while (cur >= 0 && cur < buf.Length && hops < 24)
            {
                hops++;
                byte len = buf[cur];
                if (len == 0)
                {
                    if (!jumped) pos = cur + 1;
                    break;
                }
                if ((len & 0xC0) == 0xC0)
                {
                    if (cur + 1 >= buf.Length) { pos = buf.Length; break; }
                    int ptr = ((len & 0x3F) << 8) | buf[cur + 1];
                    if (!jumped) pos = cur + 2;
                    jumped = true;
                    cur = ptr;
                    continue;
                }
                cur++;
                if (cur + len > buf.Length) { if (!jumped) pos = buf.Length; break; }
                parts.Add(Encoding.UTF8.GetString(buf, cur, len));
                cur += len;
                if (!jumped) pos = cur;
            }
            return string.Join(".", parts);
        }

        private static List<LanCandidate> QueryMdnsPrinters(
            List<IPAddress> ipv4Locals,
            List<Tuple<IPAddress, int>> ipv6Locals,
            HashSet<string> localIpStrings,
            int listenMs)
        {
            var results = new List<LanCandidate>();
            var sockets = new List<UdpClient>();
            var sockScopes = new Dictionary<Socket, int>();

            try
            {
                string[] services = { "_pdl-datastream._tcp.local", "_ipp._tcp.local", "_printer._tcp.local" };
                var queries = services.Select(BuildMdnsPtrQuery).ToList();
                var v4Mcast = new IPEndPoint(IPAddress.Parse("224.0.0.251"), 5353);
                var v6Mcast = new IPEndPoint(IPAddress.Parse("ff02::fb"), 5353);

                if (ipv4Locals.Count > 0)
                {
                    foreach (var v4 in ipv4Locals)
                    {
                        try
                        {
                            var u4 = new UdpClient(new IPEndPoint(v4, 0));
                            foreach (var q in queries) u4.Send(q, q.Length, v4Mcast);
                            sockets.Add(u4);
                            sockScopes[u4.Client] = 0;
                        }
                        catch { }
                    }
                }
                else
                {
                    try
                    {
                        var u4 = new UdpClient(new IPEndPoint(IPAddress.Any, 0));
                        foreach (var q in queries) u4.Send(q, q.Length, v4Mcast);
                        sockets.Add(u4);
                        sockScopes[u4.Client] = 0;
                    }
                    catch { }
                }

                foreach (var pair in ipv6Locals)
                {
                    try
                    {
                        var u6 = new UdpClient(new IPEndPoint(pair.Item1, 0));
                        foreach (var q in queries) u6.Send(q, q.Length, v6Mcast);
                        sockets.Add(u6);
                        sockScopes[u6.Client] = pair.Item2;
                    }
                    catch { }
                }

                if (sockets.Count == 0) return results;

                var rawPackets = new List<Tuple<IPEndPoint, int, byte[]>>();
                var sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < listenMs)
                {
                    var readList = new List<Socket>(sockets.Count);
                    foreach (var u in sockets) readList.Add(u.Client);
                    try
                    {
                        Socket.Select(readList, null, null, 60000);
                    }
                    catch { break; }

                    foreach (Socket s in readList)
                    {
                        try
                        {
                            EndPoint rep = new IPEndPoint(s.AddressFamily == AddressFamily.InterNetworkV6 ? IPAddress.IPv6Any : IPAddress.Any, 0);
                            byte[] buf = new byte[4096];
                            int got = s.ReceiveFrom(buf, ref rep);
                            if (got >= 12)
                            {
                                byte[] exact = new byte[got];
                                Buffer.BlockCopy(buf, 0, exact, 0, got);
                                int scHint = sockScopes.ContainsKey(s) ? sockScopes[s] : 0;
                                rawPackets.Add(Tuple.Create((IPEndPoint)rep, scHint, exact));
                            }
                        }
                        catch { }
                    }
                }

                foreach (var pkt in rawPackets)
                {
                    IPEndPoint remote = pkt.Item1;
                    int scHint = pkt.Item2;
                    byte[] buf = pkt.Item3;
                    if (buf.Length < 12) continue;

                    int qdCount = (buf[4] << 8) | buf[5];
                    int rrTotal = ((buf[6] << 8) | buf[7]) + ((buf[8] << 8) | buf[9]) + ((buf[10] << 8) | buf[11]);
                    if (rrTotal <= 0) continue;

                    int pos = 12;
                    for (int q = 0; q < qdCount && pos < buf.Length; q++)
                    {
                        ReadDnsName(buf, ref pos);
                        pos += 4;
                    }

                    bool isPrinterService = false;
                    string aIp4 = "";
                    string aIp6 = "";
                    string uuid = "";
                    string tyModel = "";
                    string usbMfg = "";
                    string usbMdl = "";
                    string productModel = "";
                    string ptrModel = "";

                    for (int r = 0; r < rrTotal && pos + 10 <= buf.Length; r++)
                    {
                        string rrName = ReadDnsName(buf, ref pos);
                        if (pos + 10 > buf.Length) break;
                        int rrType = (buf[pos] << 8) | buf[pos + 1];
                        int rdLen = (buf[pos + 8] << 8) | buf[pos + 9];
                        pos += 10;
                        if (rdLen < 0 || pos + rdLen > buf.Length) break;
                        int rdataEnd = pos + rdLen;

                        if (rrName.IndexOf("_pdl-datastream", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            rrName.IndexOf("_ipp._tcp", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            rrName.IndexOf("_printer._tcp", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            isPrinterService = true;
                        }

                        if (rrType == 1 && rdLen == 4)
                        {
                            var b4 = new byte[4];
                            Buffer.BlockCopy(buf, pos, b4, 0, 4);
                            string s4 = new IPAddress(b4).ToString();
                            if (!s4.StartsWith("127.") && !s4.StartsWith("169.254.") && !localIpStrings.Contains(s4))
                                aIp4 = s4;
                        }
                        else if (rrType == 28 && rdLen == 16)
                        {
                            var b16 = new byte[16];
                            Buffer.BlockCopy(buf, pos, b16, 0, 16);
                            string clean6;
                            AddressFamily f6;
                            if (TryParseIpForDisplay(new IPAddress(b16).ToString(), out clean6, out f6) &&
                                !clean6.Equals("::1") && !localIpStrings.Contains(clean6))
                                aIp6 = clean6;
                        }
                        else if (rrType == 12)
                        {
                            int tmp = pos;
                            string ptrTarget = ReadDnsName(buf, ref tmp);
                            if (ptrTarget.IndexOf("._pdl-datastream", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                ptrTarget.IndexOf("._ipp._tcp", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                ptrTarget.IndexOf("._printer._tcp", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                isPrinterService = true;
                                int svcDot = ptrTarget.IndexOf("._", StringComparison.Ordinal);
                                if (svcDot > 0)
                                    ptrModel = Regex.Replace(ptrTarget.Substring(0, svcDot), @"\s+\[[0-9A-Fa-f]{4,12}\]$", "").Trim();
                            }
                        }
                        else if (rrType == 16)
                        {
                            int tp = pos;
                            while (tp < rdataEnd)
                            {
                                int kvLen = buf[tp++];
                                if (kvLen <= 0 || tp + kvLen > rdataEnd) break;
                                string kv = Encoding.UTF8.GetString(buf, tp, kvLen);
                                tp += kvLen;
                                int eq = kv.IndexOf('=');
                                if (eq <= 0) continue;
                                string k = kv.Substring(0, eq).Trim();
                                string v = kv.Substring(eq + 1).Trim();
                                if (string.IsNullOrEmpty(v)) continue;

                                if (k.Equals("UUID", StringComparison.OrdinalIgnoreCase))
                                    uuid = ExtractUuidFromText(v);
                                else if (k.Equals("ty", StringComparison.OrdinalIgnoreCase))
                                {
                                    tyModel = v;
                                    isPrinterService = true;
                                }
                                else if (k.Equals("usb_MFG", StringComparison.OrdinalIgnoreCase))
                                    usbMfg = v;
                                else if (k.Equals("usb_MDL", StringComparison.OrdinalIgnoreCase))
                                    usbMdl = v;
                                else if (k.Equals("product", StringComparison.OrdinalIgnoreCase))
                                    productModel = v.Trim('(', ')').Trim();
                                else if (k.Equals("pdl", StringComparison.OrdinalIgnoreCase))
                                    isPrinterService = true;
                            }
                        }

                        pos = rdataEnd;
                    }

                    if (!isPrinterService) continue;

                    var cand = new LanCandidate();
                    cand.Uuid = uuid;
                    cand.IpV4 = aIp4;
                    cand.IpV6 = aIp6;

                    if (remote != null && remote.Address != null)
                    {
                        string rcIp;
                        AddressFamily rfam;
                        if (TryParseIpForDisplay(remote.Address.ToString(), out rcIp, out rfam) && !localIpStrings.Contains(rcIp))
                        {
                            if (rfam == AddressFamily.InterNetwork && string.IsNullOrEmpty(cand.IpV4))
                                cand.IpV4 = rcIp;
                            else if (rfam == AddressFamily.InterNetworkV6)
                            {
                                if (string.IsNullOrEmpty(cand.IpV6)) cand.IpV6 = rcIp;
                                if (remote.Address.ScopeId > 0) cand.Ipv6ScopeId = (int)remote.Address.ScopeId;
                            }
                        }
                    }
                    if (cand.Ipv6ScopeId == 0 && scHint > 0) cand.Ipv6ScopeId = scHint;

                    string chosenModel = tyModel;
                    if (string.IsNullOrWhiteSpace(chosenModel) && !string.IsNullOrWhiteSpace(usbMdl))
                    {
                        chosenModel = (!string.IsNullOrWhiteSpace(usbMfg) &&
                            usbMdl.IndexOf(usbMfg, StringComparison.OrdinalIgnoreCase) < 0)
                            ? (usbMfg + " " + usbMdl)
                            : usbMdl;
                    }
                    if (string.IsNullOrWhiteSpace(chosenModel)) chosenModel = productModel;
                    if (string.IsNullOrWhiteSpace(chosenModel)) chosenModel = ptrModel;
                    cand.ModelName = (chosenModel ?? "").Trim();

                    AddOrMergeCandidate(results, cand);
                }
            }
            catch { }
            finally
            {
                foreach (var u in sockets)
                {
                    try { u.Close(); } catch { }
                }
            }

            return results;
        }

        private static List<DetectedPrinterInfo> GetInstalledTcpIpPrinters()
        {
            return GetInstalledNetworkPrinters(true);
        }

        private static List<DetectedPrinterInfo> GetInstalledNetworkPrinters(bool includeWsd)
        {
            string osLabel = GetOsLabel();
            var portToHost = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Name, HostAddress FROM Win32_TCPIPPrinterPort"))
                {
                    foreach (ManagementObject mo in s.Get())
                    {
                        string pName = mo["Name"] as string ?? "";
                        string host = mo["HostAddress"] as string ?? "";
                        if (!string.IsNullOrEmpty(pName) && !string.IsNullOrEmpty(host))
                            portToHost[pName] = host.Trim();
                    }
                }
            }
            catch { }

            var pnpNameToUuid = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (includeWsd)
            {
                try
                {
                    using (var s = new ManagementObjectSearcher(
                        "SELECT Name, DeviceID FROM Win32_PnPEntity WHERE DeviceID LIKE 'SWD\\\\IPP\\\\%' OR DeviceID LIKE 'SWD\\\\DAFWSDPROVIDER\\\\%'"))
                    {
                        foreach (ManagementObject mo in s.Get())
                        {
                            string pnpName = (mo["Name"] as string ?? "").Trim();
                            string devId = mo["DeviceID"] as string ?? "";
                            string uuid = ExtractUuidFromText(devId);
                            if (!string.IsNullOrEmpty(pnpName) && !string.IsNullOrEmpty(uuid) && !pnpNameToUuid.ContainsKey(pnpName))
                                pnpNameToUuid[pnpName] = uuid;
                        }
                    }
                }
                catch { }
            }

            var list = new List<DetectedPrinterInfo>();
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Name, PortName, DriverName FROM Win32_Printer"))
                {
                    foreach (ManagementObject mo in s.Get())
                    {
                        string name = mo["Name"] as string ?? "";
                        string port = mo["PortName"] as string ?? "";
                        string drv = mo["DriverName"] as string ?? "";
                        if (IsVirtualPrinter(name, port)) continue;
                        if (port.StartsWith("USB", StringComparison.OrdinalIgnoreCase)) continue;

                        string rawHost = null;
                        if (portToHost.ContainsKey(port))
                        {
                            rawHost = portToHost[port];
                        }
                        else
                        {
                            var m = Regex.Match(port, @"\b(\d{1,3}(?:\.\d{1,3}){3})\b");
                            if (m.Success) rawHost = m.Groups[1].Value;
                        }

                        string cleanIp = "";
                        AddressFamily fam = AddressFamily.Unknown;
                        bool hasIp = TryParseIpForDisplay(rawHost, out cleanIp, out fam);
                        bool isWsdPort = port.StartsWith("WSD-", StringComparison.OrdinalIgnoreCase);

                        if (!hasIp && !(includeWsd && isWsdPort)) continue;

                        string uuid = ExtractUuidFromText(port);
                        if (string.IsNullOrEmpty(uuid) && includeWsd)
                        {
                            string matchedUuid;
                            if (pnpNameToUuid.TryGetValue(name.Trim(), out matchedUuid))
                                uuid = matchedUuid;
                        }

                        list.Add(new DetectedPrinterInfo
                        {
                            ModelName = name,
                            RawDeviceName = name,
                            HardwareId = hasIp ? ("TCP/IP " + cleanIp + ":9100") : ("WSD " + port),
                            PortName = port,
                            InstalledPrinterName = name,
                            DriverName = drv,
                            HasInstalledPrinter = true,
                            IsGenericDriver = IsGenericPrinterDriver(drv),
                            IsGenericHardwareOnly = false,
                            OsLabel = osLabel,
                            IsLan = true,
                            IpAddress = hasIp ? cleanIp : "",
                            Ipv6Address = (hasIp && fam == AddressFamily.InterNetworkV6) ? cleanIp : "",
                            DeviceUuid = uuid,
                            IsPort9100Open = true
                        });
                    }
                }
            }
            catch { }
            return list;
        }

        private static bool IsFuzzyModelMatch(string queueName, string candidateModel)
        {
            if (string.IsNullOrWhiteSpace(queueName) || string.IsNullOrWhiteSpace(candidateModel)) return false;
            string qClean = Regex.Replace(queueName.ToLowerInvariant(), @"[^a-z0-9]+", " ").Trim();
            string mClean = Regex.Replace(candidateModel.ToLowerInvariant(), @"[^a-z0-9]+", " ").Trim();
            if (qClean.Length >= 5 && (mClean.Contains(qClean) || qClean.Contains(mClean)))
                return true;

            var noise = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "series", "printer", "network", "pcl", "pcl6", "pcl5", "ufr", "ufr2", "v4", "v3", "class", "driver", "ps", "xps"
            };
            var qTokens = qClean.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Where(t => t.Length >= 3 && !noise.Contains(t)).ToList();
            if (qTokens.Count < 2) return false;
            return qTokens.All(tk => mClean.IndexOf(tk, StringComparison.Ordinal) >= 0);
        }

        public static DetectedPrinterInfo ProbeLanPrinterIp(string ip)
        {
            string cleanIp;
            AddressFamily fam;
            if (!TryParseIpForDisplay(ip, out cleanIp, out fam))
                return null;

            int defScope = fam == AddressFamily.InterNetworkV6 ? GetDefaultIpv6ScopeId() : 0;
            bool open = TestTcpPortWithScope(cleanIp, 9100, 600, defScope) ||
                        TestTcpPortWithScope(cleanIp, 631, 450, defScope);

            var installedList = GetInstalledNetworkPrinters(true);
            var installed = installedList.FirstOrDefault(p =>
                string.Equals(p.IpAddress, cleanIp, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p.Ipv6Address, cleanIp, StringComparison.OrdinalIgnoreCase));

            string snmpName = open ? QuerySnmpPrinterNameWithScope(cleanIp, 500, defScope) : "";
            if (installed == null && open && !string.IsNullOrEmpty(snmpName))
            {
                installed = installedList.FirstOrDefault(p =>
                    string.IsNullOrEmpty(p.IpAddress) && IsFuzzyModelMatch(p.InstalledPrinterName, snmpName));
                if (installed != null)
                    installed.IpAddress = cleanIp;
            }

            if (installed != null)
            {
                installed.IsPort9100Open = open;
                if (!string.IsNullOrEmpty(snmpName)) installed.ModelName = snmpName;
                return installed;
            }

            if (open)
            {
                return new DetectedPrinterInfo
                {
                    ModelName = snmpName ?? "",
                    RawDeviceName = string.IsNullOrEmpty(snmpName) ? cleanIp : snmpName,
                    HardwareId = "TCP/IP " + cleanIp + ":9100",
                    PortName = fam == AddressFamily.InterNetworkV6 ? ("IP6_" + cleanIp.Replace(":", "_")) : ("IP_" + cleanIp),
                    HasInstalledPrinter = false,
                    IsGenericHardwareOnly = string.IsNullOrEmpty(snmpName),
                    OsLabel = GetOsLabel(),
                    IsLan = true,
                    IpAddress = cleanIp,
                    Ipv6Address = fam == AddressFamily.InterNetworkV6 ? cleanIp : "",
                    IsPort9100Open = true
                };
            }

            return new DetectedPrinterInfo
            {
                ModelName = "",
                RawDeviceName = cleanIp,
                HardwareId = "TCP/IP " + cleanIp + ":9100",
                PortName = fam == AddressFamily.InterNetworkV6 ? ("IP6_" + cleanIp.Replace(":", "_")) : ("IP_" + cleanIp),
                HasInstalledPrinter = false,
                IsGenericHardwareOnly = true,
                OsLabel = GetOsLabel(),
                IsLan = true,
                IpAddress = cleanIp,
                Ipv6Address = fam == AddressFamily.InterNetworkV6 ? cleanIp : "",
                IsPort9100Open = false
            };
        }

        private static HashSet<string> ProbeTcpPortBatch(List<string> ips, int port, int timeoutMs, int scopeHint = 0)
        {
            var openIps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (ips == null || ips.Count == 0) return openIps;

            int defScope = scopeHint > 0 ? scopeHint : GetDefaultIpv6ScopeId();
            const int batchSize = 128;
            for (int offset = 0; offset < ips.Count; offset += batchSize)
            {
                int count = Math.Min(batchSize, ips.Count - offset);
                var pending = new List<Tuple<string, TcpClient, IAsyncResult>>(count);

                for (int i = 0; i < count; i++)
                {
                    string raw = ips[offset + i];
                    string cleanDisplay;
                    AddressFamily fam;
                    if (!TryParseIpForDisplay(raw, out cleanDisplay, out fam)) continue;

                    IPAddress addr;
                    if (!TryParseIpForSocket(raw, defScope, out addr)) continue;

                    TcpClient tcp = null;
                    try
                    {
                        tcp = new TcpClient(addr.AddressFamily);
                        IAsyncResult ar = tcp.BeginConnect(addr, port, null, null);
                        pending.Add(Tuple.Create(cleanDisplay, tcp, ar));
                    }
                    catch
                    {
                        if (tcp != null)
                        {
                            try { tcp.Close(); } catch { }
                        }
                    }
                }

                if (pending.Count == 0) continue;

                var sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < timeoutMs)
                {
                    bool allDone = true;
                    for (int i = 0; i < pending.Count; i++)
                    {
                        if (!pending[i].Item3.IsCompleted)
                        {
                            allDone = false;
                            break;
                        }
                    }
                    if (allDone) break;
                    Thread.Sleep(20);
                }

                for (int i = 0; i < pending.Count; i++)
                {
                    string ip = pending[i].Item1;
                    TcpClient tcp = pending[i].Item2;
                    IAsyncResult ar = pending[i].Item3;
                    try
                    {
                        if (ar.IsCompleted && tcp.Connected)
                        {
                            tcp.EndConnect(ar);
                            openIps.Add(ip);
                        }
                    }
                    catch { }
                    finally
                    {
                        try { tcp.Close(); } catch { }
                    }
                }
            }

            return openIps;
        }

        public static List<DetectedPrinterInfo> ScanLanPrinters()
        {
            string osLabel = GetOsLabel();
            var installedQueues = GetInstalledNetworkPrinters(true);

            List<IPAddress> ipv4Locals;
            List<Tuple<IPAddress, int>> ipv6Locals;
            int defaultScopeId;
            HashSet<string> localIpStrings;
            GetActiveNetworkEndpoints(out ipv4Locals, out ipv6Locals, out defaultScopeId, out localIpStrings);

            string prefix = GetLocalSubnetPrefix();
            var tcpTargets = new List<string>(260);
            var seenTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var q in installedQueues)
            {
                if (!string.IsNullOrEmpty(q.IpAddress) && seenTargets.Add(q.IpAddress))
                    tcpTargets.Add(q.IpAddress);
            }
            if (!string.IsNullOrEmpty(prefix))
            {
                for (int i = 1; i <= 254; i++)
                {
                    string candidate = prefix + "." + i;
                    if (!localIpStrings.Contains(candidate) && seenTargets.Add(candidate))
                        tcpTargets.Add(candidate);
                }
            }

            HashSet<string> tcpOpenIps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<LanCandidate> wsdFound = new List<LanCandidate>();
            List<LanCandidate> mdnsFound = new List<LanCandidate>();

            // Start multicast wake/discovery + subnet TCP 9100 scan concurrently
            var tWsd = new Thread(() => { wsdFound = QueryWsDiscoveryPrinters(ipv4Locals, ipv6Locals, localIpStrings, 950); }) { IsBackground = true };
            var tMdns = new Thread(() => { mdnsFound = QueryMdnsPrinters(ipv4Locals, ipv6Locals, localIpStrings, 900); }) { IsBackground = true };
            var tTcp = new Thread(() => { tcpOpenIps = ProbeTcpPortBatch(tcpTargets, 9100, 650, defaultScopeId); }) { IsBackground = true };

            tWsd.Start();
            tMdns.Start();
            tTcp.Start();

            tWsd.Join();
            tMdns.Join();
            tTcp.Join();

            var merged = new List<LanCandidate>();
            foreach (var c in wsdFound)
            {
                if (!string.IsNullOrEmpty(c.IpV4) && tcpOpenIps.Contains(c.IpV4)) c.Port9100Open = true;
                if (!string.IsNullOrEmpty(c.IpV6) && tcpOpenIps.Contains(c.IpV6)) c.Port9100Open = true;
                AddOrMergeCandidate(merged, c);
            }
            foreach (var c in mdnsFound)
            {
                if (!string.IsNullOrEmpty(c.IpV4) && tcpOpenIps.Contains(c.IpV4)) c.Port9100Open = true;
                if (!string.IsNullOrEmpty(c.IpV6) && tcpOpenIps.Contains(c.IpV6)) c.Port9100Open = true;
                AddOrMergeCandidate(merged, c);
            }
            foreach (string ip in tcpOpenIps)
            {
                // Skip pure installed-queue offline check? Here ip IS open on port 9100
                AddressFamily f = ip.Contains(":") ? AddressFamily.InterNetworkV6 : AddressFamily.InterNetwork;
                AddOrMergeCandidate(merged, new LanCandidate
                {
                    IpV4 = f == AddressFamily.InterNetwork ? ip : "",
                    IpV6 = f == AddressFamily.InterNetworkV6 ? ip : "",
                    Ipv6ScopeId = f == AddressFamily.InterNetworkV6 ? defaultScopeId : 0,
                    Port9100Open = true
                });
            }

            // Probe port 9100/631 & SNMP in parallel for discovered candidates lacking TCP verification or model name
            var extraCheckTasks = new List<Thread>();
            foreach (var c in merged)
            {
                var cap = c;
                var th = new Thread(() =>
                {
                    string probeTarget = !string.IsNullOrEmpty(cap.IpV4) ? cap.IpV4 : cap.IpV6;
                    int sc = !string.IsNullOrEmpty(cap.IpV4) ? 0 : (cap.Ipv6ScopeId > 0 ? cap.Ipv6ScopeId : defaultScopeId);

                    if (!cap.Port9100Open && !string.IsNullOrEmpty(probeTarget))
                    {
                        cap.Port9100Open = TestTcpPortWithScope(probeTarget, 9100, 650, sc);
                        if (!cap.Port9100Open && !string.IsNullOrEmpty(cap.IpV6) && !string.Equals(probeTarget, cap.IpV6, StringComparison.OrdinalIgnoreCase))
                            cap.Port9100Open = TestTcpPortWithScope(cap.IpV6, 9100, 650, cap.Ipv6ScopeId > 0 ? cap.Ipv6ScopeId : defaultScopeId);
                        if (!cap.Port9100Open)
                            cap.Port631Open = TestTcpPortWithScope(probeTarget, 631, 450, sc);
                    }

                    if (string.IsNullOrWhiteSpace(cap.ModelName) && (cap.Port9100Open || cap.Port631Open))
                    {
                        string snmp = QuerySnmpPrinterNameWithScope(probeTarget, 450, sc);
                        if (string.IsNullOrWhiteSpace(snmp) && !string.IsNullOrEmpty(cap.IpV6) && !string.Equals(probeTarget, cap.IpV6, StringComparison.OrdinalIgnoreCase))
                            snmp = QuerySnmpPrinterNameWithScope(cap.IpV6, 450, cap.Ipv6ScopeId > 0 ? cap.Ipv6ScopeId : defaultScopeId);
                        if (!string.IsNullOrWhiteSpace(snmp))
                            cap.ModelName = snmp;
                    }
                }) { IsBackground = true };
                extraCheckTasks.Add(th);
                th.Start();
            }
            foreach (var th in extraCheckTasks) th.Join();

            var results = new List<DetectedPrinterInfo>();
            var usedQueues = new HashSet<DetectedPrinterInfo>();

            // Prefer standard TCP/IP queues before WSD queues when matching
            var orderedQueues = installedQueues
                .OrderBy(q => q.PortName.StartsWith("WSD-", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                .ToList();

            foreach (var c in merged)
            {
                bool reachable = c.Port9100Open || c.Port631Open;
                if (!reachable) continue;

                string primaryIp = !string.IsNullOrEmpty(c.IpV4) ? c.IpV4 : c.IpV6;
                if (string.IsNullOrEmpty(primaryIp)) continue;

                DetectedPrinterInfo matchedQ = null;
                if (!string.IsNullOrEmpty(c.Uuid))
                {
                    matchedQ = orderedQueues.FirstOrDefault(q =>
                        !usedQueues.Contains(q) &&
                        !string.IsNullOrEmpty(q.DeviceUuid) &&
                        string.Equals(q.DeviceUuid, c.Uuid, StringComparison.OrdinalIgnoreCase));
                }
                if (matchedQ == null && !string.IsNullOrEmpty(c.IpV4))
                {
                    matchedQ = orderedQueues.FirstOrDefault(q =>
                        !usedQueues.Contains(q) &&
                        string.Equals(q.IpAddress, c.IpV4, StringComparison.OrdinalIgnoreCase));
                }
                if (matchedQ == null && !string.IsNullOrEmpty(c.IpV6))
                {
                    matchedQ = orderedQueues.FirstOrDefault(q =>
                        !usedQueues.Contains(q) &&
                        (string.Equals(q.IpAddress, c.IpV6, StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(q.Ipv6Address, c.IpV6, StringComparison.OrdinalIgnoreCase)));
                }
                if (matchedQ == null && !string.IsNullOrWhiteSpace(c.ModelName))
                {
                    matchedQ = orderedQueues.FirstOrDefault(q =>
                        !usedQueues.Contains(q) &&
                        string.IsNullOrEmpty(q.IpAddress) &&
                        IsFuzzyModelMatch(q.InstalledPrinterName, c.ModelName));
                }

                if (matchedQ != null)
                {
                    usedQueues.Add(matchedQ);
                    string bestModel = !string.IsNullOrWhiteSpace(c.ModelName) ? c.ModelName : matchedQ.InstalledPrinterName;
                    results.Add(new DetectedPrinterInfo
                    {
                        ModelName = bestModel,
                        RawDeviceName = matchedQ.InstalledPrinterName,
                        HardwareId = "TCP/IP " + primaryIp + ":9100",
                        PortName = matchedQ.PortName,
                        InstalledPrinterName = matchedQ.InstalledPrinterName,
                        DriverName = matchedQ.DriverName,
                        HasInstalledPrinter = true,
                        IsGenericDriver = matchedQ.IsGenericDriver,
                        IsGenericHardwareOnly = false,
                        OsLabel = osLabel,
                        IsLan = true,
                        IpAddress = primaryIp,
                        Ipv6Address = !string.IsNullOrEmpty(c.IpV6) ? c.IpV6 : matchedQ.Ipv6Address,
                        DeviceUuid = !string.IsNullOrEmpty(c.Uuid) ? c.Uuid : matchedQ.DeviceUuid,
                        IsPort9100Open = true
                    });
                }
                else
                {
                    results.Add(new DetectedPrinterInfo
                    {
                        ModelName = c.ModelName ?? "",
                        RawDeviceName = string.IsNullOrEmpty(c.ModelName) ? primaryIp : c.ModelName,
                        HardwareId = "TCP/IP " + primaryIp + ":9100",
                        PortName = primaryIp.Contains(":") ? ("IP6_" + primaryIp.Replace(":", "_")) : ("IP_" + primaryIp),
                        HasInstalledPrinter = false,
                        IsGenericHardwareOnly = string.IsNullOrWhiteSpace(c.ModelName),
                        OsLabel = osLabel,
                        IsLan = true,
                        IpAddress = primaryIp,
                        Ipv6Address = c.IpV6,
                        DeviceUuid = c.Uuid,
                        IsPort9100Open = true
                    });
                }
            }

            // Include offline saved TCP/IP printer queues (IPv4 or IPv6) not matched online
            foreach (var q in orderedQueues)
            {
                if (usedQueues.Contains(q)) continue;
                if (string.IsNullOrEmpty(q.IpAddress)) continue;
                if (q.PortName.StartsWith("WSD-", StringComparison.OrdinalIgnoreCase)) continue;
                q.IsPort9100Open = tcpOpenIps.Contains(q.IpAddress);
                results.Add(q);
            }

            return results.OrderBy(r =>
            {
                string ip = r.IpAddress ?? "";
                if (ip.Contains(":")) return 1000;
                int lastDot = ip.LastIndexOf('.');
                int octet;
                if (lastDot > 0 && int.TryParse(ip.Substring(lastDot + 1), out octet)) return octet;
                return 999;
            }).ThenBy(r => r.IpAddress).ToList();
        }

        public static bool EnsureTcpIpPort(string ip, out string portName, out string errorMsg)
        {
            string cleanIp;
            AddressFamily fam;
            if (!TryParseIpForDisplay(ip, out cleanIp, out fam))
            {
                portName = "";
                errorMsg = L.T("prt.lan_err_ip");
                return false;
            }

            portName = fam == AddressFamily.InterNetworkV6 ? ("IP6_" + cleanIp.Replace(":", "_")) : ("IP_" + cleanIp);
            if (portName.Length > 60) portName = portName.Substring(0, 60);
            errorMsg = "";

            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Name, HostAddress FROM Win32_TCPIPPrinterPort"))
                {
                    foreach (ManagementObject mo in s.Get())
                    {
                        string existingName = mo["Name"] as string ?? "";
                        string rawHost = mo["HostAddress"] as string ?? "";
                        string normHost;
                        AddressFamily hf;
                        if (!TryParseIpForDisplay(rawHost, out normHost, out hf)) normHost = rawHost;

                        if (string.Equals(normHost, cleanIp, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(existingName, portName, StringComparison.OrdinalIgnoreCase))
                        {
                            portName = existingName;
                            return true;
                        }
                    }
                }
            }
            catch { }

            string psCmd = string.Format(
                "Add-PrinterPort -Name '{0}' -PrinterHostAddress '{1}' -PortNumber 9100 -ErrorAction Stop",
                portName.Replace("'", "''"), cleanIp.Replace("'", "''"));
            int rc = ConfigService.RunCommandCapture("powershell.exe",
                "-NoProfile -ExecutionPolicy Bypass -Command \"" + psCmd + "\"");
            if (rc == 0) return true;

            try
            {
                using (var mc = new ManagementClass("Win32_TCPIPPrinterPort"))
                using (var portObj = mc.CreateInstance())
                {
                    portObj["Name"] = portName;
                    portObj["HostAddress"] = cleanIp;
                    portObj["PortNumber"] = 9100;
                    portObj["Protocol"] = 1;
                    portObj["SNMPEnabled"] = false;
                    portObj.Put();
                    return true;
                }
            }
            catch (Exception ex)
            {
                errorMsg = ex.Message;
                return false;
            }
        }

        private static HashSet<string> GetInstalledDriverNames()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Name FROM Win32_PrinterDriver"))
                {
                    foreach (ManagementObject mo in s.Get())
                    {
                        string full = mo["Name"] as string ?? "";
                        int comma = full.IndexOf(',');
                        string clean = (comma > 0 ? full.Substring(0, comma) : full).Trim();
                        if (!string.IsNullOrEmpty(clean)) set.Add(clean);
                    }
                }
            }
            catch { }
            return set;
        }

        private static HashSet<string> GetAllNonVirtualPrinterNames()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Name, PortName FROM Win32_Printer"))
                {
                    foreach (ManagementObject mo in s.Get())
                    {
                        string n = mo["Name"] as string ?? "";
                        string p = mo["PortName"] as string ?? "";
                        if (!string.IsNullOrEmpty(n) && !IsVirtualPrinter(n, p)) set.Add(n);
                    }
                }
            }
            catch { }
            return set;
        }

        private static List<string> ExtractInfModels(string infPath)
        {
            var stringsMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var candidateModels = new List<string>();
            try
            {
                string[] lines = File.ReadAllLines(infPath);
                string section = "";
                foreach (string rawLine in lines)
                {
                    string line = rawLine.Trim();
                    if (string.IsNullOrEmpty(line) || line.StartsWith(";")) continue;
                    int semi = line.IndexOf(';');
                    if (semi >= 0 && !line.StartsWith("\"")) line = line.Substring(0, semi).Trim();

                    if (line.StartsWith("[") && line.EndsWith("]"))
                    {
                        section = line.Substring(1, line.Length - 2).Trim();
                        continue;
                    }

                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string left = line.Substring(0, eq).Trim().Trim('"');
                    string right = line.Substring(eq + 1).Trim().Trim('"');

                    if (string.Equals(section, "Strings", StringComparison.OrdinalIgnoreCase))
                    {
                        stringsMap[left] = right;
                    }
                }

                // Collect model entries from lines formatted as "Model Name" = Section,HWID
                section = "";
                foreach (string rawLine in lines)
                {
                    string line = rawLine.Trim();
                    if (string.IsNullOrEmpty(line) || line.StartsWith(";")) continue;
                    if (line.StartsWith("[") && line.EndsWith("]"))
                    {
                        section = line.Substring(1, line.Length - 2).Trim();
                        continue;
                    }
                    if (string.Equals(section, "Version", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(section, "Strings", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(section, "Manufacturer", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(section, "SourceDisksNames", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(section, "SourceDisksFiles", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(section, "DestinationDirs", StringComparison.OrdinalIgnoreCase))
                        continue;

                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string left = line.Substring(0, eq).Trim();
                    string right = line.Substring(eq + 1).Trim();
                    if (!left.StartsWith("\"") && !left.StartsWith("%")) continue;
                    if (right.IndexOf(',') < 0 && !right.StartsWith("UNI", StringComparison.OrdinalIgnoreCase) && !right.Contains("USBPRINT"))
                    {
                        // Still allow valid model sections that have InstallSection,HWID
                    }

                    string model = left.Trim('"').Trim();
                    if (model.StartsWith("%") && model.EndsWith("%") && model.Length > 2)
                    {
                        string key = model.Substring(1, model.Length - 2);
                        string resolved;
                        if (stringsMap.TryGetValue(key, out resolved)) model = resolved;
                    }
                    if (!string.IsNullOrWhiteSpace(model) && !model.StartsWith("%") &&
                        !IsVirtualPrinter(model, "") && !candidateModels.Contains(model))
                    {
                        candidateModels.Add(model);
                    }
                }
            }
            catch { }
            return candidateModels;
        }

        private static void RegisterInfDriversFromFiles(IEnumerable<string> infPaths, string modelHint, List<string> registeredDriverNames)
        {
            var allModels = new List<Tuple<string, string>>();
            foreach (string inf in infPaths)
            {
                foreach (string m in ExtractInfModels(inf))
                    allModels.Add(Tuple.Create(m, inf));
            }
            if (allModels.Count == 0) return;

            string[] tokens = string.IsNullOrWhiteSpace(modelHint)
                ? new string[0]
                : modelHint.Split(new[] { ' ', '-', '_' }, StringSplitOptions.RemoveEmptyEntries)
                    .Where(t => t.Length >= 2).ToArray();

            var ordered = allModels.OrderByDescending(pair =>
            {
                int score = 0;
                foreach (string tk in tokens)
                    if (pair.Item1.IndexOf(tk, StringComparison.OrdinalIgnoreCase) >= 0) score++;
                return score;
            }).Take(8).ToList();

            foreach (var pair in ordered)
            {
                string m = pair.Item1;
                string inf = pair.Item2;
                string psCmd = string.Format("Add-PrinterDriver -Name '{0}' -ErrorAction Stop", m.Replace("'", "''"));
                int rc = ConfigService.RunCommandCapture("powershell.exe",
                    "-NoProfile -ExecutionPolicy Bypass -Command \"" + psCmd + "\"");
                if (rc != 0)
                {
                    string arch = Environment.Is64BitOperatingSystem ? "x64" : "x86";
                    ConfigService.RunCommandCapture("rundll32.exe",
                        string.Format("printui.dll,PrintUIEntry /ia /m \"{0}\" /h \"{1}\" /f \"{2}\"", m, arch, inf));
                }
                if (GetInstalledDriverNames().Contains(m))
                {
                    registeredDriverNames.Add(m);
                    break;
                }
            }
        }

        public static bool InstallLanPrinterPackage(
            string ip,
            string modelHint,
            string filePath,
            Action<string> onProgress,
            out string installedQueueName,
            out string errorMsg)
        {
            installedQueueName = "";
            errorMsg = "";

            string cleanIp;
            if (TryNormalizeLanIpInput(ip, out cleanIp)) ip = cleanIp;

            string portName;
            if (onProgress != null) onProgress(L.F("prt.lan_step_port", ip));
            string portErr;
            if (!EnsureTcpIpPort(ip, out portName, out portErr))
            {
                errorMsg = L.F("prt.lan_err_port", ip, portErr);
                return false;
            }

            var beforePrinters = GetAllNonVirtualPrinterNames();
            var beforeDrivers = GetInstalledDriverNames();

            List<string> infRegisteredDrivers;
            if (!InstallDownloadedPackageInternal(filePath, modelHint, onProgress, true, out infRegisteredDrivers, out errorMsg))
                return false;

            // Check if vendor installer created a printer queue bound to this IP or added a new printer
            for (int w = 0; w < 8; w++)
            {
                var ipPrinters = GetInstalledNetworkPrinters(false);
                var byIp = ipPrinters.FirstOrDefault(p =>
                    string.Equals(p.IpAddress, ip, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(p.Ipv6Address, ip, StringComparison.OrdinalIgnoreCase));
                if (byIp != null)
                {
                    installedQueueName = byIp.InstalledPrinterName;
                    return true;
                }

                var afterPrinters = GetAllNonVirtualPrinterNames();
                string brandNew = afterPrinters.FirstOrDefault(n => !beforePrinters.Contains(n));
                if (!string.IsNullOrEmpty(brandNew))
                {
                    installedQueueName = brandNew;
                    return true;
                }
                Thread.Sleep(1000);
            }

            // No auto queue created (e.g., INF or driver-only installer) -> bind newly added driver to IP port
            var afterDrivers = GetInstalledDriverNames();
            var newDrivers = afterDrivers.Where(d => !beforeDrivers.Contains(d) && !IsVirtualPrinter(d, "")).ToList();
            if (newDrivers.Count == 0 && infRegisteredDrivers.Count > 0)
                newDrivers.AddRange(infRegisteredDrivers);

            string chosenDriver = null;
            if (newDrivers.Count > 0)
            {
                string[] tokens = string.IsNullOrWhiteSpace(modelHint)
                    ? new string[0]
                    : modelHint.Split(new[] { ' ', '-', '_' }, StringSplitOptions.RemoveEmptyEntries);
                chosenDriver = newDrivers.FirstOrDefault(d =>
                    tokens.Any(tk => tk.Length >= 3 && d.IndexOf(tk, StringComparison.OrdinalIgnoreCase) >= 0))
                    ?? newDrivers[0];
            }

            if (!string.IsNullOrEmpty(chosenDriver))
            {
                if (onProgress != null) onProgress(L.F("prt.lan_step_bind", ip));
                string qName = !string.IsNullOrWhiteSpace(modelHint) ? modelHint.Trim() : chosenDriver;
                qName = Regex.Replace(qName, @"[\\/,]", " ").Trim();
                if (qName.Length > 80) qName = qName.Substring(0, 80).Trim();

                string addPrnCmd = string.Format(
                    "Add-Printer -Name '{0}' -DriverName '{1}' -PortName '{2}' -ErrorAction Stop",
                    qName.Replace("'", "''"), chosenDriver.Replace("'", "''"), portName.Replace("'", "''"));
                int rcAdd = ConfigService.RunCommandCapture("powershell.exe",
                    "-NoProfile -ExecutionPolicy Bypass -Command \"" + addPrnCmd + "\"");
                if (rcAdd == 0)
                {
                    installedQueueName = qName;
                    return true;
                }
            }

            errorMsg = L.F("prt.lan_err_queue", ip);
            return false;
        }
    }
}
