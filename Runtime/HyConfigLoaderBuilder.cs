#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Extensions.Configuration;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using UnityEngine;

namespace HyPack.ConfigLoader
{
    public enum PathType
    {
        Absolute,
        StreamingAssets,
        PersistentData,
        DataPath,
        UniversalCustomConfigRoot
    }

    public sealed class HyConfigLoaderBuilder
    {
        private readonly List<Action<BuildState>> m_Sources = new();
        private (PathType Kind, string Path) m_BasePath = (PathType.UniversalCustomConfigRoot, string.Empty);
        private static readonly SettingContractResolver s_ContractResolver = new();

        public HyConfigLoaderBuilder WithScriptableObjectSetting<TSetting>(TSetting setting, bool overrideFromConfig = true)
            where TSetting : ScriptableObject
        {
            if (setting == null) return this;

            var section = ConventionKey.FromSetting(setting.GetType());
            m_Sources.Add(state =>
            {
                state.Tree.MergeSection(section, JObject.FromObject(setting, state.Serializer));
                state.Settings.Add((setting, section, overrideFromConfig));
            });
            return this;
        }

        public HyConfigLoaderBuilder WithBasePath(string path)
            => WithBasePath(PathType.UniversalCustomConfigRoot, path);

        public HyConfigLoaderBuilder WithBasePath(PathType kind, string path)
        {
            m_BasePath = (kind, path);
            return this;
        }

        public HyConfigLoaderBuilder With<TConfig>(string path, bool log = false) where TConfig : class, new()
            => With<TConfig>(m_BasePath.Kind, Path.Combine(m_BasePath.Path, path), log);

        public HyConfigLoaderBuilder With<TConfig>(PathType kind, string path, bool log = false)
            where TConfig : class, new()
        {
            var type = typeof(TConfig);
            var section = ConventionKey.FromConfig(type);
            m_Sources.Add(state =>
            {
                var absolutePath = ResolvePath(kind, path);
                var exists = File.Exists(absolutePath);
                if (log)
                {
                    var action = exists ? "Loading" : "File not found";
                    Debug.Log($"[{nameof(HyConfigLoaderBuilder)}][{nameof(Build)}] {action} for {type.Name} ({kind}): {absolutePath}");
                }

                if (!exists) return;

                state.Tree.MergeSection(section, ConfigTree.ReadFile(absolutePath));
                state.Configs[type] = (section, static () => new TConfig());
            });
            return this;
        }

        public HyConfigLoaderBuilder WithUniversalCustomConfigRoot<TConfig>(string relativePath, bool log = false)
            where TConfig : class, new()
            => With<TConfig>(PathType.UniversalCustomConfigRoot, relativePath, log);

        public HyConfigLoaderBuilder WithConfigurationBuilder(Action<IConfigurationBuilder> configure)
        {
            m_Sources.Add(state =>
            {
                var builder = new ConfigurationBuilder();
                configure(builder);
                var configuration = builder.Build();
                using var lifetime = configuration as IDisposable;
                state.Tree.MergeConfiguration(configuration);
            });
            return this;
        }

        public HyConfigLoader Build()
        {
            var state = new BuildState();
            foreach (var applySource in m_Sources)
                applySource(state);

            return state.CreateLoader();
        }

        private sealed class BuildState
        {
            public readonly ConfigTree Tree = new();
            public readonly Dictionary<Type, (string Section, Func<object> Create)> Configs = new();
            public readonly List<(ScriptableObject Setting, string Section, bool WriteBack)> Settings = new();
            public readonly JsonSerializer Serializer = JsonSerializer.Create(new JsonSerializerSettings
            {
                ContractResolver = s_ContractResolver,
                ObjectCreationHandling = ObjectCreationHandling.Replace,
                MetadataPropertyHandling = MetadataPropertyHandling.Ignore
            });

            public HyConfigLoader CreateLoader()
            {
                var snapshot = Tree.Flatten();
                var resolved = new Dictionary<Type, object>();
                foreach (var (type, config) in Configs)
                {
                    var instance = config.Create();
                    Tree.Populate(config.Section, instance, Serializer);
                    resolved[type] = instance;
                }

                foreach (var (setting, section, writeBack) in Settings)
                {
                    if (writeBack)
                        Tree.Populate(section, setting, Serializer);
                    resolved[setting.GetType()] = setting;
                }

                return new HyConfigLoader(resolved, snapshot);
            }
        }

        private static IEnumerable<PropertyInfo> GetConfigProperties(Type type)
            => type.GetProperties(BindingFlags.Instance | BindingFlags.Public).Where(property =>
                property.GetMethod?.IsPublic == true && property.SetMethod?.IsPublic == true &&
                property.GetIndexParameters().Length == 0 &&
                property.DeclaringType != typeof(UnityEngine.Object) &&
                property.DeclaringType != typeof(ScriptableObject));

        private sealed class SettingContractResolver : DefaultContractResolver
        {
            protected override IList<JsonProperty> CreateProperties(Type type, MemberSerialization memberSerialization)
                => GetConfigProperties(type).Select(property =>
                {
                    var jsonProperty = base.CreateProperty(property, memberSerialization);
                    jsonProperty.PropertyName = property.GetCustomAttribute<ConfigurationKeyNameAttribute>()?.Name ?? property.Name;
                    jsonProperty.Readable = true;
                    jsonProperty.Writable = true;
                    return jsonProperty;
                }).ToList();
        }

        private static string ResolvePath(PathType kind, string path) => kind switch
        {
            PathType.Absolute => path,
            PathType.StreamingAssets => Path.Combine(Application.streamingAssetsPath, path),
            PathType.PersistentData => Path.Combine(Application.persistentDataPath, path),
            PathType.DataPath => ResolveDataPath(path),
            PathType.UniversalCustomConfigRoot => Path.GetFullPath(Path.Combine(ResolveUniversalCustomConfigRoot(), path)),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
        };

        private static string ResolveUniversalCustomConfigRoot() => Application.platform switch
        {
            RuntimePlatform.WindowsEditor or RuntimePlatform.LinuxEditor or RuntimePlatform.OSXEditor or
            RuntimePlatform.WindowsPlayer or RuntimePlatform.LinuxPlayer
                => Path.Combine(Application.dataPath, "..", "Configs"),
            RuntimePlatform.OSXPlayer
                => Path.Combine(Application.dataPath, "..", "..", "Configs"),
            RuntimePlatform.Android or RuntimePlatform.IPhonePlayer
                => Path.Combine(Application.persistentDataPath, "Configs"),
            _ => throw new PlatformNotSupportedException($"PathType.UniversalCustomConfigRoot is not supported on {Application.platform}.")
        };

        private static string ResolveDataPath(string relativePath)
        {
            switch (Application.platform)
            {
                case RuntimePlatform.Android:
                case RuntimePlatform.IPhonePlayer:
                case RuntimePlatform.WebGLPlayer:
                    throw new PlatformNotSupportedException(
                        $"PathType.DataPath is not supported on {Application.platform}.");
                default:
                    return Path.GetFullPath(Path.Combine(Application.dataPath, relativePath));
            }
        }
    }

    internal static class ConventionKey
    {
        public static string FromConfig(Type type) => StripSuffix(type.Name, "Config");
        public static string FromSetting(Type type) => StripSuffix(type.Name, "Setting");

        private static string StripSuffix(string name, string suffix)
        {
            if (name.Length <= suffix.Length || !name.EndsWith(suffix, StringComparison.Ordinal))
                throw new ArgumentException($"Type '{name}' must have a non-empty name before the '{suffix}' suffix.");

            return name[..^suffix.Length];
        }
    }
}
