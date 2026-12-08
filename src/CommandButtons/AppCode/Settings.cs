using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Serialization;
using XrmToolBox.Extensibility;

namespace CommandButtons.AppCode
{
    /// <summary>
    /// Settings of the tool, saved on this computer by XrmToolBox. They hold no secrets: the repo
    /// folder, environment addresses, the app and solution picked, copied parameter formats
    /// </summary>
    public class Settings
    {
        /// <summary>
        /// Answers to "is this a development or test environment?", one per environment address
        /// </summary>
        public List<EnvironmentType> EnvironmentTypes { get; set; } = new List<EnvironmentType>();

        /// <summary>
        /// App and solution picked last, per environment address
        /// </summary>
        public List<EnvironmentChoice> Choices { get; set; } = new List<EnvironmentChoice>();

        /// <summary>
        /// Parameter formats copied from existing commands, for parameter lists without a known format
        /// </summary>
        public List<ParameterFormat> ParameterFormats { get; set; } = new List<ParameterFormat>();

        /// <summary>
        /// Folder of the repo: the one holding dist/deploy.json
        /// </summary>
        public string RepoFolder { get; set; }

        /// <summary>
        /// How the list groups its rows under headings: None, Table, Feature or State
        /// </summary>
        public ListGrouping GroupBy { get; set; } = ListGrouping.Feature;

        /// <summary>
        /// Whether the list shows the commands that are already up to date
        /// </summary>
        public bool ShowUpToDate { get; set; } = true;

        /// <summary>
        /// For the checks only: a file that keeps the settings instead of XrmToolBox's own file, so a check
        /// never reads or writes the user's settings. Null, the default, keeps them in XrmToolBox's file
        /// </summary>
        public static string FileOverride { get; set; }

        public static Settings Load()
        {
            try
            {
                var settings = Read();
                if (settings != null)
                {
                    settings.EnvironmentTypes = settings.EnvironmentTypes ?? new List<EnvironmentType>();
                    settings.Choices = settings.Choices ?? new List<EnvironmentChoice>();
                    settings.ParameterFormats = settings.ParameterFormats ?? new List<ParameterFormat>();
                    return settings;
                }
            }
            catch (Exception)
            {
                // Unreadable settings: start again rather than failing to open
            }

            return new Settings();
        }

        /// <summary>The saved settings, or null when there are none yet</summary>
        private static Settings Read()
        {
            if (FileOverride != null)
            {
                if (!File.Exists(FileOverride)) return null;
                using (var stream = File.OpenRead(FileOverride))
                {
                    return (Settings)new XmlSerializer(typeof(Settings)).Deserialize(stream);
                }
            }

            return SettingsManager.Instance.TryLoad(typeof(CommandButtonsControl), out Settings loaded) ? loaded : null;
        }

        public EnvironmentChoice GetChoice(string url)
        {
            var key = EnvironmentType.Normalize(url);
            return Choices.FirstOrDefault(c => EnvironmentType.Normalize(c.Url) == key);
        }

        public EnvironmentType GetEnvironmentType(string url)
        {
            var key = EnvironmentType.Normalize(url);
            return EnvironmentTypes.FirstOrDefault(t => EnvironmentType.Normalize(t.Url) == key);
        }

        public void Save()
        {
            if (FileOverride != null)
            {
                using (var stream = File.Create(FileOverride))
                {
                    new XmlSerializer(typeof(Settings)).Serialize(stream, this);
                }

                return;
            }

            SettingsManager.Instance.Save(typeof(CommandButtonsControl), this);
        }

        /// <summary>Remembers the app and the solution picked on an environment</summary>
        public void SetChoice(string url, TargetApp app, TargetSolution solution)
        {
            var key = EnvironmentType.Normalize(url);
            Choices.RemoveAll(c => EnvironmentType.Normalize(c.Url) == key);
            Choices.Add(new EnvironmentChoice
            {
                Url = key,
                AppId = app?.Id,
                AppName = app?.Name,
                AppUniqueName = app?.UniqueName,
                SolutionId = solution?.Id,
                SolutionName = solution?.Name,
                SolutionUniqueName = solution?.UniqueName
            });
        }

        public void SetEnvironmentType(string url, string name, bool isDevOrTest)
        {
            var key = EnvironmentType.Normalize(url);
            EnvironmentTypes.RemoveAll(t => EnvironmentType.Normalize(t.Url) == key);
            EnvironmentTypes.Add(new EnvironmentType { Url = key, Name = name, IsDevOrTest = isDevOrTest });
        }

