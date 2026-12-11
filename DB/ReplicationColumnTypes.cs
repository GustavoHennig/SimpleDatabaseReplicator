using Npgsql;
using Npgsql.PostgresTypes;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;

namespace SimpleDatabaseReplicator.DB
{
    internal sealed class UnsupportedReplicationKeyException(string message) : InvalidOperationException(message);

    internal static class ReplicationColumnTypes
    {
        internal static List<string> GetEffectiveKeys(TableInfo table)
        {
            var keys = table.Keys?.Where(key => !string.IsNullOrWhiteSpace(key)).ToList() ?? new List<string>();
            if (keys.Count == 0 && !string.IsNullOrWhiteSpace(table.ColumnKeyName))
                keys.Add(table.ColumnKeyName);
            return keys;
        }

        internal static string[] SelectedColumns(TableInfo table)
        {
            var selected = table.Columns.Where(column => column.Checked).Select(column => column.Name).ToArray();
            if (selected.Length == 0)
                throw new InvalidOperationException($"No columns selected for '{table.FormattedTableName}'. Review the Columns tab in the table editor.");
            var keys = GetEffectiveKeys(table);
            if (keys.Count == 0)
                throw new InvalidOperationException($"Configure a matching key for '{table.FormattedTableName}'.");
            foreach (var key in keys)
            {
                if (!selected.Contains(key, StringComparer.Ordinal))
                    throw new InvalidOperationException($"Select matching key '{key}' for '{table.FormattedTableName}'.");
            }
            return selected;
        }

        internal static PostgresType GetBaseType(PostgresType type)
        {
            while (type is PostgresDomainType domain)
                type = domain.BaseType;
            return type;
        }

        internal static bool RequiresExplicitType(PostgresType type) =>
            type is PostgresArrayType ||
            type is { Namespace: "pg_catalog", InternalName: "jsonb" or "bytea" };

        internal static void ValidateKeys(TableInfo table, IEnumerable<string> keys)
        {
            var keyNames = new HashSet<string>(keys, StringComparer.Ordinal);
            foreach (var column in table.Columns)
            {
                if (keyNames.Contains(column.Name))
                    ValidateKey(table, column.Name, column.DbTypeName, column.TypeName, null);
            }
        }

        internal static void ValidateKeys(DbCon db, TableInfo table, IEnumerable<string> keys, CancellationToken cancellationToken = default)
        {
            var provider = db.DbConnectionInfo.DbType;
            var tableName = provider.Qualify(table.TableSchema, table.TableName);
            using var reader = db.ExecuteCatalogReader($"SELECT * FROM {tableName} WHERE 1 = 0", cancellationToken);
            ReadTypes(reader, table, keys);
        }

        internal static Dictionary<string, PostgresType> ReadTypes(IDataReader reader, TableInfo table, IEnumerable<string> keys)
        {
            var keyNames = new HashSet<string>(keys, StringComparer.Ordinal);
            var types = new Dictionary<string, PostgresType>(StringComparer.Ordinal);
            for (int index = 0; index < reader.FieldCount; index++)
            {
                var column = reader.GetName(index);
                var type = GetBaseType((reader as CancellableDataReader)?.GetPostgresType(index));
                if (RequiresExplicitType(type))
                    types.Add(column, type);
                if (keyNames.Contains(column))
                    ValidateKey(table, column, reader.GetDataTypeName(index), reader.GetFieldType(index)?.Name, type);
            }
            return types;
        }

        private static void ValidateKey(TableInfo table, string column, string dbType, string clrType, PostgresType postgresType)
        {
            if (RequiresExplicitType(postgresType) ||
                string.Equals(dbType, "jsonb", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(dbType, "bytea", StringComparison.OrdinalIgnoreCase) ||
                dbType?.EndsWith("[]", StringComparison.Ordinal) == true ||
                clrType?.EndsWith("]", StringComparison.Ordinal) == true)
            {
                throw new UnsupportedReplicationKeyException(
                    $"Column '{column}' of table '{table.FormattedTableName}' has type '{dbType ?? clrType}' and cannot be used as a replication key. Select another key column.");
            }
        }
    }
}
