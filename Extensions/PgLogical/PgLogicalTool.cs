using Aprillz.MewUI;
using SimpleDatabaseReplicator.SQL.Databases;
using SimpleDatabaseReplicator.UI;
using SimpleDatabaseReplicator.Util;

namespace SimpleDatabaseReplicator.PgLogical;

public sealed class PgLogicalTool() : ToolExtension(
    PgLogicalTool.ToolName, "Manage bidirectional PostgreSQL replication with pglogical", DbTypeEnum.Postgres)
{
    internal const string ToolName = "pglogical";

    public override Window CreateWindow(StoredConnection source, StoredConnection target)
        => new PgLogicalReplicationManager(source, target);
}
