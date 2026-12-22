using DrugCompare.Infrastructure.SQLite;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DrugCompare.Tests.Contracts;

[TestClass]
[TestCategory("Deterministic")]
public class SnapshotContractsTests
{
    [TestMethod]
    public void Snapshot_IsSeparate_ReadOnly_AndCannotOverwrite()
    {
        var source = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".db");
        var target = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".db");
        try
        {
            using (var c = new SqliteConnection($"Data Source={source};Pooling=False"))
            { c.Open(); using var cmd = c.CreateCommand(); cmd.CommandText = "PRAGMA journal_mode=WAL; CREATE TABLE fixture(value TEXT); INSERT INTO fixture VALUES('original')"; cmd.ExecuteNonQuery(); }
            SnapshotExport.Create(source, target);
            Assert.IsFalse(File.Exists(target + "-wal"));
            Assert.IsFalse(File.Exists(target + "-shm"));
            Assert.ThrowsException<IOException>(() => SnapshotExport.Create(source, target));
            Assert.ThrowsException<ArgumentException>(() => SqliteConnectionFactory.ForReadOnlySnapshot(source, source));
            using var snapshot = SqliteConnectionFactory.ForReadOnlySnapshot(target, source).CreateConnection(); snapshot.Open();
            using var mode = snapshot.CreateCommand(); mode.CommandText = "PRAGMA journal_mode";
            Assert.AreEqual("delete", mode.ExecuteScalar());
            using var write = snapshot.CreateCommand(); write.CommandText = "INSERT INTO fixture VALUES('changed')";
            Assert.AreEqual(8, Assert.ThrowsException<SqliteException>(() => write.ExecuteNonQuery()).SqliteErrorCode);
            using var original = new SqliteConnection($"Data Source={source};Mode=ReadOnly;Pooling=False"); original.Open();
            using var count = original.CreateCommand(); count.CommandText = "SELECT COUNT(*) FROM fixture";
            Assert.AreEqual(1L, count.ExecuteScalar());
        }
        finally { File.Delete(target); File.Delete(source); }
    }
}
