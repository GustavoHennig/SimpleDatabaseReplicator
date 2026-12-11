using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Aprillz.MewUI;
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

        private static readonly object SaveLock = new();

        public static void Save()
        {
            lock (SaveLock)
                WriteSettings(Default);
        }

        internal static void SaveProtection(SettingsCryptoConfig crypto, byte[] key)
        {
            lock (SaveLock)
            {
                crypto.KeyCheck = SecretsCrypto.EncryptSecret("v1", KeyCheckContext, key);
                WriteSettings(Default, crypto, key);
                Default.Crypto = crypto;
                SecretsCrypto.SetSessionKey(key);
            }
        }

        internal static void ResetProtection()
        {
            lock (SaveLock)
            {
                var draft = JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(Default));
                draft.ClearCredentials();
                WriteSettings(draft);
                Default.ClearCredentials();
                SecretsCrypto.ClearSessionKey();
            }
        }

        private void ClearCredentials()
        {
            Crypto = null;
            foreach (var connection in Connections)
                connection.ConnectionString = "";
            foreach (var task in ReplicationTasks)
            {
                task.ConnectionStringSource = "";
                task.ConnectionStringDestination = "";
            }
        }

        internal static SettingsImportResult SaveImport(Func<Settings, SettingsImportResult> merge)
        {
            lock (SaveLock)
            {
                // The import only appends new items. Keep the existing objects so open
                // editors and running jobs still refer to the same objects after import.
                var current = Default;
                var draft = (Settings)current.MemberwiseClone();
                draft.Connections = new(current.Connections);
                draft.ConnectionPairs = new(current.ConnectionPairs);
                draft.ReplicationTasks = new(current.ReplicationTasks);
                draft.PgLogicalConfigurations = new(current.PgLogicalConfigurations);

                var result = merge(draft);
                WriteSettings(draft);
                current.Connections = draft.Connections;
                current.ConnectionPairs = draft.ConnectionPairs;
                current.ReplicationTasks = draft.ReplicationTasks;
                current.PgLogicalConfigurations = draft.PgLogicalConfigurations;
                return result;
            }
        }

        private static void WriteSettings(Settings settings, SettingsCryptoConfig crypto = null, byte[] key = null)
        {
            // Encrypt the persisted copy while keeping in-memory connection strings usable.
            var persisted = JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(settings));
            if (crypto is not null)
                persisted.Crypto = crypto;
            persisted.EncryptSecrets(key);
            WriteFileAtomically(SettingsFile, JsonSerializer.Serialize(persisted));
        }

        internal static void WriteFileAtomically(string path, string content)
        {
            path = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var temporaryFile = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temporaryFile, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(Encoding.UTF8.GetBytes(content));
                    stream.Flush(flushToDisk: true);
                }
                File.Move(temporaryFile, path, overwrite: true);
            }
            catch
            {
                try { File.Delete(temporaryFile); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                throw;
            }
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
            Default.ConnectionPairs ??= new List<ConnectionPair>();
            foreach (var pair in Default.ConnectionPairs)
                pair.DataCompareDefaults ??= new List<TableInfo>();

            ApplyCulture();

            // Fix garbage data
            foreach (var task in Default.ReplicationTasks)
            {
                task.SourceTables = task.SourceTables.Where(t => !string.IsNullOrEmpty(t.TableName)).ToList();
                foreach (var table in task.SourceTables)
                {
                    table.Columns = table.Columns.Where(c => !string.IsNullOrEmpty(c.Name)).ToList();
                }
            }
        }

        /// <summary>
        /// Culture of the operating system, captured before any saved preference is applied.
        /// </summary>
        public static CultureInfo SystemCulture { get; } = CultureInfo.DefaultThreadCurrentCulture ?? CultureInfo.CurrentCulture;

        /// <summary>
        /// Applies the saved regional format to the application threads. The interface text
        /// itself is English; the culture drives number and date formatting.
        /// </summary>
        public static void ApplyCulture()
        {
            CultureInfo culture = SystemCulture;
            if (!string.IsNullOrWhiteSpace(Default.Culture))
            {
                try
                {
                    culture = CultureInfo.GetCultureInfo(Default.Culture);
                }
                catch (CultureNotFoundException)
                {
                    // Unknown code in the settings file: fall back to the system format.
                }
            }

            System.Threading.Thread.CurrentThread.CurrentCulture = culture;
            System.Threading.Thread.CurrentThread.CurrentUICulture = culture;
            CultureInfo.DefaultThreadCurrentCulture = culture;
            CultureInfo.DefaultThreadCurrentUICulture = culture;
        }

        /// <summary>Accent color the framework starts with, used to restore the default.</summary>
        public static Color DefaultAccent { get; private set; }

        /// <summary>
        /// Applies the saved theme mode and accent color to the running application. Safe to
        /// call before the application exists (it then does nothing).
        /// </summary>
        public static void ApplyAppearance()
        {
            // Accessing Application.Current throws before the application starts.
            if (!Application.IsRunning)
                return;

            var application = Application.Current;
            if (application?.Theme == null)
                return;

            if (DefaultAccent.A == 0 && application.Theme.Palette?.Accent is Color initial)
                DefaultAccent = initial;

            if (Enum.TryParse<ThemeVariant>(Default.ThemeMode, out var themeMode))
                application.SetThemeMode(themeMode);

            if (TryParseColor(Default.AccentColor, out var accent))
                application.SetAccent(accent, null);
        }

        /// <summary>Reads a "#RRGGBB" or "#AARRGGBB" color written by <see cref="Save"/>.</summary>
        private static bool TryParseColor(string text, out Color color)
        {
            color = default;
            if (string.IsNullOrWhiteSpace(text))
                return false;

            string hex = text.TrimStart('#');
            if (hex.Length == 6)
                hex = "FF" + hex;
            if (hex.Length != 8)
                return false;

            try
            {
                color = new Color(
                    Convert.ToByte(hex.Substring(0, 2), 16),
                    Convert.ToByte(hex.Substring(2, 2), 16),
                    Convert.ToByte(hex.Substring(4, 2), 16),
                    Convert.ToByte(hex.Substring(6, 2), 16));
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>Writes a color in the "#RRGGBB" form read by <see cref="ApplyAppearance"/>.</summary>
        public static string FormatColor(Color color)
        {
            return $"#{color.R:X2}{color.G:X2}{color.B:X2}";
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
        public void EncryptSecrets(byte[] encryptionKey = null)
        {
            if (!IsCryptoConfigured())
                return;

            foreach (var connection in Connections)
                connection.ConnectionString = SecretsCrypto.EncryptSecret(
                    connection.ConnectionString, Aad($"Connection.{connection.Id}", "ConnectionString"), encryptionKey);

            foreach (var task in ReplicationTasks)
            {
                task.ConnectionStringSource = SecretsCrypto.EncryptSecret(
                    task.ConnectionStringSource ?? "", Aad($"Task.{task.Uid}", "ConnectionStringSource"), encryptionKey);
                task.ConnectionStringDestination = SecretsCrypto.EncryptSecret(
                    task.ConnectionStringDestination ?? "", Aad($"Task.{task.Uid}", "ConnectionStringDestination"), encryptionKey);
            }
        }

        /// <summary>Decrypts the secret fields; requires an unlocked master password session.</summary>
        public void DecryptSecrets()
        {
            if (!IsCryptoConfigured())
                return;

            if (Crypto.KeyCheck != null &&
                (!Crypto.KeyCheck.StartsWith(SecretsCrypto.EncryptedPrefix, StringComparison.Ordinal) ||
                 SecretsCrypto.DecryptSecret(Crypto.KeyCheck, KeyCheckContext) != "v1"))
                throw new System.Security.Cryptography.CryptographicException("Invalid password verification data.");

            // Authenticate every field before exposing any plaintext to the running application.
            var connections = Connections.Select(connection => (connection, value: SecretsCrypto.DecryptSecret(
                connection.ConnectionString, Aad($"Connection.{connection.Id}", "ConnectionString")))).ToList();
            var tasks = ReplicationTasks.Select(task => (task,
                source: SecretsCrypto.DecryptSecret(task.ConnectionStringSource ?? "", Aad($"Task.{task.Uid}", "ConnectionStringSource")),
                target: SecretsCrypto.DecryptSecret(task.ConnectionStringDestination ?? "", Aad($"Task.{task.Uid}", "ConnectionStringDestination"))))
                .ToList();

            foreach (var (connection, value) in connections)
                connection.ConnectionString = value;
            foreach (var (task, source, target) in tasks)
            {
                task.ConnectionStringSource = source;
                task.ConnectionStringDestination = target;
            }
        }

        private const string KeyCheckContext = "SimpleDatabaseReplicator.Settings.KeyCheck";

        private static string Aad(string scope, string field)
        {
            return $"SimpleDatabaseReplicator.{scope}.{field}";
        }

        public List<ReplicationTaskInfo> ReplicationTasks { get; set; } = new List<ReplicationTaskInfo>();
        public List<StoredConnection> Connections { get; set; } = new List<StoredConnection>();
        public List<ConnectionPair> ConnectionPairs { get; set; } = new List<ConnectionPair>();
        public List<PgLogicalReplicationConfiguration> PgLogicalConfigurations { get; set; } = new List<PgLogicalReplicationConfiguration>();
        public DateTime MinDateTime = new DateTime(1800, 1, 1);

        public SettingsCryptoConfig Crypto { get; set; }

        public int SplitterDistance { get; set; }

        public Dictionary<int, int> ReplicationTasksColumnWidths { get; set; } = new Dictionary<int, int>();

        public string Culture { get; set; }

        /// <summary>Theme mode: "System", "Light" or "Dark".</summary>
        public string ThemeMode { get; set; } = nameof(ThemeVariant.System);

        /// <summary>Accent color as "#RRGGBB", or empty for the application default.</summary>
        public string AccentColor { get; set; } = "";

        /// <summary>Maximum number of lines kept in the main log, 0 for the default (4,000).</summary>
        public int LogMaxLines { get; set; }
        public Dictionary<int, int> TableEditColumnsColumnWidths { get; set; } = new Dictionary<int, int>();
        public string SchemaCompareSourceConnectionId { get; set; }
        public string SchemaCompareTargetConnectionId { get; set; }
    }
}
