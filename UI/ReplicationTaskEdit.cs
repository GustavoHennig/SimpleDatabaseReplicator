/**
 * Copyright 2006-2018 Gustavo Augusto Hennig
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 * http://www.apache.org/licenses/LICENSE-2.0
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
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using SimpleDatabaseReplicator.DB;
using SimpleDatabaseReplicator.Util;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Edits a replication task: connections, table mapping, global field filters and
    /// post-update/retrieve conditions.
    /// </summary>
    public class ReplicationTaskEdit : Window
    {
        private readonly ReplicationTaskInfo JobEditting;

        private readonly TextBox txtJobName = new();
        private readonly ComboBox cmbSourceConnection = new();
        private readonly ComboBox cmbDestinationConnection = new();
        private readonly TextBox txtTableFilter = new();
        private readonly TextBox txtEditField = new();
        private readonly MultiLineTextBox txtPostUpdate = new();
        private readonly MultiLineTextBox txtIgnoreCondition = new();

        private GridView lstTables;
        private ListBox lstExFields;
        private ListBox lstErros;

        /// <summary>
        /// Row view used by the tables grid: the TableInfo plus the destination mapping text.
        /// </summary>
        private sealed class TableRow
        {
            public TableInfo Source;
            public string DestinationText = "";
        }

        private readonly List<TableRow> tableRows = new();

        public ReplicationTaskEdit(ReplicationTaskInfo JobEditting)
        {
            this.JobEditting = JobEditting;

            lstTables = BuildTablesGrid();
            lstExFields = new ListBox().StretchHorizontal();
            lstErros = new ListBox().StretchHorizontal();

            txtPostUpdate.AcceptTab().Height(120);
            txtIgnoreCondition.AcceptTab().Height(120);

            this.Title("Replication Task")
                .Resizable(720, 620, 560, 480)
                .StartCenterScreen()
                .Content(
                    new DockPanel()
                        .Padding(12)
                        .Spacing(8)
                        .LastChildFill()
                        .Children(
                            BuildButtonRow().DockBottom(),

                            new StackPanel()
                                .Horizontal()
                                .Spacing(8)
                                .DockTop()
                                .Children(
                                    new Label().Text("Task Name").CenterVertical(),
                                    txtJobName.StretchHorizontal()),

                            new TabControl()
                                .TabItems(
                                    new TabItem().Header("Connections").Content(BuildConnectionsTab()),
                                    new TabItem().Header("Tables and Queries").Content(BuildTablesTab()),
                                    new TabItem().Header("Global field filters").Content(BuildExceptionsTab()),
                                    new TabItem().Header("Errors").Content(BuildErrorsTab()),
                                    new TabItem().Header("Others").Content(BuildOthersTab()))));

            LoadData();
        }

        private Element BuildButtonRow()
        {
            return new StackPanel()
                .Horizontal()
                .Spacing(8)
                .CenterHorizontal()
                .Children(
                    new Button().Content("_OK").Width(96).OnClick(BtnOk_Click),
                    new Button().Content("_Cancel").Width(96).OnClick(BtnCancelar_Click));
        }

        private UIElement BuildConnectionsTab()
        {
            var helpLink = new Label()
                .Text("Connection string examples: http://www.connectionstrings.com")
                .Foreground(Color.FromRgb(0x30, 0x70, 0xc0))
                .Cursor(CursorType.Hand)
                .OnMouseUp(_ =>
                {
                    try
                    {
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("http://www.connectionstrings.com") { UseShellExecute = true });
                    }
                    catch { }
                });

            return new DockPanel()
                .Padding(8)
                .Spacing(8)
                .LastChildFill()
                .Children(
                    helpLink.DockBottom(),

                    new SplitPanel()
                        .Vertical()
                        .First(BuildConnectionGroup("Source", cmbSourceConnection))
                        .Second(BuildConnectionGroup("Destination", cmbDestinationConnection))
                );
        }

        private UIElement BuildConnectionGroup(string title, ComboBox combo)
        {
            return new GroupBox()
                .Header(title)
                .Padding(8)
                .Content(
                    new DockPanel()
                        .Spacing(6)
                        .Children(
                            new Button().Content("_Manage connections...")
                                .Width(150)
                                .DockBottom()
                                .OnClick(BtnManageConnections_Click),
                            combo.StretchHorizontal()));
        }

        private UIElement BuildTablesTab()
        {
            return new Grid()
                .Columns("Auto,*,110")
                .Rows("Auto,*")
                .Spacing(8)
                .Padding(8)
                .Children(
                    new Label().Text("Search").GridPosition(0, 0).CenterVertical(),
                    txtTableFilter.StretchHorizontal().GridPosition(0, 1)
                        .OnTextChanged(_ => TxtTableFilter_TextChanged()),

                    lstTables.GridPosition(1, 0, 1, 2),

                    new StackPanel()
                        .Vertical()
                        .Spacing(6)
                        .GridPosition(1, 2)
                        .Children(
                            new Button().Content("_Refresh Tables from DB").OnClick(LnkRetrieveTables_LinkClicked),
                            new Button().Content("_Check All").OnClick(BtnSelectAll_Click),
                            new Button().Content("_Uncheck All").OnClick(BtnUnselect_Click),
                            new Button().Content("_Add...").OnClick(BtnAdd_Click),
                            new Button().Content("_Edit...").OnClick(BtnGraphMapping_Click),
                            new Button().Content("_Remove").OnClick(BtnRemove_Click),
                            new Button().Content("_Up").OnClick(BtnMoveUp_Click),
                            new Button().Content("_Down").OnClick(BtnMoveDown_Click)));
        }

        private UIElement BuildExceptionsTab()
        {
            return new DockPanel()
                .Padding(8)
                .Spacing(8)
                .LastChildFill()
                .Children(
                    new StackPanel()
                        .Horizontal()
                        .Spacing(8)
                        .DockBottom()
                        .Children(
                            txtEditField.StretchHorizontal(),
                            new Button().Content("_Add").Width(80).OnClick(BtnAddField_Click),
                            new Button().Content("_Remove").Width(80).OnClick(BtnRemoveField_Click)),
                    lstExFields);
        }

        private UIElement BuildErrorsTab()
        {
            return new DockPanel()
                .Padding(8)
                .Spacing(8)
                .LastChildFill()
                .Children(
                    new Button().Content("_Clear Errors").Width(120).DockBottom().OnClick(BtnLimparErros_Click),
                    lstErros);
        }

        private UIElement BuildOthersTab()
        {
            return new Grid()
                .Columns("Auto,*")
                .Rows("Auto,120,Auto,120,*")
                .Spacing(6)
                .Padding(8)
                .Children(
                    new Label().Text("PostUpdate").GridPosition(0, 0).CenterVertical(),
                    txtPostUpdate.GridPosition(1, 0, 1, 2),

                    new Label().Text("RetrieveDataCond").GridPosition(2, 0).CenterVertical(),
                    txtIgnoreCondition.GridPosition(3, 0, 1, 2));
        }

        private GridView BuildTablesGrid()
        {
            var grid = new GridView()
                .Columns(
                    new GridViewColumn<TableInfo>()
                        .Header("")
                        .Width(36)
                        .Template(
                            (ctx) => new CheckBox(),
                            (CheckBox cb, TableInfo table, int idx, TemplateContext tctx) =>
                            {
                                cb.IsChecked(table.Checked);
                                Action<bool?> handler = v => table.Checked = v == true;
                                cb.Tag = handler;
                                cb.OnCheckStateChanged(handler);
                            },
                            (CheckBox cb, TableInfo table, int idx, TemplateContext tctx) =>
                            {
                                if (cb.Tag is Action<bool?> handler)
                                {
                                    cb.CheckedChanged -= handler;
                                    cb.Tag = null;
                                }
                            }),
                    new GridViewColumn<TableInfo>()
                        .Header("Source table")
                        .StarWidth()
                        .Text(t => t.FormattedTableName),
                    new GridViewColumn<TableInfo>()
                        .Header("Destination table")
                        .StarWidth()
                        .Text(t => DestinationTextFor(t)));

            grid.ItemDoubleClicked += _ => BtnGraphMapping_Click();
            return grid;
        }

        private string DestinationTextFor(TableInfo source)
        {
            var row = tableRows.FirstOrDefault(r => ReferenceEquals(r.Source, source));
            return row?.DestinationText ?? "";
        }

        private void LoadData()
        {
            tableRows.Clear();
            foreach (var table in JobEditting.SourceTables)
            {
                tableRows.Add(new TableRow { Source = table });
            }
            RebindTables();

            var fields = JobEditting.IgnoreFields.ToList();
            lstExFields.ItemsSource = ItemsView.Create(fields);

            var errors = new List<string>();
            foreach (string erro in JobEditting.Errors)
            {
                errors.Add(erro);
            }
            lstErros.ItemsSource = ItemsView.Create(errors);

            ReloadConnectionsCombos();

            if (!string.IsNullOrWhiteSpace(JobEditting.SourceConnectionId) && Guid.TryParse(JobEditting.SourceConnectionId, out var srcId))
                SelectComboById(cmbSourceConnection, srcId);
            if (!string.IsNullOrWhiteSpace(JobEditting.DestinationConnectionId) && Guid.TryParse(JobEditting.DestinationConnectionId, out var dstId))
                SelectComboById(cmbDestinationConnection, dstId);

            txtJobName.Text = JobEditting.JobName;
            txtPostUpdate.Text = JobEditting.PostUpdateSQL;
            txtIgnoreCondition.Text = JobEditting.RetrieveDataCondition;
        }

        private void RebindTables()
        {
            lstTables.ItemsSource = ItemsView.Create(
                tableRows.Select(r => r.Source).ToList());
        }

        private void BtnAdd_Click()
        {
            AddTable();
        }

        private void AddTable()
        {
            TableInfo tableInfo = new TableInfo();

            if (StartGraphicMapping(tableInfo))
            {
                var newRow = new TableRow { Source = tableInfo };
                int selectedIndex = lstTables.SelectedIndex;
                if (selectedIndex >= 0 && selectedIndex < tableRows.Count)
                {
                    tableRows.Insert(selectedIndex, newRow);
                }
                else
                {
                    tableRows.Add(newRow);
                }
                RebindTables();
            }
        }

        private void BtnRemove_Click()
        {
            int selectedIndex = lstTables.SelectedIndex;
            if (selectedIndex >= 0 && selectedIndex < tableRows.Count)
            {
                tableRows.RemoveAt(selectedIndex);
                RebindTables();
            }
        }

        private void BtnLimparErros_Click()
        {
            lstErros.ItemsSource = ItemsView.Create(new List<string>());
        }

        private void AddField()
        {
            var fields = ReadList(lstExFields);
            var text = txtEditField.Text ?? "";
            if (lstExFields.SelectedIndex >= 0 && lstExFields.SelectedIndex < fields.Count)
            {
                fields.Insert(lstExFields.SelectedIndex, text);
            }
            else
            {
                fields.Add(text);
            }
            lstExFields.ItemsSource = ItemsView.Create(fields);
            txtEditField.Text = text;
        }

        private static List<string> ReadList(ListBox listBox)
        {
            var result = new List<string>();
            var view = listBox.ItemsSource;
            if (view != null)
            {
                for (int i = 0; i < view.Count; i++)
                {
                    result.Add(view.GetItem(i)?.ToString() ?? "");
                }
            }
            return result;
        }

        private void SaveChanges()
        {
            var src = GetSelectedConnection(cmbSourceConnection);
            var dst = GetSelectedConnection(cmbDestinationConnection);
            if (src != null)
            {
                JobEditting.SourceConnectionId = src.Id.ToString();
                JobEditting.ConnectionStringSource = src.ConnectionString;
                JobEditting.DbProviderSource = src.DbProvider;
            }
            if (dst != null)
            {
                JobEditting.DestinationConnectionId = dst.Id.ToString();
                JobEditting.ConnectionStringDestination = dst.ConnectionString;
                JobEditting.DbProviderDestination = dst.DbProvider;
            }

            JobEditting.SourceTables = tableRows.Select(r => r.Source).ToList();

            //TODO: Fill schema info at this point

            try
            {
                using (DbCon db = DbCon.Create(JobEditting.ConnectionStringSource, JobEditting.DbProviderSource))
                {
                    DbSchemaLoader.LoadTableInfoSchema(db, JobEditting.SourceTables.Where(w => w.Checked));
                }
            }
            catch (Exception)
            {
            }

            JobEditting.IgnoreFields.Clear();
            foreach (string item in ReadList(lstExFields))
            {
                JobEditting.IgnoreFields.Add(item);
            }

            JobEditting.JobName = txtJobName.Text;
            JobEditting.PostUpdateSQL = txtPostUpdate.Text;
            JobEditting.RetrieveDataCondition = txtIgnoreCondition.Text;

            if (!Settings.Default.ReplicationTasks.Contains(JobEditting))
            {
                Settings.Default.ReplicationTasks.Add(JobEditting);
            }

            Settings.Save();
        }

        private void BtnOk_Click()
        {
            SaveChanges();
            Close();
        }

        private void BtnCancelar_Click()
        {
            Close();
        }

        private void BtnAddField_Click() => AddField();

        private void BtnRemoveField_Click()
        {
            int index = lstExFields.SelectedIndex;
            if (index >= 0)
            {
                var fields = ReadList(lstExFields);
                if (index < fields.Count)
                {
                    fields.RemoveAt(index);
                    lstExFields.ItemsSource = ItemsView.Create(fields);
                }
            }
        }

        private void LnkRetrieveTables_LinkClicked()
        {
            try
            {
                List<TableInfo> tablesSource;
                var src = GetSelectedConnection(cmbSourceConnection);
                using (DbCon db = DbCon.Create(src.ConnectionString, src.DbProvider))
                    tablesSource = DbSchemaLoader.GetAllTables(db);

                List<TableInfo> tablesDestination;
                var dst = GetSelectedConnection(cmbDestinationConnection);
                using (DbCon db = DbCon.Create(dst.ConnectionString, dst.DbProvider))
                    tablesDestination = DbSchemaLoader.GetAllTables(db);

                PopulateListView(tablesSource, tablesDestination);
            }
            catch (Exception err)
            {
                Dialogs.ShowError(err.Message);
            }
        }

        public void PopulateListView(List<TableInfo> tablesSource, List<TableInfo> tablesDestination)
        {
            foreach (var tbSource in tablesSource)
            {
                if (!tableRows.Any(r => string.Equals(r.Source.FormattedTableName, tbSource.FormattedTableName, StringComparison.Ordinal)))
                {
                    tableRows.Add(new TableRow { Source = tbSource });
                }
            }

            foreach (var tb in tablesDestination)
            {
                var row = tableRows.FirstOrDefault(r =>
                    string.Equals(r.Source.FormattedTableName, tb.FormattedTableName, StringComparison.Ordinal));
                if (row != null)
                {
                    row.DestinationText = tb.FormattedTableName;
                    row.Source = tb;
                }
            }

            RebindTables();
        }

        private void BtnSelectAll_Click()
        {
            foreach (var row in tableRows)
            {
                row.Source.Checked = true;
            }
            RebindTables();
        }

        private void BtnUnselect_Click()
        {
            foreach (var row in tableRows)
            {
                row.Source.Checked = false;
            }
            RebindTables();
        }

        private void BtnGraphMapping_Click()
        {
            int selectedIndex = lstTables.SelectedIndex;
            if (selectedIndex >= 0 && selectedIndex < tableRows.Count)
            {
                StartGraphicMapping(tableRows[selectedIndex].Source);
            }
        }

        private bool StartGraphicMapping(TableInfo tableInfo)
        {
            ReplicationTableEdit graphicMapping = new ReplicationTableEdit();
            graphicMapping.SetTable(tableInfo);
            graphicMapping.ReplicationTaskInfo(JobEditting);
            graphicMapping.ShowDialog(Dialogs.ActiveWindow());
            return graphicMapping.Confirmed;
        }

        private void BtnMoveUp_Click()
        {
            int selectedIndex = lstTables.SelectedIndex;
            if (selectedIndex > 0 && selectedIndex < tableRows.Count)
            {
                var row = tableRows[selectedIndex];
                tableRows.RemoveAt(selectedIndex);
                tableRows.Insert(selectedIndex - 1, row);
                RebindTables();
                lstTables.SelectedIndex = selectedIndex - 1;
            }
        }

        private void BtnMoveDown_Click()
        {
            int selectedIndex = lstTables.SelectedIndex;
            if (selectedIndex >= 0 && selectedIndex < tableRows.Count - 1)
            {
                var row = tableRows[selectedIndex];
                tableRows.RemoveAt(selectedIndex);
                tableRows.Insert(selectedIndex + 1, row);
                RebindTables();
                lstTables.SelectedIndex = selectedIndex + 1;
            }
        }

        private void TxtTableFilter_TextChanged()
        {
            // With the MewUI grid, matching rows are highlighted by scrolling the first
            // matching row into view (the legacy implementation recolored matching rows).
            var filter = txtTableFilter.Text ?? "";
            if (string.IsNullOrEmpty(filter))
                return;

            int index = tableRows.FindIndex(r =>
                r.Source.FormattedTableName != null &&
                r.Source.FormattedTableName.Contains(filter, StringComparison.OrdinalIgnoreCase));
            if (index >= 0)
            {
                lstTables.SelectedIndex = index;
            }
        }

        private void ReloadConnectionsCombos()
        {
            var list = Settings.Default.Connections.OrderBy(c => c.Name).ToList();
            cmbSourceConnection.ItemsSource = ItemsView.Create(list, c => c.Name);
            cmbDestinationConnection.ItemsSource = ItemsView.Create(list, c => c.Name);
        }

        private void SelectComboById(ComboBox combo, Guid id)
        {
            var view = combo.ItemsSource as IItemsView;
            if (view == null) return;
            for (int i = 0; i < view.Count; i++)
            {
                if (view.GetItem(i) is StoredConnection sc && sc.Id == id)
                {
                    combo.SelectedIndex = i;
                    return;
                }
            }
        }

        private StoredConnection GetSelectedConnection(ComboBox combo)
        {
            return combo?.SelectedItem as StoredConnection;
        }

        private void BtnManageConnections_Click()
        {
            var frm = new ConnectionsManager();
            frm.ShowDialog(Dialogs.ActiveWindow());
            var selectedSource = GetSelectedConnection(cmbSourceConnection)?.Id;
            var selectedDestination = GetSelectedConnection(cmbDestinationConnection)?.Id;
            ReloadConnectionsCombos();
            if (selectedSource.HasValue) SelectComboById(cmbSourceConnection, selectedSource.Value);
            if (selectedDestination.HasValue) SelectComboById(cmbDestinationConnection, selectedDestination.Value);
        }
    }
}
