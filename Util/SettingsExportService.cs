using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SimpleDatabaseReplicator.PgLogical;

namespace SimpleDatabaseReplicator.Util
{
    public class SettingsExportOptions
    {
        public bool IncludeSecrets { get; set; }
        public string FilePassword { get; set; } = "";
    }

    public class SettingsImportResult
    {
        public int ImportedConnections { get; set; }
        public int ImportedConnectionPairs { get; set; }
        public int ImportedTasks { get; set; }
        public int ImportedPgLogicalConfigurations { get; set; }
    }

    /// <summary>
    /// Imports/exports the replication tasks, saved connections and pglogical configurations
    /// as a single JSON file, optionally encrypted with a file password (AES-GCM envelope).
    /// </summary>
    public class SettingsExportService
    {
        private const string FormatName = "SimpleDatabaseReplicator.SettingsExport";
        private const int FormatVersion = 1;
        private const int KdfIterations = 600000;
        private const int SaltSize = 32;
        private const int NonceSize = 12;
        private const int TagSize = 16;
        private const int KeySize = 32;

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true
        };

        public void Export(string path, SettingsExportOptions options)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new InvalidOperationException("Inform the export file path.");
            if (options.IncludeSecrets && string.IsNullOrWhiteSpace(options.FilePassword))
                throw new InvalidOperationException("Inform a password to encrypt the file when exporting secrets.");

            var payload = new SettingsExportPayload
            {
                ExportedAtUtc = DateTimeOffset.UtcNow,
                IncludesSecrets = options.IncludeSecrets,
                ReplicationTasks = Settings.Default.ReplicationTasks.Select(Clone).ToList(),
                Connections = Settings.Default.Connections.Select(Clone).ToList(),
                ConnectionPairs = Settings.Default.ConnectionPairs.Select(Clone).ToList(),
                PgLogicalConfigurations = Settings.Default.PgLogicalConfigurations.Select(Clone).ToList()
            };

            if (!options.IncludeSecrets)
            {
                foreach (var connection in payload.Connections)
                    connection.ConnectionString = "";
                foreach (var task in payload.ReplicationTasks)
                {
                    task.ConnectionStringSource = "";
                    task.ConnectionStringDestination = "";
                }
            }

            var envelope = string.IsNullOrWhiteSpace(options.FilePassword)
                ? CreatePlainEnvelope(payload)
                : CreateEncryptedEnvelope(payload, options.FilePassword);

