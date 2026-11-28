using System;
using System.Linq;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using SimpleDatabaseReplicator.Util;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Manages the saved database connections: list, add, update and remove.
    /// </summary>
    public class ConnectionsManager : Window
    {
        private readonly ListBox lst = new();
        private readonly TextBox txtName = new();
        private readonly Button btnAdd = new();
        private readonly Button btnUpdate = new();
        private readonly Button btnRemove = new();
        private readonly Button btnClose = new();
        private readonly ConnectionStringSetup editor = new();

        public ConnectionsManager()
        {
            editor.ShowManageButton = false;

            lst.StretchHorizontal()
                .OnSelectionChanged(_ => Lst_SelectedIndexChanged());

            btnAdd.Content("_Add").Width(110).OnClick(BtnAdd_Click);
            btnUpdate.Content("_Update").Width(110).OnClick(BtnUpdate_Click);
            btnRemove.Content("_Remove").Width(110).OnClick(BtnRemove_Click);
            btnClose.Content("_Close").Width(110).OnClick(Close);

            txtName.StretchHorizontal();

            this.Title("Connections")
                .Resizable(720, 520, 560, 420)
                .StartCenterScreen()
                .Content(
                    new DockPanel()
                        .Padding(10)
                        .Spacing(8)
                        .LastChildFill()
                        .Children(
                            new StackPanel()
                                .Horizontal()
                                .Spacing(8)
                                .DockBottom()
                                .CenterHorizontal()
                                .Children(btnAdd, btnUpdate, btnRemove, btnClose),

                            new SplitPanel()
                                .First(
                                    new DockPanel()
                                        .Spacing(8)
                                        .Children(
                                            txtName.DockTop(),
                                            lst.StretchHorizontal()))
                                .Second(editor)
                                .FirstLength(GridLength.Pixels(220))));

            RefreshList();

            this.OnLoaded(() => RefreshList());
        }

        private void RefreshList()
        {
            var connections = Settings.Default.Connections.OrderBy(c => c.Name).ToList();
            lst.ItemsSource = ItemsView.Create(connections, c => c.Name);

            if (lst.SelectedIndex < 0 && connections.Count > 0)
            {
                lst.SelectedIndex = 0;
            }
        }

        private void Lst_SelectedIndexChanged()
        {
            if (lst.SelectedItem is StoredConnection sc)
            {
                txtName.Text = sc.Name;
                editor.DbProvider = sc.DbProvider;
                editor.ConnectionString = sc.ConnectionString;
            }
        }

        private void BtnAdd_Click()
        {
            var name = (txtName.Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                Dialogs.Show("Please provide a connection name.");
                return;
            }
            var sc = new StoredConnection
            {
                Name = name,
                DbProvider = editor.DbProvider,
                ConnectionString = editor.ConnectionString
            };
            Settings.Default.Connections.Add(sc);
            Settings.Save();
            RefreshList();
            SelectItem(sc);
        }

        private void BtnUpdate_Click()
        {
            if (lst.SelectedItem is StoredConnection sc)
            {
                var name = (txtName.Text ?? "").Trim();
                if (string.IsNullOrWhiteSpace(name))
                {
                    Dialogs.Show("Please provide a connection name.");
                    return;
                }
                sc.Name = name;
                sc.DbProvider = editor.DbProvider;
                sc.ConnectionString = editor.ConnectionString;
                Settings.Save();
                RefreshList();
                SelectItem(sc);
            }
        }

        private void BtnRemove_Click()
        {
            if (lst.SelectedItem is StoredConnection sc)
            {
                if (!Dialogs.Confirm($"Remove connection '{sc.Name}'?"))
                {
                    return;
                }
                Settings.Default.Connections.Remove(sc);
                Settings.Save();
                RefreshList();
            }
        }

        private void SelectItem(StoredConnection sc)
        {
            var view = lst.ItemsSource as IItemsView;
            if (view == null)
                return;
            for (int i = 0; i < view.Count; i++)
            {
                if (view.GetItem(i) is StoredConnection v && v.Id == sc.Id)
                {
                    lst.SelectedIndex = i;
                    break;
                }
            }
        }
    }
}
