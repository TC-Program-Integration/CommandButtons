using CommandButtons.AppCode;
using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using XrmToolBox.Extensibility.Interfaces;

namespace CommandButtons
{
    /// <summary>
    /// Shares Command Buttons manifest validation, environment planning, confirmation, and publishing with the XrmToolBox CLI.
    /// </summary>
    [PartNotDiscoverable]
    internal static class CommandButtonsCliWorkflow
    {
        public static IReadOnlyList<CliCommandDescriptor> GetCommands()
        {
            return new[]
            {
                new CliCommandDescriptor
                {
                    Name = "validate",
                    Description = "Validate dist/deploy.json without connecting to Dataverse.",
                    RequiresConnection = false,
                    Options = new[]
                    {
                        new CliOptionDescriptor { Name = "repo", ShortName = "r", Description = "Path to repo or dist folder", ValueName = "dir", DefaultValue = "." }
                    },
                    Examples = new[] { "xtb run command-buttons -- validate --repo C:\\repo" }
                },
                new CliCommandDescriptor
                {
                    Name = "plan",
                    Description = "Compare dist/deploy.json commands with a Dataverse model-driven app.",
                    RequiresConnection = true,
                    Options = new[]
                    {
                        new CliOptionDescriptor { Name = "repo", ShortName = "r", Description = "Path to repo or dist folder", ValueName = "dir", DefaultValue = "." },
                        new CliOptionDescriptor { Name = "app", ShortName = "a", Description = "Model-driven app unique name, name, or ID", ValueName = "app" }
                    },
                    Examples = new[] { "xtb run command-buttons -c MyDevOrg -- plan --repo C:\\repo --app my_app" }
                },
                new CliCommandDescriptor
                {
                    Name = "publish",
                    Description = "Interactively pick an app/solution, toggle commands, publish to dev/test, and publish the app.",
                    RequiresConnection = true,
                    Options = new[]
                    {
                        new CliOptionDescriptor { Name = "repo", ShortName = "r", Description = "Path to repo or dist folder", ValueName = "dir", DefaultValue = "." },
                        new CliOptionDescriptor { Name = "app", ShortName = "a", Description = "Model-driven app unique name, name, or ID", ValueName = "app" },
                        new CliOptionDescriptor { Name = "solution", ShortName = "s", Description = "Unmanaged solution unique name, name, or ID", ValueName = "solution" },
                        new CliOptionDescriptor { Name = "env-type", Description = "Classify environment when running non-interactively (dev|prod)", ValueName = "dev|prod" }
                    },
                    Examples = new[] { "xtb run command-buttons -c MyDevOrg -- publish --repo C:\\repo --app my_app --solution MySol" }
                }
            };
        }

        public static async Task<int> ExecuteAsync(CliExecutionContext context, CancellationToken ct)
        {
            var ui = context.Interaction;
            var cmd = string.IsNullOrWhiteSpace(context.Command) ? "validate" : context.Command.Trim().ToLowerInvariant();
            var settings = Settings.Load();
            var passedRepo = context.GetOption("repo", "folder", "r");
            var repo = !string.IsNullOrWhiteSpace(passedRepo)
                ? passedRepo
                : ui.PromptText("Repository folder containing dist/deploy.json", settings.RepoFolder ?? ".", required: true);

            switch (cmd)
            {
                case "validate":
                    return RunValidate(repo, context, ui);
                case "plan":
                case "scan":
                    if (!await context.EnsureConnectedAsync("Connect to Dataverse to inspect app commands.", ct))
                    {
                        EmitConnectionError(context, ui, "Connect to Dataverse to inspect app commands.");
                        return 4;
                    }
                    return RunPlan(repo, settings, context, ui, emitOutput: true, ct: ct) != null ? 0 : (ct.IsCancellationRequested ? 130 : 1);
                case "publish":
                case "push":
                case "apply":
                    if (!await context.EnsureConnectedAsync("Connect to Dataverse to publish command buttons.", ct))
                    {
                        EmitConnectionError(context, ui, "Connect to Dataverse to publish command buttons.");
                        return 4;
                    }
                    return RunPublish(repo, settings, context, ui, ct);
                default:
                    if (context.IsJsonOutput) ui.WriteObject(new { Success = false, Error = $"Unknown command '{cmd}'. Supported: validate, plan, publish." });
                    else ui.WriteNotice(CliNoticeSeverity.Error, $"Unknown command '{cmd}'. Supported: validate, plan, publish.");
                    return 2;
            }
        }

