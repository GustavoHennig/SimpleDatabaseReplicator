using Npgsql;
using SimpleDatabaseReplicator.SQL.Databases;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;

namespace SimpleDatabaseReplicator.DB.SchemaCompare
{
    /// <summary>
    /// Reads a PostgreSQL schema from the catalogs with one query per concern for the whole
    /// database. The table-by-table path of <see cref="DatabaseSchema.Load"/> costs six round
    /// trips per table, minutes on a large database over a slow link.
    /// Npgsql still describes every column type, and the nullability and the auto-increment come
    /// from the catalog columns Npgsql reads too, so both paths produce the same schema, with one
    /// difference: the column lookup of Npgsql skips partitioned tables and reports their columns
    /// as nullable and never auto-increment, where the catalogs report the real constraints.
    /// </summary>
    internal static class PostgresCatalogLoader
    {
        // PostgreSQL accepts at most 1664 columns in a result.
        private const int TypesPerQuery = 500;

        // The tables of pg_tables, which list the tables of the table-by-table path.
        private const string Tables = @"c.relkind IN ('r', 'p')
    AND n.nspname <> 'pg_catalog' AND n.nspname !~ '^pg_toast' AND n.nspname <> 'information_schema'";

        // The primary key columns come in the order of the table columns, as the table-by-table
        // path reports them.
        private const string ColumnsSql = @"
SELECT n.nspname, c.relname, a.attname, a.atttypid::bigint, a.atttypmod, format_type(a.atttypid, a.atttypmod),
       NOT a.attnotnull,
       pg_get_expr(d.adbin, d.adrelid),
       a.attidentity <> '' OR COALESCE(pg_get_expr(d.adbin, d.adrelid) LIKE 'nextval(%', false),
       EXISTS (SELECT 1 FROM pg_catalog.pg_index i
               WHERE i.indrelid = a.attrelid AND i.indisprimary AND a.attnum = ANY (i.indkey)),
       a.attidentity::text
FROM pg_catalog.pg_attribute a
JOIN pg_catalog.pg_class c ON c.oid = a.attrelid
JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
LEFT JOIN pg_catalog.pg_attrdef d ON d.adrelid = a.attrelid AND d.adnum = a.attnum
WHERE " + Tables + @"
  AND a.attnum > 0 AND NOT a.attisdropped
ORDER BY n.nspname, c.relname, a.attnum";

        // Same queries as the table-by-table path (LoadPgIndexes, LoadPgForeignKeys), for every
        // table at once.
        private const string IndexesSql = @"
SELECT ns.nspname, t.relname, i.relname, ix.indisunique,
       array_to_string(array_agg(a.attname ORDER BY k.ord), ','),
       pg_get_expr(ix.indpred, ix.indrelid)
FROM pg_index ix
JOIN pg_class t ON t.oid = ix.indrelid
JOIN pg_class i ON i.oid = ix.indexrelid
JOIN pg_namespace ns ON ns.oid = t.relnamespace
JOIN LATERAL unnest(ix.indkey) WITH ORDINALITY AS k(attnum, ord) ON true
JOIN pg_attribute a ON a.attrelid = t.oid AND a.attnum = k.attnum
WHERE NOT ix.indisprimary
  AND t.relkind IN ('r', 'p')
  AND ns.nspname <> 'pg_catalog' AND ns.nspname !~ '^pg_toast' AND ns.nspname <> 'information_schema'
GROUP BY ns.nspname, t.relname, i.relname, ix.indisunique, ix.indpred, ix.indrelid
ORDER BY ns.nspname, t.relname, i.relname";

