using System.Security.Cryptography;
using System.Text;
using MedCompare.Application.Models.KnowledgeBase;
using MedCompare.Infrastructure.SQLite;
using MedCompare.Infrastructure.SQLite.KnowledgeBase;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MedCompare.Tests;

[TestClass]
public sealed class ChplRevisionTests
{
    [DataTestMethod]
    [DataRow("success")]
    [DataRow("stale")]
    [DataRow("rollback")]
    public async Task Revision_PreservesOldEvidenceAndIsAtomic(string mode)
    {
        var path = Path.Combine(Path.GetTempPath(), "medcompare-revision-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            await PolishDrugRegistryRepositoryTests.CreateKnowledgeBaseDatabaseAsync(path);
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
                { ["ConnectionStrings:DefaultConnection"] = "Data Source=" + path + ";Pooling=False" }).Build();
            var repo = new SqliteAtomicKnowledgeBaseIngestionRepository(new SqliteConnectionFactory(config));
            var doc = new ChplDocumentRecord { ProductName = "Example", SourceFile = "source.pdf", FileHash = "source-hash", ImportedAt = DateTime.UtcNow };
            await repo.IngestAsync(doc, [new ChplSectionRecord { SectionNumber = "4.5", Text = "Original fragment", CreatedAt = DateTime.UtcNow }]);
            await using var c = new SqliteConnection("Data Source=" + path + ";Pooling=False");
            await c.OpenAsync();
            await using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT id FROM chpl_sections LIMIT 1";
            var oldId = Convert.ToInt64(await cmd.ExecuteScalarAsync());
            if (mode == "rollback")
            {
                cmd.CommandText = "CREATE TRIGGER fail_archive BEFORE UPDATE ON chpl_sections BEGIN SELECT RAISE(ABORT,'test failure'); END;";
                await cmd.ExecuteNonQueryAsync();
            }
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("Original fragment"))).ToLowerInvariant();
            var replacement = new ChplSectionRecord { SectionNumber = "4.5", Text = "Original fragment and the missing continuation", CreatedAt = DateTime.UtcNow };
            if (mode == "stale")
                await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => repo.ReplaceSectionRevisionAsync(doc, oldId, "wrong-hash", replacement));
            else if (mode == "rollback")
                await Assert.ThrowsExceptionAsync<SqliteException>(() => repo.ReplaceSectionRevisionAsync(doc, oldId, hash, replacement));
            else await repo.ReplaceSectionRevisionAsync(doc, oldId, hash, replacement);
            cmd.CommandText = "SELECT COUNT(*) FROM chpl_sections";
            Assert.AreEqual(mode == "success" ? 2L : 1L, Convert.ToInt64(await cmd.ExecuteScalarAsync()));
            cmd.CommandText = "SELECT COUNT(*) FROM knowledge_chunks";
            Assert.AreEqual(mode == "success" ? 2L : 1L, Convert.ToInt64(await cmd.ExecuteScalarAsync()));
            cmd.CommandText = "SELECT text || '|' || review_status FROM chpl_sections WHERE id=" + oldId;
            Assert.AreEqual("Original fragment|" + (mode == "success" ? "rejected" : "needs_review"), await cmd.ExecuteScalarAsync());
            if (mode == "success")
                await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => repo.ReplaceSectionRevisionAsync(doc, oldId, hash, replacement));
        }
        finally { SqliteConnection.ClearAllPools(); File.Delete(path); }
    }
}
