using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Windows.Forms;
using USBDeploy.Services;

namespace USBDeploy.UI
{
    public static class PrinterForm
    {
        public static void Show(IWin32Window owner)
        {
            string downloadsDir = PrinterService.GetDownloadsFolder();
            string subnetPrefix = PrinterService.GetLocalSubnetPrefix();

            List<DetectedPrinterInfo> printers = PrinterService.ScanUsbPrinters();
            int selectedIdx = 0;

            List<DetectedPrinterInfo> lanPrinters = new List<DetectedPrinterInfo>();
            int lanSelectedIdx = 0;
            DetectedPrinterInfo manualLanProbe = null;
            bool hasScannedLanOnce = false;

            bool isLanMode = false;
            bool isLanScanning = false;

            string phase = "ready"; // ready | watching | installing | done | err
            string stepText = "";
            string errorText = "";
            string activePrinterName = "";
            bool userEditedModel = false;
            bool suppressTextEvent = false;
            bool suppressComboEvent = false;
            bool watcherHandlingFile = false;
            bool watchingMsCatalog = false;

            var form = new Form
            {
                Text = L.T("prt.win_title"),
                ClientSize = new Size(600, 536),
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                TopMost = false,
                Font = new Font("Segoe UI", 9.5f),
                BackColor = Color.FromArgb(241, 245, 249),
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application
            };
            form.FormClosing += (s, e) =>
            {
                if (phase == "installing" || isLanScanning) e.Cancel = true;
            };

            var topBar = new Panel { Dock = DockStyle.Top, Height = 4, BackColor = Color.FromArgb(37, 99, 235) };
            var headerPanel = new Panel { Dock = DockStyle.Top, Height = 56, BackColor = Color.White };

            var lblHeaderTitle = new Label
            {
                Text = L.T("prt.hdr_title"),
                Font = new Font("Segoe UI", 13f, FontStyle.Bold),
                ForeColor = Color.FromArgb(15, 23, 42),
                AutoSize = true,
                Location = new Point(18, 15)
            };
            headerPanel.Controls.Add(lblHeaderTitle);
            headerPanel.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = Color.FromArgb(226, 232, 240) });

            // Mode switcher bar (USB Printer vs LAN IP Printer)
            var modePanel = new Panel { Dock = DockStyle.Top, Height = 42, BackColor = Color.FromArgb(248, 250, 252) };
            var btnModeUsb = new Button
            {
                Text = L.T("prt.tab_usb"),
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                Location = new Point(16, 6),
                Size = new Size(280, 30),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            var btnModeLan = new Button
            {
                Text = L.T("prt.tab_lan"),
                Font = new Font("Segoe UI", 9f),
                Location = new Point(304, 6),
                Size = new Size(280, 30),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            modePanel.Controls.Add(btnModeUsb);
            modePanel.Controls.Add(btnModeLan);
            modePanel.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = Color.FromArgb(226, 232, 240) });

