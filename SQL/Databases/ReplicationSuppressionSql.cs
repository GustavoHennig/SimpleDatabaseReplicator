namespace SimpleDatabaseReplicator.SQL.Databases
{
    /// <summary>
    /// Pair of hook scripts that turn a provider's replication off for one session and
    /// restore it afterwards. They are kept in the batch hooks of a table.
    /// </summary>
    public sealed class ReplicationSuppressionSql
    {
        /// <summary>Short explanation shown next to the option.</summary>
        public string Description { get; init; }

        /// <summary>Script placed in "SQL before the batch".</summary>
        public string BeforeBatch { get; init; }

        /// <summary>Script placed in "SQL after the batch".</summary>
        public string AfterBatch { get; init; }
    }
}
