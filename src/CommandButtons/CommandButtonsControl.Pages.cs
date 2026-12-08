using CommandButtons.AppCode;
using CommandButtons.Forms;
using CommandButtons.UI.Guided;
using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using XrmTools.UI;
using Label = System.Windows.Forms.Label;

namespace CommandButtons
{
    public partial class CommandButtonsControl
    {
        // Step 0
        private PageHost pageRepo;
        private TextBox txtRepoFolder;
        private WrapLabel lblRepoInfo;
        private Callout repoCallout;

        // Step 1
        private PageHost pageTarget;
        private ActionRow rowTargetApp;
        private ActionRow rowTargetSolution;
        private WrapLabel lblTargetSummary;
        private Callout targetEnvCallout;
        private VStack targetEnvQuestionCard;
        private WrapLabel lblTargetEnvQuestion;

        // Step 2
        private Centered pageReview;
        private WrapLabel reviewHeadline;
        private WrapLabel reviewSubline;
        private StatTile tileCreate;
        private StatTile tileUpdate;
        private StatTile tileBlocked;
        private StatTile tileAll;
        private Callout reviewCallout;

        // List / ViewStrip / SideBySide controls
        private ToolStrip viewStrip;
        private ToolbarBuilder viewBar;
        private ToolStripTextBox filterBox;
        private ToolStripButton clearFilter;
        private ToolStripComboBox groupBox;
        private ToolStripButton upToDateToggle;
        private ToolStripLabel countLabel;
        private System.Windows.Forms.Timer filterTimer;
        private ContextMenuStrip listMenu;
        private ToolStripMenuItem compareItem;
        private ListView lv;
        private SplitContainer split;
        private Panel paneBody;
        private Label lblSummary;
        private Label lblNote;
        private Label lblPlain;
        private Label capLeft;
        private Label capRight;
        private RichTextBox sideLeft;
        private RichTextBox sideRight;
        private TableLayoutPanel sideTable;
        private FlatButton btnCompareWindow;
        private FlatButton btnCopyFormats;
        private FlatButton btnReloadReview;

        // Step 3
        private PageHost pagePublish;
        private VStack pubPreCard;
        private WrapLabel lblPubSummary;
        private TextBox txtPubPreview;
        private VStack pubDoneCard;
        private WrapLabel lblPubDoneHeadline;
        private Callout pubDoneCallout;
        private ActionRow pubDetailsRow;

        private void BuildRepoPage()
        {
            pageRepo = new PageHost();
            var col = pageRepo.Column;
            col.Controls.Add(Ui.Title("Command Buttons"));
            col.Controls.Add(Ui.Muted("Create or update the modern command bar buttons of your features from dist/deploy.json, then publish the model-driven app."));

            var repoCard = new VStack
            {
                Card = true,
                Gap = Look.Px(10),
                Inset = new Padding(Look.Px(18)),
                BackColor = Look.Surface
            };
            repoCard.Controls.Add(Ui.Heading("Repository folder"));
            repoCard.Controls.Add(Ui.Muted("Pick the folder of your repository holding dist/deploy.json (the build writes it). Remembered automatically."));

            var pickerRow = new Panel { Height = Look.Px(38), BackColor = Look.Surface };
            var btnBrowse = Ui.Secondary("Choose repo folder...", ChooseRepoFolder);
            txtRepoFolder = new TextBox
            {
                Font = Look.Body,
                BackColor = Look.Surface,
                ForeColor = Look.Ink,
                Text = settings.RepoFolder ?? string.Empty
            };
            Native.StyleInput(txtRepoFolder);
            Cue.Set(txtRepoFolder, "Select or paste your repository folder...");
            txtRepoFolder.Leave += (s, e) => ApplyTypedRepoFolder();
            pickerRow.Controls.Add(txtRepoFolder);
            pickerRow.Controls.Add(btnBrowse);
            pickerRow.Layout += (s, e) =>
            {
                btnBrowse.Location = new Point(pickerRow.Width - btnBrowse.Width, (pickerRow.Height - btnBrowse.Height) / 2);
                txtRepoFolder.SetBounds(0, (pickerRow.Height - txtRepoFolder.Height) / 2, Math.Max(Look.Px(120), btnBrowse.Left - Look.Px(10)), txtRepoFolder.Height);
            };
            tips.SetToolTip(txtRepoFolder, "Repository folder containing dist/deploy.json");
            tips.SetToolTip(btnBrowse, "Browse for the folder holding dist/deploy.json");
            repoCard.Controls.Add(pickerRow);

            lblRepoInfo = Ui.Muted(string.Empty);
            repoCard.Controls.Add(lblRepoInfo);
            col.Controls.Add(repoCard);

            repoCallout = new Callout { Visible = false };
            col.Controls.Add(repoCallout);

            col.Controls.Add(Ui.Muted("The tool never deletes command buttons and only writes to development or test environments."));
            RegisterPage(StepRepo, pageRepo);
        }

