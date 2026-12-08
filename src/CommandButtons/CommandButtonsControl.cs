using CommandButtons.AppCode;
using CommandButtons.UI.Guided;
using McTools.Xrm.Connection;
using Microsoft.Xrm.Sdk;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using XrmToolBox.Extensibility;

namespace CommandButtons
{
    /// <summary>
    /// Main screen: the commands of dist/deploy.json, their state in the app, and the guided 4-step publish flow
    /// </summary>
    public partial class CommandButtonsControl : PluginControlBase
    {
        private const int StepRepo = 0;
        private const int StepTarget = 1;
        private const int StepReview = 2;
        private const int StepPublish = 3;
        private const int StateColumn = 5;
        private const string FilterCue = "Filter: name, table, function, feature…";

        private readonly HashSet<CommandPlan> shown = new HashSet<CommandPlan>();
        private readonly HashSet<string> tickedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly ToolTip tips = new ToolTip { AutoPopDelay = 12000, InitialDelay = 450 };

        private Settings settings = Settings.Load();
        private TargetApp app;
        private TargetSolution solution;
        private DeployManifest manifest;
        private string manifestError;
        private List<CommandPlan> plans = new List<CommandPlan>();
        private List<SideRow> sideRows = new List<SideRow>();
        private bool filling;
        private bool sortClicked;
        private bool ticksSeeded;
        private bool busy;
        private int step;
        private TileBucket tileFilter = TileBucket.All;
        private string guidanceText = string.Empty;

        private bool publishDone;
        private PublishSummary lastSummary;

        private enum TileBucket
        {
            All,
            Create,
            Update,
            Problems
        }

        public CommandButtonsControl()
        {
            BackColor = Look.Page;
            ForeColor = Look.Ink;
            Font = Look.Body;
            MinimumSize = new Size(Look.Px(760), Look.Px(480));

            BuildShell();
            BuildRepoPage();
            BuildTargetPage();
            BuildReviewPage();
            BuildPublishPage();
            BuildMoreMenu();

            ArrangeDocking();
            GoTo(StepRepo);
            Native.WatchTheme(this, RefreshAfterThemeChange);

            Load += (s, e) =>
            {
                LoadManifest();
                UpdateEnvironmentChip();
                Fill();
                RefreshCurrentPage();
                ArrangeDocking();
            };
        }

        private void RefreshAfterThemeChange()
        {
            Native.StyleMenu(moreMenu);
            Native.StyleMenu(listMenu);
            Native.StyleMenu(viewStrip);
            RecolorList();
            ShowDetails();
            lv?.Invalidate();
            if (pages != null && step >= 0 && step < pages.Length && pages[step] is PageHost currentHost)
            {
                currentHost.Fit();
            }

            Invalidate(true);
        }

        /// <summary>The commands and their states, for the tests</summary>
        internal IReadOnlyList<CommandPlan> Plans => plans;

        /// <summary>The list, for the tests</summary>
        internal ListView List => lv;

        /// <summary>The view strip above the list, for the tests</summary>
        internal ToolStrip ViewStrip => viewStrip;

        /// <summary>Text of the bottom pane as one text (summary, notes, differences), for the tests</summary>
        internal string DetailsText => SelectedPlan == null ? string.Empty : DescribePlan(SelectedPlan);

        /// <summary>The summary line of the bottom pane, for the tests</summary>
        internal string SummaryText => lblSummary.Text;

        /// <summary>The app's side of the side-by-side pane, for the tests</summary>
        internal string SideLeftText => sideLeft.Text;

        /// <summary>deploy.json's side of the side-by-side pane, for the tests</summary>
        internal string SideRightText => sideRight.Text;

        /// <summary>True while the side-by-side pane is shown (false for problems and when nothing is selected), for the tests</summary>
        internal bool SideBySideShown => sideTable.Visible;

        /// <summary>The problem text shown plainly instead of a comparison, for the tests</summary>
        internal string PlainDetailsText => lblPlain.Visible ? lblPlain.Text : string.Empty;

        /// <summary>True when the "No differences" note is shown, for the tests</summary>
        internal bool NoDifferencesShown => lblNote.Visible;

        /// <summary>Number of rows of the pane with a changed line on either side, for the tests</summary>
        internal int HighlightedRows => sideRows.Count(r => r.AppChanged || r.DeployChanged);

        /// <summary>True when the comparison window can be opened for the selected command, for the tests</summary>
        internal bool CompareEnabled => compareItem.Enabled;

        /// <summary>True when the filter text box has the keyboard focus, for the tests</summary>
        internal bool FilterFocused => filterBox.TextBox.Focused;

        /// <summary>The count label text, empty when it is hidden, for the tests</summary>
        internal string CountText => countLabel.Visible ? countLabel.Text : string.Empty;

        /// <summary>True while the start/setup screen is shown instead of the list, for the tests</summary>
        internal bool StartPageShown => step == StepRepo && (manifest == null || manifest.Commands.Count == 0);

