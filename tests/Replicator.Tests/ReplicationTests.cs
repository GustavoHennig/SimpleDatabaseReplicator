using System.Data.SQLite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SimpleDatabaseReplicator.SQL.Databases;

[assembly: DoNotParallelize]

namespace SimpleDatabaseReplicator.Tests;

[TestClass]
public sealed class ReplicationTests
{
    [TestMethod]
    public void DuplicateTargetKeyStopsBeforeAnyWrite()
    {
        using var databases = new TestDatabases();
        databases.Seed(
            "INSERT INTO sample VALUES (1, 'source'), (2, 'new')",
            "INSERT INTO sample VALUES (1, 'target A'), (1, 'target B')");
        databases.Table.Keys.Clear();

        var job = databases.Run();

        StringAssert.Contains(job.Status, "duplicate key");
        CollectionAssert.AreEqual(new[] { "target A", "target B" }, databases.TargetPayloads());
    }

    [TestMethod]
    public void MissingSourceTableReportsFailureWithoutWriting()
    {
        using var databases = new TestDatabases();
        databases.Seed("DROP TABLE sample", "INSERT INTO sample VALUES (1, 'target')");

        var job = databases.Run();

        StringAssert.StartsWith(job.Status, "Error ");
        CollectionAssert.AreEqual(new[] { "target" }, databases.TargetPayloads());
    }

    [TestMethod]
    public void EmptySourceCompletesAfterOneRead()
    {
        using var databases = new TestDatabases();
        databases.Seed("", "INSERT INTO sample VALUES (1, 'target')");

        var job = databases.Run();

        Assert.AreEqual("Finished", job.Status);
        Assert.HasCount(1, job.StatusLog.Where(message => message.StartsWith("Table ", StringComparison.Ordinal)).ToList());
        CollectionAssert.AreEqual(new[] { "target" }, databases.TargetPayloads());
    }

    private sealed class TestDatabases : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("replicator-tests-");
        private readonly SQLiteConnection source;
        private readonly SQLiteConnection target;

        public TestDatabases()
        {
            source = Open("source.sqlite");
            target = Open("target.sqlite");
            Execute(source, "CREATE TABLE sample (id INTEGER, payload TEXT)");
            Execute(target, "CREATE TABLE sample (id INTEGER, payload TEXT)");
        }

        public TableInfo Table { get; } = new()
        {
            Checked = true,
            TableName = "sample",
            TableSchema = "main",
            FormattedTableName = "main.sample",
            ColumnKeyName = "id",
            ColumnOrderByName = "id",
            Keys = { "id" },
            Columns = { new() { Name = "id", IsKey = true }, new() { Name = "payload" } }
        };

        public void Seed(string sourceSql, string targetSql)
        {
            Execute(source, sourceSql);
            Execute(target, targetSql);
        }

        public ReplicationTaskInfo Run(string filter = null)
        {
            var job = new ReplicationTaskInfo("SQLite regression test")
            {
                DbProviderSource = DbTypeEnum.Sqlite,
                DbProviderDestination = DbTypeEnum.Sqlite,
                ConnectionStringSource = source.ConnectionString,
                ConnectionStringDestination = target.ConnectionString,
                RetrieveDataCondition = filter,
                SourceTables = { Table }
            };
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var engine = new Replicator(new MessageHandler(action => action(), _ => { }, _ => { }));
            engine.Replicate(job, timeout.Token);
            return job;
        }

        public string[] TargetPayloads()
        {
            using var command = new SQLiteCommand("SELECT payload FROM sample ORDER BY id, rowid", target);
            using var reader = command.ExecuteReader();
            var values = new List<string>();
            while (reader.Read())
                values.Add(reader.GetString(0));
            return values.ToArray();
        }

        private SQLiteConnection Open(string filename)
        {
            var connection = new SQLiteConnection($"Data Source={Path.Combine(directory.FullName, filename)};Pooling=False");
            connection.Open();
            return connection;
        }

        private static void Execute(SQLiteConnection connection, string sql)
        {
            if (string.IsNullOrWhiteSpace(sql))
                return;

            using var command = new SQLiteCommand(sql, connection);
            command.ExecuteNonQuery();
        }

        public void Dispose()
        {
            target.Dispose();
            source.Dispose();
            directory.Delete(recursive: true);
        }
    }
}
