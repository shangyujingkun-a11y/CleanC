// CleanC PageApps.cs -- "Software & data" page: installed software list, per-app cache cleanup,
// and per-app data folder migration (junction). Port of page-apps.ps1.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace CleanC
{
    public class AppsPage
    {
        private readonly App a;

        public Panel Root = null;

        private Panel tbApps = null;
        private Label lblAppsTitle = null;
        private Panel pAppsBtns = null;
        private Label lblAppSearch = null;
        private TextBox txtAppSearch = null;
        private CheckBox chkAppStore = null;
        private Button btnAppReload = null;
        private Panel bodyApps = null;
        private ListView appsView = null;
        private Panel detailApps = null;
        private Label lblAppName = null;
        private Label lblAppMeta = null;
        private Label lblAppPath = null;
        private Label lblCleanCap = null;
        private Button btnAppScan = null;
        private Button btnAppClean = null;
        private ListView appCleanList = null;
        private Label lblMigCap = null;
        private ListView appMigList = null;
        private Button btnAppMigrate = null;
        private TextBox txtAppNote = null;

        private List<SoftwareApp> appsList = new List<SoftwareApp>();
        private SoftwareApp appCurrent = null;
        private Dictionary<string, AppState> appState = new Dictionary<string, AppState>(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, bool> appRuleChecked = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, bool> appMigChecked = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, double> appRuleSizes = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, bool> appRuleKnown = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private bool appRuleScanned = false;

        public AppsPage(App a)
        {
            this.a = a;
            Build();
            WireEvents();
            chkAppStore.Checked = a.SettingBool("includeStore");
        }

        // ---------------------------------------------------------------- layout

        private void Build()
        {
            Root = new Panel();
            Root.Dock = DockStyle.Fill;
            Root.Visible = false;
            a.ContentHost.Controls.Add(Root);
            a.PagePanels["apps"] = Root;

            tbApps = new Panel();
            tbApps.Dock = DockStyle.Top;
            tbApps.Height = 46;
            tbApps.Tag = "card";
            Root.Controls.Add(tbApps);

            lblAppsTitle = new Label();
            lblAppsTitle.Text = a.T("apps.title");
            lblAppsTitle.Font = a.FontBoldBig;
            lblAppsTitle.Location = new Point(14, 10);
            lblAppsTitle.Size = new Size(320, 26);
            tbApps.Controls.Add(lblAppsTitle);

            pAppsBtns = new Panel();
            pAppsBtns.Dock = DockStyle.Right;
            pAppsBtns.Width = 470;
            tbApps.Controls.Add(pAppsBtns);

            lblAppSearch = new Label();
            lblAppSearch.Text = a.T("clean.search");
            lblAppSearch.Tag = "muted";
            lblAppSearch.Location = new Point(0, 14);
            lblAppSearch.Size = new Size(44, 20);
            pAppsBtns.Controls.Add(lblAppSearch);

            txtAppSearch = new TextBox();
            txtAppSearch.Location = new Point(46, 10);
            txtAppSearch.Size = new Size(130, 24);
            pAppsBtns.Controls.Add(txtAppSearch);

            chkAppStore = new CheckBox();
            chkAppStore.Text = a.T("apps.includeStore");
            chkAppStore.Location = new Point(186, 11);
            chkAppStore.Size = new Size(180, 22);
            pAppsBtns.Controls.Add(chkAppStore);

            btnAppReload = new Button();
            btnAppReload.Text = a.T("apps.reload");
            btnAppReload.Location = new Point(372, 8);
            btnAppReload.Size = new Size(90, 28);
            pAppsBtns.Controls.Add(btnAppReload);

            bodyApps = new Panel();
            bodyApps.Dock = DockStyle.Fill;
            Root.Controls.Add(bodyApps);
            Root.Controls.SetChildIndex(bodyApps, 0);
            Root.Controls.SetChildIndex(tbApps, 1);

            appsView = new ListView();
            appsView.Dock = DockStyle.Fill;
            appsView.View = View.Details;
            appsView.FullRowSelect = true;
            appsView.HideSelection = false;
            appsView.MultiSelect = false;
            appsView.BorderStyle = BorderStyle.FixedSingle;
            appsView.Columns.Add(a.T("apps.colName"), 240);
            appsView.Columns.Add(a.T("apps.colVersion"), 86);
            appsView.Columns.Add(a.T("apps.colProfile"), 150);
            appsView.Columns.Add(a.T("apps.colSource"), 90);
            a.AddListViewHeaderTheme(appsView);
            bodyApps.Controls.Add(appsView);

            detailApps = new Panel();
            detailApps.Dock = DockStyle.Right;
            detailApps.Width = 420;
            detailApps.Tag = "card";
            bodyApps.Controls.Add(detailApps);

            lblAppName = new Label();
            lblAppName.Text = a.T("apps.selectHint");
            lblAppName.Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold);
            lblAppName.Location = new Point(12, 8);
            lblAppName.Size = new Size(396, 24);
            detailApps.Controls.Add(lblAppName);

            lblAppMeta = new Label();
            lblAppMeta.Tag = "muted";
            lblAppMeta.Text = "";
            lblAppMeta.Location = new Point(12, 34);
            lblAppMeta.Size = new Size(396, 18);
            detailApps.Controls.Add(lblAppMeta);

            lblAppPath = new Label();
            lblAppPath.Tag = "muted";
            lblAppPath.Text = "";
            lblAppPath.Location = new Point(12, 54);
            lblAppPath.Size = new Size(396, 32);
            detailApps.Controls.Add(lblAppPath);

            lblCleanCap = new Label();
            lblCleanCap.Text = a.T("apps.capClean");
            lblCleanCap.Font = a.FontBold;
            lblCleanCap.Location = new Point(12, 92);
            lblCleanCap.Size = new Size(180, 22);
            detailApps.Controls.Add(lblCleanCap);

            btnAppScan = new Button();
            btnAppScan.Text = a.T("common.scan");
            btnAppScan.Location = new Point(206, 88);
            btnAppScan.Size = new Size(90, 26);
            btnAppScan.Enabled = false;
            detailApps.Controls.Add(btnAppScan);

            btnAppClean = new Button();
            btnAppClean.Text = a.T("clean.cleanButton");
            btnAppClean.Tag = "accent";
            btnAppClean.Location = new Point(302, 88);
            btnAppClean.Size = new Size(106, 26);
            btnAppClean.Enabled = false;
            detailApps.Controls.Add(btnAppClean);

            appCleanList = new ListView();
            appCleanList.View = View.Details;
            appCleanList.CheckBoxes = true;
            appCleanList.FullRowSelect = true;
            appCleanList.HideSelection = false;
            appCleanList.BorderStyle = BorderStyle.FixedSingle;
            appCleanList.Location = new Point(12, 120);
            appCleanList.Size = new Size(396, 160);
            appCleanList.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            appCleanList.Columns.Add(a.T("apps.colRule"), 238);
            ColumnHeader colSize = appCleanList.Columns.Add(a.T("clean.colSize"), 76);
            colSize.TextAlign = HorizontalAlignment.Right;
            appCleanList.Columns.Add(a.T("apps.colState"), 62);
            a.AddListViewHeaderTheme(appCleanList);
            detailApps.Controls.Add(appCleanList);

            lblMigCap = new Label();
            lblMigCap.Text = a.T("apps.capMigrate");
            lblMigCap.Font = a.FontBold;
            lblMigCap.Location = new Point(12, 288);
            lblMigCap.Size = new Size(396, 22);
            detailApps.Controls.Add(lblMigCap);

            appMigList = new ListView();
            appMigList.View = View.Details;
            appMigList.CheckBoxes = true;
            appMigList.FullRowSelect = true;
            appMigList.HideSelection = false;
            appMigList.BorderStyle = BorderStyle.FixedSingle;
            appMigList.Location = new Point(12, 314);
            appMigList.Size = new Size(396, 104);
            appMigList.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            appMigList.Columns.Add(a.T("apps.colDir"), 160);
            appMigList.Columns.Add(a.T("apps.colDesc"), 144);
            appMigList.Columns.Add(a.T("apps.colState"), 76);
            a.AddListViewHeaderTheme(appMigList);
            detailApps.Controls.Add(appMigList);

            btnAppMigrate = new Button();
            btnAppMigrate.Text = a.T("apps.btnMigrate");
            btnAppMigrate.Location = new Point(12, 428);
            btnAppMigrate.Size = new Size(140, 28);
            btnAppMigrate.Enabled = false;
            detailApps.Controls.Add(btnAppMigrate);

            txtAppNote = new TextBox();
            txtAppNote.Multiline = true;
            txtAppNote.ReadOnly = true;
            txtAppNote.ScrollBars = ScrollBars.Vertical;
            txtAppNote.Location = new Point(12, 464);
            txtAppNote.Size = new Size(396, 150);
            txtAppNote.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            txtAppNote.Font = new Font("Microsoft YaHei UI", 8f);
            detailApps.Controls.Add(txtAppNote);
        }

        private void WireEvents()
        {
            appsView.SelectedIndexChanged += delegate(object sender, EventArgs e)
            {
                try
                {
                    if (appsView.SelectedItems.Count == 0) return;
                    SoftwareApp app = appsView.SelectedItems[0].Tag as SoftwareApp;
                    UpdateAppDetail(app);
                }
                catch (Exception ex) { a.LogStart("app select error: " + ex.Message); }
            };

            appCleanList.ItemCheck += delegate(object sender, ItemCheckEventArgs e)
            {
                try
                {
                    ListView lv = sender as ListView;
                    if (lv == null) lv = appCleanList;
                    if (e.Index < 0 || e.Index >= lv.Items.Count) return;
                    ListViewItem item = lv.Items[e.Index];
                    if (item == null || item.Tag == null) return;
                    Rule r = item.Tag as Rule;
                    if (r == null) return;
                    string id = r.Id ?? "";
                    if (appRuleScanned)
                    {
                        appRuleChecked[id] = (e.NewValue == CheckState.Checked);
                    }
                    else
                    {
                        appRuleChecked[id] = (e.NewValue == CheckState.Checked);
                    }
                }
                catch { }
            };

            appMigList.ItemCheck += delegate(object sender, ItemCheckEventArgs e)
            {
                try
                {
                    ListView lv = sender as ListView;
                    if (lv == null) lv = appMigList;
                    if (e.Index < 0 || e.Index >= lv.Items.Count) return;
                    ListViewItem item = lv.Items[e.Index];
                    if (item == null || item.Tag == null) return;
                    MigrateItem m = item.Tag as MigrateItem;
                    if (m == null) return;
                    appMigChecked[m.Path ?? ""] = (e.NewValue == CheckState.Checked);
                }
                catch { }
            };

            txtAppSearch.TextChanged += delegate(object sender, EventArgs e)
            {
                try { RebuildAppsList(); }
                catch (Exception ex) { a.LogStart("apps search error: " + ex.Message); }
            };

            btnAppReload.Click += delegate(object sender, EventArgs e)
            {
                try { ReloadList(); }
                catch (Exception ex) { a.LogStart("apps reload error: " + ex.Message); }
            };

            chkAppStore.Click += delegate(object sender, EventArgs e)
            {
                try
                {
                    a.SetSetting("includeStore", chkAppStore.Checked);
                    a.SaveSettings();
                    ReloadList();
                }
                catch (Exception ex) { a.LogStart("apps includeStore error: " + ex.Message); }
            };

            btnAppScan.Click += delegate(object sender, EventArgs e)
            {
                try { StartAppScan(); }
                catch (Exception ex) { a.LogStart("app scan error: " + ex.Message); }
            };

            btnAppClean.Click += delegate(object sender, EventArgs e)
            {
                try { StartAppClean(); }
                catch (Exception ex) { a.LogStart("app clean error: " + ex.Message); }
            };

            btnAppMigrate.Click += delegate(object sender, EventArgs e)
            {
                try { StartAppMigrate(); }
                catch (Exception ex) { a.LogStart("app migrate error: " + ex.Message); }
            };
        }

        // ---------------------------------------------------------------- public

        public void OnShow()
        {
            chkAppStore.Checked = a.SettingBool("includeStore");
            if (appsList.Count == 0) LoadAppsList();
            a.UpdateHeaderInfo();
        }

        public void ReloadList()
        {
            LoadAppsList();
        }

        // ---------------------------------------------------------------- app list

        private bool GetAppSteamGameFlag(SoftwareApp app)
        {
            string hay = Engine.GetAppHaystack(app);
            if (hay.Contains("\\steam\\steam\\games\\")) return true;
            if (hay.Contains("steamapps\\common")) return true;
            if (hay.Contains("steamapps\\downloading")) return true;
            if (hay.Contains("steamapps\\workshop")) return true;
            return false;
        }

        private void RebuildAppsList()
        {
            appsView.BeginUpdate();
            try
            {
                appsView.Items.Clear();
                string q = txtAppSearch.Text.Trim().ToLowerInvariant();
                int count = 0;
                foreach (SoftwareApp app in appsList)
                {
                    if (q.Length > 0)
                    {
                        string hay = ((app.Name ?? "") + " " + (app.Publisher ?? "") + " " + (app.InstallLocation ?? "")).ToLowerInvariant();
                        if (!hay.Contains(q)) continue;
                    }
                    ListViewItem row = new ListViewItem(app.Name ?? "");
                    row.Tag = app;
                    row.SubItems.Add(app.Version ?? "");
                    string profTxt = a.T("apps.noProfile");
                    if (app.Profile != null) { profTxt = app.Profile.Name ?? ""; }
                    else { profTxt = a.T("apps.profileGeneric"); }
                    row.SubItems.Add(profTxt);
                    string srcTxt = a.T("apps.sourceRegistry");
                    if (string.Equals(app.Source, "store", StringComparison.OrdinalIgnoreCase)) { srcTxt = a.T("apps.sourceStore"); }
                    else if (string.Equals(app.Source, "detect", StringComparison.OrdinalIgnoreCase)) { srcTxt = a.T("apps.sourceDetect"); }
                    row.SubItems.Add(srcTxt);
                    appsView.Items.Add(row);
                    count++;
                }
                a.SetStatus(string.Format(a.T("apps.loaded"), count, appsList.Count));
            }
            catch (Exception ex)
            {
                a.LogStart("apps rebuild error: " + ex.Message);
            }
            finally
            {
                appsView.EndUpdate();
            }
        }

        private void LoadAppsList()
        {
            a.SetStatus(a.T("apps.loading"));
            Application.DoEvents();
            List<SoftwareApp> apps = new List<SoftwareApp>();
            try
            {
                apps = Engine.GetSoftwareList(a.Profiles, a.SettingBool("includeStore"));
                if (apps == null) apps = new List<SoftwareApp>();
            }
            catch (Exception ex)
            {
                a.LogStart("software list error: " + ex.Message);
            }
            List<SoftwareApp> outList = new List<SoftwareApp>();
            foreach (SoftwareApp app in apps)
            {
                if (app == null) continue;
                if (app.Profile == null && !string.Equals(app.Source, "store", StringComparison.OrdinalIgnoreCase))
                {
                    if (GetAppSteamGameFlag(app)) continue;
                }
                if (string.Equals(app.Source, "detect", StringComparison.OrdinalIgnoreCase)) continue;
                outList.Add(app);
            }
            appsList = outList.OrderBy(x => (x.Name ?? "").ToLowerInvariant()).ToList();
            appState = new Dictionary<string, AppState>(StringComparer.OrdinalIgnoreCase);
            RebuildAppsList();
        }

        // ---------------------------------------------------------------- detail

        private AppState GetAppRulesFor(SoftwareApp app)
        {
            if (app == null) return null;
            string key = app.Id ?? "";
            AppState st;
            if (appState.TryGetValue(key, out st)) return st;
            st = new AppState();
            if (app.Profile != null)
            {
                st.Rules = Engine.ProfileCleanRules(app.Profile);
                st.Migrate = Engine.ProfileMigrateList(app.Profile);
                st.Generic = false;
            }
            else
            {
                st.Generic = true;
                GenericInfo g = Engine.GetGenericAppInfo(app);
                st.Rules = g.CleanRules;
                st.Migrate = g.MigrateDirs;
                st.Dirs = g.Dirs;
            }
            if (st.Rules == null) st.Rules = new List<Rule>();
            if (st.Migrate == null) st.Migrate = new List<MigrateItem>();
            if (st.Dirs == null) st.Dirs = new List<string>();
            appState[key] = st;
            return st;
        }

        private void UpdateAppDetail(SoftwareApp app)
        {
            appRuleChecked = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            appMigChecked = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            appRuleSizes = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            appRuleKnown = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            appRuleScanned = false;
            appCurrent = app;
            appCleanList.Items.Clear();
            appMigList.Items.Clear();
            if (app == null)
            {
                lblAppName.Text = a.T("apps.selectHint");
                lblAppMeta.Text = "";
                lblAppPath.Text = "";
                txtAppNote.Text = "";
                btnAppScan.Enabled = false;
                btnAppClean.Enabled = false;
                btnAppMigrate.Enabled = false;
                return;
            }
            lblAppName.Text = app.Name ?? "";
            lblAppMeta.Text = string.Format(a.T("apps.metaFmt"), app.Publisher ?? "", app.Version ?? "");
            if (!string.IsNullOrEmpty(app.InstallLocation))
            {
                lblAppPath.Text = string.Format(a.T("apps.pathFmt"), app.InstallLocation);
            }
            else
            {
                lblAppPath.Text = a.T("apps.pathUnknown");
            }
            AppState st = GetAppRulesFor(app);
            List<string> notes = new List<string>();
            if (st.Generic)
            {
                notes.Add(a.T("apps.noteGeneric"));
                if (st.Dirs.Count > 0)
                {
                    notes.Add(a.T("apps.matchedDirs") + ":");
                    foreach (string d in st.Dirs) { notes.Add("  " + (d ?? "")); }
                }
                else
                {
                    notes.Add(a.T("apps.noMatchedDirs"));
                }
            }
            else
            {
                notes.Add(a.T("apps.noteProfile"));
            }
            if (st.Rules.Count == 0) notes.Add(a.T("apps.noteNoClean"));
            if (st.Migrate.Count == 0) notes.Add(a.T("apps.noteNoMigrate"));
            notes.Add("");
            notes.Add(a.T("apps.noteJunction"));

            foreach (Rule r in st.Rules)
            {
                ListViewItem row = new ListViewItem(r.Desc ?? "");
                row.Tag = r;
                row.SubItems.Add("");
                row.SubItems.Add(a.T("apps.stUnchecked"));
                appCleanList.Items.Add(row);
                appRuleChecked[r.Id ?? ""] = false;
            }
            foreach (MigrateItem m in st.Migrate)
            {
                bool exists = false;
                bool isLink = false;
                if (!string.IsNullOrEmpty(m.Path) && Engine.PathExists(m.Path))
                {
                    exists = true;
                    try
                    {
                        if (Native.IsReparse(m.Path))
                        {
                            isLink = true;
                        }
                    }
                    catch { }
                }
                ListViewItem row = new ListViewItem(m.Desc ?? "");
                row.Tag = m;
                row.SubItems.Add(m.Name ?? "");
                if (!exists) { row.SubItems.Add(a.T("apps.migMissing")); }
                else if (isLink) { row.SubItems.Add(a.T("apps.migLink")); }
                else { row.SubItems.Add(a.T("apps.migLocal")); }
                appMigList.Items.Add(row);
                appMigChecked[m.Path ?? ""] = false;
            }
            btnAppScan.Enabled = st.Rules.Count > 0;
            btnAppClean.Enabled = st.Rules.Count > 0;
            btnAppMigrate.Enabled = st.Migrate.Count > 0;
            txtAppNote.Text = string.Join("\r\n", notes.ToArray());
        }

        // ---------------------------------------------------------------- scan / clean / migrate

        private void StartAppScan()
        {
            SoftwareApp app = appCurrent;
            if (app == null) return;
            AppState st = GetAppRulesFor(app);
            List<Rule> rules = st.Rules;
            if (rules == null) rules = new List<Rule>();
            if (rules.Count == 0) return;
            appRuleScanned = true;
            int i = 0;
            foreach (Rule r in rules)
            {
                i++;
                a.SetProgress(i, rules.Count);
                a.SetStatus(a.T("status.scanningRule") + " " + i + "/" + rules.Count + "  " + (r.Desc ?? ""));
                Application.DoEvents();
                try
                {
                    MeasureResult m = Engine.MeasureRule(r);
                    appRuleSizes[r.Id ?? ""] = m.MB;
                    appRuleKnown[r.Id ?? ""] = m.Known;
                }
                catch
                {
                    appRuleSizes[r.Id ?? ""] = 0.0;
                    appRuleKnown[r.Id ?? ""] = false;
                }
            }
            a.ResetProgress();
            for (int ri = 0; ri < appCleanList.Items.Count; ri++)
            {
                ListViewItem row = appCleanList.Items[ri];
                Rule r = row.Tag as Rule;
                if (r == null) continue;
                string id = r.Id ?? "";
                bool known = false;
                double size = 0;
                appRuleKnown.TryGetValue(id, out known);
                appRuleSizes.TryGetValue(id, out size);
                if (known && size > 0)
                {
                    row.SubItems[1].Text = App.FormatSize(size);
                    row.SubItems[2].Text = a.T("apps.stReady");
                    bool checkedNow = false;
                    appRuleChecked.TryGetValue(id, out checkedNow);
                    if (!checkedNow)
                    {
                        appRuleChecked[id] = true;
                        row.Checked = true;
                    }
                }
                else
                {
                    row.SubItems[1].Text = "0";
                    row.SubItems[2].Text = a.T("apps.stEmpty");
                }
            }
            a.SetStatus(string.Format(a.T("apps.scanDone"), app.Name ?? ""));
        }

        private void StartAppClean()
        {
            SoftwareApp app = appCurrent;
            if (app == null) return;
            AppState st = GetAppRulesFor(app);
            List<Rule> sel = new List<Rule>();
            if (st.Rules != null)
            {
                foreach (Rule r in st.Rules)
                {
                    bool chk = false;
                    appRuleChecked.TryGetValue(r.Id ?? "", out chk);
                    if (chk) sel.Add(r);
                }
            }
            if (sel.Count == 0)
            {
                a.ShowMsg(a.T("clean.noneSelected"), "info");
                return;
            }
            string msg = string.Format(a.T("apps.confirmClean"), app.Name ?? "", sel.Count);
            if (!a.ShowAsk(msg, "warn")) return;
            int i = 0;
            double freed = 0.0;
            int locked = 0;
            int errors = 0;
            List<string> logLines = new List<string>();
            logLines.Add("==== CleanC app clean " + (app.Name ?? "") + " " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ====");
            foreach (Rule r in sel)
            {
                i++;
                a.SetProgress(i, sel.Count);
                a.SetStatus(a.T("status.cleaningRule") + " " + i + "/" + sel.Count + "  " + (r.Desc ?? ""));
                Application.DoEvents();
                try
                {
                    RuleResult res = Engine.InvokeCleanRule(r, true, null);
                    freed += res.FreedMB;
                    locked += res.Locked;
                    logLines.Add(string.Format("[{0}] {1}  freed={2} MB  locked={3}", r.Id ?? "", r.Desc ?? "", res.FreedMB, res.Locked));
                }
                catch (Exception ex)
                {
                    errors++;
                    logLines.Add(string.Format("[{0}] ERROR {1}", r.Id ?? "", ex.Message));
                }
            }
            a.ResetProgress();
            try
            {
                File.AppendAllText(a.LogPath, string.Join("\r\n", logLines.ToArray()) + "\r\n", new UTF8Encoding(true));
            }
            catch { }
            StartAppScan();
            a.UpdateHeaderInfo();
            string done = string.Format(a.T("apps.cleanDone"), app.Name ?? "", App.FormatSize(freed), locked);
            if (errors > 0) done += "  " + string.Format(a.T("clean.doneErrors"), errors);
            a.ShowMsg(done, "info");
        }

        private string SelectAppMigrateRoot(string startAt)
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = a.T("apps.pickDesc");
                dlg.ShowNewFolderButton = true;
                if (!string.IsNullOrEmpty(startAt) && Engine.PathExists(startAt)) dlg.SelectedPath = startAt;
                if (dlg.ShowDialog(a.Form) != DialogResult.OK) return "";
                string p = dlg.SelectedPath ?? "";
                if (p.Length == 0) return "";
                if (p.Length <= 3)
                {
                    a.ShowMsg(a.T("shader.targetRootRefused"), "warn");
                    return "";
                }
                return p;
            }
        }

        private void StartAppMigrate()
        {
            SoftwareApp app = appCurrent;
            if (app == null) return;
            AppState st = GetAppRulesFor(app);
            List<MigrateItem> sel = new List<MigrateItem>();
            if (st.Migrate != null)
            {
                foreach (MigrateItem m in st.Migrate)
                {
                    bool chk = false;
                    appMigChecked.TryGetValue(m.Path ?? "", out chk);
                    if (chk) sel.Add(m);
                }
            }
            if (sel.Count == 0)
            {
                a.ShowMsg(a.T("apps.migNoneSelected"), "info");
                return;
            }
            string root = SelectAppMigrateRoot("");
            if (string.IsNullOrEmpty(root)) return;
            string msg = string.Format(a.T("apps.confirmMigrate"), app.Name ?? "", sel.Count, root);
            if (!a.ShowAsk(msg, "warn")) return;
            int i = 0;
            int moved = 0;
            int failed = 0;
            List<string> details = new List<string>();
            List<string> logLines = new List<string>();
            logLines.Add("==== CleanC app migrate " + (app.Name ?? "") + " -> " + root + " " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ====");
            foreach (MigrateItem m in sel)
            {
                i++;
                a.SetProgress(i, sel.Count);
                a.SetStatus(a.T("status.migratingRule") + " " + i + "/" + sel.Count + "  " + (m.Desc ?? ""));
                Application.DoEvents();
                string target = Path.Combine(root.TrimEnd('\\'), m.Name ?? "");
                MoveResult r = Engine.MoveDirectory(m.Path ?? "", target, true, false, m.Desc ?? "");
                if (string.Equals(r.Status, "moved", StringComparison.OrdinalIgnoreCase))
                {
                    moved++;
                    logLines.Add(string.Format("[{0}] moved {1} -> {2}", m.Name ?? "", m.Path ?? "", r.Message ?? ""));
                    details.Add("[OK] " + (m.Desc ?? "") + " -> " + (r.Target ?? ""));
                }
                else if (string.Equals(r.Status, "already", StringComparison.OrdinalIgnoreCase))
                {
                    moved++;
                    logLines.Add(string.Format("[{0}] already -> {1}", m.Name ?? "", r.Message ?? ""));
                    details.Add("[OK] " + (m.Desc ?? "") + " : " + a.T("shader.rAlready"));
                }
                else
                {
                    failed++;
                    logLines.Add(string.Format("[{0}] FAILED {1}", m.Name ?? "", r.Message ?? ""));
                    details.Add("[FAIL] " + (m.Desc ?? "") + " : " + (r.Message ?? ""));
                }
            }
            a.ResetProgress();
            try
            {
                File.AppendAllText(a.LogPath, string.Join("\r\n", logLines.ToArray()) + "\r\n", new UTF8Encoding(true));
            }
            catch { }
            UpdateAppDetail(app);
            a.UpdateHeaderInfo();
            string summary = string.Format(a.T("apps.migrateDone"), moved, failed);
            string show = summary;
            if (details.Count > 0)
            {
                List<string> keep = new List<string>();
                for (int k = 0; k < details.Count && k < 12; k++) keep.Add(details[k]);
                show = summary + "\r\n\r\n" + string.Join("\r\n", keep.ToArray());
            }
            if (failed > 0) a.ShowMsg(show, "warn");
            else a.ShowMsg(show, "info");
        }
    }
}
