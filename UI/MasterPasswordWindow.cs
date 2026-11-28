using System;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using SimpleDatabaseReplicator.Util;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Master password setup (first use) and unlock window, mirroring the ImapSync UX.
    /// </summary>
    public class MasterPasswordWindow : Window
    {
        private readonly bool isFirstRun;
        private readonly Label lblTitle;
        private readonly TextBlock lblDescription;
        private readonly PasswordBox txtMasterPassword;
        private readonly CheckBox chkRememberPassword;
        private readonly Button btnConfirm;
        private readonly Label lblError;

        public bool IsUnlocked { get; private set; }

        public MasterPasswordWindow(bool isFirstRun)
        {
            this.isFirstRun = isFirstRun;

            lblTitle = new Label().Bold().FontSize(16d);
            lblDescription = new TextBlock().TextWrapping(TextWrapping.Wrap).MaxWidth(440);
            txtMasterPassword = new PasswordBox();
            chkRememberPassword = new CheckBox()
                .Content("Do not ask again on this device (stores an OS-protected auto-unlock key)");
            btnConfirm = new Button().Width(150).OnClick(btnConfirm_Click);
            lblError = new Label().Foreground(Color.FromRgb(0xc0, 0x30, 0x30)).TextWrapping(TextWrapping.Wrap);

            this.Title("Master password")
                .Fixed(480, 300)
                .StartCenterScreen()
                .Content(
                    new DockPanel()
                        .Padding(16)
                        .Spacing(10)
                        .LastChildFill()
                        .Children(
                            new StackPanel()
                                .Horizontal()
                                .Spacing(8)
                                .DockBottom()
                                .CenterHorizontal()
                                .Children(
                                    btnConfirm,
                                    new Button().Content("_Cancel").Width(96).OnClick(btnCancel_Click)),

                            new StackPanel()
                                .Vertical()
                                .Spacing(8)
                                .Children(
                                    lblTitle,
                                    lblDescription,
                                    new Label().Text("Master password:"),
                                    txtMasterPassword.StretchHorizontal(),
                                    chkRememberPassword,
                                    lblError
                                )));

            ConfigureLayout();

            this.OnLoaded(() => txtMasterPassword.Focus());
        }

        private void ConfigureLayout()
        {
            if (isFirstRun)
            {
                lblTitle.Text = "Protect your saved credentials";
                lblDescription.Text =
                    "First run detected. Define a master password or choose not to be asked again on this device." +
                    Environment.NewLine + Environment.NewLine +
                    "Connection strings are encrypted in the settings file. When the master password is requested " +
                    "on every startup, command line replication jobs are not able to unlock automatically.";
                chkRememberPassword.IsVisible();
                btnConfirm.Content("_Save configuration");
            }
            else
            {
                lblTitle.Text = "Enter the master password";
                lblDescription.Text =
                    "This installation requires the master password on every startup. " +
                    "Without the correct password, the secrets cannot be decrypted.";
                chkRememberPassword.IsVisible(false);
                chkRememberPassword.IsChecked(false);
                btnConfirm.Content("_Unlock");
            }
        }

        private void btnConfirm_Click()
        {
            lblError.Text = "";
            var password = txtMasterPassword.Password ?? "";
            var rememberPassword = chkRememberPassword.IsChecked == true;

            try
            {
                if (isFirstRun)
                {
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
                lblError.Text = "Failed to configure protection: " + ex.Message;
            }
        }

        private void btnCancel_Click()
        {
            IsUnlocked = false;
            Close();
        }
    }
}
