using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using USBDeploy.Models;
using USBDeploy.Services;

namespace USBDeploy.UI
{
    public static class SelectionForm
    {
        private class RowBinding
        {
            public AppItem Item;
            public RoundedCard Row;
            public ModernCheck CheckBox;
            public Label NameLabel;
            public Label DescLabel;
            public PillBadge Badge;
            public ComboBox ComboBox;
        }

        private static void GetItemPillInfo(AppItem item, out string text, out string theme)
        {
            bool en = L.IsEn;
            if (item.id == "RUN_SYSPREP") { text = "Sysprep"; theme = "slate"; return; }
            if (item.id == "RUN_PRINTER") { text = "USB / LAN"; theme = "blue"; return; }
            if (item.id == "PURGE_OFFICE_OEM") { text = en ? "Clean OEM" : "Gỡ bản cũ"; theme = "amber"; return; }
            if (item.id == "SYSTEM_TWEAKS" || item.id.StartsWith("TWEAK_")) { text = en ? "System" : "Hệ thống"; theme = "slate"; return; }
            if (item.isDynamic) { text = en ? "Detected" : "Tự nhận"; theme = "blue"; return; }
            string d = ((item.desc ?? "") + " " + (item.desc_en ?? "")).ToLowerInvariant();
            if (d.Contains("thủ công") || d.Contains("manual"))
            {
                text = en ? "Manual" : "Thủ công";
                theme = "amber";
                return;
            }
            text = en ? "Auto" : "Tự động";
            theme = "green";
        }

        public static bool Show(Manifest manifest, string setupDir, bool allowSysprep, out SetupConfig resultConfig, out UiAction action)
        {
            resultConfig = null;
            action = UiAction.Cancel;

            var allItems = UsbScanner.BuildDisplayItems(manifest, setupDir, allowSysprep);

            var form = new Form
            {
                Text = L.T("app.title"),
                ClientSize = new Size(650, 560),
                StartPosition = FormStartPosition.CenterScreen,
                FormBorderStyle = FormBorderStyle.FixedSingle,
                MaximizeBox = false,
                TopMost = false,
                Font = new Font("Segoe UI", 9.5f),
                BackColor = Color.FromArgb(241, 245, 249),
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application
            };
            form.Shown += (s, e) => { try { form.Activate(); } catch { } };

            // ── Hero Header ─────────────────────────────────────────
            var headerPanel = new Panel { Dock = DockStyle.Top, Height = 70, BackColor = Color.White };
            var hdrIcon = new PictureBox
            {
                Size = new Size(38, 38),
                Location = new Point(20, 16),
                SizeMode = PictureBoxSizeMode.Normal,
                Image = UiHelpers.MakeHeroIcon("grid", "blue", 38)
            };
            var titleLabel = new Label
            {
                Text = L.T("sel.title"),
                Font = new Font("Segoe UI", 12.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(15, 23, 42),
                AutoSize = true,
                Location = new Point(70, 13)
            };
            var subLabel = new Label
            {
                Text = L.T("sel.subtitle"),
                Font = new Font("Segoe UI", 8.75f),
                ForeColor = Color.FromArgb(100, 116, 139),
                AutoSize = true,
                Location = new Point(71, 38)
            };
            headerPanel.Controls.Add(hdrIcon);
            headerPanel.Controls.Add(titleLabel);
            headerPanel.Controls.Add(subLabel);
            headerPanel.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = Color.FromArgb(226, 232, 240) });

            // ── Search & Filter Toolbar ─────────────────────────────
            var searchPanel = new Panel { Dock = DockStyle.Top, Height = 52, BackColor = Color.FromArgb(248, 250, 252) };
            var searchWrap = new Panel { Size = new Size(386, 34), Location = new Point(20, 9), BackColor = Color.White };
            var searchIcon = new PictureBox
            {
                Size = new Size(16, 16),
                Location = new Point(12, 9),
                Image = UiHelpers.MakeSearchGlyph(Color.FromArgb(148, 163, 184), 16),
                BackColor = Color.White
            };
            var searchBox = new TextBox
            {
                BorderStyle = BorderStyle.None,
                Font = new Font("Segoe UI", 9.5f),
                Location = new Point(34, 8),
                Size = new Size(314, 20),
                BackColor = Color.White,
                ForeColor = Color.FromArgb(15, 23, 42)
            };
            searchWrap.Paint += (s, e) =>
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var clearBr = new SolidBrush(searchPanel.BackColor))
                    g.FillRectangle(clearBr, searchWrap.ClientRectangle);

