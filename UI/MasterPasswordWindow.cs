using System;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using SimpleDatabaseReplicator.Util;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Master password setup (first use) and unlock window.
    /// </summary>
    public class MasterPasswordWindow : Window
    {
        private readonly bool isFirstRun;
        private readonly Label lblTitle = new();
        private readonly TextBlock lblDescription = new();
        private readonly PasswordBox txtMasterPassword = new();
        private readonly CheckBox chkRememberPassword = new();
        private readonly Button btnConfirm = new();
        private readonly Label lblError = new();

        public bool IsUnlocked { get; private set; }

        public MasterPasswordWindow(bool isFirstRun)
        {
            this.isFirstRun = isFirstRun;

            lblTitle.Bold().FontSize(16);
            lblDescription.TextWrapping(TextWrapping.Wrap).MaxWidth(440);
            chkRememberPassword.Content("Do not ask again on this device (stores an OS-protected auto-unlock key)");
            btnConfirm.Width(170);
            btnConfirm.Primary();
            btnConfirm.OnClick(btnConfirm_Click);
            lblError.TextWrapping(TextWrapping.Wrap);

            var cancelButton = Ui.DialogButton("Cancel", btnCancel_Click, null);

            var badge = new Border
            {
                Width = 44,
                Height = 44,
                CornerRadius = 22,
                Child = Ui.IconElement(Icons.Lock, 22).CenterHorizontal().CenterVertical(),
            };
            badge.WithTheme((theme, element) => ((Border)element).Background = theme.Palette.Accent, true);

            var header = new StackPanel();
            header.Horizontal();
            header.Spacing(14);
            header.Children(badge.CenterVertical(), lblTitle);

            var form = new StackPanel();
            form.Vertical();
            form.Spacing(10);
            form.Children(
                header,
                lblDescription,
                new Label().Text("Master password").SemiBold(),
                txtMasterPassword.StretchHorizontal(),
                chkRememberPassword,
                lblError);

            this.Title("Master password")
                .Fixed(520, 380)
                .StartCenterScreen()
                .Content(
                    new DockPanel()
                        .Children(
                            Ui.DialogFooter(cancelButton, btnConfirm).DockBottom(),
                            form.Padding(20, 20, 20, 12)));

            ConfigureLayout();

            this.OnLoaded(() => txtMasterPassword.Focus());
            PreviewKeyDown += e =>
            {
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    btnConfirm_Click();
                }
            };
        }

        private void ConfigureLayout()
        {
            if (isFirstRun)
            {
                lblTitle.Text("Protect your saved credentials");
                lblDescription.Text =
                    "First run detected. Define a master password or choose not to be asked again on this device.\n\n" +
                    "Connection strings are encrypted in the settings file. When the master password is requested " +
                    "on every startup, command line replication jobs are not able to unlock automatically.";
                chkRememberPassword.IsVisible = true;
                btnConfirm.Content(Ui.WithIcon(Icons.Check, "Save configuration"));
            }
            else
            {
                lblTitle.Text("Enter the master password");
                lblDescription.Text =
                    "This installation requires the master password on every startup. " +
                    "Without the correct password, the secrets cannot be decrypted.";
                chkRememberPassword.IsVisible = false;
                chkRememberPassword.IsChecked = false;
                btnConfirm.Content(Ui.WithIcon(Icons.Lock, "Unlock"));
            }
        }

        private void btnConfirm_Click()
        {
            lblError.Text("");
            var password = txtMasterPassword.Password ?? "";
            var rememberPassword = chkRememberPassword.IsChecked == true;

            try
            {
                if (isFirstRun)
                {
                    if (password.Length == 0 && !rememberPassword)
                    {
                        lblError.Text("Enter a master password, or choose not to be asked again on this device.");
                        return;
                    }

                    MasterPasswordBootstrapService.ConfigureFirstUse(password, rememberPassword);
                    IsUnlocked = true;
                    Close();
                    return;
                }

                if (MasterPasswordBootstrapService.TryUnlockWithPassword(password, out var error))
                {
                    IsUnlocked = true;
                    Close();
                    return;
                }

                lblError.Text = string.IsNullOrWhiteSpace(error)
                    ? "Invalid master password."
                    : $"Unlock failed: {error}";
            }
            catch (Exception ex)
            {
                lblError.Text("Failed to configure protection: " + ex.Message);
            }
        }

        private void btnCancel_Click()
        {
            IsUnlocked = false;
            Close();
        }
    }
}
