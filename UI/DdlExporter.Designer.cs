using System.Drawing;
using System.Windows.Forms;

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
            components = new System.ComponentModel.Container();
            grpSource = new GroupBox();
            cmbSource = new ComboBox();
            btnManageConnections = new Button();
            flowOptions = new FlowLayoutPanel();
            chkIncludeIndexes = new CheckBox();
            chkIncludeFks = new CheckBox();
            chkUseGuards = new CheckBox();
            grpObjects = new GroupBox();
            tlpLeft = new TableLayoutPanel();
            lvObjects = new ListView();
            colTable = new ColumnHeader();
            flowLeftButtons = new FlowLayoutPanel();
            btnLoadObjects = new Button();
            btnSelectAll = new Button();
            btnUnselectAll = new Button();
            rtbResults = new RichTextBox();
            flowBottom = new FlowLayoutPanel();
            btnClose = new Button();
            btnExport = new Button();
            btnCopy = new Button();
            btnGenerate = new Button();
            tableRoot = new TableLayoutPanel();

            SuspendLayout();

            // tableRoot
            tableRoot.ColumnCount = 2;
            tableRoot.RowCount = 3;
            tableRoot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            tableRoot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            tableRoot.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tableRoot.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            tableRoot.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tableRoot.Dock = DockStyle.Fill;
            tableRoot.Padding = new Padding(6);

            // grpSource
            grpSource.Text = "Source";
            grpSource.Dock = DockStyle.Fill;
            grpSource.Margin = new Padding(6);
            grpSource.Controls.Add(cmbSource);
            grpSource.Controls.Add(btnManageConnections);

            // cmbSource
            cmbSource.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbSource.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            cmbSource.Location = new Point(10, 25);
            cmbSource.Name = "cmbSource";
            cmbSource.Size = new Size(430, 33);

            // btnManageConnections
            btnManageConnections.Text = "Manage connections...";
            btnManageConnections.Location = new Point(10, 60);
            btnManageConnections.Size = new Size(180, 32);
            btnManageConnections.Click += btnManageConnections_Click;

            // flowOptions
            flowOptions.Dock = DockStyle.Fill;
            flowOptions.Margin = new Padding(6);
            flowOptions.FlowDirection = FlowDirection.LeftToRight;
            chkIncludeIndexes.Text = "Include Indexes"; chkIncludeIndexes.AutoSize = true; chkIncludeIndexes.Checked = true;
            chkIncludeFks.Text = "Include Foreign Keys"; chkIncludeFks.AutoSize = true; chkIncludeFks.Checked = true;
            chkUseGuards.Text = "Use IF EXISTS/IF NOT EXISTS guards"; chkUseGuards.AutoSize = true; chkUseGuards.Checked = true;
            flowOptions.Controls.Add(chkIncludeIndexes);
            flowOptions.Controls.Add(chkIncludeFks);
            flowOptions.Controls.Add(chkUseGuards);

            // grpObjects
            grpObjects.Text = "Objects";
            grpObjects.Dock = DockStyle.Fill;
            grpObjects.Margin = new Padding(6);
            grpObjects.Controls.Add(tlpLeft);

            // tlpLeft
            tlpLeft.ColumnCount = 1; tlpLeft.RowCount = 2;
            tlpLeft.Dock = DockStyle.Fill;
            tlpLeft.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            tlpLeft.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            // lvObjects
            lvObjects.CheckBoxes = true;
            lvObjects.Dock = DockStyle.Fill;
            lvObjects.HideSelection = false;
            lvObjects.MultiSelect = true;
            lvObjects.View = View.Details;
            lvObjects.HeaderStyle = ColumnHeaderStyle.None;
            colTable.Text = "Table";
            colTable.Width = 400;
            lvObjects.Columns.AddRange(new ColumnHeader[] { colTable });
            lvObjects.KeyDown += lvObjects_KeyDown;
            lvObjects.Resize += lvObjects_Resize;

            // flowLeftButtons
            flowLeftButtons.Dock = DockStyle.Fill;
            flowLeftButtons.FlowDirection = FlowDirection.LeftToRight;
            btnLoadObjects.Text = "Load Tables"; btnLoadObjects.Size = new Size(120, 32); btnLoadObjects.Click += btnLoadObjects_Click;
            btnSelectAll.Text = "Select All"; btnSelectAll.Size = new Size(100, 32); btnSelectAll.Click += btnSelectAll_Click;
            btnUnselectAll.Text = "Unselect All"; btnUnselectAll.Size = new Size(120, 32); btnUnselectAll.Click += btnUnselectAll_Click;
            flowLeftButtons.Controls.AddRange(new Control[] { btnLoadObjects, btnSelectAll, btnUnselectAll });

            tlpLeft.Controls.Add(lvObjects, 0, 0);
            tlpLeft.Controls.Add(flowLeftButtons, 0, 1);

            // rtbResults
            rtbResults.Dock = DockStyle.Fill;
            rtbResults.Font = new Font("Consolas", 9F);
            rtbResults.Margin = new Padding(6);

            // flowBottom
            flowBottom.Dock = DockStyle.Fill;
            flowBottom.FlowDirection = FlowDirection.RightToLeft;
            flowBottom.Margin = new Padding(6);
            btnClose.Text = "Close"; btnClose.Size = new Size(90, 32); btnClose.Click += btnClose_Click;
            btnExport.Text = "Export..."; btnExport.Size = new Size(90, 32); btnExport.Click += btnExport_Click;
            btnCopy.Text = "Copy"; btnCopy.Size = new Size(80, 32); btnCopy.Click += btnCopy_Click;
            btnGenerate.Text = "Generate"; btnGenerate.Size = new Size(90, 32); btnGenerate.Click += btnGenerate_Click;
            flowBottom.Controls.AddRange(new Control[] { btnClose, btnExport, btnCopy, btnGenerate });

            // Add to tableRoot
            tableRoot.Controls.Add(grpSource, 0, 0);
            tableRoot.Controls.Add(flowOptions, 1, 0);
            tableRoot.Controls.Add(grpObjects, 0, 1);
            tableRoot.Controls.Add(rtbResults, 1, 1);
            tableRoot.Controls.Add(flowBottom, 0, 2);
            tableRoot.SetColumnSpan(flowBottom, 2);

            // Form
            AutoScaleDimensions = new SizeF(144F, 144F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(1000, 680);
            Controls.Add(tableRoot);
            Name = "DdlExporter";
            Text = "DDL Exporter";

            ResumeLayout(false);
        }

        private GroupBox grpSource;
        private ComboBox cmbSource;
        private Button btnManageConnections;
        private FlowLayoutPanel flowOptions;
        private CheckBox chkIncludeIndexes;
        private CheckBox chkIncludeFks;
        private CheckBox chkUseGuards;
        private GroupBox grpObjects;
        private ListView lvObjects;
        private ColumnHeader colTable;
        private Button btnLoadObjects;
        private Button btnSelectAll;
        private Button btnUnselectAll;
        private RichTextBox rtbResults;
        private Button btnGenerate;
        private Button btnCopy;
        private Button btnExport;
        private Button btnClose;
        private TableLayoutPanel tableRoot;
        private TableLayoutPanel tlpLeft;
        private FlowLayoutPanel flowLeftButtons;
        private FlowLayoutPanel flowBottom;
    }
}