        private void BuildTargetPage()
        {
            pageTarget = new PageHost();
            var col = pageTarget.Column;
            col.Controls.Add(Ui.Title("Target app, solution, and check"));
            col.Controls.Add(Ui.Muted("Choose the model-driven app your buttons appear on and the unmanaged solution for new buttons. Both are remembered per environment."));

            var targetCard = new VStack
            {
                Card = true,
                Gap = Look.Px(6),
                Inset = new Padding(Look.Px(18)),
                BackColor = Look.Surface
            };
            rowTargetApp = new ActionRow("Model-driven app", "No app picked yet", "Choose app...", () => ExecuteMethod(ChooseApp));
            rowTargetSolution = new ActionRow("Unmanaged solution", "No solution picked yet", "Choose solution...", () => ExecuteMethod(ChooseSolution))
            {
                Divider = false
            };
            lblTargetSummary = Ui.Muted(string.Empty);
            targetCard.Controls.Add(rowTargetApp);
            targetCard.Controls.Add(rowTargetSolution);
            targetCard.Controls.Add(lblTargetSummary);
            col.Controls.Add(targetCard);

            targetEnvCallout = new Callout();
            col.Controls.Add(targetEnvCallout);

            targetEnvQuestionCard = new VStack
            {
                Card = true,
                Gap = Look.Px(10),
                Inset = new Padding(Look.Px(18)),
                BackColor = Look.Surface,
                Visible = false
            };
            targetEnvQuestionCard.Controls.Add(Ui.Heading("Confirm environment type"));
            lblTargetEnvQuestion = Ui.Text(string.Empty);
            targetEnvQuestionCard.Controls.Add(lblTargetEnvQuestion);
            var btnDevTest = Ui.Secondary("Development or test", () => RecordEnvironmentAnswer(true));
            var btnProd = Ui.Secondary("Production (block writes)", () => RecordEnvironmentAnswer(false));
            targetEnvQuestionCard.Controls.Add(Ui.Buttons(btnDevTest, btnProd));
            col.Controls.Add(targetEnvQuestionCard);

            RegisterPage(StepTarget, pageTarget);
        }

