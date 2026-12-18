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

            var topBar = new Panel { Visible = false, Height = 0 };
            var headerPanel = new Panel { Dock = DockStyle.Top, Height = 68, BackColor = Color.White };

            var hdrIcon = new PictureBox
            {
                Size = new Size(38, 38),
                Location = new Point(18, 15),
                SizeMode = PictureBoxSizeMode.Normal,
                Image = UiHelpers.MakeHeroIcon("printer", "blue", 38)
            };
            var lblHeaderTitle = new Label
            {
                Text = L.T("prt.hdr_title"),
                Font = new Font("Segoe UI", 12.25f, FontStyle.Bold),
                ForeColor = Color.FromArgb(15, 23, 42),
                AutoSize = true,
                Location = new Point(68, 12)
            };
            var lblHeaderSub = new Label
            {
                Text = L.T("prt.hdr_sub"),
                Font = new Font("Segoe UI", 8.75f),
                ForeColor = Color.FromArgb(100, 116, 139),
                AutoSize = true,
                Location = new Point(69, 37)
            };
            headerPanel.Controls.Add(hdrIcon);
            headerPanel.Controls.Add(lblHeaderTitle);
            headerPanel.Controls.Add(lblHeaderSub);
            headerPanel.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = Color.FromArgb(226, 232, 240) });

            // Mode switcher bar (USB Printer vs LAN IP Printer)
            var modePanel = new Panel { Dock = DockStyle.Top, Height = 48, BackColor = Color.FromArgb(248, 250, 252) };
            ModernButton btnModeUsb = UiHelpers.MakeBtn(L.T("prt.tab_usb"), "tab_active", 280, 32);
            btnModeUsb.Location = new Point(16, 8);
            ModernButton btnModeLan = UiHelpers.MakeBtn(L.T("prt.tab_lan"), "tab_inactive", 280, 32);
            btnModeLan.Location = new Point(304, 8);
            modePanel.Controls.Add(btnModeUsb);
            modePanel.Controls.Add(btnModeLan);
            modePanel.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = Color.FromArgb(226, 232, 240) });

            // Main container
            var bodyPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(241, 245, 249), Padding = new Padding(16, 12, 16, 12) };

            // Stepper (4 rounded top-accented cards across 568px: each 136px + 8px gap)
            string[] usbStepTitleKeys = { "prt.s1_t", "prt.s2_t", "prt.s3_t", "prt.s4_t" };
            string[] usbStepSubKeys = { "prt.s1_s", "prt.s2_s", "prt.s3_s", "prt.s4_s" };
            string[] lanStepTitleKeys = { "prt.lan_s1_t", "prt.s2_t", "prt.lan_s3_t", "prt.s4_t" };
            string[] lanStepSubKeys = { "prt.lan_s1_s", "prt.s2_s", "prt.lan_s3_s", "prt.s4_s" };

            var stepPanels = new RoundedCard[4];
            var stepTitles = new Label[4];
            var stepSubs = new Label[4];
            for (int i = 0; i < 4; i++)
            {
                int x = 16 + i * 144;
                var sp = new RoundedCard
                {
                    Location = new Point(x, 12),
                    Size = new Size(136, 44),
                    Radius = 6,
                    FillColor = Color.White,
                    BorderCol = Color.FromArgb(203, 213, 225),
                    TopAccentHeight = 3,
                    TopAccentColor = Color.FromArgb(203, 213, 225)
                };
                var lblT = new Label { Text = L.T(usbStepTitleKeys[i]), Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), ForeColor = Color.FromArgb(51, 65, 85), BackColor = Color.White, AutoSize = true, Location = new Point(9, 7) };
                var lblS = new Label { Text = L.T(usbStepSubKeys[i]), Font = new Font("Segoe UI", 8f), ForeColor = Color.FromArgb(100, 116, 139), BackColor = Color.White, AutoSize = true, Location = new Point(9, 24) };
                sp.Controls.Add(lblT);
                sp.Controls.Add(lblS);
                int idx = i;
                bodyPanel.Controls.Add(sp);
                stepPanels[idx] = sp;
                stepTitles[idx] = lblT;
                stepSubs[idx] = lblS;
            }

            // LAN IP Input & Discovered Printers Rounded Card
            var pnlLanBar = new RoundedCard
            {
                Location = new Point(16, 64),
                Size = new Size(568, 76),
                Radius = 7,
                FillColor = Color.White,
                BorderCol = Color.FromArgb(203, 213, 225),
                Visible = false
            };
            var lblIp = new Label { Text = L.T("prt.lan_ip_lbl"), Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), ForeColor = Color.FromArgb(100, 116, 139), BackColor = Color.White, Location = new Point(12, 15), AutoSize = true };
            TextBox txtIp;
            Panel ipWrap = UiHelpers.CreatePaddedInput(394, 32, false, true, null, out txtIp);
            ipWrap.Location = new Point(38, 8);
            txtIp.Font = new Font("Consolas", 9.5f, FontStyle.Bold);
            txtIp.HandleCreated += (s, e) => NativeMethods.SendMessageW(txtIp.Handle, 0x1501, (IntPtr)1, L.T("prt.lan_ip_ph"));
            ModernButton btnTestIp = UiHelpers.MakeBtn(L.T("prt.lan_test_ip"), "outline", 116, 32);
            btnTestIp.Location = new Point(440, 8);
            btnTestIp.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            var cmbLanDevices = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 8.75f), Location = new Point(12, 46), Size = new Size(546, 23) };
            pnlLanBar.Controls.Add(lblIp);
            pnlLanBar.Controls.Add(ipWrap);
            pnlLanBar.Controls.Add(btnTestIp);
            pnlLanBar.Controls.Add(cmbLanDevices);
            bodyPanel.Controls.Add(pnlLanBar);

            // Device Rounded Card
            var devCard = new RoundedCard
            {
                Location = new Point(16, 66),
                Size = new Size(568, 86),
                Radius = 7,
                FillColor = Color.White,
                BorderCol = Color.FromArgb(203, 213, 225)
            };
            var picDev = new PictureBox { Location = new Point(14, 15), Size = new Size(38, 38), SizeMode = PictureBoxSizeMode.Normal, BackColor = Color.White, Image = UiHelpers.MakeHeroIcon("printer", "blue", 38) };
            var lblDevName = new Label { Font = new Font("Segoe UI", 10.75f, FontStyle.Bold), ForeColor = Color.FromArgb(15, 23, 42), BackColor = Color.White, Location = new Point(64, 13), Size = new Size(350, 22), AutoEllipsis = true };
            var lblDevTag = new PillBadge { Location = new Point(434, 13), Size = new Size(120, 22) };
            var lblDevSub = new Label { Font = new Font("Segoe UI", 8.5f), ForeColor = Color.FromArgb(100, 116, 139), BackColor = Color.White, Location = new Point(64, 38), Size = new Size(490, 40) };

            var lblSelectDev = new Label { Text = L.T("prt.select_device"), Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), ForeColor = Color.FromArgb(71, 85, 105), BackColor = Color.White, Location = new Point(64, 46), AutoSize = true, Visible = false };
            var cmbDevices = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 8.5f), Location = new Point(146, 42), Size = new Size(408, 22), Visible = false };

            devCard.Controls.Add(picDev);
            devCard.Controls.Add(lblDevName);
            devCard.Controls.Add(lblDevTag);
            devCard.Controls.Add(lblDevSub);
            devCard.Controls.Add(lblSelectDev);
            devCard.Controls.Add(cmbDevices);
            bodyPanel.Controls.Add(devCard);

            // Action Rounded Card
            var actCard = new RoundedCard
            {
                Location = new Point(16, 162),
                Size = new Size(568, 210),
                Radius = 7,
                FillColor = Color.White,
                BorderCol = Color.FromArgb(203, 213, 225)
            };

            var lblActTitle = new Label { Font = new Font("Segoe UI", 10.25f, FontStyle.Bold), ForeColor = Color.FromArgb(15, 23, 42), BackColor = Color.White, Location = new Point(14, 12), Size = new Size(540, 22), AutoEllipsis = true };
            var lblActDesc = new Label { Font = new Font("Segoe UI", 8.5f), ForeColor = Color.FromArgb(100, 116, 139), BackColor = Color.White, Location = new Point(14, 34), Size = new Size(540, 38) };

            // Clean model input section (label outside above rounded input box, zero outer gray box)
            var pnlModelBox = new Panel { Location = new Point(14, 74), Size = new Size(540, 58), BackColor = Color.White };
            var lblModel = new Label { Font = new Font("Segoe UI", 8f, FontStyle.Bold), ForeColor = Color.FromArgb(100, 116, 139), BackColor = Color.White, Location = new Point(0, 0), Size = new Size(540, 16) };
            TextBox txtModel;
            Panel modelWrap = UiHelpers.CreatePaddedInput(520, 36, false, false, null, out txtModel);
            modelWrap.Width = 540;
            modelWrap.Location = new Point(0, 18);
            txtModel.Name = "txtModel";
            txtModel.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            txtModel.HandleCreated += (s, e) => NativeMethods.SendMessageW(txtModel.Handle, 0x1501, (IntPtr)1, L.T("prt.model_ph"));
            pnlModelBox.Controls.Add(lblModel);
            pnlModelBox.Controls.Add(modelWrap);

            // Progress bar area (visible when phase == "installing")
            double barRatio = 0.25;
            var barPanel = new Panel { Location = new Point(14, 88), Size = new Size(540, 10), BackColor = Color.White, Visible = false };
            barPanel.Paint += (s, e) =>
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (var gp = UiHelpers.RoundedRect(0.5f, 0.5f, barPanel.Width - 1.5f, barPanel.Height - 1.5f, 4.5f))
                using (var br = new SolidBrush(Color.FromArgb(226, 232, 240)))
                {
                    g.FillPath(br, gp);
                    float fw = (float)Math.Max(0, Math.Min(barPanel.Width - 1.5f, (barPanel.Width - 1.5f) * barRatio));
                    if (fw > 2f)
                    {
                        Region prev = g.Clip;
                        g.SetClip(gp);
                        using (var fgp = UiHelpers.RoundedRect(0.5f, 0.5f, Math.Max(9f, fw), barPanel.Height - 1.5f, 4.5f))
                        using (var fbr = new SolidBrush(Color.FromArgb(37, 99, 235)))
                            g.FillPath(fbr, fgp);
                        g.Clip = prev;
                    }
                }
            };
            var lblProgStep = new Label { Font = new Font("Segoe UI", 9f, FontStyle.Bold), ForeColor = Color.FromArgb(29, 78, 216), BackColor = Color.White, Location = new Point(14, 108), Size = new Size(540, 38), Visible = false };

            // Action buttons
            ModernButton btnPrimary = UiHelpers.MakeBtn("", "primary", 220, 34);
            btnPrimary.Location = new Point(14, 142);
            ModernButton btnSecondary = UiHelpers.MakeBtn("", "outline", 156, 34);
            btnSecondary.Location = new Point(242, 142);
            ModernButton btnPickFile = UiHelpers.MakeBtn("", "outline", 156, 34);
            btnPickFile.Location = new Point(406, 142);

            var lnkMsCatalog = new LinkLabel
            {
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = Color.FromArgb(100, 116, 139),
                BackColor = Color.White,
                LinkColor = Color.FromArgb(37, 99, 235),
                ActiveLinkColor = Color.FromArgb(29, 78, 216),
                VisitedLinkColor = Color.FromArgb(37, 99, 235),
                Location = new Point(14, 183),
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
            var footerPanel = new Panel { Dock = DockStyle.Bottom, Height = 58, BackColor = Color.FromArgb(248, 250, 252) };
            footerPanel.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Color.FromArgb(226, 232, 240) });
            var lblFoot = new Label { Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), ForeColor = Color.FromArgb(100, 116, 139), Location = new Point(18, 20), Size = new Size(346, 20), AutoEllipsis = true };
            ModernButton btnRescan = UiHelpers.MakeBtn("", "outline", 118, 34);
            btnRescan.Location = new Point(372, 12);
            ModernButton btnClose = UiHelpers.MakeBtn("", "outline", 88, 34);
            btnClose.Location = new Point(496, 12);
            btnClose.DialogResult = DialogResult.OK;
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
                    stepPanels[idx].FillColor = Color.FromArgb(240, 253, 244);
                    stepPanels[idx].BorderCol = Color.FromArgb(187, 247, 208);
                    stepPanels[idx].TopAccentColor = Color.FromArgb(16, 185, 129);
                    stepTitles[idx].ForeColor = Color.FromArgb(4, 120, 87);
                }
                else if (state == "doing")
                {
                    stepPanels[idx].FillColor = Color.FromArgb(239, 246, 255);
                    stepPanels[idx].BorderCol = Color.FromArgb(191, 219, 254);
                    stepPanels[idx].TopAccentColor = Color.FromArgb(37, 99, 235);
                    stepTitles[idx].ForeColor = Color.FromArgb(29, 78, 216);
                }
                else
                {
                    stepPanels[idx].FillColor = Color.White;
                    stepPanels[idx].BorderCol = Color.FromArgb(203, 213, 225);
                    stepPanels[idx].TopAccentColor = Color.FromArgb(203, 213, 225);
                    stepTitles[idx].ForeColor = Color.FromArgb(51, 65, 85);
                }
                stepTitles[idx].BackColor = stepPanels[idx].FillColor;
                stepSubs[idx].BackColor = stepPanels[idx].FillColor;
                stepPanels[idx].Invalidate();
            };

            Action renderUi = () =>
            {
                form.Text = L.T("prt.win_title");
                lblHeaderTitle.Text = L.T("prt.hdr_title");
                lblHeaderSub.Text = L.T("prt.hdr_sub");

                btnModeUsb.Text = L.T("prt.tab_usb");
                btnModeLan.Text = L.T("prt.tab_lan");
                btnModeUsb.SetKind(!isLanMode ? "tab_active" : "tab_inactive");
                btnModeLan.SetKind(isLanMode ? "tab_active" : "tab_inactive");

                string[] sT = isLanMode ? lanStepTitleKeys : usbStepTitleKeys;
                string[] sS = isLanMode ? lanStepSubKeys : usbStepSubKeys;
                for (int i = 0; i < 4; i++)
                {
                    stepTitles[i].Text = L.T(sT[i]);
                    stepSubs[i].Text = L.T(sS[i]);
                }

                // Adjust layout for USB vs LAN IP mode
                int targetH = isLanMode ? 634 : 552;
                if (form.ClientSize.Height != targetH) form.ClientSize = new Size(600, targetH);
                pnlLanBar.Visible = isLanMode;
                devCard.Location = new Point(16, isLanMode ? 148 : 66);
                actCard.Location = new Point(16, isLanMode ? 242 : 160);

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
                    picDev.Image = UiHelpers.MakeHeroIcon("printer", "blue", 38);
                    setStepState(0, "doing");
                    setStepState(1, "idle");
                    setStepState(2, "idle");
                    setStepState(3, "idle");
                    lblDevName.Text = L.T("prt.lan_scanning");
                    lblDevTag.SetPill(L.T("prt.tag_installing"), "blue", true);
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
                    picDev.Image = UiHelpers.MakeHeroIcon("printer", "green", 38);
                    for (int i = 0; i < 4; i++) setStepState(i, "done");
                    lblDevName.Text = activePrinterName;
                    lblDevTag.SetPill(L.T("prt.tag_done"), "green", true);
                    lblDevSub.Text = L.F("prt.dev_done_sub", activePrinterName, cur != null ? cur.PortName : (isLanMode ? "TCP/IP" : "USB"));
                    lblActTitle.Text = L.T("prt.act_done_title");
                    lblActTitle.ForeColor = Color.FromArgb(4, 120, 87);
                    lblActDesc.Text = L.F("prt.act_done_desc", activePrinterName);

                    btnPrimary.Text = L.T("prt.btn_print_again");
                    btnPrimary.SetKind("green");
                    btnPrimary.Location = new Point(14, 142);
                    btnPrimary.Size = new Size(210, 34);
                    btnPrimary.Enabled = true;
                    btnPrimary.Visible = true;
                    btnSecondary.Visible = false;
                    btnPickFile.Visible = false;
                    lblFoot.Text = L.T("prt.foot_done");
                    return;
                }

                if (phase == "installing")
                {
                    picDev.Image = UiHelpers.MakeHeroIcon("printer", "blue", 38);
                    setStepState(0, "done");
                    setStepState(1, "done");
                    setStepState(2, "doing");
                    setStepState(3, "idle");
                    lblDevTag.SetPill(L.T("prt.tag_installing"), "blue", true);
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
                    picDev.Image = UiHelpers.MakeHeroIcon("printer", "red", 38);
                    setStepState(0, "done");
                    setStepState(1, "done");
                    setStepState(2, "idle");
                    setStepState(3, "idle");
                    lblActTitle.Text = L.T("prt.act_err_title");
                    lblActTitle.ForeColor = Color.FromArgb(185, 28, 28);
                    lblActDesc.Text = errorText;
                    pnlModelBox.Visible = true;
                    UiHelpers.SetInputState(modelWrap, "warn");
                    lblModel.ForeColor = Color.FromArgb(180, 83, 9);
                    lblModel.Text = L.T("prt.model_lbl").ToUpperInvariant();
                    btnPrimary.Text = L.T("prt.btn_search");
                    btnPrimary.SetKind("primary");
                    btnPrimary.Enabled = !string.IsNullOrWhiteSpace(txtModel.Text);
                    btnPrimary.Location = new Point(14, 142);
                    btnPrimary.Size = new Size(164, 34);
                    btnPrimary.Visible = true;
                    btnSecondary.Visible = false;
                    btnPickFile.SetKind("outline");
                    btnPickFile.Location = new Point(186, 142);
                    btnPickFile.Size = new Size(156, 34);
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
                    picDev.Image = UiHelpers.MakeHeroIcon("printer", "slate", 38);
                    setStepState(0, "doing");
                    setStepState(1, "idle");
                    setStepState(2, "idle");
                    setStepState(3, "idle");
                    lblDevName.Text = isLanMode ? L.T("prt.lan_none") : L.T("prt.dev_none");
                    lblDevTag.SetPill(L.T("prt.tag_none"), "slate", true);
                    lblDevSub.Text = isLanMode ? L.T("prt.lan_none_sub") : L.T("prt.dev_none_sub");
                    UiHelpers.SetInputState(modelWrap, "normal");
                    lblModel.ForeColor = Color.FromArgb(100, 116, 139);
                    lblModel.Text = L.T("prt.model_lbl").ToUpperInvariant();
                    lblActTitle.Text = L.T("prt.act_wait_title");
                    lblActDesc.Text = L.T("prt.act_wait_desc");
                }
                else if (lanUnreachable)
                {
                    string dispIp = formatDisplayIp(cur.IpAddress);
                    picDev.Image = UiHelpers.MakeHeroIcon("printer", "red", 38);
                    setStepState(0, "doing");
                    setStepState(1, "idle");
                    setStepState(2, "idle");
                    setStepState(3, "idle");
                    lblDevName.Text = dispIp;
                    lblDevTag.SetPill(L.T("prt.lan_offline_tag"), "red", true);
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
                    picDev.Image = UiHelpers.MakeHeroIcon("printer", cur.IsGenericDriver ? "amber" : "green", 38);
                    setStepState(0, "done");
                    setStepState(1, "doing");
                    setStepState(2, "idle");
                    setStepState(3, "idle");
                    lblDevName.Text = cur.InstalledPrinterName;
                    lblDevTag.SetPill(L.T(cur.IsGenericDriver ? "prt.tag_basic" : "prt.tag_ready"), cur.IsGenericDriver ? "amber" : "green", true);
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
                    UiHelpers.SetInputState(modelWrap, "normal");
                    lblModel.ForeColor = Color.FromArgb(100, 116, 139);
                    lblModel.Text = L.T("prt.model_lbl").ToUpperInvariant();
                    lblActTitle.Text = L.T("prt.act_ready_title");
                    lblActDesc.Text = L.T("prt.act_ready_desc");
                }
                else if (cur.IsGenericHardwareOnly)
                {
                    picDev.Image = UiHelpers.MakeHeroIcon("printer", "amber", 38);
                    setStepState(0, "done");
                    setStepState(1, "done");
                    setStepState(2, "doing");
                    setStepState(3, "idle");
                    lblDevName.Text = isLanMode ? L.F("prt.lan_nosnmp_name", formatDisplayIp(cur.IpAddress)) : L.T("prt.dev_unknown");
                    lblDevTag.SetPill(L.T("prt.tag_unknown"), "amber", true);
                    lblDevSub.Text = isLanMode ? L.T("prt.lan_nosnmp_sub") : L.T("prt.dev_unknown_sub");
                    UiHelpers.SetInputState(modelWrap, "warn");
                    lblModel.Text = L.T("prt.model_lbl_warn").ToUpperInvariant();
                    lblModel.ForeColor = Color.FromArgb(180, 83, 9);
                    lblActTitle.Text = L.T("prt.act_manual_title");
                    lblActDesc.Text = L.T("prt.act_manual_desc");
                }
                else
                {
                    string dispIp = formatDisplayIp(cur.IpAddress);
                    picDev.Image = UiHelpers.MakeHeroIcon("printer", "blue", 38);
                    setStepState(0, "done");
                    setStepState(1, "done");
                    setStepState(2, "doing");
                    setStepState(3, "idle");
                    lblDevName.Text = isLanMode ? (cur.ModelName + " (" + dispIp + ")") : cur.ModelName;
                    lblDevTag.SetPill(L.T("prt.tag_nodriver"), "amber", true);
                    lblDevSub.Text = isLanMode ? L.F("prt.lan_found_sub", dispIp) : L.T("prt.dev_nodriver_sub");
                    UiHelpers.SetInputState(modelWrap, "normal");
                    lblModel.ForeColor = Color.FromArgb(100, 116, 139);
                    lblModel.Text = L.T("prt.model_lbl").ToUpperInvariant();
                    lblActTitle.Text = L.T("prt.act_dl_title");
                    lblActDesc.Text = L.T("prt.act_dl_desc");
                }

                if (phase == "watching")
                {
                    lblActTitle.Text = L.T("prt.act_watch_title");
                    lblActTitle.ForeColor = Color.FromArgb(29, 78, 216);
                    lblActDesc.Text = watchingMsCatalog ? L.T("prt.ms_watch_tip") : L.T("prt.act_watch_desc");

                    // Promote manual file picker to primary CTA while watching Downloads
                    btnPickFile.SetKind("primary");
                    btnPickFile.Location = new Point(14, 142);
                    btnPickFile.Size = new Size(216, 34);
                    btnPickFile.Visible = true;

                    btnPrimary.Text = L.T("prt.btn_reopen_web");
                    btnPrimary.SetKind("outline");
                    btnPrimary.Location = new Point(238, 142);
                    btnPrimary.Size = new Size(156, 34);
                    btnPrimary.Enabled = !string.IsNullOrWhiteSpace(txtModel.Text);
                    btnPrimary.Visible = true;

                    btnSecondary.Text = L.T("prt.btn_cancel_watch");
                    btnSecondary.SetKind("amber");
                    btnSecondary.Location = new Point(402, 142);
                    btnSecondary.Size = new Size(152, 34);
                    btnSecondary.Visible = true;
                    lnkMsCatalog.Visible = !watchingMsCatalog && !string.IsNullOrWhiteSpace(txtModel.Text);
                }
                else if (cur != null && cur.HasInstalledPrinter)
                {
                    btnPrimary.Text = L.T("prt.btn_test_now");
                    btnPrimary.SetKind("green");
                    btnPrimary.Enabled = true;
                    btnPrimary.Location = new Point(14, 142);
                    btnPrimary.Size = new Size(192, 34);
                    btnPrimary.Visible = true;

                    btnSecondary.Text = L.T("prt.btn_search_other");
                    btnSecondary.SetKind("outline");
                    btnSecondary.Location = new Point(214, 142);
                    btnSecondary.Size = new Size(146, 34);
                    btnSecondary.Enabled = !string.IsNullOrWhiteSpace(txtModel.Text);
                    btnSecondary.Visible = true;

                    btnPickFile.SetKind("outline");
                    btnPickFile.Location = new Point(368, 142);
                    btnPickFile.Size = new Size(186, 34);
                    btnPickFile.Visible = true;
                    lnkMsCatalog.Visible = !string.IsNullOrWhiteSpace(txtModel.Text);
                }
                else
                {
                    btnPrimary.Text = L.T("prt.btn_search");
                    btnPrimary.SetKind("primary");
                    btnPrimary.Enabled = !string.IsNullOrWhiteSpace(txtModel.Text);
                    btnPrimary.Location = new Point(14, 142);
                    btnPrimary.Size = new Size(164, 34);
                    btnPrimary.Visible = true;

                    btnSecondary.Visible = false;
                    btnPickFile.SetKind("outline");
                    btnPickFile.Location = new Point(186, 142);
                    btnPickFile.Size = new Size(156, 34);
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
                        btnPrimary.Enabled = hasText;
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
