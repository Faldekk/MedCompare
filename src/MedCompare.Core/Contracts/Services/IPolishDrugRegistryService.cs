using MedCompare.Application.Models;

namespace MedCompare.Application.Services.Contracts;

public interface IPolishDrugRegistryService
{
    Task<List<PolishDrugRegistryItem>> SearchAsync(string query, int limit = 100);
}
