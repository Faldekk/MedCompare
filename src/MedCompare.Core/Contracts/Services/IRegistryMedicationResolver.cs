using MedCompare.Application.Models;

namespace MedCompare.Application.Services.Contracts;

public interface IRegistryMedicationResolver
{
    Task<string> GetDatasetIdAsync(CancellationToken cancellationToken = default);
    Task<RegistryMedicationResolution> ResolveAsync(long registryProductId, string? expectedDatasetId = null,
        CancellationToken cancellationToken = default);
}
