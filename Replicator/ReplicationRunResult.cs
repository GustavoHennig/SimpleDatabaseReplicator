using SimpleDatabaseReplicator.DB;

namespace SimpleDatabaseReplicator
{
    public enum ReplicationRunStatus
    {
        Completed,
        CompletedWithErrors,
        Failed,
        Cancelled
    }

    public sealed class ReplicationRunResult
    {
        public ReplicationRunStatus Status { get; internal set; }
        public long AffectedRows { get; private set; }
        public long FailedRows { get; private set; }
        public long ExplicitCommits { get; private set; }
        public bool CommitOutcomeUnknown { get; private set; }
        public string ErrorMessage { get; internal set; }

        internal void Add(SyncExecutionResult batch)
        {
            if (batch == null)
                return;

            AffectedRows += batch.AffectedRows;
            FailedRows += batch.ErrorCount;
            ExplicitCommits += batch.CommitCount;
            CommitOutcomeUnknown |= batch.CommitOutcomeUnknown;
        }
    }
}
