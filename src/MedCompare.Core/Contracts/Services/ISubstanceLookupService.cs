using MedCompare.Application.Models;

namespace MedCompare.Application.Services.Contracts;

public interface ISubstanceLookupService
{
    Task<ActiveSubstanceItem?> FindActiveSubstanceAsync(string substanceName);
}
