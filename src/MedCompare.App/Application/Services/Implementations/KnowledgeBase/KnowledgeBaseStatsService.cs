using MedCompare.Application.Models.KnowledgeBase;
using MedCompare.Application.Repositories.Contracts.KnowledgeBase;
using MedCompare.Application.Services.Contracts.KnowledgeBase;

namespace MedCompare.Application.Services.Implementations.KnowledgeBase;

public sealed class KnowledgeBaseStatsService : IKnowledgeBaseStatsService
{
    private readonly IKnowledgeChunkRepository _knowledgeChunkRepository;

    public KnowledgeBaseStatsService(
        IKnowledgeChunkRepository knowledgeChunkRepository)
    {
        _knowledgeChunkRepository = knowledgeChunkRepository;
    }

    public Task<KnowledgeBaseStats> GetStatsAsync(
        CancellationToken cancellationToken = default)
    {
        return _knowledgeChunkRepository.GetStatsAsync(cancellationToken);
    }
}
