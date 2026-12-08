using System;
using System.Collections.Generic;
using System.Linq;
using XrmTools.UI.Diff;

namespace CommandButtons.AppCode
{
    /// <summary>One row of the side-by-side pane: the line of the app and the line of deploy.json</summary>
    public class SideRow
    {
        public SideRow(string app, string deploy, bool appChanged, bool deployChanged)
        {
            App = app;
            Deploy = deploy;
            AppChanged = appChanged;
            DeployChanged = deployChanged;
        }

        /// <summary>Line of the app, empty when the row has none</summary>
        public string App { get; }

        /// <summary>True when the app's line is removed by the change</summary>
        public bool AppChanged { get; }

        /// <summary>Line of deploy.json, empty when the row has none</summary>
        public string Deploy { get; }

        /// <summary>True when deploy.json's line is added by the change</summary>
        public bool DeployChanged { get; }
    }

    /// <summary>The heading of a group of rows: its title, and its place among the headings</summary>
    public class GroupSlot
    {
        public GroupSlot(string title, int rank)
        {
            Title = title;
            Rank = rank;
        }

        /// <summary>Heading text without the count</summary>
        public string Title { get; }

        /// <summary>Order of the heading: lower first</summary>
        public int Rank { get; }
    }

    /// <summary>
    /// What the list shows of the commands: the filter, the groups, the order of the states and the lines of the
    /// side-by-side pane. Pure functions with no Dataverse call and no control, so they are easy to check
    /// </summary>
    public static class PlanView
    {
        public const string NotInApp = "(not in the app yet)";
        public const string NotCompared = "(not compared yet)";
        public const string EmptyValue = "(empty)";
        public const string NoTable = "(no table)";
        public const string NoFeature = "(no feature)";

        /// <summary>Order of the states for sorting and for the State headings: problems first, then to create, different, up to date</summary>
        public static int StateRank(CommandState state)
        {
            switch (state)
            {
                case CommandState.Invalid: return 0;
                case CommandState.Blocked: return 1;
                case CommandState.TableMissing: return 2;
                case CommandState.WebResourceMissing: return 3;
                case CommandState.Missing: return 4;
                case CommandState.Different: return 5;
                default: return 6;
            }
        }

        /// <summary>Name of a state for a heading</summary>
        public static string StateName(CommandState state)
        {
            switch (state)
            {
                case CommandState.Missing: return "Missing";
                case CommandState.Different: return "Different";
                case CommandState.WebResourceMissing: return "Web resource missing";
                case CommandState.TableMissing: return "Table missing";
                case CommandState.Invalid: return "Problem in deploy.json";
                case CommandState.Blocked: return "Blocked";
                default: return "Up to date";
            }
        }

        /// <summary>True when the command has a problem that the pane shows as plain text instead of a comparison</summary>
        public static bool IsProblem(CommandPlan plan)
        {
            return plan.State == CommandState.Invalid || plan.State == CommandState.Blocked
                || plan.State == CommandState.TableMissing || plan.State == CommandState.WebResourceMissing;
        }

