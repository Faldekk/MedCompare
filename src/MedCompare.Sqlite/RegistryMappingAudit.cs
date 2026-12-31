using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using MedCompare.Application.Models;
using MedCompare.Infrastructure.SQLite;

namespace MedCompare.Infrastructure.SQLite;

/// <summary>Whole-snapshot coverage and review queue. Suggestions are never imported or used by the resolver.</summary>
public static class RegistryMappingAudit
{
    private sealed record DrugEvidence(long DrugId, string DrugName, string? DrugSource, SubstanceIdentity Substance);
    public static async Task ExportAsync(string snapshotPath, string reportPath, CancellationToken token = default)
    {
        var factory = SqliteConnectionFactory.ForReadOnlySnapshot(snapshotPath);
        if (!Path.IsPathFullyQualified(reportPath)) throw new ArgumentException("Absolute new report path required.");
        if (File.Exists(reportPath)) throw new IOException("Report already exists; refusing overwrite.");
        var before = Hash(factory.DatabasePath);
        var results = await new SqliteRegistryMedicationResolver(factory).ResolveAllAsync(token);
        var productNames = new Dictionary<string, List<DrugEvidence>>(StringComparer.Ordinal);
        await using (var connection = factory.CreateConnection())
        {
            await connection.OpenAsync(token);
            await using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT d.id,d.name,d.source,s.id,s.name,s.ddinter_id,s.source FROM drugs d
                JOIN drug_active_substances da ON da.drug_id=d.id
                JOIN active_substances s ON s.id=da.active_substance_id
                ORDER BY d.id,s.id
                """;
            await using var reader = await command.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token))
            {
                var name = SubstanceIdentityRules.Normalize(reader.GetString(1));
                if (!productNames.TryGetValue(name, out var candidates)) productNames[name] = candidates = [];
                candidates.Add(new(reader.GetInt64(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2),
                    new(reader.GetInt64(3), reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetString(5), reader.IsDBNull(6) ? null : reader.GetString(6))));
            }
        }
        var components = results.SelectMany(product => product.Components.Select(component => (Product: product, Component: component))).ToArray();
        var queue = components.GroupBy(row => SubstanceIdentityRules.Normalize(row.Component.SourceName), StringComparer.Ordinal)
            .Select(group =>
            {
                // Exact product-name joins are advisory only: formulation, market and salt can differ.
                var proposalEvidence = group.Where(row => !row.Component.Substance.IsResolved && row.Product.Components.Count == 1)
                    .SelectMany(row => productNames.GetValueOrDefault(SubstanceIdentityRules.Normalize(row.Product.Product!.ProductName)) ?? [])
                    .DistinctBy(candidate => (candidate.DrugId, candidate.Substance.LocalId)).OrderBy(candidate => candidate.DrugId)
                    .ThenBy(candidate => candidate.Substance.LocalId).ToArray();
                var proposals = proposalEvidence.Select(evidence => evidence.Substance).DistinctBy(candidate => candidate.LocalId).OrderBy(candidate => candidate.LocalId).ToArray();
                var unresolved = group.Where(row => !row.Component.Substance.IsResolved).ToArray();
                return new
                {
                    NormalizedRegistryName = group.Key,
                    SourceNames = group.Select(row => row.Component.SourceName).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray(),
                    ProductsAffected = group.Select(row => row.Product.Product!.ProductId).Distinct().Count(),
                    ProductsBlockedByThisComponent = unresolved.Select(row => row.Product.Product!.ProductId).Distinct().Count(),
                    Statuses = group.GroupBy(row => row.Component.Substance.MatchStatus).ToDictionary(status => status.Key.ToString(), status => status.Count()),
                    CurrentCandidates = group.SelectMany(row => row.Component.Candidates).DistinctBy(candidate => candidate.LocalId).OrderBy(candidate => candidate.LocalId).ToArray(),
                    ProposedCandidates = proposals,
                    ProposedCandidateEvidence = proposalEvidence,
                    ProposalEvidence = proposals.Length == 0 ? null : "Exact normalized product name in drugs/EMA-labelled local records, single RPL component. NOT proof of ingredient equivalence; needs_review; never auto-applied.",
                    Examples = unresolved.Select(row => new { row.Product.Product!.ProductId, row.Product.Product.ProductName, row.Product.Product.Strength }).Distinct().Take(5).ToArray()
                };
            }).OrderByDescending(row => row.ProductsBlockedByThisComponent).ThenBy(row => row.NormalizedRegistryName, StringComparer.Ordinal).ToArray();
        var after = Hash(factory.DatabasePath);
        if (before != after) throw new IOException("Snapshot changed during audit; report not created.");
        var report = new
        {
            Schema = "rpl-mapping-audit-v1",
            SnapshotSha256 = before,
            SnapshotUnchanged = true,
            DatasetId = results.FirstOrDefault()?.DatasetId,
            Scope = "Read-only full-catalog mapping audit, not clinical validation. Explicit chemical-form relationships remain conditional, not identity aliases or automatic transfer approval.",
            ProductCount = results.Count,
            ProductStatuses = results.GroupBy(result => result.Status).ToDictionary(group => group.Key.ToString(), group => group.Count()),
            UniqueParsedComponentNames = queue.Length,
            ResolvedComponentNames = queue.Count(row => row.ProductsBlockedByThisComponent == 0),
            ConditionalChemicalFormNames = results.SelectMany(row => row.Components).Where(row => row.HasChemicalForm)
                .Select(row => SubstanceIdentityRules.Normalize(row.SourceName)).Distinct().Count(),
            ChemicalFormConfirmationRequiredProducts = results.Count(row => row.CanConfirmChemicalForms),
            UnresolvedComponentNames = queue.Count(row => row.ProductsBlockedByThisComponent > 0),
            NamesWithAdvisoryCandidates = queue.Count(row => row.ProposedCandidates.Length > 0),
            UnparseableProducts = results.Where(result => result.Status is RegistryMedicationStatus.InvalidComposition or RegistryMedicationStatus.MissingComposition)
                .Select(result => new { result.Product, result.RawComposition, result.Status, result.Message }).ToArray(),
            Components = queue
        };
        var options = new JsonSerializerOptions { WriteIndented = true };
        options.Converters.Add(new JsonStringEnumConverter());
        await using var output = new FileStream(reportPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await JsonSerializer.SerializeAsync(output, report, options, token);
    }

    private static string Hash(string path)
    { using var stream = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(stream)); }
}
