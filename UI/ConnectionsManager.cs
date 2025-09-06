using System;
using System.Linq;
using System.Windows.Forms;
using SimpleDatabaseReplicator.Util;

namespace SimpleDatabaseReplicator.UI
{
    public partial class ConnectionsManager : Form
    {
        public ConnectionsManager()
        {
            InitializeComponent();
            editor.ShowManageButton = false;

            Load += (_, __) => RefreshList();
            lst.SelectedIndexChanged += Lst_SelectedIndexChanged;
            btnAdd.Click += BtnAdd_Click;
            btnUpdate.Click += BtnUpdate_Click;
            btnRemove.Click += BtnRemove_Click;
            btnClose.Click += (_, __) => Close();
        }

        private void RefreshList()
        {
            lst.Items.Clear();
            foreach (var c in Settings.Default.Connections.OrderBy(c => c.Name))
                lst.Items.Add(c);
        }

        private void Lst_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (lst.SelectedItem is StoredConnection sc)
            {
                txtName.Text = sc.Name;
                editor.DbProvider = sc.DbProvider;
                editor.ConnectionString = sc.ConnectionString;
            }
        }

        private void BtnAdd_Click(object sender, EventArgs e)
        {
            var name = (txtName.Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                MessageBox.Show(this, "Please provide a connection name.");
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

        private void BtnUpdate_Click(object sender, EventArgs e)
        {
            if (lst.SelectedItem is StoredConnection sc)
            {
                var name = (txtName.Text ?? "").Trim();
                if (string.IsNullOrWhiteSpace(name))
                {
                    MessageBox.Show(this, "Please provide a connection name.");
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

        private void BtnRemove_Click(object sender, EventArgs e)
        {
            if (lst.SelectedItem is StoredConnection sc)
            {
                var confirm = MessageBox.Show(this, $"Remove connection '{sc.Name}'?", "Confirm", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (confirm == DialogResult.Yes)
                {
                    Settings.Default.Connections.Remove(sc);
                    Settings.Save();
                    RefreshList();
                }
            }
        }

        private void SelectItem(StoredConnection sc)
        {
            for (int i = 0; i < lst.Items.Count; i++)
            {
                if (lst.Items[i] is StoredConnection v && v.Id == sc.Id)
                {
                    lst.SelectedIndex = i;
                    break;
                }
            }
        }
    }
}
