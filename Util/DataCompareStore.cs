using System;
using System.Collections.Generic;
using System.Linq;

namespace SimpleDatabaseReplicator.Util
{
    /// <summary>
    /// One saved data compare definition: a table of a replication task, or a default kept
    /// with a connection pair for comparisons made outside any task.
    /// </summary>
    public sealed class SavedDataCompare
    {
        public ReplicationTaskInfo Task { get; init; }

        public ConnectionPair Pair { get; init; }

        public TableInfo Table { get; init; }

        /// <summary>Where the definition is kept: "Job" or "Connection pair".</summary>
        public string Location => Task != null ? "Job" : "Connection pair";

        /// <summary>Name of the job or of the pair that keeps the definition.</summary>
        public string OwnerName => Task?.JobName ?? Pair?.FormatDisplayLabel() ?? "";

        public string ModeText => DataCompareStore.ComparisonModeNames[(int)(Table?.ComparisonMode ?? TableComparisonMode.Update)];
    }

    /// <summary>
    /// Where data compare definitions live: on the tables of a replication task, or as
    /// per-table defaults of a saved connection pair when there is no task.
    /// </summary>
    public static class DataCompareStore
    {
        public static readonly string[] ComparisonModeNames = { "Update", "Mirror", "Bidirectional" };

        /// <summary>Every saved definition, the ones kept by jobs first.</summary>
        public static List<SavedDataCompare> ListSaved()
        {
            var result = new List<SavedDataCompare>();

            foreach (var task in Settings.Default.ReplicationTasks)
            {
                foreach (var table in task.SourceTables ?? new List<TableInfo>())
                {
                    if (table.DataCompareSaved)
                        result.Add(new SavedDataCompare { Task = task, Table = table });
                }
            }

            foreach (var pair in Settings.Default.ConnectionPairs)
            {
                foreach (var entry in pair.DataCompareDefaults ?? new List<TableInfo>())
                    result.Add(new SavedDataCompare { Pair = pair, Table = entry });
            }

            return result;
        }

        /// <summary>
        /// Forgets a saved definition. In a job only the comparison settings are cleared:
        /// the execution settings stay because the replication run shares them.
        /// </summary>
        public static void Delete(SavedDataCompare saved)
        {
            if (saved.Task != null)
                saved.Table.ResetCompareSettings();
            else
                saved.Pair.DataCompareDefaults?.Remove(saved.Table);

            Settings.Save();
        }

        public static ConnectionPair FindPair(Guid sourceId, Guid targetId) =>
            Settings.Default.ConnectionPairs?.FirstOrDefault(p =>
                p.SourceConnectionId == sourceId && p.TargetConnectionId == targetId);

        /// <summary>The table of a task that a data compare lists under the same name.</summary>
        public static TableInfo FindTable(ReplicationTaskInfo task, string formattedTableName) =>
            task?.SourceTables?.FirstOrDefault(t => t.FormattedTableName == formattedTableName);

        /// <summary>
        /// Prefills freshly listed tables with the definitions saved for the pair. A table
        /// the user is already working on (<paramref name="except"/>) is left untouched.
        /// </summary>
        public static void ApplyPairDefaults(ConnectionPair pair, IEnumerable<TableInfo> tables, TableInfo except = null)
        {
            if (pair?.DataCompareDefaults == null)
                return;

            var listed = tables.ToList();
            foreach (var entry in pair.DataCompareDefaults)
            {
                var table = listed.FirstOrDefault(t => SameTable(t, entry));
                if (table != null && !ReferenceEquals(table, except))
                    entry.CopyCompareSettingsTo(table);
            }
        }

        /// <summary>Saves the settings of a compared table as the default of the pair.</summary>
        public static void SaveToPair(ConnectionPair pair, TableInfo working)
        {
            pair.DataCompareDefaults ??= new List<TableInfo>();

            var entry = pair.DataCompareDefaults.FirstOrDefault(t => SameTable(t, working));
            if (entry == null)
            {
                entry = working.CloneShell();
                pair.DataCompareDefaults.Add(entry);
            }

            working.CopyCompareSettingsTo(entry);
            Settings.Save();
        }

        private static bool SameTable(TableInfo a, TableInfo b) =>
            string.Equals(a.FormattedTableName, b.FormattedTableName, StringComparison.Ordinal);
    }
}
