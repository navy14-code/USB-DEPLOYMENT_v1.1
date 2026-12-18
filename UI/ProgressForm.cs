using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using USBDeploy.Models;
using USBDeploy.Services;

namespace USBDeploy.UI
{
    public static class ProgressForm
    {
        public static int RunPrepareSysprep(string setupDir, Manifest manifest, SetupConfig cfg)
        {
            int exitCode = 0;
            bool allowClose = false;

            var form = new Form
            {
                Text = L.T("app.title"),
                ClientSize = new Size(540, 236),
                StartPosition = FormStartPosition.CenterScreen,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                TopMost = true,
                Font = new Font("Segoe UI", 9.5f),
                BackColor = Color.White,
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application
            };
            form.FormClosing += (s, e) =>
            {
                if (!allowClose && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            };

            // Hero Header
            var hero = new Panel { Dock = DockStyle.Top, Height = 72, BackColor = Color.White };
            var pic = new PictureBox
            {
                Size = new Size(38, 38),
                Location = new Point(22, 17),
                SizeMode = PictureBoxSizeMode.Normal,
                Image = UiHelpers.MakeHeroIcon("copy", "blue", 38)
            };
            var lblTitle = new Label
            {
                Text = L.T("prg.sys_title"),
                Font = new Font("Segoe UI", 12f, FontStyle.Bold),
                ForeColor = Color.FromArgb(15, 23, 42),
                Location = new Point(72, 14),
                Size = new Size(340, 24),
                AutoEllipsis = true
            };
            var lblSub = new Label
            {
                Text = L.T("prg.sys_sub"),
                Font = new Font("Segoe UI", 8.75f),
                ForeColor = Color.FromArgb(100, 116, 139),
                Location = new Point(73, 39),
                Size = new Size(340, 20),
                AutoEllipsis = true
            };
            var pillStatus = new PillBadge { Location = new Point(428, 25), Width = 90, Height = 22 };
            pillStatus.SetPill("Sysprep", "blue", true);
            hero.Controls.AddRange(new Control[] { pic, lblTitle, lblSub, pillStatus });
            hero.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = Color.FromArgb(226, 232, 240) });

            // Body
            var progBar = new RoundedProgressBar
            {
                Location = new Point(22, 92),
                Size = new Size(496, 10),
                Ratio = 0.35,
                BarColor = Color.FromArgb(37, 99, 235)
            };

            var stepBox = new RoundedCard
            {
                Location = new Point(22, 118),
                Size = new Size(496, 40),
                Radius = 6,
                FillColor = Color.FromArgb(248, 250, 252),
                BorderCol = Color.FromArgb(226, 232, 240)
            };
            var lblStep = new Label
            {
                Text = L.T("prg.sys_step_init"),
                Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
                ForeColor = Color.FromArgb(71, 85, 105),
                BackColor = Color.FromArgb(248, 250, 252),
                Location = new Point(12, 2),
                Size = new Size(472, 36),
                TextAlign = ContentAlignment.MiddleLeft
            };
            stepBox.Controls.Add(lblStep);

