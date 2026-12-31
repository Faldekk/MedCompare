using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using MedCompare.Infrastructure.SQLite;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MedCompare.Tests;

[TestClass]
public sealed class GsrsChemicalFormEvidenceTests
{
    [TestMethod]
    public async Task EvidencePair_RequiresFreshFormConfirmation_WithoutAliases()
    {
        await Fixture(async (dir, source, fda, artifacts, prior) =>
        {
            var destination = Path.Combine(dir, "pair.db");
            await GsrsChemicalFormEvidence.StageAsync(source, destination, fda, artifacts, prior, Path.Combine(dir, "report.json"));
            await Execute(destination, "INSERT INTO active_substances(id,name,normalized_name,ddinter_id) VALUES(3,'Beta','beta','DDInter2')");
            var checker = new CapturingChecker();
            var service = new MedCompare.Infrastructure.SQLite.Rag.SqliteEvidenceInteractionService(SqliteConnectionFactory.ForReadOnlySnapshot(destination), checker);
            var preview = await service.CheckAsync("Salt product + Beta", "", "");
            Assert.IsFalse(preview.Resolved); Assert.IsNotNull(preview.ChemicalFormConfirmationToken); Assert.AreEqual(0, checker.Calls);
            var confirmed = await service.CheckConfirmedAsync("Salt product + Beta", "", "", preview.ChemicalFormConfirmationToken);
            Assert.IsTrue(confirmed.Resolved);
            CollectionAssert.AreEquivalent(new[] { "Alpha", "Beta" }, confirmed.Substances.Select(s => s.Name).ToArray());
            Assert.AreEqual(1, checker.Calls);
            Assert.IsFalse((await service.CheckConfirmedAsync("Beta + Salt product", "", "", preview.ChemicalFormConfirmationToken)).Resolved);
            await Execute(destination, "UPDATE registry_chemical_forms SET source_sha256='broken'");
            Assert.IsFalse((await service.CheckConfirmedAsync("Salt product + Beta", "", "", preview.ChemicalFormConfirmationToken)).Resolved);
            Assert.AreEqual(0L, await Scalar(destination, "SELECT COUNT(*) FROM active_substance_synonyms"));
        });
    }

    private sealed class CapturingChecker : MedCompare.Application.Services.Contracts.IInteractionCheckerService
    {
        public int Calls { get; private set; }
        public Task<List<MedCompare.Application.Models.InteractionResult>> CheckInteractionsAsync(IReadOnlyCollection<MedCompare.Application.Models.ActiveSubstanceItem> substances)
        { Calls++; return Task.FromResult(new List<MedCompare.Application.Models.InteractionResult>()); }
    }

    [TestMethod]
    public async Task ResolverOffersSeparateFormConfirmationAndInvalidatesChangedEvidence()
    {
        await Fixture(async (dir, source, fda, artifacts, prior) =>
        {
            var destination = Path.Combine(dir, "mapped.db");
            await GsrsChemicalFormEvidence.StageAsync(source, destination, fda, artifacts, prior, Path.Combine(dir, "report.json"));
            var resolver = new SqliteRegistryMedicationResolver(SqliteConnectionFactory.ForReadOnlySnapshot(destination));
            var result = await resolver.ResolveAsync(1);
            Assert.AreEqual(MedCompare.Application.Models.RegistryMedicationStatus.ChemicalFormConfirmationRequired, result.Status);
            Assert.IsFalse(result.CanTransfer); Assert.IsTrue(result.CanConfirmChemicalForms);
            Assert.AreEqual("Alpha hydrochloride", result.Components.Single().ChemicalForm!.FormName);
            Assert.AreEqual(0, result.Components.Single().AliasEvidence.Count);
            Assert.IsTrue(result.ConfirmChemicalFormTransfer().CanTransfer);
            await Execute(destination, "UPDATE registry_chemical_forms SET source_sha256='broken'");
            Assert.AreEqual(MedCompare.Application.Models.RegistryMedicationStatus.DatasetMismatch, (await resolver.ResolveAsync(1, result.DatasetId)).Status);
            var invalid = await resolver.ResolveAsync(1);
            Assert.IsFalse(invalid.CanConfirmChemicalForms); Assert.IsFalse(invalid.CanTransfer);
        });
    }

