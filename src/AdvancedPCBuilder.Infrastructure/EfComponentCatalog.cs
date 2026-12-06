using AdvancedPCBuilder.Core.Application;
using AdvancedPCBuilder.Core.Domain.Components;
using AdvancedPCBuilder.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;

namespace AdvancedPCBuilder.Infrastructure;

/// <summary>
/// <see cref="IComponentCatalog"/> on EF Core (read and Admin write). There is no tenant code here on purpose:
/// the global query filter in <see cref="AppDbContext"/> limits every query to the current tenant,
/// and the SaveChanges guard + the (TenantId, Id) key limit every write.
/// </summary>
public sealed class EfComponentCatalog : IComponentCatalog
{
    private readonly AppDbContext _db;

    public EfComponentCatalog(AppDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<CatalogComponent>> FindByIdsAsync(
        IReadOnlyCollection<string> ids, CancellationToken cancellationToken = default)
    {
        List<ComponentEntity> entities = await _db.Components
            .AsNoTracking()
            .Where(c => ids.Contains(c.Id))
            .ToListAsync(cancellationToken);
        return entities.Select(ToModel).ToList();
    }

    public async Task<IReadOnlyList<CatalogComponent>> ListAsync(
        ComponentType? type, CancellationToken cancellationToken = default)
    {
        IQueryable<ComponentEntity> query = _db.Components.AsNoTracking();
        if (type is not null)
        {
            query = query.Where(c => c.Type == type);
        }

        List<ComponentEntity> entities = await query.OrderBy(c => c.Id).ToListAsync(cancellationToken);
        return entities.Select(ToModel).ToList();
    }

    public async Task<CatalogComponent?> FindAsync(string id, CancellationToken cancellationToken = default)
    {
        ComponentEntity? entity = await _db.Components
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        return entity is null ? null : ToModel(entity);
    }

    public async Task AddAsync(CatalogComponent component, CancellationToken cancellationToken = default)
    {
        // No TenantId here: the SaveChanges guard assigns the current tenant.
        var entity = new ComponentEntity { Id = component.Id };
        CopyToEntity(component, entity);
        _db.Components.Add(entity);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> UpdateAsync(CatalogComponent component, CancellationToken cancellationToken = default)
    {
        // Loaded through the query filter: another tenant's component is simply not found.
        ComponentEntity? entity = await _db.Components.FirstOrDefaultAsync(c => c.Id == component.Id, cancellationToken);
        if (entity is null)
        {
            return false;
        }

        CopyToEntity(component, entity);
        await _db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        ComponentEntity? entity = await _db.Components.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (entity is null)
        {
            return false;
        }

        _db.Components.Remove(entity);
        await _db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static void CopyToEntity(CatalogComponent component, ComponentEntity entity)
    {
        entity.Type = component.Type;
        entity.Name = component.Name;
        entity.SpecJson = ComponentSpecSerializer.Serialize(component.Spec);
        entity.PriceEur = component.PriceEur;
    }

    private static CatalogComponent ToModel(ComponentEntity entity) => new(
        entity.Id,
        entity.Name,
        entity.Type,
        ComponentSpecSerializer.Deserialize(entity.Type, entity.SpecJson),
        entity.PriceEur);
}
