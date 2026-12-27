using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;

namespace DrugCompare.Infrastructure.SQLite;

/// <summary>Explicit developer/test bootstrap only. Normal desktop startup never creates an empty database.</summary>
public static class SqliteSchemaBootstrap
{
    public static async Task CreateNewAsync(string destinationPath, string? migrationRoot = null)
    {
        if (!Path.IsPathFullyQualified(destinationPath)) throw new ArgumentException("An absolute new database path is required.");
        var target = Path.GetFullPath(destinationPath);
        var active = Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClinicDaddy"));
        if (target.Equals(active, StringComparison.OrdinalIgnoreCase) || target.StartsWith(active + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Schema bootstrap must not target the active desktop profile.");
        if (File.Exists(target) || Directory.Exists(target)) throw new IOException("Destination already exists; bootstrap never overwrites a database.");
        var parent = Path.GetDirectoryName(target)!;
        for (var directory = new DirectoryInfo(parent); directory is not null; directory = directory.Parent)
            if (directory.Exists && (directory.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new ArgumentException("Schema bootstrap paths must not traverse symlinks or junctions.");
        Directory.CreateDirectory(parent);
        var temporary = Path.Combine(parent, ".schema-bootstrap-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            using (new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
            var connectionString = new SqliteConnectionStringBuilder { DataSource = temporary, Mode = SqliteOpenMode.ReadWrite, Pooling = false }.ToString();
            await using (var connection = new SqliteConnection(connectionString))
            {
                await connection.OpenAsync();
                await using var command = connection.CreateCommand();
                command.CommandText = "CREATE TABLE schema_migrations(migration_id TEXT PRIMARY KEY, applied_at TEXT NOT NULL)";
                await command.ExecuteNonQueryAsync();
            }
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["ConnectionStrings:DefaultConnection"] = connectionString }).Build();
            await new SqliteDatabaseInitializer(new SqliteConnectionFactory(configuration), migrationRoot).InitializeAsync();
            await using (var connection = new SqliteConnection(connectionString))
            {
                await connection.OpenAsync();
                await using var command = connection.CreateCommand();
                command.CommandText = "PRAGMA wal_checkpoint(TRUNCATE); PRAGMA journal_mode=DELETE;";
                await command.ExecuteNonQueryAsync();
                command.CommandText = "PRAGMA integrity_check";
                if (!string.Equals(Convert.ToString(await command.ExecuteScalarAsync()), "ok", StringComparison.Ordinal))
                    throw new InvalidDataException("New schema failed SQLite integrity_check.");
            }
            File.Move(temporary, target, overwrite: false);
        }
        finally
        {
            // Only unique files owned by this invocation, never an existing destination.
            foreach (var suffix in new[] { "", "-wal", "-shm", "-journal" })
                if (File.Exists(temporary + suffix)) File.Delete(temporary + suffix);
        }
    }
}
