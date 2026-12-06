using AdvancedPCBuilder.Core.Domain.Compatibility;

namespace AdvancedPCBuilder.Core.Application;

/// <summary>Result of the "check a build" use case: the engine's report and the build's total price (EUR).</summary>
public sealed record CheckResult(CompatibilityReport Report, int TotalPriceEur);
