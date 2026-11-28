using SimpleDatabaseReplicator.UI.Base;
using SimpleDatabaseReplicator.Util;
using System;
using System.ComponentModel;
using System.Windows.Forms;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Master password setup (first use) and unlock window, mirroring the ImapSync UX.
    /// </summary>
    public partial class MasterPasswordWindow : BaseForm
    {
        private readonly bool isFirstRun;

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool IsUnlocked { get; private set; }

        public MasterPasswordWindow(bool isFirstRun)
        {
            this.isFirstRun = isFirstRun;
            InitializeComponent();
            ConfigureLayout();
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
                chkRememberPassword.Visible = true;
                btnConfirm.Text = "Save configuration";
            }
            else
            {
                lblTitle.Text = "Enter the master password";
                lblDescription.Text =
                    "This installation requires the master password on every startup. " +
                    "Without the correct password, the secrets cannot be decrypted.";
                chkRememberPassword.Visible = false;
                chkRememberPassword.Checked = false;
                btnConfirm.Text = "Unlock";
            }
        }

        private void btnConfirm_Click(object sender, EventArgs e)
        {
            lblError.Text = "";
            var password = txtMasterPassword.Text ?? "";
            var rememberPassword = chkRememberPassword.Checked;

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

        private void btnCancel_Click(object sender, EventArgs e)
        {
            IsUnlocked = false;
            Close();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            txtMasterPassword.Focus();
        }
    }
}
