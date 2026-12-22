using DrugCompare.Application.Models;

namespace DrugCompare.Application.Services.Contracts.Rag;

public sealed record EvidenceInteractionAssessment(bool Requested, bool Resolved, string Message,
    IReadOnlyList<ActiveSubstanceItem> Substances, IReadOnlyList<InteractionResult> Interactions);

public interface IEvidenceInteractionService
{
    Task<EvidenceInteractionAssessment> CheckAsync(string question, string firstMedication,
        string secondMedication, CancellationToken cancellationToken = default);
}
