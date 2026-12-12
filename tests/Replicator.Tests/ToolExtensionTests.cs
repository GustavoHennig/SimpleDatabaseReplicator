using Microsoft.VisualStudio.TestTools.UnitTesting;
using SimpleDatabaseReplicator.PgLogical;
using SimpleDatabaseReplicator.SQL.Databases;
using SimpleDatabaseReplicator.UI;

namespace SimpleDatabaseReplicator.Tests;

[TestClass]
public sealed class ToolExtensionTests
{
    [TestMethod]
    public void MissingDirectoryIsOptionalAndBrokenDllDoesNotHidePgLogical()
    {
        var directory = Directory.CreateTempSubdirectory("replicator-tools-");
        try
        {
            var errors = new List<string>();
            var path = Path.Combine(directory.FullName, "extensions");
            Assert.IsEmpty(ToolExtensions.Load(path, errors.Add));
            Assert.IsEmpty(errors);

            Directory.CreateDirectory(path);
            File.WriteAllText(Path.Combine(path, "Replicator.Broken.dll"), "invalid");
            File.WriteAllText(Path.Combine(path, "Unrelated.dll"), "ignored");
            var assembly = typeof(PgLogicalTool).Assembly;
            Assert.AreNotSame(typeof(Main).Assembly, assembly);
            File.Copy(assembly.Location, Path.Combine(path, Path.GetFileName(assembly.Location)));

            var tool = ToolExtensions.Load(path, errors.Add).Single();

            Assert.AreEqual("pglogical", tool.Name);
            Assert.AreEqual(DbTypeEnum.Postgres, tool.PairProvider);
            StringAssert.Contains(errors.Single(), "Replicator.Broken.dll");
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
