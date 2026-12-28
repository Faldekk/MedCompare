using MedCompare.Application.Models.KnowledgeBase;
using MedCompare.Application.Services.Contracts.KnowledgeBase;

namespace MedCompare.Application.Repositories.Contracts.KnowledgeBase;

/// <summary>
/// Persists one parsed ChPL document together with its sections and search chunks.
/// The implementation must make the whole operation atomic.
/// </summary>
public interface IAtomicKnowledgeBaseIngestionRepository
{
    Task<KnowledgeBaseIngestionResult> IngestAsync(
        ChplDocumentRecord document,
        IReadOnlyCollection<ChplSectionRecord> sections,
        CancellationToken cancellationToken = default);
}
