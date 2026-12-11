using SimpleDatabaseReplicator.DB.SchemaCompare.Ddl;
using SimpleDatabaseReplicator.SQL.Databases;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;

namespace SimpleDatabaseReplicator.DB.SchemaCompare
{
    internal sealed record DdlScript(string Text, int ManualSteps);

    internal static class DdlGenerator
    {
        public static DdlScript ForExport(DatabaseSchema schema, IReadOnlyList<string> selected, CompareOptions options,
            CancellationToken cancellationToken)
        {
            var diffs = new List<DiffItem>();
            foreach (var key in selected)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!schema.Tables.TryGetValue(key, out var table))
                    throw new InvalidOperationException($"Table '{key}' is no longer available. Reload the table list.");

                diffs.Add(new DiffItem { Type = DiffType.CreateTable, Schema = table.Schema, Table = table.Name });
            }
            return Generate(schema, new DatabaseSchema(schema.DbType), diffs, options, cancellationToken);
        }

        public static DdlScript Generate(DatabaseSchema source, DatabaseSchema target, IReadOnlyList<DiffItem> diffs,
            CompareOptions options, CancellationToken cancellationToken = default)
        {
            IBaseDdlProvider provider = source.DbType switch
            {
                PostgresDbType => new PostgresDdlProvider(),
                SqLiteDbType => new SqliteDdlProvider(),
                _ => null
            };

            var script = new StringBuilder();
            var indexes = new List<string>();
            var foreignKeys = new List<(SchemaTable Table, SchemaForeignKey Key)>();
            var ready = new HashSet<string>(target.Tables.Keys, target.Tables.Comparer);
            bool postgres = provider is PostgresDdlProvider;
            bool guarded = options.UseIfExistsGuards && provider?.SupportsIfExistsGuard == true;
            int manualSteps = 0;

            void Manual(DiffItem diff, string reason)
            {
                var name = string.Join(".", new[] { diff.Schema, diff.Table, diff.Column }
                    .Where(part => !string.IsNullOrEmpty(part)));
                script.AppendLine($"-- Manual review: {diff.Type} for {OneLine(name)}. {reason}");
                manualSteps++;
            }

            void AddIndex(SchemaTable table, SchemaIndex index) =>
                indexes.Add(index.CreateSql != null
                    ? CatalogStatement(index.CreateSql, guarded)
                    : provider.CreateIndex(index.Name, table.Schema, table.Name,
                    index.Columns, index.IsUnique, guarded, index.Predicate));

            foreach (var diff in diffs)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (provider == null)
                {
                    Manual(diff, "Executable DDL is unavailable for this provider.");
                    continue;
                }

                string key = $"{diff.Schema}.{diff.Table}";
                var table = source.Tables[key];
                string name = provider.Qualify(diff.Schema, diff.Table);
                switch (diff.Type)
                {
                    case DiffType.CreateTable:
                        if (table.IsPartition || table.IsPartitioned || table.Columns.Count == 0)
                        {
                            Manual(diff, "The partition definition or complete column metadata is required.");
                            break;
                        }

                        if (table.CreateSql != null)
                        {
                            if (!options.IncludeForeignKeys && table.ForeignKeys.Count > 0)
                            {
                                Manual(diff, "Removing inline SQLite foreign keys requires editing the table definition.");
                                break;
                            }
                            script.AppendLine(CatalogStatement(table.CreateSql, guarded));
                            ready.Add(key);
                            if (options.IncludeIndexes)
                                foreach (var index in table.Indexes)
                                    AddIndex(table, index);
                            break;
                        }

                        if (postgres && table.Columns.Values.Any(NeedsExistingSequence))
                            Manual(diff, "Create or verify the referenced sequences before running this statement.");

                        var declarations = table.Columns.Values.Select(column => provider.ColumnLine(column, includeDefault: true)).ToList();
                        if (table.PrimaryKey.Count != 0)
                            declarations.Add(provider.PrimaryKeyInline(table.PrimaryKey));

                        if (options.IncludeForeignKeys)
                        {
                            foreach (var foreignKey in table.ForeignKeys)
                            {
                                if (postgres)
                                    foreignKeys.Add((table, foreignKey));
                                else
                                    declarations.Add(ForeignKeyClause(provider, foreignKey));
                            }
                        }

                        script.AppendLine(provider.CreateTableOpen(diff.Schema, diff.Table, guarded));
                        script.AppendLine(string.Join($",{Environment.NewLine}", declarations));
                        script.AppendLine(provider.CreateTableClose());
                        ready.Add(key);

                        if (options.IncludeIndexes)
                        {
                            foreach (var index in table.Indexes.Where(index => index.CreateSql != null || index.Columns.Count > 0))
                                AddIndex(table, index);
                        }
                        break;
                    case DiffType.AddColumn when postgres:
                        if (NeedsExistingSequence(diff.SourceColumn))
                            Manual(diff, "Create or verify the referenced sequence before running this statement.");
                        script.AppendLine($"ALTER TABLE {name} ADD COLUMN {(guarded ? "IF NOT EXISTS " : "")}" +
                            $"{provider.ColumnLine(diff.SourceColumn, includeDefault: true).Trim()};");
                        break;
                    case DiffType.AddColumn when diff.SourceColumn.IsNullable && !diff.SourceColumn.IsGenerated &&
                        string.IsNullOrWhiteSpace(diff.SourceColumn.DefaultExpression):
                        script.AppendLine($"ALTER TABLE {name} ADD COLUMN {provider.ColumnLine(diff.SourceColumn, includeDefault: false).Trim()};");
                        break;
                    case DiffType.AlterColumnType when postgres:
                        script.AppendLine($"ALTER TABLE {name} ALTER COLUMN {provider.QuoteIdent(diff.Column)} " +
                            $"TYPE {provider.NormalizeType(diff.SourceColumn)};");
                        break;
                    case DiffType.AlterColumnNullability when postgres:
                        script.AppendLine($"ALTER TABLE {name} ALTER COLUMN {provider.QuoteIdent(diff.Column)} " +
                            $"{(diff.SourceColumn.IsNullable ? "DROP" : "SET")} NOT NULL;");
                        break;
                    case DiffType.AddPrimaryKey when postgres:
                        script.AppendLine($"ALTER TABLE {name} ADD {provider.PrimaryKeyInline(diff.PrimaryKey).Trim()};");
                        break;
                    case DiffType.AddIndex:
                        if (target.Tables.TryGetValue(key, out var existing) &&
                            existing.Indexes.Any(index => target.Tables.Comparer.Equals(index.Name, diff.Index.Name)))
                            Manual(diff, $"An index named '{OneLine(diff.Index.Name)}' already exists with a different definition.");
                        else
                            AddIndex(table, diff.Index);
                        break;
                    case DiffType.AddForeignKey when postgres:
                        foreignKeys.Add((table, diff.ForeignKey));
                        break;
                    default:
                        Manual(diff, "Review the table migration required by this change.");
                        break;
                }
            }

            // A foreign key can depend on another new table or on a unique index.
            foreach (var index in indexes)
                script.AppendLine(index);
            foreach (var (table, foreignKey) in foreignKeys)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var reference = $"{foreignKey.RefSchema}.{foreignKey.RefTable}";
                if (!ready.Contains(reference))
                {
                    Manual(new DiffItem { Type = DiffType.AddForeignKey, Schema = table.Schema, Table = table.Name },
                        $"Verify the referenced table '{OneLine(reference)}' before adding this foreign key.");
                    continue;
                }

                var name = provider.Qualify(table.Schema, table.Name);
                script.AppendLine($"ALTER TABLE {name} ADD {ForeignKeyClause(provider, foreignKey).Trim()};");
            }

            return new DdlScript(script.ToString(), manualSteps);
        }

        private static string CatalogStatement(string sql, bool guarded)
        {
            // Both catalogs return a normalized CREATE prefix. Keep the complete
            // definition, including quoted identifiers, expression indexes and CHECK clauses.
            foreach (var prefix in new[] { "CREATE TABLE ", "CREATE INDEX ", "CREATE UNIQUE INDEX " })
            {
                if (sql.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return (guarded ? sql.Insert(prefix.Length, "IF NOT EXISTS ") : sql) + ";";
            }
            throw new InvalidOperationException("Unrecognized schema declaration.");
        }

        private static string ForeignKeyClause(IBaseDdlProvider provider, SchemaForeignKey key) =>
            key.Definition != null ? $"CONSTRAINT {provider.QuoteIdent(key.Name)} {key.Definition}" :
                provider.ForeignKeyInline(key.Name, key.Columns, key.RefSchema, key.RefTable, key.RefColumns);

        private static bool NeedsExistingSequence(SchemaColumn column) =>
            column.IsAutoIncrement && column.IdentityGeneration == null &&
            column.DefaultExpression?.StartsWith("nextval(", StringComparison.Ordinal) == true;

        private static string OneLine(string value) => value.Replace("\r", " ").Replace("\n", " ");
    }
}
