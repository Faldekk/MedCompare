using MedCompare.Application.Models;

namespace MedCompare.Application.Repositories.Contracts;

public interface IInteractionRepository
{
    Task<List<InteractionResult>> CheckInteractionsAsync(
        IReadOnlyCollection<ActiveSubstanceItem> substances);
}
