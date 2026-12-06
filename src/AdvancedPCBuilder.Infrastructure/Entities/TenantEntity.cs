namespace AdvancedPCBuilder.Infrastructure.Entities;

/// <summary>
/// A tenant (shop) and its settings. A tenant can see and change only its own row: the Tenants table
/// has a query filter (Id = current tenant) and the SaveChanges guard checks it too.
/// </summary>
public sealed class TenantEntity
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";

    /// <summary>Per-tenant PSU safety margin, % (R5 and RequiredPsuWatts).</summary>
    public int SafetyMarginPercent { get; set; }

    /// <summary>Per-tenant R5 warning headroom, %.</summary>
    public int WarningHeadroomPercent { get; set; }
}
