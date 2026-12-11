using System.Data.SQLite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SimpleDatabaseReplicator.DataObjects;
using SimpleDatabaseReplicator.DB;
using SimpleDatabaseReplicator.SQL.Databases;

[assembly: DoNotParallelize]

namespace SimpleDatabaseReplicator.Tests;

[TestClass]
public sealed class ReplicationTests
{
    [TestMethod]
    public void PostBatchFailureRollsBackAnExactlyFullFinalBatch()
    {
        using var databases = new TestDatabases();
        databases.Table.ExecutionBatchSize = 1;
        databases.Table.PostBatchSql = "INSERT INTO missing_table VALUES (1)";
        databases.Seed("INSERT INTO sample VALUES (1, 'new')", "");
        var job = databases.CreateJob();
        var result = Apply(job, databases.Preview(job));

        Assert.IsFalse(result.Succeeded);
        Assert.AreEqual(0L, result.AppliedRows);
        Assert.IsEmpty(databases.TargetPayloads());
    }

    [TestMethod]
    public void ContinueOnConflictKeepsValidInsertsInTheSameBatch()
    {
        using var databases = new TestDatabases();
        databases.Table.IgnoreConflictErrors = true;
        databases.Seed("INSERT INTO sample VALUES (1, 'taken'), (2, 'new')", """
            CREATE UNIQUE INDEX unique_payload ON sample(payload);
            INSERT INTO sample VALUES (3, 'taken');
            """);
        var job = databases.CreateJob();
        var result = Apply(job, databases.Preview(job));

        Assert.AreEqual(1L, result.RowErrors);
        Assert.AreEqual(1L, result.AppliedRows);
        CollectionAssert.AreEqual(new[] { "new", "taken" }, databases.TargetPayloads());
    }

    [TestMethod]
    public void UncheckedColumnsStayLocalDuringUpdatesAndUseDefaultsOnInsert()
    {
        using var databases = new TestDatabases();
        databases.Table.Columns.Add(new TableColumn { Name = "local", Checked = false });
        databases.Seed("""
            ALTER TABLE sample ADD COLUMN local TEXT;
            INSERT INTO sample VALUES (1, 'new', 'source'), (2, 'same', 'source'), (3, 'added', 'source');
            """, """
            ALTER TABLE sample ADD COLUMN local TEXT DEFAULT 'default';
            INSERT INTO sample VALUES (1, 'old', 'private'), (2, 'same', 'private');
            CREATE TRIGGER protect_key BEFORE UPDATE OF id ON sample
            BEGIN SELECT RAISE(ABORT, 'Keys must not be updated'); END;
            """);

        var preview = databases.Preview(databases.CreateJob());
        Assert.HasCount(2, preview.ModifiedRows);
        Assert.IsTrue(preview.ModifiedRows.All(row => !row.Data.ContainsKey("local")));
        Assert.AreEqual("Finished", databases.Run().Status);
        CollectionAssert.AreEqual(new[] { "new", "same", "added" }, databases.TargetPayloads());
        databases.Seed("", "UPDATE sample SET payload = local");
        CollectionAssert.AreEqual(new[] { "private", "private", "default" }, databases.TargetPayloads());
    }

    [TestMethod]
    public void EmptyColumnSelectionStopsWithAnActionableError()
    {
        using var databases = new TestDatabases();
        databases.Table.Columns.ForEach(column => column.Checked = false);
        databases.Seed("INSERT INTO sample VALUES (1, 'source')", "");
        StringAssert.Contains(databases.Run().Status, "Review the Columns tab");
        Assert.IsEmpty(databases.TargetPayloads());
    }

    [TestMethod]
    public void UncheckedMatchingKeyPreventsWrites()
    {
        using var databases = new TestDatabases();
        databases.Table.Columns[0].Checked = false;
        databases.Seed("INSERT INTO sample VALUES (1, 'source')", "");
        StringAssert.Contains(databases.Run().Status, "Select matching key");
        Assert.IsEmpty(databases.TargetPayloads());
    }

    [TestMethod]
    public void ComparisonKeepsIntegerDecimalAndTimestampPrecision()
    {
        Assert.IsFalse(ObjectComparison.EquivalentValue(9007199254740992L, 9007199254740993L));
        Assert.IsFalse(ObjectComparison.EquivalentValue(1m, 1.0000000001m));
        Assert.IsFalse(ObjectComparison.EquivalentValue(DateTime.UnixEpoch, DateTime.UnixEpoch.AddTicks(1)));
        Assert.IsTrue(ObjectComparison.EquivalentValue(42L, 42m));
        Assert.IsTrue(ObjectComparison.EquivalentValue(new byte[] { 1, 2 }, new byte[] { 1, 2 }));
    }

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

    [TestMethod]
    public void ApplyRejectsAChangedTargetRowAndRollsBackTheCurrentPiece()
    {
        using var databases = new TestDatabases();
        databases.Table.ExecutionBatchSize = 0;
        databases.Seed("INSERT INTO sample VALUES (1, 'new'), (2, 'source')",
            "INSERT INTO sample VALUES (2, 'target')");
        var job = databases.CreateJob();
        var preview = databases.Preview(job);
        databases.Seed("", "UPDATE sample SET payload = 'edited after comparison' WHERE id = 2");

        var result = Apply(job, preview);

        Assert.IsFalse(result.Succeeded);
        Assert.AreEqual(1L, result.Conflicts);
        Assert.AreEqual(0L, result.AppliedRows);
        CollectionAssert.AreEqual(new[] { "edited after comparison" }, databases.TargetPayloads());
    }

