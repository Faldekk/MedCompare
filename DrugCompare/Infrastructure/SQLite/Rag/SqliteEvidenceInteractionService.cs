using System.Text.RegularExpressions;
using DrugCompare.Application.Models;
using DrugCompare.Application.Services.Contracts;
using DrugCompare.Application.Services.Contracts.Rag;
using DrugCompare.Application.Services.Implementations.Rag;

namespace DrugCompare.Infrastructure.SQLite.Rag;

public sealed class SqliteEvidenceInteractionService(SqliteConnectionFactory factory, IInteractionCheckerService checker)
    : IEvidenceInteractionService
{
    public async Task<EvidenceInteractionAssessment> CheckAsync(string question, string firstMedication,
        string secondMedication, CancellationToken cancellationToken = default)
    {
        var explicitPair = !string.IsNullOrWhiteSpace(firstMedication) || !string.IsNullOrWhiteSpace(secondMedication);
        var pairLanguage = Regex.IsMatch(question, @"łącz|lacz|razem|połąc|polacz|together|combine|\+", RegexOptions.IgnoreCase);
        var requested = explicitPair || QueryIntentClassifier.Classify(question) == Application.Models.Rag.QueryIntent.Interaction
            || pairLanguage;
        if (explicitPair && (string.IsNullOrWhiteSpace(firstMedication) || string.IsNullOrWhiteSpace(secondMedication)))
            return Unresolved("Uzupełnij oba pola leków albo zostaw oba puste, aby rozpoznać parę z pytania.");

        var candidates = new List<Candidate>();
        await using var connection = factory.CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='active_substance_synonyms'";
        var synonymUnion = Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken)) > 0
            ? " UNION SELECT synonym, active_substance_id FROM active_substance_synonyms " : " ";
        // Exact names only. Brand matches collect substances of that exact product, not LIKE neighbours.
        var filter = explicitPair
            ? "LOWER(n.alias) IN ($first, $second)"
            : "LENGTH(n.alias) >= 3 AND INSTR($question, LOWER(n.alias)) > 0";
        command.CommandText = """
            SELECT n.alias, a.id, a.name, a.normalized_name, a.ddinter_id, a.source
            FROM (
                SELECT name AS alias, id AS substance_id FROM active_substances
            """ + synonymUnion + """
                UNION SELECT d.name, das.active_substance_id FROM drugs d
                      JOIN drug_active_substances das ON das.drug_id=d.id
            ) n JOIN active_substances a ON a.id=n.substance_id WHERE
            """ + " " + filter;
        command.Parameters.AddWithValue("$first", firstMedication.Trim().ToLowerInvariant());
        command.Parameters.AddWithValue("$second", secondMedication.Trim().ToLowerInvariant());
        command.Parameters.AddWithValue("$question", question.ToLowerInvariant());
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
                candidates.Add(new(reader.GetString(0), new ActiveSubstanceItem
                {
                    DatabaseId = reader.GetInt64(1), Name = reader.GetString(2),
                    NormalizedName = reader.IsDBNull(3) ? reader.GetString(2).ToLowerInvariant() : reader.GetString(3),
                    DDInterId = reader.IsDBNull(4) ? null : reader.GetString(4), Source = reader.IsDBNull(5) ? "SQLite" : reader.GetString(5)
                }));
        }
        List<string> names;
        if (explicitPair)
        {
            names = [firstMedication.Trim(), secondMedication.Trim()];
            var missing = names.Where(name => !candidates.Any(c => c.Alias.Equals(name, StringComparison.OrdinalIgnoreCase))).ToArray();
            if (missing.Length > 0)
            {
                var suggestions = new List<string>();
                foreach (var name in missing)
                {
                    await using var suggest = connection.CreateCommand();
                    suggest.CommandText = "SELECT DISTINCT d.name FROM drugs d JOIN drug_active_substances das ON das.drug_id=d.id JOIN active_substances a ON a.id=das.active_substance_id WHERE SUBSTR(LOWER(d.name),1,LENGTH($prefix))=$prefix ORDER BY LENGTH(d.name), d.name LIMIT 5";
                    suggest.Parameters.AddWithValue("$prefix", name.ToLowerInvariant());
                    await using var reader = await suggest.ExecuteReaderAsync(cancellationToken);
                    while (await reader.ReadAsync(cancellationToken)) suggestions.Add(reader.GetString(0));
                }
                return Unresolved("Nie udało się jednoznacznie rozpoznać składu dla: " + string.Join(", ", missing) +
                    ". Podaj substancję czynną lub pełną nazwę produktu z lokalnego słownika." +
                    (suggestions.Count > 0 ? "\nDostępne pełne nazwy do wyboru: " + string.Join("; ", suggestions.Distinct()) : ""));
            }
        }
        else
        {
            // Prefer full product names over overlapping shorter names (e.g. a brand and its variant).
            var matches = candidates.Select(c => c.Alias).Distinct(StringComparer.OrdinalIgnoreCase)
                .SelectMany(alias => Regex.Matches(question, @"(?<![\p{L}\p{N}])" + Regex.Escape(alias) + @"(?![\p{L}\p{N}])", RegexOptions.IgnoreCase)
                    .Select(match => (Alias: alias, Start: match.Index, Length: match.Length)))
                .OrderByDescending(m => m.Length).ToArray();
            var selected = new List<(string Alias, int Start, int Length)>();
            foreach (var match in matches)
                if (!selected.Any(m => match.Start < m.Start + m.Length && m.Start < match.Start + match.Length)) selected.Add(match);
            names = selected.OrderBy(m => m.Start).Select(m => m.Alias).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (names.Count < 2 && !pairLanguage)
                return new(false, false, requested ? "Pytanie o interakcje pojedynczego leku: wyszukuję ChPL. Aby sprawdzić parę w checkerze, podaj dwie nazwy." : "", [], []);
            if (names.Count > 2 && !requested) return new(false, false, "", [], []);
            if (names.Count != 2) return Unresolved($"Rozpoznane nazwy: {string.Join(", ", names)}. Wskaż dokładnie dwa leki w polach powyżej (nazwa handlowa lub substancja).");
        }
        var substances = names.SelectMany(name => candidates.Where(c => c.Alias.Equals(name, StringComparison.OrdinalIgnoreCase)).Select(c => c.Substance))
            .GroupBy(s => string.IsNullOrWhiteSpace(s.DDInterId) ? s.NormalizedName : s.DDInterId, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First()).ToArray();
        var mapping = string.Join("\n", names.Select(name => name + " → " + string.Join(", ", candidates.Where(c => c.Alias.Equals(name, StringComparison.OrdinalIgnoreCase))
            .Select(c => c.Substance.Name).Distinct(StringComparer.OrdinalIgnoreCase))));
        if (substances.Length < 2) return Unresolved(mapping + "\nRozpoznano tę samą substancję w obu pozycjach. To możliwe dublowanie dawki, nie brak ryzyka; checker par nie ocenia takiego przypadku.");
        cancellationToken.ThrowIfCancellationRequested();
        var results = await checker.CheckInteractionsAsync(substances);
        cancellationToken.ThrowIfCancellationRequested();
        var details = results.Count == 0
            ? "Brak rekordu tej pary w lokalnym checkerze. NIE oznacza to, że wolno łączyć te leki."
            : string.Join("\n", results.Select(r => $"{r.SubstanceA} + {r.SubstanceB}: {r.Severity}. Źródło: {r.Source}."));
        return new(true, true, "CHECKER INTERAKCJI — wynik bazy, nie odpowiedź Ollama\n" + mapping + "\n\n" + details +
            "\nMajor/Moderate opisuje poziom interakcji, nie jest automatycznym rozstrzygnięciem przeciwwskazania. Interpretację należy porównać z ChPL.", substances, results);
    }

    private static EvidenceInteractionAssessment Unresolved(string message) => new(true, false, message, [], []);
    private sealed record Candidate(string Alias, ActiveSubstanceItem Substance);
}
