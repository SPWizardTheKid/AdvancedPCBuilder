namespace AdvancedPCBuilder.Infrastructure.Entities;

/// <summary>
/// Marks a row that belongs to one tenant. The SaveChanges guard of <see cref="AppDbContext"/> blocks
/// writes to rows of other tenants. Queries are filtered by tenant too, except for the Users table
/// (see <see cref="UserEntity"/>).
/// </summary>
public interface ITenantOwned
{
    string TenantId { get; set; }
}
