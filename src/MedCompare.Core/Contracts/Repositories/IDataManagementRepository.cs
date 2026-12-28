using MedCompare.Application.Models;

namespace MedCompare.Application.Repositories.Contracts;

public interface IDataManagementRepository
{
    Task<DataManagementStatusResult> GetDataManagementStatusAsync();
}
