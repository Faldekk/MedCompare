using MedCompare.Application.Models.Rag;

namespace MedCompare.Application.Services.Contracts.Rag;

public interface IRagRetriever
{
    Task<IReadOnlyList<KnowledgeChunkResult>> RetrieveAsync(
        string query,
        RagRetrievalOptions options,
        CancellationToken cancellationToken = default);
}
