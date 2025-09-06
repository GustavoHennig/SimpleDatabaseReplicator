using System.Drawing;
namespace SimpleDatabaseReplicator.UI
{
    partial class DdlExporter
    {
        private System.ComponentModel.IContainer components = null;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null)) components.Dispose();
            base.Dispose(disposing);
        }

        private void InitializeComponent()
        {
            grpSource = new System.Windows.Forms.GroupBox();
            cmbSource = new System.Windows.Forms.ComboBox();
            btnManageConnections = new System.Windows.Forms.Button();
            grpObjects = new System.Windows.Forms.GroupBox();
            lvObjects = new System.Windows.Forms.ListView();
            btnLoadObjects = new System.Windows.Forms.Button();
            btnSelectAll = new System.Windows.Forms.Button();
            btnUnselectAll = new System.Windows.Forms.Button();
            flowOptions = new System.Windows.Forms.FlowLayoutPanel();
            chkIncludeIndexes = new System.Windows.Forms.CheckBox();
            chkIncludeFks = new System.Windows.Forms.CheckBox();
            chkUseGuards = new System.Windows.Forms.CheckBox();
            rtbResults = new System.Windows.Forms.RichTextBox();
            btnGenerate = new System.Windows.Forms.Button();
            btnCopy = new System.Windows.Forms.Button();
            btnExport = new System.Windows.Forms.Button();
            btnClose = new System.Windows.Forms.Button();
            grpSource.SuspendLayout();
            grpObjects.SuspendLayout();
            flowOptions.SuspendLayout();
            SuspendLayout();
            // 
            // grpSource
            // 
            grpSource.Controls.Add(cmbSource);
            grpSource.Controls.Add(btnManageConnections);
            grpSource.Location = new Point(10, 10);
            grpSource.Name = "grpSource";
            grpSource.Size = new Size(460, 100);
            grpSource.TabIndex = 0;
            grpSource.TabStop = false;
            grpSource.Text = "Source";
            // 
            // cmbSource
            // 
            cmbSource.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            cmbSource.Location = new Point(10, 25);
            cmbSource.Name = "cmbSource";
            cmbSource.Size = new Size(430, 33);
            cmbSource.TabIndex = 0;
            // 
            // btnManageConnections
            // 
            btnManageConnections.Location = new Point(10, 60);
            btnManageConnections.Name = "btnManageConnections";
            btnManageConnections.Size = new Size(180, 32);
            btnManageConnections.TabIndex = 1;
            btnManageConnections.Text = "Manage connections...";
            btnManageConnections.Click += btnManageConnections_Click;
            // 
            // grpObjects
            // 
            grpObjects.Controls.Add(lvObjects);
            grpObjects.Controls.Add(btnLoadObjects);
            grpObjects.Controls.Add(btnSelectAll);
            grpObjects.Controls.Add(btnUnselectAll);
            grpObjects.Location = new Point(10, 120);
            grpObjects.Name = "grpObjects";
            grpObjects.Size = new Size(460, 400);
            grpObjects.TabIndex = 1;
            grpObjects.TabStop = false;
            grpObjects.Text = "Objects";
            // 
            // lvObjects
            // 
            lvObjects.CheckBoxes = true;
            lvObjects.Location = new Point(10, 20);
            lvObjects.Name = "lvObjects";
            lvObjects.Size = new Size(430, 330);
            lvObjects.TabIndex = 0;
            lvObjects.View = System.Windows.Forms.View.List;
            lvObjects.HideSelection = false;
            lvObjects.MultiSelect = true;
            lvObjects.KeyDown += lvObjects_KeyDown;
            // 
            // btnLoadObjects
            // 
            btnLoadObjects.Location = new Point(10, 360);
            btnLoadObjects.Name = "btnLoadObjects";
            btnLoadObjects.Size = new Size(120, 32);
            btnLoadObjects.TabIndex = 1;
            btnLoadObjects.Text = "Load Tables";
            btnLoadObjects.Click += btnLoadObjects_Click;
            // 
            // btnSelectAll
            // 
            btnSelectAll.Location = new Point(140, 360);
            btnSelectAll.Name = "btnSelectAll";
            btnSelectAll.Size = new Size(100, 32);
            btnSelectAll.TabIndex = 2;
            btnSelectAll.Text = "Select All";
            btnSelectAll.Click += btnSelectAll_Click;
            // 
            // btnUnselectAll
            // 
            btnUnselectAll.Location = new Point(250, 360);
            btnUnselectAll.Name = "btnUnselectAll";
            btnUnselectAll.Size = new Size(120, 32);
            btnUnselectAll.TabIndex = 3;
            btnUnselectAll.Text = "Unselect All";
            btnUnselectAll.Click += btnUnselectAll_Click;
            // 
            // flowOptions
            // 
            flowOptions.Controls.Add(chkIncludeIndexes);
            flowOptions.Controls.Add(chkIncludeFks);
            flowOptions.Controls.Add(chkUseGuards);
            flowOptions.FlowDirection = System.Windows.Forms.FlowDirection.LeftToRight;
            flowOptions.Location = new Point(480, 10);
            flowOptions.Name = "flowOptions";
            flowOptions.Size = new Size(470, 100);
            flowOptions.TabIndex = 2;
            // 
            // chkIncludeIndexes
            // 
            chkIncludeIndexes.AutoSize = true;
            chkIncludeIndexes.Checked = true;
            chkIncludeIndexes.CheckState = System.Windows.Forms.CheckState.Checked;
            chkIncludeIndexes.Location = new Point(3, 3);
            chkIncludeIndexes.Name = "chkIncludeIndexes";
            chkIncludeIndexes.Size = new Size(171, 29);
            chkIncludeIndexes.TabIndex = 0;
            chkIncludeIndexes.Text = "Include Indexes";
            // 
            // chkIncludeFks
            // 
            chkIncludeFks.AutoSize = true;
            chkIncludeFks.Checked = true;
            chkIncludeFks.CheckState = System.Windows.Forms.CheckState.Checked;
            chkIncludeFks.Location = new Point(180, 3);
            chkIncludeFks.Name = "chkIncludeFks";
            chkIncludeFks.Size = new Size(215, 29);
            chkIncludeFks.TabIndex = 1;
            chkIncludeFks.Text = "Include Foreign Keys";
            // 
            // chkUseGuards
            // 
            chkUseGuards.AutoSize = true;
            chkUseGuards.Checked = true;
            chkUseGuards.CheckState = System.Windows.Forms.CheckState.Checked;
            chkUseGuards.Location = new Point(3, 38);
            chkUseGuards.Name = "chkUseGuards";
            chkUseGuards.Size = new Size(365, 29);
            chkUseGuards.TabIndex = 2;
            chkUseGuards.Text = "Use IF EXISTS/IF NOT EXISTS guards";
            // 
            // rtbResults
            // 
            rtbResults.Font = new Font("Consolas", 9F);
            rtbResults.Location = new Point(480, 120);
            rtbResults.Name = "rtbResults";
            rtbResults.Size = new Size(470, 400);
            rtbResults.TabIndex = 3;
            rtbResults.Text = "";
            // 
            // btnGenerate
            // 
            btnGenerate.Location = new Point(480, 530);
            btnGenerate.Name = "btnGenerate";
            btnGenerate.Size = new Size(90, 32);
            btnGenerate.TabIndex = 4;
            btnGenerate.Text = "Generate";
            btnGenerate.Click += btnGenerate_Click;
            // 
            // btnCopy
            // 
            btnCopy.Location = new Point(580, 530);
            btnCopy.Name = "btnCopy";
            btnCopy.Size = new Size(80, 32);
            btnCopy.TabIndex = 5;
            btnCopy.Text = "Copy";
            btnCopy.Click += btnCopy_Click;
            // 
            // btnExport
            // 
            btnExport.Location = new Point(670, 530);
            btnExport.Name = "btnExport";
            btnExport.Size = new Size(90, 32);
            btnExport.TabIndex = 6;
            btnExport.Text = "Export...";
            btnExport.Click += btnExport_Click;
            // 
            // btnClose
            // 
            btnClose.Location = new Point(860, 530);
            btnClose.Name = "btnClose";
            btnClose.Size = new Size(90, 32);
            btnClose.TabIndex = 7;
            btnClose.Text = "Close";
            btnClose.Click += btnClose_Click;
            // 
            // DdlExporter
            // 
            AutoScaleDimensions = new SizeF(144F, 144F);
            AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi;
            ClientSize = new Size(1001, 667);
            Controls.Add(grpSource);
            Controls.Add(grpObjects);
            Controls.Add(flowOptions);
            Controls.Add(rtbResults);
            Controls.Add(btnGenerate);
            Controls.Add(btnCopy);
            Controls.Add(btnExport);
            Controls.Add(btnClose);
            Name = "DdlExporter";
            Text = "DDL Exporter";
            grpSource.ResumeLayout(false);
            grpObjects.ResumeLayout(false);
            flowOptions.ResumeLayout(false);
            flowOptions.PerformLayout();
            ResumeLayout(false);
        }

        private System.Windows.Forms.GroupBox grpSource;
        private System.Windows.Forms.ComboBox cmbSource;
        private System.Windows.Forms.Button btnManageConnections;
        private System.Windows.Forms.GroupBox grpObjects;
        private System.Windows.Forms.ListView lvObjects;
        private System.Windows.Forms.Button btnLoadObjects;
        private System.Windows.Forms.Button btnSelectAll;
        private System.Windows.Forms.Button btnUnselectAll;
        private System.Windows.Forms.FlowLayoutPanel flowOptions;
        private System.Windows.Forms.CheckBox chkIncludeIndexes;
        private System.Windows.Forms.CheckBox chkIncludeFks;
        private System.Windows.Forms.CheckBox chkUseGuards;
        private System.Windows.Forms.RichTextBox rtbResults;
        private System.Windows.Forms.Button btnGenerate;
        private System.Windows.Forms.Button btnCopy;
        private System.Windows.Forms.Button btnExport;
        private System.Windows.Forms.Button btnClose;
    }
}
