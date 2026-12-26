// CleanC PageShader.cs -- dedicated shader cache page: clean or relocate GPU / game shader caches.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace CleanC
{
    public class ShaderPage
    {
        private class ShaderRowTag
        {
            public string Kind = "";
            public ShaderItem Item = null;
            public string Group = "";
            public string Cat = "";
        }

        private readonly App a;
        public Panel Root = null;

        private Panel tbShader = null;
        private Panel pShaderBtns = null;
        private Panel pShaderTarget = null;
        private Panel bodyShader = null;
        private Panel detailShader = null;

        private Label lblShaderTitle = null;
        private Label lblShTarget = null;
        private Label lblShDT = null;
        private Label lblShDM = null;
        private Label lblShDB = null;
        private Label lblShPC = null;

        private Button btnShScan = null;
        private Button btnShAll = null;
        private Button btnShNone = null;
        private Button btnShClean = null;
        private Button btnShMigrate = null;
        private Button btnShPick = null;

        private TextBox txtShTarget = null;
        private TextBox txtShPaths = null;

        private ListView ShaderList = null;

        private Dictionary<string, bool> ShaderChecked = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, double> ShaderSizes = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, bool> ShaderKnown = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, bool> ShaderScanned = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, string> ShaderStatus = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private bool ShaderRendering = false;
        private bool shaderBusy = false;

        // ---------------------------------------------------------------- construction

        public ShaderPage(App a)
        {
            this.a = a;
            BuildPage();
        }

        private void BuildPage()
        {
            Root = new Panel();
            Root.Dock = DockStyle.Fill;
            Root.Visible = false;
            a.ContentHost.Controls.Add(Root);
            a.PagePanels["shader"] = Root;

            tbShader = new Panel();
            tbShader.Dock = DockStyle.Top;
            tbShader.Height = 46;
            tbShader.Tag = "card";
            Root.Controls.Add(tbShader);

            lblShaderTitle = new Label();
            lblShaderTitle.Text = a.T("shader.title");
            lblShaderTitle.Font = a.FontBoldBig;
            lblShaderTitle.Location = new Point(14, 10);
            lblShaderTitle.Size = new Size(300, 26);
            tbShader.Controls.Add(lblShaderTitle);

            pShaderBtns = new Panel();
            pShaderBtns.Dock = DockStyle.Right;
            pShaderBtns.Width = 650;
            tbShader.Controls.Add(pShaderBtns);

            btnShScan = new Button();
            btnShScan.Text = a.T("common.scan");
            btnShScan.Location = new Point(0, 8);
            btnShScan.Size = new Size(70, 28);
            pShaderBtns.Controls.Add(btnShScan);

            btnShAll = new Button();
            btnShAll.Text = a.T("common.all");
            btnShAll.Location = new Point(76, 8);
            btnShAll.Size = new Size(60, 28);
            pShaderBtns.Controls.Add(btnShAll);

            btnShNone = new Button();
            btnShNone.Text = a.T("common.none");
            btnShNone.Location = new Point(142, 8);
            btnShNone.Size = new Size(70, 28);
            pShaderBtns.Controls.Add(btnShNone);

            btnShClean = new Button();
            btnShClean.Text = a.T("shader.cleanButton");
            btnShClean.Location = new Point(220, 8);
            btnShClean.Size = new Size(150, 28);
            pShaderBtns.Controls.Add(btnShClean);

            btnShMigrate = new Button();
            btnShMigrate.Text = a.T("shader.migrateButton");
            btnShMigrate.Tag = "accent";
            btnShMigrate.Location = new Point(378, 8);
            btnShMigrate.Size = new Size(170, 28);
            pShaderBtns.Controls.Add(btnShMigrate);

            pShaderTarget = new Panel();
            pShaderTarget.Dock = DockStyle.Top;
            pShaderTarget.Height = 36;
            pShaderTarget.Tag = "card";
            Root.Controls.Add(pShaderTarget);

            lblShTarget = new Label();
            lblShTarget.Text = a.T("shader.targetLabel");
            lblShTarget.Tag = "muted";
            lblShTarget.Location = new Point(14, 9);
            lblShTarget.Size = new Size(268, 20);
            pShaderTarget.Controls.Add(lblShTarget);

            txtShTarget = new TextBox();
            txtShTarget.ReadOnly = true;
            txtShTarget.Location = new Point(286, 6);
            txtShTarget.Size = new Size(420, 24);
            txtShTarget.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            pShaderTarget.Controls.Add(txtShTarget);

            btnShPick = new Button();
            btnShPick.Text = a.T("shader.pickButton");
            btnShPick.Location = new Point(716, 4);
            btnShPick.Size = new Size(110, 28);
            pShaderTarget.Controls.Add(btnShPick);
            pShaderTarget.Resize += delegate
            {
                try
                {
                    int w = pShaderTarget.ClientSize.Width;
                    if (w < 300) return;
                    btnShPick.Left = w - btnShPick.Width - 14;
                    txtShTarget.Width = Math.Max(160, (btnShPick.Left - 14) - txtShTarget.Left);
                }
                catch { }
            };

            bodyShader = new Panel();
            bodyShader.Dock = DockStyle.Fill;
            Root.Controls.Add(bodyShader);
            Root.Controls.SetChildIndex(bodyShader, 0);
            Root.Controls.SetChildIndex(pShaderTarget, 1);
            Root.Controls.SetChildIndex(tbShader, 2);

            ShaderList = new ListView();
            ShaderList.Dock = DockStyle.Fill;
            ShaderList.View = View.Details;
            ShaderList.CheckBoxes = true;
            ShaderList.FullRowSelect = true;
            ShaderList.GridLines = false;
            ShaderList.HideSelection = false;
            ShaderList.BorderStyle = BorderStyle.FixedSingle;
            ShaderList.Columns.Add(a.T("shader.colItem"), 330);
            ShaderList.Columns.Add(a.T("shader.colGroup"), 116);
            ShaderList.Columns.Add(a.T("shader.colSize"), 92, HorizontalAlignment.Right);
            ShaderList.Columns.Add(a.T("shader.colState"), 190);
            ShaderList.Columns.Add(a.T("shader.colNote"), 200);
            a.AddListViewHeaderTheme(ShaderList);
            bodyShader.Controls.Add(ShaderList);

            detailShader = new Panel();
            detailShader.Dock = DockStyle.Right;
            detailShader.Width = 300;
            detailShader.Tag = "card";
            bodyShader.Controls.Add(detailShader);

            lblShDT = new Label();
            lblShDT.Text = a.T("clean.detailEmpty");
            lblShDT.Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold);
            lblShDT.Location = new Point(12, 10);
            lblShDT.Size = new Size(276, 46);
            detailShader.Controls.Add(lblShDT);

            lblShDM = new Label();
            lblShDM.Text = "";
            lblShDM.Tag = "muted";
            lblShDM.Location = new Point(12, 58);
            lblShDM.Size = new Size(276, 18);
            detailShader.Controls.Add(lblShDM);

            lblShDB = new Label();
            lblShDB.Text = a.T("shader.detailHint");
            lblShDB.Location = new Point(12, 82);
            lblShDB.Size = new Size(276, 128);
            detailShader.Controls.Add(lblShDB);

            lblShPC = new Label();
            lblShPC.Text = a.T("clean.detailPaths");
            lblShPC.Tag = "muted";
            lblShPC.Location = new Point(12, 216);
            lblShPC.Size = new Size(276, 18);
            detailShader.Controls.Add(lblShPC);

            txtShPaths = new TextBox();
            txtShPaths.Multiline = true;
            txtShPaths.ReadOnly = true;
            txtShPaths.ScrollBars = ScrollBars.Vertical;
            txtShPaths.Location = new Point(12, 238);
            txtShPaths.Size = new Size(276, 300);
            txtShPaths.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            txtShPaths.Font = new Font("Microsoft YaHei UI", 8f);
            detailShader.Controls.Add(txtShPaths);

            ShaderList.SelectedIndexChanged += delegate
            {
                try
                {
                    if (ShaderList.SelectedItems.Count == 0) return;
                    ShaderRowTag tg = ShaderList.SelectedItems[0].Tag as ShaderRowTag;
                    if (tg != null && tg.Kind == "item")
                    {
                        UpdateShaderDetail(tg.Item);
                    }
                    else if (tg != null && tg.Kind == "cat")
                    {
                        bool isDriver = string.Equals(tg.Cat, "driver", StringComparison.OrdinalIgnoreCase);
                        lblShDT.Text = isDriver ? a.T("shader.groupDriver") : a.T("shader.groupGame");
                        lblShDM.Text = "";
                        lblShDB.Text = isDriver ? a.T("shader.groupDriverDesc") : a.T("shader.groupGameDesc");
                        txtShPaths.Text = "";
                    }
                }
                catch { }
            };

            ShaderList.ItemCheck += delegate(object sender, ItemCheckEventArgs e)
            {
                if (ShaderRendering) return;
                try
                {
                    // .NET Framework ItemCheckEventArgs has no Item property; resolve it by index.
                    int idx = e.Index;
                    if (idx < 0 || idx >= ShaderList.Items.Count) return;
                    ListViewItem it = ShaderList.Items[idx];
                    if (it == null || it.Tag == null) return;
                    bool newVal = (e.NewValue == CheckState.Checked);
                    ShaderRowTag tag = it.Tag as ShaderRowTag;
                    if (tag == null) return;
                    if (tag.Kind == "cat")
                    {
                        ShaderRendering = true;
                        try
                        {
                            foreach (ListViewItem row in ShaderList.Items)
                            {
                                ShaderRowTag rt = row.Tag as ShaderRowTag;
                                if (rt != null && rt.Kind == "item" && rt.Item != null &&
                                    string.Equals(rt.Group, tag.Cat, StringComparison.OrdinalIgnoreCase))
                                {
                                    row.Checked = newVal;
                                    ShaderChecked[rt.Item.Id] = newVal;
                                }
                            }
                        }
                        finally { ShaderRendering = false; }
                    }
                    else
                    {
                        if (tag.Item != null) ShaderChecked[tag.Item.Id] = newVal;
                    }
                }
                catch (Exception ex) { a.LogStart("shader itemcheck error: " + ex.Message); }
            };

            btnShScan.Click += delegate
            {
                try { StartShaderScan(); }
                catch (Exception ex) { a.LogStart("shader scan error: " + ex.Message); }
            };
            btnShClean.Click += delegate
            {
                try { StartShaderClean(); }
                catch (Exception ex) { a.LogStart("shader clean error: " + ex.Message); }
            };
            btnShMigrate.Click += delegate
            {
                try { StartShaderMigrate(); }
                catch (Exception ex) { a.LogStart("shader migrate error: " + ex.Message); }
            };
            btnShPick.Click += delegate
            {
                try { SelectShaderTarget(); }
                catch (Exception ex) { a.LogStart("shader pick error: " + ex.Message); }
            };
            btnShAll.Click += delegate
            {
                try
                {
                    foreach (ShaderItem it in a.ShaderItems)
                    {
                        if (it.Enabled) ShaderChecked[it.Id] = true;
                    }
                    RebuildShaderList();
                }
                catch (Exception ex) { a.LogStart("shader all error: " + ex.Message); }
            };
            btnShNone.Click += delegate
            {
                try
                {
                    foreach (ShaderItem it in a.ShaderItems)
                    {
                        ShaderChecked[it.Id] = false;
                    }
                    RebuildShaderList();
                }
                catch (Exception ex) { a.LogStart("shader none error: " + ex.Message); }
            };

            UpdateShaderTargetBox();
            RebuildShaderList();
        }

        // ---------------------------------------------------------------- public

        public void OnShow()
        {
            UpdateShaderTargetBox();
            if (ShaderList.Items.Count == 0) RebuildShaderList();
            a.UpdateHeaderInfo();
        }

        // ---------------------------------------------------------------- helpers

        private void UpdateShaderBusy()
        {
            bool busy = shaderBusy;
            if (btnShScan != null) btnShScan.Enabled = !busy;
            if (btnShClean != null) btnShClean.Enabled = !busy;
            if (btnShMigrate != null) btnShMigrate.Enabled = !busy;
            if (btnShPick != null) btnShPick.Enabled = !busy;
            if (btnShAll != null) btnShAll.Enabled = !busy;
            if (btnShNone != null) btnShNone.Enabled = !busy;
            if (ShaderList != null) ShaderList.Enabled = !busy;
        }

        private void AppendLog(List<string> lines)
        {
            try
            {
                File.AppendAllText(a.LogPath, string.Join("\r\n", lines.ToArray()) + "\r\n", new UTF8Encoding(true));
            }
            catch { }
        }

        private bool GetChecked(string id)
        {
            bool v;
            return ShaderChecked.TryGetValue(id, out v) && v;
        }

        private bool GetKnown(string id)
        {
            bool v;
            return ShaderKnown.TryGetValue(id, out v) && v;
        }

        private bool GetScanned(string id)
        {
            bool v;
            return ShaderScanned.TryGetValue(id, out v) && v;
        }

        private double GetSize(string id)
        {
            double v;
            if (ShaderSizes.TryGetValue(id, out v)) return v;
            return 0.0;
        }

        private List<ShaderItem> EnabledItems()
        {
            List<ShaderItem> list = new List<ShaderItem>();
            foreach (ShaderItem it in a.ShaderItems)
            {
                if (it.Enabled) list.Add(it);
            }
            return list;
        }

        private void UpdateShaderTargetBox()
        {
            string tgt = a.SettingStr("shaderTarget");
            if (tgt.Length > 0) txtShTarget.Text = tgt;
            else txtShTarget.Text = a.T("shader.targetUnset");
        }

        private string GetShaderItemStatusText(ShaderItem item)
        {
            string id = item.Id;
            string st;
            if (ShaderStatus.TryGetValue(id, out st)) return st;
            if (item.Migratable) return a.T("shader.stLocal");
            return a.T("shader.stCleanOnly");
        }

        private void UpdateShaderDetail(ShaderItem item)
        {
            if (item == null)
            {
                lblShDT.Text = a.T("clean.detailEmpty");
                lblShDM.Text = "";
                lblShDB.Text = a.T("shader.detailHint");
                txtShPaths.Text = "";
                return;
            }
            lblShDT.Text = item.Desc;
            string grp = a.T("shader.groupGame");
            if (string.Equals(item.Group, "driver", StringComparison.OrdinalIgnoreCase)) grp = a.T("shader.groupDriver");
            string meta = grp + "  |  " + a.T("type." + item.Type);
            if (item.Migratable) meta = meta + "  |  " + a.T("shader.metaMigratable");
            lblShDM.Text = meta;
            string body = item.Detail;
            if (body.Length == 0) body = item.Desc;
            lblShDB.Text = body;
            List<string> lines = new List<string>();
            Rule r = Engine.ShaderRule(item);
            foreach (string raw in Engine.RulePathList(r))
            {
                string ex = Environment.ExpandEnvironmentVariables(raw);
                lines.Add("[PATH] " + ex);
                bool wild = Regex.IsMatch(ex, @"[\*\?]");
                if (item.Migratable && !wild)
                {
                    LinkState st = Engine.GetLinkState(ex);
                    if (st.Exists && st.IsLink) lines.Add("  -> " + st.Target);
                }
                else if (wild)
                {
                    foreach (string d in Engine.ResolveTargets(r)) lines.Add("  " + d);
                }
            }
            if (item.Migratable)
            {
                lines.Add("");
                lines.Add(a.T("shader.junctionNote"));
            }
            txtShPaths.Text = string.Join("\r\n", lines.ToArray());
        }

        private void RebuildShaderList()
        {
            ShaderRendering = true;
            ShaderList.BeginUpdate();
            try
            {
                ShaderList.Items.Clear();
                string[] groups = new string[] { "driver", "game" };
                foreach (string grp in groups)
                {
                    List<ShaderItem> items = new List<ShaderItem>();
                    foreach (ShaderItem si in a.ShaderItems)
                    {
                        if (si.Enabled && string.Equals(si.Group, grp, StringComparison.OrdinalIgnoreCase)) items.Add(si);
                    }
                    if (items.Count == 0) continue;
                    string gname = a.T("shader.groupDriver");
                    if (grp == "game") gname = a.T("shader.groupGame");
                    ListViewItem cat = new ListViewItem("  " + gname + "  (" + items.Count.ToString() + ")");
                    ShaderRowTag catTag = new ShaderRowTag();
                    catTag.Kind = "cat";
                    catTag.Cat = grp;
                    cat.Tag = catTag;
                    cat.Font = a.FontBold;
                    cat.SubItems.Add("");
                    double sum = 0.0;
                    bool any = false;
                    int chk = 0;
                    foreach (ShaderItem it in items)
                    {
                        string id = it.Id;
                        if (GetKnown(id)) { sum += GetSize(id); any = true; }
                        if (GetChecked(id)) chk++;
                    }
                    cat.SubItems.Add("");
                    cat.SubItems.Add(any ? App.FormatSize(sum) : "");
                    cat.SubItems.Add("");
                    cat.SubItems.Add("");
                    ShaderList.Items.Add(cat);
                    if (chk > 0 && chk == items.Count) cat.Checked = true;
                    foreach (ShaderItem it in items)
                    {
                        string id = it.Id;
                        ListViewItem row = new ListViewItem(it.Desc);
                        ShaderRowTag rowTag = new ShaderRowTag();
                        rowTag.Kind = "item";
                        rowTag.Item = it;
                        rowTag.Group = grp;
                        row.Tag = rowTag;
                        row.SubItems.Add(gname);
                        if (GetScanned(id))
                        {
                            if (GetKnown(id)) row.SubItems.Add(App.FormatSize(GetSize(id)));
                            else row.SubItems.Add("-");
                        }
                        else row.SubItems.Add("");
                        row.SubItems.Add(GetShaderItemStatusText(it));
                        row.SubItems.Add(it.Detail);
                        ShaderList.Items.Add(row);
                        if (GetChecked(id)) row.Checked = true;
                    }
                }
            }
            catch (Exception ex)
            {
                a.LogStart("shader rebuild error: " + ex.Message);
            }
            finally
            {
                ShaderList.EndUpdate();
                ShaderRendering = false;
            }
        }

        private void StartShaderScan()
        {
            if (shaderBusy) return;
            List<ShaderItem> items = EnabledItems();
            if (items.Count == 0) return;
            int total = items.Count;
            shaderBusy = true;
            UpdateShaderBusy();
            a.SetStatus(a.T("status.scanning"));
            a.SetProgress(0, total);
            UiAsync.Run(a.Form, delegate()
            {
                int i = 0;
                foreach (ShaderItem it in items)
                {
                    i++;
                    int idx = i;
                    ShaderItem cur = it;
                    UiAsync.Post(a.Form, delegate()
                    {
                        a.SetProgress(idx, total);
                        a.SetStatus(a.T("status.scanningRule") + " " + idx.ToString() + "/" + total.ToString() + "  " + cur.Desc);
                    });
                    string id = cur.Id;
                    LinkState lstate = default(LinkState);
                    bool lOk = false;
                    MeasureResult mres = default(MeasureResult);
                    if (cur.Migratable)
                    {
                        try
                        {
                            string p = Environment.ExpandEnvironmentVariables(cur.Path ?? "");
                            lstate = Engine.GetLinkState(p);
                            lOk = true;
                        }
                        catch { lOk = false; }
                    }
                    else
                    {
                        try
                        {
                            Rule r = Engine.ShaderRule(cur);
                            mres = Engine.MeasureRule(r);
                        }
                        catch { mres = default(MeasureResult); }
                    }
                    LinkState ls = lstate;
                    MeasureResult mr = mres;
                    UiAsync.Post(a.Form, delegate()
                    {
                        try
                        {
                            if (cur.Migratable)
                            {
                                if (!lOk)
                                {
                                    ShaderSizes[id] = 0.0;
                                    ShaderKnown[id] = false;
                                }
                                else if (!ls.Exists)
                                {
                                    ShaderStatus[id] = a.T("shader.stMissing");
                                    ShaderSizes[id] = 0.0;
                                    ShaderKnown[id] = true;
                                }
                                else if (ls.IsLink)
                                {
                                    ShaderStatus[id] = a.T("shader.stMoved") + " -> " + (ls.Target ?? "");
                                    ShaderSizes[id] = ls.MB;
                                    ShaderKnown[id] = true;
                                }
                                else
                                {
                                    ShaderStatus[id] = a.T("shader.stLocal");
                                    ShaderSizes[id] = ls.MB;
                                    ShaderKnown[id] = true;
                                }
                            }
                            else
                            {
                                ShaderSizes[id] = mr.MB;
                                ShaderKnown[id] = mr.Known;
                                ShaderStatus[id] = a.T("shader.stCleanOnly");
                            }
                        }
                        catch
                        {
                            ShaderSizes[id] = 0.0;
                            ShaderKnown[id] = false;
                        }
                        ShaderScanned[id] = true;
                    });
                }
                UiAsync.Post(a.Form, delegate()
                {
                    shaderBusy = false;
                    UpdateShaderBusy();
                    a.ResetProgress();
                    RebuildShaderList();
                    a.SetStatus(string.Format(a.T("shader.statusSummary"), EnabledItems().Count));
                });
            }, delegate(Exception ex)
            {
                UiAsync.Post(a.Form, delegate()
                {
                    shaderBusy = false;
                    UpdateShaderBusy();
                    a.ResetProgress();
                    a.LogStart("shader scan error: " + ex.Message);
                });
            });
        }

        private List<ShaderItem> GetShaderSelectedItems()
        {
            List<ShaderItem> result = new List<ShaderItem>();
            foreach (ShaderItem it in a.ShaderItems)
            {
                if (!it.Enabled) continue;
                if (GetChecked(it.Id)) result.Add(it);
            }
            return result;
        }

        private void StartShaderClean()
        {
            if (shaderBusy) return;
            List<ShaderItem> sel = GetShaderSelectedItems();
            if (sel.Count == 0) { a.ShowMsg(a.T("clean.noneSelected"), "info"); return; }
            string msg = string.Format(a.T("shader.confirmClean"), sel.Count);
            if (!a.ShowAsk(msg, "warn")) return;
            int total = sel.Count;
            shaderBusy = true;
            UpdateShaderBusy();
            a.SetProgress(0, total);
            a.SetStatus(a.T("status.cleaningRule") + " 0/" + total);
            UiAsync.Run(a.Form, delegate()
            {
                int i = 0;
                double freed = 0.0;
                int locked = 0;
                int errors = 0;
                List<string> logLines = new List<string>();
                logLines.Add("==== CleanC shader clean " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ====");
                foreach (ShaderItem it in sel)
                {
                    i++;
                    int idx = i;
                    ShaderItem cur = it;
                    UiAsync.Post(a.Form, delegate()
                    {
                        a.SetProgress(idx, total);
                        a.SetStatus(a.T("status.cleaningRule") + " " + idx.ToString() + "/" + total.ToString() + "  " + cur.Desc);
                    });
                    try
                    {
                        Rule r = Engine.ShaderRule(cur);
                        RuleResult res = Engine.InvokeCleanRule(r, true, null);
                        freed += res.FreedMB;
                        locked += res.Locked;
                        logLines.Add(string.Format("[{0}] {1}  freed={2} MB  locked={3}", cur.Id, cur.Desc, res.FreedMB, res.Locked));
                    }
                    catch (Exception ex)
                    {
                        errors++;
                        logLines.Add(string.Format("[{0}] ERROR {1}", cur.Id, ex.Message));
                    }
                }
                AppendLog(logLines);
                double f = freed;
                int l = locked;
                int errs = errors;
                UiAsync.Post(a.Form, delegate()
                {
                    a.ResetProgress();
                    shaderBusy = false;
                    UpdateShaderBusy();
                    ShaderScanned.Clear();
                    StartShaderScan();
                    a.UpdateHeaderInfo();
                    string done = string.Format(a.T("shader.cleanDone"), total, App.FormatSize(f), l);
                    if (errs > 0) done += "  " + string.Format(a.T("clean.doneErrors"), errs);
                    a.ShowMsg(done, "info");
                });
            }, delegate(Exception ex)
            {
                UiAsync.Post(a.Form, delegate()
                {
                    shaderBusy = false;
                    UpdateShaderBusy();
                    a.ResetProgress();
                    a.LogStart("shader clean error: " + ex.Message);
                    a.ShowMsg(ex.Message, "error");
                });
            });
        }

        private void StartShaderMigrate()
        {
            if (shaderBusy) return;
            List<ShaderItem> sel = new List<ShaderItem>();
            foreach (ShaderItem it in GetShaderSelectedItems())
            {
                if (it.Migratable) sel.Add(it);
            }
            if (sel.Count == 0) { a.ShowMsg(a.T("shader.noneMigratable"), "info"); return; }
            if (a.SettingStr("shaderTarget").Length == 0)
            {
                if (!SelectShaderTarget()) return;
            }
            string root = a.SettingStr("shaderTarget");
            string msg = string.Format(a.T("shader.confirmMigrate"), sel.Count, root);
            if (!a.ShowAsk(msg, "warn")) return;
            int total = sel.Count;
            shaderBusy = true;
            UpdateShaderBusy();
            a.SetProgress(0, total);
            a.SetStatus(a.T("status.migratingRule") + " 0/" + total);
            UiAsync.Run(a.Form, delegate()
            {
                int i = 0;
                int moved = 0;
                int failed = 0;
                List<string> details = new List<string>();
                List<string> logLines = new List<string>();
                logLines.Add("==== CleanC shader migrate " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " -> " + root + " ====");
                foreach (ShaderItem it in sel)
                {
                    i++;
                    int idx = i;
                    ShaderItem cur = it;
                    UiAsync.Post(a.Form, delegate()
                    {
                        a.SetProgress(idx, total);
                        a.SetStatus(a.T("status.migratingRule") + " " + idx.ToString() + "/" + total.ToString() + "  " + cur.Desc);
                    });
                    MoveResult r = Engine.MoveShaderItem(cur, root, true, false);
                    if (r.Status == "moved")
                    {
                        moved++;
                        logLines.Add(string.Format("[{0}] moved -> {1}", cur.Id, r.Message));
                        details.Add("[OK] " + cur.Name + " -> " + r.Target);
                    }
                    else if (r.Status == "already")
                    {
                        moved++;
                        logLines.Add(string.Format("[{0}] already -> {1}", cur.Id, r.Message));
                        details.Add("[OK] " + cur.Name + " : " + a.T("shader.rAlready"));
                    }
                    else
                    {
                        failed++;
                        logLines.Add(string.Format("[{0}] FAILED {1}", cur.Id, r.Message));
                        details.Add("[FAIL] " + cur.Name + " : " + r.Message);
                    }
                }
                AppendLog(logLines);
                int mv = moved;
                int fl = failed;
                List<string> det = details;
                UiAsync.Post(a.Form, delegate()
                {
                    a.ResetProgress();
                    shaderBusy = false;
                    UpdateShaderBusy();
                    StartShaderScan();
                    string summary = string.Format(a.T("shader.migrateDone"), mv, fl);
                    string show = summary;
                    if (det.Count > 0)
                    {
                        List<string> keep = det.GetRange(0, Math.Min(12, det.Count));
                        show = summary + "\r\n\r\n" + string.Join("\r\n", keep.ToArray());
                    }
                    if (fl > 0) a.ShowMsg(show, "warn");
                    else a.ShowMsg(show, "info");
                });
            }, delegate(Exception ex)
            {
                UiAsync.Post(a.Form, delegate()
                {
                    shaderBusy = false;
                    UpdateShaderBusy();
                    a.ResetProgress();
                    a.LogStart("shader migrate error: " + ex.Message);
                    a.ShowMsg(ex.Message, "error");
                });
            });
        }

        private bool SelectShaderTarget()
        {
            FolderBrowserDialog dlg = new FolderBrowserDialog();
            dlg.Description = a.T("shader.pickDesc");
            dlg.ShowNewFolderButton = true;
            string cur = a.SettingStr("shaderTarget");
            if (cur.Length > 0 && Engine.PathExists(cur)) dlg.SelectedPath = cur;
            if (dlg.ShowDialog(a.Form) != DialogResult.OK) return false;
            string p = dlg.SelectedPath ?? "";
            if (p.Length == 0) return false;
            if (p.Length <= 3)
            {
                a.ShowMsg(a.T("shader.targetRootRefused"), "warn");
                return false;
            }
            a.SetSetting("shaderTarget", p);
            a.SaveSettings();
            UpdateShaderTargetBox();
            return true;
        }
    }
}
