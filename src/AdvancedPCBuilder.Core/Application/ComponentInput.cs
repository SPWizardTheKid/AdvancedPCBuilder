using AdvancedPCBuilder.Core.Domain.Components;

namespace AdvancedPCBuilder.Core.Application;

/// <summary>
/// What an Admin sends to create or replace a catalog component. Everything is nullable so a missing
/// field becomes a validation error (HTTP 400) instead of a default value.
/// </summary>
public sealed record ComponentInput(string? Name, ComponentType? Type, int? PriceEur, ComponentSpec? Spec);
