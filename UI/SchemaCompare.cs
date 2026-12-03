using System;
using System.Linq;
using System.Threading.Tasks;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using SimpleDatabaseReplicator.DB;
using SimpleDatabaseReplicator.DB.SchemaCompare;
using SimpleDatabaseReplicator.SQL.Databases;
using SimpleDatabaseReplicator.Util;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Compares two database schemas (same engine) and generates DDL to align the target.
    /// </summary>
    public class SchemaCompare : Window
    {
        private const string MonoFont = "Consolas";

        private readonly ComboBox cmbPair = new();
        private readonly ComboBox cmbSource = new();
        private readonly ComboBox cmbTarget = new();
        private readonly CheckBox chkIncludePartitions = new();
        private readonly CheckBox chkIncludeIndexes = new();
        private readonly CheckBox chkIncludeFks = new();
        private readonly CheckBox chkUseGuards = new();
        private readonly MultiLineTextBox rtbResults = new();
        private readonly ListBox differences = new();
        private readonly TabControl resultsTabs = new();
        private readonly Button btnCompare = new();
        private readonly Button btnExport = new();
        private readonly Button btnCopy = new();
        private readonly Button btnCompareRows = new();
        private readonly Button manage = new();
        private Button swap;
        private bool isSyncingConnections;
        private StoredConnection comparedSource;
        private StoredConnection comparedTarget;
        private readonly Label lblSummary = new();
        private readonly Label emptyHint = new();

        public SchemaCompare(StoredConnection source = null, StoredConnection target = null,
            Action<StoredConnection, StoredConnection, Window> compareRows = null)
        {
            chkIncludePartitions.Content("Table partitions");
            chkIncludeIndexes.Content("Indexes").Check();
            chkIncludeFks.Content("Foreign keys").Check();
            chkUseGuards.Content("IF EXISTS guards");

            cmbPair.StretchHorizontal();
            cmbPair.Placeholder("Select a saved pair (optional)…");
            cmbSource.StretchHorizontal();
            cmbTarget.StretchHorizontal();
            cmbSource.Placeholder("Select the source…");
            cmbTarget.Placeholder("Select the target…");

            rtbResults.IsReadOnly();
            rtbResults.FontFamily(MonoFont);
            rtbResults.Wrap(false);

            btnCompare.Content(Ui.WithIcon(Icons.Compare, "Compare"));
            btnCompare.OnClick(() => _ = BtnCompare_Click());

            btnExport.Content(Ui.WithIcon(Icons.Export, "Export…"));
            btnExport.OnClick(BtnExport_Click);
            btnExport.Disable();

            btnCopy.Content(Ui.WithIcon(Icons.Copy, "Copy"));
            btnCopy.OnClick(() => Application.Current.PlatformServices.Clipboard?.TrySetText(rtbResults.Text));
            btnCopy.Disable();
            btnCompareRows.Content(Ui.WithIcon(Icons.Eye, "Compare rows"));
            btnCompareRows.IsVisible = compareRows != null;
            btnCompareRows.Disable();
            btnCompareRows.OnClick(() =>
            {
                if (comparedSource != null && comparedTarget != null)
                    compareRows?.Invoke(comparedSource, comparedTarget, this);
            });

            lblSummary.Text("The script runs on the target and makes it match the source.");

            emptyHint.Text("Choose the source and the target, then click Compare. The script to align the target appears here.");
            emptyHint.TextWrapping(TextWrapping.Wrap);

            var closeButton = Ui.DialogButton("Close", () => Close(), null);
            resultsTabs.TabItems(
                new TabItem { Header = new Label().Text("Differences"), HeaderText = "Differences", Content = differences },
                new TabItem { Header = new Label().Text("SQL script"), HeaderText = "SQL script", Content = rtbResults });
            resultsTabs.IsVisible = false;

            this.Title("Schema compare")
                .Resizable(960, 720, 760, 520)
                .Content(
                    new DockPanel()
                        .Padding(16)
                        .Spacing(12)
                        .Children(
                            BuildConnectionsRow().DockTop(),
                            BuildOptionsRow().DockTop(),
                            Ui.SectionHeader("Comparison results", btnCompareRows, btnCopy, btnExport).DockTop(),
                            lblSummary.DockTop(),
                            Ui.DialogFooter(closeButton).DockBottom(),
                            new Grid().Children(resultsTabs, emptyHint.CenterHorizontal().CenterVertical().IsHitTestVisible(false))));

            ReloadCombos();
            isSyncingConnections = true;
            try
            {
                if (source != null || target != null)
                {
                    Ui.SelectConnection(cmbSource, source?.Id);
                    if (target != null)
                        Ui.SelectConnection(cmbTarget, target.Id);
                    else if (Settings.Default.SchemaCompareTargetConnectionId != source?.Id.ToString())
                        Ui.SelectConnection(cmbTarget, Settings.Default.SchemaCompareTargetConnectionId);
                }
                else
                {
                    Ui.SelectConnection(cmbSource, Settings.Default.SchemaCompareSourceConnectionId);
                    Ui.SelectConnection(cmbTarget, Settings.Default.SchemaCompareTargetConnectionId);
                }

                Ui.SyncConnectionPairSelection(cmbPair, GetSelected(cmbSource), GetSelected(cmbTarget));
            }
            finally
            {
                isSyncingConnections = false;
            }

            cmbPair.OnSelectionChanged(_ => ApplySelectedPair());
            cmbSource.OnSelectionChanged(_ => OnConnectionSelectionChanged());
            cmbTarget.OnSelectionChanged(_ => OnConnectionSelectionChanged());
            chkIncludePartitions.OnCheckStateChanged(_ => InvalidateResult());
            chkIncludeIndexes.OnCheckStateChanged(_ => InvalidateResult());
            chkIncludeFks.OnCheckStateChanged(_ => InvalidateResult());
            chkUseGuards.OnCheckStateChanged(_ => InvalidateResult());
        }

        private void ApplySelectedPair()
        {
            if (isSyncingConnections || cmbPair.SelectedItem is not ConnectionPair pair)
                return;

            isSyncingConnections = true;
            try
            {
                Ui.SelectConnection(cmbSource, pair.SourceConnectionId);
                Ui.SelectConnection(cmbTarget, pair.TargetConnectionId);
            }
            finally
            {
                isSyncingConnections = false;
            }

            InvalidateResult();
        }

        private void OnConnectionSelectionChanged()
        {
            if (isSyncingConnections)
                return;

            isSyncingConnections = true;
            try
            {
                Ui.SyncConnectionPairSelection(cmbPair, GetSelected(cmbSource), GetSelected(cmbTarget));
            }
            finally
            {
                isSyncingConnections = false;
            }

            InvalidateResult();
        }

        private void SwapConnections()
        {
            isSyncingConnections = true;
            try
            {
                Ui.SwapSelections(cmbSource, cmbTarget);
                Ui.SyncConnectionPairSelection(cmbPair, GetSelected(cmbSource), GetSelected(cmbTarget));
            }
            finally
            {
                isSyncingConnections = false;
            }

            InvalidateResult();
        }

        private void InvalidateResult()
        {
            comparedSource = null;
            comparedTarget = null;
            rtbResults.Text("");
            btnCompareRows.Disable();
            btnCopy.Disable();
            btnExport.Disable();
            resultsTabs.IsVisible = false;
            emptyHint.IsVisible = true;
            lblSummary.Text("The script runs on the target and makes it match the source.");
        }

        #region Layout

        private Element BuildConnectionsRow()
        {
            manage.Content(Ui.WithIcon(Icons.Plug, "Manage connections…"));
            manage.OnClick(() =>
            {
                var sourceId = GetSelected(cmbSource)?.Id;
                var targetId = GetSelected(cmbTarget)?.Id;
                new ConnectionsManager().ShowDialog(this);
                isSyncingConnections = true;
                try
                {
                    ReloadCombos();
                    Ui.SelectConnection(cmbSource, sourceId);
                    Ui.SelectConnection(cmbTarget, targetId);
                    Ui.SyncConnectionPairSelection(cmbPair, GetSelected(cmbSource), GetSelected(cmbTarget));
                }
                finally
                {
                    isSyncingConnections = false;
                }
                InvalidateResult();
            });

            swap = Ui.SwapButton("Swap source and target", SwapConnections);

            var row = new Grid();
            row.Columns("*,Auto,*,Auto");
            row.Spacing(10);
            row.Children(
                Ui.Field("Source", cmbSource).GridPosition(0, 0),
                Ui.Field(" ", swap).GridPosition(0, 1),
                Ui.Field("Target", cmbTarget).GridPosition(0, 2),
                Ui.Field(" ", manage).GridPosition(0, 3));

            var header = Ui.SectionHeader("Connections");
            var panel = new StackPanel();
            panel.Vertical();
            panel.Spacing(10);
            panel.Children(header, Ui.Field("Connection pair", cmbPair), row);
            return panel;
        }

        private Element BuildOptionsRow()
        {
            var options = new StackPanel();
            options.Horizontal();
            options.Spacing(20);
            options.Children(chkIncludePartitions, chkIncludeIndexes, chkIncludeFks, chkUseGuards);

            var row = new DockPanel();
            row.Spacing(12);
            row.Children(btnCompare.DockRight(), options.CenterVertical());

            var header = Ui.SectionHeader("Options", Ui.Hint("Only tables, columns, keys and the options below are compared."));
            var panel = new StackPanel();
            panel.Vertical();
            panel.Spacing(10);
            panel.Children(header, row);
            return panel;
        }

        #endregion

        private async Task BtnCompare_Click()
        {
            var src = GetSelected(cmbSource);
            var tgt = GetSelected(cmbTarget);
            if (src is null || tgt is null || src.Id == tgt.Id)
            {
                Dialogs.Show("Select two different connections for Source and Target.");
                return;
            }
            if (src.DbProvider != tgt.DbProvider)
            {
                Dialogs.Show("For now, only same-engine comparison is supported.");
                return;
            }

            var options = new CompareOptions
            {
                IncludePartitions = chkIncludePartitions.IsChecked == true,
                IncludeIndexes = chkIncludeIndexes.IsChecked == true,
                IncludeForeignKeys = chkIncludeFks.IsChecked == true,
                UseIfExistsGuards = chkUseGuards.IsChecked == true
            };

            InvalidateResult();
            ToggleUi(false);
            lblSummary.Text($"Comparing '{src.Name}' with '{tgt.Name}'…");

            try
            {
                var result = await Task.Run(() =>
                {
                    using var srcDb = DbCon.Create(src.ConnectionString, src.DbProvider);
                    using var tgtDb = DbCon.Create(tgt.ConnectionString, tgt.DbProvider);

                    var srcSchema = DatabaseSchema.Load(srcDb, options.IncludePartitions);
                    var tgtSchema = DatabaseSchema.Load(tgtDb, options.IncludePartitions);
                    var diffs = SchemaComparer.Compare(srcSchema, tgtSchema, options);

                    // Choose provider based on DB type; use new emitter where implemented
                    var ctx = new SimpleDatabaseReplicator.DB.SchemaCompare.Ddl.DdlContext(srcDb.DbConnectionInfo.DbType, options.IncludeIndexes, options.IncludeForeignKeys, true, options.UseIfExistsGuards);
                    string ddl;
                    if (srcDb.DbConnectionInfo.DbType is PostgresDbType)
                    {
                        ddl = SimpleDatabaseReplicator.DB.SchemaCompare.Ddl.DdlEmitter.EmitDiff(ctx, srcSchema, tgtSchema, diffs);
                    }
                    else if (srcDb.DbConnectionInfo.DbType is SqLiteDbType)
                    {
                        // For SQLite, reuse diff path through DdlEmitter (delegates to DdlGenerator for now)
                        ddl = SimpleDatabaseReplicator.DB.SchemaCompare.Ddl.DdlEmitter.EmitDiff(ctx, srcSchema, tgtSchema, diffs);
                    }
                    else
                    {
                        ddl = DdlGenerator.Generate(srcSchema, tgtSchema, diffs, options);
                    }
                    return (diffs, ddl);
                });

                Settings.Default.SchemaCompareSourceConnectionId = src.Id.ToString();
                Settings.Default.SchemaCompareTargetConnectionId = tgt.Id.ToString();
                Settings.Save();

                rtbResults.Text(result.diffs.Count == 0
                    ? "-- Generated DDL to align Target to Source\n\n-- No differences found.\n"
                    : "-- Generated DDL to align Target to Source\n" + result.ddl);

                lblSummary.Text(result.diffs.Count == 0
                    ? $"No differences between '{src.Name}' and '{tgt.Name}'."
                    : Summarize(result.diffs));
                var entries = result.diffs.Select(DescribeDifference).ToList();
                if (entries.Count == 0)
                    entries.Add("No schema differences found.");
                differences.ItemsSource = ItemsView.Create(entries);
                resultsTabs.SelectedIndex = 0;
                resultsTabs.IsVisible = true;

                btnExport.IsEnabled(true);
                btnCopy.IsEnabled(true);
                emptyHint.IsVisible = false;
                comparedSource = src;
                comparedTarget = tgt;
            }
            catch (Exception ex)
            {
                lblSummary.Text("Comparison failed.");
                Dialogs.ShowError(ex.Message);
            }
            finally
            {
                ToggleUi(true);
            }
        }

        private static string DescribeDifference(DiffItem diff)
        {
            var table = string.IsNullOrEmpty(diff.Schema) ? diff.Table : $"{diff.Schema}.{diff.Table}";
            return diff.Type switch
            {
                DiffType.CreateTable => $"Create table {table}",
                DiffType.AddColumn => $"Add column {table}.{diff.Column}",
                DiffType.AlterColumnType => $"Change type of {table}.{diff.Column}",
                DiffType.AlterColumnNullability => $"Change nullability of {table}.{diff.Column}",
                DiffType.AddPrimaryKey => $"Add primary key to {table}",
                DiffType.AddIndex => $"Create index {diff.Index?.Name} on {table}",
                DiffType.AddForeignKey => $"Add foreign key {diff.ForeignKey?.Name} to {table}",
                _ => table
            };
        }

        private static string Summarize(System.Collections.Generic.List<DiffItem> diffs)
        {
            int tables = diffs.Count(d => d.Type == DiffType.CreateTable);
            int columns = diffs.Count(d => d.Type == DiffType.AddColumn);
            int altered = diffs.Count(d => d.Type == DiffType.AlterColumnType || d.Type == DiffType.AlterColumnNullability);
            int indexes = diffs.Count(d => d.Type == DiffType.AddIndex);
            int foreignKeys = diffs.Count(d => d.Type == DiffType.AddForeignKey);

            return $"{diffs.Count} difference(s): {tables} table(s), {columns} column(s) to add, " +
                   $"{altered} to alter, {indexes} index(es), {foreignKeys} foreign key(s).";
        }

        private void ToggleUi(bool enabled)
        {
            cmbPair.IsEnabled(enabled && Settings.Default.ConnectionPairs.Count > 0);
            cmbSource.IsEnabled(enabled);
            cmbTarget.IsEnabled(enabled);
            manage.IsEnabled(enabled);
            swap.IsEnabled(enabled);
            chkIncludePartitions.IsEnabled(enabled);
            chkIncludeIndexes.IsEnabled(enabled);
            chkIncludeFks.IsEnabled(enabled);
            chkUseGuards.IsEnabled(enabled);
            btnCompare.IsEnabled(enabled);
            btnCompareRows.IsEnabled(enabled && comparedSource != null);
            btnExport.IsEnabled(enabled && !string.IsNullOrEmpty(rtbResults.Text));
            btnCopy.IsEnabled(enabled && !string.IsNullOrEmpty(rtbResults.Text));
        }

        private void BtnExport_Click()
        {
            var file = FileDialog.SaveFile(new SaveFileDialogOptions
            {
                Title = "Save DDL Script",
                Filters = new[] { new FileFilter("SQL Files (*.sql)", "*.sql"), new FileFilter("All Files (*.*)", "*.*") }
            });
            if (file != null && !string.IsNullOrEmpty(rtbResults.Text))
            {
                System.IO.File.WriteAllText(file, rtbResults.Text);
                lblSummary.Text($"Script saved to {file}");
            }
        }

        private void ReloadCombos()
        {
            var list = Settings.Default.Connections.OrderBy(c => c.Name).ToList();
            cmbSource.ItemsSource = ItemsView.Create(list, ConnectionPair.FormatConnectionLabel);
            cmbTarget.ItemsSource = ItemsView.Create(list, ConnectionPair.FormatConnectionLabel);
            Ui.BindConnectionPairs(cmbPair);
            cmbPair.IsEnabled(Settings.Default.ConnectionPairs.Count > 0);
        }

        private StoredConnection GetSelected(ComboBox combo) => combo.SelectedItem as StoredConnection;

        internal static void SelectSaved(ComboBox combo, string id) => Ui.SelectConnection(combo, id);
    }
}
