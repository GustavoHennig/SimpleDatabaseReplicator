using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using SimpleDatabaseReplicator.DB;
using SimpleDatabaseReplicator.Util;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Previews the differences between the source and destination table and optionally
    /// applies them to the destination database.
    /// </summary>
    public class DataPreview : Window
    {
        private const string MonoFont = "Consolas";

        // Column widths in DIPs. Unlike the Star widths used before, fixed widths let the
        // grid resize one column on its own; it scrolls sideways when they do not fit.
        private const double OperationColumnWidth = 90;
        private const double OperationColumnMinWidth = 70;
        private const double DataColumnWidth = 140;
        private const double DataColumnMinWidth = 60;
        private const double SelectionColumnWidth = 36;

        private ReplicationTaskInfo replicationTaskInfo;
        // Headers of the columns currently registered in the grid.
        private List<string> gridColumnNames = new();

        private readonly Replicator replicator;
        private ReplicationPreviewResult previewResult;
        private readonly MessageHandler messageHandler;

        private CancellationTokenSource cancellationTokenSource;

        // Background schema fetches for the key column editor; cancelled when the user
        // picks another table.
        private CancellationTokenSource schemaLoadCts;
        private readonly SemaphoreSlim schemaLoadGate = new(1, 1);
        private bool isBusy;

        private readonly SearchableComboBox cmbTables = new();
        private readonly SearchableComboBox cmbFilterFields = new();
        private readonly TextBox txtFilterMin = new();
        private readonly TextBox txtFilterMax = new();
        private readonly Button btnRunComparison = new();
        private readonly Button btnApplyChangesToDB = new();
        private readonly Button btnAbort = new();
        private readonly Button btnCreateJob = new();
        private readonly CheckBox chkMirror = new();
        private ConnectionPairPicker picker;
        private readonly Button loadTables = new();
        private readonly bool standalone;
        private readonly Label lblStatusBar = new();
        private readonly Label lblSelection = new();
        private readonly Label emptyHint = new();
        private readonly Color normalTextColor = Ui.Palette.WindowText;
        private GridView grid;
        // The rows currently shown by the grid; the checkbox selection lives on them and
        // survives sorting because the grid sorts these same objects.
        private List<PreviewRow> previewRows = new();

        public DataPreview(StoredConnection source = null, StoredConnection target = null,
            Func<ReplicationTaskInfo, Window, bool> createJob = null, bool standalone = false,
            Action pairSaved = null)
        {
            this.standalone = standalone;
            messageHandler = new MessageHandler(marshal => MarshalToUi(marshal), LogStatus, LogError);
            replicator = new Replicator(messageHandler);

            btnRunComparison.Content(Ui.WithIcon(Icons.Eye, "Compare"));
            btnRunComparison.OnClick(() => _ = RunComparison_Click());

            btnApplyChangesToDB.Content(Ui.WithIcon(Icons.Transfer, "Apply all to destination"));
            btnApplyChangesToDB.OnClick(() => _ = ApplyChangesToDB_Click());
            btnApplyChangesToDB.Disable();
            btnCreateJob.Content(Ui.WithIcon(Icons.Add, "Create job from comparison"));
            btnCreateJob.IsVisible = createJob != null;
            btnCreateJob.Disable();
            btnCreateJob.OnClick(() =>
            {
                var table = GetSelectedTableInfo();
                if (previewResult == null || table == null)
                    return;
                var draft = replicationTaskInfo.DeepClone();
                draft.JobName = $"Replicate {table.FormattedTableName}";
                draft.SourceTables = new List<TableInfo> { table.DeepClone() };
                draft.Errors.Clear();
                draft.StatusLog.Clear();
                draft.LastReplicationTime = Settings.Default.MinDateTime;
                if (createJob?.Invoke(draft, this) == true)
                    Close();
            });

            btnAbort.Content(Ui.WithIcon(Icons.Stop, "Abort"));
            btnAbort.OnClick(BtnAbort_Click);
            btnAbort.Disable();

            grid = new GridView();
            this.OnPreviewKeyDown(Window_PreviewKeyDown);

            cmbTables.Width(220);
            cmbTables.Placeholder("Select a table…");
            cmbTables.OnSelectionChanged(_ => CmbTables_SelectedIndexChanged());
            cmbFilterFields.Width(160);
            txtFilterMin.Width(90);
            txtFilterMin.Placeholder("min");
            txtFilterMax.Width(90);
            txtFilterMax.Placeholder("max");
            chkMirror.Content("Mirror (delete rows missing in source)");
            chkMirror.OnCheckStateChanged(_ => MirrorChanged());

            emptyHint.Text("Select a table and click Compare to list the rows that differ between source and destination.");
            emptyHint.TextWrapping(TextWrapping.Wrap);

            var layout = new DockPanel().LastChildFill();
            if (standalone)
                layout.Children(BuildConnectionPicker(source, target, pairSaved).DockTop());
            layout.Children(BuildToolbar().DockTop(),
                BuildStatusBar().DockBottom(),
                new Grid().Children(grid, emptyHint.CenterHorizontal().CenterVertical().IsHitTestVisible(false)));
            this.Title(standalone ? "Data compare" : "Data preview")
                .Resizable(1000, 680, 720, 460)
                .Content(layout);

            // Placeholder so the grid renders before the first preview.
            RebindPreviewRows();

            // Connections can already be chosen (e.g. opened from a saved pair): load their tables.
            if (standalone && picker?.IsValidPair == true)
                _ = LoadTablesAsync();
        }

        private Element BuildToolbar()
        {
            var fields = new StackPanel();
            fields.Horizontal();
            fields.Spacing(6);
            fields.Children(
                Field("Table", cmbTables),
                Field("Key column", cmbFilterFields),
                Field("Key range", new StackPanel().Horizontal().Spacing(6).Children(txtFilterMin, txtFilterMax)),
                chkMirror.CenterVertical());

            var actions = new StackPanel();
            actions.Horizontal();
            actions.Spacing(6);
            actions.Children(btnRunComparison.Primary(), btnApplyChangesToDB, btnCreateJob, btnAbort);

            var selection = new StackPanel();
            selection.Horizontal();
            selection.Spacing(8);
            selection.Children(
                Ui.Caption("Check:"),
                Ui.Link("All", () => SetSelection(true)),
                Ui.Link("None", () => SetSelection(false)),
                Ui.Link("Inserts", () => SelectOnly("INSERT")),
                Ui.Link("Updates", () => SelectOnly("UPDATE")),
                Ui.Link("Deletes", () => SelectOnly("DELETE")),
                lblSelection.CenterVertical());

            var bar = new StackPanel();
            bar.Padding(8, 2, 8, 4);
            bar.Spacing(4);
            bar.Children(fields, actions, selection);
            return bar;
        }

        private Element BuildConnectionPicker(StoredConnection source, StoredConnection target, Action pairSaved)
        {
            picker = new ConnectionPairPicker(trailing: loadTables);
            picker.SetConnections(source, target);
            picker.SwapRaisesSelectionChanged = false;
            picker.SelectionChanged += OnConnectionsChanged;
            picker.Swapped += SwapPickerConnections;
            picker.PairSaved += pairSaved;

            loadTables.Content(Ui.WithIcon(Icons.Refresh, "Reload tables"));
            loadTables.OnClick(() => _ = LoadTablesAsync());
            loadTables.IsEnabled(picker.IsValidPair);

            return new StackPanel().Vertical().Spacing(4).Padding(8, 0, 8, 0).Children(picker);
        }

        /// <summary>
        /// Keeps the table list in sync with the chosen connections: as soon as source and
        /// target form a valid pair, their matching tables are loaded automatically.
        /// </summary>
        private void OnConnectionsChanged()
        {
            SetData(null);
            loadTables.IsEnabled(picker?.IsValidPair == true);
            if (!isBusy && picker?.IsValidPair == true)
                _ = LoadTablesAsync();
        }

        /// <summary>
        /// Reverses the comparison direction in place. The matching table list is symmetric,
        /// so it survives the swap and only the direction-dependent comparison result is
        /// discarded; the user can rerun Compare without reloading tables.
        /// </summary>
        private void SwapPickerConnections()
        {
            var info = replicationTaskInfo;
            if (info != null)
            {
                (info.SourceConnectionId, info.DestinationConnectionId) =
                    (info.DestinationConnectionId, info.SourceConnectionId);
                (info.ConnectionStringSource, info.ConnectionStringDestination) =
                    (info.ConnectionStringDestination, info.ConnectionStringSource);
                (info.DbProviderSource, info.DbProviderDestination) =
                    (info.DbProviderDestination, info.DbProviderSource);
            }

            if (info == null)
                return;

            previewResult = null;
            ClearPreviewRows();
            btnCreateJob.Disable();
            emptyHint.Text("Select a table and click Compare to list the rows that differ between source and destination.");
            emptyHint.IsVisible = true;
            lblStatusBar.Text("Connections swapped; the table and key are kept. Compare again for the new direction.");
        }

        private async Task LoadTablesAsync()
        {
            if (picker.Source is not StoredConnection source ||
                picker.Target is not StoredConnection target || source.Id == target.Id)
            {
                Dialogs.Show("Select two different connections.");
                return;
            }

            SetData(null);
            cancellationTokenSource = new CancellationTokenSource();
            var cancellationToken = cancellationTokenSource.Token;
            SetBusy(true);
            lblStatusBar.Text("Reading tables…");
            try
            {
                var tables = await Task.Run(() =>
                {
                    using var sourceDb = DbCon.Create(source.ConnectionString, source.DbProvider);
                    using var targetDb = DbCon.Create(target.ConnectionString, target.DbProvider);
                    var targetTables = DbSchemaLoader.GetAllTables(targetDb, cancellationToken)
                        .Select(table => (table.TableSchema, table.TableName)).ToHashSet();
                    return DbSchemaLoader.GetAllTables(sourceDb, cancellationToken)
                        .Where(table => targetTables.Contains((table.TableSchema, table.TableName)))
                        .OrderBy(table => table.FormattedTableName).ToList();
                }, cancellationToken);
                foreach (var table in tables)
                    table.Checked = true;
                SetData(new ReplicationTaskInfo("Data comparison")
                {
                    SourceConnectionId = source.Id.ToString(),
                    DestinationConnectionId = target.Id.ToString(),
                    ConnectionStringSource = source.ConnectionString,
                    ConnectionStringDestination = target.ConnectionString,
                    DbProviderSource = source.DbProvider,
                    DbProviderDestination = target.DbProvider,
                    SourceTables = tables
                });
                lblStatusBar.Text(tables.Count == 0 ? "No matching tables found." : "Select a table to compare.");
            }
            catch (OperationCanceledException)
            {
                lblStatusBar.Text("Cancelled.");
            }
            catch (Exception ex)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    // A cancelled command surfaces as a provider error.
                    lblStatusBar.Text("Cancelled.");
                }
                else
                {
                    lblStatusBar.Text("Could not load tables.");
                    Dialogs.ShowError(ex.Message);
                }
            }
            finally
            {
                SetBusy(false);
                // The selection change fired while still busy, so fetch the first
                // table's schema now that the screen is idle again.
                _ = LoadSchemaInBackground(GetSelectedTableInfo());
            }
        }

        /// <summary>Stacks a small caption over a control.</summary>
        private static Element Field(string caption, UIElement control)
        {
            var stack = new StackPanel();
            stack.Vertical();
            stack.Spacing(2);
            stack.Children(Ui.Caption(caption), control);
            return stack;
        }

        private Element BuildStatusBar()
        {
            lblStatusBar.Text("Ready");

            return new StackPanel()
                .Vertical()
                .Children(
                    Ui.Divider(),
                    new DockPanel()
                        .Padding(8, 2, 8, 2)
                        .Children(lblStatusBar));
        }

        /// <summary>Checks or unchecks every listed difference.</summary>
        private void SetSelection(bool check)
        {
            if (isBusy)
                return;
            foreach (var row in previewRows)
                row.Checked = check;
            RefreshSelection();
        }

        /// <summary>Selects only the rows of one operation ("INSERT" or "UPDATE").</summary>
        private void SelectOnly(string operation)
        {
            if (isBusy)
                return;
            foreach (var row in previewRows)
                row.Checked = string.Equals(row.Operation, operation, StringComparison.Ordinal);
            RefreshSelection();
        }

        /// <summary>Re-renders the grid so the checkboxes show programmatic selection changes.</summary>
        private void RefreshSelection()
        {
            var selectedRows = grid.SelectedItems.OfType<PreviewRow>().ToHashSet();
            (grid.ItemsSource as IItemsView)?.Invalidate();
            RestoreSelection(selectedRows);
            UpdateSelectionSummary();
        }

        /// <summary>
        /// Invalidate resets the view, so put the selected rows back; a second Space press
        /// must still act on the same selection.
        /// </summary>
        private void RestoreSelection(HashSet<PreviewRow> rows)
        {
            if (rows.Count == 0 || grid.ItemsSource is not IMultiSelectableItemsView multi)
                return;

            var view = (IItemsView)multi;
            for (int i = 0; i < view.Count; i++)
            {
                if (view.GetItem(i) is PreviewRow row && rows.Contains(row))
                    multi.SetSelected(i, true);
            }
        }

        /// <summary>
        /// Space checks every selected row, or unchecks them when all are already checked.
        /// </summary>
        private void Window_PreviewKeyDown(KeyEventArgs e)
        {
            if (e.Key != Key.Space || isBusy)
                return;

            // A checkbox has focus: let it handle Space itself.
            bool gridHasFocus = grid.IsFocused ||
                (grid.IsFocusWithin && FocusManager?.FocusedElement is not CheckBox);
            if (!gridHasFocus)
                return;

            var selected = grid.SelectedItems.OfType<PreviewRow>().ToList();
            if (selected.Count == 0)
                return;

            bool check = selected.Any(row => !row.Checked);
            foreach (var row in selected)
                row.Checked = check;

            RefreshSelection();
            e.Handled = true;
        }

        private void UpdateSelectionSummary()
        {
            int selected = previewRows.Count(row => row.Checked);
            int inserts = previewRows.Count(row => row.Checked && row.Operation == "INSERT");
            int deletes = previewRows.Count(row => row.Checked && row.Operation == "DELETE");
            int updates = selected - inserts - deletes;
            lblSelection.Text(previewRows.Count == 0
                ? ""
                : $"{selected} of {previewRows.Count} checked " +
                  $"({inserts} insert(s), {updates} update(s), {deletes} delete(s))");

            // One button, two scopes: checked rows win; with none checked it applies everything.
            btnApplyChangesToDB.Content(Ui.WithIcon(Icons.Transfer,
                selected > 0 ? "Apply checked to destination" : "Apply all to destination"));
            btnApplyChangesToDB.IsEnabled(!isBusy && previewRows.Count > 0);
        }

        /// <summary>
        /// Rebuilds the grid source with selectors: that is what enables multi-row selection
        /// (Ctrl/Shift+click and Shift+arrow ranges) alongside the checkboxes.
        /// </summary>
        private void RebindPreviewRows()
        {
            grid.ItemsSource = ItemsView.Create(
                previewRows,
                row => row.Operation,
                row => row.Source.KeyValue);
            grid.SelectionMode = ItemsSelectionMode.Extended;
        }

        private void SetPreviewRows(List<PreviewRow> rows)
        {
            previewRows = rows;
            RebindPreviewRows();
            UpdateSelectionSummary();
        }

        private void ClearPreviewRows()
        {
            SetPreviewRows(new List<PreviewRow>());
            btnApplyChangesToDB.Disable();
        }

        private static void MarshalToUi(Action action)
        {
            if (Application.IsRunning)
            {
                Application.Current.Dispatcher?.BeginInvoke(action);
            }
            else
            {
                action();
            }
        }

        internal void SetData(ReplicationTaskInfo replicationTaskInfo)
        {
            this.replicationTaskInfo = replicationTaskInfo;

            var tableNames = replicationTaskInfo?.SourceTables
                .Where(t => t.Checked)
                .Select(t => t.FormattedTableName)
                .ToList() ?? new List<string>();
            cmbTables.Items(tableNames);

            if (tableNames.Count > 0)
                cmbTables.SelectedIndex = 0;
            CmbTables_SelectedIndexChanged();
        }

        private string DestinationName
        {
            get
            {
                var id = replicationTaskInfo?.DestinationConnectionId;
                var connection = Util.Settings.Default.Connections
                    .FirstOrDefault(c => string.Equals(c.Id.ToString(), id, StringComparison.OrdinalIgnoreCase));
                return connection?.Name ?? "the destination database";
            }
        }

        private void SetBusy(bool busy)
        {
            isBusy = busy;
            btnRunComparison.IsEnabled(!busy);
            btnAbort.IsEnabled(busy);
            btnApplyChangesToDB.IsEnabled(!busy && previewResult?.ModifiedRows?.Count > 0);
            cmbTables.IsEnabled(!busy);
            chkMirror.IsEnabled(!busy);
            picker?.SetEnabled(!busy);
            loadTables.IsEnabled(!busy && picker?.IsValidPair == true);
            btnCreateJob.IsEnabled(!busy && previewResult != null);
        }

        private async Task RunComparison_Click()
        {
            var selectedTable = GetSelectedTableInfo();
            if (selectedTable == null)
            {
                Dialogs.ShowInfo("Select a table first", "Table selection");
                return;
            }
            previewResult = null;
            ClearPreviewRows();
            emptyHint.IsVisible = false;

            cancellationTokenSource = new CancellationTokenSource();
            var cancellationToken = cancellationTokenSource.Token;

            // The selected table is the one compared in this preview.
            selectedTable.Checked = true;

            bool hasMin = long.TryParse(txtFilterMin.Text, out long min);
            bool hasMax = long.TryParse(txtFilterMax.Text, out long max);
            var syncParameters = new SyncParameters
            {
                CurMaxId = hasMax ? max : 0,
                CurMinId = hasMin ? min : -1,
                // An explicit range may be negative or exceed int; only the flag tells it apart.
                HasKeyRange = hasMin && hasMax,
                KeyField = Convert.ToString(cmbFilterFields.SelectedItem)
            };

            try
            {
                SetBusy(true);
                if (standalone && !selectedTable.IsSchemaLoaded)
                {
                    await EnsureSchemaLoadedAsync(selectedTable, cancellationToken);
                    BindKeyFields(selectedTable);
                }
                if (standalone && selectedTable.Keys.Count == 0 && string.IsNullOrWhiteSpace(selectedTable.ColumnKeyName))
                {
                    Dialogs.ShowWarning("The table needs a primary key to match rows.");
                    return;
                }
                var previewTable = ApplySelectedKey(selectedTable);
                bool mirror = chkMirror.IsChecked == true;
                lblStatusBar.Text($"Comparing {previewTable.FormattedTableName}…");
                previewResult = await Task.Run(() => replicator.Preview(replicationTaskInfo, previewTable, syncParameters, cancellationToken, mirror));

                if (previewResult != null)
                    DisplayPreviewResults(previewTable);
                else
                    lblStatusBar.Text("Comparison failed.");
            }
            catch (OperationCanceledException)
            {
                lblStatusBar.Text("Comparison cancelled.");
            }
            catch (Exception ex)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    // A cancelled command surfaces as a provider error.
                    lblStatusBar.Text("Comparison cancelled.");
                }
                else
                {
                    Dialogs.ShowError(ex.Message);
                    lblStatusBar.Text("Comparison failed.");
                }
            }
            finally
            {
                SetBusy(false);
            }
        }

        public TableInfo GetSelectedTableInfo()
        {
            string selectedTableName = Convert.ToString(cmbTables.SelectedItem);

            return replicationTaskInfo?.SourceTables?.FirstOrDefault(t =>
                t.FormattedTableName == selectedTableName);
        }

        private void DisplayPreviewResults(TableInfo tableInfo)
        {
            List<TableRow> modifiedRows = previewResult?.ModifiedRows;

            if (modifiedRows == null || modifiedRows.Count == 0)
            {
                ClearPreviewRows();
                emptyHint.IsVisible = true;
                emptyHint.Text($"No differences found between source and destination for {tableInfo.FormattedTableName}.");
                lblStatusBar.Text("No differences found.");
                return;
            }

            // Build the dynamic column list: Operation + key column(s) + all data columns.
            var columnNames = new List<string> { "Operation" };

            if (tableInfo.Keys.Count > 0)
            {
                foreach (string key in tableInfo.Keys)
                {
                    if (!columnNames.Contains(key))
                    {
                        columnNames.Add(key);
                    }
                }
            }
            else if (!string.IsNullOrEmpty(tableInfo.ColumnKeyName))
            {
                if (!columnNames.Contains(tableInfo.ColumnKeyName))
                {
                    columnNames.Add(tableInfo.ColumnKeyName);
                }
            }

            if (modifiedRows.Count > 0)
            {
                foreach (var cell in modifiedRows[0].GetValues())
                {
                    if (!columnNames.Contains(cell.Key))
                    {
                        columnNames.Add(cell.Key);
                    }
                }
            }

            // One PreviewRow per difference, holding the text and the raw source value of
            // every grid column.
            var rows = new List<PreviewRow>();
            foreach (TableRow row in modifiedRows)
            {
                var texts = new string[columnNames.Count];
                var values = new object[columnNames.Count];
                var previewRow = new PreviewRow
                {
                    Source = row,
                    Operation = row.NotExistsInDestination ? "INSERT"
                        : row.NotExistsInSource ? "DELETE"
                        : "UPDATE",
                    Checked = true,
                    Texts = texts,
                    Values = values
                };
                texts[0] = previewRow.Operation;
                previewResult.TableDestination.Data.TryGetValue(row.KeyValue, out var targetRow);

                for (int c = 1; c < columnNames.Count; c++)
                {
                    var columnName = columnNames[c];
                    if (!row.Data.TryGetValue(columnName, out var cell))
                        continue;

                    values[c] = cell.Value;
                    var sourceValue = FormatPreviewValue(cell.Value);
                    texts[c] = cell.IsDifferent && targetRow != null && targetRow.Data.TryGetValue(columnName, out var targetCell)
                        ? $"{FormatPreviewValue(targetCell.Value)} → {sourceValue}"
                        : sourceValue;
                }
                rows.Add(previewRow);
            }

            // Keep the columns when the layout did not change (the same table compared
            // again): so do the widths the user adjusted and the active sort.
            if (!gridColumnNames.SequenceEqual(columnNames))
            {
                BuildGridColumns(columnNames);
                gridColumnNames = columnNames;
            }
            SetPreviewRows(rows);
            emptyHint.IsVisible = false;

            int inserts = modifiedRows.Count(r => r.NotExistsInDestination);
            int deletes = modifiedRows.Count(r => r.NotExistsInSource);
            int updates = modifiedRows.Count - inserts - deletes;
            lblStatusBar.Text(
                $"{modifiedRows.Count} differences: {inserts} insert(s), {updates} update(s), {deletes} delete(s). " +
                "Changed values show target → source. Click a column header to sort.");
        }

        private void BuildGridColumns(List<string> columnNames)
        {
            // A table that fits keeps filling the grid, as it did with Star widths. The two
            // pixels left out absorb the rounding of the border at fractional scaling.
            double available = Math.Floor(
                grid.Bounds.Width - 2 * grid.BorderThickness - grid.Padding.HorizontalThickness - 2)
                - OperationColumnWidth - SelectionColumnWidth;
            double dataColumnWidth = available > 0 && !double.IsInfinity(available)
                ? Math.Max(DataColumnWidth, available / Math.Max(1, columnNames.Count - 1))
                : DataColumnWidth;

            var columns = new List<GridViewColumn<PreviewRow>>();

            // Selection checkbox first: applying acts only on the checked rows.
            columns.Add(new GridViewColumn<PreviewRow>()
                .Header("")
                .Width(SelectionColumnWidth)
                .Template(
                    (ctx) => new CheckBox(),
                    (CheckBox cb, PreviewRow row, int _, TemplateContext _) =>
                    {
                        cb.IsChecked(row.Checked);
                        Action<bool?> handler = v =>
                        {
                            row.Checked = v == true;
                            UpdateSelectionSummary();
                        };
                        cb.Tag = handler;
                        cb.OnCheckStateChanged(handler);
                    },
                    (CheckBox cb, PreviewRow row, int _, TemplateContext _) =>
                    {
                        if (cb.Tag is Action<bool?> handler)
                        {
                            cb.CheckedChanged -= handler;
                            cb.Tag = null;
                        }
                    }));

            for (int c = 0; c < columnNames.Count; c++)
            {
                int columnIndex = c;
                bool isOperation = c == 0;
                string columnName = columnNames[c];
                var column = new GridViewColumn<PreviewRow>()
                    .Header(columnName)
                    .PixelWidth(
                        isOperation ? OperationColumnWidth : dataColumnWidth,
                        isOperation ? OperationColumnMinWidth : DataColumnMinWidth);

                // The operation sorts as text; the other columns by the stored value, so
                // numbers and dates keep their order and NULL comes first.
                if (isOperation)
                {
                    column.SortBy(row => row.Operation);
                }
                else
                {
                    column.SortBy(row => row.Values[columnIndex], DbValueComparer.Instance);
                }

                column.Template(
                    (ctx) => new TextBlock { FontFamily = MonoFont },
                    (TextBlock block, PreviewRow row, int _, TemplateContext _) =>
                    {
                        block.Text(row.Texts[columnIndex]);
                        if (isOperation)
                        {
                            block.Foreground(row.Operation == "INSERT" ? Ui.SuccessColor
                                : row.Operation == "DELETE" ? Ui.ErrorColor
                                : Ui.AccentColor);
                        }
                        else if (row.Source.Data.TryGetValue(columnName, out var cell) && cell.IsDifferent)
                        {
                            block.Foreground(Ui.ErrorColor);
                        }
                        else
                        {
                            block.Foreground(normalTextColor);
                        }
                    });
                columns.Add(column);
            }

            // Columns() appends; SetColumns replaces the previous comparison's set.
            grid.SetColumns(columns);
        }

        private void LogStatus(string text)
        {
            MarshalToUi(() => lblStatusBar.Text = text);
        }

        private static string FormatPreviewValue(object value)
        {
            if (value == null || value is DBNull)
                return "NULL";
            if (value is string text)
                return text;
            if (value is byte[] bytes)
                return Convert.ToHexString(bytes);
            if (value is IEnumerable values)
            {
                var formatted = new List<string>();
                foreach (var item in values)
                    formatted.Add(FormatPreviewValue(item));
                return "{" + string.Join(", ", formatted) + "}";
            }

            return Convert.ToString(value);
        }

        private void LogError(string message)
        {
            MarshalToUi(() => Dialogs.ShowError(message));
        }

        private void CmbTables_SelectedIndexChanged()
        {
            previewResult = null;
            btnCreateJob.Disable();
            ClearPreviewRows();
            emptyHint.Text("Select a table and click Compare to list the rows that differ between source and destination.");
            emptyHint.IsVisible = true;
            var tableInfo = GetSelectedTableInfo();
            BindKeyFields(tableInfo);
            _ = LoadSchemaInBackground(tableInfo);
        }

        /// <summary>
        /// Discards the current comparison when mirror changes, so DELETE rows produced by
        /// one setting can never be applied after the user turned it off.
        /// </summary>
        private void MirrorChanged()
        {
            if (previewResult == null)
                return;

            previewResult = null;
            btnCreateJob.Disable();
            ClearPreviewRows();
            emptyHint.Text("Mirror changed. Click Compare again to refresh the differences.");
            emptyHint.IsVisible = true;
            lblStatusBar.Text("Mirror changed; compare again.");
        }

        private void BindKeyFields(TableInfo table)
        {
            var items = table?.Columns.Select(column => column.Name).ToList() ?? new List<string>();
            cmbFilterFields.Items(items);
            cmbFilterFields.SelectedIndex = items.IndexOf(table?.ColumnKeyName);
        }

        /// <summary>
        /// Fetches the table schema in the background right after it is selected, so the
        /// key column editor is populated without waiting for the user to click Compare.
        /// </summary>
        private async Task LoadSchemaInBackground(TableInfo table)
        {
            if (table == null || table.IsSchemaLoaded || replicationTaskInfo == null || isBusy)
                return;

            schemaLoadCts?.Cancel();
            schemaLoadCts = new CancellationTokenSource();
            var cancellationToken = schemaLoadCts.Token;

            try
            {
                lblStatusBar.Text($"Loading schema of {table.FormattedTableName}…");
                await EnsureSchemaLoadedAsync(table, cancellationToken);
                // Ignore the result if the user picked another table or started an
                // operation meanwhile (the operation rebinds and reports on its own).
                if (isBusy || GetSelectedTableInfo() != table)
                    return;
                BindKeyFields(table);
                lblStatusBar.Text("Ready");
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                if (!cancellationToken.IsCancellationRequested)
                {
                    lblStatusBar.Text("Could not load the table schema.");
                    Dialogs.ShowError(ex.Message);
                }
            }
        }

        /// <summary>Loads the table schema once, serializing concurrent callers.</summary>
        private async Task EnsureSchemaLoadedAsync(TableInfo table, CancellationToken cancellationToken)
        {
            if (table == null || table.IsSchemaLoaded || replicationTaskInfo == null)
                return;

            await schemaLoadGate.WaitAsync(cancellationToken);
            try
            {
                if (table.IsSchemaLoaded)
                    return;
                await Task.Run(() =>
                {
                    using var db = DbCon.Create(replicationTaskInfo.ConnectionStringSource, replicationTaskInfo.DbProviderSource);
                    DbSchemaLoader.LoadTableInfoSchema(db, table, cancellationToken);
                }, cancellationToken);
            }
            finally
            {
                schemaLoadGate.Release();
            }
        }

        /// <summary>
        /// Swaps the effective key of the compared table to the column picked in the
        /// "Key column" editor. Works on a clone that replaces the list entry, so a job's
        /// own key definition stays untouched when this screen is embedded.
        /// </summary>
        private TableInfo ApplySelectedKey(TableInfo table)
        {
            var selectedKey = Convert.ToString(cmbFilterFields.SelectedItem);
            if (string.IsNullOrWhiteSpace(selectedKey))
                return table;

            bool isSameKey =
                (table.Keys.Count == 1 && string.Equals(table.Keys[0], selectedKey, StringComparison.OrdinalIgnoreCase)) ||
                (table.Keys.Count == 0 && string.Equals(table.ColumnKeyName, selectedKey, StringComparison.OrdinalIgnoreCase));
            if (isSameKey)
                return table;

            var keyed = table.DeepClone();
            keyed.Keys = new List<string> { selectedKey };
            keyed.ColumnKeyName = selectedKey;
            int index = replicationTaskInfo.SourceTables.IndexOf(table);
            if (index >= 0)
                replicationTaskInfo.SourceTables[index] = keyed;
            return keyed;
        }

        /// <summary>
        /// Applies the checked rows when there are any; otherwise applies every difference.
        /// </summary>
        private async Task ApplyChangesToDB_Click()
        {
            var rows = previewResult?.ModifiedRows;
            if (rows == null || rows.Count == 0)
                return;

            var checkedRows = previewRows.Where(row => row.Checked).ToList();
            if (checkedRows.Count > 0)
                await ApplyCheckedChangesAsync(checkedRows);
            else
                await ApplyAllChangesAsync(rows);
        }

        private async Task ApplyAllChangesAsync(List<TableRow> rows)
        {
            int inserts = rows.Count(r => r.NotExistsInDestination);
            int deletes = rows.Count(r => r.NotExistsInSource);
            int updates = rows.Count - inserts - deletes;
            if (!Dialogs.Confirm(
                    $"Apply {rows.Count} change(s) to '{DestinationName}'?\n\n" +
                    $"{inserts} insert(s), {updates} update(s), {deletes} delete(s). " +
                    "This writes to the destination database.",
                    "Apply changes"))
                return;

            if (!await ExecuteSyncAsync(rows))
                return;

            // The preview is consumed: force a fresh comparison before applying again.
            previewResult = null;
            ClearPreviewRows();
            emptyHint.IsVisible = true;
            emptyHint.Text("Changes applied. Click Compare again to verify the remaining differences.");
            lblStatusBar.Text = $"Applied {rows.Count} change(s) to '{DestinationName}'.";
        }

        /// <summary>Applies only the rows checked in the grid, keeping the rest of the preview.</summary>
        private async Task ApplyCheckedChangesAsync(List<PreviewRow> checkedRows)
        {
            var rows = checkedRows.Select(row => row.Source).ToList();
            int inserts = rows.Count(r => r.NotExistsInDestination);
            int deletes = rows.Count(r => r.NotExistsInSource);
            int updates = rows.Count - inserts - deletes;
            if (!Dialogs.Confirm(
                    $"Apply {rows.Count} checked change(s) to '{DestinationName}'?\n\n" +
                    $"{inserts} insert(s), {updates} update(s), {deletes} delete(s). " +
                    "This writes to the destination database.",
                    "Apply checked changes"))
                return;

            if (!await ExecuteSyncAsync(rows))
                return;

            // Drop only what was applied; the remaining differences stay available.
            var appliedSources = rows.ToHashSet(ReferenceEqualityComparer.Instance);
            previewResult.ModifiedRows = previewResult.ModifiedRows
                .Where(row => !appliedSources.Contains(row))
                .ToList();
            var appliedRows = checkedRows.ToHashSet();
            previewRows.RemoveAll(appliedRows.Contains);
            RebindPreviewRows();
            UpdateSelectionSummary();
            emptyHint.IsVisible = previewRows.Count == 0;
            if (previewRows.Count == 0)
                emptyHint.Text("Changes applied. Click Compare again to verify the remaining differences.");
            lblStatusBar.Text =
                $"Applied {rows.Count} checked change(s) to '{DestinationName}'. " +
                $"{previewRows.Count} difference(s) left.";
        }

        /// <summary>Writes the given rows to the destination; returns whether it completed.</summary>
        private async Task<bool> ExecuteSyncAsync(List<TableRow> rows)
        {
            cancellationTokenSource = new CancellationTokenSource();
            var cancellationToken = cancellationTokenSource.Token;

            try
            {
                SetBusy(true);
                btnAbort.Enable();
                lblStatusBar.Text("Applying the changes…");

                var destinationConnectionInfo = new DbConnectionInfo(
                    replicationTaskInfo.ConnectionStringDestination,
                    replicationTaskInfo.DbProviderDestination);

                using DbCon dbDest = DbCon.Create(destinationConnectionInfo);

                //Execute Synchronization
                DbSyncRunner dbSyncRunner = new DbSyncRunner(dbDest, messageHandler);
                dbSyncRunner.OnProgress = delegate (double v, double max)
                {
                };

                await Task.Run(() => dbSyncRunner.ExecuteSyncIntoTable(rows, previewResult.TableDestination, cancellationToken, null));
                return true;
            }
            catch (OperationCanceledException)
            {
                lblStatusBar.Text("Apply cancelled. Compare again to see the remaining differences.");
                return false;
            }
            catch (Exception ex)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    // A cancelled command surfaces as a provider error.
                    lblStatusBar.Text("Apply cancelled. Compare again to see the remaining differences.");
                }
                else
                {
                    lblStatusBar.Text("Ready");
                    Dialogs.ShowError($"An error occurred: {ex.Message}");
                }
                return false;
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void BtnAbort_Click()
        {
            if (cancellationTokenSource == null)
                return;

            // Feedback so the user knows the request was received; the operation ends
            // as soon as the running database call notices the cancellation.
            lblStatusBar.Text("Cancelling…");
            cancellationTokenSource.Cancel();
        }

        /// <summary>
        /// One difference shown by the grid. It carries its own source row and texts because
        /// the grid sorts its own view: the index handed to a cell template is the sorted
        /// position, not the position in the comparison result.
        /// </summary>
        private sealed class PreviewRow
        {
            public TableRow Source;
            public string Operation;
            // Whether the row is checked for "Apply selected".
            public bool Checked;
            public string[] Texts;
            // Raw source value of each grid column, the sort key of the column.
            public object[] Values;
        }

        /// <summary>
        /// Orders raw database values for the grid sort: NULL first, then values of one type
        /// by their own order, and whatever cannot be compared directly by its formatted text.
        /// </summary>
        private sealed class DbValueComparer : IComparer<object>
        {
            public static readonly DbValueComparer Instance = new();

            public int Compare(object x, object y)
            {
                bool xIsNull = IsNull(x);
                bool yIsNull = IsNull(y);
                if (xIsNull || yIsNull)
                {
                    return xIsNull == yIsNull ? 0 : xIsNull ? -1 : 1;
                }

                if (x is string xText && y is string yText)
                {
                    return Math.Sign(string.Compare(xText, yText, StringComparison.CurrentCultureIgnoreCase));
                }

                if (x.GetType() == y.GetType() && x is IComparable comparable)
                {
                    return Math.Sign(comparable.CompareTo(y));
                }

                // SQLite keeps integers and reals in the same column.
                if (IsNumber(x) && IsNumber(y))
                {
                    return Convert.ToDouble(x).CompareTo(Convert.ToDouble(y));
                }

                return Math.Sign(string.Compare(
                    FormatPreviewValue(x), FormatPreviewValue(y), StringComparison.CurrentCultureIgnoreCase));
            }

            private static bool IsNull(object value)
            {
                return value == null || value is DBNull;
            }

            private static bool IsNumber(object value)
            {
                var typeCode = Type.GetTypeCode(value.GetType());
                return typeCode >= TypeCode.SByte && typeCode <= TypeCode.Decimal;
            }
        }
    }
}
