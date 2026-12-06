using System.Text.Json;
using AdvancedPCBuilder.Core.Application;
using AdvancedPCBuilder.Core.Domain.Compatibility;
using Microsoft.Extensions.Caching.Distributed;

namespace AdvancedPCBuilder.Infrastructure;

/// <summary>
/// Decorator around the database settings store (cache-aside), same pattern as <see cref="CachedComponentCatalog"/>:
/// the tenant's PSU policy is read from the cache (key "settings:{tenantId}") and loaded from <c>inner</c> on a miss;
/// an update is saved by <c>inner</c> first and then removes the entry, so the next check uses the new policy.
/// </summary>
public sealed class CachedTenantSettingsStore : ITenantSettingsStore
{
    private readonly ITenantSettingsStore _inner;
    private readonly IDistributedCache _cache;
    private readonly ITenantContext _tenant;

    public CachedTenantSettingsStore(ITenantSettingsStore inner, IDistributedCache cache, ITenantContext tenant)
    {
        _inner = inner;
        _cache = cache;
        _tenant = tenant;
    }

    private string Key => CacheKeys.Settings(_tenant.TenantId);

    public async Task<PowerPolicy> GetPowerPolicyAsync(CancellationToken cancellationToken = default)
    {
        byte[]? cached = await _cache.GetAsync(Key, cancellationToken);
        if (cached is not null)
        {
            return JsonSerializer.Deserialize<PowerPolicy>(cached, JsonDefaults.Options)!;
        }

        PowerPolicy policy = await _inner.GetPowerPolicyAsync(cancellationToken);
        await _cache.SetAsync(Key, JsonSerializer.SerializeToUtf8Bytes(policy, JsonDefaults.Options), CacheKeys.Entry, cancellationToken);
        return policy;
    }

    public async Task UpdatePowerPolicyAsync(PowerPolicy policy, CancellationToken cancellationToken = default)
    {
        await _inner.UpdatePowerPolicyAsync(policy, cancellationToken);
        await _cache.RemoveAsync(Key, cancellationToken);
    }
}
