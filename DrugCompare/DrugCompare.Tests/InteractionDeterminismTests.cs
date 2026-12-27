using DrugCompare.Application.Models;
using DrugCompare.Infrastructure.SQLite;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DrugCompare.Tests;

[TestClass]
public class InteractionDeterminismTests
{
    [TestMethod]
    public async Task ConflictsAreSymmetricAndIndependentOfInsertionOrderForIdsAndNames()
    {
        foreach (var reverse in new[] { false, true })
        await WithDatabase(async (repository, connection) =>
        {
            var rows = new[] { "(11,1,2,'minor','z')", "(12,2,1,'  MaJoR  ','z')",
                "(13,1,2,'D','Alpha')", "(14,2,1,'D','Alpha')", "(15,1,2,NULL,NULL)", "(16,2,1,'unrecognised','a')" };
            foreach (var row in reverse ? rows.Reverse() : rows)
                await Execute(connection, "INSERT INTO substance_interactions VALUES " + row);
            foreach (var ids in new[] { false, true })
            {
                var a = Item(1, " SYNTHETIC_ - A ", ids);
                var b = Item(2, "Synthetic B", ids);
                foreach (var pair in new[] { new[] { a, b }, new[] { b, a } })
                {
                    var result = (await repository.CheckInteractionsAsync(pair)).Single();
                    Assert.AreEqual("D", result.Severity);
                    Assert.AreEqual("Alpha", result.Source);
                    Assert.AreEqual("Synthetic A", result.SubstanceA);
                }
            }
        });
    }

    [TestMethod]
    public async Task SeverityAliasesWhitespaceAndUnknownValuesHaveConsistentRanking()
    {
        foreach (var severity in new[] { " ContraINDICATED ", "x", " major ", "d", "MODERATE", "c", "Minor", "b", "a" })
        await WithDatabase(async (repository, connection) =>
        {
            await Execute(connection, "INSERT INTO substance_interactions VALUES(1,1,2,'unknown','a'),(2,2,1,NULL,'a')");
            await using var insert = connection.CreateCommand();
            insert.CommandText = "INSERT INTO substance_interactions VALUES(3,1,2,@severity,'z')";
            insert.Parameters.AddWithValue("@severity", severity);
            await insert.ExecuteNonQueryAsync();
            foreach (var ids in new[] { false, true })
                Assert.AreEqual(severity, (await repository.CheckInteractionsAsync(new[] { Item(1,"synthetic-a",ids), Item(2,"synthetic b",ids) })).Single().Severity);
        });
    }

    [TestMethod]
    public async Task CollidingKeysAndMissingPairsDoNotInventInteractionOrOverrideIds()
    {
        await WithDatabase(async (repository, connection) =>
        {
            Assert.AreEqual(0, (await repository.CheckInteractionsAsync(new[] { Item(1,"synthetic a",false), Item(2,"synthetic b",false) })).Count);
            await Execute(connection, "INSERT INTO active_substances(id,name,normalized_name) VALUES(3,'Other A','synthetic_a'); INSERT INTO substance_interactions VALUES(1,1,2,'Major','fixture')");
            Assert.AreEqual(0, (await repository.CheckInteractionsAsync(new[] { Item(1,"synthetic a",false), Item(2,"synthetic b",false) })).Count);
            Assert.AreEqual(1, (await repository.CheckInteractionsAsync(new[] { Item(1,"synthetic a",true), Item(2,"synthetic b",true) })).Count);
            Assert.AreEqual(0, (await repository.CheckInteractionsAsync(new[] { Item(3,"synthetic a",true), Item(2,"synthetic b",true) })).Count);
        });
    }

    private static ActiveSubstanceItem Item(long id, string name, bool ids) => new() { DatabaseId = ids ? id : null, Name = name };

    [TestMethod]
    public async Task InitialSubstanceLookupRecognizesSeparatorVariantsAndPopulatesMetadata()
    {
        await WithDatabase(async (_, connection) =>
        {
            await Execute(connection, "UPDATE active_substances SET ddinter_id='DDInter1',source='DDInter fixture' WHERE id=1; INSERT INTO active_substances(id,name,normalized_name,ddinter_id,source) VALUES(3,'Synthetic A','synthetic_a','DDInter1','DDInter fixture')");
            var lookup = new SqliteSubstanceRepository(SqliteConnectionFactory.ForReadOnlySnapshot(connection.DataSource));
            foreach (var spelling in new[] { "synthetic-a", "synthetic a", " SYNTHETIC_  A " })
            {
                var result = await lookup.FindActiveSubstanceAsync(spelling);
                Assert.AreEqual(1L, result!.DatabaseId);
                Assert.AreEqual("Synthetic A", result.Name);
                Assert.AreEqual("DDInter1", result.DDInterId);
                Assert.AreEqual("DDInter fixture", result.Source);
            }
        });
    }

    [TestMethod]
    public async Task InitialLookupDoesNotGuessPartialNamesWildcardsOrConflictingIdentities()
    {
        await WithDatabase(async (_, connection) =>
        {
            var lookup = new SqliteSubstanceRepository(SqliteConnectionFactory.ForReadOnlySnapshot(connection.DataSource));
            foreach (var spelling in new[] { "synthetic", "%", "unlisted" })
                Assert.IsNull((await lookup.FindActiveSubstanceAsync(spelling))!.DatabaseId);
            await Execute(connection, "INSERT INTO active_substances(id,name,normalized_name,ddinter_id) VALUES(3,'Synthetic A','synthetic_a','DDInter99')");
            var ambiguous = await lookup.FindActiveSubstanceAsync("synthetic a");
            Assert.IsNull(ambiguous!.DatabaseId);
            StringAssert.Contains(ambiguous.Source, "Niejednoznaczna");
            Assert.IsNull(await lookup.FindActiveSubstanceAsync("  "));
        });
    }

