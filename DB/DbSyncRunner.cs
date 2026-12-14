/**
 * Copyright 2006-2018 Gustavo Augusto Hennig
 * 
 * Licensed under the PolyForm Noncommercial License 1.0.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 * 
 * https://polyformproject.org/licenses/noncommercial/1.0.0/
 * 
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 **/
using SimpleDatabaseReplicator.SQL.Databases;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using SqlKata.Execution;
using System.Diagnostics;
using System.Threading;
using Npgsql;
using static SimpleDatabaseReplicator.DB.ReplicationColumnTypes;

namespace SimpleDatabaseReplicator.DB
{
    public sealed class DbSyncRunner(DbCon dbConnection, MessageHandler messageHandler)
    {
        private readonly BaseDbType dbType = dbConnection.DbConnectionInfo.DbType;
        public Replicator.TaskProgress OnProgress { get; set; }

        /// <summary>
        /// Outcome of the last <see cref="ExecuteSyncIntoTable"/> call. It is kept even
        /// when the call throws because some rows failed, so callers can summarize the
        /// batch instead of surfacing one error per row.
        /// </summary>
        public SyncExecutionResult LastExecutionResult { get; private set; }

        public void ExecuteInstructions(Table source, Table dest, CancellationToken cancellationToken)
        {
            var changes = new TableComparator().SearchForObjectDifferences(
                source, dest, consumeRows: true, cancellationToken: cancellationToken);
            ExecuteSyncIntoTable(changes, dest, cancellationToken);

            if (!source.TableInfo.EnableIdentitySync || dest.IdentityName == null ||
                source.IdentityValue <= dest.IdentityValue)
                return;

            cancellationToken.ThrowIfCancellationRequested();
            const string advanceSequence = """
                SELECT setval(CAST(@sequence AS regclass), @value)
                WHERE COALESCE(pg_sequence_last_value(CAST(@sequence AS regclass)), 0) < @value
                """;
            using var reader = dbConnection.ExecuteCatalogReader(advanceSequence, cancellationToken,
                new Dictionary<string, object> { ["@sequence"] = dest.IdentityName, ["@value"] = source.IdentityValue });
            reader.Read();
        }

        internal void ExecuteSyncIntoTable(List<TableRow> changes, Table dest, CancellationToken cancellationToken,
            TableInfo optionsTable = null)
        {
            var result = new SyncExecutionResult();
            LastExecutionResult = result;

            var options = optionsTable ?? dest.TableInfo;

            // Even a one-row batch needs a transaction so an unexpected write count
            // can be rolled back before the row is committed.
            int batchSize = options.EffectiveBatchSize;
            int statementSize = batchSize > 0 && batchSize < TableInfo.DefaultBatchSize
                ? batchSize
                : TableInfo.DefaultBatchSize;
            NpgsqlConnection postgresConnection = dbConnection.DB as NpgsqlConnection;
            bool isPostgres = postgresConnection != null;

            // Declared outside the try so the finally can publish them to the result even
            // when the batch stops halfway through a fatal error.
            int affectedRows = 0;
            int errorCount = 0;
            Exception firstError = null;
            bool rowErrorsThrown = false;
            bool preBatchHookRan = false;
            bool postBatchHookRan = false;
            bool batchFallbackReported = false;

            // What the piece of the batch since the last commit did, so a rollback only
            // undoes what is still open.
            int rowsSinceCommit = 0;
            int affectedSinceCommit = 0;
            var hooksWatch = new Stopwatch();
            var insertWatch = new Stopwatch();
            var updateWatch = new Stopwatch();
            var deleteWatch = new Stopwatch();

            try
            {
                int processedRows = 0;
                int totalRows = changes.Count(t => t.DifferentFromDestination);
                if (totalRows == 0)
                {
                    messageHandler.SendStatus($"Syncing {dest.TableInfo.TableName}: nothing different", null, true);
                    return;
                }

                void BeginPiece() => dbConnection.BeginTransaction(IsolationLevel.Serializable);

                void CommitPiece()
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        dbConnection.CommitTransaction();
                    }
                    catch
                    {
                        result.CommitOutcomeUnknown = true;
                        throw;
                    }

                    result.CommitCount++;
                    rowsSinceCommit = 0;
                    affectedSinceCommit = 0;
                }

