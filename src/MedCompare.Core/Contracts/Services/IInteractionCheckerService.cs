using MedCompare.Application.Models;

namespace MedCompare.Application.Services.Contracts;

public interface IInteractionCheckerService
{
    Task<List<InteractionResult>> CheckInteractionsAsync(
        IReadOnlyCollection<ActiveSubstanceItem> substances);
}
