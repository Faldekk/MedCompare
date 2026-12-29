using System.Security.Cryptography;
using MedCompare.Application.Services.Implementations;
using MedCompare.Features.PolishRegistry;
using MedCompare.Infrastructure.SQLite;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MedCompare.Tests;

[TestClass]
public sealed class ChebiMappedSnapshotTests
{
    [TestMethod]
    public async Task ExplicitMappedSnapshot_ApapAndAspirinPreviewAndTransferWithoutModelOrWrites()
    {
        var path = Environment.GetEnvironmentVariable("CLINICDADDY_CHEBI_ACCEPTANCE_COPY");
        if (string.IsNullOrWhiteSpace(path)) Assert.Inconclusive("Explicit mapped standalone copy required; no active-profile discovery.");
        var factory = SqliteConnectionFactory.ForReadOnlySnapshot(path);
        static string Hash(string file) { using var stream = File.OpenRead(file); return Convert.ToHexString(SHA256.HashData(stream)); }
        var before = Hash(factory.DatabasePath);
        var checker = RegistryCompositionUiTests.Checker();
        var vm = new PolishDrugRegistryViewModel(new PolishDrugRegistryService(new SqlitePolishDrugRegistryRepository(factory)),
            null!, medicationResolver: new SqliteRegistryMedicationResolver(factory), interactionChecker: checker);
        foreach (var name in new[] { "APAP", "Aspirin" })
        {
            await vm.SearchAsync(name);
            vm.SelectedResult = vm.Results.First(item => item.ProductName.Equals(name, StringComparison.OrdinalIgnoreCase));
            var count = checker.RegistryMedications.Count;
            await vm.PreviewCompositionCommand.ExecuteAsync(null);
            Assert.IsTrue(vm.CompositionPreview!.CanTransfer, vm.CompositionMessage);
            Assert.AreEqual(count, checker.RegistryMedications.Count, "Preview must never add substances.");
            var preview = vm.CompositionPreview;
            await vm.ConfirmCompositionCommand.ExecuteAsync(null);
            Assert.AreEqual(count + 1, checker.RegistryMedications.Count);
            Console.WriteLine($"{name} / {preview.Product!.Strength}: {string.Join(", ", preview.Components.Select(row => row.SourceName + " -> " + row.Substance.Name))}");
        }
        Assert.AreEqual(2, checker.AcceptedSubstances.Count);
        Assert.AreEqual(0, checker.InteractionResults.Count, "No automatic interaction checks/history writes.");
        var repository = new SqliteInteractionRepository(factory);
        var direct = await repository.CheckInteractionsAsync(checker.AcceptedSubstances.ToArray());
        var reversed = await repository.CheckInteractionsAsync(checker.AcceptedSubstances.Reverse().ToArray());
        CollectionAssert.AreEqual(direct.Select(row => $"{row.Severity}|{row.Source}|{row.Message}").Order().ToArray(),
            reversed.Select(row => $"{row.Severity}|{row.Source}|{row.Message}").Order().ToArray(), "Mapped IDs must preserve symmetric interaction lookup.");
        Console.WriteLine($"Read-only DDInter lookup symmetry: {direct.Count} result(s), severities={string.Join(",", direct.Select(row => row.Severity))}. Missing records do not mean safety.");
        Assert.AreEqual(before, Hash(factory.DatabasePath));
        Console.WriteLine($"Mapped snapshot SHA-256 unchanged by UI acceptance: {before}");
    }
}
