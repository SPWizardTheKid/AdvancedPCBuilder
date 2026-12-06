using AdvancedPCBuilder.Core.Application;
using AdvancedPCBuilder.Core.Domain.Compatibility;
using AdvancedPCBuilder.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;

namespace AdvancedPCBuilder.Infrastructure;

/// <summary>
/// <see cref="ITenantSettingsStore"/> on EF Core. No tenant ID in this class: the query filter on
/// the Tenants table returns only the current tenant's row, so "the single row" is always our own.
/// </summary>
public sealed class EfTenantSettingsStore : ITenantSettingsStore
{
    private readonly AppDbContext _db;

    public EfTenantSettingsStore(AppDbContext db)
    {
        _db = db;
    }

    public async Task<PowerPolicy> GetPowerPolicyAsync(CancellationToken cancellationToken = default)
    {
        TenantEntity tenant = await LoadCurrentTenantAsync(tracked: false, cancellationToken);
        return new PowerPolicy(tenant.SafetyMarginPercent, tenant.WarningHeadroomPercent);
    }

    public async Task UpdatePowerPolicyAsync(PowerPolicy policy, CancellationToken cancellationToken = default)
    {
        TenantEntity tenant = await LoadCurrentTenantAsync(tracked: true, cancellationToken);
        tenant.SafetyMarginPercent = policy.SafetyMarginPercent;
        tenant.WarningHeadroomPercent = policy.WarningHeadroomPercent;
        await _db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Every request reaching this has a valid token, so its tenant exists; anything else is a server bug.</summary>
    private async Task<TenantEntity> LoadCurrentTenantAsync(bool tracked, CancellationToken cancellationToken)
    {
        IQueryable<TenantEntity> query = tracked ? _db.Tenants : _db.Tenants.AsNoTracking();
        return await query.SingleOrDefaultAsync(cancellationToken)
            ?? throw new InvalidOperationException("The current tenant does not exist.");
    }
}
