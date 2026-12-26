using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DrugCompare.Tests;

[TestClass]
public class GroupEvidenceDiagnostics
{
    [TestMethod]
    public async Task InspectLocalGroupEvidenceAndDatabase_ReadOnly()
    {
        var report = Environment.GetEnvironmentVariable("CLINICDADDY_GROUP_AUDIT");
        if (string.IsNullOrEmpty(report)) Assert.Inconclusive("Explicit new report path required.");
        if (File.Exists(report)) throw new IOException("Report exists.");
        var database = LiveTestDatabase.SnapshotPath();
        await using var connection = new SqliteConnection($"Data Source={database};Mode=ReadOnly;Pooling=False");
        await connection.OpenAsync();
        async Task<List<Dictionary<string, object?>>> Query(string sql)
        {
            await using var command = connection.CreateCommand(); command.CommandText = sql;
            var result = new List<Dictionary<string, object?>>();
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var row = new Dictionary<string, object?>();
                for (var i = 0; i < reader.FieldCount; i++) row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
                result.Add(row);
            }
            return result;
        }
        var result = new
        {
            integrity = await Query("PRAGMA integrity_check"),
            foreignKeys = await Query("PRAGMA foreign_key_check"),
            coverage = await Query("SELECT section_number,review_status,COUNT(*) count FROM knowledge_chunks GROUP BY section_number,review_status"),
            counts = await Query("SELECT (SELECT COUNT(*) FROM polish_drug_registry_items) registry, (SELECT COUNT(*) FROM chpl_documents) documents, (SELECT COUNT(*) FROM knowledge_chunks) chunks, (SELECT COUNT(*) FROM polish_drug_registry_items p WHERE TRIM(COALESCE(chpl_url,''))<>'' AND NOT EXISTS(SELECT 1 FROM chpl_documents d WHERE d.rpl_product_id=p.id)) missingChpl"),
            types = await Query("SELECT product_type, COUNT(*) total FROM polish_drug_registry_items GROUP BY product_type"),
            missingByType = await Query("SELECT product_type,COUNT(*) missing FROM polish_drug_registry_items p WHERE TRIM(COALESCE(chpl_url,''))<>'' AND NOT EXISTS(SELECT 1 FROM chpl_documents d WHERE d.rpl_product_id=p.id) GROUP BY product_type"),
            fts = await Query("SELECT (SELECT COUNT(*) FROM knowledge_chunks k LEFT JOIN knowledge_chunks_fts f ON f.rowid=k.id WHERE f.rowid IS NULL) missing, (SELECT COUNT(*) FROM knowledge_chunks_fts f LEFT JOIN knowledge_chunks k ON k.id=f.rowid WHERE k.id IS NULL) orphaned"),
            emptyChunks = await Query("SELECT COUNT(*) count FROM knowledge_chunks WHERE TRIM(chunk_text)=''"),
            evidence = await Query("""
                SELECT id,product_name,active_substance,section_number,review_status,source_url,chunk_text FROM knowledge_chunks
                WHERE section_number='4.5' AND review_status<>'rejected'
                AND (LOWER(product_name) LIKE '%ibupro%' OR LOWER(product_name) LIKE '%diclo%' OR LOWER(product_name) LIKE '%diklo%'
                  OR LOWER(active_substance) LIKE '%ibupro%' OR LOWER(active_substance) LIKE '%diclo%')
                AND (chunk_text LIKE '%NLPZ%' OR chunk_text LIKE '%niesteroid%') ORDER BY id LIMIT 250
                """)
        };
        await File.WriteAllTextAsync(report, JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
        Assert.AreEqual("ok", result.integrity.Single().Values.Single());
        Assert.AreEqual(0, result.foreignKeys.Count, "Foreign key violations in snapshot.");
        Assert.AreEqual(0L, result.fts.Single()["missing"], "Chunks missing from FTS.");
        Assert.AreEqual(0L, result.fts.Single()["orphaned"], "FTS rows without chunks.");
        Assert.AreEqual(0L, result.emptyChunks.Single()["count"], "Empty knowledge chunks.");
        Console.WriteLine($"Evidence rows: {result.evidence.Count}; foreign key issues: {result.foreignKeys.Count}");
    }
}