        private void BuildReviewPage()
        {
            var reviewBody = new Panel { BackColor = Look.Page };

            var reviewTop = new VStack
            {
                Dock = DockStyle.Top,
                Gap = Look.Px(10),
                Inset = new Padding(0, 0, 0, Look.Px(10)),
                BackColor = Look.Page
            };

            reviewHeadline = Ui.Title(string.Empty);
            reviewSubline = Ui.Muted(string.Empty);
            reviewTop.Controls.Add(reviewHeadline);
            reviewTop.Controls.Add(reviewSubline);

            tileCreate = new StatTile();
            tileUpdate = new StatTile();
            tileBlocked = new StatTile();
            tileAll = new StatTile();
            tileCreate.Click += (s, e) => ToggleTileBucket(TileBucket.Create);
            tileUpdate.Click += (s, e) => ToggleTileBucket(TileBucket.Update);
            tileBlocked.Click += (s, e) => ToggleTileBucket(TileBucket.Problems);
            tileAll.Click += (s, e) => ToggleTileBucket(TileBucket.All);
            tips.SetToolTip(tileCreate, "Filter to commands to create (Missing)");
            tips.SetToolTip(tileUpdate, "Filter to commands to update (Different)");
            tips.SetToolTip(tileBlocked, "Filter to blocked or invalid commands");
            tips.SetToolTip(tileAll, "Show all commands matching view filters");

            var tiles = new TileRow();
            tiles.Controls.AddRange(new Control[] { tileCreate, tileUpdate, tileBlocked, tileAll });
            reviewTop.Controls.Add(tiles);

            reviewCallout = new Callout { Visible = false };
            reviewCallout.ActionClick += (s, e) => ExecuteMethod(ChooseSolution);
            reviewTop.Controls.Add(reviewCallout);

            lv = new ListView
            {
                Name = "list",
                Dock = DockStyle.Fill,
                View = View.Details,
                CheckBoxes = true,
                FullRowSelect = true,
                HideSelection = false,
                MultiSelect = false,
                BorderStyle = BorderStyle.None,
                ShowItemToolTips = true,
                BackColor = Look.Surface,
                ForeColor = Look.Ink,
                Font = Look.Body
            };
            ListViewHelpers.FitColumns(lv,
                new ColumnSpec("Button", 150, 3),
                new ColumnSpec("Unique name", 170, 3),
                new ColumnSpec("Table", 90, 1),
                new ColumnSpec("Location", 70, 1),
                new ColumnSpec("Function", 150, 2),
                new ColumnSpec("State", 170, 2),
                new ColumnSpec("Feature", 100, 1));
            ListViewHelpers.EnableDoubleBuffer(lv);
            ListViewHelpers.EnableSorting(lv, SortValue);
            lv.ColumnClick += (s, e) => sortClicked = true;
            lv.ItemCheck += OnItemCheck;
            lv.ItemChecked += (s, e) =>
            {
                if (filling) return;
                var plan = (CommandPlan)e.Item.Tag;
                if (e.Item.Checked && (!plan.CanPublish || plans.Count == 0))
                {
                    filling = true;
                    e.Item.Checked = false;
                    filling = false;
                }

                SetTicked(plan, e.Item.Checked);
                RefreshReviewPage();
                UpdateGuidance();
                UpdateFooter();
                RefreshStepper();
            };
            lv.SelectedIndexChanged += (s, e) => ShowDetails();
            lv.DoubleClick += (s, e) => OpenComparison();

            viewStrip = new ToolStrip
            {
                Name = "viewStrip",
                Dock = DockStyle.Top,
                GripStyle = ToolStripGripStyle.Hidden,
                BackColor = Look.Page
            };
            viewBar = new ToolbarBuilder(viewStrip);
            filterBox = viewBar.Add(new ToolStripTextBox
            {
                Name = "filter",
                AutoSize = false,
                Width = 220,
                ToolTipText = "Filter the rows by name, table, function, feature or state (Ctrl+F)"
            });
            clearFilter = viewBar.Button("x", "Clear the filter text (Esc)", ClearFilter);
            clearFilter.Name = "clearFilter";
            clearFilter.Visible = false;
            viewBar.Add(new ToolStripLabel("Group by:") { Name = "groupLabel", ToolTipText = "Group the rows under headings: None, Table, Feature or State" });
            groupBox = viewBar.Add(new ToolStripComboBox
            {
                Name = "groupBy",
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 110,
                ToolTipText = "Group the rows under headings by table, feature or state"
            });
            groupBox.Items.AddRange(new object[] { "None", "Table", "Feature", "State" });
            groupBox.SelectedIndex = (int)settings.GroupBy;
            groupBox.SelectedIndexChanged += (s, e) => SaveView();
            upToDateToggle = viewBar.Toggle("Show up-to-date", "Show the commands that are already up to date. Turn it off to hide them.", settings.ShowUpToDate, on => SaveView());
            upToDateToggle.Name = "showUpToDate";
            countLabel = viewBar.Add(new ToolStripLabel { Name = "count", Visible = false, ToolTipText = "Show how many rows are shown out of all rows" });

            filterTimer = new System.Windows.Forms.Timer { Interval = 250 };
            filterTimer.Tick += (s, e) =>
            {
                filterTimer.Stop();
                Fill();
            };
            filterBox.TextChanged += (s, e) =>
            {
                clearFilter.Visible = filterBox.Text.Length > 0;
                filterTimer.Stop();
                filterTimer.Start();
            };
            filterBox.TextBox.KeyDown += (s, e) =>
            {
                if (e.KeyCode != Keys.Escape) return;
                e.Handled = true;
                e.SuppressKeyPress = true;
                ClearFilter();
            };
            filterBox.TextBox.HandleCreated += (s, e) => SetFilterCue();

            compareItem = new ToolStripMenuItem("Open comparison in a window")
            {
                Enabled = false,
                ToolTipText = "Open the app and deploy.json sides of the selected command side by side in a comparison window"
            };
            compareItem.Click += (s, e) => OpenComparison();
            var copyFormat = new ToolStripMenuItem("Copy parameter format from a command...")
            {
                ToolTipText = "Copy the parameter format of a JavaScript command of this environment, for a parameter list that isn't known yet. The copied format is kept in Settings."
            };
            copyFormat.Click += (s, e) => ExecuteMethod(CopyParameterFormat);
            listMenu = new ContextMenuStrip { ShowItemToolTips = true, Font = Look.Body };
            listMenu.Items.Add(compareItem);
            listMenu.Items.Add(copyFormat);
            lv.ContextMenuStrip = listMenu;

            lblSummary = new Label { Name = "summary", Dock = DockStyle.Top, AutoSize = true, Font = Look.Bold, ForeColor = Look.Ink, Padding = new Padding(0, 0, 0, Look.Px(4)) };
            lblNote = new Label { Name = "note", Tag = "muted", Dock = DockStyle.Top, AutoSize = true, Font = Look.Body, ForeColor = Look.Muted, Text = "No differences.", Visible = false, Padding = new Padding(0, 0, 0, Look.Px(4)) };
            lblPlain = new Label { Name = "plain", Dock = DockStyle.Fill, Font = Look.Body, ForeColor = Look.Ink, Visible = false };
            capLeft = new Label { Text = "In the app now", Font = Look.Bold, ForeColor = Look.Ink, Dock = DockStyle.Fill };
            capRight = new Label { Text = "In deploy.json", Font = Look.Bold, ForeColor = Look.Ink, Dock = DockStyle.Fill };
            sideLeft = NewSideBox("appSide");
            sideRight = NewSideBox("deploySide");
            sideLeft.VScroll += (s, e) => QueueSync(sideLeft, sideRight);
            sideRight.VScroll += (s, e) => QueueSync(sideRight, sideLeft);
            sideLeft.MouseWheel += (s, e) => QueueSync(sideLeft, sideRight);
            sideRight.MouseWheel += (s, e) => QueueSync(sideRight, sideLeft);

            sideTable = new TableLayoutPanel { Name = "sides", Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Margin = Padding.Empty, Visible = false, BackColor = Look.Surface };
            sideTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            sideTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            sideTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            sideTable.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            sideTable.Controls.Add(capLeft, 0, 0);
            sideTable.Controls.Add(capRight, 1, 0);
            sideTable.Controls.Add(sideLeft, 0, 1);
            sideTable.Controls.Add(sideRight, 1, 1);

            paneBody = new Panel { Dock = DockStyle.Fill, BackColor = Look.Surface };
            paneBody.Controls.Add(sideTable);
            paneBody.Controls.Add(lblPlain);
            paneBody.Controls.Add(lblNote);
            paneBody.Controls.Add(lblSummary);

            split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, BackColor = Look.Line };
            var splitSized = false;
            split.SizeChanged += (s, e) =>
            {
                var minValid = split.Panel1MinSize + split.Panel2MinSize + Look.Px(80);
                if (!splitSized && split.Visible && split.Height > minValid)
                {
                    split.SplitterDistance = Math.Max(split.Panel1MinSize, Math.Min(split.Height - split.Panel2MinSize, split.Height - Look.Px(190)));
                    splitSized = true;
                }
            };
            split.Panel1.BackColor = Look.Surface;
            split.Panel1.Controls.Add(lv);
            split.Panel1.Controls.Add(viewStrip);
            split.Panel2.BackColor = Look.Surface;
            split.Panel2.Padding = new Padding(Look.Px(10), Look.Px(8), Look.Px(8), Look.Px(6));
            split.Panel2.Controls.Add(paneBody);

