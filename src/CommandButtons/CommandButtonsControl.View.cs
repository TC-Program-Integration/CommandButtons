using CommandButtons.AppCode;
using CommandButtons.Forms;
using CommandButtons.UI.Guided;
using Microsoft.Xrm.Sdk;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using XrmToolBox.Extensibility;
using XrmTools.UI;

namespace CommandButtons
{
    public partial class CommandButtonsControl
    {
        private void ChooseApp()
        {
            SetBusy(true, "Reading model-driven apps...");
            WorkAsync(new WorkAsyncInfo
            {
                Message = "Reading the apps...",
                Work = (w, e) => e.Result = new CommandService(Service).GetApps(),
                PostWorkCallBack = e =>
                {
                    SetBusy(false);
                    if (e.Error != null)
                    {
                        ShowError("reading the apps", e.Error);
                        return;
                    }

                    using (var picker = new PickerDialog("Model-driven app", "Use this app", ((List<TargetApp>)e.Result).Cast<object>(), o => ((TargetApp)o).Id == app?.Id))
                    {
                        if (picker.ShowDialog(this) != DialogResult.OK) return;
                        app = (TargetApp)picker.SelectedItem;
                    }

                    SaveChoice();
                    RefreshCurrentPage();
                    Reload();
                }
            });
        }

