using MedCompare.Features.ChPLNavigator.Models;

namespace MedCompare.Application.Services.Contracts.KnowledgeBase;

public interface IKnowledgeBaseIngestionService
{
    Task<KnowledgeBaseIngestionResult> IngestChplDocumentAsync(
        ChplDocument document,
        string? localFilePath = null,
        string? fileHash = null,
        CancellationToken cancellationToken = default);
}
