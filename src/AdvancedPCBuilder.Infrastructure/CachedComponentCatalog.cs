using System.Text.Json;
using AdvancedPCBuilder.Core.Application;
using AdvancedPCBuilder.Core.Domain.Components;
using Microsoft.Extensions.Caching.Distributed;

namespace AdvancedPCBuilder.Infrastructure;

/// <summary>
/// Decorator around the database catalog (cache-aside, spec §4), one cache entry per component
/// (key "component:{tenantId}:{componentId}"). A check looks up its 8–10 components by ID: the ones in the cache
/// come from there, only the missing ones are loaded from <c>inner</c> (one query) and stored. So once a tenant's
/// components have been used, a check needs no database query.
/// Update/delete go to <c>inner</c> first, then remove that one component's entry; other entries stay valid.
/// The full list (catalog page, Admin) is not on the check path and always comes from <c>inner</c>.
/// The cache is Redis (shared by all API instances), so the API itself still keeps no state.
/// Core and the application services do not know whether this decorator is used (Cache:Enabled).
/// </summary>
public sealed class CachedComponentCatalog : IComponentCatalog
{
    private readonly IComponentCatalog _inner;
    private readonly IDistributedCache _cache;
    private readonly ITenantContext _tenant;

    public CachedComponentCatalog(IComponentCatalog inner, IDistributedCache cache, ITenantContext tenant)
    {
        _inner = inner;
        _cache = cache;
        _tenant = tenant;
    }

    private string Key(string componentId) => CacheKeys.Component(_tenant.TenantId, componentId);

    public async Task<IReadOnlyList<CatalogComponent>> FindByIdsAsync(
        IReadOnlyCollection<string> ids, CancellationToken cancellationToken = default)
    {
        // 1. Ask the cache for every ID at once (the requests run in parallel over one Redis connection).
        string[] distinctIds = ids.Distinct().ToArray();
        byte[]?[] cached = await Task.WhenAll(distinctIds.Select(id => _cache.GetAsync(Key(id), cancellationToken)));

        var found = new List<CatalogComponent>();
        var missing = new List<string>();
        for (int i = 0; i < distinctIds.Length; i++)
        {
            if (cached[i] is null)
            {
                missing.Add(distinctIds[i]);
            }
            else
            {
                found.Add(FromBytes(cached[i]!));
            }
        }

        // 2. Misses: one database query for all of them; store what was found. Unknown IDs are not stored.
        if (missing.Count > 0)
        {
            IReadOnlyList<CatalogComponent> loaded = await _inner.FindByIdsAsync(missing, cancellationToken);
            foreach (CatalogComponent component in loaded)
            {
                await _cache.SetAsync(Key(component.Id), ToBytes(component), CacheKeys.Entry, cancellationToken);
            }

            found.AddRange(loaded);
        }

        return found;
    }

    public async Task<CatalogComponent?> FindAsync(string id, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<CatalogComponent> found = await FindByIdsAsync([id], cancellationToken);
        return found.FirstOrDefault();
    }

    public Task<IReadOnlyList<CatalogComponent>> ListAsync(
        ComponentType? type, CancellationToken cancellationToken = default) =>
        _inner.ListAsync(type, cancellationToken);

    /// <summary>A new ID has no entry yet (unknown IDs are never stored), so there is nothing to remove.</summary>
    public Task AddAsync(CatalogComponent component, CancellationToken cancellationToken = default) =>
        _inner.AddAsync(component, cancellationToken);

    public async Task<bool> UpdateAsync(CatalogComponent component, CancellationToken cancellationToken = default)
    {
        bool updated = await _inner.UpdateAsync(component, cancellationToken);
        await _cache.RemoveAsync(Key(component.Id), cancellationToken);
        return updated;
    }

    public async Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        bool deleted = await _inner.DeleteAsync(id, cancellationToken);
        await _cache.RemoveAsync(Key(id), cancellationToken);
        return deleted;
    }

    // A spec is an abstract record with several concrete shapes, so it is stored as text by the same
    // ComponentSpecSerializer the database column uses; the other fields are plain JSON.
    private sealed record CachedComponent(string Id, string Name, ComponentType Type, string SpecJson, int PriceEur);

    private static byte[] ToBytes(CatalogComponent c) =>
        JsonSerializer.SerializeToUtf8Bytes(
            new CachedComponent(c.Id, c.Name, c.Type, ComponentSpecSerializer.Serialize(c.Spec), c.PriceEur),
            JsonDefaults.Options);

    private static CatalogComponent FromBytes(byte[] bytes)
    {
        CachedComponent c = JsonSerializer.Deserialize<CachedComponent>(bytes, JsonDefaults.Options)!;
        return new CatalogComponent(c.Id, c.Name, c.Type, ComponentSpecSerializer.Deserialize(c.Type, c.SpecJson), c.PriceEur);
    }
}
