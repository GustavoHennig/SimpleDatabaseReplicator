using System;
using System.Collections.Generic;
using System.Linq;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using SimpleDatabaseReplicator.SQL.Databases;
using SimpleDatabaseReplicator.Util;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Home workspace view for managing saved source/target connection pairs and launching
    /// comparisons or replication jobs directly from the active pair.
    /// </summary>
    public class ConnectionPairsPanel : UserControl
    {
        private readonly Action<StoredConnection, StoredConnection> compareSchemas;
        private readonly Action<StoredConnection, StoredConnection> compareRows;
        private readonly Action<StoredConnection, StoredConnection, string> createReplicationJob;

        private readonly TextBox txtSearch = new();
        private readonly ListBox lst = new();
        private readonly TextBlock emptyHint = Ui.Hint("No connection pairs yet. Choose a source and target to create one.");
        private readonly Button btnNew = new();
        private readonly Button btnDelete = new();

        private readonly Label pairTitle = new();
        private readonly TextBlock pairRoute = new() { TextWrapping = TextWrapping.Wrap };
        private readonly Button btnCompareSchemas;
        private readonly Button btnCompareRows;
        private readonly Button btnNewJob;
        private readonly List<(DbTypeEnum Provider, Button Button)> extensionButtons = new();

        private readonly TextBlock jobSummary = Ui.Hint("");
        private readonly Label editorHeader = new();
        private readonly TextBox txtName = new();
        private readonly ComboBox cmbSource = new();
        private readonly ComboBox cmbTarget = new();
        private readonly Button btnSwap;
        private readonly Button btnReset;
        private readonly Button btnSave;

        private ConnectionPair current;
        private string baselineSignature = "";
        private bool initialized;
        private bool isSwitchingSelection;
        private bool isUpdatingEditor;

        public ConnectionPairsPanel(
            Action<StoredConnection, StoredConnection> compareSchemas,
            Action<StoredConnection, StoredConnection> compareRows,
            Action<StoredConnection, StoredConnection, string> createReplicationJob,
            IReadOnlyList<ToolExtension> extensions,
            Action<ToolExtension, StoredConnection, StoredConnection> openExtension,
            Action manageConnections)
        {
            this.compareSchemas = compareSchemas;
            this.compareRows = compareRows;
            this.createReplicationJob = createReplicationJob;

            lst.ItemTemplate<ConnectionPair>(
                ctx => new StackPanel()
                    .Vertical()
                    .Spacing(2)
                    .Children(new Label(), new TextBlock()),
                (element, item, index, context) =>
                {
                    var panel = (StackPanel)element;
                    var children = panel.Children.ToArray();
                    ((Label)children[0]).Text(item.Name).SemiBold();
                    ((TextBlock)children[1]).Text(item.FormatRoute()).Foreground(Ui.DimColor);
                });
            lst.VariableHeightPresenter();
            lst.OnSelectionChanged(_ => ListSelectionChanged());

            txtSearch.Placeholder("Search pairs…");
            txtSearch.OnTextChanged(_ => RefreshList());

            btnNew.Content(Ui.WithIcon(Icons.Add, "New"));
            btnNew.OnClick(() => StartNew(askToDiscard: true));

            btnDelete.Content(Ui.WithIcon(Icons.Delete, "Delete"));
            btnDelete.OnClick(DeleteCurrent);

            btnCompareSchemas = ActionButton("Compare schemas", Icons.Compare, () => Launch(this.compareSchemas));
            btnCompareRows = ActionButton("Compare rows", Icons.Eye, () => Launch(this.compareRows));
            btnNewJob = ActionButton("New replication job", Icons.Play, LaunchNewJob);
            var extensionActions = new StackPanel().Vertical().Spacing(8);
            foreach (var tool in extensions)
            {
                if (tool.PairProvider == null) continue;
                var button = ActionButton(tool.Name, Icons.Link, () => Launch((a, b) => openExtension(tool, a, b)));
                extensionButtons.Add((tool.PairProvider, button));
                extensionActions.Children(button);
            }

            txtName.StretchHorizontal().Placeholder("Optional — defaults to Source → Target");
            txtName.OnTextChanged(_ => OnEditorChanged());

            cmbSource.StretchHorizontal().Placeholder("Choose a source…");
            cmbTarget.StretchHorizontal().Placeholder("Choose a target…");
            cmbSource.OnSelectionChanged(_ => OnEditorChanged());
            cmbTarget.OnSelectionChanged(_ => OnEditorChanged());

            btnSwap = Ui.SwapButton("Swap source and target", SwapEditorConnections);
            btnReset = Ui.DialogButton("Reset", ResetEdits);
            btnSave = Ui.DialogButton("Save", Save, Icons.Save).Primary();

            var manageButton = Ui.DialogButton("Manage connections", manageConnections, Icons.Plug, 170);

            var listPane = new DockPanel()
                .Spacing(10)
                .Padding(0, 4, 12, 0)
                .Children(
                    txtSearch.StretchHorizontal().DockTop(),
                    new StackPanel()
                        .Horizontal()
                        .Spacing(8)
                        .Children(btnDelete, btnNew)
                        .DockBottom(),
                    new Grid().Children(
                        lst,
                        emptyHint.CenterHorizontal().CenterVertical().IsHitTestVisible(false)));

            var quickActions = new Grid()
                .Columns("*,*")
                .Rows("Auto,Auto")
                .Spacing(8)
                .Children(
                    btnCompareSchemas.GridPosition(0, 0),
                    btnCompareRows.GridPosition(0, 1),
                    btnNewJob.GridPosition(1, 0),
                    extensionActions.GridPosition(1, 1));

            var endpoints = new Grid()
                .Columns("*,Auto,*")
                .Spacing(8)
                .Children(
                    Ui.Field("Source", cmbSource).GridPosition(0, 0),
                    Ui.Field(" ", btnSwap).GridPosition(0, 1),
                    Ui.Field("Target", cmbTarget).GridPosition(0, 2));

            var editorFooter = new StackPanel()
                .Horizontal()
                .Spacing(8)
                .Children(btnReset, btnSave);
            editorFooter.HorizontalAlignment = HorizontalAlignment.Right;

            var editorCard = Ui.Card(
                new StackPanel()
                    .Vertical()
                    .Spacing(10)
                    .Children(
                        editorHeader.SemiBold(),
                        Ui.Field("Name", txtName),
                        endpoints,
                        editorFooter));

            var detailPane = new StackPanel()
                .Vertical()
                .Spacing(16)
                .Padding(16, 4, 0, 0)
                .Children(
                    new StackPanel()
                        .Vertical()
                        .Spacing(6)
                        .Children(
                            pairTitle.SemiBold().FontSize(15),
                            pairRoute),
                    quickActions,
                    editorCard);

            var body = new Grid()
                .Columns("280,Auto,*")
                .Children(
                    listPane.GridPosition(0, 0),
                    Ui.VerticalRule().GridPosition(0, 1),
                    detailPane.GridPosition(0, 2));

            Content = new DockPanel()
                .LastChildFill()
                .Spacing(12)
                .Padding(20)
                .Children(
                    Ui.SectionHeader("Connection pairs", jobSummary.CenterVertical(), manageButton).DockTop(),
                    body);

            this.WithTheme((_, _) => RefreshSummary());
            Reload();
        }

        /// <summary>Shows the saved job counts next to the section title.</summary>
        public void ShowJobSummary(int total, int running, int failed)
        {
            var parts = new List<string> { $"{total} job{(total == 1 ? "" : "s")}" };
            if (running > 0) parts.Add($"{running} running");
            if (failed > 0) parts.Add($"{failed} with errors");
            jobSummary.Text(string.Join(" · ", parts));
        }

        private static Button ActionButton(string text, IconTemplate icon, Action onClick)
        {
            var button = new Button { Content = Ui.WithIcon(icon, text) };
            button.StretchHorizontal();
            button.OnClick(onClick);
            return button;
        }

        private StoredConnection SelectedSource => cmbSource.SelectedItem as StoredConnection;

        private StoredConnection SelectedTarget => cmbTarget.SelectedItem as StoredConnection;

        private string CurrentSignature =>
            $"{(txtName.Text ?? "").Trim()}\n{SelectedSource?.Id}\n{SelectedTarget?.Id}";

        private bool IsDirty => CurrentSignature != baselineSignature;

        /// <summary>
        /// Refreshes both saved connections and saved pairs (e.g. on startup, after editing
        /// connections, or after importing settings).
        /// </summary>
        public void Reload()
        {
            var wasDirty = initialized && IsDirty;
            var editedSourceId = SelectedSource?.Id;
            var editedTargetId = SelectedTarget?.Id;

            if (current != null)
                current = Settings.Default.ConnectionPairs.FirstOrDefault(p => p.Id == current.Id);

            isUpdatingEditor = true;
            try
            {
                var connections = Settings.Default.Connections
                    .OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();
                cmbSource.ItemsSource = ItemsView.Create(connections, ConnectionPair.FormatConnectionLabel);
                cmbTarget.ItemsSource = ItemsView.Create(connections, ConnectionPair.FormatConnectionLabel);

                if (current != null)
                {
                    if (wasDirty)
                    {
                        Ui.SelectConnection(cmbSource, editedSourceId);
                        Ui.SelectConnection(cmbTarget, editedTargetId);
                    }
                    else
                    {
                        txtName.Text = current.Name ?? "";
                        Ui.SelectConnection(cmbSource, current.SourceConnectionId);
                        Ui.SelectConnection(cmbTarget, current.TargetConnectionId);
                        baselineSignature = CurrentSignature;
                    }
                }
                else if (wasDirty)
                {
                    Ui.SelectConnection(cmbSource, editedSourceId);
                    Ui.SelectConnection(cmbTarget, editedTargetId);
                }
            }
            finally
            {
                isUpdatingEditor = false;
            }

            RefreshList();

            if (current == null && !wasDirty)
            {
                SelectFirstOrNew();
            }
            else
            {
                RefreshSummary();
            }

            initialized = true;
        }

        private void SelectFirstOrNew()
        {
            var first = lst.ItemsSource?.Count > 0 ? lst.ItemsSource.GetItem(0) as ConnectionPair : null;
            if (first != null)
            {
                Edit(first);
                RefreshList();
            }
            else
            {
                StartNew(askToDiscard: false);
            }
        }

        private void RefreshList()
        {
            var filter = (txtSearch.Text ?? "").Trim();
            var pairs = Settings.Default.ConnectionPairs
                .Where(p => filter.Length == 0 ||
                    (p.Name ?? "").Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                    p.FormatRoute().Contains(filter, StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            isSwitchingSelection = true;
            try
            {
                lst.ItemsSource = ItemsView.Create(pairs, p => p.Name, p => p.Id);
                lst.SelectedIndex = current != null ? pairs.FindIndex(p => p.Id == current.Id) : -1;
            }
            finally
            {
                isSwitchingSelection = false;
            }

            emptyHint.IsVisible = pairs.Count == 0;
            btnDelete.IsEnabled(current != null);
        }

        private void ListSelectionChanged()
        {
            if (isSwitchingSelection)
                return;

            var selected = lst.SelectedItem as ConnectionPair;
            if (selected == null || ReferenceEquals(selected, current))
                return;

            if (!ConfirmDiscardChanges())
            {
                isSwitchingSelection = true;
                try
                {
                    lst.SelectedItem = current;
                }
                finally
                {
                    isSwitchingSelection = false;
                }
                return;
            }

            Edit(selected);
        }

        private void Edit(ConnectionPair pair)
        {
            current = pair;
            isUpdatingEditor = true;
            try
            {
                txtName.Text = pair.Name ?? "";
                Ui.SelectConnection(cmbSource, pair.SourceConnectionId);
                Ui.SelectConnection(cmbTarget, pair.TargetConnectionId);
            }
            finally
            {
                isUpdatingEditor = false;
            }

            baselineSignature = CurrentSignature;
            editorHeader.Text("Edit pair");
            btnDelete.IsEnabled(true);
            RefreshSummary();
        }

        private void StartNew(bool askToDiscard)
        {
            if (askToDiscard && !ConfirmDiscardChanges())
                return;

            isSwitchingSelection = true;
            try
            {
                lst.ClearSelection();
            }
            finally
            {
                isSwitchingSelection = false;
            }

            current = null;
            isUpdatingEditor = true;
            try
            {
                txtName.Text = "";
                cmbSource.SelectedIndex = -1;
                cmbTarget.SelectedIndex = -1;
            }
            finally
            {
                isUpdatingEditor = false;
            }

            baselineSignature = CurrentSignature;
            editorHeader.Text("New pair");
            btnDelete.IsEnabled(false);
            RefreshSummary();
        }

        private void ResetEdits()
        {
            if (current != null)
                Edit(current);
            else
                StartNew(askToDiscard: false);
        }

        private bool ConfirmDiscardChanges()
        {
            if (!IsDirty)
                return true;

            string target = current?.Name ?? "the new connection pair";
            return Dialogs.Confirm($"Discard the unsaved changes to '{target}'?", "Unsaved changes");
        }

        private void OnEditorChanged()
        {
            if (isUpdatingEditor)
                return;

            RefreshSummary();
        }

        private void SwapEditorConnections()
        {
            isUpdatingEditor = true;
            try
            {
                Ui.SwapSelections(cmbSource, cmbTarget);
            }
            finally
            {
                isUpdatingEditor = false;
            }

            RefreshSummary();
        }

        private void RefreshSummary()
        {
            var source = SelectedSource;
            var target = SelectedTarget;
            bool validPair = source != null && target != null && source.Id != target.Id;

            if (current != null)
            {
                string displayName = string.IsNullOrWhiteSpace(txtName.Text) ? current.Name : txtName.Text.Trim();
                pairTitle.Text(IsDirty ? $"{displayName} *" : displayName);
            }
            else
            {
                string typedName = (txtName.Text ?? "").Trim();
                pairTitle.Text(typedName.Length > 0 ? typedName : "New connection pair");
            }

            if (Settings.Default.Connections.Count < 2)
            {
                pairRoute.Text("Add at least two saved connections to create a pair and launch comparisons.");
                pairRoute.Foreground(Ui.DimColor);
            }
            else if (validPair)
            {
                pairRoute.Text($"{ConnectionPair.FormatConnectionLabel(source)}  →  {ConnectionPair.FormatConnectionLabel(target)}");
                pairRoute.Foreground(Ui.DimColor);
            }
            else if (source != null && target != null && source.Id == target.Id)
            {
                pairRoute.Text("Source and target must be different connections.");
                pairRoute.Foreground(Ui.WarningColor);
            }
            else if (current != null && !IsDirty && (current.ResolveSource() == null || current.ResolveTarget() == null))
            {
                pairRoute.Text($"One or more connections in this pair were removed ({current.FormatRoute()}). Choose replacements and save.");
                pairRoute.Foreground(Ui.WarningColor);
            }
            else
            {
                pairRoute.Text("Choose a source and a target connection below.");
                pairRoute.Foreground(Ui.DimColor);
            }

            btnCompareSchemas.IsEnabled(validPair);
            btnCompareRows.IsEnabled(validPair);
            btnNewJob.IsEnabled(validPair);
            foreach (var (provider, button) in extensionButtons)
            {
                bool matches = validPair && source.DbProvider == provider && target.DbProvider == provider;
                button.IsVisible = matches;
                button.IsEnabled(matches);
            }

            btnReset.IsEnabled(IsDirty);
            btnDelete.IsEnabled(current != null);
        }

        private void Launch(Action<StoredConnection, StoredConnection> action)
        {
            var source = SelectedSource;
            var target = SelectedTarget;
            if (source == null || target == null || source.Id == target.Id)
                return;

            action?.Invoke(source, target);
        }

        private void LaunchNewJob()
        {
            var source = SelectedSource;
            var target = SelectedTarget;
            if (source == null || target == null || source.Id == target.Id)
                return;

            string suggestedName = (txtName.Text ?? "").Trim();
            if (suggestedName.Length == 0)
                suggestedName = $"{source.Name} → {target.Name}";

            createReplicationJob?.Invoke(source, target, suggestedName);
        }

        private void Save()
        {
            var source = SelectedSource;
            var target = SelectedTarget;
            if (source == null || target == null)
            {
                Dialogs.Show("Select both a source and a target connection.");
                return;
            }
            if (source.Id == target.Id)
            {
                Dialogs.Show("Source and target must be different connections.");
                return;
            }

            string name = (txtName.Text ?? "").Trim();
            if (name.Length == 0)
            {
                name = $"{source.Name} → {target.Name}";
                isUpdatingEditor = true;
                try
                {
                    txtName.Text = name;
                }
                finally
                {
                    isUpdatingEditor = false;
                }
            }

            bool nameTaken = Settings.Default.ConnectionPairs.Any(p =>
                !ReferenceEquals(p, current) && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            if (nameTaken)
            {
                Dialogs.Show($"Another connection pair is already named '{name}'. Use a different name.");
                return;
            }

            if (current == null)
            {
                current = new ConnectionPair();
                Settings.Default.ConnectionPairs.Add(current);
            }

            current.Name = name;
            current.SourceConnectionId = source.Id;
            current.TargetConnectionId = target.Id;
            Settings.Save();

            baselineSignature = CurrentSignature;
            editorHeader.Text("Edit pair");
            RefreshList();
            RefreshSummary();
        }

        private void DeleteCurrent()
        {
            if (current == null)
                return;

            int definitions = current.DataCompareDefaults?.Count ?? 0;
            string message = $"Delete the connection pair '{current.Name}'?" +
                (definitions > 0
                    ? $"\n\nIts {definitions} saved data compare definition(s) are forgotten too. The databases are not changed."
                    : "");

            if (!Dialogs.Confirm(message, "Delete connection pair"))
                return;

            Settings.Default.ConnectionPairs.Remove(current);
            Settings.Save();

            current = null;
            RefreshList();
            SelectFirstOrNew();
        }
    }
}
