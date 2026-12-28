using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using MedCompare.Infrastructure.SQLite;
using MedCompare.Infrastructure.SQLite.Rag;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MedCompare.Tests;

[TestClass]
public class DatabaseStatusTests
{
    [TestMethod, TestCategory("Deterministic")]
    public async Task MainViewModelExposesDetailedStatusAndClearsBusyState()
    {
        var service = new StatusService();
        var vm = CreateMainViewModel(service);
        await vm.LoadDatabaseStatusCommand.ExecuteAsync(null);
        Assert.AreSame(service.Result, vm.DatabaseStatusDetails);
        Assert.IsFalse(vm.IsBusy);
        StringAssert.Contains(vm.DatabaseStatusText, "Leki:");
    }

    [TestMethod, TestCategory("Deterministic")]
    public async Task MainViewModelStatusReadCanBeCancelledWithoutHidingCancellation()
    {
        var service = new StatusService { Delay = true };
        var vm = CreateMainViewModel(service);
        var task = vm.LoadDatabaseStatusCommand.ExecuteAsync(null);
        await service.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        vm.CancelDatabaseStatusCommand.Execute(null);
        await task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.IsFalse(vm.IsBusy);
        StringAssert.Contains(vm.StatusMessage, "anulowany");
    }

    private static MedCompare.ViewModels.MainViewModel CreateMainViewModel(StatusService service)
        => new(null!, null!, new MedCompare.Features.PolishRegistry.PolishDrugRegistryViewModel(null!, null!), null!, service, null!, null!, null!, null!, null!, null!, null!, null!);

    private sealed class StatusService : MedCompare.Application.Services.Contracts.IDatabaseStatusService
    {
        public MedCompare.Application.Models.DatabaseStatusResult Result { get; } = new() { DatabasePath = "synthetic-copy.db", DrugsCount = 7 };
        public bool Delay { get; init; }
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<MedCompare.Application.Models.DatabaseStatusResult> GetDatabaseStatusAsync() => Task.FromResult(Result);
        public async Task<MedCompare.Application.Models.DatabaseStatusResult> GetDatabaseStatusAsync(CancellationToken token)
        {
            Started.TrySetResult();
            if (Delay) await Task.Delay(Timeout.Infinite, token);
            return Result;
        }
    }

    [TestMethod, TestCategory("Deterministic")]
    public async Task StatusReportsActualPathCountsAndUnverifiedLabelsWithoutWriting()
    {
        await Fixture(async (path, _) =>
        {
            await Execute(path, "INSERT INTO drugs(name,normalized_name,source,source_version,imported_at) VALUES('Synthetic','synthetic','Observed label','claimed-v1','2020-01-02')");
            var before = SHA256.HashData(await File.ReadAllBytesAsync(path));
            var status = await new SqliteDatabaseStatusRepository(SqliteConnectionFactory.ForReadOnlySnapshot(path)).GetDatabaseStatusAsync();
            Assert.AreEqual(Path.GetFullPath(path), status.DatabasePath);
            Assert.AreEqual(12, status.Tables.Count);
            Assert.AreEqual(1L, status.DrugsCount);
            var drugs = status.Tables.Single(t => t.Table == "drugs");
            StringAssert.Contains(drugs.Sources, "Observed label");
            StringAssert.Contains(drugs.Versions, "claimed-v1");
            StringAssert.Contains(drugs.ImportRange, "nie data publikacji");
            StringAssert.Contains(status.ManifestStatus, "Brak zweryfikowanego");
            CollectionAssert.AreEqual(before, SHA256.HashData(await File.ReadAllBytesAsync(path)));
        });
    }

    [TestMethod, TestCategory("Deterministic")]
    public async Task MissingTableIsNotZeroAndCancelledReadPropagates()
    {
        await Fixture(async (path, _) =>
        {
            await Execute(path, "DROP TABLE interaction_history");
            var repository = new SqliteDatabaseStatusRepository(SqliteConnectionFactory.ForReadOnlySnapshot(path));
            var status = await repository.GetDatabaseStatusAsync();
            Assert.IsNull(status.Tables.Single(t => t.Table == "interaction_history").Rows);
            Assert.AreEqual(0L, status.Tables.Single(t => t.Table == "drugs").Rows);
            using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
            await Assert.ThrowsExceptionAsync<OperationCanceledException>(() => repository.GetDatabaseStatusAsync(cancellation.Token));
        });
    }

