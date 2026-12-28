using MedCompare.Application.Models;

namespace MedCompare.Application.Services.Contracts;

public interface IDrugLookupService
{
    Task<DrugLookupResult?> FindDrugAsync(string drugName);
}