    [TestMethod]
    public void ApplyReportsEarlierCommitsWhenALaterPieceFindsAConflict()
    {
        using var databases = new TestDatabases();
        databases.Table.ExecutionBatchSize = 1;
        databases.Seed("INSERT INTO sample VALUES (1, 'new'), (2, 'source')",
            "INSERT INTO sample VALUES (2, 'target')");
        var job = databases.CreateJob();
        var preview = databases.Preview(job);
        databases.Seed("", "DELETE FROM sample WHERE id = 2");

        var result = Apply(job, preview);

        Assert.IsFalse(result.Succeeded);
        Assert.AreEqual(1L, result.Conflicts);
        Assert.AreEqual(1L, result.AppliedRows);
        CollectionAssert.AreEqual(new[] { "new" }, databases.TargetPayloads());
    }

    [TestMethod]
    [DataRow(TableComparisonMode.Mirror, "hidden", "visible")]
    [DataRow(TableComparisonMode.Bidirectional, "visible", "hidden")]
    public void FilterCannotTurnAMatchingRowIntoAMissingRow(TableComparisonMode mode, string source, string target)
    {
        using var databases = new TestDatabases();
        databases.Table.ComparisonMode = mode;
        databases.Seed($"INSERT INTO sample VALUES (1, '{source}')", $"INSERT INTO sample VALUES (1, '{target}')");
        var job = databases.CreateJob("payload = 'visible'");

        Assert.ThrowsExactly<ReplicationConflictException>(() => databases.Preview(job));
        CollectionAssert.AreEqual(new[] { target }, databases.TargetPayloads());
    }

    [TestMethod]
    public void MirrorCannotDeleteARowThatAppearedOnTheSourceAfterPreview()
    {
        using var databases = new TestDatabases();
        databases.Table.ComparisonMode = TableComparisonMode.Mirror;
        databases.Seed("", "INSERT INTO sample VALUES (1, 'target only')");
        var job = databases.CreateJob("id = 1");
        var preview = databases.Preview(job);
        databases.Seed("INSERT INTO sample VALUES (1, 'source now exists')", "");

        var result = Apply(job, preview);

        Assert.AreEqual(1L, result.Conflicts);
        Assert.AreEqual(0L, result.AppliedRows);
        CollectionAssert.AreEqual(new[] { "target only" }, databases.TargetPayloads());
    }

    [TestMethod]
    public void MirrorDeletesOnceAndDoesNotIssueAnUpdateForTheSameRow()
    {
        using var databases = new TestDatabases();
        databases.Table.ComparisonMode = TableComparisonMode.Mirror;
        databases.Seed("", """
            INSERT INTO sample VALUES (1, 'target only');
            CREATE TRIGGER no_spurious_update BEFORE UPDATE ON sample
            BEGIN
                SELECT RAISE(ABORT, 'The mirror must not update the row before deleting it');
            END;
            """);
        var job = databases.CreateJob();
        var result = Apply(job, databases.Preview(job));

        Assert.IsTrue(result.Succeeded, result.ErrorMessage);
        Assert.AreEqual(1L, result.AppliedRows);
        Assert.IsEmpty(databases.TargetPayloads());
    }

    [TestMethod]
    public void ReverseUpdateUsesTheOriginalSourceAsItsExpectedState()
    {
        using var databases = new TestDatabases();
        databases.Seed("INSERT INTO sample VALUES (1, 'old source')", "INSERT INTO sample VALUES (1, 'winner')");
        var job = databases.CreateJob();
        var preview = databases.Preview(job);
        preview.ModifiedRows.Single().Direction = RowDirection.ToSource;

        var result = Apply(job, preview);

        Assert.IsTrue(result.Succeeded, result.ErrorMessage);
        Assert.AreEqual(1L, result.AppliedRows);
        var next = databases.Preview(job);
        Assert.IsEmpty(next.ModifiedRows);
    }

    [TestMethod]
    public void ApplyRejectsAnEndpointChangedAfterComparison()
    {
        using var databases = new TestDatabases();
        databases.Seed("INSERT INTO sample VALUES (1, 'new')", "");
        var job = databases.CreateJob();
        var preview = databases.Preview(job);
        job.ConnectionStringDestination = job.ConnectionStringSource;

        var result = Apply(job, preview);

        Assert.IsFalse(result.Succeeded);
        StringAssert.Contains(result.ErrorMessage, "connection changed");
        Assert.IsEmpty(databases.TargetPayloads());
    }

    private static ComparisonApplyResult Apply(ReplicationTaskInfo job, ReplicationPreviewResult preview) =>
        new ComparisonApplyService(Messages()).Apply(job, preview, preview.ModifiedRows, job.SourceTables[0], CancellationToken.None);

    private static MessageHandler Messages() => new(action => action(), _ => { }, _ => { });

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
            var job = CreateJob(filter);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var engine = new Replicator(Messages());
            engine.Replicate(job, timeout.Token);
            return job;
        }

        public ReplicationTaskInfo CreateJob(string filter = null) => new("SQLite regression test")
        {
            DbProviderSource = DbTypeEnum.Sqlite,
            DbProviderDestination = DbTypeEnum.Sqlite,
            ConnectionStringSource = source.ConnectionString,
            ConnectionStringDestination = target.ConnectionString,
            RetrieveDataCondition = filter,
            SourceTables = { Table }
        };

        public ReplicationPreviewResult Preview(ReplicationTaskInfo job)
        {
            var preview = new Replicator(Messages()).Preview(job, Table, new SyncParameters(), CancellationToken.None);
            Assert.IsNotNull(preview, job.Status);
            return preview;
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
