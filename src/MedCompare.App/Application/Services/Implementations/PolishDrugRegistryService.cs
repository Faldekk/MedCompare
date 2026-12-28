using MedCompare.Application.Models;
using MedCompare.Application.Repositories.Contracts;
using MedCompare.Application.Services.Contracts;

namespace MedCompare.Application.Services.Implementations;

public sealed class PolishDrugRegistryService : IPolishDrugRegistryService
{
    private readonly IPolishDrugRegistryRepository _repository;

    public PolishDrugRegistryService(IPolishDrugRegistryRepository repository)
    {
        _repository = repository;
    }

    public Task<List<PolishDrugRegistryItem>> SearchAsync(string query, int limit = 100)
    {
        return _repository.SearchAsync(query, limit);
    }
}
