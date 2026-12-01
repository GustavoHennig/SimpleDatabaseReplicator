using System;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using SimpleDatabaseReplicator.Util;

namespace SimpleDatabaseReplicator.UI
{
    internal sealed class StartupProtectionDialog : Window
    {
        private readonly bool rememberPassword;
        private readonly PasswordBox password = new();
        private readonly PasswordBox confirmation = new();
        private readonly TextBlock error = new() { TextWrapping = TextWrapping.Wrap };

        public StartupProtectionDialog(bool rememberPassword)
        {
            this.rememberPassword = rememberPassword;

            var description = rememberPassword
                ? "Enter your current master password to enable automatic unlock for this Windows user."
                : "Enter the master password to use from now on. You can reuse your current password or choose a new one. " +
                  "The saved credentials will be re-encrypted and the automatic unlock key removed.\n\n" +
                  "If you forget this password, you will lose access to the saved credentials. " +
                  "Command-line replication jobs will no longer be able to unlock these settings.";

            var form = new StackPanel().Vertical().Spacing(10).Padding(20);
            form.Children(Ui.Hint(description), new Label().Text("Master password"), password.StretchHorizontal());
            if (!rememberPassword)
                form.Children(new Label().Text("Confirm master password"), confirmation.StretchHorizontal());
            form.Children(error.Foreground(Ui.WarningColor));

            var cancel = Ui.DialogButton("Cancel", Close, null);
            var save = Ui.DialogButton("Save", SaveProtection, null);
            save.Primary();

            this.Title(rememberPassword ? "Unlock automatically" : "Ask for the password every time")
                .Fixed(520, rememberPassword ? 260 : 400)
                .StartCenterScreen()
                .Content(new DockPanel().LastChildFill().Children(Ui.DialogFooter(cancel, save).DockBottom(), form));

            this.OnLoaded(() => password.Focus());
            PreviewKeyDown += e =>
            {
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    SaveProtection();
                }
                else if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    Close();
                }
            };
        }

        private void SaveProtection()
        {
            var value = password.Password;
            if (string.IsNullOrWhiteSpace(value))
            {
                error.Text = "Enter a master password.";
                return;
            }

            if (!rememberPassword && !string.Equals(value, confirmation.Password, StringComparison.Ordinal))
            {
                error.Text = "The passwords do not match.";
                return;
            }

            try
            {
                MasterPasswordBootstrapService.ChangeStartupProtection(value, rememberPassword);
            }
            catch (Exception ex)
            {
                error.Text = "Could not change startup protection. " + ex.Message;
                return;
            }

            Close();
        }
    }
}
