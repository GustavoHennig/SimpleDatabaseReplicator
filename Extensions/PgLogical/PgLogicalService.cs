using Npgsql;
using SimpleDatabaseReplicator.Util;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace SimpleDatabaseReplicator.PgLogical
{
    public class PgLogicalService
    {
        public async Task<PgLogicalNodeSnapshot> LoadSnapshotAsync(
            StoredConnection connection,
            CancellationToken cancellationToken)
        {
            var result = new PgLogicalNodeSnapshot { ConnectionName = connection?.Name };
            if (connection == null)
            {
                result.Error = "No connection selected.";
                return result;
            }

            try
            {
                await using var db = new NpgsqlConnection(connection.ConnectionString);
                await db.OpenAsync(cancellationToken);

                result.ExtensionVersion = await ExecuteOptionalScalarAsync(
                    db,
                    "select extversion from pg_extension where extname = 'pglogical'",
                    cancellationToken);

                if (string.IsNullOrWhiteSpace(result.ExtensionVersion))
                {
                    result.Error = "The pglogical extension is not installed in this database.";
                    return result;
                }

                result.NodeName = await ExecuteOptionalScalarAsync(
                    db,
                    @"select n.node_name::text
                      from pglogical.local_node l
                      join pglogical.node n on n.node_id = l.node_id
                      limit 1",
                    cancellationToken);

                await LoadTablesAsync(db, result, cancellationToken);
                await LoadReplicationSetsAsync(db, result, cancellationToken);
                await LoadMembershipsAsync(db, result, cancellationToken);
                await LoadSubscriptionsAsync(db, result, cancellationToken);
            }
            catch (Exception ex)
            {
                cancellationToken.ThrowIfCancellationRequested();
                result.Error = ex.Message;
            }

            return result;
        }

        internal static string BuildChangeScript(
            string replicationSet, IReadOnlyCollection<PgLogicalTableChange> changes)
        {
            if (string.IsNullOrWhiteSpace(replicationSet))
                throw new ArgumentException("Select a replication set.", nameof(replicationSet));

            var script = new System.Text.StringBuilder();
            script.AppendLine("BEGIN;");
            foreach (var change in changes)
            {
                var function = change.Add ? "replication_set_add_table" : "replication_set_remove_table";
                var set = QuoteLiteral(replicationSet);
                var table = QuoteLiteral(QuoteQualifiedName(change.Schema, change.Table));
                var synchronize = change.Add ? ", synchronize_data := false" : "";
                script.AppendLine($"SELECT pglogical.{function}(");
                script.AppendLine($"    set_name := {set}::name,");
                script.AppendLine($"    relation := {table}::regclass{synchronize}");
                script.AppendLine(");");
            }
            script.AppendLine("COMMIT;");
            return script.ToString();
        }

        private static string QuoteLiteral(string value)
            => "E'" + value.Replace("\\", "\\\\").Replace("'", "''") + "'";

        private static async Task LoadTablesAsync(
            NpgsqlConnection db,
            PgLogicalNodeSnapshot result,
            CancellationToken cancellationToken)
        {
            const string sql = @"
select schemaname, tablename
from pg_catalog.pg_tables
where schemaname not in ('information_schema', 'pg_catalog', 'pglogical')
order by schemaname, tablename";

            await using var command = new NpgsqlCommand(sql, db);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                result.Tables.Add($"{reader.GetString(0)}.{reader.GetString(1)}");
        }

        private static async Task LoadReplicationSetsAsync(
            NpgsqlConnection db,
            PgLogicalNodeSnapshot result,
            CancellationToken cancellationToken)
        {
            const string sql = @"
select set_name::text, replicate_insert, replicate_update, replicate_delete, replicate_truncate
from pglogical.replication_set s
join pglogical.local_node n on n.node_id = s.set_nodeid
order by set_name";

            await using var command = new NpgsqlCommand(sql, db);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                result.ReplicationSets.Add(new PgLogicalReplicationSet
                {
                    Name = reader.GetString(0),
                    Insert = reader.GetBoolean(1),
                    Update = reader.GetBoolean(2),
                    Delete = reader.GetBoolean(3),
                    Truncate = reader.GetBoolean(4)
                });
            }
        }

        private static async Task LoadMembershipsAsync(
            NpgsqlConnection db,
            PgLogicalNodeSnapshot result,
            CancellationToken cancellationToken)
        {
            const string sql = @"
select nspname::text, relname::text, set_name::text
from pglogical.tables
where set_name is not null
order by nspname, relname, set_name";

            await using var command = new NpgsqlCommand(sql, db);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                result.Memberships.Add(new PgLogicalTableMembership
                {
                    Schema = reader.GetString(0),
                    Table = reader.GetString(1),
                    SetName = reader.GetString(2)
                });
            }
        }

        private static async Task LoadSubscriptionsAsync(
            NpgsqlConnection db,
            PgLogicalNodeSnapshot result,
            CancellationToken cancellationToken)
        {
            const string sql = @"
select subscription_name, status, provider_node, slot_name,
       array_to_string(replication_sets, ', ')
from pglogical.show_subscription_status()";

            await using var command = new NpgsqlCommand(sql, db);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                result.Subscriptions.Add(new PgLogicalSubscriptionStatus
                {
                    Name = reader.IsDBNull(0) ? "" : reader.GetString(0),
                    Status = reader.IsDBNull(1) ? "" : reader.GetString(1),
                    ProviderNode = reader.IsDBNull(2) ? "" : reader.GetString(2),
                    SlotName = reader.IsDBNull(3) ? "" : reader.GetString(3),
                    ReplicationSets = reader.IsDBNull(4) ? "" : reader.GetString(4)
                });
            }
        }

        private static async Task<string> ExecuteOptionalScalarAsync(
            NpgsqlConnection db,
            string sql,
            CancellationToken cancellationToken)
        {
            await using var command = new NpgsqlCommand(sql, db);
            var value = await command.ExecuteScalarAsync(cancellationToken);
            return value == null || value is DBNull ? null : Convert.ToString(value);
        }

        private static string QuoteQualifiedName(string schema, string table)
        {
            return $"{QuoteIdentifier(schema)}.{QuoteIdentifier(table)}";
        }

        private static string QuoteIdentifier(string value)
        {
            return $"\"{(value ?? "").Replace("\"", "\"\"")}\"";
        }
    }
}
