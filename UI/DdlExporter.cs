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
        private const string MonoFont = "Consolas";

        private readonly ComboBox cmbSource = new();
        private readonly CheckBox chkIncludeIndexes = new();
        private readonly CheckBox chkIncludeFks = new();
        private readonly CheckBox chkUseGuards = new();
        private readonly MultiLineTextBox rtbResults = new();
        private readonly Button btnLoad = new();
        private readonly Button btnGenerate = new();
        private readonly Button btnExport = new();
        private readonly Button btnCopy = new();
        private readonly Button manage = new();
        private bool busy;
        private readonly Label lblObjects = new();
        private readonly Label lblScript = new();
        private readonly Label emptyHint = new();
        private GridView lvObjects;

        /// <summary>Row view for the object list with a mutable checked flag.</summary>
        public sealed class ObjectRow
        {
            public string Name;
            public bool Checked = true;
        }

        private readonly List<ObjectRow> objectRows = new();

        public DdlExporter(StoredConnection source = null)
        {
            lvObjects = BuildObjectsGrid();

            chkIncludeIndexes.Content("Indexes").Check();
            chkIncludeFks.Content("Foreign keys").Check();
            chkUseGuards.Content("IF EXISTS guards");

            cmbSource.StretchHorizontal();
            cmbSource.Placeholder("Select the source…");

            rtbResults.IsReadOnly();
            rtbResults.FontFamily(MonoFont);
            rtbResults.Wrap(false);

            btnLoad.Content(Ui.WithIcon(Icons.Database, "Load tables"));
            btnLoad.OnClick(() => _ = LoadObjectsAsync());

            btnGenerate.Content(Ui.WithIcon(Icons.Script, "Generate script"));
            btnGenerate.OnClick(() => _ = GenerateAsync());
            btnGenerate.Disable();

            btnExport.Content(Ui.WithIcon(Icons.Export, "Export…"));
            btnExport.OnClick(ExportScript);
            btnExport.Disable();

            btnCopy.Content(Ui.WithIcon(Icons.Copy, "Copy"));
            btnCopy.OnClick(() => Application.Current.PlatformServices.Clipboard?.TrySetText(rtbResults.Text));
            btnCopy.Disable();

            lblObjects.Text("");
            lblScript.Text("");

            emptyHint.Text("Load the tables of the source, pick the ones to export and generate the script.");
            emptyHint.TextWrapping(TextWrapping.Wrap);

            var closeButton = Ui.DialogButton("Close", () => Close(), null);

            this.Title("DDL exporter")
                .Resizable(1000, 700, 760, 500)
                .Content(
                    new DockPanel()
                        .Padding(16)
                        .Spacing(12)
                        .Children(
                            BuildSourceRow().DockTop(),
                            BuildOptionsRow().DockTop(),
                            Ui.DialogFooter(closeButton).DockBottom(),
                            new Grid()
                                .Columns("*,16,3*")
                                .Children(
                                    BuildObjectsPane().GridPosition(0, 0),
                                    Ui.VerticalRule().GridPosition(0, 1),
                                    BuildScriptPane().GridPosition(0, 2))));

            ReloadCombos();
            SchemaCompare.SelectSaved(cmbSource, source?.Id.ToString());
            cmbSource.OnSelectionChanged(_ => ResetSource());
            chkIncludeIndexes.OnCheckStateChanged(_ => InvalidateScript());
            chkIncludeFks.OnCheckStateChanged(_ => InvalidateScript());
            chkUseGuards.OnCheckStateChanged(_ => InvalidateScript());
        }

        #region Layout

        private Element BuildSourceRow()
        {
            manage.Content(Ui.WithIcon(Icons.Plug, "Manage connections…"));
            manage.OnClick(() =>
            {
                var sourceId = SelectedSource?.Id.ToString();
                new ConnectionsManager().ShowDialog(this);
                ReloadCombos();
                SchemaCompare.SelectSaved(cmbSource, sourceId);
                ResetSource();
            });

            var comboHost = new DockPanel();
            comboHost.Children(manage.DockRight(), cmbSource);

            var stack = new StackPanel();
            stack.Vertical();
            stack.Spacing(4);
            stack.Children(Ui.Caption("Source connection"), comboHost);
            return stack;
        }

        private Element BuildOptionsRow()
        {
            var options = new StackPanel();
            options.Horizontal();
            options.Spacing(20);
            options.Children(chkIncludeIndexes, chkIncludeFks, chkUseGuards);

            var row = new DockPanel();
            row.Spacing(12);
            row.Children(new StackPanel().Horizontal().Spacing(8).Children(btnLoad, btnGenerate).DockRight(), options.CenterVertical());

            var header = Ui.SectionHeader("Script options", Ui.Hint("CREATE TABLE statements for the selected tables."));
            var panel = new StackPanel();
            panel.Vertical();
            panel.Spacing(10);
            panel.Children(header, row);
            return panel;
        }

        private Element BuildObjectsPane()
        {
            var content = new DockPanel();
            content.Spacing(8);
            content.Children(
                Ui.SectionHeader("Tables", lblObjects, Ui.Link("All", () => SetAll(true)), Ui.Link("None", () => SetAll(false))).DockTop(),
                lvObjects);

            return content;
        }

        private Element BuildScriptPane()
        {
            var content = new DockPanel();
            content.Spacing(8);
            content.Children(
                Ui.SectionHeader("Script", lblScript, btnCopy, btnExport).DockTop(),
                new Grid().Children(rtbResults, emptyHint.CenterHorizontal().CenterVertical().IsHitTestVisible(false)));

            return content;
        }

        private GridView BuildObjectsGrid()
        {
            var checkColumn = new GridViewColumn<ObjectRow>()
                .Header("")
                .Width(36)
                .Template(
                    (ctx) => new CheckBox(),
                    (CheckBox cb, ObjectRow row, int idx, TemplateContext tctx) =>
                    {
                        cb.IsChecked(row.Checked);
                        Action<bool?> handler = v => { row.Checked = v == true; MarkSelectionChanged(); };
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
                    });

            var grid = new GridView();
            grid.Columns(
                checkColumn,
                new GridViewColumn<ObjectRow>()
                    .Header("Table")
                    .StarWidth()
                    .Text(r => r.Name ?? ""));

            return grid;
        }

        #endregion

        #region Objects

        private void ReloadCombos()
        {
            var list = Settings.Default.Connections.OrderBy(c => c.Name).ToList();
            cmbSource.ItemsSource = ItemsView.Create(list, c => $"{c.Name}  ({c.DbProvider?.DisplayName})");
        }

        private StoredConnection SelectedSource => cmbSource.SelectedItem as StoredConnection;

        private void RebindObjects()
        {
            lvObjects.ItemsSource = ItemsView.Create(objectRows.ToList(), r => r.Name, r => r.Name);
            UpdateObjectCounts();
        }

        private void UpdateObjectCounts()
        {
            int selected = objectRows.Count(o => o.Checked);
            lblObjects.Text(objectRows.Count == 0 ? "" : $"{selected} of {objectRows.Count} selected");
        }

        private void MarkSelectionChanged()
        {
            UpdateObjectCounts();
            InvalidateScript();
            btnGenerate.IsEnabled(!busy && objectRows.Any(row => row.Checked));
        }

        private void SetAll(bool check)
        {
            if (busy)
                return;
            foreach (var row in objectRows)
                row.Checked = check;
            RebindObjects();
            MarkSelectionChanged();
        }

        private void ResetSource()
        {
            objectRows.Clear();
            RebindObjects();
            btnGenerate.Disable();
            InvalidateScript();
            lblScript.Text("");
        }

        private void InvalidateScript()
        {
            rtbResults.Text("");
            btnCopy.Disable();
            btnExport.Disable();
            emptyHint.IsVisible = true;
            if (!busy)
                lblScript.Text("");
        }

        private void SetBusy(bool isBusy, string status)
        {
            busy = isBusy;
            cmbSource.IsEnabled(!busy);
            manage.IsEnabled(!busy);
            lvObjects.IsEnabled(!busy);
            chkIncludeIndexes.IsEnabled(!busy);
            chkIncludeFks.IsEnabled(!busy);
            chkUseGuards.IsEnabled(!busy);
            btnLoad.IsEnabled(!busy);
            btnGenerate.IsEnabled(!busy && objectRows.Any(row => row.Checked));
            lblScript.Text(status);
        }

        private async Task LoadObjectsAsync()
        {
            var src = SelectedSource;
            if (src == null)
            {
                Dialogs.Show("Select a source connection.");
                return;
            }

            ResetSource();
            SetBusy(true, $"Reading the tables of '{src.Name}'…");
            try
            {
                var tables = await Task.Run(() =>
                {
                    using var db = DbCon.Create(src.ConnectionString, src.DbProvider);
                    return DbSchemaLoader.GetAllTables(db)
                        .Select(t => t.FormattedTableName)
                        .Where(n => !string.IsNullOrEmpty(n))
                        .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase)
                        .ToList();
                });

                foreach (var name in tables)
                    objectRows.Add(new ObjectRow { Name = name });
                RebindObjects();

                SetBusy(false, tables.Count == 0 ? "The source has no tables." : "");
            }
            catch (Exception ex)
            {
                SetBusy(false, "");
                Dialogs.ShowError(ex.Message);
            }
        }

        private async Task GenerateAsync()
        {
            var src = SelectedSource;
            if (src == null)
            {
                Dialogs.Show("Select a source connection.");
                return;
            }

            var selected = objectRows.Where(o => o.Checked).Select(o => o.Name).ToList();
            if (selected.Count == 0)
            {
                Dialogs.Show("Select at least one table.");
                return;
            }

            var options = new CompareOptions
            {
                IncludeIndexes = chkIncludeIndexes.IsChecked == true,
                IncludeForeignKeys = chkIncludeFks.IsChecked == true,
                UseIfExistsGuards = chkUseGuards.IsChecked == true
            };

            InvalidateScript();
            SetBusy(true, $"Generating the script for {selected.Count} table(s)…");
            try
            {
                var ddl = await Task.Run(() =>
                {
                    using var db = DbCon.Create(src.ConnectionString, src.DbProvider);
                    var context = new SimpleDatabaseReplicator.DB.SchemaCompare.Ddl.DdlContext(
                        db.DbConnectionInfo.DbType, options.IncludeIndexes, options.IncludeForeignKeys, true, options.UseIfExistsGuards);

                    if (db.DbConnectionInfo.DbType is PostgresDbType)
                    {
                        return SimpleDatabaseReplicator.DB.SchemaCompare.Ddl.DdlEmitter.EmitCreateTables(
                            context,
                            DatabaseSchema.Load(db, includePartitions: false),
                            selected,
                            new SimpleDatabaseReplicator.DB.SchemaCompare.Ddl.PostgresDdlProvider());
                    }

                    if (db.DbConnectionInfo.DbType is SqLiteDbType)
                    {
                        return SimpleDatabaseReplicator.DB.SchemaCompare.Ddl.DdlEmitter.EmitCreateTables(
                            context,
                            DatabaseSchema.Load(db, includePartitions: false),
                            selected,
                            new SimpleDatabaseReplicator.DB.SchemaCompare.Ddl.SqliteDdlProvider());
                    }

                    var full = DatabaseSchema.Load(db, includePartitions: false);
                    var subset = new DatabaseSchema(db.DbConnectionInfo.DbType);
                    foreach (var kv in full.Tables)
                        if (selected.Contains(kv.Key))
                            subset.Tables[kv.Key] = kv.Value;

                    var emptyTarget = new DatabaseSchema(db.DbConnectionInfo.DbType);
                    var diffs = SchemaComparer.Compare(subset, emptyTarget, options);
                    return DdlGenerator.Generate(subset, emptyTarget, diffs, options);
                });

                rtbResults.Text(ddl ?? "");
                emptyHint.IsVisible = false;
                btnExport.Enable();
                btnCopy.Enable();
                SetBusy(false, $"{selected.Count} table(s) included.");
            }
            catch (Exception ex)
            {
                SetBusy(false, "The script could not be generated.");
                Dialogs.ShowError(ex.Message);
            }
        }

        private void ExportScript()
        {
            var file = FileDialog.SaveFile(new SaveFileDialogOptions
            {
                Title = "Save DDL Script",
                FileName = "schema.sql",
                Filters = new[] { new FileFilter("SQL Files (*.sql)", "*.sql"), new FileFilter("All Files (*.*)", "*.*") }
            });
            if (file != null && !string.IsNullOrEmpty(rtbResults.Text))
            {
                System.IO.File.WriteAllText(file, rtbResults.Text);
                lblScript.Text($"Script saved to {file}");
            }
        }

        #endregion
    }
}
