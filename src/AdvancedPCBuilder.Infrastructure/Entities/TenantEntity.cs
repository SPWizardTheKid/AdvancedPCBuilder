namespace AdvancedPCBuilder.Infrastructure.Entities;

/// <summary>A tenant (shop). Not tenant-owned itself; components, saved builds and users point to it.</summary>
public sealed class TenantEntity
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
}
