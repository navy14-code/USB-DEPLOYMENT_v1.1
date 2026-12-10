using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using USBDeploy.Models;
using USBDeploy.Services;

namespace USBDeploy.UI
{
    public static class DeployResultForm
    {
        public static int RunStage2(string workDir, string cfgPath)
        {
            try { if (File.Exists(ConfigService.LogPath)) File.Delete(ConfigService.LogPath); } catch { }

            Manifest manifest = ConfigService.LoadEmbeddedManifest();
            SetupConfig cfg = ConfigService.LoadOrRestoreConfig(cfgPath, ConfigService.ConfigPath);
            if (cfg == null) cfg = ConfigService.LoadOrRestoreConfig(cfgPath, ConfigService.BackupConfigPath);
            if (cfg != null && !string.IsNullOrEmpty(cfg.lang))
            {
                L.SetLanguage(cfg.lang, false);
            }

            AppInstaller.WriteLog(L.F("res.log_start", workDir), "INFO");

            if (cfg == null)
            {
                AppInstaller.WriteLog(L.T("res.log_noconfig"), "ERROR");
                MessageBox.Show(L.T("err.no_config"),
                    L.T("app.title"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }

            var allItems = ConfigService.MergeAllItems(manifest, cfg);
            var selectedRaw = allItems.Where(i => cfg.selected.Contains(i.id)).ToList();
            var orderedItems = new List<AppItem>();
            orderedItems.AddRange(selectedRaw.Where(i => i.phase != "end"));
            var endList = selectedRaw.Where(i => i.phase == "end").ToList();
            orderedItems.AddRange(endList.Where(i => i.type == "purge_office_oem"));
            orderedItems.AddRange(endList.Where(i => i.type != "purge_office_oem"));

            int finalExitCode = 0;
            string phase = "run";
            int closeRem = 10;

            var form = new Form
            {
                Text = L.T("app.title"),
                ClientSize = new Size(650, 500),
                StartPosition = FormStartPosition.CenterScreen,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = true,
                ControlBox = false,
                TopMost = false,
                Font = new Font("Segoe UI", 9.5f),
                BackColor = Color.FromArgb(241, 245, 249),
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application
            };

            var topBar = new Panel { Dock = DockStyle.Top, Height = 5, BackColor = Color.FromArgb(37, 99, 235) };
            var headerPanel = new Panel { Dock = DockStyle.Top, Height = 72, BackColor = Color.White };

            var lblTitle = new Label { Text = L.T("res.title_run"), Font = new Font("Segoe UI", 13f, FontStyle.Bold), ForeColor = Color.FromArgb(15, 23, 42), Location = new Point(18, 12), AutoSize = true };
            var lblSub = new Label { Text = L.T("res.sub_run"), Font = new Font("Segoe UI", 9f), ForeColor = Color.FromArgb(100, 116, 139), Location = new Point(19, 41), AutoSize = true };
            headerPanel.Controls.Add(lblTitle);
            headerPanel.Controls.Add(lblSub);
            headerPanel.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = Color.FromArgb(226, 232, 240) });

            var listPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 12, 16, 12), BackColor = Color.FromArgb(241, 245, 249) };
            var lv = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                HeaderStyle = ColumnHeaderStyle.Nonclickable,
                Font = new Font("Segoe UI", 9f),
                BackColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            };
            lv.Columns.Add(L.T("res.col_item"), 215);
            lv.Columns.Add(L.T("res.col_status"), 112);
            lv.Columns.Add(L.T("res.col_detail"), 285);

            var rowMap = new Dictionary<string, ListViewItem>();
            foreach (var it in orderedItems)
            {
                var lvi = new ListViewItem(it.GetDisplayName(L.IsEn)) { UseItemStyleForSubItems = false };
                var stSub = lvi.SubItems.Add(L.StatusLabel("PENDING"));
                stSub.ForeColor = Color.FromArgb(100, 116, 139);
                lvi.SubItems.Add("");
                lv.Items.Add(lvi);
                rowMap[it.id] = lvi;
            }
            listPanel.Controls.Add(lv);

            var footerPanel = new Panel { Dock = DockStyle.Bottom, Height = 64, BackColor = Color.White };
            footerPanel.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Color.FromArgb(226, 232, 240) });
            var btnPrinter = new Button
            {
                Text = "",
                Image = UiHelpers.MakePrinterGlyph(Color.FromArgb(29, 78, 216), 18),
                ImageAlign = ContentAlignment.MiddleCenter,
                Size = new Size(38, 34),
                Location = new Point(16, 16),
                BackColor = Color.FromArgb(239, 246, 255),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Visible = false
            };
            btnPrinter.FlatAppearance.BorderColor = Color.FromArgb(147, 197, 253);
            btnPrinter.FlatAppearance.MouseOverBackColor = Color.FromArgb(219, 234, 254);
            footerPanel.Controls.Add(btnPrinter);

            var lblStatus = new Label { Text = L.T("res.foot_init"), Font = new Font("Segoe UI", 9f), ForeColor = Color.FromArgb(71, 85, 105), Location = new Point(18, 23), Size = new Size(372, 20), AutoSize = false, AutoEllipsis = true };
            footerPanel.Controls.Add(lblStatus);

            var btnRetry = new Button { Text = L.T("res.btn_retry"), Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), Size = new Size(114, 34), Location = new Point(158, 16), BackColor = Color.FromArgb(37, 99, 235), ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, Visible = false };
            btnRetry.FlatAppearance.BorderSize = 0;
            footerPanel.Controls.Add(btnRetry);

            var btnOpenDir = new Button { Text = L.T("res.btn_opendir"), Font = new Font("Segoe UI", 8.5f), Size = new Size(134, 34), Location = new Point(278, 16), BackColor = Color.FromArgb(241, 245, 249), ForeColor = Color.FromArgb(30, 41, 59), FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, Visible = false };
            btnOpenDir.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btnOpenDir.Click += (s, e) => { try { Process.Start("explorer.exe", workDir); } catch { } };
            footerPanel.Controls.Add(btnOpenDir);

            var btnOpenReport = new Button { Text = L.T("res.btn_open_report"), Font = new Font("Segoe UI", 8.5f), Size = new Size(114, 34), Location = new Point(418, 16), BackColor = Color.FromArgb(241, 245, 249), ForeColor = Color.FromArgb(30, 41, 59), FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, Visible = false };
            btnOpenReport.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            footerPanel.Controls.Add(btnOpenReport);

            var btnClose = new Button { Text = L.T("res.btn_close"), Font = new Font("Segoe UI", 9f, FontStyle.Bold), Size = new Size(96, 34), Location = new Point(538, 16), BackColor = Color.FromArgb(226, 232, 240), ForeColor = Color.FromArgb(30, 41, 59), FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, Visible = false };
            btnClose.FlatAppearance.BorderSize = 0;
            btnClose.Click += (s, e) => form.Close();
            footerPanel.Controls.Add(btnClose);

            var lvTip = new ToolTip { InitialDelay = 250, AutoPopDelay = 12000 };
            lvTip.SetToolTip(btnPrinter, L.T("prt.opt_name"));
            ListViewItem lastTipItem = null;
            lv.MouseMove += (s, e) =>
            {
                var hit = lv.HitTest(e.Location);
                if (hit.Item != lastTipItem)
                {
                    lastTipItem = hit.Item;
                    if (hit.Item != null && !string.IsNullOrEmpty(hit.Item.SubItems[2].Text))
                        lvTip.SetToolTip(lv, string.Format("{0} [{1}]\n{2}", hit.Item.Text, hit.Item.SubItems[1].Text, hit.Item.SubItems[2].Text));
                    else
                        lvTip.SetToolTip(lv, "");
                }
            };

            var autoCloseTimer = new System.Windows.Forms.Timer { Interval = 1000 };

            form.Controls.Add(listPanel);
            form.Controls.Add(headerPanel);
            form.Controls.Add(topBar);
            form.Controls.Add(footerPanel);

            autoCloseTimer.Tick += (s, e) =>
            {
                closeRem--;
                if (closeRem <= 0) { autoCloseTimer.Stop(); form.Close(); return; }
                lblStatus.Text = L.F("res.foot_autoclose", closeRem);
            };
            form.FormClosed += (s, e) => { try { autoCloseTimer.Stop(); autoCloseTimer.Dispose(); } catch { } };

            btnOpenReport.Click += (s, e) =>
            {
                autoCloseTimer.Stop();
                if (phase == "ok")
                {
                    lblStatus.Text = ConfigService.ReportPath;
                    btnClose.Text = L.T("res.btn_close");
                }
                try { Process.Start("notepad.exe", ConfigService.ReportPath); } catch { }
            };

            btnPrinter.Click += (s, e) =>
            {
                autoCloseTimer.Stop();
                if (phase == "ok")
                {
                    lblStatus.Text = ConfigService.ReportPath;
                    btnClose.Text = L.T("res.btn_close");
                }
                PrinterForm.Show(form);
            };

            var resultsMap = new Dictionary<string, ItemResult>();
            var orderList = orderedItems.Select(x => x.id).ToList();

            Action<string, string, string> setRowUi = (id, statusCode, detailText) =>
            {
                if (form.IsDisposed) return;
                form.BeginInvoke((Action)(() =>
                {
                    if (!rowMap.ContainsKey(id)) return;
                    var lvi = rowMap[id];
                    lvi.SubItems[1].Text = L.StatusLabel(statusCode);
                    lvi.SubItems[2].Text = detailText ?? "";
                    switch (statusCode)
                    {
                        case "INSTALLING":
                            lvi.SubItems[1].ForeColor = Color.FromArgb(37, 99, 235);
                            lvi.SubItems[1].Font = new Font("Segoe UI", 9f, FontStyle.Bold);
                            break;
                        case "SUCCESS":
                            lvi.SubItems[1].ForeColor = Color.FromArgb(21, 128, 61);
                            lvi.SubItems[1].Font = new Font("Segoe UI", 9f, FontStyle.Bold);
                            break;
                        case "SKIPPED":
                            lvi.SubItems[1].ForeColor = Color.FromArgb(3, 105, 161);
                            lvi.SubItems[1].Font = new Font("Segoe UI", 9f, FontStyle.Regular);
                            break;
                        case "FAILED":
                            lvi.SubItems[1].ForeColor = Color.FromArgb(180, 83, 9);
                            lvi.SubItems[1].Font = new Font("Segoe UI", 9f, FontStyle.Bold);
                            break;
                        case "ERROR":
                            lvi.SubItems[1].ForeColor = Color.FromArgb(185, 28, 28);
                            lvi.SubItems[1].Font = new Font("Segoe UI", 9f, FontStyle.Bold);
                            break;
                        default:
                            lvi.SubItems[1].ForeColor = Color.FromArgb(100, 116, 139);
                            break;
                    }
                    try { lvi.EnsureVisible(); } catch { }
                }));
            };

            Action<string, string, string, string, string> setResult = (id, name, status, detail, manual) =>
            {
                resultsMap[id] = new ItemResult
                {
                    Id = id, Name = name, Status = status, Detail = detail, ManualInstaller = manual ?? ""
                };
                AppInstaller.WriteLog(name + ": " + detail, status);
                if ((status == "FAILED" || status == "ERROR") && !string.IsNullOrEmpty(manual))
                    AppInstaller.WriteLog(L.F("res.log_manual", manual), "WARN");

                string uiDetail = !string.IsNullOrEmpty(manual) ? detail + " | " + Path.GetFileName(manual) : detail;
                setRowUi(id, status, uiDetail);
            };

            Action<List<AppItem>> executeBatchAsync = batchToRun =>
            {
                phase = "run";
                form.ControlBox = false;
                btnPrinter.Visible = false;
                lblStatus.Location = new Point(18, 23);
                lblStatus.Size = new Size(372, 20);
                btnRetry.Visible = false;
                btnOpenDir.Visible = false;
                btnOpenReport.Visible = false;
                btnClose.Visible = false;
                topBar.BackColor = Color.FromArgb(37, 99, 235);
                lblTitle.Text = L.T("res.title_run");
                lblTitle.ForeColor = Color.FromArgb(15, 23, 42);
                lblSub.Text = L.T("res.sub_run");
                lblStatus.Text = L.F("res.foot_proc", batchToRun.Count);

                var bg = new Thread(() =>
                {
                    ConfigService.RunCommandCapture("powershell.exe",
                        "-NoProfile -ExecutionPolicy Bypass -Command \"Get-NetAdapter -ErrorAction SilentlyContinue | Where-Object { $_.Status -eq 'Disabled' } | Enable-NetAdapter -Confirm:$false -ErrorAction SilentlyContinue\"");

                    foreach (var it in batchToRun)
                        AppInstaller.ExecuteItem(it, workDir, cfg, setRowUi, setResult);

                    try { NativeMethods.SHChangeNotify(0x08000000, 0x0000, IntPtr.Zero, IntPtr.Zero); } catch { }

                    var allRes = orderList.Where(id => resultsMap.ContainsKey(id)).Select(id => resultsMap[id]).ToList();
                    int succ = allRes.Count(r => r.Status == "SUCCESS");
                    int skip = allRes.Count(r => r.Status == "SKIPPED");
                    int fail = allRes.Count(r => r.Status == "FAILED");
                    int err = allRes.Count(r => r.Status == "ERROR");
                    int probs = fail + err;

                    AppInstaller.WriteReport(allRes, succ, skip, fail, err);

                    if (probs == 0 && File.Exists(ConfigService.ReportPath) && File.Exists(ConfigService.LogPath))
                    {
                        finalExitCode = 0;
                        try { if (File.Exists(ConfigService.ConfigPath)) File.Delete(ConfigService.ConfigPath); } catch { }
                        try { if (File.Exists(ConfigService.BackupConfigPath)) File.Delete(ConfigService.BackupConfigPath); } catch { }

                        form.BeginInvoke((Action)(() =>
                        {
                            phase = "ok";
                            form.ControlBox = true;
                            topBar.BackColor = Color.FromArgb(22, 163, 74);
                            lblTitle.Text = L.T("res.title_ok");
                            lblTitle.ForeColor = Color.FromArgb(21, 128, 61);
                            lblSub.Text = L.F("res.sub_ok", succ, skip);
                            btnPrinter.Visible = true;
                            lblStatus.Location = new Point(62, 23);
                            lblStatus.Size = new Size(330, 20);
                            btnOpenReport.Location = new Point(400, 16);
                            btnOpenReport.Size = new Size(132, 34);
                            btnOpenReport.Visible = File.Exists(ConfigService.ReportPath);
                            btnClose.BackColor = Color.FromArgb(22, 163, 74);
                            btnClose.ForeColor = Color.White;
                            btnClose.Visible = true;
                            if (cfg.runPrinterAfter)
                            {
                                btnClose.Text = L.T("res.btn_close");
                                lblStatus.Text = L.T("res.foot_printer_wait");
                                PrinterForm.Show(form);
                                lblStatus.Text = ConfigService.ReportPath;
                            }
                            else
                            {
                                btnClose.Text = L.T("res.btn_close_now");
                                closeRem = 10;
                                lblStatus.Text = L.F("res.foot_autoclose", closeRem);
                                autoCloseTimer.Start();
                            }
                        }));
                    }
                    else
                    {
                        finalExitCode = 1;
                        form.BeginInvoke((Action)(() =>
                        {
                            phase = "warn";
                            form.ControlBox = true;
                            topBar.BackColor = Color.FromArgb(217, 119, 6);
                            lblTitle.Text = L.T("res.title_warn");
                            lblTitle.ForeColor = Color.FromArgb(180, 83, 9);
                            lblSub.Text = L.F("res.sub_warn", probs);
                            btnPrinter.Visible = true;
                            lblStatus.Location = new Point(62, 23);
                            lblStatus.Size = new Size(92, 20);
                            lblStatus.Text = L.F("res.foot_warn", succ + skip, probs);
                            btnRetry.Visible = true;
                            btnOpenDir.Visible = true;
                            btnOpenReport.Location = new Point(418, 16);
                            btnOpenReport.Size = new Size(114, 34);
                            btnOpenReport.Visible = File.Exists(ConfigService.ReportPath);
                            btnClose.Text = L.T("res.btn_close");
                            btnClose.BackColor = Color.FromArgb(226, 232, 240);
                            btnClose.ForeColor = Color.FromArgb(30, 41, 59);
                            btnClose.Visible = true;
                        }));
                    }
                }) { IsBackground = true };
                bg.Start();
            };

            btnRetry.Click += (s, e) =>
            {
                var failedIds = orderList.Where(id => resultsMap.ContainsKey(id) &&
                    (resultsMap[id].Status == "FAILED" || resultsMap[id].Status == "ERROR")).ToList();
                if (failedIds.Count > 0)
                {
                    AppInstaller.WriteLog(L.F("res.log_retry", failedIds.Count), "INFO");
                    executeBatchAsync(orderedItems.Where(i => failedIds.Contains(i.id)).ToList());
                }
            };

            form.Shown += (s, e) => executeBatchAsync(orderedItems);
            UiHelpers.DisableMnemonics(form);
            form.ShowDialog();

            bool shouldCleanAll = (finalExitCode == 0);
            if (!shouldCleanAll && Directory.Exists(ConfigService.TempDir))
            {
                int errCnt = resultsMap.Values.Count(r => r.Status == "FAILED" || r.Status == "ERROR");
                if (errCnt > 0)
                {
                    var ans = MessageBox.Show(
                        L.F("res.confirm_clean_msg", errCnt),
                        L.T("res.confirm_clean_title"),
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question,
                        MessageBoxDefaultButton.Button1);
                    if (ans == DialogResult.Yes) shouldCleanAll = true;
                }
            }

            if (shouldCleanAll)
            {
                CleanupDriveCArtifacts();
            }
            return finalExitCode;
        }

        public static void CleanupDriveCArtifacts()
        {
            try { Directory.SetCurrentDirectory(@"C:\"); } catch { }

            var rootFiles = new[]
            {
                ConfigService.ConfigPath,
                ConfigService.BackupConfigPath,
                @"C:\Windows\System32\Sysprep\unattend.xml"
            };

            foreach (string f in rootFiles)
            {
                try { if (File.Exists(f)) { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); } } catch { }
            }

            // Immediately remove unlocked installer folders/files inside C:\SetupTemp before self-deleting usb.exe
            if (Directory.Exists(ConfigService.TempDir))
            {
                try
                {
                    foreach (string dir in Directory.GetDirectories(ConfigService.TempDir))
                    {
                        try { Directory.Delete(dir, true); } catch { }
                    }
                    foreach (string f in Directory.GetFiles(ConfigService.TempDir))
                    {
                        if (string.Equals(Path.GetFileName(f), "usb.exe", StringComparison.OrdinalIgnoreCase)) continue;
                        try { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); } catch { }
                    }
                }
                catch { }
            }

            // Spawn detached cmd retry loop using ping (never timeout.exe, which aborts when stdin is null)
            string cmdArgs =
                "/c \"for /L %i in (1,1,15) do (" +
                "ping -n 2 127.0.0.1 >nul & " +
                "attrib -r -s -h \"C:\\SetupTemp\\*.*\" /s /d >nul 2>&1 & " +
                "rmdir /s /q \"C:\\SetupTemp\" >nul 2>&1 & " +
                "del /f /q \"C:\\SetupConfig.json\" \"C:\\Windows\\Setup\\SetupConfig.json\" \"C:\\Windows\\System32\\Sysprep\\unattend.xml\" >nul 2>&1 & " +
                "if not exist \"C:\\SetupTemp\" exit)\"";

            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = cmdArgs,
                WorkingDirectory = @"C:\",
                CreateNoWindow = true,
                UseShellExecute = false
            });
        }
    }
}
