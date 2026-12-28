using MedCompare.Application.Models.Rag;

namespace MedCompare.Application.Services.Contracts.Rag;

public interface IRagAnswerService
{
    Task<RagAnswer> GenerateAsync(string question, IReadOnlyList<KnowledgeChunkResult> retrievedSources, CancellationToken cancellationToken = default);
}
