// CleanC PageApps.cs -- "Software & data" page: installed software list, per-app cache cleanup,
// and per-app data folder migration (junction). Port of page-apps.ps1.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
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
        private CheckBox chkAppMigOnly = null;
        private Button btnAppReload = null;
        private Panel bodyApps = null;
        private ListView appsView = null;
        private Panel detailApps = null;
        private PictureBox picAppIcon = null;
        private Label lblAppName = null;
        private Label lblAppMeta = null;
        private Label lblAppPath = null;
        private Button btnAppUninstall = null;
        private Button btnAppForceClean = null;
        private Button btnAppBatchUninstall = null;
        private Button btnTabClean = null;
        private Button btnTabMigrate = null;
        private Label lblCleanCap = null;
        private Button btnAppScan = null;
        private Button btnAppClean = null;
        private ListView appCleanList = null;
        private Label lblMigCap = null;
        private ListView appMigList = null;
        private Button btnAppMigrate = null;
        private Button btnAppMigrateUndo = null;
        private TextBox txtAppNote = null;

        private ImageList appIcons = null;
        private Dictionary<string, int> appIconIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, Bitmap> appIconBitmaps = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        private List<Bitmap> appIconOwned = new List<Bitmap>();
        private Bitmap appFallbackBitmap = null;
        private int appFallbackIndex = -1;
        private bool appDetailMigMode = false;
        private int appSortCol = 0;   // 0 = default, 1 = name, 2 = install date
        private int appSortDir = 0;   // 1 = ascending, -1 = descending, 0 = default

        private List<SoftwareApp> appsList = new List<SoftwareApp>();
        private SoftwareApp appCurrent = null;
        private Dictionary<string, bool> appMigratedCache = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, AppState> appState = new Dictionary<string, AppState>(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, bool> appRuleChecked = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, bool> appMigChecked = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private MigrateItem appInstallLinkItem = null;
        private Dictionary<string, double> appRuleSizes = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, bool> appRuleKnown = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private bool appRuleScanned = false;
        private bool appBusy = false;
        private bool appsLoading = false;
        private bool appCanMigrate = false;
        private bool appAnyMigLink = false;
        private int appsLoadGen = 0;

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
            lblAppsTitle.Size = new Size(150, 26);
            tbApps.Controls.Add(lblAppsTitle);

            pAppsBtns = new Panel();
            pAppsBtns.Dock = DockStyle.Right;
            pAppsBtns.Width = 612;
            tbApps.Controls.Add(pAppsBtns);

            lblAppSearch = new Label();
            lblAppSearch.Text = a.T("clean.search");
            lblAppSearch.Tag = "muted";
            lblAppSearch.Location = new Point(0, 14);
            lblAppSearch.Size = new Size(38, 20);
            pAppsBtns.Controls.Add(lblAppSearch);

            txtAppSearch = new TextBox();
            txtAppSearch.Location = new Point(38, 10);
            txtAppSearch.Size = new Size(108, 24);
            pAppsBtns.Controls.Add(txtAppSearch);

            chkAppStore = new CheckBox();
            chkAppStore.Text = a.T("apps.includeStore");
            chkAppStore.Location = new Point(150, 11);
            chkAppStore.Size = new Size(134, 22);
            pAppsBtns.Controls.Add(chkAppStore);

            chkAppMigOnly = new CheckBox();
            chkAppMigOnly.Text = a.T("apps.onlyMigrated");
            chkAppMigOnly.Location = new Point(288, 11);
            chkAppMigOnly.Size = new Size(116, 22);
            pAppsBtns.Controls.Add(chkAppMigOnly);

            btnAppBatchUninstall = new Button();
            btnAppBatchUninstall.Text = a.T("apps.btnBatchUninstall");
            btnAppBatchUninstall.Location = new Point(408, 8);
            btnAppBatchUninstall.Size = new Size(104, 28);
            pAppsBtns.Controls.Add(btnAppBatchUninstall);

            btnAppReload = new Button();
            btnAppReload.Text = a.T("apps.reload");
            btnAppReload.Location = new Point(516, 8);
            btnAppReload.Size = new Size(92, 28);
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
            appsView.MultiSelect = true;
            appsView.BorderStyle = BorderStyle.FixedSingle;
            appsView.Columns.Add(a.T("apps.colName"), 196);
            appsView.Columns.Add(a.T("apps.colVersion"), 68);
            appsView.Columns.Add(a.T("apps.colProfile"), 100);
            appsView.Columns.Add(a.T("apps.colSource"), 56);
            appsView.Columns.Add(a.T("apps.colInstallDate"), 96);
            UpdateSortHeaders();
            a.AddListViewHeaderTheme(appsView);
            appIcons = new ImageList();
            appIcons.ImageSize = new Size(18, 18);
            appIcons.ColorDepth = ColorDepth.Depth32Bit;
            appsView.SmallImageList = appIcons;
            bodyApps.Controls.Add(appsView);

            detailApps = new Panel();
            detailApps.Dock = DockStyle.Right;
            detailApps.Width = 420;
            detailApps.Size = new Size(420, 640);
            detailApps.Tag = "card";
            bodyApps.Controls.Add(detailApps);

            picAppIcon = new PictureBox();
            picAppIcon.Location = new Point(12, 8);
            picAppIcon.Size = new Size(32, 32);
            picAppIcon.BackColor = Color.Transparent;
            picAppIcon.SizeMode = PictureBoxSizeMode.Zoom;
            detailApps.Controls.Add(picAppIcon);

            lblAppName = new Label();
            lblAppName.Text = a.T("apps.selectHint");
            lblAppName.Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold);
            lblAppName.Location = new Point(52, 8);
            lblAppName.Size = new Size(140, 24);
            lblAppName.AutoEllipsis = true;
            detailApps.Controls.Add(lblAppName);

            btnAppUninstall = new Button();
            btnAppUninstall.Text = a.T("apps.btnUninstall");
            btnAppUninstall.Location = new Point(196, 6);
            btnAppUninstall.Size = new Size(104, 28);
            btnAppUninstall.Enabled = false;
            detailApps.Controls.Add(btnAppUninstall);

            btnAppForceClean = new Button();
            btnAppForceClean.Text = a.T("apps.btnForceClean");
            btnAppForceClean.Location = new Point(304, 6);
            btnAppForceClean.Size = new Size(104, 28);
            btnAppForceClean.Enabled = false;
            detailApps.Controls.Add(btnAppForceClean);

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
            lblAppPath.Size = new Size(396, 28);
            lblAppPath.AutoEllipsis = true;
            detailApps.Controls.Add(lblAppPath);

            btnTabClean = new Button();
            btnTabClean.Text = string.Format(a.T("apps.tabClean"), 0);
            btnTabClean.Location = new Point(12, 88);
            btnTabClean.Size = new Size(128, 28);
            detailApps.Controls.Add(btnTabClean);

            btnTabMigrate = new Button();
            btnTabMigrate.Text = string.Format(a.T("apps.tabMigrate"), 0);
            btnTabMigrate.Location = new Point(144, 88);
            btnTabMigrate.Size = new Size(144, 28);
            detailApps.Controls.Add(btnTabMigrate);

            lblCleanCap = new Label();
            lblCleanCap.Text = a.T("apps.capClean");
            lblCleanCap.Font = a.FontBold;
            lblCleanCap.Location = new Point(12, 124);
            lblCleanCap.Size = new Size(190, 22);
            detailApps.Controls.Add(lblCleanCap);

            btnAppScan = new Button();
            btnAppScan.Text = a.T("common.scan");
            btnAppScan.Location = new Point(204, 121);
            btnAppScan.Size = new Size(86, 26);
            btnAppScan.Enabled = false;
            detailApps.Controls.Add(btnAppScan);

            btnAppClean = new Button();
            btnAppClean.Text = a.T("clean.cleanButton");
            btnAppClean.Tag = "accent";
            btnAppClean.Location = new Point(296, 121);
            btnAppClean.Size = new Size(112, 26);
            btnAppClean.Enabled = false;
            detailApps.Controls.Add(btnAppClean);

            appCleanList = new ListView();
            appCleanList.View = View.Details;
            appCleanList.CheckBoxes = true;
            appCleanList.FullRowSelect = true;
            appCleanList.HideSelection = false;
            appCleanList.BorderStyle = BorderStyle.FixedSingle;
            appCleanList.Location = new Point(12, 152);
            appCleanList.Size = new Size(396, 244);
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
            lblMigCap.Location = new Point(12, 124);
            lblMigCap.Size = new Size(396, 22);
            detailApps.Controls.Add(lblMigCap);

            appMigList = new ListView();
            appMigList.View = View.Details;
            appMigList.CheckBoxes = true;
            appMigList.FullRowSelect = true;
            appMigList.HideSelection = false;
            appMigList.BorderStyle = BorderStyle.FixedSingle;
            appMigList.ShowItemToolTips = true;
            appMigList.Location = new Point(12, 152);
            appMigList.Size = new Size(396, 244);
            appMigList.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            appMigList.Columns.Add(a.T("apps.colDir"), 160);
            appMigList.Columns.Add(a.T("apps.colDesc"), 144);
            appMigList.Columns.Add(a.T("apps.colState"), 76);
            a.AddListViewHeaderTheme(appMigList);
            detailApps.Controls.Add(appMigList);

            btnAppMigrate = new Button();
            btnAppMigrate.Text = a.T("apps.btnMigrate");
            btnAppMigrate.Location = new Point(12, 404);
            btnAppMigrate.Size = new Size(160, 28);
            btnAppMigrate.Enabled = false;
            detailApps.Controls.Add(btnAppMigrate);

            btnAppMigrateUndo = new Button();
            btnAppMigrateUndo.Text = a.T("apps.btnMigrateUndo");
            btnAppMigrateUndo.Location = new Point(180, 404);
            btnAppMigrateUndo.Size = new Size(160, 28);
            btnAppMigrateUndo.Enabled = false;
            detailApps.Controls.Add(btnAppMigrateUndo);

            txtAppNote = new TextBox();
            txtAppNote.Multiline = true;
            txtAppNote.ReadOnly = true;
            txtAppNote.ScrollBars = ScrollBars.Vertical;
            txtAppNote.Location = new Point(12, 444);
            txtAppNote.Size = new Size(396, 170);
            txtAppNote.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            txtAppNote.Font = new Font("Microsoft YaHei UI", 8f);
            detailApps.Controls.Add(txtAppNote);
            SetDetailMode(false);
        }

        private void StyleTab(Button b, bool active)
        {
            if (b == null) return;
            b.Tag = active ? "accent" : "";
            b.FlatStyle = FlatStyle.Flat;
            if (a.Pal.Count == 0) return;
            if (active)
            {
                b.BackColor = a.P("accent");
                b.ForeColor = a.P("selFg");
                b.FlatAppearance.BorderColor = a.P("accent");
                b.FlatAppearance.MouseOverBackColor = a.P("accentHover");
            }
            else
            {
                b.BackColor = a.P("btn");
                b.ForeColor = a.P("fg");
                b.FlatAppearance.BorderColor = a.P("border");
                b.FlatAppearance.MouseOverBackColor = a.P("btnHover");
            }
        }

        private void SetDetailMode(bool migrate)
        {
            appDetailMigMode = migrate;
            lblCleanCap.Visible = !migrate;
            btnAppScan.Visible = !migrate;
            btnAppClean.Visible = !migrate;
            appCleanList.Visible = !migrate;
            lblMigCap.Visible = migrate;
            appMigList.Visible = migrate;
            btnAppMigrate.Visible = migrate;
            btnAppMigrateUndo.Visible = migrate;
            StyleTab(btnTabClean, !migrate);
            StyleTab(btnTabMigrate, migrate);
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
                    if (item == null || item.Tag == null)
                    {
                        if (item != null) e.NewValue = e.CurrentValue;
                        return;
                    }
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

            appsView.ColumnClick += delegate(object sender, ColumnClickEventArgs e)
            {
                try
                {
                    int col = 0;
                    if (e.Column == 0) col = 1;
                    else if (e.Column == 4) col = 2;
                    else return;
                    if (appSortCol != col)
                    {
                        appSortCol = col;
                        appSortDir = 1;
                    }
                    else if (appSortDir == 1)
                    {
                        appSortDir = -1;
                    }
                    else if (appSortDir == -1)
                    {
                        appSortCol = 0;
                        appSortDir = 0;
                    }
                    else
                    {
                        appSortDir = 1;
                    }
                    UpdateSortHeaders();
                    SortAppsList();
                    RebuildAppsList();
                }
                catch (Exception ex) { a.LogStart("apps sort error: " + ex.Message); }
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

            chkAppMigOnly.Click += delegate(object sender, EventArgs e)
            {
                try
                {
                    if (chkAppMigOnly.Checked)
                    {
                        a.SetStatus(a.T("apps.checkingMigrated"));
                        Application.DoEvents();
                    }
                    RebuildAppsList();
                }
                catch (Exception ex) { a.LogStart("apps migrated filter error: " + ex.Message); }
            };

            btnTabClean.Click += delegate
            {
                try { SetDetailMode(false); }
                catch (Exception ex) { a.LogStart("apps tab clean error: " + ex.Message); }
            };

            btnTabMigrate.Click += delegate
            {
                try { SetDetailMode(true); }
                catch (Exception ex) { a.LogStart("apps tab migrate error: " + ex.Message); }
            };

            btnAppForceClean.Click += delegate(object sender, EventArgs e)
            {
                try { StartAppForceClean(); }
                catch (Exception ex)
                {
                    a.LogStart("app force clean error: " + ex.Message);
                    a.ShowMsg(a.T("apps.forceCleanFailed") + " " + ex.Message, "error");
                }
            };

            btnAppBatchUninstall.Click += delegate(object sender, EventArgs e)
            {
                try { StartBatchUninstall(); }
                catch (Exception ex)
                {
                    a.LogStart("app batch uninstall error: " + ex.Message);
                    a.ShowMsg(a.T("apps.uninstallFailed") + " " + ex.Message, "error");
                }
            };

            btnAppUninstall.Click += delegate(object sender, EventArgs e)
            {
                try { StartAppUninstall(); }
                catch (Exception ex)
                {
                    a.LogStart("app uninstall error: " + ex.Message);
                    a.ShowMsg(a.T("apps.uninstallFailed") + " " + ex.Message, "error");
                }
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

            btnAppMigrateUndo.Click += delegate(object sender, EventArgs e)
            {
                try { StartAppMigrateUndo(); }
                catch (Exception ex)
                {
                    a.LogStart("app undo migrate error: " + ex.Message);
                    a.ShowMsg(a.T("apps.undoFailed") + " " + ex.Message, "error");
                }
            };
        }

        // ---------------------------------------------------------------- public

        public void OnShow()
        {
            chkAppStore.Checked = a.SettingBool("includeStore");
            if (appsList.Count == 0 && !appsLoading) LoadAppsList();
            a.UpdateHeaderInfo();
        }

        public void ReloadList()
        {
            if (appBusy || appsLoading) return;
            LoadAppsList();
        }

        // ---------------------------------------------------------------- busy state

        private void SetAppBusy(bool busy)
        {
            appBusy = busy;
            RefreshAppButtons();
        }

        private void RefreshAppButtons()
        {
            bool busy = appBusy || appsLoading;
            SoftwareApp app = appCurrent;
            bool hasApp = app != null;
            btnAppUninstall.Enabled = !busy && hasApp && AppHasUninstaller(app);
            btnAppForceClean.Enabled = !busy && hasApp && IsForceCleanAvailable(app);
            bool hasRules = false;
            if (hasApp)
            {
                AppState st = GetAppRulesFor(app);
                hasRules = st != null && st.Rules != null && st.Rules.Count > 0;
            }
            btnAppScan.Enabled = !busy && hasApp && hasRules;
            btnAppClean.Enabled = !busy && hasApp && hasRules;
            btnAppMigrate.Enabled = !busy && hasApp && appCanMigrate;
            btnAppMigrateUndo.Enabled = !busy && hasApp && appAnyMigLink;
            btnAppBatchUninstall.Enabled = !busy;
            btnAppReload.Enabled = !busy;
            chkAppStore.Enabled = !busy;
            chkAppMigOnly.Enabled = !busy;
            appsView.Enabled = !busy;
            txtAppSearch.Enabled = !busy;
            appCleanList.Enabled = !busy;
            appMigList.Enabled = !busy;
        }

        // ---------------------------------------------------------------- app list

        private string AppIconKey(SoftwareApp app)
        {
            if (app == null) return "";
            return (app.Id ?? "") + "|" + (app.IconPath ?? "") + "|" + app.IconIndex.ToString() + "|" + (app.InstallLocation ?? "");
        }

        private void ResetAppIcons()
        {
            try { appsView.Items.Clear(); } catch { }
            foreach (Bitmap b in appIconOwned) { try { b.Dispose(); } catch { } }
            appIconOwned.Clear();
            if (appFallbackBitmap != null) { try { appFallbackBitmap.Dispose(); } catch { } appFallbackBitmap = null; }
            appIconBitmaps.Clear();
            appIconIndex.Clear();
            appFallbackIndex = -1;
            try { if (appIcons != null) appIcons.Images.Clear(); } catch { }
        }

        private Bitmap LoadIconBitmap(string path, int index)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
                string ext = Path.GetExtension(path).ToLowerInvariant();
                if (ext == ".ico")
                {
                    try { using (Icon ic = new Icon(path, new Size(32, 32))) return ic.ToBitmap(); }
                    catch { }
                }
                Icon ico = Native.ExtractIconFromFile(path, index, false);
                if (ico == null)
                {
                    try { ico = Icon.ExtractAssociatedIcon(path); }
                    catch { ico = null; }
                }
                if (ico == null) return null;
                using (ico)
                {
                    using (Bitmap src = ico.ToBitmap())
                    {
                        Bitmap bmp = new Bitmap(32, 32);
                        using (Graphics g = Graphics.FromImage(bmp))
                        {
                            g.Clear(Color.Transparent);
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            g.DrawImage(src, new Rectangle(0, 0, 32, 32));
                        }
                        return bmp;
                    }
                }
            }
            catch { return null; }
        }

        private string FindBestExe(SoftwareApp app)
        {
            try
            {
                string loc = app.InstallLocation ?? "";
                if (loc.Length == 0 || !Directory.Exists(loc)) return "";
                if (app.Profile != null && app.Profile.Exe != null)
                {
                    foreach (string en in app.Profile.Exe)
                    {
                        if (string.IsNullOrEmpty(en)) continue;
                        string p = Path.Combine(loc, en);
                        if (File.Exists(p)) return p;
                    }
                }
                string[] files = Directory.GetFiles(loc, "*.exe");
                string[] bad = new string[] { "unins", "uninstall", "setup", "update", "updater", "crash", "helper", "install", "vc_redist" };
                string best = "";
                long bestLen = -1;
                foreach (string f in files)
                {
                    string nm = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                    bool skip = false;
                    foreach (string b in bad) { if (nm.StartsWith(b) || nm.Contains("unins")) { skip = true; break; } }
                    if (skip) continue;
                    long len = 0;
                    try { len = new FileInfo(f).Length; } catch { }
                    if (len > bestLen) { bestLen = len; best = f; }
                }
                return best;
            }
            catch { return ""; }
        }

        private Bitmap BuildAppIconBitmap(SoftwareApp app)
        {
            try
            {
                if (app == null) return null;
                string iconPath = app.IconPath ?? "";
                if (iconPath.Length > 0)
                {
                    Bitmap bmp = LoadIconBitmap(iconPath, app.IconIndex);
                    if (bmp != null) return bmp;
                }
                string exe = FindBestExe(app);
                if (exe.Length > 0)
                {
                    Bitmap bmp2 = LoadIconBitmap(exe, 0);
                    if (bmp2 != null) return bmp2;
                }
            }
            catch { }
            return null;
        }

        private int EnsureAppIcon(SoftwareApp app)
        {
            string key = AppIconKey(app);
            int idx;
            if (appIconIndex.TryGetValue(key, out idx)) return idx;
            Bitmap bmp = BuildAppIconBitmap(app);
            if (bmp != null)
            {
                appIconOwned.Add(bmp);
                appIcons.Images.Add(bmp);
                idx = appIcons.Images.Count - 1;
                appIconIndex[key] = idx;
                appIconBitmaps[key] = bmp;
                return idx;
            }
            if (appFallbackIndex < 0)
            {
                if (appFallbackBitmap == null)
                {
                    try { appFallbackBitmap = SystemIcons.Application.ToBitmap(); }
                    catch { appFallbackBitmap = new Bitmap(32, 32); }
                }
                appIcons.Images.Add(appFallbackBitmap);
                appFallbackIndex = appIcons.Images.Count - 1;
            }
            appIconIndex[key] = appFallbackIndex;
            appIconBitmaps[key] = appFallbackBitmap;
            return appFallbackIndex;
        }

        private string AppMigKey(SoftwareApp app)
        {
            if (app == null) return "";
            return (app.Id ?? "") + "|" + (app.Name ?? "");
        }

        private bool IsAppMigratedCached(SoftwareApp app)
        {
            if (app == null) return false;
            string key = AppMigKey(app);
            bool v;
            if (appMigratedCache.TryGetValue(key, out v)) return v;
            try { v = Engine.HasMigratedContent(app); }
            catch { v = false; }
            appMigratedCache[key] = v;
            return v;
        }

        private void UpdateSortHeaders()
        {
            if (appsView == null || appsView.Columns.Count < 5) return;
            string nameTag = "both";
            string dateTag = "both";
            if (appSortCol == 1) nameTag = appSortDir > 0 ? "asc" : "desc";
            else if (appSortCol == 2) dateTag = appSortDir > 0 ? "asc" : "desc";
            appsView.Columns[0].Text = a.T("apps.colName");
            appsView.Columns[4].Text = a.T("apps.colInstallDate");
            appsView.Columns[0].Tag = nameTag;
            appsView.Columns[4].Tag = dateTag;
            appsView.Invalidate();
        }

        private static DateTime AppInstallDateValue(SoftwareApp app)
        {
            if (app == null) return DateTime.MinValue;
            string s = (app.InstallDate ?? "").Trim();
            if (s.Length == 0) return DateTime.MinValue;
            string digits = "";
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c >= '0' && c <= '9') digits += c;
            }
            if (digits.Length == 8)
            {
                int y, m, d;
                if (int.TryParse(digits.Substring(0, 4), out y) &&
                    int.TryParse(digits.Substring(4, 2), out m) &&
                    int.TryParse(digits.Substring(6, 2), out d))
                {
                    try
                    {
                        if (y >= 1990 && y <= 2200) return new DateTime(y, m, d);
                    }
                    catch { }
                }
            }
            if (digits.Length == 10 && (digits[0] == '1' || digits[0] == '2'))
            {
                long sec;
                if (long.TryParse(digits, out sec))
                {
                    try
                    {
                        return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(sec).ToLocalTime();
                    }
                    catch { }
                }
            }
            DateTime dt;
            string[] formats = new string[] {
                "ddd MMM dd HH:mm:ss 'CST' yyyy",
                "ddd MMM dd HH:mm:ss yyyy",
                "yyyy-MM-dd",
                "yyyy/MM/dd",
                "yyyy.MM.dd"
            };
            if (DateTime.TryParseExact(s, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt)) return dt;
            if (DateTime.TryParse(s, out dt)) return dt;
            return DateTime.MinValue;
        }

        private static string AppInstallDateText(SoftwareApp app)
        {
            DateTime dt = AppInstallDateValue(app);
            if (dt != DateTime.MinValue) return dt.ToString("yyyy-MM-dd");
            string s = (app == null) ? "" : (app.InstallDate ?? "").Trim();
            return s.Length > 0 ? s : "-";
        }

        private void SortAppsList()
        {
            if (appSortCol == 2)
            {
                if (appSortDir < 0)
                {
                    appsList = appsList
                        .OrderBy(x => AppInstallDateValue(x) == DateTime.MinValue ? 1 : 0)
                        .ThenByDescending(x => AppInstallDateValue(x))
                        .ThenBy(x => (x.Name ?? "").ToLowerInvariant())
                        .ToList();
                }
                else
                {
                    appsList = appsList
                        .OrderBy(x => AppInstallDateValue(x) == DateTime.MinValue ? 1 : 0)
                        .ThenBy(x => AppInstallDateValue(x))
                        .ThenBy(x => (x.Name ?? "").ToLowerInvariant())
                        .ToList();
                }
            }
            else if (appSortCol == 1 && appSortDir < 0)
            {
                appsList = appsList
                    .OrderByDescending(x => (x.Name ?? "").ToLowerInvariant())
                    .ThenByDescending(x => (x.Version ?? "").ToLowerInvariant())
                    .ToList();
            }
            else
            {
                appsList = appsList
                    .OrderBy(x => (x.Name ?? "").ToLowerInvariant())
                    .ThenBy(x => (x.Version ?? "").ToLowerInvariant())
                    .ToList();
            }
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
                    if (chkAppMigOnly.Checked && !IsAppMigratedCached(app)) continue;
                    if (q.Length > 0)
                    {
                        string hay = ((app.Name ?? "") + " " + (app.Publisher ?? "") + " " + (app.InstallLocation ?? "")).ToLowerInvariant();
                        if (!hay.Contains(q)) continue;
                    }
                    ListViewItem row = new ListViewItem(app.Name ?? "", EnsureAppIcon(app));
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
                    row.SubItems.Add(AppInstallDateText(app));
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
            int gen = ++appsLoadGen;
            appsLoading = true;
            RefreshAppButtons();
            bool includeStore = a.SettingBool("includeStore");
            List<Profile> profiles = a.Profiles;
            a.SetStatus(a.T("apps.loading"));
            UiAsync.Run(a.Form, delegate()
            {
                List<SoftwareApp> raw = new List<SoftwareApp>();
                string loadErr = "";
                try
                {
                    raw = Engine.GetSoftwareList(profiles, includeStore);
                    if (raw == null) raw = new List<SoftwareApp>();
                }
                catch (Exception ex)
                {
                    loadErr = ex.Message;
                    raw = new List<SoftwareApp>();
                }
                List<SoftwareApp> outList = new List<SoftwareApp>();
                foreach (SoftwareApp app in raw)
                {
                    if (app == null) continue;
                    if (Engine.IsSteamGameApp(app)) continue;
                    outList.Add(app);
                }
                List<SoftwareApp> sorted = outList;
                string errText = loadErr;
                UiAsync.Post(a.Form, delegate()
                {
                    if (gen != appsLoadGen) return;
                    appsLoading = false;
                    if (errText.Length > 0) a.LogStart("software list error: " + errText);
                    appsList = sorted;
                    SortAppsList();
                    UpdateSortHeaders();
                    appState = new Dictionary<string, AppState>(StringComparer.OrdinalIgnoreCase);
                    appMigratedCache.Clear();
                    ResetAppIcons();
                    RebuildAppsList();
                    SoftwareApp still = null;
                    if (appCurrent != null)
                    {
                        string curKey = appCurrent.Id ?? "";
                        foreach (SoftwareApp cand in appsList)
                        {
                            if (string.Equals(cand.Id ?? "", curKey, StringComparison.OrdinalIgnoreCase)) { still = cand; break; }
                        }
                    }
                    UpdateAppDetail(still);
                });
            }, delegate(Exception ex)
            {
                UiAsync.Post(a.Form, delegate()
                {
                    if (gen != appsLoadGen) return;
                    appsLoading = false;
                    RefreshAppButtons();
                    a.LogStart("software list error: " + ex.Message);
                });
            });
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
            appInstallLinkItem = null;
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
                picAppIcon.Image = null;
                appCanMigrate = false;
                appAnyMigLink = false;
                btnTabClean.Text = string.Format(a.T("apps.tabClean"), 0);
                btnTabMigrate.Text = string.Format(a.T("apps.tabMigrate"), 0);
                RefreshAppButtons();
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
            EnsureAppIcon(app);
            Bitmap curIcon;
            if (appIconBitmaps.TryGetValue(AppIconKey(app), out curIcon)) picAppIcon.Image = curIcon;
            else picAppIcon.Image = appFallbackBitmap;
            AppState st = GetAppRulesFor(app);
            InstallMigrationInfo insMig = new InstallMigrationInfo();
            try { insMig = Engine.GetInstallMigrationInfo(app); } catch { }
            int migShowCount = st.Migrate.Count + ((insMig.IsMigrated || insMig.CanMigrate) ? 1 : 0);
            btnTabClean.Text = string.Format(a.T("apps.tabClean"), st.Rules.Count);
            btnTabMigrate.Text = string.Format(a.T("apps.tabMigrate"), migShowCount);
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
            if (st.Migrate.Count == 0 && !insMig.IsMigrated && !insMig.CanMigrate) notes.Add(a.T("apps.noteNoMigrate"));
            if (insMig.IsMigrated)
            {
                if (insMig.IsLink)
                {
                    notes.Add(string.Format(a.T("apps.noteInstallLink"), insMig.Source, insMig.Target));
                    notes.Add(a.T("apps.noteInstallUndo"));
                }
                else
                {
                    notes.Add(string.Format(a.T("apps.noteInstallOther"), insMig.Source));
                    notes.Add(a.T("apps.noteInstallReadOnly"));
                }
            }
            else if (insMig.CanMigrate)
            {
                notes.Add(a.T("apps.noteInstallLocal"));
            }
            notes.Add("");
            notes.Add(a.T("apps.noteJunction"));
            if (!string.IsNullOrEmpty(app.InstallLocation))
            {
                notes.Add("");
                notes.Add(string.Format(a.T("apps.pathFmt"), app.InstallLocation));
            }

            foreach (Rule r in st.Rules)
            {
                ListViewItem row = new ListViewItem(r.Desc ?? "");
                row.Tag = r;
                row.SubItems.Add("");
                row.SubItems.Add(a.T("apps.stUnchecked"));
                appCleanList.Items.Add(row);
                appRuleChecked[r.Id ?? ""] = false;
            }
            bool anyMigLink = false;
            if (insMig.IsMigrated || insMig.CanMigrate)
            {
                ListViewItem irow = new ListViewItem(a.T("apps.migInstallDir"));
                string detail = insMig.Source ?? "";
                if (insMig.IsLink && !string.IsNullOrEmpty(insMig.Target)) detail = (insMig.Source ?? "") + " -> " + insMig.Target;
                bool selectable = (insMig.IsLink || insMig.CanMigrate) && !string.IsNullOrEmpty(insMig.Source);
                if (selectable)
                {
                    MigrateItem im = new MigrateItem();
                    im.Path = insMig.Source;
                    im.Name = Path.GetFileName(insMig.Source.TrimEnd('\\'));
                    im.Desc = a.T("apps.migInstallDir");
                    appInstallLinkItem = im;
                    irow.Tag = im;
                    appMigChecked[im.Path ?? ""] = false;
                    if (insMig.IsLink) anyMigLink = true;
                }
                else
                {
                    irow.Tag = null;
                }
                irow.SubItems.Add(detail);
                string stateTxt = a.T("apps.migLocal");
                if (insMig.IsLink) stateTxt = a.T("apps.migLink");
                else if (insMig.IsMigrated) stateTxt = a.T("apps.migOtherDrive");
                irow.SubItems.Add(stateTxt);
                irow.ToolTipText = detail;
                appMigList.ShowItemToolTips = true;
                appMigList.Items.Add(irow);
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
                            anyMigLink = true;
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
            if (anyMigLink) notes.Add(a.T("apps.noteUndo"));
            appCanMigrate = st.Migrate.Count > 0 || (insMig.CanMigrate && !string.IsNullOrEmpty(insMig.Source));
            appAnyMigLink = anyMigLink;
            txtAppNote.Text = string.Join("\r\n", notes.ToArray());
            RefreshAppButtons();
        }

        // ---------------------------------------------------------------- scan / clean / migrate

        private void StartAppScan()
        {
            if (appBusy) return;
            SoftwareApp app = appCurrent;
            if (app == null) return;
            AppState st = GetAppRulesFor(app);
            List<Rule> rules = st.Rules;
            if (rules == null) rules = new List<Rule>();
            if (rules.Count == 0) return;
            appRuleScanned = true;
            int total = rules.Count;
            SetAppBusy(true);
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
                    string id = r.Id ?? "";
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
                        appRuleSizes[id] = mbv;
                        appRuleKnown[id] = kn;
                    });
                }
                UiAsync.Post(a.Form, delegate()
                {
                    FinishAppScan(app);
                });
            }, delegate(Exception ex)
            {
                UiAsync.Post(a.Form, delegate()
                {
                    a.ResetProgress();
                    SetAppBusy(false);
                    a.LogStart("app scan error: " + ex.Message);
                });
            });
        }

        private void FinishAppScan(SoftwareApp app)
        {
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
            SetAppBusy(false);
            a.SetStatus(string.Format(a.T("apps.scanDone"), app.Name ?? ""));
        }

        private void StartAppClean()
        {
            if (appBusy) return;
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
            int total = sel.Count;
            SetAppBusy(true);
            a.SetProgress(0, total);
            a.SetStatus(a.T("status.cleaningRule") + " 0/" + total);
            UiAsync.Run(a.Form, delegate()
            {
                int i = 0;
                double freed = 0.0;
                int locked = 0;
                int errors = 0;
                List<string> logLines = new List<string>();
                logLines.Add("==== CleanC app clean " + (app.Name ?? "") + " " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ====");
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
                        logLines.Add(string.Format("[{0}] {1}  freed={2} MB  locked={3}", cur.Id ?? "", cur.Desc ?? "", res.FreedMB, res.Locked));
                    }
                    catch (Exception ex)
                    {
                        errors++;
                        logLines.Add(string.Format("[{0}] ERROR {1}", cur.Id ?? "", ex.Message));
                    }
                }
                try
                {
                    File.AppendAllText(a.LogPath, string.Join("\r\n", logLines.ToArray()) + "\r\n", new UTF8Encoding(true));
                }
                catch { }
                double f = freed;
                int l = locked;
                int errs = errors;
                UiAsync.Post(a.Form, delegate()
                {
                    a.ResetProgress();
                    SetAppBusy(false);
                    StartAppScan();
                    a.UpdateHeaderInfo();
                    string done = string.Format(a.T("apps.cleanDone"), app.Name ?? "", App.FormatSize(f), l);
                    if (errs > 0) done += "  " + string.Format(a.T("clean.doneErrors"), errs);
                    a.ShowMsg(done, "info");
                });
            }, delegate(Exception ex)
            {
                UiAsync.Post(a.Form, delegate()
                {
                    a.ResetProgress();
                    SetAppBusy(false);
                    a.LogStart("app clean error: " + ex.Message);
                    a.ShowMsg(ex.Message, "error");
                });
            });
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
            HashSet<string> selPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (st.Migrate != null)
            {
                foreach (MigrateItem m in st.Migrate)
                {
                    bool chk = false;
                    appMigChecked.TryGetValue(m.Path ?? "", out chk);
                    if (!chk) continue;
                    if (string.IsNullOrEmpty(m.Path) || !selPaths.Add(m.Path)) continue;
                    sel.Add(m);
                }
            }
            bool installLinkChecked = false;
            if (appInstallLinkItem != null)
            {
                bool chk = false;
                appMigChecked.TryGetValue(appInstallLinkItem.Path ?? "", out chk);
                if (chk)
                {
                    bool isLink = false;
                    try { isLink = !string.IsNullOrEmpty(appInstallLinkItem.Path) && Engine.PathExists(appInstallLinkItem.Path) && Native.IsReparse(appInstallLinkItem.Path); }
                    catch { }
                    if (isLink) installLinkChecked = true;
                    else if (!string.IsNullOrEmpty(appInstallLinkItem.Path) && selPaths.Add(appInstallLinkItem.Path)) sel.Add(appInstallLinkItem);
                }
            }
            if (sel.Count == 0)
            {
                a.ShowMsg(a.T(installLinkChecked ? "apps.migInstallAlreadyLink" : "apps.migNoneSelected"), "info");
                return;
            }
            string root = SelectAppMigrateRoot("");
            if (string.IsNullOrEmpty(root)) return;
            string msg = string.Format(a.T("apps.confirmMigrate"), app.Name ?? "", sel.Count, root);
            if (!a.ShowAsk(msg, "warn")) return;
            int total = sel.Count;
            string alreadyTxt = a.T("shader.rAlready");
            SetAppBusy(true);
            a.SetProgress(0, total);
            a.SetStatus(a.T("status.migratingRule") + " 0/" + total);
            UiAsync.Run(a.Form, delegate()
            {
                int i = 0;
                int moved = 0;
                int failed = 0;
                List<string> details = new List<string>();
                List<string> logLines = new List<string>();
                logLines.Add("==== CleanC app migrate " + (app.Name ?? "") + " -> " + root + " " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ====");
                foreach (MigrateItem m in sel)
                {
                    i++;
                    int idx = i;
                    MigrateItem cur = m;
                    UiAsync.Post(a.Form, delegate()
                    {
                        a.SetProgress(idx, total);
                        a.SetStatus(a.T("status.migratingRule") + " " + idx + "/" + total + "  " + (cur.Desc ?? ""));
                    });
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
                        details.Add("[OK] " + (m.Desc ?? "") + " : " + alreadyTxt);
                    }
                    else
                    {
                        failed++;
                        logLines.Add(string.Format("[{0}] FAILED {1}", m.Name ?? "", r.Message ?? ""));
                        details.Add("[FAIL] " + (m.Desc ?? "") + " : " + (r.Message ?? ""));
                    }
                }
                try
                {
                    File.AppendAllText(a.LogPath, string.Join("\r\n", logLines.ToArray()) + "\r\n", new UTF8Encoding(true));
                }
                catch { }
                int mv = moved;
                int fl = failed;
                List<string> det = details;
                UiAsync.Post(a.Form, delegate()
                {
                    a.ResetProgress();
                    SetAppBusy(false);
                    appMigratedCache.Clear();
                    if (chkAppMigOnly.Checked) RebuildAppsList();
                    UpdateAppDetail(app);
                    a.UpdateHeaderInfo();
                    string summary = string.Format(a.T("apps.migrateDone"), mv, fl);
                    string show = summary;
                    if (det.Count > 0)
                    {
                        List<string> keep = new List<string>();
                        for (int k = 0; k < det.Count && k < 12; k++) keep.Add(det[k]);
                        show = summary + "\r\n\r\n" + string.Join("\r\n", keep.ToArray());
                    }
                    if (fl > 0) a.ShowMsg(show, "warn");
                    else a.ShowMsg(show, "info");
                });
            }, delegate(Exception ex)
            {
                UiAsync.Post(a.Form, delegate()
                {
                    a.ResetProgress();
                    SetAppBusy(false);
                    a.LogStart("app migrate error: " + ex.Message);
                    a.ShowMsg(ex.Message, "error");
                });
            });
        }

        private void StartAppMigrateUndo()
        {
            SoftwareApp app = appCurrent;
            if (app == null) return;
            AppState st = GetAppRulesFor(app);
            List<MigrateItem> links = new List<MigrateItem>();
            HashSet<string> linkPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int checkedLocal = 0;
            if (st.Migrate != null)
            {
                foreach (MigrateItem m in st.Migrate)
                {
                    bool chk = false;
                    appMigChecked.TryGetValue(m.Path ?? "", out chk);
                    if (!chk) continue;
                    bool isLink = false;
                    try { isLink = !string.IsNullOrEmpty(m.Path) && Engine.PathExists(m.Path) && Native.IsReparse(m.Path); }
                    catch { }
                    if (isLink && linkPaths.Add(m.Path)) links.Add(m);
                    else if (!isLink) checkedLocal++;
                }
            }
            if (appInstallLinkItem != null)
            {
                bool chk = false;
                appMigChecked.TryGetValue(appInstallLinkItem.Path ?? "", out chk);
                if (chk)
                {
                    bool isLink = false;
                    try { isLink = !string.IsNullOrEmpty(appInstallLinkItem.Path) && Engine.PathExists(appInstallLinkItem.Path) && Native.IsReparse(appInstallLinkItem.Path); }
                    catch { }
                    if (isLink && linkPaths.Add(appInstallLinkItem.Path)) links.Add(appInstallLinkItem);
                    else if (!isLink) checkedLocal++;
                }
            }
            if (links.Count == 0)
            {
                a.ShowMsg(a.T(checkedLocal > 0 ? "apps.migUndoNotLinked" : "apps.migUndoNone"), "info");
                return;
            }
            string msg = string.Format(a.T("apps.confirmMigrateUndo"), app.Name ?? "", links.Count);
            if (!a.ShowAsk(msg, "warn")) return;
            int total = links.Count;
            SetAppBusy(true);
            a.SetProgress(0, total);
            a.SetStatus(a.T("status.undoingRule") + " 0/" + total);
            UiAsync.Run(a.Form, delegate()
            {
                int i = 0;
                int restored = 0;
                int failed = 0;
                List<string> details = new List<string>();
                List<string> logLines = new List<string>();
                logLines.Add("==== CleanC app undo migrate " + (app.Name ?? "") + " " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ====");
                foreach (MigrateItem m in links)
                {
                    i++;
                    int idx = i;
                    MigrateItem cur = m;
                    UiAsync.Post(a.Form, delegate()
                    {
                        a.SetProgress(idx, total);
                        a.SetStatus(a.T("status.undoingRule") + " " + idx + "/" + total + "  " + (cur.Desc ?? ""));
                    });
                    MoveResult r = Engine.UndoDirectoryMigration(m.Path ?? "", true, m.Desc ?? "");
                    if (string.Equals(r.Status, "restored", StringComparison.OrdinalIgnoreCase))
                    {
                        restored++;
                        logLines.Add(string.Format("[{0}] restored {1} <- {2} : {3}", m.Name ?? "", r.Source ?? "", r.Target ?? "", r.Message ?? ""));
                        string extra = "";
                        if (!string.IsNullOrEmpty(r.Message) && r.Message.IndexOf("could not be removed", StringComparison.OrdinalIgnoreCase) >= 0) extra = " (" + r.Message + ")";
                        details.Add("[OK] " + (m.Desc ?? "") + " -> " + (r.Source ?? "") + extra);
                    }
                    else
                    {
                        failed++;
                        logLines.Add(string.Format("[{0}] FAILED {1} : {2}", m.Name ?? "", r.Status ?? "", r.Message ?? ""));
                        details.Add("[FAIL] " + (m.Desc ?? "") + " : " + (r.Message ?? ""));
                    }
                }
                try { File.AppendAllText(a.LogPath, string.Join("\r\n", logLines.ToArray()) + "\r\n", new UTF8Encoding(true)); }
                catch { }
                int rs = restored;
                int fl = failed;
                List<string> det = details;
                UiAsync.Post(a.Form, delegate()
                {
                    a.ResetProgress();
                    SetAppBusy(false);
                    appMigratedCache.Clear();
                    if (chkAppMigOnly.Checked) RebuildAppsList();
                    UpdateAppDetail(app);
                    a.UpdateHeaderInfo();
                    string summary = string.Format(a.T("apps.migrateUndoDone"), rs, fl);
                    string show = summary;
                    if (det.Count > 0)
                    {
                        List<string> keep = new List<string>();
                        for (int k = 0; k < det.Count && k < 12; k++) keep.Add(det[k]);
                        show = summary + "\r\n\r\n" + string.Join("\r\n", keep.ToArray());
                    }
                    if (fl > 0) a.ShowMsg(show, "warn");
                    else a.ShowMsg(show, "info");
                });
            }, delegate(Exception ex)
            {
                UiAsync.Post(a.Form, delegate()
                {
                    a.ResetProgress();
                    SetAppBusy(false);
                    a.LogStart("app undo migrate error: " + ex.Message);
                    a.ShowMsg(a.T("apps.undoFailed") + " " + ex.Message, "error");
                });
            });
        }

        private void StartAppUninstall()
        {
            if (appBusy) return;
            SoftwareApp app = appCurrent;
            if (app == null) return;
            string name = app.Name ?? "";
            if (!a.ShowAsk(string.Format(a.T("apps.confirmUninstall"), name), "warn")) return;
            SetAppBusy(true);
            a.SetStatus(a.T("apps.snapshotting"));
            string stUninstalling = string.Format(a.T("apps.uninstalling"), name);
            string stScanning = a.T("apps.uninstallScanning");

            // Snapshot, start, wait, settle and the leftover scan all run on a worker thread,
            // so the main window stays responsive while the uninstaller is running.
            UiAsync.Run(a.Form, delegate()
            {
                UninstallSnapshot snap = null;
                try { snap = Engine.TakeSnapshot(app); } catch { snap = null; }
                string err;
                Process p = Engine.StartUninstaller(app, out err);
                if (p == null)
                {
                    string errMsg = err ?? "";
                    UiAsync.Post(a.Form, delegate()
                    {
                        SetAppBusy(false);
                        a.SetStatus(a.T("status.ready"));
                        a.ShowMsg(string.Format(a.T("apps.uninstallFailed"), errMsg), "warn");
                    });
                    return;
                }
                DateTime started = DateTime.Now;
                UiAsync.Post(a.Form, delegate() { a.SetStatus(stUninstalling); });
                WaitForUninstaller(app, p, started);
                WaitRegistrySettle(app, started);

                bool still = Engine.AppStillListed(app);
                if (still)
                {
                    UiAsync.Post(a.Form, delegate()
                    {
                        SetAppBusy(false);
                        a.ResetProgress();
                        a.SetStatus(a.T("apps.uninstallCancelled"));
                        a.ShowMsg(a.T("apps.uninstallCancelledMsg"), "warn");
                        LoadAppsList();
                    });
                    return;
                }

                UiAsync.Post(a.Form, delegate() { a.SetStatus(stScanning); });
                List<LeftoverItem> leftovers = Engine.ScanLeftoversAfter(app, snap);
                List<string> logLines = new List<string>();
                logLines.Add("==== CleanC uninstall " + name + " " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ====");
                logLines.Add(SnapshotLogLine(snap));
                if (leftovers.Count == 0)
                {
                    AppendLogLines(logLines);
                    UiAsync.Post(a.Form, delegate()
                    {
                        SetAppBusy(false);
                        a.SetStatus(a.T("status.ready"));
                        a.ShowMsg(string.Format(a.T("apps.uninstallDoneNoLeftover"), name), "info");
                        appCurrent = null;
                        UpdateAppDetail(null);
                        LoadAppsList();
                        a.UpdateHeaderInfo();
                    });
                    return;
                }
                UiAsync.Post(a.Form, delegate()
                {
                    FinishAppLeftovers(app, leftovers, logLines);
                });
            }, delegate(Exception ex)
            {
                UiAsync.Post(a.Form, delegate()
                {
                    SetAppBusy(false);
                    a.ResetProgress();
                    a.LogStart("app uninstall error: " + ex.Message);
                    a.SetStatus(a.T("status.ready"));
                    a.ShowMsg(a.T("apps.uninstallFailed") + " " + ex.Message, "error");
                });
            });
        }

        private void FinishAppLeftovers(SoftwareApp app, List<LeftoverItem> leftovers, List<string> logLines)
        {
            using (LeftoverDialog dlg = new LeftoverDialog(a, app, leftovers))
            {
                if (dlg.ShowDialog(a.Form) == DialogResult.OK)
                {
                    List<LeftoverItem> chosen = new List<LeftoverItem>(dlg.SelectedItems);
                    RemoveLeftoversAsync(chosen, logLines, delegate(int removed, int failed)
                    {
                        AppendLogLines(logLines);
                        string summary = string.Format(a.T("apps.leftoverResult"), removed, failed);
                        if (failed > 0) a.ShowMsg(summary, "warn");
                        else a.ShowMsg(summary, "info");
                        CompleteAppLeftoverFlow();
                    });
                    return;
                }
                logLines.Add("[kept] leftovers=" + leftovers.Count);
                AppendLogLines(logLines);
            }
            CompleteAppLeftoverFlow();
        }

        private void CompleteAppLeftoverFlow()
        {
            SetAppBusy(false);
            appCurrent = null;
            UpdateAppDetail(null);
            LoadAppsList();
            a.UpdateHeaderInfo();
            a.SetStatus(a.T("status.ready"));
        }

        private void AppendLogLines(List<string> lines)
        {
            try { File.AppendAllText(a.LogPath, string.Join("\r\n", lines.ToArray()) + "\r\n", new UTF8Encoding(true)); } catch { }
        }

        private string SnapshotLogLine(UninstallSnapshot snap)
        {
            if (snap == null) return "[snapshot] none";
            return "[snapshot] file=" + (string.IsNullOrEmpty(snap.SnapshotFile) ? "-" : snap.SnapshotFile)
                + " regKeys=" + (snap.RegBefore != null ? snap.RegBefore.Count : 0)
                + " roots=" + (snap.Roots != null ? snap.Roots.Count : 0)
                + " regBackup=" + (string.IsNullOrEmpty(snap.RegBackup) ? "-" : snap.RegBackup);
        }

        private void WaitForUninstaller(SoftwareApp app, Process p, DateTime started)
        {
            try
            {
                while (true)
                {
                    bool exited = false;
                    try { exited = p.HasExited; } catch { exited = true; }
                    if (exited && !Engine.UninstallerChildBusy(app, started.AddSeconds(-2))) break;
                    if ((DateTime.Now - started).TotalMinutes > 15) break;
                    System.Threading.Thread.Sleep(120);
                }
            }
            finally { try { p.Dispose(); } catch { } }
        }

        private void WaitRegistrySettle(SoftwareApp app, DateTime started)
        {
            if (string.Equals(app.Source, "store", StringComparison.OrdinalIgnoreCase) || !Engine.AppRegistryKeyExists(app)) return;
            DateTime settle = DateTime.Now;
            while ((DateTime.Now - settle).TotalSeconds < 8)
            {
                if (!Engine.AppRegistryKeyExists(app)) break;
                if (Engine.UninstallerChildBusy(app, started.AddSeconds(-2))) settle = DateTime.Now;
                System.Threading.Thread.Sleep(150);
            }
        }

        private bool IsForceCleanAvailable(SoftwareApp app)
        {
            if (app == null) return false;
            return string.Equals(app.Source, "registry", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrEmpty(app.RegistryKeyPath) && !string.IsNullOrEmpty(app.RegistryHive);
        }

        private bool AppHasUninstaller(SoftwareApp app)
        {
            if (app == null) return false;
            if (string.Equals(app.Source, "store", StringComparison.OrdinalIgnoreCase)) return true;
            return !string.IsNullOrEmpty(app.UninstallString) || !string.IsNullOrEmpty(app.QuietUninstallString);
        }

        private void RemoveLeftoversAsync(List<LeftoverItem> selected, List<string> logLines, Action<int, int> completed)
        {
            IntPtr owner = a.Form.Handle;
            int total = selected.Count;
            UiAsync.Run(a.Form, delegate()
            {
                int removed = 0;
                int failed = 0;
                int i = 0;
                foreach (LeftoverItem it in selected)
                {
                    i++;
                    int idx = i;
                    LeftoverItem cur = it;
                    UiAsync.Post(a.Form, delegate()
                    {
                        a.SetProgress(idx, total);
                        a.SetStatus(a.T("status.cleaningRule") + " " + idx + "/" + total + "  " + (cur.Path ?? ""));
                    });
                    string e2;
                    bool ok = Engine.RemoveLeftover(it, owner, out e2);
                    if (ok)
                    {
                        removed++;
                        logLines.Add("[removed] " + it.Path);
                    }
                    else
                    {
                        failed++;
                        logLines.Add("[failed] " + it.Path + " : " + (e2 ?? ""));
                    }
                }
                int rm = removed;
                int fl = failed;
                UiAsync.Post(a.Form, delegate()
                {
                    a.ResetProgress();
                    if (completed != null) completed(rm, fl);
                });
            }, delegate(Exception ex)
            {
                UiAsync.Post(a.Form, delegate()
                {
                    a.ResetProgress();
                    a.LogStart("app leftover remove error: " + ex.Message);
                    if (completed != null) completed(0, selected.Count);
                });
            });
        }

        private void StartAppForceClean()
        {
            if (appBusy) return;
            SoftwareApp app = appCurrent;
            if (app == null) return;
            string name = app.Name ?? "";
            if (!IsForceCleanAvailable(app)) return;
            if (!a.ShowAsk(string.Format(a.T("apps.confirmForceClean"), name), "warn")) return;
            SetAppBusy(true);
            a.SetStatus(a.T("apps.snapshotting"));
            string stScan = a.T("apps.forceCleanScanning");
            UiAsync.Run(a.Form, delegate()
            {
                UninstallSnapshot snap = null;
                try { snap = Engine.TakeSnapshot(app); } catch { snap = null; }
                UiAsync.Post(a.Form, delegate() { a.SetStatus(stScan); });
                List<LeftoverItem> leftovers = Engine.ScanLeftoversForceClean(app, snap);
                List<string> logLines = new List<string>();
                logLines.Add("==== CleanC force clean " + name + " " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ====");
                logLines.Add(SnapshotLogLine(snap));
                if (leftovers.Count == 0)
                {
                    AppendLogLines(logLines);
                    UiAsync.Post(a.Form, delegate()
                    {
                        SetAppBusy(false);
                        a.SetStatus(a.T("status.ready"));
                        a.ShowMsg(string.Format(a.T("apps.forceCleanNothing"), name), "info");
                    });
                    return;
                }
                UiAsync.Post(a.Form, delegate()
                {
                    FinishAppLeftovers(app, leftovers, logLines);
                });
            }, delegate(Exception ex)
            {
                UiAsync.Post(a.Form, delegate()
                {
                    SetAppBusy(false);
                    a.ResetProgress();
                    a.LogStart("app force clean error: " + ex.Message);
                    a.ShowMsg(a.T("apps.forceCleanFailed") + " " + ex.Message, "error");
                });
            });
        }

        private void StartBatchUninstall()
        {
            if (appBusy) return;
            List<SoftwareApp> sel = new List<SoftwareApp>();
            foreach (ListViewItem row in appsView.SelectedItems)
            {
                SoftwareApp ap = row.Tag as SoftwareApp;
                if (ap != null) sel.Add(ap);
            }
            if (sel.Count == 0)
            {
                a.ShowMsg(a.T("apps.batchPick"), "info");
                return;
            }
            List<string> names = new List<string>();
            foreach (SoftwareApp ap in sel) names.Add(ap.Name ?? "");
            string preview = string.Join(" / ", names.Take(6).ToArray());
            if (names.Count > 6) preview += " ...";
            if (!a.ShowAsk(string.Format(a.T("apps.confirmBatchUninstall"), sel.Count, preview), "warn")) return;

            SetAppBusy(true);
            int appCount = sel.Count;
            a.SetProgress(0, appCount);
            string stillListedTxt = a.T("apps.batchStillListed");
            UiAsync.Run(a.Form, delegate()
            {
                List<string> logLines = new List<string>();
                logLines.Add("==== CleanC batch uninstall (" + appCount + ") " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ====");
                int okCount = 0, failCount = 0, skipCount = 0;
                List<string> failLines = new List<string>();
                List<string> skipLines = new List<string>();
                List<LeftoverItem> allLeft = new List<LeftoverItem>();
                for (int i = 0; i < appCount; i++)
                {
                    SoftwareApp app = sel[i];
                    string name = app.Name ?? "";
                    int stepIdx = i + 1;
                    UiAsync.Post(a.Form, delegate()
                    {
                        a.SetProgress(stepIdx, appCount);
                        a.SetStatus(string.Format(a.T("apps.uninstalling"), name) + "  (" + stepIdx + "/" + appCount + ")");
                    });
                    if (!AppHasUninstaller(app))
                    {
                        skipCount++;
                        skipLines.Add(name);
                        logLines.Add("[skipped] " + name + " : no uninstaller");
                        continue;
                    }
                    UninstallSnapshot snap = null;
                    try { snap = Engine.TakeSnapshot(app); } catch { snap = null; }
                    string err2;
                    Process p = Engine.StartUninstaller(app, out err2);
                    if (p == null)
                    {
                        failCount++;
                        failLines.Add(name + " - " + (err2 ?? ""));
                        logLines.Add("[failed] " + name + " : " + (err2 ?? ""));
                        continue;
                    }
                    DateTime started = DateTime.Now;
                    WaitForUninstaller(app, p, started);
                    WaitRegistrySettle(app, started);
                    if (Engine.AppStillListed(app))
                    {
                        failCount++;
                        failLines.Add(name + " - " + stillListedTxt);
                        logLines.Add("[still listed] " + name);
                        continue;
                    }
                    okCount++;
                    List<LeftoverItem> lo = Engine.ScanLeftoversAfter(app, snap);
                    logLines.Add("[uninstalled] " + name + " leftovers=" + lo.Count);
                    logLines.Add("  " + SnapshotLogLine(snap));
                    allLeft.AddRange(lo);
                }
                int okc = okCount, flc = failCount, skc = skipCount;
                List<string> fls = failLines;
                List<string> sks = skipLines;
                UiAsync.Post(a.Form, delegate()
                {
                    a.ResetProgress();
                    FinishBatchUninstall(okc, flc, skc, fls, sks, allLeft, logLines);
                });
            }, delegate(Exception ex)
            {
                UiAsync.Post(a.Form, delegate()
                {
                    SetAppBusy(false);
                    a.ResetProgress();
                    a.LogStart("app batch uninstall error: " + ex.Message);
                    a.SetStatus(a.T("status.ready"));
                    a.ShowMsg(a.T("apps.uninstallFailed") + " " + ex.Message, "error");
                });
            });
        }

        private void FinishBatchUninstall(int okCount, int failCount, int skipCount, List<string> failLines, List<string> skipLines, List<LeftoverItem> allLeft, List<string> logLines)
        {
            if (allLeft.Count > 0)
            {
                a.SetStatus(a.T("apps.uninstallScanning"));
                using (LeftoverDialog dlg = new LeftoverDialog(a, null, allLeft))
                {
                    if (dlg.ShowDialog(a.Form) == DialogResult.OK)
                    {
                        List<LeftoverItem> chosen = new List<LeftoverItem>(dlg.SelectedItems);
                        RemoveLeftoversAsync(chosen, logLines, delegate(int removed, int failedDel)
                        {
                            AppendLogLines(logLines);
                            ShowBatchDone(okCount, failCount, skipCount, failLines, skipLines, allLeft.Count, removed, failedDel);
                        });
                        return;
                    }
                    logLines.Add("[kept] leftovers=" + allLeft.Count);
                }
            }
            AppendLogLines(logLines);
            ShowBatchDone(okCount, failCount, skipCount, failLines, skipLines, allLeft.Count, 0, 0);
        }

        private void ShowBatchDone(int okCount, int failCount, int skipCount, List<string> failLines, List<string> skipLines, int leftoverCount, int removed, int failedDel)
        {
            string summary = string.Format(a.T("apps.batchDone"), okCount, failCount, skipCount);
            if (leftoverCount > 0) summary += "\r\n" + string.Format(a.T("apps.leftoverResult"), removed, failedDel);
            if (failLines.Count > 0)
            {
                summary += "\r\n\r\n" + a.T("apps.batchFailedDetail");
                for (int k = 0; k < failLines.Count && k < 8; k++) summary += "\r\n  " + failLines[k];
                if (failLines.Count > 8) summary += "\r\n  ...";
            }
            if (skipLines.Count > 0)
            {
                summary += "\r\n\r\n" + a.T("apps.batchSkippedDetail");
                for (int k = 0; k < skipLines.Count && k < 8; k++) summary += "\r\n  " + skipLines[k];
                if (skipLines.Count > 8) summary += "\r\n  ...";
            }
            SetAppBusy(false);
            appCurrent = null;
            UpdateAppDetail(null);
            LoadAppsList();
            a.UpdateHeaderInfo();
            a.SetStatus(a.T("status.ready"));
            if (failCount > 0 || failedDel > 0) a.ShowMsg(summary, "warn");
            else a.ShowMsg(summary, "info");
        }
    }
}
