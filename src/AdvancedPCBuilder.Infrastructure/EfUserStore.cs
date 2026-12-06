using AdvancedPCBuilder.Core.Application;
using AdvancedPCBuilder.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;

namespace AdvancedPCBuilder.Infrastructure;

/// <summary>
/// <see cref="IUserStore"/> on EF Core. The Users table has no tenant query filter (login runs before
/// the tenant is known), so this lookup works with an empty tenant context.
/// </summary>
public sealed class EfUserStore : IUserStore
{
    private readonly AppDbContext _db;

    public EfUserStore(AppDbContext db)
    {
        _db = db;
    }

    public async Task<UserAccount?> FindByUserNameAsync(string userName, CancellationToken cancellationToken = default)
    {
        UserEntity? entity = await _db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.UserName == userName, cancellationToken);
        return entity is null
            ? null
            : new UserAccount(entity.UserName, entity.TenantId, entity.Role, entity.PasswordHash);
    }
}
