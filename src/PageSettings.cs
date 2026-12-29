// CleanC PageSettings.cs -- settings & about page (port of page-settings.ps1).
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace CleanC
{
    public class SettingsPage
    {
        private readonly App a;
        private static readonly string[] ThemeValues = new string[] { "auto", "light", "dark" };

        public Panel Root = null;

        private Panel tbSettings = null;
        private Panel bodySettings = null;
        private Panel cardSettings = null;
        private ComboBox cmbTheme = null;
        private CheckBox chkShowDisabled = null;
        private CheckBox chkIncludeStore = null;
        private Label lblSchedState = null;
        private Button btnSched = null;
        private Label lblAdminState = null;
        private Button btnSetElevate = null;
        private Button btnOpenHere = null;
        private Button btnOpenLog = null;
        private Button btnOpenReports = null;
        private TextBox txtAbout = null;
        private Label lblUpdateStatus = null;
        private Button btnCheckUpdate = null;
        private Button btnOpenRelease = null;
        private Button btnInstallUpdate = null;
        private CheckBox chkAutoUpdate = null;

        public SettingsPage(App a)
        {
            this.a = a;
            Build();
            Sync();
        }

        // ---------------------------------------------------------------- layout

        private void Build()
        {
            Root = new Panel();
            Root.Dock = DockStyle.Fill;
            Root.Visible = false;
            a.ContentHost.Controls.Add(Root);
            a.PagePanels["settings"] = Root;

            tbSettings = new Panel();
            tbSettings.Dock = DockStyle.Top;
            tbSettings.Height = 46;
            tbSettings.Tag = "card";
            Root.Controls.Add(tbSettings);

            Label lblSettingsTitle = new Label();
            lblSettingsTitle.Text = a.T("settings.title");
            lblSettingsTitle.Font = a.FontBoldBig;
            lblSettingsTitle.Location = new Point(14, 10);
            lblSettingsTitle.Size = new Size(300, 26);
            tbSettings.Controls.Add(lblSettingsTitle);

            bodySettings = new Panel();
            bodySettings.Dock = DockStyle.Fill;
            bodySettings.AutoScroll = true;
            Root.Controls.Add(bodySettings);
            Root.Controls.SetChildIndex(bodySettings, 0);
            Root.Controls.SetChildIndex(tbSettings, 1);

            cardSettings = new Panel();
            cardSettings.Tag = "card";
            cardSettings.Location = new Point(16, 14);
            cardSettings.Size = new Size(900, 650);
            cardSettings.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            bodySettings.Controls.Add(cardSettings);

            int y = 16;

            Label lblSetLook = new Label();
            lblSetLook.Text = a.T("settings.secLook");
            lblSetLook.Font = a.FontBold;
            lblSetLook.Location = new Point(18, y);
            lblSetLook.Size = new Size(300, 22);
            cardSettings.Controls.Add(lblSetLook);
            y += 30;

            Label lblTheme = new Label();
            lblTheme.Tag = "muted";
            lblTheme.Text = a.T("settings.theme");
            lblTheme.Location = new Point(22, y + 3);
            lblTheme.Size = new Size(120, 20);
            cardSettings.Controls.Add(lblTheme);

            cmbTheme = new ComboBox();
            cmbTheme.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbTheme.Location = new Point(150, y);
            cmbTheme.Size = new Size(180, 24);
            cmbTheme.Items.Add(a.T("settings.themeAuto"));
            cmbTheme.Items.Add(a.T("settings.themeLight"));
            cmbTheme.Items.Add(a.T("settings.themeDark"));
            cardSettings.Controls.Add(cmbTheme);
            y += 38;

            chkShowDisabled = new CheckBox();
            chkShowDisabled.Text = a.T("settings.showDisabled");
            chkShowDisabled.Location = new Point(22, y);
            chkShowDisabled.Size = new Size(600, 24);
            cardSettings.Controls.Add(chkShowDisabled);
            y += 40;

            Label lblSetClean = new Label();
            lblSetClean.Text = a.T("settings.secClean");
            lblSetClean.Font = a.FontBold;
            lblSetClean.Location = new Point(18, y);
            lblSetClean.Size = new Size(300, 22);
            cardSettings.Controls.Add(lblSetClean);
            y += 30;

            chkIncludeStore = new CheckBox();
            chkIncludeStore.Text = a.T("settings.includeStore");
            chkIncludeStore.Location = new Point(22, y);
            chkIncludeStore.Size = new Size(700, 24);
            cardSettings.Controls.Add(chkIncludeStore);
            y += 36;

            lblSchedState = new Label();
            lblSchedState.Tag = "muted";
            lblSchedState.Text = a.T("settings.schedStateNone");
            lblSchedState.Location = new Point(22, y + 5);
            lblSchedState.Size = new Size(500, 20);
            lblSchedState.AutoEllipsis = true;
            cardSettings.Controls.Add(lblSchedState);

            btnSched = new Button();
            btnSched.Text = a.T("settings.schedButton");
            btnSched.Location = new Point(560, y);
            btnSched.Size = new Size(150, 28);
            btnSched.Click += delegate
            {
                try
                {
                    using (ScheduleDialog dlg = new ScheduleDialog(a)) dlg.ShowDialog(a.Form);
                    RefreshSchedState();
                }
                catch (Exception ex) { a.LogStart("settings schedule error: " + ex.Message); }
            };
            cardSettings.Controls.Add(btnSched);
            y += 40;

            Label lblSetAdmin = new Label();
            lblSetAdmin.Text = a.T("settings.secAdmin");
            lblSetAdmin.Font = a.FontBold;
            lblSetAdmin.Location = new Point(18, y);
            lblSetAdmin.Size = new Size(300, 22);
            cardSettings.Controls.Add(lblSetAdmin);
            y += 30;

            lblAdminState = new Label();
            lblAdminState.Tag = "muted";
            lblAdminState.Location = new Point(22, y + 4);
            lblAdminState.Size = new Size(520, 20);
            cardSettings.Controls.Add(lblAdminState);

            btnSetElevate = new Button();
            btnSetElevate.Text = a.T("common.elevate");
            btnSetElevate.Location = new Point(560, y);
            btnSetElevate.Size = new Size(150, 28);
            btnSetElevate.Click += delegate
            {
                try { a.StartElevated(); }
                catch (Exception ex) { a.LogStart("settings elevate error: " + ex.Message); }
            };
            cardSettings.Controls.Add(btnSetElevate);
            y += 40;

            Label lblSetData = new Label();
            lblSetData.Text = a.T("settings.secData");
            lblSetData.Font = a.FontBold;
            lblSetData.Location = new Point(18, y);
            lblSetData.Size = new Size(300, 22);
            cardSettings.Controls.Add(lblSetData);
            y += 30;

            btnOpenHere = new Button();
            btnOpenHere.Text = a.T("settings.openHere");
            btnOpenHere.Location = new Point(22, y);
            btnOpenHere.Size = new Size(150, 28);
            btnOpenHere.Click += delegate
            {
                try { a.OpenPath(a.Here); }
                catch (Exception ex) { a.LogStart("settings openHere error: " + ex.Message); }
            };
            cardSettings.Controls.Add(btnOpenHere);

            btnOpenLog = new Button();
            btnOpenLog.Text = a.T("settings.openLog");
            btnOpenLog.Location = new Point(182, y);
            btnOpenLog.Size = new Size(150, 28);
            btnOpenLog.Click += delegate
            {
                try
                {
                    if (File.Exists(a.LogPath))
                    {
                        try { Process.Start("notepad.exe", "\"" + a.LogPath + "\""); }
                        catch { }
                    }
                    else
                    {
                        a.ShowMsg(a.T("settings.noLog"), "info");
                    }
                }
                catch (Exception ex) { a.LogStart("settings openLog error: " + ex.Message); }
            };
            cardSettings.Controls.Add(btnOpenLog);

            btnOpenReports = new Button();
            btnOpenReports.Text = a.T("settings.openReports");
            btnOpenReports.Location = new Point(342, y);
            btnOpenReports.Size = new Size(150, 28);
            btnOpenReports.Click += delegate
            {
                try
                {
                    if (!Directory.Exists(a.ReportDir))
                    {
                        try { Directory.CreateDirectory(a.ReportDir); }
                        catch { }
                    }
                    a.OpenPath(a.ReportDir);
                }
                catch (Exception ex) { a.LogStart("settings openReports error: " + ex.Message); }
            };
            cardSettings.Controls.Add(btnOpenReports);
            y += 46;

            Label lblSetAbout = new Label();
            lblSetAbout.Text = a.T("settings.secAbout");
            lblSetAbout.Font = a.FontBold;
            lblSetAbout.Location = new Point(18, y);
            lblSetAbout.Size = new Size(300, 22);
            cardSettings.Controls.Add(lblSetAbout);
            y += 30;

            txtAbout = new TextBox();
            txtAbout.Multiline = true;
            txtAbout.ReadOnly = true;
            txtAbout.ScrollBars = ScrollBars.Vertical;
            txtAbout.Location = new Point(22, y);
            txtAbout.Size = new Size(840, 120);
            txtAbout.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            txtAbout.Font = new Font("Microsoft YaHei UI", 8.5f);
            cardSettings.Controls.Add(txtAbout);

            y = 538;
            Label lblSetUpdate = new Label();
            lblSetUpdate.Text = a.T("settings.secUpdate");
            lblSetUpdate.Font = a.FontBold;
            lblSetUpdate.Location = new Point(18, y);
            lblSetUpdate.Size = new Size(300, 22);
            cardSettings.Controls.Add(lblSetUpdate);
            y += 28;

            lblUpdateStatus = new Label();
            lblUpdateStatus.Tag = "muted";
            lblUpdateStatus.Location = new Point(22, y + 4);
            lblUpdateStatus.Size = new Size(430, 20);
            lblUpdateStatus.AutoEllipsis = true;
            cardSettings.Controls.Add(lblUpdateStatus);

            btnCheckUpdate = new Button();
            btnCheckUpdate.Text = a.T("settings.btnCheckUpdate");
            btnCheckUpdate.Location = new Point(470, y);
            btnCheckUpdate.Size = new Size(130, 28);
            btnCheckUpdate.Click += delegate
            {
                try { a.CheckForUpdates(true); }
                catch (Exception ex) { a.LogStart("settings check update error: " + ex.Message); }
            };
            cardSettings.Controls.Add(btnCheckUpdate);

            btnOpenRelease = new Button();
            btnOpenRelease.Text = a.T("settings.btnOpenRelease");
            btnOpenRelease.Location = new Point(610, y);
            btnOpenRelease.Size = new Size(130, 28);
            btnOpenRelease.Enabled = false;
            btnOpenRelease.Click += delegate
            {
                try { a.OpenReleasePage(); }
                catch (Exception ex) { a.LogStart("settings open release error: " + ex.Message); }
            };
            cardSettings.Controls.Add(btnOpenRelease);

            btnInstallUpdate = new Button();
            btnInstallUpdate.Text = a.T("settings.btnInstallUpdate");
            btnInstallUpdate.Location = new Point(750, y);
            btnInstallUpdate.Size = new Size(130, 28);
            btnInstallUpdate.Enabled = false;
            btnInstallUpdate.Click += delegate
            {
                try { a.PromptSelfUpdate(); }
                catch (Exception ex) { a.LogStart("settings install update error: " + ex.Message); }
            };
            cardSettings.Controls.Add(btnInstallUpdate);
            y += 32;

            chkAutoUpdate = new CheckBox();
            chkAutoUpdate.Text = a.T("settings.autoUpdate");
            chkAutoUpdate.Location = new Point(22, y);
            chkAutoUpdate.Size = new Size(600, 22);
            chkAutoUpdate.Click += delegate
            {
                try
                {
                    a.SetSetting("autoUpdateCheck", chkAutoUpdate.Checked);
                    a.SaveSettings();
                }
                catch (Exception ex) { a.LogStart("settings autoUpdate error: " + ex.Message); }
            };
            cardSettings.Controls.Add(chkAutoUpdate);

            a.AddComboTheme(cmbTheme);

            cmbTheme.SelectedIndexChanged += delegate
            {
                try
                {
                    int idx = cmbTheme.SelectedIndex;
                    if (idx < 0 || idx >= ThemeValues.Length) return;
                    string v = ThemeValues[idx];
                    if (string.Equals(v, a.SettingStr("theme"), StringComparison.OrdinalIgnoreCase)) return;
                    a.SetSetting("theme", v);
                    a.SaveSettings();
                    a.ApplyTheme(true);
                }
                catch (Exception ex) { a.LogStart("settings theme error: " + ex.Message); }
            };

            chkShowDisabled.Click += delegate
            {
                try
                {
                    a.SetSetting("showDisabled", chkShowDisabled.Checked);
                    a.SaveSettings();
                    try { if (a.Clean != null) a.Clean.RebuildList(); }
                    catch { }
                }
                catch (Exception ex) { a.LogStart("settings showDisabled error: " + ex.Message); }
            };

            chkIncludeStore.Click += delegate
            {
                try
                {
                    a.SetSetting("includeStore", chkIncludeStore.Checked);
                    a.SaveSettings();
                    try { if (a.Apps != null) a.Apps.ReloadList(); }
                    catch { }
                }
                catch (Exception ex) { a.LogStart("settings includeStore error: " + ex.Message); }
            };
        }

        // ---------------------------------------------------------------- logic

        public void OnShow()
        {
            Sync();
            a.UpdateHeaderInfo();
        }

        public void Sync()
        {
            string t = a.SettingStr("theme");
            int idx = 0;
            if (string.Equals(t, "light", StringComparison.OrdinalIgnoreCase)) idx = 1;
            else if (string.Equals(t, "dark", StringComparison.OrdinalIgnoreCase)) idx = 2;
            if (cmbTheme.SelectedIndex != idx) cmbTheme.SelectedIndex = idx;
            chkShowDisabled.Checked = a.SettingBool("showDisabled");
            chkIncludeStore.Checked = a.SettingBool("includeStore");
            chkAutoUpdate.Checked = a.SettingBool("autoUpdateCheck");
            if (a.IsAdmin) lblAdminState.Text = a.T("settings.adminYes");
            else lblAdminState.Text = a.T("settings.adminNo");
            btnSetElevate.Enabled = !a.IsAdmin;
            txtAbout.Text = string.Format(a.T("settings.about"), a.CleanRules.Count, a.ShaderItems.Count, a.Profiles.Count, a.Here, a.LogPath);
            RefreshSchedState();
            SyncUpdate();
        }

        private void RefreshSchedState()
        {
            if (lblSchedState == null) return;
            if (a.SelfTest)
            {
                lblSchedState.Text = a.T("settings.schedStateNone");
                return;
            }
            lblSchedState.Text = a.T("settings.schedChecking");
            try
            {
                System.Threading.Thread th = new System.Threading.Thread(delegate()
                {
                    SchedInfo info = SchedTask.Query();
                    try
                    {
                        if (a.Form != null && a.Form.IsHandleCreated && !a.Form.IsDisposed)
                        {
                            a.Form.BeginInvoke((MethodInvoker)delegate { ApplySchedState(info); });
                        }
                    }
                    catch { }
                });
                th.IsBackground = true;
                th.Start();
            }
            catch { ApplySchedState(null); }
        }

        private void ApplySchedState(SchedInfo info)
        {
            if (lblSchedState == null) return;
            if (info != null && info.Exists)
                lblSchedState.Text = string.Format(a.T("settings.schedStateOn"), info.NextRun ?? "", info.Status ?? "");
            else
                lblSchedState.Text = a.T("settings.schedStateNone");
        }

        public void SyncUpdate()
        {
            if (lblUpdateStatus == null) return;
            bool busy = a.UpdateBusy;
            btnCheckUpdate.Enabled = !a.UpdateChecking && !busy;
            btnOpenRelease.Enabled = !busy && a.LatestUpdate != null && !string.IsNullOrEmpty(a.LatestUpdate.Url);
            if (btnInstallUpdate != null) btnInstallUpdate.Enabled = !busy && a.UpdateAvailable && a.CanSelfUpdate;
            if (busy)
            {
                string tag = a.LatestUpdate != null ? a.LatestUpdate.Tag : "";
                if (a.UpdateBusyPhase == "extract")
                    lblUpdateStatus.Text = string.Format(a.T("settings.updateExtracting"), a.VersionText, tag);
                else if (a.UpdateBusyPhase == "restart")
                    lblUpdateStatus.Text = string.Format(a.T("settings.updateRestarting"), a.VersionText, tag);
                else
                    lblUpdateStatus.Text = string.Format(a.T("settings.updateDownloading"), a.VersionText, tag, a.UpdatePercent);
            }
            else if (a.UpdateChecking)
            {
                lblUpdateStatus.Text = string.Format(a.T("settings.updateChecking"), a.VersionText);
            }
            else if (!a.UpdateChecked)
            {
                lblUpdateStatus.Text = string.Format(a.T("settings.updateIdle"), a.VersionText);
            }
            else if (!string.IsNullOrEmpty(a.UpdateError))
            {
                string msg = a.UpdateError == "network" ? a.T("settings.updateErrorNetwork") : a.UpdateError;
                lblUpdateStatus.Text = string.Format(a.T("settings.updateError"), msg);
            }
            else if (a.LatestUpdate == null)
            {
                lblUpdateStatus.Text = string.Format(a.T("settings.updateError"), a.T("settings.updateErrorNetwork"));
            }
            else if (a.UpdateAvailable)
            {
                lblUpdateStatus.Text = string.Format(a.T("settings.updateAvailable"), a.LatestUpdate.Tag, a.VersionText);
            }
            else
            {
                lblUpdateStatus.Text = string.Format(a.T("settings.updateLatest"), a.VersionText, a.LatestUpdate.Tag);
            }
        }
    }
}
