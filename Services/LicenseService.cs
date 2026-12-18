using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Security.Cryptography;
using System.Text;
using USBDeploy.Models;
using USBDeploy.UI;

namespace USBDeploy.Services
{
    public static class LicenseService
    {
        public const string LicenseFileName = "license.key";
        public const string BackupLicenseRelativePath = @"SETUP\.license.bak";

        public static string ActiveUsbId { get; private set; }
        public static string ActiveSourceLabel { get; private set; }
        public static string ActiveKey { get; private set; }
        public static string ActiveExpiryDisplay { get; private set; }
        public static bool ActiveIsLifetime { get; private set; }
        public static int ActiveDaysRemaining { get; private set; }

        public static void SetActiveLicense(string usbId, string sourceLabel, string normKey, string expiryDisplay)
        {
            ActiveUsbId = usbId ?? "";
            ActiveSourceLabel = sourceLabel ?? "";
            ActiveKey = normKey ?? "";
            ActiveExpiryDisplay = expiryDisplay ?? "";

            string clean = (normKey ?? "").Trim().ToUpperInvariant();
            string[] parts = clean.Split('-');
            if (parts.Length >= 1 && parts[0] == "99991231")
            {
                ActiveIsLifetime = true;
                ActiveDaysRemaining = -1;
                return;
            }

            ActiveIsLifetime = false;
            DateTime expDate;
            if (parts.Length >= 1 && DateTime.TryParseExact(parts[0], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out expDate))
            {
                ActiveDaysRemaining = Math.Max(0, (expDate.Date - DateTime.Today).Days);
            }
            else
            {
                ActiveDaysRemaining = 0;
            }
        }

        public static bool IsGenuineSerial(string serial)
        {
            if (string.IsNullOrWhiteSpace(serial)) return false;
            string s = serial.Trim();
            if (s.Length < 5) return false;
            string low = s.ToLowerInvariant();
            if (low.Contains("none") || low.Contains("unknown") || low.Contains("generic") ||
                low.Contains("default") || low.Contains("n/a") || low.Contains("to be filled"))
                return false;

            bool hasNonZeroAlphaNum = false;
            foreach (char c in s)
            {
                if (char.IsLetterOrDigit(c) && c != '0' && char.ToUpperInvariant(c) != 'F')
                {
                    hasNonZeroAlphaNum = true;
                    break;
                }
            }
            return hasNonZeroAlphaNum;
        }

