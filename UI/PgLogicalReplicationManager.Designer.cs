using System.Windows.Forms;

namespace SimpleDatabaseReplicator.UI
{
    partial class PgLogicalReplicationManager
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

        #region Windows Form Designer generated code

        private void InitializeComponent()
        {
            components = new System.ComponentModel.Container();
            rootPanel = new TableLayoutPanel();
            configBar = new FlowLayoutPanel();
            lblConfigurationLabel = new Label();
            cmbConfiguration = new ComboBox();
            lblNameLabel = new Label();
            txtName = new TextBox();
            btnNew = new Button();
            btnSave = new Button();
            btnDelete = new Button();
            btnConnections = new Button();
            sidesPanel = new TableLayoutPanel();
            grpServerA = new GroupBox();
            layoutServerA = new TableLayoutPanel();
            lblConnectionA = new Label();
            cmbConnectionA = new ComboBox();
            lblReplicationSetA = new Label();
            cmbSetA = new ComboBox();
            btnLoadA = new Button();
            lblStatusA = new Label();
            grpServerB = new GroupBox();
            layoutServerB = new TableLayoutPanel();
            lblConnectionB = new Label();
            cmbConnectionB = new ComboBox();
            lblReplicationSetB = new Label();
            cmbSetB = new ComboBox();
            btnLoadB = new Button();
            lblStatusB = new Label();
            filterBar = new FlowLayoutPanel();
            lblTablesFilter = new Label();
            txtFilter = new TextBox();
            lblDisplayFilter = new Label();
            cmbFilter = new ComboBox();
            btnRefresh = new Button();
            btnRefreshSets = new Button();
            btnApply = new Button();
            grid = new DataGridView();
            colSchema = new DataGridViewTextBoxColumn();
            colTable = new DataGridViewTextBoxColumn();
            colExistsA = new DataGridViewTextBoxColumn();
            colExistsB = new DataGridViewTextBoxColumn();
            colSyncAToB = new DataGridViewCheckBoxColumn();
            colSyncBToA = new DataGridViewCheckBoxColumn();
            colSetsA = new DataGridViewTextBoxColumn();
            colSetsB = new DataGridViewTextBoxColumn();
            colDataSync = new DataGridViewLinkColumn();
            lblSummary = new Label();
            previewShortcutMenu = new ContextMenuStrip(components);
            menuAToB = new ToolStripMenuItem();
            menuBToA = new ToolStripMenuItem();
            rootPanel.SuspendLayout();
            configBar.SuspendLayout();
            sidesPanel.SuspendLayout();
            grpServerA.SuspendLayout();
            layoutServerA.SuspendLayout();
            grpServerB.SuspendLayout();
            layoutServerB.SuspendLayout();
            filterBar.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)grid).BeginInit();
            previewShortcutMenu.SuspendLayout();
            SuspendLayout();
            // 
            // rootPanel
            // 
            rootPanel.ColumnCount = 1;
            rootPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            rootPanel.Controls.Add(configBar, 0, 0);
            rootPanel.Controls.Add(sidesPanel, 0, 1);
            rootPanel.Controls.Add(filterBar, 0, 2);
            rootPanel.Controls.Add(grid, 0, 3);
            rootPanel.Controls.Add(lblSummary, 0, 4);
            rootPanel.Dock = DockStyle.Fill;
            rootPanel.Location = new System.Drawing.Point(0, 0);
            rootPanel.Margin = new Padding(4, 4, 4, 4);
            rootPanel.Name = "rootPanel";
            rootPanel.Padding = new Padding(12, 12, 12, 12);
            rootPanel.RowCount = 5;
            rootPanel.RowStyles.Add(new RowStyle());
            rootPanel.RowStyles.Add(new RowStyle());
            rootPanel.RowStyles.Add(new RowStyle());
            rootPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            rootPanel.RowStyles.Add(new RowStyle());
            rootPanel.Size = new System.Drawing.Size(1887, 1086);
            rootPanel.TabIndex = 1;
            // 
            // configBar
            // 
            configBar.AutoSize = true;
            configBar.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            configBar.Controls.Add(lblConfigurationLabel);
            configBar.Controls.Add(cmbConfiguration);
            configBar.Controls.Add(lblNameLabel);
            configBar.Controls.Add(txtName);
            configBar.Controls.Add(btnNew);
            configBar.Controls.Add(btnSave);
            configBar.Controls.Add(btnDelete);
            configBar.Controls.Add(btnConnections);
            configBar.Dock = DockStyle.Top;
            configBar.Location = new System.Drawing.Point(16, 16);
            configBar.Margin = new Padding(4, 4, 4, 4);
            configBar.Name = "configBar";
            configBar.Padding = new Padding(0, 4, 0, 4);
            configBar.Size = new System.Drawing.Size(1855, 61);
            configBar.TabIndex = 0;
            configBar.WrapContents = false;
            // 
            // lblConfigurationLabel
            // 
            lblConfigurationLabel.AutoSize = true;
            lblConfigurationLabel.Location = new System.Drawing.Point(12, 14);
            lblConfigurationLabel.Margin = new Padding(12, 10, 4, 0);
            lblConfigurationLabel.Name = "lblConfigurationLabel";
            lblConfigurationLabel.Size = new System.Drawing.Size(122, 25);
            lblConfigurationLabel.TabIndex = 0;
            lblConfigurationLabel.Text = "Configuração:";
            // 
            // cmbConfiguration
            // 
            cmbConfiguration.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbConfiguration.Location = new System.Drawing.Point(142, 8);
            cmbConfiguration.Margin = new Padding(4, 4, 4, 4);
            cmbConfiguration.Name = "cmbConfiguration";
            cmbConfiguration.Size = new System.Drawing.Size(343, 33);
            cmbConfiguration.TabIndex = 1;
            // 
            // lblNameLabel
            // 
            lblNameLabel.AutoSize = true;
            lblNameLabel.Location = new System.Drawing.Point(501, 14);
            lblNameLabel.Margin = new Padding(12, 10, 4, 0);
            lblNameLabel.Name = "lblNameLabel";
            lblNameLabel.Size = new System.Drawing.Size(65, 25);
            lblNameLabel.TabIndex = 2;
            lblNameLabel.Text = "Nome:";
            // 
            // txtName
            // 
            txtName.Location = new System.Drawing.Point(574, 8);
            txtName.Margin = new Padding(4, 4, 4, 4);
            txtName.Name = "txtName";
            txtName.Size = new System.Drawing.Size(328, 31);
            txtName.TabIndex = 3;
            // 
            // btnNew
            // 
            btnNew.AutoSize = true;
            btnNew.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btnNew.Location = new System.Drawing.Point(910, 8);
            btnNew.Margin = new Padding(4, 4, 4, 4);
            btnNew.MinimumSize = new System.Drawing.Size(0, 45);
            btnNew.Name = "btnNew";
            btnNew.Padding = new Padding(12, 3, 12, 3);
            btnNew.Size = new System.Drawing.Size(88, 45);
            btnNew.TabIndex = 4;
            btnNew.Text = "Nova";
            btnNew.UseVisualStyleBackColor = true;
            // 
            // btnSave
            // 
            btnSave.AutoSize = true;
            btnSave.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btnSave.Location = new System.Drawing.Point(1006, 8);
            btnSave.Margin = new Padding(4, 4, 4, 4);
            btnSave.MinimumSize = new System.Drawing.Size(0, 45);
            btnSave.Name = "btnSave";
            btnSave.Padding = new Padding(12, 3, 12, 3);
            btnSave.Size = new System.Drawing.Size(201, 45);
            btnSave.TabIndex = 5;
            btnSave.Text = "Salvar configuração";
            btnSave.UseVisualStyleBackColor = true;
            // 
            // btnDelete
            // 
            btnDelete.AutoSize = true;
            btnDelete.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btnDelete.Location = new System.Drawing.Point(1215, 8);
            btnDelete.Margin = new Padding(4, 4, 4, 4);
            btnDelete.MinimumSize = new System.Drawing.Size(0, 45);
            btnDelete.Name = "btnDelete";
            btnDelete.Padding = new Padding(12, 3, 12, 3);
            btnDelete.Size = new System.Drawing.Size(95, 45);
            btnDelete.TabIndex = 6;
            btnDelete.Text = "Excluir";
            btnDelete.UseVisualStyleBackColor = true;
            // 
            // btnConnections
            // 
            btnConnections.AutoSize = true;
            btnConnections.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btnConnections.Location = new System.Drawing.Point(1318, 8);
            btnConnections.Margin = new Padding(4, 4, 4, 4);
            btnConnections.MinimumSize = new System.Drawing.Size(0, 45);
            btnConnections.Name = "btnConnections";
            btnConnections.Padding = new Padding(12, 3, 12, 3);
            btnConnections.Size = new System.Drawing.Size(135, 45);
            btnConnections.TabIndex = 7;
            btnConnections.Text = "Conexões...";
            btnConnections.UseVisualStyleBackColor = true;
            // 
            // sidesPanel
            // 
            sidesPanel.AutoSize = true;
            sidesPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            sidesPanel.ColumnCount = 1;
            sidesPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            sidesPanel.Controls.Add(grpServerA, 0, 0);
            sidesPanel.Controls.Add(grpServerB, 0, 1);
            sidesPanel.Dock = DockStyle.Fill;
            sidesPanel.Location = new System.Drawing.Point(16, 85);
            sidesPanel.Margin = new Padding(4, 4, 4, 4);
            sidesPanel.Name = "sidesPanel";
            sidesPanel.Padding = new Padding(0, 6, 0, 6);
            sidesPanel.RowCount = 2;
            sidesPanel.RowStyles.Add(new RowStyle());
            sidesPanel.RowStyles.Add(new RowStyle());
            sidesPanel.Size = new System.Drawing.Size(1855, 252);
            sidesPanel.TabIndex = 1;
            // 
            // grpServerA
            // 
            grpServerA.AutoSize = true;
            grpServerA.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            grpServerA.Controls.Add(layoutServerA);
            grpServerA.Dock = DockStyle.Fill;
            grpServerA.Location = new System.Drawing.Point(0, 10);
            grpServerA.Margin = new Padding(0, 4, 0, 4);
            grpServerA.Name = "grpServerA";
            grpServerA.Padding = new Padding(12, 12, 12, 9);
            grpServerA.Size = new System.Drawing.Size(1855, 112);
            grpServerA.TabIndex = 0;
            grpServerA.TabStop = false;
            grpServerA.Text = "Servidor A";
            // 
            // layoutServerA
            // 
            layoutServerA.AutoSize = true;
            layoutServerA.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            layoutServerA.ColumnCount = 6;
            layoutServerA.ColumnStyles.Add(new ColumnStyle());
            layoutServerA.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 352F));
            layoutServerA.ColumnStyles.Add(new ColumnStyle());
            layoutServerA.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 278F));
            layoutServerA.ColumnStyles.Add(new ColumnStyle());
            layoutServerA.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layoutServerA.Controls.Add(lblConnectionA, 0, 0);
            layoutServerA.Controls.Add(cmbConnectionA, 1, 0);
            layoutServerA.Controls.Add(lblReplicationSetA, 2, 0);
            layoutServerA.Controls.Add(cmbSetA, 3, 0);
            layoutServerA.Controls.Add(btnLoadA, 4, 0);
            layoutServerA.Controls.Add(lblStatusA, 5, 0);
            layoutServerA.Dock = DockStyle.Fill;
            layoutServerA.Location = new System.Drawing.Point(12, 36);
            layoutServerA.Margin = new Padding(0);
            layoutServerA.Name = "layoutServerA";
            layoutServerA.RowCount = 1;
            layoutServerA.RowStyles.Add(new RowStyle());
            layoutServerA.Size = new System.Drawing.Size(1831, 67);
            layoutServerA.TabIndex = 0;
            // 
            // lblConnectionA
            // 
            lblConnectionA.AutoSize = true;
            lblConnectionA.Location = new System.Drawing.Point(12, 10);
            lblConnectionA.Margin = new Padding(12, 10, 4, 0);
            lblConnectionA.Name = "lblConnectionA";
            lblConnectionA.Size = new System.Drawing.Size(85, 25);
            lblConnectionA.TabIndex = 0;
            lblConnectionA.Text = "Conexão:";
            // 
            // cmbConnectionA
            // 
            cmbConnectionA.Dock = DockStyle.Fill;
            cmbConnectionA.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbConnectionA.Location = new System.Drawing.Point(105, 4);
            cmbConnectionA.Margin = new Padding(4, 4, 4, 4);
            cmbConnectionA.Name = "cmbConnectionA";
            cmbConnectionA.Size = new System.Drawing.Size(344, 33);
            cmbConnectionA.TabIndex = 1;
            // 
            // lblReplicationSetA
            // 
            lblReplicationSetA.AutoSize = true;
            lblReplicationSetA.Location = new System.Drawing.Point(465, 10);
            lblReplicationSetA.Margin = new Padding(12, 10, 4, 0);
            lblReplicationSetA.Name = "lblReplicationSetA";
            lblReplicationSetA.Size = new System.Drawing.Size(130, 25);
            lblReplicationSetA.TabIndex = 2;
            lblReplicationSetA.Text = "Replication set:";
            // 
            // cmbSetA
            // 
            cmbSetA.Dock = DockStyle.Fill;
            cmbSetA.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbSetA.Enabled = false;
            cmbSetA.Location = new System.Drawing.Point(603, 4);
            cmbSetA.Margin = new Padding(4, 4, 4, 4);
            cmbSetA.Name = "cmbSetA";
            cmbSetA.Size = new System.Drawing.Size(270, 33);
            cmbSetA.TabIndex = 3;
            // 
            // btnLoadA
            // 
            btnLoadA.AutoSize = true;
            btnLoadA.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btnLoadA.Location = new System.Drawing.Point(881, 4);
            btnLoadA.Margin = new Padding(4, 4, 4, 4);
            btnLoadA.MinimumSize = new System.Drawing.Size(0, 45);
            btnLoadA.Name = "btnLoadA";
            btnLoadA.Padding = new Padding(12, 3, 12, 3);
            btnLoadA.Size = new System.Drawing.Size(199, 45);
            btnLoadA.TabIndex = 4;
            btnLoadA.Text = "Carregar servidor A";
            btnLoadA.UseVisualStyleBackColor = true;
            // 
            // lblStatusA
            // 
            lblStatusA.Dock = DockStyle.Fill;
            lblStatusA.ForeColor = System.Drawing.Color.DimGray;
            lblStatusA.Location = new System.Drawing.Point(1096, 6);
            lblStatusA.Margin = new Padding(12, 6, 4, 4);
            lblStatusA.MinimumSize = new System.Drawing.Size(180, 57);
            lblStatusA.Name = "lblStatusA";
            lblStatusA.Size = new System.Drawing.Size(731, 57);
            lblStatusA.TabIndex = 5;
            lblStatusA.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // grpServerB
            // 
            grpServerB.AutoSize = true;
            grpServerB.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            grpServerB.Controls.Add(layoutServerB);
            grpServerB.Dock = DockStyle.Fill;
            grpServerB.Location = new System.Drawing.Point(0, 130);
            grpServerB.Margin = new Padding(0, 4, 0, 4);
            grpServerB.Name = "grpServerB";
            grpServerB.Padding = new Padding(12, 12, 12, 9);
            grpServerB.Size = new System.Drawing.Size(1855, 112);
            grpServerB.TabIndex = 1;
            grpServerB.TabStop = false;
            grpServerB.Text = "Servidor B";
            // 
            // layoutServerB
            // 
            layoutServerB.AutoSize = true;
            layoutServerB.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            layoutServerB.ColumnCount = 6;
            layoutServerB.ColumnStyles.Add(new ColumnStyle());
            layoutServerB.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 352F));
            layoutServerB.ColumnStyles.Add(new ColumnStyle());
            layoutServerB.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 278F));
            layoutServerB.ColumnStyles.Add(new ColumnStyle());
            layoutServerB.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layoutServerB.Controls.Add(lblConnectionB, 0, 0);
            layoutServerB.Controls.Add(cmbConnectionB, 1, 0);
            layoutServerB.Controls.Add(lblReplicationSetB, 2, 0);
            layoutServerB.Controls.Add(cmbSetB, 3, 0);
            layoutServerB.Controls.Add(btnLoadB, 4, 0);
            layoutServerB.Controls.Add(lblStatusB, 5, 0);
            layoutServerB.Dock = DockStyle.Fill;
            layoutServerB.Location = new System.Drawing.Point(12, 36);
            layoutServerB.Margin = new Padding(0);
            layoutServerB.Name = "layoutServerB";
            layoutServerB.RowCount = 1;
            layoutServerB.RowStyles.Add(new RowStyle());
            layoutServerB.Size = new System.Drawing.Size(1831, 67);
            layoutServerB.TabIndex = 0;
            // 
            // lblConnectionB
            // 
            lblConnectionB.AutoSize = true;
            lblConnectionB.Location = new System.Drawing.Point(12, 10);
            lblConnectionB.Margin = new Padding(12, 10, 4, 0);
            lblConnectionB.Name = "lblConnectionB";
            lblConnectionB.Size = new System.Drawing.Size(85, 25);
            lblConnectionB.TabIndex = 0;
            lblConnectionB.Text = "Conexão:";
            // 
            // cmbConnectionB
            // 
            cmbConnectionB.Dock = DockStyle.Fill;
            cmbConnectionB.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbConnectionB.Location = new System.Drawing.Point(105, 4);
            cmbConnectionB.Margin = new Padding(4, 4, 4, 4);
            cmbConnectionB.Name = "cmbConnectionB";
            cmbConnectionB.Size = new System.Drawing.Size(344, 33);
            cmbConnectionB.TabIndex = 1;
            // 
            // lblReplicationSetB
            // 
            lblReplicationSetB.AutoSize = true;
            lblReplicationSetB.Location = new System.Drawing.Point(465, 10);
            lblReplicationSetB.Margin = new Padding(12, 10, 4, 0);
            lblReplicationSetB.Name = "lblReplicationSetB";
            lblReplicationSetB.Size = new System.Drawing.Size(130, 25);
            lblReplicationSetB.TabIndex = 2;
            lblReplicationSetB.Text = "Replication set:";
            // 
            // cmbSetB
            // 
            cmbSetB.Dock = DockStyle.Fill;
            cmbSetB.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbSetB.Enabled = false;
            cmbSetB.Location = new System.Drawing.Point(603, 4);
            cmbSetB.Margin = new Padding(4, 4, 4, 4);
            cmbSetB.Name = "cmbSetB";
            cmbSetB.Size = new System.Drawing.Size(270, 33);
            cmbSetB.TabIndex = 3;
            // 
            // btnLoadB
            // 
            btnLoadB.AutoSize = true;
            btnLoadB.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btnLoadB.Location = new System.Drawing.Point(881, 4);
            btnLoadB.Margin = new Padding(4, 4, 4, 4);
            btnLoadB.MinimumSize = new System.Drawing.Size(0, 45);
            btnLoadB.Name = "btnLoadB";
            btnLoadB.Padding = new Padding(12, 3, 12, 3);
            btnLoadB.Size = new System.Drawing.Size(197, 45);
            btnLoadB.TabIndex = 4;
            btnLoadB.Text = "Carregar servidor B";
            btnLoadB.UseVisualStyleBackColor = true;
            // 
            // lblStatusB
            // 
            lblStatusB.Dock = DockStyle.Fill;
            lblStatusB.ForeColor = System.Drawing.Color.DimGray;
            lblStatusB.Location = new System.Drawing.Point(1094, 6);
            lblStatusB.Margin = new Padding(12, 6, 4, 4);
            lblStatusB.MinimumSize = new System.Drawing.Size(180, 57);
            lblStatusB.Name = "lblStatusB";
            lblStatusB.Size = new System.Drawing.Size(733, 57);
            lblStatusB.TabIndex = 5;
            lblStatusB.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // filterBar
            // 
            filterBar.AutoSize = true;
            filterBar.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            filterBar.Controls.Add(lblTablesFilter);
            filterBar.Controls.Add(txtFilter);
            filterBar.Controls.Add(lblDisplayFilter);
            filterBar.Controls.Add(cmbFilter);
            filterBar.Controls.Add(btnRefresh);
            filterBar.Controls.Add(btnRefreshSets);
            filterBar.Controls.Add(btnApply);
            filterBar.Dock = DockStyle.Top;
            filterBar.Location = new System.Drawing.Point(16, 345);
            filterBar.Margin = new Padding(4, 4, 4, 4);
            filterBar.Name = "filterBar";
            filterBar.Padding = new Padding(0, 4, 0, 4);
            filterBar.Size = new System.Drawing.Size(1855, 61);
            filterBar.TabIndex = 2;
            filterBar.WrapContents = false;
            // 
            // lblTablesFilter
            // 
            lblTablesFilter.AutoSize = true;
            lblTablesFilter.Location = new System.Drawing.Point(12, 14);
            lblTablesFilter.Margin = new Padding(12, 10, 4, 0);
            lblTablesFilter.Name = "lblTablesFilter";
            lblTablesFilter.Size = new System.Drawing.Size(73, 25);
            lblTablesFilter.TabIndex = 0;
            lblTablesFilter.Text = "Tabelas:";
            // 
            // txtFilter
            // 
            txtFilter.Location = new System.Drawing.Point(93, 8);
            txtFilter.Margin = new Padding(4, 4, 4, 4);
            txtFilter.Name = "txtFilter";
            txtFilter.PlaceholderText = "Filtrar por schema ou tabela...";
            txtFilter.Size = new System.Drawing.Size(388, 31);
            txtFilter.TabIndex = 1;
            // 
            // lblDisplayFilter
            // 
            lblDisplayFilter.AutoSize = true;
            lblDisplayFilter.Location = new System.Drawing.Point(497, 14);
            lblDisplayFilter.Margin = new Padding(12, 10, 4, 0);
            lblDisplayFilter.Name = "lblDisplayFilter";
            lblDisplayFilter.Size = new System.Drawing.Size(58, 25);
            lblDisplayFilter.TabIndex = 2;
            lblDisplayFilter.Text = "Exibir:";
            // 
            // cmbFilter
            // 
            cmbFilter.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbFilter.Items.AddRange(new object[] { "Todas", "Com alguma replicação", "Não replicadas", "Somente A → B", "Somente B → A", "Bidirecionais", "Existe somente em um lado", "Alterações pendentes" });
            cmbFilter.Location = new System.Drawing.Point(563, 8);
            cmbFilter.Margin = new Padding(4, 4, 4, 4);
            cmbFilter.Name = "cmbFilter";
            cmbFilter.SelectedIndex = 0;
            cmbFilter.Size = new System.Drawing.Size(180, 33);
            cmbFilter.TabIndex = 3;
            // 
            // btnRefresh
            // 
            btnRefresh.AutoSize = true;
            btnRefresh.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btnRefresh.Location = new System.Drawing.Point(751, 8);
            btnRefresh.Margin = new Padding(4, 4, 4, 4);
            btnRefresh.MinimumSize = new System.Drawing.Size(0, 45);
            btnRefresh.Name = "btnRefresh";
            btnRefresh.Padding = new Padding(12, 3, 12, 3);
            btnRefresh.Size = new System.Drawing.Size(157, 45);
            btnRefresh.TabIndex = 4;
            btnRefresh.Text = "Atualizar tudo";
            btnRefresh.UseVisualStyleBackColor = true;
            // 
            // btnRefreshSets
            // 
            btnRefreshSets.AutoSize = true;
            btnRefreshSets.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btnRefreshSets.Location = new System.Drawing.Point(916, 8);
            btnRefreshSets.Margin = new Padding(4, 4, 4, 4);
            btnRefreshSets.MinimumSize = new System.Drawing.Size(0, 45);
            btnRefreshSets.Name = "btnRefreshSets";
            btnRefreshSets.Padding = new Padding(12, 3, 12, 3);
            btnRefreshSets.Size = new System.Drawing.Size(150, 45);
            btnRefreshSets.TabIndex = 5;
            btnRefreshSets.Text = "Atualizar sets";
            btnRefreshSets.UseVisualStyleBackColor = true;
            // 
            // btnApply
            // 
            btnApply.AutoSize = true;
            btnApply.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btnApply.Enabled = false;
            btnApply.Location = new System.Drawing.Point(1074, 8);
            btnApply.Margin = new Padding(4, 4, 4, 4);
            btnApply.MinimumSize = new System.Drawing.Size(0, 45);
            btnApply.Name = "btnApply";
            btnApply.Padding = new Padding(12, 3, 12, 3);
            btnApply.Size = new System.Drawing.Size(184, 45);
            btnApply.TabIndex = 6;
            btnApply.Text = "Aplicar alterações";
            btnApply.UseVisualStyleBackColor = true;
            // 
            // grid
            // 
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = false;
            grid.BackgroundColor = System.Drawing.SystemColors.Window;
            grid.BorderStyle = BorderStyle.Fixed3D;
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            grid.Columns.AddRange(new DataGridViewColumn[] { colSchema, colTable, colExistsA, colExistsB, colSyncAToB, colSyncBToA, colSetsA, colSetsB, colDataSync });
            grid.Dock = DockStyle.Fill;
            grid.EditMode = DataGridViewEditMode.EditOnEnter;
            grid.Location = new System.Drawing.Point(16, 414);
            grid.Margin = new Padding(4, 4, 4, 4);
            grid.MultiSelect = false;
            grid.Name = "grid";
            grid.RowHeadersVisible = false;
            grid.RowHeadersWidth = 62;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.Size = new System.Drawing.Size(1855, 619);
            grid.TabIndex = 3;
            // 
            // colSchema
            // 
            colSchema.DataPropertyName = "Schema";
            colSchema.HeaderText = "Schema";
            colSchema.MinimumWidth = 8;
            colSchema.Name = "colSchema";
            colSchema.SortMode = DataGridViewColumnSortMode.Programmatic;
            colSchema.Width = 145;
            // 
            // colTable
            // 
            colTable.DataPropertyName = "Table";
            colTable.HeaderText = "Tabela";
            colTable.MinimumWidth = 8;
            colTable.Name = "colTable";
            colTable.SortMode = DataGridViewColumnSortMode.Programmatic;
            colTable.Width = 260;
            // 
            // colExistsA
            // 
            colExistsA.DataPropertyName = "ExistsA";
            colExistsA.HeaderText = "Em A";
            colExistsA.MinimumWidth = 8;
            colExistsA.Name = "colExistsA";
            colExistsA.ReadOnly = true;
            colExistsA.SortMode = DataGridViewColumnSortMode.Programmatic;
            colExistsA.Width = 52;
            // 
            // colExistsB
            // 
            colExistsB.DataPropertyName = "ExistsB";
            colExistsB.HeaderText = "Em B";
            colExistsB.MinimumWidth = 8;
            colExistsB.Name = "colExistsB";
            colExistsB.ReadOnly = true;
            colExistsB.SortMode = DataGridViewColumnSortMode.Programmatic;
            colExistsB.Width = 52;
            // 
            // colSyncAToB
            // 
            colSyncAToB.DataPropertyName = "SyncAToB";
            colSyncAToB.HeaderText = "Sync A → B";
            colSyncAToB.MinimumWidth = 8;
            colSyncAToB.Name = "colSyncAToB";
            colSyncAToB.SortMode = DataGridViewColumnSortMode.Programmatic;
            colSyncAToB.Width = 85;
            // 
            // colSyncBToA
            // 
            colSyncBToA.DataPropertyName = "SyncBToA";
            colSyncBToA.HeaderText = "Sync B → A";
            colSyncBToA.MinimumWidth = 8;
            colSyncBToA.Name = "colSyncBToA";
            colSyncBToA.SortMode = DataGridViewColumnSortMode.Programmatic;
            colSyncBToA.Width = 85;
            // 
            // colSetsA
            // 
            colSetsA.DataPropertyName = "SetsA";
            colSetsA.HeaderText = "Sets em A";
            colSetsA.MinimumWidth = 8;
            colSetsA.Name = "colSetsA";
            colSetsA.ReadOnly = true;
            colSetsA.SortMode = DataGridViewColumnSortMode.Programmatic;
            colSetsA.Width = 170;
            // 
            // colSetsB
            // 
            colSetsB.DataPropertyName = "SetsB";
            colSetsB.HeaderText = "Sets em B";
            colSetsB.MinimumWidth = 8;
            colSetsB.Name = "colSetsB";
            colSetsB.ReadOnly = true;
            colSetsB.SortMode = DataGridViewColumnSortMode.Programmatic;
            colSetsB.Width = 170;
            // 
            // colDataSync
            // 
            colDataSync.HeaderText = "Dados";
            colDataSync.MinimumWidth = 8;
            colDataSync.Name = "colDataSync";
            colDataSync.ReadOnly = true;
            colDataSync.SortMode = DataGridViewColumnSortMode.NotSortable;
            colDataSync.Text = "Abrir...";
            colDataSync.UseColumnTextForLinkValue = true;
            colDataSync.Width = 75;
            // 
            // lblSummary
            // 
            lblSummary.AutoSize = true;
            lblSummary.Location = new System.Drawing.Point(16, 1037);
            lblSummary.Margin = new Padding(4, 0, 4, 0);
            lblSummary.Name = "lblSummary";
            lblSummary.Padding = new Padding(3, 9, 3, 3);
            lblSummary.Size = new System.Drawing.Size(483, 37);
            lblSummary.TabIndex = 4;
            lblSummary.Text = "Selecione duas conexões PostgreSQL e clique em Atualizar.";
            // 
            // previewShortcutMenu
            // 
            previewShortcutMenu.ImageScalingSize = new System.Drawing.Size(24, 24);
            previewShortcutMenu.Items.AddRange(new ToolStripItem[] { menuAToB, menuBToA });
            previewShortcutMenu.Name = "previewShortcutMenu";
            previewShortcutMenu.Size = new System.Drawing.Size(235, 68);
            // 
            // menuAToB
            // 
            menuAToB.Name = "menuAToB";
            menuAToB.Size = new System.Drawing.Size(234, 32);
            menuAToB.Text = "DataPreview A → B";
            // 
            // menuBToA
            // 
            menuBToA.Name = "menuBToA";
            menuBToA.Size = new System.Drawing.Size(234, 32);
            menuBToA.Text = "DataPreview B → A";
            // 
            // PgLogicalReplicationManager
            // 
            AutoScaleDimensions = new System.Drawing.SizeF(144F, 144F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new System.Drawing.Size(1887, 1086);
            Controls.Add(rootPanel);
            Margin = new Padding(4, 4, 4, 4);
            MinimumSize = new System.Drawing.Size(1564, 947);
            Name = "PgLogicalReplicationManager";
            StartPosition = FormStartPosition.CenterParent;
            Text = "Gestão de replicação PostgreSQL (pglogical)";
            rootPanel.ResumeLayout(false);
            rootPanel.PerformLayout();
            configBar.ResumeLayout(false);
            configBar.PerformLayout();
            sidesPanel.ResumeLayout(false);
            sidesPanel.PerformLayout();
            grpServerA.ResumeLayout(false);
            grpServerA.PerformLayout();
            layoutServerA.ResumeLayout(false);
            layoutServerA.PerformLayout();
            grpServerB.ResumeLayout(false);
            grpServerB.PerformLayout();
            layoutServerB.ResumeLayout(false);
            layoutServerB.PerformLayout();
            filterBar.ResumeLayout(false);
            filterBar.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)grid).EndInit();
            previewShortcutMenu.ResumeLayout(false);
            ResumeLayout(false);
        }

        #endregion

        private System.Windows.Forms.TableLayoutPanel rootPanel;
        private System.Windows.Forms.FlowLayoutPanel configBar;
        private System.Windows.Forms.Label lblConfigurationLabel;
        private System.Windows.Forms.ComboBox cmbConfiguration;
        private System.Windows.Forms.Label lblNameLabel;
        private System.Windows.Forms.TextBox txtName;
        private System.Windows.Forms.Button btnNew;
        private System.Windows.Forms.Button btnSave;
        private System.Windows.Forms.Button btnDelete;
        private System.Windows.Forms.Button btnConnections;
        private System.Windows.Forms.TableLayoutPanel sidesPanel;
        private System.Windows.Forms.GroupBox grpServerA;
        private System.Windows.Forms.TableLayoutPanel layoutServerA;
        private System.Windows.Forms.Label lblConnectionA;
        private System.Windows.Forms.ComboBox cmbConnectionA;
        private System.Windows.Forms.Label lblReplicationSetA;
        private System.Windows.Forms.ComboBox cmbSetA;
        private System.Windows.Forms.Button btnLoadA;
        private System.Windows.Forms.Label lblStatusA;
        private System.Windows.Forms.GroupBox grpServerB;
        private System.Windows.Forms.TableLayoutPanel layoutServerB;
        private System.Windows.Forms.Label lblConnectionB;
        private System.Windows.Forms.ComboBox cmbConnectionB;
        private System.Windows.Forms.Label lblReplicationSetB;
        private System.Windows.Forms.ComboBox cmbSetB;
        private System.Windows.Forms.Button btnLoadB;
        private System.Windows.Forms.Label lblStatusB;
        private System.Windows.Forms.FlowLayoutPanel filterBar;
        private System.Windows.Forms.Label lblTablesFilter;
        private System.Windows.Forms.TextBox txtFilter;
        private System.Windows.Forms.Label lblDisplayFilter;
        private System.Windows.Forms.ComboBox cmbFilter;
        private System.Windows.Forms.Button btnRefresh;
        private System.Windows.Forms.Button btnRefreshSets;
        private System.Windows.Forms.Button btnApply;
        private System.Windows.Forms.DataGridView grid;
        private System.Windows.Forms.DataGridViewTextBoxColumn colSchema;
        private System.Windows.Forms.DataGridViewTextBoxColumn colTable;
        private System.Windows.Forms.DataGridViewTextBoxColumn colExistsA;
        private System.Windows.Forms.DataGridViewTextBoxColumn colExistsB;
        private System.Windows.Forms.DataGridViewCheckBoxColumn colSyncAToB;
        private System.Windows.Forms.DataGridViewCheckBoxColumn colSyncBToA;
        private System.Windows.Forms.DataGridViewTextBoxColumn colSetsA;
        private System.Windows.Forms.DataGridViewTextBoxColumn colSetsB;
        private System.Windows.Forms.DataGridViewLinkColumn colDataSync;
        private System.Windows.Forms.Label lblSummary;
        private System.Windows.Forms.ContextMenuStrip previewShortcutMenu;
        private System.Windows.Forms.ToolStripMenuItem menuAToB;
        private System.Windows.Forms.ToolStripMenuItem menuBToA;
    }
}
