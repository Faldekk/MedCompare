using System.Security.Cryptography;
using System.Text.Json;
using DrugCompare.Infrastructure.SQLite.Rag;
using Microsoft.Extensions.Configuration;

namespace DrugCompare.Infrastructure.SQLite;

public static class DatabaseStatusSnapshotCheck
{
    public static async Task ExportAsync(string snapshotPath, string indexPath, string reportPath)
    {
        var factory = SqliteConnectionFactory.ForReadOnlySnapshot(snapshotPath);
        var active = Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClinicDaddy"));
        foreach (var path in new[] { factory.DatabasePath, indexPath, reportPath })
        {
            if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("Absolute paths required.");
            var full = Path.GetFullPath(path);
            if (full.Equals(active, StringComparison.OrdinalIgnoreCase) || full.StartsWith(active + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Do not use the active profile.");
            if (File.Exists(full) && (File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0) throw new IOException("Linked files are not allowed.");
            for (var parent = new DirectoryInfo(Path.GetDirectoryName(full)!); parent is not null; parent = parent.Parent)
                if (parent.Exists && (parent.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("Linked parents are not allowed.");
        }
        if (File.Exists(reportPath) || Directory.Exists(reportPath)) throw new IOException("Report must be a new file.");
        if (File.Exists(factory.DatabasePath + "-wal") || File.Exists(factory.DatabasePath + "-shm")) throw new IOException("Standalone snapshot required.");
        if (File.Exists(indexPath + "-wal") || File.Exists(indexPath + "-shm")) throw new IOException("Standalone index copy required.");
        static async Task<string?> Hash(string path)
        {
            if (!File.Exists(path)) return null;
            await using var stream = File.OpenRead(path);
            return Convert.ToHexString(await SHA256.HashDataAsync(stream));
        }
        var databaseBefore = await Hash(factory.DatabasePath);
        var indexBefore = await Hash(indexPath);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["Rag:Embeddings:IndexPath"] = indexPath }).Build();
        var status = await new SqliteDatabaseStatusRepository(factory).GetDatabaseStatusAsync();
        using var hybrid = new OllamaHybridRagRetriever(factory, config);
        var vectors = await hybrid.DiagnoseAsync(); // Strictly offline; no tags/embed requests.
        var databaseAfter = await Hash(factory.DatabasePath);
        var indexAfter = await Hash(indexPath);
        if (databaseBefore != databaseAfter || indexBefore != indexAfter) throw new IOException("Diagnostic mutated its input files.");
        Directory.CreateDirectory(Path.GetDirectoryName(reportPath)!);
        await using var output = new FileStream(reportPath, FileMode.CreateNew, FileAccess.Write);
        await JsonSerializer.SerializeAsync(output, new { status, vectors, databaseBefore, databaseAfter, indexBefore, indexAfter,
            modelCalls = 0, indexBuilds = 0, note = "Read-only local status; no clinical validity or current model-digest verification." },
            new JsonSerializerOptions { WriteIndented = true });
    }
}
