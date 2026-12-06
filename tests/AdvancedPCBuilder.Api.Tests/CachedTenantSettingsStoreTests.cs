using AdvancedPCBuilder.Api.Tests.Fixtures;
using AdvancedPCBuilder.Core.Domain.Compatibility;
using AdvancedPCBuilder.Infrastructure;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace AdvancedPCBuilder.Api.Tests;

/// <summary>The settings cache decorator on an in-memory <see cref="IDistributedCache"/>: hit/miss, invalidation, per-tenant keys.</summary>
public class CachedTenantSettingsStoreTests
{
    private readonly IDistributedCache _cache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));

    private CachedTenantSettingsStore CachedFor(string tenantId, CountingTenantSettingsStore inner) =>
        new(inner, _cache, new FixedTenantContext(tenantId));

    [Fact]
    public async Task FirstRead_LoadsFromDatabase_SecondReadComesFromTheCache()
    {
        var database = new CountingTenantSettingsStore(new PowerPolicy(20, 10));
        CachedTenantSettingsStore store = CachedFor("techshop", database);

        PowerPolicy first = await store.GetPowerPolicyAsync();
        PowerPolicy second = await store.GetPowerPolicyAsync();

        Assert.Equal(new PowerPolicy(20, 10), first);
        Assert.Equal(new PowerPolicy(20, 10), second);
        Assert.Equal(1, database.Reads);
    }

    [Fact]
    public async Task Update_RemovesTheEntry_NextReadReturnsTheNewPolicy()
    {
        var database = new CountingTenantSettingsStore(new PowerPolicy(20, 10));
        CachedTenantSettingsStore store = CachedFor("techshop", database);
        await store.GetPowerPolicyAsync();

        await store.UpdatePowerPolicyAsync(new PowerPolicy(25, 10));

        Assert.Null(await _cache.GetAsync(CacheKeys.Settings("techshop")));
        Assert.Equal(new PowerPolicy(25, 10), await store.GetPowerPolicyAsync());
        Assert.Equal(2, database.Reads);
    }

    [Fact]
    public async Task EachTenant_HasItsOwnEntry_AndAnUpdateChangesOnlyItsOwn()
    {
        CachedTenantSettingsStore techshop = CachedFor("techshop", new CountingTenantSettingsStore(new PowerPolicy(20, 10)));
        CachedTenantSettingsStore pcmeistrai = CachedFor("pcmeistrai", new CountingTenantSettingsStore(new PowerPolicy(30, 15)));
        await techshop.GetPowerPolicyAsync();
        await pcmeistrai.GetPowerPolicyAsync();

        await techshop.UpdatePowerPolicyAsync(new PowerPolicy(25, 10));

        Assert.Equal(new PowerPolicy(25, 10), await techshop.GetPowerPolicyAsync());
        Assert.Equal(new PowerPolicy(30, 15), await pcmeistrai.GetPowerPolicyAsync());
        Assert.NotNull(await _cache.GetAsync(CacheKeys.Settings("pcmeistrai")));
    }
}
