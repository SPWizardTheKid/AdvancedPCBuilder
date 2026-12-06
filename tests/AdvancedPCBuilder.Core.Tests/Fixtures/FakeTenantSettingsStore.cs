using AdvancedPCBuilder.Core.Application;
using AdvancedPCBuilder.Core.Domain.Compatibility;

namespace AdvancedPCBuilder.Core.Tests.Fixtures;

/// <summary>In-memory settings of ONE tenant. Starts with the spec policy (20 / 10) unless told otherwise.</summary>
public sealed class FakeTenantSettingsStore : ITenantSettingsStore
{
    public FakeTenantSettingsStore(PowerPolicy? policy = null)
    {
        Policy = policy ?? TestComponents.SpecPolicy;
    }

    public PowerPolicy Policy { get; private set; }

    public Task<PowerPolicy> GetPowerPolicyAsync(CancellationToken cancellationToken = default) => Task.FromResult(Policy);

    public Task UpdatePowerPolicyAsync(PowerPolicy policy, CancellationToken cancellationToken = default)
    {
        Policy = policy;
        return Task.CompletedTask;
    }
}
