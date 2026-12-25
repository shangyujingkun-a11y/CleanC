// CleanC PageApps.cs -- "Software & data" page: installed software list, per-app cache cleanup,
// and per-app data folder migration (junction). Port of page-apps.ps1.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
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
            appsView.Columns.Add(a.T("apps.colName"), 220);
            appsView.Columns.Add(a.T("apps.colVersion"), 76);
            appsView.Columns.Add(a.T("apps.colProfile"), 132);
            appsView.Columns.Add(a.T("apps.colSource"), 76);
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
            if (appsList.Count == 0) LoadAppsList();
            a.UpdateHeaderInfo();
        }

        public void ReloadList()
        {
            LoadAppsList();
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
                if (Engine.IsSteamGameApp(app)) continue;
                outList.Add(app);
            }
            appsList = outList.OrderBy(x => (x.Name ?? "").ToLowerInvariant()).ToList();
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
                btnAppUninstall.Enabled = false;
                btnAppForceClean.Enabled = false;
                btnAppScan.Enabled = false;
                btnAppClean.Enabled = false;
                btnAppMigrate.Enabled = false;
                btnAppMigrateUndo.Enabled = false;
                btnTabClean.Text = string.Format(a.T("apps.tabClean"), 0);
                btnTabMigrate.Text = string.Format(a.T("apps.tabMigrate"), 0);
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
            btnAppUninstall.Enabled = string.Equals(app.Source, "store", StringComparison.OrdinalIgnoreCase)
                || !string.IsNullOrEmpty(app.UninstallString) || !string.IsNullOrEmpty(app.QuietUninstallString);
            btnAppForceClean.Enabled = IsForceCleanAvailable(app);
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
            btnAppScan.Enabled = st.Rules.Count > 0;
            btnAppClean.Enabled = st.Rules.Count > 0;
            btnAppMigrate.Enabled = st.Migrate.Count > 0 || (insMig.CanMigrate && !string.IsNullOrEmpty(insMig.Source));
            btnAppMigrateUndo.Enabled = anyMigLink;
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
            appMigratedCache.Clear();
            if (chkAppMigOnly.Checked) RebuildAppsList();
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
            int i = 0;
            int restored = 0;
            int failed = 0;
            List<string> details = new List<string>();
            List<string> logLines = new List<string>();
            logLines.Add("==== CleanC app undo migrate " + (app.Name ?? "") + " " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ====");
            foreach (MigrateItem m in links)
            {
                i++;
                a.SetProgress(i, links.Count);
                a.SetStatus(a.T("status.undoingRule") + " " + i + "/" + links.Count + "  " + (m.Desc ?? ""));
                Application.DoEvents();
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
            a.ResetProgress();
            try { File.AppendAllText(a.LogPath, string.Join("\r\n", logLines.ToArray()) + "\r\n", new UTF8Encoding(true)); }
            catch { }
            appMigratedCache.Clear();
            if (chkAppMigOnly.Checked) RebuildAppsList();
            UpdateAppDetail(app);
            a.UpdateHeaderInfo();
            string summary = string.Format(a.T("apps.migrateUndoDone"), restored, failed);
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

        private void StartAppUninstall()
        {
            SoftwareApp app = appCurrent;
            if (app == null) return;
            string name = app.Name ?? "";
            if (!a.ShowAsk(string.Format(a.T("apps.confirmUninstall"), name), "warn")) return;
            a.SetStatus(a.T("apps.snapshotting"));
            Application.DoEvents();
            UninstallSnapshot snap = null;
            try { snap = Engine.TakeSnapshot(app); } catch { snap = null; }
            string err;
            Process p = Engine.StartUninstaller(app, out err);
            if (p == null)
            {
                a.SetStatus(a.T("status.ready"));
                a.ShowMsg(string.Format(a.T("apps.uninstallFailed"), err ?? ""), "warn");
                return;
            }
            DateTime started = DateTime.Now;
            a.SetStatus(string.Format(a.T("apps.uninstalling"), name));
            Application.DoEvents();
            WaitForUninstaller(app, p, started);
            WaitRegistrySettle(app, started);

            bool still = Engine.AppStillListed(app);
            if (still)
            {
                a.ResetProgress();
                a.SetStatus(a.T("apps.uninstallCancelled"));
                a.ShowMsg(a.T("apps.uninstallCancelledMsg"), "warn");
                LoadAppsList();
                return;
            }

            a.SetStatus(a.T("apps.uninstallScanning"));
            Application.DoEvents();
            List<LeftoverItem> leftovers = Engine.ScanLeftoversAfter(app, snap);
            List<string> logLines = new List<string>();
            logLines.Add("==== CleanC uninstall " + name + " " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ====");
            logLines.Add(SnapshotLogLine(snap));
            if (leftovers.Count == 0)
            {
                AppendLogLines(logLines);
                a.SetStatus(a.T("status.ready"));
                a.ShowMsg(string.Format(a.T("apps.uninstallDoneNoLeftover"), name), "info");
                appCurrent = null;
                UpdateAppDetail(null);
                LoadAppsList();
                a.UpdateHeaderInfo();
                return;
            }

            int removed = 0;
            int failed = 0;
            using (LeftoverDialog dlg = new LeftoverDialog(a, app, leftovers))
            {
                if (dlg.ShowDialog(a.Form) == DialogResult.OK)
                {
                    removed = RemoveLeftovers(dlg.SelectedItems, logLines, out failed);
                    AppendLogLines(logLines);
                    string summary = string.Format(a.T("apps.leftoverResult"), removed, failed);
                    if (failed > 0) a.ShowMsg(summary, "warn");
                    else a.ShowMsg(summary, "info");
                }
                else
                {
                    logLines.Add("[kept] leftovers=" + leftovers.Count);
                    AppendLogLines(logLines);
                }
            }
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
                    Application.DoEvents();
                    bool exited = false;
                    try { exited = p.HasExited; } catch { exited = true; }
                    if (exited && !Engine.UninstallerChildBusy(app, started.AddSeconds(-2))) break;
                    if ((DateTime.Now - started).TotalMinutes > 15) break;
                    System.Threading.Thread.Sleep(80);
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
                Application.DoEvents();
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

        private int RemoveLeftovers(List<LeftoverItem> selected, List<string> logLines, out int failed)
        {
            int removed = 0;
            failed = 0;
            foreach (LeftoverItem it in selected)
            {
                Application.DoEvents();
                string e2;
                bool ok = Engine.RemoveLeftover(it, a.Form.Handle, out e2);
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
            return removed;
        }

        private void StartAppForceClean()
        {
            SoftwareApp app = appCurrent;
            if (app == null) return;
            string name = app.Name ?? "";
            if (!IsForceCleanAvailable(app)) return;
            if (!a.ShowAsk(string.Format(a.T("apps.confirmForceClean"), name), "warn")) return;
            a.SetStatus(a.T("apps.snapshotting"));
            Application.DoEvents();
            UninstallSnapshot snap = null;
            try { snap = Engine.TakeSnapshot(app); } catch { snap = null; }
            a.SetStatus(a.T("apps.forceCleanScanning"));
            Application.DoEvents();
            List<LeftoverItem> leftovers = Engine.ScanLeftoversForceClean(app, snap);
            List<string> logLines = new List<string>();
            logLines.Add("==== CleanC force clean " + name + " " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ====");
            logLines.Add(SnapshotLogLine(snap));
            if (leftovers.Count == 0)
            {
                AppendLogLines(logLines);
                a.SetStatus(a.T("status.ready"));
                a.ShowMsg(string.Format(a.T("apps.forceCleanNothing"), name), "info");
                return;
            }
            int removed = 0;
            int failed = 0;
            using (LeftoverDialog dlg = new LeftoverDialog(a, app, leftovers))
            {
                if (dlg.ShowDialog(a.Form) == DialogResult.OK)
                {
                    removed = RemoveLeftovers(dlg.SelectedItems, logLines, out failed);
                    AppendLogLines(logLines);
                    string summary = string.Format(a.T("apps.leftoverResult"), removed, failed);
                    if (failed > 0) a.ShowMsg(summary, "warn");
                    else a.ShowMsg(summary, "info");
                }
                else
                {
                    logLines.Add("[kept] leftovers=" + leftovers.Count);
                    AppendLogLines(logLines);
                }
            }
            appCurrent = null;
            UpdateAppDetail(null);
            LoadAppsList();
            a.UpdateHeaderInfo();
            a.SetStatus(a.T("status.ready"));
        }

        private void StartBatchUninstall()
        {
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

            List<string> logLines = new List<string>();
            logLines.Add("==== CleanC batch uninstall (" + sel.Count + ") " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ====");
            int okCount = 0, failCount = 0, skipCount = 0;
            var failLines = new List<string>();
            var skipLines = new List<string>();
            var allLeft = new List<LeftoverItem>();
            for (int i = 0; i < sel.Count; i++)
            {
                SoftwareApp app = sel[i];
                string name = app.Name ?? "";
                a.SetStatus(string.Format(a.T("apps.uninstalling"), name) + "  (" + (i + 1) + "/" + sel.Count + ")");
                Application.DoEvents();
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
                    failLines.Add(name + " - " + a.T("apps.batchStillListed"));
                    logLines.Add("[still listed] " + name);
                    continue;
                }
                okCount++;
                List<LeftoverItem> lo = Engine.ScanLeftoversAfter(app, snap);
                logLines.Add("[uninstalled] " + name + " leftovers=" + lo.Count);
                logLines.Add("  " + SnapshotLogLine(snap));
                allLeft.AddRange(lo);
            }

            int removed = 0, failedDel = 0;
            if (allLeft.Count > 0)
            {
                a.SetStatus(a.T("apps.uninstallScanning"));
                Application.DoEvents();
                using (LeftoverDialog dlg = new LeftoverDialog(a, null, allLeft))
                {
                    if (dlg.ShowDialog(a.Form) == DialogResult.OK)
                    {
                        removed = RemoveLeftovers(dlg.SelectedItems, logLines, out failedDel);
                    }
                    else
                    {
                        logLines.Add("[kept] leftovers=" + allLeft.Count);
                    }
                }
            }
            AppendLogLines(logLines);

            string summary = string.Format(a.T("apps.batchDone"), okCount, failCount, skipCount);
            if (allLeft.Count > 0) summary += "\r\n" + string.Format(a.T("apps.leftoverResult"), removed, failedDel);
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
