using AdvancedPCBuilder.Core.Application;
using AdvancedPCBuilder.Core.Domain.Compatibility;
using AdvancedPCBuilder.Core.Domain.Components;

namespace AdvancedPCBuilder.Api.Tests.Fixtures;

/// <summary>
/// In-memory "database" catalog of one tenant that counts how often it is read, so the cache decorator tests can
/// see whether a read was served by the cache (count unchanged) or reached the database (count + 1).
/// </summary>
public sealed class CountingComponentCatalog : IComponentCatalog
{
    private readonly List<CatalogComponent> _components;

    public CountingComponentCatalog(params CatalogComponent[] components)
    {
        _components = components.ToList();
    }

    public int Reads { get; private set; }

    /// <summary>The IDs of the last <see cref="FindByIdsAsync"/> call (which IDs reached the "database").</summary>
    public IReadOnlyCollection<string> LastRequestedIds { get; private set; } = [];

    public Task<IReadOnlyList<CatalogComponent>> FindByIdsAsync(IReadOnlyCollection<string> ids, CancellationToken cancellationToken = default)
    {
        Reads++;
        LastRequestedIds = ids.ToList();
        return Task.FromResult<IReadOnlyList<CatalogComponent>>(_components.Where(c => ids.Contains(c.Id)).ToList());
    }

    public Task<IReadOnlyList<CatalogComponent>> ListAsync(ComponentType? type, CancellationToken cancellationToken = default)
    {
        Reads++;
        return Task.FromResult<IReadOnlyList<CatalogComponent>>(_components.Where(c => type is null || c.Type == type).ToList());
    }

    public Task<CatalogComponent?> FindAsync(string id, CancellationToken cancellationToken = default)
    {
        Reads++;
        return Task.FromResult(_components.FirstOrDefault(c => c.Id == id));
    }

    public Task AddAsync(CatalogComponent component, CancellationToken cancellationToken = default)
    {
        _components.Add(component);
        return Task.CompletedTask;
    }

    public Task<bool> UpdateAsync(CatalogComponent component, CancellationToken cancellationToken = default)
    {
        int index = _components.FindIndex(c => c.Id == component.Id);
        if (index < 0)
        {
            return Task.FromResult(false);
        }

        _components[index] = component;
        return Task.FromResult(true);
    }

    public Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_components.RemoveAll(c => c.Id == id) > 0);
}

/// <summary>In-memory settings of one tenant that count how often they are read.</summary>
public sealed class CountingTenantSettingsStore : ITenantSettingsStore
{
    private PowerPolicy _policy;

    public CountingTenantSettingsStore(PowerPolicy policy)
    {
        _policy = policy;
    }

    public int Reads { get; private set; }

    public Task<PowerPolicy> GetPowerPolicyAsync(CancellationToken cancellationToken = default)
    {
        Reads++;
        return Task.FromResult(_policy);
    }

    public Task UpdatePowerPolicyAsync(PowerPolicy policy, CancellationToken cancellationToken = default)
    {
        _policy = policy;
        return Task.CompletedTask;
    }
}
