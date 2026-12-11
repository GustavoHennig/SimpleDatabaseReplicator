using SimpleDatabaseReplicator.SQL.Databases;
using System;
using System.Collections.Generic;
using System.Diagnostics;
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

        public static DatabaseSchema Load(DbCon db, bool includePartitions, IProgress<SchemaLoadProgress> progress = null,
            CancellationToken cancellationToken = default)
        {
            var clock = Stopwatch.StartNew();
            void Report(string stage, int count, double fraction)
            {
                if (progress == null || (fraction < 1 && clock.ElapsedMilliseconds < 80))
                    return;
                clock.Restart();
                progress.Report(new SchemaLoadProgress
                {
                    Stage = stage, Current = count, Total = count, Fraction = fraction
                });
            }

            if (db.DbConnectionInfo.DbType is SqLiteDbType)
                return SqliteCatalogLoader.Load(db, Report, cancellationToken);

            var tables = DbSchemaLoader.GetAllTables(db, cancellationToken, includePartitions);
            var schema = new DatabaseSchema(db.DbConnectionInfo.DbType);
            foreach (var table in tables)
            {
                schema.Tables.Add(table.FormattedTableName, new SchemaTable(table.TableSchema, table.TableName, schema.Tables.Comparer)
                {
                    IsPartition = table.IsPartition,
                    IsPartitioned = table.IsPartitioned
                });
            }

            if (schema.DbType is PostgresDbType)
            {
                PostgresCatalogLoader.Load(db, schema, Report, cancellationToken);
                return schema;
            }

            int done = 0;
            foreach (var table in tables)
            {
                cancellationToken.ThrowIfCancellationRequested();
                DbSchemaLoader.LoadTableInfoSchema(db, table, cancellationToken);
                var definition = schema.Tables[table.FormattedTableName];
                foreach (var column in table.Columns)
                {
                    definition.Columns.Add(column.Name, new SchemaColumn
                    {
                        Name = column.Name,
                        DbTypeName = column.DbTypeName ?? column.TypeName,
                        Size = column.DefinedSize,
                        Precision = column.Precision,
                        Scale = column.Decimals,
                        IsNullable = column.AllowNull,
                        IsAutoIncrement = column.IsAutoIncrement
                    });
                }
                definition.PrimaryKey.AddRange(table.Keys);
                Report("columns", tables.Count, ++done / (double)tables.Count);
            }
            return schema;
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
        public string CreateSql { get; init; }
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
        public bool IsGenerated { get; init; }
        public string GenerationKind { get; init; }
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
        public string CreateSql { get; init; }
        public bool IsUnique { get; set; }
        public List<string> Columns { get; set; } = new();
        public string Name { get; set; }
        public string Predicate { get; set; }
    }

    internal class SchemaForeignKey
    {
        public string Definition { get; init; }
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
        ChangePrimaryKey,
        ChangeDefault,
        ChangeIdentity,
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
