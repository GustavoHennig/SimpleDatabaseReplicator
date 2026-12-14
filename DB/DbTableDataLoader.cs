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
using SqlKata;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;

namespace SimpleDatabaseReplicator.DB
{
    internal sealed class DbTableDataLoader(DbCon connection)
    {
        public Table Load(TableInfo table, TableReadWindow window, string filter, CancellationToken cancellationToken)
        {
            var query = SelectTable(table, filter);
            if (window.RangeColumn != null)
            {
                ReplicationColumnTypes.ValidateKeys(table, new[] { window.RangeColumn });
                query.WhereBetween(window.RangeColumn, window.FirstKey, window.LastKey);
            }

            if (window.Limit > 0)
            {
                var order = ReplicationColumnTypes.GetEffectiveKeys(table)
                    .Prepend(table.ColumnOrderByName)
                    .Where(column => !string.IsNullOrWhiteSpace(column))
                    .Distinct(StringComparer.Ordinal);
                query.OrderBy(order.ToArray()).Limit(window.Limit).Offset(window.Offset);
            }

            var result = new Table(table);
            ReadRows(query, result, cancellationToken);
            LoadIdentity(result, cancellationToken);
            return result;
        }

        public Table LoadMatching(TableInfo table, Table source, CancellationToken cancellationToken)
        {
            var result = LoadMatching(table, source.Data, cancellationToken);
            if (source.Data.Count > 0)
                LoadIdentity(result, cancellationToken);
            return result;
        }

        internal Table LoadMatching(TableInfo table, IReadOnlyDictionary<string, TableRow> rowsByKey,
            CancellationToken cancellationToken)
        {
            var result = new Table(table);
            if (rowsByKey.Count == 0)
                return result;

            var keys = ReplicationColumnTypes.GetEffectiveKeys(table);
            var rowsPerQuery = Math.Max(1, Math.Min(200, 900 / keys.Count));
            foreach (var rows in rowsByKey.Values.Chunk(rowsPerQuery))
            {
                var query = SelectTable(table, null);
                if (keys.Count == 1)
                {
                    var key = keys[0];
                    query.WhereIn(key, rows.Select(row => row.Data[key].Value));
                }
                else
                {
                    foreach (var row in rows)
                    {
                        query.OrWhere(group =>
                        {
                            foreach (var key in keys)
                                group.Where(key, row.Data[key].Value);
                            return group;
                        });
                    }
                }
                ReadRows(query, result, cancellationToken);
            }

            if (result.Data.Keys.Any(key => !rowsByKey.ContainsKey(key)))
                throw new InvalidOperationException(
                    $"The destination uses different matching rules or key types for table '{table.FormattedTableName}'.");

            return result;
        }

        public void ValidateBatchKeys(TableInfo table, string rangeColumn, string filter, CancellationToken cancellationToken)
        {
            var keys = ReplicationColumnTypes.GetEffectiveKeys(table);
            if (keys.Count == 0)
                throw new InvalidOperationException($"Table '{table.FormattedTableName}' needs a replication key.");

            var required = rangeColumn == null ? keys : keys.Append(rangeColumn).Distinct(StringComparer.Ordinal);
            var nulls = SelectTable(table, filter).SelectRaw("1").Where(group =>
            {
                foreach (var key in required)
                    group.OrWhereNull(key);
                return group;
            }).Limit(1);
            if (HasRows(nulls, cancellationToken))
                throw new InvalidOperationException($"Table '{table.FormattedTableName}' has a NULL matching key or range value.");

            var duplicates = SelectTable(table, filter).Select(keys.ToArray()).GroupBy(keys.ToArray())
                .HavingRaw("COUNT(*) > 1").Limit(1);
            if (HasRows(duplicates, cancellationToken))
                throw DuplicateKey(table, keys);
        }

        public long? FindNextRangeStart(TableInfo table, string column, string filter, long? after,
            CancellationToken cancellationToken)
        {
            var query = SelectTable(table, filter).Select(column).WhereNotNull(column).OrderBy(column).Limit(1);
            if (after.HasValue)
                query.Where(column, ">", after.Value);

            using var reader = Execute(query, cancellationToken);
            if (!reader.Read())
            {
                cancellationToken.ThrowIfCancellationRequested();
                return null;
            }

            var value = reader.GetValue(0);
            if (value is sbyte or byte or short or ushort or int or uint or long)
                return Convert.ToInt64(value);
            if (value is decimal number && number == decimal.Truncate(number) &&
                number >= long.MinValue && number <= long.MaxValue)
                return (long)number;

            throw new InvalidOperationException($"Range column '{column}' must contain signed 64-bit integers.");
        }

