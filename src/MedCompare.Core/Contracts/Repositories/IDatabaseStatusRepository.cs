using MedCompare.Application.Models;

namespace MedCompare.Application.Repositories.Contracts;

public interface IDatabaseStatusRepository
{
    Task<DatabaseStatusResult> GetDatabaseStatusAsync();
    Task<DatabaseStatusResult> GetDatabaseStatusAsync(CancellationToken cancellationToken)
        => GetDatabaseStatusAsync();
}
