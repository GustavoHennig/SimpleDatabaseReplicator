using System;

namespace SimpleDatabaseReplicator.DataObjects
{
    public static class TableRowComparator
    {
        public static bool Compare(TableRow left, TableRow right, bool markDifferentCells)
        {
            if (left == null || right == null)
                return left == right;
            if (left.Data.Count != right.Data.Count)
                throw new InvalidOperationException("The two rows have different sets of columns.");

            bool same = true;
            foreach (var (name, cell) in left.Data)
            {
                if (!right.Data.TryGetValue(name, out var other))
                    throw new InvalidOperationException($"Column '{name}' is missing from the destination.");
                bool different = !ObjectComparison.EquivalentValue(cell.Value, other.Value);
                if (markDifferentCells)
                    cell.IsDifferent = other.IsDifferent = different;
                else if (different)
                    return false;
                same &= !different;
            }
            return same;
        }
    }
}
