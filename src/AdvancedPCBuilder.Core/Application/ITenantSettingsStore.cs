using AdvancedPCBuilder.Core.Domain.Compatibility;

namespace AdvancedPCBuilder.Core.Application;

/// <summary>Settings of the CURRENT tenant (port). Implementations never read or change another tenant's settings.</summary>
public interface ITenantSettingsStore
{
    Task<PowerPolicy> GetPowerPolicyAsync(CancellationToken cancellationToken = default);

    Task UpdatePowerPolicyAsync(PowerPolicy policy, CancellationToken cancellationToken = default);
}
