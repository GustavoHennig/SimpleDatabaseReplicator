using SimpleDatabaseReplicator.DB;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace SimpleDatabaseReplicator
{
    internal sealed class ComparisonApplyService(MessageHandler messages)
    {
        public ComparisonApplyResult Apply(ReplicationTaskInfo job, ReplicationPreviewResult preview,
            List<TableRow> selected, TableInfo options, CancellationToken cancellationToken)
        {
            var result = new ComparisonApplyResult();
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (selected.Any(row => row.Direction is not (RowDirection.ToTarget or RowDirection.ToSource)))
                    throw new InvalidOperationException("Choose a direction for each selected conflict before applying.");

                var source = Replicator.ResolveConnection(job.SourceConnectionId, job.ConnectionStringSource, job.DbProviderSource);
                var target = Replicator.ResolveConnection(job.DestinationConnectionId, job.ConnectionStringDestination, job.DbProviderDestination);
                if (!SameConnection(source, preview.SourceConnection) || !SameConnection(target, preview.DestinationConnection))
                    throw new InvalidOperationException("A connection changed after comparison. Compare again before applying.");

                var reverse = selected.Where(row => row.Direction == RowDirection.ToSource).Select(Reverse).ToList();
                var forward = reverse.Count == 0 ? selected : selected.Where(row => row.Direction == RowDirection.ToTarget).ToList();
                // Check both senders before committing either direction. Receivers are checked
                // separately in each write transaction.
                VerifySender(source, preview.TableSource, forward);
                VerifySender(target, preview.TableDestination, reverse);
                Write(target, preview.TableDestination, forward);
                if (result.Succeeded)
                    Write(source, preview.TableSource, reverse);
            }
            catch (Exception) when (cancellationToken.IsCancellationRequested)
            {
                result.Cancelled = true;
            }
            catch (ReplicationConflictException error)
            {
                if (result.Conflicts == 0)
                    result.SenderConflict = true;
                result.ErrorMessage = error.Message;
            }
            catch (Exception error)
            {
                result.ErrorMessage = error.Message;
            }
            return result;

            void VerifySender(DbConnectionInfo endpoint, Table table, List<TableRow> changes)
            {
                if (changes.Count == 0)
                    return;

                using var connection = DbCon.Create(endpoint);
                foreach (var chunk in changes.Chunk(200))
                    ReplicationSnapshot.VerifySource(connection, table, chunk, cancellationToken);
            }

            void Write(DbConnectionInfo endpoint, Table table, List<TableRow> changes)
            {
                if (changes.Count == 0)
                    return;

                cancellationToken.ThrowIfCancellationRequested();
                using var connection = DbCon.Create(endpoint);
                var writer = new DbSyncRunner(connection, messages);
                try
                {
                    writer.ExecuteSyncIntoTable(changes, table, cancellationToken, options);
                }
                finally
                {
                    if (writer.LastExecutionResult is { } batch)
                        result.Batches.Add(batch);
                }
            }
        }

        private static bool SameConnection(DbConnectionInfo current, DbConnectionInfo expected) =>
            expected != null && current.DbType.GetType() == expected.DbType.GetType() &&
            current.ConnectionString == expected.ConnectionString;

        private static TableRow Reverse(TableRow row)
        {
            var values = row.Counterpart ?? row;
            return new TableRow
            {
                KeyValue = values.KeyValue,
                Data = values.Data,
                Counterpart = row,
                DifferentFromDestination = true,
                NotExistsInDestination = row.NotExistsInSource,
                NotExistsInSource = row.NotExistsInDestination
            };
        }
    }

    internal sealed class ComparisonApplyResult
    {
        public List<SyncExecutionResult> Batches { get; } = new(2);
        public bool Cancelled { get; set; }
        public string ErrorMessage { get; set; }
        public long AppliedRows => Batches.Sum(batch => (long)batch.AffectedRows);
        public long RowErrors => Batches.Sum(batch => (long)batch.ErrorCount);
        internal bool SenderConflict { get; set; }
        public long Conflicts => Batches.Sum(batch => (long)batch.ConflictCount) + (SenderConflict ? 1 : 0);
        public bool CommitOutcomeUnknown => Batches.Any(batch => batch.CommitOutcomeUnknown);
        public bool Succeeded => !Cancelled && ErrorMessage == null && RowErrors == 0 && Conflicts == 0 && !CommitOutcomeUnknown;
    }
}
