using AdvancedPCBuilder.Core.Domain.Components;

namespace AdvancedPCBuilder.Core.Application;

/// <summary>
/// One component of the current tenant's catalog: its ID, display name, category, spec and this
/// tenant's price in whole euros (prices are per tenant; the rules never use them).
/// </summary>
public sealed record CatalogComponent(string Id, string Name, ComponentType Type, ComponentSpec Spec, int PriceEur);