        /// <summary>The next-step guidance text, for the tests</summary>
        internal string GuidanceText => guidanceText;

        /// <summary>Ticked commands that publishing will write, including the ones hidden by the filter or the toggle</summary>
        internal List<CommandPlan> Selected => plans.Where(p => p.CanPublish && tickedNames.Contains(NameOf(p))).ToList();

        /// <summary>Name of the connected environment, or null when not connected</summary>
        private string ConnectedName => ConnectionDetail == null
            ? null
            : ConnectionDetail.ConnectionName ?? ConnectionDetail.OrganizationFriendlyName ?? "this environment";

        /// <summary>The grouping chosen in the view strip</summary>
        private ListGrouping CurrentGrouping => (ListGrouping)Math.Max(0, groupBox.SelectedIndex);

        /// <summary>The selected row, or null when none or more than one is selected</summary>
        private CommandPlan SelectedPlan => lv.SelectedItems.Count == 1 ? (CommandPlan)lv.SelectedItems[0].Tag : null;

        /// <summary>
        /// A new connection: the app and solution picked last on this environment, and the states again
        /// </summary>
        public override void UpdateConnection(IOrganizationService newService, ConnectionDetail detail, string actionName, object parameter)
        {
            base.UpdateConnection(newService, detail, actionName, parameter);

            var choice = settings.GetChoice(detail?.WebApplicationUrl);
            app = choice?.ToApp();
            solution = choice?.ToSolution();
            plans = new List<CommandPlan>();
            tickedNames.Clear();
            ticksSeeded = false;
            publishDone = false;
            lastSummary = null;
            tileFilter = TileBucket.All;
            UpdateEnvironmentChip();
            Fill();

            if (newService != null && app != null && manifest != null)
            {
                Reload();
            }
            else if (manifest != null && manifest.Commands.Count > 0)
            {
                GoTo(StepTarget);
            }
            else
            {
                GoTo(StepRepo);
            }
        }

        /// <summary>
        /// Reads deploy.json and the environment from a fake service, for the tests
        /// </summary>
        internal void LoadForTests(IOrganizationService service, string repoFolder, TargetApp testApp, TargetSolution testSolution)
        {
            settings = new Settings { RepoFolder = repoFolder };
            app = testApp;
            solution = testSolution;
            tickedNames.Clear();
            ticksSeeded = false;
            publishDone = false;
            lastSummary = null;
            tileFilter = TileBucket.All;
            LoadManifest();
            if (manifest != null && app != null)
            {
                plans = CommandPlanner.Plan(manifest, new CommandService(service).ReadFacts(manifest, app, settings.ParameterFormats));
            }
            else
            {
                plans = new List<CommandPlan>();
            }

            if (txtRepoFolder != null)
            {
                txtRepoFolder.Text = settings.RepoFolder ?? string.Empty;
            }

            UpdateEnvironmentChip();
            Fill();
            if (manifest != null && manifest.Commands.Count > 0)
            {
                GoTo(StepReview);
            }
            else
            {
                GoTo(StepRepo);
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.F) && filterBox != null && filterBox.TextBox.CanFocus)
            {
                filterBox.TextBox.Focus();
                filterBox.TextBox.SelectAll();
                return true;
            }

            if (keyData == Keys.F5 && !busy && manifest != null && app != null && Service != null)
            {
                ExecuteMethod(Reload);
                return true;
            }

            if (keyData == Keys.F1)
            {
                ShowHelp();
                return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        private static string NameOf(CommandPlan plan) => plan.Command.UniqueName ?? string.Empty;

        private void SeedTicks()
        {
            if (!ticksSeeded)
            {
                foreach (var plan in plans.Where(p => p.CanPublish))
                {
                    tickedNames.Add(NameOf(plan));
                }

                ticksSeeded = true;
            }

            var publishable = new HashSet<string>(plans.Where(p => p.CanPublish).Select(NameOf), StringComparer.OrdinalIgnoreCase);
            tickedNames.RemoveWhere(name => !publishable.Contains(name));
        }

        private void SetTicked(CommandPlan plan, bool ticked)
        {
            if (ticked && plan.CanPublish && plans.Count > 0)
            {
                tickedNames.Add(NameOf(plan));
            }
            else
            {
                tickedNames.Remove(NameOf(plan));
            }
        }

        private void LoadManifest()
        {
            manifest = null;
            manifestError = null;
            if (string.IsNullOrEmpty(settings.RepoFolder)) return;

            try
            {
                var repoFolder = DeployManifest.RepoFolderOf(settings.RepoFolder);
                if (repoFolder != settings.RepoFolder)
                {
                    settings.RepoFolder = repoFolder;
                    settings.Save();
                }

                manifest = DeployManifest.Load(settings.RepoFolder);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is InvalidDataException)
            {
                manifestError = error.Message;
            }
        }
    }
}
