using DrugCompare.Infrastructure.SQLite;
using DrugCompare.Application.Models;
using DrugCompare.Application.Repositories.Contracts;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace DrugCompare.Infrastructure.SQLite;

public partial class SqliteDatabaseStatusRepository : IDatabaseStatusRepository
{
    private readonly SqliteConnectionFactory _connectionFactory;

    public SqliteDatabaseStatusRepository(SqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<Dictionary<string, long>> GetTableCountsAsync()
    {
        var tables = new[]
        {
            "drugs",
            "drug_active_substances",
            "active_substances",
            "substance_interactions",
            "icd_codes",
            "polish_drug_registry_items",
            "audit_logs",
            "interaction_history"
        };

        var result = new Dictionary<string, long>();

        await using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync();

        foreach (var table in tables)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = $"SELECT COUNT(*) FROM {table};";

            var value = await command.ExecuteScalarAsync();
            result[table] = Convert.ToInt64(value);
        }

        return result;
    }

    public async Task<DatabaseStatusResult> GetDatabaseStatusAsync()
    {
        return await GetDatabaseStatusAsync(CancellationToken.None);
    }
}
