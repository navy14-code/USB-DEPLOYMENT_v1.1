using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using USBDeploy.Services;

namespace USBDeploy.UI
{
    public static class LicenseForm
    {
        public static bool Show(
            string exeDir,
            string usbId,
            string sourceLabel,
            string existingKey,
            string failCode,
            string expiryDisplay,
            bool hasExistingFile)
        {
            bool activated = false;

            var form = new Form
            {
                Text = L.T("lic.win_title"),
                ClientSize = new Size(440, 326),
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                StartPosition = FormStartPosition.CenterScreen,
                BackColor = Color.FromArgb(248, 250, 252),
                Font = new Font("Segoe UI", 9.5f),
                ShowInTaskbar = true
            };

            try
            {
                Icon appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (appIcon != null) form.Icon = appIcon;
            }
            catch { }

            // ── Hero Header ─────────────────────────────────────────
            var hdr = new Panel
            {
                Location = new Point(0, 0),
                Size = new Size(440, 68),
                BackColor = Color.White
            };
            hdr.Paint += delegate(object s, PaintEventArgs e)
            {
                using (var pen = new Pen(Color.FromArgb(226, 232, 240), 1f))
                    e.Graphics.DrawLine(pen, 0, hdr.Height - 1, hdr.Width, hdr.Height - 1);
            };

            var picShield = new PictureBox
            {
                Location = new Point(20, 15),
                Size = new Size(38, 38),
                Image = UiHelpers.MakeHeroIcon("shield", "blue", 38),
                SizeMode = PictureBoxSizeMode.Normal
            };

            var lblHdrTitle = new Label
            {
                Text = L.T("lic.hdr_title"),
                Font = new Font("Segoe UI", 12.25f, FontStyle.Bold),
                ForeColor = Color.FromArgb(15, 23, 42),
                Location = new Point(70, 13),
                AutoSize = true
            };

            var lblHdrSub = new Label
            {
                Text = L.T("lic.hdr_sub"),
                Font = new Font("Segoe UI", 8.75f, FontStyle.Regular),
                ForeColor = Color.FromArgb(100, 116, 139),
                Location = new Point(71, 37),
                AutoSize = true
            };

            string driveRoot = "";
            try { driveRoot = Path.GetPathRoot(exeDir) ?? ""; } catch { }
            if (string.IsNullOrEmpty(driveRoot)) driveRoot = "USB";

            var pillDrive = new PillBadge
            {
                Location = new Point(368, 23),
                Width = 50,
                Height = 22
            };
            pillDrive.SetPill(driveRoot, "slate", true);

            hdr.Controls.AddRange(new Control[] { picShield, lblHdrTitle, lblHdrSub, pillDrive });
            form.Controls.Add(hdr);

            // ── Body Card ───────────────────────────────────────────
            var body = new Panel
            {
                Location = new Point(0, 68),
                Size = new Size(440, 206),
                BackColor = Color.White
            };

            // Row 1: USB ID + Source pill
            var lblIdCaption = new Label
            {
                Text = L.T("lic.step1_lbl").ToUpperInvariant(),
                Font = new Font("Segoe UI", 8f, FontStyle.Bold),
                ForeColor = Color.FromArgb(100, 116, 139),
                Location = new Point(22, 16),
                AutoSize = true
            };

            bool isHw = string.Equals(sourceLabel, "Hardware", StringComparison.OrdinalIgnoreCase)
                     || (sourceLabel != null && sourceLabel.IndexOf("Hardware", StringComparison.OrdinalIgnoreCase) >= 0);
            string tagText = "● " + (string.IsNullOrEmpty(sourceLabel) ? L.T("lic.src_hw") : sourceLabel);
            var lblSrcTag = new Label
            {
                Text = tagText,
                Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
                ForeColor = isHw ? Color.FromArgb(5, 150, 105) : Color.FromArgb(37, 99, 235),
                TextAlign = ContentAlignment.MiddleRight,
                Location = new Point(268, 15),
                Size = new Size(150, 18)
            };

            ModernButton btnCopy = UiHelpers.MakeBtn(L.T("lic.btn_copy"), "outline", 58, 28);
            btnCopy.Name = "btnCopy";
            btnCopy.Radius = 4;
            btnCopy.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
            btnCopy.TabStop = false;

            TextBox txtUsbId;
            Panel usbWrap = UiHelpers.CreatePaddedInput(396, 38, true, true, new Button[] { btnCopy }, out txtUsbId);
            usbWrap.Location = new Point(22, 37);
            txtUsbId.Name = "txtUsbId";
            txtUsbId.Text = usbId;
            txtUsbId.ForeColor = Color.FromArgb(15, 23, 42);

            // Row 2: License Key + inline Paste
            var lblKeyCaption = new Label
            {
                Text = L.T("lic.step2_lbl").ToUpperInvariant(),
                Font = new Font("Segoe UI", 8f, FontStyle.Bold),
                ForeColor = Color.FromArgb(100, 116, 139),
                Location = new Point(22, 88),
                AutoSize = true
            };

            ModernButton btnPaste = UiHelpers.MakeBtn("Paste", "subtle", 58, 28);
            btnPaste.Name = "btnPaste";
            btnPaste.Radius = 4;
            btnPaste.TabStop = false;

            TextBox txtKey;
            Panel keyWrap = UiHelpers.CreatePaddedInput(396, 40, false, true, new Button[] { btnPaste }, out txtKey);
            keyWrap.Location = new Point(22, 109);
            txtKey.Name = "txtKey";
            txtKey.CharacterCasing = CharacterCasing.Upper;
            txtKey.MaxLength = 32;
            txtKey.Text = existingKey ?? "";
            txtKey.HandleCreated += delegate
            {
                try { NativeMethods.SendMessageW(txtKey.Handle, 0x1501, (IntPtr)1, L.T("lic.key_ph")); } catch { }
            };

            // Row 3: Rounded fixed-height status strip
            var statusStrip = new RoundedCard
            {
                Location = new Point(22, 159),
                Size = new Size(396, 36),
                Radius = 6,
                FillColor = Color.FromArgb(248, 250, 252),
                BorderCol = Color.FromArgb(226, 232, 240)
            };

            var lblBanner = new Label
            {
                Name = "lblBanner",
                Text = L.T("lic.save_hint"),
                Font = new Font("Segoe UI", 8.5f, FontStyle.Regular),
                ForeColor = Color.FromArgb(100, 116, 139),
                BackColor = Color.Transparent,
                Location = new Point(12, 1),
                Size = new Size(372, 34),
                TextAlign = ContentAlignment.MiddleLeft
            };
            statusStrip.Controls.Add(lblBanner);

            body.Controls.AddRange(new Control[]
            {
                lblIdCaption, lblSrcTag, usbWrap,
                lblKeyCaption, keyWrap,
                statusStrip
            });
            form.Controls.Add(body);

            // ── Footer ──────────────────────────────────────────────
            var footer = new Panel
            {
                Location = new Point(0, 274),
                Size = new Size(440, 52),
                BackColor = Color.FromArgb(248, 250, 252)
            };
            footer.Paint += delegate(object s, PaintEventArgs e)
            {
                using (var pen = new Pen(Color.FromArgb(226, 232, 240), 1f))
                    e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
            };

            Color dotColor = Color.FromArgb(16, 185, 129);
            var pnlDot = new Panel
            {
                Location = new Point(22, 22),
                Size = new Size(8, 8),
                BackColor = Color.Transparent
            };
            pnlDot.Paint += delegate(object s, PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var br = new SolidBrush(dotColor))
                    e.Graphics.FillEllipse(br, 0, 0, 7, 7);
            };

