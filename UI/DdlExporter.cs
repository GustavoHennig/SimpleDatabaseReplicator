using System;
using System.Linq;
using System.Windows.Forms;
using SimpleDatabaseReplicator.UI.Base;
using SimpleDatabaseReplicator.DB;
using SimpleDatabaseReplicator.DB.SchemaCompare;
using SimpleDatabaseReplicator.SQL.Databases;

namespace SimpleDatabaseReplicator.UI
{
    public partial class DdlExporter : BaseForm
    {
        public DdlExporter()
        {
            InitializeComponent();
            ReloadCombos();
            AdjustObjectsColumn();
        }

        private void SafeUI(Action action)
        {
            try { action(); }
            catch (Exception ex) { try { MessageBox.Show(ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error); } catch { } }
        }

        private void ReloadCombos()
        {
            var list = Util.Settings.Default.Connections.OrderBy(c => c.Name).ToList();
            cmbSource.DataSource = list.ToList();
            cmbSource.DisplayMember = nameof(Util.StoredConnection.Name);
            cmbSource.ValueMember = nameof(Util.StoredConnection.Id);
        }

        private void btnLoadObjects_Click(object sender, EventArgs e)
        {
            SafeUI(() =>
            {
                lvObjects.Items.Clear();
                var src = cmbSource.SelectedItem as Util.StoredConnection;
                if (src == null) { MessageBox.Show("Select a source connection."); return; }
                using var db = DbCon.Create(src.ConnectionString, src.DbProvider);
                var tables = DbSchemaLoader.GetAllTables(db).OrderBy(t => t.FormattedTableName).ToList();
                foreach (var t in tables)
                    lvObjects.Items.Add(new ListViewItem(t.FormattedTableName) { Checked = true });
                AdjustObjectsColumn();
            });
        }

        private void SetAll(bool check)
        {
            foreach (ListViewItem it in lvObjects.Items) it.Checked = check;
        }

        private async void btnGenerate_Click(object sender, EventArgs e)
        {
            SafeUI(async () =>
            {
                rtbResults.Clear();
                var src = cmbSource.SelectedItem as Util.StoredConnection;
                if (src == null) { MessageBox.Show("Select a source connection."); return; }
                var selected = lvObjects.CheckedItems.Cast<ListViewItem>().Select(o => o.Text).ToList();
                if (selected.Count == 0) { MessageBox.Show("Select at least one table."); return; }

                using var db = DbCon.Create(src.ConnectionString, src.DbProvider);
                string ddl;
                if (db.DbConnectionInfo.DbType is PostgresDbType)
                {
                    ddl = SimpleDatabaseReplicator.DB.SchemaCompare.Ddl.DdlEmitter.EmitCreateTables(
                        new SimpleDatabaseReplicator.DB.SchemaCompare.Ddl.DdlContext(db.DbConnectionInfo.DbType, chkIncludeIndexes.Checked, chkIncludeFks.Checked, true, chkUseGuards.Checked),
                        SimpleDatabaseReplicator.DB.SchemaCompare.DatabaseSchema.Load(db, includePartitions:false),
                        selected,
                        new SimpleDatabaseReplicator.DB.SchemaCompare.Ddl.PostgresDdlProvider());
                }
                else if (db.DbConnectionInfo.DbType is SqLiteDbType)
                {
                    ddl = SimpleDatabaseReplicator.DB.SchemaCompare.Ddl.DdlEmitter.EmitCreateTables(
                        new SimpleDatabaseReplicator.DB.SchemaCompare.Ddl.DdlContext(db.DbConnectionInfo.DbType, chkIncludeIndexes.Checked, chkIncludeFks.Checked, true, chkUseGuards.Checked),
                        SimpleDatabaseReplicator.DB.SchemaCompare.DatabaseSchema.Load(db, includePartitions:false),
                        selected,
                        new SimpleDatabaseReplicator.DB.SchemaCompare.Ddl.SqliteDdlProvider());
                }
                else
                {
                    var options = new CompareOptions { IncludeIndexes = chkIncludeIndexes.Checked, IncludeForeignKeys = chkIncludeFks.Checked, UseIfExistsGuards = chkUseGuards.Checked };
                    ddl = await System.Threading.Tasks.Task.Run(() =>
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
            });
        }

        private void btnExport_Click(object sender, EventArgs e)
        {
            SafeUI(() =>
            {
                using SaveFileDialog sfd = new SaveFileDialog();
                sfd.Title = "Save DDL Script";
                sfd.Filter = "SQL Files (*.sql)|*.sql|All Files (*.*)|*.*";
                if (sfd.ShowDialog(this) == DialogResult.OK)
                    System.IO.File.WriteAllText(sfd.FileName, rtbResults.Text);
            });
        }

        private void btnManageConnections_Click(object sender, EventArgs e)
        {
            SafeUI(() =>
            {
                using (var frm = new ConnectionsManager())
                {
                    frm.StartPosition = FormStartPosition.CenterParent;
                    frm.ShowDialog(this);
                }
                ReloadCombos();
            });
        }

        private void lvObjects_KeyDown(object sender, KeyEventArgs e)
        {
            SafeUI(() =>
            {
                if (e.KeyCode == Keys.Space)
                {
                    if (lvObjects.SelectedItems.Count > 0)
                    {
                        bool allChecked = true;
                        foreach (ListViewItem it in lvObjects.SelectedItems)
                            if (!it.Checked) { allChecked = false; break; }
                        bool newVal = !allChecked;
                        foreach (ListViewItem it in lvObjects.SelectedItems)
                            it.Checked = newVal;
                    }
                    else if (lvObjects.FocusedItem != null)
                    {
                        lvObjects.FocusedItem.Checked = !lvObjects.FocusedItem.Checked;
                    }
                    e.Handled = true;
                }
            });
        }

        private void lvObjects_Resize(object sender, EventArgs e)
        {
            SafeUI(AdjustObjectsColumn);
        }

        private void AdjustObjectsColumn()
        {
            if (lvObjects.Columns.Count > 0)
            {
                int w = lvObjects.ClientSize.Width - 6;
                if (w < 50) w = 50;
                lvObjects.Columns[0].Width = w;
            }
        }

        private void btnSelectAll_Click(object sender, EventArgs e) => SafeUI(() => SetAll(true));
        private void btnUnselectAll_Click(object sender, EventArgs e) => SafeUI(() => SetAll(false));
        private void btnCopy_Click(object sender, EventArgs e) => SafeUI(() => { if (!string.IsNullOrEmpty(this.rtbResults.Text)) Clipboard.SetText(this.rtbResults.Text); });
        private void btnClose_Click(object sender, EventArgs e) => SafeUI(() => this.Close());

    }
}


