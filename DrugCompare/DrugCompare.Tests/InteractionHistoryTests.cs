using DrugCompare.Application.Models;
using DrugCompare.Application.Services.Contracts;
using DrugCompare.Application.Services.Implementations;
using DrugCompare.Infrastructure.SQLite;
using DrugCompare.ViewModels.Interaction;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DrugCompare.Tests;

[TestClass]
public sealed class InteractionHistoryTests
{
    [TestMethod]
    public async Task SuccessfulCheck_SavesSubstancesAndResultsExactlyOnce()
    {
        var services = new Services { Results = Task.FromResult(new List<InteractionResult>
            { new() { SubstanceA = "A", SubstanceB = "B", Severity = "Major" } }) };
        var vm = Create(services);
        await vm.CheckInteractionsCommand.ExecuteAsync(null);
        Assert.AreEqual(1, services.Saves);
        CollectionAssert.AreEqual(new[] { "A", "B" }, services.SavedSubstances.Select(x => x.Name).ToArray());
        Assert.AreEqual("Major", services.SavedResults.Single().Severity);
        StringAssert.Contains(vm.StatusMessage, "Zapisano w historii");
        Assert.IsTrue(vm.CanWork);
    }

    [TestMethod]
    public async Task SuccessfulCheckWithoutInteractions_IsAlsoSaved()
    {
        var services = new Services();
        var vm = Create(services);
        await vm.CheckInteractionsCommand.ExecuteAsync(null);
        Assert.AreEqual(1, services.Saves);
        Assert.AreEqual(0, services.SavedResults.Count);
        StringAssert.Contains(vm.ResultSummaryMessage, "Brak danych nie oznacza");
    }

    [TestMethod]
    public async Task FailedOrInvalidCheck_IsNeverSaved()
    {
        var services = new Services { Results = Task.FromException<List<InteractionResult>>(new InvalidOperationException("test")) };
        var vm = Create(services);
        vm.AcceptedSubstances.RemoveAt(1);
        await vm.CheckInteractionsCommand.ExecuteAsync(null);
        Assert.AreEqual(0, services.Checks);
        Assert.AreEqual(0, services.Saves);
        vm.AcceptedSubstances.Add(Substance("B"));
        await vm.CheckInteractionsCommand.ExecuteAsync(null);
        Assert.AreEqual(1, services.Checks);
        Assert.AreEqual(0, services.Saves);
        Assert.IsTrue(vm.CanWork);
    }

    [TestMethod]
    public async Task FailedHistorySave_PreservesResultAndReleasesControls()
    {
        var services = new Services
        {
            Save = Task.FromException(new IOException("test")),
            Results = Task.FromResult(new List<InteractionResult>
                { new() { SubstanceA = "A", SubstanceB = "B", Severity = "Moderate" } })
        };
        var vm = Create(services);
        await vm.CheckInteractionsCommand.ExecuteAsync(null);
        Assert.AreEqual(1, vm.InteractionResults.Count);
        Assert.IsNotNull(vm.SelectedInteraction);
        StringAssert.Contains(vm.ResultSummaryMessage, "Moderate");
        StringAssert.Contains(vm.StatusMessage, "Nie udało się zapisać historii");
        Assert.IsTrue(vm.CanWork);
    }

    [TestMethod]
    public async Task PendingSave_BlocksSecondCheckAndClearUntilPersisted()
    {
        var pending = new TaskCompletionSource();
        var services = new Services { Save = pending.Task };
        var vm = Create(services);
        var operation = vm.CheckInteractionsCommand.ExecuteAsync(null);
        Assert.IsTrue(vm.IsBusy);
        StringAssert.Contains(vm.StatusMessage, "Zapisywanie");
        Assert.IsFalse(vm.CheckInteractionsCommand.CanExecute(null));
        Assert.IsFalse(vm.ClearCaseCommand.CanExecute(null));
        await vm.CheckInteractionsCommand.ExecuteAsync(null);
        vm.ClearCaseCommand.Execute(null);
        Assert.AreEqual(1, services.Checks);
        Assert.AreEqual(1, services.Saves);
        Assert.AreEqual(2, vm.AcceptedSubstances.Count);
        pending.SetResult();
        await operation;
        Assert.IsTrue(vm.CanWork);
    }

