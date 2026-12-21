#nullable enable
using System;
using System.Collections.Generic;
using Microsoft.Extensions.Configuration;

namespace HyPack.ConfigLoader
{
    public sealed class HyConfigLoader
    {
        private readonly IReadOnlyDictionary<Type, object> m_Resolved;
        private readonly IConfiguration m_Root;

        internal HyConfigLoader(IReadOnlyDictionary<Type, object> resolved, IDictionary<string, string?> values)
        {
            m_Resolved = resolved;
            m_Root = new ConfigurationRoot(new[] { new SnapshotProvider(values) });
        }

        public IConfiguration GetRoot() => m_Root;

        public T? Find<T>() where T : class
        {
            var type = typeof(T);
            if (m_Resolved.TryGetValue(type, out var value))
                return (T)value;

            ConventionKey.ValidateQuery(type);
            return null;
        }

        private sealed class SnapshotProvider : ConfigurationProvider
        {
            public SnapshotProvider(IDictionary<string, string?> values) => Data = values;

            public override void Set(string key, string? value)
                => throw new NotSupportedException("The configuration snapshot is read-only.");
        }
    }
}
