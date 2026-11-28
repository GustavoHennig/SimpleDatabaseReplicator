using SimpleDatabaseReplicator.UI.Base;
using SimpleDatabaseReplicator.Util;
using System;
using System.ComponentModel;
using System.Windows.Forms;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Exports or imports the whole configuration (replication tasks, saved connections and
    /// pglogical configurations) as a single JSON file, optionally encrypted with a password.
    /// </summary>
    public partial class SettingsExportImportDialog : BaseForm
    {
        private static readonly string FileDialogFilter =
            "Settings export file (*.settings.json)|*.settings.json|All files (*.*)|*.*";

        private readonly bool isExport;

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool Completed { get; private set; }

        public SettingsExportImportDialog(bool isExport)
        {
            this.isExport = isExport;
            InitializeComponent();
            ConfigureLayout();
        }

        private void ConfigureLayout()
        {
            if (isExport)
            {
                Text = "Export settings";
                btnOK.Text = "Export";
                chkIncludeSecrets.Visible = true;
                lblFilePassword.Visible = true;
                txtFilePassword.Visible = true;
            }
            else
            {
                Text = "Import settings";
                btnOK.Text = "Import";
                chkIncludeSecrets.Visible = false;
                lblFilePassword.Visible = true;
                txtFilePassword.Visible = true;
                lblFilePassword.Text = "File password (only for encrypted files):";
            }
        }

        private void btnBrowse_Click(object sender, EventArgs e)
        {
            lblError.Text = "";
            if (isExport)
            {
                using var dialog = new SaveFileDialog
                {
                    Filter = FileDialogFilter,
                    FileName = $"SimpleDatabaseReplicator-{DateTime.Now:yyyyMMdd-HHmm}.settings.json"
                };
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    txtFile.Text = dialog.FileName;
            }
            else
            {
                using var dialog = new OpenFileDialog { Filter = FileDialogFilter };
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    txtFile.Text = dialog.FileName;
            }
        }

        private void chkIncludeSecrets_CheckedChanged(object sender, EventArgs e)
        {
            txtFilePassword.Enabled = chkIncludeSecrets.Checked;
        }

        private void btnOK_Click(object sender, EventArgs e)
        {
            lblError.Text = "";
            var service = new SettingsExportService();

            try
            {
                if (isExport)
                {
                    service.Export(txtFile.Text.Trim(), new SettingsExportOptions
                    {
                        IncludeSecrets = chkIncludeSecrets.Checked,
                        FilePassword = txtFilePassword.Text ?? ""
                    });
                    MessageBox.Show(this, "Settings exported successfully.", "Export",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else
                {
                    var result = service.Import(txtFile.Text.Trim(), txtFilePassword.Text ?? "");
                    MessageBox.Show(this,
                        "Settings imported successfully." + Environment.NewLine +
                        $"Tasks: {result.ImportedTasks}{Environment.NewLine}" +
                        $"Connections: {result.ImportedConnections}{Environment.NewLine}" +
                        $"PgLogical configurations: {result.ImportedPgLogicalConfigurations}",
                        "Import", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }

                Completed = true;
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                lblError.Text = (isExport ? "Export failed: " : "Import failed: ") + ex.Message;
            }
        }
    }
}
