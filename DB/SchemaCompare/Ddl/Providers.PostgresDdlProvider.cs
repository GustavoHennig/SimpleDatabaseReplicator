using System;
using System.Collections.Generic;
using System.Linq;

namespace SimpleDatabaseReplicator.DB.SchemaCompare.Ddl
{
    internal class PostgresDdlProvider : IBaseDdlProvider
    {
        public bool SupportsIfExistsGuard => true;
        public string QuoteIdent(string ident) => "\"" + ident.Replace("\"", "\"\"") + "\"";
        public string Qualify(string schema, string name) => string.IsNullOrEmpty(schema)
            ? QuoteIdent(name)
            : QuoteIdent(schema) + "." + QuoteIdent(name);

        public TypeArity ClassifyType(string dbTypeName)
        {
            var t = (dbTypeName ?? string.Empty).ToLowerInvariant();
            if (t == "numeric" || t == "decimal") return TypeArity.PrecisionScale;
            if (t.Contains("char") || t.Contains("varying") || t == "bit" || t == "varbit") return TypeArity.Length;
            if (t.StartsWith("time") || t.StartsWith("timestamp") || t == "interval") return TypeArity.TimePrecision;
            return TypeArity.None;
        }

        public string NormalizeType(SchemaColumn col)
        {
            if (!string.IsNullOrWhiteSpace(col.SqlTypeDeclaration))
                return col.SqlTypeDeclaration;
            var t = (col.DbTypeName ?? col.Name ?? string.Empty).ToLowerInvariant();
            var ar = ClassifyType(t);
            switch (ar)
            {
                case TypeArity.PrecisionScale:
                    if (col.Precision > 0) return $"{t}({col.Precision}{(col.Scale > 0 ? "," + col.Scale : "")})";
                    return t;
                case TypeArity.Length:
                    if (col.Size > 0) return $"{t}({col.Size})";
                    return t;
                case TypeArity.TimePrecision:
                    if (col.Precision > 0) return $"{t}({col.Precision})";
                    return t;
                default: return t;
            }
        }

        public string ColumnLine(SchemaColumn col, bool includeDefault)
        {
            var line = "  " + QuoteIdent(col.Name) + " " + NormalizeType(col);
            if (!col.IsNullable) line += " NOT NULL";
            if (col.IsGenerated)
                line += $" GENERATED ALWAYS AS ({col.DefaultExpression}) {col.GenerationKind}";
            else if (col.IdentityGeneration != null)
                line += $" GENERATED {col.IdentityGeneration} AS IDENTITY";
            else if (includeDefault && !string.IsNullOrWhiteSpace(col.DefaultExpression))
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
            var refExpr = Qualify(refSchema, refTable);
            var refColsExpr = string.Join(", ", refCols.Select(c => QuoteIdent(c)));
            return name == null
                ? $"  FOREIGN KEY ({colsExpr}) REFERENCES {refExpr} ({refColsExpr})"
                : $"  CONSTRAINT {QuoteIdent(name)} FOREIGN KEY ({colsExpr}) REFERENCES {refExpr} ({refColsExpr})";
        }

        public string CreateIndex(string name, string schema, string table, IEnumerable<string> cols, bool unique, bool guard, string predicate)
        {
            var colsExpr = string.Join(", ", cols.Select(c => QuoteIdent(c)));
            var idxName = name ?? $"ix_{table}_{string.Join("_", cols)}";
            var sql = $"CREATE {(unique ? "UNIQUE " : string.Empty)}INDEX {(guard ? "IF NOT EXISTS " : string.Empty)}{QuoteIdent(idxName)} ON {Qualify(schema, table)} ({colsExpr})";
            if (!string.IsNullOrWhiteSpace(predicate))
                sql += " WHERE " + predicate.Trim();
            return sql + ";";
        }

        public string CreateTableOpen(string schema, string table, bool guard)
            => $"CREATE TABLE {(guard ? "IF NOT EXISTS " : string.Empty)}{Qualify(schema, table)} (";

        public string CreateTableClose() => ");";
    }
}
