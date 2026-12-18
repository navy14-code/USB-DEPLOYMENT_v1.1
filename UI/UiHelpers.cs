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
    public class ModernButton : Button
    {
        public int Radius = 6;
        public Color FillColor = Color.White;
        public Color HoverFillColor = Color.FromArgb(241, 245, 249);
        public Color PressFillColor = Color.FromArgb(226, 232, 240);
        public Color BorderCol = Color.FromArgb(203, 213, 225);
        public Color HoverBorderCol = Color.FromArgb(148, 163, 184);
        public Color TextCol = Color.FromArgb(51, 65, 85);
        public float BorderThickness = 1f;

        private bool _hover;
        private bool _down;

        public ModernButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw |
                     ControlStyles.OptimizedDoubleBuffer, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            UseMnemonic = false;
            Font = new Font("Segoe UI", 9f, FontStyle.Bold);
        }

        public void SetKind(string kind)
        {
            BorderThickness = 1f;
            if (kind == "primary")
            {
                FillColor = Color.FromArgb(37, 99, 235);
                HoverFillColor = Color.FromArgb(29, 78, 216);
                PressFillColor = Color.FromArgb(30, 64, 175);
                BorderCol = FillColor;
                HoverBorderCol = HoverFillColor;
                TextCol = Color.White;
                Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            }
            else if (kind == "green")
            {
                FillColor = Color.FromArgb(5, 150, 105);
                HoverFillColor = Color.FromArgb(4, 120, 87);
                PressFillColor = Color.FromArgb(6, 95, 70);
                BorderCol = FillColor;
                HoverBorderCol = HoverFillColor;
                TextCol = Color.White;
                Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            }
            else if (kind == "amber")
            {
                FillColor = Color.FromArgb(217, 119, 6);
                HoverFillColor = Color.FromArgb(180, 83, 9);
                PressFillColor = Color.FromArgb(146, 64, 14);
                BorderCol = FillColor;
                HoverBorderCol = HoverFillColor;
                TextCol = Color.White;
                Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            }
            else if (kind == "danger")
            {
                FillColor = Color.FromArgb(220, 38, 38);
                HoverFillColor = Color.FromArgb(185, 28, 28);
                PressFillColor = Color.FromArgb(153, 27, 27);
                BorderCol = FillColor;
                HoverBorderCol = HoverFillColor;
                TextCol = Color.White;
                Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            }
            else if (kind == "icon")
            {
                FillColor = Color.FromArgb(239, 246, 255);
                HoverFillColor = Color.FromArgb(219, 234, 254);
                PressFillColor = Color.FromArgb(191, 219, 254);
                BorderCol = Color.FromArgb(147, 197, 253);
                HoverBorderCol = Color.FromArgb(96, 165, 250);
                TextCol = Color.FromArgb(29, 78, 216);
            }
            else if (kind == "tab_active")
            {
                FillColor = Color.FromArgb(239, 246, 255);
                HoverFillColor = Color.FromArgb(239, 246, 255);
                PressFillColor = Color.FromArgb(219, 234, 254);
                BorderCol = Color.FromArgb(37, 99, 235);
                HoverBorderCol = Color.FromArgb(37, 99, 235);
                TextCol = Color.FromArgb(29, 78, 216);
                BorderThickness = 1.4f;
                Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            }
            else if (kind == "tab_inactive")
            {
                FillColor = Color.White;
                HoverFillColor = Color.FromArgb(241, 245, 249);
                PressFillColor = Color.FromArgb(226, 232, 240);
                BorderCol = Color.FromArgb(203, 213, 225);
                HoverBorderCol = Color.FromArgb(148, 163, 184);
                TextCol = Color.FromArgb(71, 85, 105);
                Font = new Font("Segoe UI", 9f, FontStyle.Regular);
            }
            else if (kind == "subtle")
            {
                FillColor = Color.FromArgb(248, 250, 252);
                HoverFillColor = Color.FromArgb(241, 245, 249);
                PressFillColor = Color.FromArgb(226, 232, 240);
                BorderCol = Color.FromArgb(203, 213, 225);
                HoverBorderCol = Color.FromArgb(148, 163, 184);
                TextCol = Color.FromArgb(51, 65, 85);
                Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
            }
            else // "outline"
            {
                FillColor = Color.White;
                HoverFillColor = Color.FromArgb(241, 245, 249);
                PressFillColor = Color.FromArgb(226, 232, 240);
                BorderCol = Color.FromArgb(203, 213, 225);
                HoverBorderCol = Color.FromArgb(148, 163, 184);
                TextCol = Color.FromArgb(51, 65, 85);
                Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            }
            ForeColor = TextCol;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs mevent) { _down = true; Invalidate(); base.OnMouseDown(mevent); }
        protected override void OnMouseUp(MouseEventArgs mevent) { _down = false; Invalidate(); base.OnMouseUp(mevent); }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            Color parentBg = (Parent != null) ? Parent.BackColor : Color.White;
            using (var clearBr = new SolidBrush(parentBg))
                g.FillRectangle(clearBr, ClientRectangle);

            Color fill = !Enabled ? Color.FromArgb(226, 232, 240)
                       : (_down ? PressFillColor : (_hover ? HoverFillColor : FillColor));
            Color border = !Enabled ? Color.FromArgb(203, 213, 225)
                         : (_hover ? HoverBorderCol : BorderCol);
            Color fg = !Enabled ? Color.FromArgb(148, 163, 184) : TextCol;

            float inset = BorderThickness > 1f ? 0.8f : 0.5f;
            using (GraphicsPath gp = UiHelpers.RoundedRect(inset, inset, Width - 1f - inset, Height - 1f - inset, Radius))
            {
                using (var br = new SolidBrush(fill))
                    g.FillPath(br, gp);
                if (BorderThickness > 0.05f)
                {
                    using (var pen = new Pen(border, BorderThickness))
                        g.DrawPath(pen, gp);
                }
            }

            string txt = Text ?? "";
            if (Image != null && string.IsNullOrEmpty(txt))
            {
                int ix = (Width - Image.Width) / 2;
                int iy = (Height - Image.Height) / 2;
                g.DrawImage(Image, ix, iy, Image.Width, Image.Height);
            }
            else if (Image != null)
            {
                Size tSz = TextRenderer.MeasureText(txt, Font);
                int totalW = Image.Width + 6 + tSz.Width;
                int startX = Math.Max(6, (Width - totalW) / 2);
                g.DrawImage(Image, startX, (Height - Image.Height) / 2, Image.Width, Image.Height);
                TextRenderer.DrawText(g, txt, Font,
                    new Rectangle(startX + Image.Width + 4, 0, Width - startX - Image.Width - 6, Height),
                    fg, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
            else if (!string.IsNullOrEmpty(txt))
            {
                TextRenderer.DrawText(g, txt, Font, new Rectangle(2, 0, Width - 4, Height),
                    fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
        }
    }

    public class RoundedCard : Panel
    {
        public int Radius = 7;
        public Color FillColor = Color.White;
        public Color BorderCol = Color.FromArgb(226, 232, 240);
        public float BorderThickness = 1f;
        public int TopAccentHeight = 0;
        public Color TopAccentColor = Color.Transparent;

        public RoundedCard()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw |
                     ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = Color.White;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color parentBg = (Parent != null) ? Parent.BackColor : Color.FromArgb(241, 245, 249);
            using (var clearBr = new SolidBrush(parentBg))
                g.FillRectangle(clearBr, ClientRectangle);

            using (GraphicsPath gp = UiHelpers.RoundedRect(0.5f, 0.5f, Width - 1.5f, Height - 1.5f, Radius))
            {
                using (var br = new SolidBrush(FillColor))
                    g.FillPath(br, gp);

                if (TopAccentHeight > 0 && TopAccentColor != Color.Transparent)
                {
                    Region prevClip = g.Clip;
                    g.SetClip(gp);
                    using (var accBr = new SolidBrush(TopAccentColor))
                        g.FillRectangle(accBr, 0, 0, Width, TopAccentHeight + 1);
                    g.Clip = prevClip;
                }

                if (BorderThickness > 0f)
                {
                    using (var pen = new Pen(BorderCol, BorderThickness))
                        g.DrawPath(pen, gp);
                }
            }
            base.OnPaint(e);
        }
    }

    public class PillBadge : Label
    {
        private string _theme = "slate";
        public int MinPillWidth = 0;

        public PillBadge()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw |
                     ControlStyles.OptimizedDoubleBuffer, true);
            AutoSize = false;
            UseMnemonic = false;
            Height = 22;
            Width = 76;
            Font = new Font("Segoe UI", 8f, FontStyle.Bold);
        }

        public void SetPill(string text, string theme, bool autoResizeRightAnchored = false)
        {
            int rightEdge = Right;
            Text = text ?? "";
            _theme = string.IsNullOrEmpty(theme) ? "slate" : theme;
            Size sz = TextRenderer.MeasureText(Text, Font);
            int newW = Math.Max(MinPillWidth, sz.Width + 16);
            Width = newW;
            if (autoResizeRightAnchored)
                Left = rightEdge - newW;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            Color parentBg = (Parent != null) ? Parent.BackColor : Color.White;
            var rcCard = Parent as RoundedCard;
            if (rcCard != null) parentBg = rcCard.FillColor;
            using (var clearBr = new SolidBrush(parentBg))
                g.FillRectangle(clearBr, ClientRectangle);

            UiHelpers.DrawPill(g, new Rectangle(0, 0, Width, Height), Text, _theme, Font);
        }
    }

    public class ModernCheck : CheckBox
    {
        private bool _hover;

        public ModernCheck()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw |
                     ControlStyles.OptimizedDoubleBuffer, true);
            AutoSize = false;
            Size = new Size(18, 18);
            Cursor = Cursors.Hand;
            UseMnemonic = false;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color parentBg = (Parent != null) ? Parent.BackColor : Color.White;
            var rcCard = Parent as RoundedCard;
            if (rcCard != null) parentBg = rcCard.FillColor;
            using (var clearBr = new SolidBrush(parentBg))
                g.FillRectangle(clearBr, ClientRectangle);

            using (GraphicsPath gp = UiHelpers.RoundedRect(1f, 1f, Width - 2.5f, Height - 2.5f, 4.5f))
            {
                if (Checked)
                {
                    Color fill = _hover ? Color.FromArgb(29, 78, 216) : Color.FromArgb(37, 99, 235);
                    using (var br = new SolidBrush(fill))
                        g.FillPath(br, gp);
                    using (var pen = new Pen(Color.White, 2f))
                    {
                        pen.StartCap = LineCap.Round;
                        pen.EndCap = LineCap.Round;
                        pen.LineJoin = LineJoin.Round;
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(4.8f, 9.2f),
                            new PointF(7.8f, 12.2f),
                            new PointF(13.2f, 6.2f)
                        });
                    }
                }
                else
                {
                    using (var br = new SolidBrush(Color.White))
                        g.FillPath(br, gp);
                    Color bCol = _hover ? Color.FromArgb(59, 130, 246) : Color.FromArgb(148, 163, 184);
                    using (var pen = new Pen(bCol, 1.3f))
                        g.DrawPath(pen, gp);
                }
            }
        }
    }

    public class RoundedProgressBar : Control
    {
        private double _ratio = 0.0;
        private Color _barColor = Color.FromArgb(37, 99, 235);

        public double Ratio
        {
            get { return _ratio; }
            set { _ratio = Math.Max(0.0, Math.Min(1.0, value)); Invalidate(); }
        }

        public Color BarColor
        {
            get { return _barColor; }
            set { _barColor = value; Invalidate(); }
        }

        public RoundedProgressBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw |
                     ControlStyles.OptimizedDoubleBuffer, true);
            Height = 10;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color parentBg = (Parent != null) ? Parent.BackColor : Color.White;
            var rcCard = Parent as RoundedCard;
            if (rcCard != null) parentBg = rcCard.FillColor;
            using (var clearBr = new SolidBrush(parentBg))
                g.FillRectangle(clearBr, ClientRectangle);

            float r = (Height - 1f) / 2f;
            using (GraphicsPath trackGp = UiHelpers.RoundedRect(0.5f, 0.5f, Width - 1.5f, Height - 1.5f, r))
            using (var trackBr = new SolidBrush(Color.FromArgb(226, 232, 240)))
            {
                g.FillPath(trackBr, trackGp);

                float fillW = (float)((Width - 1.5f) * _ratio);
                if (fillW > 2f)
                {
                    Region prevClip = g.Clip;
                    g.SetClip(trackGp);
                    using (GraphicsPath fillGp = UiHelpers.RoundedRect(0.5f, 0.5f, Math.Max(Height - 1.5f, fillW), Height - 1.5f, r))
                    using (var fillBr = new SolidBrush(_barColor))
                    {
                        g.FillPath(fillBr, fillGp);
                    }
                    g.Clip = prevClip;
                }
            }
        }
    }

    public static class UiHelpers
    {
        public static ModernButton MakeBtn(string text, string kind, int width, int height)
        {
            var b = new ModernButton
            {
                Text = text ?? "",
                Size = new Size(width, height)
            };
            b.SetKind(kind);
            return b;
        }

        public static void GetThemeColors(string theme, out Color bg, out Color border, out Color fg)
        {
            if (theme == "green" || theme == "ok")
            {
                bg = Color.FromArgb(236, 253, 245);
                border = Color.FromArgb(167, 243, 208);
                fg = Color.FromArgb(4, 120, 87);
            }
            else if (theme == "blue")
            {
                bg = Color.FromArgb(239, 246, 255);
                border = Color.FromArgb(191, 219, 254);
                fg = Color.FromArgb(29, 78, 216);
            }
            else if (theme == "amber" || theme == "warn")
            {
                bg = Color.FromArgb(255, 251, 235);
                border = Color.FromArgb(253, 230, 138);
                fg = Color.FromArgb(180, 83, 9);
            }
            else if (theme == "red" || theme == "err")
            {
                bg = Color.FromArgb(254, 242, 242);
                border = Color.FromArgb(254, 202, 202);
                fg = Color.FromArgb(185, 28, 28);
            }
            else
            {
                bg = Color.FromArgb(241, 245, 249);
                border = Color.FromArgb(203, 213, 225);
                fg = Color.FromArgb(71, 85, 105);
            }
        }

        public static void DrawPill(Graphics g, Rectangle rect, string text, string theme, Font font)
        {
            Color bg, border, fg;
            GetThemeColors(theme, out bg, out border, out fg);
            float r = Math.Max(3f, (rect.Height - 1.5f) / 2f);
            using (GraphicsPath gp = RoundedRect(rect.X + 0.5f, rect.Y + 0.5f, rect.Width - 1.5f, rect.Height - 1.5f, r))
            {
                using (var br = new SolidBrush(bg))
                    g.FillPath(br, gp);
                using (var pen = new Pen(border, 1f))
                    g.DrawPath(pen, gp);
            }
            if (!string.IsNullOrEmpty(text))
            {
                TextRenderer.DrawText(g, text, font, rect, fg,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
        }

        public static Image MakeHeroIcon(string glyph, string theme, int size = 38)
        {
            Color bg, border, fg;
            GetThemeColors(theme, out bg, out border, out fg);
            if (theme == "blue") fg = Color.FromArgb(37, 99, 235);
            if (theme == "green" || theme == "ok") fg = Color.FromArgb(5, 150, 105);
            if (theme == "amber" || theme == "warn") fg = Color.FromArgb(217, 119, 6);
            if (theme == "red" || theme == "err") fg = Color.FromArgb(220, 38, 38);

            var bmp = new Bitmap(size, size);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float s = size / 38f;
                using (GraphicsPath gp = RoundedRect(0.5f, 0.5f, size - 1.5f, size - 1.5f, 9f * s))
                {
                    using (var br = new SolidBrush(bg)) g.FillPath(br, gp);
                    using (var pen = new Pen(border, 1.1f)) g.DrawPath(pen, gp);
                }

                if (glyph == "printer")
                {
                    float pad = 9.5f * s;
                    DrawPrinterVector(g, pad, pad, size - pad * 2f, fg, Color.White, Color.White);
                }
                else if (glyph == "shield")
                {
                    using (var pen = new Pen(fg, 1.8f * s))
                    {
                        pen.StartCap = LineCap.Round;
                        pen.EndCap = LineCap.Round;
                        pen.LineJoin = LineJoin.Round;
                        using (var sp = new GraphicsPath())
                        {
                            sp.AddLines(new PointF[]
                            {
                                new PointF(19f * s, 8.5f * s),
                                new PointF(27.5f * s, 11.8f * s),
                                new PointF(27.5f * s, 19.2f * s)
                            });
                            sp.AddCurve(new PointF[] { new PointF(27.5f * s, 19.2f * s), new PointF(24.5f * s, 25.5f * s), new PointF(19f * s, 29.5f * s) }, 0.35f);
                            sp.AddCurve(new PointF[] { new PointF(19f * s, 29.5f * s), new PointF(13.5f * s, 25.5f * s), new PointF(10.5f * s, 19.2f * s) }, 0.35f);
                            sp.AddLines(new PointF[]
                            {
                                new PointF(10.5f * s, 19.2f * s),
                                new PointF(10.5f * s, 11.8f * s),
                                new PointF(19f * s, 8.5f * s)
                            });
                            sp.CloseFigure();
                            g.DrawPath(pen, sp);
                        }
                        g.DrawRectangle(pen, 15.6f * s, 18.2f * s, 6.8f * s, 5.2f * s);
                        g.DrawArc(pen, 16.8f * s, 14.5f * s, 4.4f * s, 5.2f * s, 180, 180);
                    }
                }
                else if (glyph == "grid")
                {
                    using (var pen = new Pen(fg, 1.85f * s))
                    {
                        pen.LineJoin = LineJoin.Round;
                        using (GraphicsPath outer = RoundedRect(10.5f * s, 10.5f * s, 17f * s, 17f * s, 3.2f * s))
                            g.DrawPath(pen, outer);
                        using (GraphicsPath inner = RoundedRect(15.2f * s, 15.2f * s, 7.6f * s, 7.6f * s, 1.4f * s))
                            g.DrawPath(pen, inner);
                    }
                }
                else if (glyph == "check" || glyph == "ok")
                {
                    using (var pen = new Pen(fg, 2.4f * s))
                    {
                        pen.StartCap = LineCap.Round;
                        pen.EndCap = LineCap.Round;
                        pen.LineJoin = LineJoin.Round;
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(12f * s, 19.5f * s),
                            new PointF(17f * s, 24.5f * s),
                            new PointF(26.5f * s, 13.8f * s)
                        });
                    }
                }
                else if (glyph == "warn")
                {
                    using (var pen = new Pen(fg, 2.2f * s))
                    {
                        pen.StartCap = LineCap.Round;
                        pen.EndCap = LineCap.Round;
                        g.DrawLine(pen, 19f * s, 12f * s, 19f * s, 21f * s);
                    }
                    using (var br = new SolidBrush(fg))
                        g.FillEllipse(br, 17.6f * s, 24.2f * s, 2.8f * s, 2.8f * s);
                }
                else if (glyph == "err")
                {
                    using (var pen = new Pen(fg, 2.3f * s))
                    {
                        pen.StartCap = LineCap.Round;
                        pen.EndCap = LineCap.Round;
                        g.DrawLine(pen, 13.5f * s, 13.5f * s, 24.5f * s, 24.5f * s);
                        g.DrawLine(pen, 24.5f * s, 13.5f * s, 13.5f * s, 24.5f * s);
                    }
                }
                else // "copy" / download tray
                {
                    using (var pen = new Pen(fg, 2.0f * s))
                    {
                        pen.StartCap = LineCap.Round;
                        pen.EndCap = LineCap.Round;
                        pen.LineJoin = LineJoin.Round;
                        g.DrawLine(pen, 19f * s, 10.5f * s, 19f * s, 22f * s);
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(14.2f * s, 17.8f * s),
                            new PointF(19f * s, 22.5f * s),
                            new PointF(23.8f * s, 17.8f * s)
                        });
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(11.5f * s, 23.5f * s),
                            new PointF(11.5f * s, 26.8f * s),
                            new PointF(26.5f * s, 26.8f * s),
                            new PointF(26.5f * s, 23.5f * s)
                        });
                    }
                }
            }
            return bmp;
        }

        public static Image MakeStatusCircleIcon(string kind)
        {
            if (kind == "ok") return MakeHeroIcon("check", "green", 40);
            if (kind == "err") return MakeHeroIcon("err", "red", 40);
            if (kind == "warn") return MakeHeroIcon("warn", "amber", 40);
            return MakeHeroIcon("copy", "blue", 40);
        }

        public static Image MakeBadgeIcon(string badgeText, Color bgColor, int size = 28)
        {
            var bmp = new Bitmap(size, size);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                using (GraphicsPath gp = RoundedRect(0.5f, 0.5f, size - 1.5f, size - 1.5f, 6.5f))
                using (var br = new SolidBrush(bgColor))
                {
                    g.FillPath(br, gp);
                }
                float fontSize = badgeText.Length >= 3 ? 7.0f : (badgeText.Length == 2 ? 8.5f : 10f);
                using (var fnt = new Font("Segoe UI", fontSize, FontStyle.Bold))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString(badgeText, fnt, Brushes.White, new RectangleF(0.5f, 0.5f, size - 1f, size - 1f), sf);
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
                            if (ico != null)
                            {
                                var tile = new Bitmap(28, 28);
                                using (var g = Graphics.FromImage(tile))
                                {
                                    g.SmoothingMode = SmoothingMode.AntiAlias;
                                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                    using (GraphicsPath gp = RoundedRect(0.5f, 0.5f, 26.5f, 26.5f, 6.5f))
                                    {
                                        using (var br = new SolidBrush(Color.FromArgb(241, 245, 249)))
                                            g.FillPath(br, gp);
                                        using (var pen = new Pen(Color.FromArgb(226, 232, 240), 1f))
                                            g.DrawPath(pen, gp);
                                    }
                                    using (var raw = ico.ToBitmap())
                                        g.DrawImage(raw, 4, 4, 20, 20);
                                }
                                return tile;
                            }
                        }
                    }
                }

                if (item.type == "office") return MakeBadgeIcon("Of", Color.FromArgb(234, 88, 12));
                if (item.type == "chrome") return MakeBadgeIcon("Ch", Color.FromArgb(37, 99, 235));
                if (item.type == "unikey") return MakeBadgeIcon("Uk", Color.FromArgb(5, 150, 105));
                if (item.type == "fonts") return MakeBadgeIcon("Aa", Color.FromArgb(79, 70, 229));
                if (item.type == "msi") return MakeBadgeIcon("MSI", Color.FromArgb(13, 148, 136));
                if (item.id == "RUN_SYSPREP") return MakeBadgeIcon("OS", Color.FromArgb(15, 23, 42));
                if (item.id == "RUN_PRINTER") return MakePrinterBadgeIcon(Color.FromArgb(2, 132, 199), 28);
                if (item.id == "PURGE_OFFICE_OEM") return MakeBadgeIcon("!", Color.FromArgb(217, 119, 6));
                if (item.id == "SYSTEM_TWEAKS") return MakeBadgeIcon("PC", Color.FromArgb(71, 85, 105));
            }
            catch { }
            return MakeBadgeIcon("App", Color.FromArgb(100, 116, 139));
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

            using (var pen = new Pen(strokeColor, Math.Max(1.1f, 1.3f * u)))
            using (var brPaper = new SolidBrush(paperFill))
            using (var brBody = new SolidBrush(fillColor))
            {
                var topPaper = new RectangleF(ox + 4f * u, oy + 1.5f * u, 8f * u, 4f * u);
                g.FillRectangle(brPaper, topPaper);
                g.DrawRectangle(pen, topPaper.X, topPaper.Y, topPaper.Width, topPaper.Height);

                var bodyRect = new RectangleF(ox + 1.5f * u, oy + 5.2f * u, 13f * u, 6.3f * u);
                g.FillRectangle(brBody, bodyRect);
                g.DrawRectangle(pen, bodyRect.X, bodyRect.Y, bodyRect.Width, bodyRect.Height);

                using (var brDot = new SolidBrush(paperFill == strokeColor ? Color.White : strokeColor))
                    g.FillEllipse(brDot, ox + 11.8f * u, oy + 6.8f * u, 1.8f * u, 1.8f * u);

                var outPaper = new RectangleF(ox + 4f * u, oy + 9.5f * u, 8f * u, 5f * u);
                g.FillRectangle(brPaper, outPaper);
                g.DrawRectangle(pen, outPaper.X, outPaper.Y, outPaper.Width, outPaper.Height);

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
                using (GraphicsPath gp = RoundedRect(0.5f, 0.5f, size - 1.5f, size - 1.5f, size >= 34 ? 8.5f : 6.5f))
                using (var br = new SolidBrush(bgColor))
                    g.FillPath(br, gp);

                float pad = size * 0.21f;
                DrawPrinterVector(g, pad, pad, size - pad * 2f, bgColor, Color.White, Color.White);
            }
            return bmp;
        }

        public static Panel CreateLangSwitcher(Point location, Action onChanged, out Action syncUi)
        {
            var wrap = new RoundedCard
            {
                Location = location,
                Size = new Size(80, 32),
                Radius = 6,
                FillColor = Color.FromArgb(241, 245, 249),
                BorderCol = Color.FromArgb(203, 213, 225)
            };

            var btnVi = new ModernButton
            {
                Text = "VI",
                Location = new Point(3, 3),
                Size = new Size(36, 26),
                Radius = 4,
                TabStop = false
            };

            var btnEn = new ModernButton
            {
                Text = "EN",
                Location = new Point(41, 3),
                Size = new Size(36, 26),
                Radius = 4,
                TabStop = false
            };

            Action updateVisual = () =>
            {
                bool isEn = L.IsEn;
                if (!isEn)
                {
                    btnVi.SetKind("primary");
                    btnEn.FillColor = Color.FromArgb(241, 245, 249);
                    btnEn.HoverFillColor = Color.FromArgb(226, 232, 240);
                    btnEn.PressFillColor = Color.FromArgb(203, 213, 225);
                    btnEn.BorderCol = Color.FromArgb(241, 245, 249);
                    btnEn.HoverBorderCol = Color.FromArgb(226, 232, 240);
                    btnEn.BorderThickness = 0f;
                    btnEn.TextCol = Color.FromArgb(100, 116, 139);
                    btnEn.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
                    btnEn.Invalidate();
                }
                else
                {
                    btnEn.SetKind("primary");
                    btnVi.FillColor = Color.FromArgb(241, 245, 249);
                    btnVi.HoverFillColor = Color.FromArgb(226, 232, 240);
                    btnVi.PressFillColor = Color.FromArgb(203, 213, 225);
                    btnVi.BorderCol = Color.FromArgb(241, 245, 249);
                    btnVi.HoverBorderCol = Color.FromArgb(226, 232, 240);
                    btnVi.BorderThickness = 0f;
                    btnVi.TextCol = Color.FromArgb(100, 116, 139);
                    btnVi.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
                    btnVi.Invalidate();
                }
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

        public static Image MakeShieldLockIcon(Color bgColor, Color borderColor, Color fgColor, int size)
        {
            return MakeHeroIcon("shield", "blue", size);
        }

        public static Image MakeSearchGlyph(Color iconColor, int size)
        {
            var bmp = new Bitmap(size, size);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float s = size / 16f;
                using (var pen = new Pen(iconColor, Math.Max(1.4f, 1.6f * s)))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawEllipse(pen, 2.2f * s, 2.2f * s, 7.6f * s, 7.6f * s);
                    g.DrawLine(pen, 8.8f * s, 8.8f * s, 13.5f * s, 13.5f * s);
                }
            }
            return bmp;
        }

        public static GraphicsPath RoundedRect(float x, float y, float w, float h, float r)
        {
            var gp = new GraphicsPath();
            float d = r * 2f;
            if (d > w) d = w;
            if (d > h) d = h;
            if (d <= 0.5f)
            {
                gp.AddRectangle(new RectangleF(x, y, w, h));
                return gp;
            }
            gp.AddArc(x, y, d, d, 180, 90);
            gp.AddArc(x + w - d, y, d, d, 270, 90);
            gp.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            gp.AddArc(x, y + h - d, d, d, 90, 90);
            gp.CloseFigure();
            return gp;
        }

        public static Panel CreatePaddedInput(int width, int height, bool isReadOnly, bool isMono, Button[] rightButtons, out TextBox tb)
        {
            Color bg = isReadOnly ? Color.FromArgb(248, 250, 252) : Color.White;
            var wrap = new Panel
            {
                Size = new Size(width, height),
                BackColor = bg,
                Tag = "normal",
                Padding = new Padding(0)
            };

            tb = new TextBox
            {
                BorderStyle = BorderStyle.None,
                ReadOnly = isReadOnly,
                BackColor = bg,
                ForeColor = Color.FromArgb(15, 23, 42),
                Font = isMono
                    ? new Font("Consolas", 10.5f, FontStyle.Bold)
                    : new Font("Segoe UI", 9.75f, FontStyle.Regular)
            };

            int rightOccupied = 6;
            if (rightButtons != null)
            {
                for (int i = rightButtons.Length - 1; i >= 0; i--)
                {
                    Button b = rightButtons[i];
                    if (b == null) continue;
                    b.Height = height - 10;
                    b.Location = new Point(width - rightOccupied - b.Width, (height - b.Height) / 2);
                    b.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                    wrap.Controls.Add(b);
                    rightOccupied += b.Width + 6;
                }
            }

            int tbY = Math.Max(4, (height - tb.PreferredHeight) / 2);
            tb.Location = new Point(12, tbY);
            tb.Width = Math.Max(40, width - 12 - rightOccupied);
            tb.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            wrap.Controls.Add(tb);

            TextBox capTb = tb;
            wrap.Resize += delegate
            {
                capTb.Width = Math.Max(40, wrap.Width - 12 - rightOccupied);
            };
            wrap.Click += delegate
            {
                capTb.Focus();
            };
            capTb.Enter += delegate { wrap.Invalidate(); };
            capTb.Leave += delegate { wrap.Invalidate(); };
            wrap.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;

                Color parentBg = (wrap.Parent != null) ? wrap.Parent.BackColor : Color.White;
                var rcParent = wrap.Parent as RoundedCard;
                if (rcParent != null) parentBg = rcParent.FillColor;
                using (var clearBr = new SolidBrush(parentBg))
                    g.FillRectangle(clearBr, wrap.ClientRectangle);

                string st = wrap.Tag as string;
                Color fillCol = isReadOnly ? Color.FromArgb(248, 250, 252) : Color.White;
                Color borderCol;
                bool hasFocusRing = (!isReadOnly && capTb.Focused);

                if (st == "error") { borderCol = Color.FromArgb(220, 38, 38); fillCol = Color.FromArgb(255, 250, 250); }
                else if (st == "warn") { borderCol = Color.FromArgb(217, 119, 6); fillCol = Color.FromArgb(255, 253, 247); }
                else if (st == "ok") { borderCol = Color.FromArgb(5, 150, 105); }
                else if (hasFocusRing) borderCol = Color.FromArgb(37, 99, 235);
                else borderCol = Color.FromArgb(203, 213, 225);

                if (capTb.BackColor != fillCol) capTb.BackColor = fillCol;

                if (hasFocusRing && st != "error" && st != "warn")
                {
                    using (GraphicsPath halo = RoundedRect(0.5f, 0.5f, wrap.Width - 1.5f, wrap.Height - 1.5f, 6.5f))
                    using (var haloPen = new Pen(Color.FromArgb(219, 234, 254), 3f))
                    {
                        g.DrawPath(haloPen, halo);
                    }
                }

                using (GraphicsPath gp = RoundedRect(1f, 1f, wrap.Width - 2.5f, wrap.Height - 2.5f, 6f))
                {
                    using (var br = new SolidBrush(fillCol))
                        g.FillPath(br, gp);
                    using (var pen = new Pen(borderCol, (hasFocusRing || st == "error" || st == "warn") ? 1.5f : 1f))
                        g.DrawPath(pen, gp);
                }
            };

            return wrap;
        }

        public static void SetInputState(Panel wrap, string state)
        {
            if (wrap == null) return;
            wrap.Tag = string.IsNullOrEmpty(state) ? "normal" : state;
            wrap.Invalidate();
        }
    }
}
