using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using MedCompare.Application.Models;

namespace MedCompare.Infrastructure.SQLite;

/// <summary>Exact URPL bilingual row + exact FDA UNII identity; no translation heuristic or parent-moiety traversal.</summary>
public static class UrplUnIIRegistryMapping
{
    public sealed record Title(string LatinName, string EnglishName, int Page, int Row, string Status, string? Reason);
    private sealed record Titles(string Schema, string SourcePdfSha256, Title[] Entries);
    private sealed record Manifest(string Version, string NamesEntry, string RecordsEntry, Dictionary<string, string> FilesSha256);
    public sealed record FdaEvidence(string UnII, string Name, string Type, long Line, string Field);
    public sealed record Decision(string Name, string NormalizedName, int ProductsAffected, string PreviousReason,
        string Category, string[] NamePatternTags, string Status, string Reason, string? UnII, string? PreferredName,
        long[] LocalIds, Title[] BilingualEvidence, FdaEvidence[] LocalEvidence);
    private static string Key(string value) => string.Join(" ", value.Trim().ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public static async Task RunAsync(string sourcePath, string? newDestination, string vocabularyDirectory, string priorChebiReport,
        string reportPath, CancellationToken token = default)
    {
        foreach (var path in new[] { sourcePath, vocabularyDirectory, priorChebiReport, reportPath }) MappingSnapshotSafety.RequireIsolatedPath(path);
        if (File.Exists(reportPath) || Directory.Exists(reportPath)) throw new ArgumentException("New report required.");
        if (newDestination is not null)
        {
            MappingSnapshotSafety.RequireIsolatedPath(newDestination);
            if (File.Exists(newDestination) || Directory.Exists(newDestination) || Path.GetFullPath(newDestination).Equals(Path.GetFullPath(reportPath), StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("New distinct snapshot path required.");
        }
        string Input(string name)
        {
            if (Path.GetFileName(name) != name) throw new InvalidDataException("Manifest entries must be plain file names.");
            var path = Path.Combine(vocabularyDirectory, name); MappingSnapshotSafety.RequireIsolatedPath(path); return path;
        }
        var manifest = JsonSerializer.Deserialize<Manifest>(await File.ReadAllTextAsync(Input("source.manifest.json"), token))!;
        foreach (var required in new[] { "entries.json", "titles.pdf", "UNIIs.zip", "UNII_Data.zip" })
            if (!manifest.FilesSha256.TryGetValue(required, out var checksum) || !Regex.IsMatch(checksum, "^[A-F0-9]{64}$"))
                throw new InvalidDataException("All four source artifacts require pinned SHA-256 checksums.");
        foreach (var entry in manifest.FilesSha256)
            if (MappingSnapshotSafety.Hash(Input(entry.Key)) != entry.Value) throw new InvalidDataException("Vocabulary checksum mismatch.");
        var titles = JsonSerializer.Deserialize<Titles>(await File.ReadAllTextAsync(Input("entries.json"), token))!;
        if (titles.Schema != "urpl-native-titles-v1" || titles.SourcePdfSha256 != MappingSnapshotSafety.Hash(Input("titles.pdf")))
            throw new InvalidDataException("Unverified bilingual artifact/source PDF.");
        var source = SqliteConnectionFactory.ForReadOnlySnapshot(sourcePath);
        var sourceHash = MappingSnapshotSafety.Hash(source.DatabasePath);
        var baseline = await new SqliteRegistryMedicationResolver(source).ResolveAllAsync(token);
        using var prior = JsonDocument.Parse(await File.ReadAllTextAsync(priorChebiReport, token));
        if (prior.RootElement.GetProperty("Schema").GetString() != "chebi-rpl-exact-v1"
            || prior.RootElement.GetProperty("MappedDatasetId").GetString() != baseline.FirstOrDefault()?.DatasetId)
            throw new InvalidDataException("Prior classification is for another catalog; audit the intended snapshot first.");
        var previous = prior.RootElement.GetProperty("Decisions").EnumerateArray().ToDictionary(row => row.GetProperty("NormalizedAlias").GetString()!, row => row.GetProperty("Reason").GetString()!);
        var local = new List<SubstanceIdentity>();
        await using (var connection = source.CreateConnection())
        {
            await connection.OpenAsync(token); await using var command = connection.CreateCommand();
            command.CommandText = "SELECT id,name,ddinter_id,source FROM active_substances ORDER BY id";
            await using var reader = await command.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token)) local.Add(new(reader.GetInt64(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetString(3)));
        }
        var wanted = local.Select(row => Key(row.Name)).Concat(titles.Entries.Where(row => row.Status == "ExactBilingualRow").Select(row => Key(row.EnglishName))).ToHashSet(StringComparer.Ordinal);
        var names = new Dictionary<string, List<FdaEvidence>>(StringComparer.Ordinal);
        void Add(string name, string id, string type, long line, string field)
        {
            var key = Key(name); if (!wanted.Contains(key)) return;
            if (!Regex.IsMatch(id, "^[A-Z0-9]{10}$")) throw new InvalidDataException("Malformed UNII.");
            if (!names.TryGetValue(key, out var rows)) names[key] = rows = [];
            rows.Add(new(id, name, type, line, field));
        }
        foreach (var (row, line) in ReadArchive(Input("UNIIs.zip"), manifest.NamesEntry, token))
        { Add(row["NAME"], row["UNII"], row["TYPE"], line, "NAME"); Add(row["DISPLAY_NAME"], row["UNII"], "preferred", line, "DISPLAY_NAME"); }
        var used = names.Values.SelectMany(rows => rows).Select(row => row.UnII).ToHashSet();
        var records = ReadArchive(Input("UNII_Data.zip"), manifest.RecordsEntry, token).Where(item => used.Contains(item.Row["UNII"]))
            .ToDictionary(item => item.Row["UNII"], item => item.Row, StringComparer.Ordinal);
        HashSet<string> Ids(string name) => names.GetValueOrDefault(Key(name))?.Select(row => row.UnII).ToHashSet(StringComparer.Ordinal) ?? [];
        bool PreciseChemical(string id) => records.TryGetValue(id, out var row) && row["INGREDIENT_TYPE"] == "INGREDIENT SUBSTANCE" && row["SUBSTANCE_TYPE"] == "chemical";
        bool HasEligibleName(string name) => names.GetValueOrDefault(Key(name))?.Any(row => row.Type is "of" or "cn" or "sys" or "preferred") == true;
        var localById = new Dictionary<string, List<SubstanceIdentity>>(StringComparer.Ordinal);
        foreach (var row in local)
        {
            var ids = Ids(row.Name); if (ids.Count != 1 || !PreciseChemical(ids.Single()) || !HasEligibleName(row.Name)) continue;
            var id = ids.Single(); if (!localById.TryGetValue(id, out var rows)) localById[id] = rows = []; rows.Add(row);
        }
        var titleIndex = titles.Entries.GroupBy(row => Key(row.LatinName)).ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
        var all = baseline.SelectMany(product => product.Components.Select(component => (Product: product, Component: component))).ToArray();
        var decisions = new List<Decision>();
        foreach (var group in all.GroupBy(row => SubstanceIdentityRules.Normalize(row.Component.SourceName), StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            if (group.All(row => row.Component.Substance.IsResolved)) continue;
            var variants = group.Select(row => row.Component.SourceName).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            var old = previous.GetValueOrDefault(group.Key) ?? "NoPriorReason";
            var tags = Tags(variants[0]);
            var category = old switch
            {
                "AmbiguousChebiName" => "DictionaryAmbiguity",
                "ChebiEntityNotInLocalDictionary" => "NoLocalProvenDictionaryIdentity",
                "UnreviewedChebiEntityOrSynonym" => "UnreviewedSource",
                _ => tags.Contains("NonSpecificDeclaration") ? "NoSpecificIngredientDeclared" : "MissingExactNameBridge"
            };
            var affected = group.Select(row => row.Product.Product!.ProductId).Distinct().Count();
            void Skip(string reason, Title[]? evidence = null, string? id = null) => decisions.Add(new(variants[0], group.Key, affected, old, category, tags, "Skipped", reason, id,
                id is not null && records.ContainsKey(id) ? records[id]["DISPLAY_NAME"] : null, [], evidence ?? [], []));
            if (group.Any(row => row.Component.Substance.MatchStatus != SubstanceMatchStatus.NotFound)) { Skip("ExistingLocalConflict"); continue; }
            if (old == "AmbiguousChebiName") { Skip("CrossSourceAmbiguityRequiresReview"); continue; }
            if (tags.Contains("NonSpecificDeclaration")) { Skip("NoSpecificIngredientDeclared"); continue; }
            var variantRows = variants.Select(name => titleIndex.GetValueOrDefault(Key(name)) ?? []).ToArray();
            if (variantRows.Any(rows => rows.Length == 0)) { Skip("NoExactBilingualRow"); continue; }
            var evidence = variantRows.SelectMany(rows => rows).ToArray();
            if (evidence.Any(row => row.Status != "ExactBilingualRow")) { Skip("ComplexBilingualCell", evidence); continue; }
            var english = evidence.Select(row => row.EnglishName).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var englishIds = english.Select(name => Ids(name)).ToArray();
            if (englishIds.Any(ids => ids.Count == 0)) { Skip("NoExactFdaName", evidence); continue; }
            var ids = englishIds.SelectMany(ids => ids).Distinct(StringComparer.Ordinal).ToArray();
            if (englishIds.Any(ids => ids.Count != 1) || ids.Length != 1) { Skip("AmbiguousUnII", evidence); continue; }
            var id = ids[0];
            if (!PreciseChemical(id) || english.Any(name => !HasEligibleName(name))) { Skip("NonChemicalOrImpreciseUnII", evidence, id); continue; }
            if (!localById.TryGetValue(id, out var targets)) { Skip("NoLocalProvenSameUnII", evidence, id); continue; }
            // A generic local label can be attached to a precise hydrated FDA record.
            // Without local structure identifiers, do not erase an explicit salt/hydrate qualifier through such a synonym.
            var qualified = tags.Contains("SaltHydrateOrComplexNameCandidate") || english.Any(name => Regex.IsMatch(Key(name),
                @"hydrat|hydrochloride|hydrobromide|sodium|potassium|calcium|fumarate|succinate|besilate|besylate|citrate|mesilate|mesylate|phosphate|sulfate|sulphate|acetate"));
            if (qualified && targets.Any(target => !english.Any(name => Key(name) == Key(target.Name))))
            { Skip("QualifiedNameDiffersInLocalLabel", evidence, id); continue; }
            if (SubstanceIdentityRules.Classify(targets, targets[0].Name) != SubstanceMatchStatus.Matched) { Skip("ConflictingLocalIdentities", evidence, id); continue; }
            var proof = targets.SelectMany(row => names[Key(row.Name)]).Concat(english.SelectMany(name => names[Key(name)]))
                .Where(row => row.UnII == id).DistinctBy(row => (row.UnII, row.Name, row.Type, row.Field)).ToArray();
            decisions.Add(new(variants[0], group.Key, affected, old, category, tags, "ExactUrplUnIIIdentity", "Exact native bilingual cell plus same precise FDA UNII; no parent/salt conversion.",
                id, records[id]["DISPLAY_NAME"], targets.Select(row => row.LocalId).Order().ToArray(), evidence, proof));
        }
        foreach (var entry in manifest.FilesSha256) if (MappingSnapshotSafety.Hash(Input(entry.Key)) != entry.Value) throw new IOException("Vocabulary changed while planning.");
        if (MappingSnapshotSafety.Hash(source.DatabasePath) != sourceHash) throw new IOException("Backup changed while planning.");
        IReadOnlyList<RegistryMedicationResolution> after = baseline; var inserted = 0;
        if (newDestination is not null)
        {
            var aliases = decisions.Where(row => row.Status == "ExactUrplUnIIIdentity").SelectMany(mapping => mapping.LocalIds.Select(id => new MappingSnapshotSafety.Alias(id, mapping.Name, mapping.NormalizedName,
                $"URPL Ph.Eur.12.1 pp={string.Join(',', mapping.BilingualEvidence.Select(row => row.Page).Distinct())}; FDA-UNII:{mapping.UnII}; {manifest.Version}; pdf-sha256={titles.SourcePdfSha256}")));
            (inserted, after) = await MappingSnapshotSafety.ApplyAsync(source.DatabasePath, newDestination, baseline, aliases, token);
        }
        if (MappingSnapshotSafety.Hash(source.DatabasePath) != sourceHash) throw new IOException("Original backup changed.");
        var ordered = decisions.OrderByDescending(row => row.ProductsAffected).ThenBy(row => row.NormalizedName, StringComparer.Ordinal).ToArray();
        var report = new
        {
            Schema = "urpl-unii-mapping-v1",
            Applied = newDestination is not null,
            OriginalBackupSha256 = sourceHash,
            OriginalBackupUnchanged = true,
            SourceDatasetId = baseline.FirstOrDefault()?.DatasetId,
            MappedDatasetId = after.FirstOrDefault()?.DatasetId,
            Vocabulary = manifest,
            PriorClassificationSha256 = MappingSnapshotSafety.Hash(priorChebiReport),
            RemainingNamesBefore = decisions.Count,
            CategoryCounts = decisions.GroupBy(row => row.Category).ToDictionary(group => group.Key, group => group.Count()),
            NamePatternTagsAreTriageOnly = true,
            TagCounts = decisions.SelectMany(row => row.NamePatternTags).GroupBy(tag => tag).ToDictionary(group => group.Key, group => group.Count()),
            ProductCount = baseline.Count,
            ResolvedBefore = baseline.Count(row => row.CanTransfer),
            ResolvedAfter = after.Count(row => row.CanTransfer),
            ProductStatusesAfter = after.GroupBy(row => row.Status).ToDictionary(group => group.Key.ToString(), group => group.Count()),
            NamesAdded = decisions.Count(row => row.Status == "ExactUrplUnIIIdentity"),
            AliasRowsInserted = inserted,
            DecisionCounts = decisions.GroupBy(row => row.Reason).ToDictionary(group => group.Key, group => group.Count()),
            Decisions = ordered
        };
        var options = new JsonSerializerOptions { WriteIndented = true }; options.Converters.Add(new JsonStringEnumConverter());
        await using var output = new FileStream(reportPath, FileMode.CreateNew, FileAccess.Write); await JsonSerializer.SerializeAsync(output, report, options, token);
    }
    private static string[] Tags(string name)
    {
        var tags = new List<string>(); var value = Key(name);
        if (value.Contains("homeopatycz") || value is "produkt leczniczy" or "substancja czynna") tags.Add("NonSpecificDeclaration");
        if (Regex.IsMatch(value, @"hydrochlorid|hydrobromid|fumaras|succinas|besilas|natric|kalic|calci|hydric|hydrat|sulfas|phosphas|citras|tartras|arginin|lysinu")) tags.Add("SaltHydrateOrComplexNameCandidate");
        if (Regex.IsMatch(value, @"vaccin|immunoglobulin|insulin|antigen|toxinum|virus|mabum\b|cellula")) tags.Add("BiologicalNameCandidate");
        if (Regex.IsMatch(value, @"extract|herba|folium|radix|fructus|cortex|oleum")) tags.Add("NaturalMaterialOrExtractCandidate");
        return tags.Count == 0 ? ["OtherNameRequiresIdentityLookup"] : tags.ToArray();
    }
    internal static IEnumerable<(Dictionary<string, string> Row, long Line)> ReadArchive(string path, string entryName, CancellationToken token)
    {
        using var zip = ZipFile.OpenRead(path); var entry = zip.GetEntry(entryName) ?? throw new InvalidDataException("Missing pinned archive entry.");
        if (entry.Length > 200_000_000) throw new InvalidDataException("Vocabulary entry exceeds preparation limit.");
        using var reader = new StreamReader(entry.Open()); var header = (reader.ReadLine() ?? throw new InvalidDataException("Missing TSV header")).Split('\t'); long line = 1;
        while (reader.ReadLine() is { } text)
        { token.ThrowIfCancellationRequested(); line++; if (text.Length == 0) continue; var cells = text.Split('\t'); if (cells.Length != header.Length) throw new InvalidDataException("Malformed TSV row"); yield return (header.Select((name, index) => (name, index)).ToDictionary(item => item.name, item => cells[item.index], StringComparer.Ordinal), line); }
    }
}
