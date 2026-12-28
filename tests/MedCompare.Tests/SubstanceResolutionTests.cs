using System.Security.Cryptography;
using MedCompare.Application.Models;
using MedCompare.Application.Services.Contracts;
using MedCompare.Infrastructure.SQLite;
using MedCompare.ViewModels.Interaction;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MedCompare.Tests;

[TestClass]
[TestCategory("Deterministic")]
public sealed class SubstanceResolutionTests
{
    [DataTestMethod]
    [DataRow("DDInter99", "Synthetic A", SubstanceMatchStatus.ConflictingUpstreamIds)]
    [DataRow(null, "Synthetic A", SubstanceMatchStatus.MissingUpstreamId)]
    [DataRow("", "Synthetic A", SubstanceMatchStatus.MissingUpstreamId)]
    [DataRow("invalid", "Synthetic A", SubstanceMatchStatus.InvalidUpstreamId)]
    [DataRow("DDInter1", "Different molecule", SubstanceMatchStatus.AmbiguousName)]
    [DataRow("DDInter1", "Synthetic-A", SubstanceMatchStatus.Matched)]
    public async Task LookupReturnsTypedDiagnosticsWithoutChangingSnapshot(string? upstreamId, string name, SubstanceMatchStatus expected)
    {
        await WithDatabase(async (path, connection) =>
        {
            await Execute(connection, "INSERT INTO active_substances(id,name,normalized_name,ddinter_id) VALUES(1,'Synthetic A','synthetic_a','DDInter1')");
            await using (var insert = connection.CreateCommand())
            {
                insert.CommandText = "INSERT INTO active_substances(id,name,normalized_name,ddinter_id) VALUES(3,@name,'synthetic a',@identity)";
                insert.Parameters.AddWithValue("@name", name);
                insert.Parameters.AddWithValue("@identity", (object?)upstreamId ?? DBNull.Value);
                await insert.ExecuteNonQueryAsync();
            }
            await connection.CloseAsync();
            var before = SHA256.HashData(await File.ReadAllBytesAsync(path));
            var repository = new SqliteSubstanceRepository(SqliteConnectionFactory.ForReadOnlySnapshot(path));
            foreach (var spelling in new[] { "synthetic-a", " SYNTHETIC_  A " })
            {
                var result = (await repository.FindActiveSubstanceAsync(spelling))!;
                Assert.AreEqual(expected, result.MatchStatus);
                Assert.AreEqual(expected != SubstanceMatchStatus.Matched, result.RequiresDisambiguation);
                if (expected == SubstanceMatchStatus.Matched) Assert.AreEqual(1L, result.DatabaseId);
                else Assert.IsNull(result.DatabaseId, "A collision must not select an arbitrary local ID.");
            }
            CollectionAssert.AreEqual(before, SHA256.HashData(await File.ReadAllBytesAsync(path)));
        });
    }

    [TestMethod]
    public async Task UniqueRecordWithoutUpstreamIdIsNotConfusedWithDuplicateIdentityConflict()
    {
        await WithDatabase(async (path, connection) =>
        {
            await Execute(connection, "INSERT INTO active_substances(id,name,normalized_name) VALUES(1,'Synthetic A','synthetic-a')");
            var repository = new SqliteSubstanceRepository(SqliteConnectionFactory.ForReadOnlySnapshot(path));
            var match = (await repository.FindActiveSubstanceAsync("synthetic a"))!;
            Assert.AreEqual(SubstanceMatchStatus.Matched, match.MatchStatus);
            Assert.AreEqual(1L, match.DatabaseId);
            Assert.IsFalse(match.RequiresDisambiguation);
            var missing = (await repository.FindActiveSubstanceAsync("unlisted"))!;
            Assert.AreEqual(SubstanceMatchStatus.NotFound, missing.MatchStatus);
            Assert.IsFalse(missing.RequiresDisambiguation);
            Assert.IsNull(missing.DatabaseId);
        });
    }

