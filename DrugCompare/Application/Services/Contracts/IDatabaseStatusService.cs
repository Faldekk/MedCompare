using DrugCompare.Application.Models;

namespace DrugCompare.Application.Services.Contracts;

public interface IDatabaseStatusService
{
    Task<DatabaseStatusResult> GetDatabaseStatusAsync();
    Task<DatabaseStatusResult> GetDatabaseStatusAsync(CancellationToken cancellationToken)
        => GetDatabaseStatusAsync();
}