        private const string ForeignKeysSql = @"
SELECT ns.nspname, t.relname, con.conname,
       string_agg(a1.attname, ',' ORDER BY k.ord),
       ns2.nspname, t2.relname,
       string_agg(a2.attname, ',' ORDER BY rk.ord2)
FROM pg_constraint con
JOIN pg_class t ON t.oid = con.conrelid
JOIN pg_namespace ns ON ns.oid = t.relnamespace
JOIN unnest(con.conkey) WITH ORDINALITY AS k(attnum, ord) ON true
JOIN unnest(con.confkey) WITH ORDINALITY AS rk(attnum, ord2) ON ord = ord2
JOIN pg_attribute a1 ON a1.attrelid = con.conrelid AND a1.attnum = k.attnum
JOIN pg_attribute a2 ON a2.attrelid = con.confrelid AND a2.attnum = rk.attnum
JOIN pg_class t2 ON t2.oid = con.confrelid
JOIN pg_namespace ns2 ON ns2.oid = t2.relnamespace
WHERE con.contype = 'f'
  AND t.relkind IN ('r', 'p')
  AND ns.nspname <> 'pg_catalog' AND ns.nspname !~ '^pg_toast' AND ns.nspname <> 'information_schema'
GROUP BY ns.nspname, t.relname, con.conname, ns2.nspname, t2.relname
ORDER BY ns.nspname, t.relname, con.conname";

        /// <summary>
        /// Fills <paramref name="schema"/> and returns true. Returns false when the server
        /// rejects one of the queries (an older version, a column type the type query cannot
        /// name), which leaves the caller to read the database table by table.
        /// </summary>
        /// <param name="report">Receives the name of each concern read, the number of tables and the share of the load done.</param>
        public static bool TryLoad(DbCon db, DatabaseSchema schema, IReadOnlyList<TableInfo> tables,
            Action<string, int, double> report, CancellationToken cancellationToken)
        {
            try
            {
                foreach (var table in tables)
                    schema.Tables[$"{table.TableSchema}.{table.TableName}"] = new SchemaTable(
                        table.TableSchema, table.TableName, schema.Tables.Comparer)
                    {
                        IsPartition = table.IsPartition,
                        IsPartitioned = table.IsPartitioned
                    };
                int count = tables.Count;
                report("table list", count, 0.2);

                var columns = ReadColumns(db, cancellationToken);
                report("columns", count, 0.5);

                var types = ReadTypes(db, columns, cancellationToken);
                foreach (var column in columns)
                {
                    if (!schema.Tables.TryGetValue($"{column.Schema}.{column.Table}", out var table))
                        continue;
                    var type = types[(column.TypeOid, column.TypeMod)];
                    var definition = new SchemaColumn
                    {
                        Name = column.Name,
                        DbTypeName = type.DbTypeName ?? type.TypeName,
                        SqlTypeDeclaration = column.TypeName,
                        IdentityGeneration = column.Identity,
                        Size = type.Size,
                        Precision = type.Precision,
                        Scale = type.Scale,
                        IsNullable = column.Nullable,
                        IsAutoIncrement = column.AutoIncrement
                    };
                    if (!string.IsNullOrEmpty(column.Default))
                        definition.DefaultExpression = column.Default;
                    table.Columns[column.Name] = definition;
                    if (column.PrimaryKey)
                        table.PrimaryKey.Add(column.Name);
                }

                using (var dr = db.ExecuteCatalogReader(IndexesSql, cancellationToken))
                {
                    while (dr.Read())
                    {
                        if (!schema.Tables.TryGetValue($"{dr.GetString(0)}.{dr.GetString(1)}", out var table))
                            continue;
                        var index = new SchemaIndex
                        {
                            Name = dr.IsDBNull(2) ? null : dr.GetString(2),
                            IsUnique = !dr.IsDBNull(3) && dr.GetBoolean(3),
                            Predicate = dr.IsDBNull(5) ? null : dr.GetString(5)
                        };
                        foreach (var c in SplitList(dr.IsDBNull(4) ? string.Empty : dr.GetString(4)))
                            index.Columns.Add(c);
                        table.Indexes.Add(index);
                    }
                }
                report("indexes", count, 0.85);

                using (var dr = db.ExecuteCatalogReader(ForeignKeysSql, cancellationToken))
                {
                    while (dr.Read())
                    {
                        if (!schema.Tables.TryGetValue($"{dr.GetString(0)}.{dr.GetString(1)}", out var table))
                            continue;
                        var foreignKey = new SchemaForeignKey
                        {
                            Name = dr.IsDBNull(2) ? null : dr.GetString(2),
                            RefSchema = dr.IsDBNull(4) ? null : dr.GetString(4),
                            RefTable = dr.IsDBNull(5) ? null : dr.GetString(5)
                        };
                        foreach (var c in SplitList(dr.IsDBNull(3) ? null : dr.GetString(3)))
                            foreignKey.Columns.Add(c);
                        foreach (var c in SplitList(dr.IsDBNull(6) ? null : dr.GetString(6)))
                            foreignKey.RefColumns.Add(c);
                        table.ForeignKeys.Add(foreignKey);
                    }
                }
                report("foreign keys", count, 1);
                return true;
            }
            catch (PostgresException ex) when (ex.SqlState.StartsWith("42", StringComparison.Ordinal) || ex.SqlState.StartsWith("22", StringComparison.Ordinal))
            {
                // Syntax, unknown object, invalid parameter value: not a query this server can run.
                return false;
            }
        }

