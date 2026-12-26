// CleanC PageDrivers.cs -- "Driver packages" page: list third-party (OEM) driver packages with
// size, device usage and old-version state; delete selected packages via pnputil and export backups.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace CleanC
{
    public class DriverStorePage
    {
        // ListViewItem.Tag payload (string Tags are reserved for App theme roles).
        private class RowTag
        {
            public DriverPackage Pkg;
            public RowTag(DriverPackage pkg) { Pkg = pkg; }
        }

        private readonly App a;
        public Panel Root;

        private List<DriverPackage> packages = new List<DriverPackage>();
        private Dictionary<string, bool> checkedMap = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private bool loaded = false;
        private bool rendering = false;
        private bool busy = false;
        private int loadGen = 0;

        private Label lblDrvSummary = null;
        private TextBox txtDrvSearch = null;
        private CheckBox chkDrvUnusedOnly = null;
        private Button btnDrvRefresh = null;
        private Button btnDrvOld = null;
        private Button btnDrvUnused = null;
        private Button btnDrvNone = null;
        private Button btnDrvExport = null;
        private Button btnDrvRestore = null;
        private Button btnDrvInstall = null;
        private ListView lvDrv = null;
        private Panel detailPanel = null;
        private TextBox txtDrvDetail = null;
        private Button btnDrvOpenDir = null;
        private CheckBox chkDrvForce = null;
        private CheckBox chkDrvBackup = null;
        private CheckBox chkDrvRestorePt = null;
        private Button btnDrvDelete = null;
        private bool restorePointAvailable = true;

        // ---------------------------------------------------------------- construction

        public DriverStorePage(App a)
        {
            this.a = a;

            Root = new Panel();
            Root.Dock = DockStyle.Fill;
            Root.Visible = false;
            a.ContentHost.Controls.Add(Root);
            a.PagePanels["drivers"] = Root;

            // --- top bar: title, summary, search, refresh
            Panel top = new Panel();
            top.Dock = DockStyle.Top;
            top.Height = 46;
            top.Tag = "card";

            Label lblTitle = new Label();
            lblTitle.Text = a.T("drivers.title");
            lblTitle.Font = a.FontBoldBig;
            lblTitle.Dock = DockStyle.Left;
            lblTitle.Width = 114;
            lblTitle.TextAlign = ContentAlignment.MiddleLeft;
            lblTitle.Padding = new Padding(14, 0, 0, 0);

            lblDrvSummary = new Label();
            lblDrvSummary.Tag = "muted";
            lblDrvSummary.AutoEllipsis = true;
            lblDrvSummary.Dock = DockStyle.Fill;
            lblDrvSummary.TextAlign = ContentAlignment.MiddleLeft;

            Panel pRight = new Panel();
            pRight.Dock = DockStyle.Right;
            pRight.Width = 404;

            chkDrvUnusedOnly = new CheckBox();
            chkDrvUnusedOnly.Text = a.T("drivers.onlyUnused");
            chkDrvUnusedOnly.Location = new Point(0, 12);
            chkDrvUnusedOnly.Size = new Size(98, 22);
            pRight.Controls.Add(chkDrvUnusedOnly);

            Label lblSearchCap = new Label();
            lblSearchCap.Text = a.T("drivers.searchLabel");
            lblSearchCap.Tag = "muted";
            lblSearchCap.Location = new Point(102, 14);
            lblSearchCap.Size = new Size(34, 20);
            pRight.Controls.Add(lblSearchCap);

            txtDrvSearch = new TextBox();
            txtDrvSearch.Location = new Point(138, 10);
            txtDrvSearch.Size = new Size(186, 24);
            pRight.Controls.Add(txtDrvSearch);

            btnDrvRefresh = new Button();
            btnDrvRefresh.Text = a.T("drivers.refresh");
            btnDrvRefresh.Location = new Point(332, 8);
            btnDrvRefresh.Size = new Size(70, 28);
            pRight.Controls.Add(btnDrvRefresh);

            top.Controls.Add(pRight);
            top.Controls.Add(lblTitle);
            top.Controls.Add(lblDrvSummary);
            top.Controls.SetChildIndex(lblDrvSummary, 0);
            top.Controls.SetChildIndex(pRight, 1);
            top.Controls.SetChildIndex(lblTitle, 2);

            // --- spacer
            Panel spacer = new Panel();
            spacer.Dock = DockStyle.Top;
            spacer.Height = 8;

            // --- selection strip
            Panel strip = new Panel();
            strip.Dock = DockStyle.Top;
            strip.Height = 40;
            strip.Tag = "card";

            btnDrvOld = new Button();
            btnDrvOld.Text = a.T("drivers.selectOld");
            btnDrvOld.Location = new Point(12, 6);
            btnDrvOld.Size = new Size(100, 28);
            strip.Controls.Add(btnDrvOld);

            btnDrvUnused = new Button();
            btnDrvUnused.Text = a.T("drivers.selectUnused");
            btnDrvUnused.Location = new Point(118, 6);
            btnDrvUnused.Size = new Size(114, 28);
            strip.Controls.Add(btnDrvUnused);

            btnDrvNone = new Button();
            btnDrvNone.Text = a.T("drivers.selectNone");
            btnDrvNone.Location = new Point(238, 6);
            btnDrvNone.Size = new Size(76, 28);
            strip.Controls.Add(btnDrvNone);

            btnDrvExport = new Button();
            btnDrvExport.Text = a.T("drivers.exportSelected");
            btnDrvExport.Location = new Point(320, 6);
            btnDrvExport.Size = new Size(100, 28);
            strip.Controls.Add(btnDrvExport);

            btnDrvRestore = new Button();
            btnDrvRestore.Text = a.T("drivers.restoreButton");
            btnDrvRestore.Location = new Point(426, 6);
            btnDrvRestore.Size = new Size(108, 28);
            strip.Controls.Add(btnDrvRestore);

            btnDrvInstall = new Button();
            btnDrvInstall.Text = a.T("drivers.installButton");
            btnDrvInstall.Location = new Point(540, 6);
            btnDrvInstall.Size = new Size(104, 28);
            strip.Controls.Add(btnDrvInstall);

            // --- bottom bar: options + delete
            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Height = 80;
            bottom.Tag = "card";

            chkDrvForce = new CheckBox();
            chkDrvForce.Text = a.T("drivers.allowForce");
            chkDrvForce.Location = new Point(14, 5);
            chkDrvForce.Size = new Size(360, 22);
            bottom.Controls.Add(chkDrvForce);

            chkDrvBackup = new CheckBox();
            chkDrvBackup.Text = a.T("drivers.backupBefore");
            chkDrvBackup.Checked = true;
            chkDrvBackup.Location = new Point(14, 28);
            chkDrvBackup.Size = new Size(460, 22);
            bottom.Controls.Add(chkDrvBackup);

            chkDrvRestorePt = new CheckBox();
            chkDrvRestorePt.Text = a.T("drivers.restorePointBefore");
            chkDrvRestorePt.Location = new Point(14, 51);
            chkDrvRestorePt.Size = new Size(460, 22);
            bottom.Controls.Add(chkDrvRestorePt);

            btnDrvDelete = new Button();
            btnDrvDelete.Text = string.Format(a.T("drivers.deleteButton"), 0);
            btnDrvDelete.Tag = "accent";
            btnDrvDelete.Size = new Size(196, 32);
            btnDrvDelete.Location = new Point(600, 24);
            bottom.Controls.Add(btnDrvDelete);
            bottom.Resize += delegate
            {
                try
                {
                    int x = bottom.Width - btnDrvDelete.Width - 12;
                    if (x < 480) x = 480;
                    btnDrvDelete.Location = new Point(x, 24);
                }
                catch { }
            };

            // --- body: list + detail pane
            Panel body = new Panel();
            body.Dock = DockStyle.Fill;

            detailPanel = new Panel();
            detailPanel.Dock = DockStyle.Bottom;
            detailPanel.Height = 114;
            detailPanel.Tag = "card";
            detailPanel.Padding = new Padding(10, 8, 138, 8);

            txtDrvDetail = new TextBox();
            txtDrvDetail.Multiline = true;
            txtDrvDetail.ReadOnly = true;
            txtDrvDetail.ScrollBars = ScrollBars.Vertical;
            txtDrvDetail.Dock = DockStyle.Fill;
            txtDrvDetail.Font = a.FontBase;
            txtDrvDetail.Text = a.T("drivers.detailEmpty");
            detailPanel.Controls.Add(txtDrvDetail);

            btnDrvOpenDir = new Button();
            btnDrvOpenDir.Text = a.T("drivers.openDir");
            btnDrvOpenDir.Size = new Size(124, 28);
            btnDrvOpenDir.Location = new Point(600, 10);
            btnDrvOpenDir.Enabled = false;
            detailPanel.Controls.Add(btnDrvOpenDir);
            detailPanel.Resize += delegate
            {
                try
                {
                    btnDrvOpenDir.Location = new Point(detailPanel.Width - btnDrvOpenDir.Width - 12, 10);
                }
                catch { }
            };

            lvDrv = new ListView();
            lvDrv.Dock = DockStyle.Fill;
            lvDrv.View = View.Details;
            lvDrv.CheckBoxes = true;
            lvDrv.FullRowSelect = true;
            lvDrv.HideSelection = false;
            lvDrv.MultiSelect = false;
            lvDrv.BorderStyle = BorderStyle.FixedSingle;
            lvDrv.Columns.Add(a.T("drivers.colPublished"), 88);
            lvDrv.Columns.Add(a.T("drivers.colOriginal"), 150);
            lvDrv.Columns.Add(a.T("drivers.colProvider"), 170);
            lvDrv.Columns.Add(a.T("drivers.colClass"), 96);
            lvDrv.Columns.Add(a.T("drivers.colVersion"), 84);
            lvDrv.Columns.Add(a.T("drivers.colDate"), 84);
            lvDrv.Columns.Add(a.T("drivers.colSize"), 76, HorizontalAlignment.Right);
            lvDrv.Columns.Add(a.T("drivers.colState"), 136);
            a.AddListViewHeaderTheme(lvDrv);
            lvDrv.Resize += delegate { FitColumns(); };

            body.Controls.Add(lvDrv);
            body.Controls.Add(detailPanel);
            body.Controls.SetChildIndex(lvDrv, 0);
            body.Controls.SetChildIndex(detailPanel, 1);

            Root.Controls.Add(top);
            Root.Controls.Add(spacer);
            Root.Controls.Add(strip);
            Root.Controls.Add(bottom);
            Root.Controls.Add(body);
            Root.Controls.SetChildIndex(body, 0);
            Root.Controls.SetChildIndex(bottom, 1);
            Root.Controls.SetChildIndex(strip, 2);
            Root.Controls.SetChildIndex(spacer, 3);
            Root.Controls.SetChildIndex(top, 4);

            // --- events
            lvDrv.ItemCheck += OnItemCheck;
            lvDrv.SelectedIndexChanged += delegate
            {
                if (rendering || busy) return;
                try { UpdateDetail(); UpdateButtons(); }
                catch (Exception ex) { a.LogStart("drivers select error: " + ex.Message); }
            };
            txtDrvSearch.TextChanged += delegate
            {
                if (rendering || busy) return;
                try { RebuildList(); }
                catch (Exception ex) { a.LogStart("drivers filter error: " + ex.Message); }
            };
            chkDrvUnusedOnly.CheckedChanged += delegate
            {
                if (rendering || busy) return;
                try { RebuildList(); }
                catch (Exception ex) { a.LogStart("drivers filter error: " + ex.Message); }
            };
            btnDrvRefresh.Click += delegate
            {
                try { if (!busy) ReloadPackages(); }
                catch (Exception ex) { a.LogStart("drivers refresh error: " + ex.Message); }
            };
            btnDrvOld.Click += delegate
            {
                try { SelectOld(); }
                catch (Exception ex) { a.LogStart("drivers select old error: " + ex.Message); }
            };
            btnDrvUnused.Click += delegate
            {
                try { SelectUnused(); }
                catch (Exception ex) { a.LogStart("drivers select unused error: " + ex.Message); }
            };
            btnDrvNone.Click += delegate
            {
                try
                {
                    if (busy) return;
                    checkedMap.Clear();
                    RebuildList();
                }
                catch (Exception ex) { a.LogStart("drivers clear selection error: " + ex.Message); }
            };
            btnDrvExport.Click += delegate
            {
                try { ExportSelected(); }
                catch (Exception ex) { a.LogStart("drivers export error: " + ex.Message); }
            };
            btnDrvRestore.Click += delegate
            {
                try { RestoreFromBackup(); }
                catch (Exception ex) { a.LogStart("drivers restore error: " + ex.Message); }
            };
            btnDrvInstall.Click += delegate
            {
                try { InstallFromInf(); }
                catch (Exception ex) { a.LogStart("drivers install error: " + ex.Message); }
            };
            btnDrvOpenDir.Click += delegate
            {
                try
                {
                    DriverPackage p = SelectedPackage();
                    if (p != null && p.Folder.Length > 0) a.OpenPath(p.Folder);
                }
                catch (Exception ex) { a.LogStart("drivers open folder error: " + ex.Message); }
            };
            btnDrvDelete.Click += delegate
            {
                try { DeleteSelected(); }
                catch (Exception ex) { a.LogStart("drivers delete error: " + ex.Message); }
            };

            UpdateRestorePointOption();
            chkDrvRestorePt.Checked = restorePointAvailable;
            UpdateSummary();
        }

        /// <summary>Enable / label the restore-point option according to system protection availability.</summary>
        private void UpdateRestorePointOption()
        {
            if (chkDrvRestorePt == null) return;
            string reason;
            restorePointAvailable = DriverStore.CanCreateRestorePoint(out reason);
            if (restorePointAvailable)
            {
                chkDrvRestorePt.Text = a.T("drivers.restorePointBefore");
                chkDrvRestorePt.Enabled = !busy;
            }
            else
            {
                chkDrvRestorePt.Text = a.T("drivers.restorePointUnavailable");
                chkDrvRestorePt.Checked = false;
                chkDrvRestorePt.Enabled = false;
            }
        }

        // ---------------------------------------------------------------- page show

        public void OnShow()
        {
            UpdateRestorePointOption();
            if (!loaded) ReloadPackages();
            else { UpdateSummary(); UpdateDetail(); }
            a.UpdateHeaderInfo();
        }

        // ---------------------------------------------------------------- loading

        private void ReloadPackages()
        {
            if (busy) return;
            int gen = ++loadGen;
            SetBusy(true);
            a.SetStatus(a.T("drivers.scanning"));
            UiAsync.Run(a.Form, delegate()
            {
                List<DriverPackage> list = new List<DriverPackage>();
                string errText = "";
                try
                {
                    List<DriverPackage> raw = DriverStore.Enumerate();
                    if (raw != null) list = raw;
                }
                catch (Exception ex)
                {
                    errText = ex.Message;
                }
                string err = errText;
                UiAsync.Post(a.Form, delegate()
                {
                    if (gen != loadGen) return;
                    SetBusy(false);
                    if (err.Length > 0)
                    {
                        a.LogStart("drivers enum error: " + err);
                        a.SetStatus(a.T("drivers.enumFailed"));
                        return;
                    }
                    packages = list;
                    loaded = true;
                    HashSet<string> present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (DriverPackage p in packages) present.Add(p.PublishedName);
                    List<string> keys = new List<string>(checkedMap.Keys);
                    foreach (string k in keys)
                    {
                        if (!present.Contains(k)) checkedMap.Remove(k);
                    }
                    RebuildList();
                    if (packages.Count == 0) a.SetStatus(a.T("drivers.emptyList"));
                    else a.SetStatus(string.Format(a.T("drivers.loaded"), packages.Count, App.FormatSize(TotalMB())));
                });
            }, delegate(Exception ex)
            {
                UiAsync.Post(a.Form, delegate()
                {
                    if (gen != loadGen) return;
                    SetBusy(false);
                    a.LogStart("drivers enum error: " + ex.Message);
                    a.SetStatus(a.T("drivers.enumFailed"));
                });
            });
        }

        private double TotalMB()
        {
            long total = 0;
            foreach (DriverPackage p in packages) total += p.SizeBytes;
            return total / 1048576.0;
        }

        // ---------------------------------------------------------------- list rendering

        private void RebuildList()
        {
            if (lvDrv == null) return;
            rendering = true;
            lvDrv.BeginUpdate();
            try
            {
                lvDrv.Items.Clear();
                string q = (txtDrvSearch.Text ?? "").Trim().ToLowerInvariant();
                bool onlyUnused = chkDrvUnusedOnly.Checked;
                HashSet<string> visible = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (DriverPackage p in packages)
                {
                    if (onlyUnused && (p.InUse || p.Blocked)) continue;
                    if (q.Length > 0 && !Matches(p, q)) continue;
                    visible.Add(p.PublishedName);
                    ListViewItem row = new ListViewItem(p.PublishedName);
                    row.Tag = new RowTag(p);
                    row.SubItems.Add(p.OriginalName);
                    row.SubItems.Add(p.Provider);
                    row.SubItems.Add(ClassLabel(p.ClassName));
                    row.SubItems.Add(p.Version);
                    row.SubItems.Add(p.Date);
                    row.SubItems.Add(App.FormatSize(p.SizeBytes / 1048576.0));
                    row.SubItems.Add(StateLabel(p));
                    if (p.Blocked) row.ForeColor = a.P("muted");
                    lvDrv.Items.Add(row);
                    bool chk;
                    if (checkedMap.TryGetValue(p.PublishedName, out chk) && chk) row.Checked = true;
                }
                // hidden rows must never stay selected for deletion
                List<string> keys = new List<string>(checkedMap.Keys);
                foreach (string k in keys)
                {
                    if (!visible.Contains(k)) checkedMap.Remove(k);
                }
            }
            catch (Exception ex)
            {
                a.LogStart("drivers rebuild error: " + ex.Message);
            }
            finally
            {
                lvDrv.EndUpdate();
                rendering = false;
            }
            UpdateSummary();
            UpdateDetail();
        }

        private bool Matches(DriverPackage p, string q)
        {
            if (p.PublishedName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (p.OriginalName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (p.Provider.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (p.ClassName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            foreach (string d in p.Devices)
            {
                if (d.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        /// <summary>Stretch the columns to fill the list so the themed header never shows a white gap.</summary>
        private void FitColumns()
        {
            if (lvDrv == null || lvDrv.Columns.Count < 8) return;
            try
            {
                int[] w = new int[] { 88, 150, 170, 96, 84, 84, 76, 136 };
                int[] cap = new int[] { 0, 70, 60, 40, 0, 0, 0, 60 };
                int extra = lvDrv.ClientSize.Width - 884 - 18;
                if (extra > 0)
                {
                    // state column first (device state text is the longest), then provider, original, class
                    int[] order = new int[] { 7, 2, 1, 3 };
                    foreach (int idx in order)
                    {
                        if (extra <= 0) break;
                        int add = Math.Min(cap[idx], extra);
                        w[idx] += add;
                        extra -= add;
                    }
                    if (extra > 0) w[2] += extra;
                }
                for (int i = 0; i < 8; i++)
                {
                    if (lvDrv.Columns[i].Width != w[i]) lvDrv.Columns[i].Width = w[i];
                }
            }
            catch { }
        }

        private string ClassLabel(string cls)
        {
            if (string.IsNullOrEmpty(cls)) return "";
            if (cls.IndexOf('.') >= 0) return cls;
            return a.TOr("drivers.classNames." + cls, cls);
        }

        private string StateLabel(DriverPackage p)
        {
            string text;
            if (p.Blocked) text = a.T("drivers.stateBlocked");
            else if (p.StartedDevices > 0) text = a.T("drivers.stateInUse");
            else if (p.Devices.Count > 0) text = a.T("drivers.stateBoundIdle");
            else text = a.T("drivers.stateUnused");
            if (p.IsOld) text = text + a.T("drivers.oldSuffix");
            return text;
        }

        // ---------------------------------------------------------------- selection and details

        private DriverPackage SelectedPackage()
        {
            if (lvDrv == null || lvDrv.SelectedItems.Count == 0) return null;
            RowTag t = lvDrv.SelectedItems[0].Tag as RowTag;
            if (t == null) return null;
            return t.Pkg;
        }

        private int CheckedCount()
        {
            int n = 0;
            foreach (KeyValuePair<string, bool> kv in checkedMap)
            {
                if (kv.Value) n++;
            }
            return n;
        }

        private List<DriverPackage> CheckedPackages()
        {
            List<DriverPackage> sel = new List<DriverPackage>();
            foreach (DriverPackage p in packages)
            {
                bool c;
                if (checkedMap.TryGetValue(p.PublishedName, out c) && c) sel.Add(p);
            }
            return sel;
        }

        private void OnItemCheck(object sender, ItemCheckEventArgs e)
        {
            if (rendering) return;
            try
            {
                if (e.Index < 0 || e.Index >= lvDrv.Items.Count) return;
                ListViewItem it = lvDrv.Items[e.Index];
                RowTag t = it.Tag as RowTag;
                if (t == null || t.Pkg == null) return;
                bool want = e.NewValue == CheckState.Checked;
                if (want && t.Pkg.Blocked)
                {
                    e.NewValue = e.CurrentValue;
                    a.ShowMsg(a.T("drivers.blockedMsg"), "warn");
                    return;
                }
                if (want) checkedMap[t.Pkg.PublishedName] = true;
                else checkedMap.Remove(t.Pkg.PublishedName);
                UpdateSummary();
            }
            catch (Exception ex) { a.LogStart("drivers check error: " + ex.Message); }
        }

        private void UpdateSummary()
        {
            if (lblDrvSummary == null) return;
            long total = 0;
            foreach (DriverPackage p in packages) total += p.SizeBytes;
            int sel = 0;
            long selBytes = 0;
            foreach (DriverPackage p in packages)
            {
                bool c;
                if (checkedMap.TryGetValue(p.PublishedName, out c) && c)
                {
                    sel++;
                    selBytes += p.SizeBytes;
                }
            }
            lblDrvSummary.Text = string.Format(a.T("drivers.summary"), packages.Count, App.FormatSize(total / 1048576.0), sel, App.FormatSize(selBytes / 1048576.0));
            if (btnDrvDelete != null) btnDrvDelete.Text = string.Format(a.T("drivers.deleteButton"), sel);
            UpdateButtons();
        }

        private void UpdateButtons()
        {
            bool has = CheckedCount() > 0 && !busy;
            if (btnDrvDelete != null) btnDrvDelete.Enabled = has;
            if (btnDrvExport != null) btnDrvExport.Enabled = has;
            if (btnDrvNone != null) btnDrvNone.Enabled = has;
            if (btnDrvOpenDir != null)
            {
                DriverPackage p = SelectedPackage();
                btnDrvOpenDir.Enabled = p != null && p.Folder.Length > 0;
            }
        }

        private void SetBusy(bool b)
        {
            busy = b;
            try { if (a.Form != null) a.Form.Cursor = b ? Cursors.WaitCursor : Cursors.Default; }
            catch { }
            bool en = !b;
            if (btnDrvRefresh != null) btnDrvRefresh.Enabled = en;
            if (btnDrvOld != null) btnDrvOld.Enabled = en;
            if (btnDrvUnused != null) btnDrvUnused.Enabled = en;
            if (btnDrvRestore != null) btnDrvRestore.Enabled = en;
            if (btnDrvInstall != null) btnDrvInstall.Enabled = en;
            if (chkDrvForce != null) chkDrvForce.Enabled = en;
            if (chkDrvBackup != null) chkDrvBackup.Enabled = en;
            if (chkDrvRestorePt != null) chkDrvRestorePt.Enabled = en && restorePointAvailable;
            if (txtDrvSearch != null) txtDrvSearch.Enabled = en;
            if (chkDrvUnusedOnly != null) chkDrvUnusedOnly.Enabled = en;
            if (lvDrv != null) lvDrv.Enabled = en;
            UpdateButtons();
        }

        private void UpdateDetail()
        {
            if (txtDrvDetail == null) return;
            DriverPackage p = SelectedPackage();
            if (p == null)
            {
                txtDrvDetail.Text = a.T("drivers.detailEmpty");
                if (btnDrvOpenDir != null) btnDrvOpenDir.Enabled = false;
                return;
            }
            List<string> lines = new List<string>();
            lines.Add(string.Format(a.T("drivers.detailTitle"), p.PublishedName, p.OriginalName, App.FormatSize(p.SizeBytes / 1048576.0)));
            lines.Add(string.Format(a.T("drivers.detailRow1"), p.Provider, ClassLabel(p.ClassName), p.Version, p.Date));
            string attr = p.CatalogAttr.Length > 0 ? p.CatalogAttr : "-";
            if (p.WhcpVersion.Length > 0 && !string.Equals(p.WhcpVersion, "Unknown", StringComparison.OrdinalIgnoreCase)) attr += "  |  WHCP " + p.WhcpVersion;
            if (p.ExtensionId.Length > 0) attr += "  |  " + p.ExtensionId;
            lines.Add(string.Format(a.T("drivers.detailRow2"), attr, p.Signer));
            lines.Add(string.Format(a.T("drivers.detailState"), StateLabel(p)));
            if (p.Devices.Count > 0) lines.Add(string.Format(a.T("drivers.detailDevices"), string.Join("; ", p.Devices.ToArray())));
            else lines.Add(a.T("drivers.detailNoDevices"));
            if (p.Folder.Length > 0) lines.Add(string.Format(a.T("drivers.detailFolder"), p.Folder));
            else lines.Add(a.T("drivers.detailNoFolder"));
            txtDrvDetail.Text = string.Join("\r\n", lines.ToArray());
            if (btnDrvOpenDir != null) btnDrvOpenDir.Enabled = p.Folder.Length > 0;
        }

        // ---------------------------------------------------------------- quick selection

        private void ClearFilters()
        {
            rendering = true;
            txtDrvSearch.Text = "";
            chkDrvUnusedOnly.Checked = false;
            rendering = false;
        }

        private void SelectOld()
        {
            if (busy) return;
            ClearFilters();
            checkedMap.Clear();
            int n = 0;
            long bytes = 0;
            foreach (DriverPackage p in packages)
            {
                if (!p.IsOld || p.InUse || p.Blocked) continue;
                checkedMap[p.PublishedName] = true;
                n++;
                bytes += p.SizeBytes;
            }
            RebuildList();
            if (n == 0) a.ShowMsg(a.T("drivers.oldNone"), "info");
            else a.SetStatus(string.Format(a.T("drivers.oldSelected"), n, App.FormatSize(bytes / 1048576.0)));
        }

        private void SelectUnused()
        {
            if (busy) return;
            DialogResult r = MessageBox.Show(a.Form, a.T("drivers.unusedWarn"), a.Form.Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (r != DialogResult.Yes) return;
            ClearFilters();
            checkedMap.Clear();
            int n = 0;
            long bytes = 0;
            foreach (DriverPackage p in packages)
            {
                if (p.InUse || p.Blocked) continue;
                checkedMap[p.PublishedName] = true;
                n++;
                bytes += p.SizeBytes;
            }
            RebuildList();
            if (n == 0) a.ShowMsg(a.T("drivers.unusedNone"), "info");
            else a.SetStatus(string.Format(a.T("drivers.unusedSelected"), n, App.FormatSize(bytes / 1048576.0)) + "  " + a.T("drivers.unusedReminder"));
        }

        // ---------------------------------------------------------------- export

        private void ExportSelected()
        {
            if (busy) return;
            List<DriverPackage> sel = CheckedPackages();
            if (sel.Count == 0) { a.ShowMsg(a.T("drivers.noneSelected"), "info"); return; }
            FolderBrowserDialog dlg = new FolderBrowserDialog();
            dlg.Description = a.T("drivers.exportPick");
            dlg.ShowNewFolderButton = true;
            string def = Path.Combine(a.Here, "backups\\drivers");
            try
            {
                if (!Directory.Exists(def)) Directory.CreateDirectory(def);
                dlg.SelectedPath = def;
            }
            catch { }
            if (dlg.ShowDialog(a.Form) != DialogResult.OK) return;
            string target = dlg.SelectedPath ?? "";
            if (target.Length == 0) return;
            int ok = 0;
            List<string> failLines = new List<string>();
            List<string> logLines = new List<string>();
            logLines.Add("==== CleanC driver export " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " -> " + target + " ====");
            int total = sel.Count;
            SetBusy(true);
            UpdateSummary();
            a.SetProgress(0, total);
            UiAsync.Run(a.Form, delegate()
            {
                int okN = 0;
                List<string> fl = new List<string>();
                int i = 0;
                foreach (DriverPackage p in sel)
                {
                    i++;
                    int idx = i;
                    DriverPackage cur = p;
                    UiAsync.Post(a.Form, delegate()
                    {
                        a.SetProgress(idx, total);
                        a.SetStatus(string.Format(a.T("drivers.exporting"), idx, total) + "  " + cur.PublishedName);
                    });
                    string sub = Path.Combine(target, SubFolderName(p));
                    string output;
                    if (DriverStore.ExportPackage(p.PublishedName, sub, out output))
                    {
                        okN++;
                        logLines.Add("[" + p.PublishedName + "] exported -> " + sub);
                    }
                    else
                    {
                        string why = DriverStore.LastLine(output);
                        fl.Add(p.PublishedName + ": " + why);
                        logLines.Add("[" + p.PublishedName + "] export FAILED: " + why);
                    }
                }
                int okv = okN;
                UiAsync.Post(a.Form, delegate()
                {
                    a.ResetProgress();
                    AppendLog(logLines);
                    SetBusy(false);
                    RebuildList();
                    string msg = string.Format(a.T("drivers.exportDone"), okv, fl.Count, target);
                    if (fl.Count > 0) msg += "\r\n\r\n" + string.Join("\r\n", FirstLines(fl, 8).ToArray());
                    a.ShowMsg(msg, fl.Count > 0 ? "warn" : "info");
                });
            }, delegate(Exception ex)
            {
                UiAsync.Post(a.Form, delegate()
                {
                    a.ResetProgress();
                    SetBusy(false);
                    a.LogStart("drivers export error: " + ex.Message);
                    a.ShowMsg(ex.Message, "error");
                });
            });
        }

        private static string SubFolderName(DriverPackage p)
        {
            string orig = p.OriginalName ?? "";
            if (orig.EndsWith(".inf", StringComparison.OrdinalIgnoreCase)) orig = orig.Substring(0, orig.Length - 4);
            string raw = p.PublishedName + "_" + orig;
            string r = "";
            foreach (char c in raw)
            {
                bool bad = c < 32;
                foreach (char ic in Path.GetInvalidFileNameChars())
                {
                    if (c == ic) { bad = true; break; }
                }
                r += bad ? '_' : c;
            }
            return r.Trim();
        }

        // ---------------------------------------------------------------- restore from backup

        private void RestoreFromBackup()
        {
            if (busy) return;
            string root = Path.Combine(a.Here, "backups\\drivers");
            if (!Directory.Exists(root) || CollectBackupDirs(root).Count == 0)
            {
                a.ShowMsg(a.T("drivers.restoreNoBackups"), "info");
                return;
            }
            FolderBrowserDialog dlg = new FolderBrowserDialog();
            dlg.Description = a.T("drivers.restorePick");
            dlg.ShowNewFolderButton = false;
            dlg.SelectedPath = root;
            if (dlg.ShowDialog() != DialogResult.OK) return;
            List<string> dirs = CollectBackupDirs(dlg.SelectedPath);
            if (dirs.Count == 0) { a.ShowMsg(a.T("drivers.restoreNone"), "warn"); return; }
            List<string> preview = new List<string>();
            for (int i = 0; i < dirs.Count && i < 8; i++) preview.Add("  " + Path.GetFileName(dirs[i]));
            if (dirs.Count > 8) preview.Add("  ...");
            string msg = string.Format(a.T("drivers.restoreConfirm"), dirs.Count) + "\r\n\r\n" + string.Join("\r\n", preview.ToArray()) + "\r\n\r\n" + a.T("drivers.restoreNote");
            if (!ConfirmDefaultNo(msg)) return;

            string picked = dlg.SelectedPath ?? "";
            string restoreFailedTxt = a.T("drivers.restoreFailed");
            int total = dirs.Count;
            SetBusy(true);
            UpdateSummary();
            a.SetProgress(0, total);
            UiAsync.Run(a.Form, delegate()
            {
                List<string> failLines = new List<string>();
                List<string> logLines = new List<string>();
                List<string> okDirs = new List<string>();
                logLines.Add("==== CleanC driver restore " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " <- " + picked + " ====");
                int step = 0;
                foreach (string d in dirs)
                {
                    step++;
                    int idx = step;
                    string dn = Path.GetFileName(d);
                    UiAsync.Post(a.Form, delegate()
                    {
                        a.SetProgress(idx, total);
                        a.SetStatus(string.Format(a.T("drivers.restoring"), idx, total) + "  " + dn);
                    });
                    string output;
                    if (DriverStore.AddPackage(d, out output))
                    {
                        okDirs.Add(d);
                        logLines.Add("[" + dn + "] restored");
                    }
                    else
                    {
                        string why = DriverStore.LastLine(output);
                        failLines.Add(dn + " " + restoreFailedTxt + (why.Length > 0 ? ": " + why : ""));
                        logLines.Add("[" + dn + "] FAILED: " + why);
                    }
                }
                List<DriverPackage> after = null;
                try { after = DriverStore.Enumerate(); } catch { after = null; }
                int okN = okDirs.Count;
                List<DriverPackage> afterList = after;
                UiAsync.Post(a.Form, delegate()
                {
                    a.ResetProgress();
                    AppendLog(logLines);
                    if (afterList != null)
                    {
                        packages = afterList;
                        loaded = true;
                    }
                    SetBusy(false);
                    RebuildList();
                    a.UpdateHeaderInfo();
                    StringBuilder res = new StringBuilder();
                    res.Append(string.Format(a.T("drivers.restoreDone"), okN, failLines.Count));
                    if (failLines.Count > 0) res.Append("\r\n\r\n" + string.Join("\r\n", FirstLines(failLines, 8).ToArray()));
                    a.ShowMsg(res.ToString(), failLines.Count > 0 ? "warn" : "info");
                });
            }, delegate(Exception ex)
            {
                UiAsync.Post(a.Form, delegate()
                {
                    a.ResetProgress();
                    SetBusy(false);
                    a.LogStart("drivers restore error: " + ex.Message);
                    a.ShowMsg(ex.Message, "error");
                });
            });
        }

        /// <summary>
        /// Package folders inside a backup location: the folder itself when it holds *.inf files,
        /// otherwise its sub folders (one or two levels: backups\drivers\&lt;stamp&gt;\&lt;pkg&gt;).
        /// </summary>
        private static List<string> CollectBackupDirs(string root)
        {
            List<string> res = new List<string>();
            try
            {
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return res;
                if (Directory.GetFiles(root, "*.inf").Length > 0) { res.Add(root); return res; }
                foreach (string d in Directory.GetDirectories(root))
                {
                    if (Directory.GetFiles(d, "*.inf").Length > 0) { res.Add(d); continue; }
                    foreach (string d2 in Directory.GetDirectories(d))
                    {
                        if (Directory.GetFiles(d2, "*.inf").Length > 0) res.Add(d2);
                    }
                }
            }
            catch { }
            res.Sort(StringComparer.OrdinalIgnoreCase);
            return res;
        }

        // ---------------------------------------------------------------- install from INF

        private void InstallFromInf()
        {
            if (busy) return;
            OpenFileDialog dlg = new OpenFileDialog();
            dlg.Title = a.T("drivers.installPick");
            dlg.Filter = a.T("drivers.installFilter");
            dlg.CheckFileExists = true;
            dlg.Multiselect = false;
            if (dlg.ShowDialog() != DialogResult.OK) return;
            string inf = dlg.FileName;
            string name = Path.GetFileName(inf);
            string msg = string.Format(a.T("drivers.installConfirm"), inf) + "\r\n\r\n" + a.T("drivers.installNote");
            if (!ConfirmDefaultNo(msg)) return;

            SetBusy(true);
            UpdateSummary();
            a.SetStatus(a.T("drivers.installing") + "  " + name);
            UiAsync.Run(a.Form, delegate()
            {
                string output;
                bool ok;
                try { ok = DriverStore.AddInf(inf, out output); }
                catch (Exception ex) { ok = false; output = ex.Message; }
                string why = DriverStore.LastLine(output);
                List<DriverPackage> after = null;
                try { after = DriverStore.Enumerate(); } catch { after = null; }
                bool okv = ok;
                string whyv = why;
                List<DriverPackage> afterList = after;
                UiAsync.Post(a.Form, delegate()
                {
                    a.ResetProgress();
                    List<string> logLines = new List<string>();
                    logLines.Add("==== CleanC driver install " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " <- " + inf + " ====");
                    logLines.Add(okv ? "[" + name + "] installed" : "[" + name + "] FAILED: " + whyv);
                    AppendLog(logLines);
                    if (afterList != null)
                    {
                        packages = afterList;
                        loaded = true;
                    }
                    SetBusy(false);
                    RebuildList();
                    a.UpdateHeaderInfo();
                    if (okv) a.ShowMsg(string.Format(a.T("drivers.installDone"), name, packages.Count), "info");
                    else a.ShowMsg(a.T("drivers.installFailed") + "\r\n\r\n" + name + (whyv.Length > 0 ? "\r\n" + whyv : ""), "warn");
                });
            }, delegate(Exception ex)
            {
                UiAsync.Post(a.Form, delegate()
                {
                    a.ResetProgress();
                    SetBusy(false);
                    a.LogStart("drivers install error: " + ex.Message);
                    a.ShowMsg(ex.Message, "error");
                });
            });
        }

        // ---------------------------------------------------------------- delete

        private void DeleteSelected()
        {
            if (busy) return;
            List<DriverPackage> sel = CheckedPackages();
            if (sel.Count == 0) { a.ShowMsg(a.T("drivers.noneSelected"), "info"); return; }
            bool force = chkDrvForce.Checked;
            bool backup = chkDrvBackup.Checked;
            bool restorePoint = chkDrvRestorePt.Checked && restorePointAvailable;
            int inUse = 0;
            int inUseStarted = 0;
            int inUseIdle = 0;
            double totalMB = 0;
            foreach (DriverPackage p in sel)
            {
                if (p.InUse)
                {
                    inUse++;
                    if (p.StartedDevices > 0) inUseStarted++;
                    else inUseIdle++;
                }
                totalMB += p.SizeBytes / 1048576.0;
            }
            if (inUse > 0 && !force)
            {
                a.ShowMsg(string.Format(a.T("drivers.inUseBlocked"), inUse), "warn");
                return;
            }
            List<string> preview = new List<string>();
            for (int i = 0; i < sel.Count && i < 8; i++)
            {
                preview.Add("  " + sel[i].PublishedName + "  (" + sel[i].OriginalName + ", " + App.FormatSize(sel[i].SizeBytes / 1048576.0) + ")");
            }
            if (sel.Count > 8) preview.Add("  ...");
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            string backupRoot = Path.Combine(a.Here, "backups\\drivers\\" + stamp);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(string.Format(a.T("drivers.confirmDelete"), sel.Count, App.FormatSize(totalMB)));
            sb.AppendLine();
            sb.AppendLine(string.Join("\r\n", preview.ToArray()));
            sb.AppendLine();
            if (inUse > 0) sb.AppendLine(string.Format(a.T("drivers.confirmForce"), inUse, inUseStarted, inUseIdle));
            if (backup) sb.AppendLine(string.Format(a.T("drivers.confirmBackup"), backupRoot));
            else sb.AppendLine(a.T("drivers.confirmNoBackup"));
            if (restorePointAvailable)
            {
                if (restorePoint) sb.AppendLine(a.T("drivers.confirmRestorePoint"));
                else sb.AppendLine(a.T("drivers.confirmNoRestorePoint"));
            }
            if (!ConfirmDefaultNo(sb.ToString())) return;

            int total = sel.Count;
            string backupFailedTxt = a.T("drivers.backupFailed");
            string deleteFailedTxt = a.T("drivers.deleteFailed");
            SetBusy(true);
            UpdateSummary();
            a.SetProgress(0, total);
            UiAsync.Run(a.Form, delegate()
            {
                List<DriverPackage> tried = new List<DriverPackage>();
                List<string> failLines = new List<string>();
                Dictionary<string, string> lastOut = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                List<string> logLines = new List<string>();
                logLines.Add("==== CleanC driver delete " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ====");
                string rpErr = "";
                if (restorePoint)
                {
                    UiAsync.Post(a.Form, delegate() { a.SetStatus(a.T("drivers.restorePointCreating")); });
                    string rpOut;
                    bool rpOk;
                    try { rpOk = DriverStore.CreateRestorePoint("CleanC: before deleting " + total + " driver package(s)", out rpOut); }
                    catch (Exception ex) { rpOk = false; rpOut = ex.Message; }
                    if (rpOk)
                    {
                        logLines.Add("[restore point] created");
                    }
                    else
                    {
                        rpErr = DriverStore.LastLine(rpOut);
                        if (rpErr.Length == 0) rpErr = "unknown error";
                        logLines.Add("[restore point] FAILED: " + rpErr);
                    }
                }
                int step = 0;
                foreach (DriverPackage p in sel)
                {
                    step++;
                    int idx = step;
                    DriverPackage cur = p;
                    UiAsync.Post(a.Form, delegate()
                    {
                        a.SetProgress(idx, total);
                        a.SetStatus(string.Format(a.T("drivers.deleting"), idx, total) + "  " + cur.PublishedName);
                    });
                    string output = "";
                    if (backup)
                    {
                        string bdir = Path.Combine(backupRoot, SubFolderName(p));
                        if (!DriverStore.ExportPackage(p.PublishedName, bdir, out output))
                        {
                            string why = DriverStore.LastLine(output);
                            failLines.Add(p.PublishedName + " " + backupFailedTxt + ": " + why);
                            logLines.Add("[" + p.PublishedName + "] backup FAILED, not deleted: " + why);
                            continue;
                        }
                    }
                    tried.Add(p);
                    bool delOk = DriverStore.DeletePackage(p.PublishedName, force, out output);
                    lastOut[p.PublishedName] = DriverStore.LastLine(output);
                    if (!delOk) logLines.Add("[" + p.PublishedName + "] pnputil reported failure: " + lastOut[p.PublishedName]);
                }
                // verify against a fresh enumeration (a package is gone only when pnputil no longer lists it)
                List<DriverPackage> after = new List<DriverPackage>();
                string enumErr = "";
                try { after = DriverStore.Enumerate(); } catch (Exception ex) { enumErr = ex.Message; }
                HashSet<string> remain = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (DriverPackage p in after) remain.Add(p.PublishedName);
                int okN = 0;
                double freedMB = 0;
                foreach (DriverPackage p in tried)
                {
                    if (remain.Contains(p.PublishedName))
                    {
                        string why;
                        if (!lastOut.TryGetValue(p.PublishedName, out why)) why = "";
                        failLines.Add(p.PublishedName + " " + deleteFailedTxt + (why.Length > 0 ? ": " + why : ""));
                        logLines.Add("[" + p.PublishedName + "] still present after delete");
                    }
                    else
                    {
                        okN++;
                        freedMB += p.SizeBytes / 1048576.0;
                        logLines.Add("[" + p.PublishedName + "] deleted (" + p.OriginalName + ", " + App.FormatSize(p.SizeBytes / 1048576.0) + (p.InUse ? " in-use" : "") + ")");
                    }
                }
                int okv = okN;
                double freedv = freedMB;
                string rpErrV = rpErr;
                string enumErrV = enumErr;
                List<DriverPackage> afterList = after;
                UiAsync.Post(a.Form, delegate()
                {
                    a.ResetProgress();
                    AppendLog(logLines);
                    if (enumErrV.Length == 0)
                    {
                        packages = afterList;
                        loaded = true;
                    }
                    else a.LogStart("drivers enum error: " + enumErrV);
                    checkedMap.Clear();
                    SetBusy(false);
                    RebuildList();
                    a.UpdateHeaderInfo();
                    StringBuilder res = new StringBuilder();
                    res.Append(string.Format(a.T("drivers.deleteDone"), okv, failLines.Count, App.FormatSize(freedv)));
                    if (backup && okv > 0) res.Append("\r\n" + string.Format(a.T("drivers.backupDir"), backupRoot));
                    if (restorePoint && rpErrV.Length > 0) res.Append("\r\n" + string.Format(a.T("drivers.restorePointFailed"), rpErrV));
                    if (failLines.Count > 0) res.Append("\r\n\r\n" + string.Join("\r\n", FirstLines(failLines, 8).ToArray()));
                    a.ShowMsg(res.ToString(), failLines.Count > 0 ? "warn" : "info");
                });
            }, delegate(Exception ex)
            {
                UiAsync.Post(a.Form, delegate()
                {
                    a.ResetProgress();
                    SetBusy(false);
                    a.LogStart("drivers delete error: " + ex.Message);
                    a.ShowMsg(ex.Message, "error");
                });
            });
        }

        private static List<string> FirstLines(List<string> lines, int max)
        {
            List<string> r = new List<string>();
            for (int i = 0; i < lines.Count && i < max; i++) r.Add(lines[i]);
            if (lines.Count > max) r.Add("...");
            return r;
        }

        private bool ConfirmDefaultNo(string text)
        {
            return MessageBox.Show(a.Form, text, a.Form.Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        private void AppendLog(List<string> lines)
        {
            try
            {
                File.AppendAllText(a.LogPath, string.Join("\r\n", lines.ToArray()) + "\r\n", new UTF8Encoding(true));
            }
            catch { }
        }
    }
}
