using MedCompare.Application.Models;
using MedCompare.Application.Services.Contracts;
using MedCompare.Features.PolishRegistry;
using MedCompare.ViewModels.Interaction;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MedCompare.Tests;

[TestClass]
public sealed class RegistryCompositionUiTests
{
    [TestMethod]
    public async Task ChemicalFormsRequireAcknowledgementRevalidationAndExplicitConfirmation()
    {
        var (vm, checker, resolver) = await Create();
        resolver.Resolve = id => Task.FromResult(FormResult(id));
        await vm.PreviewCompositionCommand.ExecuteAsync(null);
        Assert.IsTrue(vm.RequiresChemicalFormConfirmation);
        Assert.IsFalse(vm.CanConfirmComposition);
        Assert.IsFalse(checker.TryAddRegistryMedication(vm.CompositionPreview!));
        await vm.ConfirmCompositionCommand.ExecuteAsync(null);
        Assert.AreEqual(0, checker.RegistryMedications.Count);
        vm.ChemicalFormAcknowledged = true;
        Assert.IsTrue(vm.CanConfirmComposition);
        await vm.ConfirmCompositionCommand.ExecuteAsync(null);
        Assert.AreEqual(2, resolver.ResolveCalls);
        Assert.IsTrue(checker.RegistryMedications.Single().ChemicalFormsConfirmed);
        Assert.AreEqual("Alpha hydrochloride", checker.RegistryMedications.Single().Components[0].ChemicalForm!.FormName);
        Assert.AreEqual(0, checker.InteractionResults.Count);
        Assert.IsFalse(vm.ChemicalFormAcknowledged);
    }

    [TestMethod]
    public async Task FormAcknowledgementIsInvalidatedBySelectionAndCatalogChanges()
    {
        var (vm, checker, resolver) = await Create(); resolver.Resolve = id => Task.FromResult(FormResult(id));
        await vm.PreviewCompositionCommand.ExecuteAsync(null); vm.ChemicalFormAcknowledged = true;
        vm.SelectedResult = vm.Results[1];
        Assert.IsFalse(vm.ChemicalFormAcknowledged);
        Assert.IsFalse(vm.CanConfirmComposition);
        await vm.PreviewCompositionCommand.ExecuteAsync(null); vm.ChemicalFormAcknowledged = true;
        resolver.Dataset = "changed";
        await vm.ConfirmCompositionCommand.ExecuteAsync(null);
        Assert.AreEqual(0, checker.RegistryMedications.Count);
        Assert.IsFalse(vm.ChemicalFormAcknowledged);
    }

    internal static RegistryMedicationResolution FormResult(long id)
    {
        var result = Result(id);
        return result with
        {
            Status = RegistryMedicationStatus.ChemicalFormConfirmationRequired,
            Components = result.Components.Select((row, index) => index == 0 ? row with
            { ChemicalForm = new("AAAAAAAAAA", "Alpha hydrochloride", "C2H6.ClH", "BBBBBBBBBB", "Alpha", "https://gsrs.ncats.nih.gov/api/v1/substances(AAAAAAAAAA)?view=full", "fixture") } : row).ToArray()
        };
    }
    [TestMethod]
    public async Task PreviewDoesNotAdd_ConfirmationAddsOnceAndRequestsNavigation()
    {
        var (vm, checker, resolver) = await Create();
        var main = new MedCompare.ViewModels.MainViewModel(checker, null!, vm, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!);
        var navigation = 0; vm.InteractionCheckerRequested += () => navigation++;
        await vm.PreviewCompositionCommand.ExecuteAsync(null);
        Assert.AreEqual(0, checker.AcceptedSubstances.Count);
        Assert.IsTrue(vm.CanConfirmComposition);
        await vm.ConfirmCompositionCommand.ExecuteAsync(null);
        Assert.AreEqual(2, checker.AcceptedSubstances.Count);
        Assert.AreEqual(1, checker.RegistryMedications.Count);
        Assert.AreEqual(1, navigation);
        Assert.AreEqual(2, main.SelectedTabIndex);
        Assert.AreEqual(2, resolver.ResolveCalls);
        Assert.AreEqual(0, checker.InteractionResults.Count);
        Assert.IsNull(vm.CompositionPreview);
        await vm.PreviewCompositionCommand.ExecuteAsync(null);
        await vm.ConfirmCompositionCommand.ExecuteAsync(null);
        Assert.AreEqual(2, checker.AcceptedSubstances.Count);
        Assert.AreEqual(1, navigation);
        StringAssert.Contains(vm.CompositionMessage, "już dodany");
    }

