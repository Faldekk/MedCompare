using MedCompare.Application.Models;
using MedCompare.Application.Services.Contracts;
using MedCompare.Features.PolishRegistry;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MedCompare.Tests;

[TestClass]
public class RegistrySuggestionTests
{
    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task SuggestionsComeFromRegistryAndIgnoreStaleResults(bool staleReplyFirst)
    {
        var service = new ControlledRegistry();
        var vm = new PolishDrugRegistryViewModel(service, null!);
        vm.SearchText = "ap";
        var staleRefresh = vm.SuggestionsRefreshTask;
        await service.FirstCalled.Task.WaitAsync(TimeSpan.FromSeconds(10));
        vm.SearchText = "ibu";
        var currentRefresh = vm.SuggestionsRefreshTask;
        await service.SecondCalled.Task.WaitAsync(TimeSpan.FromSeconds(10));
        if (staleReplyFirst)
        {
            service.FirstResult.SetResult([new() { ProductName = "APAP", ActiveSubstanceText = "Paracetamolum" }]);
            await staleRefresh.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.AreEqual(0, vm.SearchSuggestions.Count, "A cancelled response must not populate suggestions.");
        }
        service.SecondResult.SetResult([new() { ProductName = "Ibuprofen test", ActiveSubstanceText = "Ibuprofenum" }]);
        await currentRefresh.WaitAsync(TimeSpan.FromSeconds(10));
        CollectionAssert.AreEqual(new[] { "Ibuprofen test", "Ibuprofenum" }, vm.SearchSuggestions.ToArray());
        if (!staleReplyFirst)
        {
            service.FirstResult.SetResult([new() { ProductName = "APAP", ActiveSubstanceText = "Paracetamolum" }]);
            await staleRefresh.WaitAsync(TimeSpan.FromSeconds(10));
        }
        CollectionAssert.AreEqual(new[] { "Ibuprofen test", "Ibuprofenum" }, vm.SearchSuggestions.ToArray());
        vm.SearchText = "";
        await vm.SuggestionsRefreshTask.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreEqual(0, vm.SearchSuggestions.Count);
    }

    private sealed class ControlledRegistry : IPolishDrugRegistryService
    {
        public TaskCompletionSource FirstCalled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource SecondCalled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<List<PolishDrugRegistryItem>> FirstResult { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<List<PolishDrugRegistryItem>> SecondResult { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<List<PolishDrugRegistryItem>> SearchAsync(string query, int limit = 100)
        {
            if (query == "ap") { FirstCalled.TrySetResult(); return FirstResult.Task; }
            if (query == "ibu") { SecondCalled.TrySetResult(); return SecondResult.Task; }
            throw new InvalidOperationException($"Unexpected fixture query: {query}");
        }
    }
}
