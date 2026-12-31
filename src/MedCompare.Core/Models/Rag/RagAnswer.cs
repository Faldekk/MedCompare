using System.Text.Json.Serialization;

namespace MedCompare.Application.Models.Rag;

public sealed class RagAnswer
{
    public string Summary { get; set; } = string.Empty;
    public List<RagFinding> Findings { get; set; } = [];
    public bool InsufficientEvidence { get; set; }
    [JsonIgnore] public bool ExtractiveEvidence { get; set; }
    [JsonIgnore] public bool ModelWasCalled { get; set; }
    [JsonIgnore] public string EvidenceContextNote { get; set; } = "";
    [JsonIgnore] public string ModelLimitationSummary { get; set; } = "";
    [JsonIgnore] public IReadOnlyList<KnowledgeChunkResult> ContextSources { get; set; } = [];
    [JsonIgnore] public IReadOnlyList<string> AnalyzedSubstances { get; set; } = [];
}

public sealed class RagFinding
{
    public int? EvidenceId { get; set; }
    public string Claim { get; set; } = string.Empty;
    public List<long> SourceIds { get; set; } = [];
    public string EvidenceQuote { get; set; } = string.Empty;
    [JsonIgnore] public string EvidenceBasis { get; set; } = "";
}

public sealed class RagAnswerValidationResult
{
    public bool IsValid { get; init; }
    public string? Error { get; init; }
}
