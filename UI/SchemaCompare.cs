using SimpleDatabaseReplicator.UI.Base;
using System;
using System.Windows.Forms;
using System.Threading.Tasks;
using SimpleDatabaseReplicator.DB;
using SimpleDatabaseReplicator.DB.SchemaCompare;
using SimpleDatabaseReplicator.SQL.Databases;
using System.Linq;

namespace SimpleDatabaseReplicator.UI
{
    public partial class SchemaCompare : BaseForm
    {
        private ComboBox cmbSource;
        private ComboBox cmbTarget;
        private Button btnManageConnections;
        public SchemaCompare()
        {
            InitializeComponent();
            // Replace embedded editors with dropdowns
            try
            {
                if (connSource != null) connSource.Visible = false;
                if (connTarget != null) connTarget.Visible = false;
            }
            catch { }

            cmbSource = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top, Name = "cmbSource" };
            cmbTarget = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top, Name = "cmbTarget" };
            btnManageConnections = new Button { Text = "Manage connections...", Dock = DockStyle.Top, Height = 28 };
            btnManageConnections.Click += (s, e) =>
            {
                using (var frm = new ConnectionsManager())
                {
                    frm.StartPosition = FormStartPosition.CenterParent;
                    frm.ShowDialog(this);
                }
                ReloadCombos();
            };

            try { grpSource.Controls.Add(cmbSource); } catch { }
            try { grpTarget.Controls.Add(cmbTarget); } catch { }
            try { flowOptions.Controls.Add(btnManageConnections); } catch { }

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

        private void btnClose_Click(object sender, EventArgs e)
        {
            Close();
        }

        private async void btnCompare_Click(object sender, EventArgs e)
        {
            rtbResults.Clear();
            try
            {
                var src = GetSelected(cmbSource);
                var tgt = GetSelected(cmbTarget);
                if (src is null || tgt is null)
                {
                    MessageBox.Show("Select connections for Source and Target.");
                    return;
                }
                if (src.DbProvider != tgt.DbProvider)
                {
                    MessageBox.Show("For now, only same-engine comparison is supported.");
                    return;
                }
                var options = new CompareOptions
                {
                    IncludePartitions = chkIncludePartitions.Checked,
                    IncludeIndexes = chkIncludeIndexes.Checked,
                    IncludeForeignKeys = chkIncludeFks.Checked,
                    UseIfExistsGuards = chkUseGuards.Checked
                };

                ToggleUi(false);
                lblStatus.Text = "Comparing...";
                Cursor = Cursors.WaitCursor;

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
                    rtbResults.AppendText("No differences found.\n");
                    btnExport.Enabled = false;
                }
                else
                {
                    rtbResults.AppendText("-- Generated DDL to align Target to Source\n");
                    rtbResults.AppendText(result.ddl);
                    btnExport.Enabled = true;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
            finally
            {
                lblStatus.Text = "Ready";
                Cursor = Cursors.Default;
                ToggleUi(true);
            }
        }

        private void ToggleUi(bool enabled)
        {
            grpSource.Enabled = enabled;
            grpTarget.Enabled = enabled;
            flowOptions.Enabled = enabled;
            btnCompare.Enabled = enabled;
            btnExport.Enabled = enabled && !string.IsNullOrEmpty(rtbResults.Text);
            btnClose.Enabled = enabled;
        }

        private void btnCopy_Click(object sender, EventArgs e)
        {
            try
            {
                if (!string.IsNullOrEmpty(rtbResults.Text))
                {
                    Clipboard.SetText(rtbResults.Text);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        private void btnExport_Click(object sender, EventArgs e)
        {
            // Placeholder: will export generated DDL script
            using SaveFileDialog sfd = new SaveFileDialog();
            sfd.Title = "Save DDL Script";
            sfd.Filter = "SQL Files (*.sql)|*.sql|All Files (*.*)|*.*";
            if (sfd.ShowDialog(this) == DialogResult.OK)
            {
                System.IO.File.WriteAllText(sfd.FileName, rtbResults.Text);
            }
        }

        private void ReloadCombos()
        {
            var list = Util.Settings.Default.Connections.OrderBy(c => c.Name).ToList();
            cmbSource.DataSource = list.ToList();
            cmbSource.DisplayMember = nameof(Util.StoredConnection.Name);
            cmbSource.ValueMember = nameof(Util.StoredConnection.Id);

            cmbTarget.DataSource = list.ToList();
            cmbTarget.DisplayMember = nameof(Util.StoredConnection.Name);
            cmbTarget.ValueMember = nameof(Util.StoredConnection.Id);
        }

        private Util.StoredConnection GetSelected(ComboBox combo) => combo.SelectedItem as Util.StoredConnection;

        private void SelectComboById(ComboBox combo, Guid id)
        {
            for (int i = 0; i < combo.Items.Count; i++)
            {
                if (combo.Items[i] is Util.StoredConnection sc && sc.Id == id)
                {
                    combo.SelectedIndex = i;
                    return;
                }
            }
        }
    }
}
