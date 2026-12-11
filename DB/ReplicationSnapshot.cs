using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace SimpleDatabaseReplicator.DB
{
    internal sealed class ReplicationConflictException(string message) : InvalidOperationException(message);

    internal static class ReplicationSnapshot
    {
        public static void Verify(DbCon connection, Table destination, IReadOnlyCollection<TableRow> changes,
            CancellationToken cancellationToken)
        {
            VerifyRows(connection, destination, changes, ExpectedDestination, cancellationToken);
        }

        public static void VerifySource(DbCon connection, Table source, IReadOnlyCollection<TableRow> changes,
            CancellationToken cancellationToken) =>
            VerifyRows(connection, source, changes, change => change.NotExistsInSource ? null : change, cancellationToken);

        private static TableRow ExpectedDestination(TableRow change) =>
            change.NotExistsInDestination ? null
                : change.NotExistsInSource ? change
                : change.Counterpart ?? throw new InvalidOperationException("The comparison did not retain the original row.");

        private static void VerifyRows(DbCon connection, Table table, IReadOnlyCollection<TableRow> changes,
            Func<TableRow, TableRow> expectedRow, CancellationToken cancellationToken)
        {
            var requested = changes.ToDictionary(change => change.KeyValue, StringComparer.Ordinal);
            var current = new DbTableDataLoader(connection).LoadMatching(table.TableInfo, requested, cancellationToken);
            foreach (var change in changes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                current.Data.TryGetValue(change.KeyValue, out var actual);
                if (!EqualRows(expectedRow(change), actual))
                    throw new ReplicationConflictException(
                        $"A row in '{table.TableInfo.FormattedTableName}' changed after comparison. Compare again before applying changes.");
            }
        }

        private static bool EqualRows(TableRow expected, TableRow actual)
        {
            if (expected == null || actual == null)
                return expected == actual;

            return expected.Data.Count == actual.Data.Count && expected.Data.All(column =>
                actual.Data.TryGetValue(column.Key, out var cell) && EqualValues(column.Value.Value, cell.Value));
        }

        private static bool EqualValues(object expected, object actual)
        {
            if (expected is not Array left || actual is not Array right)
                return Equals(expected, actual);

            if (left.Rank != right.Rank)
                return false;
            for (int i = 0; i < left.Rank; i++)
            {
                if (left.GetLength(i) != right.GetLength(i) || left.GetLowerBound(i) != right.GetLowerBound(i))
                    return false;
            }
            return left.Cast<object>().Zip(right.Cast<object>()).All(pair => EqualValues(pair.First, pair.Second));
        }
    }
}
