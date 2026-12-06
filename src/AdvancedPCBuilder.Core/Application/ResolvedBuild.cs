using AdvancedPCBuilder.Core.Domain.Build;

namespace AdvancedPCBuilder.Core.Application;

/// <summary>
/// A valid request turned into what the engine needs (<see cref="Specification"/>) plus its total
/// price with the current tenant's prices. The price is not part of the specification: rules never use it.
/// </summary>
public sealed record ResolvedBuild(BuildSpecification Specification, int TotalPriceEur);