    [TestMethod]
    public async Task HistoryUsesSnapshotOfCheckedSubstances_NotLaterMutableUiValues()
    {
        var pending = new TaskCompletionSource<List<InteractionResult>>();
        var services = new Services { Results = pending.Task };
        var vm = Create(services);
        var operation = vm.CheckInteractionsCommand.ExecuteAsync(null);
        vm.AcceptedSubstances[0].Name = "changed after check started";
        pending.SetResult([]);
        await operation;
        Assert.AreEqual("A", services.SavedSubstances[0].Name);
    }

    [TestMethod]
    public async Task CheckedCase_PersistsThroughServiceAndSqliteRepository_AndCanBeReadBack()
    {
        var file = Path.Combine(Path.GetTempPath(), $"clinicdaddy-history-{Guid.NewGuid():N}.db");
        var connectionString = new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString();
        try
        {
            await using (var connection = new SqliteConnection(connectionString))
            {
                await connection.OpenAsync();
                await using var command = connection.CreateCommand();
                command.CommandText = "CREATE TABLE fixture (id INTEGER);";
                await command.ExecuteNonQueryAsync();
            }
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
                { ["ConnectionStrings:DefaultConnection"] = connectionString }).Build();
            var repository = new SqliteInteractionHistoryRepository(new SqliteConnectionFactory(config));
            var history = new DrugDataService(null!, null!, null!, repository);
            var vm = Create(new Services(), history);
            await vm.CheckInteractionsCommand.ExecuteAsync(null);
            var records = await history.GetRecentHistoryAsync();
            Assert.AreEqual(1, records.Count);
            StringAssert.Contains(records[0].AcceptedSubstancesText, "A");
            StringAssert.Contains(records[0].AcceptedSubstancesText, "B");
            StringAssert.Contains(records[0].ResultsText, "does not mean");
            StringAssert.Contains(vm.StatusMessage, "Zapisano w historii");
        }
        finally { File.Delete(file); }
    }

    private static ActiveSubstanceItem Substance(string name) => new() { Name = name, NormalizedName = name };
    private static InteractionCheckerViewModel Create(Services s, IInteractionHistoryService? history = null)
    {
        var vm = new InteractionCheckerViewModel(null!, null!, s, null!, history ?? s);
        vm.AcceptedSubstances.Add(Substance("A"));
        vm.AcceptedSubstances.Add(Substance("B"));
        return vm;
    }

    private sealed class Services : IInteractionCheckerService, IInteractionHistoryService
    {
        public Task<List<InteractionResult>> Results { get; set; } = Task.FromResult(new List<InteractionResult>());
        public Task Save { get; set; } = Task.CompletedTask;
        public int Checks { get; private set; }
        public int Saves { get; private set; }
        public List<ActiveSubstanceItem> SavedSubstances { get; private set; } = [];
        public List<InteractionResult> SavedResults { get; private set; } = [];
        public Task<List<InteractionResult>> CheckInteractionsAsync(IReadOnlyCollection<ActiveSubstanceItem> substances)
        { Checks++; return Results; }
        public Task SaveInteractionCheckAsync(IReadOnlyCollection<ActiveSubstanceItem> substances, IReadOnlyCollection<InteractionResult> results)
        { Saves++; SavedSubstances = substances.ToList(); SavedResults = results.ToList(); return Save; }
        public Task<List<InteractionHistoryItem>> GetRecentHistoryAsync(int limit = 20) => Task.FromResult(new List<InteractionHistoryItem>());
    }
}