                void RecordWrite(int affected, int expected)
                {
                    affectedRows += Math.Max(0, affected);
                    affectedSinceCommit += Math.Max(0, affected);
                    if (affected != expected)
                        throw new ReplicationConflictException(
                            $"Expected to write {expected} row(s) in '{dest.TableInfo.FormattedTableName}', but the database reported {affected}. Compare again.");
                }

                void Verify(IReadOnlyCollection<TableRow> rows) =>
                    ReplicationSnapshot.Verify(dbConnection, dest, rows, cancellationToken);

                void ThrowOnRowErrors()
                {
                    if (firstError == null || options.IgnoreConflictErrors)
                        return;

                    rowErrorsThrown = true;
                    throw new InvalidOperationException(
                        $"Could not synchronize '{dest.TableInfo.FormattedTableName}'. " +
                        $"{errorCount} operation(s) failed. First error: {firstError.Message}", firstError);
                }

                BeginPiece();

                try
                {
                    hooksWatch.Start();
                    RunHook(options.PreBatchSql);
                    hooksWatch.Stop();
                    preBatchHookRan = true;

                    Stopwatch progressWatch = Stopwatch.StartNew();

                    // The factory binds the connection wrapper of the transaction that is
                    // open when it is created, so it is rebuilt for every command: a batch
                    // that commits in pieces opens a new transaction after each piece.
                    QueryFactory NewQueryFactory() =>
                        new QueryFactory(dbConnection.EffectiveConnection, dbType.KataCompiler);

                    // Closes the piece once it reached the batch size and opens the next one.
                    void CommitWhenFull()
                    {
                        if (batchSize == 0 || rowsSinceCommit < batchSize || processedRows == totalRows)
                            return;

                        ThrowOnRowErrors();
                        CommitPiece();
                        BeginPiece();
                    }

                    IEnumerable<List<TableRow>> WriteBatches(IEnumerable<TableRow> rows, int statementLimit)
                    {
                        using var pending = rows.GetEnumerator();
                        while (pending.MoveNext())
                        {
                            int size = batchSize == 0 ? statementLimit : Math.Min(statementLimit, batchSize - rowsSinceCommit);
                            var batch = new List<TableRow>(size) { pending.Current };
                            while (batch.Count < size && pending.MoveNext())
                                batch.Add(pending.Current);
                            yield return batch;
                        }
                    }

                    // A batched command that cannot run leaves the rows to the one-by-one
                    // path. Said once: the cause is the same for every chunk of the batch.
                    void ReportBatchFallback(Exception error)
                    {
                        if (batchFallbackReported)
                            return;

                        batchFallbackReported = true;
                        messageHandler.SendStatus(
                            $"Batched write not possible, writing one row at a time: {error.Message}",
                            null,
                            true);
                    }

                    // Keep every value explicitly aligned with the INSERT column list.
                    var inserts = changes.Where(row => row.NotExistsInDestination && row.DifferentFromDestination);
                    var columns = SelectedColumns(dest.TableInfo).ToList();

                    int safeParameterLimit = dbType switch
                    {
                        SqlServerDbType => 2000,
                        SqLiteDbType => 900,
                        _ => 30000
                    };
                    // Row hooks run per row, so a command must not group several rows when they are set.
                    bool hasRowHooks = !string.IsNullOrWhiteSpace(options.PreRowSql) ||
                        !string.IsNullOrWhiteSpace(options.PostRowSql);
                    var rowsPerCommand = hasRowHooks || options.IgnoreConflictErrors
                        ? 1
                        : Math.Max(1, Math.Min(statementSize, safeParameterLimit / Math.Max(1, columns.Count)));
                    insertWatch.Start();
                    foreach (var batch in WriteBatches(inserts, rowsPerCommand))
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        try
                        {
                            var values = batch.Select(row =>
                                columns.Select(column =>
                                {
                                    if (!row.Data.TryGetValue(column, out var cell))
                                    {
                                        throw new InvalidOperationException(
                                            $"Column '{column}' is missing from the source data for table " +
                                            $"{dest.TableInfo.FormattedTableName}.");
                                    }

                                    return cell.Value;
                                }).ToList());

                            RunHook(options.PreRowSql);
                            Verify(batch);

                            int affected = isPostgres
                                ? PostgresRowWriter.InsertBatch(
                                    postgresConnection,
                                    dest,
                                    columns,
                                    values,
                                    dbConnection.Transaction)
                                : NewQueryFactory().Query(dest.TableInfo.FormattedTableName).Insert(columns, values);
                            RecordWrite(affected, batch.Count);

                            RunHook(options.PostRowSql);

                        }
                        catch (Exception error) when (CanReportRowError(error, cancellationToken))
                        {
                            errorCount += batch.Count;
                            firstError ??= error;
                            messageHandler.SendError(error.Message, null);
                        }

                        rowsSinceCommit += batch.Count;
                        ReportProgress(batch.Count);
                        CommitWhenFull();
                    }
                    insertWatch.Stop();

