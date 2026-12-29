using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using MedCompare.Infrastructure.SQLite;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MedCompare.Tests;

[TestClass]
public sealed class PubChemRegistryMappingTests
{
    [TestMethod]
    public async Task ExactStructureMapsEquivalentIdsWithoutRelaxingQualifiedOrAmbiguousNames()
    {
        await Fixture(async (dir, source, fda, artifacts, prior) =>
        {
            var before = Hash(source); var destination = Path.Combine(dir, "mapped.db"); var report = Path.Combine(dir, "report.json");
            await PubChemRegistryMapping.RunAsync(source, destination, fda, artifacts, prior, report);
            Assert.AreEqual(before, Hash(source));
            using var json = JsonDocument.Parse(await File.ReadAllTextAsync(report)); var root = json.RootElement;
            Assert.AreEqual(1, root.GetProperty("NamesAdded").GetInt32());
            Assert.AreEqual(2, root.GetProperty("AliasRowsInserted").GetInt32());
            Assert.AreEqual(2, root.GetProperty("ResolvedAfter").GetInt32());
            var decisions = root.GetProperty("Decisions").EnumerateArray().ToArray();
            Assert.AreEqual("QualifiedOrNonSimpleNameRequiresReview", Reason(decisions, "Alpha hydricum"));
            Assert.AreEqual("CrossSourceAmbiguityRequiresReview", Reason(decisions, "Ambiguum"));
            Assert.AreEqual("NoExactFdaStructureAndLocalIdentity", Reason(decisions, "Betum"));
            await Assert.ThrowsExceptionAsync<ArgumentException>(() => PubChemRegistryMapping.RunAsync(source, destination, fda, artifacts, prior, Path.Combine(dir, "another.json")));
        });
    }

    [TestMethod]
    public async Task GloballyAmbiguousNameCannotMapEvenWithExactLocalSynonym()
    {
        await Fixture(async (dir, source, fda, artifacts, prior) =>
        {
            await File.WriteAllTextAsync(Path.Combine(artifacts, "lookup.json"), """{"IdentifierList":{"CID":[101,999]}}""");
            await Manifest(source, fda, artifacts);
            var report = Path.Combine(dir, "dry.json"); var before = Hash(source);
            await PubChemRegistryMapping.RunAsync(source, null, fda, artifacts, prior, report);
            Assert.AreEqual(before, Hash(source));
            using var json = JsonDocument.Parse(await File.ReadAllTextAsync(report));
            Assert.AreEqual(0, json.RootElement.GetProperty("NamesAdded").GetInt32());
            Assert.AreEqual("MissingOrAmbiguousGlobalNameLookup", Reason(json.RootElement.GetProperty("Decisions").EnumerateArray().ToArray(), "Alphum"));
        });
    }

    [TestMethod]
    public async Task ChangedArtifactsStaleCatalogAndActiveProfileFailBeforeCreatingCopy()
    {
        await Fixture(async (dir, source, fda, artifacts, prior) =>
        {
            var destination = Path.Combine(dir, "never.db"); var report = Path.Combine(dir, "never.json");
            await File.AppendAllTextAsync(Path.Combine(artifacts, "synonyms.json"), " ");
            await Assert.ThrowsExceptionAsync<InvalidDataException>(() => PubChemRegistryMapping.RunAsync(source, destination, fda, artifacts, prior, report));
            Assert.IsFalse(File.Exists(destination)); await Manifest(source, fda, artifacts);
            await File.WriteAllTextAsync(prior, """{"Schema":"urpl-unii-mapping-v1","MappedDatasetId":"stale","Decisions":[]}""");
            await Assert.ThrowsExceptionAsync<InvalidDataException>(() => PubChemRegistryMapping.RunAsync(source, destination, fda, artifacts, prior, report));
            var active = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClinicDaddy", "data", "medcompare.db");
            await Assert.ThrowsExceptionAsync<ArgumentException>(() => PubChemRegistryMapping.RunAsync(source, active, fda, artifacts, prior, report));
            Assert.IsFalse(File.Exists(destination));
        });
    }

    [TestMethod]
    public async Task FailedSecondInsertRollsBackAllAliasesAndPreservesBackup()
    {
        await Fixture(async (dir, source, fda, artifacts, prior) =>
        {
            await Execute(source, "CREATE TRIGGER reject_second BEFORE INSERT ON active_substance_synonyms WHEN NEW.active_substance_id=2 BEGIN SELECT RAISE(ABORT,'fixture');END");
            await Manifest(source, fda, artifacts); var before = Hash(source); var destination = Path.Combine(dir, "failed.db");
            await Assert.ThrowsExceptionAsync<SqliteException>(() => PubChemRegistryMapping.RunAsync(source, destination, fda, artifacts, prior, Path.Combine(dir, "failed.json")));
            Assert.AreEqual(before, Hash(source));
            await using var connection = new SqliteConnection($"Data Source={destination};Mode=ReadOnly;Pooling=False"); await connection.OpenAsync();
            await using var command = connection.CreateCommand(); command.CommandText = "SELECT COUNT(*) FROM active_substance_synonyms";
            Assert.AreEqual(0L, (long)(await command.ExecuteScalarAsync())!);
        });
    }

    [DataTestMethod]
    [DataRow("Rivaroxabanum", true)]
    [DataRow("Alpha hydricum", false)]
    [DataRow("Alphahydricum", false)]
    [DataRow("Alpha-natrium", false)]
    [DataRow("Alpha;Beta", false)]
    public void QualifiedNameGuardIsConservative(string name, bool expected) => Assert.AreEqual(expected, PubChemRegistryMapping.IsUnqualifiedName(name));