    [TestMethod, TestCategory("Deterministic")]
    public async Task MissingIndexDiagnosisDoesNotCreateItOrCallModel()
    {
        await Fixture(async (path, index) =>
        {
            using var hybrid = Hybrid(path, index);
            StringAssert.Contains(await hybrid.DiagnoseAsync(), "Brak pliku indeksu");
            Assert.IsFalse(File.Exists(index));
        });
    }

    [TestMethod, TestCategory("Deterministic")]
    public async Task IndexCoverageUsesCurrentCorpusAndContentAndDoesNotCertifyModelDigest()
    {
        await Fixture(async (path, index) =>
        {
            await Execute(path, "INSERT INTO knowledge_chunks(source_type,source_title,product_name,section_number,chunk_text,chunk_hash,review_status,created_at) VALUES('test','A','A','4.5','Synthetic complete passage.','a','needs_review','now')");
            await Execute(index, "CREATE TABLE vectors(corpus TEXT,model TEXT,hash TEXT,vector TEXT,PRIMARY KEY(corpus,model,hash))");
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("v1|title: A | substance:  | section: 4.5 | text: Synthetic complete passage.")));
            await using (var connection = new SqliteConnection($"Data Source={index};Pooling=False"))
            {
                await connection.OpenAsync(); await using var command = connection.CreateCommand();
                command.CommandText = "INSERT INTO vectors VALUES(@corpus,'cached-digest',@hash,'[1,0]'),(@corpus,'cached-digest','obsolete','[1,0]'),('other-copy','cached-digest',@hash,'[1,0]')";
                command.Parameters.AddWithValue("@corpus", Path.GetFullPath(path).ToUpperInvariant()); command.Parameters.AddWithValue("@hash", hash);
                await command.ExecuteNonQueryAsync();
            }
            var before = SHA256.HashData(await File.ReadAllBytesAsync(index));
            using var hybrid = Hybrid(path, index);
            var text = await hybrid.DiagnoseAsync();
            StringAssert.Contains(text, "Zgodne treści: 1/1");
            StringAssert.Contains(text, "nieaktualne hashe: 1");
            StringAssert.Contains(text, "nie został sprawdzony offline");
            CollectionAssert.AreEqual(before, SHA256.HashData(await File.ReadAllBytesAsync(index)));
        });
    }

    [TestMethod, TestCategory("Deterministic")]
    public async Task ForeignCorpusAndInvalidIndexAreNotReportedAsValidCoverage()
    {
        await Fixture(async (path, index) =>
        {
            await Execute(index, "CREATE TABLE vectors(corpus TEXT,model TEXT,hash TEXT,vector TEXT); INSERT INTO vectors VALUES('foreign','digest','x','[1]')");
            using var hybrid = Hybrid(path, index);
            StringAssert.Contains(await hybrid.DiagnoseAsync(), "Brak zapisów dla ścieżki tej bazy");
            await Execute(index, "DROP TABLE vectors");
            await Assert.ThrowsExceptionAsync<SqliteException>(() => hybrid.DiagnoseAsync());
        });
    }

    private sealed class NoNetwork : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            => throw new AssertFailedException("Offline status must not call any endpoint.");
    }
    private static OllamaHybridRagRetriever Hybrid(string path, string index) => new(
        SqliteConnectionFactory.ForReadOnlySnapshot(path),
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Rag:Embeddings:IndexPath"] = index }).Build(),
        new HttpClient(new NoNetwork()));
    private static async Task Execute(string path, string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
        await connection.OpenAsync(); await using var command = connection.CreateCommand(); command.CommandText = sql; await command.ExecuteNonQueryAsync();
    }
    private static async Task Fixture(Func<string, string, Task> test)
    {
        var directory = Path.Combine(Path.GetTempPath(), "database-status-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        try { var path = Path.Combine(directory, "copy.db"); await SqliteSchemaBootstrap.CreateNewAsync(path); await test(path, Path.Combine(directory, "vectors.db")); }
        finally { SqliteConnection.ClearAllPools(); Directory.Delete(directory, true); }
    }
}
