/**
 * Copyright 2006-2018 Gustavo Augusto Hennig
 * 
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 * 
 * http://www.apache.org/licenses/LICENSE-2.0
 * 
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 **/
using SimpleDatabaseReplicator.SQL;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using SqlKata;
using SqlKata.Execution;
using System.Diagnostics;
using System.Threading;
using Google.Protobuf.Collections;
using Npgsql;
using Npgsql.PostgresTypes;
using NpgsqlTypes;
using static SimpleDatabaseReplicator.DB.ReplicationColumnTypes;

namespace SimpleDatabaseReplicator.DB
{
    public class DbSyncRunner : DbTaskRunner
    {

        public DbSyncRunner(DbCon dbConnection, MessageHandler messageHandler) : base(dbConnection, messageHandler)
        {
        }

        /// <summary>
        /// Outcome of the last <see cref="ExecuteSyncIntoTable"/> call. It is kept even
        /// when the call throws because some rows failed, so callers can summarize the
        /// batch instead of surfacing one error per row.
        /// </summary>
        public SyncExecutionResult LastExecutionResult { get; private set; }

        public void ExecuteInstructions(Table source, Table dest, CancellationToken cancellationToken)
        {
            TableComparator tc = new TableComparator();

            /*
            if(Preferences.JobAtual.DDLEnabled){
                VerifyTable(dest.TableName, source);
            } 
            */

            List<TableRow> modifiedRows = tc.SearchForObjectDifferences(source, dest);
            ExecuteSyncIntoTable(modifiedRows, dest, cancellationToken);

            if (source.TableInfo.EnableIdentitySync)
            {
                SyncIndetidy(source.TableInfo, dest.TableInfo);
            }
        }

        private void SyncIndetidy(TableInfo source, TableInfo dest)
        {
            if (source.IdentityValue > 0 && dest.IdentityName != null)
            {

                long identity = Convert.ToInt64(dbConnection.ExecuteScalar(dbType.SetIdentityCommand(dest.IdentityName, source.IdentityValue)));

            }
        }

        /// <summary>
        /// Savepoint that wraps every command run inside an explicit transaction on
        /// PostgreSQL. A failed command is then undone alone instead of aborting the
        /// transaction and every command after it.
        /// </summary>
        private const string StatementSavepoint = "sdr_statement";

