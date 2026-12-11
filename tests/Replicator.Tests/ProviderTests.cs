using Microsoft.VisualStudio.TestTools.UnitTesting;
using SimpleDatabaseReplicator.DB;
using SimpleDatabaseReplicator.SQL.Databases;
using SqlKata;

namespace SimpleDatabaseReplicator.Tests;

[TestClass]
public class ProviderTests
{
    [TestMethod]
    public void QueryDialectsCompileOrderedPagesAndEscapeIdentifiers()
    {
        Check(new SqlServerDbType(), "odd]name", "[dbo].[odd]]name]", "OFFSET");
        Check(new MysqlDbType(), "odd`name", "`dbo`.`odd``name`", "OFFSET");
        Check(new PostgresDbType(), "odd\"name", "\"dbo\".\"odd\"\"name\"", "OFFSET");

        static void Check(BaseDbType provider, string name, string quoted, string paging)
        {
            Assert.AreEqual(quoted, provider.Qualify("dbo", name));
            var query = new Query("dbo.sample").Where("id", 3).OrderBy("id").Offset(5).Limit(10);
            var compiled = provider.KataCompiler.Compile(query);
            StringAssert.Contains(compiled.Sql, paging);
            StringAssert.Contains(provider.AllTablesCommand, "schema_name");
            StringAssert.Contains(provider.AllTablesCommand, "table_name");
        }
    }

    [TestMethod]
    public void DiscoveryPreservesCompositeOrderAndASeparateRangeColumn()
    {
        using var db = DbCon.Create(new DbConnectionInfo("Data Source=:memory:;Pooling=False", DbTypeEnum.Sqlite));
        db.ExecuteSQL("""CREATE TABLE "mixed '"" name" (a TEXT, b INTEGER, stamp INTEGER UNIQUE, PRIMARY KEY (b, a))""");
        var table = DbSchemaLoader.GetAllTables(db).Single();
        table.ColumnKeyName = "stamp";
        DbSchemaLoader.LoadTableInfoSchema(db, table);
        DbSchemaLoader.LoadTableInfoSchema(db, table);

        CollectionAssert.AreEqual(new[] { "b", "a" }, table.Keys);
        Assert.AreEqual("stamp", table.ColumnKeyName);
        Assert.HasCount(3, table.Columns);
        Assert.IsFalse(table.Columns.Single(c => c.Name == "stamp").IsKey);
    }
}
