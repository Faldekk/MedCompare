using System.Text.Json;
using DrugCompare.Application.Models;
using DrugCompare.Application.Services.Contracts;
using DrugCompare.Application.Services.Implementations;
using DrugCompare.Infrastructure.SQLite;
using DrugCompare.ViewModels.Interaction;
using Microsoft.Extensions.Configuration;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DrugCompare.Tests;

[TestClass]
public class LiveInteractionPairDiagnostics
{
    [TestMethod]
    public async Task CheckPairsThroughViewModel_UsingReadOnlyActualDatabase()
    {
        var report = Environment.GetEnvironmentVariable("CLINICDADDY_INTERACTION_REPORT");
        if (string.IsNullOrWhiteSpace(report)) Assert.Inconclusive("Explicit report path required; actual database read-only.");
        if (File.Exists(report)) throw new IOException("Do not overwrite an existing report.");
        var database = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClinicDaddy", "data", "medcompare.db");
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["ConnectionStrings:DefaultConnection"] = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
            { DataSource = database, Mode = Microsoft.Data.Sqlite.SqliteOpenMode.ReadOnly, Pooling = false }.ToString() }).Build();
        var factory = new SqliteConnectionFactory(config);
        var service = new DrugDataService(new SqliteDrugRepository(factory), new SqliteSubstanceRepository(factory),
            new SqliteInteractionRepository(factory), null!);
        var pairs = new[]
        {
            ("ibuprofen", "diclofenac", "NSAIDs: propionic acid vs phenylacetic acid"),
            ("ibuprofen", "ketorolac", "NSAIDs: propionic acid vs pyrrolizine carboxylic acid"),
            ("sertraline", "fluoxetine", "SSRIs: structurally distinct antidepressants"),
            ("sildenafil", "tadalafil", "PDE5 inhibitors: distinct heterocyclic scaffolds"),
            ("warfarin", "apixaban", "Anticoagulants: coumarin vitamin K antagonist vs direct factor Xa inhibitor"),
            ("sertraline", "phenelzine", "Antidepressants: SSRI vs MAOI; contraindication control")
        };
        var cases = new List<object>();
        foreach (var (a, b, rationale) in pairs)
        {
            var history = new InMemoryHistory();
            var vm = new InteractionCheckerViewModel(service, service, service, null!, history);
            vm.ManualSubstanceInput = a;
            await vm.AddManualSubstanceCommand.ExecuteAsync(null);
            vm.ManualSubstanceInput = b;
            await vm.AddManualSubstanceCommand.ExecuteAsync(null);
            await vm.CheckInteractionsCommand.ExecuteAsync(null);
            var reversed = await service.CheckInteractionsAsync(vm.AcceptedSubstances.Reverse().ToArray());
            var nameOnly = await service.CheckInteractionsAsync(vm.AcceptedSubstances.Select(x => new ActiveSubstanceItem
                { Name = x.Name, NormalizedName = x.NormalizedName }).ToArray());
            Console.WriteLine($"{a} + {b}: resolved={string.Join(", ", vm.AcceptedSubstances.Select(x => $"{x.Name}#{x.DatabaseId}"))}; results={vm.InteractionResults.Count}; severity={string.Join(",", vm.InteractionResults.Select(x => x.Severity))}; reversed={reversed.Count}; names={nameOnly.Count}; summary={vm.ResultSummaryMessage}");
            cases.Add(new { input = new[] { a, b }, rationale, resolved = vm.AcceptedSubstances.ToArray(),
                results = vm.InteractionResults.ToArray(), vm.ResultSummaryMessage, vm.StatusMessage,
                reverseResults = reversed, nameOnlyResults = nameOnly, historyWritesIntercepted = history.Writes });
            Assert.IsFalse(vm.IsBusy);
            Assert.AreEqual(2, vm.AcceptedSubstances.Count);
            Assert.AreEqual(vm.InteractionResults.Count, reversed.Count, "Pair order must not alter detection.");
            Assert.AreEqual(1, history.Writes);
        }
        var diagnostics = new List<string>();
        await using (var connection = factory.CreateConnection())
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT severity, COALESCE(source,''), COUNT(*) FROM substance_interactions GROUP BY severity, source";
            await using (var reader = await command.ExecuteReaderAsync())
                while (await reader.ReadAsync()) diagnostics.Add($"Interactions: severity={reader.GetString(0)}; source={reader.GetString(1)}; count={reader.GetInt64(2)}");
            command.CommandText = "SELECT a.id, a.name, a.ddinter_id, (SELECT COUNT(*) FROM substance_interactions si WHERE si.substance_a_id=a.id OR si.substance_b_id=a.id) FROM active_substances a WHERE lower(a.name) LIKE '%sertraline%' OR lower(a.name) LIKE '%fluoxetine%' OR lower(a.name) LIKE '%phenelzine%' OR lower(a.name) LIKE '%sildenafil%' OR lower(a.name) LIKE '%tadalafil%'";
            await using (var reader = await command.ExecuteReaderAsync())
                while (await reader.ReadAsync()) diagnostics.Add($"Substance: {reader.GetInt64(0)}; {reader.GetString(1)}; {(reader.IsDBNull(2) ? "no DDInter ID" : reader.GetString(2))}; linked interactions={reader.GetInt64(3)}");
        }
        foreach (var line in diagnostics) Console.WriteLine(line);
        await using (var connection = factory.CreateConnection())
        {
            await connection.OpenAsync();
            foreach (var (a, b, _) in pairs)
            {
                var first = await service.FindActiveSubstanceAsync(a);
                var second = await service.FindActiveSubstanceAsync(b);
                await using var command = connection.CreateCommand();
                command.CommandText = """
                    SELECT COUNT(*) FROM substance_interactions si
                    JOIN active_substances a ON a.id=si.substance_a_id
                    JOIN active_substances b ON b.id=si.substance_b_id
                    WHERE (a.ddinter_id=$a AND b.ddinter_id=$b) OR (a.ddinter_id=$b AND b.ddinter_id=$a)
                    """;
                command.Parameters.AddWithValue("$a", first!.DDInterId ?? "");
                command.Parameters.AddWithValue("$b", second!.DDInterId ?? "");
                var line = $"Raw DDInter pair {a}+{b}: rows={await command.ExecuteScalarAsync()}";
                diagnostics.Add(line);
                Console.WriteLine(line);
            }
        }
        await File.WriteAllTextAsync(report, JsonSerializer.Serialize(new { database, databaseMode = "ReadOnly", actualHistoryWritten = false, cases, diagnostics },
            new JsonSerializerOptions { WriteIndented = true }));
    }

    private sealed class InMemoryHistory : IInteractionHistoryService
    {
        public int Writes { get; private set; }
        public Task SaveInteractionCheckAsync(IReadOnlyCollection<ActiveSubstanceItem> substances, IReadOnlyCollection<InteractionResult> results)
        { Writes++; return Task.CompletedTask; }
        public Task<List<InteractionHistoryItem>> GetRecentHistoryAsync(int limit = 20) => Task.FromResult(new List<InteractionHistoryItem>());
    }
}
