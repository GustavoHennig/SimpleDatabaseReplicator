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

        private readonly TextBox txtFile = new();
        private readonly PasswordBox txtFilePassword = new();
        private readonly CheckBox chkIncludeSecrets = new();
        private readonly Button btnOK = new();
        private readonly Label lblError = new();
        private readonly Label lblFilePassword = new();

        public bool Completed { get; private set; }

        public SettingsExportImportDialog(bool isExport)
        {
            this.isExport = isExport;

            txtFile.Placeholder(isExport ? "Where to save the file" : "Path of the file to import");
            txtFilePassword.PasswordChar = '●';
            chkIncludeSecrets.Content("Include connection strings, encrypted with the file password");
            chkIncludeSecrets.OnCheckedChanged(_ => txtFilePassword.IsEnabled(chkIncludeSecrets.IsChecked == true));

            var browse = new Button();
            browse.Content(Ui.WithIcon(Icons.Folder, "Browse…"));
            browse.OnClick(BtnBrowse_Click);

            btnOK.Width(110);
            btnOK.Primary();
            btnOK.OnClick(BtnOK_Click);

            lblError.TextWrapping(TextWrapping.Wrap);
            lblError.Foreground(Ui.ErrorColor);

            var fileRow = new Grid();
            fileRow.Columns("*,Auto");
            fileRow.Spacing(8);
            fileRow.Children(txtFile.GridPosition(0, 0).CenterVertical(), browse.GridPosition(0, 1));

            var form = new StackPanel();
            form.Vertical();
            form.Spacing(8);
            form.Padding(20, 18, 20, 10);
            form.Children(
                Ui.Caption("File"), fileRow);

            string actionText = isExport ? "export" : "import";
            if (isExport)
            {
                form.Children(
                    chkIncludeSecrets.Margin(0, 8, 0, 0),
                    lblFilePassword.Text("File password").SemiBold(),
                    txtFilePassword.StretchHorizontal().IsEnabled(false),
                    Ui.Hint("Required when secrets are included. Without it, the file leaves the connection strings out."));
            }
            else
            {
                form.Children(
                    lblFilePassword.Text("File password").SemiBold(),
                    txtFilePassword.StretchHorizontal(),
                    Ui.Hint("Only needed when the file was exported with its secrets."));
            }

            form.Children(
                new TextBlock
                {
                    Text = $"Tasks, connections, pglogical configurations and preferences are part of the {actionText}.",
                    TextWrapping = TextWrapping.Wrap,
                }.Margin(0, 6, 0, 0),
                lblError);

            this.Title(isExport ? "Export settings" : "Import settings")
                .Fixed(580, isExport ? 330 : 290)
                .StartCenterScreen()
                .Content(
                    new DockPanel()
                        .Children(
                            Ui.DialogFooter(Ui.DialogButton("Cancel", () => Close(), null), btnOK).DockBottom(),
                            form));

            btnOK.Content(Ui.WithIcon(isExport ? Icons.Export : Icons.Import, isExport ? "Export" : "Import"));
        }

        private void BtnBrowse_Click()
        {
            lblError.Text("");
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

        private void BtnOK_Click()
        {
            lblError.Text("");
            string file = (txtFile.Text ?? "").Trim();
            if (file.Length == 0)
            {
                lblError.Text = "Choose the file first.";
                return;
            }

            if (isExport && chkIncludeSecrets.IsChecked == true && string.IsNullOrEmpty(txtFilePassword.Password))
            {
                lblError.Text = "Enter the file password to encrypt the connection strings.";
                return;
            }

            var service = new SettingsExportService();

            try
            {
                if (isExport)
                {
                    service.Export(file, new SettingsExportOptions
                    {
                        IncludeSecrets = chkIncludeSecrets.IsChecked == true,
                        FilePassword = txtFilePassword.Password ?? ""
                    });
                    Dialogs.ShowInfo("Settings exported successfully.", "Export");
                }
                else
                {
                    var result = service.Import(file, txtFilePassword.Password ?? "");
                    Dialogs.ShowInfo(
                        "Settings imported successfully." + Environment.NewLine +
                        $"Tasks: {result.ImportedTasks}{Environment.NewLine}" +
                        $"Connections: {result.ImportedConnections}{Environment.NewLine}" +
                        $"Connection pairs: {result.ImportedConnectionPairs}{Environment.NewLine}" +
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
