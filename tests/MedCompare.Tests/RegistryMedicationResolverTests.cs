using System.Security.Cryptography;
using MedCompare.Application.Models;
using MedCompare.Infrastructure.SQLite;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MedCompare.Tests;

[TestClass]
[TestCategory("Deterministic")]
public sealed class RegistryMedicationResolverTests
{
    [TestMethod]
    public async Task ExactRplProductResolvesEntireCompositionWithoutUsingUnrelatedDrugIdsOrWriting()
    {
        await Fixture(async (path, resolver) =>
        {
            await Execute(path, """
                INSERT INTO drugs(id,name,normalized_name) VALUES(10,'Synthetic product','synthetic product');
                INSERT INTO drug_active_substances(drug_id,active_substance_id) VALUES(10,9);
                INSERT INTO polish_drug_registry_items(id,rpl_id,product_name,active_substance_text,strength,pharmaceutical_form) VALUES
                (10,'RPL-10','Synthetic product',' Alpha ; Beta ','500 mg','tablet'),
                (11,'RPL-11','Synthetic product','Gamma','1000 mg','solution');
                """);
            var hash = SHA256.HashData(await File.ReadAllBytesAsync(path));
            var token = await resolver.GetDatasetIdAsync();
            var result = await resolver.ResolveAsync(10, token);
            Assert.AreEqual(RegistryMedicationStatus.Resolved, result.Status);
            Assert.IsTrue(result.CanTransfer);
            Assert.AreEqual("500 mg", result.Product!.Strength);
            Assert.AreEqual("RPL-10", result.Selection!.RegistryId);
            Assert.AreEqual(" Alpha ; Beta ", result.RawComposition);
            CollectionAssert.AreEqual(new[] { "Alpha", "Beta" }, result.Components.Select(component => component.SourceName).ToArray());
            CollectionAssert.AreEqual(new long?[] { 1, 2 }, result.Selection.Substances.Select(component => component.LocalSubstanceId).ToArray());
            Assert.IsFalse(result.Selection.Substances.Any(component => component.Name == "Gamma"));
            var otherVariant = await resolver.ResolveAsync(11, token);
            Assert.AreEqual("1000 mg", otherVariant.Product!.Strength);
            Assert.AreEqual(9L, otherVariant.Selection!.Substances.Single().LocalSubstanceId);
            CollectionAssert.AreEqual(hash, SHA256.HashData(await File.ReadAllBytesAsync(path)));
        });
    }

    [DataTestMethod]
    [DataRow("Alpha;Unknown", RegistryMedicationStatus.PartiallyResolved, 2)]
    [DataRow("Unknown", RegistryMedicationStatus.Unresolved, 1)]
    [DataRow(null, RegistryMedicationStatus.MissingComposition, 0)]
    [DataRow("", RegistryMedicationStatus.MissingComposition, 0)]
    [DataRow("Alpha;;Beta", RegistryMedicationStatus.InvalidComposition, 0)]
    [DataRow("Alpha; ", RegistryMedicationStatus.InvalidComposition, 0)]
    [DataRow("Alpha+Beta", RegistryMedicationStatus.Unresolved, 1)]
    [DataRow("Alpha,Beta", RegistryMedicationStatus.Unresolved, 1)]
    [DataRow("Alpha/Beta", RegistryMedicationStatus.Unresolved, 1)]
    public async Task MissingPartialOrUnrecognisedCompositionNeverTransfersAResolvedSubset(string? composition, RegistryMedicationStatus status, int count)
    {
        await Fixture(async (path, resolver) =>
        {
            await AddProduct(path, composition);
            var result = await resolver.ResolveAsync(10);
            Assert.AreEqual(status, result.Status);
            Assert.AreEqual(count, result.Components.Count);
            Assert.AreEqual(composition, result.RawComposition);
            Assert.IsFalse(result.CanTransfer);
            if (count > 0) Assert.AreEqual(count, result.Selection!.Substances.Count, "Unresolved elements must not be dropped.");
        });
    }

    [DataTestMethod]
    [DataRow("Synthetic A+B")]
    [DataRow("Synthetic A,B")]
    [DataRow("Synthetic A/B")]
    public async Task PunctuationInsideAnExactSubstanceNameIsNotSplit(string name)
    {
        await Fixture(async (path, resolver) =>
        {
            await Execute(path, "INSERT INTO active_substances(id,name,normalized_name,ddinter_id) VALUES(4,$name,$name,'DDInter4')", ("$name", name));
            await AddProduct(path, name);
            var result = await resolver.ResolveAsync(10);
            Assert.IsTrue(result.CanTransfer);
            Assert.AreEqual(1, result.Components.Count);
            Assert.AreEqual(4L, result.Selection!.Substances.Single().LocalSubstanceId);
        });
    }

