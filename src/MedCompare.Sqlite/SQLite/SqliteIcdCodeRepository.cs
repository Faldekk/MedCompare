using MedCompare.Application.Models;
using MedCompare.Application.Repositories.Contracts;

namespace MedCompare.Infrastructure.SQLite;

public sealed class SqliteIcdCodeRepository : IIcdCodeRepository
{
    public async Task<List<IcdCodeItem>> SearchLocalizedAsync(string query,string? chapterFilter,string language,int limit=100)
    {
        if(language is not ("pl" or "en"))throw new ArgumentException(MedCompare.Localization.DiagnosticText.Get("Supported ICD languages: pl, en."));
        if(limit is <1 or >1000)throw new ArgumentOutOfRangeException(nameof(limit));
        await using var connection=_connectionFactory.CreateConnection();await connection.OpenAsync();
        connection.CreateFunction("icd_lower",(string? value)=>value?.ToLowerInvariant());
        await using var check=connection.CreateCommand();check.CommandText="SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='icd11_terms'";
        if(Equals(await check.ExecuteScalarAsync(),0L))
        {
            if (language == "en") throw new InvalidOperationException(MedCompare.Localization.DiagnosticText.Get("LegacyIcdLanguageUnavailable"));
            return await SearchCodesAsync(query,chapterFilter,limit);
        }
        await using var command=connection.CreateCommand();command.CommandText="""
            SELECT t.id,t.code,t.title,t.definition,t.chapter,t.parent_code,t.release,r.prerelease
            FROM icd11_terms t JOIN icd11_releases r ON r.release=t.release AND r.language=t.language
            WHERE t.language=$language AND t.release='2026-01' AND t.code IS NOT NULL AND trim(t.code)<>'' AND t.code GLOB '*[A-Za-z]*'
            AND ($query='' OR lower(t.code) LIKE $like OR icd_lower(t.title) LIKE $like OR icd_lower(COALESCE(t.definition,'')) LIKE $like OR lower(COALESCE(t.parent_code,'')) LIKE $like)
            AND ($chapter='' OR t.chapter=$chapter)
            ORDER BY CASE WHEN lower(t.code)=$query THEN 0 WHEN lower(t.code) LIKE $prefix THEN 1 ELSE 2 END,t.code,t.entity_id LIMIT $limit
            """;
        var normalized=query?.Trim().ToLowerInvariant()??"";
        command.Parameters.AddWithValue("$language",language);command.Parameters.AddWithValue("$query",normalized);command.Parameters.AddWithValue("$like","%"+normalized+"%");command.Parameters.AddWithValue("$prefix",normalized+"%");
        command.Parameters.AddWithValue("$chapter",chapterFilter is null or "All"?"":chapterFilter);command.Parameters.AddWithValue("$limit",limit);
        var results=new List<IcdCodeItem>();await using var reader=await command.ExecuteReaderAsync();
        while(await reader.ReadAsync())results.Add(new(){Id=reader.GetInt64(0),Code=reader.GetString(1),Title=reader.GetString(2),Description=reader.IsDBNull(3)?"":reader.GetString(3),Chapter=reader.IsDBNull(4)?"":reader.GetString(4),ParentCode=reader.IsDBNull(5)?null:reader.GetString(5),Language=language,Release=reader.GetString(6),IsPrerelease=reader.GetInt64(7)==1});
        return results;
    }
    public async Task<List<string>> GetLocalizedCategoriesAsync(string language)
    {
        if(language is not ("pl" or "en"))throw new ArgumentException(MedCompare.Localization.DiagnosticText.Get("Unsupported ICD language."));
        await using var connection=_connectionFactory.CreateConnection();await connection.OpenAsync();await using var command=connection.CreateCommand();
        command.CommandText="SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='icd11_terms'";
        if(Equals(await command.ExecuteScalarAsync(),0L))
        {
            if (language == "en") throw new InvalidOperationException(MedCompare.Localization.DiagnosticText.Get("LegacyIcdLanguageUnavailable"));
            return await GetCategoriesAsync();
        }
        command.CommandText="SELECT DISTINCT chapter FROM icd11_terms WHERE language=$language AND release='2026-01' AND chapter IS NOT NULL AND trim(chapter)<>'' ORDER BY chapter";command.Parameters.AddWithValue("$language",language);
        var results=new List<string>();await using var reader=await command.ExecuteReaderAsync();while(await reader.ReadAsync())results.Add(reader.GetString(0));return results;
    }
    private readonly SqliteConnectionFactory _connectionFactory;

