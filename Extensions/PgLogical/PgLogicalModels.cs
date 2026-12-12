using System.Collections.Generic;

namespace SimpleDatabaseReplicator.PgLogical
{
    public class PgLogicalReplicationSet
    {
        public string Name { get; set; }
        public bool Insert { get; set; }
        public bool Update { get; set; }
        public bool Delete { get; set; }
        public bool Truncate { get; set; }

        public string Operations =>
            $"{(Insert ? "I" : "-")}{(Update ? "U" : "-")}{(Delete ? "D" : "-")}{(Truncate ? "T" : "-")}";

        public override string ToString() => $"{Name} ({Operations})";
    }

    public class PgLogicalSubscriptionStatus
    {
        public string Name { get; set; }
        public string Status { get; set; }
        public string ProviderNode { get; set; }
        public string SlotName { get; set; }
        public string ReplicationSets { get; set; }
    }

    public class PgLogicalTableMembership
    {
        public string Schema { get; set; }
        public string Table { get; set; }
        public string SetName { get; set; }
    }

    public class PgLogicalNodeSnapshot
    {
        public string ConnectionName { get; set; }
        public string ExtensionVersion { get; set; }
        public string NodeName { get; set; }
        public string Error { get; set; }
        public List<string> Tables { get; set; } = new List<string>();
        public List<PgLogicalReplicationSet> ReplicationSets { get; set; } = new List<PgLogicalReplicationSet>();
        public List<PgLogicalTableMembership> Memberships { get; set; } = new List<PgLogicalTableMembership>();
        public List<PgLogicalSubscriptionStatus> Subscriptions { get; set; } = new List<PgLogicalSubscriptionStatus>();

        public bool IsAvailable => string.IsNullOrWhiteSpace(Error);
    }

    public class PgLogicalTableRow
    {
        public string Schema { get; set; }
        public string Table { get; set; }
        public bool ExistsA { get; set; }
        public bool ExistsB { get; set; }
        public bool SyncAToB { get; set; }
        public bool SyncBToA { get; set; }
        public bool OriginalSyncAToB { get; set; }
        public bool OriginalSyncBToA { get; set; }
        public string SetsA { get; set; }
        public string SetsB { get; set; }

        public string QualifiedName => $"{Schema}.{Table}";
        public bool HasPendingChanges =>
            SyncAToB != OriginalSyncAToB || SyncBToA != OriginalSyncBToA;
    }

    public class PgLogicalTableChange
    {
        public string Schema { get; set; }
        public string Table { get; set; }
        public bool Add { get; set; }
    }
}
