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

        public HyConfigLoaderBuilder WithScriptableObjectSetting<TSetting>(TSetting setting, bool overrideFromMergeValue = true)
            where TSetting : ScriptableObject
        {
            if (setting == null) return this;

            var type = setting.GetType();
            var section = ConventionKey.FromSetting(type);
            ValidateModel(type);
            m_Sources.Add(state =>
            {
                state.MergedValues.MergeSection(section, JObject.FromObject(setting, state.Serializer));
                state.Settings.Add((setting, section, overrideFromMergeValue));
            });
            return this;
        }

        public HyConfigLoaderBuilder WithBasePath(string path)
            => WithBasePath(PathType.UniversalCustomConfigRoot, path);

        public HyConfigLoaderBuilder WithBasePath(PathType kind, string path)
        {
            ValidatePath(path, absolute: kind == PathType.Absolute);
            m_BasePath = (kind, path);
            return this;
        }

        public HyConfigLoaderBuilder With<TConfig>(string path, bool logActualPath = false) where TConfig : class, new()
        {
            ValidatePath(path, absolute: false);
            return RegisterFile<TConfig>(m_BasePath.Kind, Path.Combine(m_BasePath.Path, path), logActualPath);
        }

        public HyConfigLoaderBuilder With<TConfig>(PathType kind, string path, bool logActualPath = false)
            where TConfig : class, new()
        {
            ValidatePath(path, absolute: kind == PathType.Absolute);
            return RegisterFile<TConfig>(kind, path, logActualPath);
        }

        private HyConfigLoaderBuilder RegisterFile<TConfig>(PathType kind, string path, bool logActualPath)
            where TConfig : class, new()
        {
            var type = typeof(TConfig);
            var section = ConventionKey.FromConfig(type);
            ValidateModel(type);
            m_Sources.Add(state =>
            {
                var absolutePath = ResolvePath(kind, path);
                var exists = File.Exists(absolutePath);
                if (logActualPath)
                {
                    var action = exists ? "Loading" : "File not found";
                    Debug.Log($"[{nameof(HyConfigLoaderBuilder)}][{nameof(Build)}] {action} for {type.Name} ({kind}): {absolutePath}");
                }

                if (!exists) return;

                state.MergeFile<TConfig>(section, ConfigTree.ReadFile(absolutePath));
            });
            return this;
        }

        public HyConfigLoaderBuilder WithUniversalCustomConfigRoot<TConfig>(string relativePath, bool logActualPath = false)
            where TConfig : class, new()
            => With<TConfig>(PathType.UniversalCustomConfigRoot, relativePath, logActualPath);

        public HyConfigLoaderBuilder WithConfigurationBuilder(Action<IConfigurationBuilder> configure)
        {
            m_Sources.Add(state =>
            {
                var builder = new ConfigurationBuilder();
                configure(builder);
                var configuration = builder.Build();
                using var lifetime = configuration as IDisposable;
                state.MergedValues.MergeConfiguration(configuration);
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
            public readonly ConfigTree MergedValues = new();
            private readonly Dictionary<Type, (string Section, ConfigTree Files, Func<object> Create)> m_Configs = new();
            public readonly List<(ScriptableObject Setting, string Section, bool WriteBack)> Settings = new();
            public readonly JsonSerializer Serializer = JsonSerializer.Create(new JsonSerializerSettings
            {
                ContractResolver = s_ContractResolver,
                ObjectCreationHandling = ObjectCreationHandling.Replace,
                MetadataPropertyHandling = MetadataPropertyHandling.Ignore
            });

            public void MergeFile<TConfig>(string section, JObject file) where TConfig : class, new()
            {
                var type = typeof(TConfig);
                if (!m_Configs.TryGetValue(type, out var config))
                {
                    config = (section, new ConfigTree(), static () => new TConfig());
                    m_Configs.Add(type, config);
                }

                config.Files.MergeSection(section, (JObject)file.DeepClone());
                MergedValues.MergeSection(section, file);
            }

            public HyConfigLoader CreateLoader()
            {
                var snapshot = MergedValues.Flatten();
                var resolved = new Dictionary<Type, object>();
                foreach (var (type, config) in m_Configs)
                {
                    var instance = config.Create();
                    config.Files.Populate(config.Section, instance, Serializer);
                    resolved[type] = instance;
                }

                foreach (var (setting, section, writeBack) in Settings)
                {
                    if (writeBack)
                        MergedValues.Populate(section, setting, Serializer);
                    resolved[setting.GetType()] = setting;
                }

                return new HyConfigLoader(resolved, snapshot);
            }
        }

        private static void ValidateModel(Type type)
        {
            if (s_ContractResolver.ResolveContract(type) is not JsonObjectContract contract ||
                !contract.Properties.Any(property => !property.Ignored && property.Readable && property.Writable))
                throw new ArgumentException($"'{type.Name}' must have at least one public read-write property.");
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

        private static void ValidatePath(string path, bool absolute)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("Path cannot be empty or whitespace.", nameof(path));

            if (absolute && !Path.IsPathFullyQualified(path))
                throw new ArgumentException($"Expected a fully qualified path, got '{path}'.", nameof(path));

            if (!absolute && Path.IsPathRooted(path))
                throw new ArgumentException($"Expected a relative path, got '{path}'.", nameof(path));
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
        public static string FromConfig(Type type)
        {
            if (typeof(ScriptableObject).IsAssignableFrom(type))
                throw new ArgumentException($"Register '{type.Name}' with WithScriptableObjectSetting.");

            return StripSuffix(type.Name, "Config");
        }

        public static string FromSetting(Type type) => StripSuffix(type.Name, "Setting");

        public static void ValidateQuery(Type type)
        {
            if (!type.IsClass || type.IsAbstract)
                throw new ArgumentException($"Find<T>() requires a concrete Config or Setting type, got '{type.Name}'.");

            ValidateSuffix(type.Name, typeof(ScriptableObject).IsAssignableFrom(type) ? "Setting" : "Config");
        }

        private static string StripSuffix(string name, string suffix)
        {
            ValidateSuffix(name, suffix);
            return name[..^suffix.Length];
        }

        private static void ValidateSuffix(string name, string suffix)
        {
            if (name.Length <= suffix.Length || !name.EndsWith(suffix, StringComparison.Ordinal))
                throw new ArgumentException($"Type '{name}' must have a non-empty name before the '{suffix}' suffix.");
        }
    }
}
