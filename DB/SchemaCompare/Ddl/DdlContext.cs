using SimpleDatabaseReplicator.SQL.Databases;

namespace SimpleDatabaseReplicator.DB.SchemaCompare.Ddl
{
    internal class DdlContext
    {
        public BaseDbType DbType { get; }
        public bool IncludeIndexes { get; }
        public bool IncludeForeignKeys { get; }
        public bool IncludeDefaults { get; }
        public bool UseIfExistsGuards { get; }

        public DdlContext(BaseDbType dbType, bool includeIndexes, bool includeFks, bool includeDefaults, bool useIfExistsGuards)
        {
            DbType = dbType;
            IncludeIndexes = includeIndexes;
            IncludeForeignKeys = includeFks;
            IncludeDefaults = includeDefaults;
            UseIfExistsGuards = useIfExistsGuards;
        }
    }
}
