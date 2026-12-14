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
using SimpleDatabaseReplicator.Util;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Edits a replication task: connections, table mapping, advanced options and the
    /// errors of the last run. The window edits the task it is given; the caller decides
    /// whether to keep it (<see cref="Confirmed"/>) or discard it.
    /// </summary>
    public class ReplicationTaskEdit : Window
    {
        private const string MonoFont = "Consolas";

        /// <summary>Whether the window was closed with Save.</summary>
        public bool Confirmed { get; private set; }

        /// <summary>Row view used by the tables grid: the source table plus its mapping text.</summary>
        private sealed class TableRow
        {
            public TableInfo Source;
            public string DestinationText = "";
        }

        private readonly ReplicationTaskInfo task;
        private readonly WindowOperation operation;
        private readonly Button saveButton;
        private readonly TabControl tabs;
        private readonly List<DataPreview> tableComparisons = new();
        private readonly List<TableRow> tableRows = new();
        private List<TableRow> visibleRows = new();

        private readonly TextBox txtName = new();
        private readonly ComboBox cmbPair = new();
        private readonly ComboBox cmbSource = new();
        private readonly ComboBox cmbDestination = new();
        private bool isSyncingConnections;
        private readonly TextBox txtTableFilter = new();
        private readonly TextBox txtIgnoreField = new();
        private readonly MultiLineTextBox txtRowFilter = new();
        private readonly MultiLineTextBox txtPostUpdate = new();

        private readonly ListBox lstIgnoreFields = new();
        private readonly ListBox lstErrors = new();
        private readonly Label tablesCountLabel = new();
        private readonly Label tablesStatusLabel = new();

        private GridView tablesGrid;
        private Button btnEditTable;
        private Button btnCompareTable;
        private Button btnRemoveTable;
        private Button btnMoveUp;
        private Button btnMoveDown;
        private Button btnRemoveIgnore;
        private TabItem tablesTab;
        private TabItem errorsTab;
        private Label tablesTabHeader;
        private Label errorsTabHeader;

        public ReplicationTaskEdit(ReplicationTaskInfo taskToEdit)
        {
            task = taskToEdit;
            operation = new WindowOperation(this);
            Closed += () =>
            {
                foreach (var preview in tableComparisons.ToArray())
                    preview.Close();
            };
            tablesGrid = BuildTablesGrid();

            txtTableFilter.Placeholder("Filter tables…");
            txtTableFilter.OnTextChanged(_ => RefreshTables());
            txtIgnoreField.Placeholder("Column name");
            txtIgnoreField.OnTextChanged(_ => UpdateIgnoreButtons());
            lstIgnoreFields.OnSelectionChanged(_ => UpdateIgnoreButtons());

            foreach (var sqlBox in new[] { txtRowFilter, txtPostUpdate })
            {
                sqlBox.FontFamily(MonoFont);
                sqlBox.AcceptTab();
            }

            var cancelButton = Ui.DialogButton("Cancel", () => Close(), null);
            saveButton = Ui.DialogButton("Save", () => _ = SaveAsync(), Icons.Save).Primary();
            tabs = BuildTabs();

            this.Title(task.JobName)
                .Resizable(920, 660, 760, 540)
                .Content(
                    new DockPanel()
                        .LastChildFill()
                        .Children(
                            BuildNameRow().DockTop(),
                            Ui.DialogFooter(cancelButton, saveButton).DockBottom(),
                            tabs));

            Ui.UseDialogKeys(this, null);
            LoadData();
        }

        #region Layout

        private Element BuildNameRow()
        {
            return new Grid()
                .Columns("Auto,*")
                .Spacing(10)
                .Padding(16, 14, 16, 10)
                .Children(
                    new Label().Text("Task name").SemiBold().CenterVertical().GridPosition(0, 0),
                    txtName.StretchHorizontal().GridPosition(0, 1));
        }

        private TabControl BuildTabs()
        {
            tablesTab = Tab("Tables", BuildTablesTab());
            tablesTabHeader = (Label)tablesTab.Header;
            errorsTab = Tab("Last run errors", BuildErrorsTab());
            errorsTabHeader = (Label)errorsTab.Header;

            var tabs = new TabControl();
            tabs.TabItems(
                Tab("Connections", BuildConnectionsTab()),
                tablesTab,
                Tab("Advanced", BuildAdvancedTab()),
                errorsTab);
            return tabs;
        }

        /// <summary>Tab with a text header (the header element is what the control renders).</summary>
        private static TabItem Tab(string text, Element content)
        {
            return new TabItem { Header = new Label().Text(text), HeaderText = text, Content = content };
        }

        private static ComboBox ConnectionCombo()
        {
            var combo = new ComboBox();
            combo.StretchHorizontal();
            combo.Placeholder("Select a connection…");
            return combo;
        }

        private Element BuildConnectionsTab()
        {
            var manage = new Button();
            manage.Content(Ui.WithIcon(Icons.Plug, "Manage connections…"));
            manage.OnClick(ManageConnections);

            cmbPair.StretchHorizontal();
            cmbPair.Placeholder("Apply a saved pair (optional)…");
            cmbPair.OnSelectionChanged(_ => ApplySelectedPair());
            cmbSource.OnSelectionChanged(_ => SyncPairSelection());
            cmbDestination.OnSelectionChanged(_ => SyncPairSelection());

            var sourceCard = Ui.Card(
                new StackPanel()
                    .Vertical()
                    .Spacing(6)
                    .Children(
                        new Label().Text("Source").SemiBold(),
                        cmbSource,
                        Ui.Hint("Data is read from this database.")));

            var destinationCard = Ui.Card(
                new StackPanel()
                    .Vertical()
                    .Spacing(6)
                    .Children(
                        new Label().Text("Destination").SemiBold(),
                        cmbDestination,
                        Ui.Hint("Data is written to this database.")));

            var swap = Ui.SwapButton("Swap source and destination", SwapConnections);
            var direction = new StackPanel()
                .Vertical()
                .Spacing(6)
                .CenterVertical()
                .Children(
                    new Label().Text("→").FontSize(22).CenterHorizontal(),
                    swap.CenterHorizontal());

            var flow = new Grid()
                .Columns("*,Auto,*")
                .Spacing(16)
                .Children(
                    sourceCard.GridPosition(0, 0),
                    direction.GridPosition(0, 1),
                    destinationCard.GridPosition(0, 2));

            var body = new StackPanel()
                .Vertical()
                .Spacing(12)
                .Children(Ui.Field("Connection pair", cmbPair), flow);

            return new DockPanel()
                .Padding(16)
                .Spacing(12)
                .LastChildFill(false)
                .Children(
                    new DockPanel()
                        .Spacing(10)
                        .Children(manage.DockLeft(), Ui.Hint("Connections store the provider, server and credentials. Create them once and reuse them in every task.").CenterVertical())
                        .DockBottom(),
                    body.DockTop());
        }

        private Button SideButton(string text, IconTemplate icon, Action onClick)
        {
            var button = new Button { Width = 124 };
            button.Content(Ui.WithIcon(icon, text));
            button.OnClick(onClick);
            return button;
        }

        private Element BuildTablesTab()
        {
            var addButton = SideButton("Add…", Icons.Add, AddTable);
            btnEditTable = SideButton("Edit…", Icons.Edit, EditSelectedTable);
            btnCompareTable = SideButton("Compare…", Icons.Eye, CompareSelectedTable);
            btnRemoveTable = SideButton("Remove", Icons.Delete, RemoveSelectedTable);
            btnMoveUp = SideButton("Move up", Icons.ArrowUp, () => MoveSelectedTable(-1));
            btnMoveDown = SideButton("Move down", Icons.ArrowDown, () => MoveSelectedTable(1));

            var refreshButton = new Button();
            refreshButton.Content(Ui.WithIcon(Icons.Refresh, "Load from databases"));
            refreshButton.OnClick(() => _ = LoadTablesAsync());

            var sideBar = new StackPanel()
                .Vertical()
                .Spacing(8)
                    .Children(addButton, btnEditTable, btnCompareTable, btnRemoveTable,
                    new Separator(),
                    btnMoveUp, btnMoveDown);

            var toolbar = new Grid()
                .Columns("*,Auto")
                .Spacing(8)
                .Children(
                    txtTableFilter.StretchHorizontal().CenterVertical().GridPosition(0, 0),
                    refreshButton.GridPosition(0, 1));

            return new DockPanel()
                .Padding(16)
                .Spacing(10)
                .Children(
                    toolbar.DockTop(),
                    Ui.SectionHeader("Tables", tablesCountLabel).DockTop(),
                    tablesStatusLabel.Height(22).DockBottom(),
                    new Grid()
                        .Columns("*,Auto")
                        .Spacing(12)
                        .Children(tablesGrid.GridPosition(0, 0), sideBar.CenterVertical().GridPosition(0, 1)));
        }

        private Element BuildAdvancedTab()
        {
            var addButton = Ui.DialogButton("Add", AddIgnoreField, Icons.Add);
            btnRemoveIgnore = Ui.DialogButton("Remove", RemoveIgnoreField, Icons.Delete);

            var ignoreRow = new Grid()
                .Columns("*,Auto,Auto")
                .Spacing(8)
                .Children(
                    txtIgnoreField.StretchHorizontal().CenterVertical().GridPosition(0, 0),
                    addButton.GridPosition(0, 1),
                    btnRemoveIgnore.GridPosition(0, 2));

            var ignoreSection = new StackPanel()
                .Vertical()
                .Spacing(8)
                .Children(
                    Ui.Hint("Column names kept with the task for reference only: the current replication engine does not skip them when comparing rows."),
                    ignoreRow,
                    lstIgnoreFields.StretchHorizontal().Height(120));

            var rowFilterSection = new StackPanel()
                .Vertical()
                .Spacing(6)
                .Children(
                    new Label().Text("Row filter").SemiBold(),
                    Ui.Hint("SQL condition for source rows, e.g. updated_at > '2024-01-01'. Mirror and bidirectional comparisons filter both sides."),
                    txtRowFilter.StretchHorizontal().Height(84));

            var postUpdateSection = new StackPanel()
                .Vertical()
                .Spacing(6)
                .Children(
                    new Label().Text("Post-update SQL").SemiBold(),
                    Ui.Hint("Kept with the task for reference only: the current replication engine does not execute it."),
                    txtPostUpdate.StretchHorizontal().Height(84));

            var content = new StackPanel()
                .Vertical()
                .Spacing(16)
                .Padding(16)
                .Children(
                    Ui.SectionHeader("Ignored columns"),
                    ignoreSection,
                    Ui.SectionHeader("SQL"),
                    rowFilterSection,
                    postUpdateSection);

            return new ScrollViewer()
                .VerticalScroll(ScrollMode.Auto)
                .Content(content);
        }

        private Element BuildErrorsTab()
        {
            var clearButton = new Button();
            clearButton.Content(Ui.WithIcon(Icons.Broom, "Clear errors"));
            clearButton.OnClick(ClearErrors);

            return new DockPanel()
                .Padding(16)
                .Spacing(10)
                .Children(
                    Ui.SectionHeader("Errors recorded by the last run", clearButton).DockTop(),
                    lstErrors);
        }

        private GridView BuildTablesGrid()
        {
            var checkColumn = new GridViewColumn<TableRow>()
                .Header("")
                .Width(36)
                .Template(
                    (ctx) => new CheckBox(),
                    (CheckBox cb, TableRow row, int idx, TemplateContext tctx) =>
                    {
                        cb.IsChecked(row.Source.Checked);
                        Action<bool?> handler = v => row.Source.Checked = v == true;
                        cb.Tag = handler;
                        cb.OnCheckStateChanged(handler);
                    },
                    (CheckBox cb, TableRow row, int idx, TemplateContext tctx) =>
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
                new GridViewColumn<TableRow>()
                    .Header("Source table")
                    .StarWidth(2)
                    .Text(r => r.Source.FormattedTableName ?? r.Source.TableName ?? ""),
                new GridViewColumn<TableRow>()
                    .Header("Destination table")
                    .StarWidth(2)
                    .Text(r => DestinationTextFor(r)),
                new GridViewColumn<TableRow>()
                    .Header("Data compare")
                    .Width(100)
                    .Text(r => r.Source.DataCompareSaved ? "Saved" : ""),
                new GridViewColumn<TableRow>()
                    .Header("Mode")
                    .Width(130)
                    .Text(r => ModeText(r.Source.SynchronizationMode)),
                new GridViewColumn<TableRow>()
                    .Header("Key column")
                    .StarWidth(1)
                    .Text(r => r.Source.ColumnKeyName ?? ""));

            grid.SelectionChanged += _ => UpdateTableButtons();
            grid.ItemDoubleClicked += _ => EditSelectedTable();

            return grid;
        }

        private static string DestinationTextFor(TableRow row)
        {
            return string.IsNullOrEmpty(row.DestinationText) ? "(same as source)" : row.DestinationText;
        }

        private static string ModeText(TableInfo.SyncMode mode)
        {
            switch (mode)
            {
                case TableInfo.SyncMode.ByIdRange: return "By key range";
                case TableInfo.SyncMode.ByLimitOffset: return "By limit/offset";
                default: return "All at once";
            }
        }

        #endregion

        #region Data

        private void LoadData()
        {
            txtName.Text(task.JobName ?? "");
            txtRowFilter.Text(task.RetrieveDataCondition ?? "");
            txtPostUpdate.Text(task.PostUpdateSQL ?? "");

            tableRows.Clear();
            foreach (var table in task.SourceTables ?? new List<TableInfo>())
                tableRows.Add(new TableRow { Source = table });
            RefreshTables();

            ShowIgnoreFields(task.IgnoreFields?.ToList() ?? new List<string>());
            RefreshErrors();

            isSyncingConnections = true;
            try
            {
                ReloadConnections();
                Ui.SelectConnection(cmbSource, task.SourceConnectionId);
                Ui.SelectConnection(cmbDestination, task.DestinationConnectionId);
                Ui.SyncConnectionPairSelection(cmbPair,
                    cmbSource.SelectedItem as StoredConnection,
                    cmbDestination.SelectedItem as StoredConnection);
            }
            finally
            {
                isSyncingConnections = false;
            }
            UpdateIgnoreButtons();
        }

        private void RefreshErrors()
        {
            var errors = task.Errors?.ToList() ?? new List<string>();
            lstErrors.ItemsSource = ItemsView.Create(errors);
            errorsTabHeader.Text(errors.Count == 0 ? "Last run errors" : $"Last run errors ({errors.Count})");
        }

        private void ReloadConnections()
        {
            var list = Settings.Default.Connections.OrderBy(c => c.Name).ToList();
            cmbSource.ItemsSource = ItemsView.Create(list, ConnectionPair.FormatConnectionLabel);
            cmbDestination.ItemsSource = ItemsView.Create(list, ConnectionPair.FormatConnectionLabel);
            Ui.BindConnectionPairs(cmbPair);
            cmbPair.IsEnabled(Settings.Default.ConnectionPairs.Count > 0);
        }

        private void ApplySelectedPair()
        {
            if (isSyncingConnections || cmbPair.SelectedItem is not ConnectionPair pair)
                return;

            isSyncingConnections = true;
            try
            {
                Ui.SelectConnection(cmbSource, pair.SourceConnectionId);
                Ui.SelectConnection(cmbDestination, pair.TargetConnectionId);
            }
            finally
            {
                isSyncingConnections = false;
            }
        }

        private void SyncPairSelection()
        {
            if (isSyncingConnections)
                return;

            isSyncingConnections = true;
            try
            {
                Ui.SyncConnectionPairSelection(cmbPair,
                    cmbSource.SelectedItem as StoredConnection,
                    cmbDestination.SelectedItem as StoredConnection);
            }
            finally
            {
                isSyncingConnections = false;
            }
        }

        private void SwapConnections()
        {
            isSyncingConnections = true;
            try
            {
                Ui.SwapSelections(cmbSource, cmbDestination);
                Ui.SyncConnectionPairSelection(cmbPair,
                    cmbSource.SelectedItem as StoredConnection,
                    cmbDestination.SelectedItem as StoredConnection);
            }
            finally
            {
                isSyncingConnections = false;
            }
        }

        private void ManageConnections()
        {
            var sourceId = (cmbSource.SelectedItem as StoredConnection)?.Id;
            var destinationId = (cmbDestination.SelectedItem as StoredConnection)?.Id;

            new ConnectionsManager().ShowDialog(this);

            isSyncingConnections = true;
            try
            {
                ReloadConnections();
                Ui.SelectConnection(cmbSource, sourceId);
                Ui.SelectConnection(cmbDestination, destinationId);
                Ui.SyncConnectionPairSelection(cmbPair,
                    cmbSource.SelectedItem as StoredConnection,
                    cmbDestination.SelectedItem as StoredConnection);
            }
            finally
            {
                isSyncingConnections = false;
            }
        }

        #endregion

        #region Tables

        private void RefreshTables()
        {
            var filter = (txtTableFilter.Text ?? "").Trim();

            visibleRows = string.IsNullOrEmpty(filter)
                ? tableRows.ToList()
                : tableRows.Where(r => TableText(r).Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();

            tablesGrid.ItemsSource = ItemsView.Create(visibleRows, r => TableText(r), r => tableRows.IndexOf(r));

            int selectedCount = tableRows.Count(r => r.Source.Checked);
            string count = $"{visibleRows.Count} of {tableRows.Count} table{(tableRows.Count == 1 ? "" : "s")}, {selectedCount} marked to replicate";
            tablesCountLabel.Text(count);
            tablesTabHeader.Text(tableRows.Count == 0 ? "Tables" : $"Tables ({tableRows.Count})");
            UpdateTableButtons();
        }

        private static string TableText(TableRow row)
        {
            return (row.Source.FormattedTableName ?? "") + " " + (row.Source.TableName ?? "") + " " + row.DestinationText;
        }

        private TableRow SelectedTableRow => tablesGrid.SelectedItem as TableRow;

        private void UpdateTableButtons()
        {
            int index = tableRows.IndexOf(SelectedTableRow);
            bool hasSelection = index >= 0;
            btnEditTable.IsEnabled(hasSelection);
            btnCompareTable.IsEnabled(hasSelection);
            btnRemoveTable.IsEnabled(hasSelection);
            btnMoveUp.IsEnabled(hasSelection && index > 0);
            btnMoveDown.IsEnabled(hasSelection && index < tableRows.Count - 1);
        }

        private void AddTable()
        {
            var table = new TableInfo();
            if (!EditTable(table))
                return;

            int index = tableRows.IndexOf(SelectedTableRow);
            if (index < 0)
                tableRows.Add(new TableRow { Source = table });
            else
                tableRows.Insert(index, new TableRow { Source = table });
            RefreshTables();
        }

        private void EditSelectedTable()
        {
            var row = SelectedTableRow;
            if (row != null && EditTable(row.Source))
                RefreshTables();
        }

        /// <summary>Opens the table editor; true when the user saved the table.</summary>
        private bool EditTable(TableInfo table)
        {
            var source = cmbSource.SelectedItem as StoredConnection;
            if (source == null)
            {
                Dialogs.Show("Select the source connection before editing tables.");
                return false;
            }

            var destination = cmbDestination.SelectedItem as StoredConnection;
            var editor = new ReplicationTableEdit(table, source.ConnectionString, source.DbProvider,
                destination == null ? null : BaseDbType.CreateInstance(destination.DbProvider));
            editor.ShowDialog(this);
            return editor.Confirmed;
        }

        /// <summary>
        /// Opens the data compare of the selected table, filled with the settings saved in
        /// this task. The window works on a copy and only its Save writes back, into these
        /// very table objects: Cancel here still discards everything.
        /// </summary>
        private void CompareSelectedTable()
        {
            var row = SelectedTableRow;
            var source = cmbSource.SelectedItem as StoredConnection;
            var destination = cmbDestination.SelectedItem as StoredConnection;
            if (row == null || source == null || destination == null)
            {
                Dialogs.Show("Select the source and destination connections and a table first.");
                return;
            }

            if (string.IsNullOrWhiteSpace(row.Source.FormattedTableName))
            {
                Dialogs.Show("Give the table a name before comparing it.");
                return;
            }

            var view = new ReplicationTaskInfo(task.JobName)
            {
                SourceConnectionId = source.Id.ToString(),
                DestinationConnectionId = destination.Id.ToString(),
                ConnectionStringSource = source.ConnectionString,
                ConnectionStringDestination = destination.ConnectionString,
                DbProviderSource = source.DbProvider,
                DbProviderDestination = destination.DbProvider,
                RetrieveDataCondition = txtRowFilter.Text,
                SourceTables = tableRows.Select(r => r.Source).ToList()
            };

            var preview = new DataPreview
            {
                CanSaveDraftTable = table =>
                    !operation.IsRunning && tableRows.Any(r => ReferenceEquals(r.Source, table)) &&
                    ReferenceEquals(cmbSource.SelectedItem, source) &&
                    ReferenceEquals(cmbDestination.SelectedItem, destination),
                DraftTableSaved = RefreshTables
            };
            tableComparisons.Add(preview);
            preview.Closed += () => tableComparisons.Remove(preview);
            preview.SetJob(view, persistOnSave: false, row.Source.FormattedTableName);
            preview.Show(this);
        }

        private void RemoveSelectedTable()
        {
            var row = SelectedTableRow;
            if (row == null)
                return;

            tableRows.Remove(row);
            RefreshTables();
        }

        private void MoveSelectedTable(int offset)
        {
            int index = tableRows.IndexOf(SelectedTableRow);
            int target = index + offset;
            if (index < 0 || target < 0 || target >= tableRows.Count)
                return;

            var row = tableRows[index];
            tableRows.RemoveAt(index);
            tableRows.Insert(target, row);
            RefreshTables();
            tablesGrid.SelectedItem = row;
        }

        private async Task LoadTablesAsync()
        {
            var source = cmbSource.SelectedItem as StoredConnection;
            var destination = cmbDestination.SelectedItem as StoredConnection;
            if (source == null || destination == null)
            {
                Dialogs.Show("Select the source and destination connections first.");
                return;
            }

            await operation.RunAsync(token =>
            {
                SetBusy(true);
                tablesStatusLabel.Text($"Reading the tables of '{source.Name}' and '{destination.Name}'…");
                return Task.Run(() =>
                {
                    using var left = DbCon.Create(source.ConnectionString, source.DbProvider);
                    using var right = DbCon.Create(destination.ConnectionString, destination.DbProvider);
                    return (Source: DbSchemaLoader.GetAllTables(left, token),
                        Destination: DbSchemaLoader.GetAllTables(right, token));
                }, token);
            }, result =>
            {
                MergeTables(result.Source, result.Destination);
                tablesStatusLabel.Text($"Loaded {result.Source.Count} table{(result.Source.Count == 1 ? "" : "s")} from '{source.Name}'.");
                RefreshTables();
            }, ShowLoadError, () => SetBusy(false));
        }

        private void SetBusy(bool busy)
        {
            tabs.IsEnabled(!busy);
            txtName.IsEnabled(!busy);
            saveButton.IsEnabled(!busy);
        }

        private void ShowLoadError(Exception error)
        {
            tablesStatusLabel.Text("");
            Dialogs.ShowError(error.Message);
        }

        /// <summary>
        /// Adds the source tables that are not listed yet and records which of them also
        /// exist on the destination. Tables already in the list keep their settings.
        /// </summary>
        private void MergeTables(List<TableInfo> sourceTables, List<TableInfo> destinationTables)
        {
            var destinationNames = new HashSet<string>(
                destinationTables.Select(t => t.FormattedTableName),
                StringComparer.Ordinal);

            foreach (var row in tableRows)
                row.DestinationText = "";

            foreach (var table in sourceTables)
            {
                if (string.IsNullOrEmpty(table.FormattedTableName))
                    continue;

                var row = tableRows.FirstOrDefault(r =>
                    string.Equals(r.Source.FormattedTableName, table.FormattedTableName, StringComparison.Ordinal));
                if (row == null)
                {
                    row = new TableRow { Source = table };
                    tableRows.Add(row);
                }

                if (destinationNames.Contains(row.Source.FormattedTableName))
                    row.DestinationText = row.Source.FormattedTableName;
            }
        }

        #endregion

        #region Ignored columns

        private List<string> IgnoreFields
        {
            get
            {
                var fields = new List<string>();
                var view = lstIgnoreFields.ItemsSource;
                if (view != null)
                {
                    for (int i = 0; i < view.Count; i++)
                        fields.Add(view.GetText(i));
                }
                return fields;
            }
        }

        private void ShowIgnoreFields(List<string> fields)
        {
            lstIgnoreFields.ItemsSource = ItemsView.Create(fields, f => f, f => f);
        }

        private void UpdateIgnoreButtons()
        {
            btnRemoveIgnore.IsEnabled(lstIgnoreFields.SelectedItem != null);
        }

        private void AddIgnoreField()
        {
            var field = (txtIgnoreField.Text ?? "").Trim();
            if (field.Length == 0)
                return;

            var fields = IgnoreFields;
            if (!fields.Any(f => string.Equals(f, field, StringComparison.OrdinalIgnoreCase)))
                fields.Add(field);
            ShowIgnoreFields(fields);
            txtIgnoreField.Text("");
            txtIgnoreField.Focus();
        }

        private void RemoveIgnoreField()
        {
            var selected = lstIgnoreFields.SelectedItem as string;
            if (selected == null)
                return;

            ShowIgnoreFields(IgnoreFields.Where(f => f != selected).ToList());
            UpdateIgnoreButtons();
        }

        #endregion

        #region Save

        private void ClearErrors()
        {
            task.Errors.Clear();
            RefreshErrors();
        }

        /// <summary>
        /// Validates the form, reads the column definitions of the replicated tables from the
        /// source database (the engine builds its statements from them) and closes the window.
        /// </summary>
        private async Task SaveAsync()
        {
            string name = (txtName.Text ?? "").Trim();
            if (name.Length == 0)
            {
                Dialogs.Show("Give the task a name.");
                txtName.Focus();
                return;
            }

            var source = cmbSource.SelectedItem as StoredConnection;
            var destination = cmbDestination.SelectedItem as StoredConnection;
            if (source == null || destination == null)
            {
                Dialogs.Show("Select the source and destination connections.");
                return;
            }

            task.JobName = name;
            task.SourceConnectionId = source.Id.ToString();
            task.ConnectionStringSource = source.ConnectionString;
            task.DbProviderSource = source.DbProvider;
            task.DestinationConnectionId = destination.Id.ToString();
            task.ConnectionStringDestination = destination.ConnectionString;
            task.DbProviderDestination = destination.DbProvider;

            task.SourceTables = tableRows.Select(r => r.Source).ToList();
            task.IgnoreFields = IgnoreFields;
            task.RetrieveDataCondition = txtRowFilter.Text;
            task.PostUpdateSQL = txtPostUpdate.Text;

            var selected = task.SourceTables.Where(table => table.Checked).ToList();
            var pending = selected.Where(table => !table.IsSchemaLoaded).ToList();
            await operation.RunAsync(token =>
            {
                SetBusy(true);
                if (pending.Count > 0)
                    tablesStatusLabel.Text($"Reading the columns of {pending.Count} table(s)…");

                return Task.Run(() =>
                {
                    if (pending.Count > 0)
                    {
                        using var db = DbCon.Create(task.ConnectionStringSource, task.DbProviderSource);
                        DbSchemaLoader.LoadTableInfoSchema(db, pending, token);
                    }
                    foreach (var table in selected)
                    {
                        token.ThrowIfCancellationRequested();
                        ReplicationColumnTypes.SelectedColumns(table);
                        ReplicationColumnTypes.ValidateKeys(table, ReplicationColumnTypes.GetEffectiveKeys(table)
                            .Append(table.ColumnKeyName).Append(table.CompareKeyColumn));
                    }
                    return true;
                }, token);
            }, _ =>
            {
                Confirmed = true;
                Close();
            }, ShowLoadError, () => SetBusy(false));
        }

        #endregion
    }
}
