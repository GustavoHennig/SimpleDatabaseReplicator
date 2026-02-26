using SimpleDatabaseReplicator.SQL.Databases;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SimpleDatabaseReplicator.DB.SchemaCompare
{
    internal static class DdlGenerator
    {
        public static string Generate(DatabaseSchema source, DatabaseSchema target, List<DiffItem> diffs, CompareOptions options)
        {
            if (source.DbType is PostgresDbType)
            {
                return PostgresDdl.Generate(source, target, diffs, options);
            }
            if (source.DbType is SqlServerDbType)
            {
                // Basic T-SQL using ANSI quoting; may need refinement
                return GenericSqlDdl.Generate(source, target, diffs, options);
            }
            // Fallback generic generator (may not be fully correct for all engines)
            return GenericSqlDdl.Generate(source, target, diffs, options);
        }
    }

    internal static class PostgresDdl
    {
        public static string Generate(DatabaseSchema source, DatabaseSchema target, List<DiffItem> diffs, CompareOptions options)
        {
            var sb = new StringBuilder();
            foreach (var group in diffs.GroupBy(d => (d.Schema, d.Table)))
            {
                var key = group.Key;
                var srcTable = source.Tables[$"{key.Schema}.{key.Table}"];
                var fq = $"{source.DbType.FormatDbObj(key.Schema)}.{source.DbType.FormatDbObj(key.Table)}";

                if (group.Any(d => d.Type == DiffType.CreateTable))
                {
                    // CREATE TABLE with columns and PK
                    sb.AppendLine($"CREATE TABLE {(options.UseIfExistsGuards ? "IF NOT EXISTS " : string.Empty)}{fq} (");
                    var cols = srcTable.Columns.Values.Select(c =>
                    {
                        var line = $"  {source.DbType.FormatDbObj(c.Name)} {c.NormalizedType()}";
                        if (!c.IsNullable) line += " NOT NULL";
                        return line;
                    }).ToList();
                    if (srcTable.PrimaryKey.Count > 0)
                    {
                        cols.Add($"  PRIMARY KEY ({string.Join(", ", srcTable.PrimaryKey.Select(p => source.DbType.FormatDbObj(p)))})");
                    }
                    sb.AppendLine(string.Join(",\n", cols));
                    sb.AppendLine(");");
                    sb.AppendLine();
                    continue;
                }

                // ALTER TABLE changes
                foreach (var diff in group)
                {
                    switch (diff.Type)
                    {
                        case DiffType.AddColumn:
                            sb.AppendLine($"ALTER TABLE {fq} ADD COLUMN {(options.UseIfExistsGuards ? "IF NOT EXISTS " : string.Empty)}{source.DbType.FormatDbObj(diff.Column)} {diff.SourceColumn.NormalizedType()}{(diff.SourceColumn.IsNullable ? string.Empty : " NOT NULL")};");
                            break;
                        case DiffType.AlterColumnType:
                            sb.AppendLine($"ALTER TABLE {fq} ALTER COLUMN {source.DbType.FormatDbObj(diff.Column)} TYPE {diff.SourceColumn.NormalizedType()};");
                            break;
                        case DiffType.AlterColumnNullability:
                            sb.AppendLine($"ALTER TABLE {fq} ALTER COLUMN {source.DbType.FormatDbObj(diff.Column)} {(diff.SourceColumn.IsNullable ? "DROP" : "SET")} NOT NULL;");
                            break;
                        case DiffType.AddPrimaryKey:
                            sb.AppendLine($"ALTER TABLE {fq} ADD PRIMARY KEY ({string.Join(", ", diff.PrimaryKey.Select(p => source.DbType.FormatDbObj(p)))});");
                            break;
                        case DiffType.AddIndex:
                            {
                                var idxName = !string.IsNullOrWhiteSpace(diff.Index?.Name)
                                    ? diff.Index.Name
                                    : MakeIdentifier($"ix_{key.Table}_{string.Join("_", diff.Index.Columns)}");
                                var cols = string.Join(", ", diff.Index.Columns.Select(c => source.DbType.FormatDbObj(c)));
                                var where = string.IsNullOrWhiteSpace(diff.Index?.Predicate)
                                    ? string.Empty
                                    : $" WHERE {diff.Index.Predicate.Trim()}";
                                if (diff.Index.IsUnique)
                                    sb.AppendLine($"CREATE UNIQUE INDEX {(options.UseIfExistsGuards ? "IF NOT EXISTS " : string.Empty)}{source.DbType.FormatDbObj(idxName)} ON {fq} ({cols}){where};");
                                else
                                    sb.AppendLine($"CREATE INDEX {(options.UseIfExistsGuards ? "IF NOT EXISTS " : string.Empty)}{source.DbType.FormatDbObj(idxName)} ON {fq} ({cols}){where};");
                            }
                            break;
                        case DiffType.AddForeignKey:
                            {
                                var cols = string.Join(", ", diff.ForeignKey.Columns.Select(c => source.DbType.FormatDbObj(c)));
                                var refq = $"{source.DbType.FormatDbObj(diff.ForeignKey.RefSchema)}.{source.DbType.FormatDbObj(diff.ForeignKey.RefTable)}";
                                var refcols = string.Join(", ", diff.ForeignKey.RefColumns.Select(c => source.DbType.FormatDbObj(c)));
                                if (options.UseIfExistsGuards)
                                    sb.AppendLine($"-- PostgreSQL does not support IF NOT EXISTS for ADD FOREIGN KEY");
                                sb.AppendLine($"ALTER TABLE {fq} ADD FOREIGN KEY ({cols}) REFERENCES {refq} ({refcols});");
                            }
                            break;
                    }
                }
                sb.AppendLine();
            }
            return sb.ToString();
        }

        private static string MakeIdentifier(string baseName)
        {
            // Simple sanitizer for Postgres identifiers (max 63 chars)
            var clean = new string(baseName.Select(ch => char.IsLetterOrDigit(ch) ? ch : '_').ToArray());
            if (clean.Length <= 63) return clean.ToLowerInvariant();
            return clean.Substring(0, 63).ToLowerInvariant();
        }
    }

    internal static class GenericSqlDdl
    {
        public static string Generate(DatabaseSchema source, DatabaseSchema target, List<DiffItem> diffs, CompareOptions options)
        {
            var sb = new StringBuilder();
            foreach (var group in diffs.GroupBy(d => (d.Schema, d.Table)))
            {
                var key = group.Key;
                var srcTable = source.Tables[$"{key.Schema}.{key.Table}"];
                var fq = $"{source.DbType.FormatDbObj(key.Schema)}.{source.DbType.FormatDbObj(key.Table)}";

                if (group.Any(d => d.Type == DiffType.CreateTable))
                {
                    if (options.UseIfExistsGuards)
                        sb.AppendLine($"-- Guard may not be supported in this engine");
                    sb.AppendLine($"CREATE TABLE {fq} (");
                    var cols = srcTable.Columns.Values.Select(c =>
                    {
                        var line = $"  {source.DbType.FormatDbObj(c.Name)} {c.NormalizedType()}";
                        if (!c.IsNullable) line += " NOT NULL";
                        return line;
                    }).ToList();
                    if (srcTable.PrimaryKey.Count > 0)
                    {
                        cols.Add($"  PRIMARY KEY ({string.Join(", ", srcTable.PrimaryKey.Select(p => source.DbType.FormatDbObj(p)))})");
                    }
                    sb.AppendLine(string.Join(",\n", cols));
                    sb.AppendLine(");");
                    sb.AppendLine();
                    continue;
                }

                foreach (var diff in group)
                {
                    switch (diff.Type)
                    {
                        case DiffType.AddColumn:
                            if (options.UseIfExistsGuards)
                                sb.AppendLine($"-- Guard may not be supported in this engine");
                            sb.AppendLine($"ALTER TABLE {fq} ADD {source.DbType.FormatDbObj(diff.Column)} {diff.SourceColumn.NormalizedType()}{(diff.SourceColumn.IsNullable ? string.Empty : " NOT NULL")};");
                            break;
                        case DiffType.AlterColumnType:
                            sb.AppendLine($"-- Type change might be engine-specific");
                            sb.AppendLine($"ALTER TABLE {fq} ALTER COLUMN {source.DbType.FormatDbObj(diff.Column)} {diff.SourceColumn.NormalizedType()};");
                            break;
                        case DiffType.AlterColumnNullability:
                            sb.AppendLine($"-- Nullability change might require defaults for existing data");
                            sb.AppendLine($"ALTER TABLE {fq} ALTER COLUMN {source.DbType.FormatDbObj(diff.Column)} {(diff.SourceColumn.IsNullable ? "DROP" : "SET")} NOT NULL;");
                            break;
                        case DiffType.AddPrimaryKey:
                            sb.AppendLine($"ALTER TABLE {fq} ADD PRIMARY KEY ({string.Join(", ", diff.PrimaryKey.Select(p => source.DbType.FormatDbObj(p)))});");
                            break;
                        case DiffType.AddIndex:
                            {
                                var cols = string.Join(", ", diff.Index.Columns.Select(c => source.DbType.FormatDbObj(c)));
                                sb.AppendLine($"-- Index name omitted; engine may require explicit name");
                                if (options.UseIfExistsGuards)
                                    sb.AppendLine($"-- Guard may not be supported in this engine");
                                sb.AppendLine($"CREATE {(diff.Index.IsUnique ? "UNIQUE " : string.Empty)}INDEX ON {fq} ({cols});");
                            }
                            break;
                        case DiffType.AddForeignKey:
                            {
                                var cols = string.Join(", ", diff.ForeignKey.Columns.Select(c => source.DbType.FormatDbObj(c)));
                                var refq = $"{source.DbType.FormatDbObj(diff.ForeignKey.RefSchema)}.{source.DbType.FormatDbObj(diff.ForeignKey.RefTable)}";
                                var refcols = string.Join(", ", diff.ForeignKey.RefColumns.Select(c => source.DbType.FormatDbObj(c)));
                                if (options.UseIfExistsGuards)
                                    sb.AppendLine($"-- Guard may not be supported in this engine");
                                sb.AppendLine($"ALTER TABLE {fq} ADD FOREIGN KEY ({cols}) REFERENCES {refq} ({refcols});");
                            }
                            break;
                    }
                }
                sb.AppendLine();
            }
            return sb.ToString();
        }
    }
}
