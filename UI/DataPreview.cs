using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using Aprillz.MewUI.Text;
using SimpleDatabaseReplicator.DB;
using SimpleDatabaseReplicator.SQL.Databases;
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
        private const double DirectionColumnWidth = 32;

        private ReplicationTaskInfo replicationTaskInfo;
        // Headers of the columns currently registered in the grid.
        private List<string> gridColumnNames = new();

        private readonly Replicator replicator;
        // Where the last apply spent its time, shown with the apply result.
        private string lastApplyTiming = "";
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
        private readonly Button btnOptions = new();
        private readonly ComboBox cmbComparisonMode = new();
        private readonly Command dirToTargetCommand = new("compare.dir.toTarget", "Set direction → target");
        private readonly Command dirToSourceCommand = new("compare.dir.toSource", "Set direction ← source");
        private bool syncingOptions;
        private ConnectionPairPicker picker;
        private readonly Button loadTables = new();
        private readonly bool standalone;
        private readonly Label lblStatusBar = new();
        private readonly Command openCommand = new("compare.open", "Open…");
        private readonly Command saveCommand = new("compare.save", "Save");

        // Where Save writes the definition of the selected table: the job the window was
        // opened from (saved, or the draft of the job editor), else the saved pair of the
        // connections. The window itself only ever edits its own copy of the job.
        private ReplicationTaskInfo boundJob;
        private bool persistJobOnSave;
        private Func<ConnectionPair> savedPair;
        private ReplicationTaskEdit newJobEditor;
        internal Func<TableInfo, bool> CanSaveDraftTable { get; set; }
        internal Action DraftTableSaved { get; set; }
        private string pendingTableName;
        // Key columns offered by the toolbar; empty until the table structure is known.
        private List<string> keyFieldNames = new();
        private readonly Label lblSelection = new();
        private readonly Label emptyHint = new();
        private readonly Color normalTextColor = Ui.Palette.WindowText;
        private GridView grid;
        // The rows currently shown by the grid; the checkbox selection lives on them and
        // survives sorting because the grid sorts these same objects.
        private List<PreviewRow> previewRows = new();

        /// <summary>Runs once a job was created from this comparison and kept.</summary>
        public Action JobCreated { get; set; }

        /// <summary>
        /// Creates a data compare window. Without connections it stays empty until
        /// <see cref="SetJob"/> gives it a job. With them (<paramref name="standalone"/>)
        /// it lists the tables both connections share, prefilling each table with the
        /// definition saved for <paramref name="pair"/>.
        /// </summary>
        public DataPreview(StoredConnection source = null, StoredConnection target = null,
            bool standalone = false, ConnectionPair pair = null, string tableName = null)
        {
            this.standalone = standalone;
            pendingTableName = tableName;
            if (pair != null)
            {
                // Resolved on every save: the pair may be edited or replaced meanwhile.
                savedPair = () => DataCompareStore.FindPair(pair.SourceConnectionId, pair.TargetConnectionId);
            }
            messageHandler = new MessageHandler(marshal => MarshalToUi(marshal), LogStatus, LogError);
            replicator = new Replicator(messageHandler);

            btnRunComparison.Content(Ui.WithIcon(Icons.Eye, "Compare"));
            btnRunComparison.OnClick(() => _ = RunComparison_Click());

            btnApplyChangesToDB.Content(Ui.WithIcon(Icons.Transfer, "Apply all to destination"));
            btnApplyChangesToDB.OnClick(() => _ = ApplyChangesToDB_Click());
            btnApplyChangesToDB.Disable();
            btnCreateJob.Content(Ui.WithIcon(Icons.Add, "Create job from comparison"));
            btnCreateJob.IsVisible = DataCompareHost.CreateJob != null;
            btnCreateJob.Disable();
            Closed += () => newJobEditor?.Close();
            btnCreateJob.OnClick(() =>
            {
                if (newJobEditor != null)
                {
                    newJobEditor.Activate();
                    return;
                }

                var table = GetSelectedTableInfo();
                if (previewResult == null || table == null)
                    return;
                var draft = replicationTaskInfo.DeepClone();
                draft.JobName = $"Replicate {table.FormattedTableName}";
                draft.SourceTables = new List<TableInfo> { table.DeepClone() };
                draft.SourceTables[0].DataCompareSaved = true;
                draft.Errors.Clear();
                draft.StatusLog.Clear();
                draft.LastReplicationTime = Settings.Default.MinDateTime;
                var editor = DataCompareHost.CreateJob?.Invoke(draft, this);
                if (editor == null)
                    return;

                newJobEditor = editor;
                editor.Closed += () =>
                {
                    newJobEditor = null;
                    if (editor.Confirmed)
                    {
                        JobCreated?.Invoke();
                        Close();
                    }
                };
            });

            btnAbort.Content(Ui.WithIcon(Icons.Stop, "Abort"));
            btnAbort.OnClick(BtnAbort_Click);
            btnAbort.Disable();

            grid = new GridView();
            this.OnPreviewKeyDown(Window_PreviewKeyDown);

            this.Commands.Register(dirToTargetCommand, () => SetDirectionForSelection(RowDirection.ToTarget));
            this.Commands.Register(dirToSourceCommand, () => SetDirectionForSelection(RowDirection.ToSource));
            var rowMenu = new ContextMenu()
                .Item(dirToTargetCommand)
                .Item(dirToSourceCommand);
            grid.PrepareContainer<PreviewRow>((container, row, index, context) => container.ContextMenu = rowMenu);

            cmbTables.Width(220);
            cmbTables.Placeholder("Select a table…");
            cmbTables.OnSelectionChanged(_ => CmbTables_SelectedIndexChanged());
            cmbFilterFields.Width(160);
            txtFilterMin.Width(90);
            txtFilterMin.Placeholder("min");
            txtFilterMax.Width(90);
            txtFilterMax.Placeholder("max");
            cmbComparisonMode.Width(130);
            cmbComparisonMode.ItemsSource = ItemsView.Create(DataCompareStore.ComparisonModeNames.ToList());
            cmbComparisonMode.SelectedIndex = 0;
            cmbComparisonMode.ToolTip(
                "Update: only differing rows, source → target. " +
                "Mirror: also deletes rows missing in the source. " +
                "Bidirectional: also copies missing rows and lets the winner rule go both ways.");
            cmbComparisonMode.OnSelectionChanged(_ => ComparisonModeChanged());
            btnOptions.Content(Ui.WithIcon(Icons.Settings, "Options…"));
            btnOptions.ToolTip("Winner field, transaction and batch/row SQL hooks");
            btnOptions.OnClick(OpenOptions);

            emptyHint.Text("Select a table and click Compare to list the rows that differ between source and destination.");
            emptyHint.TextWrapping(TextWrapping.Wrap);

            var layout = new DockPanel().LastChildFill();
            layout.Children(BuildMenu().DockTop());
            if (standalone)
            {
                layout.Children(BuildConnectionPicker(source, target).DockTop());
                // The picker knows the pair that matches the connections right now.
                savedPair = () => picker?.SelectedPair;
            }
            layout.Children(BuildToolbar().DockTop(),
                BuildStatusBar().DockBottom(),
                new Grid().Children(grid, emptyHint.CenterHorizontal().CenterVertical().IsHitTestVisible(false)));
            this.Title(standalone ? "Data compare" : "Data preview")
                .Resizable(1000, 680, 720, 460)
                .Content(layout);

            this.Commands.Register(openCommand, OpenSavedDefinition, () => !isBusy);
            this.Commands.Register(saveCommand, SaveDefinition, () => !isBusy);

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
                Field("Mode", cmbComparisonMode));

            var actions = new StackPanel();
            actions.Horizontal();
            actions.Spacing(6);
            actions.Children(btnRunComparison.Primary(), btnApplyChangesToDB, btnCreateJob, btnAbort, btnOptions);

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
                Ui.Caption("Direction:"),
                Ui.Link("→ target", () => SetDirectionForSelection(RowDirection.ToTarget)),
                Ui.Link("← source", () => SetDirectionForSelection(RowDirection.ToSource)),
                lblSelection.CenterVertical());

            var bar = new StackPanel();
            bar.Padding(0, 0, 0, 2);
            bar.Spacing(4);
            bar.Children(fields, actions, selection);
            return bar;
        }

        /// <summary>File menu: opening a saved definition and saving the current one.</summary>
        private Element BuildMenu()
        {
            var fileMenu = new Menu()
                .Item(openCommand)
                .Separator()
                .Item(saveCommand);

            return new MenuBar()
                .Item("File", fileMenu)
                .Padding(0)
                .Margin(0);
        }

        /// <summary>
        /// Shows the tables of a job. Save copies the definition of the selected table back
        /// into <paramref name="job"/>. <paramref name="persistOnSave"/> also writes the
        /// settings file, for a job that is already saved; a draft is kept by its editor.
        /// </summary>
        public void SetJob(ReplicationTaskInfo job, bool persistOnSave, string tableName = null)
        {
            boundJob = job;
            persistJobOnSave = persistOnSave;
            pendingTableName = tableName;
            if (job != null)
                this.Title($"Data compare - {job.JobName}");
            SetData(job);
        }

        private Element BuildConnectionPicker(StoredConnection source, StoredConnection target)
        {
            picker = new ConnectionPairPicker(trailing: loadTables);
            picker.SetConnections(source, target);
            picker.SwapRaisesSelectionChanged = false;
            picker.SelectionChanged += OnConnectionsChanged;
            picker.Swapped += SwapPickerConnections;
            picker.PairSaved += OnPairSaved;

            loadTables.Content(Ui.WithIcon(Icons.Refresh, "Reload tables"));
            loadTables.OnClick(() => _ = LoadTablesAsync());
            loadTables.IsEnabled(picker.IsValidPair);

            return new StackPanel().Vertical().Spacing(4).Padding(0).Children(picker);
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

                // A saved pair brings its own definitions: they prefill the listed tables.
                DataCompareStore.ApplyPairDefaults(picker.SelectedPair, tables);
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
                        .Padding(0, 0, 0, 2)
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

        private List<PreviewRow> SelectedPreviewRows() =>
            grid.SelectedItems.OfType<PreviewRow>().ToList();

        /// <summary>Sets the command direction of every selected row (tools "target"/"source").</summary>
        private void SetDirectionForSelection(RowDirection direction)
        {
            if (isBusy)
                return;

            var selected = SelectedPreviewRows();
            if (selected.Count == 0)
            {
                lblStatusBar.Text("Select one or more rows first (click, Ctrl+click or Shift+click).");
                return;
            }

            foreach (var row in selected)
            {
                row.Source.Direction = direction;
                // Operation is a snapshot of the command, so refresh it with the direction.
                row.Operation = EffectiveOperation(row.Source);
                RefreshRowTexts(row);
            }

            RefreshSelection();
            lblStatusBar.Text($"Direction set to {DirectionGlyph(direction)} for {selected.Count} row(s).");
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
            int checkedRows = previewRows.Count(row => row.Checked);
            // With nothing checked, Apply all uses every row: show that set's directions.
            var basis = (checkedRows > 0 ? previewRows.Where(row => row.Checked) : previewRows).ToList();
            int toTarget = basis.Count(row => row.Source.Direction == RowDirection.ToTarget);
            int toSource = basis.Count(row => row.Source.Direction == RowDirection.ToSource);
            int conflicts = basis.Count(row => row.Source.Direction == RowDirection.Conflict);
            lblSelection.Text(previewRows.Count == 0
                ? ""
                : $"{checkedRows} of {previewRows.Count} checked · → {toTarget} ← {toSource}" +
                  (conflicts > 0 ? $" · ? {conflicts}" : ""));

            // One button, two scopes: checked rows win; with none checked it applies everything.
            btnApplyChangesToDB.Content(Ui.WithIcon(Icons.Transfer,
                checkedRows > 0 ? "Apply checked" : "Apply all"));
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

        /// <summary>
        /// Lists the tables of a job. The window always works on its own copy: nothing
        /// reaches the original except through <see cref="SaveDefinition"/>.
        /// </summary>
        internal void SetData(ReplicationTaskInfo replicationTaskInfo)
        {
            this.replicationTaskInfo = replicationTaskInfo?.DeepClone();

            // Every table is offered, also the ones not marked to replicate: comparing
            // never marks a table, and a table may be compared before being enabled.
            var tableNames = this.replicationTaskInfo?.SourceTables
                .Select(t => t.FormattedTableName)
                .ToList() ?? new List<string>();
            cmbTables.Items(tableNames);

            cmbTables.SelectedIndex = InitialTableIndex(tableNames);
            CmbTables_SelectedIndexChanged();
        }

        /// <summary>The table asked for by the caller, else the first one.</summary>
        private int InitialTableIndex(List<string> tableNames)
        {
            int index = pendingTableName == null ? -1 : tableNames.IndexOf(pendingTableName);
            pendingTableName = null;
            return index >= 0 ? index : tableNames.Count > 0 ? 0 : -1;
        }

        /// <summary>
        /// Saving the definition of the selected table: the toolbar choices plus the
        /// options, into the job the window came from or into the saved pair of the
        /// connections.
        /// </summary>
        private void SaveDefinition()
        {
            if (isBusy)
                return;

            var working = GetSelectedTableInfo();
            if (working == null)
            {
                Dialogs.ShowInfo("Select a table first.", "Save");
                return;
            }

            bool hasMin = long.TryParse(txtFilterMin.Text, out long min);
            bool hasMax = long.TryParse(txtFilterMax.Text, out long max);

            working.ComparisonMode = (TableComparisonMode)Math.Max(0, cmbComparisonMode.SelectedIndex);

            // Until the table structure is known the list is empty: keep what was saved.
            string chosenKey = Convert.ToString(cmbFilterFields.SelectedItem);
            try
            {
                var keys = string.IsNullOrWhiteSpace(chosenKey)
                    ? ReplicationColumnTypes.GetEffectiveKeys(working).Append(keyFieldNames.Count == 0 ? working.CompareKeyColumn : null)
                    : new[] { chosenKey };
                ReplicationColumnTypes.ValidateKeys(working, keys);
            }
            catch (UnsupportedReplicationKeyException ex)
            {
                Dialogs.ShowError(ex.Message);
                return;
            }

            if (!string.IsNullOrWhiteSpace(chosenKey))
                working.CompareKeyColumn = chosenKey;
            else if (keyFieldNames.Count > 0)
                working.CompareKeyColumn = null;

            working.CompareKeyMin = hasMin ? min : (long?)null;
            working.CompareKeyMax = hasMax ? max : (long?)null;

            if (boundJob != null)
            {
                SaveToJob(working);
            }
            else if (savedPair?.Invoke() is ConnectionPair pair)
            {
                DataCompareStore.SaveToPair(pair, working);
                lblStatusBar.Text($"Saved as the default of the connection pair '{pair.FormatDisplayLabel()}'.");
            }
            else
            {
                Dialogs.Show(standalone
                    ? "This comparison has nowhere to be saved.\n\nSave the connection pair first (\"Save as pair…\"), or use \"Create job from comparison\"."
                    : "This comparison has nowhere to be saved.\n\nOpen it from a job or a saved connection pair, or use \"Create job from comparison\".");
            }
        }

        /// <summary>Copies the definition into the table of the job this window came from.</summary>
        private void SaveToJob(TableInfo working)
        {
            // The main window replaces a job object when its editor saves: follow the saved
            // job by its id, so the definition never lands in a discarded copy. A draft is
            // not in the settings yet and is addressed directly.
            if (persistJobOnSave)
            {
                var savedJob = Settings.Default.ReplicationTasks.FirstOrDefault(t => t.Uid == boundJob.Uid);
                if (savedJob == null || DataCompareHost.IsEditingJob?.Invoke(boundJob.Uid) == true)
                {
                    Dialogs.ShowWarning("The job was removed or is open for editing. Save the comparison from the job editor if it is open.", "Save");
                    return;
                }
                boundJob = savedJob;
            }

            if (boundJob.IsRunning)
            {
                Dialogs.ShowWarning(
                    "Stop the job before saving: its replication run shares the execution settings of the table.",
                    "Save");
                return;
            }

            var target = DataCompareStore.FindTable(boundJob, working.FormattedTableName);
            if (CanSaveDraftTable != null && (target == null || !CanSaveDraftTable(target)))
            {
                Dialogs.ShowWarning("The table or its connections changed. Reopen Data Compare from the job editor to save its settings.", "Save");
                return;
            }

            if (target == null)
            {
                target = working.CloneShell();
                boundJob.SourceTables ??= new List<TableInfo>();
                boundJob.SourceTables.Add(target);
            }

            working.CopyCompareSettingsTo(target);
            target.DataCompareSaved = true;

            if (persistJobOnSave)
            {
                Settings.Save();
                lblStatusBar.Text(
                    $"Saved the data compare definition of {working.FormattedTableName} in the job '{boundJob.JobName}'.");
            }
            else
            {
                DraftTableSaved?.Invoke();
                lblStatusBar.Text("Saved into the job being edited. Save the job to keep it.");
            }
        }

        /// <summary>File &gt; Open: lists every saved definition and opens the chosen one in a new window.</summary>
        private void OpenSavedDefinition()
        {
            if (isBusy)
                return;

            var dialog = new DataCompareOpenDialog();
            dialog.ShowDialog(this);
            if (dialog.Opened != null)
                DataCompareHost.OpenSaved?.Invoke(dialog.Opened);
        }

        /// <summary>The pair was saved: the home page lists pairs, and the pair may carry definitions.</summary>
        private void OnPairSaved()
        {
            DataCompareHost.ConnectionPairsChanged?.Invoke();
            // The table being worked on keeps the choices made so far.
            DataCompareStore.ApplyPairDefaults(
                picker?.SelectedPair, replicationTaskInfo?.SourceTables, GetSelectedTableInfo());
        }

        private string DestinationName =>
            ConnectionName(replicationTaskInfo?.DestinationConnectionId, "the destination database");

        private string SourceName =>
            ConnectionName(replicationTaskInfo?.SourceConnectionId, "the source database");

        private static string ConnectionName(string id, string fallback)
        {
            var connection = Util.Settings.Default.Connections
                .FirstOrDefault(c => string.Equals(c.Id.ToString(), id, StringComparison.OrdinalIgnoreCase));
            return connection?.Name ?? fallback;
        }

        private void SetBusy(bool busy)
        {
            isBusy = busy;
            btnRunComparison.IsEnabled(!busy);
            btnAbort.IsEnabled(busy);
            btnApplyChangesToDB.IsEnabled(!busy && previewResult?.ModifiedRows?.Count > 0);
            cmbTables.IsEnabled(!busy);
            cmbComparisonMode.IsEnabled(!busy);
            btnOptions.IsEnabled(!busy);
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
                selectedTable.ComparisonMode = (TableComparisonMode)Math.Max(0, cmbComparisonMode.SelectedIndex);
                var previewTable = ApplySelectedKey(selectedTable);
                lblStatusBar.Text($"Comparing {previewTable.FormattedTableName}…");
                previewResult = await Task.Run(() => replicator.Preview(replicationTaskInfo, previewTable, syncParameters, cancellationToken));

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
                var sourceTexts = new string[columnNames.Count];
                var targetTexts = new string[columnNames.Count];
                var values = new object[columnNames.Count];
                var previewRow = new PreviewRow
                {
                    Source = row,
                    Operation = EffectiveOperation(row),
                    Texts = texts,
                    SourceTexts = sourceTexts,
                    TargetTexts = targetTexts,
                    Values = values
                };
                texts[0] = previewRow.Operation;
                sourceTexts[0] = texts[0];
                previewResult.TableDestination.Data.TryGetValue(row.KeyValue, out var targetRow);

                for (int c = 1; c < columnNames.Count; c++)
                {
                    var columnName = columnNames[c];
                    if (!row.Data.TryGetValue(columnName, out var cell))
                        continue;

                    values[c] = cell.Value;
                    sourceTexts[c] = FormatPreviewValue(cell.Value);
                    if (cell.IsDifferent && targetRow != null && targetRow.Data.TryGetValue(columnName, out var targetCell))
                        targetTexts[c] = FormatPreviewValue(targetCell.Value);
                    texts[c] = BuildComparisonText(sourceTexts[c], targetTexts[c], row.Direction);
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

            int conflicts = modifiedRows.Count(r => r.Direction == RowDirection.Conflict);
            int inserts = modifiedRows.Count(r => r.Direction != RowDirection.Conflict && EffectiveOperation(r) == "INSERT");
            int deletes = modifiedRows.Count(r => r.Direction != RowDirection.Conflict && EffectiveOperation(r) == "DELETE");
            int updates = modifiedRows.Count - inserts - deletes - conflicts;
            lblStatusBar.Text(
                $"{modifiedRows.Count} differences: {inserts} insert(s), {updates} update(s), {deletes} delete(s)." +
                (conflicts > 0 ? $" {conflicts} conflict(s) need a direction." : "") +
                " Cells read source ⇔ target: blue wins, red is overwritten. Click a column header to sort.");
        }

        private void BuildGridColumns(List<string> columnNames)
        {
            // A table that fits keeps filling the grid, as it did with Star widths. The two
            // pixels left out absorb the rounding of the border at fractional scaling.
            double available = Math.Floor(
                grid.Bounds.Width - 2 * grid.BorderThickness - grid.Padding.HorizontalThickness - 2)
                - OperationColumnWidth - SelectionColumnWidth - DirectionColumnWidth;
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
                if (c == 1)
                    columns.Add(BuildDirectionColumn());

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
                        block.Inlines.Clear();

                        if (isOperation)
                        {
                            block.Inlines.Add(new Run(row.Operation)
                            {
                                Foreground = row.Operation == "INSERT" ? Ui.SuccessColor
                                    : row.Operation == "DELETE" ? Ui.ErrorColor
                                    : Ui.AccentColor
                            });
                            return;
                        }

                        if (!row.Source.Data.TryGetValue(columnName, out _))
                            return;

                        string sourceText = row.SourceTexts[columnIndex];
                        string targetText = row.TargetTexts[columnIndex];
                        if (targetText == null)
                        {
                            AddValueRun(block, sourceText, normalTextColor, strike: false);
                            return;
                        }

                        Color leftColor;
                        Color rightColor;
                        bool leftStrike = false;
                        bool rightStrike = false;
                        string arrow;

                        switch (row.Source.Direction)
                        {
                            case RowDirection.ToSource:
                                // Target wins: the source value is overwritten.
                                leftColor = Ui.ErrorColor;
                                rightColor = Ui.AccentColor;
                                leftStrike = true;
                                arrow = " ⇐ ";
                                break;
                            case RowDirection.Conflict:
                                leftColor = rightColor = Ui.WarningColor;
                                arrow = " ⇄ ";
                                break;
                            default:
                                // Source wins: the target value is overwritten.
                                leftColor = Ui.AccentColor;
                                rightColor = Ui.ErrorColor;
                                rightStrike = true;
                                arrow = " ⇒ ";
                                break;
                        }

                        AddValueRun(block, sourceText, leftColor, leftStrike);
                        block.Inlines.Add(new Run(arrow) { Foreground = Ui.DimColor });
                        AddValueRun(block, targetText, rightColor, rightStrike);
                    });
                columns.Add(column);
            }

            // Columns() appends; SetColumns replaces the previous comparison's set.
            grid.SetColumns(columns);
        }

        /// <summary>
        /// Arrow-only column: which side receives the command (→ target, ← source).
        /// A question mark marks a conflict that needs a manual direction.
        /// </summary>
        private GridViewColumn<PreviewRow> BuildDirectionColumn()
        {
            return new GridViewColumn<PreviewRow>()
                .Header("")
                .Width(DirectionColumnWidth)
                .SortBy(row => row.Source.Direction)
                .Template(
                    (ctx) => new TextBlock { FontFamily = MonoFont },
                    (TextBlock block, PreviewRow row, int _, TemplateContext _) =>
                    {
                        block.Text(DirectionGlyph(row.Source.Direction));
                        block.Foreground(row.Source.Direction switch
                        {
                            RowDirection.ToSource => Ui.WarningColor,
                            RowDirection.Conflict => Ui.ErrorColor,
                            _ => Ui.AccentColor
                        });
                    });
        }

        private static string DirectionGlyph(RowDirection direction) => direction switch
        {
            RowDirection.ToSource => "←",
            RowDirection.Conflict => "?",
            _ => "→"
        };

        /// <summary>Command this row runs once its direction is taken into account.</summary>
        private static string EffectiveOperation(TableRow row)
        {
            bool toSource = row.Direction == RowDirection.ToSource;
            if (row.NotExistsInDestination)
                return toSource ? "DELETE" : "INSERT";
            if (row.NotExistsInSource)
                return toSource ? "INSERT" : "DELETE";
            return "UPDATE";
        }

        /// <summary>
        /// Text of a differing cell as before → after: writing the target shows
        /// target → source, writing the source shows source → target.
        /// </summary>
        private static string BuildComparisonText(string sourceValue, string targetValue, RowDirection direction)
        {
            if (targetValue == null)
                return sourceValue;

            return direction == RowDirection.ToSource
                ? $"{sourceValue} → {targetValue}"
                : $"{targetValue} → {sourceValue}";
        }

        /// <summary>Re-renders a row's cell texts after its direction changed.</summary>
        private static void RefreshRowTexts(PreviewRow row)
        {
            row.Texts[0] = row.Operation;
            for (int c = 1; c < row.Texts.Length; c++)
                row.Texts[c] = BuildComparisonText(row.SourceTexts[c], row.TargetTexts[c], row.Source.Direction);
        }

        /// <summary>
        /// Adds one side of a comparison: the winner in blue, the loser in red and struck
        /// through, NULLs in italic.
        /// </summary>
        private static void AddValueRun(TextBlock block, string text, Color color, bool strike)
        {
            string value = text ?? "";
            block.Inlines.Add(new Run(value)
            {
                Foreground = color,
                Decoration = strike ? TextDecoration.Strikethrough : TextDecoration.None,
                Italic = string.Equals(value, "NULL", StringComparison.Ordinal)
            });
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
            LoadComparisonOptions();
            var tableInfo = GetSelectedTableInfo();
            BindKeyFields(tableInfo);
            LoadKeyRange(tableInfo);
            _ = LoadSchemaInBackground(tableInfo);
        }

        /// <summary>
        /// Saves the chosen mode on the selected table and discards a comparison made
        /// under the previous one.
        /// </summary>
        private void ComparisonModeChanged()
        {
            if (syncingOptions)
                return;

            var table = GetSelectedTableInfo();
            if (table != null)
                table.ComparisonMode = (TableComparisonMode)Math.Max(0, cmbComparisonMode.SelectedIndex);

            InvalidateComparison("Comparison mode changed. Click Compare again to refresh the differences.");
        }

        /// <summary>
        /// Discards the current comparison after an option it depended on changed, so rows
        /// produced under another setting can never be applied.
        /// </summary>
        private void InvalidateComparison(string message)
        {
            if (previewResult == null)
                return;

            previewResult = null;
            btnCreateJob.Disable();
            ClearPreviewRows();
            emptyHint.Text(message);
            emptyHint.IsVisible = true;
            lblStatusBar.Text(message);
        }

        /// <summary>Reads the persisted comparison options of the selected table into the toolbar.</summary>
        private void LoadComparisonOptions()
        {
            syncingOptions = true;
            try
            {
                var table = GetSelectedTableInfo();
                cmbComparisonMode.SelectedIndex = (int)(table?.ComparisonMode ?? TableComparisonMode.Update);
            }
            finally
            {
                syncingOptions = false;
            }
        }

        private void OpenOptions()
        {
            var table = GetSelectedTableInfo();
            if (table == null)
            {
                Dialogs.ShowInfo("Select a table first.", "Options");
                return;
            }

            var dialog = new DataCompareOptionsDialog(
                table,
                GetComparableColumns(table),
                BaseDbType.CreateInstance(replicationTaskInfo.DbProviderDestination));
            dialog.ShowDialog(this);
            if (!dialog.Confirmed)
                return;

            string previousWinner = table.WinnerField;
            var previousComparison = table.WinnerComparison;
            dialog.ApplyTo(table);
            LoadComparisonOptions();

            // Hooks and the transaction flag only affect Apply; the winner rule affects Compare.
            if (!string.Equals(previousWinner, table.WinnerField, StringComparison.OrdinalIgnoreCase) ||
                previousComparison != table.WinnerComparison)
            {
                InvalidateComparison("Winner rule changed. Click Compare again to refresh the differences.");
            }
            else
            {
                lblStatusBar.Text("Options updated. Use File > Save to keep them.");
            }
        }

        /// <summary>Columns offered to the winner rule; comparison falls back to text for exotic types.</summary>
        private List<string> GetComparableColumns(TableInfo table)
        {
            var columns = table?.Columns
                .Select(column => column.Name)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList() ?? new List<string>();

            // Schema not loaded yet: the compared grid still knows the column names.
            if (columns.Count == 0)
                columns.AddRange(gridColumnNames.Skip(1));

            return columns;
        }

        /// <summary>Shows the saved key of the table, or the table key when it has none of its own.</summary>
        private void BindKeyFields(TableInfo table)
        {
            keyFieldNames = table?.Columns.Select(column => column.Name).ToList() ?? new List<string>();
            cmbFilterFields.Items(keyFieldNames);
            cmbFilterFields.SelectedIndex = keyFieldNames.IndexOf(table?.CompareKeyColumn ?? table?.ColumnKeyName);
        }

        /// <summary>
        /// Restores the saved key range, so a range that narrows the comparison is always
        /// visible instead of silently hiding rows. Runs when the table is selected only:
        /// the key list is rebound once the structure arrives and must not wipe typed ends.
        /// </summary>
        private void LoadKeyRange(TableInfo table)
        {
            txtFilterMin.Text(table?.CompareKeyMin?.ToString() ?? "");
            txtFilterMax.Text(table?.CompareKeyMax?.ToString() ?? "");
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

            ReplicationColumnTypes.ValidateKeys(table, new[] { selectedKey });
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
            var applicable = rows.Where(row => row.Direction != RowDirection.Conflict).ToList();
            int conflicts = rows.Count - applicable.Count;
            if (applicable.Count == 0)
            {
                Dialogs.ShowInfo("Nothing to apply: every row is a conflict. Pick a direction first.", "Apply changes");
                return;
            }

            if (!ConfirmApply(applicable, conflicts))
                return;

            if (!await ExecuteSyncAsync(applicable))
                return;

            RemoveAppliedRows(applicable);
            lblStatusBar.Text =
                $"Applied {applicable.Count} change(s). {previewRows.Count} difference(s) left.{lastApplyTiming}";
        }

        /// <summary>Applies only the rows checked in the grid, keeping the rest of the preview.</summary>
        private async Task ApplyCheckedChangesAsync(List<PreviewRow> checkedRows)
        {
            var rows = checkedRows.Select(row => row.Source).ToList();
            var applicable = rows.Where(row => row.Direction != RowDirection.Conflict).ToList();
            int conflicts = rows.Count - applicable.Count;
            if (applicable.Count == 0)
            {
                Dialogs.ShowInfo("Nothing to apply: every checked row is a conflict. Pick a direction first.", "Apply changes");
                return;
            }

            if (!ConfirmApply(applicable, conflicts))
                return;

            if (!await ExecuteSyncAsync(applicable))
                return;

            RemoveAppliedRows(applicable);
            lblStatusBar.Text =
                $"Applied {applicable.Count} checked change(s). {previewRows.Count} difference(s) left.{lastApplyTiming}";
        }

        /// <summary>Confirms a batch, splitting what is written on each side.</summary>
        private bool ConfirmApply(List<TableRow> rows, int conflicts)
        {
            int toTarget = rows.Count(r => r.Direction != RowDirection.ToSource);
            int toSource = rows.Count - toTarget;
            int inserts = rows.Count(r => EffectiveOperation(r) == "INSERT");
            int deletes = rows.Count(r => EffectiveOperation(r) == "DELETE");
            int updates = rows.Count - inserts - deletes;

            return Dialogs.Confirm(
                $"Apply {rows.Count} change(s)?\n\n" +
                $"{inserts} insert(s), {updates} update(s), {deletes} delete(s).\n" +
                (toSource > 0
                    ? $"Direction: {toTarget} → {DestinationName}, {toSource} ← {SourceName}.\n\n"
                    : $"Direction: {toTarget} → {DestinationName}.\n\n") +
                (conflicts > 0
                    ? $"{conflicts} conflict(s) will be skipped until you pick a direction.\n\n"
                    : "") +
                "This writes to the affected database(s).",
                "Apply changes");
        }

        /// <summary>
        /// Drops the rows a successful batch wrote and keeps anything left (typically the
        /// unresolved conflicts). With nothing left the preview is consumed.
        /// </summary>
        private void RemoveAppliedRows(List<TableRow> applied)
        {
            var appliedSources = applied.ToHashSet(ReferenceEqualityComparer.Instance);
            previewResult.ModifiedRows = previewResult.ModifiedRows
                .Where(row => !appliedSources.Contains(row))
                .ToList();
            previewRows.RemoveAll(row => appliedSources.Contains(row.Source));

            if (previewRows.Count == 0)
            {
                previewResult = null;
                ClearPreviewRows();
                emptyHint.IsVisible = true;
                emptyHint.Text("Changes applied. Click Compare again to verify the remaining differences.");
                return;
            }

            RebindPreviewRows();
            UpdateSelectionSummary();
            emptyHint.IsVisible = false;
        }

        /// <summary>
        /// Builds the row as the receiving side sees it: flags are relative to the table
        /// being written, and reverse updates carry the counterpart's values.
        /// </summary>
        private static TableRow BuildExecutionRow(TableRow row, bool toSource)
        {
            var result = new TableRow
            {
                KeyValue = row.KeyValue,
                Data = row.Data,
                DifferentFromDestination = true
            };

            if (!toSource)
            {
                result.NotExistsInDestination = row.NotExistsInDestination;
                result.NotExistsInSource = row.NotExistsInSource;
                return result;
            }

            if (row.NotExistsInSource)
            {
                // Exists only in the target: insert it into the source.
                result.NotExistsInDestination = true;
            }
            else if (row.NotExistsInDestination)
            {
                // Exists only in the source: delete it from the source.
                result.NotExistsInSource = true;
            }
            else if (row.Counterpart != null)
            {
                // Reverse update: the target row's values replace the source row.
                result.Data = row.Counterpart.Data;
                result.KeyValue = row.Counterpart.KeyValue;
            }

            return result;
        }

        /// <summary>
        /// Writes the given rows on their resolved sides; returns whether every side
        /// completed. Rows marked as conflicts are never written.
        /// </summary>
        private async Task<bool> ExecuteSyncAsync(List<TableRow> rows)
        {
            var applicable = rows.Where(row => row.Direction != RowDirection.Conflict).ToList();
            if (applicable.Count == 0)
                return false;

            var toTarget = applicable.Where(row => row.Direction != RowDirection.ToSource).ToList();
            var toSource = applicable.Where(row => row.Direction == RowDirection.ToSource).ToList();

            if (toSource.Count > 0 && previewResult.TableSource == null)
            {
                Dialogs.ShowError("The source table is not available for reverse writes. Compare again.");
                return false;
            }

            // Reverse writes touch the source database: always ask before enabling them.
            if (toSource.Count > 0 && !Dialogs.Confirm(
                    $"This batch also writes to the SOURCE database '{SourceName}'.\n\n" +
                    $"{toSource.Count} command(s) will run against it. Continue?",
                    "Write to the source database"))
                return false;

            cancellationTokenSource = new CancellationTokenSource();
            var cancellationToken = cancellationTokenSource.Token;

            // Apply uses its own handler: row errors are counted by the runner and
            // summarized once when the batch ends, instead of a dialog per failed row.
            var applyHandler = new MessageHandler(marshal => MarshalToUi(marshal), LogStatus, _ => { });

            DbSyncRunner targetRunner = null;
            DbSyncRunner sourceRunner = null;
            try
            {
                SetBusy(true);
                btnAbort.Enable();
                lblStatusBar.Text("Applying the changes…");

                var optionsTable = GetSelectedTableInfo();
                using DbCon dbDest = toTarget.Count > 0
                    ? DbCon.Create(new DbConnectionInfo(
                        replicationTaskInfo.ConnectionStringDestination,
                        replicationTaskInfo.DbProviderDestination))
                    : null;
                using DbCon dbSource = toSource.Count > 0
                    ? DbCon.Create(new DbConnectionInfo(
                        replicationTaskInfo.ConnectionStringSource,
                        replicationTaskInfo.DbProviderSource))
                    : null;

                await Task.Run(() =>
                {
                    if (toTarget.Count > 0)
                    {
                        targetRunner = new DbSyncRunner(dbDest, applyHandler);
                        targetRunner.OnProgress = delegate (double v, double max) { };
                        targetRunner.ExecuteSyncIntoTable(
                            toTarget.Select(row => BuildExecutionRow(row, false)).ToList(),
                            previewResult.TableDestination,
                            cancellationToken,
                            null,
                            optionsTable);
                    }

                    if (toSource.Count > 0)
                    {
                        sourceRunner = new DbSyncRunner(dbSource, applyHandler);
                        sourceRunner.OnProgress = delegate (double v, double max) { };
                        sourceRunner.ExecuteSyncIntoTable(
                            toSource.Select(row => BuildExecutionRow(row, true)).ToList(),
                            previewResult.TableSource,
                            cancellationToken,
                            null,
                            optionsTable);
                    }
                    }, cancellationToken);

                    if (HasRowErrors(targetRunner, sourceRunner))
                    {
                        lastApplyTiming = FormatTiming(targetRunner, sourceRunner);
                        ShowApplySummary(targetRunner, sourceRunner);
                        return false;
                    }

                    lastApplyTiming = FormatTiming(targetRunner, sourceRunner);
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
            else if (HasRowErrors(targetRunner, sourceRunner))
            {
                lastApplyTiming = FormatTiming(targetRunner, sourceRunner);
                ShowApplySummary(targetRunner, sourceRunner);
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

        private static bool HasRowErrors(DbSyncRunner targetRunner, DbSyncRunner sourceRunner)
        {
            return (targetRunner?.LastExecutionResult?.ErrorCount ?? 0) +
                (sourceRunner?.LastExecutionResult?.ErrorCount ?? 0) > 0;
        }

        /// <summary>
        /// Time the last apply spent in each kind of write, so a slow batch shows where
        /// the time goes. Starts with a space: it is appended to a status sentence.
        /// </summary>
        private static string FormatTiming(params DbSyncRunner[] runners)
        {
            var results = runners
                .Select(runner => runner?.LastExecutionResult)
                .Where(result => result != null)
                .ToList();
            if (results.Count == 0)
                return "";

            TimeSpan Sum(Func<SyncExecutionResult, TimeSpan> pick) =>
                TimeSpan.FromTicks(results.Sum(result => pick(result).Ticks));
            static string Seconds(TimeSpan time) => $"{time.TotalSeconds:0.0}s";

            return $" Time: inserts {Seconds(Sum(r => r.InsertTime))}, updates {Seconds(Sum(r => r.UpdateTime))}, " +
                $"deletes {Seconds(Sum(r => r.DeleteTime))}, SQL hooks {Seconds(Sum(r => r.HooksTime))}.";
        }

        /// <summary>
        /// Single end-of-batch report built from the runner counters, so individual row
        /// failures such as primary key conflicts never open a dialog of their own.
        /// </summary>
        private void ShowApplySummary(DbSyncRunner targetRunner, DbSyncRunner sourceRunner)
        {
            var results = new[] { targetRunner?.LastExecutionResult, sourceRunner?.LastExecutionResult }
                .Where(result => result != null)
                .ToList();
            // The runner already leaves out what a rollback undid.
            int applied = results.Sum(result => result.AffectedRows);
            int failed = results.Sum(result => result.ErrorCount);
            bool rolledBack = results.Any(result => result.RolledBack);
            // Pieces the batch size committed before the rollback stay in the databases.
            bool partlyCommitted = rolledBack && results.Any(result => result.CommitCount > 0);
            string firstError = results
                .Select(result => result.FirstErrorMessage)
                .FirstOrDefault(message => !string.IsNullOrWhiteSpace(message));
            string fatalError = results
                .Select(result => result.FatalErrorMessage)
                .FirstOrDefault(message => !string.IsNullOrWhiteSpace(message));

            var summary = new StringBuilder();
            summary.AppendLine(partlyCommitted
                ? "The last piece of the batch was rolled back because of errors. Pieces already committed stay applied."
                : rolledBack
                    ? "The transaction was rolled back because of errors."
                    : "Some changes could not be applied.");
            summary.AppendLine();
            summary.AppendLine($"Applied: {applied} change(s)");
            summary.AppendLine($"Failed: {failed} change(s)");
            if (!string.IsNullOrWhiteSpace(firstError))
            {
                summary.AppendLine();
                summary.AppendLine("First error:");
                summary.AppendLine(firstError);
            }
            if (!string.IsNullOrWhiteSpace(fatalError))
            {
                summary.AppendLine();
                summary.AppendLine("Batch error:");
                summary.AppendLine(fatalError);
            }
            if (!string.IsNullOrWhiteSpace(lastApplyTiming))
            {
                summary.AppendLine();
                summary.AppendLine(lastApplyTiming);
            }
            summary.AppendLine();
            summary.Append("The preview was kept. Click Compare again to refresh the remaining differences.");

            lblStatusBar.Text = $"{applied} change(s) applied, {failed} failed. " +
                "Click Compare again to refresh the remaining differences.";
            Dialogs.ShowWarning(summary.ToString(), "Apply changes");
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
            // Whether the row is checked for "Apply checked".
            public bool Checked;
            public string[] Texts;
            // Formatted source value of each column, kept to rebuild the before → after text.
            public string[] SourceTexts;
            // Formatted target value of each column when it differs, else null.
            public string[] TargetTexts;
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
