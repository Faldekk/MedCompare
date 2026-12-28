using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using ClinicDaddy.Backend.Host;
using DrugCompare.Infrastructure.SQLite;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DrugCompare.Tests;

[TestClass]
public sealed class BackendApiTests
{
    [TestMethod, TestCategory("Deterministic")]
    public async Task UnconfiguredApiIsAliveButNotReadyAndDoesNotInventClinicalCapabilities()
    {
        await Fixture(async path =>
        {
        await using var app = App(null, Path.GetDirectoryName(path)); await app.StartAsync(); using var client = app.GetTestClient();
        Assert.AreEqual(HttpStatusCode.OK, (await client.GetAsync("/healthz")).StatusCode);
        foreach (var endpoint in new[] { "/readyz", "/api/registry?q=test", "/api/medications/suggestions?q=test" })
            Assert.AreEqual(HttpStatusCode.ServiceUnavailable, (await client.GetAsync(endpoint)).StatusCode);
        using var capabilities = JsonDocument.Parse(await client.GetStringAsync("/api/capabilities"));
        Assert.IsFalse(capabilities.RootElement.GetProperty("databaseAccess").GetBoolean());
        Assert.IsFalse(capabilities.RootElement.GetProperty("clinicalApiEnabled").GetBoolean());
        });
    }

    [TestMethod, TestCategory("Deterministic")]
    public async Task SnapshotQueriesReturnBoundedResultsAndNeverMutateDatabase()
    {
        await Fixture(async path =>
        {
            var before = SHA256.HashData(await File.ReadAllBytesAsync(path));
            await using (var app = App(path))
            {
                await app.StartAsync(); using var client = app.GetTestClient();
                Assert.AreEqual(HttpStatusCode.OK, (await client.GetAsync("/readyz")).StatusCode);
                using var results = JsonDocument.Parse(await client.GetStringAsync("/api/registry?q=synthetic&limit=1"));
                Assert.AreEqual(1, results.RootElement.GetArrayLength());
                StringAssert.Contains(results.RootElement[0].GetProperty("productName").GetString()!, "Synthetic");
                using var suggestions = JsonDocument.Parse(await client.GetStringAsync("/api/medications/suggestions?q=synthetic"));
                Assert.IsTrue(suggestions.RootElement.GetArrayLength() > 0);
                using var hostile = JsonDocument.Parse(await client.GetStringAsync("/api/registry?q=" + Uri.EscapeDataString("'; DROP TABLE drugs; --")));
                Assert.AreEqual(0, hostile.RootElement.GetArrayLength());
                Assert.AreEqual(HttpStatusCode.MethodNotAllowed, (await client.PostAsync("/api/registry?q=synthetic", null)).StatusCode);
                Assert.AreEqual(HttpStatusCode.NotFound, (await client.GetAsync("/api/rag")).StatusCode);
            }
            CollectionAssert.AreEqual(before, SHA256.HashData(await File.ReadAllBytesAsync(path)));
            Assert.IsFalse(File.Exists(path + "-wal")); Assert.IsFalse(File.Exists(path + "-shm"));
        });
    }

    [TestMethod, TestCategory("Deterministic")]
    public async Task InvalidQueriesAndLimitsAreRejectedWithoutDatabaseChanges()
    {
        await Fixture(async path =>
        {
            var before = SHA256.HashData(await File.ReadAllBytesAsync(path));
            await using var app = App(path); await app.StartAsync(); using var client = app.GetTestClient();
            foreach (var query in new[] { "", "x", new string('x', 121) })
                foreach (var endpoint in new[] { "/api/registry", "/api/medications/suggestions" })
                    Assert.AreEqual(HttpStatusCode.BadRequest, (await client.GetAsync(endpoint + "?q=" + Uri.EscapeDataString(query))).StatusCode);
            foreach (var limit in new[] { "0", "-1", "101", "invalid" })
                Assert.AreEqual(HttpStatusCode.BadRequest, (await client.GetAsync("/api/registry?q=synthetic&limit=" + limit)).StatusCode);
            CollectionAssert.AreEqual(before, SHA256.HashData(await File.ReadAllBytesAsync(path)));
        });
    }

    [TestMethod, TestCategory("Deterministic")]
    public async Task MissingRegistrySchemaReturnsSanitizedUnavailableResponse()
    {
        await Fixture(async path =>
        {
            await Execute(path, "DROP TABLE polish_drug_registry_items");
            await using var app = App(path); await app.StartAsync(); using var client = app.GetTestClient();
            using var response = await client.GetAsync("/readyz");
            Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            var body = await response.Content.ReadAsStringAsync();
            StringAssert.Contains(body, "Snapshot data unavailable.");
            Assert.IsFalse(body.Contains(path)); Assert.IsFalse(body.Contains("SqliteException"));
        });
    }

    [TestMethod, TestCategory("Deterministic")]
    public async Task StandardActiveDatabaseIsRejectedBeforeItCanBeOpened()
    {
        var active = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClinicDaddy", "data", "medcompare.db");
        await Fixture(path =>
        {
            Assert.ThrowsExactly<ArgumentException>(() => App(active, Path.GetDirectoryName(path)));
            return Task.CompletedTask;
        });
    }

    private static WebApplication App(string? path, string? contentRoot = null) => BackendApplication.Create(
        ["--contentRoot", contentRoot ?? Path.GetDirectoryName(path!)!], builder =>
    {
        builder.WebHost.UseTestServer();
        builder.Environment.EnvironmentName = "Production";
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        { ["Snapshot:Path"] = path, ["Snapshot:ActiveDatabasePath"] = null });
    });
    private static async Task Execute(string path, string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
        await connection.OpenAsync(); await using var command = connection.CreateCommand(); command.CommandText = sql; await command.ExecuteNonQueryAsync();
    }
    private static async Task Fixture(Func<string, Task> test)
    {
        var directory = Path.Combine(Path.GetTempPath(), "api-snapshot-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "copy.db");
        try
        {
            await SqliteSchemaBootstrap.CreateNewAsync(path);
            await Execute(path, """
                INSERT INTO polish_drug_registry_items(product_name,normalized_product_name,source) VALUES('Synthetic A','synthetic a','fixture'),('Synthetic B','synthetic b','fixture');
                INSERT INTO active_substances(id,name,normalized_name) VALUES(1,'Synthetic substance','synthetic substance');
                """);
            await test(path);
        }
        finally { SqliteConnection.ClearAllPools(); Directory.Delete(directory, true); }
    }
}
