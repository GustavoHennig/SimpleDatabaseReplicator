using System;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using SimpleDatabaseReplicator.Util;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Exports or imports the whole configuration (replication tasks, saved connections and
    /// pglogical configurations) as a single JSON file, optionally encrypted with a password.
    /// </summary>
    public class SettingsExportImportDialog : Window
    {
        private static readonly FileFilter SettingsFilter =
            new("Settings export file (*.settings.json)", "*.settings.json");

        private static readonly FileFilter AllFilesFilter = new("All files (*.*)", "*.*");

        private readonly bool isExport;

        private readonly TextBox txtFile;
        private readonly TextBox txtFilePassword;
        private readonly CheckBox chkIncludeSecrets;
        private readonly Button btnOK;
        private readonly Label lblError;
        private readonly Label lblFilePassword;
        private readonly Button btnBrowse;

        public bool Completed { get; private set; }

        public SettingsExportImportDialog(bool isExport)
        {
            this.isExport = isExport;

            txtFile = new TextBox().StretchHorizontal();
            txtFilePassword = new TextBox().StretchHorizontal();
            chkIncludeSecrets = new CheckBox()
                .Content("Include secrets (connection strings) encrypted with the file password")
                .OnCheckedChanged(_ => ChkIncludeSecrets_CheckedChanged());
            lblError = new Label().Foreground(Color.FromRgb(0xc0, 0x30, 0x30)).TextWrapping(TextWrapping.Wrap);
            lblFilePassword = new Label().Text("File password (only for encrypted files):");
            btnBrowse = new Button().Content("_Browse...").Width(96).OnClick(BtnBrowse_Click);
            btnOK = new Button().Width(110).OnClick(BtnOK_Click);

            this.Title(isExport ? "Export settings" : "Import settings")
                .Fixed(520, 300)
                .StartCenterScreen()
                .Content(
                    new Grid()
                        .Columns("Auto,*,Auto")
                        .Rows("Auto,Auto,Auto,Auto,Auto,*")
                        .Spacing(8)
                        .Padding(16)
                        .Children(
                            new Label().Text("File:").GridPosition(0, 0).CenterVertical(),
                            txtFile.GridPosition(0, 1),
                            btnBrowse.GridPosition(0, 2),

                            chkIncludeSecrets.GridPosition(1, 0, 1, 3),
                            lblFilePassword.GridPosition(2, 0).CenterVertical(),
                            txtFilePassword.GridPosition(2, 1, 1, 2),

                            lblError.GridPosition(3, 0, 2, 3),

                            new StackPanel()
                                .Horizontal()
                                .Spacing(8)
                                .CenterHorizontal()
                                .GridPosition(4, 0, 2, 3)
                                .Children(
                                    btnOK.Content(isExport ? "_Export" : "_Import"),
                                    new Button().Content("_Cancel").Width(96).OnClick(Close))));

            ConfigureLayout();
        }

        private void ConfigureLayout()
        {
            if (isExport)
            {
                chkIncludeSecrets.IsVisible();
                txtFilePassword.IsEnabled(false);
            }
            else
            {
                chkIncludeSecrets.IsVisible(false);
                lblFilePassword.Text = "File password (only for encrypted files):";
            }
        }

        private void BtnBrowse_Click()
        {
            lblError.Text = "";
            if (isExport)
            {
                var file = FileDialog.SaveFile(new SaveFileDialogOptions
                {
                    Title = "Export settings",
                    Filters = new[] { SettingsFilter, AllFilesFilter },
                    FileName = $"SimpleDatabaseReplicator-{DateTime.Now:yyyyMMdd-HHmm}.settings.json"
                });
                if (file != null)
                    txtFile.Text = file;
            }
            else
            {
                var file = FileDialog.OpenFile(new OpenFileDialogOptions
                {
                    Title = "Import settings",
                    Filters = new[] { SettingsFilter, AllFilesFilter }
                });
                if (file != null)
                    txtFile.Text = file;
            }
        }

        private void ChkIncludeSecrets_CheckedChanged()
        {
            txtFilePassword.IsEnabled(chkIncludeSecrets.IsChecked == true);
        }

        private void BtnOK_Click()
        {
            lblError.Text = "";
            var service = new SettingsExportService();

            try
            {
                if (isExport)
                {
                    service.Export(txtFile.Text.Trim(), new SettingsExportOptions
                    {
                        IncludeSecrets = chkIncludeSecrets.IsChecked == true,
                        FilePassword = txtFilePassword.Text ?? ""
                    });
                    Dialogs.ShowInfo("Settings exported successfully.", "Export");
                }
                else
                {
                    var result = service.Import(txtFile.Text.Trim(), txtFilePassword.Text ?? "");
                    Dialogs.ShowInfo(
                        "Settings imported successfully." + Environment.NewLine +
                        $"Tasks: {result.ImportedTasks}{Environment.NewLine}" +
                        $"Connections: {result.ImportedConnections}{Environment.NewLine}" +
                        $"PgLogical configurations: {result.ImportedPgLogicalConfigurations}",
                        "Import");
                }

                Completed = true;
                Close();
            }
            catch (Exception ex)
            {
                lblError.Text = (isExport ? "Export failed: " : "Import failed: ") + ex.Message;
            }
        }
    }
}
