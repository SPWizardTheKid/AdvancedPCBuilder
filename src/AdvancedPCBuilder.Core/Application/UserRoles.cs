namespace AdvancedPCBuilder.Core.Application;

/// <summary>
/// The two roles of the system (stored in the Users table and in the token's "role" claim).
/// Admin: everything a Builder can do + tenant settings + catalog changes.
/// Builder: compatibility checks, saved builds, reading the catalog.
/// </summary>
public static class UserRoles
{
    public const string Admin = "Admin";
    public const string Builder = "Builder";
}
