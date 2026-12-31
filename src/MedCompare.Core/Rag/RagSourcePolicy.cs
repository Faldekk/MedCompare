using Microsoft.Extensions.Configuration;

namespace MedCompare.Application.Services.Implementations.Rag;

public static class RagSourcePolicy
{
    public static bool AllowsUnreviewed(IConfiguration? configuration) =>
        !bool.TryParse(configuration?["Rag:AllowNeedsReview"], out var enabled) || enabled;

    public static bool IsAllowed(string status, bool allowNeedsReview) =>
        status is "reviewed" or "verified" || (allowNeedsReview && status == "needs_review");
}
