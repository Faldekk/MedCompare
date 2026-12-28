using MedCompare.Application.Models;
using MedCompare.Application.Services.Contracts;

namespace MedCompare.Application.Services.Implementations;

public sealed class DisabledDataManagementService : IDataManagementService
{
    public Task<DataManagementStatusResult> GetDataManagementStatusAsync()
    {
        return Task.FromResult(new DataManagementStatusResult());
    }
}
