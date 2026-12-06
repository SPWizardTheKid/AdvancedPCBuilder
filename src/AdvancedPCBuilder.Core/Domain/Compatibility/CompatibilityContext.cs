using AdvancedPCBuilder.Core.Domain.Build;

namespace AdvancedPCBuilder.Core.Domain.Compatibility;

/// <summary>
/// Everything a rule may look at: the resolved build and the current tenant's power policy.
/// Rules get this one object, so a future rule that needs more input (another tenant setting)
/// only adds a property here instead of changing every rule's signature again.
/// </summary>
public sealed record CompatibilityContext(BuildSpecification Build, PowerPolicy Policy);
