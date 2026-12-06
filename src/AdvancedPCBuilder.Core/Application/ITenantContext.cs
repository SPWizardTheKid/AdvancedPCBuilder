namespace AdvancedPCBuilder.Core.Application;

/// <summary>
/// The tenant of the current request (port). The API takes it from the "tenant_id" claim of the
/// signed login token; the data layer uses it to filter and guard every tenant-owned row.
/// </summary>
public interface ITenantContext
{
    string TenantId { get; }
}
