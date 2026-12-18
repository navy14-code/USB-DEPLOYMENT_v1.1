using System.Collections.Generic;

namespace USBDeploy.Models
{
    public class VariantDef
    {
        public string label { get; set; }
        public string file { get; set; }
        public string args { get; set; }
    }

    public class PostCopyDef
    {
        public string source { get; set; }
        public List<string> destDirs { get; set; }
    }

    public class AppItem
    {
        public string id { get; set; }
        public string name { get; set; }
        public string name_en { get; set; }
        public string desc { get; set; }
        public string desc_en { get; set; }
        public string group { get; set; }
        public string phase { get; set; }
        public bool defaultChecked { get; set; }
        public List<string> copy { get; set; }
        public List<VariantDef> variants { get; set; }
        public string type { get; set; }
        public string installer { get; set; }
        public string offlineInstaller { get; set; }
        public string onlineInstaller { get; set; }
        public string msp { get; set; }
        public string args { get; set; }
        public string targetDir { get; set; }
        public string sourceDir { get; set; }
        public List<PostCopyDef> postCopy { get; set; }
        public List<string> checkPaths { get; set; }
        public bool isDynamic { get; set; }

        public string GetDisplayName(bool isEn)
        {
            return (isEn && !string.IsNullOrEmpty(name_en)) ? name_en : name;
        }

        public string GetDisplayDesc(bool isEn)
        {
            return (isEn && !string.IsNullOrEmpty(desc_en)) ? desc_en : desc;
        }
    }

    public class PresetDef
    {
        public string label { get; set; }
        public string label_en { get; set; }

        public string GetLabel(bool isEn, string fallback)
        {
            if (isEn && !string.IsNullOrEmpty(label_en)) return label_en;
            return !string.IsNullOrEmpty(label) ? label : fallback;
        }
    }

    public class Manifest
    {
        public Dictionary<string, PresetDef> presets { get; set; }
        public List<AppItem> items { get; set; }
    }

    public class SetupConfig
    {
        public string createdAt { get; set; }
        public string lang { get; set; }
        public bool runPrinterAfter { get; set; }
        public string stage2Token { get; set; }
        public string stage2Expires { get; set; }
        public List<string> selected { get; set; }
        public Dictionary<string, string> variants { get; set; }
        public List<AppItem> customItems { get; set; }
    }

    public class ItemResult
    {
        public string Id;
        public string Name;
        public string Status;
        public string Detail;
        public string ManualInstaller;
    }

    public enum UiAction
    {
        Cancel,
        InstallDirect,
        PrepareSysprep
    }
}
