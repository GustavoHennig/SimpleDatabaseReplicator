using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using SimpleDatabaseReplicator.DB;
using SimpleDatabaseReplicator.DB.SchemaCompare;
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
        private readonly WindowOperation operation;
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
            operation = new WindowOperation(this);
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
            Ui.SelectConnection(cmbSource, source?.Id);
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
                var selected = SelectedSource;
                new ConnectionsManager().ShowDialog(this);
                ReloadCombos();
                Ui.SelectConnection(cmbSource, selected?.Id);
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

        private Task LoadObjectsAsync()
        {
            if (operation.IsRunning)
                return Task.CompletedTask;

            var src = SelectedSource;
            if (src == null)
            {
                Dialogs.Show("Select a source connection.");
                return Task.CompletedTask;
            }

            ResetSource();
            return operation.RunAsync(
                token =>
                {
                    SetBusy(true, $"Reading the tables of '{src.Name}'…");
                    return Task.Run(() =>
                    {
                        using var db = DbCon.Create(src.ConnectionString, src.DbProvider);
                        return DbSchemaLoader.GetAllTables(db, token)
                            .Select(table => table.FormattedTableName)
                            .Where(name => !string.IsNullOrEmpty(name))
                            .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase)
                            .ToList();
                    }, token);
                },
                tables =>
                {
                    foreach (var name in tables)
                        objectRows.Add(new ObjectRow { Name = name });
                    RebindObjects();
                    lblScript.Text(tables.Count == 0 ? "The source has no tables." : "");
                },
                error =>
                {
                    lblScript.Text("The tables could not be loaded.");
                    Dialogs.ShowError(error.Message);
                },
                () => SetBusy(false, lblScript.Text));
        }

        private Task GenerateAsync()
        {
            if (operation.IsRunning)
                return Task.CompletedTask;

            var src = SelectedSource;
            if (src == null)
            {
                Dialogs.Show("Select a source connection.");
                return Task.CompletedTask;
            }

            var selected = objectRows.Where(o => o.Checked).Select(o => o.Name).ToList();
            if (selected.Count == 0)
            {
                Dialogs.Show("Select at least one table.");
                return Task.CompletedTask;
            }

            var options = new CompareOptions
            {
                IncludeIndexes = chkIncludeIndexes.IsChecked == true,
                IncludeForeignKeys = chkIncludeFks.IsChecked == true,
                UseIfExistsGuards = chkUseGuards.IsChecked == true
            };

            InvalidateScript();
            return operation.RunAsync(
                token =>
                {
                    SetBusy(true, $"Generating the script for {selected.Count} table(s)…");
                    return Task.Run(() =>
                    {
                        using var db = DbCon.Create(src.ConnectionString, src.DbProvider);
                        var schema = DatabaseSchema.Load(db, includePartitions: true, cancellationToken: token);
                        return DdlGenerator.ForExport(schema, selected, options, token);
                    }, token);
                },
                ddl =>
                {
                    rtbResults.Text(ddl.Text);
                    emptyHint.IsVisible = false;
                    btnExport.Enable();
                    btnCopy.Enable();
                    lblScript.Text(ddl.ManualSteps == 0
                        ? $"{selected.Count} table(s) included."
                        : $"{ddl.ManualSteps} item(s) require manual review.");
                },
                error =>
                {
                    lblScript.Text("The script could not be generated.");
                    Dialogs.ShowError(error.Message);
                },
                () => SetBusy(false, lblScript.Text));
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
