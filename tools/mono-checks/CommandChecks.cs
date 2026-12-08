// Checks of Command Buttons against a fake Dataverse service. See README.md in this folder.
using CommandButtons;
using CommandButtons.AppCode;
using CommandButtons.Forms;
using CommandButtons.UI.Guided;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Query;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using XrmTools.UI;
using EnvironmentAnswer = CommandButtons.AppCode.EnvironmentAnswer;

/// <summary>Records in memory with simple query support, and a log of every write</summary>
class FakeService : IOrganizationService
{
    public List<Entity> Records = new List<Entity>();
    public List<string> Log = new List<string>();
    public List<OrganizationRequest> Requests = new List<OrganizationRequest>();
    public Func<Entity, Exception> FailCreate = e => null;
    public int AppActionComponentType = 80;

    public Entity Add(string table, Guid id, params object[] pairs)
    {
        var e = new Entity(table, id);
        e[table + "id"] = id;
        for (var i = 0; i < pairs.Length; i += 2) e[(string)pairs[i]] = pairs[i + 1];
        Records.Add(e);
        return e;
    }

    public Entity Get(Guid id) => Records.Single(r => r.Id == id);

    static object Key(object v)
    {
        if (v is EntityReference r) return r.Id;
        if (v is OptionSetValue o) return o.Value;
        if (v is string s) return s.ToLowerInvariant();
        return v;
    }

    static bool Match(Entity e, ConditionExpression c)
    {
        var has = e.Contains(c.AttributeName) && e[c.AttributeName] != null;
        var value = has ? Key(e[c.AttributeName]) : null;
        switch (c.Operator)
        {
            case ConditionOperator.Equal: return has && Equals(value, Key(c.Values[0]));
            case ConditionOperator.In: return has && c.Values.Select(Key).Contains(value);
            case ConditionOperator.NotNull: return has;
            default: throw new NotSupportedException(c.Operator.ToString());
        }
    }

    public EntityCollection RetrieveMultiple(QueryBase query)
    {
        var qe = (QueryExpression)query;
        var rows = Records.Where(r => r.LogicalName == qe.EntityName && qe.Criteria.Conditions.All(c => Match(r, c))).ToList();
        var result = new EntityCollection();
        foreach (var r in rows.Take(qe.TopCount ?? int.MaxValue))
        {
            var copy = new Entity(r.LogicalName, r.Id);
            foreach (var a in r.Attributes.Where(a => qe.ColumnSet.AllColumns || qe.ColumnSet.Columns.Contains(a.Key))) copy[a.Key] = a.Value;
            result.Entities.Add(copy);
        }
        return result;
    }

    public OrganizationResponse Execute(OrganizationRequest request)
    {
        Requests.Add(request);
        var create = request as CreateRequest;
        var add = request as AddSolutionComponentRequest;
        var publish = request as PublishXmlRequest;
        if (create != null)
        {
                var error = FailCreate(create.Target);
                if (error != null) { Log.Add("FAILED create " + create.Target.GetAttributeValue<string>("uniquename")); throw error; }
                var id = Guid.NewGuid();
                var record = new Entity(create.Target.LogicalName, id);
                foreach (var a in create.Target.Attributes) record[a.Key] = a.Value;
                record["appactionid"] = id;
                record["ismanaged"] = false;
                record["statecode"] = new OptionSetValue(0);
                Records.Add(record);
                var solution = create.Parameters.Contains("SolutionUniqueName") ? (string)create.Parameters["SolutionUniqueName"] : null;
                if (solution != null) Add("solutioncomponent", Guid.NewGuid(), "objectid", id, "solutionid", Records.Single(s => s.LogicalName == "solution" && s.GetAttributeValue<string>("uniquename") == solution).Id);
                Log.Add($"create {record.GetAttributeValue<string>("uniquename")} in {solution}");
                var response = new CreateResponse();
                response.Results["id"] = id;
                return response;
        }
        if (add != null)
        {
                Log.Add($"add {add.ComponentId} type {add.ComponentType} to {add.SolutionUniqueName}");
                return new AddSolutionComponentResponse();
        }
        if (publish != null)
        {
                Log.Add("publish " + publish.ParameterXml);
                return new PublishXmlResponse();
        }

        throw new NotSupportedException(request.RequestName);
    }

    public void Update(Entity entity)
    {
        Log.Add("update " + string.Join(",", entity.Attributes.Keys.OrderBy(k => k)));
        var record = Get(entity.Id);
        foreach (var a in entity.Attributes) record[a.Key] = a.Value;
    }

    public void Delete(string entityName, Guid id) { Log.Add("DELETE"); throw new NotSupportedException("never delete"); }
    public Guid Create(Entity entity) { throw new NotSupportedException("use CreateRequest"); }
    public Entity Retrieve(string entityName, Guid id, ColumnSet columnSet) { return Get(id); }
    public void Associate(string a, Guid b, Relationship c, EntityReferenceCollection d) { }
    public void Disassociate(string a, Guid b, Relationship c, EntityReferenceCollection d) { }
}

static class CommandChecks
{
    static int failures;

