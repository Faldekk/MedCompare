using System.IO.Compression;
using System.Text.Json;
using MedCompare.Application.Models;
using MedCompare.Infrastructure.SQLite;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MedCompare.Tests;

[TestClass]
public sealed class UrplUnIIRegistryMappingTests
{
    [TestMethod]
    public async Task MapsExactRowsButPreservesQualifiedFormsAndCrossSourceConflicts()
    {
        await Fixture(async (dir, source, vocab, prior) =>
        {
            var hash = Hash(source); var mapped = Path.Combine(dir, "mapped.db"); var report = Path.Combine(dir, "result.json");
            await UrplUnIIRegistryMapping.RunAsync(source, mapped, vocab, prior, report);
            Assert.AreEqual(hash, Hash(source)); using var json = JsonDocument.Parse(await File.ReadAllTextAsync(report));
            Assert.AreEqual(2, json.RootElement.GetProperty("NamesAdded").GetInt32());
            Assert.AreEqual(3, json.RootElement.GetProperty("AliasRowsInserted").GetInt32());
            Assert.AreEqual(1, json.RootElement.GetProperty("ResolvedBefore").GetInt32());
            Assert.AreEqual(4, json.RootElement.GetProperty("ResolvedAfter").GetInt32());
            var decisions = json.RootElement.GetProperty("Decisions").EnumerateArray().ToArray();
            Assert.AreEqual("QualifiedNameDiffersInLocalLabel", Reason(decisions, "Beta hydricum"));
            Assert.AreEqual("CrossSourceAmbiguityRequiresReview", Reason(decisions, "Ambiguum"));
            Assert.AreEqual("NoSpecificIngredientDeclared", Reason(decisions, "Homeopatyczny produkt leczniczy"));
            var resolver = new SqliteRegistryMedicationResolver(SqliteConnectionFactory.ForReadOnlySnapshot(mapped));
            Assert.IsFalse((await resolver.ResolveAsync(11)).CanTransfer);
            Assert.IsFalse((await resolver.ResolveAsync(13)).CanTransfer);
            // Repeat only after refreshing classification to the new catalog identity.
            await WritePrior(mapped, prior);
            var repeated = Path.Combine(dir, "repeat.json");
            await UrplUnIIRegistryMapping.RunAsync(mapped, null, vocab, prior, repeated);
            using var again = JsonDocument.Parse(await File.ReadAllTextAsync(repeated));
            Assert.AreEqual(0, again.RootElement.GetProperty("NamesAdded").GetInt32());
        });
    }

    [TestMethod]
    public async Task StaleClassificationChangedInputsAndActivePathsFailBeforeCreatingDestination()
    {
        await Fixture(async (dir, source, vocab, prior) =>
        {
            var destination = Path.Combine(dir, "must-not-exist.db"); var report = Path.Combine(dir, "no.json");
            var manifestPath = Path.Combine(vocab, "source.manifest.json");
            await File.WriteAllTextAsync(manifestPath, """{"Version":"incomplete","NamesEntry":"names.txt","RecordsEntry":"records.txt","FilesSha256":{}}""");
            await Assert.ThrowsExceptionAsync<InvalidDataException>(() => UrplUnIIRegistryMapping.RunAsync(source, destination, vocab, prior, report));
            Assert.IsFalse(File.Exists(destination)); await WriteManifest(vocab);
            File.AppendAllText(Path.Combine(vocab, "entries.json"), " ");
            await Assert.ThrowsExceptionAsync<InvalidDataException>(() => UrplUnIIRegistryMapping.RunAsync(source, destination, vocab, prior, report));
            Assert.IsFalse(File.Exists(destination)); await WriteManifest(vocab);
            await File.WriteAllTextAsync(prior, """{"Schema":"chebi-rpl-exact-v1","MappedDatasetId":"stale","Decisions":[]}""");
            await Assert.ThrowsExceptionAsync<InvalidDataException>(() => UrplUnIIRegistryMapping.RunAsync(source, destination, vocab, prior, report));
            Assert.IsFalse(File.Exists(destination));
            var active = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClinicDaddy", "data", "medcompare.db");
            await Assert.ThrowsExceptionAsync<ArgumentException>(() => UrplUnIIRegistryMapping.RunAsync(source, active, vocab, prior, report));
        });
    }

    [TestMethod]
    public async Task DryRunDoesNotWriteAndInsertFailureRollsBackAllAliases()
    {
        await Fixture(async (dir, source, vocab, prior) =>
        {
            var hash = Hash(source); var report = Path.Combine(dir, "dry.json");
            await UrplUnIIRegistryMapping.RunAsync(source, null, vocab, prior, report); Assert.AreEqual(hash, Hash(source));
            await Assert.ThrowsExceptionAsync<ArgumentException>(() => UrplUnIIRegistryMapping.RunAsync(source, null, vocab, prior, report));
            await Execute(source, "CREATE TRIGGER reject_gamma BEFORE INSERT ON active_substance_synonyms WHEN NEW.active_substance_id=4 BEGIN SELECT RAISE(ABORT,'fixture');END");
            await WritePrior(source, prior); hash = Hash(source); var mapped = Path.Combine(dir, "rollback.db");
            await Assert.ThrowsExceptionAsync<SqliteException>(() => UrplUnIIRegistryMapping.RunAsync(source, mapped, vocab, prior, Path.Combine(dir, "failed.json")));
            Assert.AreEqual(hash, Hash(source));
            await using var connection = new SqliteConnection($"Data Source={mapped};Mode=ReadOnly;Pooling=False"); await connection.OpenAsync();
            await using var command = connection.CreateCommand(); command.CommandText = "SELECT COUNT(*) FROM active_substance_synonyms";
            Assert.AreEqual(0L, (long)(await command.ExecuteScalarAsync())!);
        });
    }

