using MedCompare.Application.Models;

namespace MedCompare.Application.Services.Contracts;

public interface IDataManagementService
{
    Task<DataManagementStatusResult> GetDataManagementStatusAsync();
}
