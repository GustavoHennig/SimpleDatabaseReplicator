using System;
using System.Collections.Generic;
using System.Linq;

namespace SimpleDatabaseReplicator.DB.SchemaCompare.Ddl
{
    internal class SqliteDdlProvider : IBaseDdlProvider
    {
        public static string CatalogStatement(string sql, bool guarded)
        {
            // SQLite normalizes the CREATE prefix in sqlite_master. Keep the complete
            // definition, including quoted identifiers, expression indexes and CHECK clauses.
            foreach (var prefix in new[] { "CREATE TABLE ", "CREATE INDEX ", "CREATE UNIQUE INDEX " })
            {
                if (sql.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return (guarded ? sql.Insert(prefix.Length, "IF NOT EXISTS ") : sql) + ";";
            }
            throw new InvalidOperationException("Unrecognized SQLite schema declaration.");
        }

        public bool SupportsIfExistsGuard => true;
        public string QuoteIdent(string ident) => "\"" + ident.Replace("\"", "\"\"") + "\"";
        public string Qualify(string schema, string name) => QuoteIdent(name); // SQLite has no schemas

        public TypeArity ClassifyType(string dbTypeName)
        {
            var t = (dbTypeName ?? string.Empty).ToLowerInvariant();
            if (t.Contains("char") || t.Contains("clob") || t.Contains("text")) return TypeArity.None; // TEXT affinity
            if (t.Contains("int")) return TypeArity.None; // INTEGER affinity
            if (t.Contains("real") || t.Contains("floa") || t.Contains("doub")) return TypeArity.None; // REAL
            if (t.Contains("blob")) return TypeArity.None; // BLOB
            if (t.Contains("num") || t.Contains("dec")) return TypeArity.PrecisionScale; // NUMERIC
            return TypeArity.None;
        }

        public string NormalizeType(SchemaColumn col)
        {
            if (col.SqlTypeDeclaration != null) return col.SqlTypeDeclaration;
            var t = (col.DbTypeName ?? col.Name ?? string.Empty).ToLowerInvariant();
            var ar = ClassifyType(t);
            switch (ar)
            {
                case TypeArity.PrecisionScale:
                    if (col.Precision > 0) return $"{t}({col.Precision}{(col.Scale > 0 ? "," + col.Scale : "")})";
                    return t;
                default:
                    return t; // best-effort
            }
        }

        public string ColumnLine(SchemaColumn col, bool includeDefault)
        {
            var line = "  " + QuoteIdent(col.Name) + " " + NormalizeType(col);
            if (!col.IsNullable) line += " NOT NULL";
            if (includeDefault && !string.IsNullOrWhiteSpace(col.DefaultExpression))
                line += " DEFAULT " + col.DefaultExpression;
            return line;
        }

        public string PrimaryKeyInline(IEnumerable<string> cols)
            => "  PRIMARY KEY (" + string.Join(", ", cols.Select(c => QuoteIdent(c))) + ")";

        public string UniqueInline(string name, IEnumerable<string> cols)
        {
            var colsExpr = string.Join(", ", cols.Select(c => QuoteIdent(c)));
            return name == null ? $"  UNIQUE ({colsExpr})" : $"  CONSTRAINT {QuoteIdent(name)} UNIQUE ({colsExpr})";
        }

        public string ForeignKeyInline(string name, IEnumerable<string> cols, string refSchema, string refTable, IEnumerable<string> refCols)
        {
            var colsExpr = string.Join(", ", cols.Select(c => QuoteIdent(c)));
            var refExpr = QuoteIdent(refTable);
            var refColsExpr = string.Join(", ", refCols.Select(c => QuoteIdent(c)));
            return name == null
                ? $"  FOREIGN KEY ({colsExpr}) REFERENCES {refExpr} ({refColsExpr})"
                : $"  CONSTRAINT {QuoteIdent(name)} FOREIGN KEY ({colsExpr}) REFERENCES {refExpr} ({refColsExpr})";
        }

        public string CreateIndex(string name, string schema, string table, IEnumerable<string> cols, bool unique, bool guard, string predicate)
        {
            var colsExpr = string.Join(", ", cols.Select(c => QuoteIdent(c)));
            var idxName = name ?? $"ix_{table}_{string.Join("_", cols)}";
            var sql = $"CREATE {(unique ? "UNIQUE " : string.Empty)}INDEX {(guard ? "IF NOT EXISTS " : string.Empty)}{QuoteIdent(idxName)} ON {QuoteIdent(table)} ({colsExpr})";
            if (!string.IsNullOrWhiteSpace(predicate))
                sql += " WHERE " + predicate.Trim();
            return sql + ";";
        }

        public string CreateTableOpen(string schema, string table, bool guard)
            => $"CREATE TABLE {(guard ? "IF NOT EXISTS " : string.Empty)}{QuoteIdent(table)} (";

        public string CreateTableClose() => ");";
    }
}
