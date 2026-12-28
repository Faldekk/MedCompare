using MedCompare.Infrastructure.SQLite;
using MedCompare.Application.Models;
using MedCompare.Application.Repositories.Contracts;
using Microsoft.Data.Sqlite;

namespace MedCompare.Infrastructure.SQLite;

public sealed class SqliteInteractionRepository : IInteractionRepository
{
    private readonly SqliteConnectionFactory _connectionFactory;

    public SqliteInteractionRepository(SqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<List<InteractionResult>> CheckInteractionsAsync(
        IReadOnlyCollection<ActiveSubstanceItem> substances)
    {
        var items = substances
            .Where(x =>
                !string.IsNullOrWhiteSpace(x.Name) ||
                !string.IsNullOrWhiteSpace(x.NormalizedName) ||
                x.DatabaseId.HasValue)
            .GroupBy(x => x.DatabaseId?.ToString() ?? Normalize(x.NormalizedName.Length > 0 ? x.NormalizedName : x.Name))
            .Select(x => x.First())
            .ToList();

        if (items.Count < 2)
        {
            return new List<InteractionResult>();
        }

        var results = new List<InteractionResult>();

        await using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync();
        // Connection-local functions keep input and stored legacy keys equivalent without rewriting data.
        connection.CreateFunction<string?, string>("interaction_name", Normalize, isDeterministic: true);
        connection.CreateFunction<string?, int>("interaction_severity", InteractionSeverity.GetRank, isDeterministic: true);

        System.Diagnostics.Debug.WriteLine($"INTERACTION DB: {connection.DataSource}");
        System.Diagnostics.Debug.WriteLine(
            "INTERACTION INPUT: " +
            string.Join(", ", items.Select(x =>
                $"{x.Name}:{x.DatabaseId?.ToString() ?? "NULL"}:{x.DDInterId ?? "NO_DDINTER"}")));

        for (var i = 0; i < items.Count; i++)
        {
            for (var j = i + 1; j < items.Count; j++)
            {
                var first = items[i];
                var second = items[j];

                var byId = await FindInteractionByIdAsync(connection, first, second);

                if (byId is not null)
                {
                    results.Add(byId);
                    continue;
                }

                // Known IDs are authoritative; do not substitute a similarly named substance.
                if (first.DatabaseId.HasValue && second.DatabaseId.HasValue) continue;

                var byName = await FindInteractionByNormalizedNameAsync(connection, first, second);

                if (byName is not null)
                {
                    results.Add(byName);
                }
            }
        }

        System.Diagnostics.Debug.WriteLine($"INTERACTION RESULTS: {results.Count}");

        return results
            .OrderByDescending(x => InteractionSeverity.GetRank(x.Severity))
            .ThenBy(x => x.SubstanceA, StringComparer.Ordinal)
            .ThenBy(x => x.SubstanceB, StringComparer.Ordinal)
            .ThenBy(x => x.Source, StringComparer.Ordinal)
            .ToList();
    }

    private static async Task<InteractionResult?> FindInteractionByIdAsync(
        SqliteConnection connection,
        ActiveSubstanceItem first,
        ActiveSubstanceItem second)
    {
        if (!first.DatabaseId.HasValue || !second.DatabaseId.HasValue)
        {
            return null;
        }

        const string sql = """
            SELECT
                si.id,
                si.severity,
                si.source,
                a.name AS substance_a,
                b.name AS substance_b
            FROM substance_interactions si
            JOIN active_substances a ON a.id = si.substance_a_id
            JOIN active_substances b ON b.id = si.substance_b_id
            WHERE
                (
                    si.substance_a_id = @first_id
                    AND si.substance_b_id = @second_id
                )
                OR
                (
                    si.substance_a_id = @second_id
                    AND si.substance_b_id = @first_id
                )
            ORDER BY interaction_severity(si.severity) DESC,
                lower(trim(coalesce(si.source, ''))) COLLATE BINARY,
                coalesce(si.source, '') COLLATE BINARY, si.id
            LIMIT 1;
            """;

        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("@first_id", first.DatabaseId.Value);
        command.Parameters.AddWithValue("@second_id", second.DatabaseId.Value);

        await using var reader = await command.ExecuteReaderAsync();

        if (!await reader.ReadAsync())
        {
            return null;
        }

        return BuildResult(reader, "ID match");
    }

    private static async Task<InteractionResult?> FindInteractionByNormalizedNameAsync(
        SqliteConnection connection,
        ActiveSubstanceItem first,
        ActiveSubstanceItem second)
    {
        var firstName = Normalize(
            !string.IsNullOrWhiteSpace(first.NormalizedName)
                ? first.NormalizedName
                : first.Name);

        var secondName = Normalize(
            !string.IsNullOrWhiteSpace(second.NormalizedName)
                ? second.NormalizedName
                : second.Name);

        if (string.IsNullOrWhiteSpace(firstName) || string.IsNullOrWhiteSpace(secondName))
        {
            return null;
        }

        var firstIds = await ResolveNameIdsAsync(connection, firstName, first.DatabaseId);
        var secondIds = await ResolveNameIdsAsync(connection, secondName, second.DatabaseId);
        if (firstIds.Count == 0 || secondIds.Count == 0 || firstIds.Intersect(secondIds).Any()) return null;

        var sql = """
            SELECT
                si.id,
                si.severity,
                si.source,
                a.name AS substance_a,
                b.name AS substance_b
            FROM substance_interactions si
            JOIN active_substances a ON a.id = si.substance_a_id
            JOIN active_substances b ON b.id = si.substance_b_id
            WHERE
                (
                    a.id IN (FIRST_IDS)
                    AND b.id IN (SECOND_IDS)
                )
                OR
                (
                    a.id IN (SECOND_IDS)
                    AND b.id IN (FIRST_IDS)
                )
            ORDER BY
                interaction_severity(si.severity) DESC,
                lower(trim(coalesce(si.source, ''))) COLLATE BINARY,
                coalesce(si.source, '') COLLATE BINARY, si.id
            LIMIT 1;
            """;

        await using var command = connection.CreateCommand();
        var firstParameters = firstIds.Select((_, i) => "@first" + i).ToArray();
        var secondParameters = secondIds.Select((_, i) => "@second" + i).ToArray();
        command.CommandText = sql.Replace("FIRST_IDS", string.Join(",", firstParameters)).Replace("SECOND_IDS", string.Join(",", secondParameters));
        for (var i = 0; i < firstIds.Count; i++) command.Parameters.AddWithValue(firstParameters[i], firstIds[i]);
        for (var i = 0; i < secondIds.Count; i++) command.Parameters.AddWithValue(secondParameters[i], secondIds[i]);

        await using var reader = await command.ExecuteReaderAsync();

        if (!await reader.ReadAsync())
        {
            return null;
        }

        return BuildResult(reader, "name fallback");
    }

    internal static async Task<List<long>> ResolveNameIdsAsync(SqliteConnection connection, string key, long? knownId = null)
        => (await ResolveNameMatchAsync(connection, key, knownId)).Ids;

    internal static async Task<(List<long> Ids, SubstanceMatchStatus Status)> ResolveNameMatchAsync(
        SqliteConnection connection, string key, long? knownId = null)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT id,name,ddinter_id FROM active_substances WHERE interaction_name(normalized_name)=@key ORDER BY id";
        command.Parameters.AddWithValue("@key", key);
        var candidates = new List<(long Id, string Name, string Identity)>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) candidates.Add((reader.GetInt64(0), reader.GetString(1), reader.IsDBNull(2) ? "" : reader.GetString(2).Trim()));
        if (knownId.HasValue) return candidates.Any(c => c.Id == knownId.Value)
            ? ([knownId.Value], SubstanceMatchStatus.Matched) : ([], SubstanceMatchStatus.NotFound);
        if (candidates.Count == 0) return ([], SubstanceMatchStatus.NotFound);
        if (candidates.Count == 1) return ([candidates[0].Id], SubstanceMatchStatus.Matched);
        // Same upstream identity is an alias between local rows, NOT a database merge.
        // A name alone, a missing upstream ID, or conflicting IDs never establishes equivalence.
        if (candidates.Any(c => c.Identity.Length == 0)) return ([], SubstanceMatchStatus.MissingUpstreamId);
        if (candidates.Any(c => !System.Text.RegularExpressions.Regex.IsMatch(c.Identity, @"^DDInter[0-9]+$", System.Text.RegularExpressions.RegexOptions.CultureInvariant)))
            return ([], SubstanceMatchStatus.InvalidUpstreamId);
        if (candidates.Select(c => c.Identity).Distinct(StringComparer.Ordinal).Count() > 1)
            return ([], SubstanceMatchStatus.ConflictingUpstreamIds);
        if (candidates.Any(c => Normalize(c.Name) != key)) return ([], SubstanceMatchStatus.AmbiguousName);
        return (candidates.Select(c => c.Id).ToList(), SubstanceMatchStatus.Matched);
    }

    private static InteractionResult BuildResult(SqliteDataReader reader, string matchMode)
    {
        var substanceA = GetString(reader, "substance_a");
        var substanceB = GetString(reader, "substance_b");
        var severity = GetString(reader, "severity");
        var source = GetNullableString(reader, "source") ?? "Local DDInter SQLite database";

        return new InteractionResult
        {
            SubstanceA = substanceA,
            SubstanceB = substanceB,
            Severity = severity,
            Message = $"Interaction found between {substanceA} and {substanceB}. Severity: {severity}. Match: {matchMode}. Verify clinically.",
            Source = source
        };
    }

    internal static string Normalize(string? value)
    {
        return string.Join(" ", (value ?? "").ToLowerInvariant()
            .Replace('_', ' ').Replace('-', ' ')
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private static string GetString(SqliteDataReader reader, string column)
    {
        var ordinal = reader.GetOrdinal(column);
        return reader.IsDBNull(ordinal) ? "" : reader.GetString(ordinal);
    }

    private static string? GetNullableString(SqliteDataReader reader, string column)
    {
        var ordinal = reader.GetOrdinal(column);
        return reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
    }
}
