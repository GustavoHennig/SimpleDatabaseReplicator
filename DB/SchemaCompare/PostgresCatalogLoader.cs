using Npgsql;
using System;
using System.Collections.Generic;
using System.Data;
using System.Threading;

namespace SimpleDatabaseReplicator.DB.SchemaCompare
{
    /// <summary>Reads declarations directly from the server without splitting SQL or identifiers.</summary>
    internal static class PostgresCatalogLoader
    {
        public static void Load(DbCon db, DatabaseSchema schema, Action<string, int, double> report, CancellationToken token)
        {
            int major = ((NpgsqlConnection)db.DB).PostgreSqlVersion.Major;
            string identity = major >= 10 ? "a.attidentity::text" : "''";
            string generated = major >= 12 ? "a.attgenerated::text" : "''";
            var primaryKeys = new Dictionary<SchemaTable, SortedDictionary<int, string>>();

            Read($"""
                SELECT n.nspname, t.relname, a.attname, format_type(a.atttypid, a.atttypmod),
                       NOT a.attnotnull, pg_get_expr(d.adbin, d.adrelid), {identity}, {generated},
                       array_position(pk.conkey, a.attnum)
                FROM pg_catalog.pg_attribute a
                JOIN pg_catalog.pg_class t ON t.oid = a.attrelid
                JOIN pg_catalog.pg_namespace n ON n.oid = t.relnamespace
                LEFT JOIN pg_catalog.pg_attrdef d ON d.adrelid = a.attrelid AND d.adnum = a.attnum
                LEFT JOIN pg_catalog.pg_constraint pk ON pk.conrelid = t.oid AND pk.contype = 'p'
                WHERE t.relkind IN ('r','p') AND a.attnum > 0 AND NOT a.attisdropped
                  AND n.nspname NOT IN ('pg_catalog','information_schema') AND n.nspname !~ '^pg_toast'
                ORDER BY n.nspname, t.relname, a.attnum
                """, (table, row) =>
            {
                var name = row.GetString(2);
                var expression = row.IsDBNull(5) ? null : row.GetString(5);
                var mode = row.GetString(6) switch { "a" => "ALWAYS", "d" => "BY DEFAULT", _ => null };
                var kind = row.GetString(7) switch { "s" => "STORED", "v" => "VIRTUAL", _ => null };
                table.Columns.Add(name, new SchemaColumn
                {
                    Name = name,
                    SqlTypeDeclaration = row.GetString(3),
                    IsNullable = row.GetBoolean(4),
                    DefaultExpression = expression,
                    IdentityGeneration = mode,
                    IsGenerated = kind != null,
                    GenerationKind = kind,
                    IsAutoIncrement = mode != null || expression?.StartsWith("nextval(", StringComparison.Ordinal) == true
                });
                if (row.IsDBNull(8))
                    return;
                if (!primaryKeys.TryGetValue(table, out var keys))
                    primaryKeys.Add(table, keys = new());
                keys.Add(row.GetInt32(8), name);
            });
            foreach (var (table, keys) in primaryKeys)
                table.PrimaryKey.AddRange(keys.Values);
            report("columns", schema.Tables.Count, 0.55);

            Read("""
                SELECT n.nspname, t.relname, i.relname, ix.indisunique, pg_get_indexdef(i.oid)
                FROM pg_catalog.pg_index ix
                JOIN pg_catalog.pg_class t ON t.oid = ix.indrelid
                JOIN pg_catalog.pg_class i ON i.oid = ix.indexrelid
                JOIN pg_catalog.pg_namespace n ON n.oid = t.relnamespace
                WHERE NOT ix.indisprimary AND ix.indisvalid AND t.relkind IN ('r','p')
                  AND n.nspname NOT IN ('pg_catalog','information_schema') AND n.nspname !~ '^pg_toast'
                ORDER BY n.nspname, t.relname, i.relname
                """, (table, row) => table.Indexes.Add(new SchemaIndex
            {
                Name = row.GetString(2),
                IsUnique = row.GetBoolean(3),
                CreateSql = row.GetString(4)
            }));
            report("indexes", schema.Tables.Count, 0.8);

            Read("""
                SELECT n.nspname, t.relname, fk.conname, rn.nspname, rt.relname, pg_get_constraintdef(fk.oid)
                FROM pg_catalog.pg_constraint fk
                JOIN pg_catalog.pg_class t ON t.oid = fk.conrelid
                JOIN pg_catalog.pg_namespace n ON n.oid = t.relnamespace
                JOIN pg_catalog.pg_class rt ON rt.oid = fk.confrelid
                JOIN pg_catalog.pg_namespace rn ON rn.oid = rt.relnamespace
                WHERE fk.contype = 'f'
                ORDER BY n.nspname, t.relname, fk.conname
                """, (table, row) => table.ForeignKeys.Add(new SchemaForeignKey
            {
                Name = row.GetString(2),
                RefSchema = row.GetString(3),
                RefTable = row.GetString(4),
                Definition = row.GetString(5)
            }));
            report("foreign keys", schema.Tables.Count, 1);

            void Read(string sql, Action<SchemaTable, IDataRecord> append)
            {
                using var reader = db.ExecuteCatalogReader(sql, token);
                while (reader.Read())
                {
                    token.ThrowIfCancellationRequested();
                    if (schema.Tables.TryGetValue($"{reader.GetString(0)}.{reader.GetString(1)}", out var table))
                        append(table, reader);
                }
                token.ThrowIfCancellationRequested();
            }
        }
    }
}