    [DataTestMethod]
    [DataRow(SubstanceMatchStatus.ConflictingUpstreamIds, "różne identyfikatory DDInter")]
    [DataRow(SubstanceMatchStatus.MissingUpstreamId, "brakuje identyfikatora DDInter")]
    [DataRow(SubstanceMatchStatus.InvalidUpstreamId, "nieprawidłowy format")]
    [DataRow(SubstanceMatchStatus.AmbiguousName, "różne nazwy substancji")]
    public async Task ManualLookupShowsReasonAndDoesNotAcceptAmbiguousSubstance(SubstanceMatchStatus status, string reason)
    {
        var services = new Services { Result = Item(status) };
        var vm = Create(services);
        vm.ManualSubstanceInput = "synthetic-a";
        vm.InteractionResults.Add(new() { Severity = "major" });
        await vm.AddManualSubstanceCommand.ExecuteAsync(null);
        Assert.AreEqual(0, vm.AcceptedSubstances.Count);
        Assert.AreEqual("synthetic-a", vm.ManualSubstanceInput, "Leave the query available for correction.");
        StringAssert.Contains(vm.SubstanceMatchMessage, reason);
        StringAssert.Contains(vm.SubstanceMatchMessage, "Wyszukaj konkretny preparat");
        StringAssert.Contains(vm.SubstanceMatchMessage, "nie oznacza braku interakcji ani bezpieczeństwa");
        Assert.AreEqual(vm.SubstanceMatchMessage, vm.StatusMessage);
        Assert.AreEqual(vm.SubstanceMatchMessage, vm.ResultSummaryMessage);
        Assert.AreEqual(0, vm.InteractionResults.Count, "Do not leave a previous result visible as if the unresolved input was checked.");
        Assert.IsTrue(vm.CanWork);
        Assert.AreEqual(0, services.Checks);
        Assert.AreEqual(0, services.Saves);
        var build = typeof(InteractionCheckerViewModel).GetMethod("BuildCurrentReport",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var report = (string)build.Invoke(vm, null)!;
        StringAssert.Contains(report, vm.SubstanceMatchMessage);
        Assert.IsFalse(report.Contains("No known interaction was found"));
    }

    [TestMethod]
    public async Task RetryWithExplicitResolvedRecordClearsWarningAndPreservesIdentity()
    {
        var services = new Services { Result = Item(SubstanceMatchStatus.ConflictingUpstreamIds) };
        var vm = Create(services);
        vm.ManualSubstanceInput = "synthetic-a";
        await vm.AddManualSubstanceCommand.ExecuteAsync(null);
        Assert.IsFalse(string.IsNullOrEmpty(vm.SubstanceMatchMessage));
        services.Result = Item(SubstanceMatchStatus.Matched);
        services.Result.DatabaseId = 7;
        services.Result.DDInterId = "DDInter7";
        await vm.AddManualSubstanceCommand.ExecuteAsync(null);
        var accepted = vm.AcceptedSubstances.Single();
        Assert.AreEqual(7L, accepted.DatabaseId);
        Assert.AreEqual("DDInter7", accepted.DDInterId);
        Assert.AreEqual(SubstanceMatchStatus.Matched, accepted.MatchStatus);
        Assert.AreEqual("", vm.SubstanceMatchMessage);
        Assert.AreEqual("", vm.ManualSubstanceInput);
        StringAssert.Contains(vm.StatusMessage, "Dodano");
    }

    [TestMethod]
    public async Task NotFoundRemainsAManualEntryRatherThanAnIdentityConflict()
    {
        var vm = Create(new Services { Result = Item(SubstanceMatchStatus.NotFound) });
        vm.ManualSubstanceInput = "unlisted";
        await vm.AddManualSubstanceCommand.ExecuteAsync(null);
        Assert.AreEqual(SubstanceMatchStatus.NotFound, vm.AcceptedSubstances.Single().MatchStatus);
        Assert.AreEqual("", vm.SubstanceMatchMessage);
    }

    [DataTestMethod]
    [DataRow(SubstanceMatchStatus.ConflictingUpstreamIds)]
    [DataRow(SubstanceMatchStatus.MissingUpstreamId)]
    [DataRow(SubstanceMatchStatus.InvalidUpstreamId)]
    [DataRow(SubstanceMatchStatus.AmbiguousName)]
    public async Task OtherAcceptancePathsAndCheckingCannotBypassUnresolvedStatus(SubstanceMatchStatus status)
    {
        var services = new Services();
        var vm = Create(services);
        var unresolved = Item(status);
        vm.DetectedSubstances.Add(unresolved);
        vm.SelectedDetectedSubstance = unresolved;
        vm.AcceptDetectedSubstanceCommand.Execute(null);
        vm.AcceptAllDetectedSubstancesCommand.Execute(null);
        Assert.AreEqual(1, vm.DetectedSubstances.Count);
        Assert.AreEqual(0, vm.AcceptedSubstances.Count);
        vm.AcceptedSubstances.Add(unresolved);
        vm.AcceptedSubstances.Add(new() { Name = "Partner", NormalizedName = "partner", DatabaseId = 9 });
        await vm.CheckInteractionsCommand.ExecuteAsync(null);
        Assert.AreEqual(0, services.Checks);
        Assert.AreEqual(0, services.Saves);
        StringAssert.Contains(vm.ResultSummaryMessage, "Nie można jednoznacznie dopasować");
        vm.ClearCaseCommand.Execute(null);
        Assert.AreEqual("", vm.SubstanceMatchMessage);
    }

    private static ActiveSubstanceItem Item(SubstanceMatchStatus status) => new()
    {
        Name = "Synthetic A", NormalizedName = "synthetic a", MatchStatus = status,
        Source = "opaque fixture provenance; UI must not parse this text"
    };

    private static InteractionCheckerViewModel Create(Services services) => new(null!, services, services, null!, services);

    private sealed class Services : ISubstanceLookupService, IInteractionCheckerService, IInteractionHistoryService
    {
        public ActiveSubstanceItem? Result { get; set; }
        public int Checks { get; private set; }
        public int Saves { get; private set; }
        public Task<ActiveSubstanceItem?> FindActiveSubstanceAsync(string name) => Task.FromResult(Result);
        public Task<List<InteractionResult>> CheckInteractionsAsync(IReadOnlyCollection<ActiveSubstanceItem> substances)
        { Checks++; return Task.FromResult(new List<InteractionResult>()); }
        public Task SaveInteractionCheckAsync(IReadOnlyCollection<ActiveSubstanceItem> substances, IReadOnlyCollection<InteractionResult> results)
        { Saves++; return Task.CompletedTask; }
        public Task<List<InteractionHistoryItem>> GetRecentHistoryAsync(int limit = 20) => Task.FromResult(new List<InteractionHistoryItem>());
    }

    private static async Task Execute(SqliteConnection connection, string sql)
    {
        await using var command = connection.CreateCommand(); command.CommandText = sql; await command.ExecuteNonQueryAsync();
    }

    private static async Task WithDatabase(Func<string, SqliteConnection, Task> test)
    {
        var directory = Path.Combine(Path.GetTempPath(), "substance-resolution-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "fixture.db");
        try
        {
            await SqliteSchemaBootstrap.CreateNewAsync(path);
            await using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
            await connection.OpenAsync();
            await test(path, connection);
        }
        finally { SqliteConnection.ClearAllPools(); Directory.Delete(directory, true); }
    }
}
