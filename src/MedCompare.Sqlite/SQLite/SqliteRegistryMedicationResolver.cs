using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MedCompare.Application.Models;
using MedCompare.Application.Services.Contracts;
using Microsoft.Data.Sqlite;

namespace MedCompare.Infrastructure.SQLite;

/// <summary>Read-only RPL composition resolution. No drugs-table ID/name fallback or chemical inference.</summary>
public sealed class SqliteRegistryMedicationResolver(SqliteConnectionFactory factory) : IRegistryMedicationResolver
{
    public async Task<string> GetDatasetIdAsync(CancellationToken cancellationToken = default)
        => (await ReadCatalogAsync(null, cancellationToken)).DatasetId;

    /// <summary>Whole-catalog audit from one consistent read transaction; no per-product database reloads.</summary>
    public async Task<IReadOnlyList<RegistryMedicationResolution>> ResolveAllAsync(CancellationToken cancellationToken = default)
    {
        var catalog = await ReadCatalogAsync(null, cancellationToken, includeAllProducts: true);
        var indexes = BuildIndexes(catalog);
        return catalog.Products.Select(row => ResolveCatalog(catalog with { Product = row.Product, Composition = row.Composition },
            null, cancellationToken, indexes)).ToArray();
    }

    public async Task<RegistryMedicationResolution> ResolveAsync(long registryProductId, string? expectedDatasetId = null,
        CancellationToken cancellationToken = default)
    {
        if (registryProductId <= 0) throw new ArgumentOutOfRangeException(nameof(registryProductId));
        if (expectedDatasetId is not null) ArgumentException.ThrowIfNullOrWhiteSpace(expectedDatasetId);
        var catalog = await ReadCatalogAsync(registryProductId, cancellationToken);
        return ResolveCatalog(catalog, expectedDatasetId, cancellationToken);
    }

