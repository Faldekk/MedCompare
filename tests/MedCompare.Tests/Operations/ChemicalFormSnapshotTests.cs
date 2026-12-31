using System.Security.Cryptography;
using MedCompare.Application.Models;
using MedCompare.Application.Services.Implementations;
using MedCompare.Features.PolishRegistry;
using MedCompare.Infrastructure.SQLite;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MedCompare.Tests;

[TestClass]
public sealed class ChemicalFormSnapshotTests
{
    [TestMethod]
    public async Task ExplicitCopy_All22FormNamesAndConfirmedUiHandoffWithoutWritesOrModel()
    {
        var path = Environment.GetEnvironmentVariable("CLINICDADDY_FORM_ACCEPTANCE_COPY");
        if (string.IsNullOrWhiteSpace(path)) Assert.Inconclusive("Explicit isolated form-evidence copy required; no active-profile discovery.");
        var active = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClinicDaddy") + Path.DirectorySeparatorChar;
        Assert.IsFalse(Path.GetFullPath(path).StartsWith(active, StringComparison.OrdinalIgnoreCase));
        var factory = SqliteConnectionFactory.ForReadOnlySnapshot(path);
        var before = Hash(path); var resolver = new SqliteRegistryMedicationResolver(factory);
        var all = await resolver.ResolveAllAsync();
        var formNames = all.SelectMany(row => row.Components).Where(row => row.HasChemicalForm).Select(row => row.SourceName).Distinct().ToArray();
        Assert.AreEqual(22, formNames.Length, "Acceptance fixture contains 22 reviewed relationship candidates, not an arbitrary production requirement.");
        Assert.IsTrue(all.Where(row => row.HasChemicalFormMappings).All(row => !row.CanTransfer));
        Console.WriteLine($"Form names={formNames.Length}; pending-complete-products={all.Count(row => row.CanConfirmChemicalForms)}; exact-transfer-products={all.Count(row => row.CanTransfer)}");
        foreach (var componentName in new[] { "Bisoprololi fumaras", "Metformini hydrochloridum", "Formoteroli fumaras dihydricus" })
        {
            var target = all.First(row => row.CanConfirmChemicalForms && row.Components.Any(component => component.SourceName == componentName));
            var checker = RegistryCompositionUiTests.Checker();
            var vm = new PolishDrugRegistryViewModel(new PolishDrugRegistryService(new SqlitePolishDrugRegistryRepository(factory)), null!, medicationResolver: resolver, interactionChecker: checker);
            await vm.SearchAsync(target.Product!.ProductName);
            vm.SelectedResult = vm.Results.First(row => row.Id == target.Product.ProductId);
            await vm.PreviewCompositionCommand.ExecuteAsync(null);
            Assert.IsFalse(vm.CanConfirmComposition); Assert.AreEqual(0, checker.AcceptedSubstances.Count);
            var evidence = vm.CompositionPreview!.Components.First(row => row.HasChemicalForm).ChemicalForm!;
            Assert.IsTrue(vm.CompositionPreview.CanConfirmChemicalForms);
            vm.ChemicalFormAcknowledged = true;
            await vm.ConfirmCompositionCommand.ExecuteAsync(null);
            Assert.IsTrue(checker.RegistryMedications.Single().ChemicalFormsConfirmed);
            Assert.AreEqual(0, checker.InteractionResults.Count, "No automatic checks, history or model calls.");
            Console.WriteLine($"{target.Product.ProductName}: {componentName} / {evidence.FormName} [{evidence.FormUnII}] -> {evidence.ParentName} [{evidence.ParentUnII}]; explicitly confirmed");
        }
        Assert.AreEqual(before, Hash(path)); Console.WriteLine($"Unchanged acceptance copy SHA-256={before}");
    }
    private static string Hash(string path) { using var input = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(input)); }
}
