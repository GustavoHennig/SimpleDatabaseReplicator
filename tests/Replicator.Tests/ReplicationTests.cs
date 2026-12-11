using System.Data.SQLite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SimpleDatabaseReplicator.DataObjects;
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

    [TestMethod]
    public void OffsetPagesReadMatchingTargetKeysEvenWhenTheRowsShift()
    {
        using var databases = new TestDatabases();
        databases.Table.SynchronizationMode = TableInfo.SyncMode.ByLimitOffset;
        databases.Table.SyncRangeSize = 2;
        databases.Table.ColumnOrderByName = "payload";
        databases.Seed(
            "INSERT INTO sample VALUES (1, 'changed'), (2, 'same'), (3, 'same'), (4, 'same'), (5, 'last')",
            "INSERT INTO sample VALUES (-1, 'extra'), (1, 'old'), (3, 'same'), (4, 'same')");

        Assert.AreEqual("Finished", databases.Run().Status);

        CollectionAssert.AreEqual(
            new[] { "extra", "changed", "same", "same", "same", "last" }, databases.TargetPayloads());
    }

    [TestMethod]
    public void OffsetPagesRejectDuplicateKeysBeforeWritingAnyPage()
    {
        using var databases = new TestDatabases();
        databases.Table.SynchronizationMode = TableInfo.SyncMode.ByLimitOffset;
        databases.Table.SyncRangeSize = 1;
        databases.Seed("INSERT INTO sample VALUES (1, 'one'), (2, 'two'), (2, 'duplicate')", "");

        StringAssert.Contains(databases.Run().Status, "duplicate key");
        Assert.IsEmpty(databases.TargetPayloads());
    }

    [TestMethod]
    public void RangePagesVisitNegativeKeysAndBothIntegerExtremesOnce()
    {
        using var databases = new TestDatabases();
        databases.Table.SynchronizationMode = TableInfo.SyncMode.ByIdRange;
        databases.Table.SyncRangeSize = 2;
        databases.Seed(
            """
            INSERT INTO sample VALUES
                (-9223372036854775808, 'first'),
                (-8, 'negative'),
                (-7, 'boundary'),
                (0, 'zero'),
                (9223372036854775807, 'last')
            """, "");

        Assert.AreEqual("Finished", databases.Run().Status);

        CollectionAssert.AreEqual(
            new[] { "first", "negative", "boundary", "zero", "last" }, databases.TargetPayloads());
    }

    [TestMethod]
    public void RowFilterUsesTheDocumentedSyntaxAndOnlyRestrictsTheSource()
    {
        using var databases = new TestDatabases();
        databases.Seed(
            "INSERT INTO sample VALUES (1, 'skip'), (2, 'in scope')",
            "INSERT INTO sample VALUES (2, 'outside current scope')");

        Assert.AreEqual("Finished", databases.Run("where (id > 1 AND payload = 'in scope')").Status);

        CollectionAssert.AreEqual(new[] { "in scope" }, databases.TargetPayloads());
    }

    [TestMethod]
    public void CompositeKeysDistinguishTypesAndUseExactNumericValues()
    {
        Assert.AreNotEqual(Key((object)new byte[] { 1 }), Key((object)new byte[] { 2 }));
        Assert.AreNotEqual(Key(""), Key("0"));
        Assert.AreNotEqual(Key("1"), Key(1));
        Assert.AreNotEqual(Key(9007199254740992L), Key(9007199254740993L));
        Assert.AreNotEqual(Key("left:", "right"), Key("left", ":right"));
        Assert.AreEqual(Key(42L), Key(42.0m));
    }

    [TestMethod]
    public void NullKeyStopsBeforeWriting()
    {
        using var databases = new TestDatabases();
        databases.Seed("INSERT INTO sample VALUES (NULL, 'source')", "");

        StringAssert.Contains(databases.Run().Status, "contains NULL");
        Assert.IsEmpty(databases.TargetPayloads());
    }

    private static string Key(params object[] values)
    {
        var keys = new List<string>();
        var row = new TableRow();
        for (int index = 0; index < values.Length; index++)
        {
            string column = $"key{index}";
            keys.Add(column);
            row.Data.Add(column, new TableCell(values[index]));
        }
        row.BuildCompositeKey(keys, null);
        return row.KeyValue;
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
