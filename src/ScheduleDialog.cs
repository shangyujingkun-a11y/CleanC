// CleanC ScheduleDialog.cs -- configure the unattended cleanup task (CleanC.exe -AutoClean) via Task Scheduler.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace CleanC
{
    public class ScheduleDialog : Form
    {
        private readonly App a;
        private static readonly int[] AgeOptions = new int[] { 0, 1, 3, 7, 14, 30, 60, 90 };

        private ComboBox cmbFreq;
        private DateTimePicker dtTime;
        private ComboBox cmbScope;
        private ComboBox cmbAge;
        private Label lblCmd;
        private Label lblStatus;
        private Button btnCreate;
        private Button btnDelete;
        private Button btnRun;
        private Button btnClose;
        private bool loading = true;

        public ScheduleDialog(App app)
        {
            a = app;
            Text = a.T("sched.title");
            Font = a.FontBase;
            BackColor = a.P("panel");
            ForeColor = a.P("fg");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(580, 372);

            Label lblTitle = new Label();
            lblTitle.Text = a.T("sched.title");
            lblTitle.Font = a.FontBold;
            lblTitle.Location = new Point(16, 14);
            lblTitle.Size = new Size(540, 24);
            Controls.Add(lblTitle);

            Label lblHint = new Label();
            lblHint.Text = a.T("sched.hint");
            lblHint.Tag = "muted";
            lblHint.ForeColor = a.P("muted");
            lblHint.Location = new Point(16, 42);
            lblHint.Size = new Size(548, 54);
            Controls.Add(lblHint);

            Label lblFreq = new Label();
            lblFreq.Text = a.T("sched.freqLabel");
            lblFreq.Tag = "muted";
            lblFreq.ForeColor = a.P("muted");
            lblFreq.Location = new Point(16, 108);
            lblFreq.Size = new Size(64, 20);
            Controls.Add(lblFreq);

            cmbFreq = new ComboBox();
            cmbFreq.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbFreq.Location = new Point(86, 104);
            cmbFreq.Size = new Size(150, 24);
            cmbFreq.Items.Add(a.T("sched.freqDaily"));
            cmbFreq.Items.Add(a.T("sched.freqMon"));
            cmbFreq.Items.Add(a.T("sched.freqTue"));
            cmbFreq.Items.Add(a.T("sched.freqWed"));
            cmbFreq.Items.Add(a.T("sched.freqThu"));
            cmbFreq.Items.Add(a.T("sched.freqFri"));
            cmbFreq.Items.Add(a.T("sched.freqSat"));
            cmbFreq.Items.Add(a.T("sched.freqSun"));
            Controls.Add(cmbFreq);
            a.AddComboTheme(cmbFreq);

            Label lblTime = new Label();
            lblTime.Text = a.T("sched.timeLabel");
            lblTime.Tag = "muted";
            lblTime.ForeColor = a.P("muted");
            lblTime.Location = new Point(258, 108);
            lblTime.Size = new Size(50, 20);
            Controls.Add(lblTime);

            dtTime = new DateTimePicker();
            dtTime.Format = DateTimePickerFormat.Custom;
            dtTime.CustomFormat = "HH:mm";
            dtTime.ShowUpDown = true;
            dtTime.Location = new Point(316, 104);
            dtTime.Size = new Size(90, 24);
            Controls.Add(dtTime);

            Label lblScope = new Label();
            lblScope.Text = a.T("sched.scopeLabel");
            lblScope.Tag = "muted";
            lblScope.ForeColor = a.P("muted");
            lblScope.Location = new Point(16, 148);
            lblScope.Size = new Size(64, 20);
            Controls.Add(lblScope);

            cmbScope = new ComboBox();
            cmbScope.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbScope.Location = new Point(86, 144);
            cmbScope.Size = new Size(250, 24);
            cmbScope.Items.Add(a.T("sched.scope1"));
            cmbScope.Items.Add(a.T("sched.scope2"));
            cmbScope.Items.Add(a.T("sched.scope3"));
            Controls.Add(cmbScope);
            a.AddComboTheme(cmbScope);

            Label lblAge = new Label();
            lblAge.Text = a.T("sched.ageLabel");
            lblAge.Tag = "muted";
            lblAge.ForeColor = a.P("muted");
            lblAge.Location = new Point(16, 188);
            lblAge.Size = new Size(64, 20);
            Controls.Add(lblAge);

            cmbAge = new ComboBox();
            cmbAge.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbAge.Location = new Point(86, 184);
            cmbAge.Size = new Size(150, 24);
            cmbAge.Items.Add(a.T("sched.ageAll"));
            for (int i = 1; i < AgeOptions.Length; i++) cmbAge.Items.Add(string.Format(a.T("sched.ageOption"), AgeOptions[i]));
            Controls.Add(cmbAge);
            a.AddComboTheme(cmbAge);

            Label lblCmdCap = new Label();
            lblCmdCap.Text = a.T("sched.cmdLabel");
            lblCmdCap.Tag = "muted";
            lblCmdCap.ForeColor = a.P("muted");
            lblCmdCap.Location = new Point(16, 228);
            lblCmdCap.Size = new Size(70, 20);
            Controls.Add(lblCmdCap);

            lblCmd = new Label();
            lblCmd.Text = "";
            lblCmd.Location = new Point(90, 228);
            lblCmd.Size = new Size(474, 20);
            lblCmd.AutoEllipsis = true;
            Controls.Add(lblCmd);

            lblStatus = new Label();
            lblStatus.Text = a.T("sched.statusNone");
            lblStatus.Location = new Point(16, 264);
            lblStatus.Size = new Size(548, 22);
            lblStatus.AutoEllipsis = true;
            Controls.Add(lblStatus);

            btnCreate = MakeButton(a.T("sched.btnCreate"), new Point(16, 320), new Size(132, 32), true);
            btnCreate.Click += delegate
            {
                try { CreateTask(); }
                catch (Exception ex) { Msg(string.Format(a.T("sched.createFailed"), ex.Message), MessageBoxIcon.Error); }
            };
            Controls.Add(btnCreate);

            btnDelete = MakeButton(a.T("sched.btnDelete"), new Point(156, 320), new Size(112, 32), false);
            btnDelete.Click += delegate
            {
                try { DeleteTask(); }
                catch (Exception ex) { Msg(string.Format(a.T("sched.deleteFailed"), ex.Message), MessageBoxIcon.Error); }
            };
            Controls.Add(btnDelete);

            btnRun = MakeButton(a.T("sched.btnRun"), new Point(276, 320), new Size(132, 32), false);
            btnRun.Click += delegate
            {
                try { RunTask(); }
                catch (Exception ex) { Msg(string.Format(a.T("sched.runFailed"), ex.Message), MessageBoxIcon.Error); }
            };
            Controls.Add(btnRun);

            btnClose = MakeButton(a.T("sched.btnClose"), new Point(458, 320), new Size(106, 32), false);
            btnClose.DialogResult = DialogResult.Cancel;
            Controls.Add(btnClose);
            CancelButton = btnClose;

            LoadOptions();
            cmbFreq.SelectedIndexChanged += delegate { OnOptionChanged(); };
            cmbScope.SelectedIndexChanged += delegate { OnOptionChanged(); };
            cmbAge.SelectedIndexChanged += delegate { OnOptionChanged(); };
            dtTime.ValueChanged += delegate { OnOptionChanged(); };
            loading = false;
            UpdateCmdPreview();
            RefreshStatus();
        }

        private Button MakeButton(string text, Point loc, Size size, bool accent)
        {
            Button b = new Button();
            b.Text = text;
            b.Location = loc;
            b.Size = size;
            b.FlatStyle = FlatStyle.Flat;
            if (accent)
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
            return b;
        }

        private void Msg(string text, MessageBoxIcon icon)
        {
            MessageBox.Show(this, text, Text, MessageBoxButtons.OK, icon);
        }

        private static string FirstLine(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string t = s.Trim();
            int i = t.IndexOf('\n');
            if (i >= 0) t = t.Substring(0, i).Trim();
            return t;
        }

        // ---------------------------------------------------------------- options

        private void LoadOptions()
        {
            int freq = a.SettingInt("schedFreq", 0);
            if (freq < 0 || freq > 7) freq = 0;
            cmbFreq.SelectedIndex = freq;
            int tier = a.SettingInt("schedTier", 1);
            if (tier < 1 || tier > 3) tier = 1;
            cmbScope.SelectedIndex = tier - 1;
            int age = a.SettingInt("schedAgeDays", 0);
            int ageIdx = 0;
            for (int i = 0; i < AgeOptions.Length; i++) { if (AgeOptions[i] == age) { ageIdx = i; break; } }
            cmbAge.SelectedIndex = ageIdx;
            int hh = 12, mm = 30;
            string ts = a.SettingStr("schedTime");
            string[] parts = ts.Split(':');
            int v;
            if (parts.Length == 2 && int.TryParse(parts[0].Trim(), out v) && v >= 0 && v <= 23) hh = v;
            if (parts.Length == 2 && int.TryParse(parts[1].Trim(), out v) && v >= 0 && v <= 59) mm = v;
            dtTime.Value = DateTime.Today.AddHours(hh).AddMinutes(mm);
        }

        private int Tier()
        {
            return cmbScope.SelectedIndex + 1;
        }

        private int AgeDays()
        {
            int idx = cmbAge.SelectedIndex;
            if (idx < 0 || idx >= AgeOptions.Length) return 0;
            return AgeOptions[idx];
        }

        private void OnOptionChanged()
        {
            if (loading) return;
            try
            {
                a.SetSetting("schedFreq", cmbFreq.SelectedIndex);
                a.SetSetting("schedTier", Tier());
                a.SetSetting("schedAgeDays", AgeDays());
                a.SetSetting("schedTime", dtTime.Value.ToString("HH:mm"));
                a.SaveSettings();
            }
            catch (Exception ex) { a.LogStart("sched option error: " + ex.Message); }
            UpdateCmdPreview();
        }

        private void UpdateCmdPreview()
        {
            try
            {
                string exe = "";
                try { exe = Process.GetCurrentProcess().MainModule.FileName; } catch { }
                if (string.IsNullOrEmpty(exe)) exe = Path.Combine(a.Here, "CleanC.exe");
                lblCmd.Text = Path.GetFileName(exe) + " " + SchedTask.BuildArgs(Tier(), AgeDays());
            }
            catch { }
        }

        // ---------------------------------------------------------------- status / actions

        private void ApplyStatus(SchedInfo info)
        {
            if (info != null && info.Exists)
            {
                lblStatus.Text = string.Format(a.T("sched.statusOn"), info.NextRun ?? "", info.Status ?? "");
                btnDelete.Enabled = true;
                btnRun.Enabled = true;
            }
            else
            {
                lblStatus.Text = a.T("sched.statusNone");
                btnDelete.Enabled = false;
                btnRun.Enabled = false;
            }
        }

        private void RefreshStatus()
        {
            try { ApplyStatus(SchedTask.Query()); }
            catch { ApplyStatus(null); }
        }

        private static int FreqDow(int freqIdx)
        {
            // 0 = daily (unused), 1 = Monday .. 6 = Saturday, 7 = Sunday
            if (freqIdx == 7) return 0;
            return freqIdx;
        }

        private void CreateTask()
        {
            string exe = "";
            try { exe = Process.GetCurrentProcess().MainModule.FileName; } catch { }
            if (string.IsNullOrEmpty(exe)) exe = Path.Combine(a.Here, "CleanC.exe");
            bool weekly = cmbFreq.SelectedIndex > 0;
            int dow = FreqDow(cmbFreq.SelectedIndex);
            DateTime t = dtTime.Value;
            string args = SchedTask.BuildArgs(Tier(), AgeDays());
            string outText;
            bool ok = SchedTask.Create(exe, args, weekly, dow, t.Hour, t.Minute, out outText);
            RefreshStatus();
            if (ok) Msg(string.Format(a.T("sched.created"), lblStatus.Text), MessageBoxIcon.Information);
            else Msg(string.Format(a.T("sched.createFailed"), FirstLine(outText)), MessageBoxIcon.Error);
        }

        private void DeleteTask()
        {
            SchedInfo info = SchedTask.Query();
            if (info == null || !info.Exists)
            {
                ApplyStatus(null);
                Msg(a.T("sched.noTask"), MessageBoxIcon.Information);
                return;
            }
            DialogResult r = MessageBox.Show(this, a.T("sched.confirmDelete"), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (r != DialogResult.Yes) return;
            string outText;
            bool ok = SchedTask.Delete(out outText);
            RefreshStatus();
            if (ok) Msg(a.T("sched.deleted"), MessageBoxIcon.Information);
            else Msg(string.Format(a.T("sched.deleteFailed"), FirstLine(outText)), MessageBoxIcon.Error);
        }

        private void RunTask()
        {
            SchedInfo info = SchedTask.Query();
            if (info == null || !info.Exists)
            {
                ApplyStatus(null);
                Msg(a.T("sched.noTask"), MessageBoxIcon.Information);
                return;
            }
            string outText;
            bool ok = SchedTask.RunNow(out outText);
            if (ok) Msg(a.T("sched.runStarted"), MessageBoxIcon.Information);
            else Msg(string.Format(a.T("sched.runFailed"), FirstLine(outText)), MessageBoxIcon.Error);
        }
    }
}
