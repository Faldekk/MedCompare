using System.Globalization;
using MedCompare.Application.Models;
using MedCompare.Application.Services.Contracts;
using MedCompare.Application.Services.Implementations;
using MedCompare.Infrastructure.SQLite;
using MedCompare.ViewModels.Interaction;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MedCompare.Tests;

[TestClass]
[TestCategory("Deterministic")]
public sealed class InteractionSeverityTests
{
    [DataTestMethod]
    [DataRow("contraindicated", 5)]
    [DataRow(" X ", 5)]
    [DataRow("major", 4)]
    [DataRow("D", 4)]
    [DataRow("moderate", 3)]
    [DataRow(" c ", 3)]
    [DataRow("minor", 2)]
    [DataRow("B", 2)]
    [DataRow("a", 1)]
    [DataRow(" UNKNOWN ", 0)]
    [DataRow("unrecognised", 0)]
    [DataRow("None", 0)]
    [DataRow("", 0)]
    [DataRow(" \t\r\n", 0)]
    [DataRow(null, 0)]
    public void RankHandlesAliasesWhitespaceAndMissingValues(string? value, int expected)
        => Assert.AreEqual(expected, InteractionSeverity.GetRank(value));

    [DataTestMethod]
    [DataRow("tr-TR")]
    [DataRow("pl-PL")]
    [DataRow("en-US")]
    public void RankIsIndependentOfCurrentCulture(string culture)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            Assert.AreEqual(2, InteractionSeverity.GetRank("  MINOR  "));
            Assert.AreEqual(5, InteractionSeverity.GetRank("CONTRAINDICATED"));
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    [DataTestMethod]
    [DataRow("unknown", "a")]
    [DataRow(null, "a")]
    [DataRow("minor", " D ")]
    [DataRow("major", " X ")]
    public async Task SqlSelectionForIdsAndNamesUsesSharedRank(string? lower, string higher)
    {
        await WithDatabase(async (factory, connection) =>
        {
            foreach (var reverseInsertion in new[] { false, true })
            {
                await Execute(connection, "DELETE FROM substance_interactions");
                foreach (var row in reverseInsertion ? new[] { 2, 1 } : new[] { 1, 2 })
                {
                    await using var insert = connection.CreateCommand();
                    insert.CommandText = "INSERT INTO substance_interactions(id,substance_a_id,substance_b_id,severity,source) VALUES(@id,1,2,@severity,'fixture')";
                    insert.Parameters.AddWithValue("@id", row);
                    insert.Parameters.AddWithValue("@severity", (object?)(row == 1 ? lower : higher) ?? DBNull.Value);
                    await insert.ExecuteNonQueryAsync();
                }
                var repository = new SqliteInteractionRepository(factory);
                foreach (var useIds in new[] { false, true })
                foreach (var reversePair in new[] { false, true })
                {
                    var substances = new[] { Substance(1, "Synthetic A", useIds), Substance(2, "Synthetic B", useIds) };
                    var result = (await repository.CheckInteractionsAsync(reversePair ? substances.Reverse().ToArray() : substances)).Single();
                    Assert.AreEqual(higher, result.Severity, "SQL selects by shared rank and preserves the source label.");
                }
            }
            await Execute(connection, "DELETE FROM substance_interactions; INSERT INTO substance_interactions(id,substance_a_id,substance_b_id,severity,source) VALUES(1,1,2,'unknown','fixture'),(2,1,3,'a','fixture')");
            var sorted = await new SqliteInteractionRepository(factory).CheckInteractionsAsync(
                [Substance(1, "Synthetic A", true), Substance(2, "Synthetic B", true), Substance(3, "Synthetic C", true)]);
            CollectionAssert.AreEqual(new[] { "a", "unknown" }, sorted.Select(result => result.Severity).ToArray());
        });
    }

    [DataTestMethod]
    [DataRow("unknown", "a", "a")]
    [DataRow("a", "unknown", "a")]
    [DataRow("moderate", "D", "D")]
    [DataRow(" MAJOR ", "X", "X")]
    [DataRow(null, "minor", "minor")]
    [DataRow("", "b", "b")]
    [DataRow("unlisted", "unknown", "unlisted")]
    public async Task UiAndPersistedHistoryAgreeEvenForUnsortedResults(string? first, string second, string expected)
    {
        await WithDatabase(async (factory, _) =>
        {
            var results = new List<InteractionResult>
            {
                new() { SubstanceA = "Synthetic A", SubstanceB = "Synthetic B", Severity = first! },
                new() { SubstanceA = "Synthetic A", SubstanceB = "Synthetic C", Severity = second }
            };
            var historyRepository = new SqliteInteractionHistoryRepository(factory);
            var historyService = new DrugDataService(null!, null!, null!, historyRepository);
            var vm = new InteractionCheckerViewModel(null!, null!, new UnsortedChecker(results), null!, historyService);
            vm.AcceptedSubstances.Add(Substance(1, "Synthetic A", true));
            vm.AcceptedSubstances.Add(Substance(2, "Synthetic B", true));
            vm.AcceptedSubstances.Add(Substance(3, "Synthetic C", true));
            await vm.CheckInteractionsCommand.ExecuteAsync(null);
            StringAssert.Contains(vm.ResultSummaryMessage, $"Najwyższe ryzyko: {expected}.");
            var record = (await historyRepository.GetRecentHistoryAsync()).Single();
            Assert.AreEqual(expected, record.HighestSeverity);
            CollectionAssert.AreEqual(new string?[] { first, second }, vm.InteractionResults.Select(result => result.Severity).ToArray(), "Ranking must not rewrite source labels.");
        });
    }

    private sealed class UnsortedChecker(List<InteractionResult> results) : IInteractionCheckerService
    {
        public Task<List<InteractionResult>> CheckInteractionsAsync(IReadOnlyCollection<ActiveSubstanceItem> substances)
            => Task.FromResult(results);
    }

    private static ActiveSubstanceItem Substance(long id, string name, bool useId)
        => new() { DatabaseId = useId ? id : null, Name = name };

    private static async Task Execute(SqliteConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    private static async Task WithDatabase(Func<SqliteConnectionFactory, SqliteConnection, Task> test)
    {
        var directory = Path.Combine(Path.GetTempPath(), "severity-fixture-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "fixture.db");
        try
        {
            await SqliteSchemaBootstrap.CreateNewAsync(path);
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
                { ["ConnectionStrings:DefaultConnection"] = $"Data Source={path};Pooling=False" }).Build();
            var factory = new SqliteConnectionFactory(configuration);
            await using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
            await connection.OpenAsync();
            await Execute(connection, "INSERT INTO active_substances(id,name,normalized_name) VALUES(1,'Synthetic A','synthetic a'),(2,'Synthetic B','synthetic b'),(3,'Synthetic C','synthetic c')");
            await test(factory, connection);
        }
        finally { SqliteConnection.ClearAllPools(); Directory.Delete(directory, true); }
    }
}
