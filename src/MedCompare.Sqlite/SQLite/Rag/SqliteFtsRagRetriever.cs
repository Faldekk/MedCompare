using MedCompare.Application.Models.Rag;
using MedCompare.Application.Services.Contracts.Rag;
using MedCompare.Application.Services.Implementations.Rag;
using Microsoft.Data.Sqlite;
using System.Text;
using System.Text.RegularExpressions;

namespace MedCompare.Infrastructure.SQLite.Rag;

public sealed class SqliteFtsRagRetriever : IRagRetriever
{
    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    { "jakie", "jaki", "jaka", "jak", "czy", "są", "sa", "jest", "dla", "dotyczą", "dotycza", "dotyczy", "stosowania", "leku", "lek", "ten", "tego", "można", "mozna", "ma",
      "posiada", "posiadają", "posiadaja", "występują", "wystepuja", "lekowe", "lekowych", "lekami",
      "what", "which", "how", "does", "do", "can", "could", "would", "should", "is", "are", "the", "an", "of", "for", "with", "when",
      "this", "that", "medicine", "medicines", "drug", "drugs", "have", "has", "its", "and", "be", "taken", "take", "use" };
    // Controlled topic vocabulary only. Product/substance names and stored documents are never translated.
    private static readonly Dictionary<string, string[]> TopicPrefixes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["interaction"] = ["interakc", "interact"], ["interactions"] = ["interakc", "interact"],
        ["contraindication"] = ["przeciwwskaz", "contraindic"], ["contraindications"] = ["przeciwwskaz", "contraindic"],
        ["warning"] = ["ostrzeż", "ostrzez", "warning"], ["warnings"] = ["ostrzeż", "ostrzez", "warning"],
        ["precaution"] = ["ostroż", "ostroz", "precaution"], ["precautions"] = ["ostroż", "ostroz", "precaution"],
        ["dose"] = ["dawk", "dose"], ["dosage"] = ["dawk", "dosage"], ["dosing"] = ["dawk", "dosing"],
        ["overdose"] = ["przedawk", "overdose"]
    };
    private static readonly string[] MedicalPrefixes =
        ["ostrzeż", "ostrzez", "przeciwwskaz", "interakc", "dawk", "niewydoln", "wątrob", "watrob", "ciężk", "ciezk"];
    private readonly SqliteConnectionFactory _connectionFactory;

    public SqliteFtsRagRetriever(SqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<IReadOnlyList<KnowledgeChunkResult>> RetrieveAsync(
        string query,
        RagRetrievalOptions options,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        var allowedStatuses = BuildAllowedStatuses(options);

        if (allowedStatuses.Count == 0)
        {
            return [];
        }

        var ftsQuery = BuildFtsQuery(query);
        if (ftsQuery is null)
        {
            return [];
        }

        var intent = QueryIntentClassifier.Classify(query);
        var sql = BuildSql(options, allowedStatuses, QueryIntentClassifier.PreferredSections(intent));

        await using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        command.Parameters.AddWithValue("@query", ftsQuery);
        var limit = Math.Clamp(options.Limit, 1, 50);
        if (options.RequiredInteractionSubstances.Count == 0)
            command.Parameters.AddWithValue("@limit", limit);

        for (var i = 0; i < allowedStatuses.Count; i++)
        {
            command.Parameters.AddWithValue($"@status{i}", allowedStatuses[i]);
        }

        if (!string.IsNullOrWhiteSpace(options.ProductName))
        {
            command.Parameters.AddWithValue("@product_name", options.ProductName.Trim());
        }

        if (!string.IsNullOrWhiteSpace(options.SectionNumber))
        {
            command.Parameters.AddWithValue("@section_number", options.SectionNumber.Trim());
        }

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var results = new List<KnowledgeChunkResult>();

        while (await reader.ReadAsync(cancellationToken))
        {
            var source = Map(reader);
            if (options.RequiredInteractionSubstances.Count > 0)
            {
                source.RequiredInteractionSubstances = options.RequiredInteractionSubstances;
                if (RagEvidenceCatalog.Build([source]).Count == 0) continue;
            }
            results.Add(source);
            if (results.Count == limit) break;
        }

        return results;
    }

    private static string BuildSql(
        RagRetrievalOptions options,
        IReadOnlyList<string> allowedStatuses,
        IReadOnlyList<string> preferredSections)
    {
        var builder = new StringBuilder();

        builder.AppendLine("""
            SELECT
                k.id,
                k.source_type,
                k.source_id,
                k.source_title,
                k.product_name,
                k.active_substance,
                k.section_number,
                k.section_title,
                k.chunk_text,
                k.review_status,
                k.clinical_category,
                k.clinical_priority,
                k.evidence_kind,
                k.source_url
            FROM knowledge_chunks_fts
            JOIN knowledge_chunks k ON k.id = knowledge_chunks_fts.rowid
            WHERE knowledge_chunks_fts MATCH @query
        """);

        var statusPlaceholders = string.Join(
            ", ",
            allowedStatuses.Select((_, index) => $"@status{index}"));

        builder.AppendLine($"AND k.review_status IN ({statusPlaceholders})");
        if (options.SingleIngredientOnly)
            builder.AppendLine("AND LENGTH(TRIM(COALESCE(k.active_substance,''))) > 0 AND INSTR(k.active_substance,';')=0");

        if (!string.IsNullOrWhiteSpace(options.ProductName))
        {
            builder.AppendLine("AND LOWER(k.product_name) LIKE '%' || LOWER(@product_name) || '%'");
        }

        if (!string.IsNullOrWhiteSpace(options.SectionNumber))
        {
            builder.AppendLine("AND k.section_number = @section_number");
        }

        var sectionRank = preferredSections.Count == 0
            ? string.Empty
            : $"CASE k.section_number {string.Join(" ", preferredSections.Select((section, index) => $"WHEN '{section}' THEN {index}"))} ELSE {preferredSections.Count} END, ";

        builder.AppendLine($"""
            ORDER BY {sectionRank}k.clinical_priority DESC, rank, k.id
        """);
        // Pair evidence must be qualified before top-K even without embeddings.
        // Stream ranked rows and stop after K eligible sources; do not materialize
        // the complete candidate set or let unrelated high-ranked rows consume K.
        if (options.RequiredInteractionSubstances.Count == 0) builder.AppendLine("LIMIT @limit");
        builder.AppendLine(";");

        return builder.ToString();
    }

    private static List<string> BuildAllowedStatuses(RagRetrievalOptions options)
    {
        var statuses = new List<string>();

        if (options.IncludeNeedsReview)
        {
            statuses.Add("needs_review");
        }

        if (options.IncludeReviewed)
        {
            statuses.Add("reviewed");
        }

        if (options.IncludeVerified)
        {
            statuses.Add("verified");
        }

        return statuses;
    }

    private static string? BuildFtsQuery(string query)
    {
        var terms = Regex.Matches(query, @"[\p{L}\p{N}]+")
            .Select(match => match.Value)
            // Correct only known topic-word typos, never drug names or strengths.
            .Select(term => term.Equals("interacje", StringComparison.OrdinalIgnoreCase) ? "interakcje" : term)
            .Where(term => term.Length >= 2 && !StopWords.Contains(term))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(term =>
            {
                if (TopicPrefixes.TryGetValue(term, out var topic))
                    return "(" + string.Join(" OR ", topic.Select(prefix => $"\"{prefix}\"*")) + ")";
                var aliases = InteractionEvidencePolicy.SearchAliases(term);
                if (aliases.Count > 0)
                    return "(" + string.Join(" OR ", aliases.Select(alias => $"\"{alias}\"*")) + ")";
                var prefix = MedicalPrefixes.FirstOrDefault(value => term.StartsWith(value, StringComparison.OrdinalIgnoreCase));
                return prefix is null ? $"\"{term}\"" : $"\"{prefix}\"*";
            })
            .ToArray();

        return terms.Length == 0 ? null : string.Join(" AND ", terms);
    }

    internal static KnowledgeChunkResult Map(SqliteDataReader reader)
    {
        return new KnowledgeChunkResult
        {
            Id = GetInt64(reader, "id"),
            SourceType = GetString(reader, "source_type"),
            SourceId = GetNullableInt64(reader, "source_id"),
            SourceTitle = GetString(reader, "source_title"),
            ProductName = GetNullableString(reader, "product_name"),
            ActiveSubstance = GetNullableString(reader, "active_substance"),
            SectionNumber = GetNullableString(reader, "section_number"),
            SectionTitle = GetNullableString(reader, "section_title"),
            ChunkText = GetString(reader, "chunk_text"),
            ReviewStatus = GetString(reader, "review_status"),
            ClinicalCategory = GetNullableString(reader, "clinical_category"),
            ClinicalPriority = reader.GetInt32(reader.GetOrdinal("clinical_priority")),
            EvidenceKind = GetString(reader, "evidence_kind"),
            SourceUrl = GetNullableString(reader, "source_url")
        };
    }

    private static long GetInt64(SqliteDataReader reader, string column)
    {
        return reader.GetInt64(reader.GetOrdinal(column));
    }

    private static long? GetNullableInt64(SqliteDataReader reader, string column)
    {
        var ordinal = reader.GetOrdinal(column);
        return reader.IsDBNull(ordinal) ? null : reader.GetInt64(ordinal);
    }

    private static string GetString(SqliteDataReader reader, string column)
    {
        var ordinal = reader.GetOrdinal(column);
        return reader.IsDBNull(ordinal) ? string.Empty : reader.GetString(ordinal);
    }

    private static string? GetNullableString(SqliteDataReader reader, string column)
    {
        var ordinal = reader.GetOrdinal(column);
        return reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
    }
}
