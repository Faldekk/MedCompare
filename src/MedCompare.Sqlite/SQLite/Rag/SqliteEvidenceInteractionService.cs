using System.Text.RegularExpressions;
using MedCompare.Application.Models;
using MedCompare.Application.Services.Contracts;
using MedCompare.Application.Services.Contracts.Rag;
using MedCompare.Application.Services.Implementations.Rag;

namespace MedCompare.Infrastructure.SQLite.Rag;

public sealed class SqliteEvidenceInteractionService(SqliteConnectionFactory factory, IInteractionCheckerService checker)
    : IEvidenceInteractionService
{
    public async Task<EvidenceInteractionAssessment> CheckAsync(string question, string firstMedication,
        string secondMedication, CancellationToken cancellationToken = default)
        => await CheckConfirmedAsync(question, firstMedication, secondMedication, null, cancellationToken);

    public async Task<EvidenceInteractionAssessment> CheckConfirmedAsync(string question, string firstMedication,
        string secondMedication, string? chemicalFormConfirmationToken, CancellationToken cancellationToken = default)
    {
        var explicitPair = !string.IsNullOrWhiteSpace(firstMedication) || !string.IsNullOrWhiteSpace(secondMedication);
        var pairLanguage = Regex.IsMatch(question, @"łącz|lacz|razem|połąc|polacz|together|combin|porówn|porown|compar|między|miedzy|between|versus|\bvs\b|\+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var requested = explicitPair || QueryIntentClassifier.Classify(question) == Application.Models.Rag.QueryIntent.Interaction
            || pairLanguage;
        if (explicitPair && (string.IsNullOrWhiteSpace(firstMedication) || string.IsNullOrWhiteSpace(secondMedication)))
            return Unresolved(MedCompare.Localization.DiagnosticText.Get("Uzupełnij oba pola leków albo zostaw oba puste, aby rozpoznać parę z pytania."));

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
        // Base-substance lexical PL/EN names only; never strip salts or infer chemical parents.
        var polishNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["amlodypina"]="amlodipine", ["amlodypinę"]="amlodipine", ["amlodypiną"]="amlodipine", ["amlodypiny"]="amlodipine", ["amlodypinie"]="amlodipine",
            ["klarytromycyna"]="clarithromycin", ["klarytromycynę"]="clarithromycin", ["klarytromycyną"]="clarithromycin", ["klarytromycyny"]="clarithromycin", ["klarytromycynie"]="clarithromycin"
        };
        foreach (var (alias, canonical) in polishNames)
        {
            if (explicitPair ? !new[] { firstMedication.Trim(), secondMedication.Trim() }.Contains(alias, StringComparer.OrdinalIgnoreCase)
                : !Regex.IsMatch(question, @"(?<![\p{L}\p{N}])" + Regex.Escape(alias) + @"(?![\p{L}\p{N}])", RegexOptions.IgnoreCase)) continue;
            await using var lexical = connection.CreateCommand();
            lexical.CommandText = "SELECT id,name,normalized_name,ddinter_id,source FROM active_substances WHERE LOWER(name)=$name";
            lexical.Parameters.AddWithValue("$name", canonical);
            await using var reader = await lexical.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken)) candidates.Add(new(alias, new ActiveSubstanceItem {
                DatabaseId=reader.GetInt64(0), Name=reader.GetString(1), NormalizedName=reader.IsDBNull(2)?canonical:reader.GetString(2),
                DDInterId=reader.IsDBNull(3)?null:reader.GetString(3), Source=reader.IsDBNull(4)?"SQLite":reader.GetString(4) }));
        }
        var previews = new List<RegistryMedicationResolution>();
        await using (var registry = connection.CreateCommand())
        {
            registry.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='polish_drug_registry_items'";
            if (Convert.ToInt64(await registry.ExecuteScalarAsync(cancellationToken)) > 0)
            {
                registry.CommandText = "SELECT id,product_name,active_substance_text FROM polish_drug_registry_items WHERE " +
                    (explicitPair ? "LOWER(product_name) IN ($first,$second)" : "LENGTH(product_name)>=3 AND INSTR($question,LOWER(product_name))>0") + " ORDER BY id";
                registry.Parameters.AddWithValue("$first", firstMedication.Trim().ToLowerInvariant());
                registry.Parameters.AddWithValue("$second", secondMedication.Trim().ToLowerInvariant());
                registry.Parameters.AddWithValue("$question", question.ToLowerInvariant());
                var products = new List<(long Id, string Name, string Composition)>();
                await using (var reader = await registry.ExecuteReaderAsync(cancellationToken))
                    while (await reader.ReadAsync(cancellationToken))
                        products.Add((reader.GetInt64(0), reader.GetString(1), reader.IsDBNull(2) ? "" : reader.GetString(2)));
                foreach (var group in products.GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Key.Length))
                {
                    if (candidates.Any(c => c.Alias.Equals(group.Key, StringComparison.OrdinalIgnoreCase))) continue;
                    if (!explicitPair && !Regex.IsMatch(question, @"(?<![\p{L}\p{N}])" + Regex.Escape(group.Key) + @"(?![\p{L}\p{N}])", RegexOptions.IgnoreCase)) continue;
                    // A shorter brand must not override an already recognised full product variant.
                    if (!explicitPair && candidates.Any(c => c.Alias.Length > group.Key.Length
                        && c.Alias.Contains(group.Key, StringComparison.OrdinalIgnoreCase)
                        && Regex.IsMatch(question, @"(?<![\p{L}\p{N}])" + Regex.Escape(c.Alias) + @"(?![\p{L}\p{N}])", RegexOptions.IgnoreCase))) continue;
                    if (group.Select(p => p.Composition.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != 1)
                        return Unresolved(MedCompare.Localization.DiagnosticText.Get("UnresolvedCompositionSummary", group.Key));
                    var resolution = await new SqliteRegistryMedicationResolver(factory).ResolveAsync(group.First().Id, cancellationToken: cancellationToken);
                    if (!resolution.CanTransfer && !resolution.CanConfirmChemicalForms)
                        return Unresolved(group.Key + ": " + resolution.Message);
                    if (resolution.CanConfirmChemicalForms) previews.Add(resolution);
                    foreach (var component in resolution.Components)
                    {
                        var identity = component.Candidates.First(c => c.LocalId == component.Substance.LocalSubstanceId);
                        candidates.Add(new(group.Key, new ActiveSubstanceItem { DatabaseId = identity.LocalId, Name = identity.Name,
                            NormalizedName = SubstanceIdentityRules.Normalize(identity.Name), DDInterId = identity.UpstreamId, Source = "RPL composition" }));
                    }
                }
            }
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
                return Unresolved(MedCompare.Localization.DiagnosticText.Get("UnresolvedCompositionSummary", string.Join(", ", missing)) +
                    (suggestions.Count > 0 ? "\n" + MedCompare.Localization.DiagnosticText.Get("AvailableFullNames", string.Join("; ", suggestions.Distinct())) : ""));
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
            if (names.Count == 1)
            {
                // A named but unknown second medicine must not turn a pair question into a single-drug answer.
                // Preserve genuine generic questions such as "interactions with other medicines".
                var match = selected.First(m => m.Alias.Equals(names[0], StringComparison.OrdinalIgnoreCase));
                var tail = question[(match.Start + match.Length)..];
                var connector = Regex.Match(tail, @"^\s*(?:z|i|a|oraz|and|with)\s+(?<other>[\p{L}\p{N}].*)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                if (connector.Success && !Regex.IsMatch(connector.Groups["other"].Value,
                    @"^(?:inn\p{L}*\s+lek\p{L}*|pozostał\p{L}*\s+lek\p{L}*|other\s+(?:drugs|medicines|medications)|anything)(?:\b|[?.!])",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) pairLanguage = true;
                var head = Regex.Match(question[..match.Start], @"(?<other>[\p{L}\p{N}-]+)\s+(?:z|i|a|oraz|and|with)\s*$",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                if (head.Success && !new[] { "interakcje", "interakcja", "interactions", "interaction", "lekami", "lek", "medicines", "drugs" }
                    .Contains(head.Groups["other"].Value, StringComparer.OrdinalIgnoreCase)) pairLanguage = true;
            }
            if (names.Count < 2 && !pairLanguage)
                return new(false, false, requested ? MedCompare.Localization.DiagnosticText.Get("Pytanie o interakcje pojedynczego leku: wyszukuję ChPL. Aby sprawdzić parę w checkerze, podaj dwie nazwy.") : "", [], []);
            if (names.Count > 2 && !requested) return new(false, false, "", [], []);
            if (names.Count != 2) return Unresolved(MedCompare.Localization.DiagnosticText.Get("Rozpoznane nazwy: {0}. Wskaż dokładnie dwa leki w polach powyżej (nazwa handlowa lub substancja).", string.Join(", ", names)));
        }
        var formMessage = string.Join("\n", previews.SelectMany(p => p.Components.Where(c => c.ChemicalForm is not null)
            .Select(c => $"{p.Product!.ProductName}: {c.SourceName} → {c.ChemicalForm!.ParentName}; UNII {c.ChemicalForm.FormUnII}; {c.ChemicalForm.SourceUrl}")));
        if (previews.Count > 0)
        {
            var fingerprint = question + "|" + firstMedication + "|" + secondMedication + "|" +
                string.Join("|", previews.Select(p => p.DatasetId + ":" + p.Product!.ProductId));
            var token = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(fingerprint)));
            if (!string.Equals(token, chemicalFormConfirmationToken, StringComparison.Ordinal))
                return new(true, false, formMessage + "\n" + previews[0].Message, [], []) { ChemicalFormConfirmationToken = token };
        }
        var substances = names.SelectMany(name => candidates.Where(c => c.Alias.Equals(name, StringComparison.OrdinalIgnoreCase)).Select(c => c.Substance))
            .GroupBy(s => string.IsNullOrWhiteSpace(s.DDInterId) ? s.NormalizedName : s.DDInterId, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First()).ToArray();
        var mapping = string.Join("\n", names.Select(name => name + " → " + string.Join(", ", candidates.Where(c => c.Alias.Equals(name, StringComparison.OrdinalIgnoreCase))
            .Select(c => c.Substance.Name).Distinct(StringComparer.OrdinalIgnoreCase))));
        if (substances.Length < 2) return Unresolved(MedCompare.Localization.DiagnosticText.Get("DuplicateSubstanceMessage", mapping));
        cancellationToken.ThrowIfCancellationRequested();
        var results = await checker.CheckInteractionsAsync(substances);
        cancellationToken.ThrowIfCancellationRequested();
        var details = results.Count == 0
            ? MedCompare.Localization.DiagnosticText.Get("Brak rekordu tej pary w lokalnym checkerze. NIE oznacza to, że wolno łączyć te leki.")
            : string.Join("\n", results.Select(r => MedCompare.Localization.DiagnosticText.Get("{0} + {1}: {2}. Źródło: {3}.", r.SubstanceA, r.SubstanceB, r.Severity, r.Source)));
        return new(true, true, formMessage + (formMessage.Length > 0 ? "\n" : "") + MedCompare.Localization.DiagnosticText.Get("CheckerAssessment", mapping, details), substances, results);
    }

    private static EvidenceInteractionAssessment Unresolved(string message) => new(true, false, message, [], []);
    private sealed record Candidate(string Alias, ActiveSubstanceItem Substance);
}