    [TestMethod]
    public async Task DuplicateLocalIdsResolveOnlyWithVerifiedCommonUpstreamIdentity()
    {
        await WithDatabase(async (repository, connection) =>
        {
            await Execute(connection, """
                UPDATE active_substances SET ddinter_id='DDInter1' WHERE id=1;
                INSERT INTO active_substances(id,name,normalized_name,ddinter_id) VALUES(3,'Synthetic A','synthetic_a','DDInter1');
                INSERT INTO substance_interactions VALUES(1,1,2,'Minor','fixture'),(2,3,2,'Major','fixture');
                """);
            var manual = new[] { Item(1,"synthetic a",false), Item(2,"synthetic b",false) };
            Assert.AreEqual("Major", (await repository.CheckInteractionsAsync(manual)).Single().Severity);
            Assert.AreEqual("Major", (await repository.CheckInteractionsAsync(manual.Reverse().ToArray())).Single().Severity);
            Assert.AreEqual("Minor", (await repository.CheckInteractionsAsync(new[] { Item(1,"synthetic a",true), Item(2,"synthetic b",false) })).Single().Severity);
            foreach (var invalid in new[] { "DDInter99", "", "unverified" })
            {
                await Execute(connection, $"UPDATE active_substances SET ddinter_id='{invalid}' WHERE id=3");
                Assert.AreEqual(0, (await repository.CheckInteractionsAsync(manual)).Count);
            }
            await Execute(connection, "UPDATE active_substances SET ddinter_id='DDInter1',name='Different molecule' WHERE id=3");
            Assert.AreEqual(0, (await repository.CheckInteractionsAsync(manual)).Count);
        });
    }

    [TestMethod]
    public async Task ReadOnlyNameAuditDistinguishesSuccessfulMatchesFromRejectedCollisions()
    {
        await WithDatabase(async (_, connection) =>
        {
            await Execute(connection, "INSERT INTO substance_interactions VALUES(1,1,2,'Major','fixture')");
            var report = Path.Combine(Path.GetDirectoryName(connection.DataSource)!, "name-audit.json");
            await connection.CloseAsync();
            await InteractionNameVerification.ExportAsync(Path.Combine(Path.GetDirectoryName(report)!, "fixture.db"), report);
            using (var json = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(report)))
            {
                Assert.AreEqual("passed", json.RootElement.GetProperty("status").GetString());
                Assert.AreEqual("matches-id-result", json.RootElement.GetProperty("rows")[0].GetProperty("nameOutcome").GetString());
            }
            await connection.OpenAsync();
            await Execute(connection, "INSERT INTO active_substances(id,name,normalized_name) VALUES(3,'Synthetic A','synthetic_a')");
            await connection.CloseAsync();
            var second = Path.ChangeExtension(report, "collision.json");
            await InteractionNameVerification.ExportAsync(Path.Combine(Path.GetDirectoryName(report)!, "fixture.db"), second);
            using var collision = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(second));
            Assert.AreEqual("passed", collision.RootElement.GetProperty("status").GetString());
            Assert.AreEqual("ambiguous-key-rejected-use-explicit-ids", collision.RootElement.GetProperty("rows")[0].GetProperty("nameOutcome").GetString());
        });
    }

    [TestMethod]
    public async Task PolishCaseAndWhitespaceMatchWithoutStrippingDiacritics()
    {
        await WithDatabase(async (repository, connection) =>
        {
            await Execute(connection, "UPDATE active_substances SET normalized_name='żółć-test' WHERE id=1; INSERT INTO substance_interactions VALUES(1,1,2,'Major','fixture')");
            Assert.AreEqual(1, (await repository.CheckInteractionsAsync(new[] { Item(1," ŻÓŁĆ_  TEST ",false), Item(2,"Synthetic B",false) })).Count);
            Assert.AreEqual(0, (await repository.CheckInteractionsAsync(new[] { Item(1,"zolc test",false), Item(2,"Synthetic B",false) })).Count);
        });
    }
    private static async Task Execute(SqliteConnection connection, string sql)
    {
        await using var command = connection.CreateCommand(); command.CommandText = sql; await command.ExecuteNonQueryAsync();
    }
    private static async Task WithDatabase(Func<SqliteInteractionRepository, SqliteConnection, Task> test)
    {
        var directory = Path.Combine(Path.GetTempPath(), "interaction-fixture-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory,"fixture.db");
        try
        {
            await SqliteSchemaBootstrap.CreateNewAsync(path);
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> { ["ConnectionStrings:DefaultConnection"] = $"Data Source={path};Pooling=False" }).Build();
            var factory = new SqliteConnectionFactory(configuration);
            await using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
            await connection.OpenAsync();
            await Execute(connection, "INSERT INTO active_substances(id,name,normalized_name) VALUES(1,'Synthetic A','synthetic-a'),(2,'Synthetic B','synthetic b')");
            await test(new SqliteInteractionRepository(factory), connection);
        }
        finally { SqliteConnection.ClearAllPools(); Directory.Delete(directory,true); }
    }
}
