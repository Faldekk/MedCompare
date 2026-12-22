namespace DrugCompare.Application.Services.Contracts.Rag;

public record EmbeddingIndexProgress(int Completed, int Total, string Message);
public interface IEmbeddingIndexService
{
    string SearchStatus { get; }
    Task BuildAsync(string? section, IProgress<EmbeddingIndexProgress>? progress = null, CancellationToken cancellationToken = default);
}
