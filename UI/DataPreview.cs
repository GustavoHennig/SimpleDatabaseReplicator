using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using SimpleDatabaseReplicator.DB;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Previews the differences between the source and destination table and optionally
    /// applies them to the destination database.
    /// </summary>
    public class DataPreview : Window
    {
        private ReplicationTaskInfo replicationTaskInfo;
        private List<TableRow> currentModifiedRows;

        private Replicator replicator;
        private ReplicationPreviewResult previewResult;
        private MessageHandler messageHandler;

        private CancellationTokenSource cancellationTokenSource;

        private readonly ComboBox cmbTables = new();
        private readonly ComboBox cmbFilterFields = new();
        private readonly TextBox txtFilterMin = new();
        private readonly TextBox txtFilterMax = new();
        private readonly Button btnRunComparison;
        private readonly Button btnApplyChangesToDB;
        private readonly Button btnAbort = new();
        private readonly Label lblStatusBar = new();
        private GridView grid;

        /// <summary>Normal text color from the active theme (captured via WithTheme).</summary>
        private Color normalTextColor = Color.FromRgb(0x20, 0x20, 0x20);

        public DataPreview()
        {
            messageHandler = new MessageHandler(marshal => MarshalToUi(marshal), LogStatus, LogError);
            replicator = new Replicator(messageHandler);

            btnRunComparison = new Button().Content("_Run Comparison").OnClick(() => _ = RunComparison_Click());
            btnApplyChangesToDB = new Button().Content("_Apply Changes To DB").OnClick(() => _ = ApplyChangesToDB_Click());
            btnAbort.Content("_Abort").OnClick(BtnAbort_Click);

            grid = new GridView();

            cmbTables.StretchHorizontal().OnSelectionChanged(_ => CmbTables_SelectedIndexChanged());
            cmbFilterFields.StretchHorizontal();
            txtFilterMin.Width(80);
            txtFilterMax.Width(80);

            this.Title("Data Preview")
                .Resizable(900, 620, 640, 420)
                .StartCenterScreen()
                .Content(
                    new DockPanel()
                        .LastChildFill()
                        .Children(
                            BuildStatusBar().DockBottom(),

                            new DockPanel()
                                .Spacing(8)
                                .Padding(8)
                                .Children(
                                    BuildToolbar().DockTop(),
                                    BuildFilterBar().DockTop(),
                                    grid.StretchHorizontal())));

            this.WithTheme((theme, _) => normalTextColor = theme.Palette.WindowText);

            // Placeholder so the grid renders before the first preview.
            grid.ItemsSource = ItemsView.Create(new List<object[]>());
        }

        private Element BuildToolbar()
        {
            return new StackPanel()
                .Horizontal()
                .Spacing(8)
                .Children(
                    btnRunComparison,
                    btnApplyChangesToDB,
                    btnAbort);
        }

        private Element BuildFilterBar()
        {
            return new StackPanel()
                .Horizontal()
                .Spacing(8)
                .Children(
                    new Label().Text("Table:").CenterVertical(),
                    cmbTables.Width(220),
                    new Label().Text("Key:").CenterVertical(),
                    cmbFilterFields.Width(160),
                    new Label().Text("Min:").CenterVertical(),
                    txtFilterMin,
                    new Label().Text("Max:").CenterVertical(),
                    txtFilterMax);
        }

        private Element BuildStatusBar()
        {
            return new StackPanel()
                .Horizontal()
                .Padding(8, 4)
                .Children(lblStatusBar);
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

            var tableNames = replicationTaskInfo.SourceTables
                .Where(t => t.Checked)
                .Select(t => t.FormattedTableName)
                .ToList();
            cmbTables.ItemsSource = ItemsView.Create(tableNames);

            if (tableNames.Count == 1)
                cmbTables.SelectedIndex = 0;
        }

        private async Task RunComparison_Click()
        {
            // Create a new CancellationTokenSource for each preview run
            cancellationTokenSource = new CancellationTokenSource();
            var cancellationToken = cancellationTokenSource.Token;

            // Check if a table is selected
            var selectedTableName = Convert.ToString(cmbTables.SelectedItem);
            if (string.IsNullOrEmpty(selectedTableName))
            {
                Dialogs.ShowInfo("Please select a table first", "Table Selection");
                return;
            }

            // Find the selected table info
            TableInfo selectedTable = GetSelectedTableInfo();

            if (selectedTable == null)
            {
                Dialogs.ShowError("Selected table not found");
                return;
            }

            // Set the selected table as checked for preview
            selectedTable.Checked = true;

            if (!int.TryParse(txtFilterMin.Text, out int min))
            {
                min = -1;
            }

            int.TryParse(txtFilterMax.Text, out int max);
            var syncParameters = new SyncParameters
            {
                CurMaxId = max,
                CurMinId = min,
                KeyField = Convert.ToString(cmbFilterFields.SelectedItem)
            };

            try
            {
                btnRunComparison.Disable();
                btnAbort.Enable();
                previewResult = await Task.Run(() => replicator.Preview(replicationTaskInfo, selectedTable, syncParameters, cancellationToken));

                DisplayPreviewResults(selectedTable);
            }
            catch (Exception ex)
            {
                Dialogs.ShowError(ex.Message);
            }
            finally
            {
                btnRunComparison.Enable();
                btnAbort.Disable();
            }
        }

        public TableInfo GetSelectedTableInfo()
        {
            string selectedTableName = Convert.ToString(cmbTables.SelectedItem);

            // Find the selected table info
            TableInfo selectedTable = replicationTaskInfo.SourceTables.FirstOrDefault(t =>
                t.FormattedTableName == selectedTableName);

            return selectedTable;
        }

        private void DisplayPreviewResults(TableInfo tableInfo)
        {
            List<TableRow> modifiedRows = previewResult?.ModifiedRows;

            if (modifiedRows == null || modifiedRows.Count == 0)
            {
                // No differences found
                MessageBox.Notify(
                    "No differences found between source and destination",
                    PromptIconKind.Info, "Preview Results");
                return;
            }

            currentModifiedRows = modifiedRows;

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

            // One row (object[]) per difference; index i aligns with currentModifiedRows[i].
            var rows = new List<object[]>();
            foreach (TableRow row in modifiedRows)
            {
                var values = new object[columnNames.Count];
                values[0] = row.NotExistsInDestination ? "INSERT" : "UPDATE";

                for (int c = 1; c < columnNames.Count; c++)
                {
                    var columnName = columnNames[c];
                    values[c] = row.Data.TryGetValue(columnName, out var cell)
                        ? FormatPreviewValue(cell.Value)
                        : "";
                }
                rows.Add(values);
            }

            BuildGridColumns(columnNames);
            grid.ItemsSource = ItemsView.Create(rows);

            // Display summary in status bar
            LogStatus($"Preview results: {modifiedRows.Count} differences found " +
                $"({modifiedRows.Count(r => r.NotExistsInDestination)} inserts, " +
                $"{modifiedRows.Count(r => !r.NotExistsInDestination)} updates)");
        }

        private void BuildGridColumns(List<string> columnNames)
        {
            var columns = new List<GridViewColumn<object[]>>();

            for (int c = 0; c < columnNames.Count; c++)
            {
                int columnIndex = c;
                columns.Add(
                    new GridViewColumn<object[]>()
                        .Header(columnNames[c])
                        .StarWidth()
                        .Template(
                            (ctx) => new TextBlock(),
                            (TextBlock block, object[] row, int rowIdx, TemplateContext tctx) =>
                            {
                                block.Text(row[columnIndex] as string ?? Convert.ToString(row[columnIndex]));
                                var tableRow = currentModifiedRows != null && rowIdx < currentModifiedRows.Count
                                    ? currentModifiedRows[rowIdx]
                                    : null;
                                if (tableRow != null &&
                                    tableRow.Data.TryGetValue(columnNames[columnIndex], out var cell) &&
                                    cell.IsDifferent)
                                {
                                    block.Foreground(Color.FromRgb(0xc0, 0x30, 0x30));
                                }
                                else
                                {
                                    block.Foreground(normalTextColor);
                                }
                            }));
            }

            grid.Columns(columns.ToArray());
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
            var tableInfo = GetSelectedTableInfo();
            if (tableInfo == null)
                return;

            cmbFilterFields.ItemsSource = ItemsView.Create(
                tableInfo.Columns.Select(c => c.Name).ToList());

            int keyIndex = -1;
            var items = tableInfo.Columns.Select(c => c.Name).ToList();
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] == tableInfo.ColumnKeyName)
                {
                    keyIndex = i;
                    break;
                }
            }
            cmbFilterFields.SelectedIndex = keyIndex;
        }

        private async Task ApplyChangesToDB_Click()
        {
            try
            {
                // Disable the button during execution
                btnApplyChangesToDB.Disable();
                btnAbort.Enable();

                cancellationTokenSource = new CancellationTokenSource();
                var cancellationToken = cancellationTokenSource.Token;

                DbConnectionInfo destinationConnectionInfo = new DbConnectionInfo(replicationTaskInfo.ConnectionStringDestination, replicationTaskInfo.DbProviderDestination);

                using DbCon dbDest = DbCon.Create(destinationConnectionInfo);

                //Execute Synchronization
                DbSyncRunner dbSyncRunner = new DbSyncRunner(dbDest, messageHandler);
                dbSyncRunner.OnProgress = delegate (double v, double max)
                {
                };

                // Run the sync operation asynchronously
                await Task.Run(() => dbSyncRunner.ExecuteSyncIntoTable(previewResult.ModifiedRows, previewResult.TableDestination, cancellationToken, null));

                Dialogs.ShowInfo("Sync complete", "Success");
            }
            catch (Exception ex)
            {
                Dialogs.ShowError($"An error occurred: {ex.Message}");
            }
            finally
            {
                // Re-enable the button when done
                btnApplyChangesToDB.Enable();
                btnAbort.Disable();
            }
        }

        private void BtnAbort_Click()
        {
            if (cancellationTokenSource != null)
            {
                cancellationTokenSource.Cancel();
            }
        }
    }
}