        private void ChooseRepoFolder()
        {
            using (var dialog = new FolderBrowserDialog
            {
                Description = @"Folder of your repo that holds dist/deploy.json (the build writes it)",
                SelectedPath = settings.RepoFolder ?? string.Empty
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                settings.RepoFolder = DeployManifest.RepoFolderOf(dialog.SelectedPath);
                settings.Save();
            }

            LoadManifest();
            RefreshCurrentPage();
            if (manifest != null && app != null && Service != null)
            {
                ExecuteMethod(Reload);
            }
        }

        private void ChooseSolution()
        {
            SetBusy(true, "Reading unmanaged solutions...");
            WorkAsync(new WorkAsyncInfo
            {
                Message = "Reading the solutions...",
                Work = (w, e) => e.Result = new CommandService(Service).GetSolutions(),
                PostWorkCallBack = e =>
                {
                    SetBusy(false);
                    if (e.Error != null)
                    {
                        ShowError("reading the solutions", e.Error);
                        return;
                    }

                    using (var picker = new PickerDialog("Solution for new buttons", "Use this solution", ((List<TargetSolution>)e.Result).Cast<object>(), o => ((TargetSolution)o).Id == solution?.Id))
                    {
                        if (picker.ShowDialog(this) != DialogResult.OK) return;
                        solution = (TargetSolution)picker.SelectedItem;
                    }

                    SaveChoice();
                    RefreshCurrentPage();
                }
            });
        }

        private bool ConfirmEnvironment()
        {
            var detail = ConnectionDetail;
            var url = detail?.WebApplicationUrl;
            var allowed = EnvironmentGuard.IsAllowed(settings, url, detail?.ConnectionName ?? detail?.OrganizationFriendlyName, detail?.EnvironmentText,
                (name, address) =>
                {
                    var answer = EnvironmentPrompt.Ask(this, name, address, "Publish selected",
                        "Command buttons are written directly only to development and test environments. Production gets them through solutions.");
                    return answer == XrmTools.UI.EnvironmentAnswer.DevOrTest ? CommandButtons.AppCode.EnvironmentAnswer.DevOrTest
                        : answer == XrmTools.UI.EnvironmentAnswer.Production ? CommandButtons.AppCode.EnvironmentAnswer.Production
                        : CommandButtons.AppCode.EnvironmentAnswer.Cancel;
                },
                why =>
                {
                    if (string.IsNullOrWhiteSpace(url)) EnvironmentPrompt.ShowUnknownAddress(this, detail?.ConnectionName ?? detail?.OrganizationFriendlyName, "Publish selected");
                    else EnvironmentPrompt.ShowRefusal(this, detail?.ConnectionName ?? detail?.OrganizationFriendlyName, why);
                });
            settings.Save();
            UpdateEnvironmentChip();
            RefreshCurrentPage();
            return allowed;
        }

        private void ClearFilter()
        {
            filterBox.Text = string.Empty;
            filterBox.TextBox.Focus();
        }

        private void CopyParameterFormat()
        {
            SetBusy(true, "Reading JavaScript commands...");
            WorkAsync(new WorkAsyncInfo
            {
                Message = "Reading the JavaScript commands...",
                Work = (w, e) => e.Result = new CommandService(Service).GetJavaScriptCommands(),
                PostWorkCallBack = e =>
                {
                    SetBusy(false);
                    if (e.Error != null)
                    {
                        ShowError("reading the JavaScript commands", e.Error);
                        return;
                    }

                    var commands = (List<Entity>)e.Result;
                    if (commands.Count == 0)
                    {
                        ShowNotice(Severity.Info, @"No JavaScript command with parameters in this environment. Make one in the command designer that passes the parameters you need, then try again.");
                        return;
                    }

                    var selected = SelectedPlan?.Command;
                    var key = selected == null ? "PrimaryControl" : CommandParameters.Key(selected.Parameters);
                    using (var dialog = new ParameterFormatDialog(commands, key))
                    {
                        if (dialog.ShowDialog(this) != DialogResult.OK) return;
                        settings.SetParameterFormat(dialog.Format);
                        settings.Save();
                    }

                    Reload();
                }
            });
        }

        private DeployManifest displayedManifest;
        private List<CommandPlan> manifestRows;
        private List<CommandPlan> groupedRows;
        private ListGrouping cachedGrouping;
        private readonly Dictionary<CommandPlan, GroupSlot> groupSlots = new Dictionary<CommandPlan, GroupSlot>();

        private GroupSlot SlotFor(CommandPlan plan, bool compared)
        {
            // Publish results can change a plan's state in place.
            if (cachedGrouping == ListGrouping.State) return PlanView.GroupOf(plan, cachedGrouping, compared);
            if (!groupSlots.TryGetValue(plan, out var slot))
                groupSlots[plan] = slot = PlanView.GroupOf(plan, cachedGrouping, compared);
            return slot;
        }

        private void Fill()
        {
            if (lv == null) return;

            // Force native handle creation while filling=true so WinForms does not raise ItemChecked prematurely
            _ = lv.Handle;
            filling = true;
            var compared = plans.Count > 0;
            if (compared) SeedTicks();

            if (displayedManifest != manifest)
            {
                displayedManifest = manifest;
                manifestRows = manifest?.Commands.Select(c => new CommandPlan
                {
                    Command = c,
                    State = c.Problems.Count > 0 ? CommandState.Invalid : CommandState.UpToDate,
                    Reason = string.Join(" ", c.Problems)
                }).ToList();
            }
            var rows = compared || manifest == null ? plans : manifestRows;
            var selectedName = SelectedPlan?.Command.UniqueName;
            var grouping = CurrentGrouping;
            if (groupedRows != rows || cachedGrouping != grouping)
            {
                groupSlots.Clear();
                groupedRows = rows;
                cachedGrouping = grouping;
            }
            var filter = filterBox.Text;
            var visible = rows.Where(p => ShowRow(p, compared, filter)).ToList();
            shown.Clear();
            foreach (var plan in visible) shown.Add(plan);
            var placed = visible.Select(p => new { Plan = p, Slot = SlotFor(p, compared) }).ToList();

            var groups = new Dictionary<string, ListViewGroup>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var update = new XrmTools.UI.RowUpdate(lv, value => NameOf((CommandPlan)value) ?? string.Empty))
                {
                    lv.ShowGroups = grouping != ListGrouping.None;
                    if (lv.ShowGroups)
                    {
                        var headings = placed
                            .GroupBy(p => p.Slot.Title, StringComparer.OrdinalIgnoreCase)
                            .Select(g => new { Slot = g.First().Slot, Count = g.Count() })
                            .OrderBy(h => h.Slot.Rank)
                            .ThenBy(h => h.Slot.Title, StringComparer.CurrentCultureIgnoreCase);
                        foreach (var heading in headings)
                        {
                            var group = update.Group(heading.Slot.Title, heading.Slot.Title + " (" + heading.Count + ")");
                            groups[heading.Slot.Title] = group;
                        }
                    }

                    foreach (var row in placed)
                    {
                        var plan = row.Plan;
                        var cells = Cells(plan, compared);
                        var item = update.Row(plan, row.Slot == null ? null : groups[row.Slot.Title], cells);
                        item.ForeColor = lv.ForeColor;
                        item.ToolTipText = plan.Reason;
                        item.Checked = plan.CanPublish && compared && tickedNames.Contains(NameOf(plan));

                        switch (plan.State)
                        {
                            case CommandState.Missing:
                                item.ForeColor = Theme.RowDone;
                                break;
                            case CommandState.Different:
                                item.ForeColor = Theme.RowReady;
                                break;
                            case CommandState.UpToDate:
                                break;
                            default:
                                item.ForeColor = Theme.RowConflict;
                                break;
                        }

                        if (!compared && plan.State != CommandState.Invalid) item.ForeColor = Look.Muted;
                    }
                }
            }
            finally { filling = false; }