    [DataTestMethod]
    [DataRow(RegistryMedicationStatus.PartiallyResolved)]
    [DataRow(RegistryMedicationStatus.Unresolved)]
    [DataRow(RegistryMedicationStatus.MissingComposition)]
    [DataRow(RegistryMedicationStatus.DatasetMismatch)]
    public async Task IncompleteAndMismatchedResultsNeverAdd(RegistryMedicationStatus status)
    {
        var (vm, checker, resolver) = await Create();
        resolver.Resolve = id => Task.FromResult(Result(id) with { Status = status });
        await vm.PreviewCompositionCommand.ExecuteAsync(null);
        Assert.IsFalse(vm.CanConfirmComposition);
        await vm.ConfirmCompositionCommand.ExecuteAsync(null);
        Assert.AreEqual(0, checker.AcceptedSubstances.Count);
    }

    [TestMethod]
    public async Task DatasetChangeAfterPreviewAndDuringSearchBlocksTransfer()
    {
        var (vm, checker, resolver) = await Create();
        await vm.PreviewCompositionCommand.ExecuteAsync(null);
        resolver.Dataset = "changed";
        await vm.ConfirmCompositionCommand.ExecuteAsync(null);
        Assert.AreEqual(RegistryMedicationStatus.DatasetMismatch, vm.CompositionPreview!.Status);
        Assert.AreEqual(0, checker.AcceptedSubstances.Count);
        var service = new RegistryService { OnSearch = () => resolver.Dataset = "changed-again" };
        var other = new PolishDrugRegistryViewModel(service, null!, medicationResolver: resolver, interactionChecker: checker);
        await other.SearchAsync("fixture");
        Assert.AreEqual(0, other.Results.Count);
        Assert.IsFalse(other.CanPreviewComposition);
    }

