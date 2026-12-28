using MedCompare.Application.Models;

namespace MedCompare.Application.Services.Contracts;

public interface IDatabaseStatusService
{
    Task<DatabaseStatusResult> GetDatabaseStatusAsync();
    Task<DatabaseStatusResult> GetDatabaseStatusAsync(CancellationToken cancellationToken)
        => GetDatabaseStatusAsync();
}
