using MedCompare.Application.Models;

namespace MedCompare.Application.Repositories.Contracts;

public interface IInteractionHistoryRepository
{
    Task SaveInteractionCheckAsync( IReadOnlyCollection<ActiveSubstanceItem> substances,  IReadOnlyCollection<InteractionResult> results);

    Task<List<InteractionHistoryItem>> GetRecentHistoryAsync(int limit = 20);
}