        public static async Task<int> RunInteractiveAsync(CliExecutionContext context, CancellationToken ct)
        {
            var ui = context.Interaction;
            var settings = Settings.Load();
            var passedRepo = context.GetOption("repo", "folder", "r");
            var repo = !string.IsNullOrWhiteSpace(passedRepo)
                ? passedRepo
                : ui.PromptText("Repository folder containing dist/deploy.json", settings.RepoFolder ?? ".", required: true);

            while (!ct.IsCancellationRequested)
            {
                var connLabel = context.GetSafeEnvironmentName("(not connected)");
                var pick = ui.SelectOne(
                    $"=== Command Buttons (CLI Interactive Session) ===\nRepo: {repo}\nConnection: {connLabel}",
                    "Select action",
                    new[]
                    {
                        new CliChoice<string> { Label = "Validate dist/deploy.json", Description = "Offline manifest check", Value = "validate" },
                        new CliChoice<string> { Label = "Plan commands against model-driven app", Description = connLabel, Value = "plan" },
                        new CliChoice<string> { Label = "Select & publish commands + app interactively", Description = "Dev/test only", Value = "publish" },
                        new CliChoice<string> { Label = "Change repository folder", Description = repo, Value = "repo" },
                        new CliChoice<string> { Label = "Connect / switch Dataverse environment", Description = connLabel, Value = "connect" }
                    });

                if (pick.IsCancelled) return 0;

                if (pick.Value == "repo")
                {
                    repo = ui.PromptText("Repository folder containing dist/deploy.json", repo, required: true);
                    continue;
                }

                if (pick.Value == "connect")
                {
                    await context.SwitchConnectionAsync(null, ct);
                    continue;
                }

                if (pick.Value == "validate")
                {
                    RunValidate(repo, context, ui);
                    continue;
                }

                if (!await context.EnsureConnectedAsync("Connect to Dataverse to inspect or publish command buttons.", ct))
                {
                    continue;
                }

                if (pick.Value == "plan")
                {
                    RunPlan(repo, settings, context, ui, emitOutput: true, ct: ct);
                }
                else if (pick.Value == "publish")
                {
                    RunPublish(repo, settings, context, ui, ct);
                }
            }

            return ct.IsCancellationRequested ? 130 : 0;
        }

        private static void EmitConnectionError(CliExecutionContext context, ICliInteraction ui, string message)
        {
            if (context.IsJsonOutput)
            {
                ui.WriteObject(new { Success = false, Connected = false, Error = message });
            }
        }

