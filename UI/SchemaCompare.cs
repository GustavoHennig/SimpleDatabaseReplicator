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
        private readonly ComboBox cmbSource = new();
        private readonly ComboBox cmbTarget = new();
        private readonly CheckBox chkIncludePartitions = new();
        private readonly CheckBox chkIncludeIndexes = new();
        private readonly CheckBox chkIncludeFks = new();
        private readonly CheckBox chkUseGuards = new();
        private readonly MultiLineTextBox rtbResults = new();
        private readonly Button btnCompare;
        private readonly Button btnExport = new();
        private readonly Button btnClose = new();
        private readonly Label lblStatus = new();

        public SchemaCompare()
        {
            btnCompare = new Button().Content("_Compare").Width(110).OnClick(() => _ = BtnCompare_Click());
            btnExport.Content("_Export...").Width(110).OnClick(BtnExport_Click);
            btnClose.Content("_Close").Width(96).OnClick(BtnClose_Click);

            chkIncludePartitions.Content("Include partitions");
            chkIncludeIndexes.Content("Include indexes").Check();
            chkIncludeFks.Content("Include foreign keys").Check();
            chkUseGuards.Content("Use IF EXISTS guards").Check();

            rtbResults.IsReadOnly().AcceptTab(false).Height(320);

            lblStatus.Text = "Ready";

            this.Title("Schema Compare")
                .Resizable(820, 640, 620, 480)
                .StartCenterScreen()
                .Content(
                    new DockPanel()
                        .Padding(12)
                        .Spacing(8)
                        .LastChildFill()
                        .Children(
                            BuildButtonRow().DockBottom(),

                            lblStatus.DockBottom(),

                            new Grid()
                                .Columns("Auto,*,Auto,*,Auto")
                                .Rows("Auto,Auto,Auto,Auto,Auto,*")
                                .Spacing(8)
                                .Children(
                                    new Label().Text("Source:").GridPosition(0, 0).CenterVertical(),
                                    cmbSource.StretchHorizontal().GridPosition(0, 1),
                                    new Label().Text("Target:").GridPosition(0, 2).CenterVertical(),
                                    cmbTarget.StretchHorizontal().GridPosition(0, 3),
                                    new Button().Content("_Manage connections...").GridPosition(0, 4)
                                        .OnClick(BtnManageConnections_Click),

                                    chkIncludePartitions.GridPosition(1, 0, 1, 2),
                                    chkIncludeIndexes.GridPosition(1, 2, 1, 2),
                                    chkIncludeFks.GridPosition(2, 0, 1, 2),
                                    chkUseGuards.GridPosition(2, 2, 1, 2),

                                    btnCompare.GridPosition(3, 0),

                                    rtbResults.GridPosition(4, 0, 1, 5))));

            ReloadCombos();
            try
            {
                if (Guid.TryParse(Util.Settings.Default.SchemaCompareSourceConnectionId, out var srcId))
                    SelectComboById(cmbSource, srcId);
                if (Guid.TryParse(Util.Settings.Default.SchemaCompareTargetConnectionId, out var tgtId))
                    SelectComboById(cmbTarget, tgtId);
            }
            catch { }
        }

        private Element BuildButtonRow()
        {
            return new StackPanel()
                .Horizontal()
                .Spacing(8)
                .CenterHorizontal()
                .Children(
                    btnExport,
                    btnClose);
        }

        private void BtnClose_Click()
        {
            Close();
        }

        private async Task BtnCompare_Click()
        {
            rtbResults.Text = "";
            try
            {
                var src = GetSelected(cmbSource);
                var tgt = GetSelected(cmbTarget);
                if (src is null || tgt is null)
                {
                    Dialogs.Show("Select connections for Source and Target.");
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

                ToggleUi(false);
                lblStatus.Text = "Comparing...";

                var result = await Task.Run(() =>
                {
                    using var srcDb = DbCon.Create(src.ConnectionString, src.DbProvider);
                    using var tgtDb = DbCon.Create(tgt.ConnectionString, tgt.DbProvider);

                    var srcSchema = DatabaseSchema.Load(srcDb, options.IncludePartitions);
                    var tgtSchema = DatabaseSchema.Load(tgtDb, options.IncludePartitions);
                    var diffs = SchemaComparer.Compare(srcSchema, tgtSchema, options);

                    // Choose provider based on DB type; use new emitter where implemented
                    string ddl;
                    var ctx = new SimpleDatabaseReplicator.DB.SchemaCompare.Ddl.DdlContext(srcDb.DbConnectionInfo.DbType, options.IncludeIndexes, options.IncludeForeignKeys, true, options.UseIfExistsGuards);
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

                Util.Settings.Default.SchemaCompareSourceConnectionId = src.Id.ToString();
                Util.Settings.Default.SchemaCompareTargetConnectionId = tgt.Id.ToString();
                Util.Settings.Save();

                if (result.diffs.Count == 0)
                {
                    rtbResults.Text = "No differences found.\n";
                    btnExport.Disable();
                }
                else
                {
                    rtbResults.Text = "-- Generated DDL to align Target to Source\n" + result.ddl;
                    btnExport.Enable();
                }
            }
            catch (Exception ex)
            {
                Dialogs.ShowError(ex);
            }
            finally
            {
                lblStatus.Text = "Ready";
                ToggleUi(true);
            }
        }

        private void ToggleUi(bool enabled)
        {
            cmbSource.IsEnabled(enabled);
            cmbTarget.IsEnabled(enabled);
            chkIncludePartitions.IsEnabled(enabled);
            chkIncludeIndexes.IsEnabled(enabled);
            chkIncludeFks.IsEnabled(enabled);
            chkUseGuards.IsEnabled(enabled);
            btnCompare.IsEnabled(enabled);
            btnExport.IsEnabled(enabled && !string.IsNullOrEmpty(rtbResults.Text));
            btnClose.IsEnabled(enabled);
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
            }
        }

        private void BtnManageConnections_Click()
        {
            var frm = new ConnectionsManager();
            frm.ShowDialog(Dialogs.ActiveWindow());
            ReloadCombos();
        }

        private void ReloadCombos()
        {
            var list = Util.Settings.Default.Connections.OrderBy(c => c.Name).ToList();
            cmbSource.ItemsSource = ItemsView.Create(list, c => c.Name);
            cmbTarget.ItemsSource = ItemsView.Create(list, c => c.Name);
        }

        private Util.StoredConnection GetSelected(ComboBox combo) => combo.SelectedItem as Util.StoredConnection;

        private void SelectComboById(ComboBox combo, Guid id)
        {
            var view = combo.ItemsSource as IItemsView;
            if (view == null) return;
            for (int i = 0; i < view.Count; i++)
            {
                if (view.GetItem(i) is Util.StoredConnection sc && sc.Id == id)
                {
                    combo.SelectedIndex = i;
                    return;
                }
            }
        }
    }
}
