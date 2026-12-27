using DrugCompare.Application.Models;
using DrugCompare.Application.Services.Contracts;
using DrugCompare.Features.PolishRegistry;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DrugCompare.Tests;

[TestClass]
public class RegistrySuggestionTests
{
    [TestMethod]
    public async Task SuggestionsComeFromRegistryAndIgnoreStaleResults()
    {
        var service = new Registry();
        var vm = new PolishDrugRegistryViewModel(service, null!);
        vm.SearchText = "ap";
        await Task.Delay(280);
        vm.SearchText = "ibu";
        await Task.Delay(650);
        CollectionAssert.AreEqual(new[] { "Ibuprofen test", "Ibuprofenum" }, vm.SearchSuggestions.ToArray());
        vm.SearchText = "";
        Assert.AreEqual(0, vm.SearchSuggestions.Count);
    }

    private sealed class Registry : IPolishDrugRegistryService
    {
        public async Task<List<PolishDrugRegistryItem>> SearchAsync(string query, int limit = 100)
        {
            await Task.Delay(query == "ap" ? 400 : 10);
            return query == "ap" ? [new() { ProductName = "APAP", ActiveSubstanceText = "Paracetamolum" }]
                : [new() { ProductName = "Ibuprofen test", ActiveSubstanceText = "Ibuprofenum" }];
        }
    }
}
