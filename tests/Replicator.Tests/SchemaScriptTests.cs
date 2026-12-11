using Microsoft.VisualStudio.TestTools.UnitTesting;
using SimpleDatabaseReplicator.DB;
using SimpleDatabaseReplicator.DB.SchemaCompare;
using SimpleDatabaseReplicator.SQL.Databases;

namespace SimpleDatabaseReplicator.Tests;

[TestClass]
public sealed class SchemaScriptTests
{
    [TestMethod]
    public void SqliteCatalogRoundTripsComplexDefaultsForeignKeysAndExpressionIndexes()
    {
        using var source = OpenSqlite();
        using var target = OpenSqlite();
        source.ExecuteSQL("""
            CREATE TABLE parent (id INTEGER PRIMARY KEY AUTOINCREMENT);
            CREATE TABLE child (
                id INTEGER PRIMARY KEY, parent_id INTEGER REFERENCES parent(id) ON DELETE CASCADE,
                "full name" TEXT DEFAULT 'last, first', price DECIMAL(12, 2) CHECK (price >= 0)
            );
            CREATE UNIQUE INDEX ix_child ON child (lower("full name"), price DESC) WHERE price > 0;
            """);
        var schema = DatabaseSchema.Load(source, false);
        var child = schema.Tables["main.child"];
        Assert.AreEqual("'last, first'", child.Columns["full name"].DefaultExpression);
        Assert.AreEqual("DECIMAL(12, 2)", child.Columns["price"].SqlTypeDeclaration);
        Assert.AreEqual("parent", child.ForeignKeys.Single().RefTable);
        Assert.IsTrue(child.Indexes.Single().IsUnique);

        var options = new CompareOptions();
        var script = DdlGenerator.ForExport(schema, schema.Tables.Keys.ToList(), options, CancellationToken.None);
        Assert.AreEqual(0, script.ManualSteps);
        StringAssert.Contains(script.Text, "ON DELETE CASCADE");
        StringAssert.Contains(script.Text, "AUTOINCREMENT");
        target.ExecuteSQL(script.Text);
        target.ExecuteSQL(script.Text);
        Assert.IsEmpty(SchemaComparer.Compare(schema, DatabaseSchema.Load(target, false), options));
    }

    [TestMethod]
    public void SchemaDiffFlagsReorderedKeysAndChangedDefaultsForReview()
    {
        using var source = OpenSqlite();
        using var target = OpenSqlite();
        source.ExecuteSQL("CREATE TABLE t (a INTEGER, b TEXT DEFAULT 'X', PRIMARY KEY (a,b))");
        target.ExecuteSQL("CREATE TABLE t (a INTEGER, b TEXT DEFAULT 'x', PRIMARY KEY (b,a))");
        var left = DatabaseSchema.Load(source, false);
        var right = DatabaseSchema.Load(target, false);
        Assert.HasCount(1, SchemaComparer.Compare(left, right, new CompareOptions()));
        var options = new CompareOptions { IncludeDefaults = true };
        var script = DdlGenerator.Generate(left, right, SchemaComparer.Compare(left, right, options), options);
        Assert.AreEqual(2, script.ManualSteps);
        StringAssert.Contains(script.Text, "ChangeDefault");
        StringAssert.Contains(script.Text, "ChangePrimaryKey");
    }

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

    [TestMethod]
    public void PostgresExportRetainsIndexExpressionsAndReferentialActions()
    {
        var schema = new DatabaseSchema(new PostgresDbType());
        var table = new SchemaTable("public", "items");
        table.Columns.Add("id", new SchemaColumn { Name = "id", SqlTypeDeclaration = "integer" });
        table.Columns.Add("next_id", new SchemaColumn
        {
            Name = "next_id", SqlTypeDeclaration = "integer", IsGenerated = true,
            GenerationKind = "STORED", DefaultExpression = "id + 1"
        });
        table.Indexes.Add(new SchemaIndex { Name = "ix", CreateSql = "CREATE INDEX ix ON public.items USING btree ((id + 1) DESC)" });
        table.ForeignKeys.Add(new SchemaForeignKey
        {
            Name = "related", RefSchema = "public", RefTable = "items",
            Definition = "FOREIGN KEY (id) REFERENCES public.items(id) ON DELETE CASCADE"
        });
        table.PrimaryKey.Add("id");
        schema.Tables.Add("public.items", table);
        var script = DdlGenerator.ForExport(schema, new[] { "public.items" }, new CompareOptions(), CancellationToken.None);
        StringAssert.Contains(script.Text, "GENERATED ALWAYS AS (id + 1) STORED");
        StringAssert.Contains(script.Text, "CREATE INDEX IF NOT EXISTS ix ON public.items USING btree ((id + 1) DESC)");
        StringAssert.Contains(script.Text, "ON DELETE CASCADE");
    }

    [TestMethod]
    public void GuardCannotHideAChangedIndexDefinition()
    {
        using var source = OpenSqlite();
        using var target = OpenSqlite();
        source.ExecuteSQL("CREATE TABLE t (a INTEGER); CREATE INDEX ix ON t(a DESC)");
        target.ExecuteSQL("CREATE TABLE t (a INTEGER); CREATE INDEX ix ON t(a)");
        var left = DatabaseSchema.Load(source, false);
        var right = DatabaseSchema.Load(target, false);
        var options = new CompareOptions();
        var script = DdlGenerator.Generate(left, right, SchemaComparer.Compare(left, right, options), options);
        Assert.AreEqual(1, script.ManualSteps);
        Assert.DoesNotContain("CREATE INDEX", script.Text);
    }

    [TestMethod]
    public void MissingDialectProducesOnlyManualSteps()
    {
        var schema = new DatabaseSchema(new SqlServerDbType());
        schema.Tables.Add("dbo.sample", new SchemaTable("dbo", "sample"));
        var script = DdlGenerator.ForExport(schema, new[] { "dbo.sample" }, new CompareOptions(), CancellationToken.None);
        Assert.AreEqual(1, script.ManualSteps);
        StringAssert.StartsWith(script.Text, "-- Manual review:");
        Assert.DoesNotContain("CREATE TABLE", script.Text);
    }

    private static DbCon OpenSqlite() =>
        DbCon.Create(new DbConnectionInfo("Data Source=:memory:;Pooling=False", DbTypeEnum.Sqlite));
}