        private static int RunValidate(string repo, CliExecutionContext context, ICliInteraction ui)
        {
            DeployManifest manifest;
            try
            {
                manifest = DeployManifest.Load(repo);
            }
            catch (Exception error)
            {
                if (context.IsJsonOutput)
                {
                    ui.WriteObject(new { Valid = false, Error = error.Message });
                }
                else
                {
                    ui.WriteNotice(CliNoticeSeverity.Error, error.Message);
                }
                return 1;
            }

            var hasProblems = manifest.Commands.Any(c => c.Problems.Count > 0);
            if (context.IsJsonOutput)
            {
                ui.WriteObject(new
                {
                    Valid = !hasProblems,
                    manifest.FilePath,
                    manifest.Prefix,
                    CommandCount = manifest.Commands.Count,
                    WebResourceCount = manifest.WebResources.Count,
                    Commands = manifest.Commands.Select(c => new
                    {
                        c.Feature,
                        c.UniqueName,
                        c.Label,
                        c.Table,
                        c.Location,
                        c.Library,
                        c.Function,
                        c.Sequence,
                        c.Problems,
                        c.Warnings
                    })
                });
                return hasProblems ? 1 : 0;
            }

            if (hasProblems)
            {
                foreach (var c in manifest.Commands.Where(x => x.Problems.Count > 0))
                {
                    ui.WriteNotice(CliNoticeSeverity.Error, $"{c.UniqueName ?? c.Label ?? "(command)"}: {string.Join(" ", c.Problems)}");
                }
            }
            else
            {
                ui.WriteNotice(CliNoticeSeverity.Success, $"Valid dist/deploy.json ({manifest.Commands.Count} command(s), {manifest.WebResources.Count} web resource(s)).");
            }

            ui.WriteTable(
                new[] { "UniqueName", "Label", "Table", "Location", "Library", "Issues" },
                manifest.Commands.Select(c => new[]
                {
                    c.UniqueName ?? "-",
                    c.Label ?? "-",
                    c.Table ?? "-",
                    c.Location ?? "-",
                    c.Library ?? "-",
                    c.Problems.Count > 0 ? string.Join(" ", c.Problems) : string.Join(" ", c.Warnings)
                }));
            return hasProblems ? 1 : 0;
        }

        private static Tuple<DeployManifest, TargetApp, List<CommandPlan>> RunPlan(
            string repo,
            Settings settings,
            CliExecutionContext context,
            ICliInteraction ui,
            bool emitOutput,
            CancellationToken ct = default)
        {
            if (ct.IsCancellationRequested) return null;

            DeployManifest manifest;
            try
            {
                manifest = DeployManifest.Load(repo);
            }
            catch (Exception error)
            {
                if (context.IsJsonOutput)
                {
                    ui.WriteObject(new { Success = false, Error = error.Message });
                }
                else
                {
                    ui.WriteNotice(CliNoticeSeverity.Error, error.Message);
                }
                return null;
            }

            var service = new CommandService(context.Service);
            var url = context.ConnectionDetail?.WebApplicationUrl ?? context.ConnectionDetail?.OriginalUrl;
            var saved = settings.GetChoice(url);
            var app = PickApp(service, saved?.ToApp(), context, ui);
            if (app == null) return null;

            List<CommandPlan> plans;
            try
            {
                ui.ReportProgress($"Reading environment facts for app '{app.Name}'...", 40);
                var facts = service.ReadFacts(manifest, app, settings.ParameterFormats);
                plans = CommandPlanner.Plan(manifest, facts);
            }
            catch (Exception error)
            {
                if (context.IsJsonOutput) ui.WriteObject(new { Success = false, Error = error.Message });
                else ui.WriteNotice(CliNoticeSeverity.Error, "Failed to read environment facts: " + error.Message);
                return null;
            }

            if (emitOutput)
            {
                if (context.IsJsonOutput)
                {
                    ui.WriteObject(new
                    {
                        Success = true,
                        manifest.FilePath,
                        App = new { app.Id, app.Name, app.UniqueName },
                        Commands = plans.Select(p => new
                        {
                            p.Command.UniqueName,
                            p.Command.Label,
                            p.Command.Table,
                            State = p.State.ToString(),
                            p.StateText,
                            p.CanPublish,
                            p.Reason,
                            Changes = p.Changes.Select(ch => new { ch.Field, ch.Label, ch.Old, ch.New })
                        })
                    });
                }
                else
                {
                    ui.WriteTable(
                        new[] { "UniqueName", "Label", "Table", "State", "Changes / Reason" },
                        plans.Select(p => new[]
                        {
                            p.Command.UniqueName ?? "-",
                            p.Command.Label ?? "-",
                            p.Command.Table ?? "-",
                            p.StateText,
                            p.Changes.Count > 0
                                ? string.Join("; ", p.Changes.Select(c => c.ToString()))
                                : (p.Reason ?? string.Empty)
                        }));
                }
            }

            return Tuple.Create(manifest, app, plans);
        }

