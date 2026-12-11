using Microsoft.VisualStudio.TestTools.UnitTesting;
using SimpleDatabaseReplicator.DB;
using SimpleDatabaseReplicator.DB.SchemaCompare;
using SimpleDatabaseReplicator.SQL.Databases;

namespace SimpleDatabaseReplicator.Tests;

[TestClass]
public sealed class SchemaScriptTests
{
    [TestMethod]
    public void SqliteDiffExportsSupportedChangesAndMarksTableRebuilds()
    {
        using var source = OpenSqlite();
        using var target = OpenSqlite();
        source.ExecuteSQL("CREATE TABLE sample (id INTEGER PRIMARY KEY, payload TEXT NOT NULL, added TEXT)");
        target.ExecuteSQL("CREATE TABLE sample (id INTEGER PRIMARY KEY, payload TEXT)");
        var left = DatabaseSchema.Load(source, includePartitions: false);
        var right = DatabaseSchema.Load(target, includePartitions: false);
        var options = new CompareOptions();

        var script = DdlGenerator.Generate(left, right, SchemaComparer.Compare(left, right, options), options);

        Assert.AreEqual(1, script.ManualSteps);
        StringAssert.Contains(script.Text, "-- Manual review: AlterColumnNullability");
        Assert.DoesNotContain("ALTER COLUMN", script.Text);
        target.ExecuteSQL(script.Text);
        Assert.IsTrue(DatabaseSchema.Load(target, false).Tables["main.sample"].Columns.ContainsKey("added"));
    }

    [TestMethod]
    public void PostgreSqlExportDefersForeignKeysAndMarksPartitionDefinitions()
    {
        var schema = new DatabaseSchema(new PostgresDbType());
        var parent = new SchemaTable("demo", "Parent");
        parent.Columns.Add("id", new SchemaColumn { Name = "id", SqlTypeDeclaration = "integer", IsNullable = false });
        parent.PrimaryKey.Add("id");
        var child = new SchemaTable("demo", "Child");
        child.Columns.Add("parent_id", new SchemaColumn { Name = "parent_id", SqlTypeDeclaration = "integer" });
        child.ForeignKeys.Add(new SchemaForeignKey
        {
            Name = "child_parent",
            RefSchema = "demo",
            RefTable = "Parent",
            Columns = { "parent_id" },
            RefColumns = { "id" }
        });
        schema.Tables.Add("demo.Child", child);
        schema.Tables.Add("demo.Parent", parent);
        schema.Tables.Add("demo.Part", new SchemaTable("demo", "Part") { IsPartition = true });

        var script = DdlGenerator.ForExport(schema, new[] { "demo.Child", "demo.Parent", "demo.Part" },
            new CompareOptions { IncludeForeignKeys = true }, CancellationToken.None);

        Assert.AreEqual(1, script.ManualSteps);
        Assert.IsLessThan(script.Text.IndexOf("ADD CONSTRAINT", StringComparison.Ordinal),
            script.Text.IndexOf("CREATE TABLE \"demo\".\"Parent\"", StringComparison.Ordinal));
        Assert.DoesNotContain("CREATE TABLE \"demo\".\"Part\"", script.Text);
    }

    private static DbCon OpenSqlite() =>
        DbCon.Create(new DbConnectionInfo("Data Source=:memory:;Pooling=False", DbTypeEnum.Sqlite));
}
