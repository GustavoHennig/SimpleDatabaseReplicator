using System;
using System.Linq;
using System.Threading;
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
        private const string IdleHint = "Choose the source and the target, then click Compare. The script to align the target appears here.";

        private readonly ConnectionPairPicker picker = new();
        private readonly CheckBox chkIncludePartitions = new();
        private readonly CheckBox chkIncludeIndexes = new();
        private readonly CheckBox chkIncludeFks = new();
        private readonly CheckBox chkUseGuards = new();
        private readonly MultiLineTextBox rtbResults = new();
        private readonly ListBox differences = new();
        private readonly TabControl resultsTabs = new();
        private readonly ProgressBar progressBar = new();
        private readonly Button btnCompare = new();
        private readonly Button btnCancel = new();
        private readonly Button btnExport = new();
        private readonly Button btnCopy = new();
        private readonly Button btnCompareRows = new();
        private CancellationTokenSource compareCancellation;
        private bool isCancelling;
        private StoredConnection comparedSource;
        private StoredConnection comparedTarget;
        private readonly Label lblSummary = new();
        private readonly Label emptyHint = new();

        public SchemaCompare(StoredConnection source = null, StoredConnection target = null,
            Action<StoredConnection, StoredConnection, Window> compareRows = null,
            Action pairSaved = null)
        {
            chkIncludePartitions.Content("Table partitions");
            chkIncludeIndexes.Content("Indexes").Check();
            chkIncludeFks.Content("Foreign keys").Check();
            chkUseGuards.Content("IF EXISTS guards");

            rtbResults.IsReadOnly();
            rtbResults.FontFamily(MonoFont);
            rtbResults.Wrap(false);

            btnCompare.Content(Ui.WithIcon(Icons.Compare, "Compare"));
            btnCompare.OnClick(() => _ = BtnCompare_Click());

            btnCancel.Content(Ui.WithIcon(Icons.Stop, "Cancel"));
            btnCancel.OnClick(CancelCompare);
            btnCancel.Disable();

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

            emptyHint.Text(IdleHint);
            emptyHint.TextWrapping(TextWrapping.Wrap);

            // Under the summary while a comparison runs. The bar is the only element that is
            // shown and hidden for it: MewUI does not reliably repaint an element that is made
            // visible again, so the progress text goes into the hint, which only changes text.
            progressBar.Minimum = 0;
            progressBar.Maximum = 100;
            progressBar.Height = 8;
            progressBar.IsVisible = false;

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
                            progressBar.DockTop(),
                            Ui.DialogFooter(closeButton).DockBottom(),
                            new Grid().Children(resultsTabs, emptyHint.CenterHorizontal().CenterVertical().IsHitTestVisible(false))));

            picker.SelectionChanged += InvalidateResult;
            picker.PairSaved += pairSaved;
            // Closing the window while a comparison runs must not leave it reading the databases.
            this.OnClosing(_ => compareCancellation?.Cancel());
            if (source != null || target != null)
            {
                picker.SetConnections(source, target ?? (Settings.Default.SchemaCompareTargetConnectionId != source?.Id.ToString()
                    ? Settings.Default.Connections.FirstOrDefault(c =>
                        c.Id.ToString() == Settings.Default.SchemaCompareTargetConnectionId)
                    : null));
            }
            else
            {
                picker.SetConnections(
                    Settings.Default.Connections.FirstOrDefault(c => c.Id.ToString() == Settings.Default.SchemaCompareSourceConnectionId),
                    Settings.Default.Connections.FirstOrDefault(c => c.Id.ToString() == Settings.Default.SchemaCompareTargetConnectionId));
            }

            chkIncludePartitions.OnCheckStateChanged(_ => InvalidateResult());
            chkIncludeIndexes.OnCheckStateChanged(_ => InvalidateResult());
            chkIncludeFks.OnCheckStateChanged(_ => InvalidateResult());
            chkUseGuards.OnCheckStateChanged(_ => InvalidateResult());
        }

        private void SwapConnections() => picker.Swap();

        private void InvalidateResult()
        {
            comparedSource = null;
            comparedTarget = null;
            rtbResults.Text("");
            btnCompareRows.Disable();
            btnCopy.Disable();
            btnExport.Disable();
            resultsTabs.IsVisible = false;
            emptyHint.Text(IdleHint);
            emptyHint.IsVisible = true;
            lblSummary.Text("The script runs on the target and makes it match the source.");
        }

        #region Layout

        private Element BuildConnectionsRow()
        {
            var panel = new StackPanel();
            panel.Vertical();
            panel.Spacing(10);
            panel.Children(Ui.SectionHeader("Connections"), picker);
            return panel;
        }

        private Element BuildOptionsRow()
        {
            var options = new StackPanel();
            options.Horizontal();
            options.Spacing(20);
            options.Children(chkIncludePartitions, chkIncludeIndexes, chkIncludeFks, chkUseGuards);

            var actions = new StackPanel().Horizontal().Spacing(8).Children(btnCancel, btnCompare);
            var row = new DockPanel();
            row.Spacing(12);
            row.Children(actions.DockRight(), options.CenterVertical());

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
            var src = picker.Source;
            var tgt = picker.Target;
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
            var run = compareCancellation = new CancellationTokenSource();
            var cancellationToken = run.Token;
            isCancelling = false;
            lblSummary.Text($"Comparing '{src.Name}' with '{tgt.Name}'…");
            ShowConnecting();

            try
            {
                // Reports keep arriving until the loader notices a cancellation, so only the
                // current run, while not cancelling, may move the indicator.
                void Follow(int connection, string connectionName, SchemaLoadProgress progress)
                {
                    if (compareCancellation == run && !isCancelling)
                        ShowProgress(connection, connectionName, progress);
                }

                var sourceProgress = new UiProgress<SchemaLoadProgress>(p => Follow(0, src.Name, p));
                var targetProgress = new UiProgress<SchemaLoadProgress>(p => Follow(1, tgt.Name, p));

                var result = await Task.Run(() =>
                {
                    using var srcDb = DbCon.Create(src.ConnectionString, src.DbProvider);
                    using var tgtDb = DbCon.Create(tgt.ConnectionString, tgt.DbProvider);

                    var srcSchema = DatabaseSchema.Load(srcDb, options.IncludePartitions, sourceProgress, cancellationToken);
                    var tgtSchema = DatabaseSchema.Load(tgtDb, options.IncludePartitions, targetProgress, cancellationToken);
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
            catch (OperationCanceledException)
            {
                lblSummary.Text("Comparison cancelled.");
            }
            catch (Exception) when (cancellationToken.IsCancellationRequested)
            {
                // A cancelled database call surfaces as a provider error.
                lblSummary.Text("Comparison cancelled.");
            }
            catch (Exception ex)
            {
                lblSummary.Text("Comparison failed.");
                Dialogs.ShowError(ex.Message);
            }
            finally
            {
                compareCancellation = null;
                run.Dispose();
                progressBar.IsVisible = false;
                // Without a result, the hint explains again how to start a comparison.
                if (!resultsTabs.IsVisible)
                {
                    emptyHint.Text(IdleHint);
                    emptyHint.IsVisible = true;
                }
                ToggleUi(true);
            }
        }

        /// <summary>The table count is unknown until the databases answer, so the bar only moves.</summary>
        private void ShowConnecting()
        {
            progressBar.IsIndeterminate = true;
            emptyHint.Text("Connecting to the source and the target…");
            progressBar.IsVisible = true;
        }

        private void ShowProgress(int connection, string connectionName, SchemaLoadProgress progress)
        {
            progressBar.IsIndeterminate = false;
            // The source fills the first half of the bar and the target the second.
            progressBar.Value = 100 * (connection + progress.Fraction) / 2;
            string stage = char.ToUpperInvariant(progress.Stage[0]) + progress.Stage.Substring(1);
            // Table by table the count grows; a catalog query reads every table at once.
            string count = progress.Current < progress.Total
                ? $"{progress.Current:N0} of {progress.Total:N0} tables…"
                : $"{progress.Total:N0} tables…";
            emptyHint.Text($"Reading the schema of '{connectionName}' ({connection + 1} of 2): {stage}: {count}");
        }

        private void CancelCompare()
        {
            if (compareCancellation == null)
                return;

            // Feedback so the request is seen; the load stops as soon as the running database
            // call notices the cancellation.
            isCancelling = true;
            emptyHint.Text("Cancelling…");
            btnCancel.Disable();
            compareCancellation.Cancel();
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
            picker.SetEnabled(enabled);
            chkIncludePartitions.IsEnabled(enabled);
            chkIncludeIndexes.IsEnabled(enabled);
            chkIncludeFks.IsEnabled(enabled);
            chkUseGuards.IsEnabled(enabled);
            // While a comparison runs everything else is disabled and Cancel is the way out.
            btnCancel.IsEnabled(!enabled);
            btnCompare.IsEnabled(enabled);
            btnCompareRows.IsEnabled(enabled && comparedSource != null);
            btnExport.IsEnabled(enabled && !string.IsNullOrEmpty(rtbResults.Text));
            btnCopy.IsEnabled(enabled && !string.IsNullOrEmpty(rtbResults.Text));
        }

        /// <summary>
        /// Forwards the loader reports, raised on the worker thread, to the UI thread.
        /// </summary>
        private sealed class UiProgress<T> : IProgress<T>
        {
            private readonly Action<T> handler;

            public UiProgress(Action<T> handler)
            {
                this.handler = handler;
            }

            public void Report(T value)
            {
                var dispatcher = Ui.Current?.Dispatcher;
                if (dispatcher == null)
                    handler(value);
                else
                    dispatcher.BeginInvoke(() => handler(value));
            }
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

    }
}
