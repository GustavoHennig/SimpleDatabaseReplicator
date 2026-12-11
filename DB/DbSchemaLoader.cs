using Npgsql;
using SimpleDatabaseReplicator.SQL.Databases;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;

namespace SimpleDatabaseReplicator.DB
{
    internal static class DbSchemaLoader
    {
        public static List<TableInfo> GetAllTables(DbCon dbCon, CancellationToken cancellationToken = default,
            bool includePartitions = true)
        {
            var provider = dbCon.DbConnectionInfo.DbType;
            bool hasPartitionCatalog = dbCon.DB is NpgsqlConnection postgres && postgres.PostgreSqlVersion.Major >= 10;
            const string postgresTables = """
                SELECT n.nspname AS schema_name, c.relname AS table_name,
                       c.relispartition, c.relkind = 'p' AS is_partitioned
                FROM pg_catalog.pg_class c
                JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
                WHERE c.relkind IN ('r', 'p')
                  AND n.nspname NOT IN ('information_schema', 'pg_catalog')
                  AND n.nspname NOT LIKE 'pg_toast%'
                  AND n.nspname NOT LIKE 'pg_temp_%'
                """;
            string sql = hasPartitionCatalog
                ? postgresTables + (includePartitions ? "" : "\nAND NOT c.relispartition") + "\nORDER BY n.nspname, c.relname"
                : provider.AllTablesCommand;
            var tables = new List<TableInfo>();
            using (IDataReader reader = dbCon.ExecuteCatalogReader(sql, cancellationToken))
            {
                while (reader.Read())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    tables.Add(new TableInfo(provider, reader["schema_name"] as string, reader["table_name"] as string)
                    {
                        IsPartition = hasPartitionCatalog && reader.GetBoolean(2),
                        IsPartitioned = hasPartitionCatalog && reader.GetBoolean(3)
                    });
                }
            }
            cancellationToken.ThrowIfCancellationRequested();
            return tables;
        }


        public static void LoadTableInfoSchema(DbCon dbCon, IEnumerable<TableInfo> tables, CancellationToken cancellationToken = default)
        {

            foreach (var table in tables.Where(w => !w.IsSchemaLoaded))
            {
                cancellationToken.ThrowIfCancellationRequested();
                LoadTableInfoSchema(dbCon, table, cancellationToken);
            }
        }

        public static void LoadTableInfoSchema(DbCon db, TableInfo table, CancellationToken cancellationToken = default)
        {
            var dialect = db.DbConnectionInfo.DbType;
            var name = dialect.Qualify(table.TableSchema, table.TableName);
            var keys = ReadPrimaryKey(db, table, cancellationToken);
            using var reader = db.ExecuteDataReader($"SELECT * FROM {name} WHERE 1 = 0", cancellationToken);
            var schema = reader.GetSchemaTable() ?? throw new InvalidOperationException($"No column metadata for {name}.");
            var columns = new List<TableColumn>(schema.Rows.Count);
            foreach (DataRow row in schema.Rows)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (schema.Columns.Contains("IsHidden") && row["IsHidden"] is true)
                    continue;

                string column = row.Field<string>("ColumnName");
                columns.Add(new TableColumn
                {
                    Name = column,
                    Checked = true,
                    IsKey = keys.Contains(column, StringComparer.Ordinal),
                    DefinedSize = Number(row, "ColumnSize"),
                    AllowNull = row["AllowDBNull"] is DBNull || Convert.ToBoolean(row["AllowDBNull"]),
                    TypeName = (row["DataType"] as Type)?.Name,
                    DbTypeName = schema.Columns.Contains("DataTypeName") ? row["DataTypeName"] as string : null,
                    Precision = Number(row, "NumericPrecision"),
                    Decimals = Number(row, "NumericScale"),
                    IsAutoIncrement = row["IsAutoIncrement"] is true
                });
            }

            cancellationToken.ThrowIfCancellationRequested();
            table.Columns = columns;
            table.Keys = keys;
            if (keys.Count == 1 && string.IsNullOrWhiteSpace(table.ColumnKeyName))
                table.ColumnKeyName = keys[0];

            static int Number(DataRow row, string field) => row.IsNull(field) ? 0 : Convert.ToInt32(row[field]);
        }

        private static List<string> ReadPrimaryKey(DbCon db, TableInfo table, CancellationToken cancellationToken)
        {
            // Driver key metadata may include unique indexes and follows column rather than key order.
            var dialect = db.DbConnectionInfo.DbType;
            var sql = dialect switch
            {
                PostgresDbType => """
                    SELECT a.attname FROM pg_catalog.pg_constraint c
                    JOIN pg_catalog.pg_class t ON t.oid = c.conrelid
                    JOIN pg_catalog.pg_namespace n ON n.oid = t.relnamespace
                    CROSS JOIN LATERAL unnest(c.conkey) WITH ORDINALITY AS k(attnum, position)
                    JOIN pg_catalog.pg_attribute a ON a.attrelid = t.oid AND a.attnum = k.attnum
                    WHERE c.contype = 'p' AND n.nspname = @schema AND t.relname = @table
                    ORDER BY k.position
                    """,
                SqLiteDbType => "SELECT name FROM pragma_table_info(@table) WHERE pk > 0 ORDER BY pk",
                SqlServerDbType => """
                    SELECT k.COLUMN_NAME FROM INFORMATION_SCHEMA.KEY_COLUMN_USAGE k
                    JOIN INFORMATION_SCHEMA.TABLE_CONSTRAINTS c
                      ON c.CONSTRAINT_SCHEMA = k.CONSTRAINT_SCHEMA AND c.CONSTRAINT_NAME = k.CONSTRAINT_NAME
                     AND c.TABLE_SCHEMA = k.TABLE_SCHEMA AND c.TABLE_NAME = k.TABLE_NAME
                    WHERE c.CONSTRAINT_TYPE = 'PRIMARY KEY' AND k.TABLE_SCHEMA = @schema AND k.TABLE_NAME = @table
                    ORDER BY k.ORDINAL_POSITION
                    """,
                MysqlDbType => """
                    SELECT COLUMN_NAME FROM INFORMATION_SCHEMA.KEY_COLUMN_USAGE
                    WHERE TABLE_SCHEMA = @schema AND TABLE_NAME = @table AND CONSTRAINT_NAME = 'PRIMARY'
                    ORDER BY ORDINAL_POSITION
                    """,
                _ => throw new NotSupportedException($"Cannot load keys for {dialect.GetType().Name}.")
            };
            var parameters = new Dictionary<string, object> { ["@table"] = table.TableName };
            if (dialect is not SqLiteDbType)
                parameters.Add("@schema", table.TableSchema);
            using var reader = db.ExecuteCatalogReader(sql, cancellationToken, parameters);
            var keys = new List<string>();
            while (reader.Read())
            {
                cancellationToken.ThrowIfCancellationRequested();
                keys.Add(reader.GetString(0));
            }
            return keys;
        }
    }
}
