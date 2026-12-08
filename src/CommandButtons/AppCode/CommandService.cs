using Microsoft.Crm.Sdk.Messages;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Query;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CommandButtons.AppCode
{
    /// <summary>
    /// Reads apps, solutions, web resources, tables and commands through the Dataverse connection of
    /// XrmToolBox, and creates or updates the appaction records. Never deletes anything
    /// </summary>
    public class CommandService
    {
        private const string AppActionTable = "appaction";

        private static readonly string[] CommandColumns =
        {
            "appactionid", "uniquename", "name", "appmoduleid", "buttonlabeltext", "context", "contextvalue", "contextentity", "location", "type",
            "onclickeventtype", "onclickeventjavascriptwebresourceid", "onclickeventjavascriptfunctionname", "onclickeventjavascriptparameters",
            "hidden", "sequence", "fonticon", "buttontooltiptitle", "buttontooltipdescription", "ismanaged", "statecode"
        };

        private readonly IOrganizationService service;

        public CommandService(IOrganizationService service)
        {
            this.service = service;
        }

        /// <summary>
        /// The ParameterXml that publishes one model-driven app
        /// </summary>
        public static string PublishXml(Guid appId) => $"<importexportxml><appmodules><appmodule>{appId:D}</appmodule></appmodules></importexportxml>";

        /// <summary>Model-driven apps of the environment</summary>
        public List<TargetApp> GetApps()
        {
            var query = new QueryExpression("appmodule") { ColumnSet = new ColumnSet("appmoduleid", "name", "uniquename") };
            query.AddOrder("name", OrderType.Ascending);
            return service.RetrieveMultiple(query).Entities.Select(e => new TargetApp
            {
                Id = e.GetAttributeValue<Guid?>("appmoduleid") ?? e.Id,
                Name = e.GetAttributeValue<string>("name"),
                UniqueName = e.GetAttributeValue<string>("uniquename")
            }).ToList();
        }

        /// <summary>
        /// JavaScript commands of the environment that pass parameters, to copy their format
        /// </summary>
        public List<Entity> GetJavaScriptCommands()
        {
            var query = new QueryExpression(AppActionTable)
            {
                ColumnSet = new ColumnSet("appactionid", "uniquename", "buttonlabeltext", "contextvalue", "location", "onclickeventjavascriptfunctionname", "onclickeventjavascriptparameters", "appmoduleid"),
                TopCount = 500
            };
            query.Criteria.AddCondition("onclickeventtype", ConditionOperator.Equal, CommandPlanner.JavaScriptAction);
            query.Criteria.AddCondition("onclickeventjavascriptparameters", ConditionOperator.NotNull);
            query.AddOrder("contextvalue", OrderType.Ascending);
            return service.RetrieveMultiple(query).Entities.ToList();
        }

        /// <summary>Unmanaged visible solutions: the ones new commands can be added to</summary>
        public List<TargetSolution> GetSolutions()
        {
            var query = new QueryExpression("solution") { ColumnSet = new ColumnSet("solutionid", "friendlyname", "uniquename") };
            query.Criteria.AddCondition("isvisible", ConditionOperator.Equal, true);
            query.Criteria.AddCondition("ismanaged", ConditionOperator.Equal, false);
            query.AddOrder("friendlyname", OrderType.Ascending);
            return service.RetrieveMultiple(query).Entities.Select(e => new TargetSolution
            {
                Id = e.GetAttributeValue<Guid?>("solutionid") ?? e.Id,
                Name = e.GetAttributeValue<string>("friendlyname"),
                UniqueName = e.GetAttributeValue<string>("uniquename")
            }).ToList();
        }

        /// <summary>
        /// Reads what the environment holds for the commands of deploy.json: libraries, tables and
        /// the commands with the same unique names
        /// </summary>
        public EnvironmentFacts ReadFacts(DeployManifest manifest, TargetApp app, IEnumerable<ParameterFormat> formats)
        {
            var facts = new EnvironmentFacts { AppId = app.Id, AppName = app.Name, Formats = formats?.ToList() ?? new List<ParameterFormat>() };
            var commands = manifest.Commands.Where(c => c.Problems.Count == 0).ToList();

            var libraries = commands.Select(c => c.Library).Distinct(StringComparer.OrdinalIgnoreCase).ToArray<object>();
            if (libraries.Length > 0)
            {
                var query = new QueryExpression("webresource") { ColumnSet = new ColumnSet("webresourceid", "name") };
                query.Criteria.AddCondition("name", ConditionOperator.In, libraries);
                foreach (var e in service.RetrieveMultiple(query).Entities)
                {
                    facts.WebResources[e.GetAttributeValue<string>("name")] = e.GetAttributeValue<Guid?>("webresourceid") ?? e.Id;
                }
            }

            var tables = commands.Select(c => c.Table).Distinct(StringComparer.OrdinalIgnoreCase).ToArray<object>();
            if (tables.Length > 0)
            {
                // The entity table: contextentity points to it
                var query = new QueryExpression("entity") { ColumnSet = new ColumnSet("entityid", "logicalname") };
                query.Criteria.AddCondition("logicalname", ConditionOperator.In, tables);
                foreach (var e in service.RetrieveMultiple(query).Entities)
                {
                    facts.Tables[e.GetAttributeValue<string>("logicalname")] = e.GetAttributeValue<Guid?>("entityid") ?? e.Id;
                }
            }

            var names = commands.Select(c => c.UniqueName).Distinct(StringComparer.OrdinalIgnoreCase).ToArray<object>();
            if (names.Length > 0)
            {
                var query = new QueryExpression(AppActionTable) { ColumnSet = new ColumnSet(CommandColumns) };
                query.Criteria.AddCondition("uniquename", ConditionOperator.In, names);
                facts.Existing = service.RetrieveMultiple(query).Entities.ToList();
            }

            return facts;
        }

        /// <summary>
        /// Creates or updates one command. A new command is created in the solution; an updated one
        /// is added to it when it isn't there yet. Never throws: the result says what happened
        /// </summary>
        public PublishResult Apply(CommandPlan plan, TargetSolution solution)
        {
            var result = new PublishResult { Plan = plan };
            if (!plan.CanPublish)
            {
                result.Message = "Nothing to do.";
                return result;
            }

            try
            {
                if (plan.State == CommandState.Missing)
                {
                    var request = new CreateRequest { Target = plan.ToCreate() };
                    if (solution != null) request.Parameters["SolutionUniqueName"] = solution.UniqueName;
                    var response = (CreateResponse)service.Execute(request);
                    result.Id = response.id;
                    result.Written = true;
                    result.Message = solution != null ? $"Created in {solution.UniqueName}." : "Created.";
                    return result;
                }

                service.Update(plan.ToUpdate());
                result.Id = plan.ExistingId;
                result.Written = true;
                result.Message = $"Updated {plan.Changes.Count} field(s).";
            }
            catch (Exception error)
            {
                result.Message = $"Dataverse refused it: {error.Message}";
                return result;
            }

            if (solution == null) return result;
            try
            {
                if (EnsureInSolution(plan.ExistingId.Value, solution)) result.Message += $" Added to {solution.UniqueName}.";
            }
            catch (Exception error)
            {
                result.Message += $" It couldn't be added to {solution.UniqueName}: {error.Message} Add it in the maker portal.";
            }

            return result;
        }

        /// <summary>
        /// Adds a command to a solution when it isn't in it. Returns true when it was added
        /// </summary>
        public bool EnsureInSolution(Guid appActionId, TargetSolution solution)
        {
            var query = new QueryExpression("solutioncomponent") { ColumnSet = new ColumnSet("solutioncomponentid"), TopCount = 1 };
            query.Criteria.AddCondition("objectid", ConditionOperator.Equal, appActionId);
            query.Criteria.AddCondition("solutionid", ConditionOperator.Equal, solution.Id);
            if (service.RetrieveMultiple(query).Entities.Count > 0) return false;

            service.Execute(new AddSolutionComponentRequest
            {
                ComponentId = appActionId,
                ComponentType = GetComponentType(),
                SolutionUniqueName = solution.UniqueName,
                AddRequiredComponents = false
            });
            return true;
        }

        /// <summary>
        /// The solution component type of appaction. Newer components have no fixed number: it is read
        /// from solutioncomponentdefinition
        /// </summary>
        public int GetComponentType()
        {
            var query = new QueryExpression("solutioncomponentdefinition") { ColumnSet = new ColumnSet("solutioncomponenttype", "primaryentityname"), TopCount = 1 };
            query.Criteria.AddCondition("primaryentityname", ConditionOperator.Equal, AppActionTable);
            var row = service.RetrieveMultiple(query).Entities.FirstOrDefault();
            var type = row?.GetAttributeValue<int?>("solutioncomponenttype");
            if (type == null) throw new InvalidOperationException("The solution component type of appaction wasn't found.");
            return type.Value;
        }

        /// <summary>Publishes the app, so the new buttons show up</summary>
        public void PublishApp(Guid appId)
        {
            service.Execute(new PublishXmlRequest { ParameterXml = PublishXml(appId) });
        }
    }

    /// <summary>A model-driven app</summary>
    public class TargetApp
    {
        public Guid Id { get; set; }

        public string Name { get; set; }

        public string UniqueName { get; set; }

        public override string ToString() => $"{Name} ({UniqueName})";
    }

    /// <summary>An unmanaged solution</summary>
    public class TargetSolution
    {
        public Guid Id { get; set; }

        public string Name { get; set; }

        public string UniqueName { get; set; }

        public override string ToString() => $"{Name} ({UniqueName})";
    }

    /// <summary>What happened to one command when publishing</summary>
    public class PublishResult
    {
        public Guid? Id { get; set; }

        public string Message { get; set; }

        public CommandPlan Plan { get; set; }

        /// <summary>True when the command was created or updated</summary>
        public bool Written { get; set; }
    }
}