        /// <summary>
        /// True when one of the texts of a row contains the filter text, ignoring case. An empty filter matches every row
        /// </summary>
        public static bool Matches(IEnumerable<string> texts, string filter)
        {
            var term = (filter ?? string.Empty).Trim();
            if (term.Length == 0) return true;
            return texts.Any(t => (t ?? string.Empty).IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        /// <summary>The heading of a row for the grouping; null when the rows are not grouped</summary>
        /// <param name="plan">The row.</param>
        /// <param name="grouping">How the rows are grouped.</param>
        /// <param name="compared">True when the states are compared with an app.</param>
        public static GroupSlot GroupOf(CommandPlan plan, ListGrouping grouping, bool compared)
        {
            switch (grouping)
            {
                case ListGrouping.Table: return Named(plan.Command.Table, NoTable);
                case ListGrouping.Feature: return Named(plan.Command.Feature, NoFeature);
                case ListGrouping.State: return compared ? new GroupSlot(StateName(plan.State), StateRank(plan.State)) : new GroupSlot(NotCompared, 7);
                default: return null;
            }
        }

        /// <summary>
        /// The two sides of the comparison, one line per field: the app's values, and deploy.json's values. Both lists have
        /// the same number of lines when the command is compared with an app and isn't missing from it
        /// </summary>
        /// <param name="plan">The command.</param>
        /// <param name="compared">True when the states are compared with an app.</param>
        /// <param name="app">Lines of the app: one note line when not compared or missing.</param>
        /// <param name="deploy">Lines of deploy.json, the fields that publishing writes.</param>
        public static void Sides(CommandPlan plan, bool compared, out List<string> app, out List<string> deploy)
        {
            var missing = plan.State == CommandState.Missing;
            deploy = plan.Fields.Where(f => missing || !f.CreateOnly).Select(f => Line(f.Label, f.Display)).ToList();

            app = new List<string>();
            if (!compared)
            {
                app.Add(NotCompared);
                return;
            }

            if (missing)
            {
                app.Add(NotInApp);
                return;
            }

            foreach (var field in plan.Fields.Where(f => !f.CreateOnly))
            {
                var change = plan.Changes.FirstOrDefault(c => c.Field == field.Field);
                app.Add(Line(field.Label, change != null ? change.Old : field.Display));
            }
        }

        /// <summary>
        /// The rows of the side-by-side pane. Lines that differ are paired row by row, so each row holds the app's line and
        /// deploy.json's line for the same field; the rows are the same count on both sides
        /// </summary>
        public static List<SideRow> SideBySide(CommandPlan plan, bool compared)
        {
            List<string> app;
            List<string> deploy;
            Sides(plan, compared, out app, out deploy);
            var rows = new List<SideRow>();

            if (!compared || plan.State == CommandState.Missing)
            {
                var count = Math.Max(app.Count, deploy.Count);
                for (var i = 0; i < count; i++)
                {
                    rows.Add(new SideRow(
                        i < app.Count ? app[i] : string.Empty,
                        i < deploy.Count ? deploy[i] : string.Empty,
                        false,
                        compared && i < deploy.Count));
                }

                return rows;
            }

            var diff = LineDiff.Compute(string.Join("\n", app), string.Join("\n", deploy));
            if (diff == null)
            {
                for (var i = 0; i < Math.Min(app.Count, deploy.Count); i++)
                {
                    var changed = app[i] != deploy[i];
                    rows.Add(new SideRow(app[i], deploy[i], changed, changed));
                }

                return rows;
            }

            var removed = new List<string>();
            var added = new List<string>();
            foreach (var line in diff)
            {
                if (line.Kind == DiffKind.Same)
                {
                    PairRows(rows, removed, added);
                    rows.Add(new SideRow(line.Text, line.Text, false, false));
                }
                else if (line.Kind == DiffKind.Removed)
                {
                    removed.Add(line.Text);
                }
                else if (line.Kind == DiffKind.Added)
                {
                    added.Add(line.Text);
                }
            }

            PairRows(rows, removed, added);
            return rows;
        }

        private static GroupSlot Named(string name, string empty)
        {
            return string.IsNullOrWhiteSpace(name) ? new GroupSlot(empty, 1) : new GroupSlot(name.Trim(), 0);
        }

        /// <summary>Adds the removed lines and the added lines of one change as rows, side by side</summary>
        private static void PairRows(List<SideRow> rows, List<string> removed, List<string> added)
        {
            var count = Math.Max(removed.Count, added.Count);
            for (var i = 0; i < count; i++)
            {
                rows.Add(new SideRow(
                    i < removed.Count ? removed[i] : string.Empty,
                    i < added.Count ? added[i] : string.Empty,
                    i < removed.Count,
                    i < added.Count));
            }

            removed.Clear();
            added.Clear();
        }

        /// <summary>One field as "Label: value", with line breaks in the value replaced so that a field is one line</summary>
        private static string Line(string label, string value)
        {
            var text = string.IsNullOrWhiteSpace(value) ? EmptyValue : value.Replace("\r", " ").Replace("\n", " ").Trim();
            return (label ?? string.Empty) + ": " + text;
        }
    }
}
