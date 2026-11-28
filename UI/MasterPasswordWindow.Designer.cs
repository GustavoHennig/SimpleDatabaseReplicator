using System.Windows.Forms;

namespace SimpleDatabaseReplicator.UI
{
    partial class MasterPasswordWindow
    {
        private System.ComponentModel.IContainer components = null;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        private void InitializeComponent()
        {
            lblTitle = new Label();
            lblDescription = new Label();
            lblPassword = new Label();
            txtMasterPassword = new TextBox();
            chkRememberPassword = new CheckBox();
            lblError = new Label();
            btnCancel = new Button();
            btnConfirm = new Button();
            SuspendLayout();
            //
            // lblTitle
            //
            lblTitle.AutoSize = true;
            lblTitle.Dock = DockStyle.Top;
            lblTitle.Font = new System.Drawing.Font("Segoe UI", 14F, System.Drawing.FontStyle.Bold);
            lblTitle.ForeColor = System.Drawing.SystemColors.Highlight;
            lblTitle.Location = new System.Drawing.Point(16, 16);
            lblTitle.Name = "lblTitle";
            lblTitle.Padding = new Padding(0, 8, 0, 8);
            lblTitle.Size = new System.Drawing.Size(400, 40);
            lblTitle.TabIndex = 0;
            lblTitle.Text = "Protect your saved credentials";
            //
            // lblDescription
            //
            lblDescription.AutoSize = false;
            lblDescription.Dock = DockStyle.Top;
            lblDescription.Location = new System.Drawing.Point(16, 56);
            lblDescription.Name = "lblDescription";
            lblDescription.Padding = new Padding(0, 4, 0, 12);
            lblDescription.Size = new System.Drawing.Size(508, 92);
            lblDescription.TabIndex = 1;
            lblDescription.Text = "First run detected. Define a master password or choose not to be asked again on this device.";
            //
            // lblPassword
            //
            lblPassword.AutoSize = true;
            lblPassword.Location = new System.Drawing.Point(19, 152);
            lblPassword.Name = "lblPassword";
            lblPassword.Size = new System.Drawing.Size(120, 20);
            lblPassword.TabIndex = 2;
            lblPassword.Text = "Master password:";
            //
            // txtMasterPassword
            //
            txtMasterPassword.Dock = DockStyle.None;
            txtMasterPassword.Location = new System.Drawing.Point(19, 176);
            txtMasterPassword.Name = "txtMasterPassword";
            txtMasterPassword.Size = new System.Drawing.Size(488, 27);
            txtMasterPassword.TabIndex = 3;
            txtMasterPassword.UseSystemPasswordChar = true;
            //
            // chkRememberPassword
            //
            chkRememberPassword.AutoSize = true;
            chkRememberPassword.Location = new System.Drawing.Point(19, 212);
            chkRememberPassword.Name = "chkRememberPassword";
            chkRememberPassword.Size = new System.Drawing.Size(460, 24);
            chkRememberPassword.TabIndex = 4;
            chkRememberPassword.Text = "Remember password on this device (do not ask again on startup)";
            chkRememberPassword.UseVisualStyleBackColor = true;
            chkRememberPassword.Checked = true;
            //
            // lblError
            //
            lblError.AutoSize = false;
            lblError.ForeColor = System.Drawing.Color.Firebrick;
            lblError.Location = new System.Drawing.Point(19, 244);
            lblError.Name = "lblError";
            lblError.Size = new System.Drawing.Size(488, 40);
            lblError.TabIndex = 5;
            lblError.Text = "";
            //
            // btnCancel
            //
            btnCancel.DialogResult = DialogResult.Cancel;
            btnCancel.Location = new System.Drawing.Point(421, 296);
            btnCancel.Name = "btnCancel";
            btnCancel.Size = new System.Drawing.Size(88, 32);
            btnCancel.TabIndex = 6;
            btnCancel.Text = "Cancel";
            btnCancel.Click += btnCancel_Click;
            //
            // btnConfirm
            //
            btnConfirm.Location = new System.Drawing.Point(325, 296);
            btnConfirm.Name = "btnConfirm";
            btnConfirm.Size = new System.Drawing.Size(88, 32);
            btnConfirm.TabIndex = 7;
            btnConfirm.Text = "Save configuration";
            btnConfirm.Click += btnConfirm_Click;
            //
            // MasterPasswordWindow
            //
            AcceptButton = btnConfirm;
            AutoScaleDimensions = new System.Drawing.SizeF(144F, 144F);
            AutoScaleMode = AutoScaleMode.Dpi;
            CancelButton = btnCancel;
            ClientSize = new System.Drawing.Size(536, 344);
            Controls.Add(lblTitle);
            Controls.Add(lblDescription);
            Controls.Add(lblPassword);
            Controls.Add(txtMasterPassword);
            Controls.Add(chkRememberPassword);
            Controls.Add(lblError);
            Controls.Add(btnCancel);
            Controls.Add(btnConfirm);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            Margin = new Padding(4, 4, 4, 4);
            MaximizeBox = false;
            MinimizeBox = false;
            Name = "MasterPasswordWindow";
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
            Text = "Master password";
            ResumeLayout(false);
            PerformLayout();
        }

        private System.Windows.Forms.Label lblTitle;
        private System.Windows.Forms.Label lblDescription;
        private System.Windows.Forms.Label lblPassword;
        private System.Windows.Forms.TextBox txtMasterPassword;
        private System.Windows.Forms.CheckBox chkRememberPassword;
        private System.Windows.Forms.Label lblError;
        private System.Windows.Forms.Button btnCancel;
        private System.Windows.Forms.Button btnConfirm;
    }
}
