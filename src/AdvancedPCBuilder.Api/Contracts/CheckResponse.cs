using AdvancedPCBuilder.Core.Application;
using AdvancedPCBuilder.Core.Domain.Compatibility;

namespace AdvancedPCBuilder.Api.Contracts;

/// <summary>
/// POST /api/compatibility/check response: the report in the shape of spec §3.1 plus the build's total
/// price with the tenant's prices: { "status", "requiredPsuWatts", "totalPriceEur", "issues": [...] }.
/// </summary>
public sealed record CheckResponse(
    CompatibilityStatus Status,
    int RequiredPsuWatts,
    int TotalPriceEur,
    IReadOnlyList<IssueResponse> Issues)
{
    public static CheckResponse From(CheckResult result) => new(
        result.Report.Status,
        result.Report.RequiredPsuWatts,
        result.TotalPriceEur,
        result.Report.Issues.Select(IssueResponse.From).ToList());
}