        private static int RunPublish(string repo, Settings settings, CliExecutionContext context, ICliInteraction ui, CancellationToken ct)
        {
            var url = context.ConnectionDetail?.WebApplicationUrl ?? context.ConnectionDetail?.OriginalUrl;
            var envName = context.GetSafeEnvironmentName();
            var refused = false;
            var blockMessage = string.Empty;

            var envTypeArg = context.GetOption("env-type");
            bool? explicitIsDev = null;
            if (!string.IsNullOrWhiteSpace(envTypeArg))
            {
                if (string.Equals(envTypeArg, "dev", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(envTypeArg, "test", StringComparison.OrdinalIgnoreCase))
                {
                    explicitIsDev = true;
                }
                else if (string.Equals(envTypeArg, "prod", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(envTypeArg, "production", StringComparison.OrdinalIgnoreCase))
                {
                    explicitIsDev = false;
                }
                else
                {
                    var err = $"Invalid --env-type '{envTypeArg}'. Use 'dev' or 'prod'.";
                    if (context.IsJsonOutput) ui.WriteObject(new { Written = 0, Failed = 0, Error = err });
                    else ui.WriteNotice(CliNoticeSeverity.Error, err);
                    return 2;
                }
            }

            var allowed = EnvironmentGuard.IsAllowed(
                settings,
                url,
                envName,
                context.ConnectionDetail?.EnvironmentText,
                (name, _) =>
                {
                    if (explicitIsDev.HasValue)
                    {
                        return explicitIsDev.Value ? EnvironmentAnswer.DevOrTest : EnvironmentAnswer.Production;
                    }
                    if (ui.NonInteractive)
                    {
                        refused = true;
                        blockMessage = $"Environment '{name}' is not classified yet. Re-run interactively or pass --env-type dev.";
                        return EnvironmentAnswer.Cancel;
                    }

                    var pick = ui.SelectOne(
                        "Confirm environment type",
                        $"Is '{name}' a development or test environment?",
                        new[]
                        {
                            new CliChoice<EnvironmentAnswer> { Label = "Development or Test (allow publishing command buttons)", Value = EnvironmentAnswer.DevOrTest },
                            new CliChoice<EnvironmentAnswer> { Label = "Production (block publishing)", Value = EnvironmentAnswer.Production }
                        });
                    return pick.IsCancelled ? EnvironmentAnswer.Cancel : pick.Value;
                },
                msg =>
                {
                    refused = true;
                    blockMessage = msg;
                    if (!context.IsJsonOutput) ui.WriteNotice(CliNoticeSeverity.Error, msg);
                });

            try { settings.Save(); } catch (Exception ex) { if (!context.IsJsonOutput) ui.WriteNotice(CliNoticeSeverity.Warning, "Could not save settings: " + ex.Message); }
            if (!allowed)
            {
                if (context.IsJsonOutput)
                {
                    ui.WriteObject(new
                    {
                        Written = 0,
                        Failed = 0,
                        Blocked = refused,
                        Cancelled = !refused,
                        Reason = string.IsNullOrEmpty(blockMessage) ? "Publish cancelled." : blockMessage
                    });
                }
                else if (refused && !string.IsNullOrEmpty(blockMessage))
                {
                    ui.WriteNotice(CliNoticeSeverity.Error, blockMessage);
                }
                return refused ? 5 : 130;
            }

            var planned = RunPlan(repo, settings, context, ui, emitOutput: false, ct: ct);
            if (planned == null) return ct.IsCancellationRequested ? 130 : 1;

            var manifest = planned.Item1;
            var app = planned.Item2;
            var plans = planned.Item3;

            var ready = plans.Where(p => p.CanPublish).ToList();
            if (ready.Count == 0)
            {
                if (context.IsJsonOutput)
                {
                    ui.WriteObject(new { Written = 0, Failed = 0, AppPublished = false, Message = $"All commands in '{app.Name}' are either up to date or blocked." });
                }
                else
                {
                    ui.WriteNotice(CliNoticeSeverity.Info, $"All commands in '{app.Name}' are either up to date or blocked.");
                }
                return 0;
            }

            var service = new CommandService(context.Service);
            var saved = settings.GetChoice(url);
            var solution = PickSolution(service, saved?.ToSolution(), context, ui);
            if (solution == null) return ui.NonInteractive ? 2 : 130;

            var selection = ui.SelectMany(
                "Select commands to publish",
                "Toggle items",
                plans.Select(p => new CliChoice<CommandPlan>
                {
                    Label = $"{p.Command.Label ?? p.Command.UniqueName} ({p.Command.Table})",
                    Description = p.StateText + (p.Changes.Count > 0 ? " - " + string.Join("; ", p.Changes.Select(c => c.ToString())) : string.Empty),
                    Value = p,
                    IsSelected = p.CanPublish,
                    Disabled = !p.CanPublish,
                    DisabledReason = p.Reason
                }).ToList());

            if (selection.IsCancelled || selection.Values.Count == 0)
            {
                if (context.IsJsonOutput) ui.WriteObject(new { Written = 0, Failed = 0, Cancelled = selection.IsCancelled, Selected = 0 });
                else ui.WriteNotice(CliNoticeSeverity.Info, "No commands selected.");
                return selection.IsCancelled ? 130 : 0;
            }

            var selected = selection.Values.ToList();
            if (!ui.ConfirmList(
                "Confirm Command Publish",
                $"Publish {selected.Count} command(s) to app '{app.Name}' (solution '{solution.UniqueName}') on {envName}:",
                selected.Select(p => $"{p.Command.UniqueName}: {p.StateText}")))
            {
                if (context.IsJsonOutput) ui.WriteObject(new { Written = 0, Failed = 0, Cancelled = true });
                return 130;
            }

            if (ct.IsCancellationRequested)
            {
                if (context.IsJsonOutput) ui.WriteObject(new { Written = 0, Failed = 0, Cancelled = true });
                return 130;
            }

            var summary = CommandPublisher.Publish(
                context.Service,
                manifest,
                app,
                solution,
                settings.ParameterFormats,
                selected,
                msg => ui.ReportProgress(msg));

            try
            {
                settings.RepoFolder = manifest.RepoFolder ?? repo;
                settings.SetChoice(url, app, solution);
                settings.Save();
            }
            catch (Exception ex)
            {
                if (!context.IsJsonOutput) ui.WriteNotice(CliNoticeSeverity.Warning, "Could not save settings: " + ex.Message);
            }

            var failed = summary.Results.Count(r => !r.Written) + (summary.PublishError != null ? 1 : 0);
            if (context.IsJsonOutput)
            {
                ui.WriteObject(new
                {
                    Written = summary.Results.Count(r => r.Written),
                    Failed = failed,
                    summary.AppPublished,
                    summary.PublishError,
                    Results = summary.Results.Select(r => new
                    {
                        r.Plan.Command.UniqueName,
                        r.Written,
                        r.Message
                    })
                });
            }
            else
            {
                ui.WriteTable(
                    new[] { "Outcome", "UniqueName", "Message" },
                    summary.Results.Select(r => new[] { r.Written ? "WRITTEN" : "FAILED", r.Plan.Command.UniqueName ?? "-", r.Message }));
                if (summary.PublishError != null)
                {
                    ui.WriteNotice(CliNoticeSeverity.Error, "Publish app failed: " + summary.PublishError);
                }
                else if (summary.AppPublished)
                {
                    ui.WriteNotice(CliNoticeSeverity.Success, $"Published app '{app.Name}'.");
                }
            }

            return failed > 0 ? 1 : 0;
        }

        private static TargetApp PickApp(CommandService service, TargetApp saved, CliExecutionContext context, ICliInteraction ui)
        {
            var apps = service.GetApps();
            if (apps.Count == 0)
            {
                if (context.IsJsonOutput) ui.WriteObject(new { Success = false, Error = "No model-driven apps found in this environment." });
                else ui.WriteNotice(CliNoticeSeverity.Error, "No model-driven apps found in this environment.");
                return null;
            }

            var requested = context.GetOption("app", "a");
            if (!string.IsNullOrWhiteSpace(requested))
            {
                var found = apps.FirstOrDefault(a =>
                    string.Equals(a.UniqueName, requested, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(a.Name, requested, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(a.Id.ToString(), requested, StringComparison.OrdinalIgnoreCase));
                if (found != null) return found;
                var msg = $"Model-driven app '{requested}' was not found.";
                if (context.IsJsonOutput) ui.WriteObject(new { Success = false, Error = msg });
                else ui.WriteNotice(CliNoticeSeverity.Error, msg);
                return null;
            }

            var savedIdx = saved == null ? -1 : apps.FindIndex(a => a.Id == saved.Id);
            int? defaultIndex = savedIdx >= 0 ? (int?)savedIdx : null;
            if (ui.NonInteractive && !defaultIndex.HasValue)
            {
                const string err = "Specify --app / -a when running non-interactively without a previously saved app.";
                if (context.IsJsonOutput) ui.WriteObject(new { Success = false, Error = err });
                else ui.WriteNotice(CliNoticeSeverity.Error, err);
                return null;
            }

            var pick = ui.SelectOne(
                "Target model-driven app",
                "Select model-driven app",
                apps.Select(a => new CliChoice<TargetApp> { Label = a.Name, Description = a.UniqueName, Value = a }).ToList(),
                defaultIndex);
            return pick.IsCancelled ? null : pick.Value;
        }

        private static TargetSolution PickSolution(CommandService service, TargetSolution saved, CliExecutionContext context, ICliInteraction ui)
        {
            var solutions = service.GetSolutions();
            if (solutions.Count == 0)
            {
                if (context.IsJsonOutput) ui.WriteObject(new { Success = false, Error = "No unmanaged visible solutions found in this environment." });
                else ui.WriteNotice(CliNoticeSeverity.Error, "No unmanaged visible solutions found in this environment.");
                return null;
            }

            var requested = context.GetOption("solution", "s");
            if (!string.IsNullOrWhiteSpace(requested))
            {
                var found = solutions.FirstOrDefault(s =>
                    string.Equals(s.UniqueName, requested, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(s.Name, requested, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(s.Id.ToString(), requested, StringComparison.OrdinalIgnoreCase));
                if (found != null) return found;
                var msg = $"Unmanaged solution '{requested}' was not found.";
                if (context.IsJsonOutput) ui.WriteObject(new { Success = false, Error = msg });
                else ui.WriteNotice(CliNoticeSeverity.Error, msg);
                return null;
            }

            var savedIdx = saved == null ? -1 : solutions.FindIndex(s => s.Id == saved.Id);
            int? defaultIndex = savedIdx >= 0 ? (int?)savedIdx : null;
            if (ui.NonInteractive && !defaultIndex.HasValue)
            {
                const string err = "Specify --solution / -s when running non-interactively without a previously saved solution.";
                if (context.IsJsonOutput) ui.WriteObject(new { Success = false, Error = err });
                else ui.WriteNotice(CliNoticeSeverity.Error, err);
                return null;
            }

            var pick = ui.SelectOne(
                "Target unmanaged solution",
                "Select solution for new/updated commands",
                solutions.Select(s => new CliChoice<TargetSolution> { Label = s.Name, Description = s.UniqueName, Value = s }).ToList(),
                defaultIndex);
            return pick.IsCancelled ? null : pick.Value;
        }
    }
}
