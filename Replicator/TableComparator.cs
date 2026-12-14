/**
 * Copyright 2006-2018 Gustavo Augusto Hennig
 * 
 * Licensed under the PolyForm Noncommercial License 1.0.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 * 
 * https://polyformproject.org/licenses/noncommercial/1.0.0/
 * 
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 **/
using SimpleDatabaseReplicator.DataObjects;
using System;
using System.Collections.Generic;
using System.Threading;

namespace SimpleDatabaseReplicator
{
    public class TableComparator
    {

        /// <summary>
        /// Finds differences. When consuming rows, the input tables retain only schema
        /// metadata, and the returned differences own the rows needed for review and apply.
        /// </summary>
        public List<TableRow> SearchForObjectDifferences(
            Table source,
            Table dest,
            TableComparisonMode mode = TableComparisonMode.Update,
            string winnerField = null,
            WinnerComparison winnerComparison = WinnerComparison.GreaterWins,
            bool consumeRows = false,
            CancellationToken cancellationToken = default)
        {
            List<TableRow> ret = new List<TableRow>();

            // Early exit optimization: If no differences are found, return immediately
            if (source == null || dest == null) return ret;


            //Compares each source row with the same in the destination (using dictionary keys)
            foreach (var entry in source.Data)
            {
                cancellationToken.ThrowIfCancellationRequested();
                TableRow riS = entry.Value;
                // Dictionary removal during enumeration is supported on .NET Core 3.0+.
                if (consumeRows)
                    source.Data.Remove(entry.Key);

                if (consumeRows
                    ? dest.Data.Remove(riS.KeyValue, out var riD)
                    : dest.Data.TryGetValue(riS.KeyValue, out riD))
                {

                    if (!TableRowComparator.Compare(riS, riD, true))
                    {
                        riS.DifferentFromDestination = true;
                        riS.NotExistsInDestination = false;

                        var direction = ResolveUpdateDirection(riS, riD, mode, winnerField, winnerComparison);
                        if (direction == null)
                        {
                            // One-way comparison and the destination is the winner: nothing to do.
                            continue;
                        }
                        riS.Counterpart = riD;
                        riS.Direction = direction.Value;
                        ret.Add(riS);
                    }
                }
                else
                {
                    riS.DifferentFromDestination = true;
                    riS.NotExistsInDestination = true;
                    riS.Direction = RowDirection.ToTarget;
                    ret.Add(riS);
                }
            }

            if (consumeRows)
                source.Data = new();

            // Rows that exist only in the destination: mirror deletes them, bidirectional
            // copies them into the source. Update mode ignores both.
            if (mode != TableComparisonMode.Update)
            {
                foreach (TableRow riD in dest.Data.Values)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!consumeRows && source.Data.ContainsKey(riD.KeyValue))
                        continue;

                    riD.DifferentFromDestination = true;
                    riD.NotExistsInSource = true;
                    riD.Direction = mode == TableComparisonMode.Mirror
                        ? RowDirection.ToTarget
                        : RowDirection.ToSource;
                    ret.Add(riD);
                }
            }

            if (consumeRows)
                dest.Data = new();

            return ret;
        }

        /// <summary>
        /// Direction for a row present on both sides but with different values. Null means
        /// the row is skipped (one-way comparison where the destination is newer).
        /// </summary>
        private static RowDirection? ResolveUpdateDirection(
            TableRow sourceRow,
            TableRow destRow,
            TableComparisonMode mode,
            string winnerField,
            WinnerComparison winnerComparison)
        {
            if (string.IsNullOrWhiteSpace(winnerField))
                return RowDirection.ToTarget;

            if (!sourceRow.Data.TryGetValue(winnerField, out var sourceCell) ||
                !destRow.Data.TryGetValue(winnerField, out var destCell))
                throw new InvalidOperationException($"Winner column '{winnerField}' is missing from the comparison.");

            object sourceValue = sourceCell.Value;
            object destValue = destCell.Value;
            bool sourceIsNull = sourceValue == null || sourceValue is DBNull;
            bool destIsNull = destValue == null || destValue is DBNull;
            if (sourceIsNull || destIsNull)
            {
                // NULL never wins, whatever the comparison mode; two NULLs are a conflict.
                if (sourceIsNull && destIsNull)
                    return RowDirection.Conflict;
                if (sourceIsNull)
                    return mode == TableComparisonMode.Bidirectional ? RowDirection.ToSource : null;
                return RowDirection.ToTarget;
            }

            int comparison = CompareValues(sourceValue, destValue);
            if (comparison == 0)
                return RowDirection.Conflict;

            bool sourceWins = winnerComparison == WinnerComparison.GreaterWins
                ? comparison > 0
                : comparison < 0;
            if (sourceWins)
                return RowDirection.ToTarget;

            return mode == TableComparisonMode.Bidirectional
                ? RowDirection.ToSource
                : null;
        }

        /// <summary>
        /// Orders two raw database values for the winner rule: NULL first, values of the
        /// same type by their own order, numbers across types, anything else as text.
        /// </summary>
        private static int CompareValues(object x, object y)
        {
            bool xIsNull = x == null || x is DBNull;
            bool yIsNull = y == null || y is DBNull;
            if (xIsNull || yIsNull)
                return xIsNull == yIsNull ? 0 : xIsNull ? -1 : 1;

            if (x is string xText && y is string yText)
                return Math.Sign(string.Compare(xText, yText, StringComparison.CurrentCultureIgnoreCase));

            if (x.GetType() == y.GetType() && x is IComparable comparable)
                return Math.Sign(comparable.CompareTo(y));

            // The same date column can come back as DateTime from one provider and
            // DateTimeOffset from another.
            if (x is DateTimeOffset xOffset && y is DateTime yDate)
                return xOffset.DateTime.CompareTo(yDate);
            if (x is DateTime xDate && y is DateTimeOffset yOffset)
                return xDate.CompareTo(yOffset.DateTime);

            if (IsNumber(x) && IsNumber(y))
                return Convert.ToDecimal(x).CompareTo(Convert.ToDecimal(y));

            return Math.Sign(string.Compare(
                Convert.ToString(x, System.Globalization.CultureInfo.InvariantCulture),
                Convert.ToString(y, System.Globalization.CultureInfo.InvariantCulture),
                StringComparison.CurrentCultureIgnoreCase));
        }

        private static bool IsNumber(object value)
        {
            var typeCode = Type.GetTypeCode(value.GetType());
            return typeCode >= TypeCode.SByte && typeCode <= TypeCode.Decimal;
        }
    }

}
