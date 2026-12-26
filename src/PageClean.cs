// CleanC PageClean.cs -- "Cleanup" page: universal rule catalog, grouped by category, Dism++ style.
// Port of page-clean.ps1. ASCII only; all text via a.T("key") or data objects.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace CleanC
{
    public class CleanPage
    {
        private readonly App app;
        public Panel Root;

        // --- toolbar
        private Panel tbClean;
        private Label lblCleanTitle;
        private Panel pCleanBtns;
        private Label lblSearch;
        private TextBox txtSearch;
        private Button btnScan;
        private Button btnAll;
        private Button btnNone;
        private Button btnSafe;
        private Button btnClean;

        // --- options strip: file age filter, restore point before clean, detail preview
        private Panel optClean;
        private Label lblAge;
        private ComboBox cmbAge;
        private CheckBox chkRestorePt;
        private Button btnPreview;
        private static readonly int[] AgeOptions = new int[] { 0, 1, 3, 7, 14, 30, 60, 90 };
        private int ageDays = 0;
        private bool restorePointAvailable = true;
        private bool scanning = false;
        private bool running = false;
        private volatile int scanGen = 0;

        // --- body
        private Panel bodyClean;
        private ListView list;
        private Panel detailClean;
        private Label lblDetailTitle;
        private Label lblDetailMeta;
        private Label lblDetailBody;
        private Label lblPathsCap;
        private TextBox txtPaths;

        // --- page state (script scope in the PowerShell original)
        private readonly Dictionary<string, bool> cleanChecked = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, double> cleanSizes = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, bool> cleanKnown = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, bool> cleanScanned = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> cleanNotes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private bool cleanRendering = false;

        // list row payload; replaces the PowerShell hashtable @{ kind; rule; cat }
        private class RowTag
        {
            public string Kind;
            public Rule Rule;
            public string Cat;
            public RowTag(string kind, Rule rule, string cat)
            {
                Kind = kind;
                Rule = rule;
                Cat = cat ?? "";
            }
        }

        public int RowCount
        {
            get { return list.Items.Count; }
        }

        // ---------------------------------------------------------------- build

        public CleanPage(App a)
        {
            app = a;

            foreach (Rule r in app.CleanRules)
            {
                bool on = (r.Enabled && r.DefaultCheck);
                cleanChecked[r.Id ?? ""] = on;
            }

            Root = new Panel();
            Root.Dock = DockStyle.Fill;
            Root.Visible = false;
            app.ContentHost.Controls.Add(Root);
            app.PagePanels["clean"] = Root;

            // --- toolbar
            tbClean = new Panel();
            tbClean.Dock = DockStyle.Top;
            tbClean.Height = 46;
            tbClean.Tag = "card";
            Root.Controls.Add(tbClean);

            lblCleanTitle = new Label();
            lblCleanTitle.Text = app.T("clean.title");
            lblCleanTitle.Font = app.FontBoldBig;
            lblCleanTitle.Location = new Point(14, 10);
            lblCleanTitle.Size = new Size(320, 26);
            tbClean.Controls.Add(lblCleanTitle);

            pCleanBtns = new Panel();
            pCleanBtns.Dock = DockStyle.Right;
            pCleanBtns.Width = 600;
            tbClean.Controls.Add(pCleanBtns);

            lblSearch = new Label();
            lblSearch.Text = app.T("clean.search");
            lblSearch.Tag = "muted";
            lblSearch.Location = new Point(0, 14);
            lblSearch.Size = new Size(44, 20);
            pCleanBtns.Controls.Add(lblSearch);

            txtSearch = new TextBox();
            txtSearch.Location = new Point(46, 10);
            txtSearch.Size = new Size(140, 24);
            pCleanBtns.Controls.Add(txtSearch);

            btnScan = new Button();
            btnScan.Text = app.T("common.scan");
            btnScan.Location = new Point(194, 8);
            btnScan.Size = new Size(66, 28);
            pCleanBtns.Controls.Add(btnScan);

            btnAll = new Button();
            btnAll.Text = app.T("common.all");
            btnAll.Location = new Point(264, 8);
            btnAll.Size = new Size(58, 28);
            pCleanBtns.Controls.Add(btnAll);

            btnNone = new Button();
            btnNone.Text = app.T("common.none");
            btnNone.Location = new Point(326, 8);
            btnNone.Size = new Size(66, 28);
            pCleanBtns.Controls.Add(btnNone);

            btnSafe = new Button();
            btnSafe.Text = app.T("clean.safeOnly");
            // Measured width: the label is longer than the other toolbar captions and used to wrap.
            int wSafe = TextRenderer.MeasureText(btnSafe.Text, app.FontBase).Width + 26;
            if (wSafe < 86) wSafe = 86;
            btnSafe.Location = new Point(396, 8);
            btnSafe.Size = new Size(wSafe, 28);
            pCleanBtns.Controls.Add(btnSafe);

            btnClean = new Button();
            btnClean.Text = app.T("clean.cleanButton");
            btnClean.Tag = "accent";
            btnClean.Location = new Point(btnSafe.Right + 4, 8);
            btnClean.Size = new Size(108, 28);
            pCleanBtns.Controls.Add(btnClean);
            pCleanBtns.Width = btnClean.Right + 6;

            // --- options strip
            ageDays = app.SettingInt("cleanAgeDays", 0);
            int ageIdx = 0;
            for (int ai = 0; ai < AgeOptions.Length; ai++) { if (AgeOptions[ai] == ageDays) { ageIdx = ai; break; } }
            if (AgeOptions[ageIdx] != ageDays) { ageDays = 0; ageIdx = 0; }

            optClean = new Panel();
            optClean.Dock = DockStyle.Top;
            optClean.Height = 38;
            optClean.Tag = "card";
            Root.Controls.Add(optClean);

            lblAge = new Label();
            lblAge.Text = app.T("clean.ageLabel");
            lblAge.Tag = "muted";
            lblAge.Location = new Point(14, 10);
            lblAge.Size = new Size(70, 20);
            optClean.Controls.Add(lblAge);

            cmbAge = new ComboBox();
            cmbAge.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbAge.Location = new Point(86, 6);
            cmbAge.Size = new Size(118, 24);
            cmbAge.Items.Add(app.T("clean.ageAll"));
            for (int ai = 1; ai < AgeOptions.Length; ai++) cmbAge.Items.Add(string.Format(app.T("clean.ageOption"), AgeOptions[ai]));
            cmbAge.SelectedIndex = ageIdx;
            optClean.Controls.Add(cmbAge);
            app.AddComboTheme(cmbAge);

            chkRestorePt = new CheckBox();
            chkRestorePt.Location = new Point(224, 8);
            chkRestorePt.Size = new Size(344, 22);
            optClean.Controls.Add(chkRestorePt);
            RefreshRestorePointOption();
            chkRestorePt.Checked = restorePointAvailable && app.SettingBool("cleanRestorePt");

            btnPreview = new Button();
            btnPreview.Text = app.T("clean.previewButton");
            btnPreview.Location = new Point(580, 5);
            btnPreview.Size = new Size(108, 28);
            optClean.Controls.Add(btnPreview);

            // --- body
            bodyClean = new Panel();
            bodyClean.Dock = DockStyle.Fill;
            Root.Controls.Add(bodyClean);
            // WinForms docks in reverse z-order: Fill must sit at the LOWEST index.
            Root.Controls.SetChildIndex(bodyClean, 0);
            Root.Controls.SetChildIndex(optClean, 1);
            Root.Controls.SetChildIndex(tbClean, 2);

            list = new ListView();
            list.Dock = DockStyle.Fill;
            list.View = View.Details;
            list.CheckBoxes = true;
            list.FullRowSelect = true;
            list.GridLines = false;
            list.HideSelection = false;
            list.BorderStyle = BorderStyle.FixedSingle;
            list.Columns.Add(app.T("clean.colItem"), 390);
            list.Columns.Add(app.T("clean.colRisk"), 64);
            list.Columns.Add(app.T("clean.colSize"), 92, HorizontalAlignment.Right);
            list.Columns.Add(app.T("clean.colNote"), 240);
            app.AddListViewHeaderTheme(list);
            bodyClean.Controls.Add(list);

            detailClean = new Panel();
            detailClean.Dock = DockStyle.Right;
            detailClean.Width = 300;
            detailClean.Tag = "card";
            bodyClean.Controls.Add(detailClean);

            lblDetailTitle = new Label();
            lblDetailTitle.Text = app.T("clean.detailEmpty");
            lblDetailTitle.Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold);
            lblDetailTitle.Location = new Point(12, 10);
            lblDetailTitle.Size = new Size(276, 46);
            lblDetailTitle.Tag = "";
            detailClean.Controls.Add(lblDetailTitle);

            lblDetailMeta = new Label();
            lblDetailMeta.Text = "";
            lblDetailMeta.Tag = "muted";
            lblDetailMeta.Location = new Point(12, 58);
            lblDetailMeta.Size = new Size(276, 18);
            detailClean.Controls.Add(lblDetailMeta);

            lblDetailBody = new Label();
            lblDetailBody.Text = app.T("clean.detailHint");
            lblDetailBody.Tag = "";
            lblDetailBody.Location = new Point(12, 82);
            lblDetailBody.Size = new Size(276, 128);
            detailClean.Controls.Add(lblDetailBody);

            lblPathsCap = new Label();
            lblPathsCap.Text = app.T("clean.detailPaths");
            lblPathsCap.Tag = "muted";
            lblPathsCap.Location = new Point(12, 216);
            lblPathsCap.Size = new Size(276, 18);
            detailClean.Controls.Add(lblPathsCap);

            txtPaths = new TextBox();
            txtPaths.Multiline = true;
            txtPaths.ReadOnly = true;
            txtPaths.ScrollBars = ScrollBars.Vertical;
            txtPaths.Location = new Point(12, 238);
            txtPaths.Size = new Size(276, 300);
            txtPaths.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            txtPaths.Font = new Font("Microsoft YaHei UI", 8f);
            detailClean.Controls.Add(txtPaths);

            // --- handlers (same registration order as page-clean.ps1)
            list.SelectedIndexChanged += new EventHandler(OnListSelectedIndexChanged);
            list.ItemCheck += new ItemCheckEventHandler(OnListItemCheck);

            txtSearch.TextChanged += delegate
            {
                try { RebuildList(); }
                catch (Exception ex) { app.LogStart("clean error: " + ex.Message); }
            };
            btnScan.Click += delegate
            {
                try { StartScan(); }
                catch (Exception ex) { app.LogStart("clean error: " + ex.Message); }
            };
            btnClean.Click += delegate
            {
                try { StartRun(); }
                catch (Exception ex) { app.LogStart("clean error: " + ex.Message); }
            };
            btnAll.Click += delegate
            {
                try
                {
                    foreach (Rule r in GetVisibleRules())
                    {
                        if (r.Enabled) cleanChecked[r.Id ?? ""] = true;
                    }
                    RebuildList();
                }
                catch (Exception ex) { app.LogStart("clean error: " + ex.Message); }
            };
            btnNone.Click += delegate
            {
                try
                {
                    foreach (Rule r in GetVisibleRules())
                    {
                        cleanChecked[r.Id ?? ""] = false;
                    }
                    RebuildList();
                }
                catch (Exception ex) { app.LogStart("clean error: " + ex.Message); }
            };
            btnSafe.Click += delegate
            {
                try
                {
                    foreach (Rule r in GetVisibleRules())
                    {
                        if (!r.Enabled) continue;
                        cleanChecked[r.Id ?? ""] = (Eq(r.Risk, "safe") && r.DefaultCheck);
                    }
                    RebuildList();
                }
                catch (Exception ex) { app.LogStart("clean error: " + ex.Message); }
            };

            cmbAge.SelectedIndexChanged += delegate
            {
                try
                {
                    int idx = cmbAge.SelectedIndex;
                    int newAge = (idx >= 0 && idx < AgeOptions.Length) ? AgeOptions[idx] : 0;
                    if (newAge == ageDays) return;
                    ageDays = newAge;
                    app.SetSetting("cleanAgeDays", ageDays);
                    app.SaveSettings();
                    // sizes measured under the previous age window are stale: drop them and require a rescan
                    if (scanning) { scanGen++; scanning = false; app.ResetProgress(); UpdateBusyState(); }
                    cleanScanned.Clear();
                    cleanKnown.Clear();
                    cleanSizes.Clear();
                    cleanNotes.Clear();
                    RebuildList();
                }
                catch (Exception ex) { app.LogStart("clean age error: " + ex.Message); }
            };
            chkRestorePt.Click += delegate
            {
                try
                {
                    app.SetSetting("cleanRestorePt", chkRestorePt.Checked);
                    app.SaveSettings();
                }
                catch (Exception ex) { app.LogStart("clean restore point option error: " + ex.Message); }
            };
            btnPreview.Click += delegate
            {
                try { ShowPreview(); }
                catch (Exception ex) { app.LogStart("clean preview error: " + ex.Message); }
            };
            list.ItemActivate += delegate
            {
                try
                {
                    Rule sel = SelectedRule();
                    if (sel != null && !scanning && !running && Engine.RuleSupportsPreview(sel)) ShowPreview();
                }
                catch (Exception ex) { app.LogStart("clean preview error: " + ex.Message); }
            };

            RebuildList();
            UpdateBusyState();
        }

        public void OnShow()
        {
            try
            {
                if (list.Items.Count == 0) RebuildList();
                UpdateTotals();
                app.UpdateHeaderInfo();
            }
            catch (Exception ex) { app.LogStart("clean show error: " + ex.Message); }
        }

        // ---------------------------------------------------------------- helpers

        private static bool Eq(string s1, string s2)
        {
            return string.Equals(s1 ?? "", s2 ?? "", StringComparison.OrdinalIgnoreCase);
        }

        // category dictionaries come from the json reader; tolerate key casing
        private static string CatStr(Dictionary<string, object> cat, string key)
        {
            if (cat == null) return "";
            object v;
            if (cat.TryGetValue(key, out v)) return Json.ToStr(v);
            foreach (KeyValuePair<string, object> kv in cat)
            {
                if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)) return Json.ToStr(kv.Value);
            }
            return "";
        }

        private bool IsChecked(string id)
        {
            bool v;
            return cleanChecked.TryGetValue(id ?? "", out v) && v;
        }

        private double GetSize(string id)
        {
            double v;
            if (cleanSizes.TryGetValue(id ?? "", out v)) return v;
            return 0.0;
        }

        private bool IsKnown(string id)
        {
            bool v;
            return cleanKnown.TryGetValue(id ?? "", out v) && v;
        }

        private bool IsScanned(string id)
        {
            bool v;
            return cleanScanned.TryGetValue(id ?? "", out v) && v;
        }

        // CColor $Pal.muted: before the first ApplyTheme the palette is empty and
        // ColorTranslator.FromHtml('') yields Color.Empty, so mirror that here.
        private Color MutedColor()
        {
            if (app.Pal == null || app.Pal.Count == 0) return Color.Empty;
            return app.P("muted");
        }

        private void RefreshRestorePointOption()
        {
            if (chkRestorePt == null) return;
            string reason;
            restorePointAvailable = DriverStore.CanCreateRestorePoint(out reason);
            if (restorePointAvailable)
            {
                chkRestorePt.Text = app.T("clean.restorePointBefore");
                chkRestorePt.Enabled = !scanning && !running;
            }
            else
            {
                chkRestorePt.Text = app.T("clean.restorePointUnavailable");
                chkRestorePt.Checked = false;
                chkRestorePt.Enabled = false;
            }
        }

        private void UpdateBusyState()
        {
            bool busy = scanning || running;
            if (btnScan != null) btnScan.Enabled = !busy;
            if (btnClean != null) btnClean.Enabled = !busy;
            if (btnPreview != null) btnPreview.Enabled = !busy;
            if (btnAll != null) btnAll.Enabled = !busy;
            if (btnNone != null) btnNone.Enabled = !busy;
            if (btnSafe != null) btnSafe.Enabled = !busy;
            if (cmbAge != null) cmbAge.Enabled = !busy;
            RefreshRestorePointOption();
        }

        private Rule SelectedRule()
        {
            if (list.SelectedItems.Count == 0) return null;
            RowTag tg = list.SelectedItems[0].Tag as RowTag;
            if (tg == null || !Eq(tg.Kind, "rule")) return null;
            return tg.Rule;
        }

        private void ShowPreview()
        {
            if (scanning || running) return;
            Rule rule = SelectedRule();
            if (rule == null) { app.ShowMsg(app.T("clean.previewNeedSelection"), "info"); return; }
            if (!Engine.RuleSupportsPreview(rule)) { app.ShowMsg(app.T("clean.previewNotApplicable"), "info"); return; }
            using (PreviewDialog dlg = new PreviewDialog(app, rule, ageDays))
            {
                dlg.ShowDialog(app.Form);
            }
        }

        // ---------------------------------------------------------------- rules / totals

        private List<Rule> GetVisibleRules()
        {
            string q = txtSearch.Text.Trim().ToLowerInvariant();
            bool showDisabled = app.SettingBool("showDisabled");
            List<Rule> res = new List<Rule>();
            foreach (Rule r in app.CleanRules)
            {
                if (!r.Enabled && !showDisabled) continue;
                if (q.Length > 0)
                {
                    string paths = string.Join(" ", Engine.RulePathList(r).ToArray());
                    string hay = (r.Desc + " " + r.Detail + " " + r.Id + " " + r.Category + " " + paths).ToLowerInvariant();
                    if (hay.IndexOf(q, StringComparison.Ordinal) < 0) continue;
                }
                res.Add(r);
            }
            return res;
        }

        private void UpdateTotals()
        {
            double sum = 0.0;
            int sel = 0;
            int caution = 0;
            foreach (Rule r in app.CleanRules)
            {
                if (!r.Enabled) continue;
                if (!IsChecked(r.Id)) continue;
                sel++;
                if (Eq(r.Risk, "caution")) caution++;
                if (IsKnown(r.Id)) sum += GetSize(r.Id);
            }
            string msg = string.Format(app.T("clean.statusSummary"), sel, App.FormatSize(sum));
            if (caution > 0) msg = msg + "  " + string.Format(app.T("clean.cautionSummary"), caution);
            if (ageDays > 0) msg = msg + "  " + string.Format(app.T("clean.ageNote"), ageDays);
            app.SetStatus(msg);
        }

        // ---------------------------------------------------------------- list

        public void RebuildList()
        {
            cleanRendering = true;
            list.BeginUpdate();
            try
            {
                list.Items.Clear();
                List<Rule> visible = GetVisibleRules();
                Dictionary<string, List<Rule>> byCat = new Dictionary<string, List<Rule>>(StringComparer.OrdinalIgnoreCase);
                for (int vi = 0; vi < visible.Count; vi++)
                {
                    Rule vr = visible[vi];
                    string vcid = vr.Category ?? "";
                    List<Rule> bucket;
                    if (!byCat.TryGetValue(vcid, out bucket))
                    {
                        bucket = new List<Rule>();
                        byCat[vcid] = bucket;
                    }
                    bucket.Add(vr);
                }

                Dictionary<string, string> riskText = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                riskText["safe"] = app.T("risk.safe");
                riskText["caution"] = app.T("risk.caution");
                string disabledMark = app.T("clean.disabledMark");

                foreach (Dictionary<string, object> cat in app.Categories)
                {
                    string cid = CatStr(cat, "id");
                    List<Rule> crules;
                    if (!byCat.TryGetValue(cid, out crules)) continue;
                    if (crules == null || crules.Count == 0) continue;

                    ListViewItem catItem = new ListViewItem("  " + CatStr(cat, "name") + "  (" + crules.Count + ")");
                    catItem.Tag = new RowTag("cat", null, cid);
                    catItem.Font = app.FontBold;
                    catItem.SubItems.Add("");
                    double catSum = 0.0;
                    bool catAny = false;
                    int catChecked = 0;
                    for (int k = 0; k < crules.Count; k++)
                    {
                        Rule kr = crules[k];
                        string krid = kr.Id ?? "";
                        if (IsKnown(krid)) { catSum += GetSize(krid); catAny = true; }
                        if (IsChecked(krid) && kr.Enabled) catChecked++;
                    }
                    catItem.SubItems.Add("");
                    if (catAny) catItem.SubItems.Add(App.FormatSize(catSum));
                    else catItem.SubItems.Add("");
                    catItem.SubItems.Add(CatStr(cat, "desc"));
                    list.Items.Add(catItem);
                    if (catChecked > 0 && catChecked == crules.Count) catItem.Checked = true;
                    else if (catChecked > 0) catItem.Checked = false;

                    for (int k = 0; k < crules.Count; k++)
                    {
                        Rule r = crules[k];
                        ListViewItem item = new ListViewItem(r.Desc ?? "");
                        item.Tag = new RowTag("rule", r, r.Category);
                        string rt = r.Risk ?? "";
                        string rtText;
                        if (!riskText.TryGetValue(rt, out rtText)) rtText = app.T("risk." + rt);
                        item.SubItems.Add(rtText);
                        string id = r.Id ?? "";
                        if (IsScanned(id))
                        {
                            if (IsKnown(id)) item.SubItems.Add(App.FormatSize(GetSize(id)));
                            else item.SubItems.Add("-");
                        }
                        else item.SubItems.Add("");
                        string note = "";
                        string nv;
                        if (cleanNotes.TryGetValue(id, out nv)) note = nv ?? "";
                        if (!r.Enabled) note = disabledMark + " " + note;
                        item.SubItems.Add(note);
                        list.Items.Add(item);
                        if (IsChecked(id) && r.Enabled) item.Checked = true;
                        if (!r.Enabled) item.ForeColor = MutedColor();
                    }
                }
            }
            catch (Exception ex)
            {
                app.LogStart("clean rebuild error: " + ex.Message);
            }
            finally
            {
                list.EndUpdate();
                cleanRendering = false;
            }
            UpdateTotals();
        }

        // ---------------------------------------------------------------- detail panel

        private void UpdateDetail(Rule rule)
        {
            if (rule == null)
            {
                lblDetailTitle.Text = app.T("clean.detailEmpty");
                lblDetailMeta.Text = "";
                lblDetailBody.Text = app.T("clean.detailHint");
                txtPaths.Text = "";
                return;
            }
            lblDetailTitle.Text = rule.Desc ?? "";
            string meta = app.T("risk." + (rule.Risk ?? "")) + "  |  " + app.T("type." + (rule.Type ?? ""));
            if (!rule.Enabled) meta = meta + "  |  " + app.T("clean.disabledMark");
            lblDetailMeta.Text = meta;
            string body = rule.Detail ?? "";
            if (body.Length == 0) body = app.T("clean.detailFallback");
            lblDetailBody.Text = body;

            List<string> lines = new List<string>();
            foreach (TargetInfo t in Engine.GetRuleTargetInfo(rule))
            {
                if (t.Ok) lines.Add("[OK] " + (t.Path ?? ""));
                else lines.Add("[--] " + (t.Path ?? "") + "  (" + (t.Reason ?? "") + ")");
            }
            foreach (string raw in Engine.RulePathList(rule))
            {
                if (!string.IsNullOrEmpty(raw) && Regex.IsMatch(raw, @"[\\*\?]"))
                {
                    lines.Add("[*]  " + Environment.ExpandEnvironmentVariables(raw));
                }
            }
            if (lines.Count == 0) lines.Add(app.T("clean.noTargets"));
            if (lines.Count > 40)
            {
                string extra = string.Format(app.T("clean.morePaths"), lines.Count - 40);
                List<string> keep = new List<string>();
                for (int i = 0; i < 40; i++) keep.Add(lines[i]);
                keep.Add(extra);
                lines = keep;
            }
            txtPaths.Text = string.Join("\r\n", lines.ToArray());
        }

        // ---------------------------------------------------------------- scan

        private void StartScan()
        {
            if (scanning || running) return;
            List<Rule> rules = new List<Rule>();
            foreach (Rule r in GetVisibleRules())
            {
                if (r.Enabled) rules.Add(r);
            }
            if (rules.Count == 0) { app.SetStatus(app.T("clean.noneVisible")); return; }
            int gen = ++scanGen;
            int total = rules.Count;
            int useAge = ageDays;
            scanning = true;
            UpdateBusyState();
            app.SetStatus(app.T("status.scanning"));
            app.SetProgress(0, total);
            // measure on a worker thread so the window stays responsive during slow rules
            System.Threading.Thread th = new System.Threading.Thread(delegate()
            {
                int done = 0;
                foreach (Rule r in rules)
                {
                    if (gen != scanGen) return;
                    string id = r.Id ?? "";
                    MeasureResult m;
                    string err = null;
                    try { m = Engine.MeasureRule(r, useAge); }
                    catch (Exception ex) { m = new MeasureResult(); err = ex.Message; }
                    done++;
                    int d = done;
                    string desc = r.Desc ?? "";
                    try
                    {
                        if (app.Form != null && app.Form.IsHandleCreated && !app.Form.IsDisposed)
                        {
                            app.Form.BeginInvoke((MethodInvoker)delegate
                            {
                                if (gen != scanGen) return;
                                cleanSizes[id] = m.MB;
                                cleanKnown[id] = m.Known;
                                cleanNotes[id] = err ?? "";
                                cleanScanned[id] = true;
                                app.SetProgress(d, total);
                                app.SetStatus(app.T("status.scanningRule") + " " + d + "/" + total + "  " + desc);
                            });
                        }
                    }
                    catch { }
                }
                try
                {
                    if (app.Form != null && app.Form.IsHandleCreated && !app.Form.IsDisposed)
                    {
                        app.Form.BeginInvoke((MethodInvoker)delegate
                        {
                            if (gen != scanGen) return;
                            scanning = false;
                            app.ResetProgress();
                            RebuildList();
                            UpdateBusyState();
                        });
                    }
                }
                catch { }
            });
            th.IsBackground = true;
            th.Start();
        }

        // ---------------------------------------------------------------- clean

        private void StartRun()
        {
            if (scanning || running) return;
            List<Rule> sel = new List<Rule>();
            foreach (Rule r in GetVisibleRules())
            {
                if (!r.Enabled) continue;
                if (IsChecked(r.Id)) sel.Add(r);
            }
            if (sel.Count == 0) { app.ShowMsg(app.T("clean.noneSelected"), "info"); return; }

            int caution = 0;
            foreach (Rule r in sel) { if (Eq(r.Risk, "caution")) caution++; }
            double est = 0.0;
            foreach (Rule r in sel) { if (IsKnown(r.Id)) est += GetSize(r.Id); }
            string msg = string.Format(app.T("clean.confirmClean"), sel.Count, App.FormatSize(est));
            if (ageDays > 0) msg = msg + "\r\n\r\n" + string.Format(app.T("clean.ageNote"), ageDays);
            if (caution > 0) msg = msg + "\r\n\r\n" + string.Format(app.T("clean.confirmCaution"), caution);
            bool wantRp = chkRestorePt.Checked && chkRestorePt.Enabled && restorePointAvailable;
            if (wantRp) msg = msg + "\r\n\r\n" + app.T("clean.confirmRestorePoint");
            if (!app.ShowAsk(msg, "warn")) return;

            int useAge = ageDays;
            int total = sel.Count;
            running = true;
            UpdateBusyState();
            app.SetProgress(0, total);
            if (wantRp) app.SetStatus(app.T("clean.restorePointCreating"));
            else app.SetStatus(app.T("status.cleaningRule") + " 0/" + total);

            // All deletion work runs on a worker thread; the UI only receives progress posts,
            // so the window keeps repainting and responding during slow rules.
            UiAsync.Run(app.Form, delegate()
            {
                double totalFreed = 0.0;
                int totalLocked = 0;
                int errors = 0;
                List<string> logLines = new List<string>();
                string stamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                logLines.Add("==== CleanC clean " + stamp + " ====");
                if (useAge > 0) logLines.Add("[age] minAgeDays=" + useAge);
                string rpFailed = "";
                if (wantRp)
                {
                    string rpOut;
                    bool rpOk;
                    try { rpOk = DriverStore.CreateRestorePoint("CleanC: before cleaning " + total + " item(s)", out rpOut); }
                    catch (Exception ex) { rpOk = false; rpOut = ex.Message; }
                    if (rpOk) logLines.Add("[restore point] created");
                    else
                    {
                        rpFailed = rpOut ?? "";
                        logLines.Add("[restore point] FAILED " + rpFailed);
                    }
                }
                int i = 0;
                foreach (Rule r in sel)
                {
                    i++;
                    int idx = i;
                    Rule cur = r;
                    UiAsync.Post(app.Form, delegate()
                    {
                        app.SetProgress(idx, total);
                        app.SetStatus(app.T("status.cleaningRule") + " " + idx + "/" + total + "  " + (cur.Desc ?? ""));
                    });
                    string id = r.Id ?? "";
                    try
                    {
                        RuleResult res = Engine.InvokeCleanRule(cur, true, null, useAge);
                        totalFreed += res.FreedMB;
                        totalLocked += res.Locked;
                        logLines.Add(string.Format("[{0}] {1}  freed={2} MB  locked={3}  note={4}", id, cur.Desc ?? "", res.FreedMB, res.Locked, res.Note ?? ""));
                    }
                    catch (Exception ex)
                    {
                        errors++;
                        logLines.Add(string.Format("[{0}] ERROR {1}", id, ex.Message));
                    }
                }
                logLines.Add(string.Format("---- total freed {0} MB, locked {1}, errors {2}", Math.Round(totalFreed, 1), totalLocked, errors));
                string text = string.Join("\r\n", logLines.ToArray()) + "\r\n";
                try { File.AppendAllText(app.LogPath, text, new UTF8Encoding(true)); } catch { }
                try
                {
                    if (!Engine.PathExists(app.ReportDir)) Directory.CreateDirectory(app.ReportDir);
                    string rf = Path.Combine(app.ReportDir, "clean-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt");
                    File.WriteAllText(rf, text, new UTF8Encoding(true));
                }
                catch { }
                double freed = totalFreed;
                int locked = totalLocked;
                int errCount = errors;
                string rpFail = rpFailed;
                UiAsync.Post(app.Form, delegate()
                {
                    running = false;
                    app.ResetProgress();
                    foreach (Rule r in sel)
                    {
                        string id = r.Id ?? "";
                        cleanSizes[id] = 0.0;
                        cleanKnown[id] = false;
                        if (useAge > 0 && Engine.RuleSupportsAge(r)) cleanNotes[id] = string.Format(app.T("clean.keptNewerNote"), useAge);
                    }
                    RebuildList();
                    app.UpdateHeaderInfo();
                    UpdateBusyState();
                    string done = string.Format(app.T("clean.done"), total, App.FormatSize(freed), locked);
                    if (errCount > 0) done = done + "  " + string.Format(app.T("clean.doneErrors"), errCount);
                    if (rpFail.Length > 0)
                    {
                        string rp1 = rpFail;
                        int nl = rp1.IndexOf('\n');
                        if (nl >= 0) rp1 = rp1.Substring(0, nl).Trim();
                        done = done + "  " + string.Format(app.T("clean.restorePointFailed"), rp1);
                    }
                    app.SetStatus(done);
                    app.ShowMsg(done, "info");
                });
            }, delegate(Exception ex)
            {
                running = false;
                app.ResetProgress();
                UpdateBusyState();
                app.SetStatus(app.T("status.ready"));
                app.ShowMsg(ex.Message, "error");
            });
        }

        // ---------------------------------------------------------------- list events

        private void OnListSelectedIndexChanged(object sender, EventArgs e)
        {
            try
            {
                if (list.SelectedItems.Count == 0) return;
                RowTag tg = list.SelectedItems[0].Tag as RowTag;
                if (tg == null) return;
                if (Eq(tg.Kind, "rule"))
                {
                    UpdateDetail(tg.Rule);
                }
                else if (Eq(tg.Kind, "cat"))
                {
                    Dictionary<string, object> found = null;
                    foreach (Dictionary<string, object> c in app.Categories)
                    {
                        if (Eq(CatStr(c, "id"), tg.Cat)) { found = c; break; }
                    }
                    lblDetailTitle.Text = found != null ? CatStr(found, "name") : (tg.Cat ?? "");
                    lblDetailMeta.Text = app.T("clean.categoryMeta");
                    lblDetailBody.Text = found != null ? CatStr(found, "desc") : "";
                    txtPaths.Text = "";
                }
            }
            catch { }
        }

        private void OnListItemCheck(object sender, ItemCheckEventArgs e)
        {
            if (cleanRendering) return;
            try
            {
                // ItemCheckEventArgs has no Item property (the PowerShell original read $e.Item,
                // which is always null there); resolve the row through the event index instead.
                ListViewItem it = null;
                if (e.Index >= 0 && e.Index < list.Items.Count) it = list.Items[e.Index];
                if (it == null || it.Tag == null) return;
                RowTag tg = it.Tag as RowTag;
                if (tg == null) return;
                bool newVal = (e.NewValue == CheckState.Checked);
                if (Eq(tg.Kind, "cat"))
                {
                    cleanRendering = true;
                    try
                    {
                        for (int i = 0; i < list.Items.Count; i++)
                        {
                            ListViewItem row = list.Items[i];
                            if (row == null) continue;
                            RowTag rt = row.Tag as RowTag;
                            if (rt != null && Eq(rt.Kind, "rule") && Eq(rt.Cat, tg.Cat))
                            {
                                row.Checked = newVal;
                                if (rt.Rule != null) cleanChecked[rt.Rule.Id ?? ""] = newVal;
                            }
                        }
                    }
                    finally { cleanRendering = false; }
                }
                else
                {
                    if (tg.Rule != null) cleanChecked[tg.Rule.Id ?? ""] = newVal;
                }
                UpdateTotals();
            }
            catch (Exception ex) { app.LogStart("itemcheck error: " + ex.ToString()); }
        }
    }
}
