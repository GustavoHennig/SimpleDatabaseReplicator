using System.Drawing;

namespace SimpleDatabaseReplicator.UI
{
    partial class SchemaCompare
    {
        /// <summary>
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            this.tableLayoutPanel = new System.Windows.Forms.TableLayoutPanel();
            this.grpSource = new System.Windows.Forms.GroupBox();
            this.connSource = new SimpleDatabaseReplicator.UI.ConnectionStringSetup();
            this.grpTarget = new System.Windows.Forms.GroupBox();
            this.connTarget = new SimpleDatabaseReplicator.UI.ConnectionStringSetup();
            this.flowOptions = new System.Windows.Forms.FlowLayoutPanel();
            this.chkIncludePartitions = new System.Windows.Forms.CheckBox();
            this.chkIncludeIndexes = new System.Windows.Forms.CheckBox();
            this.chkIncludeFks = new System.Windows.Forms.CheckBox();
            this.chkUseGuards = new System.Windows.Forms.CheckBox();
            this.lblStatus = new System.Windows.Forms.Label();
            this.rtbResults = new System.Windows.Forms.RichTextBox();
            this.flowButtons = new System.Windows.Forms.FlowLayoutPanel();
            this.btnCompare = new System.Windows.Forms.Button();
            this.btnExport = new System.Windows.Forms.Button();
            this.btnClose = new System.Windows.Forms.Button();
            this.btnCopy = new System.Windows.Forms.Button();
            this.tableLayoutPanel.SuspendLayout();
            this.grpSource.SuspendLayout();
            this.grpTarget.SuspendLayout();
            this.flowOptions.SuspendLayout();
            this.flowButtons.SuspendLayout();
            this.SuspendLayout();
            // 
            // tableLayoutPanel
            // 
            this.tableLayoutPanel.ColumnCount = 1;
            this.tableLayoutPanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100F));
            this.tableLayoutPanel.Controls.Add(this.grpSource, 0, 0);
            this.tableLayoutPanel.Controls.Add(this.grpTarget, 0, 1);
            this.tableLayoutPanel.Controls.Add(this.flowOptions, 0, 2);
            this.tableLayoutPanel.Controls.Add(this.rtbResults, 0, 3);
            this.tableLayoutPanel.Controls.Add(this.flowButtons, 0, 4);
            this.tableLayoutPanel.Dock = System.Windows.Forms.DockStyle.Fill;
            this.tableLayoutPanel.Location = new System.Drawing.Point(0, 0);
            this.tableLayoutPanel.Name = "tableLayoutPanel";
            this.tableLayoutPanel.RowCount = 5;
            this.tableLayoutPanel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 150F));
            this.tableLayoutPanel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 150F));
            this.tableLayoutPanel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 36F));
            this.tableLayoutPanel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 100F));
            this.tableLayoutPanel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 40F));
            this.tableLayoutPanel.Size = new System.Drawing.Size(884, 561);
            this.tableLayoutPanel.TabIndex = 0;
            // 
            // grpSource
            // 
            this.grpSource.Controls.Add(this.connSource);
            this.grpSource.Dock = System.Windows.Forms.DockStyle.Fill;
            this.grpSource.Location = new System.Drawing.Point(3, 3);
            this.grpSource.Name = "grpSource";
            this.grpSource.Size = new System.Drawing.Size(878, 144);
            this.grpSource.TabIndex = 0;
            this.grpSource.TabStop = false;
            this.grpSource.Text = "Source";
            // 
            // connSource
            // 
            this.connSource.Dock = System.Windows.Forms.DockStyle.Fill;
            this.connSource.Location = new System.Drawing.Point(3, 19);
            this.connSource.Name = "connSource";
            this.connSource.Size = new System.Drawing.Size(872, 122);
            this.connSource.TabIndex = 0;
            // 
            // grpTarget
            // 
            this.grpTarget.Controls.Add(this.connTarget);
            this.grpTarget.Dock = System.Windows.Forms.DockStyle.Fill;
            this.grpTarget.Location = new System.Drawing.Point(3, 153);
            this.grpTarget.Name = "grpTarget";
            this.grpTarget.Size = new System.Drawing.Size(878, 144);
            this.grpTarget.TabIndex = 1;
            this.grpTarget.TabStop = false;
            this.grpTarget.Text = "Target";
            // 
            // connTarget
            // 
            this.connTarget.Dock = System.Windows.Forms.DockStyle.Fill;
            this.connTarget.Location = new System.Drawing.Point(3, 19);
            this.connTarget.Name = "connTarget";
            this.connTarget.Size = new System.Drawing.Size(872, 122);
            this.connTarget.TabIndex = 0;
            // 
            // flowOptions
            // 
            this.flowOptions.AutoSize = true;
            this.flowOptions.Controls.Add(this.chkIncludePartitions);
            this.flowOptions.Controls.Add(this.chkIncludeIndexes);
            this.flowOptions.Controls.Add(this.chkIncludeFks);
            this.flowOptions.Controls.Add(this.chkUseGuards);
            this.flowOptions.Controls.Add(this.lblStatus);
            this.flowOptions.Dock = System.Windows.Forms.DockStyle.Fill;
            this.flowOptions.Location = new System.Drawing.Point(3, 303);
            this.flowOptions.Name = "flowOptions";
            this.flowOptions.Size = new System.Drawing.Size(878, 30);
            this.flowOptions.TabIndex = 2;
            // 
            // chkIncludePartitions
            // 
            this.chkIncludePartitions.AutoSize = true;
            this.chkIncludePartitions.Location = new System.Drawing.Point(3, 3);
            this.chkIncludePartitions.Name = "chkIncludePartitions";
            this.chkIncludePartitions.Size = new System.Drawing.Size(163, 19);
            this.chkIncludePartitions.TabIndex = 0;
            this.chkIncludePartitions.Text = "Include partitions in compare";
            this.chkIncludePartitions.UseVisualStyleBackColor = true;
            // 
            // chkIncludeIndexes
            // 
            this.chkIncludeIndexes.AutoSize = true;
            this.chkIncludeIndexes.Checked = true;
            this.chkIncludeIndexes.CheckState = System.Windows.Forms.CheckState.Checked;
            this.chkIncludeIndexes.Location = new System.Drawing.Point(172, 3);
            this.chkIncludeIndexes.Name = "chkIncludeIndexes";
            this.chkIncludeIndexes.Size = new System.Drawing.Size(107, 19);
            this.chkIncludeIndexes.TabIndex = 1;
            this.chkIncludeIndexes.Text = "Include Indexes";
            this.chkIncludeIndexes.UseVisualStyleBackColor = true;
            // 
            // chkIncludeFks
            // 
            this.chkIncludeFks.AutoSize = true;
            this.chkIncludeFks.Checked = true;
            this.chkIncludeFks.CheckState = System.Windows.Forms.CheckState.Checked;
            this.chkIncludeFks.Location = new System.Drawing.Point(285, 3);
            this.chkIncludeFks.Name = "chkIncludeFks";
            this.chkIncludeFks.Size = new System.Drawing.Size(148, 19);
            this.chkIncludeFks.TabIndex = 2;
            this.chkIncludeFks.Text = "Include Foreign Keys";
            this.chkIncludeFks.UseVisualStyleBackColor = true;
            // 
            // chkUseGuards
            // 
            this.chkUseGuards.AutoSize = true;
            this.chkUseGuards.Checked = true;
            this.chkUseGuards.CheckState = System.Windows.Forms.CheckState.Checked;
            this.chkUseGuards.Location = new System.Drawing.Point(439, 3);
            this.chkUseGuards.Name = "chkUseGuards";
            this.chkUseGuards.Size = new System.Drawing.Size(216, 19);
            this.chkUseGuards.TabIndex = 3;
            this.chkUseGuards.Text = "Use IF [NOT] EXISTS guards if available";
            this.chkUseGuards.UseVisualStyleBackColor = true;
            // 
            // lblStatus
            // 
            this.lblStatus.AutoSize = true;
            this.lblStatus.Name = "lblStatus";
            this.lblStatus.Padding = new System.Windows.Forms.Padding(20, 3, 0, 0);
            this.lblStatus.TabIndex = 4;
            this.lblStatus.Text = "Ready";
            // 
            // rtbResults
            // 
            this.rtbResults.Dock = System.Windows.Forms.DockStyle.Fill;
            this.rtbResults.Location = new System.Drawing.Point(3, 339);
            this.rtbResults.Name = "rtbResults";
            this.rtbResults.Size = new System.Drawing.Size(878, 179);
            this.rtbResults.TabIndex = 3;
            this.rtbResults.Text = "";
            this.rtbResults.Font = new Font("Consolas", 9F);
            // 
            // flowButtons
            // 
            this.flowButtons.Controls.Add(this.btnCompare);
            this.flowButtons.Controls.Add(this.btnExport);
            this.flowButtons.Controls.Add(this.btnClose);
            this.flowButtons.Controls.Add(this.btnCopy);
            this.flowButtons.Dock = System.Windows.Forms.DockStyle.Fill;
            this.flowButtons.FlowDirection = System.Windows.Forms.FlowDirection.RightToLeft;
            this.flowButtons.Location = new System.Drawing.Point(3, 524);
            this.flowButtons.Name = "flowButtons";
            this.flowButtons.Size = new System.Drawing.Size(878, 34);
            this.flowButtons.TabIndex = 4;
            // 
            // btnCompare
            // 
            this.btnCompare.Location = new System.Drawing.Point(790, 3);
            this.btnCompare.Name = "btnCompare";
            this.btnCompare.Size = new System.Drawing.Size(85, 27);
            this.btnCompare.TabIndex = 0;
            this.btnCompare.Text = "Compare";
            this.btnCompare.UseVisualStyleBackColor = true;
            this.btnCompare.Click += this.btnCompare_Click;
            // 
            // btnExport
            // 
            this.btnExport.Enabled = false;
            this.btnExport.Location = new System.Drawing.Point(699, 3);
            this.btnExport.Name = "btnExport";
            this.btnExport.Size = new System.Drawing.Size(85, 27);
            this.btnExport.TabIndex = 1;
            this.btnExport.Text = "Export DDL";
            this.btnExport.UseVisualStyleBackColor = true;
            this.btnExport.Click += this.btnExport_Click;
            // 
            // btnClose
            // 
            this.btnClose.Location = new System.Drawing.Point(608, 3);
            this.btnClose.Name = "btnClose";
            this.btnClose.Size = new System.Drawing.Size(85, 27);
            this.btnClose.TabIndex = 2;
            this.btnClose.Text = "Close";
            this.btnClose.UseVisualStyleBackColor = true;
            this.btnClose.Click += this.btnClose_Click;
            // 
            // btnCopy
            // 
            this.btnCopy.Name = "btnCopy";
            this.btnCopy.Size = new System.Drawing.Size(85, 27);
            this.btnCopy.TabIndex = 3;
            this.btnCopy.Text = "Copy";
            this.btnCopy.UseVisualStyleBackColor = true;
            this.btnCopy.Click += this.btnCopy_Click;
            // 
            // SchemaCompare
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(96F, 96F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi;
            this.ClientSize = new System.Drawing.Size(884, 561);
            this.Controls.Add(this.tableLayoutPanel);
            this.Name = "SchemaCompare";
            this.StartPosition = System.Windows.Forms.FormStartPosition.CenterParent;
            this.Text = "Schema Compare & DDL Exporter";
            this.tableLayoutPanel.ResumeLayout(false);
            this.tableLayoutPanel.PerformLayout();
            this.grpSource.ResumeLayout(false);
            this.grpTarget.ResumeLayout(false);
            this.flowOptions.ResumeLayout(false);
            this.flowOptions.PerformLayout();
            this.flowButtons.ResumeLayout(false);
            this.ResumeLayout(false);
        }

        #endregion

        private System.Windows.Forms.TableLayoutPanel tableLayoutPanel;
        private System.Windows.Forms.GroupBox grpSource;
        private System.Windows.Forms.GroupBox grpTarget;
        private ConnectionStringSetup connSource;
        private ConnectionStringSetup connTarget;
        private System.Windows.Forms.FlowLayoutPanel flowOptions;
        private System.Windows.Forms.CheckBox chkIncludePartitions;
        private System.Windows.Forms.CheckBox chkIncludeIndexes;
        private System.Windows.Forms.CheckBox chkIncludeFks;
        private System.Windows.Forms.CheckBox chkUseGuards;
        private System.Windows.Forms.RichTextBox rtbResults;
        private System.Windows.Forms.FlowLayoutPanel flowButtons;
        private System.Windows.Forms.Button btnCompare;
        private System.Windows.Forms.Button btnExport;
        private System.Windows.Forms.Button btnClose;
        private System.Windows.Forms.Button btnCopy;
        private System.Windows.Forms.Label lblStatus;
    }
}
