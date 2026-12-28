using MedCompare.Application.Models;
using MedCompare.Application.Services.Contracts;

namespace MedCompare.Application.Services.Implementations;

public sealed class DisabledDatabaseStatusService : IDatabaseStatusService
{
    public Task<DatabaseStatusResult> GetDatabaseStatusAsync()
    {
        return Task.FromResult(new DatabaseStatusResult());
    }
}