                    var keys = GetEffectiveKeys(dest.TableInfo);
                    var updates = changes.Where(row => row.DifferentFromDestination &&
                        !row.NotExistsInDestination && !row.NotExistsInSource);
                    var deletes = changes.Where(row => row.DifferentFromDestination && row.NotExistsInSource);

                    updateWatch.Start();
                    WriteExisting(updates, delete: false);
                    updateWatch.Stop();

                    deleteWatch.Start();
                    WriteExisting(deletes, delete: true);
                    deleteWatch.Stop();

                    void WriteExisting(IEnumerable<TableRow> rows, bool delete)
                    {
                        int limit = isPostgres && !hasRowHooks ? statementSize : 1;
                        foreach (var chunk in WriteBatches(rows, limit))
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            int? affected = chunk.Count > 1 ? TryWriteBatch(chunk, delete) : null;
                            if (affected.HasValue)
                                RecordWrite(affected.Value, chunk.Count);
                            else
                                foreach (var row in chunk)
                                    WriteRow(row, delete);

                            rowsSinceCommit += chunk.Count;
                            ReportProgress(chunk.Count);
                            CommitWhenFull();
                        }
                    }

                    int? TryWriteBatch(List<TableRow> chunk, bool delete)
                    {
                        Verify(chunk);
                        try
                        {
                            return delete
                                ? PostgresRowWriter.DeleteBatch(postgresConnection, dest.TableInfo, chunk, dbConnection.Transaction)
                                : PostgresRowWriter.UpdateBatch(postgresConnection, dest, chunk, dbConnection.Transaction);
                        }
                        catch (PostgresException error) when (CanReportRowError(error, cancellationToken))
                        {
                            // The writer restored the savepoint. Isolate the failed rows on retry.
                            ReportBatchFallback(error);
                            return null;
                        }
                    }

