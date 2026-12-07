using System.Linq;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using SimpleDatabaseReplicator.Util;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Lists every saved data compare definition: the tables of the jobs and the defaults
    /// of the connection pairs. A chosen definition opens in a new window; a saved one can
    /// be forgotten from here.
    /// </summary>
    public class DataCompareOpenDialog : Window
    {
        /// <summary>The definition chosen with Open; null when the dialog was just closed.</summary>
        public SavedDataCompare Opened { get; private set; }

        private readonly GridView grid = new();
        private readonly Label countLabel = new();
        private readonly Button btnDelete = new();

        public DataCompareOpenDialog()
        {
            var closeButton = Ui.DialogButton("Close", () => Close(), null);
            btnDelete.Content(Ui.WithIcon(Icons.Delete, "Delete"));
            btnDelete.OnClick(DeleteSelected);
            var openButton = Ui.DialogButton("Open", OpenSelected, Icons.Eye).Primary();

            grid.Columns(
                new GridViewColumn<SavedDataCompare>()
                    .Header("Saved in")
                    .Width(120)
                    .Text(d => d.Location),
                new GridViewColumn<SavedDataCompare>()
                    .Header("Job / connection pair")
                    .StarWidth(2)
                    .Text(d => d.OwnerName),
                new GridViewColumn<SavedDataCompare>()
                    .Header("Table")
                    .StarWidth(2)
                    .Text(d => d.Table.FormattedTableName ?? d.Table.TableName ?? ""),
                new GridViewColumn<SavedDataCompare>()
                    .Header("Mode")
                    .Width(110)
                    .Text(d => d.ModeText));
            grid.SelectionChanged += _ => UpdateButtons();
            grid.ItemDoubleClicked += _ => OpenSelected();

            var header = Ui.SectionHeader("Saved data compare definitions", countLabel);

            this.Title("Open data compare")
                .Resizable(820, 520, 640, 360)
                .StartCenterScreen()
                .Content(
                    new DockPanel()
                        .LastChildFill()
                        .Padding(16)
                        .Spacing(10)
                        .Children(
                            header.DockTop(),
                            new DockPanel()
                                .Spacing(8)
                                .Children(btnDelete.DockLeft(), grid),
                            Ui.DialogFooter(closeButton, openButton).DockBottom()));

            Ui.UseDialogKeys(this, OpenSelected);
            RefreshList();
        }

        private SavedDataCompare Selected => grid.SelectedItem as SavedDataCompare;

        private void RefreshList()
        {
            var saved = DataCompareStore.ListSaved();
            grid.ItemsSource = ItemsView.Create(saved, d => d.Table.FormattedTableName, d => saved.IndexOf(d));
            countLabel.Text(saved.Count == 0 ? "None yet" : $"{saved.Count} saved");
            UpdateButtons();
        }

        private void UpdateButtons()
        {
            btnDelete.IsEnabled(Selected != null);
        }

        private void OpenSelected()
        {
            if (Selected == null)
                return;
            Opened = Selected;
            Close();
        }

        private void DeleteSelected()
        {
            var selected = Selected;
            if (selected == null)
                return;

            if (selected.Task != null && DataCompareHost.IsEditingJob?.Invoke(selected.Task.Uid) == true)
            {
                Dialogs.ShowWarning("Close the job editor before deleting its saved comparison.", "Delete saved definition");
                return;
            }

            string table = selected.Table.FormattedTableName ?? selected.Table.TableName;
            bool deleted = Dialogs.Confirm(
                $"Forget the saved data compare of {table}?\n\n" +
                $"It is kept by the {selected.Location.ToLowerInvariant()} '{selected.OwnerName}'. " +
                "The databases are not changed.",
                "Delete saved definition");
            if (!deleted)
                return;

            DataCompareStore.Delete(selected);
            RefreshList();
        }
    }
}
