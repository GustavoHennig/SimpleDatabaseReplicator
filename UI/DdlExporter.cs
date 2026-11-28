using System;
using System.Collections.Generic;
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
    /// Generates CREATE TABLE DDL scripts from the selected tables of a source connection.
    /// </summary>
    public class DdlExporter : Window
    {
        private readonly ComboBox cmbSource = new();
        private readonly CheckBox chkIncludeIndexes = new();
        private readonly CheckBox chkIncludeFks = new();
        private readonly CheckBox chkUseGuards = new();
        private readonly MultiLineTextBox rtbResults = new();
        private GridView lvObjects;

        /// <summary>Row view for the object list with a mutable checked flag.</summary>
        public sealed class ObjectRow
        {
            public string Name;
            public bool Checked = true;
        }

        private readonly List<ObjectRow> objectRows = new();

        public DdlExporter()
        {
            lvObjects = BuildObjectsGrid();

            chkIncludeIndexes.Content("Include indexes").Check();
            chkIncludeFks.Content("Include foreign keys").Check();
            chkUseGuards.Content("Use IF EXISTS guards").Check();

            rtbResults.IsReadOnly().AcceptTab(false);

            this.Title("DDL Exporter")
                .Resizable(880, 620, 640, 460)
                .StartCenterScreen()
                .Content(
                    new DockPanel()
                        .Padding(12)
                        .Spacing(8)
                        .LastChildFill()
                        .Children(
                            BuildButtonRow().DockBottom(),

                            new Grid()
                                .Columns("Auto,*,Auto,Auto,Auto,Auto,Auto,Auto")
                                .Rows("Auto,220,*")
                                .Spacing(8)
                                .Children(
                                    new Label().Text("Source:").GridPosition(0, 0).CenterVertical(),
                                    cmbSource.StretchHorizontal().GridPosition(0, 1),
                                    new Button().Content("_Load Objects").GridPosition(0, 2).OnClick(BtnLoadObjects_Click),
                                    new Button().Content("_Generate").GridPosition(0, 3).OnClick(() => _ = BtnGenerate_Click()),
                                    new Button().Content("_Check All").GridPosition(0, 4).OnClick(() => SetAll(true)),
                                    new Button().Content("_Uncheck All").GridPosition(0, 5).OnClick(() => SetAll(false)),
                                    new Button().Content("_Copy").GridPosition(0, 6).OnClick(BtnCopy_Click),
                                    new Button().Content("_Manage connections...").GridPosition(0, 7).OnClick(BtnManageConnections_Click),

                                    chkIncludeIndexes.GridPosition(1, 0, 1, 2),
                                    chkIncludeFks.GridPosition(1, 2),
                                    chkUseGuards.GridPosition(1, 3),

                                    lvObjects.GridPosition(2, 0, 1, 4),
                                    rtbResults.GridPosition(2, 4, 1, 4))));

            ReloadCombos();
        }

        private Element BuildButtonRow()
        {
            return new StackPanel()
                .Horizontal()
                .Spacing(8)
                .CenterHorizontal()
                .Children(
                    new Button().Content("_Export...").Width(110).OnClick(BtnExport_Click),
                    new Button().Content("_Close").Width(96).OnClick(Close));
        }

        private GridView BuildObjectsGrid()
        {
            return new GridView()
                .Columns(
                    new GridViewColumn<ObjectRow>()
                        .Header("")
                        .Width(36)
                        .Template(
                            (ctx) => new CheckBox(),
                            (CheckBox cb, ObjectRow row, int idx, TemplateContext tctx) =>
                            {
                                cb.IsChecked(row.Checked);
                                Action<bool?> handler = v => row.Checked = v == true;
                                cb.Tag = handler;
                                cb.OnCheckStateChanged(handler);
                            },
                            (CheckBox cb, ObjectRow row, int idx, TemplateContext tctx) =>
                            {
                                if (cb.Tag is Action<bool?> handler)
                                {
                                    cb.CheckedChanged -= handler;
                                    cb.Tag = null;
                                }
                            }),
                    new GridViewColumn<ObjectRow>()
                        .Header("Object")
                        .StarWidth()
                        .Text(r => r.Name));
        }

        private void SafeUI(Action action)
        {
            try { action(); }
            catch (Exception ex) { try { Dialogs.ShowError(ex.Message); } catch { } }
        }

        private void ReloadCombos()
        {
            var list = Util.Settings.Default.Connections.OrderBy(c => c.Name).ToList();
            cmbSource.ItemsSource = ItemsView.Create(list, c => c.Name);
        }

        private void BtnLoadObjects_Click()
        {
            SafeUI(() =>
            {
                objectRows.Clear();
                var src = cmbSource.SelectedItem as Util.StoredConnection;
                if (src == null) { Dialogs.Show("Select a source connection."); return; }
                using var db = DbCon.Create(src.ConnectionString, src.DbProvider);
                var tables = DbSchemaLoader.GetAllTables(db).OrderBy(t => t.FormattedTableName).ToList();
                foreach (var t in tables)
                    objectRows.Add(new ObjectRow { Name = t.FormattedTableName, Checked = true });
                RebindObjects();
            });
        }

        private void RebindObjects()
        {
            lvObjects.ItemsSource = ItemsView.Create(objectRows.ToList());
        }

        private void SetAll(bool check)
        {
            foreach (var row in objectRows) row.Checked = check;
            RebindObjects();
        }

        private async Task BtnGenerate_Click()
        {
            try
            {
                rtbResults.Text = "";
                var src = cmbSource.SelectedItem as Util.StoredConnection;
                if (src == null) { Dialogs.Show("Select a source connection."); return; }
                var selected = objectRows.Where(o => o.Checked).Select(o => o.Name).ToList();
                if (selected.Count == 0) { Dialogs.Show("Select at least one table."); return; }

                using var db = DbCon.Create(src.ConnectionString, src.DbProvider);
                string ddl;
                if (db.DbConnectionInfo.DbType is PostgresDbType)
                {
                    ddl = SimpleDatabaseReplicator.DB.SchemaCompare.Ddl.DdlEmitter.EmitCreateTables(
                        new SimpleDatabaseReplicator.DB.SchemaCompare.Ddl.DdlContext(db.DbConnectionInfo.DbType, chkIncludeIndexes.IsChecked == true, chkIncludeFks.IsChecked == true, true, chkUseGuards.IsChecked == true),
                        SimpleDatabaseReplicator.DB.SchemaCompare.DatabaseSchema.Load(db, includePartitions: false),
                        selected,
                        new SimpleDatabaseReplicator.DB.SchemaCompare.Ddl.PostgresDdlProvider());
                }
                else if (db.DbConnectionInfo.DbType is SqLiteDbType)
                {
                    ddl = SimpleDatabaseReplicator.DB.SchemaCompare.Ddl.DdlEmitter.EmitCreateTables(
                        new SimpleDatabaseReplicator.DB.SchemaCompare.Ddl.DdlContext(db.DbConnectionInfo.DbType, chkIncludeIndexes.IsChecked == true, chkIncludeFks.IsChecked == true, true, chkUseGuards.IsChecked == true),
                        SimpleDatabaseReplicator.DB.SchemaCompare.DatabaseSchema.Load(db, includePartitions: false),
                        selected,
                        new SimpleDatabaseReplicator.DB.SchemaCompare.Ddl.SqliteDdlProvider());
                }
                else
                {
                    var options = new CompareOptions { IncludeIndexes = chkIncludeIndexes.IsChecked == true, IncludeForeignKeys = chkIncludeFks.IsChecked == true, UseIfExistsGuards = chkUseGuards.IsChecked == true };
                    ddl = await Task.Run(() =>
                    {
                        var full = DatabaseSchema.Load(db, includePartitions: false);
                        var subset = new DatabaseSchema(db.DbConnectionInfo.DbType);
                        foreach (var kv in full.Tables) if (selected.Contains(kv.Key)) subset.Tables[kv.Key] = kv.Value;
                        var emptyTarget = new DatabaseSchema(db.DbConnectionInfo.DbType);
                        var diffs = SchemaComparer.Compare(subset, emptyTarget, options);
                        return DdlGenerator.Generate(subset, emptyTarget, diffs, options);
                    });
                }
                rtbResults.Text = ddl;
            }
            catch (Exception ex)
            {
                try { Dialogs.ShowError(ex.Message); } catch { }
            }
        }

        private void BtnExport_Click()
        {
            SafeUI(() =>
            {
                var file = FileDialog.SaveFile(new SaveFileDialogOptions
                {
                    Title = "Save DDL Script",
                    Filters = new[] { new FileFilter("SQL Files (*.sql)", "*.sql"), new FileFilter("All Files (*.*)", "*.*") }
                });
                if (file != null)
                    System.IO.File.WriteAllText(file, rtbResults.Text);
            });
        }

        private void BtnManageConnections_Click()
        {
            SafeUI(() =>
            {
                var frm = new ConnectionsManager();
                frm.ShowDialog(Dialogs.ActiveWindow());
                ReloadCombos();
            });
        }

        private void BtnCopy_Click()
        {
            SafeUI(() =>
            {
                if (!string.IsNullOrEmpty(rtbResults.Text))
                {
                    Application.Current.PlatformServices.Clipboard?.TrySetText(rtbResults.Text);
                }
            });
        }
    }
}
