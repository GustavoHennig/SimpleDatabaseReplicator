using System;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using SimpleDatabaseReplicator.Util;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Master password setup (first use), unlock and auto-unlock recovery window.
    /// </summary>
    public class MasterPasswordWindow : Window
    {
        private bool isFirstRun;
        private readonly string autoUnlockError;
        private readonly Label lblTitle = new();
        private readonly TextBlock lblDescription = new();
        private readonly PasswordBox txtMasterPassword = new();
        private readonly CheckBox chkRememberPassword = new();
        private readonly Button btnConfirm = new();
        private readonly Button btnReset = new();
        private readonly Label lblError = new();

        public bool IsUnlocked { get; private set; }

        /// <summary>
        /// Recovery mode: the OS-protected auto-unlock key could not be opened (settings
        /// copied from another computer or Windows user), so the master password is asked
        /// as a fallback and a protection reset is offered.
        /// </summary>
        private bool IsRecovery => autoUnlockError is not null;

        public MasterPasswordWindow(bool isFirstRun, string autoUnlockError = null)
        {
            this.isFirstRun = isFirstRun;
            this.autoUnlockError = autoUnlockError;

            lblTitle.Bold().FontSize(16);
            lblDescription.TextWrapping(TextWrapping.Wrap).MaxWidth(440);
            btnConfirm.Width(170);
            btnConfirm.Primary();
            btnConfirm.OnClick(btnConfirm_Click);
            btnReset.Content(Ui.WithIcon(Icons.Broom, "Reset protection…"));
            btnReset.HorizontalAlignment = HorizontalAlignment.Left;
            btnReset.OnClick(btnReset_Click);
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
                lblError,
                btnReset);

            this.Title("Master password")
                .Fixed(520, 420)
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
                    "on every startup, command line replication jobs are not able to unlock automatically.\n\n" +
                    "Defining a master password together with the remember option keeps the automatic unlock on this " +
                    "device and still allows the same password to recover the settings on another computer.";
                if (!OperatingSystem.IsWindows())
                    lblDescription.Text = "Set a master password to encrypt saved connection strings. " +
                        "You will need it at every startup. Automatic unlock and unattended jobs require Windows.";
                chkRememberPassword.Content("Do not ask again on this device (stores an OS-protected auto-unlock key)");
                chkRememberPassword.IsVisible = OperatingSystem.IsWindows();
                chkRememberPassword.IsChecked = false;
                btnReset.IsVisible = false;
                btnConfirm.Content(Ui.WithIcon(Icons.Check, "Save configuration"));
            }
            else if (IsRecovery)
            {
                lblTitle.Text("Enter the master password");
                lblDescription.Text =
                    "The saved auto-unlock key could not be recovered on this device" +
                    (string.IsNullOrWhiteSpace(autoUnlockError) ? "" : $"\nDetails: {autoUnlockError}") + "\n\n" +
                    "This usually happens when the settings file was copied from another computer or Windows user.\n\n" +
                    "Enter the master password used to protect the saved credentials. If they were saved without a " +
                    "master password, they cannot be decrypted here and the protection must be reset (stored " +
                    "connection strings will be erased).";
                chkRememberPassword.Content("Unlock automatically on this device from now on");
                chkRememberPassword.IsVisible = OperatingSystem.IsWindows();
                chkRememberPassword.IsChecked = OperatingSystem.IsWindows();
                btnReset.IsVisible = true;
                btnConfirm.Content(Ui.WithIcon(Icons.Lock, "Unlock"));
            }
            else
            {
                lblTitle.Text("Enter the master password");
                lblDescription.Text =
                    "This installation requires the master password on every startup. " +
                    "Without the correct password, the secrets cannot be decrypted.";
                chkRememberPassword.IsVisible = false;
                chkRememberPassword.IsChecked = false;
                btnReset.IsVisible = false;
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
                        lblError.Text("Enter a master password.");
                        return;
                    }

                    MasterPasswordBootstrapService.ConfigureFirstUse(password, rememberPassword);
                    IsUnlocked = true;
                    Close();
                    return;
                }

                if (MasterPasswordBootstrapService.TryUnlockWithPassword(password, out var error))
                {
                    // Recovery succeeded with the password: optionally rebind the
                    // OS-protected auto-unlock key to this device so the next start
                    // unlocks automatically again.
                    if (IsRecovery && rememberPassword && password.Length > 0)
                        MasterPasswordBootstrapService.RebindAutoUnlockToThisDevice(password);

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

        private void btnReset_Click()
        {
            if (!Dialogs.Confirm(
                    "The saved credentials cannot be decrypted on this device. Resetting the protection erases every " +
                    "stored connection string; the connections will need to be configured again.\n\nContinue?",
                    "Reset protection"))
                return;

            try
            {
                MasterPasswordBootstrapService.ResetProtection();
            }
            catch (Exception ex)
            {
                lblError.Text("Failed to reset protection: " + ex.Message);
                return;
            }

            // Protection is now unconfigured: turn this window into the first-use setup.
            isFirstRun = true;
            txtMasterPassword.Password = "";
            lblError.Text("");
            ConfigureLayout();
            txtMasterPassword.Focus();
        }

        private void btnCancel_Click()
        {
            IsUnlocked = false;
            Close();
        }
    }
}
