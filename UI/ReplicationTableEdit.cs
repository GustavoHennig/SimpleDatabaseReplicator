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
using static SimpleDatabaseReplicator.TableInfo;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Edits the replication settings of a single table: sync mode, batching, key columns and
    /// the replicated column set. The legacy PropertyGrid is replaced by explicit editors
    /// covering exactly the TableInfo properties this dialog manages.
    /// </summary>
    public class ReplicationTableEdit : Window
    {
        private TableInfo tableSyncInfo;
        private ReplicationTaskInfo replicationTaskInfo;

        private readonly TextBox txtTableName = new();
        private readonly TextBox txtColumnKey = new();
        private readonly TextBox txtColumnOrderBy = new();
        private readonly TextBox txtBatchSize = new();
        private readonly ComboBox cmbSyncMode = new();
        private readonly Label lnkLoadSchema = new();
        private GridView lvwColumnsDetails;

        private static readonly string[] SyncModeNames =
        {
            "All at once (entire table in memory)",
            "By Id range",
            "By Limit/Offset"
        };

        public ReplicationTableEdit()
        {
            cmbSyncMode = new ComboBox()
                .Items(SyncModeNames)
                .StretchHorizontal()
                .OnSelectionChanged(_ => CmbSyncMode_SelectedIndexChanged());

            lnkLoadSchema = new Label()
                .Text("Load Schema")
                .Foreground(Color.FromRgb(0x30, 0x70, 0xc0))
                .Cursor(CursorType.Hand)
                .OnMouseUp(_ => LnkLoadSchema_LinkClicked());

            lvwColumnsDetails = BuildColumnsGrid();

            this.Title("Table replication settings")
                .Resizable(640, 560, 480, 420)
                .StartCenterScreen()
                .Content(
                    new DockPanel()
                        .Padding(12)
                        .Spacing(10)
                        .LastChildFill()
                        .Children(
                            BuildButtonRow().DockBottom(),

                            new ScrollViewer()
                                .VerticalScroll(ScrollMode.Auto)
                                .Content(
                                    new StackPanel()
                                        .Vertical()
                                        .Spacing(8)
                                        .Children(
                                            new Grid()
                                                .Columns("Auto,*,Auto")
                                                .Rows("Auto,Auto,Auto,Auto,Auto")
                                                .Spacing(6)
                                                .Children(
                                                    new Label().Text("Table name:").GridPosition(0, 0).CenterVertical(),
                                                    txtTableName.StretchHorizontal().GridPosition(0, 1),
                                                    lnkLoadSchema.GridPosition(0, 2).CenterVertical(),

                                                    new Label().Text("Sync mode:").GridPosition(1, 0).CenterVertical(),
                                                    cmbSyncMode.GridPosition(1, 1, 1, 2),

                                                    new Label().Text("Batch size:").GridPosition(2, 0).CenterVertical(),
                                                    txtBatchSize.StretchHorizontal().GridPosition(2, 1),

                                                    new Label().Text("Column Key:").GridPosition(3, 0).CenterVertical(),
                                                    txtColumnKey.StretchHorizontal().GridPosition(3, 1),

                                                    new Label().Text("Column Order By:").GridPosition(4, 0).CenterVertical(),
                                                    txtColumnOrderBy.StretchHorizontal().GridPosition(4, 1)),

                                            new Label().Text("Columns list").SemiBold(),
                                            lvwColumnsDetails
                                                .StretchHorizontal()
                                                .StretchVertical()
                                                .Height(260)
                                        ))
                        ));

            this.OnLoaded(() => GraphicMapping_Load());
        }

        private Element BuildButtonRow()
        {
            return new StackPanel()
                .Horizontal()
                .Spacing(8)
                .CenterHorizontal()
                .Children(
                    new Button().Content("_OK").Width(96).OnClick(BtnOk_Click),
                    new Button().Content("_Cancel").Width(96).OnClick(BtnCancel_Click));
        }

        private GridView BuildColumnsGrid()
        {
            return new GridView()
                .Columns(
                    new GridViewColumn<TableColumn>()
                        .Header("")
                        .Width(36)
                        .Template(
                            (ctx) => new CheckBox(),
                            (CheckBox cb, TableColumn col, int idx, TemplateContext tctx) =>
                            {
                                cb.IsChecked(col.Checked);
                                Action<bool?> handler = v => col.Checked = v == true;
                                cb.Tag = handler;
                                cb.OnCheckStateChanged(handler);
                            },
                            (CheckBox cb, TableColumn col, int idx, TemplateContext tctx) =>
                            {
                                if (cb.Tag is Action<bool?> handler)
                                {
                                    cb.CheckedChanged -= handler;
                                    cb.Tag = null;
                                }
                            }),
                    new GridViewColumn<TableColumn>()
                        .Header("Name")
                        .StarWidth(2)
                        .Text(c => c.Name),
                    new GridViewColumn<TableColumn>()
                        .Header("Type")
                        .StarWidth(1)
                        .Text(c => c.TypeName),
                    new GridViewColumn<TableColumn>()
                        .Header("DB Type")
                        .StarWidth(1)
                        .Text(c => c.DbTypeName),
                    new GridViewColumn<TableColumn>()
                        .Header("PK")
                        .Width(50)
                        .Text(c => c.IsKey ? "PK" : ""));
        }

        internal void SetTable(TableInfo tableSyncInfo)
        {
            this.tableSyncInfo = tableSyncInfo;
        }

        internal void ReplicationTaskInfo(ReplicationTaskInfo jobEditting)
        {
            replicationTaskInfo = jobEditting;
        }

        private void GraphicMapping_Load()
        {
            if (!tableSyncInfo.IsSchemaLoaded)
            {
                LoadSchema();
            }

            txtColumnKey.Text = tableSyncInfo.ColumnKeyName;
            txtTableName.Text = tableSyncInfo.TableName;
            cmbSyncMode.SelectedIndex = (int)tableSyncInfo.SynchronizationMode;
            txtBatchSize.Text = tableSyncInfo.SyncRangeSize.ToString();
            txtColumnOrderBy.Text = tableSyncInfo.ColumnOrderByName;

            LoadColumnsList();
        }

        private void BtnOk_Click()
        {
            try
            {
                SyncMode syncMode = (SyncMode)cmbSyncMode.SelectedIndex;

                if (syncMode == SyncMode.ByIdRange || syncMode == SyncMode.ByLimitOffset)
                {
                    if (int.TryParse(txtBatchSize.Text, out int idRangeSize) && idRangeSize > 0)
                    {
                        tableSyncInfo.SyncRangeSize = idRangeSize;
                    }
                    else
                    {
                        throw new ApplicationException("Invalid Batch Size");
                    }

                    if (string.IsNullOrEmpty(txtColumnKey.Text))
                    {
                        txtColumnKey.Focus();
                        throw new ApplicationException("Column Key is required for this mode");
                    }
                }

                if (syncMode == SyncMode.ByLimitOffset && string.IsNullOrEmpty(txtColumnOrderBy.Text))
                {
                    txtColumnOrderBy.Focus();
                    throw new ApplicationException("Column Order By is required for ByLimitOffset mode");
                }

                tableSyncInfo.SynchronizationMode = syncMode;
                tableSyncInfo.ColumnKeyName = txtColumnKey.Text;
                tableSyncInfo.ColumnOrderByName = txtColumnOrderBy.Text;

                List<TableColumn> checkedList = GetCheckedItems().ToList();

                foreach (var v in checkedList)
                    v.Checked = true;

                foreach (var v in tableSyncInfo.Columns.Except(checkedList))
                    v.Checked = false;

                tableSyncInfo.TableName = txtTableName.Text;
                Confirmed = true;
                Close();
            }
            catch (Exception ex)
            {
                Dialogs.ShowError(ex.Message);
            }
        }

        /// <summary>
        /// Whether the dialog finished with OK.
        /// </summary>
        public bool Confirmed { get; private set; }

        private IEnumerable<TableColumn> GetCheckedItems()
        {
            foreach (var col in tableSyncInfo.Columns)
            {
                if (col.Checked)
                {
                    yield return col;
                }
            }
        }

        private void BtnCancel_Click()
        {
            Close();
        }

        private void LnkLoadSchema_LinkClicked()
        {
            tableSyncInfo.TableName = txtTableName.Text;
            LoadSchema();
            LoadColumnsList();
        }

        private void LoadColumnsList()
        {
            lvwColumnsDetails.ItemsSource = ItemsView.Create(tableSyncInfo.Columns.ToList());
        }

        private void LoadSchema()
        {
            try
            {
                lnkLoadSchema.Text = "Load Schema (...)";
                using (DbCon db = DbCon.Create(replicationTaskInfo.ConnectionStringSource, replicationTaskInfo.DbProviderSource))
                {
                    DbSchemaLoader.LoadTableInfoSchema(db, tableSyncInfo);
                }
                txtColumnKey.Text = string.Join(",", tableSyncInfo.Keys);

                lnkLoadSchema.Text = "Load Schema (ok)";
            }
            catch (Exception)
            {
                lnkLoadSchema.Text = "Load Schema (failed)";
            }
        }

        private void CmbSyncMode_SelectedIndexChanged()
        {
            // The old form enabled/disabled fields by mode; batching/key stay available so the
            // user can pre-configure them before switching modes.
        }
    }
}
