using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using SimpleDatabaseReplicator.PgLogical;

namespace SimpleDatabaseReplicator.Util
{
    public class Settings
    {
        private const string SettingsFileName = "settings.json";

        public static string SettingsFile = "";

        public static Settings Default = new Settings();

        static Settings()
        {
            SettingsFile = ResolveSettingsFilePath();
        }

        /// <summary>
        /// Development/IDE runs resolve the settings file next to the .csproj (kept with the
        /// source tree). Installed builds (e.g. Program Files) use the user app data folder,
        /// which is writable without elevation.
        /// </summary>
        private static string ResolveSettingsFilePath()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            for (int i = 0; i < 6 && dir != null; i++, dir = dir.Parent)
            {
                try
                {
                    if (dir.GetFiles("*.csproj").Length > 0)
                        return Path.Combine(dir.FullName, SettingsFileName);
                }
                catch
                {
                    // Unreadable folder: keep walking up.
                }
            }

            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "SimpleDatabaseReplicator",
                SettingsFileName);
        }

        /// <summary>Old versions wrote settings next to the executable.</summary>
        private static string LegacySettingsFile => Path.Combine(
            new FileInfo(Assembly.GetExecutingAssembly().Location).DirectoryName ?? ".",
            SettingsFileName);

        public static void Save()
        {
            var dir = Path.GetDirectoryName(SettingsFile);
            if (!string.IsNullOrWhiteSpace(dir))
                Directory.CreateDirectory(dir);

            // Persist a copy with the secret fields encrypted; the in-memory values stay
            // usable (plaintext) for replication, schema compare, etc.
            var persisted = JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(Default));
            persisted.EncryptSecrets();
            File.WriteAllText(SettingsFile, JsonSerializer.Serialize(persisted));
        }

        public static void Load()
        {
            MigrateLegacyFile();

            if (!File.Exists(SettingsFile))
            {
                return;
            }

            Default = JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsFile)) ?? new Settings();
            Default.ReplicationTasks ??= new List<ReplicationTaskInfo>();
            Default.Connections ??= new List<StoredConnection>();
            Default.PgLogicalConfigurations ??= new List<PgLogicalReplicationConfiguration>();



            if (Default.Culture != null)
            {
                var culture = CultureInfo.GetCultureInfoByIetfLanguageTag(Default.Culture);
                System.Threading.Thread.CurrentThread.CurrentCulture = culture;
                System.Threading.Thread.CurrentThread.CurrentUICulture = culture;

                // Fix garbage data
                foreach (var task in Default.ReplicationTasks)
                {
                    task.SourceTables = task.SourceTables.Where(t => !string.IsNullOrEmpty(t.TableName)).ToList();
                    foreach (var table in task.SourceTables)
                    {
                        //foreach (var column in table.Columns)
                        //{
                        //}
                        table.Columns = table.Columns.Where(c => !string.IsNullOrEmpty(c.Name)).ToList();
                    }
                }

            }
        }

        /// <summary>Brings a settings file written next to the executable to the new location.</summary>
        private static void MigrateLegacyFile()
        {
            try
            {
                if (File.Exists(SettingsFile) || !File.Exists(LegacySettingsFile))
                    return;

                var dir = Path.GetDirectoryName(SettingsFile);
                if (!string.IsNullOrWhiteSpace(dir))
                    Directory.CreateDirectory(dir);

                File.Copy(LegacySettingsFile, SettingsFile, overwrite: false);
            }
            catch
            {
                // Migration is best-effort; a fresh file will be created on save.
            }
        }

        public bool IsCryptoConfigured()
        {
            return Crypto is not null && !string.IsNullOrWhiteSpace(Crypto.KdfSaltBase64);
        }

        /// <summary>Encrypts the secret fields with the active session key (no-op when not configured).</summary>
        public void EncryptSecrets()
        {
            if (!IsCryptoConfigured())
                return;

            foreach (var connection in Connections)
                connection.ConnectionString = SecretsCrypto.EncryptSecret(
                    connection.ConnectionString, Aad($"Connection.{connection.Id}", "ConnectionString"));

            foreach (var task in ReplicationTasks)
            {
                task.ConnectionStringSource = SecretsCrypto.EncryptSecret(
                    task.ConnectionStringSource ?? "", Aad($"Task.{task.Uid}", "ConnectionStringSource"));
                task.ConnectionStringDestination = SecretsCrypto.EncryptSecret(
                    task.ConnectionStringDestination ?? "", Aad($"Task.{task.Uid}", "ConnectionStringDestination"));
            }
        }

        /// <summary>Decrypts the secret fields; requires an unlocked master password session.</summary>
        public void DecryptSecrets()
        {
            if (!IsCryptoConfigured())
                return;

            foreach (var connection in Connections)
                connection.ConnectionString = SecretsCrypto.DecryptSecret(
                    connection.ConnectionString, Aad($"Connection.{connection.Id}", "ConnectionString"));

            foreach (var task in ReplicationTasks)
            {
                task.ConnectionStringSource = SecretsCrypto.DecryptSecret(
                    task.ConnectionStringSource ?? "", Aad($"Task.{task.Uid}", "ConnectionStringSource"));
                task.ConnectionStringDestination = SecretsCrypto.DecryptSecret(
                    task.ConnectionStringDestination ?? "", Aad($"Task.{task.Uid}", "ConnectionStringDestination"));
            }
        }

        private static string Aad(string scope, string field)
        {
            return $"SimpleDatabaseReplicator.{scope}.{field}";
        }

        public List<ReplicationTaskInfo> ReplicationTasks { get; set; } = new List<ReplicationTaskInfo>();
        public List<StoredConnection> Connections { get; set; } = new List<StoredConnection>();
        public List<PgLogicalReplicationConfiguration> PgLogicalConfigurations { get; set; } = new List<PgLogicalReplicationConfiguration>();
        public DateTime MinDateTime = new DateTime(1800, 1, 1);

        public SettingsCryptoConfig Crypto { get; set; }

        public int SplitterDistance { get; set; }

        public Dictionary<int, int> ReplicationTasksColumnWidths { get; set; } = new Dictionary<int, int>();

        public string Culture { get; set; }
        public Dictionary<int, int> TableEditColumnsColumnWidths { get; set; } = new Dictionary<int, int>();
        public string SchemaCompareSourceConnectionId { get; set; }
        public string SchemaCompareTargetConnectionId { get; set; }
    }
}
