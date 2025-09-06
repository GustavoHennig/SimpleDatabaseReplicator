using System.Windows.Forms;

namespace SimpleDatabaseReplicator.UI
{
    partial class ConnectionsManager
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
            lst = new ListBox();
            panelRight = new Panel();
            btnClose = new Button();
            btnRemove = new Button();
            btnUpdate = new Button();
            btnAdd = new Button();
            panelCenter = new Panel();
            editor = new ConnectionStringSetup();
            txtName = new TextBox();
            panelRight.SuspendLayout();
            panelCenter.SuspendLayout();
            SuspendLayout();
            // 
            // lst
            // 
            lst.Dock = DockStyle.Left;
            lst.ItemHeight = 25;
            lst.Location = new System.Drawing.Point(0, 0);
            lst.Margin = new Padding(4, 4, 4, 4);
            lst.Name = "lst";
            lst.Size = new System.Drawing.Size(373, 430);
            lst.TabIndex = 2;
            // 
            // panelRight
            // 
            panelRight.Controls.Add(btnClose);
            panelRight.Controls.Add(btnRemove);
            panelRight.Controls.Add(btnUpdate);
            panelRight.Controls.Add(btnAdd);
            panelRight.Dock = DockStyle.Right;
            panelRight.Location = new System.Drawing.Point(1172, 0);
            panelRight.Margin = new Padding(4, 4, 4, 4);
            panelRight.Name = "panelRight";
            panelRight.Size = new System.Drawing.Size(180, 430);
            panelRight.TabIndex = 1;
            // 
            // btnClose
            // 
            btnClose.Dock = DockStyle.Top;
            btnClose.Location = new System.Drawing.Point(0, 144);
            btnClose.Margin = new Padding(4, 4, 4, 4);
            btnClose.Name = "btnClose";
            btnClose.Size = new System.Drawing.Size(180, 48);
            btnClose.TabIndex = 0;
            btnClose.Text = "Close";
            // 
            // btnRemove
            // 
            btnRemove.Dock = DockStyle.Top;
            btnRemove.Location = new System.Drawing.Point(0, 96);
            btnRemove.Margin = new Padding(4, 4, 4, 4);
            btnRemove.Name = "btnRemove";
            btnRemove.Size = new System.Drawing.Size(180, 48);
            btnRemove.TabIndex = 1;
            btnRemove.Text = "Remove";
            // 
            // btnUpdate
            // 
            btnUpdate.Dock = DockStyle.Top;
            btnUpdate.Location = new System.Drawing.Point(0, 48);
            btnUpdate.Margin = new Padding(4, 4, 4, 4);
            btnUpdate.Name = "btnUpdate";
            btnUpdate.Size = new System.Drawing.Size(180, 48);
            btnUpdate.TabIndex = 2;
            btnUpdate.Text = "Update";
            // 
            // btnAdd
            // 
            btnAdd.Dock = DockStyle.Top;
            btnAdd.Location = new System.Drawing.Point(0, 0);
            btnAdd.Margin = new Padding(4, 4, 4, 4);
            btnAdd.Name = "btnAdd";
            btnAdd.Size = new System.Drawing.Size(180, 48);
            btnAdd.TabIndex = 3;
            btnAdd.Text = "Add";
            // 
            // panelCenter
            // 
            panelCenter.Controls.Add(editor);
            panelCenter.Controls.Add(txtName);
            panelCenter.Dock = DockStyle.Fill;
            panelCenter.Location = new System.Drawing.Point(373, 0);
            panelCenter.Margin = new Padding(4, 4, 4, 4);
            panelCenter.Name = "panelCenter";
            panelCenter.Size = new System.Drawing.Size(799, 430);
            panelCenter.TabIndex = 0;
            // 
            // editor
            // 
            editor.ConnectionString = "";
            editor.DbProvider = null;
            editor.Dock = DockStyle.Fill;
            editor.Location = new System.Drawing.Point(0, 31);
            editor.Margin = new Padding(4, 4, 4, 4);
            editor.Name = "editor";
            editor.ShowManageButton = true;
            editor.Size = new System.Drawing.Size(799, 399);
            editor.TabIndex = 0;
            // 
            // txtName
            // 
            txtName.Dock = DockStyle.Top;
            txtName.Location = new System.Drawing.Point(0, 0);
            txtName.Margin = new Padding(4, 4, 4, 4);
            txtName.Name = "txtName";
            txtName.PlaceholderText = "Name";
            txtName.Size = new System.Drawing.Size(799, 31);
            txtName.TabIndex = 1;
            // 
            // ConnectionsManager
            // 
            AutoScaleDimensions = new System.Drawing.SizeF(144F, 144F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new System.Drawing.Size(1352, 430);
            Controls.Add(panelCenter);
            Controls.Add(panelRight);
            Controls.Add(lst);
            Margin = new Padding(4, 4, 4, 4);
            Name = "ConnectionsManager";
            StartPosition = FormStartPosition.CenterParent;
            Text = "Connections";
            panelRight.ResumeLayout(false);
            panelCenter.ResumeLayout(false);
            panelCenter.PerformLayout();
            ResumeLayout(false);
        }

        private System.Windows.Forms.ListBox lst;
        private System.Windows.Forms.Panel panelRight;
        private System.Windows.Forms.Button btnClose;
        private System.Windows.Forms.Button btnRemove;
        private System.Windows.Forms.Button btnUpdate;
        private System.Windows.Forms.Button btnAdd;
        private System.Windows.Forms.Panel panelCenter;
        private System.Windows.Forms.TextBox txtName;
        private SimpleDatabaseReplicator.UI.ConnectionStringSetup editor;
    }
}

