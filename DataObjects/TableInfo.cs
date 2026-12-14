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
using System;
using System.Collections.Generic;
using System.Text;
using System.Collections;
using SimpleDatabaseReplicator.SQL.Databases;
using System.ComponentModel;
using System.Text.Json.Serialization;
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
        internal bool IsPartition { get; set; }
        internal bool IsPartitioned { get; set; }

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

        // ------------------------------------------------------------------
        // Data compare: what a comparison decides. Only the data compare reads these;
        // the replication engine always compares with its own defaults.
        // ------------------------------------------------------------------

        /// <summary>Which rows the data comparison includes and whether it may write both ways.</summary>
        [DisplayName("Comparison mode")]
        public TableComparisonMode ComparisonMode { get; set; } = TableComparisonMode.Update;

        /// <summary>Column whose value decides the direction of an update; empty keeps the source winning.</summary>
        [DisplayName("Winner field")]
        public string WinnerField { get; set; }

        [DisplayName("Winner comparison")]
        public WinnerComparison WinnerComparison { get; set; } = WinnerComparison.GreaterWins;

        /// <summary>Column filtered by the data compare range; null uses the table's default range column.</summary>
        [DisplayName("Compare range column")]
        public string CompareKeyColumn { get; set; }

        /// <summary>Lower end of the key range the data compare restores for this table; null for none.</summary>
        [DisplayName("Compare key from")]
        public long? CompareKeyMin { get; set; }

        /// <summary>Upper end of the key range the data compare restores for this table; null for none.</summary>
        [DisplayName("Compare key to")]
        public long? CompareKeyMax { get; set; }

        /// <summary>True once the data compare definition of this table was saved with its task.</summary>
        [Browsable(false)]
        public bool DataCompareSaved { get; set; } = false;

        // ------------------------------------------------------------------
        // Execution: how a batch is written. Shared by the replication run and by the
        // data compare apply, which use the same runner and the same table.
        // ------------------------------------------------------------------

        /// <summary>Continues past a row that conflicts, instead of failing the whole table.</summary>
        [DisplayName("Ignore conflict errors")]
        public bool IgnoreConflictErrors { get; set; } = false;

        /// <summary>Batch size of tables that never had one: commit every 200 rows.</summary>
        public const int DefaultBatchSize = 200;

        /// <summary>
        /// Rows per commit: 0 keeps everything in one transaction, 1 is one commit per
        /// command, any other number commits every so many rows. Negative marks a setting
        /// saved before the field existed; <see cref="EffectiveBatchSize"/> then resolves
        /// it from <see cref="RunInTransaction"/>.
        /// </summary>
        [DisplayName("Batch size")]
        public int ExecutionBatchSize { get; set; } = -1;

        /// <summary>
        /// The batch size in use: a saved one, else the old "single transaction" flag, else
        /// <see cref="DefaultBatchSize"/>.
        /// </summary>
        [JsonIgnore]
        public int EffectiveBatchSize => ExecutionBatchSize >= 0
            ? ExecutionBatchSize
            : (RunInTransaction ? 0 : DefaultBatchSize);

        /// <summary>
        /// Keeps the old "whole batch in one transaction" flag. New settings write it next to
        /// <see cref="ExecutionBatchSize"/> so that older versions of the application still
        /// read the intent; the code uses <see cref="EffectiveBatchSize"/>.
        /// </summary>
        [DisplayName("Run in transaction")]
        public bool RunInTransaction { get; set; } = false;

        [DisplayName("SQL before the batch")]
        public string PreBatchSql { get; set; }

        /// <summary>
        /// SQL after the batch. It also runs when the batch fails after the SQL before the
        /// batch ran, so a pair of hooks always stays balanced.
        /// </summary>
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
            other.CompareKeyColumn = CompareKeyColumn;
            other.CompareKeyMin = CompareKeyMin;
            other.CompareKeyMax = CompareKeyMax;
            other.DataCompareSaved = DataCompareSaved;
            other.IgnoreConflictErrors = IgnoreConflictErrors;
            other.ExecutionBatchSize = ExecutionBatchSize;
            other.RunInTransaction = RunInTransaction;
            other.PreBatchSql = PreBatchSql;
            other.PostBatchSql = PostBatchSql;
            other.PreRowSql = PreRowSql;
            other.PostRowSql = PostRowSql;
        }

        /// <summary>
        /// Copies the settings the data compare edits (comparison and execution) onto
        /// <paramref name="other"/>. Table structure, key and synchronization settings are
        /// left alone: those belong to the replication.
        /// </summary>
        public void CopyCompareSettingsTo(TableInfo other)
        {
            other.ComparisonMode = ComparisonMode;
            other.WinnerField = WinnerField;
            other.WinnerComparison = WinnerComparison;
            other.CompareKeyColumn = CompareKeyColumn;
            other.CompareKeyMin = CompareKeyMin;
            other.CompareKeyMax = CompareKeyMax;
            other.IgnoreConflictErrors = IgnoreConflictErrors;
            other.ExecutionBatchSize = ExecutionBatchSize;
            other.RunInTransaction = RunInTransaction;
            other.PreBatchSql = PreBatchSql;
            other.PostBatchSql = PostBatchSql;
            other.PreRowSql = PreRowSql;
            other.PostRowSql = PostRowSql;
        }

        /// <summary>
        /// Clears the saved data compare definition of this table. The execution settings
        /// stay, because the replication run shares them.
        /// </summary>
        public void ResetCompareSettings()
        {
            ComparisonMode = TableComparisonMode.Update;
            WinnerField = null;
            WinnerComparison = WinnerComparison.GreaterWins;
            CompareKeyColumn = null;
            CompareKeyMin = null;
            CompareKeyMax = null;
            DataCompareSaved = false;
        }

        /// <summary>Shell of this table for settings that are saved without its structure.</summary>
        public TableInfo CloneShell()
        {
            return new TableInfo
            {
                TableSchema = TableSchema,
                TableName = TableName,
                FormattedTableName = FormattedTableName
            };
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
