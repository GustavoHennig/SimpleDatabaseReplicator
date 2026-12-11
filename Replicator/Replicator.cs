using SimpleDatabaseReplicator.DB;
using SimpleDatabaseReplicator.SQL.Databases;
using SimpleDatabaseReplicator.Util;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SimpleDatabaseReplicator
{
    public class Replicator
    {
        public delegate void TaskProgress(double value, double max);
        public delegate void TaskEvent(ReplicationTaskInfo source, string message);

        private readonly MessageHandler messageHandler;

        public Replicator(MessageHandler messageHandler)
        {
            this.messageHandler = messageHandler;
        }

        public ReplicationRunResult Replicate(ReplicationTaskInfo job, CancellationToken cancellationToken)
        {
            var result = new ReplicationRunResult();
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                job.IsRunning = true;

                using var source = DbCon.Create(ResolveConnection(job.SourceConnectionId, job.ConnectionStringSource, job.DbProviderSource));
                using var destination = DbCon.Create(ResolveConnection(job.DestinationConnectionId, job.ConnectionStringDestination, job.DbProviderDestination));
                var tables = job.SourceTables.Where(table => table.Checked).ToList();
                for (int index = 0; index < tables.Count; index++)
                    ExecuteTableReplication(job, tables[index], source, destination, index + 1, tables.Count, result, cancellationToken);

                cancellationToken.ThrowIfCancellationRequested();
                result.Status = result.FailedRows == 0 ? ReplicationRunStatus.Completed : ReplicationRunStatus.CompletedWithErrors;
                messageHandler.SendStatus(result.Status == ReplicationRunStatus.Completed ? "Finished" : "Finished with errors", job);
            }
            catch (Exception) when (cancellationToken.IsCancellationRequested)
            {
                result.Status = ReplicationRunStatus.Cancelled;
                messageHandler.SendStatus("Cancelled", job);
            }
            catch (Exception error)
            {
                result.Status = ReplicationRunStatus.Failed;
                result.ErrorMessage = error.Message;
                messageHandler.SendError(error.Message, job);
                messageHandler.SendStatus("Error " + error.Message, job);
            }
            finally
            {
                if (result.CommitOutcomeUnknown)
                    messageHandler.SendError("A commit could not be confirmed. Compare both databases before retrying.", job);
                job.LastReplicationTime = DateTime.Now;
                job.IsRunning = false;
            }
            return result;
        }

        private void ExecuteTableReplication(ReplicationTaskInfo job, TableInfo table, DbCon source, DbCon destination,
            int tableNumber, int totalTables, ReplicationRunResult result, CancellationToken cancellationToken)
        {
            var sourceLoader = new DbTableDataLoader(source);
            var targetLoader = new DbTableDataLoader(destination);
            string filter = job.RetrieveDataCondition;

            foreach (var window in ReadWindows(table, sourceLoader, filter, cancellationToken))
            {
                string scope = window.RangeColumn != null
                    ? $" [{window.FirstKey}–{window.LastKey}]"
                    : window.Limit > 0 ? $" [offset {window.Offset}]" : "";
                messageHandler.SendStatus($"Table {tableNumber} of {totalTables} - Loading {table.TableName}{scope}", job);
                var watch = Stopwatch.StartNew();

                Table sourceRows;
                Table targetRows;
                if (table.SynchronizationMode == TableInfo.SyncMode.AllAtOnce && string.IsNullOrWhiteSpace(filter))
                {
                    (sourceRows, targetRows) = ReadPair(
                        sourceLoader, targetLoader, table, window, null, cancellationToken);
                }
                else
                {
                    // A destination page can contain different keys even if it has the same offset.
                    sourceRows = sourceLoader.Load(table, window, filter, cancellationToken);
                    if (sourceRows.Data.Count == 0 && window.Limit > 0)
                        break;
                    targetRows = targetLoader.LoadMatching(table, sourceRows, cancellationToken);
                }

                int rowCount = sourceRows.Data.Count;
                messageHandler.SendStatus($"({watch.Elapsed.TotalSeconds:F1}s) Syncing…", job, true);
                var writer = new DbSyncRunner(destination, messageHandler) { OnProgress = job.OnProgress };
                try
                {
                    writer.ExecuteInstructions(sourceRows, targetRows, cancellationToken);
                }
                finally
                {
                    result.Add(writer.LastExecutionResult);
                }
                cancellationToken.ThrowIfCancellationRequested();

                if (window.Limit > 0 && rowCount < window.Limit)
                    break;
            }

            job.OnProgress(100, 100);
        }

        public ReplicationPreviewResult Preview(ReplicationTaskInfo job, TableInfo selectedTable, SyncParameters parameters,
            CancellationToken cancellationToken)
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                job.IsRunning = true;
                var selected = ReplicationColumnTypes.SelectedColumns(selectedTable);
                if (!string.IsNullOrWhiteSpace(selectedTable.WinnerField) &&
                    !selected.Contains(selectedTable.WinnerField, StringComparer.Ordinal))
                    throw new InvalidOperationException($"Select the winner column '{selectedTable.WinnerField}' before comparing.");

                Table sourceRows;
                Table targetRows;
                var sourceConnection = ResolveConnection(job.SourceConnectionId, job.ConnectionStringSource, job.DbProviderSource);
                var targetConnection = ResolveConnection(job.DestinationConnectionId, job.ConnectionStringDestination, job.DbProviderDestination);
                using (var source = DbCon.Create(sourceConnection))
                using (var target = DbCon.Create(targetConnection))
                {
                    var sourceLoader = new DbTableDataLoader(source);
                    var targetLoader = new DbTableDataLoader(target);
                    var window = GetPreviewWindow(selectedTable, parameters);
                    messageHandler.SendStatus($"Loading table: {selectedTable.TableName}…", job);

                    bool restricted = window.RangeColumn != null || !string.IsNullOrWhiteSpace(job.RetrieveDataCondition);
                    if (selectedTable.ComparisonMode == TableComparisonMode.Update && restricted)
                    {
                        sourceRows = sourceLoader.Load(selectedTable, window, job.RetrieveDataCondition, cancellationToken);
                        targetRows = targetLoader.LoadMatching(selectedTable, sourceRows, cancellationToken);
                    }
                    else
                    {
                        (sourceRows, targetRows) = ReadPair(sourceLoader, targetLoader, selectedTable, window,
                            job.RetrieveDataCondition, cancellationToken);
                        if (restricted)
                        {
                            CheckScope(sourceRows, targetRows, targetLoader, cancellationToken);
                            CheckScope(targetRows, sourceRows, sourceLoader, cancellationToken);
                        }
                    }
                }

                var differences = new TableComparator().SearchForObjectDifferences(
                    sourceRows, targetRows, selectedTable.ComparisonMode, selectedTable.WinnerField,
                    selectedTable.WinnerComparison, consumeRows: true, cancellationToken: cancellationToken);

                messageHandler.SendStatus($"Preview complete. Found {differences.Count} differences.", job);
                return new ReplicationPreviewResult
                {
                    ModifiedRows = differences,
                    TableDestination = targetRows,
                    TableSource = sourceRows,
                    SourceConnection = sourceConnection,
                    DestinationConnection = targetConnection
                };
            }
            catch (Exception) when (cancellationToken.IsCancellationRequested)
            {
                cancellationToken.ThrowIfCancellationRequested();
                throw;
            }
            catch (ReplicationConflictException)
            {
                throw;
            }
            catch (UnsupportedReplicationKeyException)
            {
                throw;
            }
            catch (Exception error)
            {
                messageHandler.SendError(error.Message, job);
                messageHandler.SendStatus("Error " + error.Message, job);
                return null;
            }
            finally
            {
                job.IsRunning = false;
            }
        }

        // A row outside a filter must never be treated as missing for a delete or reverse insert.
        private static void CheckScope(Table rows, Table other, DbTableDataLoader otherLoader,
            CancellationToken cancellationToken)
        {
            foreach (var candidates in rows.Data.Where(pair => !other.Data.ContainsKey(pair.Key)).Chunk(200))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var keys = candidates.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
                if (otherLoader.LoadMatching(other.TableInfo, keys, cancellationToken).Data.Count != 0)
                    throw new ReplicationConflictException(
                        "A matching row is outside the filter on one side. Compare without the filter or filter by matching keys.");
            }
        }

        private static IEnumerable<TableReadWindow> ReadWindows(TableInfo table, DbTableDataLoader source, string filter,
            CancellationToken cancellationToken)
        {
            if (table.SynchronizationMode == TableInfo.SyncMode.AllAtOnce)
            {
                yield return default;
                yield break;
            }

            int size = table.SyncRangeSize;
            if (size <= 0)
                throw new InvalidOperationException($"Table '{table.FormattedTableName}' needs a positive page size.");

            if (table.SynchronizationMode == TableInfo.SyncMode.ByLimitOffset)
            {
                source.ValidateBatchKeys(table, null, filter, cancellationToken);
                for (long offset = 0; ; offset = checked(offset + size))
                    yield return new TableReadWindow(Limit: size, Offset: offset);
            }

            if (table.SynchronizationMode != TableInfo.SyncMode.ByIdRange || string.IsNullOrWhiteSpace(table.ColumnKeyName))
                throw new InvalidOperationException($"Table '{table.FormattedTableName}' needs a supported read mode and range column.");

            string column = table.ColumnKeyName;
            source.ValidateBatchKeys(table, column, filter, cancellationToken);
            long? previousEnd = null;
            while (source.FindNextRangeStart(table, column, filter, previousEnd, cancellationToken) is long start)
            {
                long width = size - 1L;
                long end = start > long.MaxValue - width ? long.MaxValue : start + width;
                yield return new TableReadWindow(column, start, end);
                if (end == long.MaxValue)
                    yield break;
                previousEnd = end;
            }
        }

        private static TableReadWindow GetPreviewWindow(TableInfo table, SyncParameters parameters)
        {
            if (!parameters.HasKeyRange)
                return default;

            string column = parameters.KeyField ?? table.ColumnKeyName;
            if (string.IsNullOrWhiteSpace(column) || parameters.CurMinId > parameters.CurMaxId)
                throw new InvalidOperationException("Choose a range column and supply two ordered bounds.");

            return new TableReadWindow(column, parameters.CurMinId, parameters.CurMaxId);
        }

        private static (Table Source, Table Target) ReadPair(
            DbTableDataLoader source, DbTableDataLoader target, TableInfo table, TableReadWindow window,
            string filter, CancellationToken cancellationToken)
        {
            var sourceTask = Task.Run(() => source.Load(table, window, filter, cancellationToken), cancellationToken);
            var targetTask = Task.Run(() => target.Load(table, window, filter, cancellationToken), cancellationToken);

            // Keep the connections alive until both readers finish, including when one fails.
            Task.WhenAll(sourceTask, targetTask).GetAwaiter().GetResult();
            return (sourceTask.Result, targetTask.Result);
        }

        internal static DbConnectionInfo ResolveConnection(string connectionId, string fallback, DbTypeEnum provider)
        {
            if (Guid.TryParse(connectionId, out var id))
            {
                var stored = Settings.Default.Connections.FirstOrDefault(connection => connection.Id == id);
                if (stored != null)
                    return new DbConnectionInfo(stored.ConnectionString, stored.DbProvider);
                throw new InvalidOperationException("A saved connection referenced by this job no longer exists.");
            }
            return new DbConnectionInfo(fallback, provider);
        }
    }

    public class SyncParameters
    {
        public string KeyField { get; set; }
        public long CurMinId { get; set; }
        public long CurMaxId { get; set; }
        public bool HasKeyRange { get; set; }
    }

    public class ReplicationPreviewResult
    {
        public List<TableRow> ModifiedRows { get; set; }
        public Table TableDestination { get; set; }
        public Table TableSource { get; set; }
        internal DbConnectionInfo SourceConnection { get; init; }
        internal DbConnectionInfo DestinationConnection { get; init; }
    }
}