    [DataTestMethod]
    [DataRow("DDInter1", SubstanceMatchStatus.Matched)]
    [DataRow("DDInter99", SubstanceMatchStatus.ConflictingUpstreamIds)]
    [DataRow(null, SubstanceMatchStatus.MissingUpstreamId)]
    [DataRow("invalid", SubstanceMatchStatus.InvalidUpstreamId)]
    public async Task ExplicitAliasTargetsUseSharedIdentityRulesAndRetainMappingEvidence(string? upstream, SubstanceMatchStatus expected)
    {
        await Fixture(async (path, resolver) =>
        {
            await AddProduct(path, "Latinum");
            await Execute(path, "INSERT INTO active_substances(id,name,normalized_name,ddinter_id) VALUES(3,'Alpha','alpha',$identity)", ("$identity", upstream));
            await Execute(path, """
                INSERT INTO active_substance_synonyms(active_substance_id,synonym,normalized_synonym,source,created_at) VALUES
                (1,'Latinum','latinum','fixture explicit alias','fixture'),(3,'Latinum','latinum','fixture second alias','fixture');
                """);
            var result = await resolver.ResolveAsync(10);
            var component = result.Components.Single();
            Assert.AreEqual(expected, component.Substance.MatchStatus);
            Assert.AreEqual("Latinum", component.SourceName);
            Assert.AreEqual(2, component.Candidates.Count);
            Assert.AreEqual(2, component.AliasEvidence.Count);
            Assert.AreEqual("fixture explicit alias", component.AliasEvidence[0].Source);
            Assert.AreEqual(expected == SubstanceMatchStatus.Matched, result.CanTransfer);
            if (result.CanTransfer) Assert.AreEqual(1L, component.Substance.LocalSubstanceId);
            else Assert.IsNull(component.Substance.LocalSubstanceId);
        });
    }

    [TestMethod]
    public async Task DirectNameDoesNotHideAConflictingExplicitAlias()
    {
        await Fixture(async (path, resolver) =>
        {
            await AddProduct(path, "Alpha");
            await Execute(path, "INSERT INTO active_substance_synonyms(active_substance_id,synonym,normalized_synonym,source,created_at) VALUES(2,'Alpha','alpha','fixture conflict','fixture')");
            var result = await resolver.ResolveAsync(10);
            Assert.AreEqual(SubstanceMatchStatus.ConflictingUpstreamIds, result.Components.Single().Substance.MatchStatus);
            Assert.IsFalse(result.CanTransfer);
        });
    }

    [TestMethod]
    public async Task DatasetIdentityIgnoresPathAndHistoryButDetectsCatalogAndAliasChanges()
    {
        await Fixture(async (path, resolver) =>
        {
            await AddProduct(path, "Alpha");
            var original = await resolver.GetDatasetIdAsync();
            await Execute(path, "INSERT INTO interaction_history(accepted_substances_text,results_text,highest_severity,created_at) VALUES('fixture','fixture','None','fixture')");
            Assert.AreEqual(original, await resolver.GetDatasetIdAsync());
            var copied = Path.Combine(Path.GetDirectoryName(path)!, "renamed-copy.db");
            File.Copy(path, copied);
            var copyResolver = new SqliteRegistryMedicationResolver(SqliteConnectionFactory.ForReadOnlySnapshot(copied));
            Assert.AreEqual(original, await copyResolver.GetDatasetIdAsync());
            await Execute(path, "UPDATE polish_drug_registry_items SET strength='changed variant' WHERE id=10");
            var changed = await resolver.GetDatasetIdAsync();
            Assert.AreNotEqual(original, changed);
            var mismatch = await resolver.ResolveAsync(10, original);
            Assert.AreEqual(RegistryMedicationStatus.DatasetMismatch, mismatch.Status);
            Assert.IsNull(mismatch.Selection);
            Assert.IsNull(mismatch.Product, "Do not reinterpret an old local ID as a product from the new catalog.");
            Assert.IsFalse(mismatch.CanTransfer);
            await Execute(path, "INSERT INTO active_substance_synonyms(active_substance_id,synonym,normalized_synonym,source,created_at) VALUES(1,'Alias','alias','fixture','fixture')");
            Assert.AreNotEqual(changed, await resolver.GetDatasetIdAsync());
        });
    }

    [TestMethod]
    public async Task UnknownProductDoesNotFallBackToSameDrugTableIdAndCancellationIsObserved()
    {
        await Fixture(async (path, resolver) =>
        {
            await Execute(path, "INSERT INTO drugs(id,name,normalized_name) VALUES(10,'Other product','other'); INSERT INTO drug_active_substances(drug_id,active_substance_id) VALUES(10,1)");
            var missing = await resolver.ResolveAsync(10);
            Assert.AreEqual(RegistryMedicationStatus.ProductNotFound, missing.Status);
            Assert.IsFalse(missing.CanTransfer);
            using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
            await Assert.ThrowsExceptionAsync<OperationCanceledException>(() => resolver.ResolveAsync(10, cancellationToken: cancellation.Token));
            await Assert.ThrowsExceptionAsync<ArgumentOutOfRangeException>(() => resolver.ResolveAsync(0));
        });
    }

