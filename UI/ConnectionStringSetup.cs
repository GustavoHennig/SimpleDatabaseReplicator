using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using FirebirdSql.Data.FirebirdClient;
using Microsoft.Data.SqlClient;
using MySql.Data.MySqlClient;
using Npgsql;
using SimpleDatabaseReplicator.DB;
using SimpleDatabaseReplicator.SQL.Databases;
using SimpleDatabaseReplicator.Util;
using System.Data.SQLite;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Form editor for one database connection: name, provider, the provider specific
    /// fields (server or file), the resulting connection string and a connection test.
    /// </summary>
    public class ConnectionStringSetup : UserControl
    {
        private enum FieldKind
        {
            /// <summary>Host, port, credentials and database.</summary>
            Server,

            /// <summary>A single database file.</summary>
            File,

            /// <summary>Only the raw connection string is edited.</summary>
            Raw
        }

        private static readonly Dictionary<string, int> DefaultPorts = new Dictionary<string, int>
        {
            [nameof(DbTypeEnum.SqlServer)] = 1433,
            [nameof(DbTypeEnum.Postgres)] = 5432,
            [nameof(DbTypeEnum.MySql)] = 3306,
            [nameof(DbTypeEnum.Firebird)] = 3050,
        };

        private static readonly Dictionary<string, string> ProviderNotes = new Dictionary<string, string>
        {
            [nameof(DbTypeEnum.Oracle)] = "Not available in this build: no Oracle driver is bundled with the application.",
            [nameof(DbTypeEnum.Access)] = "Requires the Microsoft Access Database Engine installed on this machine.",
        };

        /// <summary>Suppresses rebuilding the connection string while the fields are being filled.</summary>
        private bool isFillingFields;

        private readonly TextBox tbName = new();
        private readonly ComboBox cbProvider = new();
        private readonly TextBox tbHost = new();
        private readonly TextBox tbPort = new();
        private readonly TextBox tbUsername = new();
        private readonly PasswordBox tbPassword = new();
        private readonly TextBox tbDatabase = new();
        private readonly MultiLineTextBox tbConnectionString = new();
        private readonly Button btnTest = new();
        private readonly Label testStatus = new();

        public ConnectionStringSetup()
        {
            tbName.Placeholder("e.g. Production PostgreSQL");
            tbHost.Placeholder("localhost");
            tbUsername.Placeholder("user");
            tbPassword.PasswordChar = '●';
            tbConnectionString.Wrap(true);

            cbProvider.Items(DbTypeEnum.ListSorted.ToList(), d => d.DisplayName);
            cbProvider.Placeholder("Select the database engine…");
            cbProvider.OnSelectionChanged(_ => ProviderChanged());

            foreach (var field in new[] { tbHost, tbPort, tbUsername, tbDatabase })
                field.OnTextChanged(_ => UpdateConnectionString());
            tbPassword.PasswordChanged += () => UpdateConnectionString();

            // A connection string typed or pasted directly is parsed back into the fields.
            tbConnectionString.LostFocus += () => ParseConnectionString(tbConnectionString.Text);

            btnTest.Content(Ui.WithIcon(Icons.Plug, "Test connection"));
            btnTest.OnClick(() => _ = TestConnectionAsync());

            Reset();
        }

        #region Values

        public string Name
        {
            get => (tbName.Text ?? "").Trim();
            set => tbName.Text(value ?? "");
        }

        public DbTypeEnum DbProvider
        {
            get => cbProvider.SelectedItem as DbTypeEnum;
            set
            {
                int index = -1;
                var list = DbTypeEnum.ListSorted.ToList();
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].Name == value?.Name)
                    {
                        index = i;
                        break;
                    }
                }
                cbProvider.SelectedIndex = index;
            }
        }

        public string ConnectionString
        {
            get => (tbConnectionString.Text ?? "").Trim();
            set
            {
                tbConnectionString.Text(value ?? "");
                ParseConnectionString(value);
            }
        }

        /// <summary>Snapshot of every editable value, used to detect unsaved changes.</summary>
        public string Signature => $"{Name}|{DbProvider?.Name}|{ConnectionString}";

        /// <summary>Clears the form for a new connection.</summary>
        public void Reset()
        {
            isFillingFields = true;
            try
            {
                tbName.Text("");
                cbProvider.SelectedIndex = -1;
                cbProvider.Tag = null;
                ClearFields();
                tbConnectionString.Text("");
            }
            finally
            {
                isFillingFields = false;
            }

            Content = BuildLayout(FieldKind.Server);
            SetTestStatus("", Ui.DimColor);
        }

        /// <summary>Fills the form with a saved connection.</summary>
        public void Load(StoredConnection connection)
        {
            isFillingFields = true;
            try
            {
                tbName.Text(connection.Name ?? "");
                ClearFields();
                cbProvider.SelectedIndex = -1;
                DbProvider = connection.DbProvider;
                cbProvider.Tag = DbProvider?.Name;
                tbConnectionString.Text(connection.ConnectionString ?? "");
            }
            finally
            {
                isFillingFields = false;
            }

            // Fills the provider specific fields from the saved string (skipped while filling).
            ParseConnectionString(connection.ConnectionString);
            Content = BuildLayout(KindOf(DbProvider));
            SetTestStatus("", Ui.DimColor);
        }

        /// <summary>First problem that prevents saving the form, or null when it is valid.</summary>
        public string ValidationError
        {
            get
            {
                if (Name.Length == 0)
                    return "Give the connection a name.";
                if (DbProvider == null)
                    return "Select the database engine.";
                if (ConnectionString.Length == 0)
                    return "Fill the connection fields (or the connection string).";
                return null;
            }
        }

        private void ClearFields()
        {
            tbHost.Text("");
            tbPort.Text("");
            tbUsername.Text("");
            tbPassword.Password = "";
            tbDatabase.Text("");
        }

        #endregion

        #region Layout

        private static FieldKind KindOf(DbTypeEnum provider)
        {
            if (provider == null)
                return FieldKind.Server;
            if (provider == DbTypeEnum.Sqlite || provider == DbTypeEnum.Access)
                return FieldKind.File;
            if (provider == DbTypeEnum.Oracle)
                return FieldKind.Raw;
            return FieldKind.Server;
        }

        private static Element Field(string caption, UIElement control)
        {
            return new StackPanel()
                .Vertical()
                .Spacing(4)
                .Children(Ui.Caption(caption), control);
        }

        private Element BuildLayout(FieldKind kind)
        {
            var browse = new Button();
            browse.Content(Ui.WithIcon(Icons.Folder, "Browse…"));
            browse.OnClick(BrowseDatabaseFile);

            var form = new Grid()
                .Columns("*,*")
                .Spacing(12)
                .Children(
                    Field("Name", tbName.StretchHorizontal()).GridPosition(0, 0),
                    Field("Database engine", cbProvider.StretchHorizontal()).GridPosition(0, 1));

            int row = 1;
            if (kind == FieldKind.Server)
            {
                form.Children(
                    Field("Host", tbHost.StretchHorizontal()).GridPosition(row, 0),
                    Field("Port", tbPort.StretchHorizontal()).GridPosition(row, 1),
                    Field("User name", tbUsername.StretchHorizontal()).GridPosition(row + 1, 0),
                    Field("Password", tbPassword.StretchHorizontal()).GridPosition(row + 1, 1),
                    Field("Database", tbDatabase.StretchHorizontal()).GridPosition(row + 2, 0, 1, 2));
                row += 3;
            }
            else if (kind == FieldKind.File)
            {
                var picker = new Grid()
                    .Columns("*,Auto")
                    .Spacing(8)
                    .Children(tbDatabase.StretchHorizontal().GridPosition(0, 0), browse.GridPosition(0, 1));
                form.Children(Field("Database file", picker).GridPosition(row, 0, 1, 2));
                row++;
            }

            form.Children(
                Field("Connection string", tbConnectionString.StretchHorizontal().Height(56)).GridPosition(row, 0, 1, 2));
            row++;

            form.Children(
                new StackPanel()
                    .Horizontal()
                    .Spacing(10)
                    .Children(btnTest.CenterVertical(), testStatus.TextWrapping(TextWrapping.Wrap).CenterVertical())
                    .GridPosition(row, 0, 1, 2));
            row++;

            if (DbProvider != null && ProviderNotes.TryGetValue(DbProvider.Name, out var note))
            {
                var noteBlock = Ui.Hint(note);
                noteBlock.Foreground(Ui.WarningColor);
                form.Children(noteBlock.GridPosition(row, 0, 1, 2));
                row++;
            }

            form.Rows(string.Join(",", Enumerable.Repeat("Auto", row)));
            return form;
        }

        #endregion

        #region Field to connection string

        private void ProviderChanged()
        {
            if (isFillingFields)
                return;

            // Carry the default port over when the user did not type a custom one.
            string previousProvider = cbProvider.Tag as string;
            if (DefaultPorts.TryGetValue(previousProvider ?? "", out int previousDefault)
                && (tbPort.Text ?? "").Trim() == previousDefault.ToString())
            {
                tbPort.Text("");
            }
            cbProvider.Tag = DbProvider?.Name;

            if (DbProvider != null && DefaultPorts.TryGetValue(DbProvider.Name, out int defaultPort)
                && (tbPort.Text ?? "").Trim().Length == 0)
            {
                isFillingFields = true;
                tbPort.Text(defaultPort.ToString());
                isFillingFields = false;
            }

            Content = BuildLayout(KindOf(DbProvider));
            SetTestStatus("", Ui.DimColor);
            UpdateConnectionString();
        }

        private void UpdateConnectionString()
        {
            if (isFillingFields)
                return;

            var provider = DbProvider;
            if (provider == null)
                return;

            var kind = KindOf(provider);
            if (kind == FieldKind.Raw)
                return;

            int.TryParse(tbPort.Text, out int port);
            string host = tbHost.Text ?? "";
            string user = tbUsername.Text ?? "";
            string password = tbPassword.Password ?? "";
            string database = tbDatabase.Text ?? "";

            DbConnectionStringBuilder builder;
            try
            {
                builder = provider.DbConnectionStringFactory.Invoke();
                switch (builder)
                {
                    case SqlConnectionStringBuilder sqlServer:
                        sqlServer.DataSource = host;
                        sqlServer.UserID = user;
                        sqlServer.Password = password;
                        sqlServer.InitialCatalog = database;
                        break;
                    case NpgsqlConnectionStringBuilder postgres:
                        postgres.Host = host;
                        postgres.Username = user;
                        postgres.Password = password;
                        postgres.Database = database;
                        postgres.Port = port > 0 ? port : 5432;
                        break;
                    case FbConnectionStringBuilder firebird:
                        firebird.DataSource = host;
                        firebird.UserID = user;
                        firebird.Password = password;
                        firebird.Database = database;
                        firebird.Port = port > 0 ? port : 3050;
                        break;
                    case MySqlConnectionStringBuilder mySql:
                        mySql.Server = host;
                        mySql.UserID = user;
                        mySql.Password = password;
                        mySql.Database = database;
                        mySql.Port = port > 0 ? (uint)port : 3306u;
                        break;
                    case SQLiteConnectionStringBuilder sqlite:
                        sqlite.DataSource = database;
                        break;
                    default:
                        // Other file based providers (Access through OleDb): a data source path.
                        builder["Data Source"] = database;
                        break;
                }
            }
            catch (Exception)
            {
                // Partially typed values (e.g. an out of range port) are not an error while typing.
                return;
            }

            isFillingFields = true;
            try
            {
                tbConnectionString.Text(builder.ConnectionString);
            }
            finally
            {
                isFillingFields = false;
            }
        }

        private void ParseConnectionString(string connectionString)
        {
            if (isFillingFields)
                return;

            var provider = DbProvider;
            if (provider == null || string.IsNullOrWhiteSpace(connectionString))
                return;

            try
            {
                isFillingFields = true;

                var builder = provider.DbConnectionStringFactory.Invoke();
                builder.ConnectionString = connectionString;

                switch (builder)
                {
                    case SqlConnectionStringBuilder sqlServer:
                        tbHost.Text(sqlServer.DataSource);
                        tbUsername.Text(sqlServer.UserID);
                        tbPassword.Password = sqlServer.Password;
                        tbDatabase.Text(sqlServer.InitialCatalog);
                        tbPort.Text("");
                        break;
                    case NpgsqlConnectionStringBuilder postgres:
                        Fill(postgres.Host, postgres.Username, postgres.Password, postgres.Database, postgres.Port);
                        break;
                    case FbConnectionStringBuilder firebird:
                        Fill(firebird.DataSource, firebird.UserID, firebird.Password, firebird.Database, firebird.Port);
                        break;
                    case MySqlConnectionStringBuilder mySql:
                        Fill(mySql.Server, mySql.UserID, mySql.Password, mySql.Database, mySql.Port);
                        break;
                    case SQLiteConnectionStringBuilder sqlite:
                        ClearFields();
                        tbDatabase.Text(sqlite.DataSource);
                        break;
                    default:
                        ClearFields();
                        if (builder.ContainsKey("Data Source"))
                            tbDatabase.Text(Convert.ToString(builder["Data Source"]));
                        break;
                }
            }
            catch (Exception)
            {
                // A connection string the provider cannot parse is kept as typed.
            }
            finally
            {
                isFillingFields = false;
            }
        }

        private void Fill(string host, string user, string password, string database, object port)
        {
            ClearFields();
            tbHost.Text(host);
            tbUsername.Text(user);
            tbPassword.Password = password;
            tbDatabase.Text(database);
            tbPort.Text(port == null ? "" : Convert.ToString(port));
        }

        private void BrowseDatabaseFile()
        {
            bool isAccess = DbProvider == DbTypeEnum.Access;
            var filter = new FileFilter(
                isAccess ? "Access database (*.mdb, *.accdb)" : "SQLite database (*.db, *.sqlite, *.sqlite3)",
                isAccess ? "*.mdb;*.accdb" : "*.db;*.sqlite;*.sqlite3");

            var file = FileDialog.OpenFile(new OpenFileDialogOptions
            {
                Title = "Select the database file",
                Filters = new[] { filter, new FileFilter("All files (*.*)", "*.*") }
            });

            if (file == null)
                return;

            isFillingFields = true;
            try
            {
                tbDatabase.Text(file);
            }
            finally
            {
                isFillingFields = false;
            }
            UpdateConnectionString();
        }

        #endregion

        #region Connection test

        private void SetTestStatus(string text, Color color)
        {
            testStatus.Text(text);
            testStatus.Foreground(color);
        }

        /// <summary>Opens a real connection on a worker thread and reports the outcome inline.</summary>
        private async Task TestConnectionAsync()
        {
            var provider = DbProvider;
            var connectionString = ConnectionString;
            if (provider == null || connectionString.Length == 0)
            {
                SetTestStatus("Fill the connection fields first.", Ui.WarningColor);
                return;
            }

            btnTest.IsEnabled(false);
            SetTestStatus("Connecting…", Ui.DimColor);

            var stopwatch = Stopwatch.StartNew();
            var result = await Task.Run(() =>
            {
                try
                {
                    using var db = DbCon.Create(new DbConnectionInfo(connectionString, provider));
                    return (ok: true, message: (string)null);
                }
                catch (Exception ex)
                {
                    return (ok: false, message: ex.Message);
                }
            });

            btnTest.IsEnabled(true);
            if (result.ok)
                SetTestStatus($"Connected in {stopwatch.ElapsedMilliseconds} ms.", Ui.SuccessColor);
            else
                SetTestStatus("Failed: " + result.message, Ui.ErrorColor);
        }

        #endregion
    }
}
