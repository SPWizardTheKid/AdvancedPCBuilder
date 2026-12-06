namespace AdvancedPCBuilder.Core.Application;

/// <summary>
/// Reads users for login (port). Login happens BEFORE the tenant is known, so this is the only
/// store that looks up a row without a current tenant: the user row itself says which tenant it belongs to.
/// </summary>
public interface IUserStore
{
    /// <summary>The user with exactly this user name, or null.</summary>
    Task<UserAccount?> FindByUserNameAsync(string userName, CancellationToken cancellationToken = default);
}
