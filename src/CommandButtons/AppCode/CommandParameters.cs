using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CommandButtons.AppCode
{
    /// <summary>
    /// The parameters of a JavaScript command, as stored in appaction.onclickeventjavascriptparameters:
    /// a JSON array of {"type":N} items, one per parameter given to the function.
    /// Microsoft doesn't document the type numbers. PrimaryControl = 5 and SelectedControl = 12 are
    /// what the command designer writes, as read from exported commands by several community tools.
    /// For anything else, the format is copied from an existing command of the environment
    /// (see ParameterFormat), or written as a raw object in deploy.json
    /// </summary>
    public static class CommandParameters
    {
        /// <summary>Parameter names whose type number is known</summary>
        public static readonly IReadOnlyDictionary<string, int> KnownTypes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["PrimaryControl"] = 5,
            ["SelectedControl"] = 12
        };

        /// <summary>
        /// Key of a parameter list in the copied formats: the names joined by commas, like "PrimaryControl"
        /// </summary>
        public static string Key(IEnumerable<JToken> parameters)
        {
            return string.Join(",", parameters.Select(p => p.Type == JTokenType.String ? ((string)p).Trim() : p.ToString(Formatting.None)));
        }

        /// <summary>
        /// The value to store for a parameter list. A format copied for exactly this list wins; else
        /// each name is turned into {"type":N}. Returns null with a problem when a name isn't known
        /// </summary>
        public static string ToJson(IList<JToken> parameters, IEnumerable<ParameterFormat> copied, out string problem)
        {
            problem = null;
            var key = Key(parameters);
            var format = copied?.FirstOrDefault(f => string.Equals(f.Parameters, key, StringComparison.OrdinalIgnoreCase));
            if (format != null && key.Length > 0) return Normalize(format.Json);

            var items = new JArray();
            foreach (var p in parameters)
            {
                if (p is JObject raw)
                {
                    items.Add(raw);
                    continue;
                }

                var name = p.Type == JTokenType.String ? ((string)p).Trim() : p.ToString(Formatting.None);
                if (!KnownTypes.TryGetValue(name, out var type))
                {
                    problem = $"The parameter {name} has no known format. Use Settings > Copy parameter format from a command... with a command of this environment that passes {key}.";
                    return null;
                }

                items.Add(new JObject { ["type"] = type });
            }

            return items.ToString(Formatting.None);
        }

        /// <summary>
        /// Compact JSON, or the text as is when it isn't JSON. Empty stands for no parameters: []
        /// </summary>
        public static string Normalize(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return "[]";
            try
            {
                return JToken.Parse(json).ToString(Formatting.None);
            }
            catch (JsonException)
            {
                return json.Trim();
            }
        }

        /// <summary>True when two stored values pass the same parameters</summary>
        public static bool AreSame(string a, string b)
        {
            try
            {
                return JToken.DeepEquals(JToken.Parse(Normalize(a)), JToken.Parse(Normalize(b)));
            }
            catch (JsonException)
            {
                return string.Equals(Normalize(a), Normalize(b), StringComparison.Ordinal);
            }
        }
    }

    /// <summary>
    /// A parameter format copied from an existing JavaScript command: what Dataverse stores for a
    /// parameter list of deploy.json
    /// </summary>
    public class ParameterFormat
    {
        /// <summary>The value of onclickeventjavascriptparameters copied, like [{"type":5}]</summary>
        public string Json { get; set; }

        /// <summary>The parameter list of deploy.json it stands for, like PrimaryControl</summary>
        public string Parameters { get; set; }

        /// <summary>The command it was copied from, to remember why</summary>
        public string Source { get; set; }

        public override string ToString() => $"{Parameters} = {Json} (from {Source})";
    }
}