    [TestMethod]
    public async Task MissingOtherComponentAndConflictingParentNeverPermitPartialTransfer()
    {
        await Fixture(async (dir, source, fda, artifacts, prior) =>
        {
            var destination = Path.Combine(dir, "mapped.db");
            await GsrsChemicalFormEvidence.StageAsync(source, destination, fda, artifacts, prior, Path.Combine(dir, "report.json"));
            var resolver = new SqliteRegistryMedicationResolver(SqliteConnectionFactory.ForReadOnlySnapshot(destination));
            await Execute(destination, "UPDATE polish_drug_registry_items SET active_substance_text='Alphi hydrochloridum; Unknown'");
            var partial = await resolver.ResolveAsync(1);
            Assert.IsFalse(partial.CanConfirmChemicalForms); Assert.IsFalse(partial.CanTransfer);
            await Execute(destination, "UPDATE polish_drug_registry_items SET active_substance_text='Alphi hydrochloridum'; UPDATE active_substances SET ddinter_id='DDInter999' WHERE id=2");
            var conflict = await resolver.ResolveAsync(1);
            Assert.IsFalse(conflict.CanConfirmChemicalForms); Assert.IsFalse(conflict.CanTransfer);
            await Execute(destination, "INSERT INTO active_substances(id,name,normalized_name,ddinter_id) VALUES(3,'Unrelated','unrelated','DDInter3'); DELETE FROM registry_chemical_form_parent_links; INSERT INTO registry_chemical_form_parent_links VALUES('AAAAAAAAAA',3,'BBBBBBBBBB','needs_review')");
            var wrongParent = await resolver.ResolveAsync(1);
            Assert.IsFalse(wrongParent.CanConfirmChemicalForms, "Valid DDInter ID alone must not replace the source-confirmed parent name.");
        });
    }
    [TestMethod]
    public async Task StagesDistinctFormAndExplicitParentWithoutAliasesOrTransferApproval()
    {
        await Fixture(async (dir, source, fda, artifacts, prior) =>
        {
            var before = Hash(source); var destination = Path.Combine(dir, "new.db"); var report = Path.Combine(dir, "report.json");
            await GsrsChemicalFormEvidence.StageAsync(source, destination, fda, artifacts, prior, report);
            Assert.AreEqual(before, Hash(source));
            using var json = JsonDocument.Parse(await File.ReadAllTextAsync(report));
            Assert.AreEqual(1, json.RootElement.GetProperty("NamesStaged").GetInt32());
            Assert.AreEqual(2, json.RootElement.GetProperty("LocalParentLinks").GetInt32());
            Assert.IsFalse((await new SqliteRegistryMedicationResolver(SqliteConnectionFactory.ForReadOnlySnapshot(destination)).ResolveAsync(1)).CanTransfer);
            Assert.AreEqual(0L, await Scalar(destination, "SELECT COUNT(*) FROM active_substance_synonyms"));
            Assert.AreEqual(2L, await Scalar(destination, "SELECT COUNT(*) FROM registry_chemical_form_parent_links WHERE review_status='needs_review'"));
            await Assert.ThrowsExceptionAsync<ArgumentException>(() => GsrsChemicalFormEvidence.StageAsync(source, destination, fda, artifacts, prior, Path.Combine(dir, "again.json")));
        });
    }

    [TestMethod]
    public async Task ActiveMoietyAloneIsNotTreatedAsSaltOrIdentityEquivalence()
    {
        await Fixture(async (dir, source, fda, artifacts, prior) =>
        {
            var path = Path.Combine(artifacts, "form.json");
            var text = await File.ReadAllTextAsync(path); await File.WriteAllTextAsync(path, text.Replace("PARENT->SALT/SOLVATE", "PRODRUG->METABOLITE"));
            await Manifest(source, artifacts, prior);
            var destination = Path.Combine(dir, "new.db"); var report = Path.Combine(dir, "report.json");
            await GsrsChemicalFormEvidence.StageAsync(source, destination, fda, artifacts, prior, report);
            Assert.AreEqual(0L, await Scalar(destination, "SELECT COUNT(*) FROM registry_chemical_form_parent_links"));
            Assert.AreEqual(0L, await Scalar(destination, "SELECT COUNT(*) FROM active_substance_synonyms"));
        });
    }

    [TestMethod]
    public async Task SchemaFailureRollsBackNewEvidenceTablesAndPreservesSource()
    {
        await Fixture(async (dir, source, fda, artifacts, prior) =>
        {
            await Execute(source, "CREATE TABLE registry_chemical_form_names(existing_marker TEXT)");
            await Manifest(source, artifacts, prior); var before = Hash(source); var destination = Path.Combine(dir, "failed.db");
            await Assert.ThrowsExceptionAsync<SqliteException>(() => GsrsChemicalFormEvidence.StageAsync(source, destination, fda, artifacts, prior, Path.Combine(dir, "never.json")));
            Assert.AreEqual(before, Hash(source));
            Assert.AreEqual(0L, await Scalar(destination, "SELECT COUNT(*) FROM sqlite_master WHERE name='registry_chemical_forms'"));
        });
    }