    private static string? Reason(JsonElement[] rows, string name) => rows.Single(row => row.GetProperty("Name").GetString() == name).GetProperty("Reason").GetString();
    private static async Task Fixture(Func<string, string, string, string, string, Task> test)
    {
        var dir = Path.Combine(Path.GetTempPath(), "pubchem-mapping-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
        var source = Path.Combine(dir, "source.db"); var fda = Path.Combine(dir, "fda"); var artifacts = Path.Combine(dir, "pubchem"); var prior = Path.Combine(dir, "prior.json");
        Directory.CreateDirectory(fda); Directory.CreateDirectory(artifacts);
        try
        {
            await SqliteSchemaBootstrap.CreateNewAsync(source);
            await Execute(source, """
                INSERT INTO active_substances(id,name,normalized_name,ddinter_id) VALUES(1,'Alpha','alpha','DDInter1'),(2,'Alpha','alpha','DDInter1'),(3,'Beta','beta','DDInter2');
                INSERT INTO polish_drug_registry_items(id,product_name,active_substance_text) VALUES(1,'Latin','Alphum'),(2,'Hydrate','Alpha hydricum'),(3,'Direct','Alpha'),(4,'Conflict','Ambiguum'),(5,'Wrong structure','Betum');
                """);
            var id = await new SqliteRegistryMedicationResolver(SqliteConnectionFactory.ForReadOnlySnapshot(source)).GetDatasetIdAsync();
            await File.WriteAllTextAsync(prior, JsonSerializer.Serialize(new { Schema = "urpl-unii-mapping-v1", MappedDatasetId = id, Decisions = new[] { new { NormalizedName = "ambiguum", Reason = "CrossSourceAmbiguityRequiresReview" } } }));
            Zip(Path.Combine(fda, "UNIIs.zip"), "names.txt", "NAME\tTYPE\tUNII\tDISPLAY_NAME\nAlpha\tof\tAAAAAAAAAA\tALPHA\nBeta\tof\tBBBBBBBBBB\tBETA\n");
            Zip(Path.Combine(fda, "UNII_Data.zip"), "records.txt", "UNII\tDISPLAY_NAME\tINGREDIENT_TYPE\tSUBSTANCE_TYPE\tPUBCHEM\tINCHIKEY\nAAAAAAAAAA\tALPHA\tINGREDIENT SUBSTANCE\tchemical\t101\tAAAAAAAAAAAAAA-BBBBBBBBBB-C\nBBBBBBBBBB\tBETA\tINGREDIENT SUBSTANCE\tchemical\t102\tCCCCCCCCCCCCCC-DDDDDDDDDD-E\n");
            await File.WriteAllTextAsync(Path.Combine(fda, "source.manifest.json"), JsonSerializer.Serialize(new { NamesEntry = "names.txt", RecordsEntry = "records.txt", FilesSha256 = new[] { "UNIIs.zip", "UNII_Data.zip" }.ToDictionary(name => name, name => Hash(Path.Combine(fda, name))) }));
            await File.WriteAllTextAsync(Path.Combine(artifacts, "synonyms.json"), """{"InformationList":{"Information":[{"CID":101,"Synonym":["Alpha","Alphum","Ambiguum"]},{"CID":102,"Synonym":["Beta","Betum"]},{"CID":103}]}}""");
            await File.WriteAllTextAsync(Path.Combine(artifacts, "properties.json"), """{"PropertyTable":{"Properties":[{"CID":101,"InChIKey":"AAAAAAAAAAAAAA-BBBBBBBBBB-C"},{"CID":102,"InChIKey":"XXXXXXXXXXXXXX-YYYYYYYYYY-Z"}]}}""");
            await File.WriteAllTextAsync(Path.Combine(artifacts, "lookup.json"), """{"IdentifierList":{"CID":[101]}}""");
            await File.WriteAllTextAsync(Path.Combine(artifacts, "lookup-beta.json"), """{"IdentifierList":{"CID":[102]}}""");
            await Manifest(source, fda, artifacts); await test(dir, source, fda, artifacts, prior);
        }
        finally { SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }
    private static Task Manifest(string source, string fda, string artifacts)
    {
        const string prefix = "https://pubchem.ncbi.nlm.nih.gov/rest/pug/compound/";
        PubChemRegistryMapping.Artifact A(string name, string kind, string url, string? query = null) => new(name, Hash(Path.Combine(artifacts, name)), prefix + url, kind, query);
        return File.WriteAllTextAsync(Path.Combine(artifacts, "manifest.json"), JsonSerializer.Serialize(new
        {
            Schema = "pubchem-fda-artifacts-v1",
            SourceSnapshotSha256 = Hash(source),
            FdaManifestSha256 = Hash(Path.Combine(fda, "source.manifest.json")),
            Files = new[]{
            A("synonyms.json","synonyms","cid/101,102,103/synonyms/JSON"),A("properties.json","properties","cid/101,102/property/InChIKey/JSON"),
            A("lookup.json","lookup","name/Alphum/cids/JSON?name_type=complete","Alphum"),A("lookup-beta.json","lookup","name/Betum/cids/JSON?name_type=complete","Betum")}
        }));
    }
    private static void Zip(string path, string entry, string contents) { using var archive = ZipFile.Open(path, ZipArchiveMode.Create); using var writer = new StreamWriter(archive.CreateEntry(entry).Open()); writer.Write(contents); }
    private static async Task Execute(string path, string sql) { await using var connection = new SqliteConnection($"Data Source={path};Pooling=False"); await connection.OpenAsync(); await using var command = connection.CreateCommand(); command.CommandText = sql; await command.ExecuteNonQueryAsync(); }
    private static string Hash(string path) { using var file = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(file)); }
}
