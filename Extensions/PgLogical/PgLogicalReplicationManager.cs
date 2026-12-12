using SimpleDatabaseReplicator.PgLogical;
using SimpleDatabaseReplicator.DB;
using SimpleDatabaseReplicator.SQL.Databases;
using SimpleDatabaseReplicator.Util;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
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
        private const string SetupHint = "Load both servers and select their replication sets. Then select the directions to sync and review the SQL.";
        private readonly PgLogicalService service = new PgLogicalService();
        private List<PgLogicalTableRow> allRows = new List<PgLogicalTableRow>();
        private PgLogicalNodeSnapshot snapshotA;
        private PgLogicalNodeSnapshot snapshotB;
        private readonly WindowOperation operation;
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
        private Button btnSwap;
        private readonly Button btnReview = new();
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

        private readonly StoredConnection initialConnectionA;
        private readonly StoredConnection initialConnectionB;

        public PgLogicalReplicationManager(
            StoredConnection initialConnectionA = null,
            StoredConnection initialConnectionB = null)
        {
            operation = new WindowOperation(this);
            this.initialConnectionA = initialConnectionA;
            this.initialConnectionB = initialConnectionB;
            btnNew.Content(Ui.WithIcon(Icons.Add, "New"));
            btnSave.Content(Ui.WithIcon(Icons.Save, "Save"));
            btnDelete.Content(Ui.WithIcon(Icons.Delete, "Delete"));
            btnConnections.Content(Ui.WithIcon(Icons.Plug, "Connections…"));
            btnRefresh.Content(Ui.WithIcon(Icons.Refresh, "Reload"));
            btnRefreshSets.Content(Ui.WithIcon(Icons.Refresh, "Reload sets"));
            btnLoadA.Content(Ui.WithIcon(Icons.Database, "Load"));
            btnLoadB.Content(Ui.WithIcon(Icons.Database, "Load"));
            btnReview.Content(Ui.WithIcon(Icons.Script, "Review changes"));
            btnReview.Primary();

            btnNew.OnClick(StartNewConfiguration);
            btnSave.OnClick(SaveConfiguration);
            btnDelete.OnClick(DeleteConfiguration);
            btnConnections.OnClick(ManageConnections);
            btnRefresh.OnClick(() => _ = RefreshDataAsync());
            btnRefreshSets.OnClick(() => _ = RefreshReplicationSetsAsync());
            btnLoadA.OnClick(() => _ = LoadSideAsync(true));
            btnLoadB.OnClick(() => _ = LoadSideAsync(false));
            btnReview.OnClick(ReviewChanges);

            cmbConfiguration.StretchHorizontal().OnSelectionChanged(_ => _ = CmbConfiguration_SelectedIndexChanged());
            txtName.StretchHorizontal();
            cmbConnectionA.StretchHorizontal().OnSelectionChanged(_ => InvalidateSide(true));
            cmbConnectionB.StretchHorizontal().OnSelectionChanged(_ => InvalidateSide(false));
            cmbSetA.StretchHorizontal().OnSelectionChanged(_ => ReplicationSetChanged());
            cmbSetB.StretchHorizontal().OnSelectionChanged(_ => ReplicationSetChanged());
            cmbFilter.Items(FilterOptions).SelectedIndex = 0;
            cmbFilter.Width(210).OnSelectionChanged(_ => PopulateGrid());
            txtFilter.Placeholder("Search tables…").StretchHorizontal().OnTextChanged(_ => PopulateGrid());

            grid = BuildGrid();

            this.Title("pglogical replication")
                .Resizable(1100, 760, 860, 580)
                .StartCenterScreen()
                .Content(
                    new DockPanel()
                        .Padding(16)
                        .Spacing(12)
                        .Children(
                            BuildConfigBar().DockTop(),
                            BuildSidesPanel().DockTop(),
                            BuildBottomBar().DockBottom(),
                            BuildFilterBar().DockTop(),
                            grid.StretchHorizontal()));

            this.WithTheme((theme, _) => normalTextColor = theme.Palette.WindowText);

            ReloadConnections();
            ReloadConfigurations();

            this.OnLoaded(() => _ = OnShownAsync());
        }

        private static Element Field(string caption, UIElement control)
        {
            var stack = new StackPanel();
            stack.Vertical();
            stack.Spacing(4);
            stack.Children(Ui.Caption(caption), control);
            return stack;
        }

        private Element BuildConfigBar()
        {
            cmbConfiguration.Placeholder("Select a saved configuration…");

            var open = new DockPanel();
            open.Spacing(8);
            open.Children(btnNew.DockRight(), cmbConfiguration);

            var actions = new StackPanel();
            actions.Horizontal();
            actions.Spacing(8);
            actions.Children(btnSave, btnDelete, btnConnections, btnRefreshSets, btnRefresh);

            var name = new Grid();
            name.Columns("Auto,*");
            name.Spacing(8);
            name.Children(
                new Label().Text("Name").CenterVertical().GridPosition(0, 0),
                txtName.Placeholder("Name of this configuration").GridPosition(0, 1));

            var rows = new DockPanel();
            rows.Spacing(10);
            rows.Children(actions.DockRight(), name);

            var panel = new StackPanel();
            panel.Vertical();
            panel.Spacing(10);
            panel.Children(Ui.SectionHeader("Configuration"), open, rows);
            return panel;
        }

        private Element BuildSidesPanel()
        {
            btnSwap = Ui.SwapButton("Swap Server A and Server B", SwapSides);
            var sides = new Grid();
            sides.Columns("*,Auto,*");
            sides.Spacing(10);
            sides.Children(
                BuildSidePanel("Server A", cmbConnectionA, cmbSetA, btnLoadA, lblStatusA).GridPosition(0, 0),
                btnSwap.CenterVertical().GridPosition(0, 1),
                BuildSidePanel("Server B", cmbConnectionB, cmbSetB, btnLoadB, lblStatusB).GridPosition(0, 2));
            return sides;
        }

        private void SwapSides()
        {
            var selectedSetA = (cmbSetA.SelectedItem as PgLogicalReplicationSet)?.Name;
            var selectedSetB = (cmbSetB.SelectedItem as PgLogicalReplicationSet)?.Name;

            loadingConfiguration = true;
            bindingReplicationSets = true;
            try
            {
                Ui.SwapSelections(cmbConnectionA, cmbConnectionB);
                (snapshotA, snapshotB) = (snapshotB, snapshotA);
                BindReplicationSets(cmbSetA, snapshotA, selectedSetB);
                BindReplicationSets(cmbSetB, snapshotB, selectedSetA);
            }
            finally
            {
                bindingReplicationSets = false;
                loadingConfiguration = false;
            }

            UpdateStatusLabels();
            if (snapshotA != null && snapshotB != null)
                RebuildRowsFromSnapshots();
            else
                ClearGridUntilConfigured();
        }

        private Element BuildSidePanel(
            string title, ComboBox connection, ComboBox set, Button load, Label status, UIElement trailing = null)
        {
            connection.Placeholder("PostgreSQL connection…");
            set.Placeholder("Replication set…");

            var fields = new Grid();
            fields.Columns("*,Auto,Auto");
            fields.Spacing(8);
            fields.Children(
                Field("Connection", connection.StretchHorizontal()).GridPosition(0, 0),
                Field("Replication set", set.StretchHorizontal()).GridPosition(0, 1),
                Field(" ", load).GridPosition(0, 2));

            var content = new StackPanel();
            content.Vertical();
            content.Spacing(10);
            var header = Ui.SectionHeader(title, trailing != null ? new[] { trailing } : Array.Empty<UIElement>());

            content.Children(header, fields, status.TextWrapping(TextWrapping.Wrap));

            return Ui.Card(content);
        }

        private Element BuildFilterBar()
        {
            var filter = new DockPanel();
            filter.Spacing(8);
            filter.Children(
                cmbFilter.DockRight(),
                new Label().Text("Tables").SemiBold().CenterVertical(),
                txtFilter.Width(240).DockRight());

            return filter;
        }

        private Element BuildBottomBar()
        {
            lblSummary.TextWrapping(TextWrapping.Wrap);

            var bar = new DockPanel();
            bar.Spacing(12);
            bar.Children(btnReview.DockRight(), lblSummary.CenterVertical());
            return bar;
        }

        private GridView BuildGrid()
        {
            GridView grid;

            grid = new GridView()
                .Columns(
                    TextColumn("Schema", r => r.Schema, r => r.Schema).Width(110),
                    TextColumn("Table", r => r.Table, r => r.Table).StarWidth(2),
                    TextColumn("On A", r => r.ExistsA, r => r.ExistsA ? "Yes" : "—").Width(64),
                    TextColumn("On B", r => r.ExistsB, r => r.ExistsB ? "Yes" : "—").Width(64),
                    CheckColumn(5, r => r.SyncAToB, (r, v) => r.SyncAToB = v, r => r.ExistsA, "Sync A→B"),
                    CheckColumn(6, r => r.SyncBToA, (r, v) => r.SyncBToA = v, r => r.ExistsB, "Sync B→A"),
                    TextColumn("Sets A", r => r.SetsA, r => r.SetsA).StarWidth(1),
                    TextColumn("Sets B", r => r.SetsB, r => r.SetsB).StarWidth(1),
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
            if (initialConnectionA != null || initialConnectionB != null)
            {
                var matching = Configurations.FirstOrDefault(c =>
                    initialConnectionA != null && initialConnectionB != null &&
                    c.ConnectionAId == initialConnectionA.Id && c.ConnectionBId == initialConnectionB.Id);
                if (matching != null)
                {
                    ReloadConfigurations(matching);
                    await LoadSelectedConfigurationAsync();
                    return;
                }

                StartNewConfiguration();
                loadingConfiguration = true;
                try
                {
                    if (initialConnectionA != null)
                        Ui.SelectConnection(cmbConnectionA, initialConnectionA.Id);
                    if (initialConnectionB != null)
                        Ui.SelectConnection(cmbConnectionB, initialConnectionB.Id);
                    if (initialConnectionA != null && initialConnectionB != null)
                        txtName.Text = $"{initialConnectionA.Name} ↔ {initialConnectionB.Name}";
                }
                finally
                {
                    loadingConfiguration = false;
                }
                return;
            }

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

        private static IEnumerable<ToolConfiguration> Configurations =>
            Settings.Default.ToolConfigurations.Where(c => c.Tool == PgLogicalTool.ToolName);

        private void ReloadConfigurations(ToolConfiguration select = null)
        {
            loadingConfiguration = true;
            var list = Configurations.OrderBy(c => c.Name).ToList();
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

            if (cmbConfiguration.SelectedItem is not ToolConfiguration config)
                return;

            loadingConfiguration = true;
            txtName.Text = config.Name;
            SelectConnection(cmbConnectionA, config.ConnectionAId);
            SelectConnection(cmbConnectionB, config.ConnectionBId);
            loadingConfiguration = false;
            btnDelete.Enable();
            string ReadSet(string key) => config.Options.TryGetValue(key, out var value) ? value.GetString() : "";
            await RefreshDataAsync(ReadSet("ReplicationSetA"), ReadSet("ReplicationSetB"));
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
            lblSummary.Text = SetupHint;
            btnDelete.Disable();
            btnReview.Disable();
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
                Dialogs.ShowWarning("Enter a name and configure servers A and B with their replication sets.");
                return;
            }
            if (connectionA.Id == connectionB.Id)
            {
                Dialogs.ShowWarning("Servers A and B must use different connections.");
                return;
            }

            var config = cmbConfiguration.SelectedItem as ToolConfiguration;
            if (config == null)
            {
                config = new ToolConfiguration { Tool = PgLogicalTool.ToolName };
                Settings.Default.ToolConfigurations.Add(config);
            }

            config.Name = txtName.Text.Trim();
            config.ConnectionAId = connectionA.Id;
            config.ConnectionBId = connectionB.Id;
            config.Options["ReplicationSetA"] = JsonSerializer.SerializeToElement(setA ?? "");
            config.Options["ReplicationSetB"] = JsonSerializer.SerializeToElement(setB ?? "");
            Settings.Save();
            ReloadConfigurations(config);
            btnDelete.Enable();
            lblSummary.Text = $"Configuration '{config.Name}' saved.";
        }

        private void DeleteConfiguration()
        {
            if (cmbConfiguration.SelectedItem is not ToolConfiguration config)
                return;

            if (!Dialogs.Confirm($"Delete the configuration '{config.Name}'? PostgreSQL is not changed."))
                return;

            Settings.Default.ToolConfigurations.Remove(config);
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
                Dialogs.ShowWarning("Select two PostgreSQL connections.");
                return;
            }

            await operation.RunAsync(token =>
            {
                SetBusy(true, "Querying pglogical on both servers…");
                return Task.WhenAll(service.LoadSnapshotAsync(connectionA, token),
                    service.LoadSnapshotAsync(connectionB, token));
            }, snapshots =>
            {
                snapshotA = snapshots[0];
                snapshotB = snapshots[1];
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
            }, LoadFailed, () => SetBusy(false));
        }

        private void LoadFailed(Exception error)
        {
            lblSummary.Text = "Refresh failed.";
            Dialogs.ShowError(error.Message);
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
                Dialogs.ShowWarning($"Select the connection of server {(isSideA ? "A" : "B")}.");
                return;
            }

            string preferredSet = (setCombo.SelectedItem as PgLogicalReplicationSet)?.Name;
            await operation.RunAsync(token =>
            {
                SetBusy(true, $"Loading server {(isSideA ? "A" : "B")}…");
                return service.LoadSnapshotAsync(connection, token);
            }, snapshot =>
            {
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
            }, LoadFailed, () => SetBusy(false));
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
                    lblStatusA.Text = "Click Load to read this server.";
                }
                else
                {
                    snapshotB = null;
                    cmbSetB.ItemsSource = null;
                    cmbSetB.Disable();
                    lblStatusB.Text = "Click Load to read this server.";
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
            btnReview.Disable();
            lblSummary.Text = SetupHint;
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

        private void ReviewChanges()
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
            if (connectionA == null || connectionB == null || connectionA.Id == connectionB.Id)
            {
                Dialogs.ShowWarning("Select two different PostgreSQL connections.");
                return;
            }
            if ((changesA.Count > 0 && string.IsNullOrWhiteSpace(setA)) ||
                (changesB.Count > 0 && string.IsNullOrWhiteSpace(setB)))
            {
                Dialogs.ShowWarning("Select the replication set of the sides you changed.");
                return;
            }

            var missingTargets = allRows.Count(r =>
                (r.SyncAToB != r.OriginalSyncAToB && r.SyncAToB && !r.ExistsB) ||
                (r.SyncBToA != r.OriginalSyncBToA && r.SyncBToA && !r.ExistsA));
            var review = new Window().Title("Review pglogical changes").Resizable(900, 600, 650, 420);
            var tabs = new TabControl();
            var panels = new List<TabItem>();
            if (changesA.Count > 0)
                panels.Add(BuildScriptTab(review, "A", connectionA.Name, setA, changesA));
            if (changesB.Count > 0)
                panels.Add(BuildScriptTab(review, "B", connectionB.Name, setB, changesB));
            tabs.TabItems(panels.ToArray());
            var warning = missingTargets > 0 ? $" {missingTargets} addition(s) have no table on the receiving server." : "";
            review.Content(new DockPanel().LastChildFill().Padding(12).Spacing(8).Children(
                Ui.Hint("Save each script and run it manually on the indicated server." + warning).DockTop(),
                Ui.DialogFooter(Ui.DialogButton("Close", review.Close, null)).DockBottom(),
                tabs));
            review.ShowDialog(this);
        }

        private static TabItem BuildScriptTab(Window owner, string side, string connectionName, string set,
            IReadOnlyCollection<PgLogicalTableChange> changes)
        {
            var script = PgLogicalService.BuildChangeScript(set, changes);
            var header = $"Server {side} · {connectionName}";
            var output = new MultiLineTextBox().IsReadOnly().Wrap(false).FontFamily("Consolas").Text(script);
            var status = new Label();
            var copy = Ui.DialogButton("Copy SQL", () =>
            {
                if (Application.Current.PlatformServices.Clipboard?.TrySetText(script) == true)
                    status.Text("SQL copied");
            }, Icons.Copy, 115);
            var save = Ui.DialogButton("Save SQL…", () =>
            {
                Ui.Guard(() =>
                {
                    var file = FileDialog.SaveFile(new SaveFileDialogOptions
                    {
                        Owner = owner,
                        Title = $"Save SQL for server {side}",
                        FileName = $"pglogical-{side.ToLowerInvariant()}.sql",
                        DefaultExtension = "sql",
                        Filters = new[] { new FileFilter("SQL Files (*.sql)", "*.sql") }
                    });
                    if (file != null)
                    {
                        System.IO.File.WriteAllText(file, script);
                        status.Text($"Saved {System.IO.Path.GetFileName(file)}");
                    }
                });
            }, Icons.Export, 122).Primary();
            return new TabItem
            {
                Header = new Label().Text(header),
                HeaderText = header,
                Content = new DockPanel().LastChildFill().Spacing(8).Children(
                    Ui.SectionHeader($"{changes.Count} change(s) · {set}", status, copy, save).DockTop(), output)
            };
        }

        private void OpenDataPreview(PgLogicalTableRow row, bool aToB)
        {
            if (row == null || !row.ExistsA || !row.ExistsB)
            {
                Dialogs.Show("The table must exist on both servers to open the data preview.");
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
                Dialogs.ShowError($"Could not load the structure of {row.QualifiedName}:\n\n{ex.Message}");
                return;
            }

            if (sourceTable.Keys.Count == 0 && string.IsNullOrWhiteSpace(sourceTable.ColumnKeyName))
            {
                Dialogs.ShowWarning(
                    $"Table {row.QualifiedName} has no primary key.\n\n" +
                    "The data preview needs a unique key to match the rows of both servers.");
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

            // A saved pair for these connections prefills the table and receives the Save.
            var pair = DataCompareStore.FindPair(source.Id, destination.Id);
            DataCompareStore.ApplyPairDefaults(pair, task.SourceTables);

            var preview = new DataPreview(pair: pair);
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
                ? "no subscriptions"
                : string.Join("; ", snapshot.Subscriptions.Select(s =>
                    $"{s.Name}: {s.Status} ← {s.ProviderNode} | slot {s.SlotName} [{s.ReplicationSets}]"));
            return $"pglogical {snapshot.ExtensionVersion} | node: {snapshot.NodeName ?? "not configured"} | {subscriptions}";
        }

        private void UpdateSummary()
        {
            var visible = (grid.ItemsSource as IItemsView)?.Count ?? 0;
            var pending = allRows.Count(r => r.HasPendingChanges);
            var aToB = allRows.Count(r => r.SyncAToB);
            var bToA = allRows.Count(r => r.SyncBToA);
            var oneSide = allRows.Count(r => r.ExistsA != r.ExistsB);
            lblSummary.Text =
                $"{visible} of {allRows.Count} tables | A → B: {aToB} | B → A: {bToA} | " +
                $"Only on one server: {oneSide} | Pending: {pending}";
            btnReview.IsEnabled(pending > 0);
        }

        private void SetBusy(bool busy, string message = null)
        {
            btnNew.IsEnabled(!busy);
            btnConnections.IsEnabled(!busy);
            cmbConfiguration.IsEnabled(!busy);
            cmbConnectionA.IsEnabled(!busy);
            cmbConnectionB.IsEnabled(!busy);
            cmbSetA.IsEnabled(!busy && snapshotA?.IsAvailable == true && snapshotA.ReplicationSets.Count > 0);
            cmbSetB.IsEnabled(!busy && snapshotB?.IsAvailable == true && snapshotB.ReplicationSets.Count > 0);
            btnRefresh.IsEnabled(!busy);
            btnRefreshSets.IsEnabled(!busy);
            btnLoadA.IsEnabled(!busy);
            btnLoadB.IsEnabled(!busy);
            btnSwap?.IsEnabled(!busy);
            btnReview.IsEnabled(!busy && allRows.Any(r => r.HasPendingChanges));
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
