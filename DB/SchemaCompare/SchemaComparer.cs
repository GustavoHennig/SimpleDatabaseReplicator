using System;
using System.Collections.Generic;
using System.Linq;

namespace SimpleDatabaseReplicator.DB.SchemaCompare
{
    internal static class SchemaComparer
    {
        public static List<DiffItem> Compare(DatabaseSchema source, DatabaseSchema target, CompareOptions options)
        {
            var differences = new List<DiffItem>();
            var names = source.Tables.Comparer;
            foreach (var (key, table) in source.Tables)
            {
                void Add(DiffType type, SchemaColumn column = null, SchemaIndex index = null, SchemaForeignKey foreignKey = null)
                {
                    differences.Add(new DiffItem
                    {
                        Type = type,
                        Schema = table.Schema,
                        Table = table.Name,
                        Column = column?.Name,
                        SourceColumn = column,
                        PrimaryKey = type == DiffType.AddPrimaryKey ? table.PrimaryKey : null,
                        Index = index,
                        ForeignKey = foreignKey
                    });
                }

                if (!target.Tables.TryGetValue(key, out var existing))
                {
                    Add(DiffType.CreateTable);
                    continue;
                }

                foreach (var (name, column) in table.Columns)
                {
                    if (!existing.Columns.TryGetValue(name, out var current))
                    {
                        Add(DiffType.AddColumn, column);
                        continue;
                    }
                    if (!string.Equals(column.NormalizedType(), current.NormalizedType(), StringComparison.OrdinalIgnoreCase))
                        Add(DiffType.AlterColumnType, column);
                    if (column.IsNullable != current.IsNullable)
                        Add(DiffType.AlterColumnNullability, column);
                    if (options.IncludeDefaults && column.DefaultExpression != current.DefaultExpression)
                        Add(DiffType.ChangeDefault, column);
                    if (column.IsAutoIncrement != current.IsAutoIncrement ||
                        column.IdentityGeneration != current.IdentityGeneration || (options.IncludeDefaults && (column.IsGenerated != current.IsGenerated || column.GenerationKind != current.GenerationKind)))
                        Add(DiffType.ChangeIdentity, column);
                }

                if (table.PrimaryKey.Count > 0 && !table.PrimaryKey.SequenceEqual(existing.PrimaryKey, names))
                    Add(existing.PrimaryKey.Count == 0 ? DiffType.AddPrimaryKey : DiffType.ChangePrimaryKey);

                if (options.IncludeIndexes)
                {
                    foreach (var index in table.Indexes)
                    {
                        if (!existing.Indexes.Any(other =>
                            other.IsUnique == index.IsUnique && other.CreateSql == index.CreateSql &&
                            other.Columns.SequenceEqual(index.Columns, names) && other.Predicate == index.Predicate))
                            Add(DiffType.AddIndex, index: index);
                    }
                }

                if (options.IncludeForeignKeys)
                {
                    foreach (var fk in table.ForeignKeys)
                    {
                        if (!existing.ForeignKeys.Any(other =>
                            other.Definition == fk.Definition && other.Columns.SequenceEqual(fk.Columns, names) &&
                            names.Equals(other.RefSchema, fk.RefSchema) && names.Equals(other.RefTable, fk.RefTable) &&
                            other.RefColumns.SequenceEqual(fk.RefColumns, names)))
                            Add(DiffType.AddForeignKey, foreignKey: fk);
                    }
                }
            }
            return differences;
        }
    }
}
