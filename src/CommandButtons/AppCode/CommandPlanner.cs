using Microsoft.Xrm.Sdk;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CommandButtons.AppCode
{
    /// <summary>Where a command of deploy.json stands in the environment</summary>
    public enum CommandState
    {
        /// <summary>No command with this unique name in the app: publishing creates it</summary>
        Missing,

        /// <summary>The command of the app already matches deploy.json</summary>
        UpToDate,

        /// <summary>The command of the app differs: publishing updates the fields that differ</summary>
        Different,

        /// <summary>The library isn't a web resource of the environment yet</summary>
        WebResourceMissing,

        /// <summary>The table doesn't exist in the environment</summary>
        TableMissing,

        /// <summary>The entry of deploy.json has problems</summary>
        Invalid,

        /// <summary>Can't be written: managed, or the unique name is taken by another app's command</summary>
        Blocked
    }

    /// <summary>A column of appaction with the value deploy.json wants</summary>
    public class DesiredField
    {
        /// <summary>Set only when creating, never compared (the unique name, the app, the origin...)</summary>
        public bool CreateOnly { get; set; }

        /// <summary>Value as shown to the user</summary>
        public string Display { get; set; }

        /// <summary>Logical name of the column</summary>
        public string Field { get; set; }

        /// <summary>Name shown to the user</summary>
        public string Label { get; set; }

        /// <summary>Value written: string, bool, decimal, OptionSetValue or EntityReference</summary>
        public object Value { get; set; }
    }

    /// <summary>A field that publishing changes</summary>
    public class FieldChange
    {
        public string Field { get; set; }

        public string Label { get; set; }

        public string New { get; set; }

        public string Old { get; set; }

        public override string ToString() => $"{Label}: {(string.IsNullOrEmpty(Old) ? "(empty)" : Old)} -> {(string.IsNullOrEmpty(New) ? "(empty)" : New)}";
    }

    /// <summary>What the environment holds for the commands of deploy.json</summary>
    public class EnvironmentFacts
    {
        public Guid AppId { get; set; }

        public string AppName { get; set; }

        /// <summary>appaction records whose unique name is one of deploy.json, in any app</summary>
        public List<Entity> Existing { get; set; } = new List<Entity>();

        /// <summary>Parameter formats copied from commands of this environment</summary>
        public List<ParameterFormat> Formats { get; set; } = new List<ParameterFormat>();

        /// <summary>entityid of each table found, by logical name</summary>
        public Dictionary<string, Guid> Tables { get; set; } = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);

        /// <summary>webresourceid of each library found, by name</summary>
        public Dictionary<string, Guid> WebResources { get; set; } = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>A command of deploy.json, its state in the environment and what publishing would change</summary>
    public class CommandPlan
    {
        /// <summary>
        /// True when publishing has something to do and is allowed to
        /// </summary>
        public bool CanPublish => State == CommandState.Missing || State == CommandState.Different;

        public List<FieldChange> Changes { get; set; } = new List<FieldChange>();

        public DeployCommand Command { get; set; }

        /// <summary>appactionid of the command of the app, when there is one</summary>
        public Guid? ExistingId { get; set; }

        public List<DesiredField> Fields { get; set; } = new List<DesiredField>();

        /// <summary>Why the command can't be published, or a note</summary>
        public string Reason { get; set; }

        public CommandState State { get; set; }

        public string StateText
        {
            get
            {
                switch (State)
                {
                    case CommandState.Missing: return "Missing: will be created";
                    case CommandState.UpToDate: return "Up to date";
                    case CommandState.Different: return $"Different ({Changes.Count} field(s))";
                    case CommandState.WebResourceMissing: return "Web resource missing";
                    case CommandState.TableMissing: return "Table missing";
                    case CommandState.Invalid: return "Problem in deploy.json";
                    default: return "Blocked";
                }
            }
        }

        /// <summary>
        /// A short text that says the same thing as another plan: used to see whether the environment
        /// changed between the preview and the publish
        /// </summary>
        public string Signature => $"{State}|{ExistingId}|" + string.Join("|", Changes.Select(c => c.ToString()));

        /// <summary>The record to create, with every field</summary>
        public Entity ToCreate()
        {
            var entity = new Entity("appaction");
            foreach (var f in Fields) entity[f.Field] = f.Value;
            return entity;
        }

        /// <summary>The update: only the fields that differ</summary>
        public Entity ToUpdate()
        {
            if (ExistingId == null) throw new InvalidOperationException("No command to update.");
            var entity = new Entity("appaction", ExistingId.Value);
            foreach (var change in Changes) entity[change.Field] = Fields.Single(f => f.Field == change.Field).Value;
            return entity;
        }
    }

    /// <summary>
    /// Maps deploy.json commands to appaction fields and compares them with the environment. No
    /// call to Dataverse here: the facts are read first, so this part is easy to test
    /// </summary>
    public static class CommandPlanner
    {
        /// <summary>appaction.context: the command is bound to a table</summary>
        public const int EntityContext = 1;

        /// <summary>appaction.onclickeventtype: JavaScript</summary>
        public const int JavaScriptAction = 2;

        /// <summary>appaction.type: standard button</summary>
        public const int StandardButton = 0;

        /// <summary>appaction.origin: default (made here, not migrated from the ribbon)</summary>
        public const int DefaultOrigin = 0;

        /// <summary>Order of new buttons without a sequence in deploy.json</summary>
        public const decimal DefaultSequence = 100m;

        public static List<CommandPlan> Plan(DeployManifest manifest, EnvironmentFacts facts)
        {
            return manifest.Commands.Select(c => Plan(c, facts)).ToList();
        }

        public static CommandPlan Plan(DeployCommand command, EnvironmentFacts facts)
        {
            var plan = new CommandPlan { Command = command };
            if (command.Problems.Count > 0)
            {
                plan.State = CommandState.Invalid;
                plan.Reason = string.Join(" ", command.Problems);
                return plan;
            }

            var parameters = CommandParameters.ToJson(command.Parameters, facts.Formats, out var problem);
            if (parameters == null)
            {
                plan.State = CommandState.Invalid;
                plan.Reason = problem;
                return plan;
            }

            if (!facts.Tables.TryGetValue(command.Table, out var tableId))
            {
                plan.State = CommandState.TableMissing;
                plan.Reason = $"The table {command.Table} doesn't exist in this environment.";
                return plan;
            }

            if (!facts.WebResources.TryGetValue(command.Library, out var webResourceId))
            {
                plan.State = CommandState.WebResourceMissing;
                plan.Reason = $"The web resource {command.Library} isn't in this environment yet: deploy the feature's web resources first (with the Web Resources Manager, for example).";
                return plan;
            }

            plan.Fields = Desired(command, facts.AppId, facts.AppName, tableId, webResourceId, parameters);

            var sameName = facts.Existing.Where(e => string.Equals(e.GetAttributeValue<string>("uniquename"), command.UniqueName, StringComparison.OrdinalIgnoreCase)).ToList();
            var existing = sameName.FirstOrDefault(e => e.GetAttributeValue<EntityReference>("appmoduleid")?.Id == facts.AppId);
            if (existing == null)
            {
                if (sameName.Count > 0)
                {
                    var app = sameName[0].GetAttributeValue<EntityReference>("appmoduleid");
                    plan.State = CommandState.Blocked;
                    plan.Reason = app == null
                        ? $"The unique name {command.UniqueName} is already used by a table or global command (not bound to an app). Use another uniqueName in deploy.json."
                        : $"The unique name {command.UniqueName} is already used by a command of another app ({app.Name ?? app.Id.ToString()}). Use another uniqueName in deploy.json.";
                    return plan;
                }

                plan.State = CommandState.Missing;
                return plan;
            }

            plan.ExistingId = existing.GetAttributeValue<Guid?>("appactionid") ?? existing.Id;
            if (existing.GetAttributeValue<bool>("ismanaged"))
            {
                plan.State = CommandState.Blocked;
                plan.Reason = "The command is managed here: change it where it is developed, then import the solution.";
                return plan;
            }

            var webResourceNames = facts.WebResources.ToDictionary(p => p.Value, p => p.Key);
            foreach (var field in plan.Fields.Where(f => !f.CreateOnly))
            {
                if (IsSame(existing, field)) continue;
                plan.Changes.Add(new FieldChange
                {
                    Field = field.Field,
                    Label = field.Label,
                    Old = Display(existing, field.Field, webResourceNames),
                    New = field.Display
                });
            }

            plan.State = plan.Changes.Count == 0 ? CommandState.UpToDate : CommandState.Different;
            if (existing.GetAttributeValue<OptionSetValue>("statecode")?.Value == 1)
            {
                plan.Reason = "The command is inactive: activate it in the command designer.";
            }

            return plan;
        }

        /// <summary>
        /// The appaction fields for a command of deploy.json
        /// </summary>
        public static List<DesiredField> Desired(DeployCommand c, Guid appId, string appName, Guid tableId, Guid webResourceId, string parameters)
        {
            var location = c.LocationValue ?? DeployCommand.FormLocation;
            var fields = new List<DesiredField>
            {
                new DesiredField { Field = "uniquename", Label = "Unique name", Value = c.UniqueName, Display = c.UniqueName, CreateOnly = true },
                new DesiredField { Field = "appmoduleid", Label = "App", Value = new EntityReference("appmodule", appId), Display = appName ?? appId.ToString(), CreateOnly = true },
                new DesiredField { Field = "origin", Label = "Origin", Value = new OptionSetValue(DefaultOrigin), Display = "Default", CreateOnly = true },
                new DesiredField { Field = "name", Label = "Name", Value = c.UniqueName, Display = c.UniqueName },
                new DesiredField { Field = "buttonlabeltext", Label = "Label", Value = c.Label, Display = c.Label },
                new DesiredField { Field = "context", Label = "Context", Value = new OptionSetValue(EntityContext), Display = "Entity" },
                new DesiredField { Field = "contextvalue", Label = "Table", Value = c.Table, Display = c.Table },
                new DesiredField { Field = "contextentity", Label = "Table (lookup)", Value = new EntityReference("entity", tableId), Display = c.Table },
                new DesiredField { Field = "location", Label = "Location", Value = new OptionSetValue(location), Display = LocationName(location) },
                new DesiredField { Field = "type", Label = "Button type", Value = new OptionSetValue(StandardButton), Display = "Standard button" },
                new DesiredField { Field = "onclickeventtype", Label = "Action", Value = new OptionSetValue(JavaScriptAction), Display = "JavaScript" },
                new DesiredField { Field = "onclickeventjavascriptwebresourceid", Label = "Library", Value = new EntityReference("webresource", webResourceId), Display = c.Library },
                new DesiredField { Field = "onclickeventjavascriptfunctionname", Label = "Function", Value = c.Function, Display = c.Function },
                new DesiredField { Field = "onclickeventjavascriptparameters", Label = "Parameters", Value = parameters, Display = parameters },
                new DesiredField { Field = "hidden", Label = "Hidden", Value = false, Display = "No" }
            };

            var sequence = c.Sequence ?? DefaultSequence;
            fields.Add(new DesiredField { Field = "sequence", Label = "Order", Value = sequence, Display = sequence.ToString("0.##", CultureInfo.InvariantCulture), CreateOnly = c.Sequence == null });
            if (c.Icon != null) fields.Add(new DesiredField { Field = "fonticon", Label = "Icon", Value = c.Icon, Display = c.Icon });
            if (c.Tooltip != null)
            {
                fields.Add(new DesiredField { Field = "buttontooltiptitle", Label = "Tooltip title", Value = c.Label, Display = c.Label });
                fields.Add(new DesiredField { Field = "buttontooltipdescription", Label = "Tooltip", Value = c.Tooltip, Display = c.Tooltip });
            }

            return fields;
        }

        public static string LocationName(int location)
        {
            switch (location)
            {
                case 0: return "Form";
                case 1: return "Main grid";
                case 2: return "Subgrid";
                case 3: return "Associated grid";
                default: return location.ToString(CultureInfo.InvariantCulture);
            }
        }

        private static string Display(Entity existing, string field, Dictionary<Guid, string> webResourceNames)
        {
            if (!existing.Contains(field) || existing[field] == null) return string.Empty;
            var value = existing[field];
            switch (value)
            {
                case OptionSetValue option when field == "location": return LocationName(option.Value);
                case OptionSetValue option: return option.Value.ToString(CultureInfo.InvariantCulture);
                case EntityReference reference when reference.LogicalName == "webresource" && webResourceNames.TryGetValue(reference.Id, out var name): return name;
                case EntityReference reference: return reference.Name ?? reference.Id.ToString();
                case bool flag: return flag ? "Yes" : "No";
                case decimal number: return number.ToString("0.##", CultureInfo.InvariantCulture);
                default: return Convert.ToString(value, CultureInfo.InvariantCulture);
            }
        }

        private static bool IsSame(Entity existing, DesiredField field)
        {
            var current = existing.Contains(field.Field) ? existing[field.Field] : null;
            switch (field.Value)
            {
                case OptionSetValue option: return (current as OptionSetValue)?.Value == option.Value;
                case EntityReference reference: return (current as EntityReference)?.Id == reference.Id;
                case bool flag: return (current as bool? ?? false) == flag;
                case decimal number: return current is decimal d && d == number;
                case string text when field.Field == "onclickeventjavascriptparameters": return CommandParameters.AreSame(current as string, text);
                case string text: return string.Equals((current as string) ?? string.Empty, text, StringComparison.Ordinal);
                default: return Equals(current, field.Value);
            }
        }
    }
}
