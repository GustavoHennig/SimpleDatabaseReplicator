using System;
using System.Linq;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using SimpleDatabaseReplicator.Util;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Reusable source/target connection selector shared by the comparison tools: a saved
    /// pair shortcut, a swap button, and a save action that only appears while the chosen
    /// connections do not match a saved pair. Saving always creates a new pair; existing
    /// pairs are edited on the Home screen.
    /// </summary>
    public class ConnectionPairPicker : UserControl
    {
        private readonly ComboBox cmbPair = new();
        private readonly ComboBox cmbSource = new();
        private readonly ComboBox cmbTarget = new();
        private readonly Button btnSwap;
        private readonly Button btnSave = new();
        private readonly Button btnReset = new();
        private readonly Button manage = new();
        private readonly Func<StoredConnection, bool> connectionFilter;

        /// <summary>The pair the user started from before changing the connections.</summary>
        private ConnectionPair originPair;
        private bool isSyncing;

        /// <summary>Raised whenever the source or target selection changes.</summary>
        public event Action SelectionChanged;

        /// <summary>Raised after the swap button is used, in addition to <see cref="SelectionChanged"/> when enabled.</summary>
        public event Action Swapped;

        /// <summary>
        /// Whether the swap button also raises <see cref="SelectionChanged"/>. Screens that keep
        /// their loaded state across a swap turn this off and handle <see cref="Swapped"/> instead.
        /// </summary>
        public bool SwapRaisesSelectionChanged { get; set; } = true;

        /// <summary>Raised after the user saves the current connections as a new pair.</summary>
        public event Action PairSaved;

        public StoredConnection Source => cmbSource.SelectedItem as StoredConnection;

        public StoredConnection Target => cmbTarget.SelectedItem as StoredConnection;

        public bool IsValidPair => Source != null && Target != null && Source.Id != Target.Id;

        /// <summary>The saved pair that matches the current source and target exactly.</summary>
        public ConnectionPair SelectedPair => FindPair(Source, Target);

        /// <summary>True when a valid selection has no matching saved pair.</summary>
        public bool IsDirty => IsValidPair && SelectedPair == null;

        /// <param name="connectionFilter">Optional restriction of the listed connections.</param>
        /// <param name="trailing">Optional control placed after the target combo box.</param>
        public ConnectionPairPicker(Func<StoredConnection, bool> connectionFilter = null,
            UIElement trailing = null)
        {
            this.connectionFilter = connectionFilter;

            cmbPair.StretchHorizontal();
            cmbSource.StretchHorizontal().Placeholder("Choose a source…");
            cmbTarget.StretchHorizontal().Placeholder("Choose a target…");

            btnSwap = Ui.SwapButton("Swap source and target", () =>
            {
                Swap(raise: SwapRaisesSelectionChanged);
                Swapped?.Invoke();
            });
            btnSave.Content(Ui.WithIcon(Icons.Save, "Save as pair…"));
            btnSave.OnClick(SavePair);
            btnReset.Content(Ui.WithIcon(Icons.Refresh, "Reset"));
            btnReset.ToolTip("Go back to the saved pair");
            btnReset.OnClick(() => ApplyPair(originPair));

            manage.Content(Ui.WithIcon(Icons.Plug, "Manage connections…"));
            manage.OnClick(() =>
            {
                new ConnectionsManager().ShowDialog(Dialogs.ActiveWindow());
                Reload(raise: true);
            });

            var pairRow = new Grid();
            pairRow.Columns("*,Auto,Auto,Auto");
            pairRow.Spacing(6);
            pairRow.Children(
                Ui.Field("Connection pair", cmbPair).GridPosition(0, 0),
                Ui.Field(" ", btnReset).GridPosition(0, 1),
                Ui.Field(" ", btnSave).GridPosition(0, 2),
                Ui.Field(" ", manage).GridPosition(0, 3));

            var endpointRow = new Grid();
            endpointRow.Columns(trailing == null ? "*,Auto,*" : "*,Auto,*,Auto");
            endpointRow.Spacing(6);
            endpointRow.Children(
                Ui.Field("Source", cmbSource).GridPosition(0, 0),
                Ui.Field(" ", btnSwap).GridPosition(0, 1),
                Ui.Field("Target", cmbTarget).GridPosition(0, 2));
            if (trailing != null)
            {
                endpointRow.Add(Ui.Field(" ", trailing).GridPosition(0, 3));
            }

            var layout = new StackPanel();
            layout.Vertical();
            layout.Spacing(4);
            layout.Children(pairRow, endpointRow);
            Content = layout;

            cmbPair.OnSelectionChanged(_ => OnPairSelected());
            cmbSource.OnSelectionChanged(_ => OnEndpointChanged());
            cmbTarget.OnSelectionChanged(_ => OnEndpointChanged());

            Reload();
        }

        /// <summary>
        /// Rebinds saved connections and pairs (e.g. after editing connections), keeping the
        /// current selection unless <paramref name="source"/> or <paramref name="target"/> is given.
        /// </summary>
        public void Reload(StoredConnection source = null, StoredConnection target = null, bool raise = false)
        {
            var keepSource = source ?? Source;
            var keepTarget = target ?? Target;
            var keepPair = SelectedPair ?? originPair;

            isSyncing = true;
            try
            {
                var connections = Settings.Default.Connections
                    .Where(c => connectionFilter == null || connectionFilter(c))
                    .OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();
                cmbSource.ItemsSource = ItemsView.Create(connections, ConnectionPair.FormatConnectionLabel);
                cmbTarget.ItemsSource = ItemsView.Create(connections, ConnectionPair.FormatConnectionLabel);
                Ui.BindConnectionPairs(cmbPair);

                Ui.SelectConnection(cmbSource, keepSource?.Id);
                Ui.SelectConnection(cmbTarget, keepTarget?.Id);
                originPair = keepPair != null && FindPair(keepPair.SourceConnectionId, keepPair.TargetConnectionId) != null
                    ? keepPair
                    : null;
                SyncPairCombo();
                RefreshButtons();
            }
            finally
            {
                isSyncing = false;
            }

            if (raise)
                OnSelectionChanged();
        }

        /// <summary>Selects the given connections, or clears the selection when both are null.</summary>
        public void SetConnections(StoredConnection source, StoredConnection target, bool raise = false)
        {
            isSyncing = true;
            try
            {
                Ui.SelectConnection(cmbSource, source?.Id);
                Ui.SelectConnection(cmbTarget, target?.Id);
                SyncPairCombo();
                RefreshButtons();
            }
            finally
            {
                isSyncing = false;
            }

            if (raise)
                OnSelectionChanged();
        }

        public void Clear(bool raise = false) => SetConnections(null, null, raise);

        /// <summary>Exchanges the source and the target.</summary>
        public void Swap(bool raise = true)
        {
            isSyncing = true;
            try
            {
                Ui.SwapSelections(cmbSource, cmbTarget);
                SyncPairCombo();
                RefreshButtons();
            }
            finally
            {
                isSyncing = false;
            }

            if (raise)
                OnSelectionChanged();
        }

        public void SetEnabled(bool enabled)
        {
            cmbPair.IsEnabled(enabled && Settings.Default.ConnectionPairs.Count > 0);
            cmbSource.IsEnabled(enabled);
            cmbTarget.IsEnabled(enabled);
            btnSwap.IsEnabled(enabled);
            manage.IsEnabled(enabled);
            btnSave.IsEnabled(enabled);
            btnReset.IsEnabled(enabled);
        }

        private void OnPairSelected()
        {
            if (isSyncing)
                return;

            ApplyPair(cmbPair.SelectedItem as ConnectionPair);
            OnSelectionChanged();
        }

        private void ApplyPair(ConnectionPair pair)
        {
            if (pair == null)
                return;

            originPair = pair;
            isSyncing = true;
            try
            {
                Ui.SelectConnection(cmbSource, pair.SourceConnectionId);
                Ui.SelectConnection(cmbTarget, pair.TargetConnectionId);
                SyncPairCombo();
                RefreshButtons();
            }
            finally
            {
                isSyncing = false;
            }

            OnSelectionChanged();
        }

        private void OnEndpointChanged()
        {
            if (isSyncing)
                return;

            isSyncing = true;
            try
            {
                SyncPairCombo();
                RefreshButtons();
            }
            finally
            {
                isSyncing = false;
            }

            OnSelectionChanged();
        }

        private void OnSelectionChanged() => SelectionChanged?.Invoke();

        private void SyncPairCombo()
        {
            var pair = SelectedPair;
            if (pair != null)
                originPair = pair;
            Ui.SyncConnectionPairSelection(cmbPair, Source, Target);
        }

        private void RefreshButtons()
        {
            btnSave.IsVisible(IsDirty);
            btnReset.IsVisible(IsDirty && originPair != null);
        }

        private static ConnectionPair FindPair(StoredConnection source, StoredConnection target)
        {
            if (source == null || target == null)
                return null;
            return FindPair(source.Id, target.Id);
        }

        private static ConnectionPair FindPair(Guid sourceId, Guid targetId) =>
            Settings.Default.ConnectionPairs.FirstOrDefault(p =>
                p.SourceConnectionId == sourceId && p.TargetConnectionId == targetId);

        private void SavePair()
        {
            var source = Source;
            var target = Target;
            if (!IsValidPair)
            {
                Dialogs.Show("Select two different connections for Source and Target.");
                return;
            }

            var input = new InputBox { Texto = $"{source.Name} → {target.Name}" };
            input.Title("Save connection pair");
            input.ShowDialog(Dialogs.ActiveWindow());
            if (!input.Confirmed)
                return;

            string name = (input.Texto ?? "").Trim();
            if (name.Length == 0)
                name = $"{source.Name} → {target.Name}";
            if (Settings.Default.ConnectionPairs.Any(p =>
                    string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                Dialogs.Show($"Another connection pair is already named '{name}'. Use a different name.");
                return;
            }

            var pair = new ConnectionPair
            {
                Name = name,
                SourceConnectionId = source.Id,
                TargetConnectionId = target.Id
            };
            Settings.Default.ConnectionPairs.Add(pair);
            Settings.Save();

            originPair = pair;
            Reload();
            PairSaved?.Invoke();
        }
    }
}