            Settings.WriteFileAtomically(path, JsonSerializer.Serialize(envelope, JsonOptions));
        }

        public SettingsImportResult Import(string path, string filePassword)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new InvalidOperationException("Inform the import file path.");
            if (!File.Exists(path))
                throw new FileNotFoundException("Import file not found.", path);

            var json = File.ReadAllText(path, Encoding.UTF8);
            var envelope = JsonSerializer.Deserialize<SettingsExportEnvelope>(json, JsonOptions)
                ?? throw new InvalidOperationException("Invalid export file.");
            ValidateEnvelope(envelope);

            var payload = envelope.Encrypted
                ? DecryptPayload(envelope, filePassword)
                : envelope.Payload ?? throw new InvalidOperationException("Export file has no data.");

            return Settings.SaveImport(settings => Merge(settings, payload));
        }

        private static SettingsImportResult Merge(Settings settings, SettingsExportPayload payload)
        {
            var connectionIdMap = new Dictionary<Guid, Guid>();
            var importedConnections = 0;
            foreach (var connection in payload.Connections ?? new List<StoredConnection>())
            {
                var oldId = connection.Id;
                var imported = Clone(connection);
                imported.Id = Guid.NewGuid();
                imported.Name = MakeUniqueName(settings.Connections.Select(c => c.Name), imported.Name, "Connection imported");
                settings.Connections.Add(imported);
                if (!connectionIdMap.TryAdd(oldId, imported.Id))
                    throw new InvalidOperationException("The export contains duplicate connection identifiers.");
                importedConnections++;
            }

            var importedPairs = 0;
            foreach (var pair in payload.ConnectionPairs ?? new List<ConnectionPair>())
            {
                var imported = Clone(pair);
                imported.Id = Guid.NewGuid();
                imported.Name = MakeUniqueName(settings.ConnectionPairs.Select(p => p.Name), imported.Name, "Pair imported");
                imported.SourceConnectionId = RemapConnectionId(imported.SourceConnectionId, connectionIdMap);
                imported.TargetConnectionId = RemapConnectionId(imported.TargetConnectionId, connectionIdMap);
                settings.ConnectionPairs.Add(imported);
                importedPairs++;
            }

            var importedTasks = 0;
            foreach (var task in payload.ReplicationTasks ?? new List<ReplicationTaskInfo>())
            {
                var imported = Clone(task);
                imported.Uid = Guid.NewGuid().ToString();
                imported.JobName = MakeUniqueName(settings.ReplicationTasks.Select(t => t.JobName), imported.JobName, "Task imported");
                imported.SourceConnectionId = RemapConnectionId(imported.SourceConnectionId, connectionIdMap);
                imported.DestinationConnectionId = RemapConnectionId(imported.DestinationConnectionId, connectionIdMap);
                settings.ReplicationTasks.Add(imported);
                importedTasks++;
            }

            var importedPgLogical = 0;
            foreach (var config in payload.PgLogicalConfigurations ?? new List<PgLogicalReplicationConfiguration>())
            {
                var imported = Clone(config);
                imported.Id = Guid.NewGuid();
                imported.Name = MakeUniqueName(settings.PgLogicalConfigurations.Select(c => c.Name), imported.Name, "Configuration imported");
                imported.ConnectionAId = RemapConnectionId(imported.ConnectionAId, connectionIdMap);
                imported.ConnectionBId = RemapConnectionId(imported.ConnectionBId, connectionIdMap);
                settings.PgLogicalConfigurations.Add(imported);
                importedPgLogical++;
            }

            return new SettingsImportResult
            {
                ImportedConnections = importedConnections,
                ImportedConnectionPairs = importedPairs,
                ImportedTasks = importedTasks,
                ImportedPgLogicalConfigurations = importedPgLogical
            };
        }

        private static SettingsExportEnvelope CreatePlainEnvelope(SettingsExportPayload payload)
        {
            return new SettingsExportEnvelope
            {
                Format = FormatName,
                Version = FormatVersion,
                Encrypted = false,
                Payload = payload
            };
        }

        private static SettingsExportEnvelope CreateEncryptedEnvelope(SettingsExportPayload payload, string password)
        {
            var salt = RandomNumberGenerator.GetBytes(SaltSize);
            var nonce = RandomNumberGenerator.GetBytes(NonceSize);
            var plainBytes = JsonSerializer.SerializeToUtf8Bytes(payload, JsonOptions);
            var cipher = new byte[plainBytes.Length];
            var tag = new byte[TagSize];
            var aad = Encoding.UTF8.GetBytes($"{FormatName}.v{FormatVersion}");
            using var key = DeriveKey(password, salt, KdfIterations);

            using (var aes = new AesGcm(key.Value, TagSize))
                aes.Encrypt(nonce, plainBytes, cipher, tag, aad);

            return new SettingsExportEnvelope
            {
                Format = FormatName,
                Version = FormatVersion,
                Encrypted = true,
                KdfIterations = KdfIterations,
                KdfSaltBase64 = Convert.ToBase64String(salt),
                NonceBase64 = Convert.ToBase64String(nonce),
                TagBase64 = Convert.ToBase64String(tag),
                CipherTextBase64 = Convert.ToBase64String(cipher)
            };
        }

        private static SettingsExportPayload DecryptPayload(SettingsExportEnvelope envelope, string password)
        {
            if (string.IsNullOrWhiteSpace(password))
                throw new InvalidOperationException("Inform the file password to import.");

            var salt = Convert.FromBase64String(envelope.KdfSaltBase64 ?? "");
            var nonce = Convert.FromBase64String(envelope.NonceBase64 ?? "");
            var tag = Convert.FromBase64String(envelope.TagBase64 ?? "");
            var cipher = Convert.FromBase64String(envelope.CipherTextBase64 ?? "");
            var plain = new byte[cipher.Length];
            var aad = Encoding.UTF8.GetBytes($"{FormatName}.v{FormatVersion}");
            using var key = DeriveKey(password, salt, envelope.KdfIterations);

            using (var aes = new AesGcm(key.Value, TagSize))
                aes.Decrypt(nonce, cipher, tag, plain, aad);

            return JsonSerializer.Deserialize<SettingsExportPayload>(plain, JsonOptions)
                ?? throw new InvalidOperationException("Invalid export file content.");
        }

        private static KeyBuffer DeriveKey(string password, byte[] salt, int iterations)
        {
            var key = new byte[KeySize];
            Rfc2898DeriveBytes.Pbkdf2(
                Encoding.UTF8.GetBytes(password),
                salt,
                key,
                iterations,
                HashAlgorithmName.SHA512);
            return new KeyBuffer(key);
        }

        private static void ValidateEnvelope(SettingsExportEnvelope envelope)
        {
            if (!string.Equals(envelope.Format, FormatName, StringComparison.Ordinal))
                throw new InvalidOperationException("Export format not recognized.");
            if (envelope.Version != FormatVersion)
                throw new InvalidOperationException("Export file version not supported.");
            if (!envelope.Encrypted)
                return;

            if (envelope.KdfIterations <= 0 ||
                string.IsNullOrWhiteSpace(envelope.KdfSaltBase64) ||
                string.IsNullOrWhiteSpace(envelope.NonceBase64) ||
                string.IsNullOrWhiteSpace(envelope.TagBase64) ||
                string.IsNullOrWhiteSpace(envelope.CipherTextBase64))
            {
                throw new InvalidOperationException("Encrypted file is incomplete.");
            }
        }

        private static string RemapConnectionId(string connectionId, Dictionary<Guid, Guid> connectionIdMap)
        {
            if (string.IsNullOrWhiteSpace(connectionId) || !Guid.TryParse(connectionId, out var id))
                return connectionId;

            return connectionIdMap.TryGetValue(id, out var importedId)
                ? importedId.ToString()
                : connectionId;
        }

        private static Guid RemapConnectionId(Guid connectionId, Dictionary<Guid, Guid> connectionIdMap)
        {
            return connectionIdMap.TryGetValue(connectionId, out var importedId)
                ? importedId
                : connectionId;
        }

        private static string MakeUniqueName(IEnumerable<string> existingNames, string name, string fallbackName)
        {
            var names = existingNames
                .Select(n => n ?? "")
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var baseName = string.IsNullOrWhiteSpace(name) ? fallbackName : name.Trim();
            if (!names.Contains(baseName))
                return baseName;

            var importedName = $"{baseName} (imported)";
            if (!names.Contains(importedName))
                return importedName;

            var index = 2;
            while (names.Contains($"{importedName} {index}"))
                index++;

            return $"{importedName} {index}";
        }

        private static T Clone<T>(T source)
        {
            var json = JsonSerializer.Serialize(source, JsonOptions);
            return JsonSerializer.Deserialize<T>(json, JsonOptions)
                ?? throw new InvalidOperationException("Failed to clone configuration.");
        }

        private sealed class KeyBuffer : IDisposable
        {
            public KeyBuffer(byte[] value)
            {
                Value = value;
            }

            public byte[] Value { get; }

            public void Dispose()
            {
                CryptographicOperations.ZeroMemory(Value);
            }
        }
    }

    public class SettingsExportEnvelope
    {
        public string Format { get; set; } = "";
        public int Version { get; set; }
        public bool Encrypted { get; set; }
        public int KdfIterations { get; set; }
        public string KdfSaltBase64 { get; set; }
        public string NonceBase64 { get; set; }
        public string TagBase64 { get; set; }
        public string CipherTextBase64 { get; set; }
        public SettingsExportPayload Payload { get; set; }
    }

    public class SettingsExportPayload
    {
        public DateTimeOffset ExportedAtUtc { get; set; }
        public bool IncludesSecrets { get; set; }
        public List<ReplicationTaskInfo> ReplicationTasks { get; set; } = new();
        public List<StoredConnection> Connections { get; set; } = new();
        public List<ConnectionPair> ConnectionPairs { get; set; } = new();
        public List<PgLogicalReplicationConfiguration> PgLogicalConfigurations { get; set; } = new();
    }
}