    public SqliteIcdCodeRepository(SqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public Task<List<IcdCodeItem>> SearchAsync(
        string query,
        string? chapterFilter,
        int limit = 100)
    {
        return SearchCodesAsync(query, chapterFilter, limit);
    }

    public async Task<List<IcdCodeItem>> SearchCodesAsync(
        string query,
        string? chapterFilter,
        int limit = 100)
    {
        var result = new List<IcdCodeItem>();

        await using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync();

        var sql = """
            SELECT
                id,
                code,
                title,
                description,
                chapter,
                parent_code
            FROM icd_codes
            WHERE 1 = 1
              AND code IS NOT NULL
              AND trim(code) <> ''
              AND code GLOB '*[A-Za-z]*'
            """;

        if (!string.IsNullOrWhiteSpace(query))
        {
            sql += """
                
                AND (
                    lower(code) LIKE @query
                    OR lower(title) LIKE @query
                    OR lower(parent_code) LIKE @query
                )
                """;
        }

        if (!string.IsNullOrWhiteSpace(chapterFilter) &&
            !chapterFilter.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            sql += """
                
                AND chapter = @chapter
                """;
        }

        sql += """
            
            ORDER BY
                CASE
                    WHEN lower(code) = @exactQuery THEN 0
                    WHEN lower(code) LIKE @startsWithQuery THEN 1
                    WHEN lower(title) LIKE @startsWithQuery THEN 2
                    ELSE 3
                END,
                code
            LIMIT @limit;
            """;

        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        var trimmedQuery = query?.Trim().ToLowerInvariant() ?? string.Empty;

        if (!string.IsNullOrWhiteSpace(query))
        {
            command.Parameters.AddWithValue("@query", $"%{trimmedQuery}%");
            command.Parameters.AddWithValue("@exactQuery", trimmedQuery);
            command.Parameters.AddWithValue("@startsWithQuery", $"{trimmedQuery}%");
        }
        else
        {
            command.Parameters.AddWithValue("@exactQuery", string.Empty);
            command.Parameters.AddWithValue("@startsWithQuery", string.Empty);
        }

        if (!string.IsNullOrWhiteSpace(chapterFilter) &&
            !chapterFilter.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            command.Parameters.AddWithValue("@chapter", chapterFilter.Trim());
        }

        command.Parameters.AddWithValue("@limit", limit);

        await using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            result.Add(new IcdCodeItem
            {
                Id = reader.GetInt64(reader.GetOrdinal("id")),
                Code = reader.GetString(reader.GetOrdinal("code")),
                Title = reader.GetString(reader.GetOrdinal("title")),
                Description = reader.IsDBNull(reader.GetOrdinal("description"))
                    ? string.Empty
                    : reader.GetString(reader.GetOrdinal("description")),
                Chapter = reader.IsDBNull(reader.GetOrdinal("chapter"))
                    ? string.Empty
                    : reader.GetString(reader.GetOrdinal("chapter")),
                ParentCode = reader.IsDBNull(reader.GetOrdinal("parent_code"))
                    ? null
                    : reader.GetString(reader.GetOrdinal("parent_code"))
            });
        }

        return result;
    }

    public async Task<List<string>> GetCategoriesAsync()
    {
        var result = new List<string>();

        await using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync();

        const string sql = """
            SELECT DISTINCT chapter
            FROM icd_codes
            WHERE chapter IS NOT NULL
              AND trim(chapter) <> ''
            ORDER BY chapter;
            """;

        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        await using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            if (!reader.IsDBNull(0))
            {
                result.Add(reader.GetString(0));
            }
        }

        return result;
    }
}
