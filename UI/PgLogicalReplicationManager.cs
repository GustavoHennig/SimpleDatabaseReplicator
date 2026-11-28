using SimpleDatabaseReplicator.PgLogical;
using SimpleDatabaseReplicator.DB;
using SimpleDatabaseReplicator.SQL.Databases;
using SimpleDatabaseReplicator.UI.Base;
using SimpleDatabaseReplicator.Util;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SimpleDatabaseReplicator.UI
{
    public partial class PgLogicalReplicationManager : BaseForm
    {
        private readonly PgLogicalService service = new PgLogicalService();
        private List<PgLogicalTableRow> allRows = new List<PgLogicalTableRow>();
        private PgLogicalNodeSnapshot snapshotA;
        private PgLogicalNodeSnapshot snapshotB;
        private PgLogicalTableRow shortcutRow;
        private CancellationTokenSource loadCancellation;
        private bool loadingConfiguration;
        private bool bindingReplicationSets;
        private bool sortAscending = true;
        private string sortProperty = nameof(PgLogicalTableRow.QualifiedName);

        public PgLogicalReplicationManager()
        {
            InitializeComponent();
            ReloadConnections();
            ReloadConfigurations();
            WireEventHandlers();
        }

        private void WireEventHandlers()
        {
            Shown += async (_, __) =>
            {
                if (cmbConfiguration.SelectedItem != null)
                    await LoadSelectedConfigurationAsync();
                else
                    StartNewConfiguration();
            };
            cmbConfiguration.SelectedIndexChanged += async (_, __) => await LoadSelectedConfigurationAsync();
            btnNew.Click += (_, __) => StartNewConfiguration();
            btnSave.Click += (_, __) => SaveConfiguration();
            btnDelete.Click += (_, __) => DeleteConfiguration();
            btnConnections.Click += (_, __) => ManageConnections();
            btnRefresh.Click += async (_, __) => await RefreshDataAsync();
            btnRefreshSets.Click += async (_, __) => await RefreshReplicationSetsAsync();
            btnLoadA.Click += async (_, __) => await LoadSideAsync(true);
            btnLoadB.Click += async (_, __) => await LoadSideAsync(false);
            btnApply.Click += async (_, __) => await ApplyChangesAsync();
            txtFilter.TextChanged += (_, __) => PopulateGrid();
            cmbFilter.SelectedIndexChanged += (_, __) => PopulateGrid();
            cmbConnectionA.SelectedIndexChanged += (_, __) => InvalidateSide(true);
            cmbConnectionB.SelectedIndexChanged += (_, __) => InvalidateSide(false);
            cmbSetA.SelectedIndexChanged += (_, __) => ReplicationSetChanged();
            cmbSetB.SelectedIndexChanged += (_, __) => ReplicationSetChanged();

            menuAToB.Click += (_, __) => OpenDataPreview(true);
            menuBToA.Click += (_, __) => OpenDataPreview(false);
            previewShortcutMenu.Opening += (_, __) =>
            {
                var enabled = shortcutRow != null && shortcutRow.ExistsA && shortcutRow.ExistsB;
                menuAToB.Enabled = enabled;
                menuBToA.Enabled = enabled;
            };

            grid.CurrentCellDirtyStateChanged += (_, __) =>
            {
                if (grid.IsCurrentCellDirty)
                    grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            grid.CellValueChanged += Grid_CellValueChanged;
            grid.CellContentClick += Grid_CellContentClick;
            grid.ColumnHeaderMouseClick += Grid_ColumnHeaderMouseClick;
            grid.CellFormatting += Grid_CellFormatting;
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            loadCancellation?.Cancel();
            loadCancellation?.Dispose();
            base.OnFormClosed(e);
        }

        private void ReloadConnections()
        {
            var postgresConnections = Settings.Default.Connections
                .Where(c => c.DbProvider == DbTypeEnum.Postgres)
                .OrderBy(c => c.Name)
                .ToList();

            var selectedA = (cmbConnectionA.SelectedItem as StoredConnection)?.Id;
            var selectedB = (cmbConnectionB.SelectedItem as StoredConnection)?.Id;
            cmbConnectionA.DataSource = postgresConnections.ToList();
            cmbConnectionB.DataSource = postgresConnections.ToList();
            SelectConnection(cmbConnectionA, selectedA);
            SelectConnection(cmbConnectionB, selectedB);
        }

        private void ReloadConfigurations(PgLogicalReplicationConfiguration select = null)
        {
            loadingConfiguration = true;
            var list = Settings.Default.PgLogicalConfigurations.OrderBy(c => c.Name).ToList();
            cmbConfiguration.DataSource = list;
            if (select != null)
                cmbConfiguration.SelectedItem = list.FirstOrDefault(c => c.Id == select.Id);
            loadingConfiguration = false;
            btnDelete.Enabled = cmbConfiguration.SelectedItem != null;
        }

        private async Task LoadSelectedConfigurationAsync()
        {
            if (loadingConfiguration)
                return;

            if (cmbConfiguration.SelectedItem is not PgLogicalReplicationConfiguration config)
                return;

            loadingConfiguration = true;
            txtName.Text = config.Name;
            SelectConnection(cmbConnectionA, config.ConnectionAId);
            SelectConnection(cmbConnectionB, config.ConnectionBId);
            loadingConfiguration = false;
            btnDelete.Enabled = true;
            await RefreshDataAsync(config.ReplicationSetA, config.ReplicationSetB);
        }

        private void StartNewConfiguration()
        {
            loadingConfiguration = true;
            cmbConfiguration.SelectedIndex = -1;
            txtName.Clear();
            cmbSetA.DataSource = null;
            cmbSetB.DataSource = null;
            cmbSetA.Enabled = false;
            cmbSetB.Enabled = false;
            snapshotA = null;
            snapshotB = null;
            allRows.Clear();
            grid.Rows.Clear();
            lblStatusA.Text = "";
            lblStatusB.Text = "";
            lblSummary.Text = "Configure o servidor A e depois o servidor B. O grid será carregado após selecionar os dois replication sets.";
            btnDelete.Enabled = false;
            btnApply.Enabled = false;
            loadingConfiguration = false;
        }

        private void SaveConfiguration()
        {
            var connectionA = cmbConnectionA.SelectedItem as StoredConnection;
            var connectionB = cmbConnectionB.SelectedItem as StoredConnection;
            var setA = (cmbSetA.SelectedItem as PgLogicalReplicationSet)?.Name;
            var setB = (cmbSetB.SelectedItem as PgLogicalReplicationSet)?.Name;

            if (string.IsNullOrWhiteSpace(txtName.Text) || connectionA == null || connectionB == null ||
                string.IsNullOrWhiteSpace(setA) || string.IsNullOrWhiteSpace(setB))
            {
                MessageBox.Show(this,
                    "Informe um nome e configure os servidores A e B com seus respectivos replication sets.",
                    "Configuração",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (connectionA.Id == connectionB.Id)
            {
                MessageBox.Show(this, "Os servidores A e B devem usar conexões diferentes.", "Configuração",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var config = cmbConfiguration.SelectedItem as PgLogicalReplicationConfiguration;
            if (config == null)
            {
                config = new PgLogicalReplicationConfiguration();
                Settings.Default.PgLogicalConfigurations.Add(config);
            }

            config.Name = txtName.Text.Trim();
            config.ConnectionAId = connectionA.Id;
            config.ConnectionBId = connectionB.Id;
            config.ReplicationSetA = setA ?? "";
            config.ReplicationSetB = setB ?? "";
            Settings.Save();
            ReloadConfigurations(config);
            btnDelete.Enabled = true;
            lblSummary.Text = $"Configuração '{config.Name}' salva.";
        }

        private void DeleteConfiguration()
        {
            if (cmbConfiguration.SelectedItem is not PgLogicalReplicationConfiguration config)
                return;

            if (MessageBox.Show(this, $"Excluir a configuração '{config.Name}'? Isso não altera o PostgreSQL.",
                    "Excluir configuração", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            Settings.Default.PgLogicalConfigurations.Remove(config);
            Settings.Save();
            ReloadConfigurations();
            StartNewConfiguration();
        }

        private void ManageConnections()
        {
            using var form = new ConnectionsManager { StartPosition = FormStartPosition.CenterParent };
            form.ShowDialog(this);
            ReloadConnections();
        }

        private async Task RefreshDataAsync(string preferredSetA = null, string preferredSetB = null)
        {
            var connectionA = cmbConnectionA.SelectedItem as StoredConnection;
            var connectionB = cmbConnectionB.SelectedItem as StoredConnection;
            if (connectionA == null || connectionB == null)
            {
                MessageBox.Show(this, "Selecione duas conexões PostgreSQL.", "pglogical",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            loadCancellation?.Cancel();
            loadCancellation?.Dispose();
            loadCancellation = new CancellationTokenSource();
            SetBusy(true, "Consultando pglogical nos dois servidores...");

            try
            {
                var taskA = service.LoadSnapshotAsync(connectionA, loadCancellation.Token);
                var taskB = service.LoadSnapshotAsync(connectionB, loadCancellation.Token);
                await Task.WhenAll(taskA, taskB);
                snapshotA = taskA.Result;
                snapshotB = taskB.Result;

                bindingReplicationSets = true;
                try
                {
                    BindReplicationSets(cmbSetA, snapshotA, preferredSetA);
                    BindReplicationSets(cmbSetB, snapshotB, preferredSetB);
                }
                finally
                {
                    bindingReplicationSets = false;
                }
                UpdateStatusLabels();
                RebuildRowsFromSnapshots();
            }
            catch (OperationCanceledException)
            {
                lblSummary.Text = "Atualização cancelada.";
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async Task RefreshReplicationSetsAsync()
        {
            var selectedSetA = (cmbSetA.SelectedItem as PgLogicalReplicationSet)?.Name;
            var selectedSetB = (cmbSetB.SelectedItem as PgLogicalReplicationSet)?.Name;
            await RefreshDataAsync(selectedSetA, selectedSetB);
        }

        private async Task LoadSideAsync(bool isSideA, string preferredSet = null)
        {
            var connectionCombo = isSideA ? cmbConnectionA : cmbConnectionB;
            var setCombo = isSideA ? cmbSetA : cmbSetB;
            var connection = connectionCombo.SelectedItem as StoredConnection;
            if (connection == null)
            {
                MessageBox.Show(this, $"Selecione a conexão do servidor {(isSideA ? "A" : "B")}.",
                    "pglogical", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            preferredSet ??= (setCombo.SelectedItem as PgLogicalReplicationSet)?.Name;
            SetBusy(true, $"Carregando servidor {(isSideA ? "A" : "B")}...");
            try
            {
                var snapshot = await service.LoadSnapshotAsync(connection, CancellationToken.None);
                if (isSideA)
                    snapshotA = snapshot;
                else
                    snapshotB = snapshot;

                bindingReplicationSets = true;
                try
                {
                    BindReplicationSets(setCombo, snapshot, preferredSet);
                }
                finally
                {
                    bindingReplicationSets = false;
                }

                UpdateStatusLabels();
                RebuildRowsFromSnapshots();
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void InvalidateSide(bool isSideA)
        {
            if (loadingConfiguration)
                return;

            bindingReplicationSets = true;
            try
            {
                if (isSideA)
                {
                    snapshotA = null;
                    cmbSetA.DataSource = null;
                    cmbSetA.Enabled = false;
                    lblStatusA.Text = "Clique em “Carregar servidor A”.";
                }
                else
                {
                    snapshotB = null;
                    cmbSetB.DataSource = null;
                    cmbSetB.Enabled = false;
                    lblStatusB.Text = "Clique em “Carregar servidor B”.";
                }
            }
            finally
            {
                bindingReplicationSets = false;
            }

            ClearGridUntilConfigured();
        }

        private void ReplicationSetChanged()
        {
            if (bindingReplicationSets || loadingConfiguration)
                return;

            RebuildRowsFromSnapshots();
        }

        private void ClearGridUntilConfigured()
        {
            allRows.Clear();
            grid.Rows.Clear();
            btnApply.Enabled = false;
            lblSummary.Text =
                "Configure o servidor A e depois o servidor B. O grid será carregado após selecionar os dois replication sets.";
        }

        private void BindReplicationSets(
            ComboBox combo,
            PgLogicalNodeSnapshot snapshot,
            string preferredSet)
        {
            var sets = snapshot?.ReplicationSets ?? new List<PgLogicalReplicationSet>();
            combo.DataSource = sets.ToList();
            combo.Enabled = snapshot?.IsAvailable == true && sets.Count > 0;

            var selected = sets.FirstOrDefault(s =>
                string.Equals(s.Name, preferredSet, StringComparison.OrdinalIgnoreCase));
            selected ??= sets.Count == 1
                ? sets[0]
                : sets.FirstOrDefault(s => string.Equals(s.Name, "default", StringComparison.OrdinalIgnoreCase));
            if (selected != null)
                combo.SelectedItem = combo.Items.Cast<PgLogicalReplicationSet>()
                    .FirstOrDefault(s => string.Equals(s.Name, selected.Name, StringComparison.OrdinalIgnoreCase));
            else
                combo.SelectedIndex = -1;
        }

        private void RebuildRowsFromSnapshots()
        {
            var setA = (cmbSetA.SelectedItem as PgLogicalReplicationSet)?.Name;
            var setB = (cmbSetB.SelectedItem as PgLogicalReplicationSet)?.Name;
            if (snapshotA?.IsAvailable != true || snapshotB?.IsAvailable != true ||
                string.IsNullOrWhiteSpace(setA) || string.IsNullOrWhiteSpace(setB))
            {
                ClearGridUntilConfigured();
                return;
            }

            var tables = snapshotA.Tables.Concat(snapshotB.Tables)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(t => t, StringComparer.OrdinalIgnoreCase);

            var membershipsA = snapshotA.Memberships
                .GroupBy(m => $"{m.Schema}.{m.Table}", StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Select(m => m.SetName).OrderBy(n => n).ToList(),
                    StringComparer.OrdinalIgnoreCase);
            var membershipsB = snapshotB.Memberships
                .GroupBy(m => $"{m.Schema}.{m.Table}", StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Select(m => m.SetName).OrderBy(n => n).ToList(),
                    StringComparer.OrdinalIgnoreCase);

            allRows = tables.Select(qualified =>
            {
                var separator = qualified.IndexOf('.');
                var schema = separator < 0 ? "" : qualified.Substring(0, separator);
                var table = separator < 0 ? qualified : qualified.Substring(separator + 1);
                membershipsA.TryGetValue(qualified, out var setsA);
                membershipsB.TryGetValue(qualified, out var setsB);
                var syncAToB = setsA?.Contains(setA, StringComparer.OrdinalIgnoreCase) == true;
                var syncBToA = setsB?.Contains(setB, StringComparer.OrdinalIgnoreCase) == true;
                return new PgLogicalTableRow
                {
                    Schema = schema,
                    Table = table,
                    ExistsA = snapshotA.Tables.Contains(qualified, StringComparer.OrdinalIgnoreCase),
                    ExistsB = snapshotB.Tables.Contains(qualified, StringComparer.OrdinalIgnoreCase),
                    SyncAToB = syncAToB,
                    SyncBToA = syncBToA,
                    OriginalSyncAToB = syncAToB,
                    OriginalSyncBToA = syncBToA,
                    SetsA = string.Join(", ", setsA ?? new List<string>()),
                    SetsB = string.Join(", ", setsB ?? new List<string>())
                };
            }).ToList();

            PopulateGrid();
        }

        private void PopulateGrid()
        {
            if (grid.IsCurrentCellInEditMode)
                grid.EndEdit();

            var filterText = (txtFilter.Text ?? "").Trim();
            IEnumerable<PgLogicalTableRow> rows = allRows;
            if (!string.IsNullOrWhiteSpace(filterText))
            {
                rows = rows.Where(r =>
                    r.QualifiedName.Contains(filterText, StringComparison.CurrentCultureIgnoreCase));
            }

            rows = cmbFilter.SelectedIndex switch
            {
                1 => rows.Where(r => r.SyncAToB || r.SyncBToA),
                2 => rows.Where(r => !r.SyncAToB && !r.SyncBToA),
                3 => rows.Where(r => r.SyncAToB && !r.SyncBToA),
                4 => rows.Where(r => !r.SyncAToB && r.SyncBToA),
                5 => rows.Where(r => r.SyncAToB && r.SyncBToA),
                6 => rows.Where(r => r.ExistsA != r.ExistsB),
                7 => rows.Where(r => r.HasPendingChanges),
                _ => rows
            };

            rows = SortRows(rows);
            grid.Rows.Clear();
            foreach (var row in rows)
            {
                var index = grid.Rows.Add(
                    row.Schema,
                    row.Table,
                    row.ExistsA ? "Sim" : "—",
                    row.ExistsB ? "Sim" : "—",
                    row.SyncAToB,
                    row.SyncBToA,
                    row.SetsA,
                    row.SetsB,
                    "Abrir...");
                grid.Rows[index].Tag = row;
                grid.Rows[index].Cells[colSyncAToB.Index].ReadOnly = !row.ExistsA;
                grid.Rows[index].Cells[colSyncBToA.Index].ReadOnly = !row.ExistsB;
            }

            UpdateSummary();
        }

        private IEnumerable<PgLogicalTableRow> SortRows(IEnumerable<PgLogicalTableRow> rows)
        {
            Func<PgLogicalTableRow, object> selector = sortProperty switch
            {
                nameof(PgLogicalTableRow.Schema) => r => r.Schema,
                nameof(PgLogicalTableRow.Table) => r => r.Table,
                nameof(PgLogicalTableRow.ExistsA) => r => r.ExistsA,
                nameof(PgLogicalTableRow.ExistsB) => r => r.ExistsB,
                nameof(PgLogicalTableRow.SyncAToB) => r => r.SyncAToB,
                nameof(PgLogicalTableRow.SyncBToA) => r => r.SyncBToA,
                nameof(PgLogicalTableRow.SetsA) => r => r.SetsA,
                nameof(PgLogicalTableRow.SetsB) => r => r.SetsB,
                _ => r => r.QualifiedName
            };
            return sortAscending ? rows.OrderBy(selector) : rows.OrderByDescending(selector);
        }

        private void Grid_CellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 ||
                grid.Rows[e.RowIndex].Tag is not PgLogicalTableRow row)
                return;

            if (e.ColumnIndex == colSyncAToB.Index)
                row.SyncAToB = Convert.ToBoolean(grid.Rows[e.RowIndex].Cells[e.ColumnIndex].Value);
            else if (e.ColumnIndex == colSyncBToA.Index)
                row.SyncBToA = Convert.ToBoolean(grid.Rows[e.RowIndex].Cells[e.ColumnIndex].Value);
            else
                return;

            grid.InvalidateRow(e.RowIndex);
            UpdateSummary();
        }

        private void Grid_CellContentClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex != colDataSync.Index)
                return;

            shortcutRow = grid.Rows[e.RowIndex].Tag as PgLogicalTableRow;
            var cellRectangle = grid.GetCellDisplayRectangle(e.ColumnIndex, e.RowIndex, true);
            previewShortcutMenu.Show(grid, new Point(cellRectangle.Left, cellRectangle.Bottom));
        }

        private void Grid_ColumnHeaderMouseClick(object sender, DataGridViewCellMouseEventArgs e)
        {
            var column = grid.Columns[e.ColumnIndex];
            var property = column.DataPropertyName;
            if (string.IsNullOrEmpty(property))
                return;

            sortAscending = sortProperty == property ? !sortAscending : true;
            sortProperty = property;
            foreach (DataGridViewColumn item in grid.Columns)
                item.HeaderCell.SortGlyphDirection = SortOrder.None;
            column.HeaderCell.SortGlyphDirection = sortAscending ? SortOrder.Ascending : SortOrder.Descending;
            PopulateGrid();
        }

        private void Grid_CellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || grid.Rows[e.RowIndex].Tag is not PgLogicalTableRow row)
                return;

            var color = row.HasPendingChanges
                ? Color.LemonChiffon
                : row.ExistsA && !row.ExistsB
                    ? Color.AliceBlue
                    : !row.ExistsA && row.ExistsB
                        ? Color.Honeydew
                        : Color.White;
            grid.Rows[e.RowIndex].DefaultCellStyle.BackColor = color;
        }

        private async Task ApplyChangesAsync()
        {
            var setA = (cmbSetA.SelectedItem as PgLogicalReplicationSet)?.Name;
            var setB = (cmbSetB.SelectedItem as PgLogicalReplicationSet)?.Name;
            var connectionA = cmbConnectionA.SelectedItem as StoredConnection;
            var connectionB = cmbConnectionB.SelectedItem as StoredConnection;
            var changesA = allRows
                .Where(r => r.SyncAToB != r.OriginalSyncAToB)
                .Select(r => new PgLogicalTableChange { Schema = r.Schema, Table = r.Table, Add = r.SyncAToB })
                .ToList();
            var changesB = allRows
                .Where(r => r.SyncBToA != r.OriginalSyncBToA)
                .Select(r => new PgLogicalTableChange { Schema = r.Schema, Table = r.Table, Add = r.SyncBToA })
                .ToList();

            if (changesA.Count == 0 && changesB.Count == 0)
                return;
            if ((changesA.Count > 0 && string.IsNullOrWhiteSpace(setA)) ||
                (changesB.Count > 0 && string.IsNullOrWhiteSpace(setB)))
            {
                MessageBox.Show(this, "Selecione o replication set dos lados alterados.", "pglogical",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var missingTargets = allRows.Count(r =>
                (r.SyncAToB != r.OriginalSyncAToB && r.SyncAToB && !r.ExistsB) ||
                (r.SyncBToA != r.OriginalSyncBToA && r.SyncBToA && !r.ExistsA));
            var warning = missingTargets > 0
                ? $"\n\nAtenção: {missingTargets} adição(ões) não possui(em) tabela no destino."
                : "";
            if (MessageBox.Show(this,
                    $"Aplicar {changesA.Count + changesB.Count} alteração(ões) no pglogical?{warning}\n\n" +
                    "Novas tabelas serão adicionadas com synchronize_data = false.",
                    "Aplicar alterações", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            SetBusy(true, "Aplicando alterações...");
            try
            {
                await service.ApplyChangesAsync(connectionA, setA, changesA, CancellationToken.None);
                await service.ApplyChangesAsync(connectionB, setB, changesB, CancellationToken.None);
                await RefreshDataAsync(setA, setB);
                lblSummary.Text = "Alterações aplicadas com sucesso.";
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Erro ao alterar pglogical",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                lblSummary.Text = "Falha ao aplicar alterações. Atualize para conferir o estado atual.";
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void OpenDataPreview(bool aToB)
        {
            if (shortcutRow == null || !shortcutRow.ExistsA || !shortcutRow.ExistsB)
            {
                MessageBox.Show(this, "A tabela precisa existir nos dois servidores para abrir o DataPreview.");
                return;
            }

            var source = aToB
                ? cmbConnectionA.SelectedItem as StoredConnection
                : cmbConnectionB.SelectedItem as StoredConnection;
            var destination = aToB
                ? cmbConnectionB.SelectedItem as StoredConnection
                : cmbConnectionA.SelectedItem as StoredConnection;
            if (source == null || destination == null)
                return;

            var sourceTable = new TableInfo(new PostgresDbType(), shortcutRow.Schema, shortcutRow.Table)
            {
                Checked = true
            };
            var destinationTable = new TableInfo(new PostgresDbType(), shortcutRow.Schema, shortcutRow.Table)
            {
                Checked = true
            };

            try
            {
                using var db = DbCon.Create(source.ConnectionString, source.DbProvider);
                DbSchemaLoader.LoadTableInfoSchema(db, sourceTable);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this,
                    $"Não foi possível carregar a estrutura de {shortcutRow.QualifiedName}:\n\n{ex.Message}",
                    "DataPreview", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            if (sourceTable.Keys.Count == 0 && string.IsNullOrWhiteSpace(sourceTable.ColumnKeyName))
            {
                MessageBox.Show(this,
                    $"A tabela {shortcutRow.QualifiedName} não possui chave primária.\n\n" +
                    "O DataPreview precisa de uma chave única para relacionar as linhas dos dois servidores.",
                    "DataPreview", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var task = new ReplicationTaskInfo(
                $"DataPreview: {shortcutRow.QualifiedName} ({(aToB ? "A → B" : "B → A")})")
            {
                SourceConnectionId = source.Id.ToString(),
                DestinationConnectionId = destination.Id.ToString(),
                ConnectionStringSource = source.ConnectionString,
                ConnectionStringDestination = destination.ConnectionString,
                DbProviderSource = source.DbProvider,
                DbProviderDestination = destination.DbProvider,
                SourceTables = new List<TableInfo> { sourceTable },
                DestinationTables = new List<TableInfo> { destinationTable }
            };

            var preview = new DataPreview();
            preview.SetData(task);
            preview.Show(this);
        }

        private void UpdateStatusLabels()
        {
            lblStatusA.Text = FormatStatus(snapshotA);
            lblStatusB.Text = FormatStatus(snapshotB);
            lblStatusA.ForeColor = snapshotA?.IsAvailable == true ? Color.DarkGreen : Color.Firebrick;
            lblStatusB.ForeColor = snapshotB?.IsAvailable == true ? Color.DarkGreen : Color.Firebrick;
        }

        private static string FormatStatus(PgLogicalNodeSnapshot snapshot)
        {
            if (snapshot == null)
                return "";
            if (!snapshot.IsAvailable)
                return $"Erro: {snapshot.Error}";

            var subscriptions = snapshot.Subscriptions.Count == 0
                ? "sem subscriptions"
                : string.Join("; ", snapshot.Subscriptions.Select(s =>
                    $"{s.Name}: {s.Status} ← {s.ProviderNode} | slot {s.SlotName} [{s.ReplicationSets}]"));
            return $"pglogical {snapshot.ExtensionVersion} | nó: {snapshot.NodeName ?? "não configurado"} | {subscriptions}";
        }

        private void UpdateSummary()
        {
            var visible = grid.Rows.Count;
            var pending = allRows.Count(r => r.HasPendingChanges);
            var aToB = allRows.Count(r => r.SyncAToB);
            var bToA = allRows.Count(r => r.SyncBToA);
            var oneSide = allRows.Count(r => r.ExistsA != r.ExistsB);
            lblSummary.Text =
                $"{visible} de {allRows.Count} tabela(s) | A → B: {aToB} | B → A: {bToA} | " +
                $"Somente em um lado: {oneSide} | Pendentes: {pending}";
            btnApply.Enabled = pending > 0 && btnRefresh.Enabled;
        }

        private void SetBusy(bool busy, string message = null)
        {
            UseWaitCursor = busy;
            btnRefresh.Enabled = !busy;
            btnRefreshSets.Enabled = !busy;
            btnLoadA.Enabled = !busy;
            btnLoadB.Enabled = !busy;
            btnApply.Enabled = !busy && allRows.Any(r => r.HasPendingChanges);
            btnSave.Enabled = !busy;
            btnDelete.Enabled = !busy && cmbConfiguration.SelectedItem != null;
            grid.Enabled = !busy;
            if (!string.IsNullOrWhiteSpace(message))
                lblSummary.Text = message;
        }

        private static void SelectConnection(ComboBox combo, Guid? id)
        {
            if (!id.HasValue)
                return;
            for (var i = 0; i < combo.Items.Count; i++)
            {
                if (combo.Items[i] is StoredConnection connection && connection.Id == id.Value)
                {
                    combo.SelectedIndex = i;
                    return;
                }
            }
        }
    }
}
