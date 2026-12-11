using SimpleDatabaseReplicator.SQL.Databases;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace SimpleDatabaseReplicator.DB.SchemaCompare
{
    internal class DatabaseSchema
    {
        public BaseDbType DbType { get; }
        public Dictionary<string, SchemaTable> Tables { get; }

        public DatabaseSchema(BaseDbType dbType)
        {
            DbType = dbType;
            Tables = new(dbType is PostgresDbType ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Reads every table of the database. PostgreSQL is read from the catalogs with one query
        /// per concern (<see cref="PostgresCatalogLoader"/>). Every other engine takes one query
        /// per table for the columns, and so does PostgreSQL when its catalogs could not be read,
        /// plus one more per table for the defaults, the indexes and the foreign keys: minutes on
        /// a large database over a slow link. <paramref name="progress"/> follows that work and
        /// <paramref name="cancellationToken"/> stops it.
        /// </summary>
        public static DatabaseSchema Load(DbCon db, bool includePartitions, IProgress<SchemaLoadProgress> progress = null,
            CancellationToken cancellationToken = default)
        {
            var tracker = new LoadTracker(progress);
            var tables = DbSchemaLoader.GetAllTables(db, cancellationToken, includePartitions);
            if (db.DbConnectionInfo.DbType is PostgresDbType)
            {
                var catalog = new DatabaseSchema(db.DbConnectionInfo.DbType);
                if (PostgresCatalogLoader.TryLoad(db, catalog, tables, tracker.Stage, cancellationToken))
                    return catalog;
            }
            return LoadTableByTable(db, tables, tracker, cancellationToken);
        }

        /// <summary>
        /// Reads each table with queries of its own: the columns on every engine, then the
        /// defaults, the indexes and the foreign keys of PostgreSQL or the extras of SQLite.
        /// </summary>
        private static DatabaseSchema LoadTableByTable(DbCon db, IReadOnlyList<TableInfo> tables,
            LoadTracker tracker, CancellationToken cancellationToken)
        {
            var schema = new DatabaseSchema(db.DbConnectionInfo.DbType);
            bool isPostgres = db.DbConnectionInfo.DbType is PostgresDbType;
            bool isSqlite = db.DbConnectionInfo.DbType is SqLiteDbType;
            tracker.UsePasses(tables.Count, isPostgres ? 4 : isSqlite ? 2 : 1, "columns");

            foreach (var t in tables)
            {
                cancellationToken.ThrowIfCancellationRequested();
                DbSchemaLoader.LoadTableInfoSchema(db, t, cancellationToken);
                var st = new SchemaTable(t.TableSchema, t.TableName, schema.Tables.Comparer)
                {
                    IsPartition = t.IsPartition,
                    IsPartitioned = t.IsPartitioned
                };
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
                tracker.Advance();
            }
            // Postgres-specific: load defaults, indexes and foreign keys
            if (isPostgres)
            {
                LoadPgColumnDefaults(db, schema, tracker.NextPass("defaults"), cancellationToken);
                LoadPgIndexes(db, schema, tracker.NextPass("indexes"), cancellationToken);
                LoadPgForeignKeys(db, schema, tracker.NextPass("foreign keys"), cancellationToken);
            }
            else if (isSqlite)
            {
                // SQLite best-effort defaults and indexes
                LoadSqliteExtras(db, schema, tracker.NextPass("indexes"), cancellationToken);
            }
            return schema;
        }

        /// <summary>
        /// Reports the load position. The passes over the tables are reported table by table,
        /// throttled so a fast local database does not flood the listener with one callback per
        /// table; a catalog query reports its concern of the whole database once.
        /// </summary>
        private sealed class LoadTracker
        {
            private readonly IProgress<SchemaLoadProgress> progress;
            private readonly Stopwatch clock = new();
            private int total;
            private int passCount;
            private string stage;
            private int pass;
            private int current;
            private int reported;

            public LoadTracker(IProgress<SchemaLoadProgress> progress)
            {
                this.progress = progress;
            }

            /// <summary>Switches to passes over the tables, each read with one query per table.</summary>
            public void UsePasses(int tableCount, int passCount, string firstStage)
            {
                total = Math.Max(tableCount, 1);
                this.passCount = passCount;
                stage = firstStage;
                pass = 0;
                current = 0;
                reported = -1;
            }

            /// <summary>Moves to the next pass over the tables, read with another query per table.</summary>
            public LoadTracker NextPass(string name)
            {
                stage = name;
                pass++;
                current = 0;
                reported = -1;
                return this;
            }

            /// <summary>Counts one table of the current pass as read.</summary>
            public void Advance()
            {
                current++;
                // SQLite counts the rows of sqlite_master, which need not match the table list.
                int done = Math.Min(current, total);
                if (progress == null || done == reported)
                    return;
                // The first and the last table of a pass are always reported, so the listener
                // sees the pass start and end; the tables in between at most every 80 ms.
                bool first = reported < 0;
                bool last = done == total;
                if (!first && !last && clock.ElapsedMilliseconds < 80)
                    return;
                clock.Restart();
                reported = done;
                progress.Report(new SchemaLoadProgress
                {
                    Stage = stage,
                    Current = done,
                    Total = total,
                    Fraction = (pass + done / (double)total) / passCount
                });
            }

            /// <summary>Reports a concern of the whole database, read at once by a catalog query.</summary>
            public void Stage(string name, int tableCount, double fraction)
            {
                progress?.Report(new SchemaLoadProgress
                {
                    Stage = name,
                    Current = tableCount,
                    Total = tableCount,
                    Fraction = fraction
                });
            }
        }

        private static void LoadPgIndexes(DbCon db, DatabaseSchema schema, LoadTracker tracker, CancellationToken cancellationToken)
        {
            foreach (var kv in schema.Tables)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var st = kv.Value;
                string qSchema = st.Schema.Replace("'", "''");
                string qTable  = st.Name.Replace("'", "''");
                string sql = $@"
SELECT i.relname AS index_name,
       ix.indisunique AS is_unique,
       array_to_string(array_agg(a.attname ORDER BY k.ord), ',') AS cols,
       pg_get_expr(ix.indpred, ix.indrelid) AS predicate
FROM pg_index ix
JOIN pg_class t ON t.oid = ix.indrelid
JOIN pg_class i ON i.oid = ix.indexrelid
JOIN pg_namespace ns ON ns.oid = t.relnamespace
JOIN LATERAL unnest(ix.indkey) WITH ORDINALITY AS k(attnum, ord) ON true
JOIN pg_attribute a ON a.attrelid = t.oid AND a.attnum = k.attnum
WHERE ns.nspname = '{qSchema}' AND t.relname = '{qTable}' AND NOT ix.indisprimary
GROUP BY i.relname, ix.indisunique, ix.indpred, ix.indrelid";

                using var dr = db.ExecuteDataReader(sql, cancellationToken);
                while (dr.Read())
                {
                    string indexName = dr.IsDBNull(0) ? null : dr.GetString(0);
                    bool isUnique    = !dr.IsDBNull(1) && dr.GetBoolean(1);
                    string colsCsv   = dr.IsDBNull(2) ? string.Empty : dr.GetString(2);
                    string predicate = dr.IsDBNull(3) ? null : dr.GetString(3);
                    var idx = new SchemaIndex { IsUnique = isUnique, Name = indexName, Predicate = predicate };
                    foreach (var c in colsCsv.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                        idx.Columns.Add(c.Trim());
                    st.Indexes.Add(idx);
                }
                tracker.Advance();
            }
        }

        private static void LoadPgForeignKeys(DbCon db, DatabaseSchema schema, LoadTracker tracker, CancellationToken cancellationToken)
        {
            foreach (var kv in schema.Tables)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var st = kv.Value;
                string qSchema = st.Schema.Replace("'", "''");
                string qTable  = st.Name.Replace("'", "''");
                string sql = $@"
SELECT con.conname AS name,
       string_agg(a1.attname, ',' ORDER BY k.ord) AS col,
       ns2.nspname AS ref_schema,
       t2.relname AS ref_table,
       string_agg(a2.attname, ',' ORDER BY rk.ord2) AS ref_col
FROM pg_constraint con
JOIN pg_class t  ON t.oid = con.conrelid
JOIN pg_namespace ns ON ns.oid = t.relnamespace
JOIN unnest(con.conkey) WITH ORDINALITY AS k(attnum, ord) ON true
JOIN unnest(con.confkey) WITH ORDINALITY AS rk(attnum, ord2) ON ord=ord2
JOIN pg_attribute a1 ON a1.attrelid = con.conrelid AND a1.attnum = k.attnum
JOIN pg_attribute a2 ON a2.attrelid = con.confrelid AND a2.attnum = rk.attnum
JOIN pg_class t2 ON t2.oid = con.confrelid
JOIN pg_namespace ns2 ON ns2.oid = t2.relnamespace
WHERE ns.nspname='{qSchema}' AND t.relname='{qTable}' AND con.contype='f'
GROUP BY con.conname, ns2.nspname, t2.relname";

                using var dr = db.ExecuteDataReader(sql, cancellationToken);
                while (dr.Read())
                {
                    string name = dr.IsDBNull(0) ? null : dr.GetString(0);
                    string col = dr.IsDBNull(1) ? null : dr.GetString(1);
                    string refSchema = dr.IsDBNull(2) ? null : dr.GetString(2);
                    string refTable = dr.IsDBNull(3) ? null : dr.GetString(3);
                    string refCol = dr.IsDBNull(4) ? null : dr.GetString(4);
                    var fk = new SchemaForeignKey { Name = name, RefSchema = refSchema, RefTable = refTable };
                    foreach (var c in (col ?? string.Empty).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) fk.Columns.Add(c.Trim());
                    foreach (var c in (refCol ?? string.Empty).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) fk.RefColumns.Add(c.Trim());
                    st.ForeignKeys.Add(fk);
                }
                tracker.Advance();
            }
        }

        private static void LoadPgColumnDefaults(DbCon db, DatabaseSchema schema, LoadTracker tracker, CancellationToken cancellationToken)
        {
            foreach (var kv in schema.Tables)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var st = kv.Value;
                string qSchema = st.Schema.Replace("'", "''");
                string qTable  = st.Name.Replace("'", "''");
                string sql = $@"
SELECT column_name, column_default
FROM information_schema.columns
WHERE table_schema = '{qSchema}' AND table_name = '{qTable}'";

                using var dr = db.ExecuteDataReader(sql, cancellationToken);
                while (dr.Read())
                {
                    string colName = dr.IsDBNull(0) ? null : dr.GetString(0);
                    string def     = dr.IsDBNull(1) ? null : dr.GetString(1);
                    if (def == null || string.IsNullOrEmpty(colName)) continue;
                    if (st.Columns.TryGetValue(colName, out var col))
                    {
                        col.DefaultExpression = def;
                    }
                }
                tracker.Advance();
            }
        }

        private static void LoadSqliteExtras(DbCon db, DatabaseSchema schema, LoadTracker tracker, CancellationToken cancellationToken)
        {
            string sql = "SELECT name, sql FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%'";
            using var dr = db.ExecuteDataReader(sql, cancellationToken);
            while (dr.Read())
            {
                cancellationToken.ThrowIfCancellationRequested();
                string tableName = Convert.ToString(dr["name"]);
                string createSql = Convert.ToString(dr["sql"]) ?? string.Empty;
                var key = $"main.{tableName}";
                if (!schema.Tables.TryGetValue(key, out var st)) continue;

                int open = createSql.IndexOf('(');
                int close = createSql.LastIndexOf(')');
                if (open < 0 || close < 0 || close <= open) continue;
                var inner = createSql.Substring(open + 1, close - open - 1);
                var parts = inner.Split(',');
                foreach (var raw in parts)
                {
                    var line = raw.Trim();
                    if (line.StartsWith("PRIMARY", StringComparison.OrdinalIgnoreCase) ||
                        line.StartsWith("UNIQUE", StringComparison.OrdinalIgnoreCase) ||
                        line.StartsWith("FOREIGN", StringComparison.OrdinalIgnoreCase))
                        continue;

                    var tokens = line.Split(new[] { ' ', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                    if (tokens.Length == 0) continue;
                    var colName = tokens[0].Trim('"');
                    if (st.Columns.TryGetValue(colName, out var col))
                    {
                        var idx = Array.FindIndex(tokens, t => string.Equals(t, "DEFAULT", StringComparison.OrdinalIgnoreCase));
                        if (idx >= 0 && idx + 1 < tokens.Length)
                        {
                            var rest = string.Join(" ", tokens.Skip(idx + 1));
                            var cutKeywords = new[] { "NOT", "NULL", "PRIMARY", "UNIQUE", "CHECK", "REFERENCES", ")" };
                            foreach (var kw in cutKeywords)
                            {
                                var p = rest.IndexOf(" " + kw + " ", StringComparison.OrdinalIgnoreCase);
                                if (p > 0) { rest = rest.Substring(0, p).Trim(); break; }
                            }
                            col.DefaultExpression = rest.Trim();
                        }
                    }
                }
                string sqlIdx = $"SELECT name, sql FROM sqlite_master WHERE type='index' AND tbl_name='{tableName.Replace("'","''")}'";
                using var dr2 = db.ExecuteDataReader(sqlIdx);
                while (dr2.Read())
                {
                    string idxName = Convert.ToString(dr2["name"]);
                    string idxSql = Convert.ToString(dr2["sql"]) ?? string.Empty;
                    bool isUnique = idxSql.IndexOf("UNIQUE", StringComparison.OrdinalIgnoreCase) >= 0;
                    int pOpen = idxSql.IndexOf('(');
                    int pClose = idxSql.LastIndexOf(')');
                    if (pOpen > 0 && pClose > pOpen)
                    {
                        var cols = idxSql.Substring(pOpen + 1, pClose - pOpen - 1).Split(',').Select(s => s.Trim().Trim('"','`','[',']')).ToList();
                        var idx = new SchemaIndex { Name = idxName, IsUnique = isUnique };
                        foreach (var c in cols) idx.Columns.Add(c);
                        st.Indexes.Add(idx);
                    }
                }
                tracker.Advance();
            }
        }
    }

    /// <summary>Position of a <see cref="DatabaseSchema"/> load, reported while the tables are read.</summary>
    internal readonly struct SchemaLoadProgress
    {
        /// <summary>
        /// What is being read: "table list", "columns", "defaults", "indexes" or "foreign keys".
        /// </summary>
        public string Stage { get; init; }

        /// <summary>
        /// Tables already read in the current stage. All of them when a catalog query read the
        /// stage at once.
        /// </summary>
        public int Current { get; init; }

        /// <summary>Tables in the database.</summary>
        public int Total { get; init; }

        /// <summary>Share of the whole load already read, from 0 to 1.</summary>
        public double Fraction { get; init; }
    }

    internal class SchemaTable
    {
        public string Schema { get; }
        public string Name { get; }
        public bool IsPartition { get; init; }
        public bool IsPartitioned { get; init; }
        public Dictionary<string, SchemaColumn> Columns { get; }
        public List<string> PrimaryKey { get; } = new();
        public List<SchemaIndex> Indexes { get; } = new();
        public List<SchemaForeignKey> ForeignKeys { get; } = new();

        public SchemaTable(string schema, string name, IEqualityComparer<string> comparer = null)
        {
            Schema = schema;
            Name = name;
            Columns = new(comparer ?? StringComparer.OrdinalIgnoreCase);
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
        public string DefaultExpression { get; set; }
        public string SqlTypeDeclaration { get; set; }
        public string IdentityGeneration { get; set; }

        public string NormalizedType()
        {
            if (!string.IsNullOrWhiteSpace(SqlTypeDeclaration))
                return SqlTypeDeclaration;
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
        public string Name { get; set; }
        public string Predicate { get; set; }
    }

    internal class SchemaForeignKey
    {
        public List<string> Columns { get; set; } = new();
        public string RefSchema { get; set; }
        public string RefTable { get; set; }
        public List<string> RefColumns { get; set; } = new();
        public string Name { get; set; }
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








