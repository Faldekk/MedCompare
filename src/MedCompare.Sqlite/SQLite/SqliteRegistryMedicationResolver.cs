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
            return Failure(RegistryMedicationStatus.DatasetMismatch, "Zmieniono dataset katalogu. Wybierz produkt ponownie; lokalne ID nie zostały użyte.");
        if (catalog.Product is null) return Failure(RegistryMedicationStatus.ProductNotFound, "Nie znaleziono produktu RPL o wskazanym ID.");
        var product = catalog.Product;
        var raw = catalog.Composition;
        if (string.IsNullOrWhiteSpace(raw)) return Failure(RegistryMedicationStatus.MissingComposition, "Brak składu produktu w RPL; nie można przekazać produktu do sprawdzania.", product, raw);

        // Explicit imported-field grammar v1: only semicolons separate components.
        // Plus/comma/slash may be part of a chemical name and are never guessed as separators.
        var names = raw.Split(';').Select(name => name.Trim()).ToArray();
        if (names.Length > 64 || names.Any(string.IsNullOrWhiteSpace))
            return Failure(RegistryMedicationStatus.InvalidComposition, "Nieobsługiwany lub niepełny zapis składu RPL. Zweryfikuj dane źródłowe.", product, raw);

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
                SubstanceMatchStatus.Matched => directIds.Count > 0 ? "Dokładna nazwa/klucz lokalny." : "Jawne mapowanie z tabeli synonimów; nie tłumaczenie heurystyczne.",
                SubstanceMatchStatus.ConflictingUpstreamIds => "Sprzeczne identyfikatory DDInter; nie wybrano kandydata.",
                SubstanceMatchStatus.MissingUpstreamId => "Brak ID DDInter potrzebnego do potwierdzenia równoważności duplikatów.",
                SubstanceMatchStatus.InvalidUpstreamId => "Nieprawidłowy format ID DDInter w grupie kandydatów.",
                SubstanceMatchStatus.AmbiguousName => "Niejednoznaczne nazwy lub niepełne mapowanie synonimu.",
                _ => "Brak dokładnego dopasowania lub jawnego synonimu. Wymagane mapowanie danych, nie zgadywanie składu."
            };
            var evidence = indexes.Evidence.GetValueOrDefault(key)?.ToArray() ?? [];
            components.Add(new(name, substance, Array.AsReadOnly(candidates), message, Array.AsReadOnly(evidence)));
        }
        var resolved = components.Count(component => component.Substance.IsResolved);
        var status = resolved == components.Count ? RegistryMedicationStatus.Resolved
            : resolved > 0 ? RegistryMedicationStatus.PartiallyResolved : RegistryMedicationStatus.Unresolved;
        var selection = new MedicationSelection(catalog.DatasetId, product.ProductId, product.ProductName,
            components.Select(component => component.Substance), product.RegistryId);
        return new(catalog.DatasetId, status, product, raw, selection, components.AsReadOnly(),
            status == RegistryMedicationStatus.Resolved ? "Pełny skład pola RPL został rozpoznany w lokalnym katalogu. Wynik nie ocenia bezpieczeństwa terapii."
            : "Skład nie jest w pełni rozpoznany. Nie przekazuj rozpoznanego podzbioru jako całego produktu; brak dopasowania nie oznacza bezpieczeństwa.");
    }

    private sealed record SubstanceRow(SubstanceIdentity Identity, string? NormalizedName);
    private sealed record ProductRow(RegistryProductDetails Product, string? Composition);
    private sealed record Indexes(Dictionary<string, HashSet<long>> Direct, Dictionary<string, HashSet<long>> Aliases,
        Dictionary<string, List<RegistryAliasEvidence>> Evidence);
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
        return new(direct, aliases, evidence);
    }
    private sealed record AliasRow(long Id, long LocalId, string Name, string? NormalizedName, string? Source);
    private sealed record Catalog(string DatasetId, RegistryProductDetails? Product, string? Composition,
        Dictionary<long, SubstanceRow> Substances, List<AliasRow> Aliases, List<ProductRow> Products);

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
        transaction.Commit();
        return new("catalog-sha256-v1:" + Convert.ToHexString(digest.GetHashAndReset()), product, composition, substances, aliases, products);
    }
}
