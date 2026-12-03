using System;
using System.Linq;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using SimpleDatabaseReplicator.Util;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Manages the saved database connections: a searchable list on the left and the
    /// editor of the selected connection on the right. Changes are kept only on Save.
    /// </summary>
    public class ConnectionsManager : Window
    {
        private readonly ListBox lst = new();
        private readonly TextBox txtSearch = new();
        private readonly ConnectionStringSetup editor = new();
        private readonly Label paneHeader = new();
        private readonly Button btnDelete = new();
        private readonly Button btnNew = new();
        private readonly TextBlock emptyHint = Ui.Hint("No connections yet. Fill in the form and click Save.");

        /// <summary>Editor signature right after loading or resetting; anything else is unsaved.</summary>
        private string baselineSignature = "";
        private bool isSwitchingSelection;

        /// <summary>The connection being edited, or null while adding a new one.</summary>
        private StoredConnection current;
        private StackPanel toolActions;

        public ConnectionsManager(StoredConnection initialConnection = null,
            Action<StoredConnection> compareSchemas = null, Action<StoredConnection> exportDdl = null,
            Action<StoredConnection> compareRows = null)
        {
            lst.ItemTemplate<StoredConnection>(
                ctx => new StackPanel()
                    .Vertical()
                    .Spacing(2)
                    .Children(new Label(), new TextBlock()),
                (element, item, index, context) =>
                {
                    var panel = (StackPanel)element;
                    var children = panel.Children.ToArray();
                    ((Label)children[0]).Text(item.Name).SemiBold();
                    ((TextBlock)children[1]).Text(item.DbProvider?.DisplayName ?? "").Foreground(Ui.DimColor);
                });
            lst.VariableHeightPresenter();
            lst.OnSelectionChanged(_ => ListSelectionChanged());

            txtSearch.Placeholder("Search connections…");
            txtSearch.OnTextChanged(_ => RefreshList());

            btnNew.Content(Ui.WithIcon(Icons.Add, "New"));
            btnNew.OnClick(() => StartNew());

            btnDelete.Content(Ui.WithIcon(Icons.Delete, "Delete"));
            btnDelete.OnClick(() => DeleteCurrent());

            var closeButton = Ui.DialogButton("Close", () => TryClose(), null);
            var saveButton = Ui.DialogButton("Save", () => Save(), Icons.Save).Primary();
            toolActions = new StackPanel().Horizontal().Spacing(8);
            AddTool("Compare schemas", Icons.Compare, compareSchemas);
            AddTool("Export DDL", Icons.Script, exportDdl);
            AddTool("Compare rows", Icons.Eye, compareRows);

            this.Title("Connections")
                .Resizable(900, 600, 760, 480)
                .Content(
                    new DockPanel()
                        .LastChildFill()
                        .Children(
                            Ui.DialogFooter(closeButton, saveButton).DockBottom(),
                            BuildBody()));

            PreviewKeyDown += e =>
            {
                if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    TryClose();
                }
            };

            RefreshList();
            if (initialConnection != null)
            {
                Edit(initialConnection);
                RefreshList();
            }

            // Open on the first connection; only a fresh installation starts on a new one.
            if (current == null)
            {
                if (lst.SelectedItem is StoredConnection first)
                    Edit(first);
                else
                    StartNew(askToDiscard: false);
            }
        }

        private void AddTool(string label, IconTemplate icon, Action<StoredConnection> open)
        {
            if (open == null)
                return;

            toolActions.Children(Ui.DialogButton(label, () =>
            {
                if (current == null || !ConfirmDiscardChanges())
                    return;
                var connection = current;
                Close();
                Application.Current.Dispatcher.BeginInvoke(() => open(connection));
            }, icon, 140));
        }

        private Element BuildBody()
        {
            var listPane = new DockPanel()
                .Spacing(10)
                .Padding(16, 16, 12, 12)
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

            var editorPane = new DockPanel()
                .Spacing(10)
                .Padding(16, 16, 16, 12)
                .Children(
                    paneHeader.SemiBold().DockTop(),
                        toolActions.DockBottom(),
                    Ui.Card(editor.StretchHorizontal()));

            return new Grid()
                .Columns("280,Auto,*")
                .Children(
                    listPane.GridPosition(0, 0),
                    Ui.VerticalRule().GridPosition(0, 1),
                    editorPane.GridPosition(0, 2));
        }

        #region List

        private void RefreshList()
        {
            var filter = (txtSearch.Text ?? "").Trim();
            var connections = Settings.Default.Connections
                .Where(c => filter.Length == 0 || (c.Name ?? "").Contains(filter, StringComparison.OrdinalIgnoreCase))
                .OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            isSwitchingSelection = true;
            try
            {
                lst.ItemsSource = ItemsView.Create(connections, c => c.Name, c => c.Id);

                if (current != null)
                {
                    int index = connections.FindIndex(c => c.Id == current.Id);
                    lst.SelectedIndex = index;
                }
                else if (connections.Count > 0)
                {
                    lst.SelectedIndex = 0;
                }
            }
            finally
            {
                isSwitchingSelection = false;
            }

            emptyHint.IsVisible = connections.Count == 0;
            btnDelete.IsEnabled = current != null;
        }

        private void ListSelectionChanged()
        {
            if (isSwitchingSelection)
                return;

            var selected = lst.SelectedItem as StoredConnection;
            if (selected == null || ReferenceEquals(selected, current))
                return;

            if (!ConfirmDiscardChanges())
            {
                // Keep the editor on the connection the user is still editing.
                isSwitchingSelection = true;
                lst.SelectedItem = current;
                isSwitchingSelection = false;
                return;
            }

            Edit(selected);
        }

        private void Edit(StoredConnection connection)
        {
            current = connection;
            editor.Load(connection);
            baselineSignature = editor.Signature;
            paneHeader.Text("Edit connection");
            toolActions.IsVisible = true;
            btnDelete.IsEnabled(true);
        }

        private void StartNew()
        {
            StartNew(askToDiscard: true);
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
            editor.Reset();
            baselineSignature = editor.Signature;
            paneHeader.Text("New connection");
            toolActions.IsVisible = false;
            btnDelete.IsEnabled(false);
        }

        /// <summary>Asks before dropping unsaved edits. True when it is fine to continue.</summary>
        private bool ConfirmDiscardChanges()
        {
            if (editor.Signature == baselineSignature)
                return true;

            string target = current?.Name ?? "the new connection";
            return Dialogs.Confirm($"Discard the unsaved changes to '{target}'?", "Unsaved changes");
        }

        private void TryClose()
        {
            if (ConfirmDiscardChanges())
                Close();
        }

        #endregion

        #region Save and delete

        private void Save()
        {
            string problem = editor.ValidationError;
            if (problem != null)
            {
                Dialogs.Show(problem);
                return;
            }

            string name = editor.Name;
            bool nameTaken = Settings.Default.Connections.Any(c =>
                !ReferenceEquals(c, current) && string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
            if (nameTaken)
            {
                Dialogs.Show($"Another connection is already named '{name}'. Use a different name.");
                return;
            }

            if (current == null)
            {
                current = new StoredConnection();
                Settings.Default.Connections.Add(current);
            }

            current.Name = name;
            current.DbProvider = editor.DbProvider;
            current.ConnectionString = editor.ConnectionString;
            Settings.Save();

            // Tasks keep their own copy of the connection details: refresh the edited one.
            baselineSignature = editor.Signature;
            paneHeader.Text("Edit connection");
            toolActions.IsVisible = true;
            RefreshList();
        }

        private void DeleteCurrent()
        {
            if (current == null)
                return;

            int usedByTasks = Settings.Default.ReplicationTasks.Count(t =>
                string.Equals(t.SourceConnectionId, current.Id.ToString(), StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t.DestinationConnectionId, current.Id.ToString(), StringComparison.OrdinalIgnoreCase));
            int usedByPairs = Settings.Default.ConnectionPairs.Count(p =>
                p.SourceConnectionId == current.Id || p.TargetConnectionId == current.Id);

            string usage = "";
            if (usedByTasks > 0)
                usage += $"\n\n{usedByTasks} task(s) use this connection and will keep the saved connection details.";
            if (usedByPairs > 0)
                usage += $"\n\n{usedByPairs} connection pair(s) reference this connection.";

            if (!Dialogs.Confirm($"Delete the connection '{current.Name}'?{usage}", "Delete connection"))
                return;

            Settings.Default.Connections.Remove(current);
            Settings.Save();

            current = null;
            RefreshList();

            var first = lst.SelectedItem as StoredConnection;
            if (first != null)
                Edit(first);
            else
                StartNew();
        }

        #endregion
    }
}
