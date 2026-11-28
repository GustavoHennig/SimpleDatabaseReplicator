using System.Windows.Forms;

namespace SimpleDatabaseReplicator.UI
{
    partial class SettingsExportImportDialog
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
            lblFile = new Label();
            txtFile = new TextBox();
            btnBrowse = new Button();
            chkIncludeSecrets = new CheckBox();
            lblFilePassword = new Label();
            txtFilePassword = new TextBox();
            lblError = new Label();
            btnCancel = new Button();
            btnOK = new Button();
            SuspendLayout();
            //
            // lblFile
            //
            lblFile.AutoSize = true;
            lblFile.Location = new System.Drawing.Point(19, 22);
            lblFile.Name = "lblFile";
            lblFile.Size = new System.Drawing.Size(40, 20);
            lblFile.TabIndex = 0;
            lblFile.Text = "File:";
            //
            // txtFile
            //
            txtFile.Location = new System.Drawing.Point(19, 46);
            txtFile.Name = "txtFile";
            txtFile.Size = new System.Drawing.Size(448, 27);
            txtFile.TabIndex = 1;
            //
            // btnBrowse
            //
            btnBrowse.Location = new System.Drawing.Point(471, 44);
            btnBrowse.Name = "btnBrowse";
            btnBrowse.Size = new System.Drawing.Size(88, 30);
            btnBrowse.TabIndex = 2;
            btnBrowse.Text = "Browse...";
            btnBrowse.Click += btnBrowse_Click;
            //
            // chkIncludeSecrets
            //
            chkIncludeSecrets.AutoSize = true;
            chkIncludeSecrets.Location = new System.Drawing.Point(19, 88);
            chkIncludeSecrets.Name = "chkIncludeSecrets";
            chkIncludeSecrets.Size = new System.Drawing.Size(430, 24);
            chkIncludeSecrets.TabIndex = 3;
            chkIncludeSecrets.Text = "Include secrets (connection strings and passwords)";
            chkIncludeSecrets.UseVisualStyleBackColor = true;
            chkIncludeSecrets.CheckedChanged += chkIncludeSecrets_CheckedChanged;
            //
            // lblFilePassword
            //
            lblFilePassword.AutoSize = true;
            lblFilePassword.Location = new System.Drawing.Point(19, 124);
            lblFilePassword.Name = "lblFilePassword";
            lblFilePassword.Size = new System.Drawing.Size(140, 20);
            lblFilePassword.TabIndex = 4;
            lblFilePassword.Text = "File password:";
            //
            // txtFilePassword
            //
            txtFilePassword.Location = new System.Drawing.Point(19, 148);
            txtFilePassword.Name = "txtFilePassword";
            txtFilePassword.Size = new System.Drawing.Size(448, 27);
            txtFilePassword.TabIndex = 5;
            txtFilePassword.UseSystemPasswordChar = true;
            //
            // lblError
            //
            lblError.AutoSize = false;
            lblError.ForeColor = System.Drawing.Color.Firebrick;
            lblError.Location = new System.Drawing.Point(19, 184);
            lblError.Name = "lblError";
            lblError.Size = new System.Drawing.Size(540, 60);
            lblError.TabIndex = 6;
            lblError.Text = "";
            //
            // btnCancel
            //
            btnCancel.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            btnCancel.DialogResult = DialogResult.Cancel;
            btnCancel.Location = new System.Drawing.Point(471, 258);
            btnCancel.Name = "btnCancel";
            btnCancel.Size = new System.Drawing.Size(88, 32);
            btnCancel.TabIndex = 7;
            btnCancel.Text = "Cancel";
            //
            // btnOK
            //
            btnOK.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            btnOK.Location = new System.Drawing.Point(375, 258);
            btnOK.Name = "btnOK";
            btnOK.Size = new System.Drawing.Size(88, 32);
            btnOK.TabIndex = 8;
            btnOK.Text = "Export";
            btnOK.Click += btnOK_Click;
            //
            // SettingsExportImportDialog
            //
            AcceptButton = btnOK;
            AutoScaleDimensions = new System.Drawing.SizeF(144F, 144F);
            AutoScaleMode = AutoScaleMode.Dpi;
            CancelButton = btnCancel;
            ClientSize = new System.Drawing.Size(578, 304);
            Controls.Add(lblFile);
            Controls.Add(txtFile);
            Controls.Add(btnBrowse);
            Controls.Add(chkIncludeSecrets);
            Controls.Add(lblFilePassword);
            Controls.Add(txtFilePassword);
            Controls.Add(lblError);
            Controls.Add(btnOK);
            Controls.Add(btnCancel);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            Margin = new Padding(4, 4, 4, 4);
            MaximizeBox = false;
            MinimizeBox = false;
            Name = "SettingsExportImportDialog";
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Text = "Export settings";
            ResumeLayout(false);
            PerformLayout();
        }

        private System.Windows.Forms.Label lblFile;
        private System.Windows.Forms.TextBox txtFile;
        private System.Windows.Forms.Button btnBrowse;
        private System.Windows.Forms.CheckBox chkIncludeSecrets;
        private System.Windows.Forms.Label lblFilePassword;
        private System.Windows.Forms.TextBox txtFilePassword;
        private System.Windows.Forms.Label lblError;
        private System.Windows.Forms.Button btnCancel;
        private System.Windows.Forms.Button btnOK;
    }
}
