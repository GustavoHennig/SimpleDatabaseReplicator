using System;
using System.Collections.Generic;
using System.Linq;

namespace SimpleDatabaseReplicator.Util
{
    /// <summary>
    /// Predefined pair of saved database connections (source and target) used to quickly
    /// launch comparisons and replication tasks.
    /// </summary>
    public class ConnectionPair
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Name { get; set; } = "";
        public Guid SourceConnectionId { get; set; }
        public Guid TargetConnectionId { get; set; }

        /// <summary>
        /// Data compare definitions saved for this pair, one per table. They prefill the
        /// tables compared outside a replication task and keep only the compare settings.
        /// </summary>
        public List<TableInfo> DataCompareDefaults { get; set; } = new List<TableInfo>();

        public StoredConnection ResolveSource() => FindConnection(SourceConnectionId);

        public StoredConnection ResolveTarget() => FindConnection(TargetConnectionId);

        public string FormatRoute()
        {
            var source = ResolveSource()?.Name ?? "(removed)";
            var target = ResolveTarget()?.Name ?? "(removed)";
            return $"{source} → {target}";
        }

        public string FormatDisplayLabel()
        {
            var route = FormatRoute();
            if (string.IsNullOrWhiteSpace(Name) || string.Equals(Name.Trim(), route, StringComparison.OrdinalIgnoreCase))
                return route;
            return $"{Name}  ({route})";
        }

        public static string FormatConnectionLabel(StoredConnection connection)
        {
            if (connection == null)
                return "(removed)";
            var provider = connection.DbProvider?.DisplayName;
            return string.IsNullOrEmpty(provider) ? connection.Name : $"{connection.Name}  ({provider})";
        }

        public static StoredConnection FindConnection(Guid id)
        {
            if (id == Guid.Empty)
                return null;
            return Settings.Default.Connections.FirstOrDefault(c => c.Id == id);
        }

        public override string ToString()
        {
            return string.IsNullOrWhiteSpace(Name) ? FormatRoute() : Name;
        }
    }
}
