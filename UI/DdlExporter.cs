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
        }

        private void ReloadCombos()
        {
            var list = Util.Settings.Default.Connections.OrderBy(c => c.Name).ToList();
            cmbSource.DataSource = list.ToList();
            cmbSource.DisplayMember = nameof(Util.StoredConnection.Name);
            cmbSource.ValueMember = nameof(Util.StoredConnection.Id);
        }

        private async void btnLoadObjects_Click(object sender, EventArgs e)
        {
            lvObjects.Items.Clear();
            var src = cmbSource.SelectedItem as Util.StoredConnection;
            if (src == null)
            {
                MessageBox.Show("Select a source connection.");
                return;
            }
            try
            {
                using var db = DbCon.Create(src.ConnectionString, src.DbProvider);
                var tables = DbSchemaLoader.GetAllTables(db).OrderBy(t => t.FormattedTableName).ToList();
                foreach (var t in tables)
                {
                    var lvi = new ListViewItem(t.FormattedTableName) { Checked = true };
                    lvObjects.Items.Add(lvi);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        private void SetAll(bool check)
        {
            foreach (ListViewItem it in lvObjects.Items)
                it.Checked = check;
        }

        private async void btnGenerate_Click(object sender, EventArgs e)
        {
            rtbResults.Clear();
            var src = cmbSource.SelectedItem as Util.StoredConnection;
            if (src == null)
            {
                MessageBox.Show("Select a source connection.");
                return;
            }
            var selected = lvObjects.CheckedItems.Cast<ListViewItem>().Select(o => o.Text).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (selected.Count == 0)
            {
                MessageBox.Show("Select at least one table.");
                return;
            }

            var options = new CompareOptions
            {
                IncludeIndexes = chkIncludeIndexes.Checked,
                IncludeForeignKeys = chkIncludeFks.Checked,
                UseIfExistsGuards = chkUseGuards.Checked
            };

            try
            {
                Cursor = Cursors.WaitCursor;
                var ddl = await System.Threading.Tasks.Task.Run(() =>
                {
                    using var db = DbCon.Create(src.ConnectionString, src.DbProvider);
                    var full = DatabaseSchema.Load(db, includePartitions: false);
                    var subset = new DatabaseSchema(db.DbConnectionInfo.DbType);
                    foreach (var kv in full.Tables)
                        if (selected.Contains(kv.Key)) subset.Tables[kv.Key] = kv.Value;
                    var emptyTarget = new DatabaseSchema(db.DbConnectionInfo.DbType);
                    var diffs = SchemaComparer.Compare(subset, emptyTarget, options);
                    return DdlGenerator.Generate(subset, emptyTarget, diffs, options);
                });
                rtbResults.Text = ddl;
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        private void btnExport_Click(object sender, EventArgs e)
        {
            using SaveFileDialog sfd = new SaveFileDialog();
            sfd.Title = "Save DDL Script";
            sfd.Filter = "SQL Files (*.sql)|*.sql|All Files (*.*)|*.*";
            if (sfd.ShowDialog(this) == DialogResult.OK)
                System.IO.File.WriteAllText(sfd.FileName, rtbResults.Text);
        }

        private void btnManageConnections_Click(object sender, EventArgs e)
        {
            using (var frm = new ConnectionsManager())
            {
                frm.StartPosition = FormStartPosition.CenterParent;
                frm.ShowDialog(this);
            }
            ReloadCombos();
        }

        private void lvObjects_KeyDown(object sender, KeyEventArgs e)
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
        }

        private void btnSelectAll_Click(object sender, EventArgs e) => SetAll(true);
        private void btnUnselectAll_Click(object sender, EventArgs e) => SetAll(false);
        private void btnCopy_Click(object sender, EventArgs e)
        {
            if (!string.IsNullOrEmpty(this.rtbResults.Text))
                Clipboard.SetText(this.rtbResults.Text);
        }
        private void btnClose_Click(object sender, EventArgs e) => this.Close();
    }
}
