using Microsoft.Extensions.Caching.Distributed;

namespace AdvancedPCBuilder.Infrastructure;

/// <summary>
/// Cache keys and lifetime shared by the cache decorators. Every key contains the tenant ID, so one tenant's
/// cached data can never be returned to another tenant (two tenants may even use the same component ID).
/// In Redis each key also gets the prefix <see cref="RedisInstanceName"/>, e.g. "advancedpcbuilder:component:techshop:ts-psu-600".
/// </summary>
public static class CacheKeys
{
    public const string RedisInstanceName = "advancedpcbuilder:";

    /// <summary>
    /// Safety net only: a write removes the changed entry at once (invalidation). The lifetime limits how long
    /// a stale entry could survive if that ever failed (e.g. Redis unreachable at the moment of the write).
    /// </summary>
    public static readonly DistributedCacheEntryOptions Entry = new()
    {
        AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10)
    };

    /// <summary>One component of one tenant (name, type, spec, this tenant's price).</summary>
    public static string Component(string tenantId, string componentId) => $"component:{tenantId}:{componentId}";

    /// <summary>The PSU policy (tenant settings) of one tenant.</summary>
    public static string Settings(string tenantId) => $"settings:{tenantId}";
}
