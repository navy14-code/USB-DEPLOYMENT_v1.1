using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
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
        private static string GetPillThemeForStatus(string code)
        {
            if (code == "SUCCESS") return "green";
            if (code == "INSTALLING") return "blue";
            if (code == "SKIPPED") return "blue";
            if (code == "FAILED") return "amber";
            if (code == "ERROR") return "red";
            return "slate";
        }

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

            if (!LicenseService.VerifyStage2Session(cfg))
            {
                AppInstaller.WriteLog(L.T("lic.err_stage2"), "ERROR");
                MessageBox.Show(L.T("lic.err_stage2"),
                    L.T("app.title"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }

            var allItems = ConfigService.MergeAllItems(manifest, cfg);
            var selectedRaw = allItems.Where(i => cfg.selected.Contains(i.id)).ToList();
            var orderedItems = new List<AppItem>();
            orderedItems.AddRange(selectedRaw.Where(i => i.phase != "end"));
            var endList = selectedRaw.Where(i => i.phase == "end").ToList();
            orderedItems.AddRange(endList.Where(i => i.type == "purge_office_oem"));
            orderedItems.AddRange(endList.Where(i => i.type != "purge_office_oem" && !(i.type ?? "").StartsWith("tweak_")));
            orderedItems.AddRange(endList.Where(i => (i.type ?? "").StartsWith("tweak_")));

            int finalExitCode = 0;
            string phase = "run";
            int closeRem = 10;
            bool allowClose = false;

            var form = new Form
            {
                Text = L.T("app.title"),
                ClientSize = new Size(660, 500),
                StartPosition = FormStartPosition.CenterScreen,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = true,
                TopMost = false,
                Font = new Font("Segoe UI", 9.5f),
                BackColor = Color.FromArgb(241, 245, 249),
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application
            };
            form.FormClosing += (s, e) =>
            {
                if (!allowClose && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            };

            // ── Hero Header ─────────────────────────────────────────
            var headerPanel = new Panel { Dock = DockStyle.Top, Height = 72, BackColor = Color.White };
            var picHdr = new PictureBox
            {
                Size = new Size(38, 38),
                Location = new Point(20, 17),
                SizeMode = PictureBoxSizeMode.Normal,
                Image = UiHelpers.MakeHeroIcon("copy", "blue", 38)
            };
            var lblTitle = new Label
            {
                Text = L.T("res.title_run"),
                Font = new Font("Segoe UI", 12.25f, FontStyle.Bold),
                ForeColor = Color.FromArgb(15, 23, 42),
                Location = new Point(70, 13),
                Size = new Size(442, 24),
                AutoEllipsis = true
            };
            var lblSub = new Label
            {
                Text = L.T("res.sub_run"),
                Font = new Font("Segoe UI", 8.75f),
                ForeColor = Color.FromArgb(100, 116, 139),
                Location = new Point(71, 39),
                Size = new Size(442, 20),
                AutoEllipsis = true
            };
            var pillSummary = new PillBadge
            {
                Location = new Point(530, 25),
                Width = 110,
                Height = 22
            };
            pillSummary.SetPill(L.IsEn ? "Running" : "Đang chạy", "blue", true);

            headerPanel.Controls.AddRange(new Control[] { picHdr, lblTitle, lblSub, pillSummary });
            headerPanel.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = Color.FromArgb(226, 232, 240) });

            // ── Modern Rounded Table ────────────────────────────────
            var listPanel = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(20, 14, 20, 14),
                BackColor = Color.FromArgb(241, 245, 249)
            };
            var tblCard = new RoundedCard
            {
                Dock = DockStyle.Fill,
                Radius = 7,
                FillColor = Color.White,
                BorderCol = Color.FromArgb(203, 213, 225),
                Padding = new Padding(2, 36, 2, 2)
            };

            // Table Header Row painted inside top of tblCard
            var tblHdr = new Panel
            {
                Location = new Point(2, 2),
                Size = new Size(616, 33),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Color.FromArgb(248, 250, 252)
            };
            tblHdr.Paint += (s, e) =>
            {
                Graphics g = e.Graphics;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                using (var fnt = new Font("Segoe UI", 8f, FontStyle.Bold))
                {
                    Color c = Color.FromArgb(100, 116, 139);
                    TextRenderer.DrawText(g, L.T("res.col_item").ToUpperInvariant(), fnt,
                        new Rectangle(14, 0, 210, 32), c, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
                    TextRenderer.DrawText(g, L.T("res.col_status").ToUpperInvariant(), fnt,
                        new Rectangle(228, 0, 114, 32), c, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
                    TextRenderer.DrawText(g, L.T("res.col_detail").ToUpperInvariant(), fnt,
                        new Rectangle(346, 0, 260, 32), c, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
                }
                using (var pen = new Pen(Color.FromArgb(226, 232, 240), 1f))
                    g.DrawLine(pen, 0, tblHdr.Height - 1, tblHdr.Width, tblHdr.Height - 1);
            };
            tblCard.Controls.Add(tblHdr);

            var rowHeightImg = new ImageList { ImageSize = new Size(1, 36) };
            var lv = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = false,
                OwnerDraw = true,
                HeaderStyle = ColumnHeaderStyle.None,
                Font = new Font("Segoe UI", 9.25f),
                BackColor = Color.White,
                BorderStyle = BorderStyle.None,
                SmallImageList = rowHeightImg
            };
            lv.Columns.Add(L.T("res.col_item"), 224);
            lv.Columns.Add(L.T("res.col_status"), 118);
            lv.Columns.Add(L.T("res.col_detail"), 254);

            var pillFont = new Font("Segoe UI", 7.75f, FontStyle.Bold);
            var boldRowFont = new Font("Segoe UI", 9.25f, FontStyle.Bold);
            var regRowFont = new Font("Segoe UI", 8.75f, FontStyle.Regular);

            lv.DrawColumnHeader += (s, e) => { e.DrawDefault = false; };
            lv.DrawItem += (s, e) =>
            {
                Graphics g = e.Graphics;
                bool sel = e.Item.Selected;
                using (var br = new SolidBrush(sel ? Color.FromArgb(248, 250, 252) : Color.White))
                    g.FillRectangle(br, e.Bounds);
                using (var pen = new Pen(Color.FromArgb(241, 245, 249), 1f))
                    g.DrawLine(pen, e.Bounds.Left + 8, e.Bounds.Bottom - 1, e.Bounds.Right - 8, e.Bounds.Bottom - 1);
            };
            lv.DrawSubItem += (s, e) =>
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

                if (e.ColumnIndex == 0)
                {
                    var r = new Rectangle(e.Bounds.X + 10, e.Bounds.Y, e.Bounds.Width - 14, e.Bounds.Height);
                    TextRenderer.DrawText(g, e.SubItem.Text, boldRowFont, r, Color.FromArgb(15, 23, 42),
                        TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }
                else if (e.ColumnIndex == 1)
                {
                    string code = (e.Item.Tag as string) ?? "PENDING";
                    string theme = GetPillThemeForStatus(code);
                    string txt = e.SubItem.Text ?? "";
                    Size sz = TextRenderer.MeasureText(txt, pillFont);
                    int pw = Math.Min(e.Bounds.Width - 8, Math.Max(68, sz.Width + 16));
                    int ph = 22;
                    var pillRect = new Rectangle(e.Bounds.X + 4, e.Bounds.Y + (e.Bounds.Height - ph) / 2, pw, ph);
                    UiHelpers.DrawPill(g, pillRect, txt, theme, pillFont);
                }
                else
                {
                    var r = new Rectangle(e.Bounds.X + 4, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height);
                    TextRenderer.DrawText(g, e.SubItem.Text, regRowFont, r, Color.FromArgb(71, 85, 105),
                        TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }
            };

            var rowMap = new Dictionary<string, ListViewItem>();
            foreach (var it in orderedItems)
            {
                var lvi = new ListViewItem(it.GetDisplayName(L.IsEn))
                {
                    UseItemStyleForSubItems = false,
                    Tag = "PENDING"
                };
                lvi.SubItems.Add(L.StatusLabel("PENDING"));
                lvi.SubItems.Add("");
                lv.Items.Add(lvi);
                rowMap[it.id] = lvi;
            }
            tblCard.Controls.Add(lv);
            listPanel.Controls.Add(tblCard);

            // ── Footer ──────────────────────────────────────────────
            var footerPanel = new Panel { Dock = DockStyle.Bottom, Height = 60, BackColor = Color.FromArgb(248, 250, 252) };
            footerPanel.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Color.FromArgb(226, 232, 240) });

            var lblStatus = new Label
            {
                Text = L.T("res.foot_init"),
                Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
                ForeColor = Color.FromArgb(100, 116, 139),
                Location = new Point(20, 20),
                Size = new Size(340, 20),
                AutoSize = false,
                AutoEllipsis = true
            };
            footerPanel.Controls.Add(lblStatus);

            ModernButton btnPrinter = UiHelpers.MakeBtn("", "icon", 38, 34);
            btnPrinter.Image = UiHelpers.MakePrinterGlyph(Color.FromArgb(29, 78, 216), 17);
            btnPrinter.Location = new Point(362, 13);
            btnPrinter.Visible = false;
            footerPanel.Controls.Add(btnPrinter);

            ModernButton btnRetry = UiHelpers.MakeBtn(L.T("res.btn_retry"), "primary", 114, 34);
            btnRetry.Location = new Point(164, 13);
            btnRetry.Visible = false;
            footerPanel.Controls.Add(btnRetry);

            ModernButton btnOpenDir = UiHelpers.MakeBtn(L.T("res.btn_opendir"), "outline", 132, 34);
            btnOpenDir.Location = new Point(284, 13);
            btnOpenDir.Visible = false;
            btnOpenDir.Click += (s, e) => { try { Process.Start("explorer.exe", workDir); } catch { } };
            footerPanel.Controls.Add(btnOpenDir);

            ModernButton btnOpenReport = UiHelpers.MakeBtn(L.T("res.btn_open_report"), "outline", 116, 34);
            btnOpenReport.Location = new Point(422, 13);
            btnOpenReport.Visible = false;
            footerPanel.Controls.Add(btnOpenReport);

            ModernButton btnClose = UiHelpers.MakeBtn(L.T("res.btn_close"), "outline", 96, 34);
            btnClose.Location = new Point(544, 13);
            btnClose.Visible = false;
            btnClose.Click += (s, e) => { allowClose = true; form.Close(); };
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
            form.Controls.Add(footerPanel);

            autoCloseTimer.Tick += (s, e) =>
            {
                closeRem--;
                if (closeRem <= 0) { autoCloseTimer.Stop(); allowClose = true; form.Close(); return; }
                lblStatus.Text = L.F("res.foot_autoclose", closeRem);
            };
            form.FormClosed += (s, e) =>
            {
                try { autoCloseTimer.Stop(); autoCloseTimer.Dispose(); } catch { }
                try { rowHeightImg.Dispose(); pillFont.Dispose(); boldRowFont.Dispose(); regRowFont.Dispose(); } catch { }
            };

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
                    lvi.Tag = statusCode;
                    lvi.SubItems[1].Text = L.StatusLabel(statusCode);
                    lvi.SubItems[2].Text = detailText ?? "";
                    lv.Invalidate(lvi.Bounds);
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
                allowClose = false;
                picHdr.Image = UiHelpers.MakeHeroIcon("copy", "blue", 38);
                pillSummary.SetPill(L.IsEn ? "Running" : "Đang chạy", "blue", true);
                btnPrinter.Visible = false;
                lblStatus.Location = new Point(20, 20);
                lblStatus.Size = new Size(370, 20);
                btnRetry.Visible = false;
                btnOpenDir.Visible = false;
                btnOpenReport.Visible = false;
                btnClose.Visible = false;
                lblTitle.Text = L.T("res.title_run");
                lblTitle.ForeColor = Color.FromArgb(29, 78, 216);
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
                            allowClose = true;
                            picHdr.Image = UiHelpers.MakeHeroIcon("check", "green", 38);
                            lblTitle.Text = L.T("res.title_ok");
                            lblTitle.ForeColor = Color.FromArgb(4, 120, 87);
                            lblSub.Text = L.F("res.sub_ok", succ, skip);
                            pillSummary.SetPill(string.Format("{0} / {1} {2}", succ + skip, orderedItems.Count, L.IsEn ? "Done" : "Hoàn tất"), "green", true);

                            btnPrinter.Location = new Point(362, 13);
                            btnPrinter.Visible = true;
                            lblStatus.Location = new Point(20, 20);
                            lblStatus.Size = new Size(334, 20);
                            btnOpenReport.Location = new Point(408, 13);
                            btnOpenReport.Size = new Size(116, 34);
                            btnOpenReport.Visible = File.Exists(ConfigService.ReportPath);
                            btnClose.Size = new Size(108, 34);
                            btnClose.Location = new Point(532, 13);
                            btnClose.SetKind("green");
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
                            allowClose = true;
                            picHdr.Image = UiHelpers.MakeHeroIcon("warn", "amber", 38);
                            lblTitle.Text = L.T("res.title_warn");
                            lblTitle.ForeColor = Color.FromArgb(180, 83, 9);
                            lblSub.Text = L.F("res.sub_warn", probs);
                            pillSummary.SetPill(string.Format("{0} / {1} OK", succ + skip, orderedItems.Count), "amber", true);

                            btnPrinter.Location = new Point(120, 13);
                            btnPrinter.Visible = true;
                            lblStatus.Location = new Point(20, 20);
                            lblStatus.Size = new Size(94, 20);
                            lblStatus.Text = L.F("res.foot_warn", succ + skip, probs);
                            btnRetry.Visible = true;
                            btnOpenDir.Visible = true;
                            btnOpenReport.Location = new Point(422, 13);
                            btnOpenReport.Size = new Size(116, 34);
                            btnOpenReport.Visible = File.Exists(ConfigService.ReportPath);
                            btnClose.Text = L.T("res.btn_close");
                            btnClose.Size = new Size(96, 34);
                            btnClose.Location = new Point(544, 13);
                            btnClose.SetKind("outline");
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