        public static void GetDriveIdentity(string targetDir, out string usbId, out string sourceLabel)
        {
            string fullPath = string.IsNullOrWhiteSpace(targetDir) ? @"C:\" : Path.GetFullPath(targetDir);
            string root = Path.GetPathRoot(fullPath) ?? @"C:\";
            string driveLetter = root.TrimEnd('\\');
            if (driveLetter.Length == 1) driveLetter += ":";

            string volSerial = "";
            long logicalSize = 0;
            string hwSerial = "";
            long diskSize = 0;

            try
            {
                string ldQuery = string.Format("SELECT VolumeSerialNumber, Size FROM Win32_LogicalDisk WHERE DeviceID='{0}'",
                    driveLetter.Replace("'", "''"));
                using (var s = new ManagementObjectSearcher(ldQuery))
                {
                    foreach (ManagementObject mo in s.Get())
                    {
                        volSerial = (mo["VolumeSerialNumber"] as string ?? "").Trim();
                        if (mo["Size"] != null) long.TryParse(mo["Size"].ToString(), out logicalSize);
                        break;
                    }
                }
            }
            catch { }

            try
            {
                string partAssoc = string.Format(
                    "ASSOCIATORS OF {{Win32_LogicalDisk.DeviceID='{0}'}} WHERE AssocClass=Win32_LogicalDiskToPartition",
                    driveLetter.Replace("'", "''"));
                using (var ps = new ManagementObjectSearcher(partAssoc))
                {
                    foreach (ManagementObject pmo in ps.Get())
                    {
                        string partId = pmo["DeviceID"] as string ?? "";
                        if (string.IsNullOrEmpty(partId)) continue;
                        string diskAssoc = string.Format(
                            "ASSOCIATORS OF {{Win32_DiskPartition.DeviceID='{0}'}} WHERE AssocClass=Win32_DiskDriveToDiskPartition",
                            partId.Replace("'", "''"));
                        using (var ds = new ManagementObjectSearcher(diskAssoc))
                        {
                            foreach (ManagementObject dmo in ds.Get())
                            {
                                hwSerial = (dmo["SerialNumber"] as string ?? "").Trim();
                                if (dmo["Size"] != null) long.TryParse(dmo["Size"].ToString(), out diskSize);
                                break;
                            }
                        }
                        if (!string.IsNullOrEmpty(hwSerial) || diskSize > 0) break;
                    }
                }
            }
            catch { }

            if (logicalSize <= 0)
            {
                try
                {
                    var di = new DriveInfo(root);
                    logicalSize = di.TotalSize;
                }
                catch { }
            }

            string rawIdentity;
            if (IsGenuineSerial(hwSerial))
            {
                rawIdentity = "HW:" + hwSerial.ToUpperInvariant();
                sourceLabel = L.T("lic.src_hw");
            }
            else if (!string.IsNullOrEmpty(volSerial))
            {
                long sz = diskSize > 0 ? diskSize : logicalSize;
                rawIdentity = "VOL:" + volSerial.ToUpperInvariant() + "|" + sz;
                sourceLabel = L.T("lic.src_vol");
            }
            else
            {
                rawIdentity = "DIR:" + driveLetter.ToUpperInvariant() + "|" + logicalSize;
                sourceLabel = L.T("lic.src_vol");
            }

            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes("USBDEPLOY_ID_V1|" + rawIdentity));
                string hex8 = BitConverter.ToString(hash, 0, 4).Replace("-", "").ToUpperInvariant();
                usbId = "USB-" + hex8.Substring(0, 4) + "-" + hex8.Substring(4, 4);
            }
        }

        public static string ComputeLicenseSignature(string usbId, string yyyyMmDd)
        {
            string payload = "USBDEPLOY_LIC_V1|" + (usbId ?? "").Trim().ToUpperInvariant() + "|" + (yyyyMmDd ?? "").Trim();
            using (var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(LicenseSecret.HmacKey)))
            {
                byte[] mac = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
                string hex8 = BitConverter.ToString(mac, 0, 4).Replace("-", "").ToUpperInvariant();
                return (yyyyMmDd ?? "").Trim() + "-" + hex8.Substring(0, 4) + "-" + hex8.Substring(4, 4);
            }
        }

        public static bool ValidateLicenseKey(
            string usbId,
            string keyInput,
            out string normalizedKey,
            out string expiryDisplay,
            out string failCode)
        {
            normalizedKey = "";
            expiryDisplay = "";
            failCode = "";

            if (string.IsNullOrWhiteSpace(keyInput))
            {
                failCode = "EMPTY";
                return false;
            }

            string clean = keyInput.Trim().ToUpperInvariant();
            string[] parts = clean.Split('-');
            if (parts.Length != 3 || parts[0].Length != 8 || parts[1].Length != 4 || parts[2].Length != 4 ||
                !parts[0].All(char.IsDigit))
            {
                failCode = "FORMAT";
                return false;
            }

            DateTime expDate = DateTime.MaxValue;
            if (parts[0] == "99991231")
            {
                expiryDisplay = L.T("lic.exp_forever");
            }
            else
            {
                if (!DateTime.TryParseExact(parts[0], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out expDate))
                {
                    failCode = "FORMAT";
                    return false;
                }
                expiryDisplay = expDate.ToString("dd/MM/yyyy");
            }

            string expected = ComputeLicenseSignature(usbId, parts[0]);
            if (!ConstantTimeEquals(clean, expected))
            {
                failCode = "INVALID";
                return false;
            }

            if (parts[0] != "99991231" && DateTime.Today > expDate.Date)
            {
                failCode = "EXPIRED";
                return false;
            }

            normalizedKey = clean;
            return true;
        }

        private static bool ConstantTimeEquals(string a, string b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }

        private static void WriteProtectedLicenseFile(string path, string normalizedKey)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            if (File.Exists(path))
                File.SetAttributes(path, FileAttributes.Normal);
            File.WriteAllText(path, normalizedKey + Environment.NewLine, new UTF8Encoding(false));
            try
            {
                File.SetAttributes(path, FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReadOnly);
            }
            catch
            {
                try { File.SetAttributes(path, FileAttributes.Hidden | FileAttributes.ReadOnly); } catch { }
            }
        }

        private static string ReadLicenseKeyFromFile(string path)
        {
            try
            {
                if (!File.Exists(path)) return "";
                return File.ReadAllLines(path, Encoding.UTF8)
                    .Select(l => (l ?? "").Trim())
                    .FirstOrDefault(l => !string.IsNullOrEmpty(l) && !l.StartsWith("#")) ?? "";
            }
            catch
            {
                return "";
            }
        }

        public static bool SaveLicenseKey(string exeDir, string normalizedKey, out string errorMsg)
        {
            errorMsg = "";
            try
            {
                string path = Path.Combine(exeDir, LicenseFileName);
                WriteProtectedLicenseFile(path, normalizedKey);

                string setupDir = Path.Combine(exeDir, "SETUP");
                if (Directory.Exists(setupDir))
                {
                    try { WriteProtectedLicenseFile(Path.Combine(exeDir, BackupLicenseRelativePath), normalizedKey); } catch { }
                }
                return true;
            }
            catch (Exception ex)
            {
                errorMsg = ex.Message;
                return false;
            }
        }

        public static bool EnsureActivated(string exeDir)
        {
            string usbId;
            string sourceLabel;
            GetDriveIdentity(exeDir, out usbId, out sourceLabel);

            string licPath = Path.Combine(exeDir, LicenseFileName);
            string bakPath = Path.Combine(exeDir, BackupLicenseRelativePath);
            bool hasExistingFile = File.Exists(licPath);
            string existingKey = "";
            string failCode = "";
            string expiryDisplay = "";

            if (hasExistingFile)
            {
                existingKey = ReadLicenseKeyFromFile(licPath);
                string norm;
                if (ValidateLicenseKey(usbId, existingKey, out norm, out expiryDisplay, out failCode))
                {
                    if (Directory.Exists(Path.Combine(exeDir, "SETUP")) && ReadLicenseKeyFromFile(bakPath) != norm)
                    {
                        try { WriteProtectedLicenseFile(bakPath, norm); } catch { }
                    }
                    SetActiveLicense(usbId, sourceLabel, norm, expiryDisplay);
                    return true;
                }
            }

            if (File.Exists(bakPath))
            {
                string bakKey = ReadLicenseKeyFromFile(bakPath);
                string bakNorm, bakExp, bakFail;
                if (ValidateLicenseKey(usbId, bakKey, out bakNorm, out bakExp, out bakFail))
                {
                    try { WriteProtectedLicenseFile(licPath, bakNorm); } catch { }
                    SetActiveLicense(usbId, sourceLabel, bakNorm, bakExp);
                    return true;
                }
            }

            return LicenseForm.Show(exeDir, usbId, sourceLabel, existingKey, failCode, expiryDisplay, hasExistingFile);
        }

        private static string ComputeStage2Mac(string machineId, string createdAt, string expiresUtc)
        {
            string payload = string.Format("USBDEPLOY_S2_V1|{0}|{1}|{2}",
                machineId ?? "", createdAt ?? "", expiresUtc ?? "");
            using (var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(LicenseSecret.HmacKey)))
            {
                byte[] mac = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
                return BitConverter.ToString(mac, 0, 16).Replace("-", "").ToUpperInvariant();
            }
        }

        public static void StampStage2Session(SetupConfig cfg)
        {
            if (cfg == null) return;
            string sysId;
            string dummy;
            GetDriveIdentity(@"C:\", out sysId, out dummy);
            if (string.IsNullOrEmpty(cfg.createdAt))
                cfg.createdAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            cfg.stage2Expires = DateTime.UtcNow.AddHours(6).ToString("yyyyMMddHHmmss");
            cfg.stage2Token = ComputeStage2Mac(sysId, cfg.createdAt, cfg.stage2Expires);
        }

        public static bool VerifyStage2Session(SetupConfig cfg)
        {
            if (cfg == null || string.IsNullOrWhiteSpace(cfg.stage2Expires) || string.IsNullOrWhiteSpace(cfg.stage2Token))
                return false;

            DateTime expUtc;
            if (!DateTime.TryParseExact(cfg.stage2Expires.Trim(), "yyyyMMddHHmmss",
                CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out expUtc))
                return false;

            if (DateTime.UtcNow > expUtc)
                return false;

            string sysId;
            string dummy;
            GetDriveIdentity(@"C:\", out sysId, out dummy);
            string expected = ComputeStage2Mac(sysId, cfg.createdAt ?? "", cfg.stage2Expires.Trim());
            return ConstantTimeEquals(cfg.stage2Token.Trim().ToUpperInvariant(), expected);
        }
    }
}