        private static List<ColumnRow> ReadColumns(DbCon db, CancellationToken cancellationToken)
        {
            var columns = new List<ColumnRow>();
            using var dr = db.ExecuteCatalogReader(ColumnsSql, cancellationToken);
            while (dr.Read())
            {
                columns.Add(new ColumnRow
                {
                    Schema = dr.GetString(0),
                    Table = dr.GetString(1),
                    Name = dr.GetString(2),
                    TypeOid = dr.GetInt64(3),
                    TypeMod = dr.GetInt32(4),
                    TypeName = dr.GetString(5),
                    Nullable = dr.GetBoolean(6),
                    Default = dr.IsDBNull(7) ? null : dr.GetString(7),
                    AutoIncrement = dr.GetBoolean(8),
                    PrimaryKey = dr.GetBoolean(9),
                    Identity = dr.GetString(10) switch { "a" => "ALWAYS", "d" => "BY DEFAULT", _ => null }
                });
            }
            return columns;
        }

        /// <summary>
        /// Asks Npgsql to describe each distinct column type with one query: a NULL literal of a
        /// type is reported like a column of it. Reading the types from the catalogs instead
        /// would mean reimplementing what Npgsql reports for size, precision and scale.
        /// </summary>
        private static Dictionary<(long Oid, int Mod), TypeDescription> ReadTypes(DbCon db, List<ColumnRow> columns, CancellationToken cancellationToken)
        {
            var names = new Dictionary<(long Oid, int Mod), string>();
            foreach (var column in columns)
                names.TryAdd((column.TypeOid, column.TypeMod), column.TypeName);

            var types = new Dictionary<(long Oid, int Mod), TypeDescription>();
            foreach (var chunk in names.Chunk(TypesPerQuery))
            {
                string sql = "SELECT " + string.Join(", ", chunk.Select((type, i) => $"NULL::{type.Value} AS t{i}")) + " WHERE false";
                using var dr = db.ExecuteCatalogReader(sql, cancellationToken);
                DataTable table = dr.GetSchemaTable();
                for (int i = 0; i < chunk.Length; i++)
                {
                    DataRow row = table.Rows[i];
                    types[chunk[i].Key] = new TypeDescription
                    {
                        DbTypeName = row["DataTypeName"] as string,
                        TypeName = row["DataType"] is Type dataType ? dataType.Name : null,
                        Size = row["ColumnSize"] is DBNull ? 0 : Convert.ToInt32(row["ColumnSize"]),
                        Precision = row["NumericPrecision"] is DBNull ? 0 : Convert.ToInt32(row["NumericPrecision"]),
                        Scale = row["NumericScale"] is DBNull ? 0 : Convert.ToInt32(row["NumericScale"])
                    };
                }
            }
            return types;
        }

        private static IEnumerable<string> SplitList(string csv)
        {
            return (csv ?? string.Empty)
                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(c => c.Trim());
        }

        private sealed class ColumnRow
        {
            public string Schema { get; init; }
            public string Table { get; init; }
            public string Name { get; init; }
            public long TypeOid { get; init; }
            public int TypeMod { get; init; }
            public string TypeName { get; init; }
            public bool Nullable { get; init; }
            public string Default { get; init; }
            public bool AutoIncrement { get; init; }
            public bool PrimaryKey { get; init; }
            public string Identity { get; init; }
        }

        private sealed class TypeDescription
        {
            public string DbTypeName { get; init; }
            public string TypeName { get; init; }
            public int Size { get; init; }
            public int Precision { get; init; }
            public int Scale { get; init; }
        }
    }
}