    const string Manifest = @"{
  ""prefix"": ""pidev"",
  ""webResources"": [
    { ""name"": ""pidev_/quick-task/command.js"", ""file"": ""dist/pidev_/quick-task/command.js"", ""type"": ""js"" },
    { ""name"": ""pidev_/account-tools/command.js"", ""file"": ""dist/pidev_/account-tools/command.js"", ""type"": ""js"" }
  ],
  ""commands"": [
    { ""feature"": ""quick-task"", ""uniqueName"": ""pidev_quicktask_open"", ""label"": ""Quick task"", ""table"": ""contact"", ""location"": ""form"",
      ""library"": ""pidev_/quick-task/command.js"", ""function"": ""QuickTask.open"", ""parameters"": [""PrimaryControl""] },
    { ""feature"": ""account-tools"", ""uniqueName"": ""pidev_accounttools_merge"", ""label"": ""Merge duplicates"", ""table"": ""account"", ""location"": ""grid"",
      ""library"": ""pidev_/account-tools/command.js"", ""function"": ""AccountTools.merge"", ""parameters"": [""SelectedControl""], ""icon"": ""$clientsvg:Merge"" },
    { ""feature"": ""account-tools"", ""uniqueName"": ""pidev_accounttools_score"", ""label"": ""Score account"", ""table"": ""account"", ""location"": ""form"",
      ""library"": ""pidev_/account-tools/command.js"", ""function"": ""AccountTools.score"", ""parameters"": [""PrimaryControl""] },
    { ""feature"": ""case-tools"", ""uniqueName"": ""pidev_casetools_escalate"", ""label"": ""Escalate"", ""table"": ""incident"", ""location"": ""form"",
      ""library"": ""pidev_/case-tools/command.js"", ""function"": ""CaseTools.escalate"", ""parameters"": [""PrimaryControl""] },
    { ""feature"": ""broken"", ""uniqueName"": ""pidev_broken"", ""label"": ""Broken"", ""table"": ""contact"", ""location"": ""ribbon"",
      ""library"": ""pidev_/quick-task/command.js"", ""function"": ""alert('x')"" }
  ]
}";

    static readonly Guid AppId = Guid.NewGuid();
    static readonly Guid OtherAppId = Guid.NewGuid();
    static readonly Guid ContactId = Guid.NewGuid();
    static readonly Guid AccountId = Guid.NewGuid();
    static readonly Guid QuickTaskJs = Guid.NewGuid();
    static readonly Guid AccountJs = Guid.NewGuid();
    static readonly Guid SolutionId = Guid.NewGuid();

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) failures++;
    }

    static void Throws<T>(Action action, string what, Func<T, bool> test = null) where T : Exception
    {
        try
        {
            action();
            Check(false, what + " (nothing thrown)");
        }
        catch (T error)
        {
            Check(test == null || test(error), what + ": " + error.Message);
        }
    }

    [STAThread]
    static int Main(string[] args)
    {
        // Forms in the checks never open crash dialogs, and the settings the screen saves go to a file of the checks,
        // never to the user's XrmToolBox settings
        // As XrmToolBox does: the list's group headings need the visual styles of the common controls
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        Settings.FileOverride = Path.Combine(Path.GetTempPath(), "cb-checks-settings-" + Guid.NewGuid().ToString("N") + ".xml");
        var shots = ResolveShotFolder(args);
        ManifestChecks();
        MappingChecks();
        StateChecks();
        PublishChecks();
        EnvironmentChecks();
        CliChecks();
        UiChecks(shots);
        ListChecks();
        ListShots(shots);
        File.Delete(Settings.FileOverride);
        Console.WriteLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
        return failures == 0 ? 0 : 1;
    }

    static string ResolveShotFolder(string[] args)
    {
        if (args == null || args.Length == 0) return null;
        var shotsIdx = Array.IndexOf(args, "--shots");
        if (shotsIdx >= 0 && shotsIdx + 1 < args.Length)
        {
            return args[shotsIdx + 1];
        }
        return args.FirstOrDefault(a => !string.IsNullOrWhiteSpace(a) && !a.StartsWith("-"));
    }

    static string NewRepo(string manifest)
    {
        var folder = Path.Combine(Path.GetTempPath(), "cb-repo-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(folder, "dist"));
        if (manifest != null) File.WriteAllText(Path.Combine(folder, "dist", "deploy.json"), manifest);
        return folder;
    }

    static FakeService NewEnvironment()
    {
        var fake = new FakeService();
        fake.Add("appmodule", AppId, "name", "Sales Hub", "uniquename", "pidev_SalesHub");
        fake.Add("appmodule", OtherAppId, "name", "Service Hub", "uniquename", "pidev_ServiceHub");
        fake.Add("entity", ContactId, "logicalname", "contact");
        fake.Add("entity", AccountId, "logicalname", "account");
        fake.Add("entity", Guid.NewGuid(), "logicalname", "incident");
        fake.Add("webresource", QuickTaskJs, "name", "pidev_/quick-task/command.js");
        fake.Add("webresource", AccountJs, "name", "pidev_/account-tools/command.js");
        fake.Add("solution", SolutionId, "friendlyname", "Pi dev", "uniquename", "pidev_core", "ismanaged", false, "isvisible", true);
        fake.Add("solutioncomponentdefinition", Guid.NewGuid(), "primaryentityname", "appaction", "solutioncomponenttype", fake.AppActionComponentType);
        return fake;
    }

    static TargetApp App => new TargetApp { Id = AppId, Name = "Sales Hub", UniqueName = "pidev_SalesHub" };

    static TargetSolution Solution => new TargetSolution { Id = SolutionId, Name = "Pi dev", UniqueName = "pidev_core" };

    static void ManifestChecks()
    {
        var repo = NewRepo(Manifest);
        var manifest = DeployManifest.Load(repo);
        Check(manifest.Prefix == "pidev" && manifest.WebResources.Count == 2 && manifest.Commands.Count == 5, "deploy.json read: prefix, web resources, commands");
        var quick = manifest.Commands[0];
        Check(quick.Feature == "quick-task" && quick.UniqueName == "pidev_quicktask_open" && quick.Label == "Quick task" && quick.Table == "contact"
              && quick.LocationValue == 0 && quick.Library == "pidev_/quick-task/command.js" && quick.Function == "QuickTask.open"
              && quick.Parameters.Count == 1 && (string)quick.Parameters[0] == "PrimaryControl" && quick.Problems.Count == 0, "command fields read");
        Check(manifest.Commands[1].LocationValue == 1 && manifest.Commands[1].Icon == "$clientsvg:Merge", "grid location and optional icon");
        var broken = manifest.Commands[4];
        Check(broken.Problems.Any(p => p.Contains("ribbon")) && broken.Problems.Any(p => p.Contains("isn't a JavaScript function name")), "bad location and function name reported: " + string.Join(" ", broken.Problems));
        Check(manifest.Commands[3].Problems.Count == 0 && manifest.Commands[3].Warnings.Any(w => w.Contains("isn't in the webResources")), "library not built by the repo: a warning only");

        var picked = Path.Combine(repo, "dist");
        Check(DeployManifest.RepoFolderOf(picked) == repo && DeployManifest.RepoFolderOf(picked + Path.DirectorySeparatorChar) == repo
              && DeployManifest.RepoFolderOf(repo) == repo, "dist folder picked: the repo above it is used");
        Check(DeployManifest.Load(picked).Commands.Count == 5 && DeployManifest.Load(picked).RepoFolder == repo, "deploy.json read from the dist folder too");
        Throws<FileNotFoundException>(() => DeployManifest.Load(NewRepo(null)), "no deploy.json: asks to build first", e => e.Message.Contains("Run the build"));
        Throws<InvalidDataException>(() => DeployManifest.Parse("{ not json"), "broken JSON reported");
        Throws<InvalidDataException>(() => DeployManifest.Parse("{\"prefix\":\"x\"}"), "no commands list reported");

        var odd = DeployManifest.Parse(@"{""prefix"":""pidev"",""commands"":[
            {""$type"":""System.IO.FileInfo, mscorlib"",""uniqueName"":""other_x"",""label"":""A"",""table"":""Contact"",""location"":""Form"",""library"":""l.js"",""function"":""f""},
            {""uniqueName"":""pidev_dup"",""label"":""B"",""table"":""contact"",""location"":""grid"",""library"":""l.js"",""function"":""f""},
            {""uniqueName"":""pidev_dup"",""label"":""C"",""table"":""contact"",""location"":""grid"",""library"":""l.js"",""function"":""f""},
            {""label"":""No name""},
            ""text""]}");
        Check(odd.Commands[0].Problems.Count == 0 && odd.Commands[0].Table == "contact" && odd.Commands[0].LocationValue == 0, "$type ignored, table and location case ignored");
        Check(odd.Commands[0].Warnings.Any(w => w.Contains("prefix pidev_")), "unique name without the prefix: warning");
        Check(odd.Commands[1].Problems.Any(p => p.Contains("used by 2 commands")) && odd.Commands[2].Problems.Count == 1, "duplicate unique names reported");
        Check(odd.Commands[3].Problems.Count >= 5 && odd.Commands[4].Problems.Single() == "Not an object.", "incomplete entries reported, the others kept");
    }

    static void MappingChecks()
    {
        var manifest = DeployManifest.Parse(Manifest);
        var quick = manifest.Commands[0];
        string problem;
        var parameters = CommandParameters.ToJson(quick.Parameters, null, out problem);
        Check(parameters == "[{\"type\":5}]" && problem == null, "PrimaryControl stored as [{\"type\":5}]");
        Check(CommandParameters.ToJson(manifest.Commands[1].Parameters, null, out problem) == "[{\"type\":12}]", "SelectedControl stored as [{\"type\":12}]");
        Check(CommandParameters.ToJson(new List<Newtonsoft.Json.Linq.JToken>(), null, out problem) == "[]", "no parameters: []");
        var raw = new List<Newtonsoft.Json.Linq.JToken> { Newtonsoft.Json.Linq.JToken.Parse("{\"type\":7,\"value\":\"x\"}"), "PrimaryControl" };
        Check(CommandParameters.ToJson(raw, null, out problem) == "[{\"type\":7,\"value\":\"x\"},{\"type\":5}]", "raw parameter objects kept as is");
        var unknown = new List<Newtonsoft.Json.Linq.JToken> { "PrimaryEntityTypeName" };
        Check(CommandParameters.ToJson(unknown, null, out problem) == null && problem.Contains("Copy parameter format"), "unknown parameter: asks to copy a format");
        var copied = new[] { new ParameterFormat { Parameters = "PrimaryEntityTypeName", Json = "[ {\"type\": 2} ]", Source = "x" } };
        Check(CommandParameters.ToJson(unknown, copied, out problem) == "[{\"type\":2}]", "copied format used for that exact list");
        var overridePrimary = new[] { new ParameterFormat { Parameters = "PrimaryControl", Json = "[{\"type\":5,\"value\":null}]", Source = "x" } };
        Check(CommandParameters.ToJson(quick.Parameters, overridePrimary, out problem) == "[{\"type\":5,\"value\":null}]", "a copied format wins over the known one");
        Check(CommandParameters.AreSame("[ {\"type\": 5} ]", "[{\"type\":5}]") && CommandParameters.AreSame(null, "[]") && !CommandParameters.AreSame("[{\"type\":5}]", "[{\"type\":12}]"), "parameters compared as JSON");

        var fields = CommandPlanner.Desired(quick, AppId, "Sales Hub", ContactId, QuickTaskJs, parameters);
        var e = new CommandPlan { Fields = fields }.ToCreate();
        Check(e.LogicalName == "appaction" && e.GetAttributeValue<string>("uniquename") == "pidev_quicktask_open" && e.GetAttributeValue<string>("name") == "pidev_quicktask_open", "unique name and name");
        Check(e.GetAttributeValue<string>("buttonlabeltext") == "Quick task", "label in buttonlabeltext");
        Check(e.GetAttributeValue<OptionSetValue>("context").Value == 1 && e.GetAttributeValue<string>("contextvalue") == "contact"
              && e.GetAttributeValue<EntityReference>("contextentity").LogicalName == "entity" && e.GetAttributeValue<EntityReference>("contextentity").Id == ContactId, "bound to the table: context 1, contextvalue, contextentity");
        Check(e.GetAttributeValue<OptionSetValue>("location").Value == 0 && e.GetAttributeValue<OptionSetValue>("type").Value == 0 && e.GetAttributeValue<OptionSetValue>("origin").Value == 0, "form location, standard button, default origin");
        Check(e.GetAttributeValue<OptionSetValue>("onclickeventtype").Value == 2 && e.GetAttributeValue<EntityReference>("onclickeventjavascriptwebresourceid").Id == QuickTaskJs
              && e.GetAttributeValue<string>("onclickeventjavascriptfunctionname") == "QuickTask.open" && e.GetAttributeValue<string>("onclickeventjavascriptparameters") == "[{\"type\":5}]", "JavaScript action: library, function, parameters");
        Check(e.GetAttributeValue<EntityReference>("appmoduleid").Id == AppId && e.GetAttributeValue<bool>("hidden") == false && e.GetAttributeValue<decimal>("sequence") == 100m, "bound to the app, visible, order 100");
        var grid = new CommandPlan { Fields = CommandPlanner.Desired(manifest.Commands[1], AppId, "Sales Hub", AccountId, AccountJs, "[{\"type\":12}]") }.ToCreate();
        Check(grid.GetAttributeValue<OptionSetValue>("location").Value == 1 && grid.GetAttributeValue<string>("fonticon") == "$clientsvg:Merge", "grid: main grid location, icon");
        Check(CommandService.PublishXml(AppId) == $"<importexportxml><appmodules><appmodule>{AppId:D}</appmodule></appmodules></importexportxml>", "publish XML names the app module id");
    }

    static void StateChecks()
    {
        var fake = NewEnvironment();
        var manifest = DeployManifest.Parse(Manifest);
        var service = new CommandService(fake);
        var plans = CommandPlanner.Plan(manifest, service.ReadFacts(manifest, App, null));
        Func<string> States = () => string.Join(",", plans.Select(p => p.State));
        Check(plans[0].State == CommandState.Missing && plans[1].State == CommandState.Missing && plans[2].State == CommandState.Missing, "nothing in the app yet: missing: " + States());
        Check(plans[3].State == CommandState.WebResourceMissing && plans[3].Reason.Contains("pidev_/case-tools/command.js"), "library not in the environment: web resource missing");
        Check(plans[4].State == CommandState.Invalid && !plans[4].CanPublish, "broken entry: invalid, never published");

        // Create two, then compare again
        service.Apply(plans[0], Solution);
        service.Apply(plans[1], Solution);
        plans = CommandPlanner.Plan(manifest, service.ReadFacts(manifest, App, null));
        Check(plans[0].State == CommandState.UpToDate && plans[1].State == CommandState.UpToDate && plans[0].Changes.Count == 0, "created commands are up to date: " + States());

        // Changed in the command designer: label, function, library, order
        var quick = fake.Records.Single(r => r.LogicalName == "appaction" && r.GetAttributeValue<string>("uniquename") == "pidev_quicktask_open");
        quick["buttonlabeltext"] = "Quick Task (old)";
        quick["onclickeventjavascriptfunctionname"] = "QuickTask.openOld";
        quick["onclickeventjavascriptwebresourceid"] = new EntityReference("webresource", AccountJs);
        quick["onclickeventjavascriptparameters"] = "[ {\"type\": 5} ]";
        quick["sequence"] = 30m;
        plans = CommandPlanner.Plan(manifest, service.ReadFacts(manifest, App, null));
        var diff = plans[0];
        Check(diff.State == CommandState.Different && diff.Changes.Count == 3, "different, field by field: " + string.Join("; ", diff.Changes));
        Check(diff.Changes.Any(c => c.Field == "buttonlabeltext" && c.Old == "Quick Task (old)" && c.New == "Quick task"), "label change shown old -> new");
        Check(diff.Changes.Any(c => c.Field == "onclickeventjavascriptwebresourceid" && c.Old == "pidev_/account-tools/command.js" && c.New == "pidev_/quick-task/command.js"), "library change shown by name");
        Check(diff.Changes.All(c => c.Field != "sequence" && c.Field != "onclickeventjavascriptparameters"), "order kept when deploy.json has none; same parameters with other spacing");
        var update = diff.ToUpdate();
        Check(update.Id == quick.Id && update.Attributes.Keys.OrderBy(k => k).SequenceEqual(new[] { "buttonlabeltext", "onclickeventjavascriptfunctionname", "onclickeventjavascriptwebresourceid" }), "update holds only the fields that differ");

        // Same unique name in another app, and a managed command
        fake.Add("appaction", Guid.NewGuid(), "uniquename", "pidev_accounttools_score", "appmoduleid", new EntityReference("appmodule", OtherAppId) { Name = "Service Hub" }, "ismanaged", false);
        var merge = fake.Records.Single(r => r.LogicalName == "appaction" && r.GetAttributeValue<string>("uniquename") == "pidev_accounttools_merge");
        merge["ismanaged"] = true;
        plans = CommandPlanner.Plan(manifest, service.ReadFacts(manifest, App, null));
        Check(plans[2].State == CommandState.Blocked && plans[2].Reason.Contains("Service Hub"), "unique name used by another app: blocked");
        Check(plans[1].State == CommandState.Blocked && plans[1].Reason.Contains("managed"), "managed command: blocked");
        merge["ismanaged"] = false;

        var noTable = DeployManifest.Parse(Manifest.Replace("\"table\": \"contact\"", "\"table\": \"pidev_gone\""));
        Check(CommandPlanner.Plan(noTable.Commands[0], service.ReadFacts(noTable, App, null)).State == CommandState.TableMissing, "table not in the environment: table missing");
        Check(fake.Log.All(l => !l.StartsWith("DELETE")), "nothing deleted");
    }

    static void PublishChecks()
    {
        var fake = NewEnvironment();
        var manifest = DeployManifest.Parse(Manifest);
        var service = new CommandService(fake);
        var preview = CommandPlanner.Plan(manifest, service.ReadFacts(manifest, App, null)).Where(p => p.CanPublish).ToList();
        Check(preview.Count == 3, "three commands to publish");

        var summary = CommandPublisher.Publish(fake, manifest, App, Solution, null, preview);
        Check(summary.Results.All(r => r.Written) && summary.AppPublished, "created and the app published");
        var create = fake.Requests.OfType<CreateRequest>().First();
        Check((string)create.Parameters["SolutionUniqueName"] == "pidev_core", "created in the solution picked (SolutionUniqueName)");
        Check(fake.Log.Count(l => l.StartsWith("publish")) == 1 && fake.Log.Last() == "publish " + CommandService.PublishXml(AppId), "app published once, after the writes");

        // An existing command outside the solution: updated, then added to the solution
        var outside = fake.Records.Single(r => r.GetAttributeValue<string>("uniquename") == "pidev_quicktask_open");
        fake.Records.RemoveAll(r => r.LogicalName == "solutioncomponent" && (Guid)r["objectid"] == outside.Id);
        outside["buttonlabeltext"] = "Old label";
        fake.Log.Clear();
        preview = CommandPlanner.Plan(manifest, service.ReadFacts(manifest, App, null)).Where(p => p.CanPublish).ToList();
        summary = CommandPublisher.Publish(fake, manifest, App, Solution, null, preview);
        Check(fake.Log.SequenceEqual(new[] { "update buttonlabeltext", $"add {outside.Id} type 80 to pidev_core", "publish " + CommandService.PublishXml(AppId) }),
            "update only the label, add to the solution (type from solutioncomponentdefinition), publish: " + string.Join(" | ", fake.Log));
        Check(summary.Results.Single().Message.Contains("Added to pidev_core"), "result says it was added to the solution");

        // Changed by someone between the preview and the publish: skipped
        outside["buttonlabeltext"] = "Old label";
        preview = CommandPlanner.Plan(manifest, service.ReadFacts(manifest, App, null)).Where(p => p.CanPublish).ToList();
        outside["onclickeventjavascriptfunctionname"] = "Someone.else";
        fake.Log.Clear();
        summary = CommandPublisher.Publish(fake, manifest, App, Solution, null, preview);
        Check(!summary.Results.Single().Written && summary.Results.Single().Message.Contains("changed since the preview") && fake.Log.Count == 0, "changed since the preview: skipped, nothing written, app not published");

        // One failure doesn't stop the others
        var fresh = NewEnvironment();
        fresh.FailCreate = e => e.GetAttributeValue<string>("uniquename") == "pidev_accounttools_merge" ? new InvalidOperationException("Principal user is missing prvCreateappaction privilege") : null;
        var freshService = new CommandService(fresh);
        preview = CommandPlanner.Plan(manifest, freshService.ReadFacts(manifest, App, null)).Where(p => p.CanPublish).ToList();
        summary = CommandPublisher.Publish(fresh, manifest, App, Solution, null, preview);
        Check(summary.Results.Count(r => r.Written) == 2 && summary.Results.Single(r => !r.Written).Message.Contains("prvCreateappaction") && summary.AppPublished, "a refused command is reported, the others written, the app published");
        Check(fake.Log.Concat(fresh.Log).All(l => !l.StartsWith("DELETE")), "never deletes");
    }

    static void EnvironmentChecks()
    {
        var settings = new Settings();
        var asked = 0;
        var refusals = new List<string>();
        Func<EnvironmentAnswer, Func<string, string, EnvironmentAnswer>> answer = a => (n, u) => { asked++; return a; };

        Check(!EnvironmentGuard.IsAllowed(settings, "https://contoso.crm.dynamics.com", "Contoso", "PROD", answer(EnvironmentAnswer.DevOrTest), refusals.Add)
              && asked == 0 && refusals.Last().Contains("production"), "environment labelled PROD refused without asking");
        Check(!EnvironmentGuard.IsAllowed(settings, "https://contoso-uat.crm.dynamics.com/", "Contoso UAT", null, answer(EnvironmentAnswer.Production), refusals.Add)
              && asked == 1, "answered production: refused");
        Check(!EnvironmentGuard.IsAllowed(settings, "https://CONTOSO-UAT.crm.dynamics.com", "Contoso UAT", null, answer(EnvironmentAnswer.DevOrTest), refusals.Add)
              && asked == 1, "production answer remembered (address case and slash ignored): refused without asking again");
        Check(EnvironmentGuard.IsAllowed(settings, "https://contoso-dev.crm.dynamics.com", "Contoso DEV", "Dev", answer(EnvironmentAnswer.DevOrTest), refusals.Add) && asked == 2, "answered dev or test: allowed");
        Check(EnvironmentGuard.IsAllowed(settings, "https://contoso-dev.crm.dynamics.com", "Contoso DEV", "Dev", answer(EnvironmentAnswer.Production), refusals.Add) && asked == 2, "dev answer remembered");
        Check(!EnvironmentGuard.IsAllowed(settings, "https://contoso-test.crm.dynamics.com", "Contoso TEST", null, answer(EnvironmentAnswer.Cancel), refusals.Add)
              && settings.GetEnvironmentType("https://contoso-test.crm.dynamics.com") == null, "cancel: nothing written, nothing remembered");
        Check(!EnvironmentGuard.IsAllowed(settings, null, "Unknown", null, answer(EnvironmentAnswer.DevOrTest), refusals.Add) && refusals.Last().Contains("address"), "unknown address refused");
    }

    static void Pump(int ms)
    {
        var end = DateTime.Now.AddMilliseconds(ms);
        while (DateTime.Now < end)
        {
            Application.DoEvents();
            Thread.Sleep(20);
        }
    }

    /// <summary>Screenshot of a window from the X display (DrawToBitmap draws nothing under Mono)</summary>
    static void Shot(Form f, string path)
    {
        if (path == null || !Environment.UserInteractive) return;
        // On Windows the window is copied from the screen: it must be in front of the other windows while it is copied
        var topMost = f.TopMost;
        f.TopMost = true;
        f.Activate();
        Pump(400);
        var b = f.Bounds;
        if (Environment.OSVersion.Platform == PlatformID.Win32NT)
        {
            try
            {
                var dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                using (var bitmap = new Bitmap(b.Width, b.Height))
                using (var g = Graphics.FromImage(bitmap))
                {
                    g.CopyFromScreen(b.Location, Point.Empty, b.Size);
                    bitmap.Save(path, ImageFormat.Png);
                }
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                Console.WriteLine("WARN skipping screenshot (headless session): " + ex.Message);
            }

            f.TopMost = topMost;
            return;
        }

        f.TopMost = topMost;

        using (var p = System.Diagnostics.Process.Start("import", $"-window root -crop {b.Width}x{b.Height}+{b.X}+{b.Y} +repage \"{path}\""))
        {
            p.WaitForExit();
        }
    }

    static T Place<T>(T f) where T : Form
    {
        f.StartPosition = FormStartPosition.Manual;
        f.Location = new Point(10, 10);
        return f;
    }

    static IEnumerable<T> FindAll<T>(Control root) where T : Control
    {
        foreach (Control child in root.Controls)
        {
            if (child is T match) yield return match;
            foreach (var nested in FindAll<T>(child)) yield return nested;
        }
    }

    static bool ShownInParent(Control child)
    {
        for (var c = child; c != null; c = c.Parent)
        {
            if (!c.Visible) return false;
        }
        return true;
    }

    static void UiChecks(string shots)
    {
        var fake = NewEnvironment();
        var manifest = DeployManifest.Parse(Manifest);
        var service = new CommandService(fake);
        // One command up to date, one different, the rest missing or with problems
        service.Apply(CommandPlanner.Plan(manifest.Commands[2], service.ReadFacts(manifest, App, null)), Solution);
        service.Apply(CommandPlanner.Plan(manifest.Commands[1], service.ReadFacts(manifest, App, null)), Solution);
        fake.Records.Single(r => r.GetAttributeValue<string>("uniquename") == "pidev_accounttools_merge")["buttonlabeltext"] = "Merge";

        var form = Place(new Form { Width = 1200, Height = 700, Text = "XrmToolBox - Command Buttons" });
        var control = new CommandButtonsControl { Dock = DockStyle.Fill };
        form.Controls.Add(control);
        form.Show();
        Pump(300);
        // The screen starts from an empty state here, so the check doesn't depend on the repo folder saved on this computer
        control.LoadForTests(fake, null, null, null);
        Pump(100);
        var stepper = FindAll<StepperBar>(control).Single();
        var footer = FindAll<FooterBar>(control).Single();
        Check(stepper.Current == 0 && !footer.Back.Visible && footer.Primary.Visible, "guided shell starts on step 0 without Back button");
        Check(control.StartPageShown && control.GuidanceText.Contains("Choose the repo folder"), "start page shown before a repo folder is picked: " + control.GuidanceText);
        var menuItems = control.List.ContextMenuStrip.Items.OfType<ToolStripItem>().ToList();
        Check(menuItems.Count > 0 && menuItems.All(i => !string.IsNullOrWhiteSpace(i.ToolTipText)), "list menu items have tooltips");
        Shot(form, shots == null ? null : Path.Combine(shots, "0-start.png"));

        control.LoadForTests(fake, NewRepo(Manifest), App, Solution);
        Pump(300);
        Check(stepper.Current == 2 && !control.StartPageShown && ShownInParent(control.List) && control.List.Items.Count == 5, "review step shown and five commands listed");
        Check(FindAll<StatTile>(control).Count() == 4, "four summary StatTiles shown on Review");
        Check(string.Join(",", control.Plans.Select(p => p.State)) == "Missing,Different,UpToDate,WebResourceMissing,Invalid", "states: " + string.Join(",", control.Plans.Select(p => p.State)));
        Check(control.Selected.Select(p => p.Command.UniqueName).SequenceEqual(new[] { "pidev_quicktask_open", "pidev_accounttools_merge" }), "missing and different ones ticked");
        control.List.Items[4].Checked = true;
        control.List.Items[2].Checked = true;
        Pump(50);
        Check(!control.List.Items[4].Checked && !control.List.Items[2].Checked, "up to date and broken commands can't be ticked: " + control.List.Items[4].Checked + control.List.Items[2].Checked);
        control.List.Items[1].Selected = true;
        Pump(100);
        Check(control.DetailsText.Contains("Label: Merge -> Merge duplicates"), "bottom pane shows the differences: " + control.DetailsText.Split('\n').FirstOrDefault(l => l.Contains("Label")));
        Shot(form, shots == null ? null : Path.Combine(shots, "1-commands.png"));

        using (var preview = Place(new PublishPreviewDialog(control.Selected, "Contoso DEV", "https://contoso-dev.crm.dynamics.com", App, Solution)))
        {
            preview.Show();
            Pump(200);
            Check(preview.Details.Text.Contains("CREATE  Quick task") && preview.Details.Text.Contains("UPDATE  Merge duplicates") && preview.Details.Text.Contains("Label: Merge -> Merge duplicates"), "preview shows creates and updates field by field");
            Check(preview.BtnPublish.Text == "Publish 2 button(s)", "preview button counts the buttons");
            Shot(preview, shots == null ? null : Path.Combine(shots, "2-preview.png"));
            preview.Close();
        }

        using (var help = Place(new HelpForm("Command Buttons - Help", HelpContent.Topics.Select(t => new KeyValuePair<string, string>(t.Title, t.Body)))))
        {
            help.Show();
            help.SelectTopic("States");
            Pump(300);
            Shot(help, shots == null ? null : Path.Combine(shots, "3-help.png"));
            help.Close();
        }

        Check(fake.Log.All(l => !l.StartsWith("DELETE")), "the screen never deletes");
        form.Close();

        // At 1000 px the guided header and footer must fit cleanly without overlapping or clipping
        var narrow = Place(new Form { Width = 1000, Height = 700 });
        var narrowControl = new CommandButtonsControl { Dock = DockStyle.Fill };
        narrow.Controls.Add(narrowControl);
        narrow.Show();
        narrow.PerformLayout();
        narrowControl.PerformLayout();
        Pump(200);
        var nHeader = FindAll<HeaderBar>(narrowControl).Single();
        var nStepper = FindAll<StepperBar>(narrowControl).Single();
        var nFooter = FindAll<FooterBar>(narrowControl).Single();
        Check(nStepper.Right <= nHeader.Chip.Left, "stepper fits before env chip at 1000 px");
        Check(nHeader.Chip.Right <= nHeader.Help.Left && nHeader.Help.Right <= nHeader.More.Left && nHeader.More.Right <= nHeader.ClientSize.Width, "header controls fit inside 1000 px width");
        Check(nFooter.Primary.Right <= nFooter.ClientSize.Width, "footer primary button fits inside 1000 px width");
        narrow.Close();
    }

    /// <summary>A screen with the fixture of the list: one up to date, one different, one missing, one with a web resource missing and one with a problem</summary>
    static Form ListScreen(int width, int height, string manifest, out CommandButtonsControl control, out FakeService fake)
    {
        fake = NewEnvironment();
        var parsed = DeployManifest.Parse(manifest);
        var service = new CommandService(fake);
        service.Apply(CommandPlanner.Plan(parsed.Commands[2], service.ReadFacts(parsed, App, null)), Solution);
        service.Apply(CommandPlanner.Plan(parsed.Commands[1], service.ReadFacts(parsed, App, null)), Solution);
        fake.Records.Single(r => r.GetAttributeValue<string>("uniquename") == "pidev_accounttools_merge")["buttonlabeltext"] = "Merge";

        var form = Place(new Form { Width = width, Height = height, Text = "XrmToolBox - Command Buttons" });
        control = new CommandButtonsControl { Dock = DockStyle.Fill };
        form.Controls.Add(control);
        form.Show();
        Pump(300);
        control.LoadForTests(fake, NewRepo(manifest), App, Solution);
        Pump(300);
        return form;
    }

    /// <summary>Sets the grouping (index of the drop-down: None, Table, Feature, State) and the up-to-date toggle, as a user does</summary>
    static void SetView(CommandButtonsControl control, int groupIndex, bool upToDate)
    {
        var view = control.ViewStrip;
        ((ToolStripComboBox)view.Items["groupBy"]).SelectedIndex = groupIndex;
        var toggle = (ToolStripButton)view.Items["showUpToDate"];
        if (toggle.Checked != upToDate) toggle.PerformClick();
        Pump(50);
    }

    static string Headers(ListView list) => string.Join("|", list.Groups.Cast<ListViewGroup>().Select(g => g.Header));

    static string Labels(ListView list) => string.Join("|", list.Items.Cast<ListViewItem>().Select(i => i.Text));

    static ListViewItem Row(ListView list, string label) => list.Items.Cast<ListViewItem>().Single(i => i.Text == label);

    static string[] Lines(string text) => (text ?? string.Empty).Replace("\r", string.Empty).Split('\n');

    static void SelectItem(ListView list, string label)
    {
        foreach (ListViewItem item in list.Items) item.Selected = item.Text == label;
        Pump(50);
    }

    /// <summary>Clicks a column heading as a user does: the same column flips the order, a new column sorts ascending</summary>
    static void ClickHeader(ListView list, int column)
    {
        typeof(ListView).GetMethod("OnColumnClick", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(list, new object[] { new ColumnClickEventArgs(column) });
        Pump(50);
    }

    /// <summary>Sends a key to the filter box's text box, as typing Esc does</summary>
    static void RaiseKeyDown(TextBox box, Keys key)
    {
        typeof(Control).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(box, new object[] { new KeyEventArgs(key) });
    }

    /// <summary>Passes a shortcut to the screen as the window does, and returns whether the screen handled it</summary>
    static bool CallProcessCmdKey(Control control, Keys keys)
    {
        var args = new object[] { System.Windows.Forms.Message.Create(IntPtr.Zero, 0x0100, IntPtr.Zero, IntPtr.Zero), keys };
        return (bool)typeof(Control).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(control, args);
    }

    /// <summary>True when the rows of each group are in the order of their labels (descending when asked)</summary>
    static bool SortedWithinGroups(ListView list, bool descending)
    {
        var items = list.Items.Cast<ListViewItem>().ToList();
        foreach (var group in items.Select(i => i.Group).Distinct())
        {
            var labels = items.Where(i => i.Group == group).Select(i => i.Text).ToList();
            var expected = labels.OrderBy(t => t, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (descending) expected.Reverse();
            if (!labels.SequenceEqual(expected)) return false;
        }

        return true;
    }

    static void ListChecks()
    {
        CommandButtonsControl control;
        FakeService fake;
        using (var form = ListScreen(1200, 700, Manifest, out control, out fake))
        {
            var view = control.ViewStrip;
            var list = control.List;
            var filter = (ToolStripTextBox)view.Items["filter"];
            var untipped = view.Items.Cast<ToolStripItem>().Where(i => !(i is ToolStripSeparator) && string.IsNullOrWhiteSpace(i.ToolTipText)).Select(i => i.Text).ToList();
            Check(view.Items.Count >= 6 && untipped.Count == 0 && !string.IsNullOrWhiteSpace(filter.ToolTipText), "every view-strip item has a tooltip: " + string.Join(", ", untipped));

            // Group by: headings with counts, in order; each row under its own heading
            SetView(control, 2, true);
            Check(Headers(list) == "account-tools (2)|broken (1)|case-tools (1)|quick-task (1)", "group by Feature: headings with counts: " + Headers(list));
            Check(list.Items.Cast<ListViewItem>().All(i => i.Group != null && i.Group.Header.StartsWith(((CommandPlan)i.Tag).Command.Feature + " (")), "every row sits under the heading of its feature");
            SetView(control, 1, true);
            Check(Headers(list) == "account (2)|contact (2)|incident (1)", "group by Table: headings with counts: " + Headers(list));
            SetView(control, 3, true);
            Check(Headers(list) == "Problem in deploy.json (1)|Web resource missing (1)|Missing (1)|Different (1)|Up to date (1)", "group by State: problems first: " + Headers(list));
            SetView(control, 0, true);
            Check(list.Groups.Count == 0 && !list.ShowGroups && list.Items.Count == 5, "group by None: one flat list of five rows");

            // Hide up-to-date
            SetView(control, 2, false);
            Check(list.Items.Count == 4 && list.Items.Cast<ListViewItem>().All(i => i.SubItems[5].Text != "Up to date") && control.CountText == "Showing 4 of 5",
                "hide up-to-date: four of five rows shown: " + control.CountText);
            SetView(control, 2, true);
            Check(list.Items.Count == 5 && control.CountText == string.Empty, "show up-to-date again: five rows, no count label");

            // Filter: narrows, ignores case, Esc clears, the clear button goes
            filter.Text = "merge";
            Pump(400);
            Check(list.Items.Count == 1 && list.Items[0].Text == "Merge duplicates" && control.CountText.StartsWith("Showing 1 of 5", StringComparison.Ordinal), "filter narrows the rows: " + control.CountText);
            filter.Text = "ACCOUNT";
            Pump(400);
            Check(list.Items.Count == 2, "filter ignores case and matches the table: " + list.Items.Count + " row(s)");
            filter.Text = "score";
            Pump(400);
            RaiseKeyDown(filter.TextBox, Keys.Escape);
            Pump(400);
            Check(filter.Text == string.Empty && list.Items.Count == 5 && !((ToolStripButton)view.Items["clearFilter"]).Visible, "Esc clears the filter and all rows come back");
            form.Activate();
            Pump(100);
            var handled = CallProcessCmdKey(control, Keys.Control | Keys.F);
            Pump(100);
            Check(handled && control.FilterFocused, "Ctrl+F focuses the filter");

            // Sort: State by its order (problems first), Button as text, ascending then descending
            SetView(control, 0, true);
            ClickHeader(list, 5);
            Check(Labels(list) == "Broken|Escalate|Quick task|Merge duplicates|Score account", "sort by State ascending: problems first: " + Labels(list));
            ClickHeader(list, 5);
            Check(Labels(list) == "Score account|Merge duplicates|Quick task|Escalate|Broken" && list.Columns[5].Text.EndsWith("▼"), "State again: descending, arrow down: " + Labels(list));
            ClickHeader(list, 0);
            Check(Labels(list) == "Broken|Escalate|Merge duplicates|Quick task|Score account" && list.Columns[0].Text.EndsWith("▲") && list.Columns[5].Text == "State",
                "sort by Button ascending: arrow up, the State arrow goes: " + Labels(list));
            ClickHeader(list, 0);
            Check(Labels(list) == "Score account|Quick task|Merge duplicates|Escalate|Broken" && list.Columns[0].Text.EndsWith("▼"), "Button again: descending: " + Labels(list));
            filter.Text = "tools";
            Pump(400);
            Check(Labels(list) == "Score account|Merge duplicates|Escalate", "the sort survives the filter: " + Labels(list));
            filter.Text = string.Empty;
            Pump(400);

            // Sorting works within the groups, and the sort survives a regroup and a Reload
            SetView(control, 2, true);
            Check(SortedWithinGroups(list, true), "sorted within each Feature group (descending)");
            ClickHeader(list, 0);
            Check(SortedWithinGroups(list, false), "sorted within each Feature group (ascending)");
            SetView(control, 1, true);
            Check(SortedWithinGroups(list, false) && list.Columns[0].Text.EndsWith("▲"), "sort survives a regroup: " + Headers(list));
            control.LoadForTests(fake, NewRepo(Manifest), App, Solution);
            Pump(200);
            Check(SortedWithinGroups(list, false) && list.Columns[0].Text.EndsWith("▲") && list.Items.Count == 5, "sort survives a Reload");

            // Ticks: kept by name across the filter, a regroup and the hidden rows; the footer count and the Selected hook agree
            SetView(control, 0, true);
            var publish = FindAll<FooterBar>(control).Single().Primary;
            Func<string> ticks = () => string.Join(",", control.Selected.Select(p => p.Command.UniqueName));
            Check(ticks() == "pidev_quicktask_open,pidev_accounttools_merge", "missing and different ticked: " + ticks());
            Check(publish.Text == "Next (2)", "primary button counts the ticks: " + publish.Text);
            filter.Text = "merge";
            Pump(400);
            Check(list.Items.Count == 1 && ticks() == "pidev_quicktask_open,pidev_accounttools_merge" && publish.Text == "Next (2)",
                "a ticked row hidden by the filter still counts: " + publish.Text);
            Check(control.CountText.Contains("1 ticked row is hidden by the filter"), "count label says a ticked row is hidden: " + control.CountText);
            SetView(control, 3, true);
            Check(publish.Text == "Next (2)" && Row(list, "Merge duplicates").Checked, "ticks survive a regroup");
            filter.Text = string.Empty;
            Pump(400);
            Check(Row(list, "Quick task").Checked && Row(list, "Merge duplicates").Checked && control.CountText.IndexOf("hidden", StringComparison.Ordinal) < 0, "ticks after the filter is cleared");
            Row(list, "Merge duplicates").Checked = false;
            Pump(50);
            Check(ticks() == "pidev_quicktask_open" && publish.Text == "Next (1)", "unticking a visible row: " + publish.Text);
            Row(list, "Merge duplicates").Checked = true;
            Pump(50);
            Check(publish.Text == "Next (2)", "ticking it again: " + publish.Text);

            // Side-by-side pane
            SetView(control, 0, true);
            SelectItem(list, "Merge duplicates");
            var left = Lines(control.SideLeftText);
            var right = Lines(control.SideRightText);
            Check(control.SideBySideShown && left.Length == right.Length && left.Contains("Label: Merge") && right.Contains("Label: Merge duplicates") && control.HighlightedRows == 1,
                "different: the app's label beside deploy.json's, one row highlighted: " + control.HighlightedRows);
            Check(control.SummaryText.Contains("(pidev_accounttools_merge)  -  Different (1 field(s))")
                  && control.DetailsText.Contains("Label: Merge -> Merge duplicates") && control.CompareEnabled, "different: summary line kept, comparison window enabled");
            SelectItem(list, "Quick task");
            Check(control.SideBySideShown && Lines(control.SideLeftText)[0] == "(not in the app yet)" && control.HighlightedRows > 0, "missing: the app side says not in the app yet");
            SelectItem(list, "Broken");
            Check(!control.SideBySideShown && control.PlainDetailsText.Contains("ribbon") && !control.CompareEnabled, "problem: plain text, no comparison: " + control.PlainDetailsText);
            SelectItem(list, "Score account");
            Check(control.SideBySideShown && control.SideLeftText == control.SideRightText && control.NoDifferencesShown && control.HighlightedRows == 0 && control.CompareEnabled,
                "up to date: both sides identical, no highlight, note shown");
            foreach (ListViewItem item in list.Items) item.Selected = false;
            Pump(50);
            Check(control.SideLeftText == string.Empty && control.SideRightText == string.Empty && control.DetailsText == string.Empty && control.SummaryText == string.Empty,
                "nothing selected: the pane is empty");

            // The choices are kept in Settings, the filter text is not
            SetView(control, 1, false);
            var saved = Settings.Load();
            Check(saved.GroupBy == ListGrouping.Table && !saved.ShowUpToDate, "group by and hide up-to-date kept in Settings: " + saved.GroupBy + " " + saved.ShowUpToDate);
            SetView(control, 2, true);
            saved = Settings.Load();
            Check(saved.GroupBy == ListGrouping.Feature && saved.ShowUpToDate, "and set back the same way");
        }

        // A row without a feature goes under "(no feature)", last
        using (var form = ListScreen(1200, 700, Manifest.Replace("\"feature\": \"broken\", ", string.Empty), out control, out fake))
        {
            SetView(control, 2, true);
            Check(control.List.Items.Count == 5 && Headers(control.List).EndsWith("|(no feature) (1)"), "a row without a feature goes under (no feature), last: " + Headers(control.List));
        }

        CommandButtonsControl narrowControl;
        FakeService narrowFake;
        using (var narrow = ListScreen(1000, 700, Manifest, out narrowControl, out narrowFake))
        {
            narrow.PerformLayout();
            narrowControl.PerformLayout();
            Pump(200);
            var overflow = narrowControl.ViewStrip.Items.Cast<ToolStripItem>().Where(i => i.Placement == ToolStripItemPlacement.Overflow).Select(i => i.Text).ToList();
            Check(overflow.Count == 0, "no view-strip item overflows at 1000 px: " + string.Join(", ", overflow));

            XrmTools.UI.Theme.KeepInMemory = true;
            try
            {
                foreach (var kind in XrmTools.UI.Theme.ExplicitThemes)
                {
                    XrmTools.UI.Theme.SetTheme(kind, save: false);
                    Application.DoEvents();
                    var expected = XrmTools.UI.Theme.ForKind(kind);
                    Check(narrowControl.BackColor.ToArgb() == expected.Page.ToArgb(), "theme " + kind + " updates CommandButtons Page background");
                    Check(narrowControl.List.BackColor.ToArgb() == expected.Surface.ToArgb(), "theme " + kind + " updates CommandButtons ListView Surface background");
                }
            }
            finally
            {
                XrmTools.UI.Theme.SetTheme(XrmTools.UI.ThemeKind.System, save: false);
            }
        }
    }

    /// <summary>Screenshots of the list for the design review (only when a folder is given)</summary>
    static void ListShots(string shots)
    {
        if (shots == null) return;
        CommandButtonsControl control;
        FakeService fake;
        using (var form = ListScreen(1200, 700, Manifest, out control, out fake))
        {
            SetView(control, 2, true);
            SelectItem(control.List, "Merge duplicates");
            Shot(form, Path.Combine(shots, "list-a-feature-1200x700.png"));
        }

        using (var form = ListScreen(1000, 700, Manifest, out control, out fake))
        {
            SetView(control, 2, true);
            SelectItem(control.List, "Merge duplicates");
            Shot(form, Path.Combine(shots, "list-a-feature-1000x700.png"));
        }

        using (var form = ListScreen(1200, 700, Manifest, out control, out fake))
        {
            SetView(control, 2, false);
            ((ToolStripTextBox)control.ViewStrip.Items["filter"]).Text = "tool";
            Pump(400);
            ClickHeader(control.List, 0);
            SelectItem(control.List, "Merge duplicates");
            Shot(form, Path.Combine(shots, "list-b-filtered-sorted-1200x700.png"));
        }
    }

    sealed class TestCmdCliInteraction : XrmToolBox.Extensibility.Interfaces.ICliInteraction
    {
        public bool NonInteractive { get; set; }
        public bool AutoConfirm { get; set; }
        public bool IsInputRedirected { get; set; }
        public XrmToolBox.Extensibility.Interfaces.CliOutputFormat OutputFormat { get; set; } = XrmToolBox.Extensibility.Interfaces.CliOutputFormat.Table;
        public TextReader Input { get; set; } = new StringReader(string.Empty);
        public TextWriter Output { get; set; } = new StringWriter();
        public TextWriter Error { get; set; } = new StringWriter();
        public void WriteNotice(XrmToolBox.Extensibility.Interfaces.CliNoticeSeverity severity, string message) => Error.WriteLine($"{severity}:{message}");
        public void WritePanel(string title, string content) { }
        public void WriteTable(IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string>> rows) { }
        public void WriteDiff(string title, string oldText, string newText, string oldLabel = "environment", string newLabel = "local") { }
        public void WriteObject(object jsonPayload, IEnumerable<KeyValuePair<string, string>> tableFields = null)
            => Output.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(jsonPayload));
        public void ReportProgress(string message, int? percent = null) { }
        public string PromptText(string prompt, string defaultValue = null, bool required = false) => defaultValue;
        public string PromptSecret(string prompt) => null;
        public bool Confirm(string title, string message, IEnumerable<string> details = null, string confirmLabel = null, string cancelLabel = null, bool defaultValue = false) => AutoConfirm;
        public bool ConfirmWithText(string title, string message, string expectedText, IEnumerable<string> details = null, string warning = null) => false;
        public bool ConfirmList(string title, string message, IEnumerable<string> items, string warning = null, string confirmLabel = null) => AutoConfirm;
        public XrmToolBox.Extensibility.Interfaces.CliSelection<T> SelectOne<T>(string title, string prompt, IReadOnlyList<XrmToolBox.Extensibility.Interfaces.CliChoice<T>> choices, int? defaultIndex = null)
        {
            if (NonInteractive && !defaultIndex.HasValue) throw new InvalidOperationException("Unexpected prompt without default.");
            var idx = defaultIndex ?? 0;
            return new XrmToolBox.Extensibility.Interfaces.CliSelection<T> { SelectedIndex = idx, Value = choices[idx].Value };
        }
        public XrmToolBox.Extensibility.Interfaces.CliMultiSelection<T> SelectMany<T>(string title, string prompt, IReadOnlyList<XrmToolBox.Extensibility.Interfaces.CliChoice<T>> choices)
            => new XrmToolBox.Extensibility.Interfaces.CliMultiSelection<T>
            {
                SelectedIndices = Enumerable.Range(0, choices.Count).Where(i => !choices[i].Disabled && choices[i].IsSelected).ToList(),
                Values = choices.Where(c => !c.Disabled && c.IsSelected).Select(c => c.Value).ToList()
            };
    }

    static void CliChecks()
    {
        var previousSettings = Settings.FileOverride;
        var cliSettings = Path.Combine(Path.GetTempPath(), "cb-cli-checks-" + Guid.NewGuid().ToString("N") + ".xml");
        Settings.FileOverride = cliSettings;
        var repo = NewRepo(Manifest);
        try
        {
            var env = NewEnvironment();
            var detail = new McTools.Xrm.Connection.ConnectionDetail(true)
            {
                ConnectionName = "   ",
                OrganizationFriendlyName = "CmdDevOrg",
                WebApplicationUrl = "https://cmd-dev.crm3.dynamics.com"
            };

            // 1. validate using short -r and --json
            var vUi = new TestCmdCliInteraction { NonInteractive = true, OutputFormat = XrmToolBox.Extensibility.Interfaces.CliOutputFormat.Json };
            var vCode = CommandButtonsCliWorkflow.ExecuteAsync(new XrmToolBox.Extensibility.Interfaces.CliExecutionContext
            {
                Command = "validate",
                JsonOutput = true,
                NonInteractive = true,
                OutputFormat = XrmToolBox.Extensibility.Interfaces.CliOutputFormat.Json,
                Options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["r"] = repo },
                Interaction = vUi
            }, CancellationToken.None).GetAwaiter().GetResult();
            Check(vCode == 1 && ((StringWriter)vUi.Output).ToString().Contains("\"CommandCount\":5"),
                "CLI validate accepts -r and outputs manifest JSON cleanly");

            // 2. plan --non-interactive without -a fails cleanly instead of picking arbitrary apps[0]
            var noAppUi = new TestCmdCliInteraction { NonInteractive = true, OutputFormat = XrmToolBox.Extensibility.Interfaces.CliOutputFormat.Json };
            var noAppCode = CommandButtonsCliWorkflow.ExecuteAsync(new XrmToolBox.Extensibility.Interfaces.CliExecutionContext
            {
                Command = "plan",
                Service = env,
                ConnectionDetail = detail,
                JsonOutput = true,
                NonInteractive = true,
                OutputFormat = XrmToolBox.Extensibility.Interfaces.CliOutputFormat.Json,
                Options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["r"] = repo },
                Interaction = noAppUi
            }, CancellationToken.None).GetAwaiter().GetResult();
            Check(noAppCode == 1 && ((StringWriter)noAppUi.Output).ToString().Contains("--app"),
                "CLI plan --non-interactive refuses to guess apps[0] when --app is omitted");

            // 3. plan -a <uniqueName> succeeds
            var planUi = new TestCmdCliInteraction { NonInteractive = true, OutputFormat = XrmToolBox.Extensibility.Interfaces.CliOutputFormat.Json };
            var planCode = CommandButtonsCliWorkflow.ExecuteAsync(new XrmToolBox.Extensibility.Interfaces.CliExecutionContext
            {
                Command = "plan",
                Service = env,
                ConnectionDetail = detail,
                JsonOutput = true,
                NonInteractive = true,
                OutputFormat = XrmToolBox.Extensibility.Interfaces.CliOutputFormat.Json,
                Options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["r"] = repo, ["a"] = "pidev_SalesHub" },
                Interaction = planUi
            }, CancellationToken.None).GetAwaiter().GetResult();
            Check(planCode == 0 && ((StringWriter)planUi.Output).ToString().Contains("pidev_quicktask_open"),
                "CLI plan works with short -r and -a options");

            // 4. publish --non-interactive fails closed (5) on unclassified env without throwing
            var blkUi = new TestCmdCliInteraction { NonInteractive = true, AutoConfirm = true, OutputFormat = XrmToolBox.Extensibility.Interfaces.CliOutputFormat.Json };
            var blkCode = CommandButtonsCliWorkflow.ExecuteAsync(new XrmToolBox.Extensibility.Interfaces.CliExecutionContext
            {
                Command = "publish",
                Service = env,
                ConnectionDetail = detail,
                JsonOutput = true,
                NonInteractive = true,
                AutoConfirm = true,
                OutputFormat = XrmToolBox.Extensibility.Interfaces.CliOutputFormat.Json,
                Options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["r"] = repo, ["a"] = "pidev_SalesHub" },
                Interaction = blkUi
            }, CancellationToken.None).GetAwaiter().GetResult();
            Check(blkCode == 5 && ((StringWriter)blkUi.Output).ToString().Contains("\"Blocked\":true"),
                "CLI publish --non-interactive refuses unclassified env cleanly (exit 5)");

            // 5. publish --env-type dev --solution pidev_core writes commands cleanly
            var pubUi = new TestCmdCliInteraction { NonInteractive = true, AutoConfirm = true, OutputFormat = XrmToolBox.Extensibility.Interfaces.CliOutputFormat.Json };
            var pubCode = CommandButtonsCliWorkflow.ExecuteAsync(new XrmToolBox.Extensibility.Interfaces.CliExecutionContext
            {
                Command = "publish",
                Service = env,
                ConnectionDetail = detail,
                JsonOutput = true,
                NonInteractive = true,
                AutoConfirm = true,
                OutputFormat = XrmToolBox.Extensibility.Interfaces.CliOutputFormat.Json,
                Options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["r"] = repo,
                    ["a"] = "pidev_SalesHub",
                    ["s"] = "pidev_core",
                    ["env-type"] = "dev"
                },
                Interaction = pubUi
            }, CancellationToken.None).GetAwaiter().GetResult();
            Check(pubCode == 0 && ((StringWriter)pubUi.Output).ToString().Contains("\"Written\":3"),
                "CLI publish --env-type dev with -s publishes ready commands cleanly");
        }
        finally
        {
            Settings.FileOverride = previousSettings;
            try { if (File.Exists(cliSettings)) File.Delete(cliSettings); } catch { }
            try { if (Directory.Exists(repo)) Directory.Delete(repo, true); } catch { }
        }
    }
}