                    void WriteRow(TableRow row, bool delete)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        RunHook(options.PreRowSql);
                        Verify(new[] { row });
                        try
                        {
                            int affected;
                            if (isPostgres)
                            {
                                affected = delete
                                    ? PostgresRowWriter.Delete(postgresConnection, dest.TableInfo, row, dbConnection.Transaction)
                                    : PostgresRowWriter.Update(postgresConnection, dest, row, dbConnection.Transaction);
                            }
                            else
                            {
                                var query = NewQueryFactory().Query(dest.TableInfo.FormattedTableName);
                                foreach (var key in keys)
                                    query = query.Where(key, row.Data[key].Value);
                                affected = delete
                                    ? query.Delete()
                                    : query.Update(row.GetValues().Where(pair => !keys.Contains(pair.Key)));
                            }
                            RecordWrite(affected, 1);
                            RunHook(options.PostRowSql);
                        }
                        catch (Exception error) when (CanReportRowError(error, cancellationToken))
                        {
                            errorCount++;
                            firstError ??= error;
                            messageHandler.SendError(error.Message, null);
                        }
                    }

                    hooksWatch.Start();
                    // The last rows and their hook belong to the same transaction. Never retry
                    // a failed script outside that transaction.
                    postBatchHookRan = true;
                    RunHook(options.PostBatchSql);
                    hooksWatch.Stop();

                    ThrowOnRowErrors();
                    CommitPiece();

                    void ReportProgress(int count)
                    {
                        processedRows += count;
                        if (progressWatch.ElapsedMilliseconds <= 500)
                            return;

                        messageHandler.SendStatus(
                            $"Syncing {dest.TableInfo.TableName}: {processedRows}/{totalRows} (Affected: {affectedRows} | Errors: {errorCount})", null, true);
                        OnProgress?.Invoke(processedRows, totalRows);
                        progressWatch.Restart();
                    }
                }
                catch
                {
                    result.RolledBack = dbConnection.HasTransaction;
                    dbConnection.RollbackTransaction();
                    affectedRows -= affectedSinceCommit;
                    throw;
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception e)
            {
                if (e is ReplicationConflictException)
                    result.ConflictCount++;
                if (!rowErrorsThrown)
                    result.FatalErrorMessage = e.Message;
                messageHandler.SendError(e.Message, null);
                throw;
            }
            finally
            {
                // A hook pair must stay balanced: when the batch dies after "SQL before the
                // batch" ran (failure, rollback or cancellation), its counterpart still runs,
                // so a session setting such as replication suppression is never left on a
                // pooled connection. Never mask the batch result with a cleanup failure.
                hooksWatch.Stop();
                if (preBatchHookRan && !postBatchHookRan)
                {
                    hooksWatch.Start();
                    try
                    {
                        RunHook(options.PostBatchSql);
                    }
                    catch (Exception e)
                    {
                        messageHandler.SendError(
                            $"Could not run the SQL after the batch: {e.Message}", null);
                    }
                    hooksWatch.Stop();
                }

                result.AffectedRows = affectedRows;
                result.ErrorCount = errorCount;
                result.FirstErrorMessage = firstError?.Message;

                insertWatch.Stop();
                updateWatch.Stop();
                deleteWatch.Stop();
                result.HooksTime = hooksWatch.Elapsed;
                result.InsertTime = insertWatch.Elapsed;
                result.UpdateTime = updateWatch.Elapsed;
                result.DeleteTime = deleteWatch.Elapsed;
            }
        }

        /// <summary>Runs a user-provided hook script, when one is configured.</summary>
        private void RunHook(string sql)
        {
            if (string.IsNullOrWhiteSpace(sql))
                return;

            try
            {
                dbConnection.ExecuteSQL(sql);
            }
            catch (Exception error)
            {
                throw new SqlHookException("A replication SQL hook failed: " + error.Message, error);
            }
        }

        private static bool CanReportRowError(Exception error, CancellationToken cancellationToken) =>
            !cancellationToken.IsCancellationRequested &&
            error switch
            {
                PostgresException pg => pg.SqlState.StartsWith("23", StringComparison.Ordinal) ||
                    pg.SqlState.StartsWith("22", StringComparison.Ordinal),
                System.Data.SQLite.SQLiteException sqlite => ((int)sqlite.ResultCode & 0xff) == 19,
                Microsoft.Data.SqlClient.SqlException sql => sql.Number is 2601 or 2627 or 547 or 515,
                MySql.Data.MySqlClient.MySqlException mysql => mysql.Number is 1062 or 1048 or 1451 or 1452,
                _ => false
            };

        private sealed class SqlHookException(string message, Exception inner) : InvalidOperationException(message, inner);
    }

    /// <summary>Counters for one batch applied by <see cref="DbSyncRunner"/>.</summary>
    public class SyncExecutionResult
    {
        /// <summary>Rows the provider reported as affected.</summary>
        public int AffectedRows { get; set; }

        /// <summary>Rows that failed. A failed INSERT batch counts all of its rows.</summary>
        public int ErrorCount { get; set; }
        public int ConflictCount { get; set; }
        public bool CommitOutcomeUnknown { get; set; }

        /// <summary>Rows skipped by the runner.</summary>
        public int SkippedCount { get; set; }

        /// <summary>Message of the first failure, when any row failed.</summary>
        public string FirstErrorMessage { get; set; }

        /// <summary>Error that stopped the batch for a reason other than row failures.</summary>
        public string FatalErrorMessage { get; set; }

        /// <summary>
        /// True when a transaction was rolled back at the end of the batch. With a batch
        /// size above 1 that is only the last piece: the earlier ones stay committed.
        /// </summary>
        public bool RolledBack { get; set; }

        /// <summary>Transactions successfully committed by this batch.</summary>
        public int CommitCount { get; set; }

        /// <summary>Time spent in the SQL hooks around the batch.</summary>
        public TimeSpan HooksTime { get; set; }

        /// <summary>Time spent writing inserts, failures and retries included.</summary>
        public TimeSpan InsertTime { get; set; }

        /// <summary>Time spent writing updates, failures and retries included.</summary>
        public TimeSpan UpdateTime { get; set; }

        /// <summary>Time spent writing deletes, failures and retries included.</summary>
        public TimeSpan DeleteTime { get; set; }
    }
}
