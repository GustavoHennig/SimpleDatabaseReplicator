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
using System.Linq;
using System.Threading.Tasks;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using SimpleDatabaseReplicator.DB;
using SimpleDatabaseReplicator.SQL.Databases;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Edits how one table is replicated: sync mode, batching, key column and the set of
    /// replicated columns. The dialog works on a copy of the table and only writes it back
    /// when the user saves, so Cancel never changes the task.
    /// </summary>
    public class ReplicationTableEdit : Window
    {
        /// <summary>Whether the dialog was closed with Save.</summary>
        public bool Confirmed { get; private set; }

        private readonly TableInfo table;
        private readonly TableInfo target;
        private readonly string sourceConnectionString;
        private readonly DbTypeEnum sourceProvider;

        private readonly TextBox txtSchema = new();
        private readonly TextBox txtTableName = new();
        private readonly TextBox txtKeyColumn = new();
        private readonly TextBox txtOrderByColumn = new();
        private readonly TextBox txtBatchSize = new();
        private readonly ComboBox cmbSyncMode = new();
        private readonly CheckBox chkIdentitySync = new();
        private readonly Label modeHint = new();
        private readonly Label schemaStatus = new();
        private readonly Label columnsCount = new();
        private readonly Button btnReload = new();
        private readonly ExecutionOptionsPanel execution;

        private GridView columnsGrid;
        private readonly WindowOperation operation;
        private readonly Button saveButton;
        private readonly StackPanel header;
        private readonly TabControl tabs;

        private static readonly string[] SyncModeNames =
        {
            "All at once",
            "By key range",
            "By limit/offset"
        };

        private static readonly string[] SyncModeHints =
        {
            "Loads the whole table in memory and compares it with the destination. Best for small and medium tables.",
            "Reads the source in batches delimited by a numeric key range. Best for large tables with an indexed numeric key.",
            "Reads the source in batches with LIMIT/OFFSET ordered by the order-by column. Large changes may need several runs to converge."
        };

        /// <param name="destinationProvider">
        /// Provider of the database the batch writes to. It decides the replication
        /// suppression scripts offered in the execution settings; null leaves them out.
        /// </param>
        public ReplicationTableEdit(TableInfo table, string sourceConnectionString, DbTypeEnum sourceProvider,
            BaseDbType destinationProvider = null)
        {
            operation = new WindowOperation(this);
            this.target = table ?? throw new ArgumentNullException(nameof(table));
            this.table = table.DeepClone();
            this.sourceConnectionString = sourceConnectionString;
            this.sourceProvider = sourceProvider;
            execution = new ExecutionOptionsPanel(destinationProvider);

            columnsGrid = BuildColumnsGrid();

            txtKeyColumn.Placeholder("Auto-detected from the primary key");
            txtOrderByColumn.Placeholder("Indexed column, e.g. created_at");
            cmbSyncMode.Items(SyncModeNames);
            cmbSyncMode.OnSelectionChanged(_ => ApplyMode());
            chkIdentitySync.Content("Synchronize identity / sequence values");
            btnReload.Content(Ui.WithIcon(Icons.Refresh, "Reload columns"));
            btnReload.OnClick(() => _ = ReloadColumnsAsync());

            var cancelButton = Ui.DialogButton("Cancel", () => Close(), null);
            saveButton = Ui.DialogButton("Save", () => _ = SaveAsync(), Icons.Save).Primary();
            header = BuildHeader();
            tabs = BuildTabs();

            this.Title("Table replication settings")
                .Resizable(760, 680, 640, 520)
                .Content(
                    new DockPanel()
                        .LastChildFill()
                        .Children(
                            header.DockTop(),
                            Ui.DialogFooter(cancelButton, saveButton).DockBottom(),
                            tabs));

            Ui.UseDialogKeys(this, null);
            LoadData();
        }

        #region Layout

        /// <summary>The columns of the table, and the execution settings its batches share.</summary>
        private TabControl BuildTabs()
        {
            var executionTab = new StackPanel()
                .Vertical()
                .Padding(16)
                .Children(execution);

            var tabs = new TabControl();
            tabs.TabItems(
                new TabItem
                {
                    Header = new Label().Text("Columns"),
                    HeaderText = "Columns",
                    Content = BuildColumnsSection()
                },
                new TabItem
                {
                    Header = new Label().Text("Execution"),
                    HeaderText = "Execution",
                    Content = new ScrollViewer().VerticalScroll(ScrollMode.Auto).Content(executionTab)
                });
            return tabs;
        }

        private StackPanel BuildHeader()
        {
            var location = new Grid()
                .Columns("*,*,Auto")
                .Spacing(8)
                .Children(
                    Field("Schema", txtSchema).GridPosition(0, 0),
                    Field("Table name", txtTableName).GridPosition(0, 1),
                    btnReload.GridPosition(0, 2).CenterVertical());

            var modeRow = new Grid()
                .Columns("Auto,*")
                .Spacing(10)
                .Children(
                    new Label().Text("Sync mode").CenterVertical().GridPosition(0, 0),
                    cmbSyncMode.StretchHorizontal().GridPosition(0, 1));

            var options = new StackPanel()
                .Horizontal()
                .Spacing(24)
                .Children(chkIdentitySync.CenterVertical());

            var batching = new Grid()
                .Columns("*,*,*")
                .Spacing(10)
                .Children(
                    Field("Key column", txtKeyColumn.StretchHorizontal()).GridPosition(0, 0),
                    Field("Order by", txtOrderByColumn.StretchHorizontal()).GridPosition(0, 1),
                    Field("Batch size", txtBatchSize.StretchHorizontal()).GridPosition(0, 2));

            var form = new StackPanel();
            form.Vertical();
            form.Spacing(14);
            form.Padding(16, 14, 16, 12);
            form.Children(location, modeRow, modeHint, options, batching, schemaStatus.Height(20));

            return form;
        }

        /// <summary>Stacks a small caption over a control (labels above fields).</summary>
        private static Element Field(string caption, UIElement control)
        {
            return new StackPanel()
                .Vertical()
                .Spacing(4)
                .Children(Ui.Caption(caption), control);
        }

        private Element BuildColumnsSection()
        {
            var header = Ui.SectionHeader(
                "Columns",
                Ui.Link("All", () => SetAllColumns(true)),
                Ui.Link("Keys only", () => SetAllColumns(false)),
                columnsCount);

            return new DockPanel()
                .Padding(16, 0, 16, 12)
                .Spacing(6)
                .Children(header.DockTop(), columnsGrid);
        }

        private GridView BuildColumnsGrid()
        {
            var checkColumn = new GridViewColumn<TableColumn>()
                .Header("")
                .Width(36)
                .Template(
                    (ctx) => new CheckBox(),
                    (CheckBox cb, TableColumn column, int idx, TemplateContext tctx) =>
                    {
                        cb.IsEnabled(!column.IsKey);
                        cb.IsChecked(column.Checked);
                        Action<bool?> handler = v =>
                        {
                            column.Checked = v == true;
                            UpdateColumnsCount();
                        };
                        cb.Tag = handler;
                        cb.OnCheckStateChanged(handler);
                    },
                    (CheckBox cb, TableColumn column, int idx, TemplateContext tctx) =>
                    {
                        if (cb.Tag is Action<bool?> handler)
                        {
                            cb.CheckedChanged -= handler;
                            cb.Tag = null;
                        }
                    });

            var grid = new GridView();
            grid.Columns(
                checkColumn,
                new GridViewColumn<TableColumn>()
                    .Header("Name")
                    .StarWidth(2)
                    .Text(c => c.Name ?? ""),
                new GridViewColumn<TableColumn>()
                    .Header("Type")
                    .StarWidth(1)
                    .Text(c => c.TypeName ?? ""),
                new GridViewColumn<TableColumn>()
                    .Header("DB type")
                    .StarWidth(1)
                    .Text(c => c.DbTypeName ?? ""),
                new GridViewColumn<TableColumn>()
                    .Header("Key")
                    .Width(60)
                    .Text(c => c.IsKey ? "PK" : ""));

            return grid;
        }

        #endregion

        #region Data

        private void LoadData()
        {
            txtSchema.Text(table.TableSchema ?? "");
            txtTableName.Text(table.TableName ?? "");

            int mode = (int)table.SynchronizationMode;
            cmbSyncMode.SelectedIndex = mode >= 0 && mode < SyncModeNames.Length ? mode : 0;

            txtKeyColumn.Text(table.ColumnKeyName ?? "");
            txtOrderByColumn.Text(table.ColumnOrderByName ?? "");
            txtBatchSize.Text(table.SyncRangeSize.ToString());
            chkIdentitySync.IsEnabled(sourceProvider == DbTypeEnum.Postgres);
            chkIdentitySync.IsChecked(sourceProvider == DbTypeEnum.Postgres && table.EnableIdentitySync);
            bool needsReview = table.IsSchemaLoaded && table.Columns.All(column => !column.Checked);
            foreach (var key in table.Columns.Where(column => column.IsKey))
                key.Checked = true;
            execution.Load(table);

            RefreshColumns();
            UpdateSchemaStatus();
            if (needsReview)
                schemaStatus.Foreground(Ui.WarningColor).Text("No columns were selected. Review the selection before saving.");
        }

        private void RefreshColumns()
        {
            columnsGrid.ItemsSource = ItemsView.Create(
                table.Columns.ToList(),
                c => c.Name ?? "",
                c => table.Columns.IndexOf(c));
            UpdateColumnsCount();
        }

        private void UpdateColumnsCount()
        {
            columnsCount.Text($"{table.Columns.Count(c => c.Checked)} of {table.Columns.Count} replicated");
        }

        private void UpdateSchemaStatus()
        {
            schemaStatus.Text(table.Columns.Count == 0
                ? "The column list is empty until it is loaded from the source database."
                : "");
        }

        private void ApplyMode()
        {
            int index = cmbSyncMode.SelectedIndex;
            if (index < 0 || index >= SyncModeHints.Length)
                return;

            modeHint.Text(SyncModeHints[index]);

            var mode = (TableInfo.SyncMode)index;
            bool isBatched = mode != TableInfo.SyncMode.AllAtOnce;
            txtBatchSize.IsEnabled(isBatched);
            txtOrderByColumn.IsEnabled(mode == TableInfo.SyncMode.ByLimitOffset);
        }

        private void SetAllColumns(bool isChecked)
        {
            foreach (var column in table.Columns)
                column.Checked = column.IsKey || isChecked;
            RefreshColumns();
        }

        #endregion

        #region Schema loading

        private void SetBusy(bool busy)
        {
            header.IsEnabled(!busy);
            tabs.IsEnabled(!busy);
            saveButton.IsEnabled(!busy);
        }

        private async Task ReloadColumnsAsync()
        {
            string name = (txtTableName.Text ?? "").Trim();
            string schema = (txtSchema.Text ?? "").Trim();
            if (name.Length == 0)
            {
                schemaStatus.Foreground(Ui.ErrorColor).Text("Enter the table name first.");
                return;
            }

            var draft = table.DeepClone();
            bool sameTable = name == table.TableName && schema == table.TableSchema;
            draft.TableSchema = schema;
            draft.TableName = name;
            draft.FormattedTableName = schema.Length == 0 ? name : $"{schema}.{name}";
            draft.ColumnKeyName = sameTable ? txtKeyColumn.Text : null;
            await operation.RunAsync(token =>
            {
                SetBusy(true);
                schemaStatus.Foreground(Ui.DimColor).Text("Reading the columns from the source database…");
                return Task.Run(() =>
                {
                    using var db = DbCon.Create(sourceConnectionString, sourceProvider);
                    DbSchemaLoader.LoadTableInfoSchema(db, draft, token);
                    return draft;
                }, token);
            }, loaded =>
            {
                if (sameTable)
                {
                    var excluded = table.Columns.Where(c => !c.Checked).Select(c => c.Name).ToHashSet();
                    foreach (var column in loaded.Columns)
                        column.Checked = column.IsKey || !excluded.Contains(column.Name);
                }
                loaded.CopyTo(table);
                txtKeyColumn.Text(table.ColumnKeyName ?? "");
                RefreshColumns();
                schemaStatus.Foreground(Ui.SuccessColor).Text($"Loaded {table.Columns.Count} columns from {table.FormattedTableName}.");
            }, error => schemaStatus.Foreground(Ui.ErrorColor).Text("Could not read the columns: " + error.Message),
                () => SetBusy(false));
        }

        #endregion

        #region Save

        private async Task SaveAsync()
        {
            if ((txtTableName.Text ?? "").Trim() != table.TableName ||
                (txtSchema.Text ?? "").Trim() != (table.TableSchema ?? "") || !table.IsSchemaLoaded)
            {
                Dialogs.Show("Reload columns for this table before saving.");
                return;
            }

            var mode = (TableInfo.SyncMode)Math.Max(cmbSyncMode.SelectedIndex, 0);
            table.ColumnKeyName = (txtKeyColumn.Text ?? "").Trim();
            table.ColumnOrderByName = (txtOrderByColumn.Text ?? "").Trim();

            if (mode != TableInfo.SyncMode.AllAtOnce)
            {
                if (!int.TryParse(txtBatchSize.Text, out int batchSize) || batchSize <= 0)
                {
                    Dialogs.Show("Batch size must be a positive whole number.");
                    txtBatchSize.Focus();
                    return;
                }
                table.SyncRangeSize = batchSize;

                if (table.ColumnKeyName.Length == 0)
                {
                    Dialogs.Show("Key column is required for batched sync modes.");
                    txtKeyColumn.Focus();
                    return;
                }
            }

            if (mode == TableInfo.SyncMode.ByLimitOffset && table.ColumnOrderByName.Length == 0)
            {
                Dialogs.Show("Order by column is required for the limit/offset mode.");
                txtOrderByColumn.Focus();
                return;
            }

            if (!execution.Validate(out string executionError))
            {
                Dialogs.Show(executionError);
                return;
            }

            var keys = ReplicationColumnTypes.GetEffectiveKeys(table).Append(table.ColumnKeyName).ToArray();
            await operation.RunAsync(token =>
            {
                SetBusy(true);
                ReplicationColumnTypes.SelectedColumns(table);
                ReplicationColumnTypes.ValidateKeys(table, keys);
                return Task.Run(() =>
                {
                    if (sourceProvider == DbTypeEnum.Postgres)
                    {
                        using var db = DbCon.Create(sourceConnectionString, sourceProvider);
                        ReplicationColumnTypes.ValidateKeys(db, table, keys, token);
                    }
                    return mode;
                }, token);
            }, Confirm, error => Dialogs.ShowError(error.Message), () => SetBusy(false));
        }

        private void Confirm(TableInfo.SyncMode mode)
        {
            table.SynchronizationMode = mode;
            table.EnableIdentitySync = chkIdentitySync.IsChecked == true;
            execution.ApplyTo(table);

            table.CopyTo(target);
            Confirmed = true;
            Close();
        }

        #endregion
    }
}
