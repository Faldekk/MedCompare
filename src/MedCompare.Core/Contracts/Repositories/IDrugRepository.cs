using MedCompare.Application.Models;

namespace MedCompare.Application.Repositories.Contracts;

public interface IDrugRepository
{
    Task<DrugLookupResult?> FindDrugAsync(string drugName);
}
