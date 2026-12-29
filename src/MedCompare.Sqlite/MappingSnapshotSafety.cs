using System.Security.Cryptography;
using MedCompare.Application.Models;
using Microsoft.Data.Sqlite;

namespace MedCompare.Infrastructure.SQLite;

internal static class MappingSnapshotSafety
{
    internal sealed record Alias(long LocalId, string Name, string NormalizedName, string Source);
    internal static string Hash(string path) { using var file = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(file)); }
    internal static void RequireIsolatedPath(string path)
    {
        if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("Absolute isolated path required.");
        var full = Path.GetFullPath(path);
        var active = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClinicDaddy");
        if (full.Equals(active, StringComparison.OrdinalIgnoreCase) || full.StartsWith(active + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The active desktop profile is excluded from mapping operations.");
        FileSystemInfo? entry = File.Exists(full) ? new FileInfo(full) : new DirectoryInfo(full);
        while (entry is not null)
        {
            if (entry.Exists && (entry.Attributes & FileAttributes.ReparsePoint) != 0) throw new ArgumentException("Symlink/junction paths are excluded.");
            entry = entry is FileInfo file ? file.Directory : ((DirectoryInfo)entry).Parent;
        }
    }
    internal static async Task<(int Inserted, IReadOnlyList<RegistryMedicationResolution> After)> ApplyAsync(
        string source, string destination, IReadOnlyList<RegistryMedicationResolution> baseline, IEnumerable<Alias> aliases, CancellationToken token)
    {
        RequireIsolatedPath(source); RequireIsolatedPath(destination);
        if (File.Exists(destination) || Directory.Exists(destination)) throw new ArgumentException("New snapshot path required.");
        SnapshotExport.Create(source, destination);
        var inserted = 0;
        await using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        { DataSource = destination, Mode = SqliteOpenMode.ReadWrite, Pooling = false, ForeignKeys = true }.ToString()))
        {
            await connection.OpenAsync(token);
            using var transaction = connection.BeginTransaction();
            foreach (var alias in aliases)
            {
                token.ThrowIfCancellationRequested();
                await using var command = connection.CreateCommand(); command.Transaction = transaction;
                command.CommandText = "INSERT INTO active_substance_synonyms(active_substance_id,synonym,normalized_synonym,source,created_at) VALUES($id,$alias,$normalized,$source,$created)";
                command.Parameters.AddWithValue("$id", alias.LocalId); command.Parameters.AddWithValue("$alias", alias.Name);
                command.Parameters.AddWithValue("$normalized", alias.NormalizedName); command.Parameters.AddWithValue("$source", alias.Source);
                command.Parameters.AddWithValue("$created", DateTime.UtcNow.ToString("O"));
                inserted += await command.ExecuteNonQueryAsync(token);
            }
            transaction.Commit();
        }
        var factory = SqliteConnectionFactory.ForReadOnlySnapshot(destination);
        var after = await new SqliteRegistryMedicationResolver(factory).ResolveAllAsync(token);
        var previous = baseline.Where(row => row.CanTransfer).Select(row => row.Product!.ProductId).ToHashSet();
        if (after.Count != baseline.Count || after.Any(row => previous.Contains(row.Product!.ProductId) && !row.CanTransfer))
            throw new InvalidOperationException("Coverage regression. Do not promote this new snapshot.");
        await using var verify = factory.CreateConnection(); await verify.OpenAsync(token);
        await using var integrity = verify.CreateCommand(); integrity.CommandText = "PRAGMA integrity_check";
        if (!Equals(await integrity.ExecuteScalarAsync(token), "ok")) throw new IOException("Mapped snapshot integrity failed.");
        await using var foreignKeys = verify.CreateCommand(); foreignKeys.CommandText = "PRAGMA foreign_key_check";
        await using var rows = await foreignKeys.ExecuteReaderAsync(token);
        if (await rows.ReadAsync(token)) throw new IOException("Mapped snapshot has foreign-key violations.");
        return (inserted, after);
    }
}