            if (sortClicked) lv.Sort();
            SelectRow(selectedName);
            var hiddenTicked = Selected.Count(p => !shown.Contains(p));
            countLabel.Text = $"Showing {visible.Count} of {rows.Count}"
                + (hiddenTicked == 0 ? string.Empty : $" · {hiddenTicked} ticked {(hiddenTicked == 1 ? "row is" : "rows are")} hidden by the filter");
            countLabel.Visible = visible.Count < rows.Count || hiddenTicked > 0;

            ShowDetails();
            UpdateGuidance();
            UpdateFooter();
            RefreshStepper();
        }

        private void RecolorList()
        {
            if (lv == null) return;
            var compared = plans.Count > 0;
            foreach (ListViewItem item in lv.Items)
            {
                if (!(item.Tag is CommandPlan plan)) continue;
                if (!compared && plan.State != CommandState.Invalid)
                {
                    item.ForeColor = Look.Muted;
                    continue;
                }

                switch (plan.State)
                {
                    case CommandState.Missing:
                        item.ForeColor = Theme.RowDone;
                        break;
                    case CommandState.Different:
                        item.ForeColor = Theme.RowReady;
                        break;
                    case CommandState.UpToDate:
                        item.ForeColor = Look.Ink;
                        break;
                    default:
                        item.ForeColor = Theme.RowConflict;
                        break;
                }
            }
        }

        private void ForgetEnvironmentAnswers()
        {
            var remembered = settings.EnvironmentTypes.Select(t => t.ToString()).ToList();
            if (!EnvironmentPrompt.ConfirmForget(this, remembered)) return;

            settings.EnvironmentTypes.Clear();
            settings.Save();
            UpdateEnvironmentChip();
            RefreshCurrentPage();
        }

        private void OnItemCheck(object sender, ItemCheckEventArgs e)
        {
            if (filling || e.NewValue != CheckState.Checked) return;
            var plan = (CommandPlan)lv.Items[e.Index].Tag;
            if (!plan.CanPublish || plans.Count == 0) e.NewValue = CheckState.Unchecked;
        }

        private void OpenComparison()
        {
            var plan = SelectedPlan;
            if (plan == null || PlanView.IsProblem(plan)) return;

            List<string> appLines;
            List<string> deployLines;
            PlanView.Sides(plan, plans.Count > 0, out appLines, out deployLines);
            var comparison = new Comparison(
                plan.Command.Label ?? plan.Command.UniqueName,
                "- In the app now   + In deploy.json",
                string.Join(Environment.NewLine, appLines),
                string.Join(Environment.NewLine, deployLines));
            using (var form = new CompareForm(plan.Command.Label ?? plan.Command.UniqueName, new[] { comparison }))
            {
                form.ShowDialog(this);
            }
        }

        private void PublishSelected()
        {
            var selected = Selected;
            if (selected.Count == 0)
            {
                ShowNotice(Severity.Info, plans.Count == 0
                    ? "Pick the repo folder and the app first: the list then shows which buttons are missing or different."
                    : "Tick the buttons to write: only missing and different ones can be published.");
                return;
            }

            if (solution == null)
            {
                ShowNotice(Severity.Warn, "Pick the solution new buttons are added to first.");
                return;
            }

            if (!ConfirmEnvironment()) return;

            var name = ConnectionDetail?.ConnectionName ?? ConnectionDetail?.OrganizationFriendlyName;
            using (var dialog = new PublishPreviewDialog(selected, name, ConnectionDetail?.WebApplicationUrl, app, solution))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
            }

