// CleanC PageDrives.cs -- "Other drives" page: inspect non-system drive top folders, clean
// leftover templates (recycle bin, old installers, Steam downloading caches ...).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace CleanC
{
    public class DrivesPage
    {
        // ListViewItem.Tag payloads (string Tags are reserved for App theme roles).
        private class RuleRow
        {
            public Rule Item;
            public RuleRow(Rule item) { Item = item; }
        }

        private class FolderRow
        {
            public string Path;
            public FolderRow(string path) { Path = path; }
        }

        private readonly App a;
        public Panel Root;

        private List<DriveEntry> drives = new List<DriveEntry>();
        private string driveCurrent = "";
        private List<Rule> driveRules = new List<Rule>();
        private Dictionary<string, bool> driveChecked = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, double> driveSizes = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, bool> driveKnown = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private bool driveScanned = false;
        private bool driveRendering = false;
        private bool driveBusy = false;
        private List<string> driveFolders = new List<string>();

        private ComboBox cmbDrive = null;
        private Panel tplBar = null;
        private Label lblTplCap = null;
        private Button btnTplClean = null;
        private ListView foldList = null;
        private ListView tplList = null;

        // ---------------------------------------------------------------- construction

        public DrivesPage(App a)
        {
            this.a = a;

            Root = new Panel();
            Root.Dock = DockStyle.Fill;
            Root.Visible = false;
            a.ContentHost.Controls.Add(Root);
            a.PagePanels["drives"] = Root;

            Panel tbDrives = new Panel();
            tbDrives.Dock = DockStyle.Top;
            tbDrives.Height = 46;
            tbDrives.Tag = "card";
            Root.Controls.Add(tbDrives);

            Label lblDrivesTitle = new Label();
            lblDrivesTitle.Text = a.T("drives.title");
            lblDrivesTitle.Font = a.FontBoldBig;
            lblDrivesTitle.Location = new Point(14, 10);
            lblDrivesTitle.Size = new Size(300, 26);
            tbDrives.Controls.Add(lblDrivesTitle);

            Panel pDrivesBtns = new Panel();
            pDrivesBtns.Dock = DockStyle.Right;
            pDrivesBtns.Width = 480;
            tbDrives.Controls.Add(pDrivesBtns);

            Label lblDrivePick = new Label();
            lblDrivePick.Text = a.T("drives.driveLabel");
            lblDrivePick.Tag = "muted";
            lblDrivePick.Location = new Point(0, 14);
            lblDrivePick.Size = new Size(66, 20);
            pDrivesBtns.Controls.Add(lblDrivePick);

            cmbDrive = new ComboBox();
            cmbDrive.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbDrive.Location = new Point(68, 10);
            cmbDrive.Size = new Size(230, 24);
            pDrivesBtns.Controls.Add(cmbDrive);

            Button btnDrvRefresh = new Button();
            btnDrvRefresh.Text = a.T("drives.refresh");
            btnDrvRefresh.Location = new Point(306, 8);
            btnDrvRefresh.Size = new Size(70, 28);
            pDrivesBtns.Controls.Add(btnDrvRefresh);

            Button btnDrvScan = new Button();
            btnDrvScan.Text = a.T("drives.scan");
            btnDrvScan.Location = new Point(380, 8);
            btnDrvScan.Size = new Size(96, 28);
            pDrivesBtns.Controls.Add(btnDrvScan);

            Panel bodyDrives = new Panel();
            bodyDrives.Dock = DockStyle.Fill;
            Root.Controls.Add(bodyDrives);
            Root.Controls.SetChildIndex(bodyDrives, 0);
            Root.Controls.SetChildIndex(tbDrives, 1);

            Panel foldPanel = new Panel();
            foldPanel.Dock = DockStyle.Left;
            foldPanel.Width = 400;
            foldPanel.Tag = "card";
            bodyDrives.Controls.Add(foldPanel);

            Label lblFoldCap = new Label();
            lblFoldCap.Text = a.T("drives.foldersTitle");
            lblFoldCap.Font = a.FontBold;
            lblFoldCap.Dock = DockStyle.Top;
            lblFoldCap.Height = 34;
            lblFoldCap.Padding = new Padding(10, 8, 0, 0);
            foldPanel.Controls.Add(lblFoldCap);

            Button btnDrvOpen = new Button();
            btnDrvOpen.Text = a.T("drives.openButton");
            btnDrvOpen.Dock = DockStyle.Bottom;
            btnDrvOpen.Height = 34;
            btnDrvOpen.Click += delegate { OpenDriveClick(); };

            foldList = new ListView();
            foldList.Dock = DockStyle.Fill;
            foldList.View = View.Details;
            foldList.FullRowSelect = true;
            foldList.HideSelection = false;
            foldList.MultiSelect = false;
            foldList.BorderStyle = BorderStyle.FixedSingle;
            foldList.Columns.Add(a.T("drives.colFolder"), 250);
            foldList.Columns.Add(a.T("drives.colSize"), 100, HorizontalAlignment.Right);
            a.AddListViewHeaderTheme(foldList);

            Panel tplPanel = new Panel();
            tplPanel.Dock = DockStyle.Fill;
            tplPanel.Padding = new Padding(8, 0, 0, 0);
            bodyDrives.Controls.Add(tplPanel);
            bodyDrives.Controls.SetChildIndex(tplPanel, 0);
            bodyDrives.Controls.SetChildIndex(foldPanel, 1);

            tplBar = new Panel();
            tplBar.Dock = DockStyle.Top;
            tplBar.Height = 38;
            tplBar.Tag = "card";
            tplPanel.Controls.Add(tplBar);

            lblTplCap = new Label();
            lblTplCap.Text = a.T("drives.templatesTitle");
            lblTplCap.Font = a.FontBold;
            lblTplCap.Location = new Point(10, 9);
            lblTplCap.Size = new Size(420, 22);
            tplBar.Controls.Add(lblTplCap);

            btnTplClean = new Button();
            btnTplClean.Text = a.T("clean.cleanButton");
            btnTplClean.Tag = "accent";
            btnTplClean.Location = new Point(600, 5);
            btnTplClean.Size = new Size(120, 28);
            tplBar.Resize += OnTplBarResize;
            btnTplClean.Click += OnTplCleanClick;
            tplBar.Controls.Add(btnTplClean);

            tplList = new ListView();
            tplList.Dock = DockStyle.Fill;
            tplList.View = View.Details;
            tplList.CheckBoxes = true;
            tplList.FullRowSelect = true;
            tplList.HideSelection = false;
            tplList.BorderStyle = BorderStyle.FixedSingle;
            tplList.Columns.Add(a.T("drives.colItem"), 280);
            tplList.Columns.Add(a.T("drives.colRisk"), 56);
            tplList.Columns.Add(a.T("drives.colSize"), 86, HorizontalAlignment.Right);
            tplList.Columns.Add(a.T("drives.colNote"), 200);
            a.AddListViewHeaderTheme(tplList);

            tplPanel.Controls.Add(tplList);
            tplPanel.Controls.SetChildIndex(tplBar, 1);
            tplPanel.Controls.SetChildIndex(tplList, 0);

            // order inside foldPanel / tplPanel: Fill list at lowest index, edges after
            foldPanel.Controls.Add(foldList);
            foldPanel.Controls.Add(btnDrvOpen);
            foldPanel.Controls.SetChildIndex(lblFoldCap, 2);
            foldPanel.Controls.SetChildIndex(btnDrvOpen, 1);
            foldPanel.Controls.SetChildIndex(foldList, 0);

            cmbDrive.SelectedIndexChanged += delegate
            {
                if (driveRendering) return;
                try { OpenDriveSelection(cmbDrive.SelectedIndex); }
                catch (Exception ex) { a.LogStart("drive select error: " + ex.Message); }
            };
            btnDrvRefresh.Click += delegate
            {
                try { LoadDriveCombo(); }
                catch (Exception ex) { a.LogStart("drives refresh error: " + ex.Message); }
            };
            btnDrvScan.Click += delegate
            {
                try { StartDriveScan(); }
                catch (Exception ex) { a.LogStart("drives scan error: " + ex.Message); }
            };
            tplList.ItemCheck += OnTplItemCheck;

            a.AddComboTheme(cmbDrive);
        }

        // ---------------------------------------------------------------- page show

        public void OnShow()
        {
            if (drives.Count == 0) LoadDriveCombo();
            else UpdateTplTotals();
            a.UpdateHeaderInfo();
        }

        // ---------------------------------------------------------------- model sync

        private void UpdateTplTotals()
        {
            int selCount = 0;
            double sum = 0.0;
            foreach (Rule r in driveRules)
            {
                string id = r.Id ?? "";
                bool chk;
                if (driveChecked.TryGetValue(id, out chk) && chk && r.Enabled)
                {
                    selCount++;
                    bool known;
                    if (driveKnown.TryGetValue(id, out known) && known)
                    {
                        double sz;
                        if (driveSizes.TryGetValue(id, out sz)) sum += sz;
                    }
                }
            }
            a.SetStatus(string.Format(a.T("drives.statusSummary"), driveCurrent, selCount, App.FormatSize(sum)));
        }

        private void OpenDriveSelection(int index)
        {
            if (driveBusy) return;
            if (index < 0 || index >= drives.Count) return;
            DriveEntry d = drives[index];
            driveCurrent = d.Drive ?? "";
            driveRules = Engine.ExpandDriveRules(a.CleanRules, driveCurrent);
            driveChecked = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            driveSizes = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            driveKnown = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            driveScanned = false;
            driveRendering = true;
            tplList.BeginUpdate();
            try
            {
                tplList.Items.Clear();
                foreach (Rule r in driveRules)
                {
                    string id = r.Id ?? "";
                    ListViewItem row = new ListViewItem(r.Desc ?? "");
                    row.Tag = new RuleRow(r);
                    row.SubItems.Add(a.T("risk." + (r.Risk ?? "")));
                    row.SubItems.Add("");
                    row.SubItems.Add(r.Detail ?? "");
                    tplList.Items.Add(row);
                    bool on = r.Enabled && r.DefaultCheck;
                    driveChecked[id] = on;
                    if (on) row.Checked = true;
                    if (!r.Enabled) row.ForeColor = a.P("muted");
                }
            }
            finally
            {
                tplList.EndUpdate();
                driveRendering = false;
            }
            // top-level folders (names only; sizes come from the scan button)
            driveFolders = Engine.GetDriveFolders(driveCurrent);
            foldList.BeginUpdate();
            try
            {
                foldList.Items.Clear();
                foreach (string f in driveFolders)
                {
                    ListViewItem row = new ListViewItem(LeafName(f));
                    row.Tag = new FolderRow(f);
                    row.SubItems.Add("");
                    foldList.Items.Add(row);
                }
            }
            finally
            {
                foldList.EndUpdate();
            }
            UpdateTplTotals();
        }

        private void LoadDriveCombo()
        {
            List<DriveEntry> all = Engine.GetFixedDrives();
            drives = new List<DriveEntry>();
            foreach (DriveEntry d in all)
            {
                if ((d.Drive ?? "").ToUpperInvariant() != "C:") drives.Add(d);
            }
            cmbDrive.BeginUpdate();
            try
            {
                cmbDrive.Items.Clear();
                foreach (DriveEntry d in drives)
                {
                    string txt = (d.Drive ?? "") + "  " + (d.Label ?? "") + "   " +
                                 string.Format(a.T("drives.itemFmt"), d.FreeGB, d.TotalGB);
                    cmbDrive.Items.Add(txt);
                }
            }
            finally
            {
                cmbDrive.EndUpdate();
            }
            if (drives.Count == 0)
            {
                a.SetStatus(a.T("drives.noDrives"));
                driveCurrent = "";
                tplList.Items.Clear();
                foldList.Items.Clear();
                driveRules = new List<Rule>();
                return;
            }
            cmbDrive.SelectedIndex = 0;
            OpenDriveSelection(0);
        }

        private void UpdateDriveBusy()
        {
            bool busy = driveBusy;
            if (btnTplClean != null) btnTplClean.Enabled = !busy;
            if (cmbDrive != null) cmbDrive.Enabled = !busy;
            if (tplList != null) tplList.Enabled = !busy;
            if (foldList != null) foldList.Enabled = !busy;
        }

        private void StartDriveScan()
        {
            if (driveBusy) return;
            if (string.IsNullOrEmpty(driveCurrent)) return;
            List<Rule> rules = new List<Rule>();
            foreach (Rule r in driveRules)
            {
                if (r.Enabled) rules.Add(r);
            }
            List<ListViewItem> folderRows = new List<ListViewItem>();
            List<string> folderPaths = new List<string>();
            foreach (ListViewItem row in foldList.Items)
            {
                FolderRow tag = row.Tag as FolderRow;
                if (tag == null) continue;
                folderRows.Add(row);
                folderPaths.Add(tag.Path ?? "");
            }
            int total = rules.Count + folderRows.Count;
            if (total == 0) return;
            driveBusy = true;
            UpdateDriveBusy();
            a.SetStatus(a.T("status.scanning"));
            a.SetProgress(0, total);
            UiAsync.Run(a.Form, delegate()
            {
                int i = 0;
                foreach (Rule r in rules)
                {
                    i++;
                    int idx = i;
                    Rule cur = r;
                    UiAsync.Post(a.Form, delegate()
                    {
                        a.SetProgress(idx, total);
                        a.SetStatus(a.T("status.scanningRule") + " " + idx + "/" + total + "  " + (cur.Desc ?? ""));
                    });
                    string id = cur.Id ?? "";
                    double mb = 0.0;
                    bool known = false;
                    try
                    {
                        MeasureResult m = Engine.MeasureRule(cur);
                        mb = m.MB;
                        known = m.Known;
                    }
                    catch { mb = 0.0; known = false; }
                    double mbv = mb;
                    bool kn = known;
                    UiAsync.Post(a.Form, delegate()
                    {
                        driveSizes[id] = mbv;
                        driveKnown[id] = kn;
                    });
                }
                // update template rows in place
                UiAsync.Post(a.Form, delegate()
                {
                    foreach (ListViewItem row in tplList.Items)
                    {
                        RuleRow tag = row.Tag as RuleRow;
                        if (tag == null) continue;
                        Rule r = tag.Item;
                        string id = r.Id ?? "";
                        bool known;
                        if (driveKnown.TryGetValue(id, out known) && known)
                        {
                            double sz;
                            if (!driveSizes.TryGetValue(id, out sz)) sz = 0.0;
                            row.SubItems[2].Text = App.FormatSize(sz);
                        }
                        else if (driveScanned)
                        {
                            row.SubItems[2].Text = "-";
                        }
                    }
                });
                // measure top-level folders
                for (int j = 0; j < folderRows.Count; j++)
                {
                    i++;
                    int idx = i;
                    ListViewItem row = folderRows[j];
                    string path = folderPaths[j];
                    string nm = LeafName(path);
                    UiAsync.Post(a.Form, delegate()
                    {
                        a.SetProgress(idx, total);
                        a.SetStatus(a.T("status.scanningRule") + " " + idx + "/" + total + "  " + nm);
                    });
                    double b = -1;
                    try { b = Engine.GetBytes(path); }
                    catch { b = -1; }
                    double bv = b;
                    UiAsync.Post(a.Form, delegate()
                    {
                        try
                        {
                            if (bv >= 0) row.SubItems[1].Text = App.FormatSize(bv / 1048576.0);
                        }
                        catch { }
                    });
                }
                UiAsync.Post(a.Form, delegate()
                {
                    driveScanned = true;
                    driveBusy = false;
                    UpdateDriveBusy();
                    a.ResetProgress();
                    UpdateTplTotals();
                });
            }, delegate(Exception ex)
            {
                UiAsync.Post(a.Form, delegate()
                {
                    driveBusy = false;
                    UpdateDriveBusy();
                    a.ResetProgress();
                    a.LogStart("drives scan error: " + ex.Message);
                });
            });
        }

        // ---------------------------------------------------------------- handlers

        private void OnTplItemCheck(object sender, ItemCheckEventArgs e)
        {
            if (driveRendering || driveBusy) return;
            try
            {
                // ItemCheckEventArgs has no Item property: resolve the row by index.
                // (The PS source used $e.Item, which is always $null there, so the handler no-oped.)
                if (e.Index < 0 || e.Index >= tplList.Items.Count) return;
                ListViewItem item = tplList.Items[e.Index];
                if (item == null || item.Tag == null) return;
                RuleRow tag = item.Tag as RuleRow;
                if (tag == null) return;
                Rule r = tag.Item;
                driveChecked[r.Id ?? ""] = (e.NewValue == CheckState.Checked);
                UpdateTplTotals();
            }
            catch { }
        }

        private void OnTplBarResize(object sender, EventArgs e)
        {
            try
            {
                int w = tplBar.ClientSize.Width;
                if (w < 300) return;
                btnTplClean.Left = w - btnTplClean.Width - 8;
                lblTplCap.Width = Math.Max(120, btnTplClean.Left - 16);
            }
            catch { }
        }

        private void OnTplCleanClick(object sender, EventArgs e)
        {
            if (driveBusy) return;
            try
            {
                List<Rule> sel = new List<Rule>();
                foreach (Rule r in driveRules)
                {
                    if (!r.Enabled) continue;
                    bool chk;
                    if (driveChecked.TryGetValue(r.Id ?? "", out chk) && chk) sel.Add(r);
                }
                if (sel.Count == 0)
                {
                    a.ShowMsg(a.T("clean.noneSelected"), "info");
                    return;
                }
                double est = 0.0;
                int caution = 0;
                foreach (Rule r in sel)
                {
                    string id = r.Id ?? "";
                    bool known;
                    if (driveKnown.TryGetValue(id, out known) && known)
                    {
                        double sz;
                        if (driveSizes.TryGetValue(id, out sz)) est += sz;
                    }
                    if (r.Risk == "caution") caution++;
                }
                string msg = string.Format(a.T("drives.confirmClean"), driveCurrent, sel.Count, App.FormatSize(est));
                if (caution > 0) msg = msg + "\r\n\r\n" + string.Format(a.T("clean.confirmCaution"), caution);
                if (!a.ShowAsk(msg, "warn")) return;

                int total = sel.Count;
                string drv = driveCurrent;
                driveBusy = true;
                UpdateDriveBusy();
                a.SetProgress(0, total);
                a.SetStatus(a.T("status.cleaningRule") + " 0/" + total);
                UiAsync.Run(a.Form, delegate()
                {
                    int i = 0;
                    double freed = 0.0;
                    int locked = 0;
                    int errors = 0;
                    List<string> logLines = new List<string>();
                    logLines.Add("==== CleanC drive clean " + drv + " " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ====");
                    foreach (Rule r in sel)
                    {
                        i++;
                        int idx = i;
                        Rule cur = r;
                        UiAsync.Post(a.Form, delegate()
                        {
                            a.SetProgress(idx, total);
                            a.SetStatus(a.T("status.cleaningRule") + " " + idx + "/" + total + "  " + (cur.Desc ?? ""));
                        });
                        try
                        {
                            RuleResult res = Engine.InvokeCleanRule(cur, true, null);
                            freed += res.FreedMB;
                            locked += res.Locked;
                            logLines.Add(string.Format("[{0}] {1}  freed={2} MB  locked={3}  note={4}",
                                cur.Id ?? "", cur.Desc ?? "", res.FreedMB, res.Locked, res.Note ?? ""));
                        }
                        catch (Exception ex)
                        {
                            errors++;
                            logLines.Add(string.Format("[{0}] ERROR {1}", cur.Id ?? "", ex.Message));
                        }
                    }
                    double f = freed;
                    int l = locked;
                    int errs = errors;
                    UiAsync.Post(a.Form, delegate()
                    {
                        driveBusy = false;
                        UpdateDriveBusy();
                        a.ResetProgress();
                        try { File.AppendAllText(a.LogPath, string.Join("\r\n", logLines.ToArray()) + "\r\n", new UTF8Encoding(true)); } catch { }
                        a.UpdateHeaderInfo();
                        StartDriveScan();
                        string done = string.Format(a.T("drives.cleanDone"), App.FormatSize(f), l);
                        if (errs > 0) done += "  " + string.Format(a.T("clean.doneErrors"), errs);
                        a.ShowMsg(done, "info");
                    });
                }, delegate(Exception ex)
                {
                    UiAsync.Post(a.Form, delegate()
                    {
                        driveBusy = false;
                        UpdateDriveBusy();
                        a.ResetProgress();
                        a.LogStart("drives clean error: " + ex.Message);
                        a.ShowMsg(ex.Message, "error");
                    });
                });
            }
            catch (Exception ex)
            {
                a.LogStart("drives clean error: " + ex.Message);
            }
        }

        private void OpenDriveClick()
        {
            if (string.IsNullOrEmpty(driveCurrent)) return;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("explorer.exe", driveCurrent + "\\");
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch { }
        }

        // ---------------------------------------------------------------- helpers

        private static string LeafName(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path)) return "";
                return Path.GetFileName(path.TrimEnd('\\'));
            }
            catch { return ""; }
        }
    }
}
