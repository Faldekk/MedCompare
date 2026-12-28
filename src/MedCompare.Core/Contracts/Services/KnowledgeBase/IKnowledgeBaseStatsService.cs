using MedCompare.Application.Models.KnowledgeBase;

namespace MedCompare.Application.Services.Contracts.KnowledgeBase;

public interface IKnowledgeBaseStatsService
{
    Task<KnowledgeBaseStats> GetStatsAsync(
        CancellationToken cancellationToken = default);
}
