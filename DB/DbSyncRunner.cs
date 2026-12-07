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

        public void ExecuteSyncIntoTable(List<TableRow> l, Table dest, CancellationToken cancellationToken, string postUpdateSQL = null, TableInfo optionsTable = null)
        {
            var result = new SyncExecutionResult();
            LastExecutionResult = result;

            var options = optionsTable ?? dest.TableInfo;
            bool useTransaction = options.RunInTransaction;

            // Declared outside the try so the finally can publish them to the result even
            // when the batch stops halfway through a fatal error.
            int intAffected = 0;
            int cntErrors = 0;
            int cntSkipped = 0;
            Exception firstError = null;
            bool rowErrorsThrown = false;
            bool preBatchHookRan = false;
            bool postBatchHookRan = false;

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
                    RunHook(options.PreBatchSql);
                    preBatchHookRan = true;

                    var db = new QueryFactory(dbConnection.EffectiveConnection, dbType.KataCompiler);

                    Stopwatch sw = Stopwatch.StartNew();



                // First handle all NotExistsInDestination in batches.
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
                // Row hooks run per row, so a batch must not group several rows when they are set.
                bool hasRowHooks = !string.IsNullOrWhiteSpace(options.PreRowSql) ||
                    !string.IsNullOrWhiteSpace(options.PostRowSql);
                var batchSize = hasRowHooks
                    ? 1
                    : Math.Max(1, Math.Min(200, safeParameterLimit / Math.Max(1, columns.Count)));
                var insertBatches = inserts
                    .Select((row, index) => new { row, index })
                    .GroupBy(x => x.index / batchSize)
                    .Select(g => g.Select(x => x.row).ToList());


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

                        if (dbConnection.DB is NpgsqlConnection postgresConnection)
                        {
                            intAffected += ExecutePostgresInsertBatch(
                                postgresConnection,
                                dest.TableInfo,
                                columns,
                                values,
                                dbConnection.Transaction);
                        }
                        else
                        {
                            intAffected += db.Query(dest.TableInfo.FormattedTableName)
                                .Insert(columns, values);
                        }

                        RunHook(options.PostRowSql);

                        nroRegs += batch.Count;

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
                }


                foreach (TableRow ri in l.Where(ri => !ri.NotExistsInDestination && ri.DifferentFromDestination))
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    try
                    {
                        RunHook(options.PreRowSql);

                        if (dbConnection.DB is NpgsqlConnection postgresConnection)
                        {
                            intAffected += ExecutePostgresUpdate(
                                postgresConnection,
                                dest.TableInfo,
                                ri,
                                dbConnection.Transaction);
                        }
                        else
                        {
                            var query = db.Query(dest.TableInfo.FormattedTableName);
                            foreach (var key in GetEffectiveKeys(dest.TableInfo))
                            {
                                query = query.Where(key, ri.Data[key].Value);
                            }

                            intAffected += query.Update(ri.GetValues());
                        }

                        RunHook(options.PostRowSql);

                        // For debug:
                        //dbType.KataCompiler.Compile(db.Query(dest.TableInfo.TableName).Where(dest.TableInfo.ColumnKeyName, ri.Key).AsUpdate(ri.Data)).Sql.ToString();

                        if (!string.IsNullOrEmpty(postUpdateSQL))
                        {
                            // TODO: It's needed to run on source
                            // bd.ExecuteSQL(rib.getPostUpdate(JobCallBack.PostUpdateSQL));
                        }
                    }
                    catch (Exception error)
                    {
                        cntErrors++;
                        firstError ??= error;
                        messageHandler.SendError(error.Message, null);
                    }

                    nroRegs++;

                    if (sw.ElapsedMilliseconds > 500)
                    {
                        messageHandler.SendStatus($"Syncing {dest.TableInfo.TableName}: {nroRegs}/{max}  (Affected: {intAffected} | Skipped: {cntSkipped} | Errors: {cntErrors}){sw.ElapsedMilliseconds}ms", null, true);
                        OnProgress(nroRegs, max);
                        sw.Restart();
                    }
                }

                // Mirror deletes run last: destination rows without a source counterpart.
                foreach (TableRow ri in l.Where(ri => ri.NotExistsInSource && ri.DifferentFromDestination))
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    try
                    {
                        RunHook(options.PreRowSql);

                        if (dbConnection.DB is NpgsqlConnection postgresConnection)
                        {
                            intAffected += ExecutePostgresDelete(postgresConnection, dest.TableInfo, ri, dbConnection.Transaction);
                        }
                        else
                        {
                            var query = db.Query(dest.TableInfo.FormattedTableName);
                            foreach (var key in GetEffectiveKeys(dest.TableInfo))
                            {
                                query = query.Where(key, ri.Data[key].Value);
                            }

                            intAffected += query.Delete();
                        }

                        RunHook(options.PostRowSql);
                    }
                    catch (Exception error)
                    {
                        cntErrors++;
                        firstError ??= error;
                        messageHandler.SendError(error.Message, null);
                    }

                    nroRegs++;

                    if (sw.ElapsedMilliseconds > 500)
                    {
                        messageHandler.SendStatus($"Syncing {dest.TableInfo.TableName}: {nroRegs}/{max}  (Affected: {intAffected} | Skipped: {cntSkipped} | Errors: {cntErrors}){sw.ElapsedMilliseconds}ms", null, true);
                        OnProgress(nroRegs, max);
                        sw.Restart();
                    }
                }

                RunHook(options.PostBatchSql);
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
                        dbConnection.CommitTransaction();
                }
                catch
                {
                    if (useTransaction)
                    {
                        dbConnection.RollbackTransaction();
                        result.RolledBack = true;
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
                result.AffectedRows = intAffected;
                result.ErrorCount = cntErrors;
                result.SkippedCount = cntSkipped;
                result.FirstErrorMessage = firstError?.Message;

                // A hook pair must stay balanced: when the batch dies after "SQL before the
                // batch" ran (failure, rollback or cancellation), its counterpart still runs,
                // so a session setting such as replication suppression is never left on a
                // pooled connection. Never mask the batch result with a cleanup failure.
                if (preBatchHookRan && !postBatchHookRan)
                {
                    try
                    {
                        RunHook(options.PostBatchSql);
                    }
                    catch (Exception e)
                    {
                        messageHandler.SendError(
                            $"Could not run the SQL after the batch: {e.Message}", null);
                    }
                }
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
            TableInfo table,
            IReadOnlyList<string> columns,
            IEnumerable<IEnumerable<object>> rows,
            IDbTransaction transaction = null)
        {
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
                    command.Parameters.Add(new NpgsqlParameter(parameterName, row[columnIndex] ?? DBNull.Value));
                }

                sql.Append(')');
            }

            command.CommandText = sql.ToString();
            try
            {
                return command.ExecuteNonQuery();
            }
            catch (PostgresException ex)
            {
                WritePostgresCommandDebug("INSERT", table, command, ex);
                throw;
            }
        }

        private static int ExecutePostgresUpdate(
            NpgsqlConnection connection,
            TableInfo table,
            TableRow row,
            IDbTransaction transaction = null)
        {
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
                command.Parameters.Add(new NpgsqlParameter(
                    parameterName,
                    row.Data[column].Value ?? DBNull.Value));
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

            command.CommandText = sql.ToString();
            try
            {
                return command.ExecuteNonQuery();
            }
            catch (PostgresException ex)
            {
                WritePostgresCommandDebug("UPDATE", table, command, ex);
                throw;
            }
        }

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

            command.CommandText = sql.ToString();
            try
            {
                return command.ExecuteNonQuery();
            }
            catch (PostgresException ex)
            {
                WritePostgresCommandDebug("DELETE", table, command, ex);
                throw;
            }
        }

        /// <summary>
        /// Key columns used to locate a row for UPDATE/DELETE: the declared primary keys,
        /// falling back to the manually configured key column.
        /// </summary>
        private static List<string> GetEffectiveKeys(TableInfo table)
        {
            var keys = table.Keys
                .Where(key => !string.IsNullOrWhiteSpace(key))
                .ToList();
            if (keys.Count == 0 && !string.IsNullOrWhiteSpace(table.ColumnKeyName))
                keys.Add(table.ColumnKeyName);
            return keys;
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

        /// <summary>True when the batch ran in a transaction that was rolled back.</summary>
        public bool RolledBack { get; set; }
    }
}
