using SimpleDatabaseReplicator.SQL.Databases;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SimpleDatabaseReplicator.DB.SchemaCompare
{
    internal class DatabaseSchema
    {
        public BaseDbType DbType { get; }
        public Dictionary<string, SchemaTable> Tables { get; } = new(StringComparer.OrdinalIgnoreCase);

        public DatabaseSchema(BaseDbType dbType)
        {
            DbType = dbType;
        }

        public static DatabaseSchema Load(DbCon db, bool includePartitions)
        {
            var schema = new DatabaseSchema(db.DbConnectionInfo.DbType);
            var tables = DbSchemaLoader.GetAllTables(db);
            DbSchemaLoader.LoadTableInfoSchema(db, tables);
            foreach (var t in tables)
            {
                var st = new SchemaTable(t.TableSchema, t.TableName);
                foreach (var c in t.Columns)
                {
                    st.Columns[c.Name] = new SchemaColumn
                    {
                        Name = c.Name,
                        DbTypeName = c.DbTypeName ?? c.TypeName,
                        Size = c.DefinedSize,
                        Precision = c.Precision,
                        Scale = c.Decimals,
                        IsNullable = c.AllowNull,
                        IsAutoIncrement = c.IsAutoIncrement
                    };
                }
                st.PrimaryKey.AddRange(t.Keys);
                schema.Tables[$"{t.TableSchema}.{t.TableName}"] = st;
            }
            // Postgres-specific: load indexes and foreign keys
            if (db.DbConnectionInfo.DbType is PostgresDbType)
            {
                LoadPgIndexes(db, schema);
                LoadPgForeignKeys(db, schema);
            }
            return schema;
        }

        private static void LoadPgIndexes(DbCon db, DatabaseSchema schema)
        {
            string sql = @"
SELECT ns.nspname AS schema_name,
       t.relname  AS table_name,
       ix.indisunique AS is_unique,
       array_to_string(array_agg(a.attname ORDER BY k.ord), ',') AS cols
FROM pg_index ix
JOIN pg_class t ON t.oid = ix.indrelid
JOIN pg_namespace ns ON ns.oid = t.relnamespace
JOIN LATERAL unnest(ix.indkey) WITH ORDINALITY AS k(attnum, ord) ON true
JOIN pg_attribute a ON a.attrelid = t.oid AND a.attnum = k.attnum
WHERE ns.nspname NOT IN ('pg_catalog','information_schema') AND NOT ix.indisprimary
GROUP BY ns.nspname, t.relname, ix.indisunique";

            using var dr = db.ExecuteDataReader(sql);
            while (dr.Read())
            {
                string schemaName = dr["schema_name"].ToString();
                string tableName = dr["table_name"].ToString();
                bool isUnique = Convert.ToBoolean(dr["is_unique"]);
                string colsCsv = dr["cols"].ToString();
                var key = $"{schemaName}.{tableName}";
                if (!schema.Tables.TryGetValue(key, out var st)) continue;
                var idx = new SchemaIndex { IsUnique = isUnique };
                foreach (var c in colsCsv.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                    idx.Columns.Add(c.Trim());
                st.Indexes.Add(idx);
            }
        }

        private static void LoadPgForeignKeys(DbCon db, DatabaseSchema schema)
        {
            string sql = @"
WITH fk AS (
  SELECT con.oid,
         ns.nspname  AS schema_name,
         t.relname   AS table_name,
         ns2.nspname AS ref_schema,
         t2.relname  AS ref_table,
         con.conkey,
         con.confkey,
         con.conrelid,
         con.confrelid
  FROM pg_constraint con
  JOIN pg_class t  ON t.oid = con.conrelid
  JOIN pg_namespace ns ON ns.oid = t.relnamespace
  JOIN pg_class t2 ON t2.oid = con.confrelid
  JOIN pg_namespace ns2 ON ns2.oid = t2.relnamespace
  WHERE con.contype='f' AND ns.nspname NOT IN ('pg_catalog','information_schema')
)
SELECT schema_name,
       table_name,
       ref_schema,
       ref_table,
       array_to_string(array_agg(a1.attname ORDER BY ord), ',') AS cols,
       array_to_string(array_agg(a2.attname ORDER BY ord), ',') AS ref_cols
FROM fk
JOIN LATERAL unnest(conkey) WITH ORDINALITY AS k(attnum, ord) ON true
JOIN LATERAL unnest(confkey) WITH ORDINALITY AS rk(attnum, ord2) ON ord=ord2
JOIN pg_attribute a1 ON a1.attrelid = conrelid AND a1.attnum = k.attnum
JOIN pg_attribute a2 ON a2.attrelid = confrelid AND a2.attnum = rk.attnum
GROUP BY schema_name, table_name, ref_schema, ref_table";

            using var dr = db.ExecuteDataReader(sql);
            while (dr.Read())
            {
                string schemaName = dr["schema_name"].ToString();
                string tableName = dr["table_name"].ToString();
                string refSchema = dr["ref_schema"].ToString();
                string refTable = dr["ref_table"].ToString();
                string colsCsv = dr["cols"].ToString();
                string refColsCsv = dr["ref_cols"].ToString();
                var key = $"{schemaName}.{tableName}";
                if (!schema.Tables.TryGetValue(key, out var st)) continue;
                var fk = new SchemaForeignKey { RefSchema = refSchema, RefTable = refTable };
                foreach (var c in colsCsv.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) fk.Columns.Add(c.Trim());
                foreach (var c in refColsCsv.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) fk.RefColumns.Add(c.Trim());
                st.ForeignKeys.Add(fk);
            }
        }
    }

    internal class SchemaTable
    {
        public string Schema { get; }
        public string Name { get; }
        public Dictionary<string, SchemaColumn> Columns { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<string> PrimaryKey { get; } = new();
        public List<SchemaIndex> Indexes { get; } = new();
        public List<SchemaForeignKey> ForeignKeys { get; } = new();

        public SchemaTable(string schema, string name)
        {
            Schema = schema;
            Name = name;
        }
    }

    internal class SchemaColumn
    {
        public string Name { get; set; }
        public string DbTypeName { get; set; }
        public int Size { get; set; }
        public int Precision { get; set; }
        public int Scale { get; set; }
        public bool IsNullable { get; set; }
        public bool IsAutoIncrement { get; set; }

        public string NormalizedType()
        {
            if (string.IsNullOrWhiteSpace(DbTypeName)) return "";
            var type = DbTypeName.Trim();
            // Append size/precision/scale when available
            if (Precision > 0)
            {
                return $"{type}({Precision}{(Scale > 0 ? "," + Scale : "")})";
            }
            if (Size > 0 && !type.Contains("("))
            {
                return $"{type}({Size})";
            }
            return type;
        }
    }

    internal class SchemaIndex
    {
        public bool IsUnique { get; set; }
        public List<string> Columns { get; set; } = new();
    }

    internal class SchemaForeignKey
    {
        public List<string> Columns { get; set; } = new();
        public string RefSchema { get; set; }
        public string RefTable { get; set; }
        public List<string> RefColumns { get; set; } = new();
    }

    internal enum DiffType
    {
        CreateTable,
        AddColumn,
        AlterColumnType,
        AlterColumnNullability,
        AddPrimaryKey,
        AddIndex,
        AddForeignKey
    }

    internal class DiffItem
    {
        public DiffType Type { get; set; }
        public string Schema { get; set; }
        public string Table { get; set; }
        public string Column { get; set; }
        public SchemaColumn SourceColumn { get; set; }
        public List<string> PrimaryKey { get; set; }
        public SchemaIndex Index { get; set; }
        public SchemaForeignKey ForeignKey { get; set; }
    }
}




