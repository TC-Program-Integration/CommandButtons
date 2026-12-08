using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace CommandButtons.AppCode
{
    /// <summary>
    /// dist/deploy.json, written by the build of the starter project: the web resources of the
    /// features and the command bar buttons that run their commands
    /// </summary>
    public class DeployManifest
    {
        /// <summary>Where the file is, relative to the repo root</summary>
        public const string RelativePath = "dist/deploy.json";

        public List<DeployCommand> Commands { get; set; } = new List<DeployCommand>();

        /// <summary>Full path of deploy.json</summary>
        public string FilePath { get; set; }

        public string Prefix { get; set; }

        /// <summary>Folder holding dist/</summary>
        public string RepoFolder { get; set; }

        public List<DeployWebResource> WebResources { get; set; } = new List<DeployWebResource>();

        /// <summary>Full path of dist/deploy.json in a repo folder</summary>
        public static string GetPath(string repoFolder) => Path.Combine(repoFolder, "dist", "deploy.json");

        /// <summary>
        /// The repo folder for a picked folder: the folder itself, or its parent when the dist
        /// folder itself was picked (it holds deploy.json, and the repo is one level up)
        /// </summary>
        public static string RepoFolderOf(string folder)
        {
            if (string.IsNullOrEmpty(folder) || File.Exists(GetPath(folder))) return folder;
            var trimmed = folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var parent = Path.GetDirectoryName(trimmed);
            var isDist = string.Equals(Path.GetFileName(trimmed), "dist", StringComparison.OrdinalIgnoreCase);
            return isDist && parent != null && File.Exists(Path.Combine(trimmed, "deploy.json")) ? parent : folder;
        }

        /// <summary>
        /// Reads dist/deploy.json of a repo (or of the repo above, when given its dist folder). Throws FileNotFoundException when the build hasn't
        /// written it yet, InvalidDataException when it can't be read as a manifest
        /// </summary>
        public static DeployManifest Load(string repoFolder)
        {
            repoFolder = RepoFolderOf(repoFolder);
            var path = GetPath(repoFolder);
            if (!File.Exists(path))
            {
                throw new FileNotFoundException($"No {RelativePath} in {repoFolder}. Run the build of the repo first (it writes {RelativePath}), or pick the folder that holds dist/.", path);
            }

            return Parse(File.ReadAllText(path), repoFolder, path);
        }

        /// <summary>
        /// Reads a manifest from its text. Every command is checked; problems are kept on the
        /// command so the others can still be published
        /// </summary>
        public static DeployManifest Parse(string json, string repoFolder = null, string path = null)
        {
            JObject root;
            try
            {
                // Plain JSON only: no type names, no dates turned into objects
                using (var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None })
                {
                    root = JToken.ReadFrom(reader) as JObject;
                }
            }
            catch (JsonException error)
            {
                throw new InvalidDataException($"{RelativePath} isn't valid JSON: {error.Message}");
            }

            if (root == null) throw new InvalidDataException($"{RelativePath} must hold a JSON object with \"commands\".");

            var manifest = new DeployManifest
            {
                FilePath = path,
                RepoFolder = repoFolder,
                Prefix = Text(root["prefix"])
            };

            if (root["webResources"] is JArray resources)
            {
                foreach (var r in resources.OfType<JObject>())
                {
                    manifest.WebResources.Add(new DeployWebResource { Name = Text(r["name"]), File = Text(r["file"]), Type = Text(r["type"]) });
                }
            }

            if (!(root["commands"] is JArray commands))
            {
                throw new InvalidDataException($"{RelativePath} has no \"commands\" list.");
            }

            foreach (var token in commands)
            {
                var command = new DeployCommand();
                manifest.Commands.Add(command);
                if (!(token is JObject c))
                {
                    command.Problems.Add("Not an object.");
                    continue;
                }

                command.Feature = Text(c["feature"]);
                command.UniqueName = Text(c["uniqueName"]);
                command.Label = Text(c["label"]);
                command.Table = Text(c["table"])?.ToLowerInvariant();
                command.Location = Text(c["location"])?.ToLowerInvariant();
                command.Library = Text(c["library"]);
                command.Function = Text(c["function"]);
                command.Icon = Text(c["icon"]);
                command.Tooltip = Text(c["tooltip"]);
                if (c["sequence"] != null && decimal.TryParse(c["sequence"].ToString(), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var sequence))
                {
                    command.Sequence = sequence;
                }

                if (c["parameters"] is JArray parameters) command.Parameters.AddRange(parameters);
                else if (c["parameters"] != null && c["parameters"].Type != JTokenType.Null) command.Problems.Add("\"parameters\" must be a list, like [\"PrimaryControl\"].");

                manifest.CheckCommand(command);
            }

            foreach (var duplicate in manifest.Commands.Where(c => !string.IsNullOrEmpty(c.UniqueName))
                         .GroupBy(c => c.UniqueName, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            {
                foreach (var c in duplicate) c.Problems.Add($"The unique name {duplicate.Key} is used by {duplicate.Count()} commands.");
            }

            return manifest;
        }

        private static string Text(JToken token)
        {
            if (token == null || token.Type == JTokenType.Null) return null;
            var text = token.Type == JTokenType.String ? (string)token : token.ToString(Formatting.None);
            text = text.Trim();
            return text.Length == 0 ? null : text;
        }

        private void CheckCommand(DeployCommand c)
        {
            if (c.UniqueName == null) c.Problems.Add("\"uniqueName\" is missing.");
            else if (!Regex.IsMatch(c.UniqueName, @"^[A-Za-z][A-Za-z0-9_]*_[A-Za-z0-9_]+$")) c.Problems.Add($"\"uniqueName\" {c.UniqueName} must look like prefix_name (letters, digits and _).");
            else if (!string.IsNullOrEmpty(Prefix) && !c.UniqueName.StartsWith(Prefix + "_", StringComparison.OrdinalIgnoreCase)) c.Warnings.Add($"\"uniqueName\" doesn't start with the prefix {Prefix}_.");

            if (c.Label == null) c.Problems.Add("\"label\" is missing.");
            if (c.Table == null) c.Problems.Add("\"table\" is missing.");
            else if (!Regex.IsMatch(c.Table, @"^[a-z][a-z0-9_]*$")) c.Problems.Add($"\"table\" {c.Table} isn't a table logical name.");

            if (c.Location == null) c.Problems.Add("\"location\" is missing: form or grid.");
            else if (c.LocationValue == null) c.Problems.Add($"\"location\" {c.Location} isn't known: use form or grid.");

            if (c.Library == null) c.Problems.Add("\"library\" is missing: the name of the JavaScript web resource.");
            if (c.Function == null) c.Problems.Add("\"function\" is missing.");
            else if (!Regex.IsMatch(c.Function, @"^[A-Za-z_$][A-Za-z0-9_$]*(\.[A-Za-z_$][A-Za-z0-9_$]*)*$")) c.Problems.Add($"\"function\" {c.Function} isn't a JavaScript function name like Namespace.name.");

            if (c.Library != null && WebResources.Count > 0 && !WebResources.Any(w => string.Equals(w.Name, c.Library, StringComparison.OrdinalIgnoreCase)))
            {
                c.Warnings.Add($"The library {c.Library} isn't in the webResources of {RelativePath}.");
            }
        }
    }

    /// <summary>A web resource built by the repo</summary>
    public class DeployWebResource
    {
        /// <summary>Path relative to the repo root</summary>
        public string File { get; set; }

        public string Name { get; set; }

        public string Type { get; set; }
    }

    /// <summary>A command bar button wanted by a feature</summary>
    public class DeployCommand
    {
        /// <summary>appaction location: 0 Form, 1 Main grid</summary>
        public const int FormLocation = 0;

        public const int GridLocation = 1;

        public string Feature { get; set; }

        /// <summary>Function run on click, like QuickTask.open</summary>
        public string Function { get; set; }

        /// <summary>Optional font icon, like $clientsvg:Add</summary>
        public string Icon { get; set; }

        public string Label { get; set; }

        /// <summary>Name of the JavaScript web resource holding the function</summary>
        public string Library { get; set; }

        /// <summary>form or grid</summary>
        public string Location { get; set; }

        /// <summary>
        /// appaction location for the location of deploy.json, or null when it isn't known
        /// </summary>
        public int? LocationValue
        {
            get
            {
                switch (Location)
                {
                    case "form": return FormLocation;
                    case "grid":
                    case "maingrid":
                    case "main grid": return GridLocation;
                    default: return null;
                }
            }
        }

        /// <summary>Parameters given to the function: names like "PrimaryControl", or raw objects like {"type":5}</summary>
        public List<JToken> Parameters { get; } = new List<JToken>();

        /// <summary>Problems that block the publish of this command</summary>
        public List<string> Problems { get; } = new List<string>();

        public decimal? Sequence { get; set; }

        /// <summary>Table logical name, like contact</summary>
        public string Table { get; set; }

        public string Tooltip { get; set; }

        public string UniqueName { get; set; }

        public List<string> Warnings { get; } = new List<string>();

        public override string ToString() => $"{Label} ({UniqueName})";
    }
}
