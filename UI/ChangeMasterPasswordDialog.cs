using System;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using SimpleDatabaseReplicator.Util;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Re-encrypts the saved credentials with a new master password, keeping the current
    /// startup protection mode.
    /// </summary>
    internal sealed class ChangeMasterPasswordDialog : Window
    {
        private readonly bool requiresPasswordOnStartup;
        private readonly PasswordBox password = new();
        private readonly PasswordBox confirmation = new();
        private readonly TextBlock error = new() { TextWrapping = TextWrapping.Wrap };

        public ChangeMasterPasswordDialog()
        {
            requiresPasswordOnStartup = string.Equals(
                Settings.Default.Crypto?.ProtectionMode,
                SettingsProtectionMode.UserPassword,
                StringComparison.Ordinal);

            var description = requiresPasswordOnStartup
                ? "Enter the new master password. The saved credentials are re-encrypted with it and it will be " +
                  "asked at every startup.\n\n" +
                  "If you forget this password, you will lose access to the saved credentials."
                : "Enter the new master password. The saved credentials are re-encrypted with it and this device " +
                  "keeps unlocking automatically.\n\n" +
                  "The same password will also recover the settings when they are opened on another computer or " +
                  "Windows user.";

            var form = new StackPanel().Vertical().Spacing(10).Padding(20);
            form.Children(
                Ui.Hint(description),
                new Label().Text("New master password"),
                password.StretchHorizontal(),
                new Label().Text("Confirm new master password"),
                confirmation.StretchHorizontal(),
                error.Foreground(Ui.WarningColor));

            var cancel = Ui.DialogButton("Cancel", Close, null);
            var save = Ui.DialogButton("Change", SaveNewPassword, null);
            save.Primary();

            this.Title("Change master password")
                .Fixed(520, 420)
                .StartCenterScreen()
                .Content(new DockPanel().LastChildFill().Children(Ui.DialogFooter(cancel, save).DockBottom(), form));

            this.OnLoaded(() => password.Focus());
            PreviewKeyDown += e =>
            {
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    SaveNewPassword();
                }
                else if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    Close();
                }
            };
        }

        private void SaveNewPassword()
        {
            var value = password.Password;
            if (string.IsNullOrWhiteSpace(value))
            {
                error.Text = "Enter a new master password.";
                return;
            }

            if (!string.Equals(value, confirmation.Password, StringComparison.Ordinal))
            {
                error.Text = "The passwords do not match.";
                return;
            }

            try
            {
                MasterPasswordBootstrapService.ChangeMasterPassword(value);
            }
            catch (Exception ex)
            {
                error.Text = "Could not change the master password. " + ex.Message;
                return;
            }

            Close();
        }
    }
}