    [TestMethod]
    public async Task WholeCatalogUsesTheSameRulesAndDatasetAsIndividualResolution()
    {
        await Fixture(async (path, resolver) =>
        {
            await AddProduct(path, "Alpha; Unknown");
            await Execute(path, """
                INSERT INTO polish_drug_registry_items(id,product_name,active_substance_text) VALUES
                (11,'Complete','Alpha; Beta'),(12,'Missing',NULL),(13,'Invalid','Alpha;;Beta'),(14,'Alias','Latinum');
                INSERT INTO active_substance_synonyms(active_substance_id,synonym,normalized_synonym,source,created_at)
                VALUES(1,'Latinum','latinum','fixture','fixture');
                """);
            var all = await resolver.ResolveAllAsync();
            Assert.AreEqual(5, all.Count);
            Assert.AreEqual(1, all.Select(result => result.DatasetId).Distinct().Count());
            foreach (var result in all)
            {
                var individual = await resolver.ResolveAsync(result.Product!.ProductId);
                Assert.AreEqual(System.Text.Json.JsonSerializer.Serialize(individual), System.Text.Json.JsonSerializer.Serialize(result));
            }
            using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
            await Assert.ThrowsExceptionAsync<OperationCanceledException>(() => resolver.ResolveAllAsync(cancellation.Token));
        });
    }

    [TestMethod]
    public async Task GlobalAuditExportsUnapprovedCandidatesWithoutChangingAliasesOrSnapshot()
    {
        await Fixture(async (path, resolver) =>
        {
            await AddProduct(path, "Unknown Latin Name");
            await Execute(path, """
                INSERT INTO drugs(id,name,normalized_name) VALUES(10,'Synthetic product','synthetic product');
                INSERT INTO drug_active_substances(drug_id,active_substance_id) VALUES(10,1),(10,2);
                """);
            var before = await resolver.ResolveAsync(10);
            var reportPath = Path.Combine(Path.GetDirectoryName(path)!, "mapping.json");
            await RegistryMappingAudit.ExportAsync(path, reportPath);
            using var report = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(reportPath));
            Assert.AreEqual(1, report.RootElement.GetProperty("ProductCount").GetInt32());
            Assert.IsTrue(report.RootElement.GetProperty("SnapshotUnchanged").GetBoolean());
            var component = report.RootElement.GetProperty("Components")[0];
            Assert.AreEqual(2, component.GetProperty("ProposedCandidates").GetArrayLength());
            StringAssert.Contains(component.GetProperty("ProposalEvidence").GetString()!, "NOT proof");
            var after = await resolver.ResolveAsync(10);
            Assert.AreEqual(before.DatasetId, after.DatasetId);
            Assert.IsFalse(after.CanTransfer, "Advisory proposals must never silently become accepted synonyms.");
            await Assert.ThrowsExceptionAsync<IOException>(() => RegistryMappingAudit.ExportAsync(path, reportPath));
            await Assert.ThrowsExceptionAsync<ArgumentException>(() => RegistryMappingAudit.ExportAsync(path, "relative.json"));
        });
    }

    private static Task AddProduct(string path, string? composition) => Execute(path,
        "INSERT INTO polish_drug_registry_items(id,rpl_id,product_name,active_substance_text,strength) VALUES(10,'RPL-10','Synthetic product',$composition,'fixture strength')",
        ("$composition", composition));

    private static async Task Execute(string path, string sql, params (string Name, object? Value)[] parameters)
    {
        await using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand(); command.CommandText = sql;
        foreach (var parameter in parameters) command.Parameters.AddWithValue(parameter.Name, parameter.Value ?? DBNull.Value);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task Fixture(Func<string, SqliteRegistryMedicationResolver, Task> test)
    {
        var directory = Path.Combine(Path.GetTempPath(), "registry-resolver-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "fixture.db");
        try
        {
            await SqliteSchemaBootstrap.CreateNewAsync(path);
            await Execute(path, "INSERT INTO active_substances(id,name,normalized_name,ddinter_id) VALUES(1,'Alpha','alpha','DDInter1'),(2,'Beta','beta','DDInter2'),(9,'Gamma','gamma','DDInter9')");
            await test(path, new SqliteRegistryMedicationResolver(SqliteConnectionFactory.ForReadOnlySnapshot(path)));
        }
        finally { SqliteConnection.ClearAllPools(); Directory.Delete(directory, true); }
    }
}
