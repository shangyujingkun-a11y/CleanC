// CleanC LeftoverDialog.cs -- review and select files/folders/registry keys left after an uninstall.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace CleanC
{
    public class LeftoverDialog : Form
    {
        private readonly App a;
        private readonly ListView lv;
        private readonly List<LeftoverItem> items;
        public readonly List<LeftoverItem> SelectedItems = new List<LeftoverItem>();

        public LeftoverDialog(App app, SoftwareApp software, List<LeftoverItem> leftoverItems)
        {
            a = app;
            items = leftoverItems ?? new List<LeftoverItem>();
            Text = a.T("apps.leftoverTitle");
            Font = a.FontBase;
            BackColor = a.P("panel");
            ForeColor = a.P("fg");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(860, 480);

            double sumMB = 0;
            foreach (LeftoverItem it in items) { if (it.MB > 0) sumMB += it.MB; }

            Label lblTitle = new Label();
            if (software == null) lblTitle.Text = string.Format(a.T("apps.leftoverHeaderBatch"), items.Count, App.FormatSize(sumMB));
            else lblTitle.Text = string.Format(a.T("apps.leftoverHeader"), software.Name ?? "", items.Count, App.FormatSize(sumMB));
            lblTitle.Font = a.FontBold;
            lblTitle.Location = new Point(14, 12);
            lblTitle.Size = new Size(832, 24);
            Controls.Add(lblTitle);

            Label lblHint = new Label();
            lblHint.Text = a.T("apps.leftoverHint");
            lblHint.Tag = "muted";
            lblHint.ForeColor = a.P("muted");
            lblHint.Location = new Point(14, 38);
            lblHint.Size = new Size(832, 36);
            Controls.Add(lblHint);

            lv = new ListView();
            lv.View = View.Details;
            lv.CheckBoxes = true;
            lv.FullRowSelect = true;
            lv.HideSelection = false;
            lv.BorderStyle = BorderStyle.FixedSingle;
            lv.Location = new Point(14, 78);
            lv.Size = new Size(832, 340);
            lv.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            lv.BackColor = a.P("field");
            lv.ForeColor = a.P("fg");
            lv.Columns.Add(a.T("apps.leftoverColKind"), 76);
            ColumnHeader colSize = lv.Columns.Add(a.T("apps.leftoverColSize"), 84);
            colSize.TextAlign = HorizontalAlignment.Right;
            lv.Columns.Add(a.T("apps.leftoverColPath"), 508);
            lv.Columns.Add(a.T("apps.leftoverColNote"), 136);
            foreach (LeftoverItem it in items)
            {
                string kind = a.T("apps.leftoverKind." + (it.Kind ?? "file"));
                ListViewItem row = new ListViewItem(kind);
                row.Tag = it;
                row.Checked = it.Checked;
                row.SubItems.Add(it.MB > 0 ? App.FormatSize(it.MB) : "-");
                row.SubItems.Add(it.Path ?? "");
                string note = "";
                if (!string.IsNullOrEmpty(it.Note))
                {
                    string nk = "apps.leftoverNote." + it.Note;
                    string t = a.T(nk);
                    if (!string.Equals(t, nk, StringComparison.Ordinal)) note = t;
                }
                row.SubItems.Add(note);
                lv.Items.Add(row);
            }
            Controls.Add(lv);

            Button btnDelete = new Button();
            btnDelete.Text = a.T("apps.leftoverDelete");
            btnDelete.Font = a.FontBold;
            btnDelete.Location = new Point(686, 430);
            btnDelete.Size = new Size(160, 34);
            btnDelete.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            btnDelete.FlatStyle = FlatStyle.Flat;
            btnDelete.BackColor = a.P("accent");
            btnDelete.ForeColor = a.P("selFg");
            btnDelete.FlatAppearance.BorderColor = a.P("accent");
            btnDelete.FlatAppearance.MouseOverBackColor = a.P("accentHover");
            btnDelete.Click += delegate
            {
                SelectedItems.Clear();
                foreach (ListViewItem row in lv.Items)
                {
                    if (!row.Checked) continue;
                    LeftoverItem it = row.Tag as LeftoverItem;
                    if (it != null) SelectedItems.Add(it);
                }
                if (SelectedItems.Count == 0)
                {
                    a.ShowMsg(a.T("apps.leftoverNoneSelected"), "info");
                    return;
                }
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(btnDelete);

            // Secondary action: small and muted, parked at the opposite corner so it is
            // hard to hit by accident when aiming for the primary delete button.
            Button btnKeep = new Button();
            btnKeep.Text = a.T("apps.leftoverKeep");
            btnKeep.Location = new Point(14, 436);
            btnKeep.Size = new Size(104, 26);
            btnKeep.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            btnKeep.FlatStyle = FlatStyle.Flat;
            btnKeep.FlatAppearance.BorderSize = 0;
            btnKeep.BackColor = a.P("panel");
            btnKeep.ForeColor = a.P("muted");
            btnKeep.FlatAppearance.BorderColor = a.P("panel");
            btnKeep.FlatAppearance.MouseOverBackColor = a.P("btnHover");
            btnKeep.DialogResult = DialogResult.Cancel;
            Controls.Add(btnKeep);
            CancelButton = btnKeep;
        }
    }
}