            var lblFooterStatus = new Label
            {
                Name = "lblFooterStatus",
                Text = "Offline",
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(100, 116, 139),
                Location = new Point(35, 17),
                Size = new Size(190, 18),
                AutoEllipsis = true
            };

            ModernButton btnExit = UiHelpers.MakeBtn(L.T("lic.btn_exit"), "outline", 80, 32);
            btnExit.Name = "btnExit";
            btnExit.Location = new Point(236, 10);

            ModernButton btnActivate = UiHelpers.MakeBtn(L.T("lic.btn_activate"), "primary", 94, 32);
            btnActivate.Name = "btnActivate";
            btnActivate.Location = new Point(324, 10);

            footer.Controls.AddRange(new Control[] { pnlDot, lblFooterStatus, btnExit, btnActivate });
            form.Controls.Add(footer);

            Action<string, string> setStrip = delegate(string kind, string text)
            {
                if (kind == "error")
                {
                    statusStrip.FillColor = Color.FromArgb(254, 242, 242);
                    statusStrip.BorderCol = Color.FromArgb(254, 202, 202);
                    lblBanner.ForeColor = Color.FromArgb(185, 28, 28);
                    lblBanner.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
                    UiHelpers.SetInputState(keyWrap, "error");
                }
                else if (kind == "warn")
                {
                    statusStrip.FillColor = Color.FromArgb(255, 251, 235);
                    statusStrip.BorderCol = Color.FromArgb(253, 230, 138);
                    lblBanner.ForeColor = Color.FromArgb(180, 83, 9);
                    lblBanner.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
                    UiHelpers.SetInputState(keyWrap, "warn");
                }
                else if (kind == "ok")
                {
                    statusStrip.FillColor = Color.FromArgb(236, 253, 245);
                    statusStrip.BorderCol = Color.FromArgb(167, 243, 208);
                    lblBanner.ForeColor = Color.FromArgb(4, 120, 87);
                    lblBanner.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
                    UiHelpers.SetInputState(keyWrap, "ok");
                }
                else
                {
                    statusStrip.FillColor = Color.FromArgb(248, 250, 252);
                    statusStrip.BorderCol = Color.FromArgb(226, 232, 240);
                    lblBanner.ForeColor = Color.FromArgb(100, 116, 139);
                    lblBanner.Font = new Font("Segoe UI", 8.5f, FontStyle.Regular);
                    UiHelpers.SetInputState(keyWrap, "normal");
                }
                lblBanner.BackColor = statusStrip.FillColor;
                lblBanner.Text = text;
                statusStrip.Invalidate();
            };