            var splitFrame = new Panel { Dock = DockStyle.Fill, BackColor = Look.Line, Padding = new Padding(1) };
            splitFrame.Controls.Add(split);

            var reviewBottom = new Panel { Dock = DockStyle.Bottom, Height = Look.Px(44), BackColor = Look.Page };
            btnCompareWindow = Ui.Secondary("Compare window...", OpenComparison);
            btnCopyFormats = Ui.Quiet("Copy parameter format...", () => ExecuteMethod(CopyParameterFormat));
            btnReloadReview = Ui.Secondary("Reload", () => ExecuteMethod(Reload));
            tips.SetToolTip(btnCompareWindow, "Compare the selected button in a dedicated window");
            tips.SetToolTip(btnCopyFormats, "Copy a parameter format from an existing command");
            tips.SetToolTip(btnReloadReview, "Reload commands from repo and environment (F5)");
            reviewBottom.Controls.AddRange(new Control[] { btnCopyFormats, btnCompareWindow, btnReloadReview });
            reviewBottom.Layout += (s, e) =>
            {
                var midY = reviewBottom.Height / 2;
                btnReloadReview.Location = new Point(reviewBottom.Width - btnReloadReview.Width, midY - btnReloadReview.Height / 2);
                btnCompareWindow.Location = new Point(btnReloadReview.Left - Look.Px(8) - btnCompareWindow.Width, midY - btnCompareWindow.Height / 2);
                btnCopyFormats.Location = new Point(0, midY - btnCopyFormats.Height / 2);
            };