        /// <summary>
        /// Remembers the format copied for a parameter list, replacing the previous one
        /// </summary>
        public void SetParameterFormat(ParameterFormat format)
        {
            ParameterFormats.RemoveAll(f => string.Equals(f.Parameters, format.Parameters, StringComparison.OrdinalIgnoreCase));
            ParameterFormats.Add(format);
        }
    }

    /// <summary>How the list groups its rows under headings</summary>
    public enum ListGrouping
    {
        None,
        Table,
        Feature,
        State
    }

    /// <summary>Whether an environment is a development or test one, as answered by the user</summary>
    public class EnvironmentType
    {
        public bool IsDevOrTest { get; set; }

        public string Name { get; set; }

        public string Url { get; set; }

        public static string Normalize(string url) => (url ?? string.Empty).Trim().TrimEnd('/').ToLowerInvariant();

        public override string ToString() => $"{Name} ({(IsDevOrTest ? "dev or test" : "production")})";
    }

    /// <summary>The app and solution picked on one environment</summary>
    public class EnvironmentChoice
    {
        public Guid? AppId { get; set; }

        public string AppName { get; set; }

        public string AppUniqueName { get; set; }

        public Guid? SolutionId { get; set; }

        public string SolutionName { get; set; }

        public string SolutionUniqueName { get; set; }

        public string Url { get; set; }

        public TargetApp ToApp() => AppId == null ? null : new TargetApp { Id = AppId.Value, Name = AppName, UniqueName = AppUniqueName };

        public TargetSolution ToSolution() => SolutionId == null ? null : new TargetSolution { Id = SolutionId.Value, Name = SolutionName, UniqueName = SolutionUniqueName };
    }

    /// <summary>What the user answers when asked about an environment</summary>
    public enum EnvironmentAnswer
    {
        DevOrTest,
        Production,
        Cancel
    }

    /// <summary>
    /// The team writes commands directly only to development and test environments, like Flows as
    /// Code and the Web Resources Manager: the type of each environment is asked once, then
    /// remembered; production is refused, and so are environments labelled PROD in XrmToolBox
    /// </summary>
    public static class EnvironmentGuard
    {
        /// <param name="ask">Asks the user, given the environment name and address</param>
        /// <param name="refuse">Tells the user why nothing is written</param>
        public static bool IsAllowed(Settings settings, string url, string name, string environmentText,
            Func<string, string, EnvironmentAnswer> ask, Action<string> refuse)
        {
            name = string.IsNullOrWhiteSpace(name) ? "this environment" : name;
            if (string.IsNullOrWhiteSpace(url))
            {
                refuse($"The address of {name} is unknown, so it can't be checked as a development or test environment.");
                return false;
            }

            var known = settings.GetEnvironmentType(url);
            if (known != null)
            {
                if (!known.IsDevOrTest) refuse(ProductionRefusal(name));
                return known.IsDevOrTest;
            }

            if (environmentText?.IndexOf("prod", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                refuse(ProductionRefusal(name));
                return false;
            }

            var answer = ask(name, url);
            if (answer == EnvironmentAnswer.Cancel) return false;

            // Remembered; the caller saves the settings
            settings.SetEnvironmentType(url, name, answer == EnvironmentAnswer.DevOrTest);
            if (answer != EnvironmentAnswer.DevOrTest) refuse(ProductionRefusal(name));
            return answer == EnvironmentAnswer.DevOrTest;
        }

        /// <summary>
        /// The type of an environment as far as it is known, for the safety badge: true for development or test,
        /// false for production (remembered, or labelled PROD), null when not answered yet. Reads only; IsAllowed decides
        /// </summary>
        public static bool? KnownType(Settings settings, string url, string environmentText)
        {
            if (string.IsNullOrWhiteSpace(url)) return null;
            var known = settings.GetEnvironmentType(url);
            if (known != null) return known.IsDevOrTest;
            return environmentText?.IndexOf("prod", StringComparison.OrdinalIgnoreCase) >= 0 ? (bool?)false : null;
        }

        public static string ProductionRefusal(string name) =>
            $"{name} is a production environment: command buttons aren't written there directly. Move them with a solution instead.";
    }
}