        private bool HasRows(Query query, CancellationToken cancellationToken)
        {
            using var reader = Execute(query, cancellationToken);
            bool hasRows = reader.Read();
            cancellationToken.ThrowIfCancellationRequested();
            return hasRows;
        }

        private void ReadRows(Query query, Table result, CancellationToken cancellationToken)
        {
            try
            {
                var table = result.TableInfo;
                var selected = ReplicationColumnTypes.SelectedColumns(table);
                using var reader = Execute(query.Select(selected), cancellationToken);
                var keys = ReplicationColumnTypes.GetEffectiveKeys(table);
                result.PostgresColumnTypes = ReplicationColumnTypes.ReadTypes(reader, table, keys);
                var columnNames = Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToArray();

                if (!columnNames.SequenceEqual(selected, StringComparer.Ordinal))
                    throw new InvalidOperationException($"The columns of '{table.FormattedTableName}' changed. Reload the table schema.");

                while (reader.Read())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var row = new TableRow(columnNames.Length);
                    for (int index = 0; index < columnNames.Length; index++)
                    {
                        object value = reader.GetValue(index);
                        row.Data.Add(columnNames[index], new DataObjects.TableCell(value == DBNull.Value ? null : value));
                    }

                    row.BuildCompositeKey(keys);
                    if (!result.Data.TryAdd(row.KeyValue, row))
                        throw DuplicateKey(table, keys);
                }

                // Some providers stop the reader without throwing after a cancellation.
                cancellationToken.ThrowIfCancellationRequested();
            }
            catch (Exception) when (cancellationToken.IsCancellationRequested)
            {
                cancellationToken.ThrowIfCancellationRequested();
                throw;
            }
        }

        private void LoadIdentity(Table result, CancellationToken cancellationToken)
        {
            var table = result.TableInfo;
            if (!table.EnableIdentitySync)
                return;

            var column = table.Columns.FirstOrDefault(column => column.IsAutoIncrement);
            if (column == null)
                return;

            var dialect = connection.DbConnectionInfo.DbType;
            if (dialect is not SQL.Databases.PostgresDbType)
                throw new NotSupportedException("Sequence synchronization requires PostgreSQL.");

            var parameters = new Dictionary<string, object>
            {
                ["@table"] = dialect.Qualify(table.TableSchema, table.TableName),
                ["@column"] = column.Name
            };
            using (var reader = connection.ExecuteCatalogReader(
                "SELECT pg_get_serial_sequence(@table, @column)", cancellationToken, parameters))
            {
                if (!reader.Read() || reader.IsDBNull(0))
                    throw new InvalidOperationException($"No sequence found for {table.FormattedTableName}.{column.Name}.");
                result.IdentityName = reader.GetString(0);
            }

            using var sequence = connection.ExecuteCatalogReader(
                "SELECT pg_sequence_last_value(CAST(@sequence AS regclass))", cancellationToken,
                new Dictionary<string, object> { ["@sequence"] = result.IdentityName });
            if (sequence.Read() && !sequence.IsDBNull(0))
                result.IdentityValue = sequence.GetInt64(0);
        }

        private IDataReader Execute(Query query, CancellationToken cancellationToken) =>
            connection.ExecuteDataReader(connection.DbConnectionInfo.DbType.KataCompiler.Compile(query), cancellationToken);

        private static Query SelectTable(TableInfo table, string filter)
        {
            var name = string.IsNullOrEmpty(table.TableSchema) ? table.TableName : $"{table.TableSchema}.{table.TableName}";
            var query = new Query(name);
            if (string.IsNullOrWhiteSpace(filter))
                return query;

            var condition = filter.Trim();
            if (condition.StartsWith("where", StringComparison.OrdinalIgnoreCase) &&
                (condition.Length == 5 || char.IsWhiteSpace(condition[5])))
                condition = condition[5..].Trim();
            if (condition.Length == 0)
                throw new InvalidOperationException("The row filter must contain a SQL predicate.");

            // Job filters are user-authored SQL in the source provider's dialect.
            return query.WhereRaw("(" + condition + ")");
        }

        private static InvalidOperationException DuplicateKey(TableInfo table, IReadOnlyList<string> keys) =>
            new($"Table '{table.FormattedTableName}' returned a duplicate key. " +
                $"Verify that ({string.Join(", ", keys)}) identifies a single row.");
    }

    internal readonly record struct TableReadWindow(
        string RangeColumn = null, long FirstKey = 0, long LastKey = 0, int Limit = 0, long Offset = 0);
}
