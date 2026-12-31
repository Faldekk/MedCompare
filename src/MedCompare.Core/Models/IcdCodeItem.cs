namespace MedCompare.Application.Models;

public sealed class IcdCodeItem
{
    public long Id { get; set; }

    public string Code { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string Chapter { get; set; } = string.Empty;

    public string? ParentCode { get; set; }
    public string Language { get; set; } = "legacy";
    public string? Release { get; set; }
    public bool IsPrerelease { get; set; }
    public string EditionLabel => $"{Language.ToUpperInvariant()} · {Release ?? "legacy"}{(IsPrerelease ? " · PRERELEASE" : "")}";
}
