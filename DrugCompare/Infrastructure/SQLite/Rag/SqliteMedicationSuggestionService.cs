using DrugCompare.Application.Services.Contracts.Rag;

namespace DrugCompare.Infrastructure.SQLite.Rag;

public sealed class SqliteMedicationSuggestionService(SqliteConnectionFactory factory) : IMedicationSuggestionService
{
    public async Task<IReadOnlyList<MedicationSuggestion>> SearchAsync(string text, CancellationToken cancellationToken = default)
    {
        if (text.Trim().Length < 2) return [];
        await using var connection = factory.CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT name, kind, composition FROM (
                SELECT DISTINCT name, 'substancja czynna' kind, '' composition FROM active_substances
                WHERE INSTR(LOWER(name),LOWER($text))>0
                UNION
                SELECT d.name, 'nazwa handlowa', GROUP_CONCAT(DISTINCT a.name)
                FROM drugs d JOIN drug_active_substances da ON da.drug_id=d.id
                JOIN active_substances a ON a.id=da.active_substance_id
                WHERE INSTR(LOWER(d.name),LOWER($text))>0 GROUP BY d.name
            ) ORDER BY CASE WHEN LOWER(name)=LOWER($text) THEN 0
                WHEN INSTR(LOWER(name),LOWER($text))=1 THEN 1 ELSE 2 END,
                CASE WHEN kind='substancja czynna' THEN 0 ELSE 1 END, LENGTH(name), name LIMIT 8
            """;
        command.Parameters.AddWithValue("$text", text.Trim());
        var result = new List<MedicationSuggestion>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken)) result.Add(new(reader.GetString(0), reader.GetString(1), reader.GetString(2)));
        return result;
    }
}
