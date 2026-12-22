namespace DrugCompare.Application.Services.Contracts.Rag;

public record MedicationSuggestion(string Name, string Kind, string Composition)
{
    public string Label => $"{Name} — {Kind}" + (string.IsNullOrEmpty(Composition) ? "" : $"; {Composition}");
}
public interface IMedicationSuggestionService
{
    Task<IReadOnlyList<MedicationSuggestion>> SearchAsync(string text, CancellationToken cancellationToken = default);
}
