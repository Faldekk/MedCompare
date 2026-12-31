using MedCompare.Application.Models;
using Microsoft.Data.Sqlite;

namespace MedCompare.Infrastructure.SQLite;

public partial class SqliteDatabaseStatusRepository
{
    public async Task<DatabaseStatusResult> GetDatabaseStatusAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = Path.GetFullPath(_connectionFactory.DatabasePath);
        var result = new DatabaseStatusResult
        {
            DatabasePath = path, DataDirectory = Path.GetDirectoryName(path)!, DatabaseBytes = new FileInfo(path).Length,
            ManifestStatus = MedCompare.Localization.DiagnosticText.Get("Brak zweryfikowanego manifestu powiązanego z tą bazą. Etykiety poniżej pochodzą z rekordów; nie potwierdzają wydania ani praw do redystrybucji.")
        };
        // Status never creates a database, migrates it or changes journal mode.
        await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        await connection.OpenAsync(cancellationToken);
        foreach (var table in new[] { "drugs", "active_substances", "drug_active_substances", "substance_interactions",
            "icd_codes", "polish_drug_registry_items", "chpl_documents", "chpl_sections", "knowledge_chunks",
            "active_substance_synonyms", "interaction_history", "audit_logs" })
        {
            cancellationToken.ThrowIfCancellationRequested();
            var item = new DatabaseTableStatus { Table = table };
            result.Tables.Add(item);
            var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            await using (var info = connection.CreateCommand())
            {
                info.CommandText = $"PRAGMA table_info(\"{table}\")";
                await using var reader = await info.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken)) columns.Add(reader.GetString(1));
            }
            if (columns.Count == 0) continue;
            await using (var count = connection.CreateCommand())
            {
                count.CommandText = $"SELECT count(*) FROM \"{table}\"";
                item.Rows = Convert.ToInt64(await count.ExecuteScalarAsync(cancellationToken));
            }
            async Task<string> Labels(string column)
            {
                if (!columns.Contains(column)) return MedCompare.Localization.DiagnosticText.Get("Nie zapisano");
                await using var command = connection.CreateCommand();
                // Identifiers come exclusively from the hard-coded table/column lists.
                command.CommandText = $"SELECT \"{column}\",count(*) FROM \"{table}\" GROUP BY \"{column}\" ORDER BY count(*) DESC,\"{column}\" LIMIT 8";
                var labels = new List<string>();
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken)) labels.Add($"{(reader.IsDBNull(0) ? MedCompare.Localization.DiagnosticText.Get("(brak)") : reader.GetValue(0).ToString())}: {reader.GetInt64(1):N0}");
                return labels.Count == 0 ? MedCompare.Localization.DiagnosticText.Get("Brak rekordów") : string.Join("; ", labels);
            }
            item.Sources = await Labels("source");
            item.Versions = await Labels("source_version");
            if (columns.Contains("imported_at"))
            {
                await using var dates = connection.CreateCommand();
                dates.CommandText = $"SELECT min(imported_at),max(imported_at) FROM \"{table}\"";
                await using var reader = await dates.ExecuteReaderAsync(cancellationToken);
                if (await reader.ReadAsync(cancellationToken) && !reader.IsDBNull(0))
                    item.ImportRange = MedCompare.Localization.DiagnosticText.Get("{0} → {1} (surowy zakres leksykograficzny; nie data publikacji)", reader.GetValue(0), reader.GetValue(1));
            }
        }
        long Count(string table) => result.Tables.First(t => t.Table == table).Rows ?? 0;
        result.DrugsCount = Count("drugs"); result.ActiveSubstancesCount = Count("active_substances");
        result.DrugActiveSubstancesCount = Count("drug_active_substances"); result.SubstanceInteractionsCount = Count("substance_interactions");
        return result;
    }
}
