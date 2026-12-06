namespace AdvancedPCBuilder.Infrastructure.Entities;

/// <summary>
/// A user who can log in. Belongs to one tenant, so writes go through the SaveChanges guard,
/// but the Users table has NO query filter: login looks the user up before the tenant is known.
/// Only <see cref="EfUserStore"/> reads this table.
/// </summary>
public sealed class UserEntity : ITenantOwned
{
    public Guid Id { get; set; }
    public string TenantId { get; set; } = "";
    public string UserName { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string Role { get; set; } = "";
}