            // Footer
            var footerPanel = new Panel { Dock = DockStyle.Bottom, Height = 54, BackColor = Color.FromArgb(248, 250, 252) };
            footerPanel.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Color.FromArgb(226, 232, 240) });
            var lblFoot = new Label
            {
                Text = L.T("prg.sys_foot"),
                Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
                ForeColor = Color.FromArgb(100, 116, 139),
                Location = new Point(22, 18),
                Size = new Size(372, 18),
                AutoEllipsis = true
            };
            footerPanel.Controls.Add(lblFoot);

            ModernButton btnClose = UiHelpers.MakeBtn(L.T("prg.close"), "danger", 104, 32);
            btnClose.Location = new Point(414, 11);
            btnClose.Visible = false;
            btnClose.Click += (s, e) => { allowClose = true; form.Close(); };
            footerPanel.Controls.Add(btnClose);

            form.Controls.Add(progBar);
            form.Controls.Add(stepBox);
            form.Controls.Add(footerPanel);
            form.Controls.Add(hero);

            form.Shown += (s, e) =>
            {
                var bg = new Thread(() =>
                {
                    try
                    {
                        SysprepService.PrepareAndReboot(setupDir, manifest, cfg, step =>
                        {
                            form.BeginInvoke((Action)(() =>
                            {
                                lblStep.Text = step;
                                progBar.Ratio = Math.Min(0.88, progBar.Ratio + 0.25);
                            }));
                        });

                        form.BeginInvoke((Action)(() =>
                        {
                            allowClose = true;
                            pic.Image = UiHelpers.MakeHeroIcon("check", "green", 38);
                            lblTitle.Text = L.T("prg.sys_ok_title");
                            lblTitle.ForeColor = Color.FromArgb(4, 120, 87);
                            pillStatus.SetPill(L.IsEn ? "Rebooting" : "Khởi động lại", "green", true);
                            progBar.BarColor = Color.FromArgb(5, 150, 105);
                            progBar.Ratio = 1.0;
                            stepBox.FillColor = Color.FromArgb(236, 253, 245);
                            stepBox.BorderCol = Color.FromArgb(167, 243, 208);
                            lblStep.BackColor = stepBox.FillColor;
                            lblStep.ForeColor = Color.FromArgb(4, 120, 87);
                            lblStep.Text = "✓ " + L.T("prg.sys_ok_step");
                            stepBox.Invalidate();
                            lblFoot.Text = L.T("prg.sys_ok_foot");
                        }));
                    }
                    catch (Exception ex)
                    {
                        exitCode = 1;
                        try { if (File.Exists(ConfigService.ConfigPath)) File.Delete(ConfigService.ConfigPath); } catch { }
                        try { if (File.Exists(ConfigService.BackupConfigPath)) File.Delete(ConfigService.BackupConfigPath); } catch { }
                        form.BeginInvoke((Action)(() =>
                        {
                            allowClose = true;
                            pic.Image = UiHelpers.MakeHeroIcon("err", "red", 38);
                            lblTitle.Text = L.T("prg.sys_err_title");
                            lblTitle.ForeColor = Color.FromArgb(185, 28, 28);
                            lblSub.Text = ex.Message;
                            pillStatus.SetPill(L.IsEn ? "Failed" : "Thất bại", "red", true);
                            progBar.BarColor = Color.FromArgb(220, 38, 38);
                            progBar.Ratio = 1.0;
                            stepBox.FillColor = Color.FromArgb(254, 242, 242);
                            stepBox.BorderCol = Color.FromArgb(254, 202, 202);
                            lblStep.BackColor = stepBox.FillColor;
                            lblStep.ForeColor = Color.FromArgb(185, 28, 28);
                            lblStep.Text = L.T("prg.sys_err_step");
                            stepBox.Invalidate();
                            lblFoot.Text = L.T("prg.sys_err_foot");
                            btnClose.Visible = true;
                        }));
                    }
                }) { IsBackground = true };
                bg.Start();
            };

            UiHelpers.DisableMnemonics(form);
            form.ShowDialog();
            return exitCode;
        }

        public static int RunStage1AndLaunch(string exeDir, string setupDir, Manifest manifest, SetupConfig cfg)
        {
            int exitCode = 0;
            bool allowClose = false;

            var form = new Form
            {
                Text = L.T("app.title"),
                ClientSize = new Size(540, 256),
                StartPosition = FormStartPosition.CenterScreen,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                TopMost = true,
                Font = new Font("Segoe UI", 9.5f),
                BackColor = Color.White,
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application
            };
            form.FormClosing += (s, e) =>
            {
                if (!allowClose && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            };

            // Hero Header
            var hero = new Panel { Dock = DockStyle.Top, Height = 72, BackColor = Color.White };
            var pic = new PictureBox
            {
                Size = new Size(38, 38),
                Location = new Point(22, 17),
                SizeMode = PictureBoxSizeMode.Normal,
                Image = UiHelpers.MakeHeroIcon("copy", "blue", 38)
            };
            var lblTitle = new Label
            {
                Text = L.T("prg.s1_title"),
                Font = new Font("Segoe UI", 12f, FontStyle.Bold),
                ForeColor = Color.FromArgb(15, 23, 42),
                Location = new Point(72, 14),
                Size = new Size(332, 24),
                AutoEllipsis = true
            };
            var lblSub = new Label
            {
                Text = L.T("prg.s1_sub"),
                Font = new Font("Segoe UI", 8.75f),
                ForeColor = Color.FromArgb(100, 116, 139),
                Location = new Point(73, 39),
                Size = new Size(332, 20),
                AutoEllipsis = true
            };
            var pillStatus = new PillBadge { Location = new Point(418, 25), Width = 100, Height = 22 };
            pillStatus.SetPill(L.IsEn ? "Copying" : "Đang chép", "blue", true);
            hero.Controls.AddRange(new Control[] { pic, lblTitle, lblSub, pillStatus });
            hero.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = Color.FromArgb(226, 232, 240) });

            // Progress Body
            var lblStep = new Label
            {
                Text = L.T("prg.s1_step_init"),
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                ForeColor = Color.FromArgb(51, 65, 85),
                Location = new Point(22, 88),
                Size = new Size(432, 20),
                AutoEllipsis = true
            };
            var lblPct = new Label
            {
                Text = "5%",
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                ForeColor = Color.FromArgb(37, 99, 235),
                Location = new Point(458, 88),
                Size = new Size(60, 20),
                TextAlign = ContentAlignment.MiddleRight
            };

            var barPanel = new RoundedProgressBar
            {
                Location = new Point(22, 114),
                Size = new Size(496, 10),
                Ratio = 0.05,
                BarColor = Color.FromArgb(37, 99, 235)
            };

            var bannerBox = new RoundedCard
            {
                Location = new Point(22, 138),
                Size = new Size(496, 40),
                Radius = 6,
                FillColor = Color.FromArgb(248, 250, 252),
                BorderCol = Color.FromArgb(226, 232, 240)
            };
            var lblBanner = new Label
            {
                Text = L.T("prg.s1_sub"),
                Font = new Font("Segoe UI", 8.75f),
                ForeColor = Color.FromArgb(100, 116, 139),
                BackColor = Color.FromArgb(248, 250, 252),
                Location = new Point(12, 2),
                Size = new Size(472, 36),
                TextAlign = ContentAlignment.MiddleLeft
            };
            bannerBox.Controls.Add(lblBanner);

            // Footer
            var footerPanel = new Panel { Dock = DockStyle.Bottom, Height = 54, BackColor = Color.FromArgb(248, 250, 252) };
            footerPanel.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Color.FromArgb(226, 232, 240) });
            var lblCountdown = new Label
            {
                Text = L.T("prg.s1_foot_init"),
                Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
                ForeColor = Color.FromArgb(100, 116, 139),
                Location = new Point(22, 18),
                Size = new Size(372, 18),
                AutoEllipsis = true
            };
            footerPanel.Controls.Add(lblCountdown);

            ModernButton btnClose = UiHelpers.MakeBtn(L.T("res.btn_close_now"), "green", 112, 32);
            btnClose.Location = new Point(406, 11);
            btnClose.Visible = false;
            btnClose.Click += (s, e) => { allowClose = true; form.Close(); };
            footerPanel.Controls.Add(btnClose);

            form.Controls.Add(lblStep);
            form.Controls.Add(lblPct);
            form.Controls.Add(barPanel);
            form.Controls.Add(bannerBox);
            form.Controls.Add(footerPanel);
            form.Controls.Add(hero);

            var countdownTimer = new System.Windows.Forms.Timer { Interval = 200 };
            string rootDrive = Path.GetPathRoot(exeDir);
            DateTime countdownEnd = DateTime.Now;

            countdownTimer.Tick += (s, e) =>
            {
                if (!Directory.Exists(rootDrive)) { countdownTimer.Stop(); allowClose = true; form.Close(); return; }
                double remMs = (countdownEnd - DateTime.Now).TotalMilliseconds;
                if (remMs <= 0) { countdownTimer.Stop(); allowClose = true; form.Close(); return; }
                barPanel.Ratio = remMs / 15000.0;
                lblCountdown.Text = L.F("prg.s1_countdown", (int)Math.Ceiling(remMs / 1000.0));
            };

            form.FormClosed += (s, e) => { try { countdownTimer.Stop(); countdownTimer.Dispose(); } catch { } };

            form.Shown += (s, e) =>
            {
                var bg = new Thread(() =>
                {
                    try
                    {
                        CopyService.CopySelectedToTemp(setupDir, manifest, cfg, (stepText, pct) =>
                        {
                            form.BeginInvoke((Action)(() =>
                            {
                                lblStep.Text = stepText;
                                barPanel.Ratio = pct;
                                lblPct.Text = string.Format("{0}%", (int)Math.Round(pct * 100));
                            }));
                        });

                        form.BeginInvoke((Action)(() =>
                        {
                            NativeMethods.MessageBeep(0x00000040);
                            allowClose = true;
                            pic.Image = UiHelpers.MakeHeroIcon("check", "green", 38);
                            lblTitle.Text = L.T("prg.s1_ok_title");
                            lblTitle.ForeColor = Color.FromArgb(4, 120, 87);
                            lblSub.Text = L.T("prg.s1_ok_sub");
                            pillStatus.SetPill(L.IsEn ? "Safe to Unplug" : "An toàn để rút", "green", true);
                            lblStep.Text = L.T("prg.s1_ok_step");
                            lblPct.Text = "100%";
                            lblPct.ForeColor = Color.FromArgb(5, 150, 105);
                            bannerBox.FillColor = Color.FromArgb(236, 253, 245);
                            bannerBox.BorderCol = Color.FromArgb(167, 243, 208);
                            lblBanner.BackColor = bannerBox.FillColor;
                            lblBanner.ForeColor = Color.FromArgb(4, 120, 87);
                            lblBanner.Font = new Font("Segoe UI", 8.75f, FontStyle.Bold);
                            lblBanner.Text = "✓ " + L.T("prg.s1_ok_sub");
                            bannerBox.Invalidate();
                            barPanel.BarColor = Color.FromArgb(5, 150, 105);
                            barPanel.Ratio = 1.0;
                            btnClose.Visible = true;
                            form.AcceptButton = btnClose;
                            countdownEnd = DateTime.Now.AddSeconds(15);
                            lblCountdown.Text = L.F("prg.s1_countdown", 15);
                            countdownTimer.Start();
                        }));
                    }
                    catch (Exception ex)
                    {
                        exitCode = 1;
                        try { if (File.Exists(ConfigService.ConfigPath)) File.Delete(ConfigService.ConfigPath); } catch { }
                        try { if (File.Exists(ConfigService.BackupConfigPath)) File.Delete(ConfigService.BackupConfigPath); } catch { }
                        form.BeginInvoke((Action)(() =>
                        {
                            allowClose = true;
                            pic.Image = UiHelpers.MakeHeroIcon("err", "red", 38);
                            lblTitle.Text = L.T("prg.s1_err_title");
                            lblTitle.ForeColor = Color.FromArgb(185, 28, 28);
                            lblSub.Text = ex.Message;
                            pillStatus.SetPill(L.IsEn ? "Error" : "Lỗi", "red", true);
                            lblPct.Text = "!";
                            lblPct.ForeColor = Color.FromArgb(220, 38, 38);
                            bannerBox.FillColor = Color.FromArgb(254, 242, 242);
                            bannerBox.BorderCol = Color.FromArgb(254, 202, 202);
                            lblBanner.BackColor = bannerBox.FillColor;
                            lblBanner.ForeColor = Color.FromArgb(185, 28, 28);
                            lblBanner.Font = new Font("Segoe UI", 8.75f, FontStyle.Bold);
                            lblBanner.Text = L.T("prg.s1_err_step");
                            bannerBox.Invalidate();
                            barPanel.BarColor = Color.FromArgb(220, 38, 38);
                            barPanel.Ratio = 1.0;
                            lblCountdown.Text = L.T("prg.s1_err_foot");
                            btnClose.Text = L.T("prg.close");
                            btnClose.SetKind("danger");
                            btnClose.Visible = true;
                        }));
                    }
                }) { IsBackground = true };
                bg.Start();
            };

            UiHelpers.DisableMnemonics(form);
            form.ShowDialog();
            return exitCode;
        }
    }
}
