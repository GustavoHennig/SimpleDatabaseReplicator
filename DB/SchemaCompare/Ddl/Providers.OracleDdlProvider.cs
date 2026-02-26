using System;
using System.Collections.Generic;

namespace SimpleDatabaseReplicator.DB.SchemaCompare.Ddl
{
    internal class OracleDdlProvider : IBaseDdlProvider
    {
        public bool SupportsIfExistsGuard => false;
        public string QuoteIdent(string ident) => "\"" + ident.Replace("\"", "\"\"") + "\"";
        public string Qualify(string schema, string name) => string.IsNullOrEmpty(schema) ? QuoteIdent(name) : QuoteIdent(schema) + "." + QuoteIdent(name);

        public TypeArity ClassifyType(string dbTypeName) => throw new NotImplementedException();
        public string NormalizeType(SchemaColumn col) => throw new NotImplementedException();
        public string ColumnLine(SchemaColumn col, bool includeDefault) => throw new NotImplementedException();
        public string PrimaryKeyInline(IEnumerable<string> cols) => throw new NotImplementedException();
        public string UniqueInline(string name, IEnumerable<string> cols) => throw new NotImplementedException();
        public string ForeignKeyInline(string name, IEnumerable<string> cols, string refSchema, string refTable, IEnumerable<string> refCols) => throw new NotImplementedException();
        public string CreateIndex(string name, string schema, string table, IEnumerable<string> cols, bool unique, bool guard, string predicate) => throw new NotImplementedException();
        public string CreateTableOpen(string schema, string table, bool guard) => throw new NotImplementedException();
        public string CreateTableClose() => throw new NotImplementedException();
    }
}