    [DataTestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public async Task CancelOrSelectionChangeDiscardsLateResult(bool changeSelection, bool confirm)
    {
        var (vm, checker, resolver) = await Create();
        if (confirm) await vm.PreviewCompositionCommand.ExecuteAsync(null);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var completion = new TaskCompletionSource<RegistryMedicationResolution>(TaskCreationOptions.RunContinuationsAsynchronously);
        resolver.Resolve = _ => { entered.SetResult(); return completion.Task; }; // Deliberately ignores cancellation.
        var pending = confirm ? vm.ConfirmCompositionCommand.ExecuteAsync(null) : vm.PreviewCompositionCommand.ExecuteAsync(null);
        await entered.Task;
        Assert.IsTrue(vm.IsResolvingComposition);
        if (changeSelection) vm.SelectedResult = vm.Results[1]; else vm.CancelCompositionCommand.Execute(null);
        completion.SetResult(Result(10));
        await pending;
        Assert.IsNull(vm.CompositionPreview);
        Assert.AreEqual(0, checker.AcceptedSubstances.Count);
        Assert.IsTrue(vm.CanWork);
    }

    [TestMethod]
    public async Task FailureIsSanitizedAndAllowsRetry()
    {
        var (vm, _, resolver) = await Create();
        resolver.Resolve = _ => Task.FromException<RegistryMedicationResolution>(new InvalidOperationException("private SQL/path"));
        await vm.PreviewCompositionCommand.ExecuteAsync(null);
        Assert.IsNull(vm.CompositionPreview);
        Assert.IsFalse(vm.CompositionMessage.Contains("private"));
        Assert.IsTrue(vm.CanPreviewComposition);
    }

    [TestMethod]
    public void SharedSubstancesKeepBothProductOriginsAndClearCaseRemovesThem()
    {
        var checker = Checker();
        Assert.IsTrue(checker.TryAddRegistryMedication(Result(10)));
        checker.InteractionResults.Add(new InteractionResult());
        Assert.IsTrue(checker.TryAddRegistryMedication(Result(11)));
        Assert.AreEqual(0, checker.InteractionResults.Count, "A new product must not appear to have already been checked.");
        Assert.AreEqual(2, checker.AcceptedSubstances.Count);
        Assert.AreEqual(2, checker.RegistryMedications.Count);
        Assert.IsFalse(checker.TryAddRegistryMedication(Result(12) with { DatasetId = "other" }));
        checker.ClearCaseCommand.Execute(null);
        Assert.AreEqual(0, checker.RegistryMedications.Count);
        Assert.AreEqual(0, checker.AcceptedSubstances.Count);
    }

    [TestMethod]
    public async Task BusyCheckerBlocksConfirmationAndNotifiesAvailability()
    {
        var completion = new TaskCompletionSource<List<InteractionResult>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var checker = new InteractionCheckerViewModel(null!, null!, new PendingChecker(completion.Task), null!, null!);
        checker.TryAddRegistryMedication(Result(99));
        var (vm, _, _) = await Create(checker);
        await vm.PreviewCompositionCommand.ExecuteAsync(null);
        var check = checker.CheckInteractionsCommand.ExecuteAsync(null);
        Assert.IsFalse(vm.CanConfirmComposition);
        Assert.IsFalse(checker.TryAddRegistryMedication(Result(10)));
        completion.SetResult([]); await check;
        Assert.IsTrue(vm.CanConfirmComposition);
    }

    internal static InteractionCheckerViewModel Checker() => new(null!, null!, null!, null!, null!);
    private static async Task<(PolishDrugRegistryViewModel, InteractionCheckerViewModel, Resolver)> Create(InteractionCheckerViewModel? checker = null)
    {
        var resolver = new Resolver(); checker ??= Checker();
        var vm = new PolishDrugRegistryViewModel(new RegistryService(), null!, medicationResolver: resolver, interactionChecker: checker);
        await vm.SearchAsync("fixture");
        return (vm, checker, resolver);
    }
    internal static RegistryMedicationResolution Result(long id)
    {
        MedicationSubstanceSelection[] substances = [new(1, "Alpha", "DDInter1", SubstanceMatchStatus.Matched), new(2, "Beta", "DDInter2", SubstanceMatchStatus.Matched)];
        return new("fixture", RegistryMedicationStatus.Resolved, new(id, "RPL-" + id, "Product " + id, "fixture strength", "fixture form", "fixture", null),
            "Alpha; Beta", new("fixture", id, "Product " + id, substances),
            substances.Select(item => new RegistryComponentResolution(item.Name, item, [], "fixture", [])).ToArray(), "fixture");
    }
    private sealed class RegistryService : IPolishDrugRegistryService
    {
        public Action? OnSearch { get; init; }
        public Task<List<PolishDrugRegistryItem>> SearchAsync(string query, int limit = 100)
        { OnSearch?.Invoke(); return Task.FromResult(new List<PolishDrugRegistryItem> { new() { Id = 10, ProductName = "Product 10" }, new() { Id = 11, ProductName = "Product 11" } }); }
    }
    private sealed class Resolver : IRegistryMedicationResolver
    {
        public string Dataset = "fixture";
        public int ResolveCalls;
        public Func<long, Task<RegistryMedicationResolution>> Resolve = id => Task.FromResult(Result(id));
        public Task<string> GetDatasetIdAsync(CancellationToken cancellationToken = default) => Task.FromResult(Dataset);
        public Task<RegistryMedicationResolution> ResolveAsync(long id, string? expectedDatasetId = null, CancellationToken cancellationToken = default)
        {
            ResolveCalls++;
            return expectedDatasetId != Dataset ? Task.FromResult(Result(id) with { Status = RegistryMedicationStatus.DatasetMismatch, Selection = null }) : Resolve(id);
        }
    }
    private sealed class PendingChecker(Task<List<InteractionResult>> task) : IInteractionCheckerService
    { public Task<List<InteractionResult>> CheckInteractionsAsync(IReadOnlyCollection<ActiveSubstanceItem> substances) => task; }
}