    private static string? Reason(JsonElement[] rows, string name) => rows.Single(row => row.GetProperty("Name").GetString() == name).GetProperty("Reason").GetString();
    private static async Task Fixture(Func<string, string, string, string, Task> test)
    {
        var dir = Path.Combine(Path.GetTempPath(), "urpl-unii-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
        var source = Path.Combine(dir, "source.db"); var vocab = Path.Combine(dir, "vocab"); Directory.CreateDirectory(vocab); var prior = Path.Combine(dir, "prior.json");
        try
        {
            await SqliteSchemaBootstrap.CreateNewAsync(source);
            await Execute(source, """
                INSERT INTO active_substances(id,name,normalized_name,ddinter_id) VALUES
                (1,'English alpha','english alpha','DDInter1'),(2,'English alpha','english alpha','DDInter1'),
                (3,'English beta','english beta','DDInter2'),(4,'Gamma sodium','gamma sodium','DDInter3');
                INSERT INTO polish_drug_registry_items(id,product_name,active_substance_text) VALUES
                (10,'Alpha','Alpha latinum'),(11,'Hydrate','Beta hydricum'),(12,'Gamma','Gamma natricum'),(13,'Conflict','Ambiguum'),
                (14,'Generic','Homeopatyczny produkt leczniczy'),(15,'Mixed','Alpha latinum; Gamma natricum'),(16,'Missing','Not in nomenclature'),(17,'Direct','English alpha');
                """);
            await WritePrior(source, prior); File.WriteAllText(Path.Combine(vocab, "titles.pdf"), "Synthetic source bytes; not an actual PDF.");
            var entries = new
            {
                Schema = "urpl-native-titles-v1",
                SourcePdfSha256 = Hash(Path.Combine(vocab, "titles.pdf")),
                Entries = new[] {
                new UrplUnIIRegistryMapping.Title("Alpha latinum","English alpha",1,2,"ExactBilingualRow",null),
                new UrplUnIIRegistryMapping.Title("Beta hydricum","English beta monohydrate",2,3,"ExactBilingualRow",null),
                new UrplUnIIRegistryMapping.Title("Gamma natricum","Gamma sodium",3,2,"ExactBilingualRow",null),
                new UrplUnIIRegistryMapping.Title("Ambiguum","English alpha",1,5,"ExactBilingualRow",null)}
            };
            File.WriteAllText(Path.Combine(vocab, "entries.json"), JsonSerializer.Serialize(entries));
            WriteZip(Path.Combine(vocab, "UNIIs.zip"), "names.txt", "NAME\tTYPE\tUNII\tDISPLAY_NAME\nEnglish alpha\tof\tAAAAAAAAAA\tENGLISH ALPHA\nEnglish beta\tcn\tBBBBBBBBBB\tENGLISH BETA MONOHYDRATE\nGamma sodium\tof\tCCCCCCCCCC\tGAMMA SODIUM\n");
            WriteZip(Path.Combine(vocab, "UNII_Data.zip"), "records.txt", "UNII\tDISPLAY_NAME\tINGREDIENT_TYPE\tSUBSTANCE_TYPE\nAAAAAAAAAA\tENGLISH ALPHA\tINGREDIENT SUBSTANCE\tchemical\nBBBBBBBBBB\tENGLISH BETA MONOHYDRATE\tINGREDIENT SUBSTANCE\tchemical\nCCCCCCCCCC\tGAMMA SODIUM\tINGREDIENT SUBSTANCE\tchemical\n");
            await WriteManifest(vocab); await test(dir, source, vocab, prior);
        }
        finally { SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }
    private static async Task WritePrior(string source, string prior)
    {
        var id = await new SqliteRegistryMedicationResolver(SqliteConnectionFactory.ForReadOnlySnapshot(source)).GetDatasetIdAsync();
        await File.WriteAllTextAsync(prior, JsonSerializer.Serialize(new { Schema = "chebi-rpl-exact-v1", MappedDatasetId = id, Decisions = new[] { new { NormalizedAlias = "ambiguum", Reason = "AmbiguousChebiName" } } }));
    }
    private static Task WriteManifest(string vocab) => File.WriteAllTextAsync(Path.Combine(vocab, "source.manifest.json"), JsonSerializer.Serialize(new { Version = "synthetic", NamesEntry = "names.txt", RecordsEntry = "records.txt", FilesSha256 = new[] { "titles.pdf", "entries.json", "UNIIs.zip", "UNII_Data.zip" }.ToDictionary(name => name, name => Hash(Path.Combine(vocab, name))) }));
    private static void WriteZip(string path, string entry, string text)
    { using var zip = ZipFile.Open(path, ZipArchiveMode.Create); using var writer = new StreamWriter(zip.CreateEntry(entry).Open()); writer.Write(text); }
    private static async Task Execute(string path, string sql)
    { await using var connection = new SqliteConnection($"Data Source={path};Pooling=False"); await connection.OpenAsync(); await using var command = connection.CreateCommand(); command.CommandText = sql; await command.ExecuteNonQueryAsync(); }
    private static string Hash(string path) { using var stream = File.OpenRead(path); return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream)); }
}
