using System.Security.Cryptography;
using MedCompare.Application.Services.Implementations;
using MedCompare.Features.PolishRegistry;
using MedCompare.Infrastructure.SQLite;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MedCompare.Tests;

[TestClass]
public sealed class RegistryHandoffSnapshotTests
{
    [TestMethod]
    public async Task ExplicitSnapshot_PreviewsAndConfirmsWithoutWritingOrCheckingInteractions()
    {
        var path = Environment.GetEnvironmentVariable("CLINICDADDY_RPL_HANDOFF_SNAPSHOT");
        if (string.IsNullOrWhiteSpace(path)) Assert.Inconclusive("Explicit standalone snapshot required. No active-profile discovery.");
        var factory = SqliteConnectionFactory.ForReadOnlySnapshot(path);
        static string Hash(string file) { using var stream = File.OpenRead(file); return Convert.ToHexString(SHA256.HashData(stream)); }
        var before = Hash(factory.DatabasePath);
        var checker = RegistryCompositionUiTests.Checker(); // No checker/history/audit services: automatic calls would fail.
        var vm = new PolishDrugRegistryViewModel(new PolishDrugRegistryService(new SqlitePolishDrugRegistryRepository(factory)),
            null!, medicationResolver: new SqliteRegistryMedicationResolver(factory), interactionChecker: checker);
        await vm.SearchAsync("Advagraf");
        Assert.IsTrue(vm.Results.Count >= 2, "This acceptance snapshot needs at least two strengths of Advagraf.");
        var products = vm.Results.Take(2).ToArray();
        foreach (var product in products)
        {
            vm.SelectedResult = product;
            var beforeCount = checker.RegistryMedications.Count;
            await vm.PreviewCompositionCommand.ExecuteAsync(null);
            Assert.IsTrue(vm.CompositionPreview!.CanTransfer, vm.CompositionMessage);
            Assert.AreEqual(beforeCount, checker.RegistryMedications.Count);
            await vm.ConfirmCompositionCommand.ExecuteAsync(null);
            Assert.AreEqual(beforeCount + 1, checker.RegistryMedications.Count);
            Console.WriteLine($"Confirmed RPL {product.Id}: {product.ProductName} / {product.Strength}; retained origins={checker.RegistryMedications.Count}");
        }
        Assert.AreEqual(1, checker.AcceptedSubstances.Count, "Shared verified ingredient is calculated once without losing two origins.");
        foreach (var query in new[] { "Apap", "Apap Extra" })
        {
            await vm.SearchAsync(query);
            vm.SelectedResult = vm.Results.First(item => item.ProductName.Equals(query, StringComparison.OrdinalIgnoreCase));
            await vm.PreviewCompositionCommand.ExecuteAsync(null);
            Assert.IsFalse(vm.CanConfirmComposition, "The acceptance copy has no explicit Latin-name aliases.");
            Console.WriteLine($"Blocked unresolved RPL {vm.SelectedResult.Id}: {vm.SelectedResult.ProductName}; components={vm.CompositionPreview!.Components.Count}");
        }
        Assert.AreEqual(2, checker.RegistryMedications.Count);
        Assert.AreEqual(0, checker.InteractionResults.Count);
        Assert.AreEqual(before, Hash(factory.DatabasePath), "Snapshot bytes must remain unchanged.");
        Console.WriteLine($"Snapshot SHA-256 unchanged: {before}");
    }
}