    private static RegistryMedicationResolution ResolveCatalog(Catalog catalog, string? expectedDatasetId,
        CancellationToken cancellationToken, Indexes? indexes = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        RegistryMedicationResolution Failure(RegistryMedicationStatus status, string message, RegistryProductDetails? product = null, string? raw = null)
            => new(catalog.DatasetId, status, product, raw, null, [], message);
        if (expectedDatasetId is not null && !string.Equals(expectedDatasetId, catalog.DatasetId, StringComparison.Ordinal))
            return Failure(RegistryMedicationStatus.DatasetMismatch, MedCompare.Localization.DiagnosticText.Get("Zmieniono dataset katalogu. Wybierz produkt ponownie; lokalne ID nie zostały użyte."));
        if (catalog.Product is null) return Failure(RegistryMedicationStatus.ProductNotFound, MedCompare.Localization.DiagnosticText.Get("Nie znaleziono produktu RPL o wskazanym ID."));
        var product = catalog.Product;
        var raw = catalog.Composition;
        if (string.IsNullOrWhiteSpace(raw)) return Failure(RegistryMedicationStatus.MissingComposition, MedCompare.Localization.DiagnosticText.Get("Brak składu produktu w RPL; nie można przekazać produktu do sprawdzania."), product, raw);

        // Explicit imported-field grammar v1: only semicolons separate components.
        // Plus/comma/slash may be part of a chemical name and are never guessed as separators.
        var names = raw.Split(';').Select(name => name.Trim()).ToArray();
        if (names.Length > 64 || names.Any(string.IsNullOrWhiteSpace))
            return Failure(RegistryMedicationStatus.InvalidComposition, MedCompare.Localization.DiagnosticText.Get("Nieobsługiwany lub niepełny zapis składu RPL. Zweryfikuj dane źródłowe."), product, raw);

        indexes ??= BuildIndexes(catalog);
        var direct = indexes.Direct;
        var aliases = indexes.Aliases;
        var components = new List<RegistryComponentResolution>();
        foreach (var name in names)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var key = SubstanceIdentityRules.Normalize(name);
            var directIds = direct.GetValueOrDefault(key) ?? [];
            var aliasIds = aliases.GetValueOrDefault(key) ?? [];
            var ids = directIds.Union(aliasIds).Order().ToArray();
            var candidates = ids.Where(catalog.Substances.ContainsKey).Select(id => catalog.Substances[id].Identity).ToArray();
            // An explicit alias may name the canonical substance differently, but
            // all competing targets must still share a verified local identity.
            var expectedName = directIds.Count > 0 ? key : candidates.FirstOrDefault()?.Name ?? key;
            var match = ids.Any(id => !catalog.Substances.ContainsKey(id))
                ? SubstanceMatchStatus.AmbiguousName : SubstanceIdentityRules.Classify(candidates, expectedName);
            if (match == SubstanceMatchStatus.Matched && candidates[0].LocalId <= 0) match = SubstanceMatchStatus.NotFound;
            var chosen = match == SubstanceMatchStatus.Matched ? candidates[0] : null;
            var substance = new MedicationSubstanceSelection(chosen?.LocalId, chosen?.Name ?? name, chosen?.UpstreamId, match);
            var message = match switch
            {
                SubstanceMatchStatus.Matched => directIds.Count > 0 ? MedCompare.Localization.DiagnosticText.Get("Dokładna nazwa/klucz lokalny.") : MedCompare.Localization.DiagnosticText.Get("Jawne mapowanie z tabeli synonimów; nie tłumaczenie heurystyczne."),
                SubstanceMatchStatus.ConflictingUpstreamIds => MedCompare.Localization.DiagnosticText.Get("Sprzeczne identyfikatory DDInter; nie wybrano kandydata."),
                SubstanceMatchStatus.MissingUpstreamId => MedCompare.Localization.DiagnosticText.Get("Brak ID DDInter potrzebnego do potwierdzenia równoważności duplikatów."),
                SubstanceMatchStatus.InvalidUpstreamId => MedCompare.Localization.DiagnosticText.Get("Nieprawidłowy format ID DDInter w grupie kandydatów."),
                SubstanceMatchStatus.AmbiguousName => MedCompare.Localization.DiagnosticText.Get("Niejednoznaczne nazwy lub niepełne mapowanie synonimu."),
                _ => MedCompare.Localization.DiagnosticText.Get("Brak dokładnego dopasowania lub jawnego synonimu. Wymagane mapowanie danych, nie zgadywanie składu.")
            };
            var evidence = indexes.Evidence.GetValueOrDefault(key)?.ToArray() ?? [];
            if (match == SubstanceMatchStatus.NotFound && ids.Length == 0 && indexes.Forms.TryGetValue(key, out var forms))
            {
                var parents = forms.Where(row => row.ParentId is not null).Select(row => row.ParentId!.Value).Distinct().Order().ToArray();
                var targets = parents.Where(catalog.Substances.ContainsKey).Select(id => catalog.Substances[id].Identity).ToArray();
                if (parents.Length > 0 && targets.Length == parents.Length && forms.Select(row => row.UnII).Distinct().Count() == 1
                    && forms.Select(row => row.ParentUnII).Distinct().Count() == 1 && indexes.ValidForms.Contains(key)
                    && targets.All(row => System.Text.RegularExpressions.Regex.IsMatch(row.UpstreamId ?? "", "^DDInter[0-9]+$"))
                    && SubstanceIdentityRules.Classify(targets, targets[0].Name) == SubstanceMatchStatus.Matched)
                {
                    var target = targets[0]; var form = forms[0];
                    components.Add(new(name, new(target.LocalId, target.Name, target.UpstreamId, SubstanceMatchStatus.Matched),
                        Array.AsReadOnly(targets), MedCompare.Localization.DiagnosticText.Get("Postać sól/hydrat → substancja DDInter. Nie jest to synonim ani potwierdzenie równoważności/dawki. Wymaga osobnego potwierdzenia."), [])
                    { ChemicalForm = new(form.UnII, form.Label, form.Formula, form.ParentUnII!, target.Name, form.Url, form.Sha256) });
                    continue;
                }
                message = MedCompare.Localization.DiagnosticText.Get("Powiązanie postaci chemicznej nie ma pełnego, jednoznacznego dowodu. Nie wybrano substancji macierzystej.");
            }
            components.Add(new(name, substance, Array.AsReadOnly(candidates), message, Array.AsReadOnly(evidence)));
        }
        var resolved = components.Count(component => component.Substance.IsResolved);
        var status = resolved == components.Count ? RegistryMedicationStatus.Resolved
            : resolved > 0 ? RegistryMedicationStatus.PartiallyResolved : RegistryMedicationStatus.Unresolved;
        if (status == RegistryMedicationStatus.Resolved && components.Any(component => component.ChemicalForm is not null))
            status = RegistryMedicationStatus.ChemicalFormConfirmationRequired;
        var selection = new MedicationSelection(catalog.DatasetId, product.ProductId, product.ProductName,
            components.Select(component => component.Substance), product.RegistryId);
        return new(catalog.DatasetId, status, product, raw, selection, components.AsReadOnly(),
            status == RegistryMedicationStatus.ChemicalFormConfirmationRequired ? MedCompare.Localization.DiagnosticText.Get("Sprawdź postać soli/hydratu i jej powiązanie z DDInter. Przekazanie wymaga jawnego potwierdzenia; nie oznacza równoważności klinicznej ani dawki.")
            : status == RegistryMedicationStatus.Resolved ? MedCompare.Localization.DiagnosticText.Get("Pełny skład pola RPL został rozpoznany w lokalnym katalogu. Wynik nie ocenia bezpieczeństwa terapii.")
            : MedCompare.Localization.DiagnosticText.Get("Skład nie jest w pełni rozpoznany. Nie przekazuj rozpoznanego podzbioru jako całego produktu; brak dopasowania nie oznacza bezpieczeństwa."));
    }

    private sealed record SubstanceRow(SubstanceIdentity Identity, string? NormalizedName);
    private sealed record ProductRow(RegistryProductDetails Product, string? Composition);
    private sealed record Indexes(Dictionary<string, HashSet<long>> Direct, Dictionary<string, HashSet<long>> Aliases,
        Dictionary<string, List<RegistryAliasEvidence>> Evidence, Dictionary<string, FormRow[]> Forms, HashSet<string> ValidForms);
    private static Indexes BuildIndexes(Catalog catalog)
    {
        var direct = new Dictionary<string, HashSet<long>>(StringComparer.Ordinal);
        var aliases = new Dictionary<string, HashSet<long>>(StringComparer.Ordinal);
        var evidence = new Dictionary<string, List<RegistryAliasEvidence>>(StringComparer.Ordinal);
        static void Index(Dictionary<string, HashSet<long>> index, string? name, long id)
        {
            var key = SubstanceIdentityRules.Normalize(name);
            if (key.Length == 0) return;
            if (!index.TryGetValue(key, out var ids)) index[key] = ids = [];
            ids.Add(id);
        }
        foreach (var row in catalog.Substances.Values)
        { Index(direct, row.Identity.Name, row.Identity.LocalId); Index(direct, row.NormalizedName, row.Identity.LocalId); }
        foreach (var alias in catalog.Aliases)
        {
            Index(aliases, alias.Name, alias.LocalId); Index(aliases, alias.NormalizedName, alias.LocalId);
            foreach (var key in new[] { SubstanceIdentityRules.Normalize(alias.Name), SubstanceIdentityRules.Normalize(alias.NormalizedName) }.Distinct(StringComparer.Ordinal))
            {
                if (!evidence.TryGetValue(key, out var rows)) evidence[key] = rows = [];
                rows.Add(new(alias.Id, alias.LocalId, alias.Name, alias.Source));
            }
        }
        var forms = catalog.Forms.GroupBy(row => row.NormalizedName).ToDictionary(group => group.Key, group => group.ToArray());
        return new(direct, aliases, evidence, forms, forms.Where(group => group.Value.All(row => row.ParentId is { } id
            && catalog.Substances.TryGetValue(id, out var parent) && IsValidFormEvidence(row, parent.Identity.Name))).Select(group => group.Key).ToHashSet());
    }
    private sealed record FormRow(string NormalizedName, string Name, string UnII, string Label, string? Formula,
        string Url, string Sha256, string Json, string Scope, long? ParentId, string? ParentUnII, string? ReviewStatus);
    private static bool IsValidFormEvidence(FormRow row, string parentName)
    {
        try
        {
            if (SubstanceIdentityRules.Normalize(row.Name) != row.NormalizedName || row.Scope != "evidence_only_not_for_interaction_transfer"
                || row.ReviewStatus != "needs_review" || row.ParentId is null || row.ParentUnII == row.UnII
                || !System.Text.RegularExpressions.Regex.IsMatch(row.UnII, "^[A-Z0-9]{10}$")
                || !System.Text.RegularExpressions.Regex.IsMatch(row.ParentUnII ?? "", "^[A-Z0-9]{10}$")
                || row.Url != $"https://gsrs.ncats.nih.gov/api/v1/substances({row.UnII})?view=full"
                || Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(row.Json))) != row.Sha256) return false;
            using var json = JsonDocument.Parse(row.Json); var root = json.RootElement;
            if (root.GetProperty("approvalID").GetString() != row.UnII || root.GetProperty("substanceClass").GetString() != "chemical"
                || (root.TryGetProperty("deprecated", out var deprecated) && deprecated.GetBoolean())) return false;
            if (!root.GetProperty("names").EnumerateArray().Any(name => name.GetProperty("name").GetString() == row.Label)) return false;
            var relations = root.GetProperty("relationships").EnumerateArray()
                .Where(relation => !relation.TryGetProperty("deprecated", out var dep) || !dep.GetBoolean())
                .Where(relation => !relation.GetProperty("relatedSubstance").TryGetProperty("deprecated", out var dep) || !dep.GetBoolean()).ToArray();
            string? Related(JsonElement relation) => relation.GetProperty("relatedSubstance").TryGetProperty("approvalID", out var id) ? id.GetString() : null;
            var moieties = relations.Where(relation => relation.GetProperty("type").GetString() == "ACTIVE MOIETY").Select(Related).Distinct().ToArray();
            var parentLabels = relations.Where(relation => Related(relation) == row.ParentUnII).SelectMany(relation =>
            {
                var related = relation.GetProperty("relatedSubstance");
                return new[] { "name", "refPname" }.Where(name => related.TryGetProperty(name, out _)).Select(name => related.GetProperty(name).GetString());
            });
            return moieties.Length == 1 && moieties[0] == row.ParentUnII
                && parentLabels.Any(label => SubstanceIdentityRules.Normalize(label) == SubstanceIdentityRules.Normalize(parentName))
                && relations.Any(relation => relation.GetProperty("type").GetString()?.Contains("SALT/SOLVATE", StringComparison.Ordinal) == true && Related(relation) == row.ParentUnII);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException) { return false; }
    }
    private sealed record AliasRow(long Id, long LocalId, string Name, string? NormalizedName, string? Source);
    private sealed record Catalog(string DatasetId, RegistryProductDetails? Product, string? Composition,
        Dictionary<long, SubstanceRow> Substances, List<AliasRow> Aliases, List<ProductRow> Products, List<FormRow> Forms);

    private async Task<Catalog> ReadCatalogAsync(long? productId, CancellationToken token, bool includeAllProducts = false)
    {
        token.ThrowIfCancellationRequested();
        await using var connection = factory.CreateConnection();
        var settings = new SqliteConnectionStringBuilder(connection.ConnectionString) { Mode = SqliteOpenMode.ReadOnly, Pooling = false };
        connection.ConnectionString = settings.ToString();
        await connection.OpenAsync(token);
        using var transaction = connection.BeginTransaction(deferred: true);
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        RegistryProductDetails? product = null;
        string? composition = null;
        var substances = new Dictionary<long, SubstanceRow>();
        var aliases = new List<AliasRow>();
        var products = new List<ProductRow>();
        var forms = new List<FormRow>();
        async Task Read(string label, string sql, Action<SqliteDataReader> consume)
        {
            digest.AppendData(Encoding.UTF8.GetBytes(label + "\n"));
            await using var command = connection.CreateCommand(); command.Transaction = transaction; command.CommandText = sql;
            await using var reader = await command.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token))
            {
                var values = Enumerable.Range(0, reader.FieldCount).Select(index => reader.IsDBNull(index) ? null : reader.GetValue(index)).ToArray();
                digest.AppendData(JsonSerializer.SerializeToUtf8Bytes(values));
                digest.AppendData([10]);
                consume(reader);
            }
        }
        static string? Text(SqliteDataReader reader, int index) => reader.IsDBNull(index) ? null : reader.GetString(index);
        await Read("rpl-semicolon-v1", "SELECT id,rpl_id,product_name,normalized_product_name,active_substance_text,strength,pharmaceutical_form,source,source_version FROM polish_drug_registry_items ORDER BY id", reader =>
        {
            if (includeAllProducts || reader.GetInt64(0) == productId)
            {
                var details = new RegistryProductDetails(reader.GetInt64(0), Text(reader, 1), reader.GetString(2), Text(reader, 5), Text(reader, 6), Text(reader, 7) ?? string.Empty, Text(reader, 8));
                if (includeAllProducts) products.Add(new(details, Text(reader, 4)));
                if (details.ProductId == productId) { product = details; composition = Text(reader, 4); }
            }
        });
        await Read("substances-v1", "SELECT id,name,normalized_name,ddinter_id,source FROM active_substances ORDER BY id", reader =>
            substances.Add(reader.GetInt64(0), new(new(reader.GetInt64(0), reader.GetString(1), Text(reader, 3), Text(reader, 4)), Text(reader, 2))));
        await Read("explicit-synonyms-v1", "SELECT id,active_substance_id,synonym,normalized_synonym,source FROM active_substance_synonyms ORDER BY id", reader =>
            aliases.Add(new(reader.GetInt64(0), reader.GetInt64(1), reader.GetString(2), Text(reader, 3), Text(reader, 4))));
        await using var tables = connection.CreateCommand(); tables.Transaction = transaction;
        tables.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('registry_chemical_forms','registry_chemical_form_names','registry_chemical_form_parent_links')";
        if (Equals(await tables.ExecuteScalarAsync(token), 3L))
        {
            // Evidence is part of the confirmation fingerprint, including rows without a valid parent.
            await Read("chemical-forms-v1", "SELECT form_unii,official_name,formula,source_url,source_sha256,source_json,approval_scope FROM registry_chemical_forms ORDER BY form_unii", _ => { });
            await Read("chemical-form-names-v1", "SELECT normalized_registry_name,registry_name,form_unii,evidence_manifest_sha256 FROM registry_chemical_form_names ORDER BY normalized_registry_name", _ => { });
            await Read("chemical-form-links-v1", "SELECT form_unii,local_parent_id,parent_unii,review_status FROM registry_chemical_form_parent_links ORDER BY form_unii,local_parent_id", _ => { });
            await using var command = connection.CreateCommand(); command.Transaction = transaction;
            command.CommandText = """
                SELECT n.normalized_registry_name,n.registry_name,f.form_unii,f.official_name,f.formula,f.source_url,f.source_sha256,f.source_json,f.approval_scope,
                       l.local_parent_id,l.parent_unii,l.review_status
                FROM registry_chemical_form_names n JOIN registry_chemical_forms f ON f.form_unii=n.form_unii
                LEFT JOIN registry_chemical_form_parent_links l ON l.form_unii=f.form_unii ORDER BY n.normalized_registry_name,l.local_parent_id
                """;
            await using var reader = await command.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token)) forms.Add(new(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), Text(reader, 4),
                reader.GetString(5), reader.GetString(6), reader.GetString(7), reader.GetString(8), reader.IsDBNull(9) ? null : reader.GetInt64(9), Text(reader, 10), Text(reader, 11)));
        }
        transaction.Commit();
        return new("catalog-sha256-v1:" + Convert.ToHexString(digest.GetHashAndReset()), product, composition, substances, aliases, products, forms);
    }
}
