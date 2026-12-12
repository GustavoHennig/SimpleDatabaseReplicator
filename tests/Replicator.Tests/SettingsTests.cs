using Microsoft.VisualStudio.TestTools.UnitTesting;
using SimpleDatabaseReplicator.SQL.Databases;
using SimpleDatabaseReplicator.Util;

namespace SimpleDatabaseReplicator.Tests;

[TestClass]
public sealed class SettingsTests
{
    [TestMethod]
    public void LegacyToolSettingsSurviveExportAndRemapBothConnections()
    {
        using var files = new IsolatedSettings();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        File.WriteAllText(Settings.SettingsFile, $$"""
            {"PgLogicalConfigurations":[{"Name":"Sync","ConnectionAId":"{{a}}","ConnectionBId":"{{b}}",
              "ReplicationSetA":"left","ReplicationSetB":"right"}]}
            """);
        Settings.Load();
        Settings.Default.Connections.Add(new StoredConnection { Id = a, Name = "A", DbProvider = DbTypeEnum.Postgres });
        Settings.Default.Connections.Add(new StoredConnection { Id = b, Name = "B", DbProvider = DbTypeEnum.Postgres });
        var service = new SettingsExportService();
        service.Export(files.ExportFile, new SettingsExportOptions());
        Settings.Default = new Settings();
        var result = service.Import(files.ExportFile, "");
        Settings.Load();

        Assert.AreEqual(1, result.ImportedToolConfigurations);
        var config = Settings.Default.ToolConfigurations.Single();
        Assert.AreEqual("pglogical", config.Tool);
        Assert.AreEqual("left", config.Options["ReplicationSetA"].GetString());
        Assert.AreEqual("right", config.Options["ReplicationSetB"].GetString());
        Assert.AreNotEqual(a, config.ConnectionAId);
        Assert.AreNotEqual(b, config.ConnectionBId);
        Assert.AreEqual(Settings.Default.Connections.Single(c => c.Name == "A").Id, config.ConnectionAId);
        Assert.AreEqual(Settings.Default.Connections.Single(c => c.Name == "B").Id, config.ConnectionBId);
    }

    [TestMethod]
    public void ImportPublishesAfterSavingAndKeepsExistingJobObjects()
    {
        using var files = new IsolatedSettings();
        var service = new SettingsExportService();
        Settings.Default.Connections.Add(new StoredConnection { Name = "Local", DbProvider = DbTypeEnum.Sqlite });
        service.Export(files.ExportFile, new SettingsExportOptions());
        var existing = new ReplicationTaskInfo("Existing");
        Settings.Default.ReplicationTasks.Add(existing);

        var result = service.Import(files.ExportFile, "");

        Assert.AreEqual(1, result.ImportedConnections);
        Assert.HasCount(2, Settings.Default.Connections);
        Assert.AreSame(existing, Settings.Default.ReplicationTasks.Single());
        Settings.Load();
        Assert.HasCount(2, Settings.Default.Connections);
    }

