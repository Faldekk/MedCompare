using MedCompare.Application.Models.Rag;
using MedCompare.Infrastructure.SQLite;
using MedCompare.Infrastructure.SQLite.Rag;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MedCompare.Tests;

[TestClass]
[TestCategory("Deterministic")]
public sealed class RagQueryLanguageTests
{
    [TestMethod]
    [DataRow("przeciwwskazania", "contraindications", "4.3")]
    [DataRow("interakcje", "interactions", "4.5")]
    [DataRow("ostrzeżenia", "warnings", "4.4")]
    [DataRow("dawkowanie", "dosage", "4.2")]
    [DataRow("przedawkowanie", "overdose", "4.9")]
    public async Task EnglishQuestionFindsOriginalPolishPassageWithoutMixingProducts(string polishTopic, string englishTopic, string section)
    {
        var path = Path.Combine(Path.GetTempPath(), $"medcompare-query-language-{Guid.NewGuid():N}.db");
        try
        {
            await PolishDrugRegistryRepositoryTests.CreateKnowledgeBaseDatabaseAsync(path);
            await using (var connection = new SqliteConnection($"Data Source={path};Pooling=False"))
            {
                await connection.OpenAsync();
                foreach (var (id, product) in new[] { (1, "FixtureAlpha"), (2, "FixtureBeta") })
                {
                    await using var command = connection.CreateCommand();
                    command.CommandText = """
                        INSERT INTO knowledge_chunks(id,source_type,source_title,product_name,section_number,chunk_text,chunk_hash,review_status,created_at)
                        VALUES($id,'ChPL',$product,$product,$section,$text,$hash,'needs_review','2026-01-01');
                        INSERT INTO knowledge_chunks_fts(rowid,source_title,product_name,section_number,chunk_text)
                        VALUES($id,$product,$product,$section,$text);
                        """;
                    command.Parameters.AddWithValue("$id", id);
                    command.Parameters.AddWithValue("$product", product);
                    command.Parameters.AddWithValue("$section", section);
                    command.Parameters.AddWithValue("$text", polishTopic + " — oryginalny fragment testowy.");
                    command.Parameters.AddWithValue("$hash", "fixture-" + id);
                    await command.ExecuteNonQueryAsync();
                }
            }
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["ConnectionStrings:DefaultConnection"] = $"Data Source={path};Mode=ReadOnly;Pooling=False" }).Build();
            var retriever = new SqliteFtsRagRetriever(new SqliteConnectionFactory(config));
            var polish = await retriever.RetrieveAsync($"Jakie {polishTopic} ma FixtureAlpha?", new RagRetrievalOptions());
            var english = await retriever.RetrieveAsync($"What {englishTopic} does FixtureAlpha have?", new RagRetrievalOptions());
            Assert.AreEqual(1, english.Count);
            CollectionAssert.AreEqual(polish.Select(source => source.Id).ToArray(), english.Select(source => source.Id).ToArray());
            Assert.AreEqual("FixtureAlpha", english[0].ProductName);
            Assert.AreEqual(section, english[0].SectionNumber);
            Assert.AreEqual("needs_review", english[0].ReviewStatus);
            Assert.AreEqual(polishTopic + " — oryginalny fragment testowy.", english[0].ChunkText);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
