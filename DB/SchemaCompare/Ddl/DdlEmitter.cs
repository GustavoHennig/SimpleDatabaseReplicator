using System;
using System.Collections.Generic;
using System.Linq;

namespace SimpleDatabaseReplicator.DB.SchemaCompare.Ddl
{
    internal static class DdlEmitter
    {
        public static string EmitCreateTables(DdlContext ctx, DatabaseSchema schema, IEnumerable<string> tableKeys, IBaseDdlProvider provider)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var key in tableKeys)
            {
                if (!schema.Tables.TryGetValue(key, out var t)) continue;

                var lines = new List<string>();
                foreach (var col in t.Columns.Values)
                {
                    lines.Add(provider.ColumnLine(col, ctx.IncludeDefaults));
                }
                if (t.PrimaryKey.Count > 0)
                    lines.Add(provider.PrimaryKeyInline(t.PrimaryKey));

                // UNIQUE constraints from Indexes (no names yet → pass null)
                if (ctx.IncludeIndexes)
                {
                    foreach (var ix in t.Indexes.Where(i => i.IsUnique && string.IsNullOrWhiteSpace(i.Predicate) && i.Columns.Count > 0))
                        lines.Add(provider.UniqueInline(ix.Name, ix.Columns));
                }

                // FK constraints (if preloaded in schema)
                if (ctx.IncludeForeignKeys)
                {
                    foreach (var fk in t.ForeignKeys)
                        lines.Add(provider.ForeignKeyInline(null, fk.Columns, fk.RefSchema, fk.RefTable, fk.RefColumns));
                }

                sb.AppendLine(provider.CreateTableOpen(t.Schema, t.Name, ctx.UseIfExistsGuards && provider.SupportsIfExistsGuard));
                sb.AppendLine(string.Join(",\n", lines));
                sb.AppendLine(provider.CreateTableClose());

                // Non-unique indexes
                if (ctx.IncludeIndexes)
                {
                    foreach (var ix in t.Indexes.Where(i => i.Columns.Count > 0 && (!i.IsUnique || !string.IsNullOrWhiteSpace(i.Predicate))))
                        sb.AppendLine(provider.CreateIndex(ix.Name, t.Schema, t.Name, ix.Columns, ix.IsUnique, ctx.UseIfExistsGuards && provider.SupportsIfExistsGuard, ix.Predicate));
                }
                sb.AppendLine();
            }
            return sb.ToString();
        }

        // For now, patch-like emission can delegate to existing generator; to be replaced
        public static string EmitDiff(DdlContext ctx, DatabaseSchema source, DatabaseSchema target, List<DiffItem> diffs)
        {
            return DdlGenerator.Generate(source, target, diffs, new CompareOptions
            {
                IncludeForeignKeys = ctx.IncludeForeignKeys,
                IncludeIndexes = ctx.IncludeIndexes,
                UseIfExistsGuards = ctx.UseIfExistsGuards
            });
        }
    }
}
