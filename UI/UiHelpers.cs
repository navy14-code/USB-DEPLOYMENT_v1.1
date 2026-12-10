using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Text;
using System.Windows.Forms;
using USBDeploy.Models;
using USBDeploy.Services;

namespace USBDeploy.UI
{
    public static class UiHelpers
    {
        public static Image MakeStatusCircleIcon(string kind)
        {
            var bmp = new Bitmap(56, 56);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Color bg = kind == "ok" ? Color.FromArgb(22, 163, 74)
                         : (kind == "err" ? Color.FromArgb(220, 38, 38) : Color.FromArgb(37, 99, 235));
                using (var br = new SolidBrush(bg))
                {
                    g.FillEllipse(br, 2, 2, 52, 52);
                }
                using (var pen = new Pen(Color.White, 4.2f))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    if (kind == "ok")
                    {
                        g.DrawLines(pen, new[] { new Point(16, 29), new Point(25, 38), new Point(40, 19) });
                    }
                    else if (kind == "err")
                    {
                        g.DrawLine(pen, 18, 18, 38, 38);
                        g.DrawLine(pen, 38, 18, 18, 38);
                    }
                    else
                    {
                        g.DrawLine(pen, 28, 14, 28, 33);
                        g.DrawLine(pen, 19, 25, 28, 34);
                        g.DrawLine(pen, 37, 25, 28, 34);
                        g.DrawLine(pen, 17, 40, 39, 40);
                    }
                }
            }
            return bmp;
        }

        public static Image MakeBadgeIcon(string badgeText, Color bgColor)
        {
            var bmp = new Bitmap(24, 24);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                using (var br = new SolidBrush(bgColor))
                {
                    g.FillEllipse(br, 1, 1, 22, 22);
                }
                float fontSize = badgeText.Length >= 3 ? 6.2f : (badgeText.Length == 2 ? 7.5f : 9.5f);
                using (var fnt = new Font("Segoe UI", fontSize, FontStyle.Bold))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString(badgeText, fnt, Brushes.White, new RectangleF(1, 1, 22, 22), sf);
                }
            }
            return bmp;
        }

        public static Image ResolveItemIcon(AppItem item, string setupDir, string relOverride)
        {
            try
            {
                string targetRel = relOverride;
                if (string.IsNullOrEmpty(targetRel))
                {
                    if (item.variants != null && item.variants.Count > 0) targetRel = item.variants[0].file;
                    else if (!string.IsNullOrEmpty(item.installer)) targetRel = item.installer;
                    else if (!string.IsNullOrEmpty(item.offlineInstaller)) targetRel = item.offlineInstaller;
                    else if (!string.IsNullOrEmpty(item.onlineInstaller)) targetRel = item.onlineInstaller;
                }

                if (!string.IsNullOrEmpty(targetRel) &&
                    (item.type == "exe" || item.type == "chrome" || item.type == "office" || item.type == "unikey" || item.type == "auto_exe"))
                {
                    string found = ConfigService.FindFileInDir(setupDir, targetRel);
                    if (found == null && item.type == "chrome" && !string.IsNullOrEmpty(item.onlineInstaller))
                        found = ConfigService.FindFileInDir(setupDir, item.onlineInstaller);
                    if (found != null)
                    {
                        using (var ico = Icon.ExtractAssociatedIcon(found))
                        {
                            if (ico != null) return ico.ToBitmap();
                        }
                    }
                }

                if (item.type == "fonts") return MakeBadgeIcon("Aa", Color.FromArgb(79, 70, 229));
                if (item.type == "msi") return MakeBadgeIcon("MSI", Color.FromArgb(13, 148, 136));
                if (item.id == "RUN_SYSPREP") return MakeBadgeIcon("OS", Color.FromArgb(37, 99, 235));
                if (item.id == "RUN_PRINTER") return MakePrinterBadgeIcon(Color.FromArgb(37, 99, 235), 24);
                if (item.id == "PURGE_OFFICE_OEM") return MakeBadgeIcon("!", Color.FromArgb(217, 119, 6));
                if (item.id == "SYSTEM_TWEAKS") return MakeBadgeIcon("PC", Color.FromArgb(71, 85, 105));
            }
            catch { }
            return MakeBadgeIcon("APP", Color.FromArgb(100, 116, 139));
        }

        public static string NormalizeSearch(string input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            string decomposed = input.Replace('đ', 'd').Replace('Đ', 'D').Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(decomposed.Length);
            foreach (char ch in decomposed)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                    sb.Append(ch);
            }
            return sb.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
        }

        private static void DrawPrinterVector(Graphics g, float ox, float oy, float s, Color strokeColor, Color fillColor, Color paperFill)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float u = s / 16f;

            // Top paper tray sheet
            using (var pen = new Pen(strokeColor, Math.Max(1.1f, 1.3f * u)))
            using (var brPaper = new SolidBrush(paperFill))
            using (var brBody = new SolidBrush(fillColor))
            {
                var topPaper = new RectangleF(ox + 4f * u, oy + 1.5f * u, 8f * u, 4f * u);
                g.FillRectangle(brPaper, topPaper);
                g.DrawRectangle(pen, topPaper.X, topPaper.Y, topPaper.Width, topPaper.Height);

                // Main printer chassis
                var bodyRect = new RectangleF(ox + 1.5f * u, oy + 5.2f * u, 13f * u, 6.3f * u);
                g.FillRectangle(brBody, bodyRect);
                g.DrawRectangle(pen, bodyRect.X, bodyRect.Y, bodyRect.Width, bodyRect.Height);

                // Status indicator dot on upper-right body
                using (var brDot = new SolidBrush(paperFill == strokeColor ? Color.White : strokeColor))
                    g.FillEllipse(brDot, ox + 11.8f * u, oy + 6.8f * u, 1.8f * u, 1.8f * u);

                // Bottom output sheet
                var outPaper = new RectangleF(ox + 4f * u, oy + 9.5f * u, 8f * u, 5f * u);
                g.FillRectangle(brPaper, outPaper);
                g.DrawRectangle(pen, outPaper.X, outPaper.Y, outPaper.Width, outPaper.Height);

                // Two text lines on printed output
                using (var thinPen = new Pen(strokeColor, Math.Max(1f, 1f * u)))
                {
                    g.DrawLine(thinPen, ox + 5.5f * u, oy + 11.3f * u, ox + 10.5f * u, oy + 11.3f * u);
                    g.DrawLine(thinPen, ox + 5.5f * u, oy + 13.0f * u, ox + 9.2f * u, oy + 13.0f * u);
                }
            }
        }

        public static Image MakePrinterGlyph(Color iconColor, int size = 16)
        {
            var bmp = new Bitmap(size, size);
            using (var g = Graphics.FromImage(bmp))
            {
                DrawPrinterVector(g, 0f, 0f, size, iconColor, Color.FromArgb(219, 234, 254), Color.White);
            }
            return bmp;
        }

        public static Image MakePrinterBadgeIcon(Color bgColor, int size = 36)
        {
            var bmp = new Bitmap(size, size);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var br = new SolidBrush(bgColor))
                    g.FillEllipse(br, 1, 1, size - 2, size - 2);

                float pad = size * 0.21f;
                DrawPrinterVector(g, pad, pad, size - pad * 2f, bgColor, Color.White, Color.White);
            }
            return bmp;
        }

        public static Panel CreateLangSwitcher(Point location, Action onChanged, out Action syncUi)
        {
            var wrap = new Panel
            {
                Location = location,
                Size = new Size(70, 30),
                BackColor = Color.FromArgb(203, 213, 225)
            };

            var btnVi = new Button
            {
                Text = "VI",
                Location = new Point(1, 1),
                Size = new Size(34, 28),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                TabStop = false
            };
            btnVi.FlatAppearance.BorderSize = 0;

            var btnEn = new Button
            {
                Text = "EN",
                Location = new Point(35, 1),
                Size = new Size(34, 28),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                TabStop = false
            };
            btnEn.FlatAppearance.BorderSize = 0;

            Action updateVisual = () =>
            {
                bool isEn = L.IsEn;
                btnVi.BackColor = !isEn ? Color.FromArgb(37, 99, 235) : Color.FromArgb(248, 250, 252);
                btnVi.ForeColor = !isEn ? Color.White : Color.FromArgb(71, 85, 105);
                btnVi.Font = new Font("Segoe UI", 8.5f, !isEn ? FontStyle.Bold : FontStyle.Regular);
                btnVi.FlatAppearance.MouseOverBackColor = !isEn ? Color.FromArgb(29, 78, 216) : Color.FromArgb(226, 232, 240);

                btnEn.BackColor = isEn ? Color.FromArgb(37, 99, 235) : Color.FromArgb(248, 250, 252);
                btnEn.ForeColor = isEn ? Color.White : Color.FromArgb(71, 85, 105);
                btnEn.Font = new Font("Segoe UI", 8.5f, isEn ? FontStyle.Bold : FontStyle.Regular);
                btnEn.FlatAppearance.MouseOverBackColor = isEn ? Color.FromArgb(29, 78, 216) : Color.FromArgb(226, 232, 240);
            };

            btnVi.Click += (s, e) =>
            {
                if (!L.IsEn) return;
                L.SetLanguage("vi", true);
                updateVisual();
                if (onChanged != null) onChanged();
            };

            btnEn.Click += (s, e) =>
            {
                if (L.IsEn) return;
                L.SetLanguage("en", true);
                updateVisual();
                if (onChanged != null) onChanged();
            };

            wrap.Controls.Add(btnVi);
            wrap.Controls.Add(btnEn);
            updateVisual();
            syncUi = updateVisual;
            return wrap;
        }

        public static void DisableMnemonics(Control root)
        {
            if (root == null) return;
            var lbl = root as Label;
            if (lbl != null) lbl.UseMnemonic = false;
            var btn = root as ButtonBase;
            if (btn != null) btn.UseMnemonic = false;
            foreach (Control child in root.Controls)
                DisableMnemonics(child);
        }
    }
}
