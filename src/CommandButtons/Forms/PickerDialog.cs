using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using CommandButtons.UI.Guided;

namespace CommandButtons.Forms
{
    /// <summary>Picks one item of a list, with a search box: an app or a solution</summary>
    public class PickerDialog : Form
    {
        private readonly List<object> items;
        private readonly ListBox lb;
        private readonly ToolTip tips = new ToolTip();
        private readonly TextBox txtFilter;

        public PickerDialog(string title, string okText, IEnumerable<object> items, Func<object, bool> isSelected = null)
        {
            this.items = items.ToList();

            Text = title;
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(Look.Px(580), Look.Px(500));
            MinimumSize = new Size(Look.Px(400), Look.Px(320));
            ShowIcon = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            Font = Look.Body;
            BackColor = Look.Page;
            ForeColor = Look.Ink;

            var top = new VStack
            {
                Dock = DockStyle.Top,
                Inset = new Padding(Look.Px(18), Look.Px(16), Look.Px(18), Look.Px(8)),
                Gap = Look.Px(6),
                BackColor = Look.Page
            };
            top.Controls.Add(Ui.Heading(title));

            txtFilter = new TextBox
            {
                Height = Look.Px(30),
                Font = Look.Body,
                BackColor = Look.Surface,
                ForeColor = Look.Ink
            };
            Native.StyleInput(txtFilter);
            Cue.Set(txtFilter, "Search...");
            var txtFilterUpdate = new XrmTools.UI.DebouncedAction(this, Fill);
            txtFilter.TextChanged += (s, e) => txtFilterUpdate.Schedule(txtFilter.Text.Length == 0);
            top.Controls.Add(txtFilter);

            lb = new ListBox
            {
                Dock = DockStyle.Fill,
                IntegralHeight = false,
                BorderStyle = BorderStyle.None,
                Font = Look.Body,
                BackColor = Look.Surface,
                ForeColor = Look.Ink
            };
            lb.DoubleClick += (s, e) => Accept();

            var listPad = new Panel { Dock = DockStyle.Fill, Padding = new Padding(Look.Px(18), 0, Look.Px(18), Look.Px(12)), BackColor = Look.Page };
            var listFrame = new Panel { Dock = DockStyle.Fill, Padding = new Padding(1), BackColor = Look.Line };
            listFrame.Controls.Add(lb);
            listPad.Controls.Add(listFrame);

            var btnOk = Ui.Primary(okText, Accept);
            var btnCancel = Ui.Secondary("Cancel");
            btnCancel.DialogResult = DialogResult.Cancel;
            tips.SetToolTip(btnOk, "Use the item picked in the list");
            tips.SetToolTip(btnCancel, "Close without changing the choice");

            var bottom = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = Look.Px(68),
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(Look.Px(18), Look.Px(12), Look.Px(10), 0),
                BackColor = Look.Surface
            };
            bottom.Paint += (s, e) =>
            {
                using (var pen = new Pen(Look.Line))
                {
                    e.Graphics.DrawLine(pen, 0, 0, bottom.Width, 0);
                }
            };
            btnCancel.Margin = btnOk.Margin = new Padding(Look.Px(8), 0, 0, 0);
            bottom.Controls.Add(btnCancel);
            bottom.Controls.Add(btnOk);

            Controls.Add(listPad);
            Controls.Add(top);
            Controls.Add(bottom);
            AcceptButton = btnOk;
            CancelButton = btnCancel;

            Fill();
            var selected = isSelected == null ? null : this.items.FirstOrDefault(isSelected);
            if (selected != null) lb.SelectedItem = selected;
            Native.WatchTheme(this);
        }

        public object SelectedItem => lb.SelectedItem;

        /// <summary>Releases the tooltips</summary>
        protected override void Dispose(bool disposing)
        {
            if (disposing) tips.Dispose();
            base.Dispose(disposing);
        }

        private void Accept()
        {
            if (SelectedItem == null) return;
            DialogResult = DialogResult.OK;
            Close();
        }

        private void Fill()
        {
            var filter = txtFilter.Text.Trim();
            lb.BeginUpdate();
            lb.Items.Clear();
            foreach (var item in items.Where(i => filter.Length == 0 || i.ToString().IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0))
            {
                lb.Items.Add(item);
            }

            lb.EndUpdate();
            if (lb.Items.Count > 0 && lb.SelectedIndex < 0) lb.SelectedIndex = 0;
        }
    }
}
