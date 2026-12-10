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
            public Panel Row;
            public Panel Strip;
            public CheckBox CheckBox;
            public Label DescLabel;
            public ComboBox ComboBox;
        }

        public static bool Show(Manifest manifest, string setupDir, bool allowSysprep, out SetupConfig resultConfig, out UiAction action)
        {
            resultConfig = null;
            action = UiAction.Cancel;

            var allItems = UsbScanner.BuildDisplayItems(manifest, setupDir, allowSysprep);

            var form = new Form
            {
                Text = L.T("app.title"),
                ClientSize = new Size(620, 665),
                StartPosition = FormStartPosition.CenterScreen,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = true,
                TopMost = false,
                Font = new Font("Segoe UI", 9.5f),
                BackColor = Color.FromArgb(241, 245, 249),
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application
            };
            form.Shown += (s, e) => { try { form.Activate(); } catch { } };

            var accentStrip = new Panel { Dock = DockStyle.Top, Height = 4, BackColor = Color.FromArgb(37, 99, 235) };
            var headerPanel = new Panel { Dock = DockStyle.Top, Height = 56, BackColor = Color.White };

            var titleLabel = new Label
            {
                Text = L.T("sel.title"),
                Font = new Font("Segoe UI", 13f, FontStyle.Bold),
                ForeColor = Color.FromArgb(15, 23, 42),
                AutoSize = true,
                Location = new Point(18, 15)
            };
            headerPanel.Controls.Add(titleLabel);
            headerPanel.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = Color.FromArgb(226, 232, 240) });

            var searchPanel = new Panel { Dock = DockStyle.Top, Height = 46, BackColor = Color.FromArgb(248, 250, 252) };
            var searchWrap = new Panel { Size = new Size(356, 30), Location = new Point(16, 8), BackColor = Color.White };
            searchWrap.Paint += (s, e) =>
            {
                using (var pen = new Pen(Color.FromArgb(203, 213, 225), 1))
                    e.Graphics.DrawRectangle(pen, 0, 0, searchWrap.Width - 1, searchWrap.Height - 1);
            };

            var searchBmp = new Bitmap(18, 18);
            using (var g = Graphics.FromImage(searchBmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = new Pen(Color.FromArgb(148, 163, 184), 1.8f))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawEllipse(pen, 2, 2, 10, 10);
                    g.DrawLine(pen, 11, 11, 15, 15);
                }
            }
            var searchIcon = new PictureBox { Size = new Size(18, 18), Location = new Point(9, 6), Image = searchBmp, BackColor = Color.White };
            var searchBox = new TextBox
            {
                BorderStyle = BorderStyle.None,
                Font = new Font("Segoe UI", 9.5f),
                Location = new Point(32, 6),
                Size = new Size(288, 20),
                BackColor = Color.White,
                ForeColor = Color.FromArgb(15, 23, 42)
            };
            searchIcon.Click += (s, e) => searchBox.Focus();
            searchBox.HandleCreated += (s, e) => NativeMethods.SendMessageW(searchBox.Handle, 0x1501, (IntPtr)1, L.T("sel.search_placeholder"));

            var btnSearchClear = new Button
            {
                Text = "✕",
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Size = new Size(28, 24),
                Location = new Point(324, 3),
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

            var contentPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                Padding = new Padding(16, 10, 16, 10),
                BackColor = Color.FromArgb(241, 245, 249)
            };

            var bottomPanel = new Panel { Dock = DockStyle.Bottom, Height = 64, BackColor = Color.White };
            bottomPanel.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Color.FromArgb(226, 232, 240) });

            var statusLabel = new Label
            {
                AutoSize = false,
                AutoEllipsis = true,
                Size = new Size(270, 20),
                Font = new Font("Segoe UI", 9f),
                Location = new Point(64, 23),
                ForeColor = Color.FromArgb(71, 85, 105)
            };
            bottomPanel.Controls.Add(statusLabel);

            UiAction chosenAction = UiAction.Cancel;
            var btnPrinter = new Button
            {
                Text = "",
                Image = UiHelpers.MakePrinterGlyph(Color.FromArgb(29, 78, 216), 18),
                ImageAlign = ContentAlignment.MiddleCenter,
                Size = new Size(38, 36),
                Location = new Point(16, 15),
                BackColor = Color.FromArgb(239, 246, 255),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btnPrinter.FlatAppearance.BorderColor = Color.FromArgb(147, 197, 253);
            btnPrinter.FlatAppearance.MouseOverBackColor = Color.FromArgb(219, 234, 254);
            bottomPanel.Controls.Add(btnPrinter);

            var btnStart = new Button
            {
                Text = L.T("sel.btn_start"),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Size = new Size(122, 36),
                Location = new Point(386, 15),
                BackColor = Color.FromArgb(22, 163, 74),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btnStart.FlatAppearance.BorderSize = 0;
            btnStart.FlatAppearance.MouseOverBackColor = Color.FromArgb(21, 128, 61);
            bottomPanel.Controls.Add(btnStart);

            var btnCancel = new Button
            {
                Text = L.T("sel.btn_cancel"),
                Font = new Font("Segoe UI", 9.5f),
                Size = new Size(88, 36),
                Location = new Point(516, 15),
                BackColor = Color.FromArgb(226, 232, 240),
                ForeColor = Color.FromArgb(51, 65, 85),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                DialogResult = DialogResult.Cancel
            };
            btnCancel.FlatAppearance.BorderSize = 0;
            btnCancel.FlatAppearance.MouseOverBackColor = Color.FromArgb(203, 213, 225);
            bottomPanel.Controls.Add(btnCancel);

            form.AcceptButton = btnStart;
            form.CancelButton = btnCancel;

            searchBox.Enter += (s, e) => { form.AcceptButton = null; };
            searchBox.Leave += (s, e) => { form.AcceptButton = btnStart; };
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
                        b.Row.BackColor = Color.White;
                        b.Strip.BackColor = b.Item.id == "RUN_SYSPREP" ? Color.FromArgb(217, 119, 6) : Color.FromArgb(37, 99, 235);
                        b.CheckBox.ForeColor = Color.FromArgb(15, 23, 42);
                    }
                    else
                    {
                        b.Row.BackColor = Color.FromArgb(248, 250, 252);
                        b.Strip.BackColor = Color.FromArgb(203, 213, 225);
                        b.CheckBox.ForeColor = Color.FromArgb(100, 116, 139);
                    }
                    b.Row.Invalidate();
                    if (b.ComboBox != null) b.ComboBox.Enabled = chk;
                }

                bool hasAny = (appCnt > 0 || sysCnt > 0);
                btnStart.Enabled = hasAny;
                if (sysprepChecked)
                {
                    btnStart.Text = L.T("sel.btn_sysprep");
                    btnStart.Size = new Size(166, 36);
                    btnStart.Location = new Point(342, 15);
                    btnStart.BackColor = Color.FromArgb(217, 119, 6);
                    btnStart.FlatAppearance.MouseOverBackColor = Color.FromArgb(180, 83, 9);
                }
                else
                {
                    btnStart.Text = L.T("sel.btn_start");
                    btnStart.Size = new Size(122, 36);
                    btnStart.Location = new Point(386, 15);
                    btnStart.BackColor = hasAny ? Color.FromArgb(22, 163, 74) : Color.FromArgb(148, 163, 184);
                    btnStart.FlatAppearance.MouseOverBackColor = Color.FromArgb(21, 128, 61);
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
                    Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                    ForeColor = Color.FromArgb(71, 85, 105),
                    Margin = new Padding(2, topPad, 0, 5)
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
                    int h = hasDesc ? 44 : 34;

                    var row = new Panel
                    {
                        Size = new Size(562, h),
                        Margin = new Padding(0, 0, 0, 5),
                        BackColor = Color.White,
                        Cursor = Cursors.Hand
                    };

                    var strip = new Panel { Dock = DockStyle.Left, Width = 4, BackColor = Color.FromArgb(37, 99, 235) };
                    row.Controls.Add(strip);

                    var pic = new PictureBox
                    {
                        Size = new Size(20, 20),
                        SizeMode = PictureBoxSizeMode.Zoom,
                        Location = new Point(12, hasDesc ? 12 : 7),
                        Image = UiHelpers.ResolveItemIcon(item, setupDir, null),
                        Cursor = Cursors.Hand
                    };
                    row.Controls.Add(pic);

                    var cb = new CheckBox
                    {
                        Text = dispName,
                        Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                        ForeColor = Color.FromArgb(15, 23, 42),
                        Checked = item.defaultChecked,
                        AutoSize = true,
                        Location = new Point(38, hasDesc ? 4 : 7),
                        Cursor = Cursors.Hand
                    };
                    cb.CheckedChanged += (s, e) => updateSummary();
                    row.Controls.Add(cb);

                    Label descLbl = null;
                    if (hasDesc)
                    {
                        descLbl = new Label
                        {
                            Text = dispDesc,
                            Font = new Font("Segoe UI", 8.5f),
                            ForeColor = item.isDynamic ? Color.FromArgb(37, 99, 235) : Color.FromArgb(100, 116, 139),
                            AutoSize = true,
                            Location = new Point(57, 24),
                            Cursor = Cursors.Hand
                        };
                        row.Controls.Add(descLbl);
                    }

                    ComboBox combo = null;
                    if (item.variants != null && item.variants.Count > 0)
                    {
                        combo = new ComboBox
                        {
                            DropDownStyle = ComboBoxStyle.DropDownList,
                            Font = new Font("Segoe UI", 9f),
                            Size = new Size(172, 24),
                            Location = new Point(378, hasDesc ? 9 : 5),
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

                    row.Tag = cb;
                    row.Paint += (s, e) =>
                    {
                        Color borderColor = cb.Checked ? Color.FromArgb(191, 219, 254) : Color.FromArgb(226, 232, 240);
                        using (var pen = new Pen(borderColor, 1))
                            e.Graphics.DrawRectangle(pen, 0, 0, row.Width - 1, row.Height - 1);
                    };

                    EventHandler toggle = (s, e) => cb.Checked = !cb.Checked;
                    row.Click += toggle;
                    strip.Click += toggle;
                    pic.Click += toggle;
                    if (descLbl != null) descLbl.Click += toggle;

                    bindings.Add(new RowBinding { Item = item, Row = row, Strip = strip, CheckBox = cb, DescLabel = descLbl, ComboBox = combo });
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

            var btnAll = new Button
            {
                Text = getAllLbl(),
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Size = new Size(144, 30),
                Location = new Point(380, 8),
                BackColor = Color.FromArgb(239, 246, 255),
                ForeColor = Color.FromArgb(29, 78, 216),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btnAll.FlatAppearance.BorderColor = Color.FromArgb(191, 219, 254);
            btnAll.FlatAppearance.MouseOverBackColor = Color.FromArgb(219, 234, 254);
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

            var btnClear = new Button
            {
                Text = getNoneLbl(),
                Font = new Font("Segoe UI", 8.5f),
                Size = new Size(74, 30),
                Location = new Point(530, 8),
                BackColor = Color.White,
                ForeColor = Color.FromArgb(71, 85, 105),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btnClear.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btnClear.FlatAppearance.MouseOverBackColor = Color.FromArgb(226, 232, 240);
            btnClear.Click += (s, e) =>
            {
                foreach (var b in bindings)
                    if (b.Row.Visible) b.CheckBox.Checked = false;
                updateSummary();
            };
            searchPanel.Controls.Add(btnClear);

            Action applyUiLang = () =>
            {
                form.Text = L.T("app.title");
                titleLabel.Text = L.T("sel.title");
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
                    b.CheckBox.Text = b.Item.GetDisplayName(L.IsEn);
                    if (b.DescLabel != null) b.DescLabel.Text = b.Item.GetDisplayDesc(L.IsEn);
                }
                updateSummary();
            };

            Action syncLangBtn;
            var langSwitcher = UiHelpers.CreateLangSwitcher(new Point(534, 13), applyUiLang, out syncLangBtn);
            headerPanel.Controls.Add(langSwitcher);

            btnPrinter.Click += (s, e) =>
            {
                PrinterForm.Show(form);
            };

            form.Controls.Add(contentPanel);
            form.Controls.Add(searchPanel);
            form.Controls.Add(headerPanel);
            form.Controls.Add(accentStrip);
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