                bool foc = searchBox.Focused;
                if (foc)
                {
                    using (GraphicsPath halo = UiHelpers.RoundedRect(0.5f, 0.5f, searchWrap.Width - 1.5f, searchWrap.Height - 1.5f, 6.5f))
                    using (var hPen = new Pen(Color.FromArgb(219, 234, 254), 3f))
                        g.DrawPath(hPen, halo);
                }
                using (GraphicsPath gp = UiHelpers.RoundedRect(1f, 1f, searchWrap.Width - 2.5f, searchWrap.Height - 2.5f, 6f))
                {
                    using (var br = new SolidBrush(Color.White))
                        g.FillPath(br, gp);
                    using (var pen = new Pen(foc ? Color.FromArgb(37, 99, 235) : Color.FromArgb(203, 213, 225), foc ? 1.5f : 1f))
                        g.DrawPath(pen, gp);
                }
            };
            searchIcon.Click += (s, e) => searchBox.Focus();
            searchWrap.Click += (s, e) => searchBox.Focus();
            searchBox.HandleCreated += (s, e) => NativeMethods.SendMessageW(searchBox.Handle, 0x1501, (IntPtr)1, L.T("sel.search_placeholder"));

            var btnSearchClear = new Button
            {
                Text = "✕",
                Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
                Size = new Size(26, 24),
                Location = new Point(354, 5),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White,
                ForeColor = Color.FromArgb(100, 116, 139),
                Cursor = Cursors.Hand,
                Visible = false,
                TabStop = false
            };
            btnSearchClear.FlatAppearance.BorderSize = 0;
            btnSearchClear.FlatAppearance.MouseOverBackColor = Color.FromArgb(241, 245, 249);
            btnSearchClear.Click += (s, e) => { searchBox.Text = ""; searchBox.Focus(); };

            searchWrap.Controls.Add(searchIcon);
            searchWrap.Controls.Add(searchBox);
            searchWrap.Controls.Add(btnSearchClear);
            searchPanel.Controls.Add(searchWrap);
            searchPanel.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = Color.FromArgb(226, 232, 240) });

            // ── Scrollable Card List ────────────────────────────────
            var contentPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                Padding = new Padding(20, 12, 20, 12),
                BackColor = Color.FromArgb(241, 245, 249)
            };

            // ── Footer ──────────────────────────────────────────────
            var bottomPanel = new Panel { Dock = DockStyle.Bottom, Height = 60, BackColor = Color.FromArgb(248, 250, 252) };
            bottomPanel.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Color.FromArgb(226, 232, 240) });

            var statusLabel = new Label
            {
                AutoSize = false,
                AutoEllipsis = true,
                Size = new Size(310, 22),
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                Location = new Point(20, 19),
                ForeColor = Color.FromArgb(71, 85, 105)
            };
            bottomPanel.Controls.Add(statusLabel);

            UiAction chosenAction = UiAction.Cancel;
            ModernButton btnPrinter = UiHelpers.MakeBtn("", "icon", 38, 34);
            btnPrinter.Image = UiHelpers.MakePrinterGlyph(Color.FromArgb(29, 78, 216), 17);
            btnPrinter.Location = new Point(362, 13);
            bottomPanel.Controls.Add(btnPrinter);

            ModernButton btnCancel = UiHelpers.MakeBtn(L.T("sel.btn_cancel"), "outline", 86, 34);
            btnCancel.Location = new Point(408, 13);
            btnCancel.DialogResult = DialogResult.Cancel;
            bottomPanel.Controls.Add(btnCancel);

            ModernButton btnStart = UiHelpers.MakeBtn(L.T("sel.btn_start"), "primary", 128, 34);
            btnStart.Location = new Point(502, 13);
            bottomPanel.Controls.Add(btnStart);

            form.AcceptButton = btnStart;
            form.CancelButton = btnCancel;

            searchBox.Enter += (s, e) => { form.AcceptButton = null; searchWrap.Invalidate(); };
            searchBox.Leave += (s, e) => { form.AcceptButton = btnStart; searchWrap.Invalidate(); };
            searchBox.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    contentPanel.Focus();
                }
            };

            var bindings = new List<RowBinding>();

            btnStart.Click += (s, e) =>
            {
                bool sysprepOn = bindings.Any(b => b.Item.id == "RUN_SYSPREP" && b.CheckBox.Checked);
                if (sysprepOn)
                {
                    var confirm = MessageBox.Show(form, L.T("sel.sysprep_confirm_msg"), L.T("sel.sysprep_confirm_title"),
                        MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                    if (confirm != DialogResult.Yes) return;
                }
                chosenAction = UiAction.InstallDirect;
                form.DialogResult = DialogResult.OK;
                form.Close();
            };

            Action updateSummary = () =>
            {
                int appCnt = 0, sysCnt = 0;
                bool sysprepChecked = false;
                foreach (var b in bindings)
                {
                    bool chk = b.CheckBox.Checked;
                    if (chk)
                    {
                        if (b.Item.group == "app") appCnt++; else sysCnt++;
                        if (b.Item.id == "RUN_SYSPREP") sysprepChecked = true;
                        b.Row.FillColor = Color.White;
                        b.Row.BorderCol = b.Item.id == "RUN_SYSPREP"
                            ? Color.FromArgb(252, 211, 77)
                            : Color.FromArgb(191, 219, 254);
                        b.NameLabel.ForeColor = Color.FromArgb(15, 23, 42);
                        b.NameLabel.BackColor = Color.White;
                        if (b.DescLabel != null) b.DescLabel.BackColor = Color.White;
                    }
                    else
                    {
                        b.Row.FillColor = Color.FromArgb(250, 251, 253);
                        b.Row.BorderCol = Color.FromArgb(226, 232, 240);
                        b.NameLabel.ForeColor = Color.FromArgb(100, 116, 139);
                        b.NameLabel.BackColor = Color.FromArgb(250, 251, 253);
                        if (b.DescLabel != null) b.DescLabel.BackColor = Color.FromArgb(250, 251, 253);
                    }
                    b.CheckBox.Invalidate();
                    if (b.Badge != null) b.Badge.Invalidate();
                    b.Row.Invalidate();
                    if (b.ComboBox != null) b.ComboBox.Enabled = chk;
                }

                bool hasAny = (appCnt > 0 || sysCnt > 0);
                btnStart.Enabled = hasAny;
                if (sysprepChecked)
                {
                    btnStart.Text = L.T("sel.btn_sysprep");
                    btnStart.Size = new Size(172, 34);
                    btnStart.Location = new Point(458, 13);
                    btnStart.SetKind("amber");
                    btnCancel.Location = new Point(364, 13);
                    btnPrinter.Location = new Point(318, 13);
                }
                else
                {
                    btnStart.Text = L.T("sel.btn_start");
                    btnStart.Size = new Size(128, 34);
                    btnStart.Location = new Point(502, 13);
                    btnStart.SetKind("primary");
                    btnCancel.Location = new Point(408, 13);
                    btnPrinter.Location = new Point(362, 13);
                }

                if (!hasAny)
                {
                    statusLabel.Text = L.T("sel.none_selected");
                    statusLabel.ForeColor = Color.FromArgb(217, 119, 6);
                }
                else
                {
                    statusLabel.Text = L.F("sel.summary", appCnt, sysCnt);
                    statusLabel.ForeColor = Color.FromArgb(71, 85, 105);
                }
            };

            Func<string, int, Label> addHeader = (text, topPad) =>
            {
                var lbl = new Label
                {
                    Text = text,
                    AutoSize = true,
                    Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
                    ForeColor = Color.FromArgb(100, 116, 139),
                    Margin = new Padding(2, topPad, 0, 6)
                };
                contentPanel.Controls.Add(lbl);
                return lbl;
            };

            Action<IEnumerable<AppItem>> addRows = items =>
            {
                foreach (var item in items)
                {
                    string dispName = item.GetDisplayName(L.IsEn);
                    string dispDesc = item.GetDisplayDesc(L.IsEn);
                    bool hasDesc = !string.IsNullOrWhiteSpace(dispDesc);
                    bool hasVariants = (item.variants != null && item.variants.Count > 0);
                    int h = hasDesc ? 56 : 46;

                    var row = new RoundedCard
                    {
                        Size = new Size(592, h),
                        Radius = 7,
                        Margin = new Padding(0, 0, 0, 8),
                        FillColor = Color.White,
                        BorderCol = Color.FromArgb(226, 232, 240),
                        Cursor = Cursors.Hand
                    };

                    var cb = new ModernCheck
                    {
                        Checked = item.defaultChecked,
                        Location = new Point(14, (h - 18) / 2)
                    };
                    cb.CheckedChanged += (s, e) => updateSummary();
                    row.Controls.Add(cb);

                    var pic = new PictureBox
                    {
                        Size = new Size(28, 28),
                        SizeMode = PictureBoxSizeMode.Normal,
                        Location = new Point(44, (h - 28) / 2),
                        Image = UiHelpers.ResolveItemIcon(item, setupDir, null),
                        BackColor = Color.Transparent,
                        Cursor = Cursors.Hand
                    };
                    row.Controls.Add(pic);

                    int maxTextW = hasVariants ? 310 : 400;
                    var nameLbl = new Label
                    {
                        Text = dispName,
                        Font = new Font("Segoe UI", 9.75f, FontStyle.Bold),
                        ForeColor = Color.FromArgb(15, 23, 42),
                        BackColor = Color.White,
                        AutoSize = false,
                        AutoEllipsis = true,
                        Size = new Size(maxTextW, 20),
                        Location = new Point(84, hasDesc ? 9 : 13),
                        Cursor = Cursors.Hand
                    };
                    row.Controls.Add(nameLbl);

                    Label descLbl = null;
                    if (hasDesc)
                    {
                        descLbl = new Label
                        {
                            Text = dispDesc,
                            Font = new Font("Segoe UI", 8.5f),
                            ForeColor = item.isDynamic ? Color.FromArgb(37, 99, 235) : Color.FromArgb(100, 116, 139),
                            BackColor = Color.White,
                            AutoSize = false,
                            AutoEllipsis = true,
                            Size = new Size(maxTextW, 18),
                            Location = new Point(84, 30),
                            Cursor = Cursors.Hand
                        };
                        row.Controls.Add(descLbl);
                    }

                    ComboBox combo = null;
                    PillBadge badge = null;
                    if (hasVariants)
                    {
                        combo = new ComboBox
                        {
                            DropDownStyle = ComboBoxStyle.DropDownList,
                            Font = new Font("Segoe UI", 8.75f),
                            Size = new Size(170, 24),
                            Location = new Point(408, (h - 24) / 2),
                            Enabled = cb.Checked
                        };
                        foreach (var v in item.variants) combo.Items.Add(v.label);
                        combo.SelectedIndex = 0;
                        var capturedItem = item;
                        var capturedCombo = combo;
                        var capturedPic = pic;
                        combo.SelectedIndexChanged += (s, e) =>
                        {
                            int idx = capturedCombo.SelectedIndex;
                            if (idx >= 0 && idx < capturedItem.variants.Count)
                                capturedPic.Image = UiHelpers.ResolveItemIcon(capturedItem, setupDir, capturedItem.variants[idx].file);
                        };
                        row.Controls.Add(combo);
                    }
                    else
                    {
                        string pTxt, pTheme;
                        GetItemPillInfo(item, out pTxt, out pTheme);
                        badge = new PillBadge
                        {
                            Location = new Point(502, (h - 22) / 2),
                            Width = 76,
                            Height = 22,
                            Cursor = Cursors.Hand
                        };
                        badge.SetPill(pTxt, pTheme, true);
                        row.Controls.Add(badge);
                    }

                    EventHandler onHoverIn = (s, e) =>
                    {
                        row.BorderCol = Color.FromArgb(147, 197, 253);
                        row.Invalidate();
                    };
                    EventHandler onHoverOut = (s, e) =>
                    {
                        if (!row.ClientRectangle.Contains(row.PointToClient(Cursor.Position)))
                        {
                            row.BorderCol = cb.Checked
                                ? (item.id == "RUN_SYSPREP" ? Color.FromArgb(252, 211, 77) : Color.FromArgb(191, 219, 254))
                                : Color.FromArgb(226, 232, 240);
                            row.Invalidate();
                        }
                    };
                    row.MouseEnter += onHoverIn;
                    row.MouseLeave += onHoverOut;
                    nameLbl.MouseEnter += onHoverIn;
                    nameLbl.MouseLeave += onHoverOut;
                    if (descLbl != null) { descLbl.MouseEnter += onHoverIn; descLbl.MouseLeave += onHoverOut; }

                    EventHandler toggle = (s, e) => cb.Checked = !cb.Checked;
                    row.Click += toggle;
                    pic.Click += toggle;
                    nameLbl.Click += toggle;
                    if (descLbl != null) descLbl.Click += toggle;
                    if (badge != null) badge.Click += toggle;

                    bindings.Add(new RowBinding
                    {
                        Item = item,
                        Row = row,
                        CheckBox = cb,
                        NameLabel = nameLbl,
                        DescLabel = descLbl,
                        Badge = badge,
                        ComboBox = combo
                    });
                    contentPanel.Controls.Add(row);
                }
            };

            form.SuspendLayout();
            contentPanel.SuspendLayout();

            var appHeader = addHeader(L.T("sel.hdr_apps"), 2);
            addRows(allItems.Where(i => i.group == "app"));

            var sysHeader = addHeader(L.T("sel.hdr_sys"), 8);
            addRows(allItems.Where(i => i.group == "system"));

            var emptyLabel = new Label
            {
                Text = L.T("sel.empty"),
                AutoSize = true,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Italic),
                ForeColor = Color.FromArgb(100, 116, 139),
                Margin = new Padding(4, 16, 0, 0),
                Visible = false
            };
            contentPanel.Controls.Add(emptyLabel);

            Action applyFilter = () =>
            {
                string q = UiHelpers.NormalizeSearch(searchBox.Text.Trim());
                btnSearchClear.Visible = !string.IsNullOrEmpty(searchBox.Text);

                int appVis = 0, sysVis = 0;
                contentPanel.SuspendLayout();
                foreach (var b in bindings)
                {
                    string hay = (b.Item.name ?? "") + " " + (b.Item.name_en ?? "") + " " + (b.Item.desc ?? "") + " " + (b.Item.desc_en ?? "");
                    bool match = string.IsNullOrEmpty(q) || UiHelpers.NormalizeSearch(hay).Contains(q);
                    b.Row.Visible = match;
                    if (match)
                    {
                        if (b.Item.group == "app") appVis++; else sysVis++;
                    }
                }
                appHeader.Visible = (appVis > 0);
                sysHeader.Visible = (sysVis > 0);
                emptyLabel.Visible = (appVis == 0 && sysVis == 0);
                contentPanel.ResumeLayout(true);
            };
            searchBox.TextChanged += (s, e) => applyFilter();

            Action rebuildList = () =>
            {
                var prevChecked = new HashSet<string>(bindings.Where(b => b.CheckBox.Checked).Select(b => b.Item.id));
                var prevVars = new Dictionary<string, string>();
                foreach (var b in bindings)
                {
                    if (b.ComboBox != null && b.Item.variants != null &&
                        b.ComboBox.SelectedIndex >= 0 && b.ComboBox.SelectedIndex < b.Item.variants.Count)
                    {
                        prevVars[b.Item.id] = b.Item.variants[b.ComboBox.SelectedIndex].file;
                    }
                }

                allItems = UsbScanner.BuildDisplayItems(manifest, setupDir, allowSysprep);
                bindings.Clear();

                contentPanel.SuspendLayout();
                contentPanel.Controls.Clear();

                appHeader = addHeader(L.T("sel.hdr_apps"), 2);
                addRows(allItems.Where(i => i.group == "app"));

                sysHeader = addHeader(L.T("sel.hdr_sys"), 8);
                addRows(allItems.Where(i => i.group == "system"));

                contentPanel.Controls.Add(emptyLabel);

                foreach (var b in bindings)
                {
                    if (prevChecked.Contains(b.Item.id)) b.CheckBox.Checked = true;
                    if (b.ComboBox != null && b.Item.variants != null && prevVars.ContainsKey(b.Item.id))
                    {
                        int vIdx = b.Item.variants.FindIndex(v => string.Equals(v.file, prevVars[b.Item.id], StringComparison.OrdinalIgnoreCase));
                        if (vIdx >= 0) b.ComboBox.SelectedIndex = vIdx;
                    }
                }

                contentPanel.ResumeLayout(false);
                UiHelpers.DisableMnemonics(contentPanel);
                applyFilter();
                updateSummary();
            };

            var refreshTimer = new Timer { Interval = 450 };
            refreshTimer.Tick += (s, e) =>
            {
                refreshTimer.Stop();
                if (!form.IsDisposed && form.Visible) rebuildList();
            };

            FileSystemWatcher watcher = null;
            try
            {
                watcher = new FileSystemWatcher(setupDir)
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName,
                    EnableRaisingEvents = true
                };
                FileSystemEventHandler onFsChange = (s, e) =>
                {
                    try
                    {
                        if (!form.IsDisposed && form.IsHandleCreated)
                        {
                            form.BeginInvoke((Action)(() =>
                            {
                                refreshTimer.Stop();
                                refreshTimer.Start();
                            }));
                        }
                    }
                    catch { }
                };
                RenamedEventHandler onFsRename = (s, e) => onFsChange(s, null);
                watcher.Created += onFsChange;
                watcher.Deleted += onFsChange;
                watcher.Renamed += onFsRename;
            }
            catch { }

            form.FormClosed += (s, e) =>
            {
                try { refreshTimer.Stop(); refreshTimer.Dispose(); } catch { }
                try { if (watcher != null) { watcher.EnableRaisingEvents = false; watcher.Dispose(); } } catch { }
            };

            Func<string> getAllLbl = () => (manifest.presets != null && manifest.presets.ContainsKey("all"))
                ? manifest.presets["all"].GetLabel(L.IsEn, L.T("sel.btn_all")) : L.T("sel.btn_all");
            Func<string> getNoneLbl = () => (manifest.presets != null && manifest.presets.ContainsKey("none"))
                ? manifest.presets["none"].GetLabel(L.IsEn, L.T("sel.btn_clear")) : L.T("sel.btn_clear");

            ModernButton btnAll = UiHelpers.MakeBtn(getAllLbl(), "outline", 142, 34);
            btnAll.Location = new Point(414, 9);
            btnAll.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            btnAll.Click += (s, e) =>
            {
                foreach (var b in bindings)
                    if (b.Row.Visible && b.Item.group == "app") b.CheckBox.Checked = true;
                updateSummary();
            };
            searchPanel.Controls.Add(btnAll);

            var tipAll = new ToolTip();
            tipAll.SetToolTip(btnAll, L.T("sel.tip_all"));
            tipAll.SetToolTip(btnPrinter, L.T("prt.opt_name"));

            ModernButton btnClear = UiHelpers.MakeBtn(getNoneLbl(), "outline", 70, 34);
            btnClear.Location = new Point(560, 9);
            btnClear.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            btnClear.Click += (s, e) =>
            {
                foreach (var b in bindings)
                    if (b.Row.Visible) b.CheckBox.Checked = false;
                updateSummary();
            };
            searchPanel.Controls.Add(btnClear);

            Action refreshLicensePill = null;
            Action applyUiLang = () =>
            {
                form.Text = L.T("app.title");
                titleLabel.Text = L.T("sel.title");
                subLabel.Text = L.T("sel.subtitle");
                if (searchBox.IsHandleCreated)
                    NativeMethods.SendMessageW(searchBox.Handle, 0x1501, (IntPtr)1, L.T("sel.search_placeholder"));
                btnAll.Text = getAllLbl();
                tipAll.SetToolTip(btnAll, L.T("sel.tip_all"));
                tipAll.SetToolTip(btnPrinter, L.T("prt.opt_name"));
                btnClear.Text = getNoneLbl();
                appHeader.Text = L.T("sel.hdr_apps");
                sysHeader.Text = L.T("sel.hdr_sys");
                emptyLabel.Text = L.T("sel.empty");
                btnCancel.Text = L.T("sel.btn_cancel");
                foreach (var b in bindings)
                {
                    b.NameLabel.Text = b.Item.GetDisplayName(L.IsEn);
                    if (b.DescLabel != null) b.DescLabel.Text = b.Item.GetDisplayDesc(L.IsEn);
                    if (b.Badge != null)
                    {
                        string pTxt, pTheme;
                        GetItemPillInfo(b.Item, out pTxt, out pTheme);
                        b.Badge.SetPill(pTxt, pTheme, true);
                    }
                }
                updateSummary();
                if (refreshLicensePill != null) refreshLicensePill();
            };

            Action syncLangBtn;
            var langSwitcher = UiHelpers.CreateLangSwitcher(new Point(550, 19), applyUiLang, out syncLangBtn);
            headerPanel.Controls.Add(langSwitcher);

            var pillLicense = new PillBadge
            {
                Location = new Point(440, 24),
                Width = 100,
                Height = 22,
                Cursor = Cursors.Hand,
                Visible = !string.IsNullOrEmpty(LicenseService.ActiveKey)
            };
            refreshLicensePill = () =>
            {
                if (string.IsNullOrEmpty(LicenseService.ActiveKey))
                {
                    pillLicense.Visible = false;
                    return;
                }
                pillLicense.Visible = true;
                if (LicenseService.ActiveIsLifetime)
                {
                    pillLicense.SetPill(L.T("sel.lic_lifetime"), "green", true);
                    tipAll.SetToolTip(pillLicense, L.F("sel.lic_tip_lifetime", LicenseService.ActiveUsbId));
                }
                else
                {
                    int rem = LicenseService.ActiveDaysRemaining;
                    string txt = rem == 0
                        ? L.T("sel.lic_today_renew")
                        : (rem <= 7 ? L.F("sel.lic_soon_renew", rem) : L.F("sel.lic_days", rem));
                    string theme = rem <= 7 ? "amber" : (rem <= 30 ? "blue" : "slate");
                    pillLicense.SetPill(txt, theme, true);
                    tipAll.SetToolTip(pillLicense, L.F("sel.lic_tip_days", LicenseService.ActiveExpiryDisplay, rem, LicenseService.ActiveUsbId));
                }
            };
            pillLicense.Click += (s, e) =>
            {
                string exeDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
                if (LicenseForm.Show(exeDir, LicenseService.ActiveUsbId, LicenseService.ActiveSourceLabel,
                    LicenseService.ActiveKey, "", LicenseService.ActiveExpiryDisplay, true))
                {
                    refreshLicensePill();
                }
            };
            headerPanel.Controls.Add(pillLicense);
            refreshLicensePill();

            btnPrinter.Click += (s, e) =>
            {
                PrinterForm.Show(form);
            };

            form.Controls.Add(contentPanel);
            form.Controls.Add(searchPanel);
            form.Controls.Add(headerPanel);
            form.Controls.Add(bottomPanel);

            contentPanel.ResumeLayout(false);
            form.ResumeLayout(false);

            updateSummary();
            UiHelpers.DisableMnemonics(form);

            if (form.ShowDialog() != DialogResult.OK || chosenAction == UiAction.Cancel)
                return false;

            var selected = new List<string>();
            var variants = new Dictionary<string, string>();
            var custom = new List<AppItem>();
            bool runPrinterAfter = false;

            foreach (var b in bindings)
            {
                if (!b.CheckBox.Checked) continue;
                if (b.Item.id == "RUN_SYSPREP")
                {
                    chosenAction = UiAction.PrepareSysprep;
                    continue;
                }
                if (b.Item.id == "RUN_PRINTER")
                {
                    runPrinterAfter = true;
                    continue;
                }
                selected.Add(b.Item.id);
                if (b.ComboBox != null && b.Item.variants != null)
                {
                    int idx = b.ComboBox.SelectedIndex;
                    if (idx >= 0 && idx < b.Item.variants.Count)
                        variants[b.Item.id] = b.Item.variants[idx].file;
                }
                if (b.Item.isDynamic) custom.Add(b.Item);
            }

            resultConfig = new SetupConfig
            {
                createdAt = DateTime.Now.ToString("o"),
                lang = L.Current,
                runPrinterAfter = runPrinterAfter,
                selected = selected,
                variants = variants,
                customItems = custom
            };
            action = chosenAction;
            return true;
        }
    }
}
