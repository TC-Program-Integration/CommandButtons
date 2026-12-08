using Microsoft.Xrm.Sdk;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CommandButtons.AppCode
{
    /// <summary>
    /// Publishes the commands confirmed in the preview: reads the environment again, skips the
    /// commands that changed since the preview, writes the others, then publishes the app once
    /// </summary>
    public static class CommandPublisher
    {
        public static PublishSummary Publish(IOrganizationService organization, DeployManifest manifest, TargetApp app, TargetSolution solution,
            IEnumerable<ParameterFormat> formats, IList<CommandPlan> previewed, Action<string> report = null)
        {
            var service = new CommandService(organization);
            var summary = new PublishSummary();

            report?.Invoke("Checking the commands again...");
            var facts = service.ReadFacts(manifest, app, formats);
            foreach (var before in previewed)
            {
                var now = CommandPlanner.Plan(before.Command, facts);
                if (now.Signature != before.Signature)
                {
                    summary.Results.Add(new PublishResult
                    {
                        Plan = now,
                        Message = $"Skipped: it changed since the preview (now: {now.StateText}). Check it again, then publish."
                    });
                    continue;
                }

                report?.Invoke($"{(now.State == CommandState.Missing ? "Creating" : "Updating")} {now.Command.Label}...");
                summary.Results.Add(service.Apply(now, solution));
            }

            if (summary.Results.Any(r => r.Written))
            {
                report?.Invoke($"Publishing {app.Name}...");
                try
                {
                    service.PublishApp(app.Id);
                    summary.AppPublished = true;
                }
                catch (Exception error)
                {
                    summary.PublishError = error.Message;
                }
            }

            return summary;
        }
    }

    /// <summary>What a publish did</summary>
    public class PublishSummary
    {
        public bool AppPublished { get; set; }

        /// <summary>Why the app couldn't be published, when it couldn't</summary>
        public string PublishError { get; set; }

        public List<PublishResult> Results { get; } = new List<PublishResult>();
    }
}
