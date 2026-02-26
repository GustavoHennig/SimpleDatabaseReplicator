using System;
using System.Collections.Generic;
using System.Linq;

namespace SimpleDatabaseReplicator.DB.SchemaCompare
{
    internal static class SchemaComparer
    {
        public static List<DiffItem> Compare(DatabaseSchema source, DatabaseSchema target, CompareOptions options)
        {
            var diffs = new List<DiffItem>();

            foreach (var (key, srcTable) in source.Tables)
            {
                if (!target.Tables.TryGetValue(key, out var tgtTable))
                {
                    diffs.Add(new DiffItem
                    {
                        Type = DiffType.CreateTable,
                        Schema = srcTable.Schema,
                        Table = srcTable.Name
                    });
                    // When creating, no need to add column/PK diffs; generator will use source table
                    continue;
                }

                // Columns present in source but not in target -> ADD COLUMN
                foreach (var (colName, srcCol) in srcTable.Columns)
                {
                    if (!tgtTable.Columns.TryGetValue(colName, out var tgtCol))
                    {
                        diffs.Add(new DiffItem
                        {
                            Type = DiffType.AddColumn,
                            Schema = srcTable.Schema,
                            Table = srcTable.Name,
                            Column = colName,
                            SourceColumn = srcCol
                        });
                        continue;
                    }

                    // Type difference
                    if (!string.Equals(srcCol.NormalizedType(), tgtCol.NormalizedType(), StringComparison.OrdinalIgnoreCase))
                    {
                        diffs.Add(new DiffItem
                        {
                            Type = DiffType.AlterColumnType,
                            Schema = srcTable.Schema,
                            Table = srcTable.Name,
                            Column = colName,
                            SourceColumn = srcCol
                        });
                    }

                    // Nullability difference
                    if (srcCol.IsNullable != tgtCol.IsNullable)
                    {
                        diffs.Add(new DiffItem
                        {
                            Type = DiffType.AlterColumnNullability,
                            Schema = srcTable.Schema,
                            Table = srcTable.Name,
                            Column = colName,
                            SourceColumn = srcCol
                        });
                    }
                }

                // Primary key: if target has none and source has one, add it. If both have but differ, we deliberately skip changing for now.
                if (srcTable.PrimaryKey.Count > 0 && tgtTable.PrimaryKey.Count == 0)
                {
                    diffs.Add(new DiffItem
                    {
                        Type = DiffType.AddPrimaryKey,
                        Schema = srcTable.Schema,
                        Table = srcTable.Name,
                        PrimaryKey = srcTable.PrimaryKey.ToList()
                    });
                }

                // Indexes (by columns + uniqueness, ignore names)
                if (options.IncludeIndexes)
                {
                    foreach (var sidx in srcTable.Indexes)
                    {
                        bool exists = tgtTable.Indexes.Any(tidx =>
                            tidx.IsUnique == sidx.IsUnique &&
                            ColumnsEqual(tidx.Columns, sidx.Columns) &&
                            string.Equals(tidx.Predicate ?? string.Empty, sidx.Predicate ?? string.Empty, StringComparison.OrdinalIgnoreCase));
                        if (!exists)
                        {
                            diffs.Add(new DiffItem
                            {
                                Type = DiffType.AddIndex,
                                Schema = srcTable.Schema,
                                Table = srcTable.Name,
                                Index = new SchemaIndex
                                {
                                    Name = sidx.Name,
                                    IsUnique = sidx.IsUnique,
                                    Columns = sidx.Columns.ToList(),
                                    Predicate = sidx.Predicate
                                }
                            });
                        }
                    }
                }

                // Foreign keys (by columns and referenced table/columns, ignore names)
                if (options.IncludeForeignKeys)
                {
                    foreach (var sfk in srcTable.ForeignKeys)
                    {
                        bool exists = tgtTable.ForeignKeys.Any(tfk =>
                            ColumnsEqual(tfk.Columns, sfk.Columns) &&
                            string.Equals(tfk.RefSchema, sfk.RefSchema, StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(tfk.RefTable, sfk.RefTable, StringComparison.OrdinalIgnoreCase) &&
                            ColumnsEqual(tfk.RefColumns, sfk.RefColumns));
                        if (!exists)
                        {
                            diffs.Add(new DiffItem
                            {
                                Type = DiffType.AddForeignKey,
                                Schema = srcTable.Schema,
                                Table = srcTable.Name,
                                ForeignKey = new SchemaForeignKey
                                {
                                    RefSchema = sfk.RefSchema,
                                    RefTable = sfk.RefTable,
                                    Columns = sfk.Columns.ToList(),
                                    RefColumns = sfk.RefColumns.ToList()
                                }
                            });
                        }
                    }
                }
            }

            return diffs;
        }

        private static bool ColumnsEqual(IReadOnlyList<string> a, IReadOnlyList<string> b)
        {
            if (a == null || b == null) return false;
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
            {
                if (!string.Equals(a[i], b[i], StringComparison.OrdinalIgnoreCase)) return false;
            }
            return true;
        }
    }
}
