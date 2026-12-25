// CleanC PreviewDialog.cs -- read-only list of the files a clean rule would remove right now (detail preview).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace CleanC
{
    public class PreviewDialog : Form
    {
        private readonly App a;
        private readonly Rule rule;
        private readonly int minAgeDays;
        private readonly ListView lv;
        private readonly Label lblMeta;
        private const int MaxRows = 500;

        private static string FmtBytes(long bytes)
        {
            if (bytes >= 1073741824L) return (bytes / 1073741824.0).ToString("N2") + " GB";
            if (bytes >= 1048576L) return (bytes / 1048576.0).ToString("N1") + " MB";
            if (bytes >= 1024L) return (bytes / 1024.0).ToString("N0") + " KB";
            return bytes + " B";
        }

        public PreviewDialog(App app, Rule rule, int minAgeDays)
        {
            a = app;
            this.rule = rule;
            this.minAgeDays = minAgeDays;
            Text = string.Format(a.T("clean.previewTitle"), rule.Desc ?? rule.Id ?? "");
            Font = a.FontBase;
            BackColor = a.P("panel");
            ForeColor = a.P("fg");
            FormBorderStyle = FormBorderStyle.Sizable;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = true;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(800, 480);
            MinimumSize = new Size(560, 320);

            Label lblTitle = new Label();
            lblTitle.Text = Text;
            lblTitle.Font = a.FontBold;
            lblTitle.Location = new Point(14, 12);
            lblTitle.Size = new Size(772, 24);
            lblTitle.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            lblTitle.AutoEllipsis = true;
            Controls.Add(lblTitle);

            lblMeta = new Label();
            lblMeta.Text = a.T("clean.previewLoading");
            lblMeta.Tag = "muted";
            lblMeta.ForeColor = a.P("muted");
            lblMeta.Location = new Point(14, 38);
            lblMeta.Size = new Size(772, 36);
            lblMeta.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(lblMeta);

            lv = new ListView();
            lv.View = View.Details;
            lv.FullRowSelect = true;
            lv.HideSelection = false;
            lv.BorderStyle = BorderStyle.FixedSingle;
            lv.Location = new Point(14, 80);
            lv.Size = new Size(772, 336);
            lv.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            lv.BackColor = a.P("field");
            lv.ForeColor = a.P("fg");
            ColumnHeader colSize = lv.Columns.Add(a.T("clean.previewColSize"), 92);
            colSize.TextAlign = HorizontalAlignment.Right;
            lv.Columns.Add(a.T("clean.previewColModified"), 130);
            lv.Columns.Add(a.T("clean.previewColPath"), 530);
            Controls.Add(lv);

            Button btnClose = new Button();
            btnClose.Text = a.T("clean.previewClose");
            btnClose.Location = new Point(680, 426);
            btnClose.Size = new Size(106, 32);
            btnClose.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            btnClose.FlatStyle = FlatStyle.Flat;
            btnClose.BackColor = a.P("btn");
            btnClose.ForeColor = a.P("fg");
            btnClose.FlatAppearance.BorderColor = a.P("border");
            btnClose.FlatAppearance.MouseOverBackColor = a.P("btnHover");
            btnClose.DialogResult = DialogResult.Cancel;
            Controls.Add(btnClose);
            CancelButton = btnClose;

            Shown += delegate
            {
                Thread th = new Thread(delegate()
                {
                    List<PreviewEntry> entries = null;
                    int count = 0;
                    double bytes = 0;
                    string err = null;
                    try { entries = Engine.PreviewRule(rule, minAgeDays, MaxRows, out count, out bytes); }
                    catch (Exception ex) { err = ex.Message; }
                    try
                    {
                        if (IsHandleCreated && !IsDisposed)
                        {
                            BeginInvoke((MethodInvoker)delegate
                            {
                                if (IsDisposed) return;
                                Fill(entries, count, bytes, err);
                            });
                        }
                    }
                    catch { }
                });
                th.IsBackground = true;
                th.Start();
            };
        }

        private void Fill(List<PreviewEntry> entries, int count, double totalBytes, string err)
        {
            try
            {
                if (err != null)
                {
                    lblMeta.Text = string.Format(a.T("clean.previewError"), err);
                    return;
                }
                if (count <= 0 || entries == null)
                {
                    lblMeta.Text = a.T("clean.previewEmpty");
                    return;
                }
                string header;
                if (minAgeDays > 0)
                    header = string.Format(a.T("clean.previewHeaderAge"), count, App.FormatSize(totalBytes / 1048576.0), minAgeDays);
                else
                    header = string.Format(a.T("clean.previewHeader"), count, App.FormatSize(totalBytes / 1048576.0));
                if (entries.Count < count)
                    header = header + "  " + string.Format(a.T("clean.previewTruncated"), entries.Count);
                lblMeta.Text = header;

                lv.BeginUpdate();
                try
                {
                    lv.Items.Clear();
                    foreach (PreviewEntry e in entries)
                    {
                        ListViewItem row = new ListViewItem(FmtBytes(e.Bytes));
                        row.SubItems.Add(e.Modified.ToString("yyyy-MM-dd HH:mm"));
                        row.SubItems.Add(e.Path ?? "");
                        lv.Items.Add(row);
                    }
                }
                finally { lv.EndUpdate(); }
            }
            catch (Exception ex)
            {
                try { lblMeta.Text = string.Format(a.T("clean.previewError"), ex.Message); } catch { }
            }
        }
    }
}