            if (hasExistingFile && failCode == "EXPIRED")
            {
                dotColor = Color.FromArgb(245, 158, 11);
                lblFooterStatus.Text = "Expired";
                lblFooterStatus.ForeColor = Color.FromArgb(180, 83, 9);
                setStrip("warn", L.F("lic.err_expired", expiryDisplay));
            }
            else if (hasExistingFile && !string.IsNullOrEmpty(failCode))
            {
                dotColor = Color.FromArgb(239, 68, 68);
                lblFooterStatus.Text = "Mismatch";
                lblFooterStatus.ForeColor = Color.FromArgb(185, 28, 28);
                setStrip("error", L.F("lic.err_cloned", usbId));
            }
            else if (hasExistingFile && string.IsNullOrEmpty(failCode) && !string.IsNullOrEmpty(existingKey))
            {
                bool isLife = LicenseService.ActiveIsLifetime;
                int rem = LicenseService.ActiveDaysRemaining;
                bool soon = !isLife && rem <= 7;
                dotColor = soon ? Color.FromArgb(245, 158, 11) : Color.FromArgb(16, 185, 129);
                lblFooterStatus.Text = soon ? "Expiring Soon" : "Active";
                lblFooterStatus.ForeColor = soon ? Color.FromArgb(180, 83, 9) : Color.FromArgb(4, 120, 87);
                lblHdrTitle.Text = "License & Renewal";
                btnExit.Text = "Close";
                btnActivate.Text = "Renew";
                string info = isLife
                    ? "Active • Lifetime"
                    : string.Format("Active • Valid until {0} ({1} day{2} left)", expiryDisplay, rem, rem == 1 ? "" : "s");
                setStrip(soon ? "warn" : "ok", info);
            }