            // Main container
            var bodyPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(241, 245, 249), Padding = new Padding(16, 12, 16, 12) };

            // Stepper (4 pills across 568px: each 136px + 8px gap)
            string[] usbStepTitleKeys = { "prt.s1_t", "prt.s2_t", "prt.s3_t", "prt.s4_t" };
            string[] usbStepSubKeys = { "prt.s1_s", "prt.s2_s", "prt.s3_s", "prt.s4_s" };
            string[] lanStepTitleKeys = { "prt.lan_s1_t", "prt.s2_t", "prt.lan_s3_t", "prt.s4_t" };
            string[] lanStepSubKeys = { "prt.lan_s1_s", "prt.s2_s", "prt.lan_s3_s", "prt.s4_s" };

            var stepPanels = new Panel[4];
            var stepStrips = new Panel[4];
            var stepTitles = new Label[4];
            var stepSubs = new Label[4];
            for (int i = 0; i < 4; i++)
            {
                int x = 16 + i * 144;
                var sp = new Panel { Location = new Point(x, 12), Size = new Size(136, 40), BackColor = Color.White };
                var stStrip = new Panel { Dock = DockStyle.Left, Width = 4, BackColor = Color.FromArgb(203, 213, 225) };
                var lblT = new Label { Text = L.T(usbStepTitleKeys[i]), Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), ForeColor = Color.FromArgb(71, 85, 105), AutoSize = true, Location = new Point(9, 4) };
                var lblS = new Label { Text = L.T(usbStepSubKeys[i]), Font = new Font("Segoe UI", 8f), ForeColor = Color.FromArgb(100, 116, 139), AutoSize = true, Location = new Point(9, 20) };
                sp.Controls.Add(lblT);
                sp.Controls.Add(lblS);
                sp.Controls.Add(stStrip);
                int idx = i;
                sp.Paint += (s, e) =>
                {
                    using (var pen = new Pen(Color.FromArgb(203, 213, 225), 1))
                        e.Graphics.DrawRectangle(pen, 0, 0, sp.Width - 1, sp.Height - 1);
                };
                bodyPanel.Controls.Add(sp);
                stepPanels[idx] = sp;
                stepStrips[idx] = stStrip;
                stepTitles[idx] = lblT;
                stepSubs[idx] = lblS;
            }

            // LAN IP Input & Discovered Printers Panel
            var pnlLanBar = new Panel { Location = new Point(16, 60), Size = new Size(568, 70), BackColor = Color.White, Visible = false };
            pnlLanBar.Paint += (s, e) =>
            {
                using (var pen = new Pen(Color.FromArgb(203, 213, 225), 1))
                    e.Graphics.DrawRectangle(pen, 0, 0, pnlLanBar.Width - 1, pnlLanBar.Height - 1);
            };
            var lblIp = new Label { Text = L.T("prt.lan_ip_lbl"), Font = new Font("Segoe UI", 9f, FontStyle.Bold), ForeColor = Color.FromArgb(51, 65, 85), Location = new Point(10, 11), AutoSize = true };
            var txtIp = new TextBox { Font = new Font("Consolas", 9.5f, FontStyle.Bold), Location = new Point(36, 8), Size = new Size(394, 24), BorderStyle = BorderStyle.FixedSingle };
            txtIp.HandleCreated += (s, e) => NativeMethods.SendMessageW(txtIp.Handle, 0x1501, (IntPtr)1, L.T("prt.lan_ip_ph"));
            var btnTestIp = new Button { Text = L.T("prt.lan_test_ip"), Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), Location = new Point(438, 7), Size = new Size(118, 26), BackColor = Color.FromArgb(248, 250, 252), ForeColor = Color.FromArgb(30, 41, 59), FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand };
            btnTestIp.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btnTestIp.FlatAppearance.MouseOverBackColor = Color.FromArgb(226, 232, 240);
            var cmbLanDevices = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 8.5f), Location = new Point(10, 40), Size = new Size(546, 23) };
            pnlLanBar.Controls.Add(lblIp);
            pnlLanBar.Controls.Add(txtIp);
            pnlLanBar.Controls.Add(btnTestIp);
            pnlLanBar.Controls.Add(cmbLanDevices);
            bodyPanel.Controls.Add(pnlLanBar);

            // Device Card
            var devCard = new Panel { Location = new Point(16, 62), Size = new Size(568, 86), BackColor = Color.White };
            devCard.Paint += (s, e) =>
            {
                using (var pen = new Pen(Color.FromArgb(203, 213, 225), 1))
                    e.Graphics.DrawRectangle(pen, 0, 0, devCard.Width - 1, devCard.Height - 1);
            };
            var picDev = new PictureBox { Location = new Point(14, 14), Size = new Size(36, 36), SizeMode = PictureBoxSizeMode.Zoom, Image = UiHelpers.MakePrinterBadgeIcon(Color.FromArgb(37, 99, 235), 36) };
            var lblDevName = new Label { Font = new Font("Segoe UI", 11f, FontStyle.Bold), ForeColor = Color.FromArgb(15, 23, 42), Location = new Point(58, 12), Size = new Size(345, 22), AutoEllipsis = true };
            var lblDevTag = new Label { Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), ForeColor = Color.White, BackColor = Color.FromArgb(217, 119, 6), Location = new Point(408, 13), Size = new Size(146, 21), TextAlign = ContentAlignment.MiddleCenter };
            var lblDevSub = new Label { Font = new Font("Segoe UI", 8.5f), ForeColor = Color.FromArgb(71, 85, 105), Location = new Point(58, 36), Size = new Size(496, 42) };

            var lblSelectDev = new Label { Text = L.T("prt.select_device"), Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), ForeColor = Color.FromArgb(71, 85, 105), Location = new Point(58, 46), AutoSize = true, Visible = false };
            var cmbDevices = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 8.5f), Location = new Point(142, 42), Size = new Size(412, 22), Visible = false };

            devCard.Controls.Add(picDev);
            devCard.Controls.Add(lblDevName);
            devCard.Controls.Add(lblDevTag);
            devCard.Controls.Add(lblDevSub);
            devCard.Controls.Add(lblSelectDev);
            devCard.Controls.Add(cmbDevices);
            bodyPanel.Controls.Add(devCard);

            // Action Card
            var actCard = new Panel { Location = new Point(16, 158), Size = new Size(568, 208), BackColor = Color.White };
            actCard.Paint += (s, e) =>
            {
                using (var pen = new Pen(Color.FromArgb(203, 213, 225), 1))
                    e.Graphics.DrawRectangle(pen, 0, 0, actCard.Width - 1, actCard.Height - 1);
            };

            var lblActTitle = new Label { Font = new Font("Segoe UI", 10f, FontStyle.Bold), ForeColor = Color.FromArgb(15, 23, 42), Location = new Point(14, 12), Size = new Size(540, 22), AutoEllipsis = true };
            var lblActDesc = new Label { Font = new Font("Segoe UI", 8.5f), ForeColor = Color.FromArgb(71, 85, 105), Location = new Point(14, 34), Size = new Size(540, 42) };

            // Editable model input section
            bool isModelWarnStyle = false;
            var pnlModelBox = new Panel { Location = new Point(14, 78), Size = new Size(540, 56), BackColor = Color.FromArgb(248, 250, 252) };
            pnlModelBox.Paint += (s, e) =>
            {
                Color c = isModelWarnStyle ? Color.FromArgb(217, 119, 6) : Color.FromArgb(203, 213, 225);
                using (var pen = new Pen(c, 1))
                    e.Graphics.DrawRectangle(pen, 0, 0, pnlModelBox.Width - 1, pnlModelBox.Height - 1);
            };
            var lblModel = new Label { Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), ForeColor = Color.FromArgb(51, 65, 85), Location = new Point(8, 5), Size = new Size(524, 16) };
            var txtModel = new TextBox { Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), Location = new Point(8, 25), Size = new Size(524, 24), BorderStyle = BorderStyle.FixedSingle };
            txtModel.HandleCreated += (s, e) => NativeMethods.SendMessageW(txtModel.Handle, 0x1501, (IntPtr)1, L.T("prt.model_ph"));
            pnlModelBox.Controls.Add(lblModel);
            pnlModelBox.Controls.Add(txtModel);

            Action<Button, Color, Color, bool> applyPrimaryBtnStyle = (btn, bg, hoverBg, enabled) =>
            {
                btn.Enabled = enabled;
                if (enabled)
                {
                    btn.BackColor = bg;
                    btn.ForeColor = Color.White;
                    btn.FlatAppearance.MouseOverBackColor = hoverBg;
                }
                else
                {
                    btn.BackColor = Color.FromArgb(203, 213, 225);
                    btn.ForeColor = Color.FromArgb(100, 116, 139);
                    btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(203, 213, 225);
                }
            };

            // Progress bar area (visible when phase == "installing")
            double barRatio = 0.25;
            var barPanel = new Panel { Location = new Point(14, 90), Size = new Size(540, 12), BackColor = Color.FromArgb(226, 232, 240), Visible = false };
            barPanel.Paint += (s, e) =>
            {
                int w = (int)Math.Max(0, Math.Min(barPanel.Width, Math.Round(barPanel.Width * barRatio)));
                if (w > 0) using (var br = new SolidBrush(Color.FromArgb(37, 99, 235))) e.Graphics.FillRectangle(br, 0, 0, w, barPanel.Height);
            };
            var lblProgStep = new Label { Font = new Font("Segoe UI", 9f, FontStyle.Bold), ForeColor = Color.FromArgb(29, 78, 216), Location = new Point(14, 112), Size = new Size(540, 40), Visible = false };

            // Action buttons
            var btnPrimary = new Button { Font = new Font("Segoe UI", 9f, FontStyle.Bold), Size = new Size(230, 32), Location = new Point(14, 144), FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand };
            btnPrimary.FlatAppearance.BorderSize = 0;
            var btnSecondary = new Button { Font = new Font("Segoe UI", 9f), Size = new Size(156, 32), Location = new Point(252, 144), FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand };
            btnSecondary.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            var btnPickFile = new Button { Font = new Font("Segoe UI", 9f), Size = new Size(146, 32), Location = new Point(408, 144), BackColor = Color.FromArgb(248, 250, 252), ForeColor = Color.FromArgb(51, 65, 85), FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand };
            btnPickFile.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            var lnkMsCatalog = new LinkLabel
            {
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = Color.FromArgb(100, 116, 139),
                LinkColor = Color.FromArgb(37, 99, 235),
                ActiveLinkColor = Color.FromArgb(29, 78, 216),
                VisitedLinkColor = Color.FromArgb(37, 99, 235),
                Location = new Point(14, 182),
                Size = new Size(540, 20),
                Visible = false
            };

            actCard.Controls.Add(lblActTitle);
            actCard.Controls.Add(lblActDesc);
            actCard.Controls.Add(pnlModelBox);
            actCard.Controls.Add(barPanel);
            actCard.Controls.Add(lblProgStep);
            actCard.Controls.Add(btnPrimary);
            actCard.Controls.Add(btnSecondary);
            actCard.Controls.Add(btnPickFile);
            actCard.Controls.Add(lnkMsCatalog);
            bodyPanel.Controls.Add(actCard);

            // Footer
            var footerPanel = new Panel { Dock = DockStyle.Bottom, Height = 58, BackColor = Color.White };
            footerPanel.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Color.FromArgb(226, 232, 240) });
            var lblFoot = new Label { Font = new Font("Segoe UI", 8.5f), ForeColor = Color.FromArgb(100, 116, 139), Location = new Point(16, 20), Size = new Size(340, 20), AutoEllipsis = true };
            var btnRescan = new Button { Font = new Font("Segoe UI", 9f), Size = new Size(118, 32), Location = new Point(374, 13), BackColor = Color.FromArgb(248, 250, 252), ForeColor = Color.FromArgb(30, 41, 59), FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand };
            btnRescan.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            var btnClose = new Button { Font = new Font("Segoe UI", 9f, FontStyle.Bold), Size = new Size(86, 32), Location = new Point(498, 13), BackColor = Color.FromArgb(226, 232, 240), ForeColor = Color.FromArgb(30, 41, 59), FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, DialogResult = DialogResult.OK };
            btnClose.FlatAppearance.BorderSize = 0;
            btnClose.Click += (s, e) => form.Close();
            footerPanel.Controls.Add(lblFoot);
            footerPanel.Controls.Add(btnRescan);
            footerPanel.Controls.Add(btnClose);

            // FileSystemWatcher for Downloads folder
            FileSystemWatcher dlWatcher = null;
            Action stopWatcher = () =>
            {
                if (dlWatcher != null)
                {
                    try { dlWatcher.EnableRaisingEvents = false; dlWatcher.Dispose(); } catch { }
                    dlWatcher = null;
                }
            };

            Action<Action> safeUi = act =>
            {
                try
                {
                    if (!form.IsDisposed && form.IsHandleCreated)
                        form.BeginInvoke((Action)(() => { if (!form.IsDisposed) act(); }));
                }
                catch { }
            };

            Func<DetectedPrinterInfo> getActivePrinter = () =>
            {
                if (isLanMode)
                {
                    if (manualLanProbe != null) return manualLanProbe;
                    return (lanPrinters.Count > 0 && lanSelectedIdx >= 0 && lanSelectedIdx < lanPrinters.Count)
                        ? lanPrinters[lanSelectedIdx] : null;
                }
                return (printers.Count > 0 && selectedIdx >= 0 && selectedIdx < printers.Count)
                    ? printers[selectedIdx] : null;
            };

            Func<string, string> formatDisplayIp = ip =>
            {
                if (string.IsNullOrEmpty(ip)) return "";
                return ip.IndexOf(':') >= 0 ? "IPv6" : ip;
            };

            Action populateLanCombo = () =>
            {
                suppressComboEvent = true;
                try
                {
                    cmbLanDevices.Items.Clear();
                    foreach (var p in lanPrinters)
                    {
                        string lblName = !string.IsNullOrEmpty(p.ModelName) ? p.ModelName : L.T("prt.lan_item_unknown");
                        string suffix = p.HasInstalledPrinter ? " [" + L.T("prt.lan_item_installed") + "]" : "";
                        bool isV6 = !string.IsNullOrEmpty(p.IpAddress) && p.IpAddress.IndexOf(':') >= 0;
                        string itemTxt = isV6 ? (lblName + " (IPv6)" + suffix) : (p.IpAddress + " — " + lblName + suffix);
                        cmbLanDevices.Items.Add(itemTxt);
                    }
                    if (lanPrinters.Count > 0 && lanSelectedIdx >= 0 && lanSelectedIdx < lanPrinters.Count)
                        cmbLanDevices.SelectedIndex = lanSelectedIdx;
                }
                finally
                {
                    suppressComboEvent = false;
                }
            };

            Action<int, string> setStepState = (idx, state) =>
            {
                if (state == "done")
                {
                    stepPanels[idx].BackColor = Color.FromArgb(240, 253, 244);
                    stepStrips[idx].BackColor = Color.FromArgb(22, 163, 74);
                    stepTitles[idx].ForeColor = Color.FromArgb(21, 128, 61);
                }
                else if (state == "doing")
                {
                    stepPanels[idx].BackColor = Color.FromArgb(239, 246, 255);
                    stepStrips[idx].BackColor = Color.FromArgb(37, 99, 235);
                    stepTitles[idx].ForeColor = Color.FromArgb(29, 78, 216);
                }
                else
                {
                    stepPanels[idx].BackColor = Color.White;
                    stepStrips[idx].BackColor = Color.FromArgb(203, 213, 225);
                    stepTitles[idx].ForeColor = Color.FromArgb(71, 85, 105);
                }
            };

            Action renderUi = () =>
            {
                form.Text = L.T("prt.win_title");
                lblHeaderTitle.Text = L.T("prt.hdr_title");

                btnModeUsb.Text = L.T("prt.tab_usb");
                btnModeLan.Text = L.T("prt.tab_lan");
                btnModeUsb.BackColor = !isLanMode ? Color.FromArgb(239, 246, 255) : Color.White;
                btnModeUsb.ForeColor = !isLanMode ? Color.FromArgb(29, 78, 216) : Color.FromArgb(71, 85, 105);
                btnModeUsb.Font = new Font("Segoe UI", 9f, !isLanMode ? FontStyle.Bold : FontStyle.Regular);
                btnModeUsb.FlatAppearance.BorderColor = !isLanMode ? Color.FromArgb(37, 99, 235) : Color.FromArgb(203, 213, 225);

                btnModeLan.BackColor = isLanMode ? Color.FromArgb(239, 246, 255) : Color.White;
                btnModeLan.ForeColor = isLanMode ? Color.FromArgb(29, 78, 216) : Color.FromArgb(71, 85, 105);
                btnModeLan.Font = new Font("Segoe UI", 9f, isLanMode ? FontStyle.Bold : FontStyle.Regular);
                btnModeLan.FlatAppearance.BorderColor = isLanMode ? Color.FromArgb(37, 99, 235) : Color.FromArgb(203, 213, 225);

                string[] sT = isLanMode ? lanStepTitleKeys : usbStepTitleKeys;
                string[] sS = isLanMode ? lanStepSubKeys : usbStepSubKeys;
                for (int i = 0; i < 4; i++)
                {
                    stepTitles[i].Text = L.T(sT[i]);
                    stepSubs[i].Text = L.T(sS[i]);
                }

                // Adjust layout for USB vs LAN IP mode
                int targetH = isLanMode ? 610 : 536;
                if (form.ClientSize.Height != targetH) form.ClientSize = new Size(600, targetH);
                pnlLanBar.Visible = isLanMode;
                devCard.Location = new Point(16, isLanMode ? 138 : 62);
                actCard.Location = new Point(16, isLanMode ? 232 : 158);

                string msPre = L.T("prt.ms_alt_prefix");
                string msLnk = L.T("prt.ms_alt_link");
                lnkMsCatalog.Text = msPre + msLnk;
                lnkMsCatalog.LinkArea = new LinkArea(msPre.Length, msLnk.Length);
                lnkMsCatalog.Visible = false;

                lblIp.Text = L.T("prt.lan_ip_lbl");
                btnTestIp.Text = L.T("prt.lan_test_ip");
                btnRescan.Text = isLanMode ? L.T("prt.lan_scan_btn") : L.T("prt.rescan");
                btnClose.Text = L.T("prt.close");
                btnPickFile.Text = L.T("prt.btn_pick_file");
                lblSelectDev.Text = L.T("prt.select_device");
                if (txtIp.IsHandleCreated)
                    NativeMethods.SendMessageW(txtIp.Handle, 0x1501, (IntPtr)1, L.T("prt.lan_ip_ph"));
                if (txtModel.IsHandleCreated)
                    NativeMethods.SendMessageW(txtModel.Handle, 0x1501, (IntPtr)1, L.T("prt.model_ph"));

                if (isLanMode) populateLanCombo();

                DetectedPrinterInfo cur = getActivePrinter();

                bool showMulti = !isLanMode && printers.Count > 1 && phase == "ready" && !isLanScanning;
                lblSelectDev.Visible = showMulti;
                cmbDevices.Visible = showMulti;
                lblDevSub.Visible = !showMulti;

                bool busy = (phase == "installing" || isLanScanning);
                btnModeUsb.Enabled = !busy;
                btnModeLan.Enabled = !busy;
                txtIp.Enabled = !busy;
                btnTestIp.Enabled = !busy;
                cmbLanDevices.Enabled = !busy && lanPrinters.Count > 0;
                btnRescan.Enabled = !busy;
                btnClose.Enabled = !busy;
                pnlModelBox.Visible = (!busy && phase != "done");
                barPanel.Visible = (phase == "installing");
                lblProgStep.Visible = (phase == "installing");

                if (isLanScanning)
                {
                    topBar.BackColor = Color.FromArgb(37, 99, 235);
                    picDev.Image = UiHelpers.MakePrinterBadgeIcon(Color.FromArgb(37, 99, 235), 36);
                    setStepState(0, "doing");
                    setStepState(1, "idle");
                    setStepState(2, "idle");
                    setStepState(3, "idle");
                    lblDevName.Text = L.T("prt.lan_scanning");
                    lblDevTag.Text = L.T("prt.tag_installing");
                    lblDevTag.BackColor = Color.FromArgb(37, 99, 235);
                    lblDevSub.Text = subnetPrefix != null
                        ? L.F("prt.lan_foot_subnet", subnetPrefix, downloadsDir)
                        : L.T("prt.lan_none_sub");
                    lblActTitle.Text = L.T("prt.lan_scanning");
                    lblActTitle.ForeColor = Color.FromArgb(29, 78, 216);
                    lblActDesc.Text = L.T("prt.lan_none_sub");
                    btnPrimary.Visible = false;
                    btnSecondary.Visible = false;
                    btnPickFile.Visible = false;
                    lblFoot.Text = L.T("prt.lan_scanning");
                    return;
                }

                if (phase == "done")
                {
                    topBar.BackColor = Color.FromArgb(22, 163, 74);
                    picDev.Image = UiHelpers.MakePrinterBadgeIcon(Color.FromArgb(22, 163, 74), 36);
                    for (int i = 0; i < 4; i++) setStepState(i, "done");
                    lblDevName.Text = activePrinterName;
                    lblDevTag.Text = L.T("prt.tag_done");
                    lblDevTag.BackColor = Color.FromArgb(22, 163, 74);
                    lblDevSub.Text = L.F("prt.dev_done_sub", activePrinterName, cur != null ? cur.PortName : (isLanMode ? "TCP/IP" : "USB"));
                    lblActTitle.Text = L.T("prt.act_done_title");
                    lblActTitle.ForeColor = Color.FromArgb(21, 128, 61);
                    lblActDesc.Text = L.F("prt.act_done_desc", activePrinterName);

                    btnPrimary.Text = L.T("prt.btn_print_again");
                    btnPrimary.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
                    btnPrimary.BackColor = Color.FromArgb(22, 163, 74);
                    btnPrimary.ForeColor = Color.White;
                    btnPrimary.FlatAppearance.BorderSize = 0;
                    btnPrimary.FlatAppearance.MouseOverBackColor = Color.FromArgb(21, 128, 61);
                    btnPrimary.Location = new Point(14, 144);
                    btnPrimary.Size = new Size(210, 32);
                    btnPrimary.Enabled = true;
                    btnPrimary.Visible = true;
                    btnSecondary.Visible = false;
                    btnPickFile.Visible = false;
                    lblFoot.Text = L.T("prt.foot_done");
                    return;
                }

                if (phase == "installing")
                {
                    topBar.BackColor = Color.FromArgb(37, 99, 235);
                    picDev.Image = UiHelpers.MakePrinterBadgeIcon(Color.FromArgb(37, 99, 235), 36);
                    setStepState(0, "done");
                    setStepState(1, "done");
                    setStepState(2, "doing");
                    setStepState(3, "idle");
                    lblDevTag.Text = L.T("prt.tag_installing");
                    lblDevTag.BackColor = Color.FromArgb(37, 99, 235);
                    lblActTitle.Text = L.T("prt.act_inst_title");
                    lblActTitle.ForeColor = Color.FromArgb(15, 23, 42);
                    lblActDesc.Text = cur != null && !string.IsNullOrEmpty(cur.ModelName) ? cur.ModelName : txtModel.Text.Trim();
                    lblProgStep.Text = stepText;
                    btnPrimary.Visible = false;
                    btnSecondary.Visible = false;
                    btnPickFile.Visible = false;
                    lblFoot.Text = L.T("prt.foot_installing");
                    return;
                }

                if (phase == "err")
                {
                    topBar.BackColor = Color.FromArgb(220, 38, 38);
                    picDev.Image = UiHelpers.MakePrinterBadgeIcon(Color.FromArgb(220, 38, 38), 36);
                    setStepState(0, "done");
                    setStepState(1, "done");
                    setStepState(2, "idle");
                    setStepState(3, "idle");
                    lblActTitle.Text = L.T("prt.act_err_title");
                    lblActTitle.ForeColor = Color.FromArgb(185, 28, 28);
                    lblActDesc.Text = errorText;
                    pnlModelBox.Visible = true;
                    isModelWarnStyle = true;
                    pnlModelBox.BackColor = Color.FromArgb(255, 251, 235);
                    pnlModelBox.Invalidate();
                    lblModel.Text = L.T("prt.model_lbl");
                    btnPrimary.Text = L.T("prt.btn_search");
                    btnPrimary.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
                    btnPrimary.FlatAppearance.BorderSize = 0;
                    applyPrimaryBtnStyle(btnPrimary, Color.FromArgb(37, 99, 235), Color.FromArgb(29, 78, 216), !string.IsNullOrWhiteSpace(txtModel.Text));
                    btnPrimary.Location = new Point(14, 144);
                    btnPrimary.Size = new Size(150, 32);
                    btnPrimary.Visible = true;
                    btnSecondary.Visible = false;
                    btnPickFile.Font = new Font("Segoe UI", 9f);
                    btnPickFile.BackColor = Color.FromArgb(248, 250, 252);
                    btnPickFile.ForeColor = Color.FromArgb(51, 65, 85);
                    btnPickFile.FlatAppearance.BorderSize = 1;
                    btnPickFile.FlatAppearance.MouseOverBackColor = Color.FromArgb(226, 232, 240);
                    btnPickFile.Location = new Point(172, 144);
                    btnPickFile.Size = new Size(156, 32);
                    btnPickFile.Visible = true;
                    lnkMsCatalog.Visible = !string.IsNullOrWhiteSpace(txtModel.Text);
                    lblFoot.Text = isLanMode && subnetPrefix != null
                        ? L.F("prt.lan_foot_subnet", subnetPrefix, downloadsDir)
                        : L.F("prt.foot_watch", downloadsDir);
                    return;
                }

                // Ready or Watching
                lblActTitle.ForeColor = Color.FromArgb(15, 23, 42);
                bool lanUnreachable = isLanMode && cur != null && !cur.IsPort9100Open && !cur.HasInstalledPrinter;

                if (cur == null)
                {
                    topBar.BackColor = Color.FromArgb(217, 119, 6);
                    picDev.Image = UiHelpers.MakePrinterBadgeIcon(Color.FromArgb(100, 116, 139), 36);
                    setStepState(0, "doing");
                    setStepState(1, "idle");
                    setStepState(2, "idle");
                    setStepState(3, "idle");
                    lblDevName.Text = isLanMode ? L.T("prt.lan_none") : L.T("prt.dev_none");
                    lblDevTag.Text = L.T("prt.tag_none");
                    lblDevTag.BackColor = Color.FromArgb(100, 116, 139);
                    lblDevSub.Text = isLanMode ? L.T("prt.lan_none_sub") : L.T("prt.dev_none_sub");
                    isModelWarnStyle = false;
                    pnlModelBox.BackColor = Color.FromArgb(248, 250, 252);
                    lblModel.ForeColor = Color.FromArgb(51, 65, 85);
                    lblModel.Text = L.T("prt.model_lbl");
                    lblActTitle.Text = L.T("prt.act_wait_title");
                    lblActDesc.Text = L.T("prt.act_wait_desc");
                }
                else if (lanUnreachable)
                {
                    string dispIp = formatDisplayIp(cur.IpAddress);
                    topBar.BackColor = Color.FromArgb(220, 38, 38);
                    picDev.Image = UiHelpers.MakePrinterBadgeIcon(Color.FromArgb(220, 38, 38), 36);
                    setStepState(0, "doing");
                    setStepState(1, "idle");
                    setStepState(2, "idle");
                    setStepState(3, "idle");
                    lblDevName.Text = dispIp;
                    lblDevTag.Text = L.T("prt.lan_offline_tag");
                    lblDevTag.BackColor = Color.FromArgb(220, 38, 38);
                    lblDevSub.Text = L.F("prt.lan_offline_sub", dispIp);
                    lblActTitle.Text = L.T("prt.lan_offline_tag") + " (" + dispIp + ")";
                    lblActTitle.ForeColor = Color.FromArgb(185, 28, 28);
                    lblActDesc.Text = L.F("prt.lan_offline_sub", dispIp);
                    pnlModelBox.Visible = false;
                    btnPrimary.Visible = false;
                    btnSecondary.Visible = false;
                    btnPickFile.Visible = false;
                    lblFoot.Text = subnetPrefix != null
                        ? L.F("prt.lan_foot_subnet", subnetPrefix, downloadsDir)
                        : L.F("prt.foot_watch", downloadsDir);
                    return;
                }
                else if (cur.HasInstalledPrinter)
                {
                    topBar.BackColor = cur.IsGenericDriver ? Color.FromArgb(217, 119, 6) : Color.FromArgb(22, 163, 74);
                    picDev.Image = UiHelpers.MakePrinterBadgeIcon(cur.IsGenericDriver ? Color.FromArgb(217, 119, 6) : Color.FromArgb(22, 163, 74), 36);
                    setStepState(0, "done");
                    setStepState(1, "doing");
                    setStepState(2, "idle");
                    setStepState(3, "idle");
                    lblDevName.Text = cur.InstalledPrinterName;
                    lblDevTag.Text = L.T(cur.IsGenericDriver ? "prt.tag_basic" : "prt.tag_ready");
                    lblDevTag.BackColor = cur.IsGenericDriver ? Color.FromArgb(217, 119, 6) : Color.FromArgb(22, 163, 74);
                    if (cur.IsGenericDriver)
                    {
                        lblDevSub.Text = L.F("prt.dev_basic_sub", cur.DriverName);
                    }
                    else if (isLanMode)
                    {
                        lblDevSub.Text = L.F("prt.lan_ready_sub", cur.InstalledPrinterName, formatDisplayIp(cur.IpAddress));
                    }
                    else
                    {
                        lblDevSub.Text = L.F("prt.dev_ready_sub", cur.DriverName, cur.PortName);
                    }
                    isModelWarnStyle = false;
                    pnlModelBox.BackColor = Color.FromArgb(248, 250, 252);
                    lblModel.ForeColor = Color.FromArgb(51, 65, 85);
                    lblModel.Text = L.T("prt.model_lbl");
                    lblActTitle.Text = L.T("prt.act_ready_title");
                    lblActDesc.Text = L.T("prt.act_ready_desc");
                }
                else if (cur.IsGenericHardwareOnly)
                {
                    topBar.BackColor = Color.FromArgb(217, 119, 6);
                    picDev.Image = UiHelpers.MakePrinterBadgeIcon(Color.FromArgb(217, 119, 6), 36);
                    setStepState(0, "done");
                    setStepState(1, "done");
                    setStepState(2, "doing");
                    setStepState(3, "idle");
                    lblDevName.Text = isLanMode ? L.F("prt.lan_nosnmp_name", formatDisplayIp(cur.IpAddress)) : L.T("prt.dev_unknown");
                    lblDevTag.Text = L.T("prt.tag_unknown");
                    lblDevTag.BackColor = Color.FromArgb(217, 119, 6);
                    lblDevSub.Text = isLanMode ? L.T("prt.lan_nosnmp_sub") : L.T("prt.dev_unknown_sub");
                    isModelWarnStyle = true;
                    pnlModelBox.BackColor = Color.FromArgb(255, 251, 235);
                    lblModel.Text = L.T("prt.model_lbl_warn");
                    lblModel.ForeColor = Color.FromArgb(180, 83, 9);
                    lblActTitle.Text = L.T("prt.act_manual_title");
                    lblActDesc.Text = L.T("prt.act_manual_desc");
                }
                else
                {
                    string dispIp = formatDisplayIp(cur.IpAddress);
                    topBar.BackColor = Color.FromArgb(37, 99, 235);
                    picDev.Image = UiHelpers.MakePrinterBadgeIcon(Color.FromArgb(37, 99, 235), 36);
                    setStepState(0, "done");
                    setStepState(1, "done");
                    setStepState(2, "doing");
                    setStepState(3, "idle");
                    lblDevName.Text = isLanMode ? (cur.ModelName + " (" + dispIp + ")") : cur.ModelName;
                    lblDevTag.Text = L.T("prt.tag_nodriver");
                    lblDevTag.BackColor = Color.FromArgb(217, 119, 6);
                    lblDevSub.Text = isLanMode ? L.F("prt.lan_found_sub", dispIp) : L.T("prt.dev_nodriver_sub");
                    isModelWarnStyle = false;
                    pnlModelBox.BackColor = Color.FromArgb(248, 250, 252);
                    lblModel.ForeColor = Color.FromArgb(51, 65, 85);
                    lblModel.Text = L.T("prt.model_lbl");
                    lblActTitle.Text = L.T("prt.act_dl_title");
                    lblActDesc.Text = L.T("prt.act_dl_desc");
                }
                pnlModelBox.Invalidate();

                if (phase == "watching")
                {
                    lblActTitle.Text = L.T("prt.act_watch_title");
                    lblActTitle.ForeColor = Color.FromArgb(29, 78, 216);
                    lblActDesc.Text = watchingMsCatalog ? L.T("prt.ms_watch_tip") : L.T("prt.act_watch_desc");

                    // Promote manual file picker to primary CTA while watching Downloads
                    btnPickFile.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
                    btnPickFile.BackColor = Color.FromArgb(37, 99, 235);
                    btnPickFile.ForeColor = Color.White;
                    btnPickFile.FlatAppearance.BorderSize = 0;
                    btnPickFile.FlatAppearance.MouseOverBackColor = Color.FromArgb(29, 78, 216);
                    btnPickFile.Location = new Point(14, 144);
                    btnPickFile.Size = new Size(216, 32);
                    btnPickFile.Visible = true;

                    btnPrimary.Text = L.T("prt.btn_reopen_web");
                    btnPrimary.Font = new Font("Segoe UI", 9f);
                    btnPrimary.BackColor = Color.FromArgb(248, 250, 252);
                    btnPrimary.ForeColor = Color.FromArgb(30, 41, 59);
                    btnPrimary.FlatAppearance.BorderSize = 1;
                    btnPrimary.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
                    btnPrimary.FlatAppearance.MouseOverBackColor = Color.FromArgb(226, 232, 240);
                    btnPrimary.Location = new Point(238, 144);
                    btnPrimary.Size = new Size(156, 32);
                    btnPrimary.Enabled = !string.IsNullOrWhiteSpace(txtModel.Text);
                    btnPrimary.Visible = true;

                    btnSecondary.Text = L.T("prt.btn_cancel_watch");
                    btnSecondary.BackColor = Color.FromArgb(254, 243, 199);
                    btnSecondary.ForeColor = Color.FromArgb(180, 83, 9);
                    btnSecondary.FlatAppearance.MouseOverBackColor = Color.FromArgb(253, 230, 138);
                    btnSecondary.Location = new Point(402, 144);
                    btnSecondary.Size = new Size(152, 32);
                    btnSecondary.Visible = true;
                    lnkMsCatalog.Visible = !watchingMsCatalog && !string.IsNullOrWhiteSpace(txtModel.Text);
                }
                else if (cur != null && cur.HasInstalledPrinter)
                {
                    btnPrimary.Text = L.T("prt.btn_test_now");
                    btnPrimary.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
                    btnPrimary.FlatAppearance.BorderSize = 0;
                    applyPrimaryBtnStyle(btnPrimary, Color.FromArgb(22, 163, 74), Color.FromArgb(21, 128, 61), true);
                    btnPrimary.Location = new Point(14, 144);
                    btnPrimary.Size = new Size(192, 32);
                    btnPrimary.Visible = true;

                    btnSecondary.Text = L.T("prt.btn_search_other");
                    btnSecondary.BackColor = Color.FromArgb(248, 250, 252);
                    btnSecondary.ForeColor = Color.FromArgb(30, 41, 59);
                    btnSecondary.FlatAppearance.MouseOverBackColor = Color.FromArgb(226, 232, 240);
                    btnSecondary.Location = new Point(214, 144);
                    btnSecondary.Size = new Size(138, 32);
                    btnSecondary.Enabled = !string.IsNullOrWhiteSpace(txtModel.Text);
                    btnSecondary.Visible = true;

                    btnPickFile.Font = new Font("Segoe UI", 9f);
                    btnPickFile.BackColor = Color.FromArgb(248, 250, 252);
                    btnPickFile.ForeColor = Color.FromArgb(51, 65, 85);
                    btnPickFile.FlatAppearance.BorderSize = 1;
                    btnPickFile.FlatAppearance.MouseOverBackColor = Color.FromArgb(226, 232, 240);
                    btnPickFile.Location = new Point(360, 144);
                    btnPickFile.Size = new Size(164, 32);
                    btnPickFile.Visible = true;
                    lnkMsCatalog.Visible = !string.IsNullOrWhiteSpace(txtModel.Text);
                }
                else
                {
                    btnPrimary.Text = L.T("prt.btn_search");
                    btnPrimary.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
                    btnPrimary.FlatAppearance.BorderSize = 0;
                    applyPrimaryBtnStyle(btnPrimary, Color.FromArgb(37, 99, 235), Color.FromArgb(29, 78, 216), !string.IsNullOrWhiteSpace(txtModel.Text));
                    btnPrimary.Location = new Point(14, 144);
                    btnPrimary.Size = new Size(150, 32);
                    btnPrimary.Visible = true;

                    btnSecondary.Visible = false;
                    btnPickFile.Font = new Font("Segoe UI", 9f);
                    btnPickFile.BackColor = Color.FromArgb(248, 250, 252);
                    btnPickFile.ForeColor = Color.FromArgb(51, 65, 85);
                    btnPickFile.FlatAppearance.BorderSize = 1;
                    btnPickFile.FlatAppearance.MouseOverBackColor = Color.FromArgb(226, 232, 240);
                    btnPickFile.Location = new Point(172, 144);
                    btnPickFile.Size = new Size(156, 32);
                    btnPickFile.Visible = true;
                    lnkMsCatalog.Visible = !string.IsNullOrWhiteSpace(txtModel.Text);
                }

                if (isLanMode)
                    lblFoot.Text = subnetPrefix != null
                        ? L.F("prt.lan_foot_subnet", subnetPrefix, downloadsDir)
                        : L.F("prt.foot_watch", downloadsDir);
                else
                    lblFoot.Text = cur == null && phase == "ready" ? L.T("prt.foot_idle") : L.F("prt.foot_watch", downloadsDir);
            };

            Action<string> runPackageAndTestAsync = pkgPath =>
            {
                stopWatcher();
                bool lanRun = isLanMode;
                DetectedPrinterInfo activeSnap = getActivePrinter();
                string targetIp = (activeSnap != null && !string.IsNullOrEmpty(activeSnap.IpAddress))
                    ? activeSnap.IpAddress : txtIp.Text.Trim();

                if (lanRun)
                {
                    string cleanTargetIp;
                    if (!PrinterService.TryNormalizeLanIpInput(targetIp, out cleanTargetIp))
                    {
                        MessageBox.Show(L.T("prt.lan_err_ip"), L.T("prt.win_title"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    targetIp = cleanTargetIp;
                }

                phase = "installing";
                barRatio = 0.25;
                stepText = L.F("prt.step_wait_file", Path.GetFileName(pkgPath));
                renderUi();

                string modelHint = txtModel.Text.Trim();
                var bg = new Thread(() =>
                {
                    try
                    {
                        PrinterService.WaitForFileReady(pkgPath);
                        string err;
                        string targetQueue = "";

                        Action<string> onProg = msg =>
                        {
                            safeUi(() =>
                            {
                                stepText = msg;
                                barRatio = Math.Min(0.78, barRatio + 0.16);
                                lblProgStep.Text = stepText;
                                barPanel.Invalidate();
                            });
                        };

                        if (lanRun)
                        {
                            bool okLan = PrinterService.InstallLanPrinterPackage(targetIp, modelHint, pkgPath, onProg, out targetQueue, out err);
                            if (!okLan)
                            {
                                safeUi(() =>
                                {
                                    phase = "err";
                                    errorText = err;
                                    form.Activate();
                                    renderUi();
                                });
                                return;
                            }
                        }
                        else
                        {
                            bool okUsb = PrinterService.InstallDownloadedPackage(pkgPath, onProg, out err);
                            if (!okUsb)
                            {
                                safeUi(() =>
                                {
                                    phase = "err";
                                    errorText = err;
                                    form.Activate();
                                    renderUi();
                                });
                                return;
                            }

                            safeUi(() =>
                            {
                                barRatio = 0.82;
                                stepText = L.T("prt.step_wait_usb");
                                lblProgStep.Text = stepText;
                                barPanel.Invalidate();
                            });

                            var installedUsb = PrinterService.WaitForInstalledUsbPrinter(modelHint, 18);
                            if (installedUsb == null)
                            {
                                safeUi(() =>
                                {
                                    phase = "err";
                                    errorText = L.T("prt.err_no_queue");
                                    form.Activate();
                                    renderUi();
                                });
                                return;
                            }
                            targetQueue = installedUsb.InstalledPrinterName;
                        }

                        safeUi(() =>
                        {
                            barRatio = 0.94;
                            stepText = L.F("prt.step_printing", targetQueue);
                            lblProgStep.Text = stepText;
                            barPanel.Invalidate();
                        });

                        string printErr;
                        if (!PrinterService.SetDefaultAndPrintTestPage(targetQueue, out printErr))
                        {
                            safeUi(() =>
                            {
                                phase = "err";
                                errorText = printErr;
                                form.Activate();
                                renderUi();
                            });
                            return;
                        }

                        var refreshedLan = lanRun ? PrinterService.ProbeLanPrinterIp(targetIp) : null;
                        var scannedUsb = lanRun ? null : PrinterService.ScanUsbPrinters();

                        safeUi(() =>
                        {
                            if (lanRun && refreshedLan != null)
                            {
                                int idx = lanPrinters.FindIndex(p => string.Equals(p.IpAddress, targetIp, StringComparison.OrdinalIgnoreCase));
                                if (idx >= 0) { lanPrinters[idx] = refreshedLan; lanSelectedIdx = idx; manualLanProbe = null; }
                                else manualLanProbe = refreshedLan;
                            }
                            else if (!lanRun && scannedUsb != null)
                            {
                                printers = scannedUsb;
                                int foundIdx = printers.FindIndex(p => p.InstalledPrinterName == targetQueue);
                                if (foundIdx >= 0) selectedIdx = foundIdx;
                            }
                            activePrinterName = targetQueue;
                            phase = "done";
                            NativeMethods.MessageBeep(0x00000040);
                            form.Activate();
                            renderUi();
                        });
                    }
                    catch (Exception ex)
                    {
                        safeUi(() =>
                        {
                            phase = "err";
                            errorText = ex.Message;
                            form.Activate();
                            renderUi();
                        });
                    }
                }) { IsBackground = true };
                bg.Start();
            };

            Action<string> runPrintTestOnlyAsync = targetPrinterName =>
            {
                phase = "installing";
                barRatio = 0.65;
                stepText = L.F("prt.step_printing", targetPrinterName);
                renderUi();

                var bg = new Thread(() =>
                {
                    try
                    {
                        string err;
                        bool ok = PrinterService.SetDefaultAndPrintTestPage(targetPrinterName, out err);
                        safeUi(() =>
                        {
                            if (ok)
                            {
                                activePrinterName = targetPrinterName;
                                phase = "done";
                                NativeMethods.MessageBeep(0x00000040);
                            }
                            else
                            {
                                phase = "err";
                                errorText = err;
                            }
                            renderUi();
                        });
                    }
                    catch (Exception ex)
                    {
                        safeUi(() =>
                        {
                            phase = "err";
                            errorText = ex.Message;
                            renderUi();
                        });
                    }
                }) { IsBackground = true };
                bg.Start();
            };

            Action<bool> startWatcherAndBrowser = useMsCatalog =>
            {
                string q = txtModel.Text.Trim();
                if (string.IsNullOrEmpty(q)) return;

                if (!AppInstaller.HasInternet())
                {
                    MessageBox.Show(L.T("prt.err_no_internet"), L.T("prt.win_title"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                watchingMsCatalog = useMsCatalog;
                string url = useMsCatalog
                    ? PrinterService.BuildMsCatalogSearchUrl(q)
                    : PrinterService.BuildDriverSearchUrl(q);
                try { Process.Start(url); } catch { }

                stopWatcher();
                watcherHandlingFile = false;
                try
                {
                    if (Directory.Exists(downloadsDir))
                    {
                        dlWatcher = new FileSystemWatcher(downloadsDir)
                        {
                            IncludeSubdirectories = false,
                            NotifyFilter = NotifyFilters.FileName | NotifyFilters.CreationTime,
                            EnableRaisingEvents = true
                        };

                        Action<string> onCandidate = fullPath =>
                        {
                            if (watcherHandlingFile) return;
                            if (PrinterService.IsTempDownloadFile(fullPath) || !PrinterService.IsSupportedPackageFile(fullPath))
                                return;
                            watcherHandlingFile = true;
                            try
                            {
                                if (!form.IsDisposed && form.IsHandleCreated)
                                {
                                    form.BeginInvoke((Action)(() =>
                                    {
                                        form.Activate();
                                        runPackageAndTestAsync(fullPath);
                                    }));
                                }
                            }
                            catch { watcherHandlingFile = false; }
                        };

                        dlWatcher.Created += (s, e) => onCandidate(e.FullPath);
                        dlWatcher.Renamed += (s, e) => onCandidate(e.FullPath);
                    }
                }
                catch { }

                phase = "watching";
                renderUi();
            };

            Action refreshScan = () =>
            {
                printers = PrinterService.ScanUsbPrinters();
                selectedIdx = 0;
                suppressComboEvent = true;
                try
                {
                    cmbDevices.Items.Clear();
                    foreach (var p in printers)
                    {
                        string itemTxt = p.HasInstalledPrinter
                            ? p.InstalledPrinterName + " (" + p.PortName + ")"
                            : (p.IsGenericHardwareOnly ? L.T("prt.dev_unknown") : p.ModelName);
                        cmbDevices.Items.Add(itemTxt);
                    }
                    if (cmbDevices.Items.Count > 0) cmbDevices.SelectedIndex = 0;
                }
                finally
                {
                    suppressComboEvent = false;
                }

                DetectedPrinterInfo cur = printers.Count > 0 ? printers[0] : null;
                if (!userEditedModel && !isLanMode)
                {
                    suppressTextEvent = true;
                    txtModel.Text = (cur != null && !cur.IsGenericHardwareOnly) ? cur.ModelName : "";
                    suppressTextEvent = false;
                }
                phase = "ready";
                renderUi();
                if (!isLanMode && cur != null && cur.IsGenericHardwareOnly && string.IsNullOrWhiteSpace(txtModel.Text))
                    txtModel.Focus();
            };

            Action scanLanAsync = () =>
            {
                if (isLanScanning || phase == "installing") return;
                stopWatcher();
                isLanScanning = true;
                manualLanProbe = null;
                phase = "ready";
                renderUi();

                var bg = new Thread(() =>
                {
                    try
                    {
                        string prefix = PrinterService.GetLocalSubnetPrefix();
                        var found = PrinterService.ScanLanPrinters();
                        safeUi(() =>
                        {
                            subnetPrefix = prefix;
                            lanPrinters = found;
                            lanSelectedIdx = 0;
                            hasScannedLanOnce = true;
                            isLanScanning = false;

                            DetectedPrinterInfo cur = lanPrinters.Count > 0 ? lanPrinters[0] : null;
                            suppressTextEvent = true;
                            txtIp.Text = cur != null ? cur.IpAddress : (subnetPrefix != null ? subnetPrefix + "." : "");
                            txtModel.Text = (cur != null && !cur.IsGenericHardwareOnly) ? cur.ModelName : "";
                            suppressTextEvent = false;
                            userEditedModel = false;
                            renderUi();
                        });
                    }
                    catch (Exception ex)
                    {
                        safeUi(() =>
                        {
                            isLanScanning = false;
                            hasScannedLanOnce = true;
                            phase = "err";
                            errorText = ex.Message;
                            renderUi();
                        });
                    }
                }) { IsBackground = true };
                bg.Start();
            };

            Action probeIpAsync = () =>
            {
                if (isLanScanning || phase == "installing") return;
                string ipInput = txtIp.Text.Trim();
                string normIp;
                if (!PrinterService.TryNormalizeLanIpInput(ipInput, out normIp))
                {
                    MessageBox.Show(L.T("prt.lan_err_ip"), L.T("prt.win_title"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    txtIp.Focus();
                    return;
                }
                ipInput = normIp;

                stopWatcher();
                isLanScanning = true;
                phase = "ready";
                renderUi();

                var bg = new Thread(() =>
                {
                    try
                    {
                        var probed = PrinterService.ProbeLanPrinterIp(ipInput);
                        safeUi(() =>
                        {
                            isLanScanning = false;
                            if (probed != null)
                            {
                                int existingIdx = lanPrinters.FindIndex(p => string.Equals(p.IpAddress, probed.IpAddress, StringComparison.OrdinalIgnoreCase));
                                if (existingIdx >= 0)
                                {
                                    lanPrinters[existingIdx] = probed;
                                    lanSelectedIdx = existingIdx;
                                    manualLanProbe = null;
                                }
                                else if (probed.IsPort9100Open || probed.HasInstalledPrinter)
                                {
                                    lanPrinters.Insert(0, probed);
                                    lanSelectedIdx = 0;
                                    manualLanProbe = null;
                                }
                                else
                                {
                                    manualLanProbe = probed;
                                }

                                suppressTextEvent = true;
                                txtIp.Text = probed.IpAddress;
                                txtModel.Text = (!probed.IsGenericHardwareOnly) ? probed.ModelName : "";
                                suppressTextEvent = false;
                                userEditedModel = false;
                            }
                            renderUi();
                            if (probed != null && probed.IsPort9100Open && probed.IsGenericHardwareOnly)
                                txtModel.Focus();
                        });
                    }
                    catch (Exception ex)
                    {
                        safeUi(() =>
                        {
                            isLanScanning = false;
                            phase = "err";
                            errorText = ex.Message;
                            renderUi();
                        });
                    }
                }) { IsBackground = true };
                bg.Start();
            };

            btnModeUsb.Click += (s, e) =>
            {
                if (!isLanMode || isLanScanning || phase == "installing") return;
                stopWatcher();
                isLanMode = false;
                userEditedModel = false;
                refreshScan();
            };

            btnModeLan.Click += (s, e) =>
            {
                if (isLanMode || isLanScanning || phase == "installing") return;
                stopWatcher();
                isLanMode = true;
                userEditedModel = false;
                phase = "ready";
                if (!hasScannedLanOnce)
                {
                    scanLanAsync();
                }
                else
                {
                    DetectedPrinterInfo cur = getActivePrinter();
                    suppressTextEvent = true;
                    txtIp.Text = cur != null ? cur.IpAddress : "";
                    txtModel.Text = (cur != null && !cur.IsGenericHardwareOnly) ? cur.ModelName : "";
                    suppressTextEvent = false;
                    renderUi();
                }
            };

            btnTestIp.Click += (s, e) => probeIpAsync();
            txtIp.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    probeIpAsync();
                }
            };

            cmbLanDevices.SelectedIndexChanged += (s, e) =>
            {
                if (suppressComboEvent || !isLanMode || isLanScanning) return;
                int idx = cmbLanDevices.SelectedIndex;
                if (idx >= 0 && idx < lanPrinters.Count)
                {
                    manualLanProbe = null;
                    lanSelectedIdx = idx;
                    var cur = lanPrinters[idx];
                    suppressTextEvent = true;
                    txtIp.Text = cur.IpAddress;
                    txtModel.Text = cur.IsGenericHardwareOnly ? "" : cur.ModelName;
                    suppressTextEvent = false;
                    userEditedModel = false;
                    phase = "ready";
                    renderUi();
                }
            };

            cmbDevices.SelectedIndexChanged += (s, e) =>
            {
                if (suppressComboEvent || isLanMode) return;
                selectedIdx = cmbDevices.SelectedIndex;
                if (selectedIdx >= 0 && selectedIdx < printers.Count)
                {
                    var cur = printers[selectedIdx];
                    suppressTextEvent = true;
                    txtModel.Text = cur.IsGenericHardwareOnly ? "" : cur.ModelName;
                    suppressTextEvent = false;
                    userEditedModel = false;
                }
                renderUi();
            };

            txtModel.TextChanged += (s, e) =>
            {
                if (!suppressTextEvent) userEditedModel = true;
                if (phase == "ready" || phase == "watching" || phase == "err")
                {
                    bool hasText = !string.IsNullOrWhiteSpace(txtModel.Text);
                    DetectedPrinterInfo cur = getActivePrinter();
                    if (cur != null && cur.HasInstalledPrinter && phase == "ready")
                        btnSecondary.Enabled = hasText;
                    else if (phase == "watching")
                        btnPrimary.Enabled = hasText;
                    else
                        applyPrimaryBtnStyle(btnPrimary, Color.FromArgb(37, 99, 235), Color.FromArgb(29, 78, 216), hasText);
                    lnkMsCatalog.Visible = hasText && !(phase == "watching" && watchingMsCatalog);
                }
            };

            txtModel.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter && !string.IsNullOrWhiteSpace(txtModel.Text) && (phase == "ready" || phase == "err"))
                {
                    e.SuppressKeyPress = true;
                    startWatcherAndBrowser(false);
                }
            };

            lnkMsCatalog.LinkClicked += (s, e) => startWatcherAndBrowser(true);

            btnPrimary.Click += (s, e) =>
            {
                DetectedPrinterInfo cur = getActivePrinter();
                if (phase == "done" && !string.IsNullOrEmpty(activePrinterName))
                {
                    runPrintTestOnlyAsync(activePrinterName);
                    return;
                }
                if (phase == "ready" && cur != null && cur.HasInstalledPrinter)
                {
                    runPrintTestOnlyAsync(cur.InstalledPrinterName);
                    return;
                }
                startWatcherAndBrowser(phase == "watching" && watchingMsCatalog);
            };

            btnSecondary.Click += (s, e) =>
            {
                if (phase == "watching")
                {
                    stopWatcher();
                    watchingMsCatalog = false;
                    phase = "ready";
                    renderUi();
                }
                else
                {
                    startWatcherAndBrowser(false);
                }
            };

            btnPickFile.Click += (s, e) =>
            {
                using (var ofd = new OpenFileDialog())
                {
                    ofd.InitialDirectory = Directory.Exists(downloadsDir) ? downloadsDir : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                    ofd.Filter = L.T("prt.file_filter");
                    if (ofd.ShowDialog(form) == DialogResult.OK)
                    {
                        runPackageAndTestAsync(ofd.FileName);
                    }
                }
            };

            btnRescan.Click += (s, e) =>
            {
                stopWatcher();
                userEditedModel = false;
                if (isLanMode)
                    scanLanAsync();
                else
                    refreshScan();
            };

            // Light background poll when waiting with 0 plugged USB devices
            var usbPollTimer = new System.Windows.Forms.Timer { Interval = 2500 };
            usbPollTimer.Tick += (s, e) =>
            {
                if (isLanMode || phase != "ready" || printers.Count > 0) return;
                var scanNow = PrinterService.ScanUsbPrinters();
                if (scanNow.Count > 0)
                {
                    printers = scanNow;
                    refreshScan();
                }
            };
            usbPollTimer.Start();

            form.FormClosed += (s, e) =>
            {
                stopWatcher();
                try { usbPollTimer.Stop(); usbPollTimer.Dispose(); } catch { }
            };

            form.Controls.Add(bodyPanel);
            form.Controls.Add(modePanel);
            form.Controls.Add(headerPanel);
            form.Controls.Add(topBar);
            form.Controls.Add(footerPanel);

            refreshScan();
            UiHelpers.DisableMnemonics(form);
            form.ShowDialog(owner);
        }
    }
}
