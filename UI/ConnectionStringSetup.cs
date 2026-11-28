using System;
using FirebirdSql.Data.FirebirdClient;
using Microsoft.Data.SqlClient;
using MySql.Data.MySqlClient;
using Npgsql;
using SimpleDatabaseReplicator.DB;
using SimpleDatabaseReplicator.SQL.Databases;
using SimpleDatabaseReplicator.Util;
using System.Collections.Generic;
using System.Data.Common;
using System.Data.SQLite;
using System.Linq;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Composite editor for a database connection: saved-connection selector, provider selector,
    /// host/port/user/password/database fields and the resulting connection string.
    /// </summary>
    public class ConnectionStringSetup : UserControl
    {
        private bool doNotUpdateConnectionString = false;
        private bool doNotChangeSavedSelection = false;

        private readonly ComboBox cbSaved = new();
        private readonly ComboBox cbProvider = new();
        private readonly TextBox tbHost = new();
        private readonly TextBox tbPort = new();
        private readonly TextBox tbUsername = new();
        private readonly TextBox tbPassword = new();
        private readonly TextBox tbDatabase = new();
        private readonly TextBox tbConnectionString = new();
        private readonly Button btnManage = new();

        private sealed class SavedConnectionItem
        {
            public Guid Id;
            public string Text;

            public SavedConnectionItem(Guid id, string text)
            {
                Id = id;
                Text = text;
            }
        }

        public Guid? SelectedConnectionGuid { get; private set; }

        public bool ShowManageButton
        {
            get => btnManage.IsVisible;
            set => btnManage.IsVisible(value);
        }

        public void SetSelectedConnection(Guid? id)
        {
            SelectedConnectionGuid = id;
            ReloadSavedConnections();
        }

        public ConnectionStringSetup()
        {
            cbProvider.StretchHorizontal()
                .OnSelectionChanged(_ => CbProvider_SelectedIndexChanged());
            cbSaved.StretchHorizontal()
                .OnSelectionChanged(_ => CbSaved_SelectedIndexChanged());

            tbHost.StretchHorizontal().OnTextChanged(_ => UpdateConnectionString());
            tbPort.StretchHorizontal().OnTextChanged(_ => UpdateConnectionString());
            tbUsername.StretchHorizontal().OnTextChanged(_ => UpdateConnectionString());
            tbPassword.StretchHorizontal().OnTextChanged(_ => UpdateConnectionString());
            tbDatabase.StretchHorizontal().OnTextChanged(_ => UpdateConnectionString());
            tbConnectionString.StretchHorizontal();

            btnManage.Content("_Manage connections...")
                .OnClick(BtnManage_Click);

            InitializeProviders();
            ReloadSavedConnections();

            Content = BuildLayout();
        }

        private UIElement BuildLayout()
        {
            return new Grid()
                .Columns("Auto,*")
                .Rows("Auto,Auto,Auto,Auto,Auto,Auto,Auto,Auto,Auto,Auto,Auto,Auto,*")
                .Spacing(6)
                .Padding(8)
                .Children(
                    new Label().Text("Saved:").GridPosition(0, 0).CenterVertical(),
                    new DockPanel().Spacing(6).GridPosition(0, 1)
                        .Children(cbSaved, btnManage.DockRight()),

                    new Label().Text("Provider:").GridPosition(1, 0).CenterVertical(),
                    cbProvider.GridPosition(1, 1),

                    new Label().Text("Host:").GridPosition(2, 0).CenterVertical(),
                    tbHost.GridPosition(2, 1),

                    new Label().Text("Port:").GridPosition(3, 0).CenterVertical(),
                    tbPort.GridPosition(3, 1),

                    new Label().Text("Username:").GridPosition(4, 0).CenterVertical(),
                    tbUsername.GridPosition(4, 1),

                    new Label().Text("Password:").GridPosition(5, 0).CenterVertical(),
                    tbPassword.GridPosition(5, 1),

                    new Label().Text("Database:").GridPosition(6, 0).CenterVertical(),
                    tbDatabase.GridPosition(6, 1),

                    new Label().Text("Connection string:").GridPosition(7, 0).CenterVertical(),
                    tbConnectionString.GridPosition(7, 1),

                    new Button().Content("_Test connection")
                        .GridPosition(8, 0, 1, 2)
                        .OnClick(BtnTest_Click)
                );
        }

        public void ReloadSavedConnections()
        {
            doNotChangeSavedSelection = true;
            try
            {
                var items = new List<SavedConnectionItem>
                {
                    new(Guid.Empty, "Custom")
                };
                items.AddRange(Settings.Default.Connections
                    .OrderBy(c => c.Name)
                    .Select(c => new SavedConnectionItem(c.Id, c.Name)));

                cbSaved.ItemsSource = ItemsView.Create(items, i => i.Text);

                if (SelectedConnectionGuid.HasValue)
                {
                    for (int i = 0; i < items.Count; i++)
                    {
                        if (items[i].Id == SelectedConnectionGuid.Value)
                        {
                            cbSaved.SelectedIndex = i;
                            break;
                        }
                    }
                }
                else
                {
                    cbSaved.SelectedIndex = items.Count > 0 ? 0 : -1;
                }
            }
            finally
            {
                doNotChangeSavedSelection = false;
            }
        }

        private void BtnManage_Click()
        {
            var frm = new ConnectionsManager();
            frm.ShowDialog(Dialogs.ActiveWindow());
            ReloadSavedConnections();
        }

        private void CbSaved_SelectedIndexChanged()
        {
            if (doNotChangeSavedSelection) return;

            if (cbSaved.SelectedItem is SavedConnectionItem item)
            {
                if (item.Id == Guid.Empty)
                {
                    SelectedConnectionGuid = null;
                    return;
                }

                var conn = Settings.Default.Connections.FirstOrDefault(c => c.Id == item.Id);
                if (conn != null)
                {
                    SelectedConnectionGuid = conn.Id;
                    doNotUpdateConnectionString = true;
                    try
                    {
                        DbProvider = conn.DbProvider;
                        ConnectionString = conn.ConnectionString;
                    }
                    finally
                    {
                        doNotUpdateConnectionString = false;
                    }
                }
            }
        }

        private void InitializeProviders()
        {
            cbProvider.ItemsSource = ItemsView.Create(DbTypeEnum.ListSorted.ToList(), d => d.ToString());
        }

        private void CbProvider_SelectedIndexChanged()
        {
            UpdateConnectionString();
        }

        private void UpdateConnectionString(object sender = null, EventArgs e = null)
        {
            if (doNotUpdateConnectionString)
                return;

            DbTypeEnum dbType = cbProvider.SelectedItem as DbTypeEnum;

            if (dbType is null)
            {
                return;
            }

            int port = 0;
            if (int.TryParse(tbPort.Text, out int parsedPort))
            {
                port = parsedPort;
            }

            var builder = dbType.DbConnectionStringFactory.Invoke();
            if (builder is SqlConnectionStringBuilder csb)
            {
                csb.DataSource = tbHost.Text;
                csb.UserID = tbUsername.Text;
                csb.Password = tbPassword.Text;
                csb.InitialCatalog = tbDatabase.Text;
            }
            else if (builder is NpgsqlConnectionStringBuilder csb2)
            {
                csb2.Host = tbHost.Text;
                csb2.Username = tbUsername.Text;
                csb2.Password = tbPassword.Text;
                csb2.Database = tbDatabase.Text;
                csb2.Port = port > 0 ? port : 5432;
            }
            else if (builder is FbConnectionStringBuilder csb3)
            {
                csb3.DataSource = tbHost.Text;
                csb3.UserID = tbUsername.Text;
                csb3.Password = tbPassword.Text;
                csb3.Database = tbDatabase.Text;
                csb3.Port = port > 0 ? port : 3050;
            }
            else if (builder is MySqlConnectionStringBuilder csb4)
            {
                csb4.Server = tbHost.Text;
                csb4.UserID = tbUsername.Text;
                csb4.Password = tbPassword.Text;
                csb4.Database = tbDatabase.Text;
                csb4.Port = (uint)port;
            }
            else if (builder is SQLiteConnectionStringBuilder csb5)
            {
                csb5.DataSource = tbDatabase.Text;
            }
            else
            {
                throw new NotImplementedException("Provider not implemented");
            }

            tbConnectionString.Text = builder.ConnectionString;
            if (!doNotChangeSavedSelection)
            {
                SelectedConnectionGuid = null;
                if (cbSaved.SelectedIndex != 0 && cbSaved.SelectedIndex >= 0)
                    cbSaved.SelectedIndex = 0;
            }
        }

        private void BtnTest_Click()
        {
            try
            {
                if (cbProvider.SelectedItem is null)
                    return;

                using (DbCon db = TestCreatingDbConnection(ConnectionString, cbProvider.SelectedItem as DbTypeEnum))
                {
                    Dialogs.Show("Connected successfully");
                }
            }
            catch (Exception ex)
            {
                Dialogs.ShowError(ex);
            }
        }

        public string ConnectionString
        {
            get
            {
                return tbConnectionString.Text;
            }
            set
            {
                tbConnectionString.Text = value;
                ParseConnectionString(value);
            }
        }

        public DbTypeEnum DbProvider
        {
            get { return cbProvider.SelectedItem as DbTypeEnum; }
            set
            {
                var list = DbTypeEnum.ListSorted.ToList();
                for (int i = 0; i < list.Count; i++)
                {
                    if (ReferenceEquals(list[i], value))
                    {
                        cbProvider.SelectedIndex = i;
                        return;
                    }
                }
            }
        }

        private DbCon TestCreatingDbConnection(string connString, DbTypeEnum dbTypeSupported)
        {
            return DbCon.Create(connString, dbTypeSupported);
        }

        private void ParseConnectionString(string connectionString)
        {
            try
            {
                doNotUpdateConnectionString = true;

                DbTypeEnum dbType = cbProvider.SelectedItem as DbTypeEnum;

                if (dbType is null)
                {
                    return;
                }

                var builder = dbType.DbConnectionStringFactory.Invoke();
                builder.ConnectionString = connectionString;

                if (builder is SqlConnectionStringBuilder csb)
                {
                    tbHost.Text = csb.DataSource;
                    tbUsername.Text = csb.UserID;
                    tbPassword.Text = csb.Password;
                    tbDatabase.Text = csb.InitialCatalog;
                }
                else if (builder is NpgsqlConnectionStringBuilder csb2)
                {
                    tbHost.Text = csb2.Host;
                    tbUsername.Text = csb2.Username;
                    tbPassword.Text = csb2.Password;
                    tbDatabase.Text = csb2.Database;
                    tbPort.Text = csb2.Port.ToString();
                }
                else if (builder is FbConnectionStringBuilder csb3)
                {
                    tbHost.Text = csb3.DataSource;
                    tbUsername.Text = csb3.UserID;
                    tbPassword.Text = csb3.Password;
                    tbDatabase.Text = csb3.Database;
                    tbPort.Text = csb3.Port.ToString();
                }
                else if (builder is MySqlConnectionStringBuilder csb4)
                {
                    tbHost.Text = csb4.Server;
                    tbUsername.Text = csb4.UserID;
                    tbPassword.Text = csb4.Password;
                    tbDatabase.Text = csb4.Database;
                    tbPort.Text = csb4.Port.ToString();
                }
                else if (builder is SQLiteConnectionStringBuilder csb5)
                {
                    tbDatabase.Text = csb5.DataSource;
                }
                else
                {
                    throw new NotImplementedException("Provider not implemented");
                }
            }
            catch (Exception ex)
            {
                Dialogs.ShowError(ex);
            }
            finally
            {
                doNotUpdateConnectionString = false;
            }
        }
    }
}