        public void ExecuteSyncIntoTable(List<TableRow> l, Table dest, CancellationToken cancellationToken, string postUpdateSQL = null, TableInfo optionsTable = null)
        {
            var result = new SyncExecutionResult();
            LastExecutionResult = result;

            var options = optionsTable ?? dest.TableInfo;

            // Rows per commit. 0 keeps everything in one transaction; 1 is the provider's
            // own commit after each command, so no explicit transaction is opened.
            int batchSize = options.EffectiveBatchSize;
            bool useTransaction = batchSize != 1;
            int statementSize = batchSize > 0 && batchSize < TableInfo.DefaultBatchSize
                ? batchSize
                : TableInfo.DefaultBatchSize;
            NpgsqlConnection postgresConnection = dbConnection.DB as NpgsqlConnection;
            bool isPostgres = postgresConnection != null;

            // Declared outside the try so the finally can publish them to the result even
            // when the batch stops halfway through a fatal error.
            int intAffected = 0;
            int cntErrors = 0;
            int cntSkipped = 0;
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
                int nroRegs = 0;
                int max = l.Count(t => t.DifferentFromDestination);
                if (max == 0)
                {
                    messageHandler.SendStatus($"Syncing {dest.TableInfo.TableName}: nothing different", null, true);
                    return;
                }

                if (useTransaction)
                    dbConnection.BeginTransaction();

                try
                {
                    hooksWatch.Start();
                    RunHook(options.PreBatchSql);
                    hooksWatch.Stop();
                    preBatchHookRan = true;

                    Stopwatch sw = Stopwatch.StartNew();

                    // The factory binds the connection wrapper of the transaction that is
                    // open when it is created, so it is rebuilt for every command: a batch
                    // that commits in pieces opens a new transaction after each piece.
                    QueryFactory NewQueryFactory() =>
                        new QueryFactory(dbConnection.EffectiveConnection, dbType.KataCompiler);

                    // Closes the current piece of the batch once it reached the batch size
                    // and opens the next one. It never fires for 0 (one transaction) or 1
                    // (no explicit transaction).
                    void CommitWhenFull()
                    {
                        if (batchSize <= 1 || rowsSinceCommit < batchSize)
                            return;

                        dbConnection.CommitTransaction();
                        result.CommitCount++;
                        rowsSinceCommit = 0;
                        affectedSinceCommit = 0;
                        dbConnection.BeginTransaction();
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
                    var inserts = l
                        .Where(ri => ri.NotExistsInDestination && ri.DifferentFromDestination)
                        .ToList();
                    var columns = dest.TableInfo.Columns
                        .Select(c => c.Name)
                        .Where(name => !string.IsNullOrWhiteSpace(name))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    if (columns.Count == 0 && inserts.Count > 0)
                        throw new InvalidOperationException(
                            $"Não foi possível determinar as colunas da tabela {dest.TableInfo.FormattedTableName}.");

                    const int safeParameterLimit = 30000;
                    // Row hooks run per row, so a command must not group several rows when they are set.
                    bool hasRowHooks = !string.IsNullOrWhiteSpace(options.PreRowSql) ||
                        !string.IsNullOrWhiteSpace(options.PostRowSql);
                    var rowsPerCommand = hasRowHooks
                        ? 1
                        : Math.Max(1, Math.Min(statementSize, safeParameterLimit / Math.Max(1, columns.Count)));
                    var insertBatches = inserts
                        .Select((row, index) => new { row, index })
                        .GroupBy(x => x.index / rowsPerCommand)
                        .Select(g => g.Select(x => x.row).ToList());

                    insertWatch.Start();
                    foreach (var batch in insertBatches)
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
                                            $"A coluna '{column}' não foi encontrada nos dados de origem da tabela " +
                                            $"{dest.TableInfo.FormattedTableName}.");
                                    }

                                    return cell.Value;
                                }).ToList());

                            RunHook(options.PreRowSql);

                            int affected = isPostgres
                                ? ExecutePostgresInsertBatch(
                                    postgresConnection,
                                    dest,
                                    columns,
                                    values,
                                    dbConnection.Transaction)
                                : NewQueryFactory().Query(dest.TableInfo.FormattedTableName).Insert(columns, values);
                            intAffected += affected;

                            RunHook(options.PostRowSql);

                            nroRegs += batch.Count;
                            rowsSinceCommit += batch.Count;
                            affectedSinceCommit += affected;

                            if (sw.ElapsedMilliseconds > 500)
                            {
                                messageHandler.SendStatus($"Syncing {dest.TableInfo.TableName}: {nroRegs}/{max}  (Affected: {intAffected} | Skipped: {cntSkipped} | Errors: {cntErrors}){sw.ElapsedMilliseconds}ms", null, true);
                                OnProgress(nroRegs, max);
                                sw.Restart();
                            }
                        }
                        catch (Exception error)
                        {
                            cntErrors += batch.Count;
                            firstError ??= error;
                            messageHandler.SendError(error.Message, null);
                        }

                        CommitWhenFull();
                    }
                    insertWatch.Stop();

                    var updates = l
                        .Where(ri => !ri.NotExistsInDestination && ri.DifferentFromDestination)
                        .ToList();

                    // Writes one row; a failure is counted and reported, the batch goes on.
                    // Returns the rows the provider reported as affected.
                    int WriteUpdate(TableRow ri)
                    {
                        try
                        {
                            RunHook(options.PreRowSql);

                            int affected;
                            if (isPostgres)
                            {
                                affected = ExecutePostgresUpdate(
                                    postgresConnection,
                                    dest,
                                    ri,
                                    dbConnection.Transaction);
                            }
                            else
                            {
                                var query = NewQueryFactory().Query(dest.TableInfo.FormattedTableName);
                                foreach (var key in GetEffectiveKeys(dest.TableInfo))
                                {
                                    query = query.Where(key, ri.Data[key].Value);
                                }

                                affected = query.Update(ri.GetValues());
                            }

                            RunHook(options.PostRowSql);

                            if (!string.IsNullOrEmpty(postUpdateSQL))
                            {
                                // TODO: It's needed to run on source
                                // bd.ExecuteSQL(rib.getPostUpdate(JobCallBack.PostUpdateSQL));
                            }

                            return affected;
                        }
                        catch (Exception error)
                        {
                            cntErrors++;
                            firstError ??= error;
                            messageHandler.SendError(error.Message, null);
                            return 0;
                        }
                    }

                    // Updates several rows with one command. The command cannot tell which
                    // row is wrong, so when it fails (or the values cannot travel as typed
                    // arrays) its rows are written one by one and reported as usual.
                    void UpdateRows(List<TableRow> chunk)
                    {
                        int? affected = null;
                        if (chunk.Count > 1)
                        {
                            try
                            {
                                affected = ExecutePostgresUpdateBatch(
                                    postgresConnection,
                                    dest,
                                    chunk,
                                    dbConnection.Transaction);
                            }
                            catch (Exception batchError) when (batchError is not OperationCanceledException)
                            {
                                // A PostgreSQL failure is already undone down to the
                                // savepoint; any other one never reached the server.
                                ReportBatchFallback(batchError);
                            }
                        }

                        if (affected != null)
                        {
                            intAffected += affected.Value;
                            rowsSinceCommit += chunk.Count;
                            affectedSinceCommit += affected.Value;
                            return;
                        }

                        foreach (var ri in chunk)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            int rowAffected = WriteUpdate(ri);
                            intAffected += rowAffected;
                            rowsSinceCommit++;
                            affectedSinceCommit += rowAffected;
                        }
                    }

                    // PostgreSQL updates several rows with one command, unless row hooks
                    // have to run between the rows.
                    int rowsPerUpdate = isPostgres && !hasRowHooks ? statementSize : 1;
                    updateWatch.Start();
                    for (int offset = 0; offset < updates.Count; offset += rowsPerUpdate)
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        var chunk = updates.Skip(offset).Take(rowsPerUpdate).ToList();
                        UpdateRows(chunk);

                        nroRegs += chunk.Count;

                        if (sw.ElapsedMilliseconds > 500)
                        {
                            messageHandler.SendStatus($"Syncing {dest.TableInfo.TableName}: {nroRegs}/{max}  (Affected: {intAffected} | Skipped: {cntSkipped} | Errors: {cntErrors}){sw.ElapsedMilliseconds}ms", null, true);
                            OnProgress(nroRegs, max);
                            sw.Restart();
                        }

                        CommitWhenFull();
                    }
                    updateWatch.Stop();

                    // Mirror deletes run last: destination rows without a source counterpart.
                    var deletes = l
                        .Where(ri => ri.NotExistsInSource && ri.DifferentFromDestination)
                        .ToList();

                    // Deletes one row; a failure is counted and reported, the batch goes on.
                    // Returns the rows the provider reported as affected.
                    int WriteDelete(TableRow ri)
                    {
                        try
                        {
                            RunHook(options.PreRowSql);

                            int affected;
                            if (isPostgres)
                            {
                                affected = ExecutePostgresDelete(
                                    postgresConnection,
                                    dest.TableInfo,
                                    ri,
                                    dbConnection.Transaction);
                            }
                            else
                            {
                                var query = NewQueryFactory().Query(dest.TableInfo.FormattedTableName);
                                foreach (var key in GetEffectiveKeys(dest.TableInfo))
                                {
                                    query = query.Where(key, ri.Data[key].Value);
                                }

                                affected = query.Delete();
                            }

                            RunHook(options.PostRowSql);
                            return affected;
                        }
                        catch (Exception error)
                        {
                            cntErrors++;
                            firstError ??= error;
                            messageHandler.SendError(error.Message, null);
                            return 0;
                        }
                    }

                    // Deletes several rows with one command, falling back to one by one
                    // like the updates do.
                    void DeleteRows(List<TableRow> chunk)
                    {
                        int? affected = null;
                        if (chunk.Count > 1)
                        {
                            try
                            {
                                affected = ExecutePostgresDeleteBatch(
                                    postgresConnection,
                                    dest.TableInfo,
                                    chunk,
                                    dbConnection.Transaction);
                            }
                            catch (Exception batchError) when (batchError is not OperationCanceledException)
                            {
                                // A PostgreSQL failure is already undone down to the
                                // savepoint; any other one never reached the server.
                                ReportBatchFallback(batchError);
                            }
                        }

                        if (affected != null)
                        {
                            intAffected += affected.Value;
                            rowsSinceCommit += chunk.Count;
                            affectedSinceCommit += affected.Value;
                            return;
                        }

                        foreach (var ri in chunk)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            int rowAffected = WriteDelete(ri);
                            intAffected += rowAffected;
                            rowsSinceCommit++;
                            affectedSinceCommit += rowAffected;
                        }
                    }

                    int rowsPerDelete = isPostgres && !hasRowHooks ? statementSize : 1;
                    deleteWatch.Start();
                    for (int offset = 0; offset < deletes.Count; offset += rowsPerDelete)
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        var chunk = deletes.Skip(offset).Take(rowsPerDelete).ToList();
                        DeleteRows(chunk);

                        nroRegs += chunk.Count;

                        if (sw.ElapsedMilliseconds > 500)
                        {
                            messageHandler.SendStatus($"Syncing {dest.TableInfo.TableName}: {nroRegs}/{max}  (Affected: {intAffected} | Skipped: {cntSkipped} | Errors: {cntErrors}){sw.ElapsedMilliseconds}ms", null, true);
                            OnProgress(nroRegs, max);
                            sw.Restart();
                        }

                        CommitWhenFull();
                    }
                    deleteWatch.Stop();

                    hooksWatch.Start();
                    RunHook(options.PostBatchSql);
                    hooksWatch.Stop();
                    postBatchHookRan = true;

                    if (firstError != null && !dest.TableInfo.IgnoreConflictErrors)
                    {
                        rowErrorsThrown = true;
                        throw new InvalidOperationException(
                            $"Falha ao sincronizar {dest.TableInfo.FormattedTableName}. " +
                            $"{cntErrors} operação(ões) falharam. Primeiro erro: {firstError.Message}",
                            firstError);
                    }

                    if (useTransaction)
                    {
                        dbConnection.CommitTransaction();
                        result.CommitCount++;
                    }
                }
                catch
                {
                    if (useTransaction)
                    {
                        // Only the piece since the last commit is still open. Pieces the
                        // batch size already committed stay committed.
                        dbConnection.RollbackTransaction();
                        result.RolledBack = true;
                        intAffected -= affectedSinceCommit;
                    }
                    throw;
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception e)
            {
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

                result.AffectedRows = intAffected;
                result.ErrorCount = cntErrors;
                result.SkippedCount = cntSkipped;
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
            if (!string.IsNullOrWhiteSpace(sql))
                dbConnection.ExecuteSQL(sql);
        }

        private static int ExecutePostgresInsertBatch(
            NpgsqlConnection connection,
            Table destination,
            IReadOnlyList<string> columns,
            IEnumerable<IEnumerable<object>> rows,
            IDbTransaction transaction = null)
        {
            var table = destination.TableInfo;
            var columnTypes = columns.Select(column => destination.PostgresColumnTypes.GetValueOrDefault(column)).ToArray();
            var materializedRows = rows.Select(row => row.ToList()).ToList();
            if (materializedRows.Count == 0)
                return 0;

            var sql = new StringBuilder();
            sql.Append("INSERT INTO ")
                .Append(QuotePostgresIdentifier(table.TableSchema))
                .Append('.')
                .Append(QuotePostgresIdentifier(table.TableName))
                .Append(" (")
                .Append(string.Join(", ", columns.Select(QuotePostgresIdentifier)))
                .Append(") VALUES ");

            using var command = connection.CreateCommand();
            command.Transaction = transaction as NpgsqlTransaction;
            for (var rowIndex = 0; rowIndex < materializedRows.Count; rowIndex++)
            {
                var row = materializedRows[rowIndex];
                if (row.Count != columns.Count)
                {
                    throw new InvalidOperationException(
                        $"A linha {rowIndex + 1} possui {row.Count} valores, mas o INSERT espera " +
                        $"{columns.Count} colunas.");
                }

                if (rowIndex > 0)
                    sql.Append(", ");
                sql.Append('(');

                for (var columnIndex = 0; columnIndex < columns.Count; columnIndex++)
                {
                    if (columnIndex > 0)
                        sql.Append(", ");

                    var parameterName = $"p_{rowIndex}_{columnIndex}";
                    sql.Append('@').Append(parameterName);
                    command.Parameters.Add(CreatePostgresValueParameter(parameterName, row[columnIndex], columnTypes[columnIndex]));
                }

                sql.Append(')');
            }

            command.CommandText = WrapInSavepoint(sql.ToString(), transaction);
            try
            {
                return command.ExecuteNonQuery();
            }
            catch (PostgresException ex)
            {
                UndoToSavepoint(transaction);
                WritePostgresCommandDebug("INSERT", table, command, ex);
                throw;
            }
        }

        /// <summary>Updates one row by its key.</summary>
        private static int ExecutePostgresUpdate(
            NpgsqlConnection connection,
            Table destination,
            TableRow row,
            IDbTransaction transaction = null)
        {
            var table = destination.TableInfo;
            var columns = row.Data.Keys
                .Where(column => !string.IsNullOrWhiteSpace(column))
                .ToList();
            var keys = GetEffectiveKeys(table);
            if (keys.Count == 0)
                throw new InvalidOperationException(
                    $"A tabela {table.FormattedTableName} não possui chave configurada para UPDATE.");

            var sql = new StringBuilder()
                .Append("UPDATE ")
                .Append(QuotePostgresIdentifier(table.TableSchema))
                .Append('.')
                .Append(QuotePostgresIdentifier(table.TableName))
                .Append(" SET ");

            using var command = connection.CreateCommand();
            command.Transaction = transaction as NpgsqlTransaction;
            for (var index = 0; index < columns.Count; index++)
            {
                var column = columns[index];
                if (index > 0)
                    sql.Append(", ");
                var parameterName = $"value_{index}";
                sql.Append(QuotePostgresIdentifier(column))
                    .Append(" = @")
                    .Append(parameterName);
                command.Parameters.Add(CreatePostgresValueParameter(
                    parameterName,
                    row.Data[column].Value,
                    destination.PostgresColumnTypes.GetValueOrDefault(column)));
            }

            sql.Append(" WHERE ");
            for (var index = 0; index < keys.Count; index++)
            {
                var key = keys[index];
                if (!row.Data.TryGetValue(key, out var cell))
                    throw new InvalidOperationException(
                        $"A coluna-chave '{key}' não está presente nos dados de {table.FormattedTableName}.");
                if (index > 0)
                    sql.Append(" AND ");
                var parameterName = $"key_{index}";
                sql.Append(QuotePostgresIdentifier(key))
                    .Append(" = @")
                    .Append(parameterName);
                command.Parameters.Add(new NpgsqlParameter(
                    parameterName,
                    cell.Value ?? DBNull.Value));
            }

            command.CommandText = WrapInSavepoint(sql.ToString(), transaction);
            try
            {
                return command.ExecuteNonQuery();
            }
            catch (PostgresException ex)
            {
                UndoToSavepoint(transaction);
                WritePostgresCommandDebug("UPDATE", table, command, ex);
                throw;
            }
        }

        /// <summary>Deletes one row by its key.</summary>
        private static int ExecutePostgresDelete(
            NpgsqlConnection connection,
            TableInfo table,
            TableRow row,
            IDbTransaction transaction = null)
        {
            var keys = GetEffectiveKeys(table);
            if (keys.Count == 0)
                throw new InvalidOperationException(
                    $"A tabela {table.FormattedTableName} não possui chave configurada para DELETE.");

            var sql = new StringBuilder()
                .Append("DELETE FROM ")
                .Append(QuotePostgresIdentifier(table.TableSchema))
                .Append('.')
                .Append(QuotePostgresIdentifier(table.TableName))
                .Append(" WHERE ");

            using var command = connection.CreateCommand();
            command.Transaction = transaction as NpgsqlTransaction;
            for (var index = 0; index < keys.Count; index++)
            {
                var key = keys[index];
                if (!row.Data.TryGetValue(key, out var cell))
                    throw new InvalidOperationException(
                        $"A coluna-chave '{key}' não está presente nos dados de {table.FormattedTableName}.");
                if (index > 0)
                    sql.Append(" AND ");
                var parameterName = $"key_{index}";
                sql.Append(QuotePostgresIdentifier(key))
                    .Append(" = @")
                    .Append(parameterName);
                command.Parameters.Add(new NpgsqlParameter(
                    parameterName,
                    cell.Value ?? DBNull.Value));
            }

            command.CommandText = WrapInSavepoint(sql.ToString(), transaction);
            try
            {
                return command.ExecuteNonQuery();
            }
            catch (PostgresException ex)
            {
                UndoToSavepoint(transaction);
                WritePostgresCommandDebug("DELETE", table, command, ex);
                throw;
            }
        }

        /// <summary>
        /// Updates several rows with one command: every column travels as one typed array
        /// and <c>unnest</c> lines them up. A batch then costs one round trip, and one pass
        /// over the table, instead of one per row. Returns null when the values cannot be
        /// sent as typed arrays; the caller then writes the rows one by one.
        /// </summary>
        private static int? ExecutePostgresUpdateBatch(
            NpgsqlConnection connection,
            Table destination,
            List<TableRow> rows,
            IDbTransaction transaction = null)
        {
            var parameters = new List<NpgsqlParameter>();
            string sql = BuildPostgresUpdateBatch(destination, rows, parameters);
            if (sql == null)
                return null;

            return ExecutePostgresBatch(connection, destination.TableInfo, "UPDATE", sql, parameters, transaction);
        }

        /// <summary>
        /// The statement of a batched update with its parameters, or null when the values
        /// cannot travel as typed arrays.
        /// </summary>
        private static string BuildPostgresUpdateBatch(Table destination, List<TableRow> rows, List<NpgsqlParameter> parameters)
        {
            var table = destination.TableInfo;
            var columns = rows[0].Data.Keys
                .Where(column => !string.IsNullOrWhiteSpace(column))
                .ToList();
            var keys = GetEffectiveKeys(table);
            if (keys.Count == 0)
                throw new InvalidOperationException(
                    $"A tabela {table.FormattedTableName} não possui chave configurada para UPDATE.");

            // The arrays and their aliases are collected first: the unnest call can only be
            // written once every column, the keys included, has contributed its array.
            var arrays = new StringBuilder();
            var aliases = new StringBuilder();
            var set = new StringBuilder();
            var join = new StringBuilder();

            for (var index = 0; index < columns.Count; index++)
            {
                string name = $"value_{index}";
                var type = destination.PostgresColumnTypes.GetValueOrDefault(columns[index]);
                // Unnest returns scalar elements, so an array-valued cell must be written individually.
                if (type is PostgresArrayType)
                    return null;

                var array = BuildTypedColumnArray(rows, columns[index], type?.InternalName switch
                {
                    "jsonb" => typeof(string),
                    "bytea" => typeof(byte[]),
                    _ => null
                });
                if (array == null)
                    return null;

                if (index > 0)
                    set.Append(", ");
                set.Append(QuotePostgresIdentifier(columns[index])).Append(" = v.").Append(QuotePostgresIdentifier(name));
                AddArrayParameter(parameters, arrays, aliases, index, name, array);
                if (type != null)
                {
                    parameters[^1].NpgsqlDbType = NpgsqlDbType.Array |
                        (type.InternalName == "jsonb" ? NpgsqlDbType.Jsonb : NpgsqlDbType.Bytea);
                }
            }

            for (var index = 0; index < keys.Count; index++)
            {
                string name = $"key_{index}";
                var array = BuildTypedColumnArray(rows, keys[index]);
                if (array == null)
                    return null;

                if (index > 0)
                    join.Append(" AND ");
                join.Append("t.").Append(QuotePostgresIdentifier(keys[index])).Append(" = v.").Append(QuotePostgresIdentifier(name));
                AddArrayParameter(parameters, arrays, aliases, columns.Count + index, name, array);
            }

            return new StringBuilder()
                .Append("UPDATE ")
                .Append(QuotePostgresIdentifier(table.TableSchema))
                .Append('.')
                .Append(QuotePostgresIdentifier(table.TableName))
                .Append(" t SET ")
                .Append(set)
                .Append(" FROM unnest(")
                .Append(arrays)
                .Append(") AS v(")
                .Append(aliases)
                .Append(") WHERE ")
                .Append(join)
                .ToString();
        }

        /// <summary>Deletes several rows with one command, the keys travelling as typed arrays.</summary>
        private static int? ExecutePostgresDeleteBatch(
            NpgsqlConnection connection,
            TableInfo table,
            List<TableRow> rows,
            IDbTransaction transaction = null)
        {
            var parameters = new List<NpgsqlParameter>();
            string sql = BuildPostgresDeleteBatch(table, rows, parameters);
            if (sql == null)
                return null;

            return ExecutePostgresBatch(connection, table, "DELETE", sql, parameters, transaction);
        }

        /// <summary>The statement of a batched delete with its parameters, or null when the keys cannot travel as typed arrays.</summary>
        private static string BuildPostgresDeleteBatch(TableInfo table, List<TableRow> rows, List<NpgsqlParameter> parameters)
        {
            var keys = GetEffectiveKeys(table);
            if (keys.Count == 0)
                throw new InvalidOperationException(
                    $"A tabela {table.FormattedTableName} não possui chave configurada para DELETE.");

            var arrays = new StringBuilder();
            var aliases = new StringBuilder();
            var join = new StringBuilder();

            for (var index = 0; index < keys.Count; index++)
            {
                string name = $"key_{index}";
                var array = BuildTypedColumnArray(rows, keys[index]);
                if (array == null)
                    return null;

                if (index > 0)
                    join.Append(" AND ");
                join.Append("t.").Append(QuotePostgresIdentifier(keys[index])).Append(" = v.").Append(QuotePostgresIdentifier(name));
                AddArrayParameter(parameters, arrays, aliases, index, name, array);
            }

            return new StringBuilder()
                .Append("DELETE FROM ")
                .Append(QuotePostgresIdentifier(table.TableSchema))
                .Append('.')
                .Append(QuotePostgresIdentifier(table.TableName))
                .Append(" t USING unnest(")
                .Append(arrays)
                .Append(") AS v(")
                .Append(aliases)
                .Append(") WHERE ")
                .Append(join)
                .ToString();
        }

        private static int ExecutePostgresBatch(
            NpgsqlConnection connection,
            TableInfo table,
            string operation,
            string sql,
            List<NpgsqlParameter> parameters,
            IDbTransaction transaction)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction as NpgsqlTransaction;
            foreach (var parameter in parameters)
                command.Parameters.Add(parameter);
            command.CommandText = WrapInSavepoint(sql.ToString(), transaction);

            try
            {
                return command.ExecuteNonQuery();
            }
            catch (PostgresException ex)
            {
                UndoToSavepoint(transaction);
                WritePostgresCommandDebug(operation, table, command, ex);
                throw;
            }
        }

        private static void AddArrayParameter(
            List<NpgsqlParameter> parameters,
            StringBuilder arrays,
            StringBuilder aliases,
            int index,
            string name,
            Array array)
        {
            if (index > 0)
            {
                arrays.Append(", ");
                aliases.Append(", ");
            }

            arrays.Append('@').Append(name);
            aliases.Append(QuotePostgresIdentifier(name));
            parameters.Add(new NpgsqlParameter(name, array));
        }

        /// <summary>
        /// Values of one column of the batch as an array typed after the values themselves,
        /// so the provider sends a column with a known element type. Nulls take no part in
        /// the inference and stay null. Returns null when no type can be inferred, or when
        /// the column mixes types (or is missing in a row): the provider then has to type
        /// each row on its own.
        /// </summary>
        private static Array BuildTypedColumnArray(List<TableRow> rows, string column, Type elementType = null)
        {
            var values = new object[rows.Count];
            for (var index = 0; index < rows.Count; index++)
            {
                if (rows[index].Data == null || !rows[index].Data.TryGetValue(column, out var cell))
                    return null;

                object value = cell?.Value;
                values[index] = value;
                if (value == null || value is DBNull)
                    continue;

                var type = value.GetType();
                if (elementType == null)
                    elementType = type;
                else if (elementType != type)
                    return null;
            }

            if (elementType == null)
                return null;

            Type arrayType = elementType.IsValueType
                ? typeof(Nullable<>).MakeGenericType(elementType)
                : elementType;
            var array = Array.CreateInstance(arrayType, values.Length);
            for (var index = 0; index < values.Length; index++)
            {
                if (values[index] != null && values[index] is not DBNull)
                    array.SetValue(values[index], index);
            }

            return array;
        }

        /// <summary>
        /// Wraps a command in a savepoint when it runs inside a transaction: PostgreSQL
        /// aborts a transaction at its first failed command, and without the savepoint one
        /// bad row would take every later command of the transaction down with it. The
        /// statements travel together, so this costs no extra round trip.
        /// </summary>
        private static string WrapInSavepoint(string sql, IDbTransaction transaction) =>
            transaction is NpgsqlTransaction
                ? $"SAVEPOINT {StatementSavepoint}; {sql}; RELEASE SAVEPOINT {StatementSavepoint}"
                : sql;

        /// <summary>
        /// Takes the transaction back to the savepoint of a failed command, which never
        /// reached its RELEASE, so that it accepts commands again.
        /// </summary>
        private static void UndoToSavepoint(IDbTransaction transaction)
        {
            if (transaction is NpgsqlTransaction npgsql)
                npgsql.Rollback(StatementSavepoint);
        }

        private static NpgsqlParameter CreatePostgresValueParameter(string name, object value, PostgresType type)
        {
            var parameter = new NpgsqlParameter(name, value ?? DBNull.Value);
            if (type != null)
                parameter.DataTypeName = $"{type.Namespace}.{type.InternalName}";
            return parameter;
        }

        private static void WritePostgresCommandDebug(
            string operation,
            TableInfo table,
            NpgsqlCommand command,
            PostgresException exception)
        {
            Debug.WriteLine($"PostgreSQL {operation} em {table.FormattedTableName}");
            Debug.WriteLine($"SQL ({command.CommandText.Length} caracteres, {command.Parameters.Count} parâmetros):");
            Debug.WriteLine(command.CommandText);

            if (exception.Position > 0)
            {
                var position = Math.Max(0, exception.Position - 1);
                var start = Math.Max(0, position - 160);
                var length = Math.Min(command.CommandText.Length - start, 320);
                Debug.WriteLine($"Trecho próximo da posição {exception.Position}:");
                Debug.WriteLine(command.CommandText.Substring(start, length));
            }
        }

        private static string QuotePostgresIdentifier(string identifier)
        {
            if (string.IsNullOrWhiteSpace(identifier))
                throw new InvalidOperationException("Schema ou nome de coluna PostgreSQL vazio.");

            return $"\"{identifier.Replace("\"", "\"\"")}\"";
        }

    }

    /// <summary>Counters for one batch applied by <see cref="DbSyncRunner"/>.</summary>
    public class SyncExecutionResult
    {
        /// <summary>Rows the provider reported as affected.</summary>
        public int AffectedRows { get; set; }

        /// <summary>Rows that failed. A failed INSERT batch counts all of its rows.</summary>
        public int ErrorCount { get; set; }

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

        /// <summary>Transactions the batch committed before the final one.</summary>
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