    [TestMethod]
    public async Task ChangedEvidenceAndActiveDestinationFailBeforeCreatingCopy()
    {
        await Fixture(async (dir, source, fda, artifacts, prior) =>
        {
            var destination = Path.Combine(dir, "never.db"); var report = Path.Combine(dir, "never.json");
            await File.AppendAllTextAsync(Path.Combine(artifacts, "form.json"), " ");
            await Assert.ThrowsExceptionAsync<InvalidDataException>(() => GsrsChemicalFormEvidence.StageAsync(source, destination, fda, artifacts, prior, report));
            Assert.IsFalse(File.Exists(destination));
            var active = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClinicDaddy", "data", "medcompare.db");
            await Assert.ThrowsExceptionAsync<ArgumentException>(() => GsrsChemicalFormEvidence.StageAsync(source, active, fda, artifacts, prior, report));
        });
    }

    private static async Task Fixture(Func<string, string, string, string, string, Task> test)
    {
        var dir = Path.Combine(Path.GetTempPath(), "gsrs-forms-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
        var source = Path.Combine(dir, "source.db"); var fda = Path.Combine(dir, "fda"); var artifacts = Path.Combine(dir, "artifacts"); var prior = Path.Combine(dir, "prior.json");
        Directory.CreateDirectory(fda); Directory.CreateDirectory(artifacts);
        try
        {
            await SqliteSchemaBootstrap.CreateNewAsync(source);
            await Execute(source, "INSERT INTO active_substances(id,name,normalized_name,ddinter_id) VALUES(1,'Alpha','alpha','DDInter1'),(2,'Alpha','alpha','DDInter1'); INSERT INTO polish_drug_registry_items(id,product_name,active_substance_text) VALUES(1,'Salt product','Alphi hydrochloridum');");
            await File.WriteAllTextAsync(prior, """{"Schema":"urpl-unii-mapping-v1","Decisions":[{"NormalizedName":"alphi hydrochloridum","UnII":"AAAAAAAAAA","Reason":"NoLocalProvenSameUnII","BilingualEvidence":[{"EnglishName":"Alpha hydrochloride","Status":"ExactBilingualRow"}]}]}""");
            Zip(Path.Combine(fda, "UNIIs.zip"), "names.txt", "NAME\tDISPLAY_NAME\tUNII\nAlpha\tALPHA\tBBBBBBBBBB\n");
            Zip(Path.Combine(fda, "UNII_Data.zip"), "records.txt", "UNII\tDISPLAY_NAME\tSUBSTANCE_TYPE\tINGREDIENT_TYPE\nBBBBBBBBBB\tALPHA\tchemical\tINGREDIENT SUBSTANCE\n");
            await File.WriteAllTextAsync(Path.Combine(fda, "source.manifest.json"), JsonSerializer.Serialize(new { NamesEntry = "names.txt", RecordsEntry = "records.txt", FilesSha256 = new[] { "UNIIs.zip", "UNII_Data.zip" }.ToDictionary(name => name, name => Hash(Path.Combine(fda, name))) }));
            await File.WriteAllTextAsync(Path.Combine(artifacts, "form.json"), """{"approvalID":"AAAAAAAAAA","substanceClass":"chemical","names":[{"name":"Alpha hydrochloride","displayName":true}],"structure":{"formula":"C2H6.ClH"},"relationships":[{"type":"ACTIVE MOIETY","relatedSubstance":{"approvalID":"BBBBBBBBBB","refPname":"Alpha"}},{"type":"PARENT->SALT/SOLVATE","relatedSubstance":{"approvalID":"BBBBBBBBBB","refPname":"Alpha"}}]}""");
            await Manifest(source, artifacts, prior); await test(dir, source, fda, artifacts, prior);
        }
        finally { SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }
    private static Task Manifest(string source, string artifacts, string prior) => File.WriteAllTextAsync(Path.Combine(artifacts, "manifest.json"), JsonSerializer.Serialize(new
    {
        Schema = "gsrs-form-artifacts-v1",
        SourceSnapshotSha256 = Hash(source),
        UrplReportSha256 = Hash(prior),
        Files = new[] { new GsrsChemicalFormEvidence.Artifact("Alphi hydrochloridum", "alphi hydrochloridum", "AAAAAAAAAA", "form.json", Hash(Path.Combine(artifacts, "form.json")), "https://gsrs.ncats.nih.gov/api/v1/substances(AAAAAAAAAA)?view=full") }
    }));
    private static async Task<long> Scalar(string path, string sql) { await using var connection = new SqliteConnection($"Data Source={path};Mode=ReadOnly;Pooling=False"); await connection.OpenAsync(); await using var command = connection.CreateCommand(); command.CommandText = sql; return (long)(await command.ExecuteScalarAsync())!; }
    private static async Task Execute(string path, string sql) { await using var connection = new SqliteConnection($"Data Source={path};Pooling=False"); await connection.OpenAsync(); await using var command = connection.CreateCommand(); command.CommandText = sql; await command.ExecuteNonQueryAsync(); }
    private static void Zip(string path, string entry, string contents) { using var archive = ZipFile.Open(path, ZipArchiveMode.Create); using var writer = new StreamWriter(archive.CreateEntry(entry).Open()); writer.Write(contents); }
    private static string Hash(string path) { using var file = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(file)); }
}
