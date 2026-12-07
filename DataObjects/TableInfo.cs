/**
 * Copyright 2006-2018 Gustavo Augusto Hennig
 * 
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 * 
 * http://www.apache.org/licenses/LICENSE-2.0
 * 
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 **/
using System;
using System.Collections.Generic;
using System.Text;
using System.Collections;
using SimpleDatabaseReplicator.SQL.Databases;
using System.ComponentModel;
using Humanizer;
using static Humanizer.On;

namespace SimpleDatabaseReplicator
{
    /// <summary>Rows a data comparison takes into account.</summary>
    public enum TableComparisonMode
    {
        /// <summary>Only rows present on both sides; the target receives the source changes.</summary>
        Update = 0,
        /// <summary>Also rows missing in the source, deleted from the target so it mirrors the source.</summary>
        Mirror = 1,
        /// <summary>Also rows missing on one side, copied to the other; conflicts may go either way.</summary>
        Bidirectional = 2
    }

    /// <summary>How the winner field decides which side owns a differing row.</summary>
    public enum WinnerComparison
    {
        GreaterWins = 0,
        LesserWins = 1
    }

    public class TableInfo
    {
        [ReadOnly(true)]
        [DisplayName("Table name")]
        public string TableName { get; set; }
        [ReadOnly(true)]
        [DisplayName("Schema and table name")]
        public string FormattedTableName { get; set; }
        [ReadOnly(true)]
        [DisplayName("Table schema")]
        public string TableSchema { get; set; }

        [Browsable(false)]
        public List<TableColumn> Columns { get; set; } = new List<TableColumn>();

        [DisplayName("Primary keys")]
        public List<string> Keys { get; set; } = new List<string>();

        public bool EnableIdentitySync { get; set; } = false;
        [Browsable(false)]
        public string IdentityName { get; set; } = null;
        [Browsable(false)]
        public long IdentityValue { get; set; } = 0;

        [DisplayName("Enable synchronization")]
        public bool Checked { get; set; } = false;

        /// <summary>
        /// All at once (entire table in memory)
        ///Batch execution (using PK or UNIQUE column range)
        ///Batch execution using LIMIT OFFSET (may require multiple synchronizations to sync all rows)
        /// </summary>
       
        [Category("Synchronization settings")]
        [DisplayName("Synchronization mode")]
        [Description(@"- All at once (entire table in memory)
- Batch execution (using PK or UNIQUE column range)
- Batch execution using LIMIT OFFSET (may require multiple synchronizations to sync all rows)")]
        public SyncMode SynchronizationMode { get; set; } = SyncMode.AllAtOnce;

        [DisplayName("Enable synchronization")]
        [Category("Synchronization settings")]
        [Description(@"Unique KEY, (also used for batch by range)
* must be indexed and UNIQUE
* must be numeric for batch by range")]
        public string ColumnKeyName { get; set; }
        [Category("Synchronization settings")]
        [DisplayName("Column used to sort all records\ntste")]
         [Description(@"* should be indexed")]
        public string ColumnOrderByName { get; set; }
        [Category("Synchronization settings")]
        [DisplayName("Batch size")]
        public int SyncRangeSize { get; set; } = 20000;

        public bool IgnoreConflictErrors { get; set; } = false;

        /// <summary>Which rows the data comparison includes and whether it may write both ways.</summary>
        [DisplayName("Comparison mode")]
        public TableComparisonMode ComparisonMode { get; set; } = TableComparisonMode.Update;

        /// <summary>Column whose value decides the direction of an update; empty keeps the source winning.</summary>
        [DisplayName("Winner field")]
        public string WinnerField { get; set; }

        [DisplayName("Winner comparison")]
        public WinnerComparison WinnerComparison { get; set; } = WinnerComparison.GreaterWins;

        /// <summary>Runs the whole batch (and its hooks) in a single transaction.</summary>
        [DisplayName("Run in transaction")]
        public bool RunInTransaction { get; set; } = false;

        /// <summary>Marks the session so the provider's replication ignores these writes.</summary>
        [DisplayName("Suppress replication")]
        public bool SuppressReplication { get; set; } = false;

        [DisplayName("SQL before the batch")]
        public string PreBatchSql { get; set; }

        [DisplayName("SQL after the batch")]
        public string PostBatchSql { get; set; }

        [DisplayName("SQL before each row")]
        public string PreRowSql { get; set; }

        [DisplayName("SQL after each row")]
        public string PostRowSql { get; set; }

        public TableInfo()
        {
            //For Serialization only
        }

        public TableInfo(BaseDbType dbType, string schemaName, string tableName)
        {
            TableSchema = schemaName;
            TableName = tableName;
            FormattedTableName = $"{schemaName}.{tableName}";
        }

        public bool IsSchemaLoaded
        {
            get
            {
                return Columns.Count > 0;
            }
        }


        /// <summary>
        /// Independent copy of the table (columns and keys included), without the runtime
        /// only values. Used by editors so that cancelling never changes the original.
        /// </summary>
        public TableInfo DeepClone()
        {
            var clone = System.Text.Json.JsonSerializer.Deserialize<TableInfo>(
                System.Text.Json.JsonSerializer.Serialize(this));
            clone.Columns ??= new List<TableColumn>();
            clone.Keys ??= new List<string>();
            return clone;
        }

        /// <summary>
        /// Copies every persisted setting of this table onto <paramref name="other"/>, so
        /// objects already referenced by a task see the new values.
        /// </summary>
        public void CopyTo(TableInfo other)
        {
            other.TableName = TableName;
            other.FormattedTableName = FormattedTableName;
            other.TableSchema = TableSchema;
            other.Columns = Columns;
            other.Keys = Keys;
            other.EnableIdentitySync = EnableIdentitySync;
            other.Checked = Checked;
            other.SynchronizationMode = SynchronizationMode;
            other.ColumnKeyName = ColumnKeyName;
            other.ColumnOrderByName = ColumnOrderByName;
            other.SyncRangeSize = SyncRangeSize;
            other.IgnoreConflictErrors = IgnoreConflictErrors;
            other.ComparisonMode = ComparisonMode;
            other.WinnerField = WinnerField;
            other.WinnerComparison = WinnerComparison;
            other.RunInTransaction = RunInTransaction;
            other.SuppressReplication = SuppressReplication;
            other.PreBatchSql = PreBatchSql;
            other.PostBatchSql = PostBatchSql;
            other.PreRowSql = PreRowSql;
            other.PostRowSql = PostRowSql;
        }

        public override string ToString()
        {
            return Columns.ToString();
        }

        public override bool Equals(object obj)
        {
            TableInfo ti = obj as TableInfo;
            if (ti != null)
                return TableName.Equals(ti.TableName);
            else return false;
        }

        public override int GetHashCode()
        {
            return TableName.GetHashCode();
        }
        public enum SyncMode
        {
            /// <summary>
            /// [Description("All at once (entire table in memory)")]
            /// </summary>
            AllAtOnce = 0,
            ByIdRange = 1,
            ByLimitOffset = 2
        }
    }
}
