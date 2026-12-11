using Microsoft.VisualStudio.TestTools.UnitTesting;
using SimpleDatabaseReplicator.SQL.Databases;
using SimpleDatabaseReplicator.Util;

namespace SimpleDatabaseReplicator.Tests;

[TestClass]
public sealed class SettingsTests
{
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
            Settings.Default = previous;
            Settings.SettingsFile = previousFile;
            Directory.Delete(recursive: true);
        }
    }
}
