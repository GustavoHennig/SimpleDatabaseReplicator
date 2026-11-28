using SimpleDatabaseReplicator.PgLogical;
using SimpleDatabaseReplicator.DB;
using SimpleDatabaseReplicator.SQL.Databases;
using SimpleDatabaseReplicator.Util;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Manages bidirectional pglogical replication between two PostgreSQL servers.
    /// The legacy DataGridView is replaced by a MewUI GridView with editable checkbox
    /// cells, per-row coloring and sortable columns.
    /// </summary>
    public class PgLogicalReplicationManager : Window
    {
        private readonly PgLogicalService service = new PgLogicalService();
        private List<PgLogicalTableRow> allRows = new List<PgLogicalTableRow>();
        private PgLogicalNodeSnapshot snapshotA;
        private PgLogicalNodeSnapshot snapshotB;
        private CancellationTokenSource loadCancellation;
        private bool loadingConfiguration;
        private bool bindingReplicationSets;

        private readonly ComboBox cmbConfiguration = new();
        private readonly TextBox txtName = new();
        private readonly ComboBox cmbConnectionA = new();
        private readonly ComboBox cmbConnectionB = new();
        private readonly ComboBox cmbSetA = new();
        private readonly ComboBox cmbSetB = new();
        private readonly ComboBox cmbFilter = new();
        private readonly TextBox txtFilter = new();
        private readonly Button btnNew = new();
        private readonly Button btnSave = new();
        private readonly Button btnDelete = new();
        private readonly Button btnConnections = new();
        private readonly Button btnRefresh = new();
        private readonly Button btnRefreshSets = new();
        private readonly Button btnLoadA = new();
        private readonly Button btnLoadB = new();
        private readonly Button btnApply = new();
        private readonly Label lblStatusA = new();
        private readonly Label lblStatusB = new();
        private readonly Label lblSummary = new();

        /// <summary>Normal text color from the active theme.</summary>
        private Color normalTextColor = Color.FromRgb(0x20, 0x20, 0x20);

        private GridView grid;

        private static readonly string[] FilterOptions =
        {
            "All tables",
            "With sync enabled",
            "Without sync",
            "A → B only",
            "B → A only",
            "Bidirectional",
            "Only in one server",
            "With pending changes"
        };

        public PgLogicalReplicationManager()
        {
            btnNew.Content("_New").OnClick(StartNewConfiguration);
            btnSave.Content("_Save").Width(80).OnClick(SaveConfiguration);
            btnDelete.Content("_Delete").Width(80).OnClick(DeleteConfiguration);
            btnConnections.Content("_Connections...").OnClick(ManageConnections);
            btnRefresh.Content("_Refresh").OnClick(() => _ = RefreshDataAsync());
            btnRefreshSets.Content("_Refresh Sets").OnClick(() => _ = RefreshReplicationSetsAsync());
            btnLoadA.Content("Load server _A").OnClick(() => _ = LoadSideAsync(true));
            btnLoadB.Content("Load server _B").OnClick(() => _ = LoadSideAsync(false));
            btnApply.Content("_Apply Changes").OnClick(() => _ = ApplyChangesAsync());

            cmbConfiguration.StretchHorizontal().OnSelectionChanged(_ => _ = CmbConfiguration_SelectedIndexChanged());
            txtName.StretchHorizontal();
            cmbConnectionA.StretchHorizontal().OnSelectionChanged(_ => InvalidateSide(true));
            cmbConnectionB.StretchHorizontal().OnSelectionChanged(_ => InvalidateSide(false));
            cmbSetA.StretchHorizontal().OnSelectionChanged(_ => ReplicationSetChanged());
            cmbSetB.StretchHorizontal().OnSelectionChanged(_ => ReplicationSetChanged());
            cmbFilter.Width(170).OnSelectionChanged(_ => PopulateGrid());
            txtFilter.StretchHorizontal().OnTextChanged(_ => PopulateGrid());

            grid = BuildGrid();

            this.Title("pglogical replication manager")
                .Resizable(1050, 720, 800, 560)
                .StartCenterScreen()
                .Content(
                    new DockPanel()
                        .Padding(10)
                        .Spacing(8)
                        .LastChildFill()
                        .Children(
                            BuildConfigBar().DockTop(),
                            BuildSidesPanel().DockTop(),
                            BuildFilterBar().DockTop(),
                            lblSummary.DockBottom(),
                            grid.StretchHorizontal()));

            this.WithTheme((theme, _) => normalTextColor = theme.Palette.WindowText);

            ReloadConnections();
            ReloadConfigurations();

            this.OnLoaded(() => _ = OnShownAsync());
        }

        private Element BuildConfigBar()
        {
            return new StackPanel()
                .Horizontal()
                .Spacing(8)
                .Children(
                    new Label().Text("Configuration:").CenterVertical(),
                    cmbConfiguration.Width(220),
                    new Label().Text("Name:").CenterVertical(),
                    txtName.Width(180),
                    btnNew, btnSave, btnDelete, btnConnections, btnRefresh, btnRefreshSets);
        }

        private Element BuildSidesPanel()
        {
            return new StackPanel()
                .Horizontal()
                .Spacing(12)
                .Children(
                    BuildSidePanel("Server A", cmbConnectionA, cmbSetA, btnLoadA, lblStatusA),
                    BuildSidePanel("Server B", cmbConnectionB, cmbSetB, btnLoadB, lblStatusB));
        }

        private Element BuildSidePanel(string title, ComboBox connection, ComboBox set, Button load, Label status)
        {
            return new GroupBox()
                .Header(title)
                .Padding(8)
                .StretchHorizontal()
                .Content(
                    new StackPanel()
                        .Vertical()
                        .Spacing(6)
                        .Children(
                            new StackPanel()
                                .Horizontal()
                                .Spacing(6)
                                .Children(
                                    new Label().Text("Connection:").CenterVertical(),
                                    connection.Width(220),
                                    new Label().Text("Replication set:").CenterVertical(),
                                    set.Width(150),
                                    load),
                            status.TextWrapping(TextWrapping.Wrap)));
        }

        private Element BuildFilterBar()
        {
            return new StackPanel()
                .Horizontal()
                .Spacing(8)
                .Children(
                    new Label().Text("Filter:").CenterVertical(),
                    txtFilter.Width(200),
                    cmbFilter);
        }

        private GridView BuildGrid()
        {
            GridView grid;

            grid = new GridView()
                .Columns(
                    TextColumn("Schema", r => r.Schema, r => r.Schema),
                    TextColumn("Table", r => r.Table, r => r.Table),
                    TextColumn("Exists A", r => r.ExistsA, r => r.ExistsA ? "Yes" : "—"),
                    TextColumn("Exists B", r => r.ExistsB, r => r.ExistsB ? "Yes" : "—"),
                    CheckColumn(5, r => r.SyncAToB, (r, v) => r.SyncAToB = v, r => r.ExistsA, "Sync A→B"),
                    CheckColumn(6, r => r.SyncBToA, (r, v) => r.SyncBToA = v, r => r.ExistsB, "Sync B→A"),
                    TextColumn("Sets A", r => r.SetsA, r => r.SetsA),
                    TextColumn("Sets B", r => r.SetsB, r => r.SetsB),
                    OpenColumn())
                .OnSelectionChanged(_ => { });

            return grid;
        }

        private GridViewColumn<PgLogicalTableRow> TextColumn(
            string header, Func<PgLogicalTableRow, object> keySelector, Func<PgLogicalTableRow, string> textSelector)
        {
            return new GridViewColumn<PgLogicalTableRow>()
                .Header(header)
                .SortBy(keySelector)
                .Template(
                    (ctx) => new TextBlock(),
                    (TextBlock block, PgLogicalTableRow row, int idx, TemplateContext tctx) =>
                    {
                        block.Text(textSelector(row));
                        ApplyRowForeground(block, row);
                    });
        }

        private GridViewColumn<PgLogicalTableRow> CheckColumn(
            int columnIndex,
            Func<PgLogicalTableRow, bool> getter,
            Action<PgLogicalTableRow, bool> setter,
            Func<PgLogicalTableRow, bool> enabledSelector,
            string header)
        {
            return new GridViewColumn<PgLogicalTableRow>()
                .Header(header)
                .Width(90)
                .Template(
                    (ctx) => new CheckBox(),
                    (CheckBox cb, PgLogicalTableRow row, int idx, TemplateContext tctx) =>
                    {
                        cb.IsChecked(getter(row));
                        cb.IsEnabled(enabledSelector(row));
                        Action<bool?> handler = v =>
                        {
                            if (v.HasValue)
                            {
                                setter(row, v.Value);
                            }
                        };
                        cb.Tag = handler;
                        cb.OnCheckStateChanged(handler);
                    },
                    (CheckBox cb, PgLogicalTableRow row, int idx, TemplateContext tctx) =>
                    {
                        if (cb.Tag is Action<bool?> handler)
                        {
                            cb.CheckedChanged -= handler;
                            cb.Tag = null;
                        }
                    });
        }

        private GridViewColumn<PgLogicalTableRow> OpenColumn()
        {
            // One cell with both preview directions; handlers are attached once at build time and
            // read the current row through Tag, so recycled containers never stack handlers.
            return new GridViewColumn<PgLogicalTableRow>()
                .Header("Data")
                .Width(110)
                .Template(
                    (ctx) =>
                    {
                        Label aToB = new Label()
                            .Text("A→B")
                            .Foreground(Color.FromRgb(0x30, 0x70, 0xc0))
                            .Cursor(CursorType.Hand);
                        Label bToA = new Label()
                            .Text("B→A")
                            .Foreground(Color.FromRgb(0x30, 0x70, 0xc0))
                            .Cursor(CursorType.Hand);

                        aToB.OnMouseUp(_ => (aToB.Tag as Action<PgLogicalTableRow>)?.Invoke(null));
                        bToA.OnMouseUp(_ => (bToA.Tag as Action<PgLogicalTableRow>)?.Invoke(null));
                        aToB.Tag = null;
                        bToA.Tag = null;

                        return new StackPanel()
                            .Horizontal()
                            .Spacing(6)
                            .Children(aToB, bToA);
                    },
                    (StackPanel panel, PgLogicalTableRow row, int idx, TemplateContext tctx) =>
                    {
                        var labels = panel.Children.OfType<Label>().ToList();
                        if (labels.Count >= 2)
                        {
                            labels[0].Tag = (Action<PgLogicalTableRow>)(
                                _ => OpenDataPreview(row, true));
                            labels[1].Tag = (Action<PgLogicalTableRow>)(
                                _ => OpenDataPreview(row, false));
                            labels[0].IsEnabled(row.ExistsA && row.ExistsB);
                            labels[1].IsEnabled(row.ExistsA && row.ExistsB);
                        }
                    });
        }

        private void ApplyRowForeground(TextBlock block, PgLogicalTableRow row)
        {
            // Highlight rows with pending changes, like the legacy grid's yellow background.
            if (row.HasPendingChanges)
            {
                block.Foreground(Color.FromRgb(0xa0, 0x70, 0x00));
                block.Bold();
            }
            else
            {
                block.Foreground(normalTextColor);
            }
        }

        private async Task OnShownAsync()
        {
            if (cmbConfiguration.SelectedItem != null)
                await LoadSelectedConfigurationAsync();
            else
                StartNewConfiguration();
        }

        private async Task CmbConfiguration_SelectedIndexChanged()
        {
            await LoadSelectedConfigurationAsync();
        }

        private void ReloadConnections()
        {
            var postgresConnections = Settings.Default.Connections
                .Where(c => c.DbProvider == DbTypeEnum.Postgres)
                .OrderBy(c => c.Name)
                .ToList();

            var selectedA = (cmbConnectionA.SelectedItem as StoredConnection)?.Id;
            var selectedB = (cmbConnectionB.SelectedItem as StoredConnection)?.Id;
            cmbConnectionA.ItemsSource = ItemsView.Create(postgresConnections, c => c.Name);
            cmbConnectionB.ItemsSource = ItemsView.Create(postgresConnections, c => c.Name);
            if (selectedA.HasValue) SelectConnection(cmbConnectionA, selectedA.Value);
            if (selectedB.HasValue) SelectConnection(cmbConnectionB, selectedB.Value);
        }

        private void ReloadConfigurations(PgLogicalReplicationConfiguration select = null)
        {
            loadingConfiguration = true;
            var list = Settings.Default.PgLogicalConfigurations.OrderBy(c => c.Name).ToList();
            cmbConfiguration.ItemsSource = ItemsView.Create(list, c => c.Name);
            if (select != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].Id == select.Id)
                    {
                        cmbConfiguration.SelectedIndex = i;
                        break;
                    }
                }
            }
            loadingConfiguration = false;
            btnDelete.IsEnabled(cmbConfiguration.SelectedItem != null);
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
            btnDelete.Enable();
            await RefreshDataAsync(config.ReplicationSetA, config.ReplicationSetB);
        }

        private void StartNewConfiguration()
        {
            loadingConfiguration = true;
            cmbConfiguration.SelectedIndex = -1;
            txtName.Text = "";
            cmbSetA.ItemsSource = null;
            cmbSetB.ItemsSource = null;
            cmbSetA.Disable();
            cmbSetB.Disable();
            snapshotA = null;
            snapshotB = null;
            allRows.Clear();
            PopulateGrid();
            lblStatusA.Text = "";
            lblStatusB.Text = "";
            lblSummary.Text = "Configure o servidor A e depois o servidor B. O grid será carregado após selecionar os dois replication sets.";
            btnDelete.Disable();
            btnApply.Disable();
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
                Dialogs.ShowWarning("Informe um nome e configure os servidores A e B com seus respectivos replication sets.");
                return;
            }
            if (connectionA.Id == connectionB.Id)
            {
                Dialogs.ShowWarning("Os servidores A e B devem usar conexões diferentes.");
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
            btnDelete.Enable();
            lblSummary.Text = $"Configuração '{config.Name}' salva.";
        }

        private void DeleteConfiguration()
        {
            if (cmbConfiguration.SelectedItem is not PgLogicalReplicationConfiguration config)
                return;

            if (!Dialogs.Confirm($"Excluir a configuração '{config.Name}'? Isso não altera o PostgreSQL."))
                return;

            Settings.Default.PgLogicalConfigurations.Remove(config);
            Settings.Save();
            ReloadConfigurations();
            StartNewConfiguration();
        }

        private void ManageConnections()
        {
            var form = new ConnectionsManager();
            form.ShowDialog(Dialogs.ActiveWindow());
            ReloadConnections();
        }

        private async Task RefreshDataAsync(string preferredSetA = null, string preferredSetB = null)
        {
            var connectionA = cmbConnectionA.SelectedItem as StoredConnection;
            var connectionB = cmbConnectionB.SelectedItem as StoredConnection;
            if (connectionA == null || connectionB == null)
            {
                Dialogs.ShowWarning("Selecione duas conexões PostgreSQL.");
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

        private async Task LoadSideAsync(bool isSideA)
        {
            var connectionCombo = isSideA ? cmbConnectionA : cmbConnectionB;
            var setCombo = isSideA ? cmbSetA : cmbSetB;
            var connection = connectionCombo.SelectedItem as StoredConnection;
            if (connection == null)
            {
                Dialogs.ShowWarning($"Selecione a conexão do servidor {(isSideA ? "A" : "B")}.");
                return;
            }

            string preferredSet = (setCombo.SelectedItem as PgLogicalReplicationSet)?.Name;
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
                    cmbSetA.ItemsSource = null;
                    cmbSetA.Disable();
                    lblStatusA.Text = "Clique em “Carregar servidor A”.";
                }
                else
                {
                    snapshotB = null;
                    cmbSetB.ItemsSource = null;
                    cmbSetB.Disable();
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
            PopulateGrid();
            btnApply.Disable();
            lblSummary.Text =
                "Configure o servidor A e depois o servidor B. O grid será carregado após selecionar os dois replication sets.";
        }

        private void BindReplicationSets(
            ComboBox combo,
            PgLogicalNodeSnapshot snapshot,
            string preferredSet)
        {
            var sets = snapshot?.ReplicationSets ?? new List<PgLogicalReplicationSet>();
            combo.ItemsSource = ItemsView.Create(sets.ToList(), s => s.Name);
            combo.IsEnabled(snapshot?.IsAvailable == true && sets.Count > 0);

            var selected = sets.FirstOrDefault(s =>
                string.Equals(s.Name, preferredSet, StringComparison.OrdinalIgnoreCase));
            selected ??= sets.Count == 1
                ? sets[0]
                : sets.FirstOrDefault(s => string.Equals(s.Name, "default", StringComparison.OrdinalIgnoreCase));
            if (selected != null)
            {
                for (int i = 0; i < sets.Count; i++)
                {
                    if (string.Equals(sets[i].Name, selected.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        combo.SelectedIndex = i;
                        break;
                    }
                }
            }
            else
            {
                combo.SelectedIndex = -1;
            }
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
            var filterText = (txtFilter.Text ?? "").Trim();
            IEnumerable<PgLogicalTableRow> rows = allRows;
            if (!string.IsNullOrWhiteSpace(filterText))
            {
                rows = rows.Where(r =>
                    r.QualifiedName.Contains(filterText, StringComparison.CurrentCultureIgnoreCase));
            }

            int filterIndex = cmbFilter.SelectedIndex;
            if (filterIndex < 0) filterIndex = 0;
            rows = filterIndex switch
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

            // Column sorting is delegated to the GridView's built-in SortBy columns.
            grid.ItemsSource = ItemsView.Create(rows.ToList());

            UpdateSummary();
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
                Dialogs.ShowWarning("Selecione o replication set dos lados alterados.");
                return;
            }

            var missingTargets = allRows.Count(r =>
                (r.SyncAToB != r.OriginalSyncAToB && r.SyncAToB && !r.ExistsB) ||
                (r.SyncBToA != r.OriginalSyncBToA && r.SyncBToA && !r.ExistsA));
            var warning = missingTargets > 0
                ? $"\n\nAtenção: {missingTargets} adição(ões) não possui(em) tabela no destino."
                : "";
            if (!Dialogs.Confirm(
                    $"Aplicar {changesA.Count + changesB.Count} alteração(ões) no pglogical?{warning}\n\n" +
                    "Novas tabelas serão adicionadas com synchronize_data = false.",
                    "Aplicar alterações"))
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
                Dialogs.ShowError(ex.Message);
                lblSummary.Text = "Falha ao aplicar alterações. Atualize para conferir o estado atual.";
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void OpenDataPreview(PgLogicalTableRow row, bool aToB)
        {
            if (row == null || !row.ExistsA || !row.ExistsB)
            {
                Dialogs.Show("A tabela precisa existir nos dois servidores para abrir o DataPreview.");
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

            var sourceTable = new TableInfo(new PostgresDbType(), row.Schema, row.Table)
            {
                Checked = true
            };
            var destinationTable = new TableInfo(new PostgresDbType(), row.Schema, row.Table)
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
                Dialogs.ShowError($"Não foi possível carregar a estrutura de {row.QualifiedName}:\n\n{ex.Message}");
                return;
            }

            if (sourceTable.Keys.Count == 0 && string.IsNullOrWhiteSpace(sourceTable.ColumnKeyName))
            {
                Dialogs.ShowWarning(
                    $"A tabela {row.QualifiedName} não possui chave primária.\n\n" +
                    "O DataPreview precisa de uma chave única para relacionar as linhas dos dois servidores.");
                return;
            }

            var task = new ReplicationTaskInfo(
                $"DataPreview: {row.QualifiedName} ({(aToB ? "A → B" : "B → A")})")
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
            lblStatusA.Foreground(snapshotA?.IsAvailable == true ? Color.FromRgb(0x1a, 0x7a, 0x1a) : Color.FromRgb(0xb0, 0x30, 0x30));
            lblStatusB.Foreground(snapshotB?.IsAvailable == true ? Color.FromRgb(0x1a, 0x7a, 0x1a) : Color.FromRgb(0xb0, 0x30, 0x30));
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
            var visible = (grid.ItemsSource as IItemsView)?.Count ?? 0;
            var pending = allRows.Count(r => r.HasPendingChanges);
            var aToB = allRows.Count(r => r.SyncAToB);
            var bToA = allRows.Count(r => r.SyncBToA);
            var oneSide = allRows.Count(r => r.ExistsA != r.ExistsB);
            lblSummary.Text =
                $"{visible} de {allRows.Count} tabela(s) | A → B: {aToB} | B → A: {bToA} | " +
                $"Somente em um lado: {oneSide} | Pendentes: {pending}";
            btnApply.IsEnabled(pending > 0);
        }

        private void SetBusy(bool busy, string message = null)
        {
            btnRefresh.IsEnabled(!busy);
            btnRefreshSets.IsEnabled(!busy);
            btnLoadA.IsEnabled(!busy);
            btnLoadB.IsEnabled(!busy);
            btnApply.IsEnabled(!busy && allRows.Any(r => r.HasPendingChanges));
            btnSave.IsEnabled(!busy);
            btnDelete.IsEnabled(!busy && cmbConfiguration.SelectedItem != null);
            grid.IsEnabled(!busy);
            if (!string.IsNullOrWhiteSpace(message))
                lblSummary.Text = message;
        }

        private static void SelectConnection(ComboBox combo, Guid id)
        {
            var view = combo.ItemsSource as IItemsView;
            if (view == null)
                return;
            for (var i = 0; i < view.Count; i++)
            {
                if (view.GetItem(i) is StoredConnection connection && connection.Id == id)
                {
                    combo.SelectedIndex = i;
                    return;
                }
            }
        }
    }
}
