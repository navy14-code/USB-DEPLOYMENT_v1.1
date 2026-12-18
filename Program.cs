using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using USBDeploy.Models;
using USBDeploy.Services;
using USBDeploy.UI;

namespace USBDeploy
{
    class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            L.InitLanguage(args);

            bool isLocalRun = args.Any(a => string.Equals(a, "--localrun", StringComparison.OrdinalIgnoreCase));
            bool isAutoLogon = args.Any(a => string.Equals(a, "--autologon", StringComparison.OrdinalIgnoreCase));

            string exeDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            string setupDir = Path.Combine(exeDir, "SETUP");

            if (isLocalRun)
            {
                string localCfg = Path.Combine(exeDir, "SetupConfig.json");
                return DeployResultForm.RunStage2(exeDir, localCfg);
            }

            if (!Directory.Exists(setupDir))
            {
                MessageBox.Show(L.F("err.no_setup_dir", setupDir),
                    L.T("app.title"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }

            Manifest manifest = ConfigService.LoadEmbeddedManifest();
            if (manifest == null || manifest.items == null)
            {
                MessageBox.Show(L.T("err.no_manifest"),
                    L.T("app.title"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }

            if (isAutoLogon)
            {
                SetupConfig cfg = ConfigService.LoadOrRestoreConfig(ConfigService.ConfigPath, ConfigService.BackupConfigPath);
                if (cfg != null && !string.IsNullOrEmpty(cfg.lang))
                {
                    L.SetLanguage(cfg.lang, false);
                }

                if (!LicenseService.EnsureActivated(exeDir))
                    return 1;

                if (cfg == null)
                {
                    UiAction act;
                    if (!SelectionForm.Show(manifest, setupDir, false, out cfg, out act) || act == UiAction.Cancel)
                        return 0;
                    ConfigService.SaveConfig(cfg, ConfigService.ConfigPath);
                }
                return ProgressForm.RunStage1AndLaunch(exeDir, setupDir, manifest, cfg);
            }

            if (!LicenseService.EnsureActivated(exeDir))
                return 0;

            SetupConfig chosenCfg;
            UiAction action;
            if (!SelectionForm.Show(manifest, setupDir, true, out chosenCfg, out action) || action == UiAction.Cancel)
                return 0;

            ConfigService.SaveConfig(chosenCfg, ConfigService.ConfigPath);

            if (action == UiAction.PrepareSysprep)
                return ProgressForm.RunPrepareSysprep(setupDir, manifest, chosenCfg);
            else
                return ProgressForm.RunStage1AndLaunch(exeDir, setupDir, manifest, chosenCfg);
        }
    }
}