            txtKey.TextChanged += delegate
            {
                if ((keyWrap.Tag as string) != "normal")
                {
                    UiHelpers.SetInputState(keyWrap, "normal");
                }
            };

            btnCopy.Click += delegate
            {
                try
                {
                    Clipboard.SetText(usbId);
                    setStrip("ok", L.F("lic.msg_copied", usbId));
                    string prev = btnCopy.Text;
                    btnCopy.Text = "✓ Copied";
                    var copyTimer = new Timer { Interval = 1200 };
                    copyTimer.Tick += delegate
                    {
                        copyTimer.Stop();
                        copyTimer.Dispose();
                        if (!form.IsDisposed) btnCopy.Text = prev;
                    };
                    copyTimer.Start();
                }
                catch { }
            };

            btnPaste.Click += delegate
            {
                try
                {
                    if (Clipboard.ContainsText())
                    {
                        string clip = (Clipboard.GetText() ?? "").Trim().ToUpperInvariant();
                        txtKey.Text = clip;
                        txtKey.Focus();
                        txtKey.SelectionStart = txtKey.TextLength;
                    }
                }
                catch { }
            };

            btnExit.Click += delegate
            {
                form.DialogResult = DialogResult.Cancel;
                form.Close();
            };

            btnActivate.Click += delegate
            {
                string norm, expDisp, fCode;
                if (!LicenseService.ValidateLicenseKey(usbId, txtKey.Text, out norm, out expDisp, out fCode))
                {
                    if (fCode == "EMPTY") setStrip("error", L.T("lic.err_empty"));
                    else if (fCode == "FORMAT") setStrip("error", L.T("lic.err_format"));
                    else if (fCode == "EXPIRED")
                    {
                        dotColor = Color.FromArgb(245, 158, 11);
                        lblFooterStatus.Text = "Expired";
                        lblFooterStatus.ForeColor = Color.FromArgb(180, 83, 9);
                        pnlDot.Invalidate();
                        setStrip("warn", L.F("lic.err_expired", expDisp));
                    }
                    else
                    {
                        dotColor = Color.FromArgb(239, 68, 68);
                        lblFooterStatus.Text = "Mismatch";
                        lblFooterStatus.ForeColor = Color.FromArgb(185, 28, 28);
                        pnlDot.Invalidate();
                        setStrip("error", L.F("lic.err_invalid", usbId));
                    }
                    txtKey.Focus();
                    txtKey.SelectAll();
                    return;
                }

                string saveErr;
                if (!LicenseService.SaveLicenseKey(exeDir, norm, out saveErr))
                {
                    setStrip("error", L.F("lic.err_save", saveErr));
                    return;
                }

                LicenseService.SetActiveLicense(usbId, sourceLabel, norm, expDisp);
                activated = true;
                dotColor = Color.FromArgb(16, 185, 129);
                lblFooterStatus.Text = "Activated";
                lblFooterStatus.ForeColor = Color.FromArgb(4, 120, 87);
                pnlDot.Invalidate();
                btnActivate.Enabled = false;
                btnExit.Enabled = false;
                setStrip("ok", L.F("lic.ok_msg", sourceLabel, expDisp));

                var okTimer = new Timer { Interval = 260 };
                okTimer.Tick += delegate
                {
                    okTimer.Stop();
                    okTimer.Dispose();
                    if (!form.IsDisposed)
                    {
                        form.DialogResult = DialogResult.OK;
                        form.Close();
                    }
                };
                okTimer.Start();
            };

            form.AcceptButton = btnActivate;
            form.CancelButton = btnExit;
            form.Shown += delegate
            {
                txtKey.Focus();
                txtKey.SelectionStart = txtKey.TextLength;
            };

            UiHelpers.DisableMnemonics(form);
            form.ShowDialog();
            form.Dispose();
            return activated;
        }
    }
}