            reviewBody.Controls.Add(splitFrame);
            reviewBody.Controls.Add(reviewTop);
            reviewBody.Controls.Add(reviewBottom);
            foreach (var c in new Control[] { splitFrame, reviewTop, reviewBottom })
            {
                reviewBody.Controls.SetChildIndex(c, reviewBody.Controls.Count - 1);
            }

            pageReview = new Centered(reviewBody, Look.Px(1100));
            RegisterPage(StepReview, pageReview);
        }

        private void BuildPublishPage()
        {
            pagePublish = new PageHost();
            var col = pagePublish.Column;

            pubPreCard = new VStack
            {
                Card = true,
                Gap = Look.Px(10),
                Inset = new Padding(Look.Px(18)),
                BackColor = Look.Surface
            };
            pubPreCard.Controls.Add(Ui.Title("Confirm and publish"));
            lblPubSummary = Ui.Text(string.Empty);
            pubPreCard.Controls.Add(lblPubSummary);
            txtPubPreview = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Font = Look.Mono,
                BackColor = Look.Page,
                ForeColor = Look.Ink,
                BorderStyle = BorderStyle.FixedSingle,
                Height = Look.Px(220)
            };
            pubPreCard.Controls.Add(txtPubPreview);
            pubPreCard.Controls.Add(Ui.Muted("Safety: before writing, the environment is checked again. Commands changed since your check are skipped, and nothing is ever deleted."));
            col.Controls.Add(pubPreCard);

            pubDoneCard = new VStack
            {
                Card = true,
                Gap = Look.Px(10),
                Inset = new Padding(Look.Px(18)),
                BackColor = Look.Surface,
                Visible = false
            };
            lblPubDoneHeadline = Ui.Title(string.Empty);
            pubDoneCard.Controls.Add(lblPubDoneHeadline);
            pubDoneCallout = new Callout();
            pubDoneCard.Controls.Add(pubDoneCallout);
            pubDetailsRow = new ActionRow("Detailed publish log", "See the outcome for every button.", "View log...", ShowPublishResultsDialog)
            {
                Divider = false
            };
            pubDoneCard.Controls.Add(pubDetailsRow);
            pubDoneCard.Controls.Add(Ui.Muted("Next step: reload the model-driven app in your browser (Ctrl+F5) to see the updated buttons."));
            col.Controls.Add(pubDoneCard);