            notice.Dismiss();
            var formats = settings.ParameterFormats.ToList();
            SetBusy(true, $"Publishing {selected.Count} button(s)...");
            WorkAsync(new WorkAsyncInfo
            {
                Message = "Publishing...",
                Work = (w, e) => e.Result = CommandPublisher.Publish(Service, manifest, app, solution, formats, selected, m => w.ReportProgress(0, m)),
                ProgressChanged = e => busyBar.Message = e.UserState as string ?? string.Empty,
                PostWorkCallBack = e =>
                {
                    SetBusy(false);
                    if (e.Error != null)
                    {
                        ShowError("publishing", e.Error);
                        return;
                    }

                    lastSummary = (PublishSummary)e.Result;
                    publishDone = true;
                    GoTo(StepPublish);
                }
            });
        }

        private void ShowPublishResultsDialog()
        {
            if (lastSummary == null) return;
            var text = new StringBuilder();
            foreach (var r in lastSummary.Results.OrderBy(r => r.Written))
            {
                text.AppendLine($"{(r.Written ? "OK     " : "FAILED ")} {r.Plan.Command.Label} ({r.Plan.Command.UniqueName})");
                text.AppendLine($"        {r.Message}");
                text.AppendLine();
            }

            if (lastSummary.AppPublished) text.AppendLine($"{app?.Name} was published. Reload the app in the browser (Ctrl+F5) to see the buttons.");
            else if (lastSummary.PublishError != null) text.AppendLine($"{app?.Name} couldn't be published: {lastSummary.PublishError}\nPublish it from the maker portal.");
            DetailsDialog.Show(this, "Publish results", text.ToString());
        }

        private void Reload()
        {
            LoadManifest();
            plans = new List<CommandPlan>();
            publishDone = false;
            if (manifest == null || app == null || Service == null)
            {
                Fill();
                RefreshCurrentPage();
                return;
            }

            notice.Dismiss();
            var current = manifest;
            var currentApp = app;
            var formats = settings.ParameterFormats.ToList();
            SetBusy(true, $"Reading commands of {app.Name}...");
            WorkAsync(new WorkAsyncInfo
            {
                Message = $"Reading the commands of {app.Name}...",
                Work = (w, e) => e.Result = CommandPlanner.Plan(current, new CommandService(Service).ReadFacts(current, currentApp, formats)),
                PostWorkCallBack = e =>
                {
                    SetBusy(false);
                    if (e.Error != null)
                    {
                        Fill();
                        ShowError("reading the commands", e.Error);
                        return;
                    }

                    plans = (List<CommandPlan>)e.Result;
                    tileFilter = TileBucket.All;
                    Fill();
                    GoTo(StepReview);
                }
            });
        }

        private void SaveChoice()
        {
            if (ConnectionDetail == null) return;
            settings.SetChoice(ConnectionDetail.WebApplicationUrl, app, solution);
            settings.Save();
        }

        private void SaveView()
        {
            settings.GroupBy = CurrentGrouping;
            settings.ShowUpToDate = upToDateToggle.Checked;
            settings.Save();
            Fill();
            RefreshReviewPage();
        }

        private void SelectRow(string uniqueName)
        {
            ListViewItem match = null;
            if (uniqueName != null)
            {
                match = lv.Items.Cast<ListViewItem>().FirstOrDefault(i => string.Equals(((CommandPlan)i.Tag).Command.UniqueName, uniqueName, StringComparison.OrdinalIgnoreCase));
            }

            if (match == null && lv.Items.Count > 0) match = lv.Items[0];
            if (match != null) match.Selected = true;
        }

        private void ShowDetails()
        {
            var plan = SelectedPlan;
            compareItem.Enabled = plan != null && !PlanView.IsProblem(plan);
            if (btnCompareWindow != null)
            {
                btnCompareWindow.Enabled = compareItem.Enabled;
                btnCompareWindow.Apply();
            }

            sideRows = new List<SideRow>();
            lblSummary.Text = string.Empty;
            lblPlain.Text = string.Empty;
            sideLeft.Text = string.Empty;
            sideRight.Text = string.Empty;
            lblNote.Visible = false;
            lblPlain.Visible = false;
            sideTable.Visible = false;
            if (plan == null) return;

            var notes = NoteLines(plan);
            if (PlanView.IsProblem(plan))
            {
                lblSummary.Text = SummaryLine(plan);
                lblPlain.Text = string.Join(Environment.NewLine, notes);
                lblPlain.Visible = true;
                return;
            }

            lblSummary.Text = string.Join(Environment.NewLine, new[] { SummaryLine(plan) }.Concat(notes));
            sideRows = PlanView.SideBySide(plan, plans.Count > 0);
            var appLines = sideRows.Select(r => r.App).ToList();
            var deployLines = sideRows.Select(r => r.Deploy).ToList();
            sideLeft.Text = string.Join(Environment.NewLine, appLines);
            sideRight.Text = string.Join(Environment.NewLine, deployLines);
            PaintLines(sideLeft, appLines, i => sideRows[i].AppChanged, Severity.Danger);
            PaintLines(sideRight, deployLines, i => sideRows[i].DeployChanged, Severity.Good);
            sideTable.Visible = true;
            lblNote.Visible = plans.Count > 0 && plan.State == CommandState.UpToDate;
        }

        private string DescribePlan(CommandPlan plan)
        {
            var c = plan.Command;
            var text = new StringBuilder();
            text.AppendLine(SummaryLine(plan));
            if (!string.IsNullOrEmpty(plan.Reason)) text.AppendLine(plan.Reason);
            foreach (var warning in c.Warnings) text.AppendLine("Warning: " + warning);

            if (plan.Changes.Count > 0)
            {
                text.AppendLine();
                text.AppendLine("Differences (app -> deploy.json):");
                foreach (var change in plan.Changes) text.AppendLine("  " + change);
            }
            else if (plan.Fields.Count > 0)
            {
                text.AppendLine();
                text.AppendLine(plan.State == CommandState.Missing ? "Will be created with:" : "Fields:");
                foreach (var f in plan.Fields) text.AppendLine($"  {f.Label}: {f.Display}");
            }

            return text.ToString();
        }

        private void ShowParameterFormats()
        {
            if (settings.ParameterFormats.Count == 0)
            {
                ShowNotice(Severity.Info, "No format copied yet. Known without copying: " + string.Join(", ", CommandParameters.KnownTypes.Select(k => $"{k.Key} = {{\"type\":{k.Value}}}")));
                return;
            }

            var formats = settings.ParameterFormats.Select(f => f.ToString()).ToList();
            if (!ConfirmListDialog.Confirm(this, "Parameter formats", "Copied formats: the parameter lists below are written with these formats. Forget them?",
                    formats, "Forget them")) return;

            settings.ParameterFormats.Clear();
            settings.Save();
            ExecuteMethod(Reload);
        }

        private string HiddenNote()
        {
            var hidden = HiddenTickedCount();
            return hidden == 0 ? string.Empty : $" {hidden} ticked {(hidden == 1 ? "row is" : "rows are")} hidden by the filter.";
        }

        private int HiddenTickedCount() => Selected.Count(p => !shown.Contains(p));

        private bool ShowRow(CommandPlan plan, bool compared, string filter)
        {
            if (compared && !upToDateToggle.Checked && plan.State == CommandState.UpToDate) return false;
            switch (tileFilter)
            {
                case TileBucket.Create:
                    if (plan.State != CommandState.Missing) return false;
                    break;
                case TileBucket.Update:
                    if (plan.State != CommandState.Different) return false;
                    break;
                case TileBucket.Problems:
                    if (plan.CanPublish || plan.State == CommandState.UpToDate) return false;
                    break;
            }

            return PlanView.Matches(Cells(plan, compared), filter);
        }

        private static string[] Cells(CommandPlan plan, bool compared)
        {
            var c = plan.Command;
            return new[]
            {
                c.Label ?? "(no label)",
                c.UniqueName ?? string.Empty,
                c.Table ?? string.Empty,
                c.LocationValue.HasValue ? CommandPlanner.LocationName(c.LocationValue.Value) : c.Location ?? string.Empty,
                c.Function ?? string.Empty,
                !compared && plan.State != CommandState.Invalid ? "Pick an app to compare" : plan.StateText,
                c.Feature ?? string.Empty
            };
        }

        private static IComparable SortValue(ListViewItem item, int column)
        {
            var plan = item.Tag as CommandPlan;
            if (plan != null && column == StateColumn) return PlanView.StateRank(plan.State);
            if (column < 0 || column >= item.SubItems.Count) return new TextKey(string.Empty);
            return new TextKey(item.SubItems[column].Text);
        }

        private sealed class TextKey : IComparable
        {
            private readonly string text;

            public TextKey(string text)
            {
                this.text = text ?? string.Empty;
            }

            public int CompareTo(object obj)
            {
                var other = obj as TextKey;
                return string.Compare(text, other == null ? string.Empty : other.text, StringComparison.CurrentCultureIgnoreCase);
            }
        }

        private static List<string> NoteLines(CommandPlan plan)
        {
            var lines = new List<string>();
            if (!string.IsNullOrEmpty(plan.Reason)) lines.Add(plan.Reason);
            lines.AddRange(plan.Command.Warnings.Select(w => "Warning: " + w));
            return lines;
        }

        private string SummaryLine(CommandPlan plan)
        {
            var c = plan.Command;
            return $"{c.Label}  ({c.UniqueName})  -  {(plans.Count == 0 ? "not compared yet" : plan.StateText)}";
        }

        private static RichTextBox NewSideBox(string name)
        {
            return new RichTextBox
            {
                Name = name,
                Dock = DockStyle.Fill,
                ReadOnly = true,
                WordWrap = false,
                BorderStyle = BorderStyle.None,
                BackColor = Look.Surface,
                ForeColor = Look.Ink,
                DetectUrls = false,
                Font = Look.Mono,
                ScrollBars = RichTextBoxScrollBars.Both
            };
        }

        private static void PaintLines(RichTextBox box, IList<string> lines, Func<int, bool> changed, Severity severity)
        {
            var back = Theme.Back(severity);
            var fore = Theme.Fore(severity);
            for (var i = 0; i < lines.Count; i++)
            {
                if (!changed(i) || string.IsNullOrEmpty(lines[i])) continue;
                box.Select(box.GetFirstCharIndexFromLine(i), lines[i].Length);
                box.SelectionBackColor = back;
                box.SelectionColor = fore;
            }

            box.Select(0, 0);
        }

        private void QueueSync(RichTextBox from, RichTextBox to)
        {
            BeginInvoke((MethodInvoker)(() => SyncScroll(from, to)));
        }

        private static void SyncScroll(RichTextBox from, RichTextBox to)
        {
            if (from.IsDisposed || to.IsDisposed || !from.IsHandleCreated || !to.IsHandleCreated) return;
            try
            {
                var lines = FirstVisibleLine(from) - FirstVisibleLine(to);
                if (lines != 0) NativeMethods.SendMessage(to.Handle, NativeMethods.EmLineScroll, IntPtr.Zero, new IntPtr(lines));
            }
            catch (DllNotFoundException)
            {
            }
            catch (EntryPointNotFoundException)
            {
            }
        }

        private static int FirstVisibleLine(RichTextBox box)
        {
            return NativeMethods.SendMessage(box.Handle, NativeMethods.EmGetFirstVisibleLine, IntPtr.Zero, IntPtr.Zero).ToInt32();
        }

        private void SetFilterCue()
        {
            try
            {
                NativeMethods.SendMessageText(filterBox.TextBox.Handle, NativeMethods.EmSetCueBanner, new IntPtr(1), FilterCue);
            }
            catch (DllNotFoundException)
            {
            }
            catch (EntryPointNotFoundException)
            {
            }
        }

        private static class NativeMethods
        {
            public const int EmGetFirstVisibleLine = 0x00CE;
            public const int EmLineScroll = 0x00B6;
            public const int EmSetCueBanner = 0x1501;

            [DllImport("user32.dll", EntryPoint = "SendMessageW")]
            public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

            [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageW")]
            public static extern IntPtr SendMessageText(IntPtr hWnd, int msg, IntPtr wParam, string lParam);
        }
    }
}
