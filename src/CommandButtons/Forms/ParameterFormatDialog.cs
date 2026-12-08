using CommandButtons.AppCode;
using CommandButtons.UI.Guided;
using Microsoft.Xrm.Sdk;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using XrmTools.UI;
using Label = System.Windows.Forms.Label;

namespace CommandButtons.Forms
{
    /// <summary>
    /// Copies the parameter format of an existing JavaScript command of the environment, for a
    /// parameter list of deploy.json whose format isn't known
    /// </summary>
    public class ParameterFormatDialog : Form
    {
        private readonly ListView lv;
        private readonly ToolTip tips = new ToolTip();
        private readonly TextBox txtParameters;
        private readonly Label lblError;

        public ParameterFormatDialog(IEnumerable<Entity> commands, string parameters)
        {
            Text = @"Copy parameter format from a command";
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(Look.Px(960), Look.Px(540));
            MinimumSize = new Size(Look.Px(620), Look.Px(380));
            ShowIcon = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            Font = Look.Body;
            BackColor = Look.Page;
            ForeColor = Look.Ink;

            var top = new VStack
            {
                Dock = DockStyle.Top,
                Inset = new Padding(Look.Px(18), Look.Px(16), Look.Px(18), Look.Px(10)),
                Gap = Look.Px(4),
                BackColor = Look.Page
            };
            top.Controls.Add(Ui.Heading("Copy parameter format from a command"));
            top.Controls.Add(Ui.Muted("Pick a JavaScript command of this environment made in the command designer that passes the parameters you need."));

            lv = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                HideSelection = false,
                MultiSelect = false,
                BorderStyle = BorderStyle.None,
                Font = Look.Body,
                BackColor = Look.Surface,
                ForeColor = Look.Ink
            };
            lv.Columns.Add("Button", Look.Px(180));
            lv.Columns.Add("Table", Look.Px(110));
            lv.Columns.Add("Location", Look.Px(90));
            lv.Columns.Add("Function", Look.Px(200));
            lv.Columns.Add("Stored parameters", Look.Px(330));
            foreach (var c in commands)
            {
                var item = new ListViewItem(c.GetAttributeValue<string>("buttonlabeltext") ?? c.GetAttributeValue<string>("uniquename")) { Tag = c };
                item.SubItems.Add(c.GetAttributeValue<string>("contextvalue") ?? "(all)");
                item.SubItems.Add(CommandPlanner.LocationName(c.GetAttributeValue<OptionSetValue>("location")?.Value ?? -1));
                item.SubItems.Add(c.GetAttributeValue<string>("onclickeventjavascriptfunctionname") ?? string.Empty);
                item.SubItems.Add(c.GetAttributeValue<string>("onclickeventjavascriptparameters") ?? string.Empty);
                lv.Items.Add(item);
            }

            lv.DoubleClick += (s, e) => Accept();

            var listPad = new Panel { Dock = DockStyle.Fill, Padding = new Padding(Look.Px(18), 0, Look.Px(18), Look.Px(10)), BackColor = Look.Page };
            var listFrame = new Panel { Dock = DockStyle.Fill, Padding = new Padding(1), BackColor = Look.Line };
            listFrame.Controls.Add(lv);
            listPad.Controls.Add(listFrame);

            txtParameters = new TextBox
            {
                Dock = DockStyle.Fill,
                Text = parameters ?? string.Empty,
                Font = Look.Body,
                BackColor = Look.Surface,
                ForeColor = Look.Ink
            };
            Native.StyleInput(txtParameters);

            var paramRow = new TableLayoutPanel
            {
                Dock = DockStyle.Bottom,
                AutoSize = true,
                ColumnCount = 2,
                Padding = new Padding(Look.Px(18), Look.Px(4), Look.Px(18), Look.Px(8)),
                BackColor = Look.Page
            };
            paramRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            paramRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            paramRow.Controls.Add(new Label { Text = @"deploy.json parameters:", AutoSize = true, Anchor = AnchorStyles.Left, Font = Look.Body, ForeColor = Look.Ink, Margin = new Padding(0, 6, 10, 0) }, 0, 0);
            paramRow.Controls.Add(txtParameters, 1, 0);

            lblError = new Label
            {
                Dock = DockStyle.Bottom,
                Height = Look.Px(26),
                Padding = new Padding(Look.Px(18), 0, Look.Px(18), 0),
                ForeColor = Theme.Fore(Severity.Warn),
                Font = Look.Strong,
                Visible = false
            };

            var btnOk = Ui.Primary("Use this format", Accept);
            var btnCancel = Ui.Secondary("Cancel");
            btnCancel.DialogResult = DialogResult.Cancel;
            tips.SetToolTip(btnOk, "Store the stored parameters of the picked command for the parameter list typed below");
            tips.SetToolTip(btnCancel, "Close without copying a format");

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
            Controls.Add(paramRow);
            Controls.Add(lblError);
            Controls.Add(bottom);
            CancelButton = btnCancel;
            Native.WatchTheme(this);
        }

        /// <summary>The format chosen, once accepted</summary>
        public ParameterFormat Format { get; private set; }

        /// <summary>Releases the tooltips</summary>
        protected override void Dispose(bool disposing)
        {
            if (disposing) tips.Dispose();
            base.Dispose(disposing);
        }

        private void Accept()
        {
            if (lv.SelectedItems.Count != 1)
            {
                lblError.Text = @"Pick a command in the list first.";
                lblError.Visible = true;
                return;
            }

            var parameters = string.Join(",", txtParameters.Text.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(p => p.Trim().Trim('"')).Where(p => p.Length > 0));
            if (parameters.Length == 0)
            {
                lblError.Text = @"Type the parameter list of deploy.json this format stands for, like PrimaryControl.";
                lblError.Visible = true;
                return;
            }

            var command = (Entity)lv.SelectedItems[0].Tag;
            Format = new ParameterFormat
            {
                Parameters = parameters,
                Json = CommandParameters.Normalize(command.GetAttributeValue<string>("onclickeventjavascriptparameters")),
                Source = command.GetAttributeValue<string>("uniquename")
            };
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
