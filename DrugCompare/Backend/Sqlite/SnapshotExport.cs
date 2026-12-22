using System.IO;
using Microsoft.Data.Sqlite;

namespace DrugCompare.Infrastructure.SQLite;

public static class SnapshotExport
{
    public static void Create(string sourcePath, string destinationPath)
    {
        if (!Path.IsPathRooted(sourcePath) || !Path.IsPathRooted(destinationPath)) throw new ArgumentException("Absolute paths required.");
        if (Path.GetFullPath(sourcePath).Equals(Path.GetFullPath(destinationPath), StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Source and snapshot must differ.");
        using var source = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = sourcePath, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        source.Open();
        // Reserve a new destination; never overwrite an existing backup or database.
        using (new FileStream(destinationPath, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
        using var destination = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = destinationPath, Mode = SqliteOpenMode.ReadWrite, Pooling = false }.ToString());
        destination.Open();
        source.BackupDatabase(destination);
        // Backup copies the source journal mode too. A single-file read-only mount
        // must not require adjacent WAL/SHM files or a writable snapshot directory.
        using (var journal = destination.CreateCommand())
        {
            journal.CommandText = "PRAGMA journal_mode=DELETE";
            if (!string.Equals(Convert.ToString(journal.ExecuteScalar()), "delete", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Snapshot could not be made standalone; do not serve this file.");
        }
        using var check = destination.CreateCommand(); check.CommandText = "PRAGMA integrity_check";
        if (!Equals(check.ExecuteScalar(), "ok")) throw new InvalidDataException("Snapshot integrity check failed; do not serve this file.");
    }
}
