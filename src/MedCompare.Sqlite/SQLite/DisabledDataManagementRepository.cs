using MedCompare.Application.Models;
using MedCompare.Application.Repositories.Contracts;
using System.Threading.Tasks;

namespace MedCompare.Infrastructure.SQLite;

public sealed class DisabledDataManagementRepository : IDataManagementRepository
{
    public Task<DataManagementStatusResult> GetDataManagementStatusAsync()
    {
        return Task.FromResult(new DataManagementStatusResult());
    }
}
