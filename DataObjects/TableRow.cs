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
using System.Globalization;
using System.Linq;
using System.Text;

namespace SimpleDatabaseReplicator
{
    /// <summary>Which database receives the command for a compared row.</summary>
    public enum RowDirection
    {
        /// <summary>Runs against the destination (source → target).</summary>
        ToTarget = 0,
        /// <summary>Runs against the source (target → source).</summary>
        ToSource = 1,
        /// <summary>Both sides claim the row; nothing runs until the user picks a direction.</summary>
        Conflict = 2
    }

    public class TableRow
    {

        public bool NotExistsInDestination;
        // Set when the row exists only in the destination (mirror comparison); applying it deletes it.
        public bool NotExistsInSource;
        public bool DifferentFromDestination;

        /// <summary>Side this row's command was resolved to; Conflict rows are never applied.</summary>
        public RowDirection Direction = RowDirection.ToTarget;

        /// <summary>
        /// The matching row on the other side, when it exists. Reverse updates write its
        /// values, and the direction column compares its winner field.
        /// </summary>
        public TableRow Counterpart;

        /// <summary>
        /// For memory-only comparison
        /// </summary>
        public string KeyValue;

        public Dictionary<string, TableCell> Data;

        public TableRow() : this(0)
        {
        }

        internal TableRow(int columnCount)
        {
            Data = new Dictionary<string, TableCell>(columnCount);
        }

        public IEnumerable<KeyValuePair< string, object>> GetValues()
        {
            foreach (KeyValuePair<string, TableCell> kv in Data)
            {
                yield return new KeyValuePair<string, object>(kv.Key, kv.Value.Value);
            }
        }
        public void BuildCompositeKey(List<string> keys, string manualDefinedKey)
        {
            var effectiveKeys = keys?.Where(k => !string.IsNullOrWhiteSpace(k)).ToList()
                ?? new List<string>();
            if (effectiveKeys.Count == 0 && !string.IsNullOrWhiteSpace(manualDefinedKey))
            {
                effectiveKeys.Add(manualDefinedKey);
            }

            BuildCompositeKey(effectiveKeys);
        }

        internal void BuildCompositeKey(IReadOnlyList<string> effectiveKeys)
        {
            if (effectiveKeys.Count == 0)
                throw new InvalidOperationException("The table has no primary key or configured matching key.");

            var key = new StringBuilder();
            foreach (var keyName in effectiveKeys)
            {
                if (!Data.TryGetValue(keyName, out var cell))
                    throw new InvalidOperationException($"Key column '{keyName}' is missing from the result.");

                var (type, value) = EncodeKeyPart(keyName, cell.Value);
                key.Append(type).Append(value.Length).Append(':').Append(value);
            }

            KeyValue = key.ToString();
        }

        private static (char Type, string Value) EncodeKeyPart(string column, object value) => value switch
        {
            null or DBNull => throw new InvalidOperationException($"Key column '{column}' contains NULL."),
            string text => ('s', text),
            char character => ('s', character.ToString()),
            byte[] bytes => ('x', Convert.ToHexString(bytes)),
            sbyte or byte or short or ushort or int or uint or long or ulong or decimal =>
                ('n', Convert.ToDecimal(value, CultureInfo.InvariantCulture).ToString("G29", CultureInfo.InvariantCulture)),
            float or double => ('f', Convert.ToDouble(value, CultureInfo.InvariantCulture).ToString("R", CultureInfo.InvariantCulture)),
            bool flag => ('b', flag ? "1" : "0"),
            Guid guid => ('g', guid.ToString("N")),
            DateTime time => ('t', time.Ticks.ToString(CultureInfo.InvariantCulture)),
            DateTimeOffset timestamp => ('z', timestamp.UtcTicks.ToString(CultureInfo.InvariantCulture)),
            DateOnly date => ('d', date.DayNumber.ToString(CultureInfo.InvariantCulture)),
            TimeOnly time => ('c', time.Ticks.ToString(CultureInfo.InvariantCulture)),
            TimeSpan duration => ('i', duration.Ticks.ToString(CultureInfo.InvariantCulture)),
            _ => throw new InvalidOperationException($"Key column '{column}' has unsupported type '{value.GetType().Name}'.")
        };
    }
}
