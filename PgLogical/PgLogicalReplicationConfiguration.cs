using System;

namespace SimpleDatabaseReplicator.PgLogical
{
    public class PgLogicalReplicationConfiguration
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Name { get; set; } = "";
        public Guid ConnectionAId { get; set; }
        public Guid ConnectionBId { get; set; }
        public string ReplicationSetA { get; set; } = "";
        public string ReplicationSetB { get; set; } = "";

        public override string ToString()
        {
            return string.IsNullOrWhiteSpace(Name) ? "Nova configuração" : Name;
        }
    }
}
