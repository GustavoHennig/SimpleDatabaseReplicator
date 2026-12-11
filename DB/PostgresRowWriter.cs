using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Linq;
using System.Text;
using Npgsql;
using Npgsql.PostgresTypes;
using NpgsqlTypes;
using static SimpleDatabaseReplicator.DB.ReplicationColumnTypes;

namespace SimpleDatabaseReplicator.DB
{
    internal static class PostgresRowWriter
    {
        /// <summary>
        /// Savepoint that wraps every command run inside an explicit transaction on
        /// PostgreSQL. A failed command is then undone alone instead of aborting the
        /// transaction and every command after it.
        /// </summary>
        private const string StatementSavepoint = "sdr_statement";

        internal static int InsertBatch(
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
                        $"Row {rowIndex + 1} has {row.Count} values. INSERT expects " +
                        $"{columns.Count} columns.");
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

            return Execute(command, sql.ToString(), table, "INSERT");
        }

        /// <summary>Updates one row by its key.</summary>
        internal static int Update(
            NpgsqlConnection connection,
            Table destination,
            TableRow row,
            IDbTransaction transaction = null)
        {
            var table = destination.TableInfo;
            var keys = GetEffectiveKeys(table);
            var columns = row.Data.Keys.Except(keys, StringComparer.Ordinal).ToList();
            if (keys.Count == 0)
                throw new InvalidOperationException(
                    $"Table {table.FormattedTableName} has no key configured for UPDATE.");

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
                        $"Key column '{key}' is missing from {table.FormattedTableName}.");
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

            return Execute(command, sql.ToString(), table, "UPDATE");
        }

        /// <summary>Deletes one row by its key.</summary>
        internal static int Delete(
            NpgsqlConnection connection,
            TableInfo table,
            TableRow row,
            IDbTransaction transaction = null)
        {
            var keys = GetEffectiveKeys(table);
            if (keys.Count == 0)
                throw new InvalidOperationException(
                    $"Table {table.FormattedTableName} has no key configured for DELETE.");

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
                        $"Key column '{key}' is missing from {table.FormattedTableName}.");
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

            return Execute(command, sql.ToString(), table, "DELETE");
        }

        /// <summary>
        /// Updates several rows with one command: every column travels as one typed array
        /// and <c>unnest</c> lines them up. A batch then costs one round trip, and one pass
        /// over the table, instead of one per row. Returns null when the values cannot be
        /// sent as typed arrays; the caller then writes the rows one by one.
        /// </summary>
        internal static int? UpdateBatch(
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
        internal static string BuildPostgresUpdateBatch(Table destination, List<TableRow> rows, List<NpgsqlParameter> parameters)
        {
            var table = destination.TableInfo;
            var keys = GetEffectiveKeys(table);
            var columns = rows[0].Data.Keys.Except(keys, StringComparer.Ordinal).ToList();
            if (keys.Count == 0)
                throw new InvalidOperationException(
                    $"Table {table.FormattedTableName} has no key configured for UPDATE.");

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
        internal static int? DeleteBatch(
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
        internal static string BuildPostgresDeleteBatch(TableInfo table, List<TableRow> rows, List<NpgsqlParameter> parameters)
        {
            var keys = GetEffectiveKeys(table);
            if (keys.Count == 0)
                throw new InvalidOperationException(
                    $"Table {table.FormattedTableName} has no key configured for DELETE.");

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
            return Execute(command, sql, table, operation);
        }

        private static int Execute(NpgsqlCommand command, string sql, TableInfo table, string operation)
        {
            command.CommandTimeout = DbCon.CommandTimeoutSeconds;
            command.CommandText = WrapInSavepoint(sql, command.Transaction);

            try
            {
                return command.ExecuteNonQuery();
            }
            catch (PostgresException ex)
            {
                UndoToSavepoint(command.Transaction);
                Debug.WriteLine($"PostgreSQL {operation} on {table.FormattedTableName} failed ({ex.SqlState}, position {ex.Position}).");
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

        private static string QuotePostgresIdentifier(string identifier)
        {
            if (string.IsNullOrWhiteSpace(identifier))
                throw new InvalidOperationException("A PostgreSQL identifier cannot be empty.");

            return $"\"{identifier.Replace("\"", "\"\"")}\"";
        }

    }
}