    [TestMethod]
    public void FailedImportKeepsTheCurrentSettingsAndRemovesItsTemporaryFile()
    {
        using var files = new IsolatedSettings();
        var service = new SettingsExportService();
        var existing = new StoredConnection { Name = "Local", DbProvider = DbTypeEnum.Sqlite };
        Settings.Default.Connections.Add(existing);
        service.Export(files.ExportFile, new SettingsExportOptions());
        Directory.CreateDirectory(Settings.SettingsFile);

        try
        {
            service.Import(files.ExportFile, "");
            Assert.Fail("Moving a settings file over a directory must fail.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Assert.AreSame(existing, Settings.Default.Connections.Single());
            Assert.IsEmpty(Directory.GetFiles(files.Directory.FullName, "*.tmp"));
        }
    }

    [TestMethod]
    public void EmptyProtectedSettingsStillRejectAWrongPassword()
    {
        using var files = new IsolatedSettings();
        MasterPasswordBootstrapService.ConfigureFirstUse("correct", false);
        SecretsCrypto.ClearSessionKey();
        Settings.Load();

        Assert.IsFalse(MasterPasswordBootstrapService.TryUnlockWithPassword("wrong", out _));
        Assert.IsFalse(SecretsCrypto.IsUnlocked);
        Assert.IsTrue(MasterPasswordBootstrapService.TryUnlockWithPassword("correct", out var error), error);
    }

    [TestMethod]
    public void DamagedCredentialDoesNotLeaveEarlierConnectionsDecrypted()
    {
        using var files = new IsolatedSettings();
        Settings.Default.Connections.Add(new StoredConnection { ConnectionString = "first secret" });
        Settings.Default.Connections.Add(new StoredConnection { ConnectionString = "second secret" });
        MasterPasswordBootstrapService.ConfigureFirstUse("correct", false);
        SecretsCrypto.ClearSessionKey();
        Settings.Load();
        Settings.Default.Crypto.KeyCheck = null; // Existing files predate password verification.
        var encrypted = Settings.Default.Connections[0].ConnectionString;
        StringAssert.StartsWith(encrypted, SecretsCrypto.EncryptedPrefix);
        var second = Settings.Default.Connections[1].ConnectionString;
        Settings.Default.Connections[1].ConnectionString = SecretsCrypto.EncryptedPrefix + "invalid!";

        Assert.IsFalse(MasterPasswordBootstrapService.TryUnlockWithPassword("correct", out _));
        Assert.AreEqual(encrypted, Settings.Default.Connections[0].ConnectionString);
        Assert.IsFalse(SecretsCrypto.IsUnlocked);
        Settings.Default.Connections[1].ConnectionString = second;
        Assert.IsTrue(MasterPasswordBootstrapService.TryUnlockWithPassword("correct", out var error), error);
        Assert.AreEqual("first secret", Settings.Default.Connections[0].ConnectionString);
    }

    [TestMethod]
    public void FailedProtectionChangesPreserveTheLiveSession()
    {
        using var files = new IsolatedSettings();
        var connection = new StoredConnection { ConnectionString = "saved secret" };
        Settings.Default.Connections.Add(connection);
        var path = Settings.SettingsFile;
        Settings.SettingsFile = files.Directory.FullName;

        ExpectWriteFailure(() => MasterPasswordBootstrapService.ConfigureFirstUse("correct", false));
        Assert.IsFalse(SecretsCrypto.IsUnlocked);
        Assert.IsNull(Settings.Default.Crypto);

        Settings.SettingsFile = path;
        MasterPasswordBootstrapService.ConfigureFirstUse("correct", false);
        Settings.SettingsFile = files.Directory.FullName;
        ExpectWriteFailure(MasterPasswordBootstrapService.ResetProtection);
        Assert.IsTrue(SecretsCrypto.IsUnlocked);
        Assert.IsTrue(Settings.Default.IsCryptoConfigured());
        Assert.AreEqual("saved secret", connection.ConnectionString);
    }

    private static void ExpectWriteFailure(Action action)
    {
        try
        {
            action();
            Assert.Fail("Moving a settings file over a directory must fail.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private sealed class IsolatedSettings : IDisposable
    {
        private readonly Settings previous = Settings.Default;
        private readonly string previousFile = Settings.SettingsFile;
        public DirectoryInfo Directory { get; } = System.IO.Directory.CreateTempSubdirectory("replicator-settings-");
        public string ExportFile => Path.Combine(Directory.FullName, "export.json");

        public IsolatedSettings()
        {
            Settings.Default = new Settings();
            Settings.SettingsFile = Path.Combine(Directory.FullName, "settings.json");
        }

        public void Dispose()
        {
            SecretsCrypto.ClearSessionKey();
            Settings.Default = previous;
            Settings.SettingsFile = previousFile;
            Directory.Delete(recursive: true);
        }
    }
}