            RegisterPage(StepPublish, pagePublish);
        }

        private void RefreshRepoPage()
        {
            if (txtRepoFolder != null && (txtRepoFolder.Text ?? string.Empty) != (settings.RepoFolder ?? string.Empty))
            {
                txtRepoFolder.Text = settings.RepoFolder ?? string.Empty;
            }

            if (string.IsNullOrEmpty(settings.RepoFolder))
            {
                lblRepoInfo.Text = "No repository folder picked yet.";
                repoCallout.Visible = false;
            }
            else if (manifestError != null)
            {
                lblRepoInfo.Text = "Repository: " + settings.RepoFolder;
                repoCallout.Tone = Severity.Danger;
                repoCallout.Text = $"dist/deploy.json couldn't be read: {manifestError}";
                repoCallout.Visible = true;
            }
            else if (manifest == null || manifest.Commands.Count == 0)
            {
                lblRepoInfo.Text = "Repository: " + settings.RepoFolder;
                repoCallout.Tone = Severity.Warn;
                repoCallout.Text = $"{DeployManifest.RelativePath} lists no commands. Build the repo first.";
                repoCallout.Visible = true;
            }
            else
            {
                lblRepoInfo.Text = $"Repository: {settings.RepoFolder} · {manifest.Commands.Count} command(s) in {DeployManifest.RelativePath}";
                repoCallout.Visible = false;
            }

            pageRepo.Fit();
        }

        private void RefreshTargetPage()
        {
            rowTargetApp.Description = app == null ? "No app picked yet (required)" : $"Selected: {app.Name}";
            rowTargetSolution.Description = solution == null ? "No solution picked yet (needed for creating buttons)" : $"Selected: {solution.Name} ({solution.UniqueName})";
            lblTargetSummary.Text = manifest == null
                ? "Pick a repository folder first."
                : $"{manifest.Commands.Count} command(s) loaded from {DeployManifest.RelativePath}.";

            targetEnvQuestionCard.Visible = false;
            if (ConnectionDetail == null)
            {
                targetEnvCallout.Tone = Severity.Info;
                targetEnvCallout.Text = "Not connected to Dataverse yet. Connect at the top of XrmToolBox first.";
            }
            else
            {
                var known = EnvironmentGuard.KnownType(settings, ConnectionDetail.WebApplicationUrl, ConnectionDetail.EnvironmentText);
                if (known == true)
                {
                    targetEnvCallout.Tone = Severity.Good;
                    targetEnvCallout.Text = $"{ConnectedName} is confirmed as development or test.";
                }
                else if (known == false)
                {
                    targetEnvCallout.Tone = Severity.Danger;
                    targetEnvCallout.Text = EnvironmentGuard.ProductionRefusal(ConnectedName);
                }
                else
                {
                    targetEnvCallout.Tone = Severity.Warn;
                    targetEnvCallout.Text = $"Confirm whether {ConnectedName} is development/test or production before publishing.";
                    lblTargetEnvQuestion.Text = $"Is {ConnectedName} a development or test environment?";
                    targetEnvQuestionCard.Visible = true;
                }
            }

            pageTarget.Fit();
        }

        private void RefreshReviewPage()
        {
            var creates = plans.Count(p => p.State == CommandState.Missing);
            var updates = plans.Count(p => p.State == CommandState.Different);
            var problems = plans.Count(p => !p.CanPublish && p.State != CommandState.UpToDate);

            if (plans.Count == 0 && manifest != null)
            {
                reviewHeadline.Text = $"{manifest.Commands.Count} command(s) in deploy.json";
                reviewSubline.Text = app == null
                    ? "Pick a model-driven app on Target & check to compare with Dataverse."
                    : $"App: {app.Name} · reload to compare.";
            }
            else if (creates + updates == 0 && plans.Count > 0)
            {
                reviewHeadline.Text = "All command buttons are up to date";
                reviewSubline.Text = $"Repo: {settings.RepoFolder} · App: {app?.Name} · Solution: {solution?.Name ?? "none"}";
            }
            else
            {
                reviewHeadline.Text = $"{creates + updates} button(s) to create or update ({Selected.Count} ticked)";
                reviewSubline.Text = $"Repo: {settings.RepoFolder} · App: {app?.Name} · Solution: {solution?.Name ?? "none picked"}";
            }

            tileCreate.Set(creates, "To create", Severity.Good);
            tileUpdate.Set(updates, "To update", Severity.Info);
            tileBlocked.Set(problems, "Blocked / issues", Severity.Danger);
            tileAll.Set(plans.Count > 0 ? plans.Count : (manifest?.Commands.Count ?? 0), "All buttons", Severity.Info);

            tileCreate.Selected = tileFilter == TileBucket.Create;
            tileUpdate.Selected = tileFilter == TileBucket.Update;
            tileBlocked.Selected = tileFilter == TileBucket.Problems;
            tileAll.Selected = tileFilter == TileBucket.All;

            var hidden = HiddenTickedCount();
            if (ConnectedName != null && EnvironmentGuard.KnownType(settings, ConnectionDetail.WebApplicationUrl, ConnectionDetail.EnvironmentText) == false)
            {
                reviewCallout.Tone = Severity.Danger;
                reviewCallout.Text = EnvironmentGuard.ProductionRefusal(ConnectedName);
                reviewCallout.ActionText = string.Empty;
                reviewCallout.Visible = true;
            }
            else if (Selected.Count > 0 && solution == null)
            {
                reviewCallout.Tone = Severity.Warn;
                reviewCallout.Text = $"{Selected.Count} button(s) ticked, but no unmanaged solution is selected yet.";
                reviewCallout.ActionText = "Choose solution...";
                reviewCallout.Visible = true;
            }
            else if (hidden > 0)
            {
                reviewCallout.Tone = Severity.Info;
                reviewCallout.Text = $"{hidden} ticked {(hidden == 1 ? "row is" : "rows are")} hidden by the current filter and will still be published.";
                reviewCallout.ActionText = string.Empty;
                reviewCallout.Visible = true;
            }
            else
            {
                reviewCallout.Visible = false;
            }
        }

        private void RefreshPublishPage()
        {
            pubPreCard.Visible = !publishDone;
            pubDoneCard.Visible = publishDone;

            if (!publishDone)
            {
                var selected = Selected;
                var creates = selected.Count(p => p.State == CommandState.Missing);
                var updates = selected.Count(p => p.State == CommandState.Different);
                lblPubSummary.Text =
                    $"Environment: {ConnectedName ?? "not connected"}{Environment.NewLine}"
                    + $"Model-driven app: {app?.Name ?? "none"}{Environment.NewLine}"
                    + $"Solution: {(solution == null ? "none" : $"{solution.Name} ({solution.UniqueName})")}{Environment.NewLine}"
                    + $"Changes: {creates} create(s), {updates} update(s).";
                txtPubPreview.Text = PublishPreviewDialog.Describe(selected);
            }
            else if (lastSummary != null)
            {
                var written = lastSummary.Results.Count(r => r.Written);
                lblPubDoneHeadline.Text = written == lastSummary.Results.Count && lastSummary.AppPublished
                    ? $"{written} button(s) written and {app?.Name} published"
                    : $"{written} of {lastSummary.Results.Count} button(s) written";
                pubDoneCallout.Tone = written < lastSummary.Results.Count || lastSummary.PublishError != null ? Severity.Warn : Severity.Good;
                pubDoneCallout.Text = lastSummary.AppPublished
                    ? $"{written} of {lastSummary.Results.Count} button(s) written and {app?.Name} published."
                    : lastSummary.PublishError != null
                        ? $"{written} of {lastSummary.Results.Count} written, but publishing failed: {lastSummary.PublishError}"
                        : $"{written} of {lastSummary.Results.Count} button(s) written.";
                pubDetailsRow.Description = $"{lastSummary.Results.Count} result(s) recorded";
            }

            pagePublish.Fit();
        }

        private void RecordEnvironmentAnswer(bool isDevOrTest)
        {
            if (ConnectionDetail?.WebApplicationUrl == null) return;
            settings.SetEnvironmentType(ConnectionDetail.WebApplicationUrl, ConnectedName ?? "this environment", isDevOrTest);
            settings.Save();
            UpdateEnvironmentChip();
            RefreshCurrentPage();
        }

        private void ToggleTileBucket(TileBucket bucket)
        {
            tileFilter = tileFilter == bucket && bucket != TileBucket.All ? TileBucket.All : bucket;
            Fill();
            RefreshReviewPage();
        }

        private void ApplyTypedRepoFolder()
        {
            var typed = (txtRepoFolder.Text ?? string.Empty).Trim();
            var normalized = string.IsNullOrEmpty(typed) ? null : DeployManifest.RepoFolderOf(typed);
            if (string.Equals(normalized ?? string.Empty, settings.RepoFolder ?? string.Empty, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            settings.RepoFolder = normalized;
            settings.Save();
            LoadManifest();
            Fill();
            RefreshCurrentPage();
        }
    }
}
