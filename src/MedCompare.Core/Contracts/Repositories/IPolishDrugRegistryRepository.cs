using MedCompare.Application.Models;

namespace MedCompare.Application.Repositories.Contracts;

public interface IPolishDrugRegistryRepository
{
    Task<List<PolishDrugRegistryItem>> SearchAsync(string query, int limit = 100);
}
