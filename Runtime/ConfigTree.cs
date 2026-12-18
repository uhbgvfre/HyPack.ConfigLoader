#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Extensions.Configuration;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Tomlyn;
using Tomlyn.Model;

namespace HyPack.ConfigLoader
{
    internal sealed class ConfigTree
    {
        private readonly JObject m_Root = new();

        public static JObject ReadFile(string path)
        {
            var text = File.ReadAllText(path);
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".toml":
                    return ReadTable(TomlSerializer.Deserialize<TomlTable>(text)!);
                case ".json":
                {
                    using var reader = new JsonTextReader(new StringReader(text)) { DateParseHandling = DateParseHandling.None };
                    var json = JObject.Load(reader, new JsonLoadSettings
                    {
                        DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error
                    });
                    while (reader.Read())
                        if (reader.TokenType != JsonToken.Comment)
                            throw new JsonReaderException($"Unexpected content after the root object in {path}.");
                    return json;
                }
                default:
                    throw new NotSupportedException($"Unsupported configuration file extension '{Path.GetExtension(path)}' for {path}.");
            }
        }

        private static JObject ReadTable(TomlTable table)
            => new(table.Select(pair => new JProperty(pair.Key, ReadTomlValue(pair.Value))));

        private static JToken ReadTomlValue(object value) => value switch
        {
            TomlTable table => ReadTable(table),
            IEnumerable<object> array => new JArray(array.Select(ReadTomlValue)),
            TomlDateTime date => new JValue(date.ToString()),
            _ => new JValue(value)
        };

        public void MergeSection(string section, JObject patch)
        {
            if (patch.HasValues)
                Merge(m_Root, section, patch);
        }

        public void MergeConfiguration(IConfiguration configuration)
        {
            foreach (var section in configuration.GetChildren())
                Merge(m_Root, section.Key, ReadSection(section, m_Root));
        }

        private static JToken ReadSection(IConfigurationSection section, JObject? parent)
        {
            var children = section.GetChildren().ToArray();
            if (children.Length == 0)
                return new JValue(section.Value);

            var existing = parent?.GetValue(section.Key, StringComparison.OrdinalIgnoreCase) as JObject;
            var indices = Enumerable.Range(0, children.Length).Select(i => i.ToString(CultureInfo.InvariantCulture));
            if (existing == null && children.Select(child => child.Key).SequenceEqual(indices))
                return new JArray(children.Select(child => ReadSection(child, null)));

            return new JObject(children.Select(child => new JProperty(child.Key, ReadSection(child, existing))));
        }

        private static void Merge(JObject target, string key, JToken incoming)
        {
            var existing = target.Property(key, StringComparison.OrdinalIgnoreCase);
            if (existing?.Value is JObject current && incoming is JObject { HasValues: true } patch)
            {
                foreach (var field in patch.Properties())
                    Merge(current, field.Name, field.Value);
                return;
            }

            target[existing?.Name ?? key] = incoming;
        }

        public void Populate(string section, object target, JsonSerializer serializer)
        {
            if (m_Root.GetValue(section, StringComparison.OrdinalIgnoreCase) is not JObject data)
                return;

            using var reader = data.CreateReader();
            serializer.Populate(reader, target);
        }

        public Dictionary<string, string?> Flatten()
        {
            var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in m_Root.Properties())
                Visit(property.Name, property.Value);

            return values;

            void Visit(string path, JToken node)
            {
                var value = (node as JValue)?.Value;
                values.Add(path, value == null ? null : Convert.ToString(value, CultureInfo.InvariantCulture));
                if (node is JObject table)
                {
                    foreach (var field in table.Properties())
                        Visit(ConfigurationPath.Combine(path, field.Name), field.Value);
                }
                else if (node is JArray array)
                {
                    for (var i = 0; i < array.Count; i++)
                        Visit(ConfigurationPath.Combine(path, i.ToString(CultureInfo.InvariantCulture)), array[i]);
                }
            }
        }
    }
}
