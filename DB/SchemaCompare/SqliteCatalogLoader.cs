using System;
using System.Collections.Generic;
using System.Threading;

namespace SimpleDatabaseReplicator.DB.SchemaCompare
{
    internal static class SqliteCatalogLoader
    {
        public static DatabaseSchema Load(DbCon db, Action<string, int, double> report, CancellationToken token)
        {
            var schema = new DatabaseSchema(db.DbConnectionInfo.DbType);
            const string tables = """
                SELECT m.name, m.sql FROM main.sqlite_master m
                JOIN pragma_table_list l ON l.name = m.name AND l.schema = 'main'
                WHERE m.type = 'table' AND m.name NOT GLOB 'sqlite_*' AND l.type = 'table'
                ORDER BY m.name
                """;
            using (var reader = db.ExecuteCatalogReader(tables, token))
            {
                while (reader.Read())
                {
                    token.ThrowIfCancellationRequested();
                    string name = reader.GetString(0);
                    schema.Tables.Add($"main.{name}", new SchemaTable("main", name) { CreateSql = reader.GetString(1) });
                }
            }

            int done = 0;
            foreach (var table in schema.Tables.Values)
            {
                token.ThrowIfCancellationRequested();
                var parameters = new Dictionary<string, object> { ["@name"] = table.Name };
                var primaryKey = new SortedDictionary<int, string>();
                using (var columns = db.ExecuteCatalogReader(
                    """SELECT name, type, "notnull", dflt_value, pk, hidden FROM pragma_table_xinfo(@name) ORDER BY cid""",
                    token, parameters))
                {
                    while (columns.Read())
                    {
                        token.ThrowIfCancellationRequested();
                        string name = columns.GetString(0);
                        var type = columns.GetString(1);
                        int rank = columns.GetInt32(4);
                        if (rank > 0)
                            primaryKey.Add(rank, name);
                        table.Columns.Add(name, new SchemaColumn
                        {
                            Name = name,
                            DbTypeName = type,
                            SqlTypeDeclaration = type,
                            IsNullable = columns.GetInt32(2) == 0,
                            DefaultExpression = columns.IsDBNull(3) ? null : columns.GetString(3),
                            IsGenerated = columns.GetInt32(5) != 0
                        });
                    }
                }
                table.PrimaryKey.AddRange(primaryKey.Values);

                const string indexes = """
                    SELECT i.name, i."unique", m.sql, x.name
                    FROM pragma_index_list(@name) i
                    JOIN main.sqlite_master m ON m.type = 'index' AND m.name = i.name
                    CROSS JOIN pragma_index_info(i.name) x
                    WHERE i.origin = 'c' ORDER BY i.seq, x.seqno
                    """;
                using (var reader = db.ExecuteCatalogReader(indexes, token, parameters))
                {
                    SchemaIndex index = null;
                    while (reader.Read())
                    {
                        token.ThrowIfCancellationRequested();
                        string name = reader.GetString(0);
                        if (index?.Name != name)
                        {
                            index = new SchemaIndex { Name = name, IsUnique = reader.GetInt32(1) != 0, CreateSql = reader.GetString(2) };
                            table.Indexes.Add(index);
                        }
                        index.Columns.Add(reader.IsDBNull(3) ? null : reader.GetString(3));
                    }
                }

                const string references = """
                    SELECT id, "table", "from", "to" FROM pragma_foreign_key_list(@name) ORDER BY id, seq
                    """;
                using (var reader = db.ExecuteCatalogReader(references, token, parameters))
                {
                    int previous = -1;
                    SchemaForeignKey key = null;
                    while (reader.Read())
                    {
                        token.ThrowIfCancellationRequested();
                        int id = reader.GetInt32(0);
                        if (previous != id)
                        {
                            previous = id;
                            key = new SchemaForeignKey { RefSchema = "main", RefTable = reader.GetString(1) };
                            table.ForeignKeys.Add(key);
                        }
                        key.Columns.Add(reader.GetString(2));
                        key.RefColumns.Add(reader.IsDBNull(3) ? null : reader.GetString(3));
                    }
                }
                report("columns and constraints", schema.Tables.Count, ++done / (double)schema.Tables.Count);
            }
            token.ThrowIfCancellationRequested();
            return schema;
        }
    }
}
