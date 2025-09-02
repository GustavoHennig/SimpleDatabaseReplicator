using SimpleDatabaseReplicator.UI.Base;
using System;
using System.Windows.Forms;
using System.Threading.Tasks;
using SimpleDatabaseReplicator.DB;
using SimpleDatabaseReplicator.DB.SchemaCompare;
using SimpleDatabaseReplicator.SQL.Databases;

namespace SimpleDatabaseReplicator.UI
{
    public partial class SchemaCompare : BaseForm
    {
        public SchemaCompare()
        {
            InitializeComponent();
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
                if (connSource.DbProvider is null || connTarget.DbProvider is null)
                {
                    MessageBox.Show("Select providers for Source and Target.");
                    return;
                }
                if (connSource.DbProvider != connTarget.DbProvider)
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
                    using var src = DbCon.Create(connSource.ConnectionString, connSource.DbProvider);
                    using var tgt = DbCon.Create(connTarget.ConnectionString, connTarget.DbProvider);

                    var srcSchema = DatabaseSchema.Load(src, options.IncludePartitions);
                    var tgtSchema = DatabaseSchema.Load(tgt, options.IncludePartitions);
                    var diffs = SchemaComparer.Compare(srcSchema, tgtSchema, options);
                    var ddl = DdlGenerator.Generate(srcSchema, tgtSchema, diffs, options);
                    return (diffs, ddl);
                });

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
    }
}
