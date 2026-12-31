using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using System.IO;

namespace MedCompare.Infrastructure.SQLite;

public class SqliteConnectionFactory
{
    private readonly string _connectionString;
    private readonly string _databasePath;

    private SqliteConnectionFactory(string path)
    {
        _databasePath = path;
        _connectionString = new SqliteConnectionStringBuilder
        { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false, Cache = SqliteCacheMode.Private, ForeignKeys = true, DefaultTimeout = 5 }.ToString();
    }

    public static SqliteConnectionFactory ForReadOnlySnapshot(string path, string? activeDatabasePath = null)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path)) throw new ArgumentException("An absolute snapshot path is required.");
        var full = Path.GetFullPath(path);
        var active = activeDatabasePath ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClinicDaddy", "data", "medcompare.db");
        if (full.Equals(Path.GetFullPath(active), StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("The API must not use the active desktop database.");
        if (!File.Exists(full)) throw new FileNotFoundException("Snapshot does not exist.");
        if ((File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0) throw new ArgumentException("Snapshot symlinks are not allowed.");
        return new SqliteConnectionFactory(full);
    }

    public SqliteConnectionFactory(IConfiguration configuration)
    {
        var rawConnectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(MedCompare.Localization.DiagnosticText.Get("Missing DefaultConnection connection string."));

        var builder = new SqliteConnectionStringBuilder(rawConnectionString);

        var configuredDataSource = builder.DataSource;
        var bundledDatabasePath = Path.IsPathRooted(configuredDataSource)
            ? configuredDataSource
            : Path.Combine(AppContext.BaseDirectory, configuredDataSource);

        if (IsBundledDefaultDatabase(configuredDataSource))
        {
            var localDatabaseDirectory = Path.Combine(
                MedCompare.Application.Models.LocalDataPaths.Root, "data");
            var localDatabasePath = Path.Combine(localDatabaseDirectory, "medcompare.db");

            if (!File.Exists(localDatabasePath))
            {
                if (!File.Exists(bundledDatabasePath))
                {
                    throw new FileNotFoundException(
                        MedCompare.Localization.DiagnosticText.Get("Brakuje bazy startowej:\n{0}\n\n", bundledDatabasePath) +
                        MedCompare.Localization.DiagnosticText.Get("Rozpakuj ponownie kompletną paczkę aplikacji, razem z katalogiem data i plikiem medcompare.db. ") +
                        MedCompare.Localization.DiagnosticText.Get("Nie twórz pustego pliku bazy."), bundledDatabasePath);
                }

                Directory.CreateDirectory(localDatabaseDirectory);
                File.Copy(bundledDatabasePath, localDatabasePath);
            }

            builder.DataSource = localDatabasePath;
        }
        else
        {
            builder.DataSource = bundledDatabasePath;
        }

        if (string.IsNullOrWhiteSpace(builder.DataSource) || !File.Exists(builder.DataSource))
        {
            throw new FileNotFoundException(
                MedCompare.Localization.DiagnosticText.Get("Brakuje bazy danych:\n{0}\n\n", builder.DataSource) +
                MedCompare.Localization.DiagnosticText.Get("Przywróć bazę z kopii zapasowej lub popraw ścieżkę DefaultConnection w appsettings.json. ") +
                "Nie twórz pustego pliku bazy.",
                builder.DataSource);
        }

        if (new FileInfo(builder.DataSource).Length < 1024)
        {
            throw new InvalidOperationException(
                $"Baza SQLite jest pusta lub uszkodzona: {builder.DataSource}");
        }

        // These settings are connection-scoped, unlike WAL mode configured by migrations.
        builder.ForeignKeys = true;
        builder.DefaultTimeout = 5;

        _connectionString = builder.ToString();
        _databasePath = builder.DataSource;
    }

    public SqliteConnection CreateConnection()
    {
        return new SqliteConnection(_connectionString);
    }

    public string DatabasePath => _databasePath;

    private static bool IsBundledDefaultDatabase(string configuredDataSource)
    {
        var normalized = configuredDataSource.Replace('/', Path.DirectorySeparatorChar).Trim();
        return normalized.Equals("data\\medcompare.db", StringComparison.OrdinalIgnoreCase);
    }
}
