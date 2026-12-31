using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace MedCompare.Infrastructure.SQLite.Rag;

public sealed partial class OllamaHybridRagRetriever
{
    private async Task<string> DiagnoseOfflineAsync(CancellationToken token)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        await using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = _factory.DatabasePath, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString()))
        {
            await connection.OpenAsync(token);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT product_name,active_substance,section_number,chunk_text FROM knowledge_chunks WHERE review_status IN ('reviewed','verified','needs_review')";
            await using var reader = await command.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token))
            {
                token.ThrowIfCancellationRequested();
                string Value(int i) => reader.IsDBNull(i) ? "" : reader.GetString(i);
                var content = $"title: {Value(0)} | substance: {Value(1)} | section: {Value(2)} | text: {Value(3)}";
                var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("v1|" + content)));
                counts[hash] = counts.GetValueOrDefault(hash) + 1;
            }
        }
        var text = new StringBuilder()
            .AppendLine(MedCompare.Localization.DiagnosticText.Get("Diagnostyka offline — bez zapytań do Ollama, bez budowania indeksu."))
            .AppendLine(MedCompare.Localization.DiagnosticText.Get("Baza źródeł: {0}", _factory.DatabasePath))
            .AppendLine(MedCompare.Localization.DiagnosticText.Get("Indeks: {0}", Path.GetFullPath(_indexPath)))
            .AppendLine(MedCompare.Localization.DiagnosticText.Get("Model skonfigurowany: {0}; wektorowe wyszukiwanie {1}.", _model, (_enabled ? MedCompare.Localization.DiagnosticText.Get("włączone") : MedCompare.Localization.DiagnosticText.Get("wyłączone"))))
            .AppendLine(MedCompare.Localization.DiagnosticText.Get("Fragmenty kwalifikowane do indeksu: {0:N0}; unikalne treści/konteksty: {1:N0}.", counts.Values.Sum(), counts.Count));
        if (!File.Exists(_indexPath)) return text.AppendLine(MedCompare.Localization.DiagnosticText.Get("Brak pliku indeksu. Diagnostyka nie tworzy go. FTS pozostaje dostępne.")).ToString();
        text.AppendLine(MedCompare.Localization.DiagnosticText.Get("Plik indeksu istnieje: {0:N0} B (bez WAL/SHM).", new FileInfo(_indexPath).Length));
        await using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = _indexPath, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString()))
        {
            await connection.OpenAsync(token);
            await using var total = connection.CreateCommand();
            total.CommandText = "SELECT count(*) FROM vectors";
            text.AppendLine(MedCompare.Localization.DiagnosticText.Get("Wszystkie zapisy wektorowe w pliku (także inne korpusy): {0:N0}.", Convert.ToInt64(await total.ExecuteScalarAsync(token))));
            var partitions = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT model,hash FROM vectors WHERE corpus=$corpus ORDER BY model,hash";
            command.Parameters.AddWithValue("$corpus", Corpus);
            await using var reader = await command.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token))
            {
                var key = reader.GetString(0);
                if (!partitions.TryGetValue(key, out var hashes)) partitions[key] = hashes = new(StringComparer.Ordinal);
                hashes.Add(reader.GetString(1));
            }
            if (partitions.Count == 0) text.AppendLine(MedCompare.Localization.DiagnosticText.Get("Brak zapisów dla ścieżki tej bazy. Wektory innej kopii nie są jej pokryciem."));
            foreach (var (key, hashes) in partitions)
            {
                var covered = counts.Keys.Count(hashes.Contains);
                var coveredSources = counts.Where(pair => hashes.Contains(pair.Key)).Sum(pair => pair.Value);
                text.AppendLine(MedCompare.Localization.DiagnosticText.Get("Partycja cache: {0}", key))
                    .AppendLine(MedCompare.Localization.DiagnosticText.Get("  Zgodne treści: {0:N0}/{1:N0}; fragmenty: {2:N0}/{3:N0}; brakujące treści: {4:N0}; nieaktualne hashe: {5:N0}.", covered, counts.Count, coveredSources, counts.Values.Sum(), counts.Count - covered, hashes.Count - covered));
            }
        }
        return text.AppendLine(MedCompare.Localization.DiagnosticText.Get("Digest aktualnie zainstalowanego modelu nie został sprawdzony offline. Partycja cache nie dowodzi zgodności z bieżącym modelem ani poprawności wartości/wymiarów wektorów."))
            .AppendLine(MedCompare.Localization.DiagnosticText.Get("Pokrycie obejmuje needs_review; status dopuszczenia źródła do odpowiedzi jest osobną regułą. Brak wektorów nie wyłącza FTS.")).ToString();
    }
}
