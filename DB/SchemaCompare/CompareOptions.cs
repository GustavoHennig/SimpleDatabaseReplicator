namespace SimpleDatabaseReplicator.DB.SchemaCompare
{
    internal class CompareOptions
    {
        public bool IncludeDefaults { get; set; }
        public bool IncludePartitions { get; set; }
        public bool IncludeIndexes { get; set; } = true;
        public bool IncludeForeignKeys { get; set; } = true;
        public bool UseIfExistsGuards { get; set; } = true;
    }
}

