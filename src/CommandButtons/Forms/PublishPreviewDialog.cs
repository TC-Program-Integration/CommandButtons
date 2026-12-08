using CommandButtons.AppCode;
using CommandButtons.UI.Guided;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace CommandButtons.Forms
{
    /// <summary>Shows what publishing will write, command by command, before anything is written</summary>
    public class PublishPreviewDialog : Form
    {
        private readonly ToolTip tips = new ToolTip();

        public PublishPreviewDialog(IList<CommandPlan> plans, string environmentName, string environmentUrl, TargetApp app, TargetSolution solution)
        {
            Text = @"Publish command buttons";
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(Look.Px(900), Look.Px(600));
            MinimumSize = new Size(Look.Px(560), Look.Px(360));
            ShowIcon = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            Font = Look.Body;
            BackColor = Look.Page;
            ForeColor = Look.Ink;

            var creates = plans.Count(p => p.State == CommandState.Missing);
            var updates = plans.Count(p => p.State == CommandState.Different);
            var top = new VStack
            {
                Dock = DockStyle.Top,
                Inset = new Padding(Look.Px(20), Look.Px(16), Look.Px(20), Look.Px(10)),
                Gap = Look.Px(4),
                BackColor = Look.Page
            };
            top.Controls.Add(Ui.Heading($"Write {plans.Count} button(s) to {environmentName}"));
            top.Controls.Add(Ui.Muted($"{environmentUrl} · app {app} · {creates} created in solution {solution?.UniqueName}, {updates} updated. Nothing is deleted."));

            Details = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Font = Look.Mono,
                BorderStyle = BorderStyle.None,
                BackColor = Look.Surface,
                ForeColor = Look.Ink,
                Text = Describe(plans)
            };

            var bodyPad = new Panel { Dock = DockStyle.Fill, Padding = new Padding(Look.Px(20), 0, Look.Px(20), Look.Px(12)), BackColor = Look.Page };
            var bodyFrame = new Panel { Dock = DockStyle.Fill, Padding = new Padding(1), BackColor = Look.Line };
            var bodyInner = new Panel { Dock = DockStyle.Fill, Padding = new Padding(Look.Px(10)), BackColor = Look.Surface };
            bodyInner.Controls.Add(Details);
            bodyFrame.Controls.Add(bodyInner);
            bodyPad.Controls.Add(bodyFrame);

            BtnPublish = Ui.Primary($"Publish {plans.Count} button(s)", () =>
            {
                DialogResult = DialogResult.OK;
                Close();
            });
            tips.SetToolTip(BtnPublish, "Write these buttons to the environment, then publish the app");

            var btnCancel = Ui.Secondary("Cancel");
            btnCancel.DialogResult = DialogResult.Cancel;
            tips.SetToolTip(btnCancel, "Write nothing and close");

            var bottom = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = Look.Px(68),
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(Look.Px(20), Look.Px(12), Look.Px(12), 0),
                BackColor = Look.Surface
            };
            bottom.Paint += (s, e) =>
            {
                using (var pen = new Pen(Look.Line))
                {
                    e.Graphics.DrawLine(pen, 0, 0, bottom.Width, 0);
                }
            };
            btnCancel.Margin = BtnPublish.Margin = new Padding(Look.Px(8), 0, 0, 0);
            bottom.Controls.Add(btnCancel);
            bottom.Controls.Add(BtnPublish);

            Controls.Add(bodyPad);
            Controls.Add(top);
            Controls.Add(bottom);
            CancelButton = btnCancel;
            Shown += (s, e) =>
            {
                Details.SelectionStart = 0;
                Details.SelectionLength = 0;
                BtnPublish.Focus();
            };
            Native.WatchTheme(this);
        }

        /// <summary>Releases the tooltips</summary>
        protected override void Dispose(bool disposing)
        {
            if (disposing) tips.Dispose();
            base.Dispose(disposing);
        }

        /// <summary>Exposed for the tests</summary>
        public Button BtnPublish { get; }

        /// <summary>Exposed for the tests</summary>
        public TextBox Details { get; }

        /// <summary>
        /// The text of the preview: Create with every field, or Update with old -> new for each field
        /// </summary>
        public static string Describe(IEnumerable<CommandPlan> plans)
        {
            var text = new StringBuilder();
            foreach (var plan in plans)
            {
                if (plan.State == CommandState.Missing)
                {
                    text.AppendLine($"CREATE  {plan.Command.Label}  ({plan.Command.UniqueName})");
                    foreach (var f in plan.Fields) text.AppendLine($"        {f.Label}: {f.Display}");
                }
                else
                {
                    text.AppendLine($"UPDATE  {plan.Command.Label}  ({plan.Command.UniqueName})");
                    foreach (var c in plan.Changes) text.AppendLine($"        {c}");
                }

                if (!string.IsNullOrEmpty(plan.Reason)) text.AppendLine($"        Note: {plan.Reason}");
                text.AppendLine();
            }

            return text.ToString();
        }
    }
}
