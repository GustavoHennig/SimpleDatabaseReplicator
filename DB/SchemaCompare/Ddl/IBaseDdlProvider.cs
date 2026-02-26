using System.Collections.Generic;
using SimpleDatabaseReplicator.DB.SchemaCompare;

namespace SimpleDatabaseReplicator.DB.SchemaCompare.Ddl
{
    internal enum TypeArity { None, Length, PrecisionScale, TimePrecision }

    internal interface IBaseDdlProvider
    {
        bool SupportsIfExistsGuard { get; }
        string QuoteIdent(string ident);
        string Qualify(string schema, string name);

        TypeArity ClassifyType(string dbTypeName);
        string NormalizeType(SchemaColumn col);

        string ColumnLine(SchemaColumn col, bool includeDefault);
        string PrimaryKeyInline(IEnumerable<string> cols);
        string UniqueInline(string name, IEnumerable<string> cols);
        string ForeignKeyInline(string name, IEnumerable<string> cols, string refSchema, string refTable, IEnumerable<string> refCols);

        string CreateIndex(string name, string schema, string table, IEnumerable<string> cols, bool unique, bool guard, string predicate);
        string CreateTableOpen(string schema, string table, bool guard);
        string CreateTableClose();
    }
}
