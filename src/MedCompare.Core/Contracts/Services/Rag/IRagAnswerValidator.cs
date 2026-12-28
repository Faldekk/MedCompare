using MedCompare.Application.Models.Rag;

namespace MedCompare.Application.Services.Contracts.Rag;

public interface IRagAnswerValidator
{
    RagAnswerValidationResult Validate(RagAnswer answer, IReadOnlyList<KnowledgeChunkResult> suppliedSources);
}
