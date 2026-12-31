using MedCompare.Application.Models;

namespace MedCompare.Application.Services.Contracts.Rag;

public sealed record EvidenceInteractionAssessment(bool Requested, bool Resolved, string Message,
    IReadOnlyList<ActiveSubstanceItem> Substances, IReadOnlyList<InteractionResult> Interactions)
{
    public string? ChemicalFormConfirmationToken { get; init; }
}

public interface IEvidenceInteractionService
{
    Task<EvidenceInteractionAssessment> CheckAsync(string question, string firstMedication,
        string secondMedication, CancellationToken cancellationToken = default);

    Task<EvidenceInteractionAssessment> CheckConfirmedAsync(string question, string firstMedication,
        string secondMedication, string? chemicalFormConfirmationToken, CancellationToken cancellationToken = default)
        => CheckAsync(question, firstMedication, secondMedication, cancellationToken);
}
